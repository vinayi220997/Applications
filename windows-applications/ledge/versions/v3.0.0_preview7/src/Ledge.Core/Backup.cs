using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ledge.Sdk;

namespace Ledge.Core;

/// <summary>What a .ledgebackup file says about itself (readable without the password).</summary>
public sealed class BackupHeader
{
    public string Kind { get; set; } = "ledge-backup";
    public int Format { get; set; } = 1;
    /// <summary>Random id: a security-question recovery waits per backup.</summary>
    public string Id { get; set; } = "";
    public DateTime CreatedUtc { get; set; }
    public string AppVersion { get; set; } = "";
    public string Computer { get; set; } = "";
    public int Files { get; set; }
    public long Bytes { get; set; }
    public string Salt { get; set; } = "";
    public int Iterations { get; set; } = LedgeBackup.Iterations;
    /// <summary>The backup's key, sealed with a key from the backup password.</summary>
    public string PasswordWrap { get; set; } = "";
    /// <summary>Security questions that can open it too (optional).</summary>
    public QuestionLock? Questions { get; set; }
    /// <summary>3.0: data left out on purpose ("Sync data" off): a restore keeps this PC's own copy of these paths.</summary>
    public List<string> Excluded { get; set; } = new();
}

/// <summary>
/// Backup points (2.9): one file with all of Ledge's data (settings, profiles and spaces, tool data, extensions and
/// their data; the Wallet and Notes stay encrypted inside). The file is a short readable header and then the data,
/// zipped and encrypted with AES-256-GCM under a random key; the key is sealed with the backup password (PBKDF2-SHA256,
/// 600,000 rounds) and, if chosen, with security questions. It opens on any PC (no Windows-only protection is used).
/// Restoring is done at the next start: the current data is moved aside first (kept as a folder), then replaced.
/// </summary>
public static class LedgeBackup
{
    public const string FileExtension = ".ledgebackup";
    public const int Iterations = 600_000;
    const string Magic = "LEDGEBACKUP1";
    static readonly byte[] AadPassword = Encoding.UTF8.GetBytes("ledge-backup/v1/password-wrap");
    static readonly byte[] AadData = Encoding.UTF8.GetBytes("ledge-backup/v1/data");
    public const long MaxBytes = 1L << 30; // 1 GB of data before encryption
    public const string PendingFolder = ".restore-pending";

    static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    /// <summary>Files and folders of the data folder that are not backed up: logs, temporary files, the unpacked
    /// copies of extensions that come with Ledge (they come back with Ledge), and earlier restores.</summary>
    public static bool Skip(string relative)
    {
        var r = relative.Replace('\\', '/');
        var name = Path.GetFileName(r);
        return r.StartsWith(".") || r.StartsWith(PendingFolder) || r.StartsWith("before-restore-") ||
               r.StartsWith("extensions/ledge/") || r.StartsWith("logs/") || r.StartsWith("cache/") ||
               name.EndsWith(".log") || name.EndsWith(".tmp") || name.EndsWith(".new") || name.EndsWith(FileExtension);
    }

    public static string? PasswordProblem(string pw) =>
        pw.Length < 10 ? "Use at least 10 characters for the backup password." : null;

