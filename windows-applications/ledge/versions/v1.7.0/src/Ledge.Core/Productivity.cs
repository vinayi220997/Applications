using System.Globalization;
using System.Text.RegularExpressions;

namespace Ledge.Core;

// ---------------------------------------------------------------- App launcher

public enum LaunchKind { App, File, Folder, Url }

public sealed class LaunchItem
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    public string Arguments { get; set; } = "";
    public LaunchKind Kind { get; set; }

    public static LaunchItem FromTarget(string target)
    {
        target = target.Trim().Trim('"');
        if (ClipClassifier.IsUrl(target))
            return new LaunchItem { Target = target, Kind = LaunchKind.Url, Name = new Uri(target).Host.Replace("www.", "") };
        var ext = Path.GetExtension(target).ToLowerInvariant();
        var kind = Directory.Exists(target) || target.EndsWith('\\') || target.EndsWith('/') ? LaunchKind.Folder
            : ext is ".exe" or ".lnk" or ".bat" or ".cmd" or ".appref-ms" or ".url" ? LaunchKind.App
            : LaunchKind.File;
        var name = kind == LaunchKind.Folder ? new DirectoryInfo(target.TrimEnd('\\', '/')).Name : Path.GetFileNameWithoutExtension(target);
        return new LaunchItem { Target = target, Kind = kind, Name = string.IsNullOrEmpty(name) ? target : name };
    }
}

public sealed class LaunchGroup
{
    public string Name { get; set; } = "Group";
    /// <summary>Material icon name, or empty to use the first item's icon.</summary>
    public string Icon { get; set; } = "";
    public List<LaunchItem> Items { get; set; } = new();
}

public sealed class LauncherStore
{
    readonly string _path;
    public List<LaunchGroup> Groups { get; private set; }
    public event Action? Changed;

    public LauncherStore(string? path = null)
    {
        _path = path ?? AppPaths.File("launcher.json");
        Groups = JsonStore.Load<List<LaunchGroup>>(_path);
    }

    public LaunchGroup AddGroup(string name)
    {
        var baseName = string.IsNullOrWhiteSpace(name) ? "Group" : name.Trim();
        var unique = baseName;
        for (var n = 2; Groups.Any(g => g.Name == unique); n++) unique = $"{baseName} {n}";
        var g = new LaunchGroup { Name = unique };
        Groups.Add(g);
        Save();
        return g;
    }

    public void RemoveGroup(LaunchGroup g) { Groups.Remove(g); Save(); }

    public void Rename(LaunchGroup g, string name) { if (!string.IsNullOrWhiteSpace(name)) { g.Name = name.Trim(); Save(); } }

    public LaunchItem AddItem(LaunchGroup g, string target)
    {
        var item = LaunchItem.FromTarget(target);
        if (g.Items.All(i => !string.Equals(i.Target, item.Target, StringComparison.OrdinalIgnoreCase))) g.Items.Add(item);
        Save();
        return item;
    }

    public void RemoveItem(LaunchGroup g, LaunchItem item) { g.Items.Remove(item); Save(); }

    public void Move(LaunchGroup g, int delta)
    {
        var i = Groups.IndexOf(g);
        var j = Math.Clamp(i + delta, 0, Groups.Count - 1);
        if (i < 0 || i == j) return;
        Groups.RemoveAt(i); Groups.Insert(j, g);
        Save();
    }

    public void Save() { JsonStore.Save(_path, Groups); Changed?.Invoke(); }
}

// ---------------------------------------------------------------- Reminders

public sealed class Reminder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public DateTime Created { get; set; }
    public DateTime Due { get; set; }
    public bool Fired { get; set; }

    public IEnumerable<string> Links => Regex.Matches(Text, @"https?://[^\s<>""]+").Select(m => m.Value.TrimEnd('.', ',', ')', ';'));
}

public sealed class ReminderService
{
    public const int DefaultMinutes = 30, MinMinutes = 1, MaxMinutes = 180, SnoozeMinutes = 5;

