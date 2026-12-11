using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ledge.Ext.Wallet;
using Ledge.Sdk;
using Material.Icons;

namespace Ledge.Ext.Notes;

public sealed class NoteImage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>PNG or JPEG bytes (base64 in JSON; the whole notes file is encrypted).</summary>
    public byte[] Data { get; set; } = Array.Empty<byte>();
}

public sealed class Note
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Folder { get; set; } = "";
    public bool Pinned { get; set; }
    /// <summary>Shown only after entering the master password again.</summary>
    public bool Hidden { get; set; }
    public List<NoteImage> Images { get; set; } = new();
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public DateTime Modified { get; set; } = DateTime.UtcNow;
    public string DisplayTitle => Title.Length > 0 ? Title : Body.Split('\n').FirstOrDefault()?.Trim() is { Length: > 0 } l ? (l.Length > 60 ? l[..60] + "…" : l) : "(empty note)";
    public bool Matches(string q) => q.Length == 0 || Title.Contains(q, StringComparison.OrdinalIgnoreCase) || Body.Contains(q, StringComparison.OrdinalIgnoreCase) || Folder.Contains(q, StringComparison.OrdinalIgnoreCase);
}

public sealed class NotesData
{
    public List<Note> Notes { get; set; } = new();
    public List<string> Folders { get; set; } = new();
}

/// <summary>
/// Secure Notes keeps one file, notes.sealed, encrypted through the Password Wallet (ISecretVault, purpose "notes"):
/// the notes can only be read while the wallet is unlocked, and they're forgotten from memory the moment it locks.
/// </summary>
public sealed class NotesExtension : ILedgeExtension
{
    internal IExtensionContext Ctx = null!;
    internal ISecretVault? Vault;
    internal NotesData? Data;
    internal bool ShowHidden;
    internal event Action? Changed;
    public const int MaxImageBytes = 8 * 1024 * 1024;
    internal string FilePath => Path.Combine(Ctx.DataFolder, "notes.sealed");

    public void Start(IExtensionContext context)
    {
        Ctx = context;
        Ctx.AddTool(new NotesTool(this));
        Ctx.ServicesChanged += Bind;
        Bind();
    }

    public void Stop() { Forget(); if (Vault != null) { Vault.Locked -= Forget; Vault.Unlocked -= OnUnlocked; } }

    void Bind()
    {
        var v = Ctx.GetService<ISecretVault>();
        if (ReferenceEquals(v, Vault)) return;
        if (Vault != null) { Vault.Locked -= Forget; Vault.Unlocked -= OnUnlocked; }
        Vault = v;
        Forget();
        if (Vault != null) { Vault.Locked += Forget; Vault.Unlocked += OnUnlocked; if (Vault.IsUnlocked) OnUnlocked(); }
        Changed?.Invoke();
    }

    void OnUnlocked()
    {
        try { Data = Load(); }
        catch (Exception ex) { Ctx.LogError("notes open", ex); Data = null; LoadProblem = "The notes file couldn't be opened (damaged, or from another wallet). notes.sealed.bak holds the previous version."; }
        Changed?.Invoke();
    }

    internal string? LoadProblem;

    /// <summary>Drops the decrypted notes (wallet locked, extension off).</summary>
    void Forget() { Data = null; ShowHidden = false; Changed?.Invoke(); }

    NotesData Load()
    {
        LoadProblem = null;
        if (!File.Exists(FilePath)) return new NotesData();
        var plain = Vault!.Unprotect(File.ReadAllBytes(FilePath), "notes");
        return JsonSerializer.Deserialize<NotesData>(plain) ?? new NotesData();
    }

    internal void Save()
    {
        if (Data == null || Vault == null || !Vault.IsUnlocked) throw new InvalidOperationException("Unlock first.");
        var sealedBytes = Vault.Protect(JsonSerializer.SerializeToUtf8Bytes(Data), "notes");
        var tmp = FilePath + ".new";
        using (var s = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) s.Write(sealedBytes);
        if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak", true); else File.Move(tmp, FilePath);
        Changed?.Invoke();
    }

