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
 // Draw desktop content in 96-DPI logical coordinates directly onto the native pixel surface.
 // Pixel-unit fonts prevent Graphics.DpiY and the transform from scaling text twice.
 static class DesktopCanvas {
  internal static Font Font(float points,FontStyle style){return new Font("Segoe UI",points*96f/72f,style,GraphicsUnit.Pixel);}
  internal static GraphicsState Begin(Graphics g,int dpi){GraphicsState state=g.Save();g.PageUnit=GraphicsUnit.Pixel;float scale=dpi/96f;g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;return state;}
  internal static void Text(Graphics g,string text,Font font,Rectangle bounds,Color color,TextFormatFlags flags){
   using(Brush brush=new SolidBrush(color))using(StringFormat format=new StringFormat(StringFormat.GenericTypographic)){
    format.FormatFlags|=StringFormatFlags.NoWrap;format.Trimming=StringTrimming.EllipsisCharacter;format.LineAlignment=(flags&TextFormatFlags.VerticalCenter)!=0?StringAlignment.Center:StringAlignment.Near;
    g.DrawString(text,font,brush,bounds,format);
   }
  }
 }
 sealed class ReadingCard:Control {
  internal string Title,Detail="";internal double? Value;readonly Color accent;
  internal ReadingCard(string title,Color color){Title=title;accent=color;DoubleBuffered=true;BackColor=UiColors.Panel;Dock=DockStyle.Fill;Margin=new Padding(0,0,12,0);}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);PaintContent(e.Graphics,ClientSize,DeviceDpi);}
  internal void PaintContent(Graphics g,Size pixels,int dpi){GraphicsState state=DesktopCanvas.Begin(g,dpi);int width=(int)Math.Round(pixels.Width*96f/dpi);
   try{using(Font title=DesktopCanvas.Font(11,FontStyle.Bold))using(Font value=DesktopCanvas.Font(30,FontStyle.Bold))using(Font detail=DesktopCanvas.Font(8.5f,FontStyle.Regular)){
    DesktopCanvas.Text(g,Title,title,new Rectangle(16,12,width-32,24),accent,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
    DesktopCanvas.Text(g,(Value.HasValue?Value.Value.ToString("0.0",CultureInfo.InvariantCulture):"--")+" °C",value,new Rectangle(16,33,width-32,54),UiColors.Text,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
    DesktopCanvas.Text(g,Detail,detail,new Rectangle(16,91,width-30,22),UiColors.Muted,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
   }}finally{g.Restore(state);}
  }
 }

 sealed class CpuComparison {internal TemperatureSample[] Package,Ccd;internal AxisScale Scale;internal string CcdId;}
 sealed class HistoryChart:Control {
  internal MonitorSnapshot Snapshot;internal double MaxGapSeconds=2.5;internal DateTime PlotTime=DateTime.UtcNow;
  internal TemperatureSample HoverSample;Point mouse;bool hovering;
  internal HistoryChart(){DoubleBuffered=true;Dock=DockStyle.Fill;BackColor=UiColors.Panel;SetStyle(ControlStyles.ResizeRedraw,true);}
  internal static RectangleF PlotBox(Size pixels,int dpi,int row){float scale=dpi/96f,half=pixels.Height/scale/2;return new RectangleF(66*scale,(row*half+49)*scale,Math.Max(80,pixels.Width/scale-92)*scale,Math.Max(35,half-89)*scale);}
  internal RectangleF PlotBox(int row){return PlotBox(ClientSize,DeviceDpi,row);}
  internal static TemperatureSample FindSample(MonitorSnapshot view,DateTime target,double toleranceSeconds){
   if(view==null||view.RawHistory==null)return null;
   TemperatureSample nearest=view.RawHistory.OrderBy(s=>Math.Abs((s.At-target).TotalSeconds)).FirstOrDefault();
   return nearest!=null&&Math.Abs((nearest.At-target).TotalSeconds)<=Math.Max(toleranceSeconds,nearest.IntervalMs/2000.0)?nearest:null;
  }
  internal static double? Reading(TemperatureSample sample,string id){double? value;return sample.CpuReadings!=null&&id!=null&&sample.CpuReadings.TryGetValue(id,out value)?value:null;}
  void UpdateHover(){UpdateHover(ClientSize,DeviceDpi);}
  void UpdateHover(Size pixels,int dpi){
   HoverSample=null;if(!hovering||Snapshot==null)return;
   for(int row=0;row<2;row++){RectangleF box=PlotBox(pixels,dpi,row);if(!box.Contains(mouse))continue;
    DateTime target=PlotTime.AddSeconds(-TemperatureHistory.WindowSeconds*(1-(mouse.X-box.Left)/box.Width));
    TemperatureSample sample=FindSample(Snapshot,target,Math.Max(0.55,MaxGapSeconds/5));
    if(sample!=null&&sample.At>=PlotTime.AddSeconds(-TemperatureHistory.WindowSeconds)&&sample.At<=PlotTime)HoverSample=sample;
   }
  }
  internal void MoveHover(Point location,Size pixels,int dpi){mouse=location;hovering=true;UpdateHover(pixels,dpi);Invalidate();}
  protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);MoveHover(e.Location,ClientSize,DeviceDpi);}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hovering=false;HoverSample=null;Invalidate();}
  internal void UpdateSnapshot(MonitorSnapshot view){Snapshot=view;PlotTime=DateTime.UtcNow;UpdateHover();Invalidate();}
  internal static CpuComparison CompareCpu(MonitorSnapshot view,DateTime now){
   CpuReading ccd=view.Temperatures.CpuReadings.FirstOrDefault(r=>r.Name.StartsWith("CCD1",StringComparison.OrdinalIgnoreCase)&&r.Name.IndexOf("Tdie",StringComparison.OrdinalIgnoreCase)>=0);
   string packageId=view.Temperatures.PackageId,ccdId=ccd==null?"":ccd.Id;
   TemperatureSample[] raw=view.RawHistory??new TemperatureSample[0];
   TemperatureSample[] package=String.IsNullOrEmpty(packageId)?new TemperatureSample[0]:TemperatureHistory.Project(raw,packageId),die=String.IsNullOrEmpty(ccdId)?new TemperatureSample[0]:TemperatureHistory.Project(raw,ccdId);
   return new CpuComparison{Package=package,Ccd=die,CcdId=ccdId,Scale=ScreenImage.GetScale(package.Concat(die).ToArray(),now,true)};
  }
  static void Legend(Graphics g,int x,int y,string text,Color color,Font font){using(Pen line=new Pen(color,3))g.DrawLine(line,x,y+11,x+16,y+11);DesktopCanvas.Text(g,text,font,new Rectangle(x+21,y,150,23),color,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);}
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);PaintContent(e.Graphics,ClientSize,DeviceDpi);}
  internal void PaintContent(Graphics g,Size pixels,int dpi){if(Snapshot==null)return;GraphicsState state=DesktopCanvas.Begin(g,dpi);float scale=dpi/96f;int width=(int)Math.Round(pixels.Width/scale),height=(int)Math.Round(pixels.Height/scale);Point pointer=new Point((int)(mouse.X/scale),(int)(mouse.Y/scale));
   try{using(Font title=DesktopCanvas.Font(11,FontStyle.Bold))using(Font axis=DesktopCanvas.Font(9,FontStyle.Regular))using(Brush muted=new SolidBrush(UiColors.Muted)){
    int half=height/2;for(int row=0;row<2;row++){
     bool cpu=row==0;int y=row*half;Color color=cpu?UiColors.Cpu:UiColors.Gpu;
     RectangleF physicalBox=PlotBox(pixels,dpi,row);RectangleF box=new RectangleF(physicalBox.X/scale,physicalBox.Y/scale,physicalBox.Width/scale,physicalBox.Height/scale);
     DateTime now=PlotTime;
     if(cpu){
      CpuComparison comparison=CompareCpu(Snapshot,now);
      DesktopCanvas.Text(g,"CPU 温度对比",title,new Rectangle(18,y+12,width-360,25),UiColors.Text,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
      Legend(g,width-350,y+12,"封装 "+Format(Snapshot.Temperatures.CpuPackage),UiColors.Cpu,axis);Legend(g,width-175,y+12,"CCD1 "+Format(Snapshot.Temperatures.ValueFor(comparison.CcdId)),UiColors.Body,axis);
      ScreenImage.DrawChart(g,comparison.Package,now,MaxGapSeconds,true,UiColors.Cpu,box,axis,muted,comparison.Scale);
      ScreenImage.DrawSeries(g,comparison.Ccd,now,MaxGapSeconds,true,UiColors.Body,box,comparison.Scale);
     }else{
      DesktopCanvas.Text(g,"GPU · "+Snapshot.Temperatures.GpuName,title,new Rectangle(18,y+12,width-36,25),color,TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
      ScreenImage.DrawChart(g,Snapshot.History,now,MaxGapSeconds,false,color,box,axis,muted);
     }
     if(HoverSample!=null){float x=box.Right-(float)((PlotTime-HoverSample.At).TotalSeconds/TemperatureHistory.WindowSeconds*box.Width);using(Pen cross=new Pen(Color.FromArgb(140,UiColors.Muted))){cross.DashStyle=DashStyle.Dash;g.DrawLine(cross,x,box.Top,x,box.Bottom);}}
    }
    if(HoverSample!=null){
     CpuComparison comparison=CompareCpu(Snapshot,PlotTime);int tipWidth=230,tipHeight=112,x=Math.Max(4,Math.Min(width-tipWidth-4,pointer.X+16)),y=Math.Max(4,Math.Min(height-tipHeight-4,pointer.Y+16));
     Rectangle tip=new Rectangle(x,y,tipWidth,tipHeight);using(Brush bg=new SolidBrush(Color.FromArgb(28,38,52)))g.FillRectangle(bg,tip);using(Pen edge=new Pen(UiColors.Muted))g.DrawRectangle(edge,tip);
     string[] labels={HoverSample.At.ToLocalTime().ToString("HH:mm:ss")+" · 实际采样","CPU 封装   "+Format(Reading(HoverSample,Snapshot.Temperatures.PackageId)),"CPU CCD1   "+Format(Reading(HoverSample,comparison.CcdId)),"GPU 核心   "+Format(HoverSample.Gpu)};
     Color[] colors={UiColors.Text,UiColors.Cpu,UiColors.Body,UiColors.Gpu};for(int i=0;i<labels.Length;i++)DesktopCanvas.Text(g,labels[i],axis,new Rectangle(x+10,y+7+i*25,tipWidth-20,24),colors[i],TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
    }
   }}finally{g.Restore(state);}
  }
  static string Format(double? value){return value.HasValue?value.Value.ToString("0.0",CultureInfo.InvariantCulture)+" °C":"--";}
 }
 sealed class DpiPicker:ComboBox {
  internal int LogicalDropDownWidth=100;internal string EmptyText="";
  internal DpiPicker(){DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=22;}
  void UpdateDpiMetrics(){ItemHeight=LogicalToDeviceUnits(22);DropDownWidth=LogicalToDeviceUnits(LogicalDropDownWidth);}
  protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);UpdateDpiMetrics();}
  protected override void OnDpiChangedAfterParent(EventArgs e){base.OnDpiChangedAfterParent(e);UpdateDpiMetrics();}
  protected override void OnDrawItem(DrawItemEventArgs e){
   using(Brush bg=new SolidBrush((e.State&DrawItemState.Selected)!=0?Color.FromArgb(30,61,78):UiColors.Panel))e.Graphics.FillRectangle(bg,e.Bounds);
   string text=e.Index>=0&&e.Index<Items.Count?Items[e.Index].ToString():EmptyText;
   TextRenderer.DrawText(e.Graphics,text,Font,e.Bounds,UiColors.Text,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);base.OnDrawItem(e);
  }
 }
 sealed class StartupCheckBox:CheckBox {
  internal StartupCheckBox(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
  protected override void OnPaint(PaintEventArgs e){
   int size=LogicalToDeviceUnits(16),y=(Height-size)/2;Rectangle box=new Rectangle(0,y,size-1,size-1);Color color=Enabled?UiColors.Cpu:UiColors.Muted;
   using(Brush bg=new SolidBrush(UiColors.Panel))e.Graphics.FillRectangle(bg,box);using(Pen edge=new Pen(UiColors.Muted))e.Graphics.DrawRectangle(edge,box);
   using(Pen mark=new Pen(color,Math.Max(1.5f,DeviceDpi/96f*2))){if(CheckState==CheckState.Checked)e.Graphics.DrawLines(mark,new[]{new Point(LogicalToDeviceUnits(3),y+LogicalToDeviceUnits(8)),new Point(LogicalToDeviceUnits(6),y+LogicalToDeviceUnits(12)),new Point(LogicalToDeviceUnits(13),y+LogicalToDeviceUnits(4))});else if(CheckState==CheckState.Indeterminate)e.Graphics.DrawLine(mark,LogicalToDeviceUnits(4),y+size/2,size-LogicalToDeviceUnits(4),y+size/2);}
   int left=LogicalToDeviceUnits(24);TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(left,0,Width-left,Height),Enabled?UiColors.Text:UiColors.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
   if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(left,0,Width-left-1,Height-1),UiColors.Muted,UiColors.Background);
  }
 }
 sealed class DashboardForm:Form {
  readonly Button resetButton;
  readonly Worker worker;readonly Settings settings;readonly StartupController startup;readonly CheckBox startupCheck;readonly Label startupStatus;readonly ComboBox cpuPicker,samplePicker,renderPicker;readonly ReadingCard packageCard,bodyCard,gpuCard;readonly HistoryChart chart;readonly Label status;
  bool changing;string optionsKey="";internal bool AllowClose;
  internal DashboardForm(Worker w,Settings c,StartupController startupController=null){
   SuspendLayout();c.Normalize();worker=w;settings=c;startup=startupController??StartupController.Preview();Text="PrimeTempLite 0.5.3 · 温度监控";ClientSize=new Size(960,842);MinimumSize=new Size(800,752);StartPosition=FormStartPosition.CenterScreen;BackColor=UiColors.Background;ForeColor=UiColors.Text;Font=new Font("Segoe UI",9);AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
   TableLayoutPanel root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24,18,12,14),ColumnCount=1,RowCount=7,BackColor=UiColors.Background};
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,64));root.RowStyles.Add(new RowStyle(SizeType.Absolute,122));root.RowStyles.Add(new RowStyle(SizeType.Absolute,65));root.RowStyles.Add(new RowStyle(SizeType.Absolute,44));root.RowStyles.Add(new RowStyle(SizeType.Absolute,52));root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,32));Controls.Add(root);
   Panel header=new Panel{Dock=DockStyle.Fill};header.Controls.Add(new Label{Text="PrimeTempLite",Font=new Font("Segoe UI",22,FontStyle.Bold),AutoSize=true,Location=new Point(0,0),ForeColor=UiColors.Text});header.Controls.Add(new Label{Text="实时温度  /  最近 5 分钟  /  纵轴自动缩放",AutoSize=true,Location=new Point(2,40),ForeColor=UiColors.Muted});root.Controls.Add(header,0,0);
   TableLayoutPanel cards=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};for(int i=0;i<3;i++)cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
   packageCard=new ReadingCard("CPU 封装",UiColors.Cpu);bodyCard=new ReadingCard("CPU 本体",UiColors.Body);gpuCard=new ReadingCard("GPU 核心",UiColors.Gpu);cards.Controls.Add(packageCard,0,0);cards.Controls.Add(bodyCard,1,0);cards.Controls.Add(gpuCard,2,0);root.Controls.Add(cards,0,1);
   TableLayoutPanel selectRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Padding=new Padding(0,16,12,10),Margin=Padding.Empty};selectRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,220));selectRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   selectRow.Controls.Add(new Label{Text="水冷屏 CPU 温度来源",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=UiColors.Muted},0,0);
   cpuPicker=new DpiPicker{LogicalDropDownWidth=720,EmptyText="等待 CPU 传感器",Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=UiColors.Panel,ForeColor=UiColors.Text,DropDownWidth=720,AccessibleName="CPU 温度来源"};selectRow.Controls.Add(cpuPicker,1,0);root.Controls.Add(selectRow,0,2);
   cpuPicker.SelectedIndexChanged+=delegate{if(changing)return;CpuReading r=cpuPicker.SelectedItem as CpuReading;if(r!=null&&!String.IsNullOrEmpty(r.Id)){try{worker.SelectCpu(r.Id);RefreshData();}catch(Exception e){MessageBox.Show(this,e.Message,"保存温度来源失败");}}};
   TableLayoutPanel intervals=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=1,Margin=Padding.Empty,Padding=new Padding(0,0,12,8)};
   intervals.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,84));intervals.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));intervals.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));intervals.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));intervals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   intervals.Controls.Add(new Label{Text="采样间隔",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=UiColors.Muted},0,0);
   samplePicker=IntervalPicker("采样间隔",c.SampleMs);intervals.Controls.Add(samplePicker,1,0);
   intervals.Controls.Add(new Label{Text="渲染间隔",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=UiColors.Muted},2,0);
   renderPicker=IntervalPicker("渲染间隔",c.RenderMs);intervals.Controls.Add(renderPicker,3,0);
   intervals.Controls.Add(new Label{Text="悬停曲线查看同一时刻的三路温度",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleRight,ForeColor=UiColors.Muted,AutoEllipsis=true},4,0);root.Controls.Add(intervals,0,3);
   samplePicker.SelectedIndexChanged+=IntervalChanged;renderPicker.SelectedIndexChanged+=IntervalChanged;
   TableLayoutPanel startupRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=2,Margin=Padding.Empty,Padding=new Padding(0,0,12,6)};startupRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,220));startupRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));startupRow.RowStyles.Add(new RowStyle(SizeType.Percent,50));startupRow.RowStyles.Add(new RowStyle(SizeType.Percent,50));
   startupRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,136));
   resetButton=new Button{Text="重置水冷屏",Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,ForeColor=UiColors.Text,BackColor=UiColors.Panel,Margin=new Padding(6,4,0,4)};
   resetButton.FlatAppearance.BorderColor=UiColors.Muted;
   resetButton.Click+=delegate{worker.RequestReset();UpdateReset();};
   startupRow.Controls.Add(resetButton,2,0);startupRow.SetRowSpan(resetButton,2);
   startupCheck=new StartupCheckBox{Text="登录时自动启动",AutoCheck=false,ThreeState=true,Dock=DockStyle.Fill,AccessibleName="登录时自动启动",ForeColor=UiColors.Text,Margin=Padding.Empty};startupRow.Controls.Add(startupCheck,0,0);startupRow.SetRowSpan(startupCheck,2);
   startupStatus=new Label{Dock=DockStyle.Fill,ForeColor=UiColors.Muted,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=Padding.Empty};startupRow.Controls.Add(startupStatus,1,0);
   startupRow.Controls.Add(new Label{Text="启用会备份并停用 InfoHub 自启；关闭后本程序继续运行",Dock=DockStyle.Fill,ForeColor=UiColors.Muted,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=Padding.Empty},1,1);root.Controls.Add(startupRow,0,4);
   startupCheck.Click+=async delegate{await startup.ToggleAsync();};startup.Changed+=StartupChanged;StartupChanged(this,EventArgs.Empty);
   chart=new HistoryChart{Margin=new Padding(0,0,12,0),MaxGapSeconds=Math.Max(2.5,c.SampleMs/1000.0*2.5)};root.Controls.Add(chart,0,5);
   status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=UiColors.Muted,AutoEllipsis=true};root.Controls.Add(status,0,6);
   DpiChanged+=delegate{chart.HoverSample=null;chart.Invalidate();packageCard.Invalidate();bodyCard.Invalidate();gpuCard.Invalidate();};
   FormClosing+=delegate(object sender,FormClosingEventArgs e){if(!AllowClose&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
   ResumeLayout(true);
  }
  internal void UpdateReset(){resetButton.Text=worker.ResetLabel;resetButton.Enabled=worker.CanReset;}
  void StartupChanged(object sender,EventArgs e){startupCheck.Enabled=startup.CanChange&&!startup.Busy;startupCheck.CheckState=startup.State.Known?(startup.State.Enabled?CheckState.Checked:CheckState.Unchecked):CheckState.Indeterminate;startupStatus.Text=startup.Message;}
  protected override void Dispose(bool disposing){if(disposing&&startup!=null)startup.Changed-=StartupChanged;base.Dispose(disposing);}
  static ComboBox IntervalPicker(string name,int ms){ComboBox picker=new DpiPicker{Font=new Font("Segoe UI",9),Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=UiColors.Panel,ForeColor=UiColors.Text,AccessibleName=name};foreach(int seconds in new[]{1,2,5,10})picker.Items.Add(seconds+" 秒");picker.SelectedIndex=Array.IndexOf(new[]{1000,2000,5000,10000},ms);return picker;}
  void IntervalChanged(object sender,EventArgs e){if(changing||samplePicker.SelectedIndex<0||renderPicker.SelectedIndex<0)return;int[] values={1000,2000,5000,10000};try{worker.SetIntervals(values[samplePicker.SelectedIndex],values[renderPicker.SelectedIndex]);RefreshData();}catch(Exception ex){MessageBox.Show(this,ex.Message,"保存间隔失败");}}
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
   bodyCard.Value=t.CpuBody;bodyCard.Detail=body==null?"未发现独立的 CPU 内部 Tdie/CCD 传感器":body.Name+" · "+body.Origin;
   gpuCard.Value=t.Gpu;gpuCard.Detail=t.GpuName;packageCard.Invalidate();bodyCard.Invalidate();gpuCard.Invalidate();
   chart.MaxGapSeconds=Math.Max(2.5,settings.SampleMs/1000.0*2.5);chart.UpdateSnapshot(view);status.Text=(view.Suspended||!view.DisplayOn?"息屏中，已暂停采集":view.Status)+"  ·  "+(settings.SampleMs/1000).ToString()+" 秒采样 / "+(settings.RenderMs/1000).ToString()+" 秒渲染  ·  "+(view.SampledAt==default(DateTime)?"等待数据":"更新 "+view.SampledAt.ToLocalTime().ToString("HH:mm:ss"))+"  ·  关闭窗口后继续在托盘运行";
  }
  internal static void Preview(Worker worker,MonitorSnapshot snapshot,string path){using(DashboardForm form=new DashboardForm(worker,new Settings())){
   form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-30000,-30000);form.ApplySnapshot(snapshot);form.Show();Application.DoEvents();
   using(Bitmap b=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));b.Save(path);}form.AllowClose=true;form.Close();
  }}
 }
}
