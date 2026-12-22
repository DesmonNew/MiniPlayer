using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace MiniPlayer {
internal sealed class Pref {
 internal readonly Dictionary<string,int> N=new Dictionary<string,int>{{"BlurStrength",100},{"TintOpacity",0},{"CornerRadius",10},{"HorizontalDelay",500},{"VerticalDelay",200},{"EmptyHide",10},{"EmptyPeek",15},{"PausedHide",60},{"PausedPeek",60},{"DockBottom",-1},{"DockTop",-1},{"DockLeft",-1},{"DockRight",-1}};
 internal readonly Dictionary<string,bool> F=new Dictionary<string,bool>{{"IdleHide",true},{"SeekTrackColor",true},{"BackgroundTrackColor",false},{"BackgroundTint",true},{"OverlapApplications",false},{"OverlapTray",false}};
 internal string Seek="#E3E3EE", Background="#FFFFFF";
 readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MiniPlayer","Settings.json");
 readonly JavaScriptSerializer json=new JavaScriptSerializer();
 Dictionary<string,object> saved=new Dictionary<string,object>();
 readonly bool test;
 internal Pref(bool test) {
  this.test=test;if(test)return;
  try {
   saved=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(file))??saved;
   foreach(var k in new List<string>(N.Keys)){object o;int n;if(!saved.TryGetValue(k,out o)||!Int32.TryParse(Convert.ToString(o),out n))continue;
    int lower=k.StartsWith("Dock")?-1:k.EndsWith("Hide")||k.EndsWith("Peek")?1:0;
    int upper=k.StartsWith("Dock")?20000:k=="CornerRadius"?28:k=="BlurStrength"||k=="TintOpacity"?100:k.EndsWith("Delay")?5000:3600;
    N[k]=Math.Max(lower,Math.Min(upper,n));}
   foreach(var k in new List<string>(F.Keys)){object o;if(saved.TryGetValue(k,out o)&&o is bool)F[k]=(bool)o;}
   object v;if(saved.TryGetValue("SeekColor",out v))Seek=Hex(v,Seek);if(saved.TryGetValue("BackgroundColor",out v))Background=Hex(v,Background);
   if(!F["BackgroundTint"]&&N["BlurStrength"]==0)N["BlurStrength"]=100;
   else if(F["BackgroundTint"]&&saved.TryGetValue("Blur",out v)&&v is bool&&!(bool)v)N["BlurStrength"]=0;
  }catch{}
 }
 internal static string Hex(object value,string fallback){var s=Convert.ToString(value);return System.Text.RegularExpressions.Regex.IsMatch(s,@"^#[0-9A-Fa-f]{6}$")?s.ToUpperInvariant():fallback;}
 internal void Save() {
  if(test)return;
  foreach(var x in N)saved[x.Key]=x.Value;foreach(var x in F)saved[x.Key]=x.Value;
  saved["SeekColor"]=Seek;saved["BackgroundColor"]=Background;saved["Blur"]=N["BlurStrength"]>0;
  Directory.CreateDirectory(Path.GetDirectoryName(file));string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{File.WriteAllText(temp,json.Serialize(saved));if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}
  finally{if(File.Exists(temp))File.Delete(temp);}
 }
}
internal sealed partial class ParityPlayer {
 Window settings;bool settingsSync,dirty;
 static string StartupPath { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"Mini Player.lnk");} }
 static string Binary {get {return Assembly.GetExecutingAssembly().Location;}}
 static string StartupName {get {return Path.GetFileName(StartupPath);}}
 static string StartupApproved=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int id,ref int value,int len);
 static void Dark(Window window){window.SourceInitialized+=(o,e)=>{int i=1;DwmSetWindowAttribute(new WindowInteropHelper(window).Handle,20,ref i,4);};}
 void QueueSave(){if(check)return;dirty=true;delayedSave.Stop();delayedSave.Start();}
 void Persist(){try{prefs.Save();dirty=false;if(settings!=null)Name<TextBlock>(settings,"SaveHint").Text="";}catch{if(settings!=null)Name<TextBlock>(settings,"SaveHint").Text="Не удалось сохранить настройки";}}
 void PersistIfDirty(){if(dirty)Persist();}
 static void AnimateBrush(FrameworkElement control,DependencyProperty p,Color value,bool animate){
  var old=control.GetValue(p) as SolidColorBrush;
  var b=new SolidColorBrush(value);if(animate&&old!=null&&old.Color!=value)b.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(old.Color,value,TimeSpan.FromMilliseconds(170)){FillBehavior=FillBehavior.Stop});control.SetValue(p,b);
 }
 void Accent(string k,Color c,bool animate){var old=Window.Resources[k] as SolidColorBrush; var brush=new SolidColorBrush(c);if(animate&&old!=null&&old.Color!=c)brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(old.Color,c,TimeSpan.FromMilliseconds(155)){FillBehavior=FillBehavior.Stop});Window.Resources[k]=brush;side.Resources[k]=brush;}
 void ApplyAppearance(bool smooth){
  Color c=prefs.F["SeekTrackColor"]?coverColor:B(prefs.Seek).Color;
  Accent("MusicAccent",c,smooth);Accent("MusicThumb",Color.FromRgb((byte)Math.Round(c.R+(255-c.R)*.19),(byte)Math.Round(c.G+(255-c.G)*.19),(byte)Math.Round(c.B+(255-c.B)*.19)),smooth);
  bool tint=prefs.F["BackgroundTint"];c=!tint?Colors.White:prefs.F["BackgroundTrackColor"]?coverColor:B(prefs.Background).Color;
  c.A=(byte)Math.Max(1,Math.Round(255*(tint?prefs.N["TintOpacity"]:0)/100.0));
  AnimateBrush(stage,Panel.BackgroundProperty,c,smooth);
  cover.Clip=null;coverOut.Clip=null;sideCover.Clip=null;Round(coverFrame,31,32);Round(sideFrame,35,35);
  if(prefs.N["BlurStrength"]==0&&glass!=IntPtr.Zero)StopGlass();
 }
 void Round(Border f,double defaultWidth,double defaultHeight) {
  var z=f.Child as FrameworkElement;if(z==null)return;double w=z.ActualWidth>0?z.ActualWidth:defaultWidth,h=z.ActualHeight>0?z.ActualHeight:defaultHeight;
  double r=Math.Min(Math.Min(w,h)/2,prefs.N["CornerRadius"]);f.CornerRadius=new CornerRadius(r);
  var rect=new Rect(0,0,w,h);var clip=z.Clip as RectangleGeometry;
  if(clip==null||clip.Rect!=rect||clip.RadiusX!=r)z.Clip=new RectangleGeometry(rect,r,r);
 }
 void ShowSettings(){
  if(settings!=null){if(settings.WindowState==WindowState.Minimized)settings.WindowState=WindowState.Normal;settings.Activate();return;}
  settings=Load<Window>("Settings.xaml");settings.Icon=Window.Icon;Dark(settings);
  foreach(var key in prefs.F.Keys){var field=settings.FindName(key) as CheckBox;if(field==null)continue;field.IsChecked=prefs.F[key];field.Checked+=SettingChanged;field.Unchecked+=SettingChanged;}
  foreach(var key in new[]{"BlurStrength","TintOpacity","CornerRadius"}){
   var field=Name<Slider>(settings,key);field.Value=prefs.N[key];field.ValueChanged+=(o,e)=>SettingChanged(o,e);
   field.PreviewMouseDown+=(o,e)=>{if(e.ChangedButton!=MouseButton.Left)return;field.CaptureMouse();SettingSlider(field,e);e.Handled=true;};
   field.PreviewMouseMove+=(o,e)=>{if(field.IsMouseCaptured)SettingSlider(field,e);};
   field.PreviewMouseUp+=(o,e)=>{if(e.ChangedButton==MouseButton.Left&&field.IsMouseCaptured){SettingSlider(field,e);field.ReleaseMouseCapture();e.Handled=true;}};
  }
  Name<Button>(settings,"SeekColorButton").Click+=(o,e)=>{string c=Pick(prefs.Seek);if(c!=null){prefs.Seek=c;SettingsAppearance();ApplyAppearance(true);QueueSave();}};
  Name<Button>(settings,"BackgroundColorButton").Click+=(o,e)=>{string c=Pick(prefs.Background);if(c!=null){prefs.Background=c;SettingsAppearance();ApplyAppearance(true);QueueSave();}};
  Name<Button>(settings,"StartupToggle").Click+=(o,e)=>ToggleStartup();
  Name<TabControl>(settings,"SettingsTabs").SelectionChanged+=(o,e)=>{if(e.Source==o){var tab=(o as TabControl).SelectedItem as TabItem;if(tab!=null)Fade(tab.Content as FrameworkElement);}};
  settings.Activated+=(o,e)=>StartupStatus();
  settings.Closed+=(o,e)=>{PersistIfDirty();settings=null;};
  SettingsAppearance();StartupStatus();settings.Show();
 }
 static void SettingSlider(Slider s,MouseEventArgs e) {
  var track=s.Template.FindName("PART_Track",s) as Track;var t=(FrameworkElement)track??s;double width=t.ActualWidth,thumb=track==null||track.Thumb==null?14:track.Thumb.ActualWidth;
  if(width>thumb)s.Value=Math.Round(s.Minimum+(s.Maximum-s.Minimum)*Clamp((e.GetPosition(t).X-thumb/2)/(width-thumb),0,1));
 }
 void SettingChanged(object sender,RoutedEventArgs e){
  if(settingsSync)return;var flag=sender as CheckBox;var slide=sender as Slider;
  if(flag!=null)prefs.F[flag.Name]=flag.IsChecked==true;
  if(slide!=null)prefs.N[slide.Name]=(int)slide.Value;
  if(!prefs.F["BackgroundTint"]&&prefs.N["BlurStrength"]==0)prefs.N["BlurStrength"]=100;
  SettingsAppearance();ApplyAppearance(slide==null);QueueSave();
 }
 static void Fade(FrameworkElement a){if(a!=null)a.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(170)){FillBehavior=FillBehavior.Stop});}
 void SettingsAppearance(){
  if(settings==null)return;settingsSync=true;
  try{
   var blur=Name<Slider>(settings,"BlurStrength");blur.Minimum=prefs.F["BackgroundTint"]?0:1;blur.Value=prefs.N["BlurStrength"];
   foreach(var x in new[]{"BlurStrength","TintOpacity","CornerRadius"}) Name<TextBlock>(settings,x+"Label").Text=prefs.N[x]+(x=="CornerRadius"?" px":"%");
   var opacity=Name<TextBlock>(settings,"TintOpacityTitle");opacity.Text=prefs.N["BlurStrength"]>0?"Непрозрачность оттенка":"Непрозрачность фона";
   bool tint=prefs.F["BackgroundTint"];Name<RowDefinition>(settings,"TintOpacityRow").Height=new GridLength(tint?39:0);Name<RowDefinition>(settings,"BackgroundColorRow").Height=new GridLength(tint?42:0);
   foreach(var x in new[]{"TintOpacity","TintOpacityTitle","TintOpacityLabel","BackgroundTrackColor","BackgroundTitle"}) VisibilityOf(Name<FrameworkElement>(settings,x),tint);
   VisibilityOf(Name<Button>(settings,"SeekColorButton"),!prefs.F["SeekTrackColor"]);
   VisibilityOf(Name<Button>(settings,"BackgroundColorButton"),tint&&!prefs.F["BackgroundTrackColor"]);
   Name<Border>(settings,"SeekColor").Background=B(prefs.Seek);Name<Border>(settings,"BackgroundColor").Background=B(prefs.Background);
  }finally{settingsSync=false;}
 }
 static void VisibilityOf(FrameworkElement a,bool visible){
  var old=a.Visibility;a.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
  if(visible&&old!=a.Visibility)Fade(a);
 }
 static object StartupLink(out dynamic shell) {
  shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
  return shell.CreateShortcut(StartupPath);
 }
 static bool Owned(dynamic shortcut) {
  string target=(string)shortcut.TargetPath,args=(string)shortcut.Arguments,desc=(string)shortcut.Description;
  if(!String.Equals(args,"--background",StringComparison.OrdinalIgnoreCase))return false;
  return String.Equals(target,Binary,StringComparison.OrdinalIgnoreCase)||
   ((String.Equals(Path.GetFileName(target),"Mini Player.exe",StringComparison.OrdinalIgnoreCase)||String.Equals(Path.GetFileName(target),"Mini Player .NET.exe",StringComparison.OrdinalIgnoreCase))&&(String.Equals(desc,"Mini Player | background startup",StringComparison.OrdinalIgnoreCase)||String.Equals(desc,"Mini Player",StringComparison.OrdinalIgnoreCase)));
 }
 static void ReleaseCom(object value){if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
 void RepairStartupAfterMove(){
  if(check||!File.Exists(StartupPath))return;dynamic shell=null,lnk=null;
  try{
   lnk=StartupLink(out shell);string old=(string)lnk.TargetPath;
   if(!Owned(lnk)||String.Equals(old,Binary,StringComparison.OrdinalIgnoreCase)||File.Exists(old))return;
   lnk.TargetPath=Binary;lnk.WorkingDirectory=Path.GetDirectoryName(Binary);lnk.IconLocation=Binary+",0";lnk.Save();
  }catch{}finally{ReleaseCom(lnk);ReleaseCom(shell);}
 }
 void StartupStatus(){
  if(settings==null)return;var label=Name<TextBlock>(settings,"StartupStatus");var btn=Name<Button>(settings,"StartupToggle");
  dynamic shell=null,lnk=null;
  try{
   if(!File.Exists(StartupPath)){label.Text="Не в автозапуске";btn.Content="Включить";return;}
   lnk=StartupLink(out shell);
   if(!Owned(lnk)){label.Text="Найден другой ярлык с таким именем";btn.Content="Недоступно";btn.IsEnabled=false;return;}
   bool same=String.Equals((string)lnk.TargetPath,Binary,StringComparison.OrdinalIgnoreCase);
   using(var k=Registry.CurrentUser.OpenSubKey(StartupApproved)){
    var b=k==null?null:k.GetValue(StartupName) as byte[];
    bool active=same&&(b==null||b.Length<1||(b[0]!=3&&b[0]!=7));
    label.Text=active?"В автозапуске":same?"Отключено в Windows":"В автозапуске другая версия Mini Player";
    btn.Content=active?"Выключить":same?"Включить":"Использовать эту версию";btn.IsEnabled=true;
   }
  }catch{label.Text="Не удалось прочитать автозапуск";}finally{ReleaseCom(lnk);ReleaseCom(shell);}
 }
 void ToggleStartup(){
  if(check)return;dynamic shell=null,lnk=null;
  try{
   bool exists=File.Exists(StartupPath);lnk=StartupLink(out shell);if(exists&&!Owned(lnk))return;
   bool current=exists&&String.Equals((string)lnk.TargetPath,Binary,StringComparison.OrdinalIgnoreCase);
   using(var k=Registry.CurrentUser.CreateSubKey(StartupApproved)){
    if(current){var state=k.GetValue(StartupName) as byte[]; if(state==null||state.Length<1||(state[0]!=3&&state[0]!=7)){ReleaseCom(lnk);lnk=null;File.Delete(StartupPath);return;}}
    lnk.TargetPath=Binary;lnk.Arguments="--background";lnk.Description="Mini Player | background startup";lnk.WorkingDirectory=Path.GetDirectoryName(Binary);lnk.IconLocation=Binary+",0";lnk.Save();
    k.SetValue(StartupName,new byte[]{2,0,0,0,0,0,0,0,0,0,0,0},RegistryValueKind.Binary);
   }
  }catch{if(settings!=null)Name<TextBlock>(settings,"SaveHint").Text="Не удалось изменить автозапуск";}
  finally{ReleaseCom(lnk);ReleaseCom(shell);StartupStatus();}
 }
 string Pick(string previous){
  var dialog=Load<Window>("Palette.xaml");dialog.Owner=settings;Dark(dialog);
  var plane=Name<Grid>(dialog,"ColorPlane");var hue=Name<Grid>(dialog,"HueBar");var paint=Name<Grid>(dialog,"PlanePaint");
  var stop=Name<GradientStop>(dialog,"PlaneHueStop");var planeDot=Name<Border>(dialog,"PlaneDot");var hueDot=Name<Border>(dialog,"HueDot");var sample=Name<Border>(dialog,"ColorSample");
  var color=B(previous).Color;
  var rgb=System.Drawing.Color.FromArgb(color.R,color.G,color.B);double h=rgb.GetHue()/360.0;
  double v=Math.Max(color.R,Math.Max(color.G,color.B))/255.0,min=Math.Min(color.R,Math.Min(color.G,color.B))/255.0,s=v<=0?0:1-min/v;
  Action redraw=()=>{
   color=Hsv(h,s,v);var cb=new SolidColorBrush(color);var pure=Hsv(h,1,1);
   if(stop.IsFrozen){var border=(Border)paint.Children[0];var brush=((LinearGradientBrush)border.Background).Clone();brush.GradientStops[1].Color=pure;border.Background=brush;stop=brush.GradientStops[1];}
   else stop.Color=pure;
   paint.Clip=new RectangleGeometry(new Rect(0,0,plane.ActualWidth,plane.ActualHeight),13,13);
   Canvas.SetLeft(planeDot,s*plane.ActualWidth-9.5);Canvas.SetTop(planeDot,(1-v)*plane.ActualHeight-9.5);Canvas.SetLeft(hueDot,h*hue.ActualWidth-10);
   sample.Background=planeDot.Background=cb;hueDot.Background=new SolidColorBrush(pure);
  };
  foreach(var area in new[]{plane,hue}){
   var target=area;
   Action<Point> move=p=>{if(target==hue)h=Clamp(p.X/Math.Max(1,hue.ActualWidth),0,1);else{s=Clamp(p.X/Math.Max(1,plane.ActualWidth),0,1);v=1-Clamp(p.Y/Math.Max(1,plane.ActualHeight),0,1);}redraw();};
   target.PreviewMouseLeftButtonDown+=(o,e)=>{target.CaptureMouse();move(e.GetPosition(target));e.Handled=true;};
   target.PreviewMouseMove+=(o,e)=>{if(target.IsMouseCaptured)move(e.GetPosition(target));};
   target.PreviewMouseLeftButtonUp+=(o,e)=>{if(target.IsMouseCaptured){move(e.GetPosition(target));target.ReleaseMouseCapture();e.Handled=true;}};
  }
  Name<Button>(dialog,"PaletteUse").Click+=(o,e)=>dialog.DialogResult=true;
  dialog.Loaded+=(o,e)=>{redraw();Fade(dialog.Content as FrameworkElement);};
  return dialog.ShowDialog()==true?String.Format("#{0:X2}{1:X2}{2:X2}",color.R,color.G,color.B):null;
 }
 static Color Hsv(double h,double s,double v) {
  double x=(h%1)*6,c=v*s,a=c*(1-Math.Abs(x%2-1)),m=v-c;double r=0,g=0,b=0;
  switch((int)x){case 0:r=c;g=a;break;case 1:r=a;g=c;break;case 2:g=c;b=a;break;case 3:g=a;b=c;break;case 4:r=a;b=c;break;case 5:r=c;b=a;break;}
  return Color.FromRgb((byte)Math.Round((r+m)*255),(byte)Math.Round((g+m)*255),(byte)Math.Round((b+m)*255));
 }
}
}
