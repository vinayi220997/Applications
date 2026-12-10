using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Material.Icons;

namespace Ledge.Ext.Wallet;

/// <summary>Settings › Extensions › Password Wallet settings.</summary>
static class WalletSettingsPage
{
    public static Control Build(WalletExtension w)
    {
        var s = w.Settings;
        NumericUpDown Num(string name, int v, int min, int max, Action<int> set)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, Value = v, FormatString = "0", Width = 130 };
            AutomationProperties.SetName(n, name);
            n.ValueChanged += (_, _) => { if (n.Value is { } x) { set((int)x); s.Normalize(); w.Ctx.SaveData("settings", s); } };
            return n;
        }
        Control Line(string a, Control c, string b) => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = a, VerticalAlignment = VerticalAlignment.Center }, c, new TextBlock { Text = b, VerticalAlignment = VerticalAlignment.Center } } };
        var winLock = new CheckBox { Content = "Lock when Windows locks, the user signs out or the PC sleeps", IsChecked = s.LockWhenWindowsLocks };
        winLock.IsCheckedChanged += (_, _) => { s.LockWhenWindowsLocks = winLock.IsChecked == true; w.Ctx.SaveData("settings", s); };
        var status = W.Caption("");
        AutomationProperties.SetName(status, "Wallet settings status");

        // the actions below need the wallet unlocked
        var (oldRow, oldPw) = W.Secret("Current master password");
        var (newRow, newPw) = W.Secret("New master password");
        var change = W.Btn("Change master password", async () =>
        {
            if (!w.IsUnlocked) { status.Text = "Unlock the wallet first."; return; }
            var err = await w.UnlockAsync(oldPw.Text ?? "");
            if (err != null) { status.Text = err; return; }
            try { var p = newPw.Text ?? ""; await Task.Run(() => w.ChangePassword(p)); status.Text = "The master password was changed."; oldPw.Text = newPw.Text = ""; }
            catch (Exception ex) { status.Text = ex.Message; }
        }, MaterialIconKind.FormTextboxPassword);
        var recovery = W.Btn("Make a new recovery key", async () =>
        {
            if (!w.IsUnlocked) { status.Text = "Unlock the wallet first."; return; }
            if (!await w.ConfirmIdentityAsync("Making a new recovery key stops the old one from working.")) { status.Text = "Not confirmed."; return; }
            var key = w.NewRecoveryKey();
            var f = await w.Ctx.PickSaveFileAsync("Save the new recovery key", "Ledge wallet recovery key.txt", "Text", "*.txt");
            if (f != null) { await File.WriteAllTextAsync(f, "Ledge Password Wallet recovery key\r\n\r\n" + key + "\r\n"); status.Text = "New recovery key saved to " + f + ". The old one no longer works."; }
            else { await w.CopySecret(key); status.Text = "New recovery key copied (cleared from the clipboard soon). Store it now: the old one no longer works."; }
        }, MaterialIconKind.KeyChange);
        var backup = W.Btn("Back up the wallet…", async () =>
        {
            if (!w.IsUnlocked) { status.Text = "Unlock the wallet first."; return; }
            var f = await w.Ctx.PickSaveFileAsync("Back up the Password Wallet", $"Ledge wallet backup {DateTime.Now:yyyy-MM-dd}.vault", "Ledge wallet backup", "*.vault");
            if (f == null) return;
            try { w.Backup(f); status.Text = "Backed up to " + f + ". The backup stays encrypted: it opens with the same master password or recovery key."; }
            catch (Exception ex) { status.Text = "Backup failed: " + ex.Message; }
        }, MaterialIconKind.ContentSaveOutline, name: "Back up wallet");
        var (restRow, restPw) = W.Secret("Backup password or recovery key");
        var restore = W.Btn("Restore from a backup…", async () =>
        {
            if (!w.IsUnlocked) { status.Text = "Unlock the wallet first."; return; }
            var f = await w.Ctx.PickFileAsync("Choose a wallet backup", "Ledge wallet backup", "*.vault", "*.bak");
            if (f == null) return;
            try { status.Text = await w.RestoreFromAsync(f, restPw.Text ?? ""); restPw.Text = ""; }
            catch (Exception ex) { status.Text = "Restore failed: " + ex.Message; }
        }, MaterialIconKind.BackupRestore, name: "Restore wallet backup");
        var deleteArmed = false;
        var delete = W.Btn("Delete the wallet", () => { }, MaterialIconKind.DeleteForeverOutline, name: "Delete wallet");
        delete.Click += async (_, _) =>
        {
            if (!w.IsSetUp) { status.Text = "There's no wallet."; return; }
            if (!deleteArmed) { deleteArmed = true; delete.Content = "Click again: every saved password is erased"; return; }
            if (!await w.ConfirmIdentityAsync("Deleting the wallet erases every saved password on this PC. Backups you saved elsewhere are kept.")) { status.Text = "Not confirmed."; return; }
            w.DeleteWallet(); status.Text = "The wallet was deleted."; deleteArmed = false; delete.Content = "Delete the wallet";
        };

        return W.Col(8,
            W.Text("Locking", 14, true),
            Line("Lock after", Num("Lock after idle minutes", s.LockAfterIdleMinutes, 1, 120, v => s.LockAfterIdleMinutes = v), "minutes with no keyboard or mouse use"),
            Line("and after", Num("Lock after unused minutes", s.LockAfterUnusedMinutes, 1, 480, v => s.LockAfterUnusedMinutes = v), "minutes without using the wallet"),
            winLock,
            Line("Clear copied passwords after", Num("Clear clipboard seconds", s.ClearClipboardSeconds, 5, 300, v => s.ClearClipboardSeconds = v), "seconds"),
            W.Caption("Copied passwords are kept out of Ledge's clipboard history, Windows clipboard history (Win+V) and cloud clipboard."),
            W.Text("Master password and recovery", 14, true),
            W.Labeled("Current master password", oldRow), W.Labeled("New master password", newRow), W.Meter(newPw),
            W.Wrap(change, recovery),
            W.Text("Backup", 14, true),
            W.Wrap(backup),
            W.Labeled("To restore, enter the backup's master password or recovery key", restRow), W.Wrap(restore, delete),
            status,
            W.Text("How it's protected", 14, true),
            W.Caption("One encrypted file in this extension's data folder (wallet.vault, plus wallet.vault.bak with the previous version). " +
                      "AES-256-GCM encryption, the key made from your master password with PBKDF2-SHA256 (600,000 rounds); a recovery key can open it too. " +
                      "Nothing is sent over the internet, written to logs or to temporary files. The Passwords panel is hidden from screenshots and screen sharing. " +
                      "Limits: while the wallet is unlocked its entries are in Ledge's memory, so malware already running as you could read them; Windows can't prevent that for any app."));
    }
}
