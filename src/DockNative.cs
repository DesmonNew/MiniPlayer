using System;
using System.Runtime.InteropServices;
public static class MusicDockNative {
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string klass,string title);
[DllImport("user32.dll")] static extern IntPtr BeginDeferWindowPos(int count);
[DllImport("user32.dll")] static extern IntPtr DeferWindowPos(IntPtr d,IntPtr h,IntPtr after,int x,int y,int w,int ht,uint flags);
[DllImport("user32.dll")] static extern bool EndDeferWindowPos(IntPtr d);
public static bool MoveDockPair(IntPtr dock,IntPtr glass,IntPtr order,int x,int y,int w,int ht,bool moveOnly=false) {
 IntPtr batch=BeginDeferWindowPos(2);
 if(batch==IntPtr.Zero)return false;
 batch=DeferWindowPos(batch,dock,order,x,y,w,ht,moveOnly?0x215u:0x210u);
 if(batch==IntPtr.Zero)return false;
 batch=DeferWindowPos(batch,glass,dock,x,y,w,ht,moveOnly?0x255u:0x250u);
 return batch!=IntPtr.Zero && EndDeferWindowPos(batch);
}
[StructLayout(LayoutKind.Sequential)] public struct Rect { public int L,T,R,B; }
[StructLayout(LayoutKind.Sequential)] public struct Point { public int X,Y; }
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c,string n);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect r);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
[DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
[DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
[DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
public static byte[] Accent(byte[] pixels,int w,int h) {
double[] votes=new double[12], rs=new double[12], gs=new double[12], bs=new double[12];
int seen=0; double gray=0;
int stride=Math.Max(1,Math.Max(w,h)/32);
for(int y=0;y<h;y+=stride) for(int x=0;x<w;x+=stride) {
int i=(y*w+x)*4;
if(pixels[i+3]<170)continue;
double r=pixels[i+2]/255.0,g=pixels[i+1]/255.0,b=pixels[i]/255.0;
double hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b)),chroma=hi-lo;
seen++; gray+=.2126*r+.7152*g+.0722*b;
if(hi<.17 || chroma<.09 || chroma/hi<.22)continue;
double hue=(hi==r?(g-b)/chroma:hi==g?2+(b-r)/chroma:4+(r-g)/chroma)*60;
int k=((int)Math.Floor((hue+375)/30.0))%12;
double weight=chroma*(.65+.35*hi);
votes[k]+=weight;rs[k]+=r*weight;gs[k]+=g*weight;bs[k]+=b*weight;
}
if(seen==0)return new byte[]{241,199,129};
int best=0;
for(int k=1;k<12;k++)if(votes[k]>votes[best])best=k;
double rr,gg,bb;
if(votes[best]<seen*.018){
rr=gg=bb=Math.Max(.64,Math.Min(.84,gray/seen+.27));
} else {
double div=votes[best];rr=rs[best]/div;gg=gs[best]/div;bb=bs[best]/div;
double lum=.2126*rr+.7152*gg+.0722*bb;
double lift=Math.Max(0,Math.Min(.68,(.58-lum)/Math.Max(.01,1-lum)));
rr+=(1-rr)*lift;gg+=(1-gg)*lift;bb+=(1-bb)*lift;
}
return new byte[]{(byte)Math.Round(rr*255),(byte)Math.Round(gg*255),(byte)Math.Round(bb*255)};
}
[DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int id,out int value,int size);
[DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint command);
[DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
[DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
public static bool BarCloaked(IntPtr h) {
int value; return DwmGetWindowAttribute(h,14,out value,4)==0 && value!=0;
}
public static bool NeedsRaise(IntPtr dock,IntPtr bar) {
if(dock==IntPtr.Zero || bar==IntPtr.Zero)return false;
IntPtr n=dock;
for(int i=0;i<512;i++){
n=GetWindow(n,3);
if(n==IntPtr.Zero || n==dock)return false;
if(n==bar)return true;
}
return false;
}
[DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int DwmRect(IntPtr h,int id,out Rect value,int size);
[DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int index);
[DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
[DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int size);
public static void SetOverlayStyle(IntPtr h) {
int before=GetWindowLong(h,-20);
int after=(before & ~0x40000)|0x08000080;
if(before!=after){SetWindowLong(h,-20,after);SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x237);}
}
public static bool QuickSettingsRect(out Rect r) {
 r=new Rect();
 IntPtr panel=FindWindow("ControlCenterWindow",null);
 return panel!=IntPtr.Zero && IsWindowVisible(panel) && !BarCloaked(panel) &&
        GetWindowRect(panel,out r) && r.R-r.L>80 && r.B-r.T>80;
}
public static bool CoversMonitor(Rect r,Rect full) {
return r.L<=full.L+2 && r.T<=full.T+2 && r.R>=full.R-2 && r.B>=full.B-2;
}
public static bool CoversBar(IntPtr bar,IntPtr dock,Rect band,int width,int height) {
IntPtr fg=GetForegroundWindow();
if(fg==IntPtr.Zero || fg==bar || fg==dock || IsIconic(fg) || !IsWindowVisible(fg) || BarCloaked(fg))return false;
IntPtr monitor=MonitorFromWindow(bar,2);
if(monitor==IntPtr.Zero || MonitorFromWindow(fg,2)!=monitor)return false;
var name=new System.Text.StringBuilder(80);
GetClassName(fg,name,name.Capacity);
switch(name.ToString()){case "Progman":case "WorkerW":case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":return false;}
Rect r;
if(DwmRect(fg,9,out r,16)!=0 && !GetWindowRect(fg,out r))return false;
var info=new MonitorInfo {Size=(uint)Marshal.SizeOf(typeof(MonitorInfo))};
return GetMonitorInfo(monitor,ref info) && CoversMonitor(r,info.Full);
}
public static bool HasBarHeight(int nativeHeight,int visibleHeight) {
return nativeHeight>=18 && visibleHeight>=18 && visibleHeight*100>=nativeHeight*87;
}
delegate void WindowEvent(IntPtr hook,uint code,IntPtr h,int idObject,int idChild,uint thread,uint time);
[DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WindowEvent handler,uint process,uint thread,uint flags);
[DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr handle);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
static IntPtr glassWindow;
public static void SetBackdropForEvents(IntPtr glass){glassWindow=glass;}
[DllImport("user32.dll")] static extern bool GetWindowBand(IntPtr h,out uint band);
static bool canReadBand=true;
public static bool HigherTaskbarBand(uint taskbar,uint player,bool barIsAbove){
 return taskbar!=0&&player!=0&&taskbar!=player&&(barIsAbove||taskbar==6);
}
public static bool TaskbarOccludesOverlay(IntPtr dock,IntPtr bar){
 if(dock==IntPtr.Zero||bar==IntPtr.Zero)return false;
 if(canReadBand)try{
  uint shell,player;
  if(GetWindowBand(bar,out shell)&&GetWindowBand(dock,out player))
   return HigherTaskbarBand(shell,player,shell!=player&&NeedsRaise(dock,bar));
 }catch(EntryPointNotFoundException){canReadBand=false;}
 Rect r;return ShellFlyoutRect(out r)&&NeedsRaise(dock,bar);
}
public static bool ShellFlyoutRect(out Rect r){
 if(QuickSettingsRect(out r))return true;
 r=new Rect();
 var foreground=GetForegroundWindow();
 if(foreground==IntPtr.Zero||!IsWindowVisible(foreground)||BarCloaked(foreground))return false;
 uint pid;GetWindowThreadProcessId(foreground,out pid);if(pid==0)return false;
 try{
  using(var p=System.Diagnostics.Process.GetProcessById((int)pid)){
   var name=p.ProcessName;
   if(!String.Equals(name,"StartMenuExperienceHost",StringComparison.OrdinalIgnoreCase))return false;
  }
 }catch{return false;}
 return GetWindowRect(foreground,out r)&&r.R-r.L>80&&r.B-r.T>80;
}
static IntPtr bandTaskbar;
static uint previousTaskbarBand;
public static bool ShellBandReleased(uint previous,uint current,uint player){
 return previous!=0 && current!=0 && player!=0 && previous!=player && current==player;
}
public static void RestoreDockOrderAfterShell(IntPtr dock,IntPtr bar){
 if(!canReadBand || dock==IntPtr.Zero || bar==IntPtr.Zero)return;
 uint b;
 try{if(!GetWindowBand(bar,out b))return;}
 catch(EntryPointNotFoundException){canReadBand=false;return;}
 if(bandTaskbar!=bar){bandTaskbar=bar;previousTaskbarBand=b;return;}
 uint old=previousTaskbarBand;
 previousTaskbarBand=b;
 if(old==b || !IsWindowVisible(dock))return;
 uint player;
 if(!GetWindowBand(dock,out player) || !ShellBandReleased(old,b,player))return;
 IntPtr glass=glassWindow;
 if(!SetWindowPos(dock,new IntPtr(-1),0,0,0,0,0x213))return;
 if(glass!=IntPtr.Zero && IsWindowVisible(glass))
  SetWindowPos(glass,dock,0,0,0,0,0x213);
}
public static bool EnsureDockLayers(IntPtr dock,IntPtr bar) {
if(dock==IntPtr.Zero || !IsWindowVisible(dock))return false;
IntPtr glass=glassWindow;
bool shown=glass!=IntPtr.Zero && IsWindowVisible(glass);
bool raise=NeedsRaise(dock,bar);
bool order=shown && GetWindow(dock,2)!=glass;
if(!raise&&!order)return false;
if(raise && !SetWindowPos(dock,new IntPtr(-1),0,0,0,0,0x213))return false;
if(shown && GetWindow(dock,2)!=glass)
return SetWindowPos(glass,dock,0,0,0,0,0x213);
return true;
}
static IntPtr dockWindow, foregroundEvent, reorderEvent;
static readonly WindowEvent WindowEventHandler = OnWindowEvent;
public static bool EnableWindowEvents(IntPtr dock) {
DisableWindowEvents();
dockWindow=dock;
IntPtr bar=FindWindow("Shell_TrayWnd",null);
uint shell=0;
if(bar!=IntPtr.Zero)GetWindowThreadProcessId(bar,out shell);
foregroundEvent=SetWinEventHook(3,3,IntPtr.Zero,WindowEventHandler,0,0,2);
if(shell!=0)reorderEvent=SetWinEventHook(0x8004,0x8004,IntPtr.Zero,WindowEventHandler,shell,0,2);
return foregroundEvent!=IntPtr.Zero || reorderEvent!=IntPtr.Zero;
}
public static void DisableWindowEvents(){
dockWindow=IntPtr.Zero;
if(foregroundEvent!=IntPtr.Zero){UnhookWinEvent(foregroundEvent);foregroundEvent=IntPtr.Zero;}
if(reorderEvent!=IntPtr.Zero){UnhookWinEvent(reorderEvent);reorderEvent=IntPtr.Zero;}
}
static void OnWindowEvent(IntPtr hook,uint code,IntPtr h,int idObject,int idChild,uint thread,uint time){
IntPtr dock=dockWindow;
if(dock==IntPtr.Zero || !IsWindowVisible(dock))return;
IntPtr bar=FindWindow("Shell_TrayWnd",null);
if(bar==IntPtr.Zero || !IsWindowVisible(bar) || BarCloaked(bar))return;
Rect r;
int width=GetSystemMetrics(0), height=GetSystemMetrics(1);
if(!GetWindowRect(bar,out r))return; bool vertical=(r.B-r.T)>(r.R-r.L); int raw=vertical?r.R-r.L:r.B-r.T; int shown=vertical?Math.Min(r.R,width)-Math.Max(r.L,0):Math.Min(r.B,height)-Math.Max(r.T,0); if(!HasBarHeight(raw,shown))return;
if(CoversBar(bar,dock,r,width,height))return;
EnsureDockLayers(dock,bar);
}
[StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State,Flags,Gradient,Animation; }
[StructLayout(LayoutKind.Sequential)] struct CompositionData { public int Attribute; public IntPtr Data; public int Size; }
[DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(IntPtr hwnd,ref CompositionData data);
[DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int l,int t,int r,int b,int w,int h);
[DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
[DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);
[DllImport("gdi32.dll")] static extern bool PtInRegion(IntPtr region,int x,int y);
static IntPtr RoundedRegion(int w,int h,int radius){
return CreateRoundRectRgn(0,0,w,h,radius*2,radius*2);
}
public static bool TestRoundRegion(){
IntPtr r=RoundedRegion(100,50,12);
if(r==IntPtr.Zero)return false;
try{return !PtInRegion(r,0,0) && PtInRegion(r,50,25) && !PtInRegion(r,99,49);}
finally{DeleteObject(r);}
}
public static bool ShapeGlass(IntPtr window){
Rect r;
if(window==IntPtr.Zero || !GetWindowRect(window,out r))return false;
int w=r.R-r.L,h=r.B-r.T;
if(w<16 || h<16)return false;
int radius=(int)Math.Round(10.0*Math.Max(96,GetDpiForWindow(window))/96.0);
IntPtr shape=RoundedRegion(w,h,Math.Min(radius,Math.Min(w,h)/2));
if(shape==IntPtr.Zero)return false;
if(SetWindowRgn(window,shape,true)==0){DeleteObject(shape);return false;}
return true;
}
public static bool RequestAcrylic(IntPtr h) {
if(h==IntPtr.Zero || !ShapeGlass(h))return false;
var accent=new AccentPolicy {State=3,Flags=0,Gradient=0,Animation=0};
var data=new CompositionData {Attribute=19,Size=Marshal.SizeOf(typeof(AccentPolicy))};
data.Data=Marshal.AllocHGlobal(data.Size);
try{Marshal.StructureToPtr(accent,data.Data,false);return SetWindowCompositionAttribute(h,ref data);}
catch(EntryPointNotFoundException){return false;}
finally{Marshal.FreeHGlobal(data.Data);}
}
[StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public uint Size; public Rect Full,Work; public uint Flags; }
[DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
public static Point FlyoutOrigin(Rect dock,int width,int height,Rect screen,bool vertical,bool lowEdge,int gap) {
int x=vertical?(lowEdge?dock.R+gap:dock.L-width-gap):dock.L;
int y=vertical?dock.T:(lowEdge?dock.B+gap:dock.T-height-gap);
return new Point {X=Math.Max(screen.L,Math.Min(screen.R-width,x)),Y=Math.Max(screen.T,Math.Min(screen.B-height,y))};
}
public static bool ReanchorFlyout(IntPtr popup,IntPtr dock,bool vertical,bool lowEdge) {
Rect host,fly;
if(popup==IntPtr.Zero || dock==IntPtr.Zero || !IsWindowVisible(popup) || !GetWindowRect(dock,out host) || !GetWindowRect(popup,out fly))return false;
int w=fly.R-fly.L,h=fly.B-fly.T;
if(w<=0 || h<=0)return false;
var monitor=MonitorFromWindow(dock,2);
var info=new MonitorInfo {Size=(uint)Marshal.SizeOf(typeof(MonitorInfo))};
if(monitor==IntPtr.Zero || !GetMonitorInfo(monitor,ref info))return false;
int gap=(int)Math.Round(4.0*Math.Max(96,GetDpiForWindow(dock))/96.0);
Point p=FlyoutOrigin(host,w,h,info.Full,vertical,lowEdge,gap);
if(p.X==fly.L && p.Y==fly.T)return true;
return SetWindowPos(popup,IntPtr.Zero,p.X,p.Y,0,0,0x215);
}
public static bool TestFlyoutOrigin(){
var full=new Rect {L=0,T=0,R=1920,B=1080};
var dock=new Rect {L=10,T=200,R=60,B=350};
Point a=FlyoutOrigin(dock,220,90,full,true,true,5);
dock.T=460;dock.B=610;
Point b=FlyoutOrigin(dock,220,90,full,true,true,5);
dock=new Rect {L=600,T=1030,R=925,B=1080};
Point c=FlyoutOrigin(dock,220,90,full,false,false,5);
dock.L=1700;dock.R=1920;
Point d=FlyoutOrigin(dock,220,90,full,false,false,5);
return a.X==65 && a.Y==200 && b.X==65 && b.Y==460 && c.X==600 && c.Y==935 && d.X==1700;
}
[DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
[DllImport("gdi32.dll")] static extern int GetRgnBox(IntPtr h,out Rect r);
[DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr h,IntPtr r);
public static bool RoundedClipMatches(IntPtr window) {
Rect w,r;
if(window==IntPtr.Zero || !GetWindowRect(window,out w))return false;
int width=w.R-w.L,height=w.B-w.T;
IntPtr region=CreateRectRgn(0,0,0,0);
if(region==IntPtr.Zero)return false;
try {
if(GetWindowRgn(window,region)==0 || GetRgnBox(region,out r)==0)return false;
return r.L==0 && r.T==0 && r.R==width && r.B==height
&& !PtInRegion(region,0,0) && !PtInRegion(region,width-1,0)
&& !PtInRegion(region,0,height-1) && !PtInRegion(region,width-1,height-1);
} finally {DeleteObject(region);}
}
public static bool CursorInside(IntPtr window) {
Point p; Rect r;
return window!=IntPtr.Zero && IsWindowVisible(window) && GetCursorPos(out p) && GetWindowRect(window,out r)
&& p.X>=r.L && p.X<r.R && p.Y>=r.T && p.Y<r.B;
}
public static Rect InsetGlassRect(Rect outer,int inset) {
return new Rect {L=outer.L+inset,T=outer.T+inset,R=outer.R-inset,B=outer.B-inset};
}
public static bool PositionInsetGlass(IntPtr glass,IntPtr front,ref long previousSize) {
Rect outer,current;
if(glass==IntPtr.Zero || front==IntPtr.Zero || !IsWindowVisible(front) || !GetWindowRect(front,out outer))return false;
int inset=(int)Math.Ceiling(5.5*Math.Max(96,GetDpiForWindow(front))/96.0);
Rect target=InsetGlassRect(outer,inset);
int w=target.R-target.L,h=target.B-target.T;
if(w<16 || h<16)return false;
long size=((long)w<<32)|(uint)h;
bool same=GetWindowRect(glass,out current) && current.L==target.L && current.T==target.T && current.R==target.R && current.B==target.B;
if(!same || GetWindow(glass,3)!=front) {
if(!SetWindowPos(glass,front,target.L,target.T,w,h,0x250))return false;
}
if(previousSize!=size){
RequestAcrylic(glass);
previousSize=size;
}
return true;
}
public static bool InsetGlassSelfTest() {
Rect outer=new Rect {L=120,T=570,R=420,B=620};
Rect inner=InsetGlassRect(outer,7);
return inner.L==127 && inner.T==577 && inner.R==413 && inner.B==613
&& Math.Sqrt(2)*((12-7)) < 12;
}
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int hgt,uint f);
}
