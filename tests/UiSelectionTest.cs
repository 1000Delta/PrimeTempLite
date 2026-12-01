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
    form.ApplySnapshot(new MonitorSnapshot{Temperatures=t,History=new TemperatureSample[0],SelectedId="package",SampledAt=DateTime.UtcNow,DisplayOn=true,Status="test"});
    ComboBox picker=(ComboBox)typeof(DashboardForm).GetField("cpuPicker",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
    if(picker.Items.Count!=2||picker.SelectedIndex!=0)throw new Exception("Initial source selector is incorrect");
    picker.SelectedIndex=1;
    if(worker.Capture().SelectedId!="body")throw new Exception("UI selection did not reach worker");
    if(Settings.Load().CpuSensorId!="body")throw new Exception("UI selection was not persisted");
    cfg.CpuSensorId="package";cfg.Save();if(Settings.Load().CpuSensorId!="package")throw new Exception("Replacing existing settings failed");
    if(t.CpuPackage!=75||t.CpuBody!=62)throw new Exception("Selecting source changed collected values");
    form.AllowClose=true;
   }
   Console.WriteLine("PASS: actual ComboBox event updates worker and persisted settings; existing-file replacement works; source readings remain independent.");return 0;
  }catch(Exception e){Console.WriteLine(e.ToString());return 1;}
 }
}
