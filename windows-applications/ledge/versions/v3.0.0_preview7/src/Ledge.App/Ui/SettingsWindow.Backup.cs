using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.Core;
using Ledge.Sdk;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings › Backup &amp; sync (2.9): backup points (.ledgebackup), restore, Google Drive.</summary>
public sealed partial class SettingsWindow
{
    static readonly HttpClient DriveHttp = new() { Timeout = TimeSpan.FromMinutes(10) };

    internal static GoogleDrive Drive()
    {
        var s = AppHost.Settings;
        var secret = s.GoogleClientSecretProtected.Length > 0 ? AppHost.Platform.Unprotect(s.GoogleClientSecretProtected) : "";
        var refresh = s.GoogleRefreshTokenProtected.Length > 0 ? AppHost.Platform.Unprotect(s.GoogleRefreshTokenProtected) : null;
        return new GoogleDrive(DriveHttp, s.GoogleClientId, secret, string.IsNullOrEmpty(refresh) ? null : refresh);
    }

    /// <summary>Restarts Ledge (the new copy waits for this one to close).</summary>
    internal static void RestartLedge()
    {
        try
        {
            var exe = Environment.ProcessPath!;
            var args = new List<string>();
            if (exe.EndsWith("dotnet", StringComparison.OrdinalIgnoreCase) || exe.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
                args.Add(typeof(App).Assembly.Location);
            args.Add("--wait-for"); args.Add(Environment.ProcessId.ToString());
            if (Environment.GetEnvironmentVariable("LEDGE_DATA_DIR") is { Length: > 0 } d) { args.Add("--data"); args.Add(d); }
            var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            System.Diagnostics.Process.Start(psi);
        }
        catch (Exception ex) { Log.Error("restart", ex); }
        App.Exit();
    }

    /// <summary>Question pickers: 2 from the list and 1 of the user's own (shared by backups).</summary>
    sealed class QuestionForm
    {
        public readonly List<ComboBox> Picks = new();
        public readonly TextBox Custom = new() { Watermark = "Write your own question", Width = 320 };
        public readonly List<TextBox> Answers = new();
        public readonly ComboBox Needed = new() { ItemsSource = new[] { "All 3 answers (safest)", "Any 2 answers", "Any 1 answer (easiest, least safe)" }, SelectedIndex = 0 };
        public readonly NumericUpDown Delay = new() { Minimum = SecurityQuestions.MinDelayHours, Maximum = SecurityQuestions.MaxDelayHours, Value = 24, FormatString = "0", Width = 130 };
        public readonly StackPanel View = new() { Spacing = 6 };

        public QuestionForm(string prefix)
        {
            for (var i = 0; i < 2; i++)
            {
                var cb = new ComboBox { ItemsSource = SecurityQuestions.Suggested, SelectedIndex = i, MinWidth = 320 };
                AutomationProperties.SetName(cb, $"{prefix} question {i + 1}");
                Picks.Add(cb);
                var a = Secret($"{prefix} answer {i + 1}");
                Answers.Add(a);
                View.Children.Add(Labeled($"Question {i + 1}", cb)); View.Children.Add(Labeled("Answer", a));
            }
            AutomationProperties.SetName(Custom, $"{prefix} question 3");
            var c = Secret($"{prefix} answer 3");
            Answers.Add(c);
            View.Children.Add(Labeled("Question 3 (your own)", Custom)); View.Children.Add(Labeled("Answer", c));
            AutomationProperties.SetName(Needed, $"{prefix} answers needed");
            AutomationProperties.SetName(Delay, $"{prefix} waiting period hours");
            View.Children.Add(Labeled("Answers needed to open it", Needed));
            View.Children.Add(Labeled("Waiting period before it opens with the questions (3 to 48 hours)", Delay));
        }

        public List<string> Questions => Picks.Select(p => (string)p.SelectedItem!).Append((Custom.Text ?? "").Trim()).ToList();
        public List<string> AnswerTexts => Answers.Select(a => a.Text ?? "").ToList();
        public int NeededCount => 3 - Needed.SelectedIndex;
        public int Hours => (int)(Delay.Value ?? 24);
        public void Clear() { foreach (var a in Answers) a.Text = ""; }
    }

    static TextBox Secret(string name) { var t = new TextBox { PasswordChar = '•', Width = 320 }; AutomationProperties.SetName(t, name); return t; }
    static Control Labeled(string label, Control c) => new StackPanel { Spacing = 2, Children = { new TextBlock { Text = label, FontSize = Ty.X(12), Opacity = 0.8 }, c } };

    /// <summary>The last backup chosen for restoring (file path), kept while the page is open.</summary>
    string? _restoreFile;

    /// <summary>Only for the self-test: answers the backup file pickers (true = save) without a dialog.</summary>
    internal static Func<bool, string?>? FakeBackupPicker;
    internal static TimeSpan BackupTestClockShift;

    Control BackupPage()
    {
        var col = U.Col(10);
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = Ty.X(12) };
        AutomationProperties.SetName(status, "Backup status");
        void Say(string t) => Dispatcher.UIThread.Post(() => status.Text = t);

        // ------------------------------------------------------------ make a backup
        col.Children.Add(Header("Backup point"));
        col.Children.Add(new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = Ty.X(12), Opacity = 0.75, Text =
            "One file with everything in Ledge: settings, profiles and spaces, tool data, extensions and their data (the Password Wallet and Secure Notes stay encrypted inside). " +
            "Keep it anywhere and load it on this or another PC. It is encrypted with the backup password (AES-256-GCM, PBKDF2-SHA256 600,000 rounds)." });
        // 3.0: what goes in: each extension's data follows its "Sync data" switch; ticks can be changed for one backup
        var picks = new Dictionary<string, CheckBox>();
        var scope = U.Col(0);
        var total = U.Caption("");
        string Size(long b) => b < 1024 * 1024 ? $"{Math.Max(1, b / 1024)} KB" : $"{b / 1024.0 / 1024.0:0.0} MB";
        void Total() => total.Text = "Total: " + Size(new DirectoryInfo(AppPaths.DataDir).EnumerateFiles("settings.json").Sum(f => f.Length)
            + Extensions.ExtensionManager.All.Where(e => picks.TryGetValue(e.Id, out var c) && c.IsChecked == true).Sum(e => ExtensionData.Size(AppPaths.DataDir, e.Id)))
            + $" of tool data and settings. Ticks start from each extension's Sync data switch (Settings › Extensions).";
        Control ScopeRow(CheckBox? box, string title, string tags, string sub, string size)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Avalonia.Thickness(0, 4) };
            var text = U.Col(0, new TextBlock { Text = title + (tags.Length > 0 ? "  ·  " + tags : ""), FontSize = Ty.X(13) }, U.Caption(sub));
            Control lead = box ?? (Control)new CheckBox { IsChecked = true, IsEnabled = false };
            Grid.SetColumn(text, 1); Grid.SetColumn(lead, 0);
            var sz = new TextBlock { Text = size, FontSize = Ty.X(12), Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(sz, 2);
            g.Children.Add(lead); g.Children.Add(text); g.Children.Add(sz);
            return g;
        }
        scope.Children.Add(ScopeRow(null, "Ledge settings, profiles and spaces", "", "Always included", ""));
        var noData = 0;
        foreach (var e in Extensions.ExtensionManager.All.OrderBy(x => x.Manifest.Name))
        {
            var bytes = ExtensionData.Size(AppPaths.DataDir, e.Id);
            if (bytes == 0) { noData++; continue; }
            var cb = new CheckBox { IsChecked = e.SyncData && e.Enabled, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(cb, "Include " + e.Manifest.Name);
            cb.IsCheckedChanged += (_, _) => Total();
            picks[e.Id] = cb;
            var tags = (e.Enabled ? "On" : "Off") + (e.Origin == ExtensionOrigin.ThirdParty ? " · third-party" : "");
            var sub = !e.Enabled ? "Extension turned off · data kept on this PC" : e.SyncData ? "Sync data on" + (e.Manifest.Data?.Description is { Length: > 0 } d ? " · " + d : "") : "Sync data off · stays on this PC";
            if (e.Id is "ledge.wallet" or "ledge.notes") sub += " · stays encrypted";
            scope.Children.Add(ScopeRow(cb, e.Manifest.Name, tags, sub, Size(bytes)));
        }
        if (noData > 0) scope.Children.Add(U.Caption($"{noData} other tools keep no data of their own (their settings are in Ledge settings)."));
        Total();
        col.Children.Add(new TextBlock { Text = "What goes in this backup", FontSize = Ty.X(13), FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Avalonia.Thickness(0, 8, 0, 2) });
        col.Children.Add(new Border { Classes = { "settingscard" }, Child = U.Col(2, scope, total) });
        List<string> Excluded() => Extensions.ExtensionManager.All.Where(e => !(picks.TryGetValue(e.Id, out var c) ? c.IsChecked == true : e.SyncData))
            .SelectMany(e => ExtensionData.PathsFor(e.Id)).Distinct().ToList();
        var pw = Secret("Backup password"); var pw2 = Secret("Repeat backup password");
        var useQ = new CheckBox { Content = "Security questions can open it too (with a waiting period)" };
        AutomationProperties.SetName(useQ, "Backup security questions on");
        var qf = new QuestionForm("Backup");
        qf.View.IsVisible = false;
        useQ.IsCheckedChanged += (_, _) => qf.View.IsVisible = useQ.IsChecked == true;
        var make = U.Btn("Save a backup point…", () => { }, MaterialIconKind.ContentSaveOutline, accent: true);
        AutomationProperties.SetName(make, "Save backup point");

        async Task<string?> MakeBackup(string file)
        {
            var p = pw.Text ?? "";
            if (p != (pw2.Text ?? "")) { Say("The two backup passwords are different."); return null; }
            if (LedgeBackup.PasswordProblem(p) is { } prob) { Say(prob); return null; }
            (IReadOnlyList<string>, IReadOnlyList<string>, int, int)? q = null;
            if (useQ.IsChecked == true)
            {
                if (SecurityQuestions.Problem(qf.Questions, qf.AnswerTexts, qf.NeededCount) is { } qp) { Say(qp); return null; }
                q = (qf.Questions, qf.AnswerTexts, qf.NeededCount, qf.Hours);
            }
            Say("Making the backup…");
            AppHost.SaveSettings();
            var ex = Excluded();
            var h = await Task.Run(() => LedgeBackup.Create(AppPaths.DataDir, file, p, AppHost.Version, q, exclude: ex));
            pw.Text = pw2.Text = ""; qf.Clear();
            return $"Backup point saved: {file} ({h.Files} files, {h.Bytes / 1024.0 / 1024.0:0.0} MB before encryption).";
        }

        make.Click += async (_, _) => await U.SafeAsync(async () =>
        {
            if (S.BackupRequireGoogle && !Drive().SignedIn) { Say("Sign in to Google first (below): \"Sign in before exporting a backup\" is on."); return; }
            string? path;
            if (FakeBackupPicker != null) path = FakeBackupPicker(true);
            else
            {
            var sp = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (sp == null) return;
            var f = await sp.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save a Ledge backup point", SuggestedFileName = $"Ledge-backup-{DateTime.Now:yyyy-MM-dd}{LedgeBackup.FileExtension}",
                FileTypeChoices = new[] { new FilePickerFileType("Ledge backup") { Patterns = new[] { "*" + LedgeBackup.FileExtension } } },
            });
            path = f?.TryGetLocalPath();
            }
            if (path == null) return;
            var msg = await MakeBackup(path);
            if (msg == null) return;
            if (S.BackupRequireGoogle)
            {
                Say(msg + " Uploading to Google Drive…");
                var up = await Drive().UploadAsync(path);
                msg += $" Uploaded to Google Drive › {GoogleDrive.FolderName} as {up.Name}.";
            }
            Say(msg);
        });
        col.Children.Add(Labeled("Backup password (at least 10 characters; it's needed to restore)", pw));
        col.Children.Add(Labeled("Repeat it", pw2));
        col.Children.Add(useQ);
        col.Children.Add(qf.View);
        col.Children.Add(make);

        // ------------------------------------------------------------ restore
        col.Children.Add(Header("Restore a backup point"));
        var info = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = Ty.X(12) };
        AutomationProperties.SetName(info, "Backup file info");
        var rpw = Secret("Restore password");
        var answerBoxes = new StackPanel { Spacing = 6 };
        var restart = U.Btn("Restart Ledge now to finish", RestartLedge, MaterialIconKind.Restart, accent: true);
        AutomationProperties.SetName(restart, "Restart to finish restore");
        restart.IsVisible = false;

        void ShowFile(string file)
        {
            _restoreFile = file;
            answerBoxes.Children.Clear();
            try
            {
                var h = LedgeBackup.ReadHeader(file);
                info.Text = $"{Path.GetFileName(file)}: made {h.CreatedUtc.ToLocalTime():d MMM yyyy, HH:mm} on {h.Computer} with Ledge {h.AppVersion}, {h.Files} files." +
                            (h.Questions != null ? $" Security questions: {h.Questions.Needed} of {h.Questions.Questions.Count}, {h.Questions.DelayHours}-hour wait." : "");
                if (h.Questions != null)
                {
                    answerBoxes.Children.Add(new TextBlock { Text = "Or answer its security questions:", FontSize = Ty.X(12), Opacity = 0.8 });
                    for (var i = 0; i < h.Questions.Questions.Count; i++) answerBoxes.Children.Add(Labeled(h.Questions.Questions[i], Secret("Restore answer " + (i + 1))));
                    var check = U.Btn("Check answers", () => { }, MaterialIconKind.ShieldCheckOutline);
                    AutomationProperties.SetName(check, "Check restore answers");
                    check.Click += async (_, _) => await U.SafeAsync(async () =>
                    {
                        var answers = answerBoxes.Children.OfType<StackPanel>().Select(sp => (sp.Children[1] as TextBox)?.Text).ToList();
                        var reqs = BackupRequests.Load(AppPaths.DataDir);
                        Say("Checking…");
                        var (key, msg) = await Task.Run(() => reqs.Answer(h, answers, DateTime.UtcNow + BackupTestClockShift));
                        reqs.Save(AppPaths.DataDir);
                        foreach (var sp in answerBoxes.Children.OfType<StackPanel>()) if (sp.Children[1] is TextBox tb) tb.Text = "";
                        if (key == null) { Say(msg); return; }
                        await Stage(file, key);
                    });
                    answerBoxes.Children.Add(check);
                }
            }
            catch (Exception ex) { info.Text = ex.Message; _restoreFile = null; }
        }

        async Task Stage(string file, byte[] key)
        {
            Say("Unpacking the backup…");
            var n = await Task.Run(() => { var c = LedgeBackup.StageRestore(file, key, AppPaths.DataDir); LedgeBackup.MarkReady(AppPaths.DataDir); return c; });
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
            Say($"Ready: {n} files will replace Ledge's data when it restarts. Your current data is kept in a \"before-restore\" folder in {AppPaths.DataDir}.");
            restart.IsVisible = true;
        }

        var choose = U.BtnAsync("Choose a backup file…", async () =>
        {
            if (FakeBackupPicker != null) { if (FakeBackupPicker(false) is { } fp) ShowFile(fp); return; }
            var sp = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (sp == null) return;
            var r = await sp.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose a Ledge backup", FileTypeFilter = new[] { new FilePickerFileType("Ledge backup") { Patterns = new[] { "*" + LedgeBackup.FileExtension } } } });
            if (r.FirstOrDefault()?.TryGetLocalPath() is { } p) ShowFile(p);
        }, MaterialIconKind.FolderOpenOutline);
        AutomationProperties.SetName(choose, "Choose backup file");
        var withPw = U.Btn("Restore with password", () => { }, MaterialIconKind.BackupRestore, accent: true);
        AutomationProperties.SetName(withPw, "Restore with password");
        withPw.Click += async (_, _) => await U.SafeAsync(async () =>
        {
            if (_restoreFile == null) { Say("Choose a backup file first."); return; }
            var h = LedgeBackup.ReadHeader(_restoreFile);
            var p = rpw.Text ?? ""; rpw.Text = "";
            Say("Checking the password…");
            var key = await Task.Run(() => LedgeBackup.KeyFromPassword(h, p));
            if (key == null) { Say("That password doesn't open this backup."); return; }
            await Stage(_restoreFile, key);
        });
        col.Children.Add(U.Row(8, choose));
        col.Children.Add(info);
        col.Children.Add(Labeled("Backup password", rpw));
        col.Children.Add(withPw);
        col.Children.Add(answerBoxes);
        col.Children.Add(restart);

        // ------------------------------------------------------------ Google Drive
        col.Children.Add(Header("Google Drive"));
        var drive = Drive();
        col.Children.Add(new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = Ty.X(12), Opacity = 0.8, Text =
            "Upload backup points to your Google Drive and restore them on any PC. One-time setup (about 5 minutes):\n" +
            "1. Open console.cloud.google.com and create a project (any name, e.g. \"Ledge backup\").\n" +
            "2. APIs & Services › Library › Google Drive API › Enable.\n" +
            "3. OAuth consent screen › External › fill in the app name and your email › add yourself under Test users.\n" +
            "4. Credentials › Create credentials › OAuth client ID › Application type: Desktop app › Create.\n" +
            "5. Paste the Client ID and Client secret below and press Sign in.\n" +
            "Ledge only gets access to the files it creates (scope drive.file); it can't see anything else in your Drive. Backups go into a folder named \"" + GoogleDrive.FolderName + "\"." });
        var cid = Field("Client ID", S.GoogleClientId, v => S.GoogleClientId = v.Trim(), width: 420);
        AutomationProperties.SetName(cid, "Google client ID");
        var csec = new TextBox { PasswordChar = '•', Width = 420, Watermark = S.GoogleClientSecretProtected.Length > 0 ? "(saved)" : "Client secret" };
        AutomationProperties.SetName(csec, "Google client secret");
        csec.LostFocus += (_, _) => { if (!string.IsNullOrWhiteSpace(csec.Text)) { S.GoogleClientSecretProtected = AppHost.Platform.Protect(csec.Text.Trim()); csec.Text = ""; csec.Watermark = "(saved)"; AppHost.SaveSettings(); } };
        var gstate = new TextBlock { FontSize = Ty.X(12), Text = drive.SignedIn ? "Signed in" + (S.GoogleAccountNote.Length > 0 ? " (" + S.GoogleAccountNote + ")" : "") + "." : "Not signed in." };
        AutomationProperties.SetName(gstate, "Google sign-in state");
        var signIn = U.BtnAsync(drive.SignedIn ? "Sign out" : "Sign in to Google", async () =>
        {
            if (Drive().SignedIn) { S.GoogleRefreshTokenProtected = ""; S.GoogleAccountNote = ""; AppHost.SaveSettings(); Navigate("backup"); return; }
            if (!string.IsNullOrWhiteSpace(csec.Text)) { S.GoogleClientSecretProtected = AppHost.Platform.Protect(csec.Text.Trim()); csec.Text = ""; }
            AppHost.SaveSettings();
            var d = Drive();
            Say("Finish signing in in your browser…");
            await d.SignInAsync(url => AppHost.Platform.Open(url));
            S.GoogleRefreshTokenProtected = AppHost.Platform.Protect(d.RefreshToken!);
            S.GoogleAccountNote = "signed in " + DateTime.Now.ToString("d MMM yyyy");
            AppHost.SaveSettings();
            Say("Signed in to Google.");
            Navigate("backup");
        }, MaterialIconKind.Google);
        AutomationProperties.SetName(signIn, "Google sign in");
        col.Children.Add(Labeled("Client ID", cid));
        col.Children.Add(Labeled("Client secret (kept protected for your Windows account)", csec));
        col.Children.Add(U.Row(8, signIn, gstate));
        col.Children.Add(Card(MaterialIconKind.ShieldAccountOutline, "Sign in before exporting a backup",
            "On: a backup point can only be made while signed in to Google, and it's uploaded to Drive too. Off: backups can be saved anywhere without signing in",
            Switch(S.BackupRequireGoogle, v => S.BackupRequireGoogle = v).Also(t => AutomationProperties.SetName(t, "Sign in before exporting a backup"))));

        var upload = U.BtnAsync("Make a backup and upload it", async () =>
        {
            var d = Drive();
            if (!d.SignedIn) { Say("Sign in to Google first."); return; }
            var tmp = Path.Combine(Path.GetTempPath(), $"Ledge-backup-{DateTime.Now:yyyy-MM-dd-HHmm}{LedgeBackup.FileExtension}");
            try
            {
                var msg = await MakeBackup(tmp);
                if (msg == null) return;
                Say("Uploading to Google Drive…");
                var f = await d.UploadAsync(tmp);
                Say($"Uploaded {f.Name} to Google Drive › {GoogleDrive.FolderName}.");
            }
            finally { try { File.Delete(tmp); } catch { } }
        }, MaterialIconKind.CloudUploadOutline);
        AutomationProperties.SetName(upload, "Upload backup to Google Drive");
        var listPanel = new StackPanel { Spacing = 4 };
        var list = U.BtnAsync("Show my backups in Drive", async () =>
        {
            var d = Drive();
            if (!d.SignedIn) { Say("Sign in to Google first."); return; }
            Say("Reading Google Drive…");
            var files = await d.ListAsync();
            listPanel.Children.Clear();
            foreach (var f in files.Take(20))
            {
                var get = U.BtnAsync("Restore…", async () =>
                {
                    var tmp = Path.Combine(AppPaths.DataDir, "downloaded" + LedgeBackup.FileExtension);
                    Say("Downloading " + f.Name + "…");
                    await Drive().DownloadAsync(f.Id, tmp);
                    ShowFile(tmp);
                    Say("Downloaded. Enter its password (or answer its questions) under Restore a backup point.");
                }, MaterialIconKind.CloudDownloadOutline);
                AutomationProperties.SetName(get, "Restore " + f.Name);
                listPanel.Children.Add(U.Row(8, new TextBlock { Text = $"{f.Name}  ({f.Created.ToLocalTime():d MMM yyyy HH:mm}, {f.Size / 1024.0 / 1024.0:0.0} MB)", VerticalAlignment = VerticalAlignment.Center }, get));
            }
            Say(files.Count == 0 ? "No Ledge backups in this Drive yet." : $"{files.Count} backup(s) in Google Drive.");
        }, MaterialIconKind.CloudSearchOutline);
        AutomationProperties.SetName(list, "List Google Drive backups");
        col.Children.Add(U.Row(8, upload, list));
        col.Children.Add(listPanel);

        col.Children.Add(Header("Restore from a Google Drive link"));
        col.Children.Add(new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = Ty.X(12), Opacity = 0.8, Text =
            "No sign-in needed: in Google Drive, right-click the backup file › Share › General access: Anyone with the link › Copy link, and paste it here. " +
            "Ledge downloads it and then asks for its password or security questions. (A shared link can only be read this way; uploading always needs the sign-in above, because Google requires it.)" });
        var link = new TextBox { Watermark = "https://drive.google.com/file/d/…", Width = 420 };
        AutomationProperties.SetName(link, "Google Drive share link");
        var fromLink = U.BtnAsync("Get the backup", async () =>
        {
            var tmp = Path.Combine(AppPaths.DataDir, "downloaded" + LedgeBackup.FileExtension);
            Say("Downloading from Google Drive…");
            await GoogleDrive.DownloadSharedAsync(DriveHttp, link.Text ?? "", tmp);
            ShowFile(tmp);
            Say("Downloaded. Enter its password (or answer its questions) under Restore a backup point.");
        }, MaterialIconKind.LinkVariant);
        AutomationProperties.SetName(fromLink, "Get backup from link");
        col.Children.Add(U.Row(8, link, fromLink));
        col.Children.Add(status);
        if (Environment.GetEnvironmentVariable("LEDGE_RESTORED_FROM") is { Length: > 0 } was)
            status.Text = "A backup point was restored at this start. Your previous data is in " + was;
        return col;
    }
}
