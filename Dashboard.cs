using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace PrimeTempLite {
 static class UiColors {
  internal static readonly Color Background=Color.FromArgb(8,12,19),Panel=Color.FromArgb(16,23,33),Text=Color.FromArgb(235,242,248),Muted=Color.FromArgb(150,165,184),Cpu=Color.FromArgb(82,215,236),Body=Color.FromArgb(246,185,94),Gpu=Color.FromArgb(181,238,97);
 }
 sealed class ReadingCard:Control {
  internal string Title,Detail="";internal double? Value;readonly Color accent;
  internal ReadingCard(string title,Color color){Title=title;accent=color;DoubleBuffered=true;BackColor=UiColors.Panel;Dock=DockStyle.Fill;Margin=new Padding(0,0,12,0);}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(Font title=new Font("Segoe UI",11,FontStyle.Bold))using(Font value=new Font("Segoe UI",30,FontStyle.Bold))using(Font detail=new Font("Segoe UI",8.5f)){
    TextRenderer.DrawText(g,Title,title,new Rectangle(16,12,Width-32,24),accent,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
    TextRenderer.DrawText(g,(Value.HasValue?Value.Value.ToString("0.0",CultureInfo.InvariantCulture):"--")+" °C",value,new Rectangle(12,33,Width-24,54),UiColors.Text,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
    TextRenderer.DrawText(g,Detail,detail,new Rectangle(16,91,Width-30,22),UiColors.Muted,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
   }
  }
 }
 sealed class CpuComparison {internal TemperatureSample[] Package,Ccd;internal AxisScale Scale;internal string CcdId;}
 sealed class HistoryChart:Control {
  internal MonitorSnapshot Snapshot;internal double MaxGapSeconds=2.5;
  internal HistoryChart(){DoubleBuffered=true;Dock=DockStyle.Fill;BackColor=UiColors.Panel;SetStyle(ControlStyles.ResizeRedraw,true);}
  internal static CpuComparison CompareCpu(MonitorSnapshot view,DateTime now){
   CpuReading ccd=view.Temperatures.CpuReadings.FirstOrDefault(r=>r.Name.StartsWith("CCD1",StringComparison.OrdinalIgnoreCase)&&r.Name.IndexOf("Tdie",StringComparison.OrdinalIgnoreCase)>=0);
   string packageId=view.Temperatures.PackageId,ccdId=ccd==null?"":ccd.Id;
   TemperatureSample[] raw=view.RawHistory??new TemperatureSample[0];
   TemperatureSample[] package=String.IsNullOrEmpty(packageId)?new TemperatureSample[0]:TemperatureHistory.Project(raw,packageId),die=String.IsNullOrEmpty(ccdId)?new TemperatureSample[0]:TemperatureHistory.Project(raw,ccdId);
   return new CpuComparison{Package=package,Ccd=die,CcdId=ccdId,Scale=ScreenImage.GetScale(package.Concat(die).ToArray(),now,true)};
  }
  static void Legend(Graphics g,int x,int y,string text,Color color,Font font){using(Pen line=new Pen(color,3))g.DrawLine(line,x,y+11,x+16,y+11);TextRenderer.DrawText(g,text,font,new Rectangle(x+21,y,150,23),color,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);if(Snapshot==null)return;Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   using(Font title=new Font("Segoe UI",11,FontStyle.Bold))using(Font axis=new Font("Segoe UI",9))using(Brush muted=new SolidBrush(UiColors.Muted)){
    int half=Height/2;for(int row=0;row<2;row++){
     bool cpu=row==0;int y=row*half;Color color=cpu?UiColors.Cpu:UiColors.Gpu;
     RectangleF box=new RectangleF(66,y+49,Math.Max(80,Width-92),Math.Max(35,half-89));
     DateTime now=DateTime.UtcNow;
     if(cpu){
      CpuComparison comparison=CompareCpu(Snapshot,now);
      TextRenderer.DrawText(g,"CPU 温度对比",title,new Rectangle(18,y+12,Width-360,25),UiColors.Text,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
      Legend(g,Width-350,y+12,"封装 "+Format(Snapshot.Temperatures.CpuPackage),UiColors.Cpu,axis);Legend(g,Width-175,y+12,"CCD1 "+Format(Snapshot.Temperatures.ValueFor(comparison.CcdId)),UiColors.Body,axis);
      ScreenImage.DrawChart(g,comparison.Package,now,MaxGapSeconds,true,UiColors.Cpu,box,axis,muted,comparison.Scale);
      ScreenImage.DrawSeries(g,comparison.Ccd,now,MaxGapSeconds,true,UiColors.Body,box,comparison.Scale);
     }else{
      TextRenderer.DrawText(g,"GPU · "+Snapshot.Temperatures.GpuName,title,new Rectangle(18,y+12,Width-36,25),color,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
      ScreenImage.DrawChart(g,Snapshot.History,now,MaxGapSeconds,false,color,box,axis,muted);
     }
    }
   }
  }
  static string Format(double? value){return value.HasValue?value.Value.ToString("0.0",CultureInfo.InvariantCulture)+" °C":"--";}
 }
 sealed class DashboardForm:Form {
  readonly Worker worker;readonly Settings settings;readonly ComboBox cpuPicker;readonly ReadingCard packageCard,bodyCard,gpuCard;readonly HistoryChart chart;readonly Label status;
  bool changing;string optionsKey="";internal bool AllowClose;
  internal DashboardForm(Worker w,Settings c){
   worker=w;settings=c;Text="PrimeTempLite 0.3.1 · 温度监控";ClientSize=new Size(960,740);MinimumSize=new Size(800,650);StartPosition=FormStartPosition.CenterScreen;BackColor=UiColors.Background;ForeColor=UiColors.Text;Font=new Font("Segoe UI",9);AutoScaleMode=AutoScaleMode.Dpi;
   TableLayoutPanel root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24,18,12,14),ColumnCount=1,RowCount=5,BackColor=UiColors.Background};
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,64));root.RowStyles.Add(new RowStyle(SizeType.Absolute,122));root.RowStyles.Add(new RowStyle(SizeType.Absolute,65));root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,32));Controls.Add(root);
   Panel header=new Panel{Dock=DockStyle.Fill};header.Controls.Add(new Label{Text="PrimeTempLite",Font=new Font("Segoe UI",22,FontStyle.Bold),AutoSize=true,Location=new Point(0,0),ForeColor=UiColors.Text});header.Controls.Add(new Label{Text="实时温度  /  最近 5 分钟  /  纵轴自动缩放",AutoSize=true,Location=new Point(2,40),ForeColor=UiColors.Muted});root.Controls.Add(header,0,0);
   TableLayoutPanel cards=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};for(int i=0;i<3;i++)cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
   packageCard=new ReadingCard("CPU 封装",UiColors.Cpu);bodyCard=new ReadingCard("CPU 本体",UiColors.Body);gpuCard=new ReadingCard("GPU 核心",UiColors.Gpu);cards.Controls.Add(packageCard,0,0);cards.Controls.Add(bodyCard,1,0);cards.Controls.Add(gpuCard,2,0);root.Controls.Add(cards,0,1);
   TableLayoutPanel selectRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Padding=new Padding(0,16,12,10),Margin=Padding.Empty};selectRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,220));selectRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   selectRow.Controls.Add(new Label{Text="水冷屏 CPU 温度来源",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=UiColors.Muted},0,0);
   cpuPicker=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=UiColors.Panel,ForeColor=UiColors.Text,DropDownWidth=720,AccessibleName="CPU 温度来源"};selectRow.Controls.Add(cpuPicker,1,0);root.Controls.Add(selectRow,0,2);
   cpuPicker.DrawMode=DrawMode.OwnerDrawFixed;cpuPicker.ItemHeight=22;cpuPicker.DrawItem+=delegate(object sender,DrawItemEventArgs e){using(Brush bg=new SolidBrush((e.State&DrawItemState.Selected)!=0?Color.FromArgb(30,61,78):UiColors.Panel))e.Graphics.FillRectangle(bg,e.Bounds);string text=e.Index>=0?cpuPicker.Items[e.Index].ToString():"等待 CPU 传感器";TextRenderer.DrawText(e.Graphics,text,cpuPicker.Font,e.Bounds,UiColors.Text,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);};
   cpuPicker.SelectedIndexChanged+=delegate{if(changing)return;CpuReading r=cpuPicker.SelectedItem as CpuReading;if(r!=null&&!String.IsNullOrEmpty(r.Id)){try{worker.SelectCpu(r.Id);RefreshData();}catch(Exception e){MessageBox.Show(this,e.Message,"保存温度来源失败");}}};
   chart=new HistoryChart{Margin=new Padding(0,0,12,0),MaxGapSeconds=Math.Max(2.5,c.RefreshMs/1000.0*2.5)};root.Controls.Add(chart,0,3);
   status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=UiColors.Muted,AutoEllipsis=true};root.Controls.Add(status,0,4);
   FormClosing+=delegate(object sender,FormClosingEventArgs e){if(!AllowClose&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
  }
  internal void RefreshData(){ApplySnapshot(worker.Capture());}
  internal void ApplySnapshot(MonitorSnapshot view){
   Temperatures t=view.Temperatures;string key=String.Join("|",t.CpuReadings.Select(x=>x.Id+":"+x.ToString()));
   changing=true;try{
    if(optionsKey!=key){optionsKey=key;cpuPicker.Items.Clear();foreach(CpuReading r in t.CpuReadings)cpuPicker.Items.Add(r);}
    int index=-1;for(int i=0;i<cpuPicker.Items.Count;i++)if(((CpuReading)cpuPicker.Items[i]).Id==view.SelectedId){index=i;break;}
    if(index<0&&!String.IsNullOrEmpty(view.SelectedId)){cpuPicker.Items.Add(new CpuReading{Id=view.SelectedId,Name="所选传感器暂不可用",Origin="等待重新连接",Kind="cpu"});index=cpuPicker.Items.Count-1;}
    if(cpuPicker.SelectedIndex!=index)cpuPicker.SelectedIndex=index;
   }finally{changing=false;}
   CpuReading pkg=t.CpuReadings.FirstOrDefault(x=>x.Id==t.PackageId),body=t.CpuReadings.FirstOrDefault(x=>x.Id==t.BodyId);
   bodyCard.Title=body!=null&&body.Name.StartsWith("CCD",StringComparison.OrdinalIgnoreCase)?"CPU 芯片（CCD1）":"CPU 本体";
   packageCard.Value=t.CpuPackage;packageCard.Detail=pkg==null?"等待 CPU 传感器":pkg.Name+" · "+pkg.Origin;
   bodyCard.Value=t.CpuBody;bodyCard.Detail=body==null?"未发现独立的 CPU 本体传感器":body.Name+" · "+body.Origin;
   gpuCard.Value=t.Gpu;gpuCard.Detail=t.GpuName;packageCard.Invalidate();bodyCard.Invalidate();gpuCard.Invalidate();
   chart.Snapshot=view;chart.Invalidate();status.Text=(view.Suspended||!view.DisplayOn?"息屏中，已暂停采集":view.Status)+"  ·  "+(settings.RefreshMs/1000.0).ToString("0.#")+" 秒刷新  ·  "+(view.SampledAt==default(DateTime)?"等待数据":"更新 "+view.SampledAt.ToLocalTime().ToString("HH:mm:ss"))+"  ·  关闭窗口后继续在托盘运行";
  }
  internal static void Preview(Worker worker,MonitorSnapshot snapshot,string path){using(DashboardForm form=new DashboardForm(worker,new Settings())){
   form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-30000,-30000);form.ApplySnapshot(snapshot);form.Show();Application.DoEvents();
   using(Bitmap b=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));b.Save(path);}form.AllowClose=true;form.Close();
  }}
 }
}
