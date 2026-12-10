using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ledge.Ext.Tasks;

/// <summary>iCalendar (.ics): the file every calendar app can import and export.</summary>
public static class Ics
{
    public static List<ImportRow> Read(string text)
    {
        // unfold: a line starting with a space continues the previous one
        var lines = Regex.Replace(text, @"\r?\n[ \t]", "").Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        if (!lines.Any(l => l.StartsWith("BEGIN:VCALENDAR"))) throw new InvalidDataException("This isn't a calendar (.ics) file.");
        var rows = new List<ImportRow>();
        ImportRow? cur = null; var inAlarm = false;
        foreach (var line in lines)
        {
            if (line == "BEGIN:VEVENT" || line == "BEGIN:VTODO") { cur = new ImportRow(); continue; }
            if (line == "BEGIN:VALARM") { inAlarm = true; continue; }
            if (line == "END:VALARM") { inAlarm = false; continue; }
            if ((line == "END:VEVENT" || line == "END:VTODO") && cur != null) { if (cur.Title.Length > 0 || cur.Start != null) rows.Add(cur); cur = null; continue; }
            if (cur == null || inAlarm) continue;
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var head = line[..colon]; var value = line[(colon + 1)..];
            var name = head.Split(';')[0].ToUpperInvariant();
            var pars = head.Split(';').Skip(1).Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0].ToUpperInvariant(), p => p[1].Trim('"'));
            switch (name)
            {
                case "SUMMARY": cur.Title = Unescape(value); break;
                case "DESCRIPTION": cur.Notes = Unescape(value); break;
                case "UID": cur.Uid = value; break;
                case "DTSTART": cur.Start = ParseDate(value, pars); break;
                case "DTEND": case "DUE": cur.End = ParseDate(value, pars); break;
                case "CATEGORIES": cur.Category = Unescape(value).Split(',')[0]; break;
                case "STATUS": cur.Done = value.Equals("COMPLETED", StringComparison.OrdinalIgnoreCase); break;
                case "URL": cur.Url = value; break;
                case "PRIORITY": cur.Priority = int.TryParse(value, out var p) ? p switch { >= 1 and <= 4 => 3, 5 => 2, >= 6 and <= 9 => 1, _ => 0 } : 0; break;
            }
        }
        // all-day events: the end is the next day at 0:00, which reads better as no end
        foreach (var r in rows)
            if (r.Start is { } s && r.End is { } e && s.TimeOfDay == TimeSpan.Zero && e == s.AddDays(1)) r.End = null;
        return rows;
    }

    static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");
    static string Escape(string s) => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");

    public static DateTime? ParseDate(string v, IDictionary<string, string> pars)
    {
        v = v.Trim();
        if (DateTime.TryParseExact(v, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return day;
        if (v.EndsWith("Z") && DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc))
            return utc.ToLocalTime();
        if (!DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return null;
        if (pars.TryGetValue("TZID", out var tz))
            try { return TimeZoneInfo.ConvertTime(local, TimeZoneInfo.FindSystemTimeZoneById(tz), TimeZoneInfo.Local); } catch { }
        return local;
    }

    static string Utc(DateTime local) => local.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Tasks that have a start or end, as calendar events (with their alarms).</summary>
    public static string Write(Store s, IEnumerable<TaskItem> tasks)
    {
        var sb = new StringBuilder();
        void L(string line)
        {
            // fold long lines at 74 bytes-ish
            while (line.Length > 74) { sb.Append(line[..74]).Append("\r\n "); line = line[74..]; }
            sb.Append(line).Append("\r\n");
        }
        L("BEGIN:VCALENDAR"); L("VERSION:2.0"); L("PRODID:-//Ledge//Tasks 1.0//EN"); L("CALSCALE:GREGORIAN"); L("X-WR-CALNAME:Ledge Tasks");
        foreach (var t in tasks)
        {
            var start = t.Start ?? t.End;
            if (start == null) continue;
            var allDay = start.Value.TimeOfDay == TimeSpan.Zero && (t.End == null || t.End.Value.TimeOfDay == TimeSpan.Zero);
            L("BEGIN:VEVENT");
            L("UID:" + t.Id + "@ledge-tasks");
            L("DTSTAMP:" + Utc(t.Modified.ToLocalTime()));
            if (allDay)
            {
                L("DTSTART;VALUE=DATE:" + start.Value.ToString("yyyyMMdd"));
                L("DTEND;VALUE=DATE:" + ((t.End is { } e && e > start ? e : start.Value).AddDays(1)).ToString("yyyyMMdd"));
            }
            else
            {
                L("DTSTART:" + Utc(start.Value));
                L("DTEND:" + Utc(t.End is { } e && e > start ? e : start.Value.AddMinutes(30)));
            }
            L("SUMMARY:" + Escape($"{t.Title} ({s.Key(t)})"));
            var notes = string.Join("\n", t.Notes.Where(b => b.Type == "text").Select(b => s.PlainText(b.Text)));
            L("DESCRIPTION:" + Escape((notes.Length > 0 ? notes + "\n\n" : "") + s.PathOf(t) + "\n" + s.Link(t)));
            if (s.Category(t.CategoryId) is { } c) L("CATEGORIES:" + Escape(c.Name));
            if (s.IsFinished(t)) L("STATUS:CONFIRMED");
            if (Store.AlarmTime(t) is { } a && t.Start is { } st)
            {
                L("BEGIN:VALARM"); L("ACTION:DISPLAY"); L("DESCRIPTION:" + Escape(t.Title));
                var mins = (int)Math.Round((st - a).TotalMinutes);
                L("TRIGGER:" + (mins >= 0 ? "-" : "") + "PT" + Math.Abs(mins) + "M");
                L("END:VALARM");
            }
            L("END:VEVENT");
        }
        L("END:VCALENDAR");
        return sb.ToString();
    }
}

/// <summary>A calendar event as Tasks sees it.</summary>
public sealed record CalEvent(string Id, string Title, DateTime? Start, DateTime? End, bool AllDay, DateTime Updated, bool Cancelled, string Notes);

/// <summary>Google Calendar or Microsoft (Outlook) calendar through their web APIs, after the person signs in once.</summary>
public abstract class CalendarProvider
{
    protected readonly HttpClient Http;
    public string ClientId = "", ClientSecret = "", RefreshToken = "";
    string _access = ""; DateTime _accessUntil;
    /// <summary>For tests: the sign-in and API addresses can point to a fake server.</summary>
    public string AuthBase, TokenUrl, ApiBase;

    protected CalendarProvider(HttpClient http, string authBase, string tokenUrl, string apiBase) { Http = http; AuthBase = authBase; TokenUrl = tokenUrl; ApiBase = apiBase; }

    public abstract string Name { get; }
    public abstract string Key { get; }
    protected abstract string Scope { get; }
    public bool SignedIn => RefreshToken.Length > 0;

    /// <summary>Opens the sign-in page in the browser and waits for the answer on a local address (PKCE).</summary>
    public async Task<string> SignInAsync(Action<string> openBrowser, CancellationToken ct)
    {
        if (ClientId.Trim().Length == 0) throw new InvalidOperationException("Paste the client id first (the guide shows where to get it).");
        var verifier = B64(RandomNumberGenerator.GetBytes(32));
        var challenge = B64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = B64(RandomNumberGenerator.GetBytes(16));
        var port = FreePort();
        var redirect = RedirectFor(port);
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://{(Key == "microsoft" ? "localhost" : "127.0.0.1")}:{port}/");
        listener.Start();
        var url = AuthBase + "?" + Form(new()
        {
            ["client_id"] = ClientId.Trim(), ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = Scope,
            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256", ["state"] = state, ["access_type"] = "offline", ["prompt"] = "consent",
        });
        openBrowser(url);
        var getCtx = listener.GetContextAsync();
        var done = await Task.WhenAny(getCtx, Task.Delay(TimeSpan.FromMinutes(5), ct));
        if (done != getCtx) throw new TimeoutException("Sign-in wasn't finished in 5 minutes.");
        var ctx = await getCtx;
        var q = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url?.Query ?? "");
        var page = Encoding.UTF8.GetBytes("<html><body style='font-family:Segoe UI,sans-serif;padding:40px'><h2>Ledge Tasks is connected.</h2>You can close this tab.</body></html>");
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.OutputStream.WriteAsync(page, ct);
        ctx.Response.Close();
        if (q["state"] != state) throw new InvalidOperationException("The sign-in answer didn't match. Try again.");
        if (q["error"] is { } err) throw new InvalidOperationException("Sign-in was refused: " + err);
        var tok = await PostTokenAsync(new()
        {
            ["client_id"] = ClientId.Trim(), ["code"] = q["code"] ?? "", ["code_verifier"] = verifier, ["grant_type"] = "authorization_code",
            ["redirect_uri"] = redirect, ["scope"] = Scope,
        }, ct);
        RefreshToken = (string?)tok["refresh_token"] ?? throw new InvalidOperationException("No refresh token came back. Remove Ledge Tasks' access in your account and sign in again.");
        return await AccountNameAsync(ct);
    }

    protected virtual string RedirectFor(int port) => $"http://127.0.0.1:{port}/";

    async Task<JsonObject> PostTokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        if (ClientSecret.Trim().Length > 0) form["client_secret"] = ClientSecret.Trim();
        using var res = await Http.PostAsync(TokenUrl, new FormUrlEncodedContent(form), ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        var json = JsonNode.Parse(body) as JsonObject ?? new JsonObject();
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException("Sign-in failed: " + ((string?)json["error_description"] ?? (string?)json["error"] ?? res.StatusCode.ToString()));
        _access = (string?)json["access_token"] ?? "";
        _accessUntil = DateTime.UtcNow.AddSeconds(((int?)json["expires_in"] ?? 3600) - 60);
        if ((string?)json["refresh_token"] is { Length: > 0 } rt) RefreshToken = rt;
        return json;
    }

    protected async Task<HttpRequestMessage> Req(HttpMethod m, string url, object? body, CancellationToken ct)
    {
        if (_access.Length == 0 || DateTime.UtcNow >= _accessUntil)
        {
            if (!SignedIn) throw new InvalidOperationException("Not signed in.");
            await PostTokenAsync(new() { ["client_id"] = ClientId.Trim(), ["refresh_token"] = RefreshToken, ["grant_type"] = "refresh_token", ["scope"] = Scope }, ct);
        }
        var r = new HttpRequestMessage(m, url.StartsWith("http") ? url : ApiBase + url);
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _access);
        if (body != null) r.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return r;
    }

    protected async Task<JsonObject?> Send(HttpMethod m, string url, object? body, CancellationToken ct, bool notFoundOk = false)
    {
        using var req = await Req(m, url, body, ct);
        using var res = await Http.SendAsync(req, ct);
        if (notFoundOk && (res.StatusCode == HttpStatusCode.NotFound || res.StatusCode == HttpStatusCode.Gone)) return null;
        var text = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            var msg = (JsonNode.Parse(text.Length > 0 ? text : "{}")?["error"] is JsonNode e ? (string?)e["message"] ?? e.ToString() : null) ?? res.StatusCode.ToString();
            throw new HttpRequestException($"{Name}: {msg}");
        }
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text) as JsonObject;
    }

    public abstract Task<string> AccountNameAsync(CancellationToken ct);
    /// <summary>Creates or updates the event for a task. Returns the event id.</summary>
    public abstract Task<string> UpsertAsync(string calendarId, string? eventId, CalEvent ev, int? alarmMinutesBefore, CancellationToken ct);
    public abstract Task DeleteAsync(string calendarId, string eventId, CancellationToken ct);
    /// <summary>Events between two times (for importing events and seeing changes made in the calendar).</summary>
    public abstract Task<List<CalEvent>> ListAsync(string calendarId, DateTime from, DateTime to, CancellationToken ct);
    public abstract Task<CalEvent?> GetAsync(string calendarId, string eventId, CancellationToken ct);

    static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static string Form(Dictionary<string, string> d) => string.Join("&", d.Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value)));
    static int FreePort() { var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
    protected static string Esc(string s) => Uri.EscapeDataString(s);
}

