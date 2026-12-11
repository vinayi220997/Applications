using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ledge.Sdk;
using Material.Icons;

namespace Ledge.Ext.Wallet;

/// <summary>The Passwords tool: set up, unlock, list and search, add and edit, import, lock.</summary>
sealed class WalletTool : ExtensionTool
{
    readonly WalletExtension _w;
    public WalletTool(WalletExtension w) { _w = w; }
    public override string Id => "wallet";
    public override string Title => "Passwords";
    public override string Icon => _w.IsUnlocked ? "ShieldLockOpenOutline" : "ShieldKeyOutline";
    public override string Description => "Password Wallet: encrypted on this PC, import from Chrome and Edge, auto-locks";
    public override bool Sensitive => true;
    public override bool IsLive => _w.IsUnlocked;
    public override Control CreatePanel() => new WalletPanel(_w);
}

/// <summary>Shows whichever view fits the wallet's state, and re-renders when it changes.</summary>
sealed class WalletPanel : UserControl
{
    readonly WalletExtension _w;
    string _search = "";
    string _folder = "";
    WalletEntry? _editing;
    bool _creating;
    string? _recoveryToShow;
    string? _message;

    public WalletPanel(WalletExtension w)
    {
        _w = w;
        MinWidth = 320; MaxWidth = 440;
        void OnChanged() => Dispatcher.UIThread.Post(() => { if (_recoveryToShow == null) Render(); });
        AttachedToVisualTree += (_, _) => { _w.Changed += OnChanged; Render(); };
        DetachedFromVisualTree += (_, _) => _w.Changed -= OnChanged;
        AddHandler(PointerMovedEvent, (_, _) => _w.Touch(), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, (_, _) => _w.Touch(), Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>A view that stays while the wallet saves (import).</summary>
    Control? _overlay;

    void Render()
    {
        if (_overlay != null && _w.IsUnlocked) { Content = _overlay; return; }
        _overlay = null;
        Content = _recoveryToShow != null ? RecoveryView(_recoveryToShow)
            : !_w.IsSetUp ? SetupView()
            : !_w.IsUnlocked ? UnlockView(false)
            : _w.RecoveredMaster != null ? RecoveredView(_w.RecoveredMaster)
            : _editing != null ? EditView(_editing, _creating)
            : ListView();
    }

    // ------------------------------------------------------------------ first run

    Control SetupView()
    {
        var (row1, pw) = W.Secret("New master password");
        var (row2, again) = W.Secret("Repeat master password");
        var err = W.Error();
        async void Create()
        {
            if ((pw.Text ?? "") != (again.Text ?? "")) { err.Text = "The two passwords are different."; return; }
            if (PasswordStrength.MasterProblem(pw.Text ?? "") is { } p) { err.Text = p; return; }
            err.Text = "Creating the wallet…";
            try { var text = pw.Text!; _recoveryToShow = await Task.Run(() => _w.Create(text)); pw.Text = again.Text = ""; Render(); }
            catch (Exception ex) { err.Text = ex.Message; }
        }
        again.KeyDown += (_, e) => { if (e.Key == Key.Enter) Create(); };
        return W.Col(10,
            W.Text("Set up your Password Wallet", 16, true),
            W.Caption("Choose a master password. It encrypts everything in the wallet and is never stored: if you forget it, only the recovery key (shown next) can open the wallet."),
            W.Labeled("Master password", row1), W.Meter(pw), W.Labeled("Repeat it", row2),
            W.Btn("Create wallet", Create, MaterialIconKind.ShieldPlusOutline, accent: true), err,
            W.Caption("Passwords stay on this PC in one encrypted file (AES-256-GCM, key from your password with PBKDF2-SHA256, 600,000 rounds). Nothing is sent anywhere."));
    }

    Control RecoveryView(string recovery)
    {
        var key = new SelectableTextBlock { Text = recovery, FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = 15, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(key, "Recovery key");
        var saved = new CheckBox { Content = "I've stored my recovery key somewhere safe (not on this PC only)" };
        AutomationProperties.SetName(saved, "Recovery key saved");
        var err = W.Error();
        var done = W.Btn("Continue", () => { if (saved.IsChecked != true) { err.Text = "Tick the box once the key is stored."; return; } _recoveryToShow = null; Render(); }, accent: true, name: "Recovery key done");
        return W.Col(10,
            W.Text("Your recovery key", 16, true),
            W.Caption("This key opens the wallet if you forget the master password. It's shown only now. Write it down or save it somewhere safe, away from this PC."),
            W.Card(key),
            W.Wrap(W.Btn("Copy", () => _ = _w.CopySecret(recovery), MaterialIconKind.ContentCopy, name: "Copy recovery key"),
                   W.Btn("Save to file…", async () =>
                   {
                       var f = await _w.Ctx.PickSaveFileAsync("Save the recovery key", "Ledge wallet recovery key.txt", "Text", "*.txt");
                       if (f != null) { await File.WriteAllTextAsync(f, "Ledge Password Wallet recovery key\r\n\r\n" + recovery + "\r\n\r\nKeep this file safe: it opens your wallet.\r\n"); err.Text = "Saved to " + f; }
                   }, MaterialIconKind.ContentSaveOutline, name: "Save recovery key")),
            saved, done, err);
    }

    // ------------------------------------------------------------------ security questions (2.9)

    Control QuestionsView()
    {
        var l = _w.Questions!;
        var boxes = new List<TextBox>();
        var col = W.Col(10, W.Text("Answer your security questions", 16, true),
            W.Caption(l.Needed == l.Questions.Count ? "Answer every question." : $"Answer at least {l.Needed} of the {l.Questions.Count} questions."));
        var err = W.Error();
        var req = _w.Guard.QuestionRequest;
        if (req != null && !req.IsExpired(WalletExtension.UtcNow))
            col.Children.Add(W.Caption(req.IsReady(WalletExtension.UtcNow)
                ? "The waiting period is over: answer again to open the wallet."
                : $"Waiting period: answer again after {req.ReadyUtc.ToLocalTime():ddd d MMM, HH:mm}."));
        for (var i = 0; i < l.Questions.Count; i++)
        {
            var (row, box) = W.Secret("Answer " + (i + 1));
            boxes.Add(box);
            col.Children.Add(W.Labeled(l.Questions[i], row));
        }
        var go = W.Btn("Check answers", () => { }, MaterialIconKind.ShieldCheckOutline, accent: true, name: "Check security answers");
        go.Click += async (_, _) =>
        {
            go.IsEnabled = false; err.Text = "Checking…";
            var (opened, msg) = await _w.AnswerQuestionsAsync(boxes.Select(b => b.Text).ToList());
            go.IsEnabled = true;
            foreach (var b in boxes) b.Text = "";
            if (opened) { Render(); return; }
            err.Text = msg;
        };
        var back = W.Btn("Back", () => Content = UnlockView(false), name: "Back to unlock");
        back.Classes.Add("link");
        col.Children.Add(go); col.Children.Add(err);
        if (req != null) col.Children.Add(W.Btn("Cancel this recovery", () => { _w.CancelQuestionRequest(); Content = QuestionsView(); }, name: "Cancel question recovery"));
        col.Children.Add(back);
        col.Children.Add(W.Caption($"For your safety the first right answers start a waiting period of {l.DelayHours} hours; then you answer again and the wallet opens."));
        return col;
    }

    Control RecoveredView(string master)
    {
        var shown = new SelectableTextBlock { Text = new string('•', Math.Min(16, master.Length)), FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = 15 };
        AutomationProperties.SetName(shown, "Recovered master password");
        var err = W.Error();
        var (newRow, newPw) = W.Secret("New master password");
        return W.Col(10,
            W.Text("Your master password", 16, true),
            W.Caption("The wallet is open. This is your master password; you can also set a new one now."),
            W.Card(shown),
            W.Wrap(W.Btn("Show", () => shown.Text = master, MaterialIconKind.EyeOutline, name: "Show recovered master password"),
                   W.Btn("Copy", () => _ = _w.CopySecret(master), MaterialIconKind.ContentCopy, name: "Copy recovered master password")),
            W.Labeled("New master password (optional)", newRow), W.Meter(newPw),
            W.Wrap(W.Btn("Set new password", () =>
                   {
                       try { _w.ChangePassword(newPw.Text ?? ""); newPw.Text = ""; _w.RecoveredMaster = null; _w.Ctx.Toast("Your new master password is set."); Render(); }
                       catch (Exception ex) { err.Text = ex.Message; }
                   }, MaterialIconKind.FormTextboxPassword, accent: true, name: "Set new master password"),
                   W.Btn("Done", () => { _w.RecoveredMaster = null; Render(); }, name: "Recovered password done")),
            err);
    }

    // ------------------------------------------------------------------ unlock

    Control UnlockView(bool recovery)
    {
        var (row, box) = W.Secret(recovery ? "Recovery key" : "Master password");
        var err = W.Error();
        if (_w.LastLockReason is { } why && !recovery) err.Text = "Locked: " + why + ".";
        if (_w.LastLockReason != null && !recovery) W.Res(err, TextBlock.ForegroundProperty, "LedgeText3");
        var (newRow, newPw) = W.Secret("New master password after recovery");
        var go = W.Btn(recovery ? "Open with recovery key" : "Unlock", () => { }, MaterialIconKind.LockOpenVariantOutline, accent: true, name: recovery ? "Open with recovery key" : "Unlock wallet");
        async void Unlock()
        {
            if (recovery && PasswordStrength.MasterProblem(newPw.Text ?? "") is { } p) { err.Text = "New master password: " + p; return; }
            go.IsEnabled = false; W.Res(err, TextBlock.ForegroundProperty, "LedgeText2"); err.Text = "Checking…";
            var problem = await _w.UnlockAsync(box.Text ?? "", recovery);
            go.IsEnabled = true;
            box.Text = "";
            if (problem != null) { W.Res(err, TextBlock.ForegroundProperty, "LedgeDanger"); err.Text = problem; return; }
            if (recovery) { _w.ChangePassword(newPw.Text!); newPw.Text = ""; _w.Ctx.Toast("Your new master password is set."); }
            Render();
        }
        go.Click += (_, _) => Unlock();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && !recovery) Unlock(); };
        var other = W.Btn(recovery ? "Use the master password instead" : "Forgot it? Use the recovery key", () => Content = UnlockView(!recovery), name: recovery ? "Use master password" : "Use recovery key");
        other.Classes.Add("link");
        Button? questions = null;
        if (_w.Questions != null)
        {
            questions = W.Btn("Forgot it? Answer your security questions", () => Content = QuestionsView(), name: "Use security questions");
            questions.Classes.Add("link");
        }
        go.HorizontalAlignment = HorizontalAlignment.Stretch; go.HorizontalContentAlignment = HorizontalAlignment.Center;
        var col = W.Col(12, W.Header(MaterialIconKind.ShieldLockOutline, "Password Wallet is locked", recovery ? "Enter your recovery key to get back in." : "Enter your master password to open it."),
            W.Labeled(recovery ? "Recovery key (52 letters and digits)" : "Master password", row));
        if (recovery) { col.Children.Add(W.Labeled("Choose a new master password", newRow)); col.Children.Add(W.Meter(newPw)); }
        col.Children.Add(go); col.Children.Add(err); col.Children.Add(other);
        if (questions != null) col.Children.Add(questions);
        Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Background);
        return col;
    }

