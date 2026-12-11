using System.Globalization;
using System.Text;

namespace Ledge.Core;

// =====================================================================================================
//  Alarms: reminders on a schedule (once, several times a day, daily, weekdays, chosen days, every N days,
//  every N minutes between two times, monthly) with their own sound, look and dismiss rules.
// =====================================================================================================

public enum ReminderKind { Timer, Alarm }
public enum RepeatKind { Once, Daily, Weekdays, Weekly, EveryNDays, Interval, Monthly }
public enum AlertStyle { Popup, FullScreen, Quiet }
/// <summary>What a full-screen alarm asks before it can be dismissed.</summary>
public enum DismissChallenge { None, Hold, TypeWord, Math }
public enum AlarmAnimation { None, Pulse, Bounce, Shake, Confetti, Fade, Lottie }
public enum AlarmAction { Success, Cancel, Snooze, Later }

public sealed class ReminderSchedule
{
    public RepeatKind Repeat { get; set; } = RepeatKind.Once;
    /// <summary>Times of day, "HH:mm" (several = several alarms a day).</summary>
    public List<string> Times { get; set; } = new() { "08:00" };
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime? EndDate { get; set; }
    /// <summary>Weekly: the days. Interval: limit to these days (none = every day).</summary>
    public List<DayOfWeek> Days { get; set; } = new();
    public int EveryDays { get; set; } = 2;
    /// <summary>Interval: every N minutes from <see cref="IntervalFrom"/> to <see cref="IntervalTo"/>.</summary>
    public int IntervalMinutes { get; set; } = 60;
    public string IntervalFrom { get; set; } = "09:00";
    public string IntervalTo { get; set; } = "18:00";
    public int DayOfMonth { get; set; } = 1;

