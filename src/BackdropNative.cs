using System;
using System.Runtime.InteropServices;
[ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IVisualDesktopSample { void CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)] bool top,out IntPtr target); }
[ComImport,Guid("A1BEA8BA-D726-4663-8129-6B5E7927FFA6"),InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
public interface IVisualTargetSample { object Root { [return:MarshalAs(UnmanagedType.IInspectable)] get; [param:MarshalAs(UnmanagedType.IInspectable)] set; } }
public static class PlayerBackdropNative {
[StructLayout(LayoutKind.Sequential)] public struct Q {public int Size,ThreadType,ApartmentType;}
[DllImport("CoreMessaging.dll")] public static extern int CreateDispatcherQueueController(Q q,out IntPtr controller);
[DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int length);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr CreateWindowEx(int ex,string klass,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
[DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr hwnd);
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd,IntPtr z,int x,int y,int w,int h,uint flags);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd,int command);
[DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,int key,byte alpha,uint flags);
public static IntPtr Helper(int x,int y,int w,int h) {var z=CreateWindowEx(0x082800A8,"STATIC","",0x88000000,x,y,w,h,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero); SetLayeredWindowAttributes(z,0,255,2); return z;}
public static object Attach(object compositor,IntPtr hwnd,object visual) {
int mode=1; int hr=DwmSetWindowAttribute(hwnd,17,ref mode,4);
if(hr<0)Marshal.ThrowExceptionForHR(hr);
IntPtr target;((IVisualDesktopSample)compositor).CreateDesktopWindowTarget(hwnd,false,out target);
try{object o=Marshal.GetObjectForIUnknown(target);((IVisualTargetSample)o).Root=visual;return o;}
finally{Marshal.Release(target);}
}
}
