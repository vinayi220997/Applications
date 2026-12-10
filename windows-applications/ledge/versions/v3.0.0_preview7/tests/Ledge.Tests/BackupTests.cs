using System.Net;
using System.Text;
using Ledge.Core;

namespace Ledge.Tests;

public class BackupTests
{
    const int Fast = 2_000;
    static string Dir() { var d = Path.Combine(Path.GetTempPath(), "ledge-bk-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    static string SampleData()
    {
        var d = Dir();
        File.WriteAllText(Path.Combine(d, "settings.json"), "{\"edge\":\"Bottom\"}");
        Directory.CreateDirectory(Path.Combine(d, "extension-data", "ledge.wallet"));
        File.WriteAllText(Path.Combine(d, "extension-data", "ledge.wallet", "wallet.vault"), "encrypted-wallet");
        Directory.CreateDirectory(Path.Combine(d, "extensions", "ledge", "ledge.clipboard"));
        File.WriteAllText(Path.Combine(d, "extensions", "ledge", "ledge.clipboard", "x.dll"), "skip me");
        File.WriteAllText(Path.Combine(d, "ledge.log"), "skip me too");
        return d;
    }

    [Fact]
    public void BackupRoundTripWithPassword()
    {
        var data = SampleData(); var file = Path.Combine(Dir(), "b" + LedgeBackup.FileExtension);
        var h = LedgeBackup.Create(data, file, "a long backup password", "2.9.0", iterations: Fast);
        Assert.Equal(2, h.Files);
        var raw = File.ReadAllBytes(file);
        Assert.DoesNotContain("encrypted-wallet", Encoding.UTF8.GetString(raw));
        Assert.DoesNotContain("Bottom", Encoding.UTF8.GetString(raw));
        Assert.Null(LedgeBackup.KeyFromPassword(LedgeBackup.ReadHeader(file), "wrong password!!"));
        var key = LedgeBackup.KeyFromPassword(LedgeBackup.ReadHeader(file), "a long backup password")!;
        var target = Dir();
        Assert.Equal(2, LedgeBackup.Extract(file, key, target));
        Assert.Equal("encrypted-wallet", File.ReadAllText(Path.Combine(target, "extension-data", "ledge.wallet", "wallet.vault")));
        Assert.False(File.Exists(Path.Combine(target, "ledge.log")));
        Assert.False(Directory.Exists(Path.Combine(target, "extensions", "ledge")));
    }

    [Fact]
    public void SyncOffDataIsLeftOutAndKeptOnRestore()
    {
        var data = SampleData();
        File.WriteAllText(Path.Combine(data, "clipboard.json"), "old clips");
        Directory.CreateDirectory(Path.Combine(data, "extension-data", "x.tasks"));
        File.WriteAllText(Path.Combine(data, "extension-data", "x.tasks", "db.json"), "tasks v1");
        var file = Path.Combine(Dir(), "b" + LedgeBackup.FileExtension);
        var excl = ExtensionData.PathsFor("x.tasks").Concat(ExtensionData.PathsFor("ledge.clipboard")).ToList();
        var h = LedgeBackup.Create(data, file, "a long backup password", "3.0.0", iterations: Fast, exclude: excl);
        Assert.Equal(2, h.Files);   // settings + wallet only
        Assert.Contains("extension-data/x.tasks/", h.Excluded);
        // this PC's tasks change after the backup; a restore must keep this PC's copy of left-out data
        File.WriteAllText(Path.Combine(data, "extension-data", "x.tasks", "db.json"), "tasks v2");
        File.WriteAllText(Path.Combine(data, "settings.json"), "changed");
        var key = LedgeBackup.KeyFromPassword(LedgeBackup.ReadHeader(file), "a long backup password")!;
        LedgeBackup.StageRestore(file, key, data);
        LedgeBackup.MarkReady(data);
        Assert.NotNull(LedgeBackup.ApplyPendingRestore(data));
        Assert.Equal("{\"edge\":\"Bottom\"}", File.ReadAllText(Path.Combine(data, "settings.json")));
        Assert.Equal("tasks v2", File.ReadAllText(Path.Combine(data, "extension-data", "x.tasks", "db.json")));
        Assert.Equal("old clips", File.ReadAllText(Path.Combine(data, "clipboard.json")));
        Assert.Equal("encrypted-wallet", File.ReadAllText(Path.Combine(data, "extension-data", "ledge.wallet", "wallet.vault")));
    }

    [Fact]
    public void TamperedBackupIsRefused()
    {
        var data = SampleData(); var file = Path.Combine(Dir(), "b" + LedgeBackup.FileExtension);
        LedgeBackup.Create(data, file, "a long backup password", "2.9.0", iterations: Fast);
        var b = File.ReadAllBytes(file); b[^5] ^= 0x40; File.WriteAllBytes(file, b);
        var key = LedgeBackup.KeyFromPassword(LedgeBackup.ReadHeader(file), "a long backup password")!;
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => LedgeBackup.Extract(file, key, Dir()));
        Assert.Throws<InvalidDataException>(() => LedgeBackup.ReadHeader(Path.Combine(data, "settings.json")));
        Assert.Throws<ArgumentException>(() => LedgeBackup.Create(data, file, "short", "2.9.0"));
    }

    [Fact]
    public void QuestionsNeedTheWaitingPeriodThenOpen()
    {
        var data = SampleData(); var file = Path.Combine(Dir(), "b" + LedgeBackup.FileExtension);
        var qs = new[] { "Q one?", "Q two?", "Q three?" }; var ans = new[] { "alpha", "bravo", "charlie" };
        LedgeBackup.Create(data, file, "a long backup password", "2.9.0", (qs, ans, 2, 3), Fast);
        var h = LedgeBackup.ReadHeader(file);
        var reqs = new BackupRequests();
        var t0 = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        Assert.Null(reqs.Answer(h, new[] { "alpha", "nope", null }, t0).Key);                 // wrong
        var (k1, m1) = reqs.Answer(h, new[] { "alpha", null, "charlie" }, t0);                  // right: starts the wait
        Assert.Null(k1); Assert.Contains("answer again", m1);
        Assert.Null(reqs.Answer(h, new[] { "alpha", "bravo", null }, t0.AddHours(2)).Key);       // too early
        var (k2, _) = reqs.Answer(h, new[] { "Alpha ", "BRAVO", null }, t0.AddHours(3));        // after the wait
        Assert.NotNull(k2);
        Assert.Equal(2, LedgeBackup.Extract(file, k2!, Dir()));
        Assert.Empty(reqs.ById);
    }

    [Fact]
    public void PendingRestoreIsAppliedAndOldDataKept()
    {
        var data = SampleData(); var file = Path.Combine(Dir(), "b" + LedgeBackup.FileExtension);
        LedgeBackup.Create(data, file, "a long backup password", "2.9.0", iterations: Fast);
        var live = Dir();
        File.WriteAllText(Path.Combine(live, "settings.json"), "{\"edge\":\"Top\"}");
        var key = LedgeBackup.KeyFromPassword(LedgeBackup.ReadHeader(file), "a long backup password")!;
        LedgeBackup.StageRestore(file, key, live);
        Assert.Null(LedgeBackup.ApplyPendingRestore(live));          // not marked ready: nothing happens
        LedgeBackup.MarkReady(live);
        var aside = LedgeBackup.ApplyPendingRestore(live)!;
        Assert.Contains("Bottom", File.ReadAllText(Path.Combine(live, "settings.json")));
        Assert.Contains("Top", File.ReadAllText(Path.Combine(aside, "settings.json")));
        Assert.False(Directory.Exists(Path.Combine(live, LedgeBackup.PendingFolder)));
        Assert.Null(LedgeBackup.ApplyPendingRestore(live));
    }

    [Theory]
    [InlineData("https://drive.google.com/file/d/1AbCdEfGhIjKlMnOpQrStUvWxYz012345/view?usp=sharing", "1AbCdEfGhIjKlMnOpQrStUvWxYz012345")]
    [InlineData("https://drive.google.com/open?id=1AbCdEfGhIjKlMnOpQrStUvWxYz012345", "1AbCdEfGhIjKlMnOpQrStUvWxYz012345")]
    [InlineData("1AbCdEfGhIjKlMnOpQrStUvWxYz012345", "1AbCdEfGhIjKlMnOpQrStUvWxYz012345")]
    [InlineData("https://example.com/nothing", null)]
    public void DriveLinks(string link, string? id) => Assert.Equal(id, GoogleDrive.FileIdFromLink(link));

    sealed class FakeGoogle : HttpMessageHandler
    {
        public readonly List<string> Calls = new();
        public string? UploadedBody;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var url = r.RequestUri!.ToString();
            Calls.Add(r.Method + " " + url.Split('?')[0]);
            string body;
            if (url.StartsWith("https://oauth2.googleapis.com/token")) body = "{\"access_token\":\"AT\",\"expires_in\":3600,\"refresh_token\":\"RT\"}";
            else if (url.Contains("/upload/drive/v3/files")) { UploadedBody = await r.Content!.ReadAsStringAsync(ct); body = "{\"id\":\"F1\",\"name\":\"b.ledgebackup\",\"size\":\"10\",\"createdTime\":\"2026-12-09T10:00:00Z\"}"; }
            else if (url.Contains("/drive/v3/files?q=name")) body = "{\"files\":[]}";
            else if (r.Method == HttpMethod.Post && url.Contains("/drive/v3/files")) body = "{\"id\":\"FOLDER\"}";
            else if (url.Contains("/drive/v3/files?q=appProperties")) body = "{\"files\":[{\"id\":\"F1\",\"name\":\"b.ledgebackup\",\"size\":\"10\",\"createdTime\":\"2026-12-09T10:00:00Z\"}]}";
            else if (url.Contains("alt=media")) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("BACKUP")) };
            else return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"error\":{\"message\":\"nope\"}}") };
            if (r.Headers.Authorization is { } a && a.Parameter != "AT") return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task DriveUploadListDownloadWithFakeGoogle()
    {
        var fake = new FakeGoogle();
        var d = new GoogleDrive(new HttpClient(fake), "cid.apps.googleusercontent.com", "secret", null);
        var (verifier, challenge) = GoogleDrive.Pkce();
        Assert.Contains("code_challenge=" + challenge, d.AuthUrl("http://127.0.0.1:5000/", challenge, "st"));
        Assert.Contains("scope=" + Uri.EscapeDataString(GoogleDrive.Scope), d.AuthUrl("http://127.0.0.1:5000/", challenge, "st"));
        await d.ExchangeCodeAsync("CODE", verifier, "http://127.0.0.1:5000/");
        Assert.Equal("RT", d.RefreshToken);
        var f = Path.Combine(Dir(), "b.ledgebackup"); File.WriteAllText(f, "BACKUP");
        var up = await d.UploadAsync(f);
        Assert.Equal("F1", up.Id);
        Assert.Contains("\"parents\":[\"FOLDER\"]", fake.UploadedBody);
        Assert.Contains("\"ledge\":\"backup\"", fake.UploadedBody);
        var list = await d.ListAsync();
        Assert.Single(list);
        var to = Path.Combine(Dir(), "dl.ledgebackup");
        await d.DownloadAsync("F1", to);
        Assert.Equal("BACKUP", File.ReadAllText(to));
    }
}