    readonly string _path;
    readonly IClock _clock;
    public List<Reminder> Reminders { get; }
    public event Action? Changed;

    public ReminderService(string? path = null, IClock? clock = null)
    {
        _path = path ?? AppPaths.File("reminders.json");
        _clock = clock ?? SystemClock.Instance;
        Reminders = JsonStore.Load<List<Reminder>>(_path);
    }

    public Reminder Add(string text, int minutes)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Reminder text is required");
        if (minutes < MinMinutes || minutes > MaxMinutes) throw new ArgumentOutOfRangeException(nameof(minutes), $"Use {MinMinutes}–{MaxMinutes} minutes");
        var now = _clock.Now;
        var r = new Reminder { Text = text.Trim(), Created = now, Due = now.AddMinutes(minutes) };
        Reminders.Add(r);
        Save();
        return r;
    }

    /// <summary>Parses "10", "10m", "1h", "1h30m", "90 min".</summary>
    public static int? ParseMinutes(string text)
    {
        var t = text.Trim().ToLowerInvariant().Replace(" ", "");
        if (int.TryParse(t, out var plain)) return plain;
        var m = Regex.Match(t, @"^(?:(\d+)h(?:ours?|rs?)?)?(?:(\d+)m(?:in(?:utes?|s)?)?)?$");
        if (!m.Success || (m.Groups[1].Length == 0 && m.Groups[2].Length == 0)) return null;
        return (m.Groups[1].Length > 0 ? int.Parse(m.Groups[1].Value) * 60 : 0) + (m.Groups[2].Length > 0 ? int.Parse(m.Groups[2].Value) : 0);
    }

    public TimeSpan Remaining(Reminder r) { var d = r.Due - _clock.Now; return d < TimeSpan.Zero ? TimeSpan.Zero : d; }

    /// <summary>0..1 progress from creation to due time.</summary>
    public double Progress(Reminder r)
    {
        var total = (r.Due - r.Created).TotalSeconds;
        return total <= 0 ? 1 : Math.Clamp((_clock.Now - r.Created).TotalSeconds / total, 0, 1);
    }

    /// <summary>Returns reminders that just became due and marks them fired.</summary>
    public IReadOnlyList<Reminder> CollectDue()
    {
        var now = _clock.Now;
        var due = Reminders.Where(r => !r.Fired && r.Due <= now).ToList();
        if (due.Count == 0) return due;
        foreach (var r in due) r.Fired = true;
        Save();
        return due;
    }

    public void Dismiss(string id) { Reminders.RemoveAll(r => r.Id == id); Save(); }

    public void Snooze(string id, int minutes = SnoozeMinutes)
    {
        var r = Reminders.FirstOrDefault(x => x.Id == id);
        if (r == null) return;
        r.Created = _clock.Now; r.Due = _clock.Now.AddMinutes(minutes); r.Fired = false;
        Save();
    }

    void Save() { JsonStore.Save(_path, Reminders); Changed?.Invoke(); }
}

// ---------------------------------------------------------------- Pomodoro

public enum PomodoroPhase { Idle, Focus, ShortBreak, LongBreak }

