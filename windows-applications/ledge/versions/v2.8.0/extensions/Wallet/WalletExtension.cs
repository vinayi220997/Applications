using Avalonia.Threading;
using Ledge.Sdk;

namespace Ledge.Ext.Wallet;

public sealed class WalletSettings
{
    /// <summary>Lock after this many minutes without keyboard or mouse use anywhere on the PC.</summary>
    public int LockAfterIdleMinutes { get; set; } = 5;
    /// <summary>Lock after this many minutes without using the wallet (or Secure Notes), even while the PC is in use.</summary>
    public int LockAfterUnusedMinutes { get; set; } = 15;
    public bool LockWhenWindowsLocks { get; set; } = true;
    public int ClearClipboardSeconds { get; set; } = 30;

    public void Normalize()
    {
        LockAfterIdleMinutes = Math.Clamp(LockAfterIdleMinutes, 1, 120);
        LockAfterUnusedMinutes = Math.Clamp(LockAfterUnusedMinutes, 1, 480);
        ClearClipboardSeconds = Math.Clamp(ClearClipboardSeconds, 5, 300);
    }
}

/// <summary>
/// The Password Wallet: one encrypted file (wallet.vault) in the extension's data folder. While locked, Ledge holds
/// nothing readable; unlocking decrypts the entries into memory until it locks again (button, idle time, Windows lock,
/// sleep, or turning the extension off).
/// </summary>
public sealed class WalletExtension : ILedgeExtension, ISecretVault
{
    internal IExtensionContext Ctx = null!;
    internal WalletSettings Settings = new();
    internal UnlockGuard Guard = new();
    Vault? _vault;
    internal WalletData? Data;
    DateTime _lastUse = DateTime.Now;
    public static WalletExtension? Instance { get; private set; }

    public event Action? Locked;
    public event Action? Unlocked;
    /// <summary>Anything changed: lock state or entries.</summary>
    internal event Action? Changed;

    internal string VaultPath => Path.Combine(Ctx.DataFolder, "wallet.vault");
    public bool IsSetUp => File.Exists(VaultPath);
    public bool IsUnlocked => _vault?.IsOpen == true && Data != null;

    public void Start(IExtensionContext context)
    {
        Ctx = context; Instance = this;
        Settings = Ctx.LoadData<WalletSettings>("settings"); Settings.Normalize();
        Guard = Ctx.LoadData<UnlockGuard>("guard");
        Ctx.AddTool(new WalletTool(this));
        Ctx.AddSettingsPage(() => WalletSettingsPage.Build(this));
        Ctx.ProvideService<ISecretVault>(this);
        Ctx.Tick += OnTick;
        Ctx.SessionLocked += () => { if (Settings.LockWhenWindowsLocks) Lock("Windows locked"); };
    }

    public void Stop() => Lock("Ledge closed or the wallet was turned off");

    void OnTick()
    {
        if (!IsUnlocked) return;
        var idle = Ctx.IdleSeconds;
        if (idle >= Settings.LockAfterIdleMinutes * 60) Lock($"no activity for {Settings.LockAfterIdleMinutes} min");
        else if ((DateTime.Now - _lastUse).TotalMinutes >= Settings.LockAfterUnusedMinutes) Lock($"not used for {Settings.LockAfterUnusedMinutes} min");
    }

    public void Touch() => _lastUse = DateTime.Now;
    internal string? LastLockReason { get; private set; }

    /// <summary>Forgets the key and the decrypted entries.</summary>
    public void Lock(string reason = "locked")
    {
        if (_vault == null && Data == null) return;
        _vault?.Dispose();
        _vault = null;
        Data = null;
        LastLockReason = reason;
        Ctx.Log("wallet locked: " + reason);
        Locked?.Invoke();
        Changed?.Invoke();
        Ctx.RefreshBar();
    }

    // ---------------------------------------------------------------- set up and unlock

    /// <summary>Creates the wallet. Returns the recovery key text to show once.</summary>
    internal string Create(string password)
    {
        if (IsSetUp) throw new InvalidOperationException("A wallet already exists.");
        if (PasswordStrength.MasterProblem(password) is { } p) throw new ArgumentException(p);
        var (v, recovery) = VaultCrypto.Create(VaultPath, password, new WalletData().ToBytes());
        _vault = v; Data = new WalletData();
        Opened();
        return recovery;
    }

    internal TimeSpan Wait => Guard.Wait(DateTime.UtcNow);

