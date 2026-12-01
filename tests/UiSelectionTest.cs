using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using PrimeTempLite;
class UiSelectionTest {
 [STAThread] static int Main(){
  try {
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   Settings cfg=new Settings();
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
    view.SelectedId="package";view.History=TemperatureHistory.Project(raw,"package");form.ApplySnapshot(view);
    ComboBox picker=(ComboBox)typeof(DashboardForm).GetField("cpuPicker",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(picker.Items.Count!=2||picker.SelectedIndex!=0)throw new Exception("Initial source selector is incorrect");
    picker.SelectedIndex=1;
    if(worker.Capture().SelectedId!="body")throw new Exception("UI selection did not reach worker");
    if(Settings.Load().CpuSensorId!="body")throw new Exception("UI selection was not persisted");
    cfg.CpuSensorId="package";cfg.Save();if(Settings.Load().CpuSensorId!="package")throw new Exception("Replacing existing settings failed");
    if(t.CpuPackage!=75||t.CpuBody!=62)throw new Exception("Selecting source changed collected values");
    form.AllowClose=true;
   }
   Console.WriteLine("PASS: CPU package/CCD1 share an axis and remain visible independently of LCD selection; ComboBox selection reaches worker and persisted settings.");return 0;
  }catch(Exception e){Console.WriteLine(e.ToString());return 1;}
 }
}
