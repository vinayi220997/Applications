using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Ledge.Core;

// =========================================================================== Text finder

public enum SearchMode { Literal, Regex, Similar }

public sealed record SearchHit(int Index, int Length, int Line, string Match, string Context, double Score = 1);

public static class TextSearch
{
    /// <summary>Finds matches; Similar mode compares words by edit distance (threshold 0..1, default 0.75).</summary>
    public static IReadOnlyList<SearchHit> Find(string text, string query, SearchMode mode, bool matchCase = false, bool wholeWord = false, double threshold = 0.75, int max = 1000)
    {
        var hits = new List<SearchHit>();
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return hits;
        if (mode == SearchMode.Similar) return Similar(text, query, matchCase, threshold, max);

        var pattern = mode == SearchMode.Regex ? query : Regex.Escape(query);
        if (wholeWord) pattern = $@"\b(?:{pattern})\b";
        Regex rx;
        try { rx = new Regex(pattern, (matchCase ? RegexOptions.None : RegexOptions.IgnoreCase) | RegexOptions.Multiline, TimeSpan.FromSeconds(2)); }
        catch (ArgumentException ex) { throw new FormatException("Invalid regular expression: " + ex.Message, ex); }
        var lineStarts = LineStarts(text);
        foreach (Match m in rx.Matches(text))
        {
            if (m.Length == 0) continue;
            hits.Add(new SearchHit(m.Index, m.Length, LineOf(lineStarts, m.Index), m.Value, Context(text, m.Index, m.Length)));
            if (hits.Count >= max) break;
        }
        return hits;
    }

    static IReadOnlyList<SearchHit> Similar(string text, string query, bool matchCase, double threshold, int max)
    {
        var hits = new List<SearchHit>();
        var lineStarts = LineStarts(text);
        var q = matchCase ? query : query.ToLowerInvariant();
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        // slide a window of the same number of words over the text
        var tokens = Regex.Matches(text, @"[\p{L}\p{N}'’_-]+").Cast<Match>().ToList();
        for (var i = 0; i + words <= tokens.Count; i++)
        {
            var start = tokens[i].Index;
            var end = tokens[i + words - 1].Index + tokens[i + words - 1].Length;
            var candidate = text[start..end];
            var c = matchCase ? candidate : candidate.ToLowerInvariant();
            var score = Similarity(q, c);
            if (score >= threshold) hits.Add(new SearchHit(start, end - start, LineOf(lineStarts, start), candidate, Context(text, start, end - start), score));
        }
        return hits.OrderByDescending(h => h.Score).ThenBy(h => h.Index).Take(max).ToList();
    }

    public static double Similarity(string a, string b)
    {
        if (a.Length == 0 && b.Length == 0) return 1;
        return 1 - (double)Levenshtein(a, b) / Math.Max(a.Length, b.Length);
    }

    public static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    static List<int> LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++) if (text[i] == '\n') starts.Add(i + 1);
        return starts;
    }

    static int LineOf(List<int> starts, int index)
    {
        var i = starts.BinarySearch(index);
        return (i >= 0 ? i : ~i - 1) + 1;
    }

    static string Context(string text, int index, int length, int radius = 40)
    {
        var s = Math.Max(0, index - radius);
        var e = Math.Min(text.Length, index + length + radius);
        return (s > 0 ? "…" : "") + text[s..e].Replace('\n', ' ').Replace('\r', ' ') + (e < text.Length ? "…" : "");
    }

    /// <summary>Reads .txt/.md/.csv/.json/.log etc. as text; .docx via its XML; .pdf via PDFsharp's content (best effort).</summary>
    public static string ReadDocument(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".docx")
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("Not a Word document");
            using var r = new StreamReader(entry.Open());
            var xml = r.ReadToEnd();
            xml = Regex.Replace(xml, @"</w:p>", "\n");
            xml = Regex.Replace(xml, @"<w:tab/>", "\t");
            return System.Net.WebUtility.HtmlDecode(Regex.Replace(xml, "<[^>]+>", ""));
        }
        if (ext == ".pdf") return PdfTools.ExtractText(path);
        return File.ReadAllText(path);
    }
}

// =========================================================================== Files: zip, text encodings, PDF

public enum LineEnding { CRLF, LF }

public static class FileTools
{
    public static readonly string[] TextExtensions = { ".txt", ".md", ".csv", ".tsv", ".log", ".json", ".xml", ".yaml", ".yml", ".ini", ".cfg", ".conf", ".cs", ".js", ".ts", ".py", ".java", ".c", ".cpp", ".h", ".html", ".css", ".sql", ".ps1", ".bat", ".sh" };

    public static bool IsText(string path) => TextExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());
    public static bool IsZip(string path) => Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase);
    public static bool IsPdf(string path) => Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    public sealed record ZipEntryInfo(string Name, long Size, long Compressed, DateTimeOffset Modified);

    public static IReadOnlyList<ZipEntryInfo> ListZip(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.Where(e => !e.FullName.EndsWith('/')).Select(e => new ZipEntryInfo(e.FullName, e.Length, e.CompressedLength, e.LastWriteTime)).ToList();
    }

    static string UniqueDir(string path)
    {
        var candidate = path;
        for (var n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++) candidate = $"{path} ({n})";
        return candidate;
    }

    /// <summary>Extracts into a new folder next to the zip; refuses entries that would escape it.</summary>
    public static string ExtractZip(string path)
    {
        var dest = UniqueDir(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetFileNameWithoutExtension(path)));
        Directory.CreateDirectory(dest);
        var root = Path.GetFullPath(dest) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(path);
        foreach (var e in zip.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(dest, e.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe path in zip: " + e.FullName);
            if (e.FullName.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            e.ExtractToFile(target, overwrite: false);
        }
        return dest;
    }

    public static string CreateZip(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) throw new ArgumentException("Nothing to zip");
        var first = Path.GetFullPath(paths[0]);
        var name = paths.Count == 1 ? Path.GetFileNameWithoutExtension(first.TrimEnd('\\', '/')) : "Archive";
        var outPath = ImageTools.UniqueOutput(Path.Combine(Path.GetDirectoryName(first.TrimEnd('\\', '/'))!, name), "", ".zip");
        using var zip = ZipFile.Open(outPath, ZipArchiveMode.Create);
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                var baseDir = Path.GetDirectoryName(Path.GetFullPath(p).TrimEnd('\\', '/'))!;
                foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                    zip.CreateEntryFromFile(f, Path.GetRelativePath(baseDir, f).Replace('\\', '/'), CompressionLevel.Optimal);
            }
            else zip.CreateEntryFromFile(p, Path.GetFileName(p), CompressionLevel.Optimal);
        }
        return outPath;
    }

    public static Encoding DetectEncoding(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return new UTF8Encoding(true);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode;
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode;
        try { new UTF8Encoding(false, true).GetString(bytes); return new UTF8Encoding(false); }
        catch (DecoderFallbackException) { return Encoding.Latin1; }
    }

    public static string DescribeText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var enc = DetectEncoding(bytes);
        var text = enc.GetString(bytes);
        var crlf = Regex.Matches(text, "\r\n").Count;
        var lf = Regex.Matches(text, "(?<!\r)\n").Count;
        var name = enc is UTF8Encoding u ? (u.GetPreamble().Length > 0 ? "UTF-8 with BOM" : "UTF-8") : enc == Encoding.Unicode ? "UTF-16 LE" : enc == Encoding.BigEndianUnicode ? "UTF-16 BE" : "ANSI/Latin-1";
        var endings = crlf > 0 && lf > 0 ? "mixed line endings" : crlf > 0 ? "CRLF (Windows)" : lf > 0 ? "LF (Unix)" : "single line";
        return $"{name}, {endings}";
    }

    /// <summary>Writes "name_utf8.txt" etc. next to the source; never overwrites.</summary>
    public static string ConvertText(string path, Encoding? encoding, LineEnding? ending)
    {
        var bytes = File.ReadAllBytes(path);
        var text = DetectEncoding(bytes).GetString(bytes).TrimStart('﻿');
        if (ending is { } le)
        {
            text = text.Replace("\r\n", "\n");
            if (le == LineEnding.CRLF) text = text.Replace("\n", "\r\n");
        }
        var enc = encoding ?? new UTF8Encoding(false);
        var suffix = encoding == null ? "" : enc == Encoding.Unicode ? "_utf16" : "_utf8";
        if (ending != null) suffix += ending == LineEnding.CRLF ? "_crlf" : "_lf";
        var outPath = ImageTools.UniqueOutput(path, suffix.Length == 0 ? "_converted" : suffix, Path.GetExtension(path));
        using var fs = File.Create(outPath);
        var pre = enc.GetPreamble();
        fs.Write(pre);
        fs.Write(enc.GetBytes(text));
        return outPath;
    }
}

