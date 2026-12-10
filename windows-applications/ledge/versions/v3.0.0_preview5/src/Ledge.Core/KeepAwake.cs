namespace Ledge.Core;

// =====================================================================================================
//  Keep Awake (behaves like PowerToys Awake): Off, Indefinite, Timed, Until a time. The platform layer
//  turns the state into a Windows power request (SetThreadExecutionState); this class holds the rules.
// =====================================================================================================

public enum AwakeMode { Off, Indefinite, Timed, Until }
public enum AwakeStartup { Off, ResumeLast, DefaultMode }

/// <summary>Battery state as Windows reports it. Percent is null when unknown (no battery, desktop PC).</summary>
public sealed record PowerState(bool OnBattery, int? Percent);

public sealed class AwakeOptions
{
    public AwakeMode DefaultMode { get; set; } = AwakeMode.Timed;
    public int DefaultMinutes { get; set; } = 60;
    public bool KeepDisplayOn { get; set; }
    /// <summary>Your own durations, in minutes (the 7 standard ones are always there).</summary>
    public List<int> CustomPresets { get; set; } = new();
    public AwakeStartup OnLedgeStart { get; set; } = AwakeStartup.ResumeLast;
    /// <summary>Turn on (default mode) when the PC is plugged in, and off again when it's unplugged.</summary>
    public bool WhilePluggedIn { get; set; }
    public bool StopOnBattery { get; set; }
    /// <summary>Stop when the battery falls to this level (0 = never).</summary>
    public int StopBelowPercent { get; set; } = 15;
    /// <summary>Warn this many minutes before a timed session ends (0 = no warning).</summary>
    public int WarnMinutes { get; set; } = 5;
    public bool NotifyStartStop { get; set; } = true;
    public bool KeepHistory { get; set; } = true;
    public int HistoryDays { get; set; } = 30;
    public bool ShowOnBar { get; set; } = true;

    // the running session, so it survives a restart
    public AwakeMode LastMode { get; set; }
    public DateTime? LastUntil { get; set; }
    public bool LastDisplay { get; set; }
    public DateTime? LastStarted { get; set; }
    public int LastMinutes { get; set; }

    public void Normalize()
    {
        DefaultMinutes = Math.Clamp(DefaultMinutes, 1, KeepAwake.MaxMinutes);
        CustomPresets = (CustomPresets ?? new()).Where(m => m is >= 1 and <= KeepAwake.MaxMinutes && !KeepAwake.StandardPresets.Contains(m)).Distinct().OrderBy(m => m).Take(20).ToList();
        StopBelowPercent = Math.Clamp(StopBelowPercent, 0, 95);
        WarnMinutes = Math.Clamp(WarnMinutes, 0, 120);
        HistoryDays = Math.Clamp(HistoryDays, 1, 365);
        LastMinutes = Math.Clamp(LastMinutes, 0, KeepAwake.MaxMinutes);
    }
}

public sealed class AwakeSession
{
    public DateTime Started { get; set; }
    public DateTime? Ended { get; set; }
    public AwakeMode Mode { get; set; }
    public DateTime? PlannedEnd { get; set; }
    public bool Display { get; set; }
    /// <summary>Why it ended: "Stopped", "Time's up", "On battery", "Battery 14%", "Unplugged", "Ledge closed".</summary>
    public string EndReason { get; set; } = "";
    public TimeSpan Length => (Ended ?? DateTime.Now) - Started;
}

public sealed class KeepAwake
{
    public static readonly int[] StandardPresets = { 5, 15, 30, 60, 120, 240, 480 };
    public const int MaxMinutes = 7 * 24 * 60;

    readonly IClock _clock;
    readonly Action<bool, bool> _apply;
    readonly string? _historyPath;
    AwakeOptions _o;

    public AwakeMode Mode { get; private set; } = AwakeMode.Off;
    public DateTime? Until { get; private set; }
    public DateTime? Started { get; private set; }
    public bool Display { get; private set; }
    /// <summary>The duration a Timed session was started with (for Reset).</summary>
    public TimeSpan Duration { get; private set; }
    public bool Active => Mode != AwakeMode.Off;
    /// <summary>Was turned on by "while plugged in" (and so goes off when unplugged).</summary>
    public bool ByPower { get; private set; }
    bool _warned;
    bool? _lastPlugged;
    public List<AwakeSession> History { get; private set; }

    public event Action? Changed;
    /// <summary>Raised once, the given time before a session ends.</summary>
    public event Action<TimeSpan>? Warning;
    /// <summary>Raised when a session ends by itself (reason).</summary>
    public event Action<string>? Ended;

    public KeepAwake(AwakeOptions options, Action<bool, bool> apply, IClock? clock = null, string? historyPath = null)
    {
        _o = options; _apply = apply; _clock = clock ?? SystemClock.Instance;
        _historyPath = historyPath;
        History = historyPath != null ? JsonStore.Load<List<AwakeSession>>(historyPath) : new();
    }