    /// <summary>Makes a backup of <paramref name="dataDir"/> into <paramref name="file"/>.</summary>
    public static BackupHeader Create(string dataDir, string file, string password, string appVersion,
        (IReadOnlyList<string> Questions, IReadOnlyList<string> Answers, int Needed, int DelayHours)? questions = null, int iterations = Iterations,
        IReadOnlyList<string>? exclude = null)
    {
        exclude ??= Array.Empty<string>();
        if (PasswordProblem(password) is { } p) throw new ArgumentException(p);
        using var zipped = new MemoryStream();
        var count = 0; long bytes = 0;
        using (var zip = new ZipArchive(zipped, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var f in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(dataDir, f).Replace('\\', '/');
                if (Skip(rel) || ExtensionData.Matches(rel, exclude)) continue;
                byte[] content;
                try { content = ReadShared(f); } catch (IOException) { continue; } // in use and locked: skip
                bytes += content.Length;
                if (bytes > MaxBytes) throw new InvalidOperationException("Ledge's data is over 1 GB; that's too much for one backup.");
                var e = zip.CreateEntry(rel, CompressionLevel.Optimal);
                e.LastWriteTime = File.GetLastWriteTime(f);
                using var s = e.Open(); s.Write(content);
                count++;
            }
        }
        var key = RandomNumberGenerator.GetBytes(32);
        var salt = RandomNumberGenerator.GetBytes(16);
        try
        {
            var pk = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, 32);
            var header = new BackupHeader
            {
                Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant(),
                CreatedUtc = DateTime.UtcNow, AppVersion = appVersion, Computer = Environment.MachineName,
                Files = count, Bytes = bytes, Salt = Convert.ToBase64String(salt), Iterations = iterations,
                PasswordWrap = Convert.ToBase64String(Seal(pk, key, AadPassword)),
                Excluded = exclude.ToList(),
            };
            CryptographicOperations.ZeroMemory(pk);
            if (questions is { } q) header.Questions = SecurityQuestions.Create(q.Questions, q.Answers, q.Needed, q.DelayHours, key, iterations);
            var data = Seal(key, zipped.ToArray(), AadData);
            var tmp = file + ".new";
            using (var fs = File.Create(tmp))
            {
                fs.Write(Encoding.ASCII.GetBytes(Magic + "\n"));
                fs.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(header, Json) + "\n"));
                fs.Write(data);
            }
            File.Move(tmp, file, overwrite: true);
            return header;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    static byte[] ReadShared(string f)
    {
        using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
    }

    /// <summary>Reads the header (no password needed).</summary>
    public static BackupHeader ReadHeader(string file) => Read(file).Header;

    static (BackupHeader Header, long DataStart) Read(string file)
    {
        using var fs = File.OpenRead(file);
        var magic = ReadLine(fs);
        if (magic != Magic) throw new InvalidDataException("This isn't a Ledge backup file.");
        var json = ReadLine(fs) ?? throw new InvalidDataException("The backup file is damaged.");
        var h = JsonSerializer.Deserialize<BackupHeader>(json, Json) ?? throw new InvalidDataException("The backup file is damaged.");
        if (h.Kind != "ledge-backup" || h.Format != 1) throw new InvalidDataException("This backup was made by a newer Ledge. Update Ledge first.");
        if (h.Iterations < 1_000) throw new InvalidDataException("The backup file is damaged.");
        return (h, fs.Position);
    }

    static string? ReadLine(Stream s)
    {
        var b = new List<byte>();
        int c;
        while ((c = s.ReadByte()) >= 0 && c != '\n') { b.Add((byte)c); if (b.Count > 4 << 20) return null; }
        return c < 0 && b.Count == 0 ? null : Encoding.UTF8.GetString(b.ToArray());
    }

    /// <summary>The backup's key from its password, or null when the password is wrong.</summary>
    public static byte[]? KeyFromPassword(BackupHeader h, string password)
    {
        var pk = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), Convert.FromBase64String(h.Salt), h.Iterations, HashAlgorithmName.SHA256, 32);
        try { return Open(pk, Convert.FromBase64String(h.PasswordWrap), AadPassword); }
        catch (CryptographicException) { return null; }
        finally { CryptographicOperations.ZeroMemory(pk); }
    }

    /// <summary>Decrypts the backup with its key and unpacks it into <paramref name="target"/> (made empty first).</summary>
    public static int Extract(string file, byte[] key, string target)
    {
        var (_, start) = Read(file);
        byte[] zipped;
        using (var fs = File.OpenRead(file)) { fs.Position = start; using var m = new MemoryStream(); fs.CopyTo(m); zipped = Open(key, m.ToArray(), AadData); }
        if (Directory.Exists(target)) Directory.Delete(target, true);
        Directory.CreateDirectory(target);
        var full = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        var n = 0;
        using var zip = new ZipArchive(new MemoryStream(zipped), ZipArchiveMode.Read);
        foreach (var e in zip.Entries)
        {
            var dest = Path.GetFullPath(Path.Combine(target, e.FullName.Replace('\\', '/')));
            if (!dest.StartsWith(full, StringComparison.Ordinal)) throw new InvalidDataException("The backup has a file outside its folder; it was not restored.");
            if (e.FullName.EndsWith('/')) { Directory.CreateDirectory(dest); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            e.ExtractToFile(dest, overwrite: true);
            n++;
        }
        return n;
    }

    /// <summary>Stages a restore: unpacks into the data folder's pending folder. It's applied at the next start.</summary>
    public static int StageRestore(string file, byte[] key, string dataDir)
    {
        var n = Extract(file, key, Path.Combine(dataDir, PendingFolder));
        var ex = ReadHeader(file).Excluded;
        if (ex.Count > 0) File.WriteAllLines(Path.Combine(dataDir, PendingFolder, ".excluded"), ex);
        return n;
    }

    /// <summary>
    /// At start, before anything reads the data folder: if a restore is staged, the current data is moved into
    /// "before-restore-&lt;time&gt;" (so nothing is lost) and the backup's files take its place. Returns the folder
    /// the old data went to, or null when there was nothing to do.
    /// </summary>
    public static string? ApplyPendingRestore(string dataDir)
    {
        var pending = Path.Combine(dataDir, PendingFolder);
        if (!Directory.Exists(pending) || !File.Exists(Path.Combine(pending, ".ready"))) return null;
        var aside = Path.Combine(dataDir, "before-restore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(aside);
        var keepList = Path.Combine(pending, ".excluded");
        var keep = File.Exists(keepList) ? File.ReadAllLines(keepList).Where(l => l.Length > 0 && !l.Contains("..") && !Path.IsPathRooted(l)).ToList() : new List<string>();
        if (File.Exists(keepList)) File.Delete(keepList);
        foreach (var entry in Directory.EnumerateFileSystemEntries(dataDir))
        {
            var name = Path.GetFileName(entry);
            if (name == PendingFolder || name.StartsWith("before-restore-")) continue;
            var to = Path.Combine(aside, name);
            if (Directory.Exists(entry)) Directory.Move(entry, to); else File.Move(entry, to);
        }
        File.Delete(Path.Combine(pending, ".ready"));
        foreach (var entry in Directory.EnumerateFileSystemEntries(pending))
        {
            var to = Path.Combine(dataDir, Path.GetFileName(entry));
            if (Directory.Exists(entry)) Directory.Move(entry, to); else File.Move(entry, to);
        }
        Directory.Delete(pending, true);
        // data the backup left out on purpose stays as it was on this PC
        foreach (var p in keep)
        {
            var from = Path.Combine(aside, p.TrimEnd('/')); var to = Path.Combine(dataDir, p.TrimEnd('/'));
            if (Directory.Exists(from)) { if (Directory.Exists(to)) Directory.Delete(to, true); CopyDir(from, to); }
            else if (File.Exists(from)) { Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Copy(from, to, true); }
        }
        return aside;
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var t = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(t)!);
            File.Copy(f, t, true);
        }
    }

    /// <summary>Marks a staged restore as complete (written last, so a half-unpacked restore is never applied).</summary>
    public static void MarkReady(string dataDir) => File.WriteAllText(Path.Combine(dataDir, PendingFolder, ".ready"), DateTime.UtcNow.ToString("o"));

    static byte[] Seal(byte[] key, byte[] plain, byte[] aad)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var c = new byte[plain.Length]; var tag = new byte[16];
        using var g = new AesGcm(key, 16);
        g.Encrypt(nonce, plain, c, tag, aad);
        var r = new byte[12 + c.Length + 16];
        nonce.CopyTo(r, 0); c.CopyTo(r, 12); tag.CopyTo(r, 12 + c.Length);
        return r;
    }

    static byte[] Open(byte[] key, byte[] data, byte[] aad)
    {
        if (data.Length < 28) throw new CryptographicException("too short");
        var c = new byte[data.Length - 28]; var p = new byte[c.Length];
        Buffer.BlockCopy(data, 12, c, 0, c.Length);
        using var g = new AesGcm(key, 16);
        g.Decrypt(data.AsSpan(0, 12), c, data.AsSpan(data.Length - 16), p, aad);
        return p;
    }
}

