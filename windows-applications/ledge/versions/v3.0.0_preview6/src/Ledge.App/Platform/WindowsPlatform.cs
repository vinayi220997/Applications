using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Ledge.Core;
using Microsoft.Win32;
using SkiaSharp;
using static Ledge.App.Platform.Native;

namespace Ledge.App.Platform;

public sealed partial class WindowsPlatform : IPlatform
{
    public string Name => "Windows";

    readonly IntPtr _msgHwnd;
    readonly WndProc _wndProc; // kept alive for the lifetime of the window
    readonly uint _fmtHtml, _fmtRtf, _fmtPng, _fmtExclude, _fmtCanInclude;
    readonly uint _ownPid = (uint)Environment.ProcessId;
    readonly Dictionary<int, Action> _hotkeys = new();
    DispatcherTimer? _clipDebounce;

    public WindowsPlatform()
    {
        _wndProc = MessageProc;
        var cls = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = GetModuleHandle(null),
            lpszClassName = "LedgeMessageWindow",
        };
        RegisterClassEx(ref cls);
        _msgHwnd = CreateWindowEx(0, "LedgeMessageWindow", "Ledge", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, cls.hInstance, IntPtr.Zero);
        _fmtHtml = RegisterClipboardFormat("HTML Format");
        _fmtRtf = RegisterClipboardFormat("Rich Text Format");
        _fmtPng = RegisterClipboardFormat("PNG");
        _fmtExclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        _fmtCanInclude = RegisterClipboardFormat("CanIncludeInClipboardHistory");
        _appBarMsg = RegisterWindowMessage("LedgeAppBarMessage");
        _subclass = BarSubclassProc;
        WatchSession();
        RemoveStaleAppBars();
    }

    /// <summary>3.0 (B4): removes app bar space left reserved by an earlier Ledge that didn't close normally.</summary>
    void RemoveStaleAppBars()
    {
        try
        {
            var me = (uint)Environment.ProcessId;
            foreach (var h in AppBarRegistry.Load())
            {
                if (Native.IsWindow(h) && Native.GetWindowThreadProcessId(h, out var pid) != 0 && pid != me)
                {
                    // a live window of another program now has that handle: only a still-running Ledge would own it
                    if (System.Diagnostics.Process.GetProcessById((int)pid).ProcessName.StartsWith("Ledge", StringComparison.OrdinalIgnoreCase)) continue;
                }
                var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h };
                SHAppBarMessage(ABM_REMOVE, ref abd);
                Log.Info($"removed a reserved screen strip left by an earlier Ledge (window {h})");
            }
            AppBarRegistry.Clear();
        }
        catch (Exception ex) { Log.Error("stale app bars", ex); }
    }

    IntPtr MessageProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        if (msg == WM_HOTKEY && _hotkeys.TryGetValue((int)w, out var hk)) { hk(); return IntPtr.Zero; }
        if (msg == WM_CLIPBOARDUPDATE) { ScheduleClipboardRead(); return IntPtr.Zero; }
        if (SessionMessage(msg, w)) return IntPtr.Zero;
        return DefWindowProc(h, msg, w, l);
    }

    static IntPtr Hwnd(TopLevel w) => w.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    // ================================================================ app bar
    readonly uint _appBarMsg;
    readonly SubclassProc _subclass;
    IntPtr _barHwnd;
    Window? _bar;
    public bool IsBarRegistered { get; private set; }
    public event Action? BarNeedsLayout;

    public PixelRect DockBar(Window bar, LedgeSettings s, Screen screen)
    {
        var h = Hwnd(bar);
        _bar = bar;
        if (h != _barHwnd)
        {
            _barHwnd = h;
            SetWindowSubclass(h, _subclass, (UIntPtr)1, UIntPtr.Zero);
        }
        var t = (int)Math.Round(s.Thickness * screen.Scaling);
        uint edge = s.Edge switch { DockEdge.Top => ABE_TOP, DockEdge.Left => ABE_LEFT, DockEdge.Right => ABE_RIGHT, _ => ABE_BOTTOM };
        RECT rc;
        if (s.ReserveSpace)
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h, uCallbackMessage = _appBarMsg };
            if (!IsBarRegistered) { SHAppBarMessage(ABM_NEW, ref abd); IsBarRegistered = true; AppBarRegistry.Remember(h); }
            var b = screen.Bounds;
            abd.uEdge = edge;
            abd.rc = new RECT { Left = b.X, Top = b.Y, Right = b.Right, Bottom = b.Bottom };
            Shrink(ref abd.rc, edge, t);
            SHAppBarMessage(ABM_QUERYPOS, ref abd);
            Shrink(ref abd.rc, edge, t);
            var pushed = edge switch { ABE_TOP => abd.rc.Top > b.Y, ABE_LEFT => abd.rc.Left > b.X, ABE_RIGHT => abd.rc.Right < b.Right, _ => abd.rc.Bottom < b.Bottom };
            if (pushed) CheckLeftover(b, abd.rc, edge);
            SHAppBarMessage(ABM_SETPOS, ref abd);
            rc = abd.rc;
        }
        else
        {
            UndockBar(bar);
            var wa = screen.WorkingArea;
            rc = new RECT { Left = wa.X, Top = wa.Y, Right = wa.Right, Bottom = wa.Bottom };
            Shrink(ref rc, edge, t);
        }
        SetWindowPos(h, HWND_TOPMOST, rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        var placed = new PixelRect(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
        if (placed != _lastBarRect)
        {
            _lastBarRect = placed;
            Log.Info($"bar docked: screen {screen.Bounds} at {screen.Scaling:0.##}x, {s.Edge}, {t} px, reserve {s.ReserveSpace} → {placed}"
                + (GetWindowRect(h, out var real) && (real.Bottom - real.Top != placed.Height || real.Right - real.Left != placed.Width) ? $" (window is {real.Right - real.Left}×{real.Bottom - real.Top})" : ""));
        }
        return placed;
    }
    PixelRect _lastBarRect;

    static void Shrink(ref RECT rc, uint edge, int t)
    {
        switch (edge)
        {
            case ABE_TOP: rc.Bottom = rc.Top + t; break;
            case ABE_BOTTOM: rc.Top = rc.Bottom - t; break;
            case ABE_LEFT: rc.Right = rc.Left + t; break;
            case ABE_RIGHT: rc.Left = rc.Right - t; break;
        }
    }

    // ---------------------------------------------------------------- Maximum view strip (second app bar)
    readonly uint _sideMsg = RegisterWindowMessage("LedgeSideBarMessage");
    SubclassProc? _sideSubclass;
    IntPtr _sideHwnd;
    public bool IsSideReserved { get; private set; }
    public event Action? SideNeedsLayout;

    // 3.0 (B4): the strip is reserved once per (screen, side, width). Before 3.0 every Place() asked Windows again
    // (also on each ABN_POSCHANGED that our own bar caused), and Windows could count Ledge's own earlier strip, so the
    // panel landed one strip-width from the edge and maximized windows shrank twice.
    (PixelRect Screen, bool Right, int Width)? _sideKey;
    PixelRect _sideRect;
    int _sideCorrections;

    public PixelRect ReserveSide(Window w, Screen screen, bool right, int widthPx)
    {
        var h = Hwnd(w);
        if (h != _sideHwnd)
        {
            if (IsSideReserved) ReleaseSideHwnd(_sideHwnd);
            _sideHwnd = h;
            _sideSubclass ??= SideSubclassProc;
            SetWindowSubclass(h, _sideSubclass, (UIntPtr)2, UIntPtr.Zero);
        }
        var b = screen.Bounds;
        widthPx = Math.Min(widthPx, b.Width / 2);
        var key = (b, right, widthPx);
        if (IsSideReserved && _sideKey == key)
        {
            var c = _sideRect;
            SetWindowPos(h, HWND_TOPMOST, c.X, c.Y, c.Width, c.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            return c;
        }
        var edge = right ? ABE_RIGHT : ABE_LEFT;
        var wasReserved = IsSideReserved;
        var rc = QuerySide(h, b, edge, widthPx);
        var pushed = right ? rc.Right < b.Right : rc.Left > b.X;
        if (pushed && wasReserved)
        {
            // pushed inward although only our own strip should be there: register again from scratch and ask once more
            Log.Info($"side strip pushed inward to {rc.Left},{rc.Top}-{rc.Right},{rc.Bottom}; registering again");
            ReleaseSideHwnd(h);
            rc = QuerySide(h, b, edge, widthPx);
        }
        if (right ? rc.Right < b.Right : rc.Left > b.X) CheckLeftover(b, rc, edge);
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h, uCallbackMessage = _sideMsg, uEdge = edge, rc = rc };
        SHAppBarMessage(ABM_SETPOS, ref abd);
        rc = abd.rc;
        SetWindowPos(h, HWND_TOPMOST, rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        _sideKey = key;
        _sideRect = new PixelRect(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
        AppBarRegistry.Remember(h);
        Log.Info($"side strip reserved: screen {b}, {(right ? "right" : "left")}, {widthPx} px → {_sideRect}");
        var hh = h;
        DispatcherTimer.RunOnce(() =>
        {
            if (GetWindowRect(hh, out var now)) Log.Info($"side panel 1 s later: {now.Left},{now.Top}-{now.Right},{now.Bottom} (strip {_sideRect})");
        }, TimeSpan.FromSeconds(1));
        return _sideRect;
    }

    RECT QuerySide(IntPtr h, PixelRect b, uint edge, int widthPx)
    {
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h, uCallbackMessage = _sideMsg };
        if (!IsSideReserved) { SHAppBarMessage(ABM_NEW, ref abd); IsSideReserved = true; }
        abd.uEdge = edge;
        abd.rc = new RECT { Left = b.X, Top = b.Y, Right = b.Right, Bottom = b.Bottom };
        Shrink(ref abd.rc, edge, widthPx);
        SHAppBarMessage(ABM_QUERYPOS, ref abd);
        Shrink(ref abd.rc, edge, widthPx);
        return abd.rc;
    }

    public PixelRect WorkArea(Window w, Screen screen)
    {
        var h = Hwnd(w);
        var mon = h != IntPtr.Zero ? MonitorFromWindow(h, 2 /*MONITOR_DEFAULTTONEAREST*/) : IntPtr.Zero;
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
            return new PixelRect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top);
        return screen.WorkingArea;
    }

    public void PlaceWindow(Window w, PixelRect r)
    {
        var sc = w.RenderScaling;
        w.Width = r.Width / sc; w.Height = r.Height / sc;
        w.Position = r.Position;
        var h = Hwnd(w);
        if (h != IntPtr.Zero) SetWindowPos(h, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, SWP_NOACTIVATE | SWP_NOZORDER);
    }

    public void ReleaseSide(Window w)
    {
        if (!IsSideReserved) return;
        ReleaseSideHwnd(Hwnd(w) is var h && h != IntPtr.Zero ? h : _sideHwnd);
    }

    void ReleaseSideHwnd(IntPtr h)
    {
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h };
        SHAppBarMessage(ABM_REMOVE, ref abd);
        IsSideReserved = false;
        _sideKey = null;
        AppBarRegistry.Forget(h);
    }

    /// <summary>
    /// 3.0 (B5): Windows gives every top-level window a minimum height (SM_CYMIN, about 36–39 px). The Small (26 px) and
    /// Medium (30 px) bars were made taller than their reserved strip, so they grew down over the taskbar and the two
    /// topmost windows fought over the front. The bar now allows any size.
    /// </summary>
    static IntPtr AllowTinyWindow(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        var r = DefSubclassProc(h, msg, w, l);
        if (l != IntPtr.Zero) { Marshal.WriteInt32(l, 24, 1); Marshal.WriteInt32(l, 28, 1); }   // MINMAXINFO.ptMinTrackSize
        return r;
    }

    IntPtr SideSubclassProc(IntPtr h, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data)
    {
        if (msg == _sideMsg)
        {
            if ((int)w == ABN_POSCHANGED) Dispatcher.UIThread.Post(() => SideNeedsLayout?.Invoke());
            return IntPtr.Zero;
        }
        if (msg == 0x0046 /*WM_WINDOWPOSCHANGING*/ && IsSideReserved && h == _sideHwnd && _sideKey != null && l != IntPtr.Zero)
        {
            // 3.0 (B4): the strip window stays exactly on its reserved strip. When the work area shrinks, Windows moves
            // the panel into the new work area (one strip-width in from the edge, over the other windows); refuse that.
            var flags = (uint)Marshal.ReadInt32(l, 32);
            var r = _sideRect;
            if ((flags & 0x0002 /*SWP_NOMOVE*/) == 0 && (Marshal.ReadInt32(l, 16) != r.X || Marshal.ReadInt32(l, 20) != r.Y))
            {
                if (_sideCorrections++ < 5) Log.Info($"side panel was being moved to {Marshal.ReadInt32(l, 16)},{Marshal.ReadInt32(l, 20)}; kept on its strip {r}");
                Marshal.WriteInt32(l, 16, r.X); Marshal.WriteInt32(l, 20, r.Y);
            }
            if ((flags & 0x0001 /*SWP_NOSIZE*/) == 0) { Marshal.WriteInt32(l, 24, r.Width); Marshal.WriteInt32(l, 28, r.Height); }
        }
        if (IsSideReserved && (msg == 0x0006 /*WM_ACTIVATE*/ || msg == 0x0047 /*WM_WINDOWPOSCHANGED*/))
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h };
            SHAppBarMessage(msg == 0x0006 ? ABM_ACTIVATE : ABM_WINDOWPOSCHANGED, ref abd);
        }
        if (msg == 0x0002 /*WM_DESTROY*/ && IsSideReserved && h == _sideHwnd) ReleaseSideHwnd(h);
        return DefSubclassProc(h, msg, w, l);
    }

    public void UndockBar(Window bar)
    {
        if (!IsBarRegistered) return;
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = Hwnd(bar) };
        SHAppBarMessage(ABM_REMOVE, ref abd);
        IsBarRegistered = false;
        AppBarRegistry.Forget(abd.hWnd);
    }

    IntPtr BarSubclassProc(IntPtr h, uint msg, IntPtr w, IntPtr l, UIntPtr id, UIntPtr data)
    {
        if (OnTaskbarCreated(msg)) return DefSubclassProc(h, msg, w, l);
        if (msg == _appBarMsg)
        {
            switch ((int)w)
            {
                case ABN_POSCHANGED: Dispatcher.UIThread.Post(() => BarNeedsLayout?.Invoke()); break;
                case ABN_FULLSCREENAPP:
                    var fullscreen = l != IntPtr.Zero;
                    Dispatcher.UIThread.Post(() => { if (_bar != null) _bar.Topmost = !fullscreen; });
                    break;
            }
            return IntPtr.Zero;
        }
        if (msg == 0x0006 /*WM_ACTIVATE*/ && IsBarRegistered)
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h };
            SHAppBarMessage(ABM_ACTIVATE, ref abd);
        }
        if (msg == 0x0047 /*WM_WINDOWPOSCHANGED*/ && IsBarRegistered)
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = h };
            SHAppBarMessage(ABM_WINDOWPOSCHANGED, ref abd);
        }
        if (msg is WM_DISPLAYCHANGE) Dispatcher.UIThread.Post(() => BarNeedsLayout?.Invoke());
        if (msg == 0x0024 /*WM_GETMINMAXINFO*/) return AllowTinyWindow(h, msg, w, l);
        return DefSubclassProc(h, msg, w, l);
    }

    public void HideFromTaskSwitcher(Window w)
    {
        var h = Hwnd(w);
        if (h == IntPtr.Zero) return;
        var ex = (long)GetWindowLongPtr(h, GWL_EXSTYLE);
        ex = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(h, GWL_EXSTYLE, (IntPtr)ex);
    }

    public void ExcludeFromCapture(TopLevel w, bool exclude)
    {
        var h = Hwnd(w);
        if (h != IntPtr.Zero) SetWindowDisplayAffinity(h, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
    }

    // ================================================================ hotkey
    public bool RegisterHotkey(int id, string hotkey, Action callback)
    {
        UnregisterHotkey(id);
        if (!HotkeyParser.TryParse(hotkey, out var mods, out var vk)) return false;
        if (!RegisterHotKey(_msgHwnd, id, mods | MOD_NOREPEAT, vk)) return false;
        _hotkeys[id] = callback;
        return true;
    }

    public void UnregisterHotkey(int id) { UnregisterHotKey(_msgHwnd, id); _hotkeys.Remove(id); }

    // ================================================================ clipboard
    public event Action<ClipItem, byte[]?>? Copied;

    public void StartClipboardWatch() => AddClipboardFormatListener(_msgHwnd);

    void ScheduleClipboardRead()
    {
        // The copying app may still be writing formats: read shortly after the last notification.
        _clipDebounce ??= new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Background, (_, _) => { _clipDebounce!.Stop(); ReadClipboard(); });
        _clipBusyRetries = 0;
        _clipDebounce.Stop();
        _clipDebounce.Start();
    }

    /// <summary>Clipboard sequence number right after Ledge wrote something that must not be recorded (a paste from
    /// history or Copy Deck, or putting the user's clipboard back). Ledge's own user-facing Copy buttons are recorded.</summary>
    uint _quietSeq = uint.MaxValue;
    uint _lastReadSeq;
    int _clipBusyRetries;

    void MarkQuiet() => _quietSeq = GetClipboardSequenceNumber();

    bool TryOpenClipboard()
    {
        for (var i = 0; i < 10; i++) { if (OpenClipboard(_msgHwnd)) return true; Thread.Sleep(25); }
        return false;
    }

    static byte[]? GlobalBytes(IntPtr h)
    {
        if (h == IntPtr.Zero) return null;
        var p = GlobalLock(h);
        if (p == IntPtr.Zero) return null;
        try { var size = (int)GlobalSize(h); var b = new byte[size]; Marshal.Copy(p, b, 0, size); return b; }
        finally { GlobalUnlock(h); }
    }

    void ReadClipboard()
    {
        var seq = GetClipboardSequenceNumber();
        if (seq == _lastReadSeq) return; // already read this change (several notifications for one copy)
        if (GetClipboardOwner() == _msgHwnd && seq == _quietSeq) return; // Ledge restoring or pasting: not a new copy
        ClipItem? item = null;
        byte[]? png = null;
        if (!TryOpenClipboard())
        {
            // Another app (often the browser that just copied) still holds the clipboard: try again shortly instead of losing the copy.
            if (++_clipBusyRetries <= 6) DispatcherTimer.RunOnce(ReadClipboard, TimeSpan.FromMilliseconds(150 * _clipBusyRetries));
            else Log.Info("clipboard busy, copy skipped");
            return;
        }
        _lastReadSeq = seq;
        try
        {
            if (IsClipboardFormatAvailable(_fmtExclude)) return; // password managers ask monitors to skip this
            if (IsClipboardFormatAvailable(_fmtCanInclude))
            {
                var b = GlobalBytes(GetClipboardData(_fmtCanInclude));
                if (b is { Length: >= 4 } && BitConverter.ToInt32(b, 0) == 0) return;
            }
            if (IsClipboardFormatAvailable(CF_HDROP))
            {
                var h = GetClipboardData(CF_HDROP);
                var n = DragQueryFile(h, 0xFFFFFFFF, null, 0);
                var files = new List<string>();
                for (uint i = 0; i < n; i++)
                {
                    var len = DragQueryFile(h, i, null, 0);
                    var buf = new char[len + 1];
                    DragQueryFile(h, i, buf, len + 1);
                    files.Add(new string(buf, 0, (int)len));
                }
                if (files.Count > 0) item = new ClipItem { Kind = ClipKind.Files, Files = files };
            }
            else if (IsClipboardFormatAvailable(CF_UNICODETEXT))
            {
                var h = GetClipboardData(CF_UNICODETEXT);
                var p = GlobalLock(h);
                string? text = null;
                if (p != IntPtr.Zero) { text = Marshal.PtrToStringUni(p); GlobalUnlock(h); }
                if (!string.IsNullOrEmpty(text))
                {
                    string? html = null, rtf = null;
                    if (IsClipboardFormatAvailable(_fmtHtml) && GlobalBytes(GetClipboardData(_fmtHtml)) is { } hb) html = Encoding.UTF8.GetString(hb).TrimEnd('\0');
                    else if (IsClipboardFormatAvailable(_fmtRtf) && GlobalBytes(GetClipboardData(_fmtRtf)) is { } rb) rtf = Encoding.ASCII.GetString(rb).TrimEnd('\0');
                    item = ClipClassifier.FromText(text, html, rtf);
                }
            }
            else if (IsClipboardFormatAvailable(_fmtPng) && GlobalBytes(GetClipboardData(_fmtPng)) is { } pngBytes)
            {
                png = NormalizePng(pngBytes);
            }
            else if (IsClipboardFormatAvailable(CF_DIB) && GlobalBytes(GetClipboardData(CF_DIB)) is { } dib)
            {
                png = DibToPng(dib);
            }
        }
        catch (Exception ex) { Log.Error("clipboard read", ex); }
        finally { CloseClipboard(); }

        if (png != null)
        {
            using var bmp = SKBitmap.Decode(png);
            if (bmp != null) item = new ClipItem { Kind = ClipKind.Image, ImageWidth = bmp.Width, ImageHeight = bmp.Height };
        }
        if (item != null) Copied?.Invoke(item, png);
    }

    static byte[]? NormalizePng(byte[] data)
    {
        using var bmp = SKBitmap.Decode(data);
        if (bmp == null) return null;
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    /// <summary>Wraps a CF_DIB in a BMP file header and re-encodes it as PNG.</summary>
    public static byte[]? DibToPng(byte[] dib)
    {
        if (dib.Length < 40) return null;
        var biSize = BitConverter.ToInt32(dib, 0);
        var bitCount = BitConverter.ToInt16(dib, 14);
        var compression = BitConverter.ToInt32(dib, 16);
        var clrUsed = BitConverter.ToInt32(dib, 32);
        var colors = clrUsed != 0 ? clrUsed : bitCount <= 8 ? 1 << bitCount : 0;
        var masks = biSize == 40 && compression == 3 ? 12 : 0;
        var offset = 14 + biSize + masks + colors * 4;
        var file = new byte[14 + dib.Length];
        file[0] = (byte)'B'; file[1] = (byte)'M';
        BitConverter.GetBytes(file.Length).CopyTo(file, 2);
        BitConverter.GetBytes(offset).CopyTo(file, 10);
        dib.CopyTo(file, 14);
        using var bmp = SKBitmap.Decode(file);
        if (bmp == null) return null;
        // 32-bit DIBs from many apps carry an all-zero alpha channel: treat as opaque.
        if (bitCount == 32 && bmp.Pixels.All(p => p.Alpha == 0))
        {
            var px = bmp.Pixels;
            for (var i = 0; i < px.Length; i++) px[i] = px[i].WithAlpha(255);
            bmp.Pixels = px;
        }
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    static IntPtr ToGlobal(byte[] bytes)
    {
        var h = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes.Length);
        var p = GlobalLock(h);
        Marshal.Copy(bytes, 0, p, bytes.Length);
        GlobalUnlock(h);
        return h;
    }

    static byte[] Utf16Z(string s) => Encoding.Unicode.GetBytes(s + "\0");

    public Task SetClipboardAsync(ClipItem item, string imageDir) => SetClipboardCore(item, imageDir, quiet: true);

    Task SetClipboardCore(ClipItem item, string imageDir, bool quiet)
    {
        if (!TryOpenClipboard()) throw new InvalidOperationException("The clipboard is busy. Try again.");
        try
        {
            EmptyClipboard();
            switch (item.Kind)
            {
                case ClipKind.Files when item.Files is { Count: > 0 }:
                    var names = Encoding.Unicode.GetBytes(string.Concat(item.Files.Select(f => f + "\0")) + "\0");
                    var drop = new byte[20 + names.Length];
                    BitConverter.GetBytes(20).CopyTo(drop, 0);  // pFiles
                    BitConverter.GetBytes(1).CopyTo(drop, 16);  // fWide
                    names.CopyTo(drop, 20);
                    SetClipboardData(CF_HDROP, ToGlobal(drop));
                    SetClipboardData(CF_UNICODETEXT, ToGlobal(Utf16Z(string.Join("\r\n", item.Files))));
                    // one picture file: its image too, so apps that take pictures (chat, Paint, Word) paste the picture
                    if (item.Files.Count == 1 && ClipFiles.IsImage(item.Files[0]) && ClipFiles.LoadPng(item.Files[0]) is { } filePng)
                    {
                        try { PutImage(filePng); } catch { }
                    }
                    break;
                case ClipKind.Image when item.ImageFile != null:
                    var png = File.ReadAllBytes(Path.Combine(imageDir, item.ImageFile));
                    PutImage(png);
                    break;
                default:
                    SetClipboardData(CF_UNICODETEXT, ToGlobal(Utf16Z(item.Text ?? "")));
                    if (item.Kind == ClipKind.Html && item.RichData != null) SetClipboardData(_fmtHtml, ToGlobal(Encoding.UTF8.GetBytes(item.RichData + "\0")));
                    if (item.Kind == ClipKind.Rtf && item.RichData != null) SetClipboardData(_fmtRtf, ToGlobal(Encoding.ASCII.GetBytes(item.RichData + "\0")));
                    break;
            }
        }
        finally { CloseClipboard(); }
        if (quiet) MarkQuiet();
        return Task.CompletedTask;
    }

    void PutImage(byte[] png)
    {
        using var src = SKBitmap.Decode(png) ?? throw new InvalidDataException("Bad image");
        using var bmp = src.Copy(SKColorType.Bgra8888);
        int w = bmp.Width, h = bmp.Height, stride = w * 4;
        var dib = new byte[40 + stride * h];
        BitConverter.GetBytes(40).CopyTo(dib, 0);
        BitConverter.GetBytes(w).CopyTo(dib, 4);
        BitConverter.GetBytes(h).CopyTo(dib, 8); // bottom-up
        BitConverter.GetBytes((short)1).CopyTo(dib, 12);
        BitConverter.GetBytes((short)32).CopyTo(dib, 14);
        BitConverter.GetBytes(stride * h).CopyTo(dib, 20);
        var pixels = bmp.Bytes;
        for (var y = 0; y < h; y++) Buffer.BlockCopy(pixels, y * bmp.RowBytes, dib, 40 + (h - 1 - y) * stride, stride);
        SetClipboardData(CF_DIB, ToGlobal(dib));
        SetClipboardData(_fmtPng, ToGlobal(png));
    }

    public async Task PasteAsync(ClipItem item, string imageDir)
    {
        await SetClipboardAsync(item, imageDir);
        SendKeysToLastApp(new KeyChord(new[] { KeyChord.VkControl }, (ushort)'V'));
    }

    public Task<byte[]?> GetClipboardImageAsync()
    {
        byte[]? png = null;
        if (!TryOpenClipboard()) return Task.FromResult(png);
        try
        {
            if (IsClipboardFormatAvailable(_fmtPng) && GlobalBytes(GetClipboardData(_fmtPng)) is { } pngBytes) png = NormalizePng(pngBytes);
            if (png == null && IsClipboardFormatAvailable(CF_DIB) && GlobalBytes(GetClipboardData(CF_DIB)) is { } dib) png = DibToPng(dib);
        }
        catch (Exception ex) { Log.Error("clipboard image read", ex); }
        finally { CloseClipboard(); }
        return Task.FromResult(png);
    }

    public Task<IReadOnlyList<string>> GetClipboardFilesAsync()
    {
        var files = new List<string>();
        if (!TryOpenClipboard()) return Task.FromResult<IReadOnlyList<string>>(files);
        try
        {
            if (IsClipboardFormatAvailable(CF_HDROP))
            {
                var h = GetClipboardData(CF_HDROP);
                var n = DragQueryFile(h, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < n; i++)
                {
                    var len = DragQueryFile(h, i, null, 0);
                    var buf = new char[len + 1];
                    DragQueryFile(h, i, buf, len + 1);
                    files.Add(new string(buf, 0, (int)len));
                }
            }
        }
        catch (Exception ex) { Log.Error("clipboard files read", ex); }
        finally { CloseClipboard(); }
        return Task.FromResult<IReadOnlyList<string>>(files);
    }

    public Task<string?> GetClipboardTextAsync()
    {
        string? text = null;
        if (TryOpenClipboard())
        {
            try
            {
                if (IsClipboardFormatAvailable(CF_UNICODETEXT))
                {
                    var h = GetClipboardData(CF_UNICODETEXT);
                    var p = GlobalLock(h);
                    if (p != IntPtr.Zero) { text = Marshal.PtrToStringUni(p); GlobalUnlock(h); }
                }
            }
            finally { CloseClipboard(); }
        }
        return Task.FromResult(text);
    }

    public Task SetClipboardTextAsync(string text, bool addToHistory = false) => SetClipboardCore(new ClipItem { Kind = ClipKind.Text, Text = text }, "", quiet: !addToHistory);

    public Task SetClipboardImageAsync(byte[] png, bool addToHistory = false)
    {
        if (!TryOpenClipboard()) throw new InvalidOperationException("The clipboard is busy. Try again.");
        try { EmptyClipboard(); PutImage(png); } finally { CloseClipboard(); }
        if (!addToHistory) MarkQuiet();
        return Task.CompletedTask;
    }

    // ================================================================ foreground & keys
    IntPtr _lastFg;
    public string? LastForegroundProcess { get; private set; }

    public void PollForeground()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == _lastFg) return;
        GetWindowThreadProcessId(fg, out var pid);
        if (pid == _ownPid) return;
        _lastFg = fg;
        LastForegroundProcess = ProcessExe(pid);
    }

    static string? ProcessExe(uint pid)
    {
        var hp = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hp == IntPtr.Zero) return null;
        try
        {
            var buf = new char[1024]; var len = buf.Length;
            return QueryFullProcessImageName(hp, 0, buf, ref len) ? Path.GetFileName(new string(buf, 0, len)) : null;
        }
        finally { CloseHandle(hp); }
    }

    static readonly HashSet<ushort> Extended = new() { 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x5B, 0x6F, 0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB3 };

    static INPUT Key(ushort vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = (up ? KEYEVENTF_KEYUP : 0) | (Extended.Contains(vk) ? KEYEVENTF_EXTENDEDKEY : 0) } },
    };

    public static void SendChord(KeyChord chord)
    {
        var inputs = new List<INPUT>();
        foreach (var m in chord.Modifiers) inputs.Add(Key(m, false));
        inputs.Add(Key(chord.Key, false));
        inputs.Add(Key(chord.Key, true));
        foreach (var m in chord.Modifiers.Reverse()) inputs.Add(Key(m, true));
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    public void SendKeysToLastApp(KeyChord chord)
    {
        if (_lastFg != IntPtr.Zero && IsWindow(_lastFg)) SetForegroundWindow(_lastFg);
        // give the target a moment to take focus before typing into it
        DispatcherTimer.RunOnce(() => SendChord(chord), TimeSpan.FromMilliseconds(150));
    }

    IntPtr _pasteTarget;

    public bool FocusPasteTarget()
    {
        _pasteTarget = _lastFg;
        if (_pasteTarget == IntPtr.Zero || !IsWindow(_pasteTarget)) return false;
        if (GetForegroundWindow() == _pasteTarget) return true;
        SetForegroundWindow(_pasteTarget);
        return true;
    }

    public bool PasteTargetInFront() => _pasteTarget != IntPtr.Zero && IsWindow(_pasteTarget) && GetForegroundWindow() == _pasteTarget;

    public void SendChordNow(KeyChord chord) => SendChord(chord);

    public async Task<bool> WaitForModifiersReleasedAsync(int timeoutMs)
    {
        // VK_SHIFT, VK_CONTROL, VK_MENU (Alt), VK_LWIN, VK_RWIN
        var keys = new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (keys.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0))
        {
            if (sw.ElapsedMilliseconds > timeoutMs) return false;
            await Task.Delay(30);
        }
        return true;
    }

    // ================================================================ media