public sealed class GoogleCalendar : CalendarProvider
{
    public GoogleCalendar(HttpClient http) : base(http, "https://accounts.google.com/o/oauth2/v2/auth", "https://oauth2.googleapis.com/token", "https://www.googleapis.com/calendar/v3") { }
    public override string Name => "Google Calendar";
    public override string Key => "google";
    protected override string Scope => "https://www.googleapis.com/auth/calendar.events https://www.googleapis.com/auth/calendar.readonly";

    public override async Task<string> AccountNameAsync(CancellationToken ct)
    {
        var o = await Send(HttpMethod.Get, "/calendars/primary", null, ct);
        return (string?)o?["id"] ?? "Google account";
    }

    static object Time(DateTime? d, bool allDay) => allDay
        ? new Dictionary<string, string> { ["date"] = d!.Value.ToString("yyyy-MM-dd") }
        : new Dictionary<string, string> { ["dateTime"] = new DateTimeOffset(d!.Value).ToString("yyyy-MM-dd'T'HH:mm:sszzz"), ["timeZone"] = "UTC" };

    public override async Task<string> UpsertAsync(string cal, string? id, CalEvent ev, int? alarm, CancellationToken ct)
    {
        var end = ev.End ?? (ev.AllDay ? ev.Start!.Value.AddDays(1) : ev.Start!.Value.AddMinutes(30));
        if (ev.AllDay && end <= ev.Start) end = ev.Start!.Value.AddDays(1);
        var body = new Dictionary<string, object>
        {
            ["summary"] = ev.Title, ["description"] = ev.Notes, ["start"] = Time(ev.Start, ev.AllDay), ["end"] = Time(end, ev.AllDay),
            ["reminders"] = alarm is { } a ? new { useDefault = false, overrides = new[] { new { method = "popup", minutes = Math.Max(0, a) } } } : new { useDefault = false, overrides = Array.Empty<object>() },
            ["extendedProperties"] = new { @private = new Dictionary<string, string> { ["ledgeTask"] = "1" } },
        };
        if (id != null)
        {
            var r = await Send(HttpMethod.Patch, $"/calendars/{Esc(cal)}/events/{Esc(id)}", body, ct, notFoundOk: true);
            if (r != null) return id;
        }
        var created = await Send(HttpMethod.Post, $"/calendars/{Esc(cal)}/events", body, ct);
        return (string?)created?["id"] ?? throw new HttpRequestException("Google didn't return the event id.");
    }

