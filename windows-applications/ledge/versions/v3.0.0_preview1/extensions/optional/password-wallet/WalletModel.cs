using Ledge.Sdk;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ledge.Ext.Wallet;

public sealed class WalletEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Notes { get; set; } = "";
    public string Folder { get; set; } = "";
    public bool Favorite { get; set; }
    /// <summary>Where it came from: "Chrome", "Edge", "CSV" or "" (typed in).</summary>
    public string Source { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public DateTime Modified { get; set; } = DateTime.UtcNow;
    public DateTime PasswordChanged { get; set; } = DateTime.UtcNow;

    public string Host
    {
        get { try { return Url.Length == 0 ? "" : new Uri(Url.Contains("://") ? Url : "https://" + Url).Host; } catch { return Url; } }
    }

    public string DisplayTitle => Title.Length > 0 ? Title : Host.Length > 0 ? Host : "(untitled)";

    public bool Matches(string q) =>
        q.Length == 0 || Title.Contains(q, StringComparison.OrdinalIgnoreCase) || Url.Contains(q, StringComparison.OrdinalIgnoreCase)
        || Username.Contains(q, StringComparison.OrdinalIgnoreCase) || Folder.Contains(q, StringComparison.OrdinalIgnoreCase) || Notes.Contains(q, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Everything inside the vault (only ever stored encrypted).</summary>
public sealed class WalletData
{
    public List<WalletEntry> Entries { get; set; } = new();
    public List<string> Folders { get; set; } = new();

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this);
    public static WalletData FromBytes(byte[] b) => b.Length == 0 ? new() : JsonSerializer.Deserialize<WalletData>(b) ?? new();
}

public sealed record ImportResult(int Added, int Duplicates, int Skipped, string Source);

/// <summary>Reads the password CSV that Chrome ("Export passwords") and Edge ("Export passwords") save.</summary>
public static class PasswordCsv
{
    /// <summary>Parses the file into entries. Columns are found by their header (name, url, username, password, note).</summary>
    public static (List<WalletEntry> Entries, int Skipped) Parse(string text, string source)
    {
        var rows = Rows(text);
        if (rows.Count == 0) throw new InvalidDataException("The file is empty.");
        var head = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Col(params string[] names) => head.FindIndex(h => names.Contains(h));
        int name = Col("name", "title"), url = Col("url", "origin", "website", "login_uri"), user = Col("username", "login", "user", "login_username"), pass = Col("password", "login_password"), note = Col("note", "notes", "comment");
        if (pass < 0 || (url < 0 && name < 0)) throw new InvalidDataException("This doesn't look like a password export from Chrome or Edge (it needs url and password columns).");
        var list = new List<WalletEntry>();
        var skipped = 0;
        foreach (var r in rows.Skip(1))
        {
            string Get(int i) => i >= 0 && i < r.Count ? r[i] : "";
            if (r.Count == 1 && r[0].Length == 0) continue;
            if (Get(pass).Length == 0) { skipped++; continue; }
            list.Add(new WalletEntry
            {
                Title = Get(name), Url = Get(url), Username = Get(user), Password = Get(pass), Notes = Get(note), Source = source,
            });
        }
        return (list, skipped);
    }

    /// <summary>RFC 4180 CSV: quoted fields, doubled quotes, line breaks inside quotes.</summary>
    public static List<List<string>> Rows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; } else quoted = false; }
                else field.Append(c);
                continue;
            }
            switch (c)
            {
                case '"': quoted = true; break;
                case ',': row.Add(field.ToString()); field.Clear(); break;
                case '\r': break;
                case '\n': row.Add(field.ToString()); field.Clear(); rows.Add(row); row = new(); break;
                case '﻿' when i == 0: break;
                default: field.Append(c); break;
            }
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows;
    }

    /// <summary>Adds entries that aren't already there (same address, user name and password).</summary>
    public static ImportResult Merge(WalletData data, List<WalletEntry> incoming, int skipped, string source)
    {
        var added = 0; var dup = 0;
        foreach (var e in incoming)
        {
            if (data.Entries.Any(x => x.Host.Equals(e.Host, StringComparison.OrdinalIgnoreCase) && x.Username == e.Username && x.Password == e.Password)) { dup++; continue; }
            if (e.Folder.Length == 0) e.Folder = "Imported from " + source;
            if (!data.Folders.Contains(e.Folder)) data.Folders.Add(e.Folder);
            data.Entries.Add(e); added++;
        }
        return new ImportResult(added, dup, skipped, source);
    }

    /// <summary>Overwrites the exported file with zeros and deletes it. (On SSDs and with cloud sync a copy may survive
    /// elsewhere; Windows has no reliable way to rule that out.)</summary>
    public static void Shred(string path)
    {
        var len = new FileInfo(path).Length;
        using (var s = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            var zeros = new byte[64 * 1024];
            for (long done = 0; done < len; done += zeros.Length) s.Write(zeros, 0, (int)Math.Min(zeros.Length, len - done));
            s.Flush(true);
        }
        File.Delete(path);
    }
}

