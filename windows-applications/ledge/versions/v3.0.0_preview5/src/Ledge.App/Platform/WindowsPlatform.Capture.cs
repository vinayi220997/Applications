using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Ledge.Core;
using Microsoft.Win32;
using SkiaSharp;
#if WINDOWS
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.ApplicationModel.DataTransfer;
#endif

namespace Ledge.App.Platform;

/// <summary>Screenshots (GDI BitBlt of the desktop), screen text (Windows.Media.Ocr: the languages installed in Windows),
/// the Windows share sheet, the Recycle Bin and privacy permission status.</summary>
public sealed partial class WindowsPlatform
{
    [DllImport("user32.dll", EntryPoint = "GetDC")] static extern IntPtr CapGetDC(IntPtr h);
    [DllImport("user32.dll", EntryPoint = "ReleaseDC")] static extern int CapReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll", EntryPoint = "DeleteObject")] static extern bool CapDeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, IntPtr bits, ref BITMAPINFOHEADER bi, uint usage);
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
    const uint SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;

    public SKBitmap? CaptureScreen(PixelRect r)
    {
        if (r.Width <= 0 || r.Height <= 0) return null;
        IntPtr screen = CapGetDC(IntPtr.Zero), mem = IntPtr.Zero, hbm = IntPtr.Zero;
        try
        {
            mem = CreateCompatibleDC(screen);
            hbm = CreateCompatibleBitmap(screen, r.Width, r.Height);
            var old = SelectObject(mem, hbm);
            var ok = BitBlt(mem, 0, 0, r.Width, r.Height, screen, r.X, r.Y, SRCCOPY | CAPTUREBLT);
            SelectObject(mem, old);
            if (!ok) return null;
            var bmp = new SKBitmap(new SKImageInfo(r.Width, r.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            var bi = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = r.Width, biHeight = -r.Height, biPlanes = 1, biBitCount = 32 };
            if (GetDIBits(mem, hbm, 0, (uint)r.Height, bmp.GetPixels(), ref bi, 0) == 0) { bmp.Dispose(); return null; }
            unsafe
            {   // GDI leaves alpha at 0: make every pixel opaque
                var p = (byte*)bmp.GetPixels();
                for (long i = 3, n = (long)r.Width * r.Height * 4; i < n; i += 4) p[i] = 255;
            }
            return bmp;
        }
        catch (Exception ex) { Log.Error("capture", ex); return null; }
        finally
        {
            if (hbm != IntPtr.Zero) CapDeleteObject(hbm);
            if (mem != IntPtr.Zero) DeleteDC(mem);
            CapReleaseDC(IntPtr.Zero, screen);
        }
    }

#if WINDOWS
    public IReadOnlyList<OcrLanguage> OcrLanguages()
    {
        try { return OcrEngine.AvailableRecognizerLanguages.Select(l => new OcrLanguage(l.LanguageTag, l.DisplayName)).ToList(); }
        catch (Exception ex) { Log.Error("ocr languages", ex); return Array.Empty<OcrLanguage>(); }
    }

    public async Task<OcrOutcome> RecognizeAsync(SKBitmap src, string language)
    {
        try
        {
            var engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(language));
            if (engine == null) return new OcrOutcome { Language = language, Engine = "Windows OCR", Error = $"Windows has no OCR for {language}. Add the language in Windows Settings › Time & language › Language & region." };
            var max = (int)OcrEngine.MaxImageDimension;
            SKBitmap bmp = src;
            if (src.Width > max || src.Height > max)
            {
                var k = Math.Min(max / (double)src.Width, max / (double)src.Height);
                bmp = src.Resize(new SKImageInfo(Math.Max(1, (int)(src.Width * k)), Math.Max(1, (int)(src.Height * k)), SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.High)!;
            }
            else if (src.ColorType != SKColorType.Bgra8888) bmp = src.Copy(SKColorType.Bgra8888);
            try
            {
                var bytes = bmp.Bytes;
                using var sb = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, bmp.Width, bmp.Height, BitmapAlphaMode.Premultiplied);
                var result = await engine.RecognizeAsync(sb);
                var lines = result.Lines.Select(l => l.Text).ToList();
                return new OcrOutcome { Text = string.Join("\n", lines), Language = language, Engine = "Windows OCR", Lines = lines.Count };
            }
            finally { if (!ReferenceEquals(bmp, src)) bmp.Dispose(); }
        }
        catch (Exception ex) { Log.Error("ocr", ex); return new OcrOutcome { Language = language, Engine = "Windows OCR", Error = "Windows OCR failed: " + ex.Message }; }
    }

