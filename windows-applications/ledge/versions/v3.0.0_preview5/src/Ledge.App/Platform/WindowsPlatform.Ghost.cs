using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Threading;
using static Ledge.App.Platform.Native;

namespace Ledge.App.Platform;

/// <summary>
/// 3.0 (B4 root cause): Windows keeps a reserved strip (an "app bar") until its owner removes it. Until 3.0 the
/// installer force-closed Ledge (taskkill /F), so every update left the bar's and the side panel's strips reserved
/// for a program that was gone, until Windows Explorer restarted. The side panel then sat one strip-width from the
/// edge and maximized windows shrank twice. 3.0 closes Ledge properly before updating, and when such a left-over
/// strip is found it offers to restart Windows Explorer, which is the only way to clear it.
/// </summary>
public sealed partial class WindowsPlatform
{
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(PT p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);

    /// <summary>Raised (on the UI thread) with the width in pixels of a strip that is reserved but has no window in it.</summary>
    public event Action<int>? LeftoverStripFound;
    readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    bool _leftoverReported;

    /// <summary>True when the screen area between the screen edge and our strip shows only the desktop: no app bar window is there.</summary>
    static bool OnlyDesktopIn(RECT gap)
    {
        if (gap.Right - gap.Left < 4 || gap.Bottom - gap.Top < 4) return false;
        foreach (var fy in new[] { 0.25, 0.5, 0.75 })
        {
            var p = new PT { X = gap.Left + (gap.Right - gap.Left) / 2, Y = gap.Top + (int)((gap.Bottom - gap.Top) * fy) };
            var h = WindowFromPoint(p);
            if (h == IntPtr.Zero) continue;
            var root = GetAncestor(h, 2 /*GA_ROOT*/);
            var sb = new StringBuilder(64);
            GetClassName(root == IntPtr.Zero ? h : root, sb, sb.Capacity);
            var cls = sb.ToString();
            if (cls is not ("Progman" or "WorkerW" or "SHELLDLL_DefView")) return false;   // a real window is there
        }
        return true;
    }

    void CheckLeftover(PixelRect screen, RECT got, uint edge)
    {
        var gap = edge switch
        {
            ABE_RIGHT => new RECT { Left = got.Right, Right = screen.Right, Top = got.Top, Bottom = got.Bottom },
            ABE_LEFT => new RECT { Left = screen.X, Right = got.Left, Top = got.Top, Bottom = got.Bottom },
            ABE_TOP => new RECT { Left = got.Left, Right = got.Right, Top = screen.Y, Bottom = got.Top },
            _ => new RECT { Left = got.Left, Right = got.Right, Top = got.Bottom, Bottom = screen.Bottom },
        };
        var size = edge is ABE_LEFT or ABE_RIGHT ? gap.Right - gap.Left : gap.Bottom - gap.Top;
        if (size <= 0) return;
        // the Windows taskbar may legitimately sit on that edge
        var tb = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        if (SHAppBarMessage(0x00000005 /*ABM_GETTASKBARPOS*/, ref tb) != UIntPtr.Zero && tb.uEdge == edge) return;
        if (!OnlyDesktopIn(gap)) return;
        Log.Info($"left-over reserved strip: {size} px on edge {edge} with no window in it (an earlier Ledge closed without releasing it)");
        if (_leftoverReported) return;
        _leftoverReported = true;
        Dispatcher.UIThread.Post(() => LeftoverStripFound?.Invoke(size));
    }

    /// <summary>Restarts Windows Explorer (taskbar, desktop and File Explorer windows come back by themselves).</summary>
    public static void RestartExplorer()
    {
        Log.Info("restarting Windows Explorer to clear left-over reserved strips");
        using (var k = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("taskkill", "/F /IM explorer.exe") { CreateNoWindow = true, UseShellExecute = false })) k?.WaitForExit(5000);
        Thread.Sleep(2500);
        if (System.Diagnostics.Process.GetProcessesByName("explorer").Length == 0)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = true });
    }

    /// <summary>Explorer restarted: its list of app bars is new, so Ledge registers its strips again.</summary>
    bool OnTaskbarCreated(uint msg)
    {
        if (msg != _taskbarCreated || _taskbarCreated == 0) return false;
        Log.Info("Windows Explorer restarted: registering the bar and side strips again");
        IsBarRegistered = false; IsSideReserved = false; _sideKey = null; _leftoverReported = false;
        Dispatcher.UIThread.Post(() => { BarNeedsLayout?.Invoke(); SideNeedsLayout?.Invoke(); });
        return true;
    }
}