public sealed class PomodoroTimer
{
    readonly IClock _clock;
    public TimeSpan Focus { get; set; } = TimeSpan.FromMinutes(25);
    public TimeSpan ShortBreak { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan LongBreak { get; set; } = TimeSpan.FromMinutes(15);
    public int RoundsBeforeLongBreak { get; set; } = 4;

    public PomodoroPhase Phase { get; private set; } = PomodoroPhase.Idle;
    public int CompletedFocusRounds { get; private set; }
    public bool Paused { get; private set; }
    DateTime _phaseEnd;
    TimeSpan _pausedRemaining;

    /// <summary>Raised when a phase ends by itself (old phase, new phase).</summary>
    public event Action<PomodoroPhase, PomodoroPhase>? PhaseCompleted;

    public PomodoroTimer(IClock? clock = null) => _clock = clock ?? SystemClock.Instance;

    TimeSpan Length(PomodoroPhase p) => p switch { PomodoroPhase.Focus => Focus, PomodoroPhase.ShortBreak => ShortBreak, PomodoroPhase.LongBreak => LongBreak, _ => TimeSpan.Zero };

    public TimeSpan Remaining => Phase == PomodoroPhase.Idle ? Focus : Paused ? _pausedRemaining : (_phaseEnd - _clock.Now) is var r && r > TimeSpan.Zero ? r : TimeSpan.Zero;

    public double Progress => Phase == PomodoroPhase.Idle ? 0 : 1 - Remaining.TotalSeconds / Math.Max(1, Length(Phase).TotalSeconds);

    public void Start()
    {
        if (Phase == PomodoroPhase.Idle) Enter(PomodoroPhase.Focus);
        else if (Paused) { Paused = false; _phaseEnd = _clock.Now + _pausedRemaining; }
    }

    public void Pause()
    {
        if (Phase == PomodoroPhase.Idle || Paused) return;
        _pausedRemaining = Remaining; Paused = true;
    }

    public void Reset() { Phase = PomodoroPhase.Idle; Paused = false; CompletedFocusRounds = 0; }

    public void Skip() => Advance(raise: false);

    void Enter(PomodoroPhase p) { Phase = p; Paused = false; _phaseEnd = _clock.Now + Length(p); }

    PomodoroPhase NextPhase()
    {
        if (Phase != PomodoroPhase.Focus) return PomodoroPhase.Focus;
        return (CompletedFocusRounds + 1) % RoundsBeforeLongBreak == 0 ? PomodoroPhase.LongBreak : PomodoroPhase.ShortBreak;
    }

    void Advance(bool raise)
    {
        if (Phase == PomodoroPhase.Idle) return;
        var old = Phase;
        var next = NextPhase();
        if (old == PomodoroPhase.Focus) CompletedFocusRounds++;
        Enter(next);
        if (raise) PhaseCompleted?.Invoke(old, next);
    }

    /// <summary>Call about once a second.</summary>
    public void Tick()
    {
        if (Phase != PomodoroPhase.Idle && !Paused && _clock.Now >= _phaseEnd) Advance(raise: true);
    }
}

// ---------------------------------------------------------------- Calendar & clocks

public static class CalendarTools
{
    /// <summary>6×7 grid of dates covering the month, starting on the given weekday.</summary>
    public static DateTime[] MonthGrid(int year, int month, DayOfWeek firstDay)
    {
        var first = new DateTime(year, month, 1);
        var offset = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
        var start = first.AddDays(-offset);
        return Enumerable.Range(0, 42).Select(i => start.AddDays(i)).ToArray();
    }

    public static int IsoWeek(DateTime d) => ISOWeek.GetWeekOfYear(d);

    public static readonly string[] SuggestedZones =
    {
        "UTC", "America/Los_Angeles", "America/New_York", "Europe/London", "Europe/Berlin", "Asia/Dubai", "Asia/Kolkata", "Asia/Singapore", "Asia/Tokyo", "Australia/Sydney",
    };

    public static TimeZoneInfo? FindZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch
        {
            // Windows needs Windows IDs; .NET 8 converts IANA ids when ICU is present, but try the explicit mapping too.
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var win)) try { return TimeZoneInfo.FindSystemTimeZoneById(win); } catch { }
            if (TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var iana)) try { return TimeZoneInfo.FindSystemTimeZoneById(iana); } catch { }
            return null;
        }
    }

    public static string ZoneLabel(string id) => id.Contains('/') ? id[(id.LastIndexOf('/') + 1)..].Replace('_', ' ') : id;
}

