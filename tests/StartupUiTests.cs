using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using PrimeTempLite;
static class StartupUiTests {
 sealed class FakeBackend:IStartupBackend {
  internal bool Enabled,CancelNext,FailNext,IgnoreNext,ReadFails;internal int Writes;internal ManualResetEvent Gate;
  public StartupState Read(){if(ReadFails)throw new IOException("模拟读取失败");return Enabled?new StartupState{Known=true,Exists=true,Enabled=true,TaskEnabled=true,TargetMatches=true,Detail="已开启"}:StartupState.Off();}
  public void SetEnabled(bool enabled){Interlocked.Increment(ref Writes);if(Gate!=null&&!Gate.WaitOne(5000))throw new Exception("Test gate expired");if(CancelNext){CancelNext=false;throw new Win32Exception(1223);}if(FailNext){FailNext=false;throw new IOException("模拟写入失败");}if(IgnoreNext){IgnoreNext=false;return;}Enabled=enabled;}
 }
 static void Check(bool okay,string text){if(!okay)throw new Exception(text);}
 static void Pump(Task task){Stopwatch watch=Stopwatch.StartNew();while(!task.IsCompleted&&watch.ElapsedMilliseconds<6000){Application.DoEvents();Thread.Sleep(1);}Check(task.IsCompleted,"Startup operation timed out");task.GetAwaiter().GetResult();Application.DoEvents();}
 static void Idle(StartupController model){Stopwatch watch=Stopwatch.StartNew();while(model.Busy&&watch.ElapsedMilliseconds<6000){Application.DoEvents();Thread.Sleep(1);}Check(!model.Busy,"Startup UI did not finish");Application.DoEvents();}
 static T Field<T>(DashboardForm form,string name){return (T)typeof(DashboardForm).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);}
 static void Click(CheckBox box){typeof(CheckBox).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(box,new object[]{EventArgs.Empty});}
 internal static void Run(){
  Check(WindowsStartupBackend.MissingTask(new FileNotFoundException())&&WindowsStartupBackend.MissingTask(new System.Runtime.InteropServices.COMException("missing",unchecked((int)0x80070002)))&&!WindowsStartupBackend.MissingTask(new UnauthorizedAccessException()),"Missing task/access-denied distinction is incorrect");
  string exe=Path.Combine(Program.Root,"PrimeTempLite.exe"),sid="S-1-5-21-1-2-3-1001";
  string xml="<Task xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><Triggers><LogonTrigger><Enabled>true</Enabled></LogonTrigger></Triggers><Principals><Principal><UserId>"+sid+"</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Actions><Exec><Command>"+SecurityElement.Escape(exe)+"</Command><Arguments>--run</Arguments></Exec></Actions></Task>";
  Check(WindowsStartupBackend.ParseTask(true,xml,exe,sid).Enabled,"Valid task was not recognized");
  Check(!WindowsStartupBackend.ParseTask(false,xml,exe,sid).Enabled,"Disabled task appeared enabled");
  Check(!WindowsStartupBackend.ParseTask(true,xml.Replace("--run","--diagnose"),exe,sid).Enabled,"Wrong task action appeared enabled");
  Check(!WindowsStartupBackend.ParseTask(true,xml,exe+".old",sid).Enabled,"Old executable path appeared enabled");
  Check(!WindowsStartupBackend.ParseTask(true,xml.Replace("HighestAvailable","LeastPrivilege"),exe,sid).Enabled,"Task without elevation appeared valid");
  Check(!WindowsStartupBackend.ParseTask(true,xml.Replace("<Enabled>true</Enabled>","<Enabled>0</Enabled>"),exe,sid).Enabled,"Disabled login trigger appeared valid");
  Check(WindowsStartupBackend.ActionFor(false)=="DisableApp"&&WindowsStartupBackend.ActionFor(true)=="Enable","UI action could stop the running worker");
  FakeBackend backend=new FakeBackend();StartupController model=new StartupController(backend);Settings cfg=new Settings();
  using(Worker worker=new Worker(cfg))using(DashboardForm form=new DashboardForm(worker,cfg,model))using(StartupMenuItem menu=new StartupMenuItem(model)){
   CheckBox box=Field<CheckBox>(form,"startupCheck");
   Check(box.CheckState==CheckState.Indeterminate,"Unknown startup state appeared as off");
   Pump(model.RefreshAsync());Check(!box.Checked&&!menu.Checked,"Initial task state not reflected");
   Click(box);Idle(model);Check(box.Checked&&menu.Checked&&backend.Writes==1,"Window toggle did not update tray and actual state");
   menu.PerformClick();Idle(model);Check(!box.Checked&&!menu.Checked&&backend.Writes==2,"Tray toggle did not update window state");
   Check(!(bool)typeof(Worker).GetField("stop",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(worker),"Disabling startup stopped current worker");
   backend.CancelNext=true;Click(box);Idle(model);Check(!box.Checked&&!menu.Checked&&model.Message.Contains("取消"),"UAC cancel left a phantom enabled state");
   backend.FailNext=true;Click(box);Idle(model);Check(!box.Checked&&model.Message.Contains("失败"),"Failed write left checkbox enabled");
   backend.IgnoreNext=true;Click(box);Idle(model);Check(!box.Checked&&model.Message.Contains("未按预期"),"Write exit success was trusted without re-reading task");
   backend.ReadFails=true;Pump(model.RefreshAsync());Check(box.CheckState==CheckState.Indeterminate&&menu.CheckState==CheckState.Indeterminate,"Unreadable task became unchecked");
   backend.ReadFails=false;int before=backend.Writes;Click(box);Idle(model);Check(backend.Writes==before&&!box.Checked,"Unknown-state retry changed task instead of reading it");
   using(ManualResetEvent gate=new ManualResetEvent(false)){backend.Gate=gate;Click(box);Check(model.Busy&&!box.Enabled&&!menu.Enabled,"In-flight setting allowed repeated input");Click(box);gate.Set();Idle(model);backend.Gate=null;Check(backend.Writes==before+1&&box.Checked&&menu.Checked,"Repeated input dispatched duplicate changes");}
   backend.Enabled=false;Pump(model.RefreshAsync());Check(!box.Checked&&!menu.Checked,"Externally changed task was not refreshed");
   form.AllowClose=true;
  }
  Console.WriteLine("PASS: startup task XML validation; window/tray sync; off preserves worker; cancel/error/re-read/unknown/busy/external-state handling. Backend is simulated; no Windows task or registry changed.");
 }
}