/// <summary>How hard a password is to guess, roughly: length, variety, common passwords and simple patterns.</summary>
public static class PasswordStrength
{
    static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password123", "123456", "12345678", "123456789", "1234567890", "qwerty", "qwertyuiop", "letmein", "welcome",
        "admin", "iloveyou", "monkey", "dragon", "football", "baseball", "sunshine", "princess", "abc123", "passw0rd", "trustno1", "master",
        "superman", "starwars", "whatever", "freedom", "shadow", "michael", "jennifer", "computer", "internet", "login", "changeme", "secret",
    };

    /// <summary>0 very weak … 4 very strong, with a short explanation.</summary>
    public static (int Score, string Text) Check(string pw)
    {
        if (string.IsNullOrEmpty(pw)) return (0, "Enter a password.");
        var lower = pw.ToLowerInvariant();
        if (Common.Contains(lower) || Common.Contains(new string(lower.Where(char.IsLetter).ToArray()))) return (0, "This is one of the most common passwords.");
        if (pw.Distinct().Count() <= 2) return (0, "Too repetitive.");
        if (IsSequence(lower)) return (0, "A simple sequence is easy to guess.");
        var pool = 0;
        if (pw.Any(char.IsLower)) pool += 26;
        if (pw.Any(char.IsUpper)) pool += 26;
        if (pw.Any(char.IsDigit)) pool += 10;
        if (pw.Any(c => !char.IsLetterOrDigit(c))) pool += 33;
        var bits = pw.Length * Math.Log2(Math.Max(pool, 10)) * Math.Min(1.0, pw.Distinct().Count() / (double)Math.Min(pw.Length, 12) + 0.25);
        var score = bits < 40 ? 1 : bits < 60 ? 2 : bits < 80 ? 3 : 4;
        if (pw.Length < 10) score = Math.Min(score, 1);
        return (score, score switch
        {
            1 => pw.Length < 10 ? "Too short: use at least 10 characters (a few unrelated words work well)." : "Weak: add length or more kinds of characters.",
            2 => "Fair.",
            3 => "Strong.",
            _ => "Very strong.",
        });
    }

    static bool IsSequence(string s)
    {
        if (s.Length < 4) return false;
        var up = true; var down = true;
        for (var i = 1; i < s.Length; i++) { up &= s[i] == s[i - 1] + 1; down &= s[i] == s[i - 1] - 1; }
        return up || down;
    }

    /// <summary>The master password must be at least "fair" and 10 characters.</summary>
    public static string? MasterProblem(string pw)
    {
        var (score, text) = Check(pw);
        return score >= 2 && pw.Length >= 10 ? null : text;
    }

    /// <summary>A random password from a cryptographic random source.</summary>
    public static string Generate(int length = 20, bool symbols = true)
    {
        const string letters = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ", digits = "23456789", sym = "!@#$%^&*-_=+?";
        var all = letters + digits + (symbols ? sym : "");
        length = Math.Clamp(length, 8, 128);
        while (true)
        {
            var chars = Enumerable.Range(0, length).Select(_ => all[RandomNumberGenerator.GetInt32(all.Length)]).ToArray();
            var s = new string(chars);
            if (s.Any(char.IsLower) && s.Any(char.IsUpper) && s.Any(char.IsDigit) && (!symbols || s.Any(c => sym.Contains(c)))) return s;
        }
    }
}

/// <summary>Slows down guessing: after 5 wrong master passwords, a wait that doubles each time (30 s up to 15 min).
/// Kept in a small file so restarting Ledge doesn't reset it.</summary>
public sealed class UnlockGuard
{
    public int Failures { get; set; }
    public DateTime LockedUntil { get; set; }

    public TimeSpan Wait(DateTime now) => LockedUntil > now ? LockedUntil - now : TimeSpan.Zero;

    public void Failed(DateTime now)
    {
        Failures++;
        if (Failures >= 5) LockedUntil = now + TimeSpan.FromSeconds(Math.Min(900, 30 * Math.Pow(2, Failures - 5)));
    }

    public void Succeeded() { Failures = 0; LockedUntil = DateTime.MinValue; }

    /// <summary>A recovery with security questions waiting for its second check (2.9).</summary>
    public QuestionRequest? QuestionRequest { get; set; }
}


/// <summary>Which saved logins belong to a web page (2.9).</summary>
public static class LoginMatch
{
    public static string Host(string originOrUrl)
    {
        try { return new Uri(originOrUrl.Contains("://") ? originOrUrl : "https://" + originOrUrl).Host.ToLowerInvariant().TrimStart('.'); }
        catch { return ""; }
    }

    /// <summary>Entries for the page: the same host first, then entries saved for a parent domain (example.com for
    /// login.example.com) or a sub-domain of the page's site; never a different site ("example.com.evil.net" doesn't match).</summary>
    public static List<WalletEntry> For(IEnumerable<WalletEntry> entries, string origin)
    {
        var page = Host(origin);
        if (page.Length == 0 || page == "localhost" && !origin.StartsWith("http")) return new();
        static string Strip(string h) => h.StartsWith("www.") ? h[4..] : h;
        var p = Strip(page);
        var list = new List<(WalletEntry E, int Rank)>();
        foreach (var e in entries)
        {
            var h = Strip(e.Host.ToLowerInvariant());
            if (h.Length == 0) continue;
            if (h == p) list.Add((e, 0));
            else if (p.EndsWith("." + h) && h.Contains('.')) list.Add((e, 1));
            else if (h.EndsWith("." + p) && p.Contains('.')) list.Add((e, 2));
        }
        return list.OrderBy(x => x.Rank).ThenByDescending(x => x.E.Modified).Select(x => x.E).Take(20).ToList();
    }
}
