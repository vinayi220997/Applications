using System.Runtime.InteropServices;
using static Ledge.App.Platform.Native;

namespace Ledge.App.Platform;

/// <summary>Idle time, lock / sleep notifications and secret clipboard copies (used by the Password Wallet and Secure Notes).</summary>
public sealed partial class WindowsPlatform
{
    const int WM_WTSSESSION_CHANGE = 0x02B1, WM_POWERBROADCAST = 0x0218;
    const int WTS_SESSION_LOCK = 0x7, WTS_SESSION_LOGOFF = 0x6, PBT_APMSUSPEND = 0x4;

    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
    [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(IntPtr hWnd, int dwFlags);
    [DllImport("user32.dll")] static extern IntPtr RegisterSuspendResumeNotification(IntPtr hRecipient, int flags);

    public event Action? SessionLocked;

    void WatchSession()
    {
        try { WTSRegisterSessionNotification(_msgHwnd, 0 /* this session */); } catch (Exception ex) { Log.Error("session notification", ex); }
        try { RegisterSuspendResumeNotification(_msgHwnd, 0 /* DEVICE_NOTIFY_WINDOW_HANDLE */); } catch (Exception ex) { Log.Error("suspend notification", ex); }
    }

    bool SessionMessage(uint msg, IntPtr w)
    {
        if ((msg == WM_WTSSESSION_CHANGE && ((int)w == WTS_SESSION_LOCK || (int)w == WTS_SESSION_LOGOFF)) || (msg == WM_POWERBROADCAST && (int)w == PBT_APMSUSPEND))
        {
            try { SessionLocked?.Invoke(); } catch (Exception ex) { Log.Error("session locked handler", ex); }
            return msg == WM_WTSSESSION_CHANGE;
        }
        return false;
    }

    public double IdleSeconds()
    {
        var i = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref i)) return 0;
        return Math.Max(0, unchecked((uint)Environment.TickCount - i.dwTime) / 1000.0);
    }

    public Task SetSecretTextAsync(string text, int clearAfterSeconds)
    {
        if (!TryOpenClipboard()) throw new InvalidOperationException("The clipboard is busy. Try again.");
        uint seq;
        try
        {
            EmptyClipboard();
            SetClipboardData(CF_UNICODETEXT, ToGlobal(Utf16Z(text)));
            // Windows clipboard history (Win+V), cloud clipboard and clipboard managers that honour these formats skip it
            SetClipboardData(_fmtExclude, ToGlobal(new byte[4]));
            SetClipboardData(_fmtCanInclude, ToGlobal(BitConverter.GetBytes(0)));
            var cloud = RegisterClipboardFormat("CanUploadToCloudClipboard");
            SetClipboardData(cloud, ToGlobal(BitConverter.GetBytes(0)));
        }
        finally { CloseClipboard(); }
        MarkQuiet();
        seq = GetClipboardSequenceNumber();
        if (clearAfterSeconds > 0)
        {
            Avalonia.Threading.DispatcherTimer.RunOnce(() =>
            {
                // only if nothing else was copied since
                if (GetClipboardSequenceNumber() != seq || !TryOpenClipboard()) return;
                try { EmptyClipboard(); } finally { CloseClipboard(); }
                MarkQuiet();
            }, TimeSpan.FromSeconds(clearAfterSeconds));
        }
        return Task.CompletedTask;
    }
}