    public static bool TryTime(string? s, out TimeSpan t)
    {
        t = default;
        if (string.IsNullOrWhiteSpace(s)) return false;
        var v = s.Trim().ToLowerInvariant().Replace(".", ":");
        var pm = v.EndsWith("pm"); var am = v.EndsWith("am");
        if (pm || am) v = v[..^2].Trim();
        if (!v.Contains(':')) v = v.Length <= 2 ? v + ":00" : v.Length == 4 ? v[..2] + ":" + v[2..] : v.Length == 3 ? v[..1] + ":" + v[1..] : v;
        var parts = v.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m) || m is < 0 or > 59) return false;
        if (pm || am) { if (h is < 1 or > 12) return false; h = h % 12 + (pm ? 12 : 0); }
        if (h is < 0 or > 23) return false;
        t = new TimeSpan(h, m, 0);
        return true;
    }

    public static string FormatTime(TimeSpan t) => $"{t.Hours:00}:{t.Minutes:00}";

    public void Normalize()
    {
        Times = (Times ?? new()).Select(x => TryTime(x, out var t) ? FormatTime(t) : null).Where(x => x != null).Cast<string>().Distinct().OrderBy(x => x).ToList();
        Days = (Days ?? new()).Distinct().OrderBy(d => ((int)d + 6) % 7).ToList();
        EveryDays = Math.Clamp(EveryDays, 1, 365);
        IntervalMinutes = Math.Clamp(IntervalMinutes, 1, 24 * 60);
        DayOfMonth = Math.Clamp(DayOfMonth, 1, 31);
        StartDate = StartDate.Date;
        if (EndDate is { } e) EndDate = e.Date;
        IntervalFrom = TryTime(IntervalFrom, out var f) ? FormatTime(f) : "09:00";
        IntervalTo = TryTime(IntervalTo, out var to) ? FormatTime(to) : "18:00";
    }

    /// <summary>Why this schedule can't ring, or null when it's fine.</summary>
    public string? Problem()
    {
        if (Repeat != RepeatKind.Interval && Times.Count == 0) return "Add at least one time.";
        if (Repeat == RepeatKind.Weekly && Days.Count == 0) return "Choose at least one day.";
        if (Repeat == RepeatKind.Interval && TryTime(IntervalFrom, out var f) && TryTime(IntervalTo, out var t) && t < f) return "The interval must end after it starts.";
        if (EndDate is { } e && e < StartDate) return "The end date is before the start date.";
        return null;
    }

    bool DayMatches(DateTime day) => Repeat switch
    {
        RepeatKind.Once => day == StartDate.Date,
        RepeatKind.Daily => true,
        RepeatKind.Weekdays => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday),
        RepeatKind.Weekly => Days.Contains(day.DayOfWeek),
        RepeatKind.EveryNDays => (day - StartDate.Date).Days % Math.Max(1, EveryDays) == 0,
        RepeatKind.Interval => Days.Count == 0 || Days.Contains(day.DayOfWeek),
        RepeatKind.Monthly => day.Day == Math.Min(DayOfMonth, DateTime.DaysInMonth(day.Year, day.Month)),
        _ => false,
    };

    IEnumerable<TimeSpan> TimesOfDay()
    {
        if (Repeat == RepeatKind.Interval)
        {
            if (!TryTime(IntervalFrom, out var f) || !TryTime(IntervalTo, out var t)) yield break;
            for (var x = f; x <= t; x += TimeSpan.FromMinutes(Math.Max(1, IntervalMinutes))) yield return x;
            yield break;
        }
        foreach (var s in Times.Select(x => TryTime(x, out var t) ? t : (TimeSpan?)null).Where(t => t != null).Select(t => t!.Value).OrderBy(t => t)) yield return s;
    }

    /// <summary>The first ring strictly after <paramref name="after"/>, or null when the schedule has ended.</summary>
    public DateTime? Next(DateTime after)
    {
        if (Problem() != null) return null;
        var times = TimesOfDay().ToList();
        if (times.Count == 0) return null;
        var day = after.Date < StartDate.Date ? StartDate.Date : after.Date;
        for (var i = 0; i < 800; i++, day = day.AddDays(1))
        {
            if (EndDate is { } e && day > e) return null;
            if (!DayMatches(day)) { if (Repeat == RepeatKind.Once && day > StartDate.Date) return null; continue; }
            foreach (var t in times)
            {
                var at = day + t;
                if (at > after) return at;
            }
            if (Repeat == RepeatKind.Once) return null;
        }
        return null;
    }

    /// <summary>The next <paramref name="count"/> rings after a moment (for the editor's preview).</summary>
    public List<DateTime> Upcoming(DateTime after, int count)
    {
        var list = new List<DateTime>();
        var t = after;
        while (list.Count < count && Next(t) is { } n) { list.Add(n); t = n; }
        return list;
    }

    static string DayName(DayOfWeek d) => CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedDayName(d);

    public string Describe()
    {
        var times = string.Join(", ", Times);
        var span = EndDate is { } e ? $" until {e:d MMM yyyy}" : "";
        return Repeat switch
        {
            RepeatKind.Once => $"Once on {StartDate:ddd d MMM} at {times}",
            RepeatKind.Daily => $"Every day at {times}{span}",
            RepeatKind.Weekdays => $"Weekdays at {times}{span}",
            RepeatKind.Weekly => $"{string.Join(", ", Days.Select(DayName))} at {times}{span}",
            RepeatKind.EveryNDays => $"Every {EveryDays} days at {times}{span}",
            RepeatKind.Interval => $"Every {Duration(IntervalMinutes)} from {IntervalFrom} to {IntervalTo}" + (Days.Count > 0 ? " on " + string.Join(", ", Days.Select(DayName)) : "") + span,
            RepeatKind.Monthly => $"Monthly on day {DayOfMonth} at {times}{span}",
            _ => "",
        };
    }

    public static string Duration(int minutes) => minutes % 60 == 0 ? $"{minutes / 60} hour{(minutes == 60 ? "" : "s")}" : minutes > 60 ? $"{minutes / 60} h {minutes % 60} min" : $"{minutes} min";
}

public sealed class ActionAnimation
{
    public AlarmAnimation Animation { get; set; } = AlarmAnimation.Fade;
    /// <summary>A Lottie (Bodymovin JSON) file, used when <see cref="Animation"/> is Lottie.</summary>
    public string LottieFile { get; set; } = "";
}

