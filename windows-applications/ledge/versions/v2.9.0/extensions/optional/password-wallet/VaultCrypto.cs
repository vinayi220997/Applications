using Ledge.Sdk;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ledge.Ext.Wallet;

// =====================================================================================================
//  The wallet's encryption. Only standard .NET primitives, no home-made cryptography:
//   - a random 256-bit data key encrypts everything (AES-256-GCM: confidentiality and tamper detection);
//   - the data key is stored twice, each copy encrypted (AES-256-GCM) with a key-encryption key:
//       * from the master password: PBKDF2-HMAC-SHA256, 600,000 iterations, 128-bit random salt (OWASP 2023);
//       * from the recovery key (256 random bits shown to the user once): HKDF-SHA256;
//   - every encryption uses a fresh 96-bit random nonce and binds what the data is (associated data), so pieces
//     can't be swapped between files or fields;
//   - other extensions (Secure Notes) get AES-256-GCM with a key derived per purpose (HKDF) and never see the data key.
//  Changing the master password re-wraps the data key; nothing else is re-encrypted.
// =====================================================================================================

/// <summary>The vault file as stored (JSON). Everything sensitive in it is encrypted.</summary>
public sealed class VaultFile
{
    public string Kind { get; set; } = "ledge-wallet";
    public int Format { get; set; } = 1;
    public string Kdf { get; set; } = "PBKDF2-HMAC-SHA256";
    public int Iterations { get; set; } = VaultCrypto.Iterations;
    public string Salt { get; set; } = "";
    /// <summary>The data key, encrypted with the password key (nonce | ciphertext | tag, base64).</summary>
    public string PasswordWrap { get; set; } = "";
    /// <summary>The data key, encrypted with the recovery key.</summary>
    public string RecoveryWrap { get; set; } = "";
    /// <summary>The wallet's content, encrypted with the data key.</summary>
    public string Data { get; set; } = "";
    /// <summary>Security questions that can open the wallet (2.9), or null.</summary>
    public QuestionLock? Questions { get; set; }
    /// <summary>The master password, encrypted with the wallet's key, kept only while security questions are on (so a
    /// forgotten password can be shown after recovering with the questions).</summary>
    public string MasterCopy { get; set; } = "";
    public DateTime Created { get; set; }
    public DateTime Modified { get; set; }
}

public static class VaultCrypto
{
    public const int Iterations = 600_000;
    public const int MinIterations = 100_000;
    const int NonceSize = 12, TagSize = 16, KeySize = 32;
    static readonly byte[] AadPassword = Encoding.UTF8.GetBytes("ledge-wallet/v1/password-wrap");
    static readonly byte[] AadRecovery = Encoding.UTF8.GetBytes("ledge-wallet/v1/recovery-wrap");
    static readonly byte[] AadData = Encoding.UTF8.GetBytes("ledge-wallet/v1/data");

    public static byte[] Seal(byte[] key, byte[] plain, byte[] aad)
    {
        var output = new byte[NonceSize + plain.Length + TagSize];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(nonce, plain, output.AsSpan(NonceSize, plain.Length), output.AsSpan(NonceSize + plain.Length, TagSize), aad);
        return output;
    }

    /// <summary>Throws CryptographicException when the key is wrong or anything was changed.</summary>
    public static byte[] Open(byte[] key, byte[] sealedData, byte[] aad)
    {
        if (sealedData.Length < NonceSize + TagSize) throw new CryptographicException("The data is damaged.");
        var plain = new byte[sealedData.Length - NonceSize - TagSize];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Decrypt(sealedData.AsSpan(0, NonceSize), sealedData.AsSpan(NonceSize, plain.Length), sealedData.AsSpan(NonceSize + plain.Length, TagSize), plain, aad);
        return plain;
    }

