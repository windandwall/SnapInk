using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Globalization;
using System.Linq;
using System.Windows.Threading;
using D=System.Drawing;
using F=System.Windows.Forms;
using Path=System.IO.Path;


partial class Editor:Window {
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
 [DllImport("user32.dll")]static extern int GetSystemMetrics(int n);
 [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int value,int size);
 static Brush B(string hex){return App.B(hex);}
 static readonly Brush Orange=B("#F19B77"), Cream=B("#F9F4EC"),Coal=B("#262422");
 static string[] colors={"#FF514B","#FFB02C","#50DF91","#52BBFF","#BC8CFF","#FFFFFF","#202020"};
 enum Mode{Move,Pen,Arrow,Box,Text}
 Mode tool=Mode.Move;
 int color=0,size=1;
 double scale=1;
 int sw,sh,ox,oy;
 Canvas scene=new Canvas(),surface=new Canvas();
 Border bar,hint,badge;
 TextBlock badgeText;
 TextBox input;
 Point inputAt;
 Rect region=Rect.Empty,initial;
 Point start;
 int drag; // 1 new, 2 move, 3 annotation, 4 resize
 int edges;
 List<Point> points;
 BitmapSource source;
 System.Windows.Shapes.Path mask=new System.Windows.Shapes.Path{Fill=B("#780B0B0A")};
 Rectangle outline=new Rectangle{Stroke=Orange,Visibility=Visibility.Hidden};
 List<Rectangle> grips=new List<Rectangle>();
 List<Drawing> shapes=new List<Drawing>(),redo=new List<Drawing>();
 DrawingGroup layer=new DrawingGroup();
 Drawing live;
 bool saving;
 Dictionary<Mode,Border> buttons=new Dictionary<Mode,Border>();
 Border undo,again,ink,widthBtn;
 Image view;
 static BitmapSource Screen(int x,int y,int w,int h){
  using(var bmp=new D.Bitmap(w,h,D.Imaging.PixelFormat.Format32bppRgb)){
   using(var g=D.Graphics.FromImage(bmp))g.CopyFromScreen(x,y,0,0,bmp.Size,D.CopyPixelOperation.SourceCopy);
   var bits=bmp.LockBits(new D.Rectangle(0,0,w,h),D.Imaging.ImageLockMode.ReadOnly,bmp.PixelFormat);
   try{var img=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,bits.Scan0,bits.Stride*h,bits.Stride);img.Freeze();return img;}
   finally{bmp.UnlockBits(bits);}
  }
 }
 public Editor():this(null){}
 Editor(BitmapSource fixture){
  WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;
  Title="拾帧 · 区域截图";Background=Coal;FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
  if(fixture==null){
   ox=GetSystemMetrics(76);oy=GetSystemMetrics(77);sw=GetSystemMetrics(78);sh=GetSystemMetrics(79);
   source=Screen(ox,oy,sw,sh);
  }else{source=fixture;sw=source.PixelWidth;sh=source.PixelHeight;}
  Left=0;Top=0;Width=sw;Height=sh;
  scene.Width=sw;scene.Height=sh;scene.HorizontalAlignment=HorizontalAlignment.Left;scene.VerticalAlignment=VerticalAlignment.Top;
  Content=new Grid{Children={scene}};
  view=new Image{Source=source,Width=sw,Height=sh,Stretch=Stretch.Fill,IsHitTestVisible=false};
  RenderOptions.SetBitmapScalingMode(view,BitmapScalingMode.NearestNeighbor);scene.Children.Add(view);
  surface.Width=sw;surface.Height=sh;surface.Background=Brushes.Transparent;surface.Cursor=Cursors.Cross;
  scene.Children.Add(surface);
  surface.Children.Add(mask);
  var overlay=new InkPanel(layer){Width=sw,Height=sh,IsHitTestVisible=false};
  surface.Children.Add(overlay);surface.Children.Add(outline);
  for(int i=0;i<8;i++){
   var r=new Rectangle{Fill=Cream,Stroke=Orange,Visibility=Visibility.Hidden};surface.Children.Add(r);grips.Add(r);
  }
  hint=TagBox(App.Fast?"拖动框选即保存    ·    按住 Shift 标注    ·    Esc 取消":"拖动框选    ·    Ctrl + A 全屏    ·    Esc 取消");
  badge=TagBox("");badgeText=(TextBlock)badge.Child;badgeText.FontFamily=new FontFamily("Cascadia Mono");
  Toolbar();UpdateScale(1);
  surface.MouseLeftButtonDown+=Down;surface.MouseMove+=MoveMouse;surface.MouseLeftButtonUp+=Up;
  surface.MouseRightButtonDown+=delegate{if(input!=null){FinishText(false);return;}if(region.IsEmpty){Close();return;}ClearRegion();};
  PreviewKeyDown+=Keys;
  if(fixture==null){
   SourceInitialized+=delegate{
    var hwnd=new WindowInteropHelper(this).Handle;int v=1;DwmSetWindowAttribute(hwnd,33,ref v,4);
    SetWindowPos(hwnd,new IntPtr(-1),ox,oy,sw,sh,0x0040);
    UpdateScale(GetDpiForWindow(hwnd)/96.0);
   };
   Loaded+=delegate{
    var hwnd=new WindowInteropHelper(this).Handle;SetWindowPos(hwnd,new IntPtr(-1),ox,oy,sw,sh,0x0040);
    UpdateScale(PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11);
    Activate();Focus();
   };
  }
 }
 class InkPanel:FrameworkElement {
  DrawingGroup data;
  public InkPanel(DrawingGroup d){data=d;}
  protected override void OnRender(DrawingContext c){c.DrawDrawing(data);}
 }
 void UpdateScale(double s){
  scale=s;
  scene.RenderTransform=new ScaleTransform(1/s,1/s);
  outline.StrokeThickness=Math.Max(1,Math.Round(s*1.5));
  foreach(Rectangle grip in grips){grip.Width=grip.Height=8*s;grip.StrokeThickness=s;}
  foreach(Border b in new[]{hint,badge,bar})b.LayoutTransform=new ScaleTransform(s,s);
  Rect monitor=MonitorRect(new Point(F.Cursor.Position.X-ox,F.Cursor.Position.Y-oy));
  hint.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
  Put(hint,monitor.Left+(monitor.Width-hint.DesiredSize.Width)/2,monitor.Top+36*s);
  RenderRegion();
 }
 Rect MonitorRect(Point p){
  var bounds=F.Screen.FromPoint(new D.Point((int)p.X+ox,(int)p.Y+oy)).Bounds;
  Rect r=new Rect(bounds.X-ox,bounds.Y-oy,bounds.Width,bounds.Height);
  r.Intersect(new Rect(0,0,sw,sh));return r.IsEmpty?new Rect(0,0,sw,sh):r;
 }
 static void Put(UIElement e,double x,double y){Canvas.SetLeft(e,Math.Round(x));Canvas.SetTop(e,Math.Round(y));}
 static double Clamp(double x,double low,double high){return Math.Max(low,Math.Min(high,x));}
 Border TagBox(string t){
  var b=new Border{CornerRadius=new CornerRadius(7),Background=Coal,BorderBrush=B("#635951"),BorderThickness=new Thickness(1),Padding=new Thickness(12,6,12,6),IsHitTestVisible=false,Child=new TextBlock{Text=t,Foreground=Cream,FontSize=13}};
  scene.Children.Add(b);return b;
 }
 StackPanel strip;
 Border ActionButton(string tip,string glyph,Action action){
  Border b=new Border{CornerRadius=new CornerRadius(6),Width=34,Height=34,ToolTip=tip,Cursor=Cursors.Hand,Background=Brushes.Transparent,Child=new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=17,Foreground=Cream,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
  ToolTipService.SetInitialShowDelay(b,200);
  b.MouseEnter+=delegate{if(b.Background==Brushes.Transparent)b.Background=B("#4A4540");};
  b.MouseLeave+=delegate{if(b.Background!=Orange)b.Background=Brushes.Transparent;};
  b.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){e.Handled=true;FinishText(true);action();};
  strip.Children.Add(b);return b;
 }
 void Sep(){strip.Children.Add(new Border{Width=1,Height=20,Margin=new Thickness(5,0,5,0),Background=B("#504B45")});}
 void Tool(Mode m,string tip,string glyph){
  var b=ActionButton(tip,glyph,delegate{Select(m);});buttons.Add(m,b);
  if(m==Mode.Box)b.Child=new Rectangle{Width=17,Height=13,Stroke=Cream,StrokeThickness=1.5,RadiusX=1,RadiusY=1};
  if(m==Mode.Text||m==Mode.Arrow){
   var label=(TextBlock)b.Child;label.FontFamily=new FontFamily("Segoe UI Symbol");label.FontSize=21;
  }
 }
 void Toolbar(){
  strip=new StackPanel{Orientation=Orientation.Horizontal};
  bar=new Border{CornerRadius=new CornerRadius(10),Padding=new Thickness(6),BorderBrush=B("#635951"),BorderThickness=new Thickness(1),Background=Coal,Child=strip,Visibility=Visibility.Hidden};
  scene.Children.Add(bar);
  Tool(Mode.Move,"移动选区  V","\uE7C2");Tool(Mode.Pen,"画笔  P","\uE70F");Tool(Mode.Arrow,"箭头  A","↗");Tool(Mode.Box,"矩形  R","");Tool(Mode.Text,"文字  T · 单击输入，Shift + Enter 换行","T");
  Sep();
  ink=ActionButton("颜色 · 点击展开","",Palette);ink.Child=new Ellipse{Fill=B(colors[color]),Width=17,Height=17,Stroke=Cream,StrokeThickness=1};
  widthBtn=ActionButton("线宽 / 字号 · 点击切换小、中、大","",delegate{size=(size+1)%3;SizeIcon();});SizeIcon();
  Sep();
  undo=ActionButton("撤销  Ctrl + Z","\uE7A7",Undo);again=ActionButton("重做  Ctrl + Y","\uE7A6",Redo);
  Sep();ActionButton("取消  Esc","\uE8BB",Close);
  var save=ActionButton("保存  Enter","\uE73E",Save);
  save.Background=Orange;((TextBlock)save.Child).Foreground=Coal;save.Margin=new Thickness(3,0,0,0);
  Select(Mode.Move);Redraw();
 }
 void Palette(){
  var menu=new System.Windows.Controls.Primitives.Popup{AllowsTransparency=true,StaysOpen=false,PlacementTarget=ink,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
  var panel=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(5)};
  foreach(string code in colors){
   var dot=new Ellipse{Fill=B(code),Stroke=Cream,StrokeThickness=code==colors[color]?2:0.5,Width=21,Height=21,Margin=new Thickness(5),Cursor=Cursors.Hand};
   dot.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){e.Handled=true;color=Array.IndexOf(colors,code);((Ellipse)ink.Child).Fill=B(code);menu.IsOpen=false;};
   panel.Children.Add(dot);
  }
  menu.Child=new Border{Background=Coal,BorderBrush=B("#635951"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(7),Child=panel};menu.IsOpen=true;
 }
 void SizeIcon(){double d=6+size*4;widthBtn.Child=new Ellipse{Fill=Cream,Width=d,Height=d};widthBtn.ToolTip="粗细 / 字号："+new[]{"小","中","大"}[size]+" · 点击切换";}
 void Select(Mode m){
  tool=m;foreach(var kv in buttons){
   kv.Value.Background=kv.Key==m?Orange:Brushes.Transparent;
   var label=kv.Value.Child as TextBlock;
   if(label!=null)label.Foreground=kv.Key==m?Coal:Cream;
   else ((Rectangle)kv.Value.Child).Stroke=kv.Key==m?Coal:Cream;
  }
 }
 void RenderRegion(){
  bool has=!region.IsEmpty;
  var outer=new RectangleGeometry(new Rect(0,0,sw,sh));
  mask.Data=has?(Geometry)new CombinedGeometry(GeometryCombineMode.Exclude,outer,new RectangleGeometry(region)):outer;
  hint.Visibility=has?Visibility.Hidden:Visibility.Visible;
  bar.Visibility=has&&drag==0?Visibility.Visible:Visibility.Hidden;
  badge.Visibility=outline.Visibility=has?Visibility.Visible:Visibility.Hidden;
  foreach(var r in grips)r.Visibility=has&&drag==0?Visibility.Visible:Visibility.Hidden;
  if(!has)return;
  double x=region.Left,y=region.Top,w=region.Width,h=region.Height;
  double border=outline.StrokeThickness;Put(outline,x-border,y-border);outline.Width=w+2*border;outline.Height=h+2*border;
  int index=0;
  for(int j=0;j<=2;j++)for(int i=0;i<=2;i++)if(j!=1||i!=1)Put(grips[index++],x+i*w/2-4*scale,y+j*h/2-4*scale);
  badgeText.Text=((int)w)+" × "+((int)h);
  badge.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
  var mon=MonitorRect(new Point(x+Math.Max(0,w-1),y+Math.Max(0,h-1)));
  var leftMon=MonitorRect(new Point(x,y));
  double by=y-badge.DesiredSize.Height-9*scale;
  if(by<leftMon.Top)by=y+9*scale;
  Put(badge,Clamp(x,leftMon.Left,leftMon.Right-badge.DesiredSize.Width),Math.Min(sh-badge.DesiredSize.Height,by));
  if(drag==0){
   bar.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
   double bw=bar.DesiredSize.Width,bh=bar.DesiredSize.Height,gap=12*scale;
   double top=y+h+gap;
   if(top+bh>mon.Bottom)top=y-bh-gap>=mon.Top?y-bh-gap:y+h-bh-gap;
   Put(bar,Clamp(x+w-bw,mon.Left+4,mon.Right-bw-4),Clamp(top,mon.Top+4,mon.Bottom-bh-4));
   if(Math.Abs(Canvas.GetTop(bar)-Canvas.GetTop(badge))<bh&&Canvas.GetLeft(bar)<x+badge.DesiredSize.Width)badge.Visibility=Visibility.Hidden;
  }
  layer.ClipGeometry=new RectangleGeometry(region);
 }

 void ClearRegion(){
  FinishText(false);drag=0;surface.ReleaseMouseCapture();region=Rect.Empty;shapes.Clear();redo.Clear();live=null;Select(Mode.Move);Redraw();RenderRegion();
 }
 Point CursorAt(MouseEventArgs e){Point p=e.GetPosition(surface);return new Point(Clamp(Math.Round(p.X),0,sw),Clamp(Math.Round(p.Y),0,sh));}
 int Edges(Point p){
  if(region.IsEmpty)return 0;
  double d=6*scale;
  if(p.X<region.Left-d||p.X>region.Right+d||p.Y<region.Top-d||p.Y>region.Bottom+d)return 0;
  return (Math.Abs(p.X-region.Left)<=d?1:Math.Abs(p.X-region.Right)<=d?2:0)|(Math.Abs(p.Y-region.Top)<=d?4:Math.Abs(p.Y-region.Bottom)<=d?8:0);
 }
 void Down(object sender,MouseButtonEventArgs e){
  if(saving||drag!=0)return;
  Point p=CursorAt(e);
  if(input!=null){FinishText(true);return;}
  Focus();start=p;initial=region;edges=Edges(p);
  if(!region.IsEmpty&&region.Contains(p)&&e.ClickCount>=2){Save();return;}
  if(region.IsEmpty)drag=1;
  else if(edges!=0)drag=4;
  else if(!region.Contains(p)){ClearRegion();drag=1;}
  else if(tool==Mode.Text){StartText(p);return;}
  else if(tool==Mode.Move)drag=2;
  else {drag=3;points=new List<Point>{p};}
  surface.CaptureMouse();RenderRegion();
 }
 void MoveMouse(object s,MouseEventArgs e){
  Point p=CursorAt(e);
  if(drag==0){
   int n=Edges(p);
   surface.Cursor=n==5||n==10?Cursors.SizeNWSE:n==6||n==9?Cursors.SizeNESW:n>=4?Cursors.SizeNS:n>0?Cursors.SizeWE:region.Contains(p)&&tool==Mode.Move?Cursors.SizeAll:region.Contains(p)&&tool==Mode.Text?Cursors.IBeam:Cursors.Cross;
   return;
  }
  Adjust(p);
 }
 void Adjust(Point p){
  if(drag==3){
   if(tool==Mode.Pen&&(p-points[points.Count-1]).Length>=1)points.Add(p);
   live=Make(tool,start,p,points);Redraw();return;
  }
  if(drag==1)region=new Rect(start,p);
  if(drag==2){
   double x=Clamp(initial.X+p.X-start.X,0,sw-initial.Width),y=Clamp(initial.Y+p.Y-start.Y,0,sh-initial.Height);
   region=new Rect(x,y,initial.Width,initial.Height);
  }
  if(drag==4){
   double l=(edges&1)!=0?Math.Min(initial.Right-2,p.X):initial.Left,r=(edges&2)!=0?Math.Max(initial.Left+2,p.X):initial.Right;
   double t=(edges&4)!=0?Math.Min(initial.Bottom-2,p.Y):initial.Top,b=(edges&8)!=0?Math.Max(initial.Top+2,p.Y):initial.Bottom;
   region=new Rect(l,t,r-l,b-t);
  }
  RenderRegion();
 }
 void Up(object s,MouseButtonEventArgs e){
  if(drag==0)return;
  Adjust(CursorAt(e));int kind=drag;drag=0;surface.ReleaseMouseCapture();
  if(kind==1&&(region.Width<2||region.Height<2)){ClearRegion();return;}
  if(kind==3&&live!=null){shapes.Add(live);redo.Clear();live=null;Redraw();}
  RenderRegion();
  if(kind==1&&App.Fast&&(Keyboard.Modifiers&ModifierKeys.Shift)==0)Save();
 }
 void Redraw(){
  using(var dc=layer.Open()){foreach(var d in shapes)dc.DrawDrawing(d);if(live!=null)dc.DrawDrawing(live);}
  undo.Opacity=shapes.Count==0?.35:1;again.Opacity=redo.Count==0?.35:1;
 }
 void Undo(){if(shapes.Count==0)return;redo.Add(shapes.Last());shapes.RemoveAt(shapes.Count-1);Redraw();}
 void Redo(){if(redo.Count==0)return;shapes.Add(redo.Last());redo.RemoveAt(redo.Count-1);Redraw();}
 Drawing Make(Mode m,Point a,Point b,List<Point> pts){
  Brush c=B(colors[color]);double w=scale*new[]{2,4,7}[size];
  var pen=new Pen(c,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
  var d=new DrawingGroup();
  using(var dc=d.Open()){
   if(m==Mode.Box){if((a-b).Length<2)return null;dc.DrawRectangle(null,pen,new Rect(a,b));}
   if(m==Mode.Pen){
    if(pts.Count<2)dc.DrawEllipse(c,null,a,w/2,w/2);
    else{var g=new StreamGeometry();using(var ctx=g.Open()){ctx.BeginFigure(a,false,false);ctx.PolyLineTo(pts,true,true);}g.Freeze();dc.DrawGeometry(null,pen,g);}
   }
   if(m==Mode.Arrow){
    Vector dir=b-a;if(dir.Length<3)return null;double len=Math.Min(dir.Length*.65,w*3.7+6*scale);dir.Normalize();
    Vector perp=new Vector(-dir.Y,dir.X)*(len*.41);
    Point tail=b-dir*len,notch=b-dir*(len*.74);
    dc.DrawLine(pen,a,notch);
    var g=new StreamGeometry();
    using(var ctx=g.Open()){ctx.BeginFigure(b,true,true);ctx.LineTo(tail+perp,true,false);ctx.LineTo(notch,true,false);ctx.LineTo(tail-perp,true,false);}
    g.Freeze();dc.DrawGeometry(c,null,g);
   }
  }
  d.Freeze();return d;
 }
 double FontPx{get{return new[]{17,24,34}[size]*scale;}}
 static readonly FontFamily TextFont=new FontFamily("Microsoft YaHei UI");
 void StartText(Point p){
  inputAt=new Point(Math.Max(region.Left,Math.Min(p.X,region.Right-FontPx*2)),Math.Max(region.Top,Math.Min(p.Y,region.Bottom-FontPx*1.6)));
  input=new TextBox{FontFamily=TextFont,FontWeight=FontWeights.Bold,FontSize=FontPx,Foreground=B(colors[color]),CaretBrush=Cream,Background=B("#77000000"),BorderBrush=Orange,BorderThickness=new Thickness(1),Padding=new Thickness(1),MinWidth=Math.Min(110*scale,region.Right-inputAt.X),MaxWidth=Math.Max(10,region.Right-inputAt.X+6),MaxHeight=Math.Max(FontPx*1.6,region.Bottom-inputAt.Y),AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  scene.Children.Add(input);Put(input,inputAt.X-3,inputAt.Y-2);input.Focus();Keyboard.Focus(input);
 }
 Drawing Letter(string value,Point p){
  var t=new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(TextFont,FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),FontPx,B(colors[color]),1.0);
  t.MaxTextWidth=Math.Max(FontPx,region.Right-p.X);
  var d=new DrawingGroup();
  using(var dc=d.Open()){
   var glyph=t.BuildGeometry(p);
   dc.DrawGeometry(null,new Pen(B(color==6?"#90FFFFFF":"#70000000"),Math.Max(2,scale*2)){LineJoin=PenLineJoin.Round},glyph);
   dc.DrawText(t,p);
  }
  d.Freeze();return d;
 }
 void FinishText(bool commit){
  if(input==null)return;
  string str=input.Text;scene.Children.Remove(input);input=null;Focus();
  if(commit&&!String.IsNullOrWhiteSpace(str)){shapes.Add(Letter(str,inputAt));redo.Clear();Redraw();}
 }
 void Keys(object s,KeyEventArgs e){
  if(saving||e.Key==Key.ImeProcessed)return;
  if(e.Key==Key.Escape){
   e.Handled=true;if(input!=null)FinishText(false);else Close();return;
  }
  if(drag!=0)return;
  if(e.Key==Key.Enter&&(Keyboard.Modifiers&ModifierKeys.Shift)==0){
   e.Handled=true;FinishText(true);Save();return;
  }
  if(input!=null)return;
  if(Keyboard.Modifiers==ModifierKeys.Control){
   if(e.Key==Key.A){region=new Rect(0,0,sw,sh);RenderRegion();}
   if(e.Key==Key.Z)Undo();if(e.Key==Key.Y)Redo();return;
  }
  if(region.IsEmpty)return;
  switch(e.Key){case Key.V:Select(Mode.Move);break;case Key.A:Select(Mode.Arrow);break;case Key.T:Select(Mode.Text);break;case Key.P:Select(Mode.Pen);break;case Key.R:Select(Mode.Box);break;}
 }
 BitmapSource Result(){
  int w=(int)region.Width,h=(int)region.Height;
  var crop=new CroppedBitmap(source,new Int32Rect((int)region.X,(int)region.Y,w,h));
  if(shapes.Count==0)return crop;
  var v=new DrawingVisual();
  using(var dc=v.RenderOpen()){
   dc.DrawImage(crop,new Rect(0,0,w,h));
   dc.PushTransform(new TranslateTransform(-region.X,-region.Y));
   foreach(var d in shapes)dc.DrawDrawing(d);
   dc.Pop();
  }
  var result=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);result.Render(v);result.Freeze();return result;
 }
 static string Store(BitmapSource bmp,string dir){
  Directory.CreateDirectory(dir);
  string name=Path.GetFileName(Path.GetFullPath(dir).TrimEnd('\\','/'));
  if(String.IsNullOrEmpty(name))name="拾帧";
  // Leave space for the separator, a 19-digit number and the extension.
  if(name.Length>231)name=name.Substring(0,Char.IsHighSurrogate(name[230])?230:231);
  string prefix=name+"_";
  long highest=0;
  foreach(string path in Directory.EnumerateFiles(dir,"*.png")){
   string stem=Path.GetFileNameWithoutExtension(path);
   if(!stem.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||
      !String.Equals(Path.GetExtension(path),".png",StringComparison.OrdinalIgnoreCase))continue;
   long number;
   if(long.TryParse(stem.Substring(prefix.Length),NumberStyles.None,CultureInfo.InvariantCulture,out number))
    highest=Math.Max(highest,number);
  }
  string tmp=Path.Combine(dir,".snapink-"+Guid.NewGuid().ToString("N")+".tmp");
  try{
   App.WritePng(bmp,tmp);
   while(true){
    highest=checked(highest+1);
    string file=Path.Combine(dir,prefix+highest.ToString("D3",CultureInfo.InvariantCulture)+".png");
    // Another process can claim the number between enumeration and the move.
    if(Directory.Exists(file))continue;
    try{File.Move(tmp,file);return file;}
    catch(IOException){if(!File.Exists(file)&&!Directory.Exists(file))throw;}
   }
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 void Save(){
  if(region.IsEmpty||saving||drag!=0)return;saving=true;
  try{
   FinishText(true);var bmp=Result();
   string file;
   try{file=Store(bmp,App.Dir);}
   catch(Exception err){
    var answer=MessageBox.Show(this,"当前保存位置不可用。\n"+err.Message+"\n\n要选择其他文件夹保存本次截图吗？","拾帧",MessageBoxButton.YesNo,MessageBoxImage.Warning);
    if(answer!=MessageBoxResult.Yes)return;
    Topmost=false;string folder;
    try{folder=FolderPicker.Pick(new WindowInteropHelper(this).Handle,App.Dir);}finally{Topmost=true;}
    if(folder==null)return;file=Store(bmp,folder);
   }
   bool copied=true;
   if(App.Copy)try{var data=new DataObject();data.SetImage(bmp);Clipboard.SetDataObject(data,true);}catch{copied=false;}
   Close();
   if(!copied)App.Notice("文件已保存，但剪贴板被占用。");
   else App.Notice("已保存  "+Path.GetFileName(file));
  }catch(Exception ex){MessageBox.Show(this,"保存失败，选区已保留。\n"+ex.Message,"拾帧");}
  finally{saving=false;}
 }

 public static void Test(){
  var v=new DrawingVisual();
  using(var dc=v.RenderOpen()){
   dc.DrawRectangle(B("#F5F0E6"),null,new Rect(0,0,920,540));
   for(int x=0;x<920;x+=20)for(int y=0;y<540;y+=20)dc.DrawEllipse(B("#D5CDBE"),null,new Point(x,y),1,1);
   dc.DrawRoundedRectangle(B("#FFFFFF"),null,new Rect(181,112,558,268),14,14);
   for(int i=0;i<7;i++){
    double height=new double[]{54,87,72,121,98,132,158}[i];
    dc.DrawRoundedRectangle(B(i==6?"#DF8560":"#B1C8BB"),null,new Rect(236+i*67,333-height,38,height),5,5);
   }
  }
  var img=new RenderTargetBitmap(920,540,96,96,PixelFormats.Pbgra32);img.Render(v);
  var e=new Editor(img);e.region=new Rect(122,75,676,340);e.RenderRegion();
  e.Select(Mode.Arrow);
  e.shapes.Add(e.Make(Mode.Arrow,new Point(543,153),new Point(625,197),null));
  e.shapes.Add(e.Make(Mode.Box,new Point(621,159),new Point(692,346),null));
  e.color=6;e.shapes.Add(e.Letter("本月趋势",new Point(232,139)));
  var pts=new List<Point>();for(int i=0;i<108;i++)pts.Add(new Point(231+i,179+Math.Sin(i*.14)*2));
  e.color=0;e.shapes.Add(e.Make(Mode.Pen,pts[0],pts.Last(),pts));
  e.Undo();e.Redo();e.Redraw();
  App.Preview(e.scene,"demo.png",920,540);
  var r=e.Result();if(e.shapes.Count!=4||r.PixelWidth!=676||r.PixelHeight!=340)throw new Exception("Bad crop");
  App.WritePng(r,Path.Combine(App.Home,"annotated.png"));
 }
}