public sealed class AlertOptions
{
    public AlertStyle Style { get; set; } = AlertStyle.FullScreen;
    /// <summary>Built-in sound id (see <see cref="AlarmSounds"/>), "none", or "file" for <see cref="SoundFile"/>.</summary>
    public string Sound { get; set; } = "chime";
    public string SoundFile { get; set; } = "";
    public int Volume { get; set; } = 80;
    public bool LoopSound { get; set; } = true;
    /// <summary>How long it rings before it counts as missed.</summary>
    public int RingSeconds { get; set; } = 60;
    public int SnoozeMinutes { get; set; } = 5;
    /// <summary>How many times it may be snoozed (0 = no snooze).</summary>
    public int MaxSnoozes { get; set; } = 3;
    /// <summary>When nobody answers it, ring again this many times (every snooze length).</summary>
    public int RepeatIfMissed { get; set; } = 2;
    public bool Vibrate { get; set; }
    public string Message { get; set; } = "";
    public string Emoji { get; set; } = "⏰";
    public string ImagePath { get; set; } = "";
    /// <summary>Night, Sunrise, Calm, Bold, Minimal or Custom (<see cref="Background"/>/<see cref="Foreground"/>).</summary>
    public string Template { get; set; } = "Night";
    public string Background { get; set; } = "#101828";
    public string Foreground { get; set; } = "#FFFFFF";
    public AlarmAnimation Animation { get; set; } = AlarmAnimation.Pulse;
    public string LottieFile { get; set; } = "";
    public DismissChallenge Challenge { get; set; } = DismissChallenge.None;
    public string ChallengeWord { get; set; } = "awake";
    public int HoldSeconds { get; set; } = 3;
    /// <summary>"Remember me later": how long until it comes back.</summary>
    public int LaterMinutes { get; set; } = 60;
    public ActionAnimation OnSuccess { get; set; } = new() { Animation = AlarmAnimation.Confetti };
    public ActionAnimation OnCancel { get; set; } = new() { Animation = AlarmAnimation.Fade };
    public ActionAnimation OnSnooze { get; set; } = new() { Animation = AlarmAnimation.Bounce };
    public ActionAnimation OnLater { get; set; } = new() { Animation = AlarmAnimation.Fade };

    public static readonly string[] Templates = { "Night", "Sunrise", "Calm", "Bold", "Minimal", "Custom" };

    /// <summary>The template's colours (background top, background bottom, text).</summary>
    public (string Top, string Bottom, string Text) Colors() => Template switch
    {
        "Sunrise" => ("#FF7E5F", "#FEB47B", "#FFFFFF"),
        "Calm" => ("#0F766E", "#134E4A", "#ECFEFF"),
        "Bold" => ("#B91C1C", "#7F1D1D", "#FFFFFF"),
        "Minimal" => ("#F8FAFC", "#E2E8F0", "#0F172A"),
        "Custom" => (Background, Background, Foreground),
        _ => ("#1E293B", "#0B1120", "#FFFFFF"),
    };

    public ActionAnimation For(AlarmAction a) => a switch { AlarmAction.Success => OnSuccess, AlarmAction.Cancel => OnCancel, AlarmAction.Snooze => OnSnooze, _ => OnLater };

    public AlertOptions Clone() => System.Text.Json.JsonSerializer.Deserialize<AlertOptions>(System.Text.Json.JsonSerializer.Serialize(this))!;

    public void Normalize()
    {
        Volume = Math.Clamp(Volume, 0, 100);
        RingSeconds = Math.Clamp(RingSeconds, 5, 3600);
        SnoozeMinutes = Math.Clamp(SnoozeMinutes, 1, 240);
        MaxSnoozes = Math.Clamp(MaxSnoozes, 0, 20);
        RepeatIfMissed = Math.Clamp(RepeatIfMissed, 0, 10);
        HoldSeconds = Math.Clamp(HoldSeconds, 1, 30);
        LaterMinutes = Math.Clamp(LaterMinutes, 5, 7 * 24 * 60);
        Sound = string.IsNullOrWhiteSpace(Sound) ? "chime" : Sound;
        ChallengeWord = string.IsNullOrWhiteSpace(ChallengeWord) ? "awake" : ChallengeWord.Trim();
        if (!Templates.Contains(Template)) Template = "Night";
        OnSuccess ??= new(); OnCancel ??= new(); OnSnooze ??= new(); OnLater ??= new();
        Message ??= ""; Emoji ??= ""; ImagePath ??= ""; LottieFile ??= ""; SoundFile ??= "";
    }
}