    public AwakeOptions Options { get => _o; set { _o = value; Changed?.Invoke(); } }

    public TimeSpan? Remaining => Until is { } u ? (u - _clock.Now is var r && r > TimeSpan.Zero ? r : TimeSpan.Zero) : null;

    /// <summary>0…1 of a timed session done (0 when not timed).</summary>
    public double Progress => Until is { } u && Started is { } s && u > s ? Math.Clamp((_clock.Now - s).TotalSeconds / (u - s).TotalSeconds, 0, 1) : 0;

    public static string Label(int minutes) => minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";

    public static string Format(TimeSpan t) => t.TotalHours >= 24 ? $"{(int)t.TotalDays}d {t.Hours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}";

    public IReadOnlyList<int> Presets => StandardPresets.Concat(_o.CustomPresets).Distinct().OrderBy(m => m).ToList();

    public void Start(AwakeMode mode, TimeSpan? duration = null, DateTime? until = null, bool? display = null, bool byPower = false)
    {
        if (mode == AwakeMode.Off) { Stop("Stopped"); return; }
        var now = _clock.Now;
        DateTime? end = mode switch
        {
            AwakeMode.Timed => now + Clamp(duration ?? TimeSpan.FromMinutes(_o.DefaultMinutes)),
            AwakeMode.Until => until ?? throw new ArgumentException("Choose the date and time to stay awake until."),
            _ => null,
        };
        if (mode == AwakeMode.Until && end <= now) throw new ArgumentException("That time has already passed. Choose a time in the future.");
        if (mode == AwakeMode.Until && end > now + TimeSpan.FromMinutes(MaxMinutes)) throw new ArgumentException("Choose a time within the next 7 days.");
        if (Active) CloseSession("Changed");
        Mode = mode; Until = end; Started = now; Display = display ?? _o.KeepDisplayOn; ByPower = byPower;
        Duration = end is { } e ? e - now : TimeSpan.Zero;
        _warned = false;
        _apply(true, Display);
        OpenSession();
        Remember();
        Changed?.Invoke();
    }

    static TimeSpan Clamp(TimeSpan t) => t < TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : t > TimeSpan.FromMinutes(MaxMinutes) ? TimeSpan.FromMinutes(MaxMinutes) : t;

    public void Stop(string reason = "Stopped")
    {
        if (!Active) { _apply(false, false); return; }
        CloseSession(reason);
        Mode = AwakeMode.Off; Until = null; Started = null; ByPower = false; Duration = TimeSpan.Zero;
        _apply(false, false);
        Remember();
        Changed?.Invoke();
    }

    /// <summary>Ledge is closing: the session is logged as ended and the power request dropped, but it's still
    /// remembered so it can resume on the next start.</summary>
    public void Shutdown()
    {
        CloseSession("Ledge closed");
        _apply(false, false);
    }

    /// <summary>Adds time to a Timed or Until session (an Indefinite one has no end to move).</summary>
    public void Extend(TimeSpan by)
    {
        if (Until is not { } u) return;
        var now = _clock.Now;
        var nu = (u < now ? now : u) + by;
        if (nu > now + TimeSpan.FromMinutes(MaxMinutes)) nu = now + TimeSpan.FromMinutes(MaxMinutes);
        Until = nu; Duration += by; _warned = false;
        if (History.LastOrDefault() is { Ended: null } s) s.PlannedEnd = nu;
        Remember(); SaveHistory();
        Changed?.Invoke();
    }

    /// <summary>Starts the current timed session again from its full length.</summary>
    public void Reset()
    {
        if (Mode == AwakeMode.Timed) Start(AwakeMode.Timed, Duration, display: Display);
    }

    public void SetDisplay(bool on)
    {
        Display = on;
        if (Active) { _apply(true, on); if (History.LastOrDefault() is { Ended: null } s) s.Display = on; Remember(); }
        Changed?.Invoke();
    }

    /// <summary>Call every second: ends finished sessions, warns before the end, applies battery and power rules.</summary>
    public void Tick(PowerState? power)
    {
        var now = _clock.Now;
        if (power != null)
        {
            var plugged = !power.OnBattery;
            if (_o.WhilePluggedIn && _lastPlugged != null && plugged != _lastPlugged)
            {
                if (plugged && !Active) StartDefault(byPower: true);
                else if (!plugged && Active && ByPower) { Stop("Unplugged"); Ended?.Invoke("Unplugged"); }
            }
            if (_o.WhilePluggedIn && _lastPlugged == null && plugged && !Active) StartDefault(byPower: true);
            _lastPlugged = plugged;
            if (Active && power.OnBattery)
            {
                if (_o.StopOnBattery) { Stop("On battery"); Ended?.Invoke("On battery"); return; }
                if (_o.StopBelowPercent > 0 && power.Percent is { } p && p <= _o.StopBelowPercent) { var r = $"Battery {p}%"; Stop(r); Ended?.Invoke(r); return; }
            }
        }
        if (Until is { } u)
        {
            if (now >= u) { Stop("Time's up"); Ended?.Invoke("Time's up"); return; }
            if (!_warned && _o.WarnMinutes > 0 && u - now <= TimeSpan.FromMinutes(_o.WarnMinutes) && Duration > TimeSpan.FromMinutes(_o.WarnMinutes))
            {
                _warned = true;
                Warning?.Invoke(u - now);
            }
        }
    }