public sealed class WorldClockStore
{
    readonly string _path;
    public List<string> Zones { get; }
    public WorldClockStore(string? path = null)
    {
        _path = path ?? AppPaths.File("worldclocks.json");
        Zones = File.Exists(_path) ? JsonStore.Load<List<string>>(_path) : new List<string> { "UTC" };
    }
    public void Add(string id) { if (CalendarTools.FindZone(id) != null && !Zones.Contains(id)) { Zones.Add(id); Save(); } }
    public void Remove(string id) { Zones.Remove(id); Save(); }
    void Save() => JsonStore.Save(_path, Zones);
}

// ---------------------------------------------------------------- Colors

public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public string Hex => A == 255 ? $"#{R:X2}{G:X2}{B:X2}" : $"#{A:X2}{R:X2}{G:X2}{B:X2}";
    public string Rgb => A == 255 ? $"rgb({R}, {G}, {B})" : $"rgba({R}, {G}, {B}, {Math.Round(A / 255.0, 2).ToString(CultureInfo.InvariantCulture)})";

    public string Hsl
    {
        get
        {
            double r = R / 255.0, g = G / 255.0, b = B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2, h = 0, s = 0;
            if (max != min)
            {
                var d = max - min;
                s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
                h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
                h *= 60;
            }
            return $"hsl({Math.Round(h)}, {Math.Round(s * 100)}%, {Math.Round(l * 100)}%)";
        }
    }

    public static bool TryParse(string text, out Rgba c)
    {
        c = default;
        var t = text.Trim();
        var m = Regex.Match(t, @"^#?([0-9a-fA-F]{3,8})$");
        if (m.Success)
        {
            var h = m.Groups[1].Value;
            if (h.Length is 3 or 4) h = string.Concat(h.Select(x => $"{x}{x}"));
            if (h.Length == 6) { c = new Rgba(Convert.ToByte(h[..2], 16), Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..6], 16)); return true; }
            if (h.Length == 8) { c = new Rgba(Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..6], 16), Convert.ToByte(h[6..8], 16), Convert.ToByte(h[..2], 16)); return true; }
            return false;
        }
        m = Regex.Match(t, @"^rgba?\(\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*(?:,\s*([\d.]+)\s*)?\)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            int r = int.Parse(m.Groups[1].Value), g = int.Parse(m.Groups[2].Value), b = int.Parse(m.Groups[3].Value);
            if (r > 255 || g > 255 || b > 255) return false;
            var a = m.Groups[4].Success ? (byte)Math.Round(Math.Clamp(double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture), 0, 1) * 255) : (byte)255;
            c = new Rgba((byte)r, (byte)g, (byte)b, a);
            return true;
        }
        return false;
    }
}

// ---------------------------------------------------------------- Custom commands

public enum CommandKind { KeyboardShortcut, PowerShell, OpenTarget }

public sealed class CustomCommand
{
    public string Name { get; set; } = "";
    public CommandKind Kind { get; set; }
    /// <summary>Shortcut like "Ctrl+Shift+T", a PowerShell script, or a path/URL.</summary>
    public string Value { get; set; } = "";
    /// <summary>Optional process name (e.g. "code.exe"): the command shows only while that app is in front.</summary>
    public string? OnlyForProcess { get; set; }
}

public sealed class CommandStore
{
    readonly string _path;
    public List<CustomCommand> Commands { get; }
    public event Action? Changed;
    public CommandStore(string? path = null)
    {
        _path = path ?? AppPaths.File("commands.json");
        Commands = JsonStore.Load<List<CustomCommand>>(_path);
    }
    public void Add(CustomCommand c)
    {
        if (string.IsNullOrWhiteSpace(c.Name) || string.IsNullOrWhiteSpace(c.Value)) throw new ArgumentException("Name and value are required");
        if (c.Kind == CommandKind.KeyboardShortcut && KeyChord.Parse(c.Value) == null) throw new ArgumentException("Unrecognised shortcut: " + c.Value);
        Commands.Add(c); Save();
    }
    public void Remove(CustomCommand c) { Commands.Remove(c); Save(); }
    public IEnumerable<CustomCommand> VisibleFor(string? foregroundExe) =>
        Commands.Where(c => string.IsNullOrWhiteSpace(c.OnlyForProcess) || string.Equals(c.OnlyForProcess, Path.GetFileName(foregroundExe ?? ""), StringComparison.OrdinalIgnoreCase));
    void Save() { JsonStore.Save(_path, Commands); Changed?.Invoke(); }
}

