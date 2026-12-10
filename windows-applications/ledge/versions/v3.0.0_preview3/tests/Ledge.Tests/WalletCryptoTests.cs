using System.Security.Cryptography;
using System.Text;
using Ledge.Ext.Wallet;

namespace Ledge.Tests;

public class WalletCryptoTests
{
    // fewer PBKDF2 rounds keep the tests quick; the format check still refuses anything under 100,000
    const int Fast = 100_000;
    static string TempFile() => Path.Combine(Path.GetTempPath(), "ledge-wallet-" + Guid.NewGuid().ToString("N") + ".vault");
    static byte[] Data(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void CreateThenOpenWithPasswordAndRecovery()
    {
        var f = TempFile();
        var (v, recovery) = VaultCrypto.Create(f, "correct horse battery", Data("hello"), Fast);
        v.Dispose();
        Assert.Matches(@"^([A-Z2-9]{4}-){12}[A-Z2-9]{4}$", recovery);
        using var a = VaultCrypto.OpenWithPassword(f, "correct horse battery");
        Assert.NotNull(a);
        Assert.Equal("hello", Encoding.UTF8.GetString(a!.ReadData()));
        using var b = VaultCrypto.OpenWithRecovery(f, recovery.ToLowerInvariant().Replace("-", " "));
        Assert.Equal("hello", Encoding.UTF8.GetString(b!.ReadData()));
    }

    [Fact]
    public void WrongPasswordOrRecoveryDoesNotOpen()
    {
        var f = TempFile();
        VaultCrypto.Create(f, "correct horse battery", Data("x"), Fast).Vault.Dispose();
        Assert.Null(VaultCrypto.OpenWithPassword(f, "correct horse batterY"));
        Assert.Null(VaultCrypto.OpenWithRecovery(f, VaultCrypto.RecoveryText(new byte[32])));
        Assert.Null(VaultCrypto.OpenWithRecovery(f, "not a key"));
    }

    [Fact]
    public void FileHasNoPlainText()
    {
        var f = TempFile();
        using var v = VaultCrypto.Create(f, "correct horse battery", Data("hunter2-very-secret"), Fast).Vault;
        v.WriteData(Data("{\"password\":\"hunter2-very-secret\"}"));
        var text = File.ReadAllText(f);
        Assert.DoesNotContain("hunter2", text);
        Assert.DoesNotContain("correct horse", text);
        Assert.Contains("PBKDF2-HMAC-SHA256", text);
    }

    [Fact]
    public void TamperingIsDetected()
    {
        var f = TempFile();
        VaultCrypto.Create(f, "correct horse battery", Data("hello world"), Fast).Vault.Dispose();
        var vf = System.Text.Json.JsonSerializer.Deserialize<VaultFile>(File.ReadAllText(f))!;
        var bytes = Convert.FromBase64String(vf.Data);
        bytes[^20] ^= 1;
        vf.Data = Convert.ToBase64String(bytes);
        File.WriteAllText(f, System.Text.Json.JsonSerializer.Serialize(vf));
        using var v = VaultCrypto.OpenWithPassword(f, "correct horse battery")!;
        Assert.ThrowsAny<CryptographicException>(() => v.ReadData());
    }

    [Fact]
    public void LowIterationFileIsRefused()
    {
        var f = TempFile();
        VaultCrypto.Create(f, "correct horse battery", Data("x"), Fast).Vault.Dispose();
        File.WriteAllText(f, File.ReadAllText(f).Replace("\"Iterations\": 100000", "\"Iterations\": 1000"));
        Assert.Throws<InvalidDataException>(() => VaultCrypto.OpenWithPassword(f, "correct horse battery"));
    }

    [Fact]
    public void ChangePasswordAndNewRecoveryKey()
    {
        var f = TempFile();
        var (v, oldRecovery) = VaultCrypto.Create(f, "correct horse battery", Data("keep me"), Fast);
        v.ChangePassword("a whole new passphrase");
        var newRecovery = v.NewRecoveryKey();
        v.Dispose();
        Assert.Null(VaultCrypto.OpenWithPassword(f, "correct horse battery"));
        Assert.Null(VaultCrypto.OpenWithRecovery(f, oldRecovery));
        using var a = VaultCrypto.OpenWithPassword(f, "a whole new passphrase")!;
        Assert.Equal("keep me", Encoding.UTF8.GetString(a.ReadData()));
        using var b = VaultCrypto.OpenWithRecovery(f, newRecovery)!;
        Assert.Equal("keep me", Encoding.UTF8.GetString(b.ReadData()));
    }

    [Fact]
    public void WritesKeepABackupAndTheBackupOpens()
    {
        var f = TempFile();
        using var v = VaultCrypto.Create(f, "correct horse battery", Data("one"), Fast).Vault;
        v.WriteData(Data("two"));
        Assert.True(File.Exists(f + ".bak"));
        var copy = TempFile();
        v.Backup(copy);
        using var b = VaultCrypto.OpenWithPassword(copy, "correct horse battery")!;
        Assert.Equal("two", Encoding.UTF8.GetString(b.ReadData()));
    }

    [Fact]
    public void PurposesAreSeparateAndLockedVaultRefuses()
    {
        var f = TempFile();
        var v = VaultCrypto.Create(f, "correct horse battery", Data("x"), Fast).Vault;
        var sealedNotes = v.Protect(Data("note"), "notes");
        Assert.Equal("note", Encoding.UTF8.GetString(v.Unprotect(sealedNotes, "notes")));
        Assert.ThrowsAny<CryptographicException>(() => v.Unprotect(sealedNotes, "other"));
        v.Dispose();
        Assert.False(v.IsOpen);
        Assert.Throws<InvalidOperationException>(() => v.Unprotect(sealedNotes, "notes"));
    }

    [Fact]
    public void RecoveryTextRoundTrips()
    {
        var k = RandomNumberGenerator.GetBytes(32);
        var t = VaultCrypto.RecoveryText(k);
        Assert.Equal(k, VaultCrypto.ParseRecovery(t));
        Assert.Equal(k, VaultCrypto.ParseRecovery(t.Replace("-", "").ToLowerInvariant()));
        Assert.Null(VaultCrypto.ParseRecovery(t[..^2]));
    }

    [Fact]
    public void ChromeAndEdgeCsv()
    {
        var chrome = "name,url,username,password,note\r\nexample.com,https://example.com/login,alice,\"p,a\"\"ss\",\"line1\nline2\"\r\nbank,https://bank.test/,bob,,\r\n";
        var (list, skipped) = PasswordCsv.Parse(chrome, "Chrome");
        Assert.Single(list);
        Assert.Equal(1, skipped);
        Assert.Equal("p,a\"ss", list[0].Password);
        Assert.Equal("line1\nline2", list[0].Notes);
        Assert.Equal("example.com", list[0].Host);
        var edge = "﻿name,url,username,password\nsite,https://site.test,carol,pw1\n";
        var (e, _) = PasswordCsv.Parse(edge, "Edge");
        Assert.Equal("carol", e[0].Username);
        Assert.Throws<InvalidDataException>(() => PasswordCsv.Parse("a,b\n1,2", "CSV"));
    }

    [Fact]
    public void MergeSkipsDuplicatesAndFilesIntoAFolder()
    {
        var data = new WalletData();
        var (a, _) = PasswordCsv.Parse("name,url,username,password\nx,https://x.test,u,p\ny,https://y.test,u,p\n", "Chrome");
        var r1 = PasswordCsv.Merge(data, a, 0, "Chrome");
        var (b, _) = PasswordCsv.Parse("name,url,username,password\nx,https://x.test/other,u,p\nz,https://z.test,u,p\n", "Edge");
        var r2 = PasswordCsv.Merge(data, b, 0, "Edge");
        Assert.Equal((2, 0), (r1.Added, r1.Duplicates));
        Assert.Equal((1, 1), (r2.Added, r2.Duplicates));
        Assert.Contains("Imported from Edge", data.Folders);
        Assert.Equal(3, WalletData.FromBytes(data.ToBytes()).Entries.Count);
    }

    [Fact]
    public void ShredRemovesTheFile()
    {
        var f = TempFile();
        File.WriteAllText(f, "name,url,username,password\nx,y,z,secret");
        PasswordCsv.Shred(f);
        Assert.False(File.Exists(f));
    }

    [Theory]
    [InlineData("password", 0)]
    [InlineData("12345678", 0)]
    [InlineData("abcdefgh", 0)]
    [InlineData("Tr0ub4d!", 1)]
    [InlineData("correct horse battery staple", 4)]
    public void Strength(string pw, int atLeastOrExactlyZero)
    {
        var (score, _) = PasswordStrength.Check(pw);
        if (atLeastOrExactlyZero == 0) Assert.Equal(0, score); else Assert.True(score >= atLeastOrExactlyZero, $"{pw}: {score}");
        Assert.Equal(score >= 2 && pw.Length >= 10, PasswordStrength.MasterProblem(pw) == null);
    }

    [Fact]
    public void GeneratedPasswordsAreStrongAndDifferent()
    {
        var a = PasswordStrength.Generate(20); var b = PasswordStrength.Generate(20);
        Assert.NotEqual(a, b);
        Assert.Equal(20, a.Length);
        Assert.True(PasswordStrength.Check(a).Score >= 3);
    }

    [Fact]
    public void GuardWaitsAfterFiveFailures()
    {
        var g = new UnlockGuard(); var now = new DateTime(2026, 12, 6, 10, 0, 0);
        for (var i = 0; i < 4; i++) g.Failed(now);
        Assert.Equal(TimeSpan.Zero, g.Wait(now));
        g.Failed(now);
        Assert.Equal(TimeSpan.FromSeconds(30), g.Wait(now));
        g.Failed(now);
        Assert.Equal(TimeSpan.FromSeconds(60), g.Wait(now));
        for (var i = 0; i < 10; i++) g.Failed(now);
        Assert.Equal(TimeSpan.FromSeconds(900), g.Wait(now));
        g.Succeeded();
        Assert.Equal(TimeSpan.Zero, g.Wait(now));
    }
}
