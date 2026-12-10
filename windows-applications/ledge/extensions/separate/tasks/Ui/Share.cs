using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Material.Icons;

namespace Ledge.Ext.Tasks.Ui;

/// <summary>Pictures, PDFs and Tasks files for sharing a task or a project.</summary>
public static class Share
{
    static readonly IBrush Ink = K.Brush("#111827"), Grey = K.Brush("#6B7280"), Line = K.Brush("#E5E7EB");

    static TextBlock T(string s, double size = 13, bool bold = false, IBrush? fg = null) =>
        new() { Text = s, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, Foreground = fg ?? Ink, TextWrapping = TextWrapping.Wrap };

    /// <summary>A neat card of one task with its subtasks (light colours, for any app).</summary>
    public static Control TaskCard(TasksExtension x, TaskItem t, bool withChildren = true)
    {
        var s = x.Store;
        var col = new StackPanel { Spacing = 6 };
        col.Children.Add(T(s.PathOf(t)[1..].Replace("/", "  ›  "), 11.5, fg: Grey));
        col.Children.Add(T(t.Title, 22, true));
        var pills = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
        if (s.Status(t.StatusId) is { } st) pills.Children.Add(K.Pill(st.Name, st.Color, small: false));
        if (s.Category(t.CategoryId) is { } c) pills.Children.Add(K.Pill(c.Name, c.Color, small: false));
        if (t.Priority > 0) pills.Children.Add(K.Pill(K.PriorityNames[t.Priority] + " priority", K.PriorityColors[t.Priority], small: false));
        col.Children.Add(pills);
        if (Fmt.Range(t.Start, t.End) is { Length: > 0 } r) col.Children.Add(T("🕘  " + r, 13));
        if (Store.AlarmTime(t) is { } a && !s.IsFinished(t)) col.Children.Add(T("⏰  " + Fmt.When(a), 13));
        if (withChildren && s.Children(t).Any())
        {
            var (d, n) = s.Progress(t);
            col.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 6) });
            col.Children.Add(T($"Subtasks · {d} of {n} done", 12, true, Grey));
            void Add(TaskItem p, int depth)
            {
                foreach (var ch in s.Children(p))
                {
                    var done = s.IsFinished(ch);
                    var tb = T((done ? "☑  " : "☐  ") + ch.Title + (Fmt.Range(ch.Start, ch.End) is { Length: > 0 } cr ? "   · " + cr : ""), 13);
                    if (done) { tb.Foreground = Grey; }
                    tb.Margin = new Thickness(depth * 20, 0, 0, 0);
                    col.Children.Add(tb);
                    Add(ch, depth + 1);
                }
            }
            Add(t, 0);
        }
        var notes = string.Join("\n\n", t.Notes.Where(b => b.Type == "text").Select(b => s.PlainText(b.Text))).Trim();
        if (notes.Length > 0)
        {
            col.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 6) });
            col.Children.Add(T(notes.Length > 1500 ? notes[..1500] + "…" : notes, 13));
        }
        foreach (var b in t.Notes.Where(b => b.Type == "image").Take(2))
            try { col.Children.Add(new Image { Source = new Bitmap(x.Persist.FullPath(b)), MaxHeight = 260, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform }); } catch { }
        var files = t.Notes.Where(b => b.Type is "file" or "image").Select(b => b.Name).ToList();
        if (files.Count > 0) col.Children.Add(T("📎  " + string.Join(", ", files), 12, fg: Grey));
        foreach (var b in t.Notes.Where(b => b.Type == "signature"))
            col.Children.Add(T($"✍  Signed{(b.Text.Length > 0 ? " by " + b.Text : "")}, {b.SignedAt?.ToLocalTime():d MMM yyyy HH:mm}", 12, fg: Grey));
        col.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 6) });
        col.Children.Add(T($"{s.Key(t)}  ·  {s.Link(t)}", 11, fg: Grey));
        var accent = s.Project(t.ProjectId)?.Color ?? "#2563EB";
        return new Border { Child = col, Background = Brushes.White, Padding = new Thickness(28, 24), Width = 680, BorderThickness = new Thickness(0, 6, 0, 0), BorderBrush = K.Brush(accent) };
    }

    /// <summary>A report of many tasks (for the PDF export).</summary>
    public static Control Report(TasksExtension x, Project? only)
    {
        var s = x.Store;
        var col = new StackPanel { Spacing = 4 };
        col.Children.Add(T(only != null ? only.Name : "All projects", 24, true));
        col.Children.Add(T("Ledge Tasks · " + DateTime.Now.ToString("d MMM yyyy, HH:mm"), 11.5, fg: Grey));
        foreach (var p in only != null ? new[] { only } : s.Projects.ToArray())
        {
            var (d, n) = s.Progress(p);
            col.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 10, 0, 4) });
            col.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { K.Dot(p.Color, 11), T($"{p.Name}  ({p.Key})", 16, true), T($"{d} of {n} done", 12, fg: Grey) } });
            foreach (var t in Exporter.Ordered(s, p))
            {
                var depth = s.Ancestors(t).Count();
                var st = s.Status(t.StatusId);
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(depth * 22, 2, 0, 0) };
                line.Children.Add(T(s.IsFinished(t) ? "☑" : "☐", 13));
                line.Children.Add(T(t.Title, 13, depth == 0));
                if (st != null) line.Children.Add(K.Pill(st.Name, st.Color));
                if (Fmt.Range(t.Start, t.End) is { Length: > 0 } r) line.Children.Add(T(r, 11.5, fg: Grey));
                line.Children.Add(T(s.Key(t), 10.5, fg: Grey));
                col.Children.Add(line);
            }
        }
        return new Border { Child = col, Background = Brushes.White, Padding = new Thickness(32, 28), Width = 760 };
    }

    /// <summary>Draws a control (not on screen) into a picture at 2× for sharp text.</summary>
    public static RenderTargetBitmap Render(Control c, double scale = 2)
    {
        c.Measure(new Size(c.Width > 0 ? c.Width : 800, double.PositiveInfinity));
        c.Arrange(new Rect(c.DesiredSize));
        c.UpdateLayout();
        var px = new PixelSize((int)Math.Ceiling(c.DesiredSize.Width * scale), (int)Math.Ceiling(c.DesiredSize.Height * scale));
        var rtb = new RenderTargetBitmap(px, new Vector(96 * scale, 96 * scale));
        rtb.Render(c);
        return rtb;
    }

    public static async Task SavePictureAsync(TasksExtension x, TaskItem t, Control from, bool pdf)
    {
        var name = Safe($"{x.Store.Key(t)} {t.Title}");
        var path = pdf
            ? await x.Ctx.PickSaveFileAsync("Save as PDF", name + ".pdf", "PDF", "*.pdf")
            : await x.Ctx.PickSaveFileAsync("Save as picture", name + ".png", "PNG picture", "*.png");
        if (path == null) return;
        try
        {
            using var bmp = Render(TaskCard(x, t));
            if (pdf) File.WriteAllBytes(path, Pdf.FromBitmap(bmp));
            else bmp.Save(path);
            x.Ctx.Toast("Saved. Attach it in WhatsApp or mail (opening the folder now).", 5);
            x.Ctx.Open(Path.GetDirectoryName(path)!);
        }
        catch (Exception ex) { x.Ctx.LogError("tasks: share picture", ex); x.Ctx.Toast("Couldn't save: " + ex.Message); }
    }

    public static async Task SaveTasksFileAsync(TasksExtension x, TaskItem t)
    {
        var path = await x.Ctx.PickSaveFileAsync("Save as Tasks file", Safe($"{x.Store.Key(t)} {t.Title}") + ".ledgetasks", "Tasks file", "*.ledgetasks");
        if (path == null) return;
        File.WriteAllBytes(path, Exporter.Pack(x.Store, x.Persist, x.Store.Project(t.ProjectId)!, t));
        x.Ctx.Toast("Saved. Anyone with Ledge Tasks can import it (Settings › Import).", 5);
        x.Ctx.Open(Path.GetDirectoryName(path)!);
    }

    public static string Safe(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, ' ');
        s = s.Trim();
        return s.Length > 60 ? s[..60] : s;
    }
}

