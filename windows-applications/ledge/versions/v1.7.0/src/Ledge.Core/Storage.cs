using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ledge.Core;

/// <summary>Where Ledge keeps its data. Override with the LEDGE_DATA_DIR environment variable (used by tests).</summary>
public static class AppPaths
{
    public static string DataDir
    {
        get
        {
            var overrideDir = Environment.GetEnvironmentVariable("LEDGE_DATA_DIR");
            var dir = !string.IsNullOrWhiteSpace(overrideDir)
                ? overrideDir
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ledge");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string File(string name) => Path.Combine(DataDir, name);
}

public static class JsonStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T Load<T>(string path) where T : new()
    {
        try
        {
            if (System.IO.File.Exists(path))
                return JsonSerializer.Deserialize<T>(System.IO.File.ReadAllText(path), Options) ?? new T();
        }
        catch (Exception)
        {
            // A corrupt file must never stop the bar from starting: keep a copy and start fresh.
            try { System.IO.File.Copy(path, path + ".corrupt", true); } catch { }
        }
        return new T();
    }

    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        System.IO.File.Move(tmp, path, true);
    }
}

/// <summary>Time source that tests can replace.</summary>
public interface IClock { DateTime Now { get; } }
public sealed class SystemClock : IClock { public static readonly SystemClock Instance = new(); public DateTime Now => DateTime.Now; }
