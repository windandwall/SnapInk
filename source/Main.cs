using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Markup;
using F=System.Windows.Forms;
using D=System.Drawing;
using Path=System.IO.Path;
[assembly:AssemblyTitle("拾帧 · SnapInk")]
[assembly:AssemblyProduct("SnapInk")]
[assembly:AssemblyVersion("1.0.0.0")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
partial class App : Application {
 public static string Home=AppDomain.CurrentDomain.BaseDirectory;
 static string cfg=Path.Combine(Home,"settings.ini");
 public static string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"拾帧");
 public static bool Copy=false, Fast=false;
 static int mods=7,vk=88;
 static int liveId=0;
 static Window win;
 static IntPtr handle;
 static F.NotifyIcon tray;
 static D.Icon icon;
 static bool exiting, listening, busy, preview;
 static Editor editor;
 static EventWaitHandle signal,stopSignal;
 const string task="SnapInk."+ "Logon.";
 static string TaskName {get{return task+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;}}
 static dynamic TaskFolder(out dynamic api){
  api=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); api.Connect(); return api.GetFolder("\\");
 }
 static bool Boot(){
  dynamic svc; dynamic root=TaskFolder(out svc);
  try {dynamic job=root.GetTask(TaskName); return job.Enabled && String.Equals((string)job.Definition.Actions.Item(1).Path,Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase);}
  catch(FileNotFoundException){return false;}
  catch(COMException e){if((uint)e.ErrorCode==0x80070002)return false;throw;}
 }
 static void SetBoot(bool on){
  dynamic api;dynamic root=TaskFolder(out api);
  if(!on){if(Boot())root.DeleteTask(TaskName,0);return;}
  string who=System.Security.Principal.WindowsIdentity.GetCurrent().Name;
  dynamic t=api.NewTask(0);
  t.RegistrationInfo.Description="拾帧 · SnapInk  登录后在通知区域提供截图快捷键";
  t.Principal.UserId=who;t.Principal.LogonType=3;t.Principal.RunLevel=0;
  t.Settings.AllowDemandStart=true;t.Settings.DisallowStartIfOnBatteries=false;t.Settings.StopIfGoingOnBatteries=false;t.Settings.ExecutionTimeLimit="PT0S";t.Settings.MultipleInstances=2;
  dynamic trigger=t.Triggers.Create(9);trigger.UserId=who;
  dynamic action=t.Actions.Create(0);action.Path=Assembly.GetExecutingAssembly().Location;action.Arguments="--tray";action.WorkingDirectory=Home.TrimEnd('\\');
  root.RegisterTaskDefinition(TaskName,t,6,who,null,3);
  if(!Boot())throw new Exception("未能验证登录任务");
 }
 [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr h,int id,uint m,uint k);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("dwmapi.dll")] static extern int DwmFlush();
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int value,int size);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 static Stream Asset(string name){return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);}
 public static Brush B(string color){return (Brush)new BrushConverter().ConvertFromString(color);}
 static T Item<T>(string name) where T:class{return win.FindName(name) as T;}
 static Button Btn(string name){return Item<Button>(name);}
 static CheckBox Box(string name){return Item<CheckBox>(name);}
 static TextBlock Txt(string name){return Item<TextBlock>(name);}
 static string KeyName(int k){return k>=48&&k<=57?((char)k).ToString():KeyInterop.KeyFromVirtualKey(k).ToString();}
 static string Combo(){return ((mods&2)>0?"Ctrl + ":"")+((mods&1)>0?"Alt + ":"")+((mods&4)>0?"Shift + ":"")+((mods&8)>0?"Win + ":"")+KeyName(vk);}
 static void LoadPrefs(){
  if(!File.Exists(cfg))return;
  foreach(string line in File.ReadAllLines(cfg)){
   int i=line.IndexOf('=');if(i<0)continue;
   string value=line.Substring(i+1);int n;
   switch(line.Substring(0,i)){
    case "Folder":if(Path.IsPathRooted(value))Dir=value;break;
    case "Modifiers":if(int.TryParse(value,out n)&&n>=0&&n<16)mods=n;break;
    case "Key":if(int.TryParse(value,out n)&&n>0&&n<255)vk=n;break;
    case "Copy":Copy=value=="1";break;
    case "Instant":Fast=value=="1";break;
   }
  }
 }
 static void SavePrefs(){
  string tmp=cfg+".new";
  File.WriteAllLines(tmp,new[]{"Folder="+Dir,"Modifiers="+mods,"Key="+vk,"Copy="+(Copy?"1":"0"),"Instant="+(Fast?"1":"0")});
  if(File.Exists(cfg))File.Replace(tmp,cfg,null);else File.Move(tmp,cfg);
 }
 static void ApplyPrefs(){try{SavePrefs();}catch(Exception ex){Error("无法写入设置，下次启动可能需要重新设置。\n"+ex.Message);}Refresh();}
 public static void Error(string msg){MessageBox.Show(msg,"拾帧 · SnapInk",MessageBoxButton.OK,MessageBoxImage.Warning);}
 static bool Bind(int m,int key){
  if(liveId!=0&&m==mods&&key==vk)return true;
  int id=liveId==81?82:81;
  if(!RegisterHotKey(handle,id,(uint)(m|0x4000),(uint)key))return false;
  if(liveId!=0)UnregisterHotKey(handle,liveId);
  liveId=id;mods=m;vk=key;return true;
 }
 static IntPtr OnMessage(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
  if(msg==0x312&&w.ToInt32()==liveId){handled=true;if(listening){listening=false;Refresh();}else Capture();}
  return IntPtr.Zero;
 }
 static void Status(string msg,bool ok){
  Item<System.Windows.Shapes.Ellipse>("dot").Fill=B(ok?"#A5C398":"#FF997C");Txt("status").Text=msg;
 }
 static void Refresh(){
  Txt("folder").Text=Dir;Txt("folder").ToolTip=Dir;
  Box("copy").IsChecked=Copy;Box("instant").IsChecked=Fast;
  Txt("modeHint").Text=Fast?"松开鼠标时按住 Shift 可进入标注":"关闭时可先添加文字、画笔和箭头";
  Txt("sub").Text=Fast?"框选即保存，按住 Shift 可标注":"拖动框选，标注后按 Enter 保存";
  StackPanel caps=Item<StackPanel>("caps");caps.Children.Clear();
  if(listening){
   caps.Children.Add(new TextBlock{Text="请按下新快捷键…",Foreground=B("#F29B76")});
   Status("支持组合键或单独使用 F1–F24，Esc 取消",true);return;
  }
  foreach(string part in Combo().Split('+')){
   if(caps.Children.Count>0)caps.Children.Add(new TextBlock{Text="+",Margin=new Thickness(5,0,5,0),Foreground=B("#99928A"),VerticalAlignment=VerticalAlignment.Center});
   caps.Children.Add(new Border{CornerRadius=new CornerRadius(5),BorderBrush=B("#57534C"),BorderThickness=new Thickness(1,1,1,2),Background=B("#3D3A36"),Padding=new Thickness(8,4,8,4),Child=new TextBlock{FontSize=12,FontFamily=new FontFamily("Cascadia Mono"),Text=part.Trim()}});
  }
  caps.Children.Add(new TextBlock{Margin=new Thickness(12,0,0,0),Text="\uE70F",FontSize=14,Foreground=B("#D0C7BB"),FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),VerticalAlignment=VerticalAlignment.Center});
  if(tray!=null)tray.Text="拾帧 · SnapInk\n"+(liveId!=0?Combo():"请更换快捷键");
  if(liveId!=0||preview)Status("快捷键已就绪   ·   关闭窗口后在托盘运行",true);
  else Status("快捷键不可用，请点击上方按键更换",false);
 }
 static void Listen(object sender,KeyEventArgs e){
  if(!listening)return;e.Handled=true;
  Key k=e.Key==Key.System?e.SystemKey:e.Key;
  int v=KeyInterop.VirtualKeyFromKey(k),m=(int)Keyboard.Modifiers;
  if(v==27){listening=false;Refresh();return;}
  if(v<1||v==91||v==92||v>=160&&v<=165||v>=16&&v<=18||e.IsRepeat)return;
  if((m&11)==0&&(v<112||v>135)){Status("请搭配 Ctrl、Alt、Win，或使用功能键",false);return;}
  listening=false;
  if(!Bind(m,v)){Refresh();Status("该快捷键被占用或受系统保留，请换一个",false);return;}
  ApplyPrefs();
 }
 static void ShowPanel(){
  if(busy)return;
  win.Show();win.WindowState=WindowState.Normal;win.Activate();SetForegroundWindow(handle);
  try{Box("boot").IsChecked=Boot();}catch{Box("boot").IsChecked=false;Status("无法读取登录任务，请检查任务计划程序",false);}
 }
 static void Open(){
  try{Directory.CreateDirectory(Dir);Process.Start(new ProcessStartInfo(Dir){UseShellExecute=true,Verb="open"});}catch(Exception e){Error(e.Message);}
 }
 static void End(){
  if(busy)return;exiting=true;
  if(liveId!=0)UnregisterHotKey(handle,liveId);
  if(tray!=null){tray.Visible=false;tray.Dispose();}Current.Shutdown();
 }
 static void Capture(){
  if(busy)return;
  busy=true;bool bringBack=win.IsVisible&&win.WindowState!=WindowState.Minimized;
  win.Hide();listening=false;Refresh();
  var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(190)};
  timer.Tick+=delegate{
   timer.Stop();
   try{
    DwmFlush();
    editor=new Editor();
    editor.Closed+=delegate{editor=null;busy=false;if(bringBack)ShowPanel();Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{GC.Collect();}));};
    editor.Show();editor.Activate();SetForegroundWindow(new WindowInteropHelper(editor).Handle);
   }catch(Exception ex){busy=false;editor=null;if(bringBack)ShowPanel();Error("无法截取屏幕\n"+ex.Message);}
  };timer.Start();
 }
 public static void Notice(string text){if(tray!=null)tray.ShowBalloonTip(1600,"拾帧",text,F.ToolTipIcon.Info);}
 static void Setup(){
  win=(Window)XamlReader.Load(Asset("settings.xaml"));
  icon=new D.Icon(Asset("SnapInk.ico"),128,128);
  win.Icon=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
  Item<Image>("logo").Source=win.Icon;
  Item<Image>("art").Source=Landscape();
  Item<Grid>("header").MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){if(e.ButtonState==MouseButtonState.Pressed)win.DragMove();};
  Btn("close").Click+=delegate{win.Hide();};
  Btn("min").Click+=delegate{win.WindowState=WindowState.Minimized;};
  Btn("keys").Click+=delegate{listening=!listening;Refresh();};
  Btn("shot").Click+=delegate{Capture();};
  Btn("open").Click+=delegate{Open();};
  Btn("quit").Click+=delegate{End();};
  Btn("change").Click+=delegate{
   busy=true;try{
    string chosen=FolderPicker.Pick(handle,Dir);
    if(chosen!=null){Directory.CreateDirectory(chosen);Dir=chosen;ApplyPrefs();}
   }catch(Exception ex){Error(ex.Message);}finally{busy=false;}
  };
  Box("copy").Click+=delegate{Copy=Box("copy").IsChecked==true;ApplyPrefs();};
  Box("instant").Click+=delegate{Fast=Box("instant").IsChecked==true;ApplyPrefs();};
  Box("boot").Click+=delegate{
   bool on=Box("boot").IsChecked==true;
   try{SetBoot(on);Box("boot").IsChecked=Boot();}catch(Exception ex){Box("boot").IsChecked=!on;Error("无法更改登录任务\n"+ex.Message);}
  };
  win.PreviewKeyDown+=Listen;
  win.PreviewMouseDown+=delegate{if(listening&&!Btn("keys").IsMouseOver){listening=false;Refresh();}};
  win.Deactivated+=delegate{if(listening){listening=false;Refresh();}};
  win.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){if(!exiting){e.Cancel=true;win.Hide();}};
  handle=new WindowInteropHelper(win).EnsureHandle();
  HwndSource.FromHwnd(handle).AddHook(OnMessage);
  int a=2;DwmSetWindowAttribute(handle,33,ref a,4);
  if(preview){Box("boot").IsChecked=true;Refresh();return;}
  Bind(mods,vk);
  var menu=new F.ContextMenuStrip();
  menu.Items.Add("区域截图",null,delegate{Capture();});
  menu.Items.Add("打开截图文件夹",null,delegate{Open();});
  menu.Items.Add("设置",null,delegate{ShowPanel();});
  menu.Items.Add(new F.ToolStripSeparator());menu.Items.Add("退出拾帧",null,delegate{End();});
  tray=new F.NotifyIcon{Icon=icon,ContextMenuStrip=menu,Visible=true};
  tray.MouseClick+=delegate(object s,F.MouseEventArgs e){if(e.Button==F.MouseButtons.Left)ShowPanel();};
  tray.BalloonTipClicked+=delegate{Open();};
  Refresh();
 }

 static BitmapSource Landscape(){
  int w=240,h=75;
  D.Bitmap map=new D.Bitmap(w,h);
  Random rand=new Random(81);
  using(D.Graphics g=D.Graphics.FromImage(map)){
   Func<string,D.SolidBrush> brush=hex=>new D.SolidBrush(D.ColorTranslator.FromHtml("#"+hex));
   using(var sky=new D.Drawing2D.LinearGradientBrush(new D.Point(0,0),new D.Point(0,55),D.Color.FromArgb(63,45,41),D.Color.FromArgb(229,132,87)))g.FillRectangle(sky,0,0,w,h);
   var sun=brush("FFDB9F");var gold=brush("FFC38B");
   for(int i=0;i<65;i++){int x=rand.Next(106,240),y=rand.Next(1,33);g.FillRectangle(gold,x,y,1,1);if(i%13==0){g.FillRectangle(sun,x-1,y,3,1);g.FillRectangle(sun,x,y-1,1,3);}}
   for(int i=-13;i<=13;i++){int r=(int)Math.Sqrt(184-i*i);if(i!=7&&i!=10)g.FillRectangle(sun,181-r,30+i,2*r+1,1);}
   var far=brush("B36248");var mid=brush("81473A");var dark=brush("512F2D");var near=brush("322425");
   for(int x=0;x<w;x++){
    int ridge=(int)(32+5*Math.Sin(x*0.09)+4*Math.Cos(x*0.19)+3*Math.Cos(x*0.31)+rand.Next(2));
    if(x>164&&x<200)ridge=Math.Max(ridge,42-Math.Abs(182-x)/2);
    g.FillRectangle(far,x,ridge,1,48-ridge);
    ridge=(int)(37+5*Math.Cos(x*0.14)+2*Math.Sin(x*0.4)+rand.Next(2));
    if(x>164&&x<204)ridge=Math.Max(ridge,46-Math.Abs(182-x)/2);
    g.FillRectangle(mid,x,ridge,1,49-ridge);
   }
   using(var lake=new D.Drawing2D.LinearGradientBrush(new D.Point(0,49),new D.Point(0,75),D.Color.FromArgb(240,150,93),D.Color.FromArgb(114,62,52)))g.FillRectangle(lake,0,49,w,26);
   for(int i=0;i<85;i++)g.FillRectangle(i%2==0?gold:far,rand.Next(120,240),rand.Next(49,75),rand.Next(1,9),1);
   for(int i=0;i<27;i++)g.FillRectangle(i%3==0?gold:sun,181+rand.Next(-9,7),rand.Next(49,71),rand.Next(1,7),1);
   for(int x=0;x<w;x++){
    int delta=Math.Abs(x-181);
    int y=(int)(54-delta*.47+Math.Sin(.25*x)*2+rand.Next(2));
    if(delta>13)g.FillRectangle(dark,x,y,1,Math.Max(1,55-y));
    y=(int)(77-delta*.55+Math.Cos(.18*x)*2+rand.Next(2));
    g.FillRectangle(near,x,y,1,Math.Max(1,76-y));
    if(delta>24&&x%3==0){
     int tall=rand.Next(3,9)+(delta-24)/4;
     if(x==216||x==231)tall+=12;
     for(int j=0;j<tall;j++){int dx=(int)(j*.19*(1-(j%5==0?.55:0)));g.FillRectangle(near,x-dx,y-tall+j+1,dx*2+1,1);}
    }
   }
   var stroke=brush("FFE2BD");
   foreach(int a in new[]{-1,1})foreach(int b in new[]{-1,1}){
    int x=181+a*36,y=37+b*25;
    g.FillRectangle(stroke,x-(a>0?7:0),y,8,1);g.FillRectangle(stroke,x,y-(b>0?7:0),1,8);
   }
  }
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){
   double k=Math.Min(1,Math.Max(0,(x-88)/62.0));k=k*k*(3-2*k);
   if(x>=233&&Math.Pow(x-233,2)+Math.Pow(Math.Max(0,Math.Abs(y-37)-30),2)>46)k=0;
   map.SetPixel(x,y,D.Color.FromArgb((int)(255*k),map.GetPixel(x,y)));
  }
  using(var stream=new MemoryStream()){
   map.Save(stream,D.Imaging.ImageFormat.Png);map.Dispose();stream.Position=0;
   return BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
  }
 }
 public static void WritePng(BitmapSource img,string path){
  var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
  using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){enc.Save(f);}
 }
 public static void Preview(FrameworkElement u,string name,int w,int h){
  u.Measure(new Size(w,h));u.Arrange(new Rect(0,0,w,h));u.UpdateLayout();
  var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bmp.Render(u);WritePng(bmp,Path.Combine(Home,name));
 }
 [STAThread] static int Main(string[] args){
  try{
   string mode=args.Length==0?"":args[0];
   if(mode=="--quit"){
    EventWaitHandle stop;
    if(EventWaitHandle.TryOpenExisting(@"Local\SnapInkExit_37662",out stop))using(stop)stop.Set();
    return 0;
   }
   if(mode=="--enable-startup"){SetBoot(true);return 0;}
   if(mode=="--disable-startup"){SetBoot(false);return 0;}
   preview=mode=="--preview";
   var app=new App();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
   if(preview){Setup();Preview((FrameworkElement)win.Content,"preview.png",530,624);Editor.Test();return 0;}
   bool created;
   using(var guard=new Mutex(true,@"Local\SnapInkWPF_37662",out created)){
    signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\SnapInkShow_37662");
    if(!created){if(mode!="--tray")signal.Set();return 0;}
    stopSignal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\SnapInkExit_37662");
    ThreadPool.RegisterWaitForSingleObject(stopSignal,delegate(object s,bool timedOut){if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(End));},null,-1,false);
    try{LoadPrefs();}catch(Exception ex){Error("无法读取设置\n"+ex.Message);}
    Setup();
    if(!File.Exists(cfg)){if(liveId==0){foreach(int key in new[]{90,67,83,81})if(Bind(7,key))break;}ApplyPrefs();}
    try{Directory.CreateDirectory(Dir);}catch{}
    ThreadPool.RegisterWaitForSingleObject(signal,delegate(object s,bool timedOut){if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(ShowPanel));},null,-1,false);
    if(mode!="--tray"||liveId==0)ShowPanel();
    app.Run();
    guard.ReleaseMutex();
   }
   return 0;
  }catch(Exception e){
   try{File.WriteAllText(Path.Combine(Home,"error.log"),e.ToString());}catch{}
   if(args.Length==0)Error(e.Message);return 1;
  }
 }
}
static class FolderPicker {
 [ComImport,Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Dialog {
  [PreserveSig]int Show(IntPtr owner);
  void SetFileTypes();void SetFileTypeIndex();void GetFileTypeIndex();void Advise();void Unadvise();
  void SetOptions(uint options);void GetOptions(out uint options);void SetDefaultFolder(Item folder);void SetFolder(Item folder);
  void GetFolder();void GetCurrentSelection();void SetFileName();void GetFileName();void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
  void SetOkButtonLabel();void SetFileNameLabel();void GetResult(out Item item);
 }
 [ComImport,Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Item{
  void BindToHandler();void GetParent();void GetDisplayName(uint type,[MarshalAs(UnmanagedType.LPWStr)]out string path);
 }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
 static extern void SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid id,out Item item);
 public static string Pick(IntPtr owner,string path){
  var d=(Dialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("dc1c5a9c-e88a-4dde-a5a1-60f82a20aef7")));
  try{
   uint flags;d.GetOptions(out flags);d.SetOptions(flags|0x20|0x40|0x02000000);d.SetTitle("选择截图保存文件夹");
   if(Directory.Exists(path)){Guid id=typeof(Item).GUID;Item start;SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out start);d.SetFolder(start);}
   int hr=d.Show(owner);if((uint)hr==0x800704C7)return null;Marshal.ThrowExceptionForHR(hr);
   Item result;d.GetResult(out result);string value;result.GetDisplayName(0x80058000,out value);return value;
  }finally{Marshal.FinalReleaseComObject(d);}
 }
}
