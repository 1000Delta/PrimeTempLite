using System;
using System.IO;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
using PrimeTempLite;
class UiSelectionTest {
 [STAThread] static int Main(){
  try {
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   Settings cfg=new Settings();
   Settings legacy=new Settings{RefreshMs=5000};legacy.Normalize();if(legacy.SampleMs!=5000||legacy.RenderMs!=5000)throw new Exception("Legacy interval migration failed");
   Settings invalid=new Settings{SampleMs=3000,RenderMs=-1};invalid.Normalize();if(invalid.SampleMs!=1000||invalid.RenderMs!=1000)throw new Exception("Invalid intervals accepted");
   foreach(int sampleMs in new[]{1000,2000,5000,10000})foreach(int renderMs in new[]{1000,2000,5000,10000}){
    UpdateSchedule schedule=new UpdateSchedule();int sampleCount=0,renderCount=0;TemperatureHistory simulated=new TemperatureHistory();DateTime start=DateTime.UtcNow;
    for(long ms=0;ms<60000;ms+=100){if(schedule.TakeSample(ms,sampleMs)){sampleCount++;simulated.Add(start.AddMilliseconds(ms),50,40);}if(schedule.TakeRender(ms,renderMs))renderCount++;}
    if(sampleCount!=60000/sampleMs||renderCount!=60000/renderMs||simulated.Snapshot(start.AddSeconds(60)).Length!=sampleCount)throw new Exception("Independent cadence/history failed");
    if(schedule.TakeSample(120000,sampleMs)!=true||schedule.TakeSample(120000,sampleMs)!=false)throw new Exception("Missed deadlines replayed samples");
   }
   using(Worker worker=new Worker(cfg))using(DashboardForm form=new DashboardForm(worker,cfg)){
    Temperatures t=new Temperatures{CpuPackage=75,CpuBody=62,Gpu=45,PackageId="package",BodyId="body"};
    t.CpuReadings.Add(new CpuReading{Id="package",Name="Core (Tctl/Tdie)",Origin="CPU 内部",Kind="package",Value=75});
    t.CpuReadings.Add(new CpuReading{Id="body",Name="CCD1 (Tdie)",Origin="CPU 内部",Kind="body",Value=62});
    DateTime now=DateTime.UtcNow;TemperatureHistory history=new TemperatureHistory();history.Add(now.AddSeconds(-1),t);t.CpuReadings[0].Value=76;t.CpuReadings[1].Value=60;history.Add(now,t);TemperatureSample[] raw=history.Snapshot(now);
    MonitorSnapshot view=new MonitorSnapshot{Temperatures=t,History=TemperatureHistory.Project(raw,"package"),RawHistory=raw,SelectedId="package",SampledAt=now,DisplayOn=true,Status="test"};
    CpuComparison before=HistoryChart.CompareCpu(view,now);
    view.SelectedId="body";view.History=TemperatureHistory.Project(raw,"body");CpuComparison after=HistoryChart.CompareCpu(view,now);
    if(before.Package.Length!=2||before.Ccd.Length!=2||before.Package[0].Cpu!=75||before.Ccd[1].Cpu!=60)throw new Exception("Comparison did not retain both CPU series");
    if(after.Package[0].Cpu!=before.Package[0].Cpu||after.Ccd[1].Cpu!=before.Ccd[1].Cpu||after.Scale.Min!=before.Scale.Min||after.Scale.Max!=before.Scale.Max)throw new Exception("LCD selector changed desktop comparison");
    if(after.Scale.Min>=60||after.Scale.Max<=76)throw new Exception("Shared Y axis does not include both sources with padding");
    if(view.Cpu!=60)throw new Exception("LCD did not continue using the selected CPU source");
    TemperatureSample hit=HistoryChart.FindSample(view,now.AddSeconds(-0.9),0.55);
    if(hit!=raw[0]||HistoryChart.Reading(hit,"package")!=75||HistoryChart.Reading(hit,"body")!=62||hit.Gpu!=45)throw new Exception("Hover readings did not share one sample timestamp");
    if(HistoryChart.FindSample(view,now.AddSeconds(-30),0.55)!=null||HistoryChart.Reading(hit,"missing")!=null)throw new Exception("Hover fabricated missing readings/gap data");
    using(HistoryChart plot=new HistoryChart{Size=new Size(900,440),Snapshot=view,PlotTime=now}){
     RectangleF box=plot.PlotBox(1);int x=(int)Math.Round(box.Right-box.Width/300);int y=(int)(box.Top+box.Height/2);
     typeof(HistoryChart).GetMethod("OnMouseMove",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(plot,new object[]{new MouseEventArgs(MouseButtons.None,0,x,y,0)});
     if(plot.HoverSample==null||plot.HoverSample.At!=raw[0].At)throw new Exception("GPU hover did not align the shared timestamp");
     using(Bitmap bitmap=new Bitmap(plot.Width,plot.Height)){plot.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(Program.Root,"hover-preview.png"));}
     typeof(HistoryChart).GetMethod("OnMouseLeave",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(plot,new object[]{EventArgs.Empty});if(plot.HoverSample!=null)throw new Exception("Hover did not clear on mouse leave");
    }
    TemperatureHistory slow=new TemperatureHistory();slow.Add(now.AddSeconds(-20),t,10000);slow.Add(now.AddSeconds(-10),t,10000);slow.Add(now,t,1000);
    TemperatureSample[] slowProjected=TemperatureHistory.Project(slow.Snapshot(now),"package");
    if(ScreenImage.ChartSegments(slowProjected,now,2.5,true,new RectangleF(0,0,300,100),40,90).Count!=1)throw new Exception("Changing sample interval broke valid older history");
    if(HistoryChart.FindSample(new MonitorSnapshot{RawHistory=slow.Snapshot(now)},now.AddSeconds(-14),0.55).At!=now.AddSeconds(-10))throw new Exception("Slow history hover tolerance lost after interval change");
    view.SelectedId="package";view.History=TemperatureHistory.Project(raw,"package");form.ApplySnapshot(view);
    ComboBox picker=(ComboBox)typeof(DashboardForm).GetField("cpuPicker",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(picker.Items.Count!=2||picker.SelectedIndex!=0)throw new Exception("Initial source selector is incorrect");
    picker.SelectedIndex=1;
    if(worker.Capture().SelectedId!="body")throw new Exception("UI selection did not reach worker");
    if(Settings.Load().CpuSensorId!="body")throw new Exception("UI selection was not persisted");
    cfg.CpuSensorId="package";cfg.Save();if(Settings.Load().CpuSensorId!="package")throw new Exception("Replacing existing settings failed");
    ComboBox samplePicker=(ComboBox)typeof(DashboardForm).GetField("samplePicker",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form),renderPicker=(ComboBox)typeof(DashboardForm).GetField("renderPicker",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    foreach(int sampleIndex in new[]{0,1,2,3})foreach(int renderIndex in new[]{0,1,2,3}){samplePicker.SelectedIndex=sampleIndex;renderPicker.SelectedIndex=renderIndex;Settings saved=Settings.Load();int[] ms={1000,2000,5000,10000};if(cfg.SampleMs!=ms[sampleIndex]||cfg.RenderMs!=ms[renderIndex]||saved.SampleMs!=cfg.SampleMs||saved.RenderMs!=cfg.RenderMs)throw new Exception("Interval UI/persistence failed");}
    if(t.CpuPackage!=75||t.CpuBody!=62)throw new Exception("Selecting source changed collected values");
    form.AllowClose=true;
   }
   Console.WriteLine("PASS: shared CPU axis, LCD selection, timestamp-aligned hover/missing/gap handling, all 16 independent sampling/render cadences, interval changes and UI persistence.");return 0;
  }catch(Exception e){Console.WriteLine(e.ToString());return 1;}
 }
}
