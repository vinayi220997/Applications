using Avalonia;
using Avalonia.Threading;
using Ledge.App.Platform;

namespace Ledge.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // started by Chrome or Edge as a native messaging host: pass messages to the running Ledge and nothing else
        if (args.Length > 0 && args[0].StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase))
            return Extensions.BrowserBridge.RunHost(args[0]);

        var dataIdx = Array.IndexOf(args, "--data");
        if (dataIdx >= 0 && dataIdx + 1 < args.Length) Environment.SetEnvironmentVariable("LEDGE_DATA_DIR", args[dataIdx + 1]);

        var testIdx = Array.IndexOf(args, "--selftest");
        if (testIdx >= 0 && dataIdx < 0)
        {
            var outDir = testIdx + 1 < args.Length && !args[testIdx + 1].StartsWith("--") ? args[testIdx + 1] : Path.Combine(Path.GetTempPath(), "ledge-selftest");
            Environment.SetEnvironmentVariable("LEDGE_DATA_DIR", Path.Combine(outDir, "data"));
        }

        // started by "Restart Ledge": wait for the old copy to close first
        var waitIdx = Array.IndexOf(args, "--wait-for");
        if (waitIdx >= 0 && waitIdx + 1 < args.Length && int.TryParse(args[waitIdx + 1], out var oldPid))
            try { System.Diagnostics.Process.GetProcessById(oldPid).WaitForExit(20000); } catch { }

        // a restore chosen in Settings › Backup is applied now, before anything reads the data folder
        try
        {
            var aside = Core.LedgeBackup.ApplyPendingRestore(Core.AppPaths.DataDir);
            if (aside != null) Environment.SetEnvironmentVariable("LEDGE_RESTORED_FROM", aside);
        }
        catch (Exception ex) { Log.Error("apply restore", ex); }

        var recIdx = Array.IndexOf(args, "--record-test");
        if (recIdx >= 0 && recIdx + 1 < args.Length) return RecordTest(args[recIdx + 1]);
        if (args.Contains("--version")) { Console.WriteLine(AppHost.Version); return 0; }

        if (args.Contains("--exit"))
        {
            // ask a running Ledge to close properly and wait for it (the installer runs this before updating)
            try
            {
                if (EventWaitHandle.TryOpenExisting(ExitEventName, out var ev)) { ev.Set(); }
                for (var i = 0; i < 100 && Mutex.TryOpenExisting("Ledge.SingleInstance", out var m); i++) { m.Dispose(); Thread.Sleep(100); }
            }
            catch { }
            return 0;
        }

        // One bar per user session (the self-test may run beside a normal instance using its own data folder).
        using var mutex = new Mutex(true, args.Contains("--selftest") ? "Ledge.SelfTest" : "Ledge.SingleInstance", out var first);
        if (!first) return 0;

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("unhandled", (Exception)e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("unobserved task", e.Exception); e.SetObserved(); };

        try
        {
            IPlatform platform = OperatingSystem.IsWindows() ? new WindowsPlatform() : new FallbackPlatform();
            AppHost.Init(platform);
            App.Args = args;
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
        }
        catch (Exception ex)
        {
            Log.Error("fatal", ex);
            throw;
        }
    }

    public const string ExitEventName = "Ledge.ExitRequest";

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new Win32PlatformOptions { RenderingMode = new[] { Win32RenderingMode.AngleEgl, Win32RenderingMode.Software } })
            .AfterSetup(_ => Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                if (Extensions.ToolGuard.Handle(e.Exception)) return;   // 3.0 (A4): a tool's error names (or turns off) that tool
                Log.Error("ui", e.Exception); Ui.Toast.Show("Something went wrong: " + e.Exception.Message, true);
            })
            .LogToTrace();

    /// <summary>
    /// 3.0 check on a real PC: "Ledge.exe --record-test folder" records the main screen for 4 seconds (with a pause in
    /// the middle) and writes record-test.txt in that folder: frames, file size, errors. Ledge itself doesn't start.
    /// </summary>
    static int RecordTest(string folder)
    {
        var lines = new List<string> { "Ledge " + AppHost.Version + " record test " + DateTime.Now.ToString("s") };
        var code = 1;
        try
        {
            Directory.CreateDirectory(folder);
#if WINDOWS
            var w = GetSystemMetrics(0) & ~1; var h = GetSystemMetrics(1) & ~1;
            var path = Path.Combine(folder, "record-test.mp4");
            var o = new Ledge.Core.RecordingOptions { Microphone = false, DeviceAudio = true, Fps = 30 };
            var rec = new Platform.WindowsRecorder();
            string? failed = null;
            rec.Failed += m => failed = m;
            rec.StartAsync(new Platform.RecordRequest(new Avalonia.PixelRect(0, 0, w, h), path, o)).GetAwaiter().GetResult();
            lines.Add($"started {w}x{h}; sound note: {(rec.AudioNote == "" ? "none" : rec.AudioNote)}");
            Thread.Sleep(2000); rec.Pause(); Thread.Sleep(700); rec.Resume(); Thread.Sleep(2000);
            var frames = rec.FramesWritten;
            rec.StopAsync().GetAwaiter().GetResult();
            rec.Dispose();
            var bytes = File.Exists(path) ? new FileInfo(path).Length : 0;
            lines.Add($"frames {frames}; elapsed {rec.Elapsed.TotalSeconds:0.0} s; file {bytes} bytes; failure: {failed ?? "none"}");
            code = failed == null && frames > 60 && bytes > 10_000 ? 0 : 2;
            lines.Add(code == 0 ? "RESULT PASS" : "RESULT FAIL");
#else
            lines.Add("RESULT SKIP (Windows only)");
#endif
        }
        catch (Exception ex) { lines.Add("RESULT FAIL " + ex); code = 3; }
        try { File.WriteAllLines(Path.Combine(folder, "record-test.txt"), lines); } catch { }
        return code;
    }

#if WINDOWS
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
#endif
}
