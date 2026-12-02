using System.Runtime.InteropServices;
namespace OpenNotch.Interop;
internal static class Native
{
    internal const int ClipboardUpdate=0x031D, Hotkey=0x0312, MouseActivate=0x0021;
    private const int ExStyle=-20, NoActivate=0x08000000, ToolWindow=0x80, AppWindow=0x40000;
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] private static extern int GetWindowLong(nint hwnd,int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW")] private static extern int SetWindowLong(nint hwnd,int index,int style);
    [DllImport("user32.dll")] internal static extern bool AddClipboardFormatListener(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool RemoveClipboardFormatListener(nint hwnd);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool RegisterHotKey(nint hwnd,int id,uint mods,uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd,int id);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct CursorPoint { public int X,Y; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd,out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out CursorPoint point);
    internal static bool CursorInside(nint hwnd)=>GetWindowRect(hwnd,out var r)&&GetCursorPos(out var p)&&p.X>=r.Left&&p.X<r.Right&&p.Y>=r.Top&&p.Y<r.Bottom;
    private static double Scale(nint hwnd) => (GetDpiForWindow(hwnd) is uint dpi && dpi>0) ? dpi/96.0 : 1;
    internal static bool SizeMatches(nint hwnd,double width,double height)
    {
        var scale=Scale(hwnd);
        int w=(int)Math.Round(width*scale),h=(int)Math.Round(height*scale);
        return GetWindowRect(hwnd,out var r)&&Math.Abs(r.Right-r.Left-w)<=1&&Math.Abs(r.Bottom-r.Top-h)<=1;
    }
    private static readonly Guid Brightness=new("8ffee2c6-2d01-4037-ad9b-92bc64cd7d84");
    [DllImport("user32.dll")] private static extern nint RegisterPowerSettingNotification(nint hwnd,in Guid setting,uint flags);
    [DllImport("user32.dll")] internal static extern bool UnregisterPowerSettingNotification(nint handle);
    internal static nint ListenBrightness(nint hwnd)=>RegisterPowerSettingNotification(hwnd,in Brightness,0);
    internal static int? ReadBrightnessMessage(int message,nint wParam,nint lParam)
    {
        if(message!=0x0218||wParam!=0x8013||lParam==0||Marshal.PtrToStructure<Guid>(lParam)!=Brightness||Marshal.ReadInt32(lParam,16)<4)return null;
        return Math.Clamp(Marshal.ReadInt32(lParam,20),0,100);
    }
    [DllImport("user32.dll")] private static extern bool SetWindowCompositionAttribute(nint hwnd,ref Composition data);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd,nint region,bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int x1,int y1,int x2,int y2,int w,int h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [StructLayout(LayoutKind.Sequential)] private struct Accent { public int State, Flags; public uint Color; public int Animation; }
    [StructLayout(LayoutKind.Sequential)] private struct Composition { public int Attribute; public nint Data; public nuint Size; }
    internal static void SetPassive(nint hwnd,bool passive)
    {
        var style=(GetWindowLong(hwnd,ExStyle)|ToolWindow)&~AppWindow;
        SetWindowLong(hwnd,ExStyle,passive ? style|NoActivate : style&~NoActivate);
    }
    internal static void Place(nint hwnd,System.Drawing.Rectangle bounds,double width,double height,bool floating)
    {
        double scale=Scale(hwnd);
        int w=(int)Math.Round(width*scale), h=(int)Math.Round(height*scale), r=(int)Math.Round(36*scale);
        SetWindowPos(hwnd,0,bounds.Left+(bounds.Width-w)/2,bounds.Top+(floating?(int)Math.Round(8*scale):0),w,h,0x0014);
        var region=CreateRoundRectRgn(0,floating ? 0 : -r,w+1,h+1,r,r);
        if(region!=0 && SetWindowRgn(hwnd,region,true)==0) DeleteObject(region);
    }
    internal static bool ApplyAcrylic(nint hwnd,bool on)
    {
        int size=Marshal.SizeOf<Accent>();
        nint ptr=Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(new Accent { State=on ? 4 : 0, Color=0xD0221916 },ptr,false);
            var data=new Composition { Attribute=19, Data=ptr, Size=(nuint)size };
            return SetWindowCompositionAttribute(hwnd,ref data);
        }
        catch(EntryPointNotFoundException) { return false; }
        finally { Marshal.FreeHGlobal(ptr); }
    }
}