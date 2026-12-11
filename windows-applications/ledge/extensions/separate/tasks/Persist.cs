using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ledge.Ext.Tasks;

/// <summary>
/// Where the tasks live on disk. With "Include in Ledge backup" on: the extension's data folder (Ledge's backup takes
/// it). Off: a folder beside it that Ledge's backup skips (names starting with a dot are never backed up).
/// Pictures and files sit in "files" next to tasks.json.
/// </summary>
public sealed class Persist
{
    public string DataFolder { get; }
    public string PrivateFolder { get; }
    public bool UsePrivate { get; private set; }

    public Persist(string dataFolder)
    {
        DataFolder = dataFolder;
        var dataDir = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(dataFolder).TrimEnd(Path.DirectorySeparatorChar)))!;
        PrivateFolder = Path.Combine(dataDir, ".ledge-tasks-nobackup");
        Directory.CreateDirectory(DataFolder);
        UsePrivate = File.Exists(Path.Combine(DataFolder, "where.txt")) && File.ReadAllText(Path.Combine(DataFolder, "where.txt")).Trim() == "private";
        if (UsePrivate && !File.Exists(Path.Combine(PrivateFolder, "tasks.json"))) RecoverPrivateAfterRestore(dataDir);
    }

    public string Folder => UsePrivate ? PrivateFolder : DataFolder;
    public string DbFile => Path.Combine(Folder, "tasks.json");
    public string FilesFolder => Path.Combine(Folder, "files");

    /// <summary>A restore of a Ledge backup moves the old data aside; bring the private (not backed up) tasks back.</summary>
    void RecoverPrivateAfterRestore(string dataDir)
    {
        try
        {
            var aside = Directory.GetDirectories(dataDir, "before-restore-*").OrderByDescending(d => d).FirstOrDefault(d => Directory.Exists(Path.Combine(d, ".ledge-tasks-nobackup")));
            if (aside == null) return;
            if (Directory.Exists(PrivateFolder)) Directory.Delete(PrivateFolder, true);
            Directory.Move(Path.Combine(aside, ".ledge-tasks-nobackup"), PrivateFolder);
        }
        catch { }
    }

    public TaskDb? Load(out string? problem)
    {
        problem = null;
        foreach (var f in new[] { DbFile, DbFile + ".prev" })
        {
            if (!File.Exists(f)) continue;
            try
            {
                var db = JsonSerializer.Deserialize<TaskDb>(File.ReadAllText(f), Store.Json);
                if (db != null) { if (f != DbFile) problem = "Tasks were read from the last good copy."; return db; }
            }
            catch (Exception ex) { problem = "Couldn't read " + Path.GetFileName(f) + ": " + ex.Message; }
        }
        return null;
    }

    public void Save(TaskDb db)
    {
        Directory.CreateDirectory(Folder);
        var tmp = DbFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(db, Store.Json));
        if (File.Exists(DbFile)) File.Copy(DbFile, DbFile + ".prev", true);
        File.Move(tmp, DbFile, true);
    }

    /// <summary>Moves the tasks and files between the backed-up and the private folder.</summary>
    public void SetIncludeInBackup(bool include, TaskDb db)
    {
        var wantPrivate = !include;
        if (wantPrivate == UsePrivate) return;
        var from = Folder;
        UsePrivate = wantPrivate;
        var to = Folder;
        Directory.CreateDirectory(to);
        if (Directory.Exists(Path.Combine(from, "files")))
        {
            var dest = Path.Combine(to, "files");
            if (Directory.Exists(dest)) Directory.Delete(dest, true);
            CopyDir(Path.Combine(from, "files"), dest);
            Directory.Delete(Path.Combine(from, "files"), true);
        }
        Save(db);
        foreach (var f in new[] { "tasks.json", "tasks.json.prev" }) { var p = Path.Combine(from, f); if (File.Exists(p)) File.Delete(p); }
        File.WriteAllText(Path.Combine(DataFolder, "where.txt"), UsePrivate ? "private" : "data");
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    /// <summary>Copies a file into the files folder (a new unique name) and returns the relative path.</summary>
    public string AddFile(string source, string? name = null)
    {
        Directory.CreateDirectory(FilesFolder);
        name ??= Path.GetFileName(source);
        var rel = Ids.New() + "-" + Safe(name);
        File.Copy(source, Path.Combine(FilesFolder, rel));
        return rel;
    }

    public string AddBytes(byte[] data, string name)
    {
        Directory.CreateDirectory(FilesFolder);
        var rel = Ids.New() + "-" + Safe(name);
        File.WriteAllBytes(Path.Combine(FilesFolder, rel), data);
        return rel;
    }

    public string FullPath(Block b) => b.Linked ? b.Path : Path.Combine(FilesFolder, b.Path);

    static string Safe(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Length > 80 ? name[^80..] : name;
    }

    /// <summary>Files no task uses any more (after deletes): removed when Tasks starts.</summary>
    public void CleanUnusedFiles(TaskDb db)
    {
        if (!Directory.Exists(FilesFolder)) return;
        var used = db.Tasks.SelectMany(t => t.Notes).Where(b => !b.Linked && b.Path.Length > 0).Select(b => b.Path).ToHashSet();
        foreach (var f in Directory.GetFiles(FilesFolder))
            if (!used.Contains(Path.GetFileName(f)) && File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1))
                try { File.Delete(f); } catch { }
    }
}

/// <summary>
/// Private sync between the person's PCs through a folder they choose (Google Drive, OneDrive, a USB stick…).
/// The folder holds "Ledge Tasks/tasks.sync" and "Ledge Tasks/files/*.enc", all encrypted with AES-256-GCM using a key
/// made from the sync password (PBKDF2-SHA256, 210,000 rounds). Merging: for each project and task the newer change wins;
/// deletions travel as well. Statuses and categories travel as one list (the newer list wins).
/// </summary>
public static class Sync
{
    const string Magic = "LTSYNC1";
    const int Rounds = 210_000;

    public static string SyncDir(string folder) => Path.Combine(folder, "Ledge Tasks");

    public static byte[] Encrypt(byte[] plain, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Rounds, HashAlgorithmName.SHA256, 32);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var c = new byte[plain.Length]; var tag = new byte[16];
        using (var g = new AesGcm(key, 16)) g.Encrypt(nonce, plain, c, tag, Encoding.ASCII.GetBytes(Magic));
        using var ms = new MemoryStream();
        ms.Write(Encoding.ASCII.GetBytes(Magic)); ms.Write(salt); ms.Write(nonce); ms.Write(tag); ms.Write(c);
        return ms.ToArray();
    }

    public static byte[] Decrypt(byte[] data, string password)
    {
        var m = Encoding.ASCII.GetBytes(Magic);
        if (data.Length < m.Length + 44 || !data.AsSpan(0, m.Length).SequenceEqual(m)) throw new InvalidDataException("This isn't a Tasks sync file.");
        var salt = data.AsSpan(m.Length, 16).ToArray();
        var nonce = data.AsSpan(m.Length + 16, 12).ToArray();
        var tag = data.AsSpan(m.Length + 28, 16).ToArray();
        var c = data.AsSpan(m.Length + 44).ToArray();
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Rounds, HashAlgorithmName.SHA256, 32);
        var p = new byte[c.Length];
        try { using var g = new AesGcm(key, 16); g.Decrypt(nonce, c, tag, p, m); }
        catch (CryptographicException) { throw new InvalidDataException("Wrong sync password (or the file was changed)."); }
        return p;
    }

    public static byte[] Pack(TaskDb db)
    {
        var copy = new TaskDb { Projects = db.Projects, Statuses = db.Statuses, Categories = db.Categories, Tasks = db.Tasks, Deleted = db.Deleted, ListsModified = db.ListsModified, Settings = new TaskSettings() };
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, true)) JsonSerializer.Serialize(gz, copy, Store.Json);
        return ms.ToArray();
    }

    public static TaskDb Unpack(byte[] data)
    {
        using var gz = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<TaskDb>(gz, Store.Json) ?? new TaskDb();
    }

    /// <summary>Merges <paramref name="remote"/> into <paramref name="local"/>. Returns how many items changed locally.</summary>
    public static int Merge(TaskDb local, TaskDb remote)
    {
        var changed = 0;
        foreach (var (id, at) in remote.Deleted)
            if (!local.Deleted.TryGetValue(id, out var l) || l < at) local.Deleted[id] = at;

        changed += MergeList(local.Projects, remote.Projects, p => p.Id, p => p.Modified, local.Deleted);
        changed += MergeList(local.Tasks, remote.Tasks, t => t.Id, t => t.Modified, local.Deleted);
        if (remote.ListsModified > local.ListsModified && remote.Statuses.Count > 0)
        {
            local.Statuses = remote.Statuses; local.Categories = remote.Categories; local.ListsModified = remote.ListsModified; changed++;
        }
        // numbers: never hand out a number the other PC already used
        foreach (var p in local.Projects)
        {
            var r = remote.Projects.FirstOrDefault(x => x.Id == p.Id);
            var max = local.Tasks.Where(t => t.ProjectId == p.Id).Select(t => t.Number).DefaultIfEmpty(0).Max();
            p.NextNumber = Math.Max(Math.Max(p.NextNumber, r?.NextNumber ?? 0), max + 1);
        }
        // two PCs gave the same number to different new tasks: the later one gets a new number
        foreach (var g in local.Tasks.GroupBy(t => (t.ProjectId, t.Number)).Where(g => g.Count() > 1))
            foreach (var t in g.OrderBy(t => t.Created).Skip(1))
            {
                var p = local.Projects.First(x => x.Id == t.ProjectId);
                t.Number = p.NextNumber++; t.Modified = DateTime.UtcNow; changed++;
            }
        // old deletion marks are not needed forever
        foreach (var k in local.Deleted.Where(kv => kv.Value < DateTime.UtcNow.AddDays(-90)).Select(kv => kv.Key).ToList()) local.Deleted.Remove(k);
        return changed;
    }

    static int MergeList<T>(List<T> local, List<T> remote, Func<T, string> id, Func<T, DateTime> modified, Dictionary<string, DateTime> deleted)
    {
        var changed = 0;
        var byId = local.ToDictionary(id);
        foreach (var r in remote)
        {
            if (deleted.TryGetValue(id(r), out var del) && del >= modified(r)) continue;
            if (byId.TryGetValue(id(r), out var l))
            {
                if (modified(r) > modified(l)) { local[local.IndexOf(l)] = r; changed++; }
            }
            else { local.Add(r); changed++; }
        }
        changed += local.RemoveAll(x => deleted.TryGetValue(id(x), out var d) && d >= modified(x));
        return changed;
    }

    /// <summary>One full sync: read the folder's copy, merge, write both. Files are copied both ways (encrypted there).</summary>
    public static string Run(Store store, Persist persist, string folder, string password)
    {
        var dir = SyncDir(folder);
        Directory.CreateDirectory(Path.Combine(dir, "files"));
        var file = Path.Combine(dir, "tasks.sync");
        var changed = 0;
        if (File.Exists(file))
        {
            var remote = Unpack(Decrypt(File.ReadAllBytes(file), password));
            changed = Merge(store.Db, remote);
        }
        // files: by name (each name is unique)
        Directory.CreateDirectory(persist.FilesFolder);
        var used = store.Db.Tasks.SelectMany(t => t.Notes).Where(b => !b.Linked && b.Path.Length > 0).Select(b => b.Path).ToHashSet();
        var up = 0; var down = 0;
        foreach (var rel in used)
        {
            var localPath = Path.Combine(persist.FilesFolder, rel);
            var remotePath = Path.Combine(dir, "files", rel + ".enc");
            if (File.Exists(localPath) && !File.Exists(remotePath)) { File.WriteAllBytes(remotePath, Encrypt(File.ReadAllBytes(localPath), password)); up++; }
            else if (!File.Exists(localPath) && File.Exists(remotePath)) { File.WriteAllBytes(localPath, Decrypt(File.ReadAllBytes(remotePath), password)); down++; }
        }
        var tmp = file + ".tmp";
        File.WriteAllBytes(tmp, Encrypt(Pack(store.Db), password));
        File.Move(tmp, file, true);
        store.Db.Settings.LastSync = DateTime.UtcNow;
        store.Touch();
        return $"Synced: {changed} change{(changed == 1 ? "" : "s")} from other PCs" + (up + down > 0 ? $", {up + down} file{(up + down == 1 ? "" : "s")} copied." : ".");
    }
}