public static class PdfTools
{
    public static int PageCount(string path)
    {
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        return doc.PageCount;
    }

    public static string Merge(IReadOnlyList<string> paths)
    {
        if (paths.Count < 2) throw new ArgumentException("Choose at least two PDFs to merge.");
        using var output = new PdfDocument();
        foreach (var p in paths)
        {
            using var input = PdfReader.Open(p, PdfDocumentOpenMode.Import);
            foreach (var page in input.Pages) output.AddPage(page);
        }
        var outPath = ImageTools.UniqueOutput(paths[0], "_merged", ".pdf");
        output.Save(outPath);
        return outPath;
    }

    /// <summary>One file per page: name_page1.pdf, name_page2.pdf…</summary>
    public static IReadOnlyList<string> Split(string path)
    {
        using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        var outputs = new List<string>();
        for (var i = 0; i < input.PageCount; i++)
        {
            using var doc = new PdfDocument();
            doc.AddPage(input.Pages[i]);
            var outPath = ImageTools.UniqueOutput(path, $"_page{i + 1}", ".pdf");
            doc.Save(outPath);
            outputs.Add(outPath);
        }
        return outputs;
    }

    /// <summary>Parses "1-3, 5, 8-" into zero-based page indexes for a document of <paramref name="count"/> pages.</summary>
    public static IReadOnlyList<int> ParseRanges(string ranges, int count)
    {
        var result = new List<int>();
        foreach (var part in ranges.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = Regex.Match(part, @"^(\d*)\s*-\s*(\d*)$");
            int a, b;
            if (m.Success)
            {
                a = m.Groups[1].Length > 0 ? int.Parse(m.Groups[1].Value) : 1;
                b = m.Groups[2].Length > 0 ? int.Parse(m.Groups[2].Value) : count;
            }
            else if (int.TryParse(part, out var single)) a = b = single;
            else throw new FormatException($"\"{part}\" isn't a page or range");
            if (a < 1 || b > count || a > b) throw new FormatException($"Pages {part} are outside 1–{count}");
            for (var i = a; i <= b; i++) if (!result.Contains(i - 1)) result.Add(i - 1);
        }
        if (result.Count == 0) throw new FormatException("No pages chosen");
        return result;
    }

    public static string ExtractPages(string path, string ranges)
    {
        using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        var pages = ParseRanges(ranges, input.PageCount);
        using var doc = new PdfDocument();
        foreach (var i in pages) doc.AddPage(input.Pages[i]);
        var outPath = ImageTools.UniqueOutput(path, "_pages", ".pdf");
        doc.Save(outPath);
        return outPath;
    }

    public static string Protect(string path, string password)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("Enter a password");
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
        doc.SecuritySettings.UserPassword = password;
        doc.SecuritySettings.OwnerPassword = password;
        var outPath = ImageTools.UniqueOutput(path, "_protected", ".pdf");
        doc.Save(outPath);
        return outPath;
    }

    public static string Unlock(string path, string password)
    {
        using var doc = PdfReader.Open(path, password, PdfDocumentOpenMode.Modify);
        doc.SecurityHandler.SetEncryptionToNoneAndResetPasswords();
        var outPath = ImageTools.UniqueOutput(path, "_unlocked", ".pdf");
        doc.Save(outPath);
        return outPath;
    }

    /// <summary>Best-effort text from page content streams (works for simple, unencrypted PDFs).</summary>
    public static string ExtractText(string path)
    {
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        var sb = new StringBuilder();
        foreach (var page in doc.Pages)
        {
            var content = PdfSharp.Pdf.Content.ContentReader.ReadContent(page);
            Collect(content, sb);
            sb.Append('\n');
        }
        return sb.ToString();
    }

    static void Collect(PdfSharp.Pdf.Content.Objects.CObject obj, StringBuilder sb)
    {
        switch (obj)
        {
            case PdfSharp.Pdf.Content.Objects.COperator op when op.OpCode.Name is "Tj" or "'" or "\"" or "TJ":
                foreach (var o in op.Operands) Collect(o, sb);
                sb.Append(' ');
                break;
            case PdfSharp.Pdf.Content.Objects.COperator op:
                if (op.OpCode.Name is "T*" or "Td" or "TD") sb.Append('\n');
                break;
            case PdfSharp.Pdf.Content.Objects.CSequence seq:
                foreach (var o in seq) Collect(o, sb);
                break;
            case PdfSharp.Pdf.Content.Objects.CString s:
                sb.Append(s.Value);
                break;
        }
    }
}

