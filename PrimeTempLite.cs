using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using LibreHardwareMonitor.Hardware;

namespace PrimeTempLite {
 static class Program {
  internal static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
  internal static readonly string StopName="Local\\PrimeTempLite.Stop."+WindowsIdentity.GetCurrent().User.Value;
  internal static string Arg(string[] args,string key,string fallback) {string a=Array.Find(args,x=>x.StartsWith(key+"=",StringComparison.OrdinalIgnoreCase));return a==null?fallback:a.Substring(key.Length+1);}
  internal static bool Has(string[] args,string key){return Array.Exists(args,x=>x.Equals(key,StringComparison.OrdinalIgnoreCase));}
  internal static bool Admin {get{return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}}
  internal static void Json(string path,object data){File.WriteAllText(path,new JavaScriptSerializer().Serialize(data),Encoding.UTF8);}
  [STAThread] static int Main(string[] args) {
   try {
    if(Has(args,"--stop")){try{using(EventWaitHandle e=EventWaitHandle.OpenExisting(StopName)){e.Set();}}catch(WaitHandleCannotBeOpenedException){}return 0;}
    if(Has(args,"--self-test")){SelfTest.Run(Arg(args,"--output",Path.Combine(Root,"self-test.json")));return 0;}
    if(Has(args,"--diagnose")){Diagnose.Run(Arg(args,"--output",Path.Combine(Root,"diagnostics.json")),Has(args,"--screen-test"));return 0;}
    if(!Admin){
     ProcessStartInfo si=new ProcessStartInfo(Application.ExecutablePath,String.Join(" ",args.Select(x=>"\""+x.Replace("\"","")+"\"")));
     si.UseShellExecute=true;si.Verb="runas";si.WorkingDirectory=Root;Process.Start(si);return 0;
    }
    bool first;
    using(Mutex mutex=new Mutex(true,"Local\\PrimeTempLite.Instance."+WindowsIdentity.GetCurrent().User.Value,out first)) {
     if(!first)return 0;
     if(Process.GetProcessesByName("ASUS_InfoHub").Length>0){MessageBox.Show("请先从托盘退出 ASUS InfoHub，再启动 PrimeTempLite。两个程序不能同时控制水冷屏。","PrimeTempLite");return 2;}
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     using(App app=new App(args)){Application.Run(app);}mutex.ReleaseMutex();
    }
    return 0;
   } catch(Win32Exception ex){if(ex.NativeErrorCode==1223)return 3;Log.Write(ex.ToString());return 1;}
   catch(Exception ex){Log.Write(ex.ToString());if(!Has(args,"--diagnose"))MessageBox.Show(ex.Message,"PrimeTempLite 启动失败");return 1;}
  }
 }
 sealed class Settings {
  public int RefreshMs=1000, Brightness=65, Rotation=0;
  public static Settings Load(){Settings s=new Settings();string p=Path.Combine(Program.Root,"settings.json");if(File.Exists(p))s=new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(p));if(s==null)throw new InvalidDataException("settings.json 无效");s.RefreshMs=Math.Max(1000,Math.Min(10000,s.RefreshMs));s.Brightness=Math.Max(1,Math.Min(100,s.Brightness));s.Rotation=Math.Max(0,Math.Min(3,s.Rotation));return s;}
 }
 static class Log {
  static object gate=new object();
  public static void Write(string s){lock(gate){try{string p=Path.Combine(Program.Root,"PrimeTempLite.log");if(File.Exists(p)&&new FileInfo(p).Length>1024*512)File.Move(p,p+".previous."+DateTime.Now.ToString("yyyyMMddHHmmss"));File.AppendAllText(p,DateTime.Now.ToString("s")+" "+s+Environment.NewLine);}catch{}}}
 }
 sealed class Temperatures {public double? Cpu,Gpu;public string CpuSensor="",GpuName="";public string Error="";}
 sealed class TemperatureSample {
  public DateTime At;public double? Cpu,Gpu;
  public TemperatureSample(DateTime at,double? cpu,double? gpu){At=at;Cpu=cpu;Gpu=gpu;}
 }
 sealed class TemperatureHistory {
  public const int WindowSeconds=300;
  readonly List<TemperatureSample> samples=new List<TemperatureSample>();
  void Prune(DateTime now){int expired=0;DateTime cutoff=now.AddSeconds(-WindowSeconds);while(expired<samples.Count&&samples[expired].At<cutoff)expired++;if(expired>0)samples.RemoveRange(0,expired);}
  public void Add(DateTime now,double? cpu,double? gpu){
   if(samples.Count>0&&now<samples[samples.Count-1].At)samples.Clear();
   if(samples.Count>0&&now==samples[samples.Count-1].At)samples.RemoveAt(samples.Count-1);
   samples.Add(new TemperatureSample(now,cpu,gpu));Prune(now);
   if(samples.Count>601)samples.RemoveRange(0,samples.Count-601);
  }
  public TemperatureSample[] Snapshot(DateTime now){Prune(now);return samples.ToArray();}
 }
 sealed class Sensors:IDisposable {
  Computer computer; Nvidia gpu=new Nvidia();
  public Sensors(){computer=new Computer();computer.IsCpuEnabled=true;computer.Open();}
  public Temperatures Read(){
   Temperatures t=new Temperatures();
   try{
    List<ISensor> temps=new List<ISensor>();foreach(IHardware h in computer.Hardware){h.Update();temps.AddRange(h.Sensors.Where(s=>s.SensorType==SensorType.Temperature&&s.Value.HasValue));}
    ISensor best=temps.OrderByDescending(s=>Score(s.Name)).FirstOrDefault(s=>Valid(s.Value.Value));
    if(best!=null){t.Cpu=best.Value.Value;t.CpuSensor=best.Name;}else t.Error="CPU 温度不可用；需要管理员权限及兼容的 PawnIO 驱动";
   }catch(Exception e){t.Error=e.Message;}
   try{t.Gpu=gpu.Read();t.GpuName=gpu.Name;}catch(Exception e){t.Error+=" GPU: "+e.Message;}
   return t;
  }
  static bool Valid(double v){return !Double.IsNaN(v)&&!Double.IsInfinity(v)&&v>0&&v<130;}
  static int Score(string n){if(n.IndexOf("Tctl/Tdie",StringComparison.OrdinalIgnoreCase)>=0)return 100;if(n.IndexOf("Package",StringComparison.OrdinalIgnoreCase)>=0)return 90;if(n.IndexOf("Tdie",StringComparison.OrdinalIgnoreCase)>=0)return 80;return 1;}
  public void Dispose(){try{computer.Close();}catch{}gpu.Dispose();}
 }
 sealed class Nvidia:IDisposable {
  IntPtr dll,handle; GetThermal thermal; Unload unload; public string Name="NVIDIA GPU";
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Query(uint id);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Unload();
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int EnumGpu([Out] IntPtr[] h,out int count);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetName(IntPtr h,StringBuilder text);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetThermal(IntPtr h,int index,ref Thermal settings);
  [StructLayout(LayoutKind.Sequential)] struct ThermalSensor {public int Controller,Min,Max,Current,Target;}
  [StructLayout(LayoutKind.Sequential)] struct Thermal {public uint Version,Count;public ThermalSensor S0,S1,S2;}
  T Resolve<T>(Query q,uint id) where T:class{IntPtr p=q(id);if(p==IntPtr.Zero)throw new Exception("NVIDIA 驱动接口不可用");return Marshal.GetDelegateForFunctionPointer(p,typeof(T)) as T;}
  public Nvidia(){
   try{
    dll=Native.LoadLibraryEx(Path.Combine(Environment.SystemDirectory,"nvapi64.dll"),IntPtr.Zero,0x800);if(dll==IntPtr.Zero)throw new Win32Exception();
    Query q=(Query)Marshal.GetDelegateForFunctionPointer(Native.GetProcAddress(dll,"nvapi_QueryInterface"),typeof(Query));
    if(Resolve<Init>(q,0x0150E828)()!=0)throw new Exception("NVAPI 初始化失败");unload=Resolve<Unload>(q,0xD22BDD7E);
    IntPtr[] handles=new IntPtr[64];int count;if(Resolve<EnumGpu>(q,0xE5AC921F)(handles,out count)!=0||count<1)throw new Exception("未找到 NVIDIA 显卡");handle=handles[0];
    StringBuilder name=new StringBuilder(64);Resolve<GetName>(q,0xCEEE8E9F)(handle,name);Name=name.ToString();thermal=Resolve<GetThermal>(q,0xE3640A56);
   }catch{Dispose();throw;}
  }
  public double? Read(){Thermal t=new Thermal();t.Version=(uint)Marshal.SizeOf(typeof(Thermal))|0x10000;if(thermal(handle,0,ref t)!=0||t.Count<1)return null;return t.S0.Current>0&&t.S0.Current<130?(double?)t.S0.Current:null;}
  public void Dispose(){if(unload!=null){try{unload();}catch{}unload=null;}if(dll!=IntPtr.Zero){Native.FreeLibrary(dll);dll=IntPtr.Zero;}}
 }
 static class ScreenImage {
  static readonly Color Bg=Color.FromArgb(8,12,19),CpuColor=Color.FromArgb(82,215,236),GpuColor=Color.FromArgb(181,238,97);
  public static Bitmap Draw(double? cpu,double? gpu,bool off){
   return Draw(cpu,gpu,off,new TemperatureSample[0],DateTime.UtcNow,2.5);
  }
  public static Bitmap Draw(double? cpu,double? gpu,bool off,TemperatureSample[] history,DateTime now,double maxGapSeconds){
   Bitmap b=new Bitmap(720,720,PixelFormat.Format24bppRgb);
   using(Graphics g=Graphics.FromImage(b)){
    g.Clear(off?Color.Black:Bg);if(off)return b;
    g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    using(Pen line=new Pen(Color.FromArgb(36,46,59),2))g.DrawLine(line,50,360,670,360);
    DrawRow(g,"CPU",cpu,CpuColor,22,history,now,maxGapSeconds,true);DrawRow(g,"GPU",gpu,GpuColor,377,history,now,maxGapSeconds,false);
   }return b;
  }
  static void DrawRow(Graphics g,string label,double? value,Color c,int y,TemperatureSample[] history,DateTime now,double maxGapSeconds,bool cpu){
   using(Font title=new Font("Segoe UI",26,FontStyle.Bold,GraphicsUnit.Pixel))using(Font num=new Font("Segoe UI",108,FontStyle.Bold,GraphicsUnit.Pixel))using(Font unit=new Font("Segoe UI",34,FontStyle.Regular,GraphicsUnit.Pixel))using(Font small=new Font("Segoe UI",18,FontStyle.Regular,GraphicsUnit.Pixel))using(Brush color=new SolidBrush(c))using(Brush white=new SolidBrush(Color.FromArgb(239,245,250)))using(Brush muted=new SolidBrush(Color.FromArgb(145,160,177))){
    g.DrawString(label,title,color,54,y);g.DrawString("LAST 5 MIN",small,muted,558,y+5);g.DrawString(value.HasValue?value.Value.ToString("0",CultureInfo.InvariantCulture):"--",num,white,45,y+31);g.DrawString("°C",unit,color,300,y+105);
    DrawChart(g,history,now,maxGapSeconds,cpu,c,new RectangleF(74,y+182,588,100),small,muted);
   }
  }
  internal static List<PointF[]> ChartSegments(TemperatureSample[] history,DateTime now,double maxGapSeconds,bool cpu,RectangleF box,double min,double max){
   List<PointF[]> result=new List<PointF[]>();List<PointF> segment=new List<PointF>();DateTime? previous=null;
   foreach(TemperatureSample sample in history){
    double age=(now-sample.At).TotalSeconds;double? value=cpu?sample.Cpu:sample.Gpu;
    if(age<0||age>TemperatureHistory.WindowSeconds)continue;
    bool valid=value.HasValue&&!Double.IsNaN(value.Value)&&!Double.IsInfinity(value.Value)&&value.Value>0&&value.Value<130;
    if(!valid||(previous.HasValue&&(sample.At-previous.Value).TotalSeconds>maxGapSeconds)){
     if(segment.Count>0){result.Add(segment.ToArray());segment.Clear();}
    }
    if(!valid){previous=null;continue;}
    float x=box.Right-(float)(age/TemperatureHistory.WindowSeconds)*box.Width;
    float y=box.Bottom-(float)((Math.Max(min,Math.Min(max,value.Value))-min)/(max-min))*box.Height;
    segment.Add(new PointF(x,y));previous=sample.At;
   }
   if(segment.Count>0)result.Add(segment.ToArray());return result;
  }
  static void DrawChart(Graphics g,TemperatureSample[] history,DateTime now,double maxGapSeconds,bool cpu,Color color,RectangleF box,Font font,Brush muted){
   // Stable 20..100 C axes; expand by 20 C steps only when a sample exceeds them.
   double min=20,max=100;
   foreach(TemperatureSample sample in history){double? v=cpu?sample.Cpu:sample.Gpu;if(v.HasValue&&v.Value>0&&v.Value<130){min=Math.Min(min,Math.Floor(v.Value/20)*20);max=Math.Max(max,Math.Ceiling(v.Value/20)*20);}}
   using(Pen grid=new Pen(Color.FromArgb(34,46,60),1))using(Pen curve=new Pen(color,2.5f))using(Brush dot=new SolidBrush(color)){
    for(int i=0;i<3;i++){
     float y=box.Top+box.Height*i/2;g.DrawLine(grid,box.Left,y,box.Right,y);
     g.DrawString((max-(max-min)*i/2).ToString("0",CultureInfo.InvariantCulture),font,muted,22,y-12);
     float x=box.Left+box.Width*i/2;g.DrawLine(grid,x,box.Top,x,box.Bottom);
    }
    g.DrawString("-5m",font,muted,box.Left-4,box.Bottom+7);g.DrawString("-2.5m",font,muted,box.Left+box.Width/2-27,box.Bottom+7);g.DrawString("NOW",font,muted,box.Right-40,box.Bottom+7);
    List<PointF[]> segments=ChartSegments(history,now,maxGapSeconds,cpu,box,min,max);
    foreach(PointF[] points in segments){if(points.Length>1)g.DrawLines(curve,points);else g.FillEllipse(dot,points[0].X-2,points[0].Y-2,4,4);}
    if(segments.Count>0){PointF[] last=segments[segments.Count-1];PointF p=last[last.Length-1];g.FillEllipse(dot,p.X-4,p.Y-4,8,8);}
   }
  }
  public static byte[] Jpeg(Bitmap b){using(MemoryStream m=new MemoryStream()){ImageCodecInfo encoder=ImageCodecInfo.GetImageEncoders().First(x=>x.MimeType=="image/jpeg");using(EncoderParameters ep=new EncoderParameters(1)){ep.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,90L);b.Save(m,encoder,ep);}return m.ToArray();}}
 }
 static class Protocol {
  public static ushort Crc(byte[] bytes,int start,int length){ushort crc=0xffff;for(int i=start;i<start+length;i++){crc^=bytes[i];for(int j=0;j<8;j++)crc=(ushort)(((crc&1)!=0)?(crc>>1)^0xa001:crc>>1);}return crc;}
  public static byte[] Frame(byte[] jpg,int brightness,int rotation){
   if(jpg==null||jpg.Length<4||jpg[0]!=0xff||jpg[1]!=0xd8||jpg.Length>180000)throw new InvalidDataException("JPEG 帧格式或大小无效");
   int len=40+jpg.Length;byte[] data=new byte[len+(len%512==0?1:0)];data[0]=0x5a;data[1]=0xa5;
   data[2]=(byte)(jpg.Length>>24);data[3]=(byte)(jpg.Length>>16);data[4]=(byte)(jpg.Length>>8);data[5]=(byte)jpg.Length;
   ushort crc=Crc(data,2,4);data[6]=(byte)(crc>>8);data[7]=(byte)crc;data[8]=(byte)Math.Max(0,Math.Min(100,brightness));data[9]=(byte)Math.Max(0,Math.Min(3,rotation));data[10]=0;
   Buffer.BlockCopy(jpg,0,data,40,jpg.Length);return data;
  }
 }
 sealed class UsbScreen:IDisposable {
  SafeFileHandle file;IntPtr usb;byte outPipe,inPipe;public string DevicePath;public long Frames,Bytes;
  public static List<string> Paths(){
   Guid guid=new Guid("88bae032-5a81-49f0-bc3d-a4ff138216d6");List<string> paths=new List<string>();IntPtr info=Native.SetupDiGetClassDevs(ref guid,null,IntPtr.Zero,0x12);
   if(info==new IntPtr(-1))throw new Win32Exception();
   try{for(uint n=0;;n++){
    Native.DeviceInterfaceData d=new Native.DeviceInterfaceData();d.Size=Marshal.SizeOf(d);if(!Native.SetupDiEnumDeviceInterfaces(info,IntPtr.Zero,ref guid,n,ref d)){int e=Marshal.GetLastWin32Error();if(e==259)break;throw new Win32Exception(e);}
    uint size;Native.SetupDiGetDeviceInterfaceDetail(info,ref d,IntPtr.Zero,0,out size,IntPtr.Zero);IntPtr detail=Marshal.AllocHGlobal((int)size);
    try{Marshal.WriteInt32(detail,IntPtr.Size==8?8:6);if(!Native.SetupDiGetDeviceInterfaceDetail(info,ref d,detail,size,out size,IntPtr.Zero))throw new Win32Exception();string path=Marshal.PtrToStringUni(IntPtr.Add(detail,4));if(path.IndexOf("vid_0b05&pid_1d5f",StringComparison.OrdinalIgnoreCase)>=0)paths.Add(path);}finally{Marshal.FreeHGlobal(detail);}
   }}finally{Native.SetupDiDestroyDeviceInfoList(info);}return paths;
  }
  public UsbScreen(){
   List<string> paths=Paths();if(paths.Count!=1)throw new IOException("需连接一台 Prime LC II 360 ARGB LCD，当前匹配 "+paths.Count+" 台");DevicePath=paths[0];
   file=Native.CreateFile(DevicePath,0xc0000000,0,IntPtr.Zero,3,0x40000080,IntPtr.Zero);if(file.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error(),"无法打开水冷屏，请确认 InfoHub 已退出");
   try{
    if(!Native.WinUsb_Initialize(file,out usb))throw new Win32Exception();Native.InterfaceDescriptor desc;if(!Native.WinUsb_QueryInterfaceSettings(usb,0,out desc))throw new Win32Exception();
    for(byte n=0;n<desc.NumEndpoints;n++){Native.PipeInfo pipe;if(!Native.WinUsb_QueryPipe(usb,0,n,out pipe))throw new Win32Exception();if(pipe.Type==2){if((pipe.Id&0x80)==0)outPipe=pipe.Id;else inPipe=pipe.Id;}}
    if(outPipe==0)throw new IOException("设备无 Bulk OUT 端点");uint timeout=700;if(!Native.WinUsb_SetPipePolicy(usb,outPipe,3,4,ref timeout))throw new Win32Exception();if(inPipe!=0){timeout=15;Native.WinUsb_SetPipePolicy(usb,inPipe,3,4,ref timeout);}
   }catch{Dispose();throw;}
  }
  public void Send(byte[] frame){
   // The only transmitted packet is the 5A A5 volatile JPEG display frame.
   // No flash writes, MCU commands, bootloader entry, or fan/pump control.
   if(frame.Length<44||frame[0]!=0x5a||frame[1]!=0xa5)throw new InvalidDataException("非显示帧已拒绝");uint sent;
   if(!Native.WinUsb_WritePipe(usb,outPipe,frame,(uint)frame.Length,out sent,IntPtr.Zero))throw new Win32Exception();if(sent!=frame.Length)throw new IOException("USB 短写入");Frames++;Bytes+=sent;
   if(inPipe!=0){byte[] response=new byte[1024];uint read;Native.WinUsb_ReadPipe(usb,inPipe,response,(uint)response.Length,out read,IntPtr.Zero);}
  }
  public void Dispose(){if(usb!=IntPtr.Zero){Native.WinUsb_Free(usb);usb=IntPtr.Zero;}if(file!=null){file.Dispose();file=null;}}
 }
 sealed class Worker:IDisposable {
  readonly Settings cfg;readonly TemperatureHistory history=new TemperatureHistory();readonly object usbGate=new object();readonly AutoResetEvent wake=new AutoResetEvent(false);Thread thread;UsbScreen screen;Sensors sensors;byte[] blank;volatile bool stop,suspended,displayOn=true;volatile bool resetSensors;long frames,bytes;int historySamples;double historySpanSeconds;DateTime start=DateTime.UtcNow;public string Status="启动中";public double? Cpu,Gpu;
  public Worker(Settings c){cfg=c;using(Bitmap b=ScreenImage.Draw(null,null,true))blank=Protocol.Frame(ScreenImage.Jpeg(b),0,c.Rotation);}
  public long FramesCount {get{return Interlocked.Read(ref frames);}}
  public void Start(){thread=new Thread(Loop);thread.IsBackground=true;thread.Name="PrimeTempLite";thread.Start();}
  public void SetState(bool? powerSuspend,bool? monitor){if(powerSuspend.HasValue){suspended=powerSuspend.Value;if(!suspended)resetSensors=true;}if(monitor.HasValue)displayOn=monitor.Value;Log.Write("power suspended="+suspended+" displayOn="+displayOn);if(suspended||!displayOn)BlankAndClose();wake.Set();}
  void BlankAndClose(){lock(usbGate){if(screen!=null){try{screen.Send(blank);frames++;bytes+=blank.Length;}catch(Exception e){Log.Write("blank: "+e.Message);}screen.Dispose();screen=null;}}}
  void Loop(){
   DateTime lastError=DateTime.MinValue,lastStatus=DateTime.MinValue;
   try{while(!stop){
    if(suspended||!displayOn){Status="息屏中";wake.WaitOne();continue;}
    DateTime tick=DateTime.UtcNow;
    try{
     if(Process.GetProcessesByName("ASUS_InfoHub").Length>0){BlankAndClose();Status="InfoHub 正在运行，已暂停";wake.WaitOne(3000);continue;}
     if(resetSensors&&sensors!=null){sensors.Dispose();sensors=null;}resetSensors=false;if(sensors==null)sensors=new Sensors();Temperatures t=sensors.Read();Cpu=t.Cpu;Gpu=t.Gpu;
     DateTime sampledAt=DateTime.UtcNow;history.Add(sampledAt,t.Cpu,t.Gpu);TemperatureSample[] recent=history.Snapshot(sampledAt);historySamples=recent.Length;historySpanSeconds=recent.Length>0?(sampledAt-recent[0].At).TotalSeconds:0;
     using(Bitmap image=ScreenImage.Draw(t.Cpu,t.Gpu,false,recent,sampledAt,Math.Max(2.5,cfg.RefreshMs/1000.0*2.5))){
      byte[] frame=Protocol.Frame(ScreenImage.Jpeg(image),cfg.Brightness,cfg.Rotation);
      lock(usbGate){if(!suspended&&displayOn&&!stop){if(screen==null){screen=new UsbScreen();Log.Write("USB connected");}screen.Send(frame);frames++;bytes+=frame.Length;}}
     }
     Status=t.Error.Length==0?"运行中":t.Error;
     if((DateTime.UtcNow-lastStatus).TotalSeconds>=30){WriteStatus();lastStatus=DateTime.UtcNow;}
    }catch(Exception e){Status=e.Message;lock(usbGate){if(screen!=null){screen.Dispose();screen=null;}}if((DateTime.UtcNow-lastError).TotalSeconds>=30){Log.Write(e.ToString());lastError=DateTime.UtcNow;}wake.WaitOne(3000);}
    int wait=Math.Max(20,cfg.RefreshMs-(int)(DateTime.UtcNow-tick).TotalMilliseconds);wake.WaitOne(wait);
   }}finally{BlankAndClose();if(sensors!=null)sensors.Dispose();WriteStatus();}
  }
  public void WriteStatus(){try{Process p=Process.GetCurrentProcess();p.Refresh();Program.Json(Path.Combine(Program.Root,"status.json"),new{version="0.2",timestamp=DateTime.Now.ToString("s"),pid=p.Id,cpu=Cpu,gpu=Gpu,status=Status,frames=frames,bytes=bytes,historyWindowSeconds=TemperatureHistory.WindowSeconds,historySamples=historySamples,historySpanSeconds=historySpanSeconds,workingSetMB=Math.Round(p.WorkingSet64/1048576.0,1),cpuTimeMs=p.TotalProcessorTime.TotalMilliseconds,uptimeSeconds=(DateTime.UtcNow-start).TotalSeconds,suspended=suspended,displayOn=displayOn});}catch{}}
  public void Dispose(){stop=true;wake.Set();if(thread!=null&&!thread.Join(4000)){Log.Write("worker exit timeout");}else wake.Dispose();}
 }
 sealed class App:ApplicationContext {
  Worker worker;PowerWindow window;NotifyIcon tray;System.Windows.Forms.Timer timer;EventWaitHandle stopEvent;DateTime until;Stopwatch exercise;int stage;long offFrames,sleepFrames,resumeFrames;bool offPaused,sleepPaused;
  public App(string[] args){
   Settings c=Settings.Load();worker=new Worker(c);window=new PowerWindow(worker);stopEvent=new EventWaitHandle(false,EventResetMode.ManualReset,Program.StopName);
   tray=new NotifyIcon();tray.Icon=SystemIcons.Information;tray.Text="PrimeTempLite";ContextMenuStrip menu=new ContextMenuStrip();
   menu.Items.Add("显示状态",null,delegate{worker.WriteStatus();MessageBox.Show(worker.Status+"\nCPU: "+worker.Cpu+" °C\nGPU: "+worker.Gpu+" °C\n每 "+c.RefreshMs+" ms 刷新；显示最近 5 分钟曲线；跟随系统息屏。","PrimeTempLite");});
   menu.Items.Add("打开日志",null,delegate{Process.Start("notepad.exe",Path.Combine(Program.Root,"PrimeTempLite.log"));});
   menu.Items.Add("退出并息屏",null,delegate{ExitThread();});tray.ContextMenuStrip=menu;tray.Visible=true;
   int seconds;until=Int32.TryParse(Program.Arg(args,"--seconds","0"),out seconds)&&seconds>0?DateTime.UtcNow.AddSeconds(seconds):DateTime.MaxValue;
   if(Program.Has(args,"--exercise-power"))exercise=Stopwatch.StartNew();
   timer=new System.Windows.Forms.Timer();timer.Interval=1000;timer.Tick+=delegate{if(stopEvent.WaitOne(0)||DateTime.UtcNow>=until)ExitThread();else {string s="CPU "+(worker.Cpu.HasValue?worker.Cpu.Value.ToString("0"):"--")+"°C  GPU "+(worker.Gpu.HasValue?worker.Gpu.Value.ToString("0"):"--")+"°C";tray.Text=s;if(exercise!=null)ExercisePower();}};timer.Start();worker.Start();Log.Write("Started version 0.2; admin="+Program.Admin);
  }
  void ExercisePower(){
   double seconds=exercise.Elapsed.TotalSeconds;
   if(stage==0&&seconds>=5){window.TestDisplay(false);offFrames=worker.FramesCount;stage++;}
   else if(stage==1&&seconds>=8){offPaused=worker.FramesCount==offFrames;window.TestDisplay(true);stage++;}
   else if(stage==2&&seconds>=12){window.TestSuspend(true);sleepFrames=worker.FramesCount;stage++;}
   else if(stage==3&&seconds>=15){sleepPaused=worker.FramesCount==sleepFrames;window.TestSuspend(false);resumeFrames=worker.FramesCount;stage++;}
   else if(stage==4&&seconds>=22){worker.WriteStatus();Program.Json(Path.Combine(Program.Root,"power-test.json"),new{monitorOffPaused=offPaused,suspendPaused=sleepPaused,resumedFrames=worker.FramesCount>resumeFrames,cpuAvailable=worker.Cpu.HasValue,gpuAvailable=worker.Gpu.HasValue,realSystemSleepTested=false,note="Synthetic WM_POWERBROADCAST sent only to this app window; no OS sleep or monitor power change."});exercise.Stop();exercise=null;Log.Write("Power notification exercise complete");}
  }
  protected override void ExitThreadCore(){timer.Stop();worker.Dispose();window.Dispose();tray.Visible=false;tray.Dispose();stopEvent.Dispose();Log.Write("Stopped");base.ExitThreadCore();}
 }
 sealed class PowerWindow:NativeWindow,IDisposable {
  Worker worker;IntPtr registration;static Guid display=new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
  public PowerWindow(Worker w){worker=w;CreateParams p=new CreateParams();p.Caption="PrimeTempLitePower";CreateHandle(p);registration=Native.RegisterPowerSettingNotification(Handle,ref display,0);if(registration==IntPtr.Zero)throw new Win32Exception();}
  internal void TestDisplay(bool on){IntPtr p=Marshal.AllocHGlobal(24);try{Marshal.StructureToPtr(display,p,false);Marshal.WriteInt32(p,16,4);Marshal.WriteInt32(p,20,on?1:0);Native.SendMessage(Handle,0x218,new IntPtr(0x8013),p);}finally{Marshal.FreeHGlobal(p);}}
  internal void TestSuspend(bool suspend){Native.SendMessage(Handle,0x218,new IntPtr(suspend?4:18),IntPtr.Zero);}
  protected override void WndProc(ref Message m){
   if(m.Msg==0x218){int type=m.WParam.ToInt32();if(type==4)worker.SetState(true,null);else if(type==7||type==18)worker.SetState(false,null);else if(type==0x8013&&m.LParam!=IntPtr.Zero){Guid guid=(Guid)Marshal.PtrToStructure(m.LParam,typeof(Guid));int length=Marshal.ReadInt32(m.LParam,16);if(guid==display&&length>=4)worker.SetState(null,Marshal.ReadInt32(m.LParam,20)!=0);}}
   if(m.Msg==0x11)worker.SetState(true,null);else if(m.Msg==0x16)worker.SetState(m.WParam!=IntPtr.Zero,null);base.WndProc(ref m);
  }
  public void Dispose(){if(registration!=IntPtr.Zero){Native.UnregisterPowerSettingNotification(registration);registration=IntPtr.Zero;}DestroyHandle();}
 }
 static class Diagnose {
  public static void Run(string output,bool screenTest){
   List<object> samples=new List<object>();List<string> errors=new List<string>();bool write=false,blank=false;string device="";Temperatures last=new Temperatures();
   try{using(Sensors s=new Sensors()){for(int i=0;i<3;i++){Temperatures t=s.Read();last=t;samples.Add(new{cpu=t.Cpu,gpu=t.Gpu,cpuSensor=t.CpuSensor,gpuName=t.GpuName,error=t.Error});if(i<2)Thread.Sleep(1000);}}}catch(Exception e){errors.Add(e.ToString());}
   try{device=String.Join(";",UsbScreen.Paths());if(screenTest){if(Process.GetProcessesByName("ASUS_InfoHub").Length>0)throw new IOException("InfoHub 仍在运行，未写入屏幕");using(UsbScreen u=new UsbScreen()){
    using(Bitmap b=ScreenImage.Draw(last.Cpu,last.Gpu,false)){u.Send(Protocol.Frame(ScreenImage.Jpeg(b),65,0));write=true;}Thread.Sleep(2000);
    using(Bitmap b=ScreenImage.Draw(null,null,true)){u.Send(Protocol.Frame(ScreenImage.Jpeg(b),0,0));blank=true;}
   }}}catch(Exception e){errors.Add(e.ToString());}
   Program.Json(output,new{admin=Program.Admin,samples=samples,devicePath=device,displayFrameWritten=write,blankFrameWritten=blank,loadedLibraries=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetName().Name).ToArray(),errors=errors});
  }
 }
 static class SelfTest {
  public static void Run(string output){
   List<string> tests=new List<string>();Action<bool,string> check=(ok,name)=>{if(!ok)throw new Exception("SELF TEST: "+name);tests.Add(name);};
   check(Protocol.Crc(Encoding.ASCII.GetBytes("123456789"),0,9)==0x4b37,"CRC16 Modbus reference");
   DateTime origin=new DateTime(2026,12,2,0,0,0,DateTimeKind.Utc);TemperatureHistory rolling=new TemperatureHistory();
   for(int i=0;i<=720;i++)rolling.Add(origin.AddSeconds(i),50+i%20,45+i%10);
   TemperatureSample[] window=rolling.Snapshot(origin.AddSeconds(720));check(window.Length==301&&window[0].At==origin.AddSeconds(420)&&window[300].At==origin.AddSeconds(720),"rolling five minute expiry after twelve minutes");
   check(rolling.Snapshot(origin.AddSeconds(1021)).Length==0,"sleep longer than five minutes expires old samples");
   TemperatureHistory slow=new TemperatureHistory();for(int i=0;i<=30;i++)slow.Add(origin.AddSeconds(i*10),50,45);check(slow.Snapshot(origin.AddSeconds(300)).Length==31,"five minute window is time based at ten second refresh");
   TemperatureSample[] gaps=new[]{new TemperatureSample(origin,50,45),new TemperatureSample(origin.AddSeconds(1),null,46),new TemperatureSample(origin.AddSeconds(2),52,47),new TemperatureSample(origin.AddSeconds(10),54,48),new TemperatureSample(origin.AddSeconds(11),55,49)};
   List<PointF[]> parts=ScreenImage.ChartSegments(gaps,origin.AddSeconds(11),2.5,true,new RectangleF(0,0,300,100),20,100);check(parts.Count==3&&parts[0].Length==1&&parts[1].Length==1&&parts[2].Length==2,"missing readings and suspend gaps are not joined");
   List<PointF[]> mapped=ScreenImage.ChartSegments(new[]{new TemperatureSample(origin,20,20),new TemperatureSample(origin.AddSeconds(300),100,100)},origin.AddSeconds(300),301,true,new RectangleF(10,20,600,100),20,100);check(mapped[0][0].X==10&&mapped[0][0].Y==120&&mapped[0][1].X==610&&mapped[0][1].Y==20,"chart covers minus five minutes to now with labelled temperature scale");
   TemperatureHistory demo=new TemperatureHistory();for(int i=0;i<=300;i++){double cpu=54+5*Math.Sin(i/17.0)+18*Math.Exp(-Math.Pow((i-185)/29.0,2));double gpu=48+3*Math.Sin(i/35.0)+10*Math.Exp(-Math.Pow((i-140)/65.0,2));demo.Add(origin.AddSeconds(i),cpu,gpu);}
   TemperatureSample[] preview=demo.Snapshot(origin.AddSeconds(300));TemperatureSample latest=preview[preview.Length-1];
   byte[] frame;using(Bitmap b=ScreenImage.Draw(latest.Cpu,latest.Gpu,false,preview,origin.AddSeconds(300),2.5)){b.Save(Path.Combine(Path.GetDirectoryName(output),"preview.png"));frame=Protocol.Frame(ScreenImage.Jpeg(b),65,2);}
   int size=(frame[2]<<24)|(frame[3]<<16)|(frame[4]<<8)|frame[5];check(frame[0]==0x5a&&frame[1]==0xa5&&frame[40]==0xff&&frame[41]==0xd8,"JPEG packet header and payload");check(size==frame.Length-40||size==frame.Length-41,"payload length");check(Protocol.Crc(frame,2,4)==((frame[6]<<8)|frame[7]),"length checksum");check(frame[8]==65&&frame[9]==2&&frame[10]==0,"brightness rotation standby disabled");
   byte[] aligned=new byte[472];aligned[0]=255;aligned[1]=216;byte[] padded=Protocol.Frame(aligned,0,0);check(padded.Length==513&&padded[8]==0,"512 byte transfer termination and blank brightness");
   bool bad=false;try{Protocol.Frame(new byte[]{0,1,2,3},0,0);}catch(InvalidDataException){bad=true;}check(bad,"reject non-JPEG payload");
   using(Bitmap b=ScreenImage.Draw(null,null,true)){check(b.GetPixel(360,360).ToArgb()==Color.Black.ToArgb(),"black frame");}
   // Power state transition test uses the production state setter with no device opened.
   using(Worker w=new Worker(new Settings())){w.SetState(null,false);w.SetState(true,null);w.SetState(false,null);w.SetState(null,true);tests.Add("power state transitions without USB writes");}
   Program.Json(output,new{passed=true,tests=tests,jpegPacketBytes=frame.Length});
  }
 }
 static class Native {
  [StructLayout(LayoutKind.Sequential)] internal struct DeviceInterfaceData {public int Size;public Guid ClassGuid;public int Flags;public IntPtr Reserved;}
  [StructLayout(LayoutKind.Sequential,Pack=1)] internal struct InterfaceDescriptor {public byte Length,Type,Number,Alternate,NumEndpoints,Class,SubClass,Protocol,String;}
  [StructLayout(LayoutKind.Sequential)] internal struct PipeInfo {public int Type;public byte Id;public ushort MaxPacketSize;public byte Interval;}
  [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]internal static extern IntPtr SetupDiGetClassDevs(ref Guid guid,string enumerator,IntPtr hwnd,uint flags);
  [DllImport("setupapi.dll",SetLastError=true)]internal static extern bool SetupDiEnumDeviceInterfaces(IntPtr info,IntPtr dev,ref Guid guid,uint index,ref DeviceInterfaceData data);
  [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]internal static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr info,ref DeviceInterfaceData data,IntPtr detail,uint size,out uint needed,IntPtr dev);
  [DllImport("setupapi.dll")]internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr info);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]internal static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
  [DllImport("winusb.dll",SetLastError=true)]internal static extern bool WinUsb_Initialize(SafeFileHandle device,out IntPtr handle);
  [DllImport("winusb.dll",SetLastError=true)]internal static extern bool WinUsb_QueryInterfaceSettings(IntPtr usb,byte alt,out InterfaceDescriptor desc);
  [DllImport("winusb.dll",SetLastError=true)]internal static extern bool WinUsb_QueryPipe(IntPtr usb,byte alt,byte index,out PipeInfo pipe);
  [DllImport("winusb.dll",SetLastError=true)]internal static extern bool WinUsb_SetPipePolicy(IntPtr usb,byte pipe,uint type,uint length,ref uint value);
  [DllImport("winusb.dll",SetLastError=true)]internal static extern bool WinUsb_WritePipe(IntPtr usb,byte pipe,byte[] data,uint length,out uint sent,IntPtr overlapped);
  [DllImport("winusb.dll",SetLastError=true)]internal static extern bool WinUsb_ReadPipe(IntPtr usb,byte pipe,byte[] data,uint length,out uint read,IntPtr overlapped);
  [DllImport("winusb.dll")]internal static extern bool WinUsb_Free(IntPtr usb);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="LoadLibraryExW")]internal static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
  [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]internal static extern IntPtr GetProcAddress(IntPtr module,string name);
  [DllImport("kernel32.dll")]internal static extern bool FreeLibrary(IntPtr module);
  [DllImport("user32.dll",SetLastError=true)]internal static extern IntPtr RegisterPowerSettingNotification(IntPtr target,ref Guid guid,uint flags);
  [DllImport("user32.dll")]internal static extern bool UnregisterPowerSettingNotification(IntPtr registration);
  [DllImport("user32.dll")]internal static extern IntPtr SendMessage(IntPtr hwnd,uint msg,IntPtr wparam,IntPtr lparam);
 }
}