#if !WINDOWS
    public Task<MediaInfo?> GetMediaAsync() => Task.FromResult<MediaInfo?>(null);
    public Task MediaAsync(MediaAction action) { MediaKey(action); return Task.CompletedTask; }
#endif

    static void MediaKey(MediaAction action) =>
        SendChord(new KeyChord(Array.Empty<ushort>(), action switch { MediaAction.Next => 0xB0, MediaAction.Previous => 0xB1, _ => 0xB3 }));

    // ================================================================ performance
    readonly CpuUsageCalculator _cpu = new();
    IntPtr _pdhQuery, _gpuCounter;
    bool _pdhTried;

    public PerfSample SamplePerf()
    {
        double? cpu = GetSystemTimes(out var idle, out var kernel, out var user) ? _cpu.Next(idle, kernel, user) : null;
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref mem);
        var used = mem.ullTotalPhys - mem.ullAvailPhys;
        return new PerfSample(cpu, mem.dwMemoryLoad, used, mem.ullTotalPhys, SampleGpu());
    }

    unsafe double? SampleGpu()
    {
        try
        {
            if (!_pdhTried)
            {
                _pdhTried = true;
                if (PdhOpenQuery(null, IntPtr.Zero, out _pdhQuery) != 0) return null;
                if (PdhAddEnglishCounter(_pdhQuery, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _gpuCounter) != 0) { _gpuCounter = IntPtr.Zero; return null; }
                PdhCollectQueryData(_pdhQuery);
                return null;
            }
            if (_gpuCounter == IntPtr.Zero) return null;
            if (PdhCollectQueryData(_pdhQuery) != 0) return null;
            uint size = 0;
            var r = PdhGetFormattedCounterArray(_gpuCounter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out var count, IntPtr.Zero);
            if (r != PDH_MORE_DATA || size == 0) return null;
            var buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(_gpuCounter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out count, buf) != 0) return null;
                // PDH_FMT_COUNTERVALUE_ITEM_W: name pointer, then {DWORD status; padding; double value}
                var perAdapter = new Dictionary<string, double>();
                var itemSize = IntPtr.Size + 16;
                for (var i = 0; i < count; i++)
                {
                    var p = buf + i * itemSize;
                    var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(p)) ?? "";
                    var status = (uint)Marshal.ReadInt32(p + IntPtr.Size);
                    if (status != 0) continue;
                    var value = *(double*)(p + IntPtr.Size + 8);
                    var phys = name.Contains("phys_") ? name[name.IndexOf("phys_", StringComparison.Ordinal)..].Split('_')[1] : "0";
                    var engine = name.Contains("engtype_") ? name[(name.IndexOf("engtype_", StringComparison.Ordinal) + 8)..] : "?";
                    var key = phys + "|" + engine;
                    perAdapter[key] = perAdapter.GetValueOrDefault(key) + value;
                }
                return perAdapter.Count == 0 ? 0 : Math.Clamp(perAdapter.Values.Max(), 0, 100);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch (Exception ex) { Log.Error("gpu sample", ex); _gpuCounter = IntPtr.Zero; return null; }
    }

    public Rgba? PixelAtCursor()
    {
        if (!GetCursorPos(out var p)) return null;
        var dc = GetDC(IntPtr.Zero);
        try
        {
            var c = GetPixel(dc, p.X, p.Y);
            if (c == 0xFFFFFFFF) return null;
            return new Rgba((byte)(c & 0xFF), (byte)((c >> 8) & 0xFF), (byte)((c >> 16) & 0xFF));
        }
        finally { ReleaseDC(IntPtr.Zero, dc); }
    }

    public PixelPoint CursorPosition() => GetCursorPos(out var p) ? new PixelPoint(p.X, p.Y) : default;

    // ================================================================ shell
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public void SetAutoStart(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue("Ledge", $"\"{Environment.ProcessPath}\" --startup");
        else key.DeleteValue("Ledge", false);
    }

    public bool GetAutoStart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("Ledge") is string;
    }

    public IReadOnlyList<InstalledBrowser> InstalledBrowsers()
    {
        var result = new List<InstalledBrowser>();
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        foreach (var path in new[] { @"SOFTWARE\Clients\StartMenuInternet", @"SOFTWARE\WOW6432Node\Clients\StartMenuInternet" })
        {
            using var key = root.OpenSubKey(path);
            if (key == null) continue;
            foreach (var sub in key.GetSubKeyNames())
            {
                using var b = key.OpenSubKey(sub);
                var name = b?.GetValue(null) as string ?? sub;
                using var cmd = b?.OpenSubKey(@"shell\open\command");
                var exe = (cmd?.GetValue(null) as string)?.Trim().Trim('"');
                if (string.IsNullOrEmpty(exe)) continue;
                if (exe.Contains("\" ")) exe = exe[..exe.IndexOf('"')];
                if (File.Exists(exe) && result.All(r => !string.Equals(r.Path, exe, StringComparison.OrdinalIgnoreCase)))
                    result.Add(new InstalledBrowser(name, exe));
            }
        }
        return result.OrderBy(r => r.Name).ToList();
    }

    public bool FocusRunning(string exePath)
    {
        try
        {
            if (!exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            var full = Path.GetFullPath(exePath);
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(full)))
            {
                using (p)
                {
                    string? file = null;
                    try { file = p.MainModule?.FileName; } catch { }
                    if (file == null || !string.Equals(file, full, StringComparison.OrdinalIgnoreCase)) continue;
                    var h = p.MainWindowHandle;
                    if (h == IntPtr.Zero) continue;
                    if (IsIconic(h)) ShowWindow(h, 9 /*SW_RESTORE*/);
                    SetForegroundWindow(h);
                    return true;
                }
            }
        }
        catch { }
        return false;
    }

    public void Open(string target, string arguments = "", bool asAdmin = false)
    {
        var psi = new ProcessStartInfo(target) { UseShellExecute = true, Arguments = arguments };
        if (asAdmin) psi.Verb = "runas";
        if (Directory.Exists(target)) psi.WorkingDirectory = target;
        else if (Path.IsPathRooted(target) && Path.GetDirectoryName(target) is { } dir && Directory.Exists(dir)) psi.WorkingDirectory = dir;
        Process.Start(psi);
    }

    public void OpenWith(string exe, string argument) => Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, ArgumentList = { argument } });

    public void ShowInFolder(string path) => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + path }, UseShellExecute = false });

    public byte[]? FileIconPng(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon == null) return null;
            using var bmp = icon.ToBitmap();
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
        catch { return null; }
    }

    public string Protect(string secret) =>
        string.IsNullOrEmpty(secret) ? "" : "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), null, DataProtectionScope.CurrentUser));

    public string Unprotect(string data)
    {
        if (string.IsNullOrEmpty(data)) return "";
        try
        {
            return data.StartsWith("dpapi:")
                ? Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(data[6..]), null, DataProtectionScope.CurrentUser))
                : data;
        }
        catch { return ""; }
    }
}