/// <summary>A small PDF writer: pictures on A4 pages (a tall picture is split over pages).</summary>
public static class Pdf
{
    public static byte[] FromBitmap(Bitmap bmp)
    {
        var w = bmp.PixelSize.Width; var h = bmp.PixelSize.Height;
        var stride = w * 4;
        var buf = new byte[stride * h];
        var handle = GCHandle.Alloc(buf, GCHandleType.Pinned);
        try { bmp.CopyPixels(new PixelRect(0, 0, w, h), handle.AddrOfPinnedObject(), buf.Length, stride); }
        finally { handle.Free(); }
        var bgra = bmp.Format == PixelFormat.Bgra8888 || bmp.Format == null;
        // A4 at 595x842 pt with 36 pt margins: the picture fills the width
        const double pw = 595, ph = 842, m = 36;
        var scale = (pw - 2 * m) / w;
        var rowsPerPage = (int)Math.Floor((ph - 2 * m) / scale);
        var pages = new List<(int W, int H, byte[] Rgb)>();
        for (var y0 = 0; y0 < h; y0 += rowsPerPage)
        {
            var rows = Math.Min(rowsPerPage, h - y0);
            var rgb = new byte[w * rows * 3];
            for (var y = 0; y < rows; y++)
                for (var xx = 0; xx < w; xx++)
                {
                    var si = (y0 + y) * stride + xx * 4; var di = (y * w + xx) * 3;
                    byte r = bgra ? buf[si + 2] : buf[si], g = buf[si + 1], b = bgra ? buf[si] : buf[si + 2], a = buf[si + 3];
                    // over white (the pixels are premultiplied)
                    rgb[di] = (byte)Math.Min(255, r + 255 - a); rgb[di + 1] = (byte)Math.Min(255, g + 255 - a); rgb[di + 2] = (byte)Math.Min(255, b + 255 - a);
                }
            pages.Add((w, rows, rgb));
        }
        return Write(pages, scale, pw, ph, m);
    }