    internal async Task<bool> RevealHiddenAsync()
    {
        if (Vault == null) return false;
        if (!await Vault.ConfirmIdentityAsync("Show your hidden notes.")) return false;
        ShowHidden = true; Changed?.Invoke();
        return true;
    }
}

sealed class NotesTool : ExtensionTool
{
    readonly NotesExtension _x;
    public NotesTool(NotesExtension x) { _x = x; }
    public override string Id => "notes";
    public override string Title => "Secure notes";
    public override string Icon => "NotebookOutline";
    public override string Description => "Private notes and pictures, locked with the Password Wallet";
    public override bool Sensitive => true;
    public override Control CreatePanel() => new NotesPanel(_x);
}

sealed class NotesPanel : UserControl
{
    readonly NotesExtension _x;
    Note? _editing;
    bool _isNew;
    string _search = "", _folder = "";
    string? _message;

    public NotesPanel(NotesExtension x)
    {
        _x = x; MinWidth = 320; MaxWidth = 440;
        void OnChanged() => Dispatcher.UIThread.Post(() => { if (_editing == null || _x.Data == null) Render(); });
        AttachedToVisualTree += (_, _) => { _x.Changed += OnChanged; Render(); };
        DetachedFromVisualTree += (_, _) => { _x.Changed -= OnChanged; _x.ShowHidden = false; };
        AddHandler(PointerMovedEvent, (_, _) => _x.Vault?.Touch(), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, (_, _) => _x.Vault?.Touch(), Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    void Render()
    {
        if (_x.Vault == null) { _editing = null; Content = W.Col(10, W.Header(MaterialIconKind.NotebookOutline, "Secure Notes"), W.Caption("Secure Notes is locked with the Password Wallet's master password. Turn on Password Wallet in Settings › Extensions.")); return; }
        if (!_x.Vault.IsUnlocked || _x.Data == null)
        {
            _editing = null;
            var err = W.Error();
            if (_x.LoadProblem != null) err.Text = _x.LoadProblem;
            var unlock = W.Btn(_x.Vault.IsSetUp ? "Unlock" : "Set up the Password Wallet", async () =>
            {
                if (!_x.Vault.IsSetUp) { _x.Vault.RequestUnlock(); return; }
                if (!await _x.Vault.ConfirmIdentityAsync("Unlock Secure Notes (and the Password Wallet).")) err.Text = "Not unlocked.";
            }, MaterialIconKind.LockOpenVariantOutline, accent: true, name: "Unlock notes");
            unlock.HorizontalAlignment = HorizontalAlignment.Stretch; unlock.HorizontalContentAlignment = HorizontalAlignment.Center;
            Content = W.Col(12, W.Header(MaterialIconKind.NotebookOutline, "Secure Notes is locked",
                _x.Vault.IsSetUp ? "Enter the Password Wallet's master password to read your notes." : "Notes are encrypted with the Password Wallet. Set the wallet up first (it takes a minute)."), unlock, err);
            return;
        }
        Content = _editing != null ? Editor(_editing) : List();
    }

    Control List()
    {
        var d = _x.Data!;
        var search = W.Field("Search notes", _search, "Search");
        search.InnerLeftContent = new Material.Icons.Avalonia.MaterialIcon { Kind = MaterialIconKind.Magnify, Width = 16, Height = 16, Margin = new Thickness(8, 0, 0, 0), Opacity = 0.6 };
        var folders = new List<string> { "All" }; folders.AddRange(d.Folders.OrderBy(f => f));
        var folderBox = new ComboBox { ItemsSource = folders, SelectedItem = _folder.Length == 0 ? "All" : _folder, MinWidth = 100, MaxWidth = 150 };
        if (folderBox.SelectedIndex < 0) folderBox.SelectedIndex = 0;
        AutomationProperties.SetName(folderBox, "Notes folder");
        var list = new StackPanel { Spacing = 4 };
        void Fill()
        {
            list.Children.Clear();
            var q = (search.Text ?? "").Trim();
            var items = d.Notes.Where(n => n.Matches(q) && (_folder.Length == 0 || n.Folder == _folder) && (!n.Hidden || _x.ShowHidden))
                .OrderByDescending(n => n.Pinned).ThenByDescending(n => n.Modified).Take(200).ToList();
            foreach (var n in items) list.Children.Add(Row(n));
            var hiddenCount = d.Notes.Count(n => n.Hidden);
            if (items.Count == 0) list.Children.Add(d.Notes.Count == hiddenCount && !_x.ShowHidden
                ? (hiddenCount > 0 ? W.Empty(MaterialIconKind.EyeLockOutline, "Only hidden notes here", "Use Hidden notes to see them.") : W.Empty(MaterialIconKind.NotebookOutline, "No notes yet", "Notes are encrypted with your wallet password."))
                : W.Empty(MaterialIconKind.Magnify, "Nothing matches", "Try another word or folder."));
        }
        search.TextChanged += (_, _) => { _search = search.Text ?? ""; Fill(); };
        folderBox.SelectionChanged += (_, _) => { _folder = folderBox.SelectedItem as string is { } f && f != "All" ? f : ""; Fill(); };
        Fill();
        var add = W.Btn("New note", () => { _editing = new Note { Folder = _folder }; _isNew = true; Render(); }, MaterialIconKind.Plus, accent: true);
        var hidden = _x.ShowHidden
            ? W.Btn("Hide hidden notes", () => { _x.ShowHidden = false; Render(); }, MaterialIconKind.EyeOffOutline)
            : W.Btn("Hidden notes", async () => { if (!await _x.RevealHiddenAsync()) _message = "Hidden notes stay hidden."; Render(); }, MaterialIconKind.EyeLockOutline, name: "Show hidden notes");
        var msg = W.Caption(_message ?? $"{d.Notes.Count(n => !n.Hidden)} notes" + (d.Notes.Any(n => n.Hidden) ? $" · {d.Notes.Count(n => n.Hidden)} hidden" : ""));
        _message = null;
        return W.Col(8, W.Split(search, folderBox),
            new ScrollViewer { Content = list, MaxHeight = 380, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
            W.Wrap(add, hidden), msg);
    }

    Control Row(Note n)
    {
        var title = new TextBlock { Text = (n.Pinned ? "📌 " : "") + (n.Hidden ? "🔒 " : "") + n.DisplayTitle, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var preview = n.Body.Replace('\n', ' ');
        var sub = W.Caption((preview.Length > 80 ? preview[..80] + "…" : preview) + (n.Images.Count > 0 ? $" · {n.Images.Count} picture{(n.Images.Count == 1 ? "" : "s")}" : "") + (n.Folder.Length > 0 ? " · " + n.Folder : ""));
        sub.MaxLines = 2; sub.TextTrimming = TextTrimming.CharacterEllipsis;
        var b = new Button { Content = W.Col(2, title, sub), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 9) };
        W.Res(b, Button.CornerRadiusProperty, "LedgeRadius");
        AutomationProperties.SetName(b, "Note " + n.DisplayTitle);
        b.Click += (_, _) => { _editing = n; _isNew = false; Render(); };
        return b;
    }

    Control Editor(Note n)
    {
        var title = W.Field("Note title", n.Title, "Title");
        var body = W.Field("Note text", n.Body, "Write here…", multiline: true);
        body.MinHeight = 140; body.MaxHeight = 260;
        var folder = new AutoCompleteBox { Text = n.Folder, ItemsSource = _x.Data!.Folders, FilterMode = AutoCompleteFilterMode.ContainsOrdinal, Watermark = "No folder", MinimumPrefixLength = 0 };
        AutomationProperties.SetName(folder, "Note folder");
        var pinned = new CheckBox { Content = "Pin to the top", IsChecked = n.Pinned };
        AutomationProperties.SetName(pinned, "Note pinned");
        var hidden = new CheckBox { Content = "Hidden (needs the master password again to see)", IsChecked = n.Hidden };
        AutomationProperties.SetName(hidden, "Note hidden");
        var images = new List<NoteImage>(n.Images);
        var strip = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        var err = W.Error();
        void Pictures()
        {
            strip.Children.Clear();
            foreach (var img in images)
            {
                Control thumb;
                try { using var ms = new MemoryStream(img.Data); thumb = new Image { Source = Bitmap.DecodeToWidth(ms, 160), Width = 80, Height = 80, Stretch = Stretch.UniformToFill }; }
                catch { thumb = W.Caption(img.Name); }
                var open = new Button { Content = thumb, Padding = new Thickness(2) };
                AutomationProperties.SetName(open, "Picture " + img.Name);
                open.Click += (_, _) => Viewer(img);
                var del = W.Icon(MaterialIconKind.Close, "Remove picture " + img.Name, () => { images.Remove(img); Pictures(); });
                strip.Children.Add(new StackPanel { Children = { open, del } });
            }
        }
        Pictures();
        var addPic = W.Btn("Add picture…", async () =>
        {
            var f = await _x.Ctx.PickFileAsync("Add a picture to the note", "Pictures", "*.png", "*.jpg", "*.jpeg", "*.gif", "*.bmp", "*.webp");
            if (f == null) return;
            try
            {
                var bytes = await File.ReadAllBytesAsync(f);
                if (bytes.Length > NotesExtension.MaxImageBytes) { err.Text = "That picture is over 8 MB."; return; }
                using (var ms = new MemoryStream(bytes)) _ = new Bitmap(ms); // must be a picture
                images.Add(new NoteImage { Name = Path.GetFileName(f), Data = bytes });
                Pictures();
            }
            catch (Exception ex) { err.Text = "Not a picture Ledge can show: " + ex.Message; }
        }, MaterialIconKind.ImagePlusOutline, name: "Add picture");
        void Save()
        {
            n.Title = (title.Text ?? "").Trim(); n.Body = body.Text ?? ""; n.Folder = (folder.Text ?? "").Trim(); n.Pinned = pinned.IsChecked == true; n.Hidden = hidden.IsChecked == true;
            n.Images = images; n.Modified = DateTime.UtcNow;
            if (n.Title.Length == 0 && n.Body.Trim().Length == 0 && n.Images.Count == 0) { err.Text = "The note is empty."; return; }
            if (n.Folder.Length > 0 && !_x.Data!.Folders.Contains(n.Folder)) _x.Data.Folders.Add(n.Folder);
            if (_isNew) _x.Data!.Notes.Add(n);
            try { _x.Save(); } catch (Exception ex) { err.Text = "Not saved: " + ex.Message; return; }
            _message = "Saved " + n.DisplayTitle + (n.Hidden && !_x.ShowHidden ? " (hidden)" : "") + ".";
            _editing = null; Render();
        }
        var armed = false;
        var del = W.Btn("Delete", () => { }, MaterialIconKind.DeleteOutline, name: "Delete note");
        del.Click += (_, _) =>
        {
            if (!armed) { armed = true; del.Content = "Click again to delete"; return; }
            _x.Data!.Notes.Remove(n); _x.Save(); _message = "Deleted."; _editing = null; Render();
        };
        var buttons = W.Wrap(W.Btn("Save", Save, MaterialIconKind.Check, accent: true, name: "Save note"), W.Btn("Cancel", () => { _editing = null; Render(); }, name: "Cancel note"));
        if (!_isNew) buttons.Children.Add(del);
        return new ScrollViewer
        {
            MaxHeight = 560,
            Content = W.Col(8, W.Text(_isNew ? "New note" : "Edit note", 16, true), title, body, W.Labeled("Folder", folder), pinned, hidden, strip, addPic, buttons, err),
        };
    }

    void Viewer(NoteImage img)
    {
        try
        {
            using var ms = new MemoryStream(img.Data);
            var win = new Window { Title = img.Name, Width = 900, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = new Image { Source = new Bitmap(ms), Stretch = Stretch.Uniform } };
            win.Opened += (_, _) => _x.Ctx.HideFromCapture(win);
            void Close() => win.Close();
            _x.Vault!.Locked += Close;
            win.Closed += (_, _) => { if (_x.Vault != null) _x.Vault.Locked -= Close; };
            win.KeyDown += (_, e) => { if (e.Key == Key.Escape) win.Close(); };
            win.Show();
        }
        catch (Exception ex) { _x.Ctx.Toast("The picture couldn't be shown: " + ex.Message); }
    }
}
