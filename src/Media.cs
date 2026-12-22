using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace MiniPlayer {
internal static class Program {
 [STAThread] public static int Main(string[] args) {
  if(args.Length==2&&args[0]=="--check"){
   try{
    var m=WinAsync.Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetAwaiter().GetResult();
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
    var p=new ParityPlayer(true);
    string eventCheck=p.CheckSubscriptions(m);
    File.WriteAllText(args[1],"MEDIA_API_OK "+m.GetSessions().Count+"\n"+p.Check()+eventCheck);
    return 0;
   }catch(Exception e){File.WriteAllText(args[1],e.ToString());return 2;}
  }
  bool own;
  using(var only=new System.Threading.Mutex(true,@"Local\MiniPlayer.Running",out own)){
   if(!own){try{using(var running=System.Threading.EventWaitHandle.OpenExisting(@"Local\MiniPlayer.OpenSettings"))if(!args.Contains("--background"))running.Set();}catch{}return 0;}
   using(var activate=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\MiniPlayer.OpenSettings")){
    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var player=new ParityPlayer(false);
    var listener=System.Threading.ThreadPool.RegisterWaitForSingleObject(activate,(s,t)=>app.Dispatcher.BeginInvoke(new Action(player.ReopenSettings)),null,-1,false);
    try{player.Start(!args.Contains("--background"));return app.Run();}
    finally{listener.Unregister(null);}
   }
  }
 }
}
internal static class WinAsync {
 internal static Task<T> Wait<T>(Windows.Foundation.IAsyncOperation<T> operation) {
  var t=new TaskCompletionSource<T>();
  operation.Completed=(finished,status)=>{try { if(status==Windows.Foundation.AsyncStatus.Canceled)t.TrySetCanceled();else t.TrySetResult(finished.GetResults()); }catch(Exception e){t.TrySetException(e);}};
  return t.Task;
 }
}
public sealed class AudioRow {
 internal Session Session; internal bool Playing,CanToggle,CanNext,CanPrev,CanSeek;
 internal TimeSpan Start,End,Position,RawPosition; internal DateTimeOffset PositionStamp; internal double PlaybackRate;
 internal IRandomAccessStreamReference Thumbnail;
 internal string Source,Subtitle,Album;
 public long Key{get;internal set;}
 public string Title{get;internal set;}
 public string Artist{get;internal set;}
 public string Hint{get;internal set;}
 public string Initial{get;internal set;}
 public ImageSource AppIcon{get;internal set;}
}
internal sealed class Marquee {
 readonly FrameworkElement viewport;readonly Canvas rail;readonly TextBlock label;
 internal readonly TextBlock Copy;string key;
 internal Marquee(FrameworkElement scope,string v,string r,string t,string c){viewport=(FrameworkElement)scope.FindName(v);rail=(Canvas)scope.FindName(r);label=(TextBlock)scope.FindName(t);Copy=(TextBlock)scope.FindName(c);}
 internal void Apply(){
  if(!viewport.IsVisible||!label.IsVisible||viewport.ActualWidth<=3||viewport.ActualHeight<=3){key=null;return;}
  string k=Math.Round(viewport.ActualWidth)+"|"+Math.Round(viewport.ActualHeight)+"|"+label.Text;
  if(k==key)return;key=k;label.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
  var top=Math.Max(0,(viewport.ActualHeight-label.DesiredSize.Height)/2);
  Canvas.SetTop(label,top);Canvas.SetTop(Copy,top);var pos=new TranslateTransform();rail.RenderTransform=pos;
  if(label.DesiredSize.Width<=viewport.ActualWidth+.5){Copy.Visibility=Visibility.Collapsed;return;}
  double travel=Math.Ceiling(label.DesiredSize.Width)+26;Copy.Text=label.Text;Canvas.SetLeft(Copy,travel);Copy.Visibility=Visibility.Visible;
  var motion=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromSeconds(.55+travel/45),RepeatBehavior=RepeatBehavior.Forever};
  motion.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.55))));
  motion.KeyFrames.Add(new LinearDoubleKeyFrame(-travel,KeyTime.FromTimeSpan(motion.Duration.TimeSpan)));
  pos.BeginAnimation(TranslateTransform.XProperty,motion);
 }
}
internal sealed partial class ParityPlayer {
 List<AudioRow> audio=new List<AudioRow>();
 AudioRow selected;
 GlobalSystemMediaTransportControlsSessionManager manager;
 long pendingPlayKey; bool pendingPlayState; DateTime pendingPlayUntil;
 readonly Dictionary<long,DateTime> firstAbsent=new Dictionary<long,DateTime>();
 DateTime lastVolumeRead;long volumeReadKey;
 bool polling, refreshAgain; int pendingPulse; DateTime lastSiteCheck; string siteRowKey;
 sealed class WinEvent : IDisposable {
  readonly object source, token; readonly MethodInfo remove;
  internal WinEvent(object source,Type sourceType,string name,object owner,string method){
   this.source=source;
   var e=sourceType.GetEvent(name);
   var add=e==null?sourceType.GetMethod("add_"+name):e.GetAddMethod();
   remove=e==null?sourceType.GetMethod("remove_"+name):e.GetRemoveMethod();
   if(add==null||remove==null)throw new MissingMemberException(sourceType.FullName,name);
   var callback=Delegate.CreateDelegate(add.GetParameters()[0].ParameterType,owner,owner.GetType().GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance));
   var returned=add.Invoke(source,new object[]{callback});token=add.ReturnType==typeof(void)?(object)callback:returned;
  }
  public void Dispose(){try{remove.Invoke(source,new[]{token});}catch{}}
 }
 readonly Dictionary<long,List<WinEvent>> subscriptions=new Dictionary<long,List<WinEvent>>();
 readonly List<WinEvent> managerEvents=new List<WinEvent>();
 readonly Dictionary<long,Meta> mediaCache=new Dictionary<long,Meta>();
 sealed class Meta {internal GlobalSystemMediaTransportControlsSessionMediaProperties Value;internal DateTime ReadAt;}
 long pinned;int artEpoch,trackDirection=1; DateTime noAudioSince;
 string listKey, badgeSite;
 Marquee[] marquee;
 readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,ImageSource> siteIcons=new Dictionary<string,ImageSource>();
 readonly Dictionary<string,DateTime> siteRetry=new Dictionary<string,DateTime>();
 static readonly Geometry triangle=Geometry.Parse("M 6,3 L 16,10 L 6,17 Z"),pause=Geometry.Parse("M 5,3 H 8 V 17 H 5 Z M 12,3 H 15 V 17 H 12 Z");
 static readonly Dictionary<string,string> urls=new Dictionary<string,string>{{"zvuk.com","https://zvuk.com/favicon.ico"},{"music.yandex.ru","https://music.yandex.ru/favicon.ico"},{"open.spotify.com","https://open.spotify.com/favicon.ico"},{"youtube.com","https://www.youtube.com/favicon.ico"},{"music.youtube.com","https://music.youtube.com/favicon.ico"},{"soundcloud.com","https://soundcloud.com/favicon.ico"}};
 internal void ReopenSettings(){ShowSettings();}
 static long Id(Session s){if(s==null)return 0;IntPtr p=Marshal.GetIUnknownForObject(s);try{return p.ToInt64();}finally{Marshal.Release(p);}}
 static string Browser(string id) {
  string[] names={"msedge","chrome","firefox","brave","opera","vivaldi","browser"};
  string[] match={"msedge|MicrosoftEdge","chrome|GoogleChrome","firefox|MozillaFirefox","brave","opera","vivaldi","YandexBrowser|browser\\.exe"};
  for(int i=0;i<names.Length;i++)if(Regex.IsMatch(id,@"(^|[\\.!_])(?:"+match[i]+@")(?:\.exe|[.!_]|$)",RegexOptions.IgnoreCase))return names[i];return null;
 }
 static string NameOf(string id){
  string browser=Browser(id);
  switch(browser){case "msedge":return "Microsoft Edge";case "chrome":return "Google Chrome";case "firefox":return "Firefox";case "browser":return "Яндекс Браузер";}
  if(browser!=null)return Char.ToUpperInvariant(browser[0])+browser.Substring(1);
  if(Regex.IsMatch(id,"yandex.*music",RegexOptions.IgnoreCase))return "Яндекс Музыка";
  if(Regex.IsMatch(id,"spotify",RegexOptions.IgnoreCase))return "Spotify";
  if(Regex.IsMatch(id,"applemusic",RegexOptions.IgnoreCase))return "Apple Music";
  try{return id.Contains("!")?id.Split('!')[0].Split('_')[0]:Path.GetFileNameWithoutExtension(id);}catch{return "Аудиоприложение";}
 }
 static string ProcessName(string id){
  var browser=Browser(id);if(browser!=null)return browser;
  if(Regex.IsMatch(id,"yandex.*music",RegexOptions.IgnoreCase))return "Яндекс Музыка";
  var n=Regex.Match(id,@"^(spotify|aimp|foobar2000|musicbee|itunes|deezer|tidal|winamp|zvuk)(?:\.exe|[.!_]|$)",RegexOptions.IgnoreCase);
  if(n.Success)return n.Groups[1].Value;
  if(id.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return Path.GetFileNameWithoutExtension(id);
  return null;
 }
 static bool AudioType(string id,MediaPlaybackType? value){
  if(value==MediaPlaybackType.Video)return false;
  return value==MediaPlaybackType.Music||Regex.IsMatch(id,@"yandex.*music|spotify|zvuk|musicbee|foobar|aimp|itunes|applemusic|zune|deezer|tidal|winamp|amazonmusic",RegexOptions.IgnoreCase);
 }
 static string VolumeId(string id){var b=Browser(id);if(b!=null)return "name:"+b;if(id.Contains("!"))return "app:"+id;if(Path.IsPathRooted(id)&&File.Exists(id))return id;string name=ProcessName(id);return name==null?"":"name:"+name;}
 void NotifyAudio(long key,bool properties) {
  if(properties)Window.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(()=>{mediaCache.Remove(key);RequestAudio();}));
  else RequestAudio();
 }
 void RequestAudio(){
  if(System.Threading.Interlocked.Exchange(ref pendingPulse,1)!=0)return;
  Window.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(async ()=>{
   System.Threading.Interlocked.Exchange(ref pendingPulse,0);
   if(Window.Dispatcher.HasShutdownStarted)return;
   await RefreshAudio();
  }));
 }
 void MediaChanged(Session sender,MediaPropertiesChangedEventArgs e){try{NotifyAudio(Id(sender),true);}catch{RequestAudio();}}
 void PlaybackChanged(Session sender,PlaybackInfoChangedEventArgs e){NotifyAudio(0,false);}
 void TimelineChanged(Session sender,TimelinePropertiesChangedEventArgs e){NotifyAudio(0,false);}
 void SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender,SessionsChangedEventArgs e){RequestAudio();}
 void CurrentChanged(GlobalSystemMediaTransportControlsSessionManager sender,CurrentSessionChangedEventArgs e){RequestAudio();}
 void Reconcile(List<Session> sessions){
  var keys=new HashSet<long>();
  foreach(var session in sessions){
   long id=Id(session);keys.Add(id);if(subscriptions.ContainsKey(id))continue;
      var events=new List<WinEvent>();
   Subscribe(events,session,typeof(Session),"MediaPropertiesChanged","MediaChanged");
   Subscribe(events,session,typeof(Session),"PlaybackInfoChanged","PlaybackChanged");
   Subscribe(events,session,typeof(Session),"TimelinePropertiesChanged","TimelineChanged");
   if(events.Count>0)subscriptions.Add(id,events);
  }
  foreach(long key in subscriptions.Keys.ToArray())if(!keys.Contains(key)){
   foreach(var e in subscriptions[key])e.Dispose();
   subscriptions.Remove(key);mediaCache.Remove(key);
  }
 }
 void Subscribe(List<WinEvent> list,object source,Type sourceType,string ev,string method){
  try{list.Add(new WinEvent(source,sourceType,ev,this,method));}catch{}
 }
 void ConnectManager(GlobalSystemMediaTransportControlsSessionManager m){
  var type=typeof(GlobalSystemMediaTransportControlsSessionManager);
  Subscribe(managerEvents,m,type,"SessionsChanged","SessionsChanged");
  Subscribe(managerEvents,m,type,"CurrentSessionChanged","CurrentChanged");
 }
 internal string CheckSubscriptions(GlobalSystemMediaTransportControlsSessionManager m){
  ConnectManager(m);var sessions=m.GetSessions().ToList();Reconcile(sessions);
  int managerCount=managerEvents.Count,sessionCount=subscriptions.Values.Sum(x=>x.Count);
  DisconnectAudio();
  if(managerCount!=2||sessionCount!=sessions.Count*3)throw new InvalidOperationException("Media event registration: "+managerCount+"/"+sessionCount);
  return "WINRT_MEDIA_EVENTS_OK "+managerCount+"/"+sessionCount+"\n";
 }
 void DisconnectAudio(){
  Reconcile(new List<Session>());
  foreach(var e in managerEvents)e.Dispose();managerEvents.Clear();
 }
 async Task RefreshAudio(){
  if(polling){refreshAgain=true;return;}polling=true;
  try{
   if(manager==null){manager=await WinAsync.Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());ConnectManager(manager);}
   var fresh=new List<AudioRow>();long current=Id(manager.GetCurrentSession());
   var sessions=manager.GetSessions().ToList();Reconcile(sessions);
   long active=pinned!=0?pinned:current!=0?current:selected==null?0:selected.Key;
   foreach(var session in sessions.OrderByDescending(s=>Id(s)==active)){
    try{
     long key=Id(session); var status=session.GetPlaybackInfo();var time=session.GetTimelineProperties();
     if(status!=null&&selected!=null&&selected.Key==key&&(status.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing||status.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)) ReflectPlayback(VisiblePlaying(key,status.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing),status.Controls);
     Meta cached;bool has=mediaCache.TryGetValue(key,out cached);
     bool retryMissing=has&&key==active&&cached.Value.Thumbnail==null&&DateTime.UtcNow>=artNextTry;
     var property=has&&!retryMissing&&(DateTime.UtcNow-cached.ReadAt).TotalSeconds<3?cached.Value:await WinAsync.Wait(session.TryGetMediaPropertiesAsync());
     if(property!=null&&(!has||cached.Value!=property))mediaCache[key]=new Meta{Value=property,ReadAt=DateTime.UtcNow};
     string id=session.SourceAppUserModelId;
     if(property==null||status==null||!AudioType(id,status.PlaybackType??property.PlaybackType)||(status.PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing&&status.PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused))continue;
     var ctl=status.Controls; TimeSpan pos=time.Position;bool playing=status.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
     var elapsed=DateTimeOffset.UtcNow-time.LastUpdatedTime;if(playing&&elapsed>TimeSpan.Zero&&elapsed<TimeSpan.FromMinutes(10))pos+=TimeSpan.FromTicks((long)(elapsed.Ticks*(status.PlaybackRate??1)));
     var item=new AudioRow{Key=key,Source=id,Session=session,Title=property.Title??"",Artist=property.Artist??"",Subtitle=property.Subtitle??"",Album=property.AlbumTitle??"",Playing=VisiblePlaying(key,playing),CanToggle=ctl.IsPlayPauseToggleEnabled||ctl.IsPlayEnabled||ctl.IsPauseEnabled,CanPrev=ctl.IsPreviousEnabled,CanNext=ctl.IsNextEnabled,CanSeek=ctl.IsPlaybackPositionEnabled&&time.EndTime>time.StartTime,Start=time.StartTime,End=time.EndTime,Position=pos,RawPosition=time.Position,PositionStamp=time.LastUpdatedTime,PlaybackRate=status.PlaybackRate??1,Thumbnail=property.Thumbnail,Hint=NameOf(id),AppIcon=AppIcon(id)};
     item.Initial=String.IsNullOrEmpty(item.Hint)?"♪":item.Hint.Substring(0,1).ToUpperInvariant();fresh.Add(item);

    }catch{}
   }
   long previous=selected==null?0:selected.Key;audio=AdoptRows(fresh,DateTime.UtcNow,current);
   if(pinned!=0&&!audio.Any(r=>r.Key==pinned))pinned=0;
   Display(audio.FirstOrDefault(r=>r.Key==pinned)??audio.OrderByDescending(r=>(r.Playing?10:0)+(r.Key==current?4:0)+(r.Key==previous?1:0)).FirstOrDefault());
  }catch{}finally{polling=false;if(refreshAgain){refreshAgain=false;RequestAudio();}}
 }
 readonly Dictionary<long,DateTime> firstSourceCandidate=new Dictionary<long,DateTime>();
 readonly HashSet<long> confirmedSourceExtras=new HashSet<long>();
 static string SourceGroup(string id){
  if(String.IsNullOrWhiteSpace(id))return null;
  var browser=Browser(id);
  if(browser!=null)return "browser:"+browser;
  if(Regex.IsMatch(id,@"yandex.*music|яндекс[\s._-]*музыка",RegexOptions.IgnoreCase))return "app:yandex-music";
  return "app:"+id.Trim().ToLowerInvariant();
 }
 static bool SameTrack(AudioRow a,AudioRow b){
  return !String.IsNullOrWhiteSpace(a.Title)&&String.Equals(a.Title.Trim(),(b.Title??"").Trim(),StringComparison.OrdinalIgnoreCase)&&String.Equals((a.Artist??"").Trim(),(b.Artist??"").Trim(),StringComparison.OrdinalIgnoreCase);
 }
 List<AudioRow> AdoptRows(List<AudioRow> fresh,DateTime now,long systemCurrent=0){
  var live=new HashSet<long>(fresh.Select(r=>r.Key));var previous=new HashSet<long>(audio.Select(r=>r.Key));
  foreach(var k in firstSourceCandidate.Keys.ToArray())if(!live.Contains(k))firstSourceCandidate.Remove(k);
  confirmedSourceExtras.RemoveWhere(k=>!live.Contains(k));
  var admitted=new List<AudioRow>();var primaryBySource=new Dictionary<string,AudioRow>();
  var shadowed=new HashSet<long>();var set=new HashSet<long>();
  foreach(var group in fresh.GroupBy(r=>SourceGroup(r.Source))){
   if(group.Key==null){foreach(var r in group)set.Add(r.Key);continue;}
   var candidates=group.ToArray();
   var primary=candidates.OrderByDescending(r=>(r.Playing?16:0)+(previous.Contains(r.Key)?8:0)+(r.Key==systemCurrent?3:0)+(r.Key==pinned?2:0)).First();
   primaryBySource[group.Key]=primary;set.Add(primary.Key);
   firstSourceCandidate.Remove(primary.Key);
   if(candidates.Length==1){confirmedSourceExtras.Remove(primary.Key);continue;}
   foreach(var row in candidates){
    if(row.Key==primary.Key)continue;
    if(SameTrack(row,primary)){shadowed.Add(row.Key);continue;}
    if(confirmedSourceExtras.Contains(row.Key)){set.Add(row.Key);continue;}
    DateTime since;if(!firstSourceCandidate.TryGetValue(row.Key,out since)){since=now;firstSourceCandidate[row.Key]=now;}
    // During a handoff Windows can keep both the outgoing and incoming sessions from one application alive.
    // A genuinely separate session must coexist continuously before taking a second list row.
    int interval=row.Playing&&primary.Playing?1400:2300;
    if((now-since).TotalMilliseconds>=interval){confirmedSourceExtras.Add(row.Key);set.Add(row.Key);}
    else shadowed.Add(row.Key);
   }
  }
  foreach(var row in fresh)if(set.Contains(row.Key))admitted.Add(row);
  var byId=admitted.ToDictionary(r=>r.Key);var result=new List<AudioRow>();
  foreach(var old in audio){
   AudioRow row;
   if(byId.TryGetValue(old.Key,out row)){
    if(String.IsNullOrWhiteSpace(row.Title)&&!String.IsNullOrWhiteSpace(old.Title)){row.Title=old.Title;row.Artist=old.Artist;row.Album=old.Album;row.Thumbnail=old.Thumbnail;}
    firstAbsent.Remove(old.Key);byId.Remove(old.Key);result.Add(row);continue;
   }
   var browser=SourceGroup(old.Source);AudioRow primary;
   if(browser!=null&&primaryBySource.TryGetValue(browser,out primary)&&(shadowed.Contains(old.Key)||!live.Contains(old.Key))){
    // Fill the existing application row in place instead of adding a second row then removing the first.
    firstAbsent.Remove(old.Key);
    if(byId.ContainsKey(primary.Key)&&!previous.Contains(primary.Key)){byId.Remove(primary.Key);result.Add(primary);}
    if(pinned==old.Key&&!confirmedSourceExtras.Contains(old.Key))pinned=primary.Key;
    continue;
   }
   DateTime gone;
   if(!firstAbsent.TryGetValue(old.Key,out gone)){gone=now;firstAbsent.Add(old.Key,gone);}
   if((now-gone).TotalMilliseconds<380)result.Add(old);
   else firstAbsent.Remove(old.Key);
  }
  foreach(var r in admitted)if(byId.ContainsKey(r.Key))result.Add(r);
  return result;
 }
 void Choose(long key){var row=audio.FirstOrDefault(x=>x.Key==key);if(row==null)return;pinned=key;Display(row);}
 void Display(AudioRow row){
  if(selected!=null&&(row==null||selected.Key!=row.Key)){seek.ReleaseMouseCapture();volume.ReleaseMouseCapture();}
  selected=row;
  if(row==null){if(noAudioSince==DateTime.MinValue)noAudioSince=DateTime.UtcNow;}else noAudioSince=DateTime.MinValue;
  play.Data=sidePlay.Data=row!=null&&row.Playing?pause:triangle;
  prev.IsEnabled=sidePrev.IsEnabled=row!=null&&row.CanPrev;next.IsEnabled=sideNext.IsEnabled=row!=null&&row.CanNext;
  toggle.IsEnabled=sideToggle.IsEnabled=row!=null&&row.CanToggle;
  PaintSeek(row);
  if(expanded&&!volume.IsMouseCaptured&&(volumeReadKey!=(row==null?0:row.Key)||(DateTime.UtcNow-lastVolumeRead).TotalMilliseconds>=500)){volumeReadKey=row==null?0:row.Key;lastVolumeRead=DateTime.UtcNow;float value=row==null?-1:MusicSessionVolume.Read(VolumeId(row.Source));volume.IsEnabled=value>=0;if(value>=0)volume.Value=value;}
  string key=String.Join("\n",audio.Select(r=>r.Key+"|"+r.Title+"|"+r.Artist+"|"+(r.AppIcon!=null)));
  syncList=true;
  try{if(key!=listKey){listKey=key;list.ItemsSource=audio.ToArray();var scroll=Scroller(list);if(scroll!=null)scroll.ScrollToVerticalOffset(scrollGoal);}
   if(row==null)list.SelectedIndex=-1;else for(int i=0;i<list.Items.Count;i++)if(((AudioRow)list.Items[i]).Key==row.Key){list.SelectedIndex=i;break;}
  }finally{syncList=false;}
  if(row!=null||DateTime.UtcNow-noAudioSince>TimeSpan.FromSeconds(2.5))DisplayHeader(row);
 }
 bool VisiblePlaying(long key,bool actual){
  if(pendingPlayKey!=key)return actual;
  if(actual==pendingPlayState||DateTime.UtcNow>=pendingPlayUntil){pendingPlayKey=0;return actual;}
  return pendingPlayState;
 }
 void ReflectPlayback(bool playing,GlobalSystemMediaTransportControlsSessionPlaybackControls c){
  play.Data=sidePlay.Data=playing?pause:triangle;
  if(c==null)return;
  toggle.IsEnabled=sideToggle.IsEnabled=c.IsPlayPauseToggleEnabled||c.IsPlayEnabled||c.IsPauseEnabled;
  prev.IsEnabled=sidePrev.IsEnabled=c.IsPreviousEnabled;next.IsEnabled=sideNext.IsEnabled=c.IsNextEnabled;
 }
 void DisplayHeader(AudioRow row){
  CoverArt(row);
  var identity=row==null?"":row.Key+"|"+row.Title+"|"+row.Artist+"|"+row.Subtitle;
  if(identity!=siteRowKey||(DateTime.UtcNow-lastSiteCheck).TotalSeconds>=3){siteRowKey=identity;lastSiteCheck=DateTime.UtcNow;SetBadge(row);}
 }
 void WriteVolume(double level){var row=selected;if(row!=null)MusicSessionVolume.Write(VolumeId(row.Source),(float)level);}
 async Task Command(int action,double value){
  var m=selected;if(m==null)return;
  try{
   if(action==0&&m.CanToggle){
    bool desired=!m.Playing;
    bool accepted=desired?await WinAsync.Wait(m.Session.TryPlayAsync()):await WinAsync.Wait(m.Session.TryPauseAsync());
    if(accepted&&selected!=null&&selected.Key==m.Key){pendingPlayKey=m.Key;pendingPlayState=desired;pendingPlayUntil=DateTime.UtcNow.AddMilliseconds(350);selected.Playing=desired;ReflectPlayback(desired,null);}
   }
   if(action==1&&m.CanNext){trackDirection=1;await WinAsync.Wait(m.Session.TrySkipNextAsync());}
   if(action==-1&&m.CanPrev){trackDirection=-1;await WinAsync.Wait(m.Session.TrySkipPreviousAsync());}
   if(action==2&&m.CanSeek){await SubmitSeek(m,value);return;}
   await RefreshAudio();
  }catch{}
 }
 sealed class PendingSeek {
  internal long Id; internal string Group,Title,Artist;
  internal double Fraction; internal TimeSpan Desired,Sent;
  internal DateTimeOffset Baseline;
  internal DateTime Began; internal bool Ready,NearStart,TriedStartFallback;
 }
 sealed class SeekAnchor {
  internal PendingSeek Request; internal DateTimeOffset Stamp; internal DateTime Clock; internal TimeSpan Position;
 }
 PendingSeek seeking;
 SeekAnchor seekAnchor;
 static double Fraction(AudioRow row,TimeSpan value){return row.End<=row.Start?0:Clamp((value-row.Start).TotalSeconds/(row.End-row.Start).TotalSeconds,0,1);}
 static TimeSpan StartFallback(AudioRow row){return row.End-row.Start>=TimeSpan.FromMilliseconds(120)?row.Start+TimeSpan.FromMilliseconds(120):row.Start;}
 static PendingSeek MakeSeek(AudioRow row,double target,DateTime now){
  double v=Clamp(target,0,1);var tick=row.Start.Ticks+(long)Math.Round((row.End-row.Start).Ticks*v);
  var requested=TimeSpan.FromTicks(tick);
  return new PendingSeek{Id=row.Key,Group=SourceGroup(row.Source),Title=row.Title,Artist=row.Artist,Fraction=v,Desired=requested,Sent=requested,Baseline=row.PositionStamp,Began=now,NearStart=v==0};
 }
 bool SameSeekTrack(PendingSeek request,AudioRow row) {
  if(row==null||!String.Equals(request.Title,row.Title,StringComparison.Ordinal)||!String.Equals(request.Artist,row.Artist,StringComparison.Ordinal))return false;
  if(request.Id==row.Key)return true;
  return request.Group!=null&&request.Group==SourceGroup(row.Source)&&audio.Count(r=>SourceGroup(r.Source)==request.Group)<=1;
 }
 void CancelSeek(){seeking=null;seekAnchor=null;}
 static bool CheckSeekConfirmed(PendingSeek p,AudioRow row,DateTime now){
  if(!p.Ready||row.PositionStamp<=p.Baseline)return false;
  double elapsed=Clamp((now-p.Began).TotalSeconds,0,1.3);
  double delta=(row.RawPosition-p.Sent).TotalSeconds;
  return delta>=-.38&&delta<=(row.Playing?.38+elapsed*Math.Max(.1,row.PlaybackRate):.38);
 }
 double ResolveSeek(AudioRow row,DateTime now){
  if(seeking!=null){
   var p=seeking;
   if(!SameSeekTrack(p,row)){CancelSeek();}
   else if(CheckSeekConfirmed(p,row,now)){
    seeking=null;seekAnchor=new SeekAnchor{Request=p,Stamp=row.PositionStamp,Clock=now,Position=p.Desired};
    return p.Fraction;
   } else if((now-p.Began).TotalMilliseconds<1750){
    return p.Fraction;
   } else CancelSeek();
  }
  if(seekAnchor!=null){
   var a=seekAnchor;
   if(!SameSeekTrack(a.Request,row)||row.PositionStamp>a.Stamp||(now-a.Clock).TotalSeconds>3){seekAnchor=null;}
   else {
    double elapsed=row.Playing?Clamp((now-a.Clock).TotalSeconds,0,3)*Math.Max(.1,row.PlaybackRate):0;
    return Fraction(row,a.Position+TimeSpan.FromSeconds(elapsed));
   }
  }
  return row!=null&&row.CanSeek?Fraction(row,row.Position):0;
 }
 void PaintSeek(AudioRow row){
  if(seek.IsMouseCaptured)return;
  bool pending=seeking!=null&&SameSeekTrack(seeking,row)&&DateTime.UtcNow-seeking.Began<TimeSpan.FromMilliseconds(1750);
  seek.IsEnabled=(row!=null&&row.CanSeek)||pending;
  seek.Value=ResolveSeek(row,DateTime.UtcNow);
 }
 async Task SubmitSeek(AudioRow row,double value){
  var pending=MakeSeek(row,value,DateTime.UtcNow);seeking=pending;seekAnchor=null;
  seek.Value=pending.Fraction;
  try {
   bool ok=await WinAsync.Wait(row.Session.TryChangePlaybackPositionAsync(pending.Sent.Ticks));
   if(seeking!=pending)return;pending.Ready=ok;
   if(!ok&&!pending.NearStart){CancelSeek();await RefreshAudio();return;}
   if(pending.NearStart&&StartFallback(row)>pending.Desired){
    if(ok){RequestAudio();await Task.Delay(370);}
    if(seeking!=pending)return;
    var active=selected;
    if(!SameSeekTrack(pending,active)){CancelSeek();return;}
    if(CheckSeekConfirmed(pending,active,DateTime.UtcNow)){PaintSeek(active);return;}
    // Some desktop media clients ignore an exact zero. Retry once within the first 120ms of the track.
    pending.TriedStartFallback=true;pending.Sent=StartFallback(active);
    if(active.PositionStamp>pending.Baseline)pending.Baseline=active.PositionStamp;
    ok=await WinAsync.Wait(active.Session.TryChangePlaybackPositionAsync(pending.Sent.Ticks));
    if(seeking!=pending)return;pending.Ready=ok;
   }
   if(!ok&&seeking==pending)CancelSeek();
  }catch{if(seeking==pending)CancelSeek();}
  await RefreshAudio();
 }
 void CheckSeek(){
  if(SliderPoint(11,100,14,true)!=0||SliderPoint(92,100,14,true)!=1||Math.Abs(SliderPoint(50,100,14,true)-.5)>.0001)throw new InvalidOperationException("Seek edge mapping");
  var now=DateTime.UtcNow;
  var sample=new AudioRow{Key=15,Title="Seek test",Artist="Artist",Source="MSEdge",CanSeek=true,Start=TimeSpan.Zero,End=TimeSpan.FromSeconds(200),RawPosition=TimeSpan.FromSeconds(110),Position=TimeSpan.FromSeconds(115),PositionStamp=new DateTimeOffset(now.AddMilliseconds(-500)),PlaybackRate=1};
  var p=MakeSeek(sample,.25,now);p.Ready=true;seeking=p;
  if(Math.Abs(ResolveSeek(sample,now.AddMilliseconds(120))-.25)>.0001)throw new InvalidOperationException("Stale seek position replaced click");
  sample.PositionStamp=new DateTimeOffset(now.AddMilliseconds(180));sample.RawPosition=TimeSpan.FromSeconds(54);
  if(Math.Abs(ResolveSeek(sample,now.AddMilliseconds(200))-.25)>.0001||seeking==null)throw new InvalidOperationException("Unconfirmed intermediate seek overwrote click");
  sample.PositionStamp=new DateTimeOffset(now.AddMilliseconds(230));sample.RawPosition=TimeSpan.FromSeconds(50.04);
  if(Math.Abs(ResolveSeek(sample,now.AddMilliseconds(245))-.25)>.0001||seeking!=null||seekAnchor==null)throw new InvalidOperationException("Confirmed seek jumped");
  var zero=MakeSeek(sample,0,now);if(zero.Desired!=TimeSpan.Zero||StartFallback(sample)!=TimeSpan.FromMilliseconds(120))throw new InvalidOperationException("Seek zero target");
  CancelSeek();
 }
 static BitmapSource Decode(Stream stream,int width){
  var b=new BitmapImage();b.BeginInit();b.StreamSource=stream;b.CacheOption=BitmapCacheOption.OnLoad;b.DecodePixelWidth=width;b.EndInit();b.Freeze();return b;
 }
 string shownArtKey;
 int artAttempts,artDirection=1;
 bool artBusy,artTransition;
 DateTime artNextTry;
 static string TrackKey(AudioRow r){return r==null?"":r.Key+"|"+r.Title+"|"+r.Artist;}
 static TimeSpan CoverRetryDelay(int attempt){return TimeSpan.FromMilliseconds(Math.Min(2800,260*Math.Pow(2,Math.Min(4,Math.Max(0,attempt-1)))));}
 async void CoverArt(AudioRow row){
  string key=TrackKey(row);
  bool changed=currentTrackKey!=key;
  if(changed){
   artTransition=!String.IsNullOrEmpty(currentTrackKey);currentTrackKey=key;++artEpoch;
   artAttempts=0;artBusy=false;artNextTry=DateTime.MinValue;
   artDirection=trackDirection;trackDirection=1;
   if(artTransition){
    trackOut.Text=track.Text;sideTitleOut.Text=sideTitle.Text;sideArtistOut.Text=sideArtist.Text;
    FloatLayer(trackOut,0,-10*artDirection,.92,0,155);
    FloatLayer(sideTitleOut,0,-12*artDirection,.92,0,155);FloatLayer(sideArtistOut,0,-12*artDirection,.87,0,155);
   }
   sideTitle.Text=row==null?"":row.Title;sideArtist.Text=row==null?"":row.Artist;
   track.Text=row==null?"":String.IsNullOrEmpty(row.Artist)?row.Title:row.Title+" · "+row.Artist;
   if(artTransition){
    FloatLayer(track,10*artDirection,0,.32,1,215);
    FloatLayer(sideTitle,12*artDirection,0,.30,1,215);FloatLayer(sideArtist,12*artDirection,0,.36,1,215);
   }
  }
  if(row==null){if(changed)PaintArt(null,false,1);shownArtKey="";return;}
  if(shownArtKey==key||artBusy||DateTime.UtcNow<artNextTry)return;
  artBusy=true;int epoch=artEpoch;BitmapSource art=null;
  try{
   if(row.Thumbnail!=null)using(var random=await WinAsync.Wait(row.Thumbnail.OpenReadAsync())){
    ulong length=random.Size;
    if(length>0&&length<=16000000)using(var reader=new DataReader(random.GetInputStreamAt(0))){
     byte[] data=new byte[(int)length];if(await WinAsync.Wait(reader.LoadAsync((uint)data.Length))==data.Length){
      reader.ReadBytes(data);
      art=await Task.Run(()=>{using(var ms=new MemoryStream(data))return Decode(ms,160);});
     }
    }
   }
  }catch{}
  if(epoch!=artEpoch)return;
  artBusy=false;
  if(art==null){
   artAttempts++;artNextTry=DateTime.UtcNow+CoverRetryDelay(artAttempts);
   if(artAttempts>=2&&cover.Source!=null){shownArtKey=null;PaintArt(null,false,1);}
   return;
  }
  artAttempts=0;shownArtKey=key;PaintArt(art,artTransition,artDirection);
 }
 void PaintArt(BitmapSource art,bool animate,int direction){
  if(animate){coverOut.Source=cover.Source;sideCoverOut.Source=sideCover.Source;}
  cover.Source=sideCover.Source=art;
  if(animate){FloatLayer(coverOut,0,-9*direction,.96,0,170);FloatLayer(sideCoverOut,0,-9*direction,.96,0,170);FloatLayer(cover,9*direction,0,.25,1,230);FloatLayer(sideCover,9*direction,0,.25,1,230);}
  if(art!=null){var b=new FormatConvertedBitmap(art,PixelFormats.Bgra32,null,0);var bytes=new byte[b.PixelWidth*b.PixelHeight*4];b.CopyPixels(bytes,b.PixelWidth*4,0);var c=MusicDockNative.Accent(bytes,b.PixelWidth,b.PixelHeight);coverColor=Color.FromRgb(c[0],c[1],c[2]);}
  else coverColor=Color.FromRgb(241,199,129);
  ApplyAppearance(true);
 }
 static void FloatLayer(FrameworkElement layer,double from,double to,double alpha,double final,double ms){
  var translate=new TranslateTransform(to,0);layer.RenderTransform=translate;layer.Opacity=final;
  translate.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
  layer.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(alpha,final,TimeSpan.FromMilliseconds(ms)){FillBehavior=FillBehavior.Stop});
 }
 ImageSource AppIcon(string id){
  ImageSource image;if(icons.TryGetValue(id,out image))return image;
  try{if(id.Contains("!")){var b=MediaAppIcon.Icon(id);if(b!=IntPtr.Zero)try{image=Imaging.CreateBitmapSourceFromHBitmap(b,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(19,19));image.Freeze();}finally{MediaAppIcon.DeleteObject(b);}}}catch{}
  if(image==null){
   string name=ProcessName(id);
   if(name!=null)foreach(var p in Process.GetProcessesByName(name)){using(p)try{
    var file=p.MainModule.FileName;using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(file)){if(icon==null)continue;image=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(19,19));image.Freeze();break;}
   }catch{}}
  }
  if(image!=null)icons[id]=image;return image;
 }
 static string CanonicalSite(string hint) {
  string host=(hint??"").Trim().ToLowerInvariant();Uri uri;
  if(host.StartsWith("https://")||host.StartsWith("http://")){if(!Uri.TryCreate(host,UriKind.Absolute,out uri))return null;host=uri.DnsSafeHost;}
  if(host.StartsWith("www."))host=host.Substring(4);
  if(Regex.IsMatch(host,@"^music\.yandex\.(ru|com|kz|by)$"))host="music.yandex.ru";
  return urls.ContainsKey(host)?host:null;
 }
 static string BrowserSite(AudioRow row) {
  if(row==null)return null;string browser=Browser(row.Source);if(browser==null)return null;
  var hits=new[]{CanonicalSite(row.Subtitle),CanonicalSite(row.Artist)}.Where(x=>x!=null).Distinct().ToArray();
  if(hits.Length!=0)return hits.Length==1?hits[0]:null;
  if(row.Title.Length<4||row.Artist.Length<2)return null;var found=new HashSet<string>();
  foreach(var proc in Process.GetProcessesByName(browser))using(proc)try{
   var t=proc.MainWindowTitle;
   if(t.IndexOf(row.Title,StringComparison.OrdinalIgnoreCase)<0||t.IndexOf(row.Artist,StringComparison.OrdinalIgnoreCase)<0)continue;
   if(Regex.IsMatch(t,@"\s[|\-–—]\s(?:Звук|Zvuk)(?:\s|$)",RegexOptions.IgnoreCase))found.Add("zvuk.com");
   if(Regex.IsMatch(t,@"\s[|\-–—]\sЯндекс[ .]Музыка(?:\s|$)",RegexOptions.IgnoreCase))found.Add("music.yandex.ru");
   if(Regex.IsMatch(t,@"\s[|\-–—]\sSpotify(?:\s|$)",RegexOptions.IgnoreCase))found.Add("open.spotify.com");
   if(Regex.IsMatch(t,@"\s[|\-–—]\sYouTube Music(?:\s|$)",RegexOptions.IgnoreCase))found.Add("music.youtube.com");
   else if(Regex.IsMatch(t,@"\s[|\-–—]\sYouTube(?:\s[|\-–—]|\s*$)",RegexOptions.IgnoreCase))found.Add("youtube.com");
   if(Regex.IsMatch(t,@"\s[|\-–—]\sSoundCloud(?:\s|$)",RegexOptions.IgnoreCase))found.Add("soundcloud.com");
  }catch{}
  return found.Count==1?found.First():null;
 }
 async void SetBadge(AudioRow row){
  string key=siteRowKey;Badge(row==null?null:row.AppIcon);
  string site=row!=null&&Browser(row.Source)!=null?await Task.Run(()=>BrowserSite(row)):null;
  if(siteRowKey!=key)return;badgeSite=site;ImageSource image=row==null?null:row.AppIcon;
  if(site!=null){ImageSource known;if(siteIcons.TryGetValue(site,out known))image=known;}
  Badge(image);
  if(check||site==null||siteIcons.ContainsKey(site))return;
  DateTime next;if(siteRetry.TryGetValue(site,out next)&&next>DateTime.UtcNow)return;
  siteRetry[site]=DateTime.UtcNow.AddSeconds(40);
  try{
   byte[] content=await MediaAppIcon.DownloadFavicon(urls[site]);if(content==null)return;
   using(var src=new MemoryStream(content)){
    var b=Decode(src,24);siteIcons[site]=b;if(badgeSite==site)Badge(b);
   }
  }catch{}
 }
 void Badge(ImageSource image){coverApp.Source=sideApp.Source=image;coverApp.Visibility=sideApp.Visibility=image==null?Visibility.Collapsed:Visibility.Visible;}
 static ScrollViewer Scroller(DependencyObject node){
  var hit=node as ScrollViewer;if(hit!=null)return hit;
  if(node==null)return null;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){hit=Scroller(VisualTreeHelper.GetChild(node,i));if(hit!=null)return hit;}return null;
 }
 void Wheel(object sender,MouseWheelEventArgs e){
  e.Handled=true;var sc=Scroller(list);if(sc==null)return;
  int shown=vertical?Math.Min(3,Math.Max(0,(int)Math.Floor((h/dpi-34)/38))):3;
  var limit=shown<=0||audio.Count<=shown?0:Math.Min(sc.ScrollableHeight,(audio.Count-shown)*38);
  if(limit<=.25){scrollGoal=0;sc.ScrollToVerticalOffset(0);return;}
  double from=sc.VerticalOffset;scrollGoal=Clamp(scrollGoal-Math.Sign(e.Delta)*38,0,limit);double to=scrollGoal;
  int epoch=++scrollEpoch;var clock=Stopwatch.StartNew();
  EventHandler animate=null;animate=(o,q)=>{
   if(epoch!=scrollEpoch||!Window.IsVisible){CompositionTarget.Rendering-=animate;return;}
   var t=Clamp(clock.Elapsed.TotalMilliseconds/155,0,1);sc.ScrollToVerticalOffset(Blend(from,to,1-Math.Pow(1-t,3)));if(t>=1)CompositionTarget.Rendering-=animate;};
  CompositionTarget.Rendering+=animate;
 }
}
}
