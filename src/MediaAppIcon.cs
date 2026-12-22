using System;
using System.Runtime.InteropServices;
public static class MediaAppIcon {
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
