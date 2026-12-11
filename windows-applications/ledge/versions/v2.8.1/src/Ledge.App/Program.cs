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

        if (args.Contains("--version")) { Console.WriteLine(AppHost.Version); return 0; }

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

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new Win32PlatformOptions { RenderingMode = new[] { Win32RenderingMode.AngleEgl, Win32RenderingMode.Software } })
            .AfterSetup(_ => Dispatcher.UIThread.UnhandledException += (_, e) => { Log.Error("ui", e.Exception); Ui.Toast.Show("Something went wrong: " + e.Exception.Message, true); e.Handled = true; })
            .LogToTrace();
}
