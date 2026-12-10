using Ledge.Sdk;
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

        // ---- security questions (2.9)
        var qStatus = W.Caption("");
        var picks = new List<ComboBox>();
        var custom = W.Field("Your own question", watermark: "Write your own question");
        var answers = new List<TextBox>();
        var qCol = W.Col(6);
        var current = w.Questions;
        for (var i = 0; i < 2; i++)
        {
            var cb = new ComboBox { ItemsSource = SecurityQuestions.Suggested, SelectedIndex = i, MinWidth = 300 };
            if (current != null && i < current.Questions.Count && Array.IndexOf(SecurityQuestions.Suggested, current.Questions[i]) is var ix && ix >= 0) cb.SelectedIndex = ix;
            AutomationProperties.SetName(cb, "Security question " + (i + 1));
            picks.Add(cb);
            var (row, box) = W.Secret("Security answer " + (i + 1));
            answers.Add(box);
            qCol.Children.Add(W.Labeled("Question " + (i + 1), cb)); qCol.Children.Add(W.Labeled("Answer", row));
        }
        if (current != null && current.Questions.Count >= 3) custom.Text = current.Questions[2];
        var (cRow, cBox) = W.Secret("Security answer 3");
        answers.Add(cBox);
        qCol.Children.Add(W.Labeled("Question 3 (your own)", custom)); qCol.Children.Add(W.Labeled("Answer", cRow));
        var needed = new ComboBox { ItemsSource = new[] { "All 3 answers (safest)", "Any 2 answers", "Any 1 answer (easiest, least safe)" }, SelectedIndex = current == null ? 0 : 3 - Math.Clamp(current.Needed, 1, 3) };
        AutomationProperties.SetName(needed, "Answers needed");
        var delay = Num("Waiting period hours", current?.DelayHours ?? 24, SecurityQuestions.MinDelayHours, SecurityQuestions.MaxDelayHours, _ => { });
        var (qmRow, qmPw) = W.Secret("Master password for security questions");
        var saveQ = W.Btn(current == null ? "Turn on security questions" : "Save security questions", async () =>
        {
            if (!w.IsUnlocked) { qStatus.Text = "Unlock the wallet first."; return; }
            var qs = picks.Select(p => (string)p.SelectedItem!).Append((custom.Text ?? "").Trim()).ToList();
            var ans = answers.Select(a => a.Text ?? "").ToList();
            var n = 3 - needed.SelectedIndex;
            if (SecurityQuestions.Problem(qs, ans, n) is { } p) { qStatus.Text = p; return; }
            qStatus.Text = "Saving…";
            try
            {
                var hours = (int)(delay.Value ?? 24); var mp = qmPw.Text ?? "";
                await Task.Run(() => w.SetQuestions(qs, ans, n, hours, mp));
                foreach (var a in answers) a.Text = ""; qmPw.Text = "";
                qStatus.Text = $"Security questions are on: {n} right answer{(n == 1 ? "" : "s")} and a {hours}-hour waiting period open the wallet and show your master password.";
            }
            catch (Exception ex) { qStatus.Text = ex.Message; }
        }, MaterialIconKind.ShieldAccountOutline, name: "Save security questions");
        var removeQ = W.Btn("Turn off security questions", () =>
        {
            if (!w.IsUnlocked) { qStatus.Text = "Unlock the wallet first."; return; }
            w.RemoveQuestions(); qStatus.Text = "Security questions are off; the kept copy of the master password was erased.";
        }, MaterialIconKind.ShieldOffOutline, name: "Turn off security questions");
        AutomationProperties.SetName(qStatus, "Security questions status");

        return W.Col(8,
            W.Text("Security questions", 14, true),
            W.Caption((current == null ? "Off. " : $"On: {current.Needed} of {current.Questions.Count} answers, {current.DelayHours}-hour waiting period. ") +
                      "Security questions are another way back in if you forget the master password: answer them, wait the waiting period, answer again, " +
                      "and the wallet opens and shows your master password. Answers are never stored."),
            W.Caption("Warning: answers are easier to guess than a strong password (people can find where you went to school). " +
                      "Choose answers only you know. Ledge keeps an encrypted copy of your master password for this; if you use that " +
                      "password anywhere else, change it there or here."),
            qCol,
            W.Labeled("Answers needed to recover", needed),
            Line("Waiting period", delay, "hours (3 to 48)"),
            W.Labeled("Your master password (to confirm)", qmRow),
            W.Wrap(saveQ, removeQ), qStatus,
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
