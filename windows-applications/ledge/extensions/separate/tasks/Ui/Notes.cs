using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Polyline = Avalonia.Controls.Shapes.Polyline;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Material.Icons;

namespace Ledge.Ext.Tasks.Ui;

/// <summary>
/// A task's description as blocks: text (headings, lists, **bold**, web links, links to tasks and projects),
/// pictures, files and signatures. Text shows formatted; click it to edit (type "/" to link a task).
/// </summary>
public sealed class NotesEditor : UserControl
{
    readonly TasksExtension _x;
    readonly TaskItem _t;
    readonly StackPanel _blocks = new() { Spacing = 6 };
    Store S => _x.Store;
    string? _editing;

    public NotesEditor(TasksExtension x, TaskItem t)
    {
        _x = x; _t = t;
        var bar = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        bar.Children.Add(K.Btn("Text", () => AddText(""), MaterialIconKind.TextBoxOutline));
        bar.Children.Add(K.Btn("Heading", () => AddText("# "), MaterialIconKind.FormatHeader1));
        bar.Children.Add(K.Btn("List", () => AddText("- "), MaterialIconKind.FormatListBulleted));
        bar.Children.Add(K.Btn("Link", () => AddText("/"), MaterialIconKind.LinkVariant, tip: "Link a project or task (type / to pick), or paste a web link"));
        bar.Children.Add(K.Btn("Picture", () => _ = AddFileAsync(true), MaterialIconKind.ImageOutline, tip: "Add a picture (or paste one with Ctrl+V)"));
        bar.Children.Add(K.Btn("File", () => _ = AddFileAsync(false), MaterialIconKind.Paperclip));
        bar.Children.Add(K.Btn("Signature", () => SignatureWindow.Open(_x, b => { _t.Notes.Add(b); S.Edited(_t); Build(); }), MaterialIconKind.Draw));
        Content = K.Col(8, bar, _blocks);
        AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.V && e.KeyModifiers.HasFlag(KeyModifiers.Control) && _editing == null) { e.Handled = await PasteAsync(); }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
#pragma warning disable CS0618
            if (e.Data.GetFiles() is { } files) foreach (var f in files) if (f.TryGetLocalPath() is { } p) AddPath(p);
#pragma warning restore CS0618
        });
        Build();
    }

    void AddText(string start)
    {
        var b = new Block { Type = "text", Text = start };
        _t.Notes.Add(b); S.Edited(_t);
        _editing = b.Id;
        Build();
    }

    static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };

    async Task AddFileAsync(bool picture)
    {
        var path = picture
            ? await _x.Ctx.PickFileAsync("Add a picture", "Pictures", "*.png", "*.jpg", "*.jpeg", "*.gif", "*.bmp", "*.webp")
            : await _x.Ctx.PickFileAsync("Add a file", "All files", "*.*");
        if (path != null) AddPath(path);
    }

    /// <summary>Copies the file into Tasks when it is small enough, otherwise keeps a link to it.</summary>
    public void AddPath(string path)
    {
        if (Directory.Exists(path)) { _t.Notes.Add(new Block { Type = "file", Path = path, Name = Path.GetFileName(path.TrimEnd('\\', '/')), Linked = true }); S.Edited(_t); Build(); return; }
        if (!File.Exists(path)) return;
        var size = new FileInfo(path).Length;
        var img = ImageExt.Contains(Path.GetExtension(path).ToLowerInvariant());
        var copy = size <= S.Db.Settings.CopyFilesUnderMb * 1024L * 1024L;
        var b = new Block { Type = img ? "image" : "file", Name = Path.GetFileName(path), Size = size, Linked = !copy, Path = copy ? _x.Persist.AddFile(path) : path };
        _t.Notes.Add(b); S.Edited(_t);
        if (!copy) _x.Ctx.Toast($"{b.Name} is over {S.Db.Settings.CopyFilesUnderMb} MB, so Tasks keeps a link to it instead of a copy.", 6);
        Build();
    }

    async Task<bool> PasteAsync()
    {
        var cb = TopLevel.GetTopLevel(this)?.Clipboard;
        if (cb == null) return false;
        try
        {
            var files = await cb.TryGetFilesAsync();
            if (files is { Length: > 0 }) { foreach (var f in files) if (f.TryGetLocalPath() is { } p) AddPath(p); return true; }
            using var bmp = await cb.TryGetBitmapAsync();
            if (bmp != null)
            {
                using var ms = new MemoryStream();
                bmp.Save(ms);
                var name = "pasted " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".png";
                _t.Notes.Add(new Block { Type = "image", Name = name, Size = ms.Length, Path = _x.Persist.AddBytes(ms.ToArray(), name) });
                S.Edited(_t); Build();
                return true;
            }
        }
        catch (Exception ex) { _x.Ctx.LogError("tasks: paste", ex); }
        return false;
    }

    public void Build()
    {
        _blocks.Children.Clear();
        if (_t.Notes.Count == 0)
        {
            var empty = new Border { Padding = new Thickness(10, 12), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = K.Faint("Click to write notes. Paste pictures with Ctrl+V, or drop files here.") };
            K.Res(empty, Border.BorderBrushProperty, "LedgeStroke");
            K.Clickable(empty, () => AddText(""));
            _blocks.Children.Add(empty);
            return;
        }
        foreach (var b in _t.Notes.ToList()) _blocks.Children.Add(Wrap(b, BlockView(b)));
    }

    Control Wrap(Block b, Control inner)
    {
        var tools = K.Row(0,
            K.IconBtn(MaterialIconKind.ArrowUp, "Move up", () => Move(b, -1), 13),
            K.IconBtn(MaterialIconKind.ArrowDown, "Move down", () => Move(b, 1), 13),
            K.IconBtn(MaterialIconKind.DeleteOutline, "Remove", () => { _t.Notes.Remove(b); S.Edited(_t); Build(); }, 13));
        tools.Opacity = 0; tools.VerticalAlignment = VerticalAlignment.Top;
        var g = K.Split(inner, tools);
        var host = new Border { Child = g, Padding = new Thickness(6, 4), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent };
        host.PointerEntered += (_, _) => { tools.Opacity = 1; K.Res(host, Border.BackgroundProperty, "LedgeSubtleFillHover"); };
        host.PointerExited += (_, _) => { tools.Opacity = 0; host.Background = Brushes.Transparent; };
        return host;
    }

    void Move(Block b, int d)
    {
        var i = _t.Notes.IndexOf(b); var j = i + d;
        if (j < 0 || j >= _t.Notes.Count) return;
        _t.Notes.RemoveAt(i); _t.Notes.Insert(j, b); S.Edited(_t); Build();
    }

    Control BlockView(Block b) => b.Type switch
    {
        "image" => ImageView(b),
        "file" => FileView(b),
        "signature" => SignatureView(b),
        _ => _editing == b.Id ? TextEdit(b) : TextView(b),
    };

    Control TextEdit(Block b)
    {
        var box = new TextBox { Text = S.ToEditText(b.Text), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 60, Watermark = "Write… # heading, - list, **bold**, / to link a task or project" };
        Avalonia.Automation.AutomationProperties.SetName(box, "Notes text");
        _ = new LinkPicker(box, S);
        void Commit()
        {
            if (_editing != b.Id) return;
            _editing = null;
            b.Text = S.FromEditText(box.Text ?? "");
            if (b.Text.Trim().Length == 0) _t.Notes.Remove(b);
            S.Edited(_t);
            Build();
        }
        box.LostFocus += (_, _) => Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (!box.IsKeyboardFocusWithin && !box.IsFocused) Commit(); }, TimeSpan.FromMilliseconds(250));
        box.KeyDown += (_, e) => { if (e.Key == Key.Escape) { Commit(); e.Handled = true; } };
        box.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { box.Focus(); box.CaretIndex = box.Text?.Length ?? 0; });
        return K.Col(4, box, K.Faint("Click outside or press Esc when done."));
    }

    static readonly Regex InlineRx = new(@"\*\*(.+?)\*\*|\[\[(t|p|s):([A-Za-z0-9]+)(?:/([A-Za-z0-9]+))?\]\]|(https?://[^\s<>""]+|www\.[^\s<>""]+)", RegexOptions.Compiled);

    Control TextView(Block b)
    {
        var col = new StackPanel { Spacing = 3 };
        foreach (var raw in b.Text.Replace("\r", "").Split('\n'))
        {
            var line = raw;
            double size = 13.5; var bold = false; string? bullet = null;
            if (line.StartsWith("### ")) { line = line[4..]; size = 14; bold = true; }
            else if (line.StartsWith("## ")) { line = line[3..]; size = 15.5; bold = true; }
            else if (line.StartsWith("# ")) { line = line[2..]; size = 17.5; bold = true; }
            else if (line.StartsWith("- ") || line.StartsWith("* ")) { line = line[2..]; bullet = "•"; }
            else if (line.StartsWith("[ ] ") || line.StartsWith("[x] ")) { bullet = line.StartsWith("[x]") ? "☑" : "☐"; line = line[4..]; }
            else if (Regex.Match(line, @"^(\d+)[.)] ") is { Success: true } n) { bullet = n.Groups[1].Value + "."; line = line[n.Length..]; }
            var tb = new SelectableTextBlock { FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap };
            tb.Inlines = Inlines(line);
            if (line.Length == 0) tb.Text = " ";
            col.Children.Add(bullet == null ? tb : K.Row(6, K.Text(bullet, size), tb));
            if (bullet != null) ((StackPanel)col.Children[^1]).Children[1].MaxWidth = 900;
        }
        var host = new Border { Child = col, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Ibeam) };
        ToolTip.SetTip(host, "Click to edit");
        host.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left || e.Handled) return;
            if (col.Children.OfType<SelectableTextBlock>().Any(s => s.SelectionStart != s.SelectionEnd)) return;
            _editing = b.Id; Build();
        };
        return host;
    }

    InlineCollection Inlines(string line)
    {
        var res = new InlineCollection();
        var pos = 0;
        foreach (Match m in InlineRx.Matches(line))
        {
            if (m.Index > pos) res.Add(new Run(line[pos..m.Index]));
            if (m.Groups[1].Success) res.Add(new Run(m.Groups[1].Value) { FontWeight = FontWeight.Bold });
            else if (m.Groups[2].Success)
            {
                var kind = m.Groups[2].Value; var id = m.Groups[3].Value; var sub = m.Groups[4].Success ? m.Groups[4].Value : null;
                res.Add(new InlineUIContainer(LinkChip(kind, id, sub)) { BaselineAlignment = BaselineAlignment.Center });
            }
            else
            {
                var url = m.Groups[5].Value.TrimEnd('.', ',', ')', ';');
                var link = new TextBlock { Text = url, TextDecorations = TextDecorations.Underline, Cursor = new Cursor(StandardCursorType.Hand) };
                K.Res(link, TextBlock.ForegroundProperty, "LedgeAccent");
                link.PointerReleased += (_, e) => { e.Handled = true; _x.Ctx.Open(url.StartsWith("www.") ? "https://" + url : url); };
                res.Add(new InlineUIContainer(link) { BaselineAlignment = BaselineAlignment.Center });
                if (url.Length < m.Groups[5].Value.Length) res.Add(new Run(m.Groups[5].Value[url.Length..]));
            }
            pos = m.Index + m.Length;
        }
        if (pos < line.Length) res.Add(new Run(line[pos..]));
        return res;
    }

    Control LinkChip(string kind, string id, string? sub)
    {
        var label = S.LinkLabel(kind, id, sub);
        var color = kind == "t" ? "#16A34A" : "#7C3AED";
        var t = kind == "t" ? S.Task(id) : null;
        if (t != null) label = S.PathOf(t) + "  " + S.Key(t);
        var chip = K.Pill(label, color, small: false);
        if (t != null && S.IsFinished(t)) ((TextBlock)chip.Child!).TextDecorations = TextDecorations.Strikethrough;
        chip.Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(chip, kind == "t" ? "Open this task" : "Open this project");
        chip.PointerReleased += (_, e) =>
        {
            e.Handled = true;
            if (t != null) _x.OpenTask(t);
            else if (S.Project(id) is { } p) _x.OpenBig("list", p.Id);
        };
        return chip;
    }

    Control ImageView(Block b)
    {
        var path = _x.Persist.FullPath(b);
        Control pic;
        try
        {
            var bmp = new Bitmap(path);
            var img = new Image { Source = bmp, MaxHeight = 320, MaxWidth = 560, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Cursor = new Cursor(StandardCursorType.Hand) };
            ToolTip.SetTip(img, "Open the picture");
            img.PointerReleased += (_, _) => _x.Ctx.Open(path);
            pic = new Border { Child = img, CornerRadius = new CornerRadius(8), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left };
        }
        catch { pic = K.Dim("The picture can't be shown (missing: " + b.Name + ")."); }
        return K.Col(3, pic, K.Faint(b.Name + (b.Linked ? " · linked" : "")));
    }

    Control FileView(Block b)
    {
        var path = _x.Persist.FullPath(b);
        var exists = File.Exists(path) || Directory.Exists(path);
        var ext = Path.GetExtension(b.Name).TrimStart('.').ToUpperInvariant();
        var tile = new Border { Width = 34, Height = 38, CornerRadius = new CornerRadius(6), Background = K.Soft("#DC2626", 0x22), Child = new TextBlock { Text = ext.Length is > 0 and <= 4 ? ext : "FILE", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = K.Brush("#B91C1C"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        var info = K.Col(2, K.Text(b.Name, 13, true), K.Faint((b.Size > 0 ? Size(b.Size) + " · " : "") + (b.Linked ? "link to a file on this PC" : "copy kept in Tasks") + (exists ? "" : " · missing")));
        var open = K.Link("Open", () => _x.Ctx.Open(path));
        var folder = K.Link("Show in folder", () => _x.Ctx.Open(Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path));
        var g = K.Row(10, tile, info, open, folder);
        var card = K.Card(g);
        card.HorizontalAlignment = HorizontalAlignment.Left;
        return card;
    }

    Control SignatureView(Block b)
    {
        var col = K.Col(2, K.Faint("Signed by"));
        if (b.Path.Length > 0 && File.Exists(_x.Persist.FullPath(b)))
        {
            try { col.Children.Add(new Image { Source = new Bitmap(_x.Persist.FullPath(b)), Height = 70, HorizontalAlignment = HorizontalAlignment.Left }); } catch { }
        }
        if (b.Text.Length > 0)
        {
            var name = new TextBlock { Text = b.Text, FontSize = 26, FontStyle = FontStyle.Italic, FontFamily = new FontFamily("Segoe Script,Brush Script MT,Lucida Handwriting,cursive"), Foreground = K.Brush("#1E3A8A") };
            col.Children.Add(name);
        }
        var line = new Border { Height = 1, Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        K.Res(line, Border.BackgroundProperty, "LedgeStroke");
        col.Children.Add(line);
        col.Children.Add(K.Faint("signed " + (b.SignedAt?.ToLocalTime().ToString("d MMM yyyy, HH:mm") ?? "")));
        return col;
    }

    static string Size(long n) => n >= 1 << 20 ? $"{n / 1048576.0:0.0} MB" : n >= 1024 ? $"{n / 1024.0:0} KB" : $"{n} bytes";
}

/// <summary>Sign with the mouse (or pen), or as a typed name stamp.</summary>
public sealed class SignatureWindow : Window
{
    public static void Open(TasksExtension x, Action<Block> done) => new SignatureWindow(x, done).Show();

    readonly List<List<Point>> _strokes = new();
    readonly Canvas _pad = new() { Background = Brushes.White, Height = 170, ClipToBounds = true };

    SignatureWindow(TasksExtension x, Action<Block> done)
    {
        Title = "Signature"; Width = 520; SizeToContent = SizeToContent.Height; CanResize = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var name = K.Field("Your name", x.Store.Db.Settings.SignatureName, "Your name (for the stamp)");
        List<Point>? cur = null;
        _pad.PointerPressed += (_, e) => { cur = new List<Point> { e.GetPosition(_pad) }; _strokes.Add(cur); e.Pointer.Capture(_pad); Redraw(); };
        _pad.PointerMoved += (_, e) => { if (cur == null) return; cur.Add(e.GetPosition(_pad)); Redraw(); };
        _pad.PointerReleased += (_, e) => { cur = null; e.Pointer.Capture(null); };
        var padBorder = new Border { Child = _pad, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), ClipToBounds = true };
        K.Res(padBorder, Border.BorderBrushProperty, "LedgeStroke");
        void Finish()
        {
            var nm = (name.Text ?? "").Trim();
            if (_strokes.Count == 0 && nm.Length == 0) return;
            x.Store.Db.Settings.SignatureName = nm;
            var b = new Block { Type = "signature", Text = nm, SignedAt = DateTime.UtcNow, Name = "signature.png" };
            if (_strokes.Count > 0)
            {
                var size = new PixelSize((int)Math.Max(10, _pad.Bounds.Width), (int)Math.Max(10, _pad.Bounds.Height));
                using var rtb = new RenderTargetBitmap(size);
                _pad.Background = Brushes.Transparent;
                rtb.Render(_pad);
                using var ms = new MemoryStream();
                rtb.Save(ms);
                b.Path = x.Persist.AddBytes(ms.ToArray(), "signature.png");
            }
            Close();
            done(b);
        }
        var buttons = K.Row(8, K.Btn("Clear", () => { _strokes.Clear(); Redraw(); }), K.Btn("Cancel", Close), K.Btn("Add signature", Finish, accent: true));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var body = K.Col(10, K.Text("Sign here", 15, true), K.Dim("Draw with the mouse or a pen. You can also type your name: it shows as a handwritten stamp with the date."), padBorder, name, buttons);
        var bg = new Border { Padding = new Thickness(18), Child = body };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        Content = bg;
    }

    void Redraw()
    {
        _pad.Children.Clear();
        foreach (var s in _strokes)
        {
            if (s.Count == 1) s.Add(s[0] + new Point(0.5, 0.5));
            _pad.Children.Add(new Polyline { Points = s.ToList(), Stroke = K.Brush("#1E3A8A"), StrokeThickness = 2.4, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round });
        }
    }
}