// =========================================================================== Calendar feeds (iCalendar)

public sealed class CalendarEvent
{
    public string Uid { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Location { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public bool AllDay { get; set; }
    public bool Tentative { get; set; }
    public string? JoinUrl => MeetingLinks.Find(Location + "\n" + Description + "\n" + Url);
    public string Url { get; set; } = "";
}

public static class MeetingLinks
{
    static readonly Regex Rx = new(
        @"https://(?:teams\.microsoft\.com/l/meetup-join/|teams\.live\.com/meet/|[\w-]+\.zoom\.us/(?:j|my|w)/|zoom\.us/(?:j|my)/|meet\.google\.com/|[\w-]+\.webex\.com/)[^\s<>""')\]]+",
        RegexOptions.IgnoreCase);

    public static string? Find(string? text) => text == null ? null : Rx.Match(text) is { Success: true } m ? m.Value.TrimEnd('.', ',', ';') : null;

    public static string Service(string url) =>
        url.Contains("teams.") ? "Teams" : url.Contains("zoom.us") ? "Zoom" : url.Contains("meet.google") ? "Google Meet" : url.Contains("webex") ? "Webex" : "meeting";
}

/// <summary>A small iCalendar (RFC 5545) reader: VEVENTs with DTSTART/DTEND/DURATION, TZID, all-day dates, and common RRULEs.</summary>
public static class IcsParser
{
    public static IReadOnlyList<CalendarEvent> Parse(string ics, DateTime windowStart, DateTime windowEnd)
    {
        var lines = Unfold(ics);
        var events = new List<CalendarEvent>();
        Dictionary<string, (string Params, string Value)>? cur = null;
        var exdates = new List<DateTime>();
        foreach (var line in lines)
        {
            if (line == "BEGIN:VEVENT") { cur = new(StringComparer.OrdinalIgnoreCase); exdates = new(); continue; }
            if (line == "END:VEVENT" && cur != null)
            {
                try { events.AddRange(Expand(cur, exdates, windowStart, windowEnd)); } catch { /* skip malformed event */ }
                cur = null;
                continue;
            }
            if (cur == null) continue;
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var left = line[..colon];
            var value = line[(colon + 1)..];
            var semi = left.IndexOf(';');
            var name = semi < 0 ? left : left[..semi];
            var pars = semi < 0 ? "" : left[(semi + 1)..];
            if (name.Equals("EXDATE", StringComparison.OrdinalIgnoreCase))
                foreach (var v in value.Split(',')) { if (TryDate(pars, v, out var d, out _)) exdates.Add(d); }
            else cur[name] = (pars, value);
        }
        return events.Where(e => e.End > windowStart && e.Start < windowEnd).OrderBy(e => e.Start).ToList();
    }

    static List<string> Unfold(string ics)
    {
        var result = new List<string>();
        foreach (var raw in ics.Replace("\r\n", "\n").Split('\n'))
        {
            if ((raw.StartsWith(' ') || raw.StartsWith('\t')) && result.Count > 0) result[^1] += raw[1..];
            else if (raw.Length > 0) result.Add(raw);
        }
        return result;
    }

    static string Text(string v) => v.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");

    public static bool TryDate(string pars, string value, out DateTime local, out bool allDay)
    {
        local = default; allDay = false;
        value = value.Trim();
        if (pars.Contains("VALUE=DATE", StringComparison.OrdinalIgnoreCase) && !pars.Contains("DATE-TIME", StringComparison.OrdinalIgnoreCase) || value.Length == 8)
        {
            allDay = true;
            return DateTime.TryParseExact(value[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out local);
        }
        var utc = value.EndsWith('Z');
        if (!DateTime.TryParseExact(value.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return false;
        if (utc) { local = DateTime.SpecifyKind(dt, DateTimeKind.Utc).ToLocalTime(); return true; }
        var tzid = Regex.Match(pars, @"TZID=""?([^;""]+)""?", RegexOptions.IgnoreCase);
        if (tzid.Success && CalendarTools.FindZone(tzid.Groups[1].Value) is { } tz)
        {
            local = TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(dt, DateTimeKind.Unspecified), tz, TimeZoneInfo.Local);
            return true;
        }
        local = dt; // floating time
        return true;
    }

    static TimeSpan ParseDuration(string v)
    {
        var m = Regex.Match(v, @"^([+-])?P(?:(\d+)W)?(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?$");
        if (!m.Success) return TimeSpan.Zero;
        int G(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
        var t = new TimeSpan(G(2) * 7 + G(3), G(4), G(5), G(6));
        return m.Groups[1].Value == "-" ? -t : t;
    }

    static IEnumerable<CalendarEvent> Expand(Dictionary<string, (string Params, string Value)> p, List<DateTime> exdates, DateTime from, DateTime to)
    {
        if (!p.TryGetValue("DTSTART", out var ds) || !TryDate(ds.Params, ds.Value, out var start, out var allDay)) yield break;
        var end = start.AddHours(allDay ? 24 : 1);
        if (p.TryGetValue("DTEND", out var de) && TryDate(de.Params, de.Value, out var e, out _)) end = e;
        else if (p.TryGetValue("DURATION", out var du)) end = start + ParseDuration(du.Value);
        var length = end - start;
        if (p.TryGetValue("STATUS", out var st) && st.Value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase)) yield break;

        CalendarEvent Make(DateTime s) => new()
        {
            Uid = p.TryGetValue("UID", out var u) ? u.Value : Guid.NewGuid().ToString(),
            Summary = p.TryGetValue("SUMMARY", out var su) ? Text(su.Value) : "(no title)",
            Location = p.TryGetValue("LOCATION", out var lo) ? Text(lo.Value) : "",
            Description = p.TryGetValue("DESCRIPTION", out var de2) ? Text(de2.Value) : "",
            Url = p.TryGetValue("URL", out var ur) ? ur.Value : "",
            Start = s, End = s + length, AllDay = allDay,
            Tentative = p.TryGetValue("STATUS", out var st2) && st2.Value.Equals("TENTATIVE", StringComparison.OrdinalIgnoreCase),
        };

        if (!p.TryGetValue("RRULE", out var rr)) { yield return Make(start); yield break; }

        var rule = rr.Value.Split(';').Select(x => x.Split('=')).Where(x => x.Length == 2).ToDictionary(x => x[0].ToUpperInvariant(), x => x[1]);
        var freq = rule.GetValueOrDefault("FREQ", "DAILY");
        var interval = int.TryParse(rule.GetValueOrDefault("INTERVAL"), out var iv) && iv > 0 ? iv : 1;
        var count = int.TryParse(rule.GetValueOrDefault("COUNT"), out var c) ? c : int.MaxValue;
        DateTime? until = rule.TryGetValue("UNTIL", out var un) && TryDate("", un, out var ud, out _) ? ud : null;
        var byDay = rule.TryGetValue("BYDAY", out var bd)
            ? bd.Split(',').Select(d => Regex.Replace(d, @"^[+-]?\d+", "")).Select(d => d switch { "MO" => DayOfWeek.Monday, "TU" => DayOfWeek.Tuesday, "WE" => DayOfWeek.Wednesday, "TH" => DayOfWeek.Thursday, "FR" => DayOfWeek.Friday, "SA" => DayOfWeek.Saturday, _ => DayOfWeek.Sunday }).ToHashSet()
            : null;

        var produced = 0;
        var guard = 0;
        IEnumerable<DateTime> Candidates()
        {
            switch (freq)
            {
                case "WEEKLY":
                    var weekStart = start.Date.AddDays(-(int)start.DayOfWeek);
                    for (var w = 0; ; w += interval)
                        for (var d = 0; d < 7; d++)
                        {
                            var day = weekStart.AddDays(w * 7 + d) + start.TimeOfDay;
                            if (day < start) continue;
                            if (byDay != null ? byDay.Contains(day.DayOfWeek) : day.DayOfWeek == start.DayOfWeek) yield return day;
                        }
                case "MONTHLY":
                    for (var i = 0; ; i += interval) yield return start.AddMonths(i);
                case "YEARLY":
                    for (var i = 0; ; i += interval) yield return start.AddYears(i);
                default:
                    for (var i = 0; ; i += interval)
                    {
                        var day = start.AddDays(i);
                        if (byDay == null || byDay.Contains(day.DayOfWeek)) yield return day;
                    }
            }
        }
        foreach (var s in Candidates())
        {
            if (++guard > 5000 || s > to || (until.HasValue && s > until.Value) || produced >= count) yield break;
            produced++;
            if (exdates.Any(x => Math.Abs((x - s).TotalMinutes) < 1)) continue;
            if (s + length > from) yield return Make(s);
        }
    }
}

public sealed class CalendarFeedService
{
    readonly HttpClient _http;
    readonly string _cacheDir;
    public CalendarFeedService(HttpClient? http = null, string? cacheDir = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _cacheDir = cacheDir ?? Path.Combine(AppPaths.DataDir, "calendars");
        Directory.CreateDirectory(_cacheDir);
    }

    public static string Normalize(string url) => url.Trim().StartsWith("webcal://", StringComparison.OrdinalIgnoreCase) ? "https://" + url.Trim()[9..] : url.Trim();

    string CacheFile(string url) => Path.Combine(_cacheDir, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..16] + ".ics");

    /// <summary>Downloads every feed (falling back to the cached copy) and returns events in the window.</summary>
    public async Task<(IReadOnlyList<CalendarEvent> Events, IReadOnlyList<string> Errors)> LoadAsync(IEnumerable<string> feeds, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var events = new List<CalendarEvent>();
        var errors = new List<string>();
        foreach (var raw in feeds)
        {
            var url = Normalize(raw);
            string? ics = null;
            try
            {
                ics = await _http.GetStringAsync(url, ct);
                if (!ics.Contains("BEGIN:VCALENDAR")) throw new InvalidDataException("not an iCalendar feed");
                await File.WriteAllTextAsync(CacheFile(url), ics, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add($"{new Uri(url).Host}: {ex.Message}");
                if (File.Exists(CacheFile(url))) ics = await File.ReadAllTextAsync(CacheFile(url), ct);
            }
            if (ics != null) events.AddRange(IcsParser.Parse(ics, from, to));
        }
        return (events.OrderBy(e => e.Start).ToList(), errors);
    }
}

/// <summary>Picks the most useful one-line result for a piece of selected text.</summary>
public static class SelectionInsight
{
    public enum Kind { Text, Url, Quantity, Money, Json, Xml, Base64, Escaped, Color, Number }

    public sealed record Insight(Kind Kind, string? BarText);

    public static Insight Analyze(string text, Func<string, double?>? rate = null, IReadOnlyList<string>? favoriteCurrencies = null)
    {
        var t = text.Trim();
        if (t.Length == 0) return new(Kind.Text, null);
        if (ClipClassifier.IsUrl(t)) return new(Kind.Url, "Link");
        if (t.Length < 60 && UnitConverter.Parse(t) is { } q)
        {
            var to = q.To ?? UnitConverter.SmartTarget(q.From);
            return new(Kind.Quantity, $"{UnitConverter.Format(UnitConverter.Convert(q.Value, q.From, to))} {to.Symbol}");
        }
        if (t.Length < 40 && CurrencyService.Parse(t) is { } m)
        {
            var target = m.To ?? (favoriteCurrencies ?? new[] { "usd", "eur" }).FirstOrDefault(c => c != m.From) ?? "usd";
            var r = rate?.Invoke(m.From + ">" + target);
            return new(Kind.Money, r is { } rv ? $"{m.Amount * rv:#,0.00} {target.ToUpperInvariant()}" : m.From.ToUpperInvariant() + " → " + target.ToUpperInvariant());
        }
        if (Rgba.TryParse(t, out var c) && (t.StartsWith('#') || t.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))) return new(Kind.Color, c.Hex);
        if (DevTools.IsJson(t)) return new(Kind.Json, "JSON");
        if (DevTools.IsXml(t)) return new(Kind.Xml, "XML");
        if (t.Length >= 8 && !t.Contains(' ') && DevTools.IsBase64(t)) return new(Kind.Base64, "Base64");
        if (DevTools.HasEscapes(t)) return new(Kind.Escaped, "Escaped text");
        var stats = TextTools.Count(t);
        return new(Kind.Text, stats.Words == 1 ? null : $"{stats.Words} words");
    }
}
