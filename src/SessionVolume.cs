using System.Collections.Generic;
using System;
using System.Runtime.InteropServices;
public static class MusicSessionVolume {
[ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
[ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDevices {
[PreserveSig] int EnumAudioEndpoints(int flow,uint state,out IntPtr collection);
[PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
}
[ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDevice {
[PreserveSig] int Activate(ref Guid iid,uint cls,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)] out object value);
[PreserveSig] int OpenPropertyStore(uint flags,out IntPtr props);
[PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
}
[ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISessions {
[PreserveSig] int GetAudioSessionControl(ref Guid id,uint flags,out IntPtr value);
[PreserveSig] int GetSimpleAudioVolume(ref Guid id,uint flags,out IntPtr value);
[PreserveSig] int GetSessionEnumerator(out IEnum sessions);
}
[ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IEnum {
[PreserveSig] int GetCount(out int count);
[PreserveSig] int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)]out object session);
}
[ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IControl {
[PreserveSig] int GetState(out int state);
[PreserveSig] int GetDisplayName(out IntPtr s);
[PreserveSig] int SetDisplayName(IntPtr s,ref Guid ctx);
[PreserveSig] int GetIconPath(out IntPtr s);
[PreserveSig] int SetIconPath(IntPtr s,ref Guid ctx);
[PreserveSig] int GetGroupingParam(out Guid g);
[PreserveSig] int SetGroupingParam(ref Guid g,ref Guid ctx);
[PreserveSig] int RegisterAudioSessionNotification(IntPtr events);
[PreserveSig] int UnregisterAudioSessionNotification(IntPtr events);
[PreserveSig] int GetSessionIdentifier(out IntPtr s);
[PreserveSig] int GetSessionInstanceIdentifier(out IntPtr s);
[PreserveSig] int GetProcessId(out uint pid);
}
[ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IVolume {
[PreserveSig] int SetMasterVolume(float level,ref Guid ctx);
[PreserveSig] int GetMasterVolume(out float level);
}
static void Release(object value) { if(value!=null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
[DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,uint pid);
[DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
[DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,System.Text.StringBuilder path,ref int length);
[DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process,ref uint length,System.Text.StringBuilder id);
public static bool Matches(uint pid,string target) {
 if(pid==0||String.IsNullOrEmpty(target))return false;
 IntPtr h=OpenProcess(0x1000,false,pid);
 if(h==IntPtr.Zero)return false;
 try{
  if(target.StartsWith("app:",StringComparison.Ordinal)){
   uint count=256;var id=new System.Text.StringBuilder((int)count);
   return GetApplicationUserModelId(h,ref count,id)==0 && String.Equals(id.ToString(),target.Substring(4),StringComparison.OrdinalIgnoreCase);
  }
  int n=1024;var image=new System.Text.StringBuilder(n);
  if(!QueryFullProcessImageName(h,0,image,ref n))return false;
  string path=image.ToString();
  if(target.StartsWith("name:",StringComparison.Ordinal))
   return String.Equals(System.IO.Path.GetFileNameWithoutExtension(path),target.Substring(5),StringComparison.OrdinalIgnoreCase);
  return String.Equals(path,target,StringComparison.OrdinalIgnoreCase);
 }catch(SystemException){return false;}
 finally{CloseHandle(h);}
}
public static float Read(string path) { return Access(path,false,0); }
public static bool Write(string path,float level) {
if(float.IsNaN(level)||level<0||level>1)return false;
return Access(path,true,level)>=0;
}
static float Access(string path,bool write,float target) {
if(String.IsNullOrEmpty(path))return -1;
IDevices devices=null;
var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
float result=-1;bool active=false;
try {
devices=(IDevices)new Enumerator();
for(int role=0;role<3;role++){
IDevice device=null; object manager=null; IEnum list=null;
try {
if(devices.GetDefaultAudioEndpoint(0,role,out device)<0||device==null) continue;
string id; if(device.GetId(out id)<0||!seen.Add(id))continue;
Guid iid=typeof(ISessions).GUID;
if(device.Activate(ref iid,23,IntPtr.Zero,out manager)<0||manager==null)continue;
int count;
if(((ISessions)manager).GetSessionEnumerator(out list)<0||list==null||list.GetCount(out count)<0)continue;
for(int i=0;i<count;i++){
object session=null;
try {
if(list.GetSession(i,out session)<0||session==null)continue;
var control=session as IControl;var volume=session as IVolume;
uint pid; int state;
if(control==null||volume==null||control.GetState(out state)<0||state==2||control.GetProcessId(out pid)!=0||!Matches(pid,path))continue;
if(write){
Guid context=Guid.Empty;
if(volume.SetMasterVolume(target,ref context)>=0)result=target;
}else{
float found;
if((result<0||(state==1&&!active))&&volume.GetMasterVolume(out found)>=0){result=found;active=state==1;}
}
}finally{Release(session);}
}
}finally{Release(list);Release(manager);Release(device);}
}
}catch(COMException){}
finally{Release(devices);}
return result;
}
}