    public override async Task DeleteAsync(string cal, string id, CancellationToken ct) => await Send(HttpMethod.Delete, $"/calendars/{Esc(cal)}/events/{Esc(id)}", null, ct, notFoundOk: true);

    static CalEvent Parse(JsonObject e)
    {
        DateTime? T(JsonNode? n, out bool allDay)
        {
            allDay = false;
            if ((string?)n?["dateTime"] is { } dt) return DateTimeOffset.Parse(dt, CultureInfo.InvariantCulture).LocalDateTime;
            if ((string?)n?["date"] is { } d) { allDay = true; return DateTime.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture); }
            return null;
        }
        var s = T(e["start"], out var ad); var en = T(e["end"], out _);
        if (ad && en == s?.AddDays(1)) en = null;
        return new CalEvent((string?)e["id"] ?? "", (string?)e["summary"] ?? "(no title)", s, en, ad,
            DateTime.TryParse((string?)e["updated"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var u) ? u : DateTime.MinValue,
            (string?)e["status"] == "cancelled", (string?)e["description"] ?? "");
    }

    public override async Task<List<CalEvent>> ListAsync(string cal, DateTime from, DateTime to, CancellationToken ct)
    {
        var list = new List<CalEvent>(); string? page = null;
        do
        {
            var url = $"/calendars/{Esc(cal)}/events?singleEvents=true&maxResults=250&timeMin={Esc(new DateTimeOffset(from).ToString("o"))}&timeMax={Esc(new DateTimeOffset(to).ToString("o"))}" + (page != null ? "&pageToken=" + Esc(page) : "");
            var o = await Send(HttpMethod.Get, url, null, ct);
            foreach (var e in (o?["items"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>()) list.Add(Parse(e));
            page = (string?)o?["nextPageToken"];
        } while (page != null && list.Count < 2000);
        return list;
    }

    public override async Task<CalEvent?> GetAsync(string cal, string id, CancellationToken ct) =>
        await Send(HttpMethod.Get, $"/calendars/{Esc(cal)}/events/{Esc(id)}", null, ct, notFoundOk: true) is { } o ? Parse(o) : null;
}

public sealed class MicrosoftCalendar : CalendarProvider
{
    public MicrosoftCalendar(HttpClient http) : base(http, "https://login.microsoftonline.com/common/oauth2/v2.0/authorize", "https://login.microsoftonline.com/common/oauth2/v2.0/token", "https://graph.microsoft.com/v1.0") { }
    public override string Name => "Microsoft calendar";
    public override string Key => "microsoft";
    protected override string Scope => "offline_access User.Read Calendars.ReadWrite";
    protected override string RedirectFor(int port) => $"http://localhost:{port}/";

    public override async Task<string> AccountNameAsync(CancellationToken ct)
    {
        var o = await Send(HttpMethod.Get, "/me", null, ct);
        return (string?)o?["userPrincipalName"] ?? (string?)o?["mail"] ?? "Microsoft account";
    }

    string Events(string cal) => cal is "" or "primary" ? "/me/events" : $"/me/calendars/{Esc(cal)}/events";

    static object Time(DateTime d) => new { dateTime = d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss"), timeZone = "UTC" };

    public override async Task<string> UpsertAsync(string cal, string? id, CalEvent ev, int? alarm, CancellationToken ct)
    {
        var start = ev.AllDay ? DateTime.SpecifyKind(ev.Start!.Value.Date, DateTimeKind.Utc) : ev.Start!.Value;
        var end = ev.End ?? (ev.AllDay ? ev.Start!.Value.AddDays(1) : ev.Start!.Value.AddMinutes(30));
        if (ev.AllDay) end = DateTime.SpecifyKind((end <= ev.Start ? ev.Start.Value.AddDays(1) : end).Date, DateTimeKind.Utc);
        var body = new Dictionary<string, object>
        {
            ["subject"] = ev.Title, ["body"] = new { contentType = "text", content = ev.Notes },
            ["start"] = Time(start), ["end"] = Time(end), ["isAllDay"] = ev.AllDay,
            ["isReminderOn"] = alarm != null, ["reminderMinutesBeforeStart"] = Math.Max(0, alarm ?? 0),
            ["categories"] = new[] { "Ledge Tasks" },
        };
        if (id != null)
        {
            var r = await Send(HttpMethod.Patch, $"/me/events/{Esc(id)}", body, ct, notFoundOk: true);
            if (r != null) return id;
        }
        var created = await Send(HttpMethod.Post, Events(cal), body, ct);
        return (string?)created?["id"] ?? throw new HttpRequestException("Microsoft didn't return the event id.");
    }

    public override async Task DeleteAsync(string cal, string id, CancellationToken ct) => await Send(HttpMethod.Delete, $"/me/events/{Esc(id)}", null, ct, notFoundOk: true);

    static CalEvent Parse(JsonObject e)
    {
        DateTime? T(JsonNode? n)
        {
            if ((string?)n?["dateTime"] is not { } dt) return null;
            var tz = (string?)n?["timeZone"] ?? "UTC";
            var d = DateTime.Parse(dt, CultureInfo.InvariantCulture, DateTimeStyles.None);
            try { return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(d, DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById(tz), TimeZoneInfo.Local); }
            catch { return DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime(); }
        }
        var allDay = (bool?)e["isAllDay"] == true;
        var s = T(e["start"]); var en = T(e["end"]);
        if (allDay) { s = s?.Date; en = en?.Date; if (en == s?.AddDays(1)) en = null; }
        return new CalEvent((string?)e["id"] ?? "", (string?)e["subject"] ?? "(no title)", s, en, allDay,
            DateTime.TryParse((string?)e["lastModifiedDateTime"], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var u) ? u : DateTime.MinValue,
            (bool?)e["isCancelled"] == true, (string?)e["bodyPreview"] ?? "");
    }

    public override async Task<List<CalEvent>> ListAsync(string cal, DateTime from, DateTime to, CancellationToken ct)
    {
        var list = new List<CalEvent>();
        var path = cal is "" or "primary" ? "/me/calendarView" : $"/me/calendars/{Esc(cal)}/calendarView";
        string? url = $"{path}?startDateTime={Esc(from.ToUniversalTime().ToString("o"))}&endDateTime={Esc(to.ToUniversalTime().ToString("o"))}&$top=200";
        while (url != null && list.Count < 2000)
        {
            var o = await Send(HttpMethod.Get, url, null, ct);
            foreach (var e in (o?["value"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>()) list.Add(Parse(e));
            url = (string?)o?["@odata.nextLink"];
        }
        return list;
    }

    public override async Task<CalEvent?> GetAsync(string cal, string id, CancellationToken ct) =>
        await Send(HttpMethod.Get, $"/me/events/{Esc(id)}", null, ct, notFoundOk: true) is { } o ? Parse(o) : null;
}

/// <summary>Two-way sync of timed tasks with one calendar account.</summary>
public static class CalendarSync
{
    public static bool Wanted(Store s, CalendarAccount acc, TaskItem t) =>
        (t.Start ?? t.End) != null && (acc.Projects.Count == 0 || acc.Projects.Contains(t.ProjectId)) &&
        !(acc.ImportEvents && t.ProjectId == acc.ImportProjectId && t.External.ContainsKey(acc == s.Db.Settings.Google ? "google-in" : "microsoft-in"));

    public static CalEvent EventFor(Store s, TaskItem t)
    {
        var start = t.Start ?? t.End!.Value;
        var allDay = start.TimeOfDay == TimeSpan.Zero && (t.End == null || t.End.Value.TimeOfDay == TimeSpan.Zero);
        var notes = string.Join("\n", t.Notes.Where(b => b.Type == "text").Select(b => s.PlainText(b.Text)));
        var title = (s.IsFinished(t) ? "✓ " : "") + t.Title;
        return new CalEvent("", title, start, t.Start != null ? t.End : null, allDay, t.Modified, false,
            (notes.Length > 0 ? notes + "\n\n" : "") + $"{s.PathOf(t)}\n{s.Key(t)} · {s.Link(t)}");
    }

    /// <summary>
    /// Pushes changed tasks, takes time changes made in the calendar, removes events of deleted or untimed tasks, and
    /// (when asked) brings calendar events in as tasks. Returns a short report.
    /// </summary>
    public static async Task<string> RunAsync(Store s, CalendarProvider cal, CalendarAccount acc, CancellationToken ct)
    {
        var key = cal.Key; var inKey = key + "-in"; var stampKey = key + "-at";
        int pushed = 0, pulled = 0, removed = 0, imported = 0;

        foreach (var t in s.Db.Tasks.ToList())
        {
            if (t.External.ContainsKey(inKey)) continue; // came from the calendar: handled below
            var has = t.External.TryGetValue(key, out var evId);
            if (!Wanted(s, acc, t))
            {
                if (has) { await cal.DeleteAsync(acc.CalendarId, evId!, ct); t.External.Remove(key); t.External.Remove(stampKey); removed++; }
                continue;
            }
            // a change made in the calendar since we last wrote it wins over an older task
            if (has && t.External.TryGetValue(stampKey, out var stamp) && DateTime.TryParse(stamp, null, DateTimeStyles.RoundtripKind, out var wrote))
            {
                var ev = await cal.GetAsync(acc.CalendarId, evId!, ct);
                if (ev == null || ev.Cancelled) { t.External.Remove(key); t.External.Remove(stampKey); has = false; }
                else if (ev.Updated > wrote.AddSeconds(5) && t.Modified <= wrote)
                {
                    if (ev.Start != t.Start || (ev.End != t.End && ev.End != null)) { t.Start = ev.Start; t.End = ev.End; t.Modified = DateTime.UtcNow; pulled++; }
                    t.External[stampKey] = DateTime.UtcNow.ToString("o");
                    continue;
                }
                else if (t.Modified <= wrote) continue;
            }
            var minutes = Store.AlarmTime(t) is { } a && t.Start is { } st ? (int?)(st - a).TotalMinutes : null;
            var id = await cal.UpsertAsync(acc.CalendarId, has ? evId : null, EventFor(s, t), minutes, ct);
            t.External[key] = id; t.External[stampKey] = DateTime.UtcNow.ToString("o");
            pushed++;
        }
        // tasks deleted in Ledge: their events go too
        foreach (var pending in s.Db.Settings.PendingEventDeletes.Where(x => x.StartsWith(key + ":")).ToList())
        {
            await cal.DeleteAsync(acc.CalendarId, pending[(key.Length + 1)..], ct);
            s.Db.Settings.PendingEventDeletes.Remove(pending); removed++;
        }

        if (acc.ImportEvents && s.Project(acc.ImportProjectId) is { } into)
        {
            var events = await cal.ListAsync(acc.CalendarId, DateTime.Now.Date.AddDays(-1), DateTime.Now.Date.AddDays(60), ct);
            var mine = s.Db.Tasks.Where(t => t.External.ContainsKey(key)).Select(t => t.External[key]).ToHashSet();
            foreach (var ev in events.Where(e => !e.Cancelled && !mine.Contains(e.Id)))
            {
                var t = s.Db.Tasks.FirstOrDefault(x => x.External.TryGetValue(inKey, out var v) && v == ev.Id);
                if (t == null) { t = s.AddTask(into, ev.Title); t.External[inKey] = ev.Id; imported++; }
                else if (t.Title == ev.Title && t.Start == ev.Start && t.End == ev.End) continue;
                t.Title = ev.Title; t.Start = ev.Start; t.End = ev.End;
                if (ev.Notes.Length > 0 && !t.Notes.Any(b => b.Type == "text")) t.Notes.Add(new Block { Type = "text", Text = ev.Notes });
                s.Edited(t);
            }
        }
        acc.LastSync = DateTime.UtcNow; acc.LastError = "";
        s.Touch();
        return $"{cal.Name}: {pushed} sent, {pulled} updated from the calendar, {removed} removed" + (acc.ImportEvents ? $", {imported} events added as tasks." : ".");
    }

    /// <summary>Removes the calendar event of a task being deleted (called before the task goes).</summary>
    public static async Task RemoveEventAsync(CalendarProvider cal, CalendarAccount acc, TaskItem t, CancellationToken ct)
    {
        if (t.External.TryGetValue(cal.Key, out var id)) await cal.DeleteAsync(acc.CalendarId, id, ct);
    }
}