/// <summary>Built-in alarm sounds, made here as WAV (no sound files are shipped).</summary>
public static class AlarmSounds
{
    public static readonly (string Id, string Name)[] All =
    {
        ("chime", "Chime"), ("beep", "Beep beep"), ("bell", "Bell"), ("digital", "Digital alarm"), ("gentle", "Gentle rise"), ("none", "No sound"),
    };

    /// <summary>A 16-bit mono 22 kHz WAV of the sound (about 2–4 seconds, made to loop).</summary>
    public static byte[] Wav(string id)
    {
        const int rate = 22050;
        var samples = new List<float>();
        void Tone(double hz, double seconds, double vol = 0.6, double decay = 0, double attack = 0.01, double harmonic = 0)
        {
            var n = (int)(seconds * rate);
            for (var i = 0; i < n; i++)
            {
                var t = i / (double)rate;
                var env = Math.Min(1, t / Math.Max(0.001, attack)) * (decay > 0 ? Math.Exp(-t * decay) : 1) * Math.Min(1, (seconds - t) / 0.01);
                var v = Math.Sin(2 * Math.PI * hz * t) + harmonic * Math.Sin(4 * Math.PI * hz * t);
                samples.Add((float)(vol * env * v / (1 + harmonic)));
            }
        }
        void Silence(double s) { for (var i = 0; i < (int)(s * rate); i++) samples.Add(0); }
        switch (id)
        {
            case "beep": for (var k = 0; k < 4; k++) { Tone(1000, 0.12, 0.5); Silence(0.08); } Silence(0.6); break;
            case "bell": Tone(660, 1.6, 0.6, decay: 2.2, harmonic: 0.5); Tone(880, 1.6, 0.5, decay: 2.2, harmonic: 0.5); break;
            case "digital": for (var k = 0; k < 2; k++) { for (var j = 0; j < 4; j++) { Tone(2000, 0.07, 0.4); Silence(0.05); } Silence(0.4); } break;
            case "gentle": for (var k = 0; k < 4; k++) { Tone(440 * Math.Pow(1.12246, k * 2), 0.45, 0.15 + 0.12 * k, decay: 1.5); } Silence(0.5); break;
            case "none": Silence(0.5); break;
            default: Tone(784, 0.5, 0.5, decay: 3); Tone(988, 0.5, 0.5, decay: 3); Tone(1175, 0.9, 0.5, decay: 2.5); Silence(0.6); break;   // chime
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms, Encoding.ASCII);
        var dataBytes = samples.Count * 2;
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataBytes); w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataBytes);
        foreach (var s in samples) w.Write((short)Math.Clamp(s * 32767, -32768, 32767));
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>The built-in sound as a file in <paramref name="dir"/> (made once).</summary>
    public static string File(string id, string dir)
    {
        Directory.CreateDirectory(dir);
        var p = Path.Combine(dir, $"alarm-{(All.Any(a => a.Id == id) ? id : "chime")}.wav");
        if (!System.IO.File.Exists(p)) System.IO.File.WriteAllBytes(p, Wav(id));
        return p;
    }
}

/// <summary>Small tasks a full-screen alarm can ask for before it goes away.</summary>
public static class AlarmChallenge
{
    public static (string Question, int Answer) NewSum(Random rnd)
    {
        var a = rnd.Next(12, 60); var b = rnd.Next(3, 30);
        return rnd.Next(2) == 0 ? ($"{a} + {b}", a + b) : ($"{a + b} − {b}", a);
    }

    public static bool CheckSum(string? typed, int answer) => int.TryParse((typed ?? "").Trim(), out var v) && v == answer;
    public static bool CheckWord(string? typed, string word) => string.Equals((typed ?? "").Trim(), word.Trim(), StringComparison.OrdinalIgnoreCase);

    public static string Describe(AlertOptions o) => o.Challenge switch
    {
        DismissChallenge.Hold => $"Hold the button for {o.HoldSeconds} seconds",
        DismissChallenge.TypeWord => $"Type \"{o.ChallengeWord}\"",
        DismissChallenge.Math => "Solve a small sum",
        _ => "Just press Dismiss",
    };
}
