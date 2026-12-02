using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

namespace PrimeTempLite {
 sealed class StartupState {
  public bool Known,Exists,Enabled,TaskEnabled,TargetMatches;
  public string Detail="";
  internal static StartupState Off(){return new StartupState{Known=true,TargetMatches=true,Detail="已关闭，不影响当前运行"};}
  internal static StartupState Unknown(string error){return new StartupState{Detail="无法读取自启状态，点击重试"+(String.IsNullOrEmpty(error)?"":"："+error)};}
 }
 interface IStartupBackend {StartupState Read();void SetEnabled(bool enabled);}
 sealed class WindowsStartupBackend:IStartupBackend {
  readonly string root,sid;
  internal WindowsStartupBackend(string directory){root=Path.GetFullPath(directory);sid=WindowsIdentity.GetCurrent().User.Value;}
  internal string TaskName {get{return "PrimeTempLite-"+sid;}}
  static object Call(object obj,string name,params object[] args){return obj.GetType().InvokeMember(name,BindingFlags.InvokeMethod,null,obj,args);}
  static object Property(object obj,string name){return obj.GetType().InvokeMember(name,BindingFlags.GetProperty,null,obj,null);}
  static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.FinalReleaseComObject(obj);}
  internal static Exception Unwrap(Exception e){while(e is TargetInvocationException&&e.InnerException!=null)e=e.InnerException;return e;}
  internal static bool MissingTask(Exception e){int code=Unwrap(e).HResult;return code==unchecked((int)0x80070002)||code==unchecked((int)0x80070003);}
  internal static StartupState ParseTask(bool enabled,string xml,string expectedExe,string expectedSid){
   XmlDocument document=new XmlDocument();document.XmlResolver=null;document.LoadXml(xml);XmlNamespaceManager ns=new XmlNamespaceManager(document.NameTable);ns.AddNamespace("t",document.DocumentElement.NamespaceURI);
   XmlNodeList actions=document.SelectNodes("/t:Task/t:Actions/*",ns);XmlNode command=document.SelectSingleNode("/t:Task/t:Actions/t:Exec/t:Command",ns),arguments=document.SelectSingleNode("/t:Task/t:Actions/t:Exec/t:Arguments",ns),level=document.SelectSingleNode("/t:Task/t:Principals/t:Principal/t:RunLevel",ns),user=document.SelectSingleNode("/t:Task/t:Principals/t:Principal/t:UserId",ns),trigger=document.SelectSingleNode("/t:Task/t:Triggers/t:LogonTrigger",ns);
   bool target=false;try{target=command!=null&&String.Equals(Path.GetFullPath(Environment.ExpandEnvironmentVariables(command.InnerText.Trim().Trim('"'))),Path.GetFullPath(expectedExe),StringComparison.OrdinalIgnoreCase);}catch(ArgumentException){}catch(NotSupportedException){}
   XmlNode triggerEnabled=trigger==null?null:trigger.SelectSingleNode("t:Enabled",ns);
   bool matches=target&&actions.Count==1&&arguments!=null&&arguments.InnerText.Trim()=="--run"&&level!=null&&level.InnerText=="HighestAvailable"&&user!=null&&String.Equals(user.InnerText,expectedSid,StringComparison.OrdinalIgnoreCase)&&trigger!=null&&(triggerEnabled==null||XmlConvert.ToBoolean(triggerEnabled.InnerText.Trim()));
   return new StartupState{Known=true,Exists=true,TaskEnabled=enabled,Enabled=enabled&&matches,TargetMatches=matches,Detail=!matches?"存在旧的自启配置，启用可更新为当前程序":enabled?"已开启，登录后自动在托盘运行":"已关闭，不影响当前运行"};
  }
  public StartupState Read(){object service=null,folder=null,task=null;try{
   Type type=Type.GetTypeFromProgID("Schedule.Service");if(type==null)throw new InvalidOperationException("任务计划程序不可用");service=Activator.CreateInstance(type);Call(service,"Connect");folder=Call(service,"GetFolder","\\");
   try{task=Call(folder,"GetTask",TaskName);}catch(Exception e){if(MissingTask(e))return StartupState.Off();throw;}
   return ParseTask(Convert.ToBoolean(Property(task,"Enabled")),Convert.ToString(Property(task,"Xml")),Path.Combine(root,"PrimeTempLite.exe"),sid);
  }finally{Release(task);Release(folder);Release(service);}}
  internal static string ActionFor(bool enabled){return enabled?"Enable":"DisableApp";}
  public void SetEnabled(bool enabled){
   string script=Path.Combine(root,"Startup.ps1");if(!File.Exists(script))throw new FileNotFoundException("缺少 Startup.ps1，无法修改自启。",script);
   ProcessStartInfo info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),"-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \""+script+"\" -Action "+ActionFor(enabled));
   info.WorkingDirectory=root;info.WindowStyle=ProcessWindowStyle.Hidden;info.UseShellExecute=!Program.Admin;info.CreateNoWindow=Program.Admin;if(!Program.Admin)info.Verb="runas";
   using(Process process=Process.Start(info)){if(process==null)throw new IOException("无法启动自启管理程序");while(!process.WaitForExit(1000)){}if(process.ExitCode!=0)throw new IOException("自启设置失败，请查看启动管理记录（退出码 "+process.ExitCode+"）。");}
  }
 }
 sealed class PreviewStartupBackend:IStartupBackend {
  public StartupState Read(){return StartupState.Off();}
  public void SetEnabled(bool enabled){throw new InvalidOperationException("预览不修改自启");}
 }
 sealed class StartupController {
  readonly IStartupBackend backend;
  internal StartupState State {get;private set;}
  internal bool Busy {get;private set;}
  internal bool CanChange {get;private set;}
  internal string Message {get;private set;}
  internal event EventHandler Changed;
  internal StartupController(IStartupBackend source){backend=source;CanChange=true;State=StartupState.Unknown("");Message="正在读取自启状态…";}
  internal static StartupController Preview(){return new StartupController(new PreviewStartupBackend()){CanChange=false,State=StartupState.Off(),Message="已关闭（预览）"};}
  void Publish(){EventHandler handler=Changed;if(handler!=null)handler(this,EventArgs.Empty);}
  async Task ReadStateAsync(){try{State=await Task.Run(()=>backend.Read());}catch(Exception e){State=StartupState.Unknown(WindowsStartupBackend.Unwrap(e).Message);}}
  internal async Task RefreshAsync(){if(Busy)return;Busy=true;Publish();try{await ReadStateAsync();Message=State.Detail;}finally{Busy=false;Publish();}}
  internal async Task ToggleAsync(){if(Busy||!CanChange)return;if(!State.Known){await RefreshAsync();return;}await SetEnabledAsync(!State.Enabled);}
  internal async Task SetEnabledAsync(bool enabled){
   if(Busy||!CanChange)return;Busy=true;Message="正在更改自启设置…";Publish();string error=null;
   try{await Task.Run(()=>backend.SetEnabled(enabled));}catch(Exception e){Exception actual=WindowsStartupBackend.Unwrap(e);Win32Exception win=actual as Win32Exception;error=win!=null&&win.NativeErrorCode==1223?"已取消，设置未改变":"设置失败："+actual.Message;}
   try{await ReadStateAsync();Message=error??(!State.Known?"操作已完成，但无法确认实际自启状态；点击重试":State.Enabled==enabled?State.Detail:"自启状态未按预期更改，请重试");}finally{Busy=false;Publish();}
  }
 }
 sealed class StartupMenuItem:ToolStripMenuItem {
  readonly StartupController controller;
  internal StartupMenuItem(StartupController source):base("登录时自动启动"){controller=source;CheckOnClick=false;controller.Changed+=Changed;Changed(this,EventArgs.Empty);}
  void Changed(object sender,EventArgs e){Enabled=controller.CanChange&&!controller.Busy;CheckState=controller.State.Known?(controller.State.Enabled?CheckState.Checked:CheckState.Unchecked):CheckState.Indeterminate;ToolTipText=controller.Message;}
  protected override async void OnClick(EventArgs e){base.OnClick(e);await controller.ToggleAsync();}
  protected override void Dispose(bool disposing){if(disposing)controller.Changed-=Changed;base.Dispose(disposing);}
 }
}