    static (string[] Files, string? Text, string Title)? _share;
    static bool _shareHooked;

    public bool Share(TopLevel owner, IReadOnlyList<string> files, string? text, string title)
    {
        try
        {
            var hwnd = owner.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero) return false;
            var dtm = DataTransferManagerInterop.GetForWindow(hwnd);
            _share = (files.ToArray(), text, title);
            if (!_shareHooked)
            {
                _shareHooked = true;
                dtm.DataRequested += async (_, args) =>
                {
                    if (_share is not { } s) return;
                    var deferral = args.Request.GetDeferral();
                    try
                    {
                        args.Request.Data.Properties.Title = s.Title;
                        if (s.Text != null) args.Request.Data.SetText(s.Text);
                        if (s.Files.Length > 0)
                        {
                            var items = new List<Windows.Storage.IStorageItem>();
                            foreach (var f in s.Files) items.Add(await Windows.Storage.StorageFile.GetFileFromPathAsync(f));
                            args.Request.Data.SetStorageItems(items);
                        }
                    }
                    catch (Exception ex) { Log.Error("share", ex); args.Request.FailWithDisplayText("Ledge couldn't share this: " + ex.Message); }
                    finally { deferral.Complete(); }
                };
            }
            DataTransferManagerInterop.ShowShareUIForWindow(hwnd);
            return true;
        }
        catch (Exception ex) { Log.Error("share", ex); return false; }
    }
#else
    public IReadOnlyList<OcrLanguage> OcrLanguages() => Array.Empty<OcrLanguage>();
    public Task<OcrOutcome> RecognizeAsync(SKBitmap src, string language) => Task.FromResult(new OcrOutcome { Language = language, Error = "This build has no Windows OCR." });
    public bool Share(TopLevel owner, IReadOnlyList<string> files, string? text, string title) => false;
#endif

#if WINDOWS
    public IScreenRecorder CreateRecorder() => new WindowsRecorder();
#else
    public IScreenRecorder CreateRecorder() => new FfmpegRecorder();
#endif

    public void Recycle(string path)
    {
        if (Directory.Exists(path)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        else if (File.Exists(path)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    /// <summary>Windows privacy switches for desktop apps (Settings › Privacy &amp; security), read from the registry.</summary>
    static string Consent(string capability)
    {
        string? Read(RegistryKey root, string sub) { try { using var k = root.OpenSubKey(sub); return k?.GetValue("Value") as string; } catch { return null; } }
        var basePath = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + capability;
        var system = Read(Registry.LocalMachine, basePath);
        var user = Read(Registry.CurrentUser, basePath);
        var desktop = Read(Registry.CurrentUser, basePath + @"\NonPackaged");
        if (system == "Deny") return "Turned off for this PC";
        if (user == "Deny") return "Turned off";
        if (desktop == "Deny") return "Turned off for desktop apps";
        return "Allowed";
    }

    public IReadOnlyList<PermissionInfo> Permissions() => new[]
    {
        new PermissionInfo("Screen capture", "Allowed", "Windows doesn't ask desktop apps for this. Apps that protect their windows (some video players, password fields) show up black.", null),
        new PermissionInfo("Microphone", Consent("microphone"), "Needed only to record your voice with a screen recording.", "ms-settings:privacy-microphone"),
        new PermissionInfo("Notifications", AppHost.Settings.ShowNotifications ? "On" : "Off", "Ledge shows its own messages; switch them in General.", null),
        new PermissionInfo("Start with Windows", GetAutoStart() ? "On" : "Off", "Settings › General.", "ms-settings:startupapps"),
    };
}
