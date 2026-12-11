using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using SkiaSharp;

namespace Ledge.App.Platform;

/// <summary>Top-level windows (for "Select window" in screenshots, screen text and recording) and capturing one window's
/// own pixels with PrintWindow, which works while the window is covered by others (not while it's minimized).</summary>
public sealed partial class WindowsPlatform
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Native.RECT r, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetWindowAttributeInt(IntPtr h, int attr, out int v, int size);
    const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;
    const uint PW_RENDERFULLCONTENT = 2, GA_ROOTOWNER = 3;

    public IReadOnlyList<WindowInfo> VisibleWindows()
    {
        var list = new List<WindowInfo>();
        var me = (uint)Environment.ProcessId;
        try
        {
            EnumWindows((h, _) =>
            {
                try
                {
                    if (!IsWindowVisible(h) || Native.IsIconic(h)) return true;
                    if (DwmGetWindowAttributeInt(h, DWMWA_CLOAKED, out var cloaked, 4) == 0 && cloaked != 0) return true;   // other virtual desktops, hidden UWP
                    var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
                    if ((ex & Native.WS_EX_TOOLWINDOW) != 0 && (ex & Native.WS_EX_APPWINDOW) == 0) return true;
                    Native.GetWindowThreadProcessId(h, out var pid);
                    if (pid == me) return true;
                    var len = GetWindowTextLengthW(h);
                    if (len == 0) return true;
                    var sb = new StringBuilder(len + 1); GetWindowTextW(h, sb, sb.Capacity);
                    if (Bounds(h) is not { } r || r.Width < 40 || r.Height < 30) return true;
                    string proc = ""; try { proc = Process.GetProcessById((int)pid).ProcessName; } catch { }
                    if (proc is "TextInputHost" or "ShellExperienceHost" or "SearchHost" or "StartMenuExperienceHost") return true;
                    list.Add(new WindowInfo(h, sb.ToString(), proc, r));
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception ex) { Log.Error("windows", ex); }
        return list;
    }

    static PixelRect? Bounds(IntPtr h)
    {
        if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out var r, Marshal.SizeOf<Native.RECT>()) != 0 && !GetWindowRect(h, out r)) return null;
        return r.Right > r.Left && r.Bottom > r.Top ? new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;
    }

    public PixelRect? WindowBounds(IntPtr handle) => Native.IsWindow(handle) && !Native.IsIconic(handle) ? Bounds(handle) : null;

    public SKBitmap? CaptureWindow(IntPtr handle)
    {
        if (!Native.IsWindow(handle) || Native.IsIconic(handle) || !GetWindowRect(handle, out var wr)) return null;
        var frame = Bounds(handle) ?? new PixelRect(wr.Left, wr.Top, wr.Right - wr.Left, wr.Bottom - wr.Top);
        int w = wr.Right - wr.Left, h = wr.Bottom - wr.Top;
        if (w <= 0 || h <= 0) return null;
        IntPtr screen = CapGetDC(IntPtr.Zero), mem = IntPtr.Zero, hbm = IntPtr.Zero;
        try
        {
            mem = CreateCompatibleDC(screen);
            hbm = CreateCompatibleBitmap(screen, w, h);
            var old = SelectObject(mem, hbm);
            var ok = PrintWindow(handle, mem, PW_RENDERFULLCONTENT);
            SelectObject(mem, old);
            if (!ok) return null;
            using var whole = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            if (GetDIBits(mem, hbm, 0, (uint)h, whole.GetPixels(), ref bi, 0) == 0) return null;
            unsafe
            {
                var p = (byte*)whole.GetPixels();
                for (long i = 3, n = (long)w * h * 4; i < n; i += 4) p[i] = 255;
            }
            // GetWindowRect includes the invisible resize border of Windows 10/11: keep only the visible frame
            int fx = Math.Clamp(frame.X - wr.Left, 0, w - 1), fy = Math.Clamp(frame.Y - wr.Top, 0, h - 1);
            int fw = Math.Clamp(frame.Width, 1, w - fx), fh = Math.Clamp(frame.Height, 1, h - fy);
            return Ledge.Core.Screenshots.Crop(whole, fx, fy, fw, fh);
        }
        catch (Exception ex) { Log.Error("capture window", ex); return null; }
        finally
        {
            if (hbm != IntPtr.Zero) CapDeleteObject(hbm);
            if (mem != IntPtr.Zero) DeleteDC(mem);
            CapReleaseDC(IntPtr.Zero, screen);
        }
    }
}