/// <summary>A key chord expressed as Win32 virtual-key codes: modifiers then the main key.</summary>
public sealed record KeyChord(IReadOnlyList<ushort> Modifiers, ushort Key)
{
    static readonly Dictionary<string, ushort> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["space"] = 0x20, ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09, ["esc"] = 0x1B, ["escape"] = 0x1B, ["backspace"] = 0x08,
        ["delete"] = 0x2E, ["del"] = 0x2E, ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22,
        ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28, ["plus"] = 0xBB, ["minus"] = 0xBD, ["add"] = 0x6B, ["subtract"] = 0x6D,
        ["0"] = 0x30, ["printscreen"] = 0x2C, [","] = 0xBC, ["."] = 0xBE, ["/"] = 0xBF, [";"] = 0xBA, ["`"] = 0xC0, ["["] = 0xDB, ["]"] = 0xDD, ["\\"] = 0xDC, ["'"] = 0xDE, ["="] = 0xBB, ["-"] = 0xBD,
        ["volumeup"] = 0xAF, ["volumedown"] = 0xAE, ["volumemute"] = 0xAD, ["playpause"] = 0xB3, ["nexttrack"] = 0xB0, ["prevtrack"] = 0xB1,
    };

    public const ushort VkControl = 0x11, VkShift = 0x10, VkAlt = 0x12, VkWin = 0x5B;

    public static KeyChord? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var mods = new List<ushort>();
        ushort key = 0;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        // "Ctrl++" → last part empty means the plus key
        for (var i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p.Length == 0) { if (i == parts.Length - 1 && key == 0) key = 0xBB; continue; }
            switch (p.ToLowerInvariant())
            {
                case "ctrl": case "control": mods.Add(VkControl); continue;
                case "shift": mods.Add(VkShift); continue;
                case "alt": mods.Add(VkAlt); continue;
                case "win": case "windows": mods.Add(VkWin); continue;
            }
            if (key != 0) return null;
            if (Named.TryGetValue(p, out var vk)) key = vk;
            else if (p.Length == 1 && char.IsLetterOrDigit(p[0])) key = char.ToUpperInvariant(p[0]);
            else if (p.Length >= 2 && (p[0] is 'f' or 'F') && int.TryParse(p[1..], out var f) && f is >= 1 and <= 24) key = (ushort)(0x70 + f - 1);
            else return null;
        }
        return key == 0 ? null : new KeyChord(mods, key);
    }
}

// ---------------------------------------------------------------- Performance

/// <summary>CPU usage from successive GetSystemTimes samples (kernel time includes idle time).</summary>
public sealed class CpuUsageCalculator
{
    ulong _idle, _kernel, _user;
    bool _has;

    public double? Next(ulong idle, ulong kernel, ulong user)
    {
        if (!_has) { (_idle, _kernel, _user, _has) = (idle, kernel, user, true); return null; }
        var di = idle - _idle; var dk = kernel - _kernel; var du = user - _user;
        (_idle, _kernel, _user) = (idle, kernel, user);
        var total = dk + du;
        if (total == 0) return 0;
        return Math.Clamp((total - di) * 100.0 / total, 0, 100);
    }
}

public static class Bytes
{
    public static string Format(double bytes)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        var i = 0;
        while (bytes >= 1024 && i < u.Length - 1) { bytes /= 1024; i++; }
        return $"{bytes.ToString(i == 0 ? "0" : "0.0", CultureInfo.InvariantCulture)} {u[i]}";
    }
}
