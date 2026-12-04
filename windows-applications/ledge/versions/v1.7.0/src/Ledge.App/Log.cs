using Ledge.Core;

namespace Ledge.App;

public static class Log
{
    static readonly object Gate = new();
    public static string PathName => AppPaths.File("ledge.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Error(string context, Exception ex) => Write("ERROR", $"{context}: {ex}");

    static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                var fi = new FileInfo(PathName);
                if (fi.Exists && fi.Length > 1_000_000) File.Move(PathName, PathName + ".old", true);
                File.AppendAllText(PathName, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
