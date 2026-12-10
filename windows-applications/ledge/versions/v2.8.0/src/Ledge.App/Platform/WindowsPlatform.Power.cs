using System.Runtime.InteropServices;
using Ledge.Core;

namespace Ledge.App.Platform;

public sealed partial class WindowsPlatform
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    /// <summary>Same mechanism as PowerToys Awake: a continuous execution-state request held by the UI thread
    /// (it lives as long as Ledge). Windows drops it automatically if Ledge exits.</summary>
    public void SetKeepAwake(bool system, bool display)
    {
        void Do() => SetThreadExecutionState(system ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED | (display ? ES_DISPLAY_REQUIRED : 0) : ES_CONTINUOUS);
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Do(); else Avalonia.Threading.Dispatcher.UIThread.Post(Do);
    }

    public PowerState? GetPowerState()
    {
        if (!GetSystemPowerStatus(out var s)) return null;
        var noBattery = (s.BatteryFlag & 128) != 0 || s.BatteryFlag == 255;
        return new PowerState(s.ACLineStatus == 0, noBattery || s.BatteryLifePercent == 255 ? null : s.BatteryLifePercent);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX { public int cbSize; public Native.RECT rcMonitor, rcWork; public uint dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Native.POINT pt, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr mon, ref MONITORINFOEX mi);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDCW(string driver, string? device, string? output, IntPtr init);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);

    /// <summary>Monitor width in pixels ÷ its physical width in mm (from the monitor's EDID, as Windows reports it).</summary>
    public double? MonitorPxPerMm(int x, int y)
    {
        var mon = MonitorFromPoint(new Native.POINT { X = x, Y = y }, 2);
        var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        if (mon == IntPtr.Zero || !GetMonitorInfoW(mon, ref mi)) return null;
        var dc = CreateDCW("DISPLAY", mi.szDevice, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return null;
        try
        {
            int mm = GetDeviceCaps(dc, 4 /* HORZSIZE */), px = mi.rcMonitor.Right - mi.rcMonitor.Left;
            return mm > 50 && px > 0 ? px / (double)mm : null;
        }
        finally { DeleteDC(dc); }
    }

    [DllImport("gdi32.dll", EntryPoint = "DeleteObject")] static extern bool DeleteRgnObject(IntPtr h);
    [DllImport("gdi32.dll")] static extern IntPtr CreatePolygonRgn(Native.POINT[] pts, int n, int mode);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hwnd, IntPtr rgn, bool redraw);

    public void SetWindowShape(Avalonia.Controls.Window w, Avalonia.PixelPoint[]? polygon)
    {
        var h = Hwnd(w);
        if (h == IntPtr.Zero) return;
        if (polygon == null || polygon.Length < 3) { SetWindowRgn(h, IntPtr.Zero, true); return; }
        var rgn = CreatePolygonRgn(polygon.Select(p => new Native.POINT { X = p.X, Y = p.Y }).ToArray(), polygon.Length, 2 /* WINDING */);
        if (rgn != IntPtr.Zero && SetWindowRgn(h, rgn, true) == 0) DeleteRgnObject(rgn); // on success Windows owns the region
    }
}
