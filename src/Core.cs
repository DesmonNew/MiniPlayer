using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.UI.Composition;
using Vec2=System.Numerics.Vector2;
using Vec3=System.Numerics.Vector3;
using Forms=System.Windows.Forms;
using WRect=System.Windows.Rect;
using DockRect=MusicDockNative.Rect;

namespace MiniPlayer {
internal sealed partial class ParityPlayer {
 internal readonly Window Window;
 readonly Border compact,side,coverFrame,sideFrame;
 readonly Grid trackShell, sources;
 readonly ListBox list;
 readonly Slider seek, volume;
 readonly Image cover, coverOut, coverApp, sideCover, sideCoverOut, sideApp;
 readonly TextBlock track, trackOut, sideTitle, sideArtist, sideTitleOut, sideArtistOut;
 readonly System.Windows.Shapes.Path play, sidePlay;
 readonly Button prev,next,toggle,sidePrev,sideNext,sideToggle;
 readonly Canvas stage=new Canvas{ClipToBounds=true}, body=new Canvas(), root=new Canvas();
 readonly RectangleGeometry shape=new RectangleGeometry();
 readonly ScaleTransform dragScale=new ScaleTransform(.965,.965),seekScale=new ScaleTransform();
 readonly TranslateTransform seekMove=new TranslateTransform();
 readonly RotateTransform seekRotation=new RotateTransform();
 readonly System.Windows.Shapes.Path outline;
 readonly DispatcherTimer frame=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(33)};
 readonly DispatcherTimer media=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
 readonly DispatcherTimer delayedSave=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(230)};
 readonly bool check;
 readonly Pref prefs;
 IntPtr hwnd;
 Forms.NotifyIcon tray;
 bool vertical,low,expanded,leftHeld,dragging,syncList,hoverWas,hidden,grabMayToggle; DateTime dragHoverResume;
 double x,y,w,h,dpi=1,animation,visibleCap=double.NaN,offset,current=double.NaN,length=double.NaN,velocity,anchor,offsetAtPress;
 string sideKey, lastLayout, currentTrackKey;
 DateTime instant=DateTime.UtcNow, hoverStart, hoverLast, inactiveSince=DateTime.UtcNow, lastRescan, rendered;
 int idleMode=-1;
 bool revealed;
 WRect bounds, painted;
 Task<Scan> scan;
 List<Gap> gaps;
 string scanKey;
 int scrollEpoch;
 double scrollGoal;
 Color coverColor=Color.FromRgb(241,199,129);
 CompositionEffectBrush effect;
 CompositionRoundedRectangleGeometry glassShape;
 SpriteVisual sprite;
 Compositor compositor;
 object glassTarget;
 IntPtr queue, glass;
 float lastAmount=-1;
 internal ParityPlayer(bool checkMode) {
  check=checkMode;prefs=new Pref(check);
  Window=Load<Window>("Overlay.xaml");
  var card=Load<Popup>("Expanded.xaml"); side=(Border)card.Child;
  sources=Load<Grid>("Sources.xaml"); list=Name<ListBox>(sources,"SourceList");
  compact=Name<Border>(Window,"Grip");coverFrame=Name<Border>(Window,"CoverFrame");
  trackShell=Name<Grid>(Window,"TrackShell");track=Name<TextBlock>(Window,"Track");trackOut=Name<TextBlock>(Window,"TrackOut");
  seek=Name<Slider>(Window,"Seek");cover=Name<Image>(Window,"Cover");coverOut=Name<Image>(Window,"CoverOut");coverApp=Name<Image>(Window,"CoverApp");
  prev=Name<Button>(Window,"Prev");next=Name<Button>(Window,"Next");toggle=Name<Button>(Window,"Toggle");play=Name<System.Windows.Shapes.Path>(Window,"PlayIcon");
  sideTitle=Name<TextBlock>(card,"SideTitle");sideArtist=Name<TextBlock>(card,"SideArtist");sideCover=Name<Image>(card,"SideArtwork");sideFrame=(Border)((FrameworkElement)sideCover.Parent).Parent;sideApp=Name<Image>(card,"SideApp");sideCoverOut=Name<Image>(card,"SideArtworkOut");sideTitleOut=Name<TextBlock>(card,"SideTitleOut");sideArtistOut=Name<TextBlock>(card,"SideArtistOut");
  sidePrev=Name<Button>(card,"SidePrev");sideNext=Name<Button>(card,"SideNext");sideToggle=Name<Button>(card,"SideToggle");sidePlay=Name<System.Windows.Shapes.Path>(card,"SideIcon");volume=Name<Slider>(card,"SideVolume");
  marquee=new[] { new Marquee(Window,"MainTitleViewport","MainTitleRail","Track","TrackCopy"),new Marquee(card,"SideTitleViewport","SideTitleRail","SideTitle","SideTitleCopy"),new Marquee(card,"SideArtistViewport","SideArtistRail","SideArtist","SideArtistCopy") };
  Window.Content=null;card.Child=null;trackShell.Children.Remove(seek);compact.Background=Brushes.Transparent;side.Background=Brushes.Transparent;compact.BorderThickness=new Thickness(0);side.BorderThickness=new Thickness(0);
  compact.RenderTransform=Transform.Identity;
  stage.Clip=shape;body.RenderTransform=dragScale;stage.Children.Add(body);
  foreach(var control in new UIElement[]{compact,side,sources,seek})body.Children.Add(control);
  seek.Height=17;seek.LayoutTransform=seekRotation;var move=new TransformGroup();move.Children.Add(seekScale);move.Children.Add(seekMove);seek.RenderTransform=move;
  outline=new System.Windows.Shapes.Path { Data=shape, Stretch=Stretch.None, Fill=Brushes.Transparent, Stroke=B("#22FFFFFF"),StrokeThickness=1,IsHitTestVisible=false };
  root.Children.Add(outline);root.Children.Add(stage);Window.Content=root;
  volume.Style=seek.Style;
  var currentIcon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
  if(currentIcon!=null)using(currentIcon)Window.Icon=Imaging.CreateBitmapSourceFromHIcon(currentIcon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
  ApplyAppearance(false);
  SetOrientation(false);
  Window.SourceInitialized+=(o,e)=>{hwnd=new WindowInteropHelper(Window).Handle;MusicDockNative.SetOverlayStyle(hwnd);};
  Window.PreviewMouseLeftButtonDown+=Down;
  Window.PreviewMouseMove+=Drag;
  Window.PreviewMouseLeftButtonUp+=Up;
  Window.LostMouseCapture+=(o,e)=>{if(leftHeld&&Mouse.Captured!=Window)DropGrab(false);};
  coverFrame.SizeChanged+=(o,e)=>Round(coverFrame,31,32);
  sideFrame.SizeChanged+=(o,e)=>Round(sideFrame,35,35);
  list.PreviewMouseLeftButtonDown+=(o,e)=>{
   var item=ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) as ListBoxItem;
   var model=item==null?null:item.DataContext as AudioRow;
   if(model==null)return; e.Handled=true;Choose(model.Key);
  };
  list.SelectionChanged+=(o,e)=>{var m=list.SelectedItem as AudioRow;if(!syncList&&m!=null)Choose(m.Key);};
  list.PreviewMouseWheel+=Wheel;
  foreach(var button in new[]{toggle,sideToggle})button.Click+=async(o,e)=>await Command(0,0);
  foreach(var button in new[]{prev,sidePrev})button.Click+=async(o,e)=>await Command(-1,0);
  foreach(var button in new[]{next,sideNext})button.Click+=async(o,e)=>await Command(1,0);
  WireSlider(seek,async v=>await Command(2,v),false);
  WireSlider(volume,v=>WriteVolume(v),true);
  compact.ContextMenu.Items.Insert(0,new MenuItem{Header="Настройки Mini Player"});
  ((MenuItem)compact.ContextMenu.Items[0]).Click+=(o,e)=>ShowSettings();
  ((MenuItem)compact.ContextMenu.Items[1]).Click+=(o,e)=>Window.Close();
  frame.Tick+=(o,e)=>{if(!rendering||(DateTime.UtcNow-lastFramePulse).TotalMilliseconds>55)Tick();};
  media.Tick+=async(o,e)=>{if(!dragging)await RefreshAudio();};
  delayedSave.Tick+=(o,e)=>{delayedSave.Stop();Persist();};
  if(!check)Window.Closed+=(o,e)=>{DisconnectAudio();StopRendering();frame.Stop();media.Stop();delayedSave.Stop();if(settings!=null)settings.Close();StopGlass();if(compositor!=null)compositor.Dispose(); MusicDockNative.DisableWindowEvents();if(queue!=IntPtr.Zero)Marshal.Release(queue);if(tray!=null){tray.Visible=false;tray.Dispose();}PersistIfDirty();Application.Current.Shutdown();};
 }
 internal void Start(bool openSettings) {
  new WindowInteropHelper(Window).EnsureHandle();
  MusicDockNative.EnableWindowEvents(hwnd);
  tray=new Forms.NotifyIcon{Text="Mini Player",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location)??System.Drawing.SystemIcons.Application,Visible=true};
  RepairStartupAfterMove();var menu=new Forms.ContextMenuStrip();
  menu.Items.Add("Настройки",null,(o,e)=>ShowSettings());menu.Items.Add("Выйти",null,(o,e)=>Window.Close());
  tray.ContextMenuStrip=menu;tray.MouseClick+=(o,e)=>{if(e.Button==Forms.MouseButtons.Left)ShowSettings();};
  frame.Start();media.Start();var task=RefreshAudio();
  if(openSettings)ShowSettings();
 }
 static T Load<T>(string name) where T:class {
  using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("MiniPlayer."+name)){
   if(stream==null)throw new IOException(name);
   return (T)XamlReader.Load(stream);
  }
 }
 static T Name<T>(FrameworkElement parent,string name) where T:class {return (T)(parent.FindName(name)??throwName(name));}
 static object throwName(string name){throw new InvalidOperationException(name);}
 static SolidColorBrush B(string s){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));}
 static double Clamp(double x,double lo,double hi){return Math.Max(lo,Math.Min(hi,x));}
 static double Blend(double a,double b,double v){return a+(b-a)*v;}
 static void At(FrameworkElement v,double x,double y){Canvas.SetLeft(v,x);Canvas.SetTop(v,y);}
 static bool InsideType(DependencyObject child,DependencyObject stop) { while(child!=null){if(child==stop)return true;var f=child as FrameworkContentElement;child=f==null?VisualTreeHelper.GetParent(child):f.Parent;}return false;}
 static bool IsControl(DependencyObject child){while(child!=null){if(child is ButtonBase||child is Slider||child is ListBox)return true;var f=child as FrameworkContentElement;child=f==null?VisualTreeHelper.GetParent(child):f.Parent;}return false;}
 Button grabbedButton;
 Button TransportButton(DependencyObject node){
  while(node!=null){
   var b=node as Button;
   if(b==prev||b==next||b==toggle||b==sidePrev||b==sideNext||b==sideToggle){if(b!=null)return b;}
   var c=node as FrameworkContentElement;node=c==null?VisualTreeHelper.GetParent(node):c.Parent;
  }
  return null;
 }
 bool StartGrab(Point point,bool interactive,Button button=null) {
  if(interactive||hidden)return false;
  bool compactPoint=new WRect(x,y,w,h).Contains(point);
  if(!compactPoint&&(!(expanded||animation>.01)||!painted.Contains(point)))return false;
  leftHeld=true;dragging=false;grabbedButton=button;grabMayToggle=compactPoint&&button==null;anchor=vertical?point.Y:point.X;offsetAtPress=offset;
  return true;
 }
 bool MoveGrab(Point point) {
  if(!leftHeld)return false;double delta=(vertical?point.Y:point.X)-anchor;
  if(!dragging&&Math.Abs(delta)<4*dpi)return false;
  if(!dragging){SetDragLook(true);hoverStart=DateTime.MinValue;hoverLast=DateTime.MinValue;}
  dragging=true;expanded=false;offset=Math.Max(0,offsetAtPress+delta);ArmRendering();return true;
 }
 Button DropGrab(bool released,Button buttonUnderPointer=null) {
  if(!leftHeld)return null;
  bool wasDragging=dragging, click=grabMayToggle;
  var action=released&&!wasDragging&&grabbedButton!=null&&grabbedButton==buttonUnderPointer&&grabbedButton.IsEnabled?grabbedButton:null;
  leftHeld=false;dragging=false;grabMayToggle=false;grabbedButton=null;
  if(Mouse.Captured==Window)Mouse.Capture(null);
  if(wasDragging){
   SetDragLook(false);dragHoverResume=DateTime.UtcNow.AddMilliseconds(170);hoverStart=DateTime.MinValue;hoverLast=DateTime.MinValue;
   if(!check&&sideKey!=null){prefs.N[sideKey]=(int)Math.Round(offset);QueueSave();}
  } else if(released&&click){expanded=!expanded;hoverLast=DateTime.UtcNow;hoverStart=DateTime.MinValue;}
  return action;
 }
 void Down(object sender,MouseButtonEventArgs e) {
  var hit=e.OriginalSource as DependencyObject;var button=TransportButton(hit);
  if(!StartGrab(Window.PointToScreen(e.GetPosition(Window)),button==null&&IsControl(hit),button))return;
  if(!Mouse.Capture(Window,CaptureMode.Element)){DropGrab(false);return;}
  e.Handled=true;
 }
 void Drag(object sender,MouseEventArgs e){
  if(!leftHeld)return;
  if(e.LeftButton==MouseButtonState.Released){DropGrab(false);return;}
  if(MoveGrab(Window.PointToScreen(e.GetPosition(Window))))e.Handled=true;
 }
 void Up(object sender,MouseButtonEventArgs e){
  if(!leftHeld)return;
  if(dragging)MoveGrab(Window.PointToScreen(e.GetPosition(Window)));
  var button=TransportButton(Window.InputHitTest(e.GetPosition(Window)) as DependencyObject);
  var action=DropGrab(true,button);e.Handled=true;
  if(action!=null)action.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,action));
 }
 void SetDragLook(bool active){
  Window.Cursor=active?(vertical?Cursors.SizeNS:Cursors.SizeWE):null;
  var a=new DoubleAnimation(active?.93:1,TimeSpan.FromMilliseconds(95));
  dragScale.BeginAnimation(ScaleTransform.ScaleXProperty,a);dragScale.BeginAnimation(ScaleTransform.ScaleYProperty,a);
 }
 static double SliderPoint(double x,double width,double thumb,bool snapEnds){
  double lead=thumb/2,travel=width-thumb;
  if(travel<=0)return Double.NaN;
  if(snapEnds){
   double edge=Math.Min(5,travel*.06);
   if(x<=lead+edge)return 0;
   if(x>=width-lead-edge)return 1;
  }
  return Clamp((x-lead)/travel,0,1);
 }
 void WireSlider(Slider control,Action<double> write,bool live) {
  bool gesture=false,valid=false;double targetValue=0;
  Action<MouseEventArgs> seekMouse=e=>{
   var track=control.Template.FindName("PART_Track",control) as Track;var target=(FrameworkElement)track??control;
   var result=SliderPoint(e.GetPosition(target).X,target.ActualWidth,track==null||track.Thumb==null?14:track.Thumb.ActualWidth,!live);
   if(Double.IsNaN(result))return;valid=true;targetValue=result;control.Value=result;
  };
  Action finish=()=>{
   if(!gesture)return;gesture=false;
   bool commit=valid;valid=false;
   if(commit&&!live)write(targetValue);
   if(control.IsMouseCaptured)control.ReleaseMouseCapture();
   if(commit&&live)write(targetValue);
  };
  control.AddHandler(UIElement.PreviewMouseDownEvent,new MouseButtonEventHandler((o,e)=>{
   if(e.ChangedButton!=MouseButton.Left||!control.IsEnabled)return;
   valid=false;seekMouse(e);if(!valid)return;
   e.Handled=true;gesture=true;if(!live)CancelSeek();
   if(live)write(targetValue);
   if(!control.CaptureMouse())finish();
  }),true);
  control.AddHandler(UIElement.PreviewMouseMoveEvent,new MouseEventHandler((o,e)=>{
   if(!gesture)return;e.Handled=true;
   if(e.LeftButton==MouseButtonState.Released){finish();return;}
   seekMouse(e);if(live&&valid)write(targetValue);
  }),true);
  control.AddHandler(UIElement.PreviewMouseUpEvent,new MouseButtonEventHandler((o,e)=>{
   if(e.ChangedButton!=MouseButton.Left||!gesture)return;
   e.Handled=true;seekMouse(e);finish();
  }),true);
  control.LostMouseCapture+=(o,e)=>{gesture=false;valid=false;};
 }
 static int ListHeight(int count){return count<=0?18:24+38*Math.Min(3,count);}
 sealed class Gap { internal int A,B,Length;internal Gap(int a,int b,int len){A=a;B=b;Length=len;} }
 sealed class Scan {internal string Key;internal List<Gap> Result;}
 static bool Vertical(DockRect r){return r.B-r.T>r.R-r.L;}
 static List<Gap> ScanBar(DockRect r,IntPtr task,int preferred,int minimum,bool overlapApps,bool overlapTray) {
  try {
   DockRect quick;if(MusicDockNative.QuickSettingsRect(out quick))return null;
   bool vert=Vertical(r);int a=vert?r.T:r.L,b=vert?r.B:r.R;
   var bar=AutomationElement.FromHandle(task);var id=AutomationElement.AutomationIdProperty;var sc=TreeScope.Descendants;
   var element=bar.FindFirst(sc,new PropertyCondition(id,"TaskbarFrame"));if(element==null)return null;
   var f=element.Current.BoundingRectangle;var len=vert?f.Height:f.Width;if(f.IsEmpty||len<100)return null;
   var origin=vert?f.Top:f.Left;double ratio=(b-a)/len;var occ=new List<Gap>();
   Action<WRect> add=q=>{if(q.IsEmpty||q.Width<=0)return;occ.Add(new Gap((int)Math.Floor(a+((vert?q.Top:q.Left)-origin)*ratio)-5,(int)Math.Ceiling(a+((vert?q.Bottom:q.Right)-origin)*ratio)+5,0));};
   foreach(AutomationElement e in element.FindAll(sc,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button))){
    var p=e.Current;if(p.IsOffscreen)continue;string i=p.AutomationId,c=p.ClassName;
    if(overlapApps&&(c=="Taskbar.TaskListButtonAutomationPeer"||i.StartsWith("Appid:",StringComparison.OrdinalIgnoreCase)||i=="StartButton"||i=="SearchButton"))continue;
    if(overlapTray&&(i=="SystemTrayIcon"||c.StartsWith("SystemTray.",StringComparison.OrdinalIgnoreCase)))continue;
    add(p.BoundingRectangle);
   }
   if(!overlapTray){
    IntPtr h=MusicDockNative.FindWindowEx(task,IntPtr.Zero,"TrayNotifyWnd",null); DockRect t;
    if(h!=IntPtr.Zero&&MusicDockNative.IsWindowVisible(h)&&MusicDockNative.GetWindowRect(h,out t))occ.Add(new Gap((vert?t.T:t.L)-5,(vert?t.B:t.R)+5,0));
    foreach(AutomationElement e in bar.FindAll(sc,new PropertyCondition(id,"SystemTrayIcon"))){var p=e.Current;if(!p.IsOffscreen)add(p.BoundingRectangle);}
   }
   var result=new List<Gap>();int edge=a+5;
   Action<int> gap=end=>{end=Math.Min(end,b-5);int avail=end-edge;if(avail>=minimum){int n=Math.Min(avail,preferred);result.Add(new Gap(edge,end-n,n));}};
   foreach(var i in occ.OrderBy(v=>v.A)){if(i.B<=a||i.A>=b)continue;gap(i.A);edge=Math.Max(edge,i.B);}
   gap(b-5);return result;
  }catch{return null;}
 }
 bool Bar(out IntPtr task,out DockRect r) {
  task=MusicDockNative.FindWindow("Shell_TrayWnd",null);r=new DockRect();
  if(task==IntPtr.Zero||!MusicDockNative.IsWindowVisible(task)||MusicDockNative.BarCloaked(task)||!MusicDockNative.GetWindowRect(task,out r))return false;
  bool v=Vertical(r);int raw=v?r.R-r.L:r.B-r.T;
  int sw=MusicDockNative.GetSystemMetrics(0),sh=MusicDockNative.GetSystemMetrics(1);
  r.L=Math.Max(0,r.L);r.T=Math.Max(0,r.T);r.R=Math.Min(sw,r.R);r.B=Math.Min(sh,r.B);
  return (v?r.B-r.T:r.R-r.L)>=200&&MusicDockNative.HasBarHeight(raw,v?r.R-r.L:r.B-r.T)&&!MusicDockNative.CoversBar(task,hwnd,r,sw,sh);
 }
 void ArmRendering(){
  if(rendering||check)return;
  rendering=true;lastRenderSample=TimeSpan.MinValue;lastFramePulse=DateTime.UtcNow;
  System.Windows.Media.CompositionTarget.Rendering+=OnFrame;
 }
 void StopRendering(){if(!rendering)return;rendering=false;System.Windows.Media.CompositionTarget.Rendering-=OnFrame;}
 void OnFrame(object o,EventArgs e){
  var frameArgs=e as RenderingEventArgs;if(frameArgs==null||frameArgs.RenderingTime==lastRenderSample)return;
  lastRenderSample=frameArgs.RenderingTime;lastFramePulse=DateTime.UtcNow;Tick();
 }
 static double DragCoordinate(double current,double target,double dt,double scale) {
  double step=Math.Max(1,3.8*scale*dt), delta=target-current;
  return Math.Abs(delta)<=step?target:current+Math.Sign(delta)*step;
 }
 void ShowGlass(bool on){
  if(glass==IntPtr.Zero||glassShown==on)return;
  PlayerBackdropNative.ShowWindow(glass,on?4:0);glassShown=on;
 }
 void Suppress(){
  if(leftHeld)DropGrab(false);
  expanded=false;animation=0;hoverStart=DateTime.MinValue;lastLayout=null;
  if(Window.IsVisible)Window.Hide();
  ShowGlass(false);StopRendering();
 }
 void Tick(){
  if(hwnd==IntPtr.Zero)return;DateTime now=DateTime.UtcNow;double dt=Clamp((now-instant).TotalMilliseconds,0,26);instant=now;
  if(now>=nextBarRead){
   barOk=Bar(out cachedTask,out cachedBar);nextBarRead=now.AddMilliseconds(60);
   shellOverDock=barOk&&MusicDockNative.TaskbarOccludesOverlay(hwnd,cachedTask);
   hasShellFlyout=shellOverDock&&MusicDockNative.ShellFlyoutRect(out activeShellFlyout);
  }
  if(!barOk){Suppress();return;} IntPtr task=cachedTask;DockRect bar=cachedBar;
  bool v=Vertical(bar),lo=v?bar.L+bar.R<MusicDockNative.GetSystemMetrics(0):bar.T+bar.B<MusicDockNative.GetSystemMetrics(1);
  string key=v?(lo?"DockLeft":"DockRight"):(lo?"DockTop":"DockBottom");
  if(sideKey!=key){escapeCross=escapeAlong=0;sideKey=key;offset=prefs.N[key]<0?56:prefs.N[key];current=length=double.NaN;velocity=0;expanded=false;animation=0;gaps=null;SetOrientation(v);}
  vertical=v;low=lo;dpi=Math.Max(96,MusicDockNative.GetDpiForWindow(hwnd))/96.0;
  int a=v?bar.T:bar.L,b=v?bar.B:bar.R;int size=Math.Min((int)Math.Round(40*dpi),v?bar.R-bar.L:bar.B-bar.T),ideal=Math.Min(b-a,(int)Math.Round((v?138:260)*dpi)),minimum=(int)Math.Round((v?106:202)*dpi);
  bool apps=prefs.F["OverlapApplications"], trayOverlap=prefs.F["OverlapTray"];
  string freshKey=String.Join(",",bar.L,bar.T,bar.R,bar.B,ideal,minimum,apps,trayOverlap);
  if(scan!=null&&scan.IsCompleted){var ss=scan.Result;scan=null;if(ss.Key==freshKey&&ss.Result!=null)gaps=ss.Result;}
  if(scan==null&&(freshKey!=scanKey||(now-lastRescan).TotalMilliseconds>=210)){
   if(freshKey!=scanKey)gaps=null;lastRescan=now;scanKey=freshKey;var copy=bar;var hTask=task;
   scan=Task.Run(()=>new Scan{Key=freshKey,Result=ScanBar(copy,hTask,ideal,minimum,apps,trayOverlap)});
  }
  bool nominalGap=gaps!=null&&gaps.Count>0;
  if(!nominalGap&&!shellOverDock&&Math.Abs(escapeCross)<.25){Suppress();return;}
  MusicDockNative.Point p;bool cursor=MusicDockNative.GetCursorPos(out p);var pointer=new Point(p.X,p.Y);
  if(dragging&&cursor)offset=Math.Max(0,offsetAtPress+(vertical?p.Y:p.X)-anchor);
  var wanted=a+offset;var hit=nominalGap?gaps.OrderBy(g=>Math.Abs(Clamp(wanted,g.A,g.B)-wanted)).First():new Gap(a,b-ideal,ideal);double target=Clamp(wanted,hit.A,hit.B);
  if(double.IsNaN(current)||!Window.IsVisible){current=target;length=hit.Length;velocity=0;}
  else if(dragging){current=DragCoordinate(current,target,dt,dpi);velocity=0;}
  else{double k=.023,d=current-target,A=velocity+k*d,E=Math.Exp(-k*dt);current=target+(d+A*dt)*E;velocity=(velocity-k*A*dt)*E;if(Math.Abs(current-target)<.4&&Math.Abs(velocity)<.025)current=target;}
  length=Math.Abs(length-hit.Length)<.45?hit.Length:Blend(length,hit.Length,1-Math.Exp(-dt/48));
  double main=Clamp(Math.Round(current),a,b-Math.Round(length));double cross=(v?bar.L:bar.T)+Math.Floor(((v?bar.R-bar.L:bar.B-bar.T)-size)/2.0);
  var lift=shellOverDock?EscapePocket(bar,v,lo,main,cross,Math.Round(length),size,dpi,hasShellFlyout,activeShellFlyout):new Point(main,cross);
  bool waitForDock=!nominalGap&&!shellOverDock&&Math.Abs(escapeCross)>=.25;
  double alongTarget=waitForDock?escapeAlong:lift.X-main,crossTarget=waitForDock?escapeCross:lift.Y-cross;
  escapeAlong=GlideEscape(escapeAlong,alongTarget,dt);escapeCross=GlideEscape(escapeCross,crossTarget,dt);
  double actualMain=Math.Round(Clamp(main+escapeAlong,a,b-Math.Round(length))),actualCross=Math.Round(cross+escapeCross);
  x=v?actualCross:actualMain;y=v?actualMain:actualCross;w=v?size:Math.Round(length);h=v?Math.Round(length):size;
  
  bool dock=cursor&&new WRect(x,y,w,h).Contains(pointer);
  Idle(now,dock);
  bool inside=cursor&&!hidden&&(painted.Contains(pointer)||dock);
  bool hot=inside&&(v?!seek.IsMouseOver:coverFrame.IsMouseOver||trackShell.IsMouseOver&&!seek.IsMouseOver);
  if(now>=dragHoverResume&&!leftHeld&&!seek.IsMouseCaptured&&!volume.IsMouseCaptured) {
   if(expanded){if(inside)hoverLast=now;if((now-hoverLast).TotalMilliseconds>=235){expanded=false;hoverStart=DateTime.MinValue;}}
   else if(hot){if(hoverStart==DateTime.MinValue)hoverStart=now;if((now-hoverStart).TotalMilliseconds>=prefs.N[v?"VerticalDelay":"HorizontalDelay"]){expanded=true;hoverLast=now;}}
   else hoverStart=DateTime.MinValue;
  }
  double dtPaint=Clamp((now-rendered).TotalMilliseconds,0,90);rendered=now;double goal=expanded&&!hidden?1:0;
  animation=Math.Abs(animation-goal)<.008?goal:Blend(animation,goal,1-Math.Exp(-dtPaint/42));
  double cap=ExpansionCap(v,dpi,audio.Count);
  visibleCap=double.IsNaN(visibleCap)||animation<.005||Math.Abs(visibleCap-cap)<.4?cap:Blend(visibleCap,cap,1-Math.Exp(-dtPaint/56));
  bounds=BackingWindow(x,y,w,h,v,lo,dpi);
  Paint(cap,visibleCap);
  Window.Opacity=hidden?0:1;
  if(!Window.IsVisible){Window.Show();hadPosition=false;MusicDockNative.SetOverlayStyle(hwnd);}
  bool useGlass=glass!=IntPtr.Zero&&!hidden;
  bool sameSize=hadPosition&&previousW==bounds.Width&&previousH==bounds.Height&&placedGlass==useGlass&&placedHidden==hidden;
  bool place=!sameSize||previousX!=bounds.X||previousY!=bounds.Y;
  if(place){
   int px=(int)bounds.X,py=(int)bounds.Y,pw=(int)bounds.Width,ph=(int)bounds.Height;
   bool placed=false;
   if(useGlass)placed=MusicDockNative.MoveDockPair(hwnd,glass,new IntPtr(-1),px,py,pw,ph,sameSize);
   if(!placed){
    placed=MusicDockNative.SetWindowPos(hwnd,new IntPtr(-1),px,py,pw,ph,sameSize?0x215u:0x210u);
    if(placed&&useGlass)placed=PlayerBackdropNative.SetWindowPos(glass,hwnd,px,py,pw,ph,sameSize?0x255u:0x250u);
   }
   if(placed){previousX=bounds.X;previousY=bounds.Y;previousW=bounds.Width;previousH=bounds.Height;placedGlass=useGlass;placedHidden=hidden;hadPosition=true;}
  }
  if(now>=nextLayerCheck){nextLayerCheck=now.AddMilliseconds(110);MusicDockNative.RestoreDockOrderAfterShell(hwnd,task);MusicDockNative.EnsureDockLayers(hwnd,task);}
  bool motion=leftHeld||Math.Abs(escapeAlong-alongTarget)>.2||Math.Abs(escapeCross-crossTarget)>.2||Math.Abs(visibleCap-cap)>.4||Math.Abs(animation-goal)>.0001||Math.Abs(current-target)>.01||Math.Abs(length-hit.Length)>.01;
  if(motion)ArmRendering();else StopRendering();
  foreach(var m in marquee)m.Apply();
 }
 static double GlideEscape(double from,double to,double elapsed){
  if(Math.Abs(from-to)<.28)return to;
  return Blend(from,to,1-Math.Exp(-elapsed/48.0));
 }
 static Point EscapePocket(DockRect bar,bool vertical,bool near,double main,double cross,double length,double size,double scale,bool hasPanel,DockRect panel){
  double gap=Math.Max(4,Math.Round(6*scale));
  double nearBar=vertical?bar.R:bar.B,farBar=vertical?bar.L:bar.T;
  double crossGoal=near?nearBar+gap:farBar-size-gap;
  if(!hasPanel)return new Point(main,crossGoal);
  double crossLow=vertical?panel.L:panel.T,crossHigh=vertical?panel.R:panel.B;
  double panelLow=vertical?panel.T:panel.L,panelHigh=vertical?panel.B:panel.R;
  double low=vertical?bar.T:bar.L,high=(vertical?bar.B:bar.R)-length;
  if(crossGoal+size<=crossLow||crossGoal>=crossHigh||main+length<=panelLow||main>=panelHigh)return new Point(main,crossGoal);
  double before=panelLow-length-gap,after=panelHigh+gap;
  bool fitsBefore=before>=low&&before<=high,fitsAfter=after>=low&&after<=high;
  if(fitsBefore||fitsAfter){
   double along=fitsBefore&&(!fitsAfter||Math.Abs(main-before)<=Math.Abs(main-after))?before:after;
   return new Point(along,crossGoal);
  }
  return new Point(main,Math.Max(0,near?crossHigh+gap:crossLow-size-gap));
 }
 void Idle(DateTime now,bool inside){
  int state=selected==null?2:selected.Playing?0:1;
  if(state!=idleMode){idleMode=state;inactiveSince=now;revealed=false;hidden=false;}
  if(!prefs.F["IdleHide"]||state==0){hidden=false;hoverWas=inside;return;}
  int limit=prefs.N[state==2?(revealed?"EmptyPeek":"EmptyHide"):(revealed?"PausedPeek":"PausedHide")];
  if(!hidden&&(now-inactiveSince).TotalSeconds>=limit&&!leftHeld&&!seek.IsMouseCaptured&&!volume.IsMouseCaptured)hidden=true;
  else if(hidden&&inside&&!hoverWas){hidden=false;revealed=true;inactiveSince=now;}
  hoverWas=inside;
 }
 static WRect Box(double x,double y,double w,double h,double e,bool vert,bool low){
  if(vert)return new WRect(low?x:x-e,y,w+e,h);
  return new WRect(x,low?y:y-e,w,h+e);
 }
 void SetOrientation(bool vertical){
  double degrees=vertical?90:0;compact.LayoutTransform=new RotateTransform(degrees);
  coverApp.VerticalAlignment=vertical?VerticalAlignment.Top:VerticalAlignment.Bottom;coverApp.Margin=vertical?new Thickness(0,-3,-2,0):new Thickness(0,0,-2,-3);coverApp.RenderTransformOrigin=new Point(.5,.5);coverApp.RenderTransform=new RotateTransform(-degrees);
  var c=((Grid)trackShell.Parent).ColumnDefinitions;
  c[2].Width=new GridLength(vertical?0:23);c[3].Width=new GridLength(vertical?0:30);c[4].Width=new GridLength(vertical?0:23);
  trackShell.Margin=vertical?new Thickness(4,0,9,0):new Thickness(3,0,5,0);
  foreach(var z in new FrameworkElement[]{prev,toggle,next,track,marquee[0].Copy})z.Visibility=vertical?Visibility.Collapsed:Visibility.Visible;
  trackShell.RowDefinitions[0].Height=vertical?new GridLength(0):new GridLength(1,GridUnitType.Star);
  trackShell.RowDefinitions[1].Height=vertical?new GridLength(1,GridUnitType.Star):new GridLength(14);
  foreach(var z in new FrameworkElement[]{coverFrame,prev,toggle,next}){z.RenderTransformOrigin=new Point(.5,.5);z.RenderTransform=new RotateTransform(-degrees);}
  seekRotation.Angle=degrees;lastLayout=null;
 }
 static double ExpansionCap(bool v,double dpi,int count){return Math.Round((v?402:103+ListHeight(count))*dpi);}
 static WRect BackingWindow(double x,double y,double w,double h,bool v,bool low,double scale){return Box(x,y,w,h,ExpansionCap(v,scale,3),v,low);}
 void Paint(double cap,double? clipCap=null){
  var box=Box(x,y,w,h,(clipCap??cap)*animation,vertical,low);painted=box;
  var full=Box(x,y,w,h,cap,vertical,low);
  double bx=(x-bounds.X)/dpi,by=(y-bounds.Y)/dpi,bw=w/dpi,bh=h/dpi,extent=cap/dpi;
  string key=String.Join(",",bw,bh,bx,by,extent,vertical,low,audio.Count);
  double end=Math.Max(20,(vertical?bh-18:bw-24));
  if(lastLayout!=key){
   lastLayout=key;dragScale.CenterX=bx+bw/2;dragScale.CenterY=by+bh/2;
   stage.Width=body.Width=outline.Width=bounds.Width/dpi;stage.Height=body.Height=outline.Height=bounds.Height/dpi;
   compact.Width=vertical?bh:bw;compact.Height=vertical?bw:bh;At(compact,bx,by);
   int n=vertical?Math.Min(audio.Count,Math.Max(0,(int)Math.Floor((bh-34)/38))):audio.Count;double listHeight=ListHeight(n);
   side.Width=vertical?216:bw;side.Height=vertical?bh:95;side.Padding=vertical?new Thickness(12,9,12,9):new Thickness(12,7,12,9);
   if(vertical){double origin=(full.X-bounds.X)/dpi+(low?bw:0);At(side,origin+(low?0:186),0);At(sources,origin+(low?221:6),5);sources.Width=175;}
   else {double origin=(full.Y-bounds.Y)/dpi+(low?bh:0);At(side,0,origin+(low?0:listHeight+8));At(sources,12,origin+(low?99:4));sources.Width=Math.Max(0,bw-24);}
   sources.Height=listHeight;seek.Width=end;At(seek,0,0);
  }
  double rad=Math.Min(Math.Min(box.Width,box.Height)/(2*dpi),prefs.N["CornerRadius"]);
  shape.RadiusX=shape.RadiusY=rad;shape.Rect=new WRect((box.X-bounds.X)/dpi+.5,(box.Y-bounds.Y)/dpi+.5,Math.Max(1,box.Width/dpi-1),Math.Max(1,box.Height/dpi-1));
  compact.Opacity=Math.Max(0,1-animation*1.35);compact.IsHitTestVisible=animation<.75||dragging;
  side.Opacity=Clamp((animation-.23)/.72,0,1);side.IsHitTestVisible=animation>.65;
  sources.Visibility=animation>.16?Visibility.Visible:Visibility.Collapsed;sources.Opacity=Clamp((animation-.35)/.60,0,1);sources.IsHitTestVisible=animation>.74;
  double ratio=Blend(Math.Max(20,vertical?bh-53:bw-128),end,animation)/end;
  if(vertical){seekScale.ScaleX=1;seekScale.ScaleY=ratio;seekMove.X=bx+(bw-17)/2;seekMove.Y=by+Blend(43,9,animation);}
  else{seekScale.ScaleX=ratio;seekScale.ScaleY=1;seekMove.X=bx+Blend(43,12,animation);seekMove.Y=by+Blend(bh-18,(bh-17)/2,animation);}
  Blur(box,rad*dpi);
 }
 void Blur(WRect rect,double radius){
  double strength=prefs.N["BlurStrength"];
  if(check||strength<=0){if(glass!=IntPtr.Zero)StopGlass();return;}
  if(hidden){ShowGlass(false);return;}
  if(glass==IntPtr.Zero&&!StartGlass())return;
  try {
   var size=new Vec2((float)rect.Width,(float)rect.Height);var r=(float)radius;
      if(glassSize!=size){glassSize=size;glassShape.Size=size;sprite.Size=size;}
   if(glassRadius!=r){glassRadius=r;glassShape.CornerRadius=new Vec2(r,r);}
   Vec3 local=new Vec3((float)(rect.X-bounds.X),(float)(rect.Y-bounds.Y),0);
   if(glassOffset!=local){glassOffset=local;sprite.Offset=local;}
   float amount=(float)(.24+21*Math.Pow(Clamp(strength,0,100)/100,1.35));if(effect!=null&&lastAmount!=amount){effect.Properties.InsertScalar("Gaussian.Amount",amount);lastAmount=amount;}
   ShowGlass(true);
  }catch{StopGlass();}
 }
 DateTime nextGlassTry; Exception glassFailure;
 bool rendering,barOk,glassShown,hadPosition,placedGlass,placedHidden;
 TimeSpan lastRenderSample=TimeSpan.MinValue;
 DateTime lastFramePulse,nextBarRead,nextLayerCheck;
 DockRect cachedBar,activeShellFlyout; IntPtr cachedTask;
 bool shellOverDock,hasShellFlyout;
 double escapeCross,escapeAlong;
 double previousW,previousH,previousX,previousY,glassRadius=-1;
 Vec2 glassSize; Vec3 glassOffset;
 bool StartGlass(){
  if(DateTime.UtcNow<nextGlassTry)return false;nextGlassTry=DateTime.UtcNow.AddSeconds(3);
  try{
   if(compositor==null){
    if(queue==IntPtr.Zero){var q=new PlayerBackdropNative.Q{Size=12,ThreadType=2,ApartmentType=2};Marshal.ThrowExceptionForHR(PlayerBackdropNative.CreateDispatcherQueueController(q,out queue));}
    compositor=new Compositor();
   }
   glassShape=compositor.CreateRoundedRectangleGeometry();sprite=compositor.CreateSpriteVisual();sprite.Clip=compositor.CreateGeometricClip(glassShape);
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("MiniPlayer.Effects.dll"))
   using(var ms=new MemoryStream()){
    stream.CopyTo(ms);var effectType=Assembly.Load(ms.ToArray()).GetType("MiniMusicPlayerGaussian",true);
    effect=(CompositionEffectBrush)effectType.GetMethod("Create",BindingFlags.Public|BindingFlags.Static).Invoke(null,new object[]{compositor,false});
   }
   sprite.Brush=effect;glass=PlayerBackdropNative.Helper(0,0,1,1);
   if(glass==IntPtr.Zero)throw new InvalidOperationException("Backdrop window");
   glassTarget=PlayerBackdropNative.Attach(compositor,glass,sprite);MusicDockNative.SetBackdropForEvents(glass);lastAmount=-1;return true;
  }catch(Exception e){glassFailure=e;StopGlass();return false;}
 }
 void StopGlass(){
  MusicDockNative.SetBackdropForEvents(IntPtr.Zero);
  if(glass!=IntPtr.Zero)PlayerBackdropNative.DestroyWindow(glass);
  glass=IntPtr.Zero;glassTarget=null;glassShown=false;glassSize=new Vec2();glassOffset=new Vec3();glassRadius=-1;
  if(sprite!=null){sprite.Dispose();sprite=null;}if(effect!=null){effect.Dispose();effect=null;}if(glassShape!=null){glassShape.Dispose();glassShape=null;}
 }
 internal string Check(){
  if(Window.ShowInTaskbar||Window.WindowStyle!=WindowStyle.None||seek.Template==null||list.ItemTemplate==null||list.ItemContainerStyle==null)throw new InvalidOperationException("Overlay template");
  x=10;y=550;w=260;h=40;dpi=1;low=false;vertical=false;bounds=Box(x,y,w,h,121,false,false);animation=0;Paint(121);
  if(shape.Rect.Height!=39)throw new InvalidOperationException("Compact geometry");
  animation=1;Paint(121);if(shape.Rect.Height!=160)throw new InvalidOperationException("Expanded geometry");
  SetOrientation(true);vertical=true;low=true;w=40;h=138;bounds=Box(x,y,w,h,402,true,true);Paint(402);if(shape.Rect.Width!=441)throw new InvalidOperationException("Vertical geometry");
  var settingsCheck=Load<Window>("Settings.xaml");var paletteCheck=Load<Window>("Palette.xaml");
  if(Name<Slider>(settingsCheck,"BlurStrength")==null||Name<Grid>(paletteCheck,"ColorPlane")==null)throw new InvalidOperationException("Settings templates");
  settings=settingsCheck;SettingsAppearance();settings=null;
audio=new List<AudioRow>{new AudioRow{Key=1,Title="First",Artist="Artist",Source="Mock1"},new AudioRow{Key=2,Title="Second",Artist="",Source="Mock2"}};
Choose(1);Choose(2);if(pinned!=2||selected.Key!=2||list.SelectedIndex!=1||track.Text!="Second"||sideTitle.Text!="Second")throw new InvalidOperationException("Source selection");
try{
 if(!StartGlass())throw new InvalidOperationException("Gaussian backdrop",glassFailure);
 effect.Properties.InsertScalar("Gaussian.Amount",4.0f);
 var r=effect.Properties.TryGetScalar("Gaussian.Amount",out lastAmount);
 if(Math.Abs(lastAmount-4)>0.01)throw new InvalidOperationException("Gaussian radius");
}finally{
 StopGlass();if(compositor!=null)compositor.Dispose();if(queue!=IntPtr.Zero){Marshal.Release(queue);queue=IntPtr.Zero;}
}
if(DragCoordinate(100,114,8,1)!=114||DragCoordinate(100,300,8,1)<=100||DragCoordinate(100,300,8,1)>=150||DragCoordinate(300,100,8,1)>=300)throw new InvalidOperationException("Drag interpolation");
if(!(track.RenderTransform is TranslateTransform)||!(sideTitle.RenderTransform is TranslateTransform)||!track.HasAnimatedProperties||!sideTitle.HasAnimatedProperties||sideTitleOut.Text!="First")throw new InvalidOperationException("Track transition was not animated");
var previousRows=audio.ToArray();var missing=AdoptRows(new List<AudioRow>{previousRows[0]},DateTime.UtcNow);
if(missing.Count!=2||missing[1].Key!=2)throw new InvalidOperationException("Temporary media gap collapsed the list");
if(artAttempts!=1||shownArtKey==currentTrackKey||artNextTry<=DateTime.UtcNow||CoverRetryDelay(7)>TimeSpan.FromSeconds(3))throw new InvalidOperationException("Cover retry");
  vertical=false;low=false;x=20;y=950;w=260;h=40;dpi=1;
  bounds=BackingWindow(x,y,w,h,vertical,low,dpi);animation=1;
  audio=new List<AudioRow>{new AudioRow{Key=10,Title="A",Artist="",Source="Chrome.exe"}};
  Paint(ExpansionCap(false,1,1));var anchor=Canvas.GetTop(compact);var cardAnchor=Canvas.GetTop(side);var frameOrigin=bounds.Y;
  audio.Add(new AudioRow{Key=12,Title="B",Artist="",Source="Mock"});
  bounds=BackingWindow(x,y,w,h,vertical,low,dpi);Paint(ExpansionCap(false,1,2));
  if(frameOrigin!=bounds.Y||anchor!=Canvas.GetTop(compact)||cardAnchor!=Canvas.GetTop(side))throw new InvalidOperationException("Track update moved dock anchor");
  var outgoing=new AudioRow{Key=20,Title="Old",Artist="",Source="MSEdge",Playing=true};
  var incoming=new AudioRow{Key=21,Title="New",Artist="",Source="msedge.exe",Playing=true};
  var t=DateTime.UtcNow;
  audio=new List<AudioRow>{outgoing};pinned=20;
  if(AdoptRows(new List<AudioRow>{outgoing,incoming},t).Count!=1)throw new InvalidOperationException("Transient browser session duplicated");
  if(AdoptRows(new List<AudioRow>{outgoing,incoming},t.AddMilliseconds(700)).Count!=1)throw new InvalidOperationException("Transient browser session escaped after 400ms");
  var steady=AdoptRows(new List<AudioRow>{outgoing,incoming},t.AddMilliseconds(1450));
  if(steady.Count!=2)throw new InvalidOperationException("Distinct playing tabs were merged");
  var replacement=AdoptRows(new List<AudioRow>{incoming},t.AddMilliseconds(1480));
  if(replacement.Count!=1||replacement[0].Key!=21||pinned!=21)throw new InvalidOperationException("Browser replacement did not preserve source selection");
  audio=new List<AudioRow>{outgoing};outgoing.Playing=false;pinned=20;
  var handoff=AdoptRows(new List<AudioRow>{outgoing,incoming},t.AddSeconds(2),21);
  if(handoff.Count!=1||handoff[0].Key!=21||pinned!=21)throw new InvalidOperationException("Active browser handoff added an outgoing card");
  audio.Clear();firstSourceCandidate.Clear();confirmedSourceExtras.Clear();
  if(AdoptRows(new List<AudioRow>{outgoing,incoming},t.AddSeconds(3),21).Count!=1)throw new InvalidOperationException("First snapshot flashed a duplicate");
  var yaOld=new AudioRow{Key=30,Title="Old Yandex",Artist="",Source="ru.yandex.desktop.music.mod",Playing=true};
  var yaNew=new AudioRow{Key=31,Title="New Yandex",Artist="",Source="ru.yandex.desktop.music.mod",Playing=true};
  audio=new List<AudioRow>{yaOld,incoming};pinned=30;firstSourceCandidate.Clear();confirmedSourceExtras.Clear();
  var both=AdoptRows(new List<AudioRow>{yaOld,yaNew,incoming},t.AddSeconds(4));
  if(both.Count!=2||both[0].Key!=30||both[1].Key!=21)throw new InvalidOperationException("Yandex transient source duplicated or Edge was removed");
  var yaHandoff=AdoptRows(new List<AudioRow>{yaNew,incoming},t.AddSeconds(4.4));
  if(yaHandoff.Count!=2||yaHandoff[0].Key!=31||yaHandoff[1].Key!=21||pinned!=31)throw new InvalidOperationException("Yandex source did not replace in place");
  var a=new AudioRow{Key=40,Title="App old",Artist="",Source="OtherPlayer.App",Playing=false};
  var b=new AudioRow{Key=41,Title="App new",Artist="",Source="OtherPlayer.APP",Playing=true};
  audio=new List<AudioRow>{a};
  var single=AdoptRows(new List<AudioRow>{a,b},t.AddSeconds(5),41);
  if(single.Count!=1||single[0].Key!=41)throw new InvalidOperationException("Non-browser application added a duplicate");
    CheckSeek();
  x=10;y=800;w=260;h=40;dpi=1;low=false;vertical=false;animation=1;expanded=true;offset=70;
  bounds=BackingWindow(x,y,w,h,vertical,low,dpi);Paint(ExpansionCap(false,1,1));
  if(StartGrab(new Point(34,765),true)||!StartGrab(new Point(34,765),false))throw new InvalidOperationException("Expanded grab did not protect interactive controls");
  if(MoveGrab(new Point(36,765))||!expanded||!MoveGrab(new Point(80,765))||expanded||!dragging||Math.Abs(offset-116)>.01)throw new InvalidOperationException("Expanded player did not collapse and follow drag");
  if(!MoveGrab(new Point(94,765))||Math.Abs(offset-130)>.01)throw new InvalidOperationException("Drag did not survive collapse");
  DropGrab(true);if(leftHeld||dragging||expanded)throw new InvalidOperationException("Drag end re-opened overlay");
    next.IsEnabled=true;sideToggle.IsEnabled=true;animation=0;expanded=false;Paint(ExpansionCap(false,1,1));
  if(!StartGrab(new Point(34,825),false,next)||DropGrab(true,next)!=next||expanded)throw new InvalidOperationException("Compact transport click was lost");
  if(!StartGrab(new Point(34,825),false,next)||!MoveGrab(new Point(75,825))||DropGrab(true,next)!=null)throw new InvalidOperationException("Compact transport drag invoked its action");
  animation=1;expanded=true;Paint(ExpansionCap(false,1,1));
  if(!StartGrab(new Point(34,765),false,sideToggle)||DropGrab(true,sideToggle)!=sideToggle||!expanded)throw new InvalidOperationException("Expanded transport click was lost");
  if(!StartGrab(new Point(34,765),false,sideToggle)||!MoveGrab(new Point(75,765))||DropGrab(true,sideToggle)!=null||expanded)throw new InvalidOperationException("Expanded transport drag invoked its action or stayed open");
  var bottomBar=new DockRect{L=0,R=1920,T=1030,B=1080};
  var popup=new DockRect{L=1450,R=1920,T=720,B=1030};
  var unobstructed=EscapePocket(bottomBar,false,false,620,1035,260,40,1,false,popup);
  var avoidPopup=EscapePocket(bottomBar,false,false,1570,1035,260,40,1,true,popup);
  var leftBar=new DockRect{L=0,R=50,T=0,B=1080};
  var leftPocket=EscapePocket(leftBar,true,true,250,5,138,40,1,false,new DockRect());
  if(unobstructed.X!=620||unobstructed.Y!=984||avoidPopup.X+260>1450||avoidPopup.Y!=984||leftPocket.X!=250||leftPocket.Y!=56)throw new InvalidOperationException("Taskbar escape geometry");
  if(!MusicDockNative.HigherTaskbarBand(6,1,true)||MusicDockNative.HigherTaskbarBand(1,1,true)||MusicDockNative.HigherTaskbarBand(0,1,true))throw new InvalidOperationException("Taskbar band gate");
  double moved=GlideEscape(0,-51,16),back=GlideEscape(moved,0,16);
  if(moved>=0||moved<=-51||back<=moved||back>=0)throw new InvalidOperationException("Taskbar escape was not animated");
  var testIcon=new DrawingImage(new GeometryDrawing(Brushes.White,null,Geometry.Parse("M0,0 L2,0 L2,2 Z")));
  DisplayHeader(new AudioRow{Key=999,Title="Browser track",Artist="music.yandex.ru",Source="MSEdge",AppIcon=testIcon});
  if(coverApp.Source!=testIcon||sideApp.Source!=testIcon)throw new InvalidOperationException("Browser icon was replaced by a site icon");
  Badge(null);if(coverApp.Source!=null||sideApp.Source!=null)throw new InvalidOperationException("Stale source icon");
  return "BROWSER_APP_ICON_ONLY_OK\nSYSTEM_TASKBAR_ESCAPE_OK\nTRANSPORT_CLICK_VS_DRAG_OK\nEXPANDED_DRAG_COLLAPSE_OK\nSEEK_STALE_POSITION_AND_ACK_OK\nSEEK_EDGE_ZERO_OK\nYANDEX_SOURCE_HANDOFF_OK\nAPP_SOURCE_HANDOFF_OK\nDOCK_ANCHOR_STABLE_OK\nBROWSER_SOURCE_HANDOFF_OK\nTRACK_CROSSFADE_OK\nTEMPORARY_SESSION_GAP_LAYOUT_OK\nCOVER_RETRY_ARMED_OK\nDRAG_FRAME_STEP_OK\nTITLE_WITHOUT_COVER_OK\nORIGINAL_WPF_XAML_OK\nDOCK_GEOMETRY_OK\nSETTINGS_AND_PALETTE_XAML_OK\nSOURCE_SELECTION_OK\nGAUSSIAN_BACKDROP_OK\n";
 }
}
}