    // ------------------------------------------------------------------ list

    Control ListView()
    {
        var d = _w.Data!;
        var search = W.Field("Search passwords", _search, "Search");
        search.InnerLeftContent = new Material.Icons.Avalonia.MaterialIcon { Kind = MaterialIconKind.Magnify, Width = 16, Height = 16, Margin = new Thickness(8, 0, 0, 0), Opacity = 0.6 };
        var folders = new List<string> { "All", "★ Favourites" }; folders.AddRange(d.Folders.OrderBy(f => f));
        var folderBox = new ComboBox { ItemsSource = folders, SelectedItem = _folder.Length == 0 ? "All" : _folder, MinWidth = 110, MaxWidth = 150 };
        if (folderBox.SelectedIndex < 0) folderBox.SelectedIndex = 0;
        AutomationProperties.SetName(folderBox, "Password folder");
        var list = new StackPanel { Spacing = 4 };
        void Fill()
        {
            list.Children.Clear();
            var q = (search.Text ?? "").Trim();
            var items = d.Entries.Where(e => e.Matches(q))
                .Where(e => _folder.Length == 0 || (_folder == "★ Favourites" ? e.Favorite : e.Folder == _folder))
                .OrderByDescending(e => e.Favorite).ThenBy(e => e.DisplayTitle, StringComparer.OrdinalIgnoreCase).Take(200).ToList();
            foreach (var e in items) list.Children.Add(EntryRow(e));
            if (items.Count == 0) list.Children.Add(d.Entries.Count == 0
                ? W.Empty(MaterialIconKind.KeyChainVariant, "No passwords yet", "Add one, or import them from Chrome or Edge.")
                : W.Empty(MaterialIconKind.Magnify, "Nothing matches", "Try another word or folder."));
        }
        search.TextChanged += (_, _) => { _search = search.Text ?? ""; Fill(); };
        folderBox.SelectionChanged += (_, _) => { _folder = folderBox.SelectedItem as string is { } f && f != "All" ? f : ""; Fill(); };
        Fill();
        var add = W.Btn("Add", () => { _editing = new WalletEntry { Folder = _folder is "" or "★ Favourites" ? "" : _folder }; _creating = true; Render(); }, MaterialIconKind.Plus, accent: true, name: "Add password");
        var import = new Button { Content = W.Row(new Material.Icons.Avalonia.MaterialIcon { Kind = MaterialIconKind.Import, Width = 16, Height = 16 }, new TextBlock { Text = "Import", VerticalAlignment = VerticalAlignment.Center }) };
        AutomationProperties.SetName(import, "Import passwords");
        var menu = new MenuFlyout();
        foreach (var (label, source) in new[] { ("From Chrome…", "Chrome"), ("From Edge…", "Edge"), ("From another CSV file…", "CSV") })
        {
            var mi = new MenuItem { Header = label };
            AutomationProperties.SetName(mi, "Import from " + source);
            mi.Click += (_, _) => { _overlay = ImportView(source); Render(); };
            menu.Items.Add(mi);
        }
        import.Flyout = menu;
        var lockBtn = W.Btn("Lock", () => _w.Lock("locked from the panel"), MaterialIconKind.LockOutline, name: "Lock wallet");
        var msg = W.Caption(_message ?? $"{d.Entries.Count} saved · locks after {_w.Settings.LockAfterIdleMinutes} min away");
        _message = null;
        return W.Col(8,
            W.Split(search, folderBox),
            new ScrollViewer { Content = list, MaxHeight = 360, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
            W.Wrap(add, import, lockBtn), msg);
    }

    Control EntryRow(WalletEntry e)
    {
        var title = new TextBlock { Text = (e.Favorite ? "★ " : "") + e.DisplayTitle, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var letter = new TextBlock { Text = e.DisplayTitle.Length > 0 ? e.DisplayTitle[..1].ToUpperInvariant() : "?", FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        W.Res(letter, TextBlock.ForegroundProperty, "LedgeAccent");
        var avatar = W.Res(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(9), Child = letter, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }, Border.BackgroundProperty, "LedgeAccentSoftFill");
        var sub = W.Caption((e.Username.Length > 0 ? e.Username : "no user name") + (e.Host.Length > 0 && e.Host != e.DisplayTitle ? " · " + e.Host : "") + (e.Folder.Length > 0 ? " · " + e.Folder : ""));
        var actions = W.Row(
            W.Icon(MaterialIconKind.AccountOutline, "Copy user name for " + e.DisplayTitle, () => { _ = _w.CopySecret(e.Username); _w.Ctx.Toast("User name copied"); }),
            W.Icon(MaterialIconKind.KeyOutline, "Copy password for " + e.DisplayTitle, () => { _ = _w.CopySecret(e.Password); _w.Ctx.Toast($"Password copied. It's cleared from the clipboard in {_w.Settings.ClearClipboardSeconds} s."); }),
            W.Icon(MaterialIconKind.OpenInNew, "Open website for " + e.DisplayTitle, () => { if (e.Url.Length > 0) _w.Ctx.Open(e.Url.Contains("://") ? e.Url : "https://" + e.Url); }),
            W.Icon(MaterialIconKind.PencilOutline, "Edit " + e.DisplayTitle, () => { _editing = e; _creating = false; Render(); }));
        actions.Spacing = 0;
        var row = new DockPanel();
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);
        DockPanel.SetDock(avatar, Dock.Left);
        row.Children.Add(avatar);
        sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = W.Col(1, title, sub); texts.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(texts);
        var card = W.Card(row);
        AutomationProperties.SetName(card, "Password entry " + e.DisplayTitle);
        return card;
    }

    // ------------------------------------------------------------------ add / edit

    Control EditView(WalletEntry e, bool isNew)
    {
        var title = W.Field("Entry title", e.Title, "Name, e.g. Bank");
        var url = W.Field("Entry website", e.Url, "https://…");
        var user = W.Field("Entry user name", e.Username);
        var (pwRow, pw) = W.Secret("Entry password", e.Password);
        var gen = W.Btn("Generate", () => { pw.Text = PasswordStrength.Generate(20); pw.RevealPassword = true; }, MaterialIconKind.DiceMultipleOutline, name: "Generate password");
        var folder = new AutoCompleteBox { Text = e.Folder, ItemsSource = _w.Data!.Folders, FilterMode = AutoCompleteFilterMode.ContainsOrdinal, Watermark = "No folder", MinimumPrefixLength = 0 };
        AutomationProperties.SetName(folder, "Entry folder");
        var notes = W.Field("Entry notes", e.Notes, "", multiline: true);
        var fav = new CheckBox { Content = "Favourite", IsChecked = e.Favorite };
        AutomationProperties.SetName(fav, "Entry favourite");
        var err = W.Error();
        void Save()
        {
            if ((title.Text ?? "").Trim().Length == 0 && (url.Text ?? "").Trim().Length == 0) { err.Text = "Give it a title or a website."; return; }
            if ((pw.Text ?? "").Length == 0) { err.Text = "Enter the password (or Generate one)."; return; }
            if (pw.Text != e.Password) e.PasswordChanged = DateTime.UtcNow;
            e.Title = (title.Text ?? "").Trim(); e.Url = (url.Text ?? "").Trim(); e.Username = (user.Text ?? "").Trim(); e.Password = pw.Text!;
            e.Notes = notes.Text ?? ""; e.Folder = (folder.Text ?? "").Trim(); e.Favorite = fav.IsChecked == true; e.Modified = DateTime.UtcNow;
            if (e.Folder.Length > 0 && !_w.Data!.Folders.Contains(e.Folder)) _w.Data.Folders.Add(e.Folder);
            if (isNew) _w.Data!.Entries.Add(e);
            try { _w.Save(); } catch (Exception ex) { err.Text = "Not saved: " + ex.Message; return; }
            _message = isNew ? "Added " + e.DisplayTitle + "." : "Saved " + e.DisplayTitle + ".";
            _editing = null; Render();
        }
        var confirmDelete = false;
        var del = W.Btn("Delete", () => { }, MaterialIconKind.DeleteOutline, name: "Delete entry");
        del.Click += (_, _) =>
        {
            if (!confirmDelete) { confirmDelete = true; del.Content = "Click again to delete"; return; }
            _w.Data!.Entries.Remove(e); _w.Save();
            _message = "Deleted " + e.DisplayTitle + ".";
            _editing = null; Render();
        };
        var buttons = W.Wrap(W.Btn(isNew ? "Add" : "Save", Save, MaterialIconKind.Check, accent: true, name: "Save entry"),
            W.Btn("Cancel", () => { _editing = null; Render(); }, name: "Cancel entry"));
        if (!isNew) buttons.Children.Add(del);
        var info = isNew ? W.Caption("") : W.Caption($"Changed {e.Modified.ToLocalTime():d MMM yyyy} · password set {e.PasswordChanged.ToLocalTime():d MMM yyyy}" + (e.Source.Length > 0 ? " · from " + e.Source : ""));
        return new ScrollViewer
        {
            MaxHeight = 520,
            Content = W.Col(8, W.Text(isNew ? "New password" : "Edit " + e.DisplayTitle, 16, true),
                W.Labeled("Title", title), W.Labeled("Website", url), W.Labeled("User name", user),
                W.Labeled("Password", pwRow), W.Row(gen), W.Meter(pw), W.Labeled("Folder", folder), W.Labeled("Notes", notes), fav, buttons, err, info),
        };
    }

    // ------------------------------------------------------------------ import

    Control ImportView(string source)
    {
        var how = source switch
        {
            "Chrome" => "In Chrome, open Settings › Autofill and passwords › Google Password Manager › Settings, choose \"Export passwords\" and save the file. Then pick it here.",
            "Edge" => "In Edge, open Settings › Profiles › Passwords, choose ⋯ next to Saved passwords › \"Export passwords\" and save the file. Then pick it here.",
            _ => "Pick a CSV file with the columns name, url, username, password (and optionally note).",
        };
        var result = W.Caption("");
        AutomationProperties.SetName(result, "Import result");
        string? picked = null;
        var shred = W.Btn("Delete the exported file", () =>
        {
            if (picked == null) return;
            try { PasswordCsv.Shred(picked); result.Text += "\nThe exported file was overwritten and deleted."; }
            catch (Exception ex) { result.Text += "\nCouldn't delete it: " + ex.Message; }
            picked = null;
        }, MaterialIconKind.FileRemoveOutline, name: "Delete exported file");
        shred.IsVisible = false;
        async void Pick()
        {
            var f = await _w.Ctx.PickFileAsync($"Choose the passwords file exported from {source}", "Passwords (CSV)", "*.csv");
            if (f == null) return;
            try
            {
                if (new FileInfo(f).Length > 20_000_000) throw new InvalidDataException("That file is too large to be a password export.");
                // read straight into memory: no copies in temp folders
                var text = await File.ReadAllTextAsync(f);
                var (entries, skipped) = PasswordCsv.Parse(text, source);
                var r = PasswordCsv.Merge(_w.Data!, entries, skipped, source);
                _w.Save();
                _w.Ctx.Log($"imported from {source}: {r.Added} added, {r.Duplicates} duplicates, {r.Skipped} skipped");
                picked = f;
                result.Text = $"Added {r.Added} password{(r.Added == 1 ? "" : "s")} to \"Imported from {source}\"." + (r.Duplicates > 0 ? $" {r.Duplicates} were already here." : "") + (r.Skipped > 0 ? $" {r.Skipped} without a password were skipped." : "")
                    + "\nThe exported file still holds every password in plain text. Delete it now unless you need it.";
                shred.IsVisible = true;
            }
            catch (Exception ex) { result.Text = "Not imported: " + ex.Message; }
        }
        return W.Col(10,
            W.Text("Import from " + (source == "CSV" ? "a CSV file" : source), 16, true),
            W.Caption(how),
            W.Caption("Why a file? Chrome and Edge encrypt saved passwords so that only the browser itself can read them, and they don't let other apps in. Exporting is the supported way to move them."),
            W.Wrap(W.Btn("Choose file…", Pick, MaterialIconKind.FileDocumentOutline, accent: true, name: "Choose passwords file"), shred, W.Btn("Done", () => { _overlay = null; Render(); }, name: "Import done")),
            result);
    }
}

/// <summary>A small window that asks for the master password again (hidden notes, sensitive actions).</summary>
static class ConfirmWindow
{
    public static Window? Current { get; private set; }

    public static Task<string?> AskAsync(WalletExtension w, string reason)
    {
        var tcs = new TaskCompletionSource<string?>();
        var win = new Window { Title = "Confirm it's you", Width = 380, SizeToContent = SizeToContent.Height, CanResize = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var (row, box) = W.Secret("Confirm master password");
        string? answer = null;
        void Ok() { answer = box.Text; box.Text = ""; win.Close(); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Ok(); else if (e.Key == Key.Escape) win.Close(); };
        win.Content = new Border
        {
            Padding = new Thickness(20),
            Child = W.Col(10, W.Text("Confirm it's you", 16, true), W.Caption(reason), W.Labeled("Master password", row),
                W.Row(W.Btn("OK", Ok, accent: true, name: "Confirm OK"), W.Btn("Cancel", () => win.Close(), name: "Confirm Cancel"))),
        };
        win.Opened += (_, _) => { w.Ctx.HideFromCapture(win); box.Focus(); };
        win.Closed += (_, _) => { Current = null; tcs.TrySetResult(answer); };
        Current = win;
        win.Show();
        return tcs.Task;
    }
}