/// <summary>Security-question recoveries of backups that are in their waiting period, by backup id.</summary>
public sealed class BackupRequests
{
    public Dictionary<string, QuestionRequest> ById { get; set; } = new();
    public static string PathIn(string dataDir) => Path.Combine(dataDir, "backup-requests.json");
    public static BackupRequests Load(string dataDir)
    {
        try { return File.Exists(PathIn(dataDir)) ? JsonSerializer.Deserialize<BackupRequests>(File.ReadAllText(PathIn(dataDir))) ?? new() : new(); }
        catch { return new(); }
    }
    public void Save(string dataDir) => File.WriteAllText(PathIn(dataDir), JsonSerializer.Serialize(this));

    /// <summary>
    /// Opens a backup with security questions: the first right answers start the waiting period; after it, the right
    /// answers again return the key. Returns (key or null, message).
    /// </summary>
    public (byte[]? Key, string Message) Answer(BackupHeader h, IReadOnlyList<string?> answers, DateTime nowUtc)
    {
        if (h.Questions == null) return (null, "This backup has no security questions. Use its password.");
        var key = SecurityQuestions.Open(h.Questions, answers);
        if (key == null) return (null, "Those answers aren't right.");
        if (!ById.TryGetValue(h.Id, out var req) || req.IsExpired(nowUtc))
        {
            CryptographicOperations.ZeroMemory(key);
            ById[h.Id] = req = new QuestionRequest { StartedUtc = nowUtc, DelayHours = h.Questions.DelayHours };
            return (null, $"Right. For your safety, answer again after {req.ReadyUtc.ToLocalTime():ddd d MMM, HH:mm} ({req.DelayHours} hours) to restore this backup.");
        }
        if (!req.IsReady(nowUtc))
        {
            CryptographicOperations.ZeroMemory(key);
            return (null, $"The waiting period isn't over. Answer again after {req.ReadyUtc.ToLocalTime():ddd d MMM, HH:mm}.");
        }
        ById.Remove(h.Id);
        return (key, "Answers checked.");
    }
}
