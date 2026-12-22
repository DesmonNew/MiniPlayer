using System;
using System.Runtime.InteropServices;
public static class MediaAppIcon {
 public static System.Threading.Tasks.Task<byte[]> DownloadFavicon(string url){
  return System.Threading.Tasks.Task.Run<byte[]>(delegate {
   try {
    var request=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
    request.AllowAutoRedirect=false;request.UseDefaultCredentials=false;
    request.Proxy=null;request.Timeout=3500;request.ReadWriteTimeout=2000;
    request.UserAgent="Mini Player (favicon)";
    using(var response=(System.Net.HttpWebResponse)request.GetResponse()){
     if((int)response.StatusCode!=200 || response.ContentLength>131072 ||
        !response.ContentType.StartsWith("image/",StringComparison.OrdinalIgnoreCase))return null;
     using(var input=response.GetResponseStream()) using(var output=new System.IO.MemoryStream()){
      byte[] buffer=new byte[4096];int n;
      while((n=input.Read(buffer,0,buffer.Length))>0){if(output.Length+n>131072)return null;output.Write(buffer,0,n);}
      return output.ToArray();
     }
    }
   }catch(SystemException){return null;}
  });
 }
 [StructLayout(LayoutKind.Sequential)] struct Size {public int W,H;}
 [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface ImageFactory {[PreserveSig] int GetImage(Size size,int flags,out IntPtr bitmap);}
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out ImageFactory item);
 [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr bitmap);
 public static IntPtr Icon(string id) {
  var iid=typeof(ImageFactory).GUID; ImageFactory f;
  if(SHCreateItemFromParsingName("shell:AppsFolder\\"+id,IntPtr.Zero,ref iid,out f)!=0 || f==null)return IntPtr.Zero;
  try {IntPtr b; return f.GetImage(new Size{W=32,H=32},4,out b)==0 ? b : IntPtr.Zero;}
  finally {Marshal.ReleaseComObject(f);}
 }
}