    void StartDefault(bool byPower)
    {
        var m = _o.DefaultMode == AwakeMode.Off ? AwakeMode.Indefinite : _o.DefaultMode;
        if (m == AwakeMode.Until) m = AwakeMode.Timed;   // no remembered clock time to aim for
        Start(m, TimeSpan.FromMinutes(_o.DefaultMinutes), byPower: byPower);
    }

    /// <summary>On Ledge's start: resume the last session if it hasn't ended, or start the default mode, as chosen.</summary>
    public void Restore()
    {
        var now = _clock.Now;
        // a session left open by a crash or shutdown is closed at the time Ledge last ran it
        if (History.LastOrDefault() is { Ended: null } open) { open.Ended = open.PlannedEnd is { } pe && pe < now ? pe : now; open.EndReason = "Ledge closed"; SaveHistory(); }
        switch (_o.OnLedgeStart)
        {
            case AwakeStartup.ResumeLast when _o.LastMode == AwakeMode.Indefinite:
                Start(AwakeMode.Indefinite, display: _o.LastDisplay); break;
            case AwakeStartup.ResumeLast when _o.LastMode is AwakeMode.Timed or AwakeMode.Until && _o.LastUntil > now:
            {
                // Start() overwrites the remembered values, so read them first
                var (mode, until, minutes) = (_o.LastMode, _o.LastUntil!.Value, _o.LastMinutes);
                Start(AwakeMode.Until, until: until, display: _o.LastDisplay);
                Mode = mode; Duration = TimeSpan.FromMinutes(minutes > 0 ? minutes : (int)Math.Ceiling((until - now).TotalMinutes));
                if (History.LastOrDefault() is { Ended: null } s) { s.Mode = mode; SaveHistory(); }
                Remember();
                Changed?.Invoke(); break;
            }
            case AwakeStartup.DefaultMode when _o.DefaultMode != AwakeMode.Off:
                StartDefault(false); break;
            default:
                _apply(false, false); break;
        }
    }

    void Remember()
    {
        _o.LastMode = Mode; _o.LastUntil = Until; _o.LastDisplay = Display; _o.LastStarted = Started;
        _o.LastMinutes = (int)Math.Round(Duration.TotalMinutes);
    }

    void OpenSession()
    {
        if (!_o.KeepHistory) return;
        History.Add(new AwakeSession { Started = Started!.Value, Mode = Mode, PlannedEnd = Until, Display = Display });
        SaveHistory();
    }

    void CloseSession(string reason)
    {
        if (History.LastOrDefault() is { Ended: null } s) { s.Ended = _clock.Now; s.EndReason = reason; SaveHistory(); }
    }

    void SaveHistory()
    {
        var cutoff = _clock.Now - TimeSpan.FromDays(_o.HistoryDays);
        History = History.Where(s => (s.Ended ?? s.Started) >= cutoff).TakeLast(200).ToList();
        if (_historyPath != null) JsonStore.Save(_historyPath, History);
    }

    public void ClearHistory()
    {
        var open = History.LastOrDefault() is { Ended: null } s ? s : null;
        History = open != null ? new() { open } : new();
        SaveHistory();
        Changed?.Invoke();
    }

    public bool AddPreset(int minutes, out string error)
    {
        error = "";
        if (minutes < 1 || minutes > MaxMinutes) { error = "Choose between 1 minute and 7 days."; return false; }
        if (Presets.Contains(minutes)) { error = $"{Label(minutes)} is already a preset."; return false; }
        _o.CustomPresets.Add(minutes); _o.Normalize();
        Changed?.Invoke();
        return true;
    }

    public bool EditPreset(int oldMinutes, int newMinutes, out string error)
    {
        error = "";
        if (!_o.CustomPresets.Contains(oldMinutes)) { error = "Only your own presets can be changed."; return false; }
        if (oldMinutes == newMinutes) return true;
        if (newMinutes < 1 || newMinutes > MaxMinutes) { error = "Choose between 1 minute and 7 days."; return false; }
        if (Presets.Contains(newMinutes)) { error = $"{Label(newMinutes)} is already a preset."; return false; }
        _o.CustomPresets.Remove(oldMinutes); _o.CustomPresets.Add(newMinutes); _o.Normalize();
        Changed?.Invoke();
        return true;
    }

    public bool RemovePreset(int minutes)
    {
        var ok = _o.CustomPresets.Remove(minutes);
        if (ok) Changed?.Invoke();
        return ok;
    }
}