    /// <summary>Tries the master password (slow on purpose: PBKDF2). Null on success, else why not.</summary>
    internal async Task<string?> UnlockAsync(string password, bool recovery = false)
    {
        if (Wait > TimeSpan.Zero) return $"Too many wrong tries. Wait {Math.Ceiling(Wait.TotalSeconds)} s.";
        if (!IsSetUp) return "There's no wallet yet.";
        Vault? v;
        try { v = await Task.Run(() => recovery ? VaultCrypto.OpenWithRecovery(VaultPath, password) : VaultCrypto.OpenWithPassword(VaultPath, password)); }
        catch (Exception ex) { return "The wallet file couldn't be read: " + ex.Message; }
        if (v == null)
        {
            Guard.Failed(DateTime.UtcNow); Ctx.SaveData("guard", Guard);
            return Wait > TimeSpan.Zero ? $"Wrong {(recovery ? "recovery key" : "password")}. Too many tries: wait {Math.Ceiling(Wait.TotalSeconds)} s." : $"Wrong {(recovery ? "recovery key" : "password")}.";
        }
        if (IsUnlocked)
        {
            // already open (asked again to confirm it's you): the password was right, keep the open copy
            v.Dispose();
            Guard.Succeeded(); Ctx.SaveData("guard", Guard);
            Touch();
            return null;
        }
        try { Data = WalletData.FromBytes(v.ReadData()); }
        catch (Exception) { v.Dispose(); return "The wallet file is damaged or was changed. Restore a backup (wallet.vault.bak is the previous version)."; }
        _vault = v;
        Guard.Succeeded(); Ctx.SaveData("guard", Guard);
        Opened();
        return null;
    }

    void Opened()
    {
        _lastUse = DateTime.Now; LastLockReason = null;
        Unlocked?.Invoke();
        Changed?.Invoke();
        Ctx.RefreshBar();
    }

    /// <summary>Encrypts and writes the entries now.</summary>
    internal void Save()
    {
        if (_vault == null || Data == null) throw new InvalidOperationException("The wallet is locked.");
        _vault.WriteData(Data.ToBytes());
        Touch();
        Changed?.Invoke();
    }

    internal void ChangePassword(string pw)
    {
        if (PasswordStrength.MasterProblem(pw) is { } p) throw new ArgumentException(p);
        (_vault ?? throw new InvalidOperationException("Unlock first.")).ChangePassword(pw);
    }

    internal string NewRecoveryKey() => (_vault ?? throw new InvalidOperationException("Unlock first.")).NewRecoveryKey();
    internal void Backup(string to) => (_vault ?? throw new InvalidOperationException("Unlock first.")).Backup(to);

    /// <summary>Adds the entries of another wallet file (a backup) that this one doesn't have.</summary>
    internal async Task<string> RestoreFromAsync(string file, string passwordOrRecovery)
    {
        var other = await Task.Run(() => VaultCrypto.OpenWithPassword(file, passwordOrRecovery) ?? VaultCrypto.OpenWithRecovery(file, passwordOrRecovery));
        if (other == null) return "That password or recovery key doesn't open this backup.";
        using (other)
        {
            var d = WalletData.FromBytes(other.ReadData());
            var r = PasswordCsv.Merge(Data!, d.Entries.Select(e => { e.Folder = e.Folder.Length > 0 ? e.Folder : "Restored"; return e; }).ToList(), 0, "backup");
            foreach (var f in d.Folders.Where(f => !Data!.Folders.Contains(f))) Data!.Folders.Add(f);
            Save();
            return $"Restored {r.Added} entr{(r.Added == 1 ? "y" : "ies")} ({r.Duplicates} already here).";
        }
    }

    /// <summary>Removes the wallet file (and its .bak) for good.</summary>
    internal void DeleteWallet()
    {
        Lock("wallet deleted");
        foreach (var f in new[] { VaultPath, VaultPath + ".bak", VaultPath + ".new" }) if (File.Exists(f)) File.Delete(f);
        Changed?.Invoke();
    }

    internal Task CopySecret(string text) { Touch(); return Ctx.CopySecretAsync(text, Settings.ClearClipboardSeconds); }

    // ---------------------------------------------------------------- ISecretVault for other extensions

    public void RequestUnlock() => Ctx.ShowTool("wallet");

    public async Task<bool> ConfirmIdentityAsync(string reason)
    {
        if (!IsSetUp) { RequestUnlock(); return false; }
        var pw = await ConfirmWindow.AskAsync(this, reason);
        if (pw == null) return false;
        var err = await UnlockAsync(pw);
        return err == null;
    }

    public byte[] Protect(byte[] plain, string purpose)
    {
        if (purpose.Length == 0 || purpose == "wallet") throw new ArgumentException("Use your own purpose name.");
        Touch();
        return (_vault ?? throw new InvalidOperationException("The wallet is locked.")).Protect(plain, purpose);
    }

    public byte[] Unprotect(byte[] sealedData, string purpose)
    {
        if (purpose.Length == 0 || purpose == "wallet") throw new ArgumentException("Use your own purpose name.");
        Touch();
        return (_vault ?? throw new InvalidOperationException("The wallet is locked.")).Unprotect(sealedData, purpose);
    }
}