    static byte[] Write(List<(int W, int H, byte[] Rgb)> pages, double scale, double pw, double ph, double m)
    {
        var ms = new MemoryStream();
        var offsets = new List<long>();
        void S(string s) { var b = Encoding.ASCII.GetBytes(s); ms.Write(b); }
        S("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");
        var n = pages.Count;
        // objects: 1 catalog, 2 pages, then per page: page, content, image
        offsets.Add(ms.Position); S("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets.Add(ms.Position);
        S("2 0 obj\n<< /Type /Pages /Count " + n + " /Kids [" + string.Join(" ", Enumerable.Range(0, n).Select(i => (3 + i * 3) + " 0 R")) + "] >>\nendobj\n");
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        for (var i = 0; i < n; i++)
        {
            var (w, h, rgb) = pages[i];
            int pageId = 3 + i * 3, contId = pageId + 1, imgId = pageId + 2;
            var dw = w * scale; var dh = h * scale;
            offsets.Add(ms.Position);
            S($"{pageId} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pw.ToString(inv)} {ph.ToString(inv)}] /Resources << /XObject << /Im{i} {imgId} 0 R >> >> /Contents {contId} 0 R >>\nendobj\n");
            var content = Encoding.ASCII.GetBytes(string.Format(inv, "q {0:0.###} 0 0 {1:0.###} {2:0.###} {3:0.###} cm /Im{4} Do Q", dw, dh, m, ph - m - dh, i));
            offsets.Add(ms.Position);
            S($"{contId} 0 obj\n<< /Length {content.Length} >>\nstream\n"); ms.Write(content); S("\nendstream\nendobj\n");
            byte[] z;
            using (var zs = new MemoryStream()) { using (var zl = new ZLibStream(zs, CompressionLevel.Optimal, true)) zl.Write(rgb); z = zs.ToArray(); }
            offsets.Add(ms.Position);
            S($"{imgId} 0 obj\n<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {z.Length} >>\nstream\n");
            ms.Write(z); S("\nendstream\nendobj\n");
        }
        var xref = ms.Position;
        S($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) S(o.ToString("D10") + " 00000 n \n");
        S($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }
}

/// <summary>Export a project or everything: Excel, CSV, PDF report, Tasks file, calendar file.</summary>
public static class ExportWindow
{
    public static void Open(TasksExtension x, Project? project, Control? from)
    {
        var s = x.Store;
        Project? scope = project;
        Window? w = null;
        var scopeBox = K.Combo(new Project?[] { null }.Concat(s.Projects).ToList(), scope, p => p == null ? "All projects" : p.Name, p => scope = p, "What to export");
        async Task Go(string kind)
        {
            var baseName = Share.Safe(scope?.Name ?? "Ledge Tasks") + " " + DateTime.Now.ToString("yyyy-MM-dd");
            var tasks = Exporter.Ordered(s, scope).ToList();
            string? path;
            try
            {
                switch (kind)
                {
                    case "xlsx":
                        path = await x.Ctx.PickSaveFileAsync("Export to Excel", baseName + ".xlsx", "Excel", "*.xlsx");
                        if (path == null) return;
                        Xlsx.Write(path, Exporter.Rows(s, tasks)); break;
                    case "csv":
                        path = await x.Ctx.PickSaveFileAsync("Export to CSV", baseName + ".csv", "CSV", "*.csv");
                        if (path == null) return;
                        File.WriteAllText(path, Csv.Write(Exporter.Rows(s, tasks)), new UTF8Encoding(false)); break;
                    case "pdf":
                        path = await x.Ctx.PickSaveFileAsync("PDF report", baseName + ".pdf", "PDF", "*.pdf");
                        if (path == null) return;
                        using (var bmp = Share.Render(Share.Report(x, scope), 1.6)) File.WriteAllBytes(path, Pdf.FromBitmap(bmp));
                        break;
                    case "ics":
                        path = await x.Ctx.PickSaveFileAsync("Calendar file", baseName + ".ics", "Calendar", "*.ics");
                        if (path == null) return;
                        File.WriteAllText(path, Ics.Write(s, tasks), new UTF8Encoding(false)); break;
                    default:
                        if (scope == null) { x.Ctx.Toast("Pick one project for a Tasks file."); return; }
                        path = await x.Ctx.PickSaveFileAsync("Tasks file", baseName + ".ledgetasks", "Tasks file", "*.ledgetasks");
                        if (path == null) return;
                        File.WriteAllBytes(path, Exporter.Pack(s, x.Persist, scope)); break;
                }
                x.Ctx.Toast($"Exported {tasks.Count} task{(tasks.Count == 1 ? "" : "s")}.");
                x.Ctx.Open(Path.GetDirectoryName(path)!);
                w?.Close();
            }
            catch (Exception ex) { x.Ctx.LogError("tasks: export", ex); x.Ctx.Toast("Export failed: " + ex.Message); }
        }
        var buttons = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, Children =
        {
            K.Btn("Excel", () => _ = Go("xlsx"), MaterialIconKind.MicrosoftExcel),
            K.Btn("CSV", () => _ = Go("csv"), MaterialIconKind.FileDelimitedOutline),
            K.Btn("PDF report", () => _ = Go("pdf"), MaterialIconKind.FilePdfBox),
            K.Btn("Calendar (.ics)", () => _ = Go("ics"), MaterialIconKind.CalendarExport),
            K.Btn("Tasks file", () => _ = Go("ledgetasks"), MaterialIconKind.PackageVariantClosed),
        } };
        var body = K.Col(10, K.Text("Export or share", 16, true), K.Label("What"), scopeBox, K.Label("As"), buttons,
            K.Faint("A Tasks file keeps everything (subtasks, notes, pictures, files) and another Ledge user can import it. Excel and CSV open anywhere. The calendar file goes into Google, Outlook or Apple Calendar."),
            K.Btn("Close", () => w!.Close()));
        w = new Window { Title = "Export", Width = 520, SizeToContent = SizeToContent.Height, CanResize = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var bg = new Border { Padding = new Thickness(18), Child = body };
        K.Res(bg, Border.BackgroundProperty, "LedgeSolidBackground");
        w.Content = bg;
        w.Show();
    }
}