    public static byte[] PasswordKey(string password, byte[] salt, int iterations)
    {
        var pw = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));
        try { return Rfc2898DeriveBytes.Pbkdf2(pw, salt, iterations, HashAlgorithmName.SHA256, KeySize); }
        finally { CryptographicOperations.ZeroMemory(pw); }
    }

    public static byte[] RecoveryKeyKey(byte[] recovery, byte[] salt) => HKDF.DeriveKey(HashAlgorithmName.SHA256, recovery, KeySize, salt, Encoding.UTF8.GetBytes("ledge-wallet/v1/recovery"));

    public static byte[] PurposeKey(byte[] dataKey, string purpose) => HKDF.DeriveKey(HashAlgorithmName.SHA256, dataKey, KeySize, null, Encoding.UTF8.GetBytes("ledge-vault/v1/purpose/" + purpose));

    // ---------------------------------------------------------------- recovery key text: 52 base32 characters in groups of 4

    const string B32 = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no I, O, 0, 1: easy to copy by hand

    public static string RecoveryText(byte[] key)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in key)
        {
            buffer = (buffer << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(B32[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(B32[(buffer << (5 - bits)) & 31]);
        var s = sb.ToString();
        return string.Join("-", Enumerable.Range(0, (s.Length + 3) / 4).Select(i => s.Substring(i * 4, Math.Min(4, s.Length - i * 4))));
    }

    public static byte[]? ParseRecovery(string text)
    {
        var s = new string((text ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray()).Replace('O', '0').Replace('I', '1');
        if (s.Length != 52) return null;
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in s)
        {
            var v = B32.IndexOf(c);
            if (v < 0) return null;
            buffer = (buffer << 5) | v; bits += 5;
            if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; }
        }
        return bytes.Count == 32 ? bytes.ToArray() : null;
    }

    // ---------------------------------------------------------------- the vault

    /// <summary>A new vault: returns the open vault and the recovery key text (shown once).</summary>
    public static (Vault Vault, string Recovery) Create(string path, string password, byte[] initialData, int iterations = Iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var dataKey = RandomNumberGenerator.GetBytes(KeySize);
        var recovery = RandomNumberGenerator.GetBytes(KeySize);
        var pk = PasswordKey(password, salt, iterations);
        var rk = RecoveryKeyKey(recovery, salt);
        var now = DateTime.UtcNow;
        var file = new VaultFile
        {
            Iterations = iterations, Salt = Convert.ToBase64String(salt),
            PasswordWrap = Convert.ToBase64String(Seal(pk, dataKey, AadPassword)),
            RecoveryWrap = Convert.ToBase64String(Seal(rk, dataKey, AadRecovery)),
            Data = Convert.ToBase64String(Seal(dataKey, initialData, AadData)),
            Created = now, Modified = now,
        };
        CryptographicOperations.ZeroMemory(pk); CryptographicOperations.ZeroMemory(rk);
        var text = RecoveryText(recovery);
        CryptographicOperations.ZeroMemory(recovery);
        Vault.WriteFile(path, file);
        return (new Vault(path, file, dataKey), text);
    }

    public static VaultFile Read(string path)
    {
        var f = JsonSerializer.Deserialize<VaultFile>(File.ReadAllText(path)) ?? throw new InvalidDataException("The wallet file is empty.");
        if (f.Kind != "ledge-wallet" || f.Format != 1) throw new InvalidDataException("This isn't a Ledge wallet (or it's from a newer Ledge).");
        if (f.Iterations < MinIterations) throw new InvalidDataException("The wallet file has unsafe settings and wasn't opened.");
        return f;
    }

    /// <summary>Opens with the master password; null when it's wrong.</summary>
    public static Vault? OpenWithPassword(string path, string password)
    {
        var f = Read(path);
        var pk = PasswordKey(password, Convert.FromBase64String(f.Salt), f.Iterations);
        try { return new Vault(path, f, Open(pk, Convert.FromBase64String(f.PasswordWrap), AadPassword)); }
        catch (CryptographicException) { return null; }
        finally { CryptographicOperations.ZeroMemory(pk); }
    }

    /// <summary>Opens with the recovery key; null when it's wrong.</summary>
    public static Vault? OpenWithRecovery(string path, string recoveryText)
    {
        var r = ParseRecovery(recoveryText);
        if (r == null) return null;
        var f = Read(path);
        var rk = RecoveryKeyKey(r, Convert.FromBase64String(f.Salt));
        try { return new Vault(path, f, Open(rk, Convert.FromBase64String(f.RecoveryWrap), AadRecovery)); }
        catch (CryptographicException) { return null; }
        finally { CryptographicOperations.ZeroMemory(rk); CryptographicOperations.ZeroMemory(r); }
    }

    internal static byte[] DataAad => AadData;
    internal static byte[] PasswordAad => AadPassword;
    internal static byte[] RecoveryAad => AadRecovery;

    /// <summary>Opens the wallet with its data key (from the security questions). Null if the key is wrong.</summary>
    public static Vault? OpenWithKey(string path, byte[] key)
    {
        var f = Read(path);
        try { Open(key, Convert.FromBase64String(f.Data), DataAad); }
        catch (CryptographicException) { return null; }
        return new Vault(path, f, key.ToArray());
    }
}

/// <summary>An unlocked vault. <see cref="Dispose"/> (lock) wipes the data key from memory.</summary>
public sealed class Vault : IDisposable
{
    readonly string _path;
    VaultFile _file;
    byte[]? _key;

    internal Vault(string path, VaultFile file, byte[] key) { _path = path; _file = file; _key = key; }

    public bool IsOpen => _key != null;
    public string Path => _path;
    byte[] Key => _key ?? throw new InvalidOperationException("The wallet is locked.");

    public byte[] ReadData() => VaultCrypto.Open(Key, Convert.FromBase64String(_file.Data), VaultCrypto.DataAad);

    /// <summary>Encrypts and saves. The previous file is kept as .bak; the new one is written beside it and swapped in.</summary>
    public void WriteData(byte[] plain)
    {
        _file.Data = Convert.ToBase64String(VaultCrypto.Seal(Key, plain, VaultCrypto.DataAad));
        _file.Modified = DateTime.UtcNow;
        WriteFile(_path, _file);
    }

    public bool HasQuestions => _file.Questions != null;
    public QuestionLock? Questions => _file.Questions;

    /// <summary>Turns on security questions: they open the wallet's key, and the master password is kept encrypted.</summary>
    public void SetQuestions(IReadOnlyList<string> questions, IReadOnlyList<string> answers, int needed, int delayHours, string masterPassword)
    {
        _file.Questions = SecurityQuestions.Create(questions, answers, needed, delayHours, Key);
        _file.MasterCopy = Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(masterPassword), "master-copy"));
        _file.Modified = DateTime.UtcNow;
        WriteFile(_path, _file);
    }

    public void RemoveQuestions()
    {
        _file.Questions = null; _file.MasterCopy = "";
        _file.Modified = DateTime.UtcNow;
        WriteFile(_path, _file);
    }

    /// <summary>The kept copy of the master password (only while security questions are on).</summary>
    public string? MasterPassword() => _file.MasterCopy.Length == 0 ? null : Encoding.UTF8.GetString(Unprotect(Convert.FromBase64String(_file.MasterCopy), "master-copy"));

    public void ChangePassword(string newPassword)
    {
        if (_file.Questions != null) _file.MasterCopy = Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(newPassword), "master-copy"));
        var salt = Convert.FromBase64String(_file.Salt);
        var pk = VaultCrypto.PasswordKey(newPassword, salt, VaultCrypto.Iterations);
        _file.Iterations = VaultCrypto.Iterations;
        _file.PasswordWrap = Convert.ToBase64String(VaultCrypto.Seal(pk, Key, VaultCrypto.PasswordAad));
        CryptographicOperations.ZeroMemory(pk);
        _file.Modified = DateTime.UtcNow;
        WriteFile(_path, _file);
    }

    /// <summary>Makes a new recovery key (the old one stops working). Returns its text.</summary>
    public string NewRecoveryKey()
    {
        var r = RandomNumberGenerator.GetBytes(32);
        var rk = VaultCrypto.RecoveryKeyKey(r, Convert.FromBase64String(_file.Salt));
        _file.RecoveryWrap = Convert.ToBase64String(VaultCrypto.Seal(rk, Key, VaultCrypto.RecoveryAad));
        var text = VaultCrypto.RecoveryText(r);
        CryptographicOperations.ZeroMemory(r); CryptographicOperations.ZeroMemory(rk);
        WriteFile(_path, _file);
        return text;
    }

    public byte[] Protect(byte[] plain, string purpose)
    {
        var k = VaultCrypto.PurposeKey(Key, purpose);
        try { return VaultCrypto.Seal(k, plain, Encoding.UTF8.GetBytes("ledge-vault/v1/" + purpose)); } finally { CryptographicOperations.ZeroMemory(k); }
    }

    public byte[] Unprotect(byte[] sealedData, string purpose)
    {
        var k = VaultCrypto.PurposeKey(Key, purpose);
        try { return VaultCrypto.Open(k, sealedData, Encoding.UTF8.GetBytes("ledge-vault/v1/" + purpose)); } finally { CryptographicOperations.ZeroMemory(k); }
    }

    /// <summary>Copies the encrypted file (a backup opens with the same master password or recovery key).</summary>
    public void Backup(string to) => File.Copy(_path, to, overwrite: true);

    public void Dispose()
    {
        if (_key != null) CryptographicOperations.ZeroMemory(_key);
        _key = null;
    }

    internal static void WriteFile(string path, VaultFile f)
    {
        var dir = System.IO.Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var tmp = path + ".new";
        using (var s = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            JsonSerializer.Serialize(s, f, new JsonSerializerOptions { WriteIndented = true });
        if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
        else File.Move(tmp, path);
    }
}
