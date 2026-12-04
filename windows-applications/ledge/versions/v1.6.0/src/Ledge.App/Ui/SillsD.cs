using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Selected text (any app)
/// <summary>
/// Appears when text is selected in another app. Shows a live result on the bar (e.g. "3.11 mi") and quick actions;
/// results can replace the selection in place.
/// </summary>
public sealed class SelectionSill : Sill
{
    public override string Id => "selection";
    public override string Title => "Selected text";
    public override MaterialIconKind Icon => MaterialIconKind.FormatTextVariantOutline;
    public override bool IsRelevant => AppHost.Selection != null;
    public override bool IsLive => AppHost.Selection != null;

    static string? Text => AppHost.Selection?.Text;

    static double? CachedRate(string pair)
    {
        var parts = pair.Split('>');
        var t = AppHost.Currency.Cached(parts[0]);
        if (t == null) { _ = AppHost.Currency.GetRatesAsync(parts[0]).ContinueWith(_ => { }); return null; }
        return t.Rates.TryGetValue(parts[1], out var r) ? r : null;
    }

    static SelectionInsight.Insight Insight() => SelectionInsight.Analyze(Text ?? "", CachedRate, AppHost.Settings.FavoriteCurrencies);

    public override string? BarText
    {
        get
        {
            var t = Text;
            if (t == null) return null;
            var insight = Insight();
            if (insight.Kind is SelectionInsight.Kind.Quantity or SelectionInsight.Kind.Money) return "= " + insight.BarText;
            var preview = t.Trim().Replace('\n', ' ');
            return (preview.Length > 18 ? "“" + preview[..17] + "…”" : "“" + preview + "”") + (insight.BarText is { } b ? " · " + b : "");
        }
    }

    /// <summary>Puts text over the current selection in the app it came from, then restores the clipboard.</summary>
    public static async Task ReplaceSelection(string text)
    {
        var previous = await AppHost.Platform.GetClipboardTextAsync();
        App.Bar?.OpenFlyout?.Hide();
        await AppHost.Platform.PasteAsync(new ClipItem { Kind = ClipKind.Text, Text = text }, "");
        if (previous != null)
        {
            await Task.Delay(700);
            await AppHost.Platform.SetClipboardTextAsync(previous);
        }
    }

    public override Control CreateInline(bool vertical)
    {
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        void Rebuild()
        {
            p.Children.Clear();
            var t = Text;
            if (t == null) return;
            var kind = Insight().Kind;
            Button B(MaterialIconKind icon, string tip, Action a) { var b = U.IconButton(icon, tip, a); b.Classes.Add("bar"); return b; }
            p.Children.Add(B(MaterialIconKind.ContentCopy, "Copy selection", () => _ = U.Copy(t, "Selection")));
            switch (kind)
            {
                case SelectionInsight.Kind.Url:
                    p.Children.Add(B(MaterialIconKind.OpenInNew, "Open link", () => AppHost.Platform.Open(t.Trim())));
                    p.Children.Add(B(MaterialIconKind.Qrcode, "QR code and short link", () => App.Bar?.ShowPanel("url")));
                    break;
                case SelectionInsight.Kind.Quantity:
                case SelectionInsight.Kind.Money:
                    p.Children.Add(B(MaterialIconKind.ScaleBalance, "All conversions", () => App.Bar?.ShowPanel("units")));
                    break;
                case SelectionInsight.Kind.Json:
                    p.Children.Add(B(MaterialIconKind.CodeJson, "Format JSON in place", () => _ = ReplaceSelection(DevTools.FormatJson(t))));
                    break;
                case SelectionInsight.Kind.Base64:
                case SelectionInsight.Kind.Escaped:
                case SelectionInsight.Kind.Xml:
                    p.Children.Add(B(MaterialIconKind.CodeBraces, "Developer tools", () => App.Bar?.ShowPanel("devtools")));
                    break;
            }
            p.Children.Add(B(MaterialIconKind.FormatLetterCase, "Text tools", () => App.Bar?.ShowPanel("text")));
            p.Children.Add(B(MaterialIconKind.TextSearch, "Find in selection", () => App.Bar?.ShowPanel("finder")));
            if (!string.IsNullOrEmpty(AppHost.Settings.AiApiKeyProtected))
                p.Children.Add(B(MaterialIconKind.CreationOutline, "AI: fix grammar in place", () => _ = AiReplace("Fix grammar")));
        }
        Rebuild();
        return U.WhileAttached(p, () => { AppHost.SelectionChanged += Rebuild; Rebuild(); }, () => AppHost.SelectionChanged -= Rebuild);
    }

    static async Task AiReplace(string action)
    {
        var t = Text;
        if (t == null) return;
        try
        {
            Toast.Show("Working…");
            var result = await AppHost.Ai.RunAsync(AppHost.Settings.AiEndpoint, AppHost.AiKey, AppHost.Settings.AiModel, AiClient.Prompts[action], t);
            await ReplaceSelection(result);
        }
        catch (Exception ex) { Toast.Show(ex.Message, true); }
    }

    public override Control CreatePanel()
    {
        var t = Text;
        if (t == null)
            return U.Col(8, U.Text("Select text in any app and its actions appear here and on the bar: conversions, link tools, JSON formatting, text and AI tools."),
                U.Caption(OperatingSystem.IsWindows() ? "Works with apps that support Windows accessibility (most do: browsers, Office, Notepad, VS Code)." : "Only available on Windows."));
        var insight = Insight();
        var output = U.Input("Result", multiline: true, height: 120);
        output.IsReadOnly = true;
        Button Act(string label, Func<string, string> f) => U.Btn(label, () =>
        {
            try { output.Text = f(t); } catch (FormatException ex) { output.Text = "⚠ " + ex.Message; }
        });
        var actions = U.Wrap();
        if (insight.Kind == SelectionInsight.Kind.Quantity && UnitConverter.Parse(t) is { } q)
            foreach (var c in UnitConverter.ConvertAll(q.Value, q.From).Take(8))
                actions.Children.Add(U.Btn(c.Display, () => output.Text = UnitConverter.Format(c.Value) + " " + c.Unit.Symbol));
        if (insight.Kind == SelectionInsight.Kind.Json)
        {
            actions.Children.Add(Act("Format", x => DevTools.FormatJson(x)));
            actions.Children.Add(Act("Minify", x => DevTools.FormatJson(x, Indent.Minified)));
            actions.Children.Add(Act("Sort keys", x => DevTools.SortJson(x)));
            actions.Children.Add(Act("To YAML", DevTools.JsonToYaml));
        }
        if (insight.Kind == SelectionInsight.Kind.Xml) actions.Children.Add(Act("Format XML", x => DevTools.FormatXml(x)));
        if (insight.Kind == SelectionInsight.Kind.Base64) actions.Children.Add(Act("Decode Base64", DevTools.Base64Decode));
        if (insight.Kind == SelectionInsight.Kind.Escaped) actions.Children.Add(Act("Unescape", DevTools.Unescape));
        foreach (var a in new[] { "UPPERCASE", "lowercase", "Title Case", "Sentence case", "Trim lines", "Sort lines" })
            actions.Children.Add(Act(a, x => TextTools.Apply(a, x)));
        if (!string.IsNullOrEmpty(AppHost.Settings.AiApiKeyProtected))
            foreach (var a in AiClient.Prompts.Keys)
                actions.Children.Add(U.BtnAsync("✨ " + a, async () => output.Text = await AppHost.Ai.RunAsync(AppHost.Settings.AiEndpoint, AppHost.AiKey, AppHost.Settings.AiModel, AiClient.Prompts[a], t)));

        var stats = TextTools.Count(t);
        return U.Col(8,
            U.Caption($"From {AppHost.Selection?.ProcessExe ?? "another app"} · {stats.Words} words · {stats.Characters} characters"),
            U.Card(new TextBlock { Text = t.Length > 600 ? t[..600] + "…" : t, TextWrapping = TextWrapping.Wrap, MaxHeight = 140 }),
            actions, output,
            U.Row(8,
                U.BtnAsync("Replace selection", () => ReplaceSelection(output.Text ?? ""), MaterialIconKind.SwapHorizontal, accent: true),
                U.BtnAsync("Copy result", () => U.Copy(output.Text ?? "", "Result"), MaterialIconKind.ContentCopy)));
    }
}

// =========================================================================== Text finder
public sealed class FinderSill : Sill
{
    public override string Id => "finder";
    public override string Title => "Find in text";
    public override MaterialIconKind Icon => MaterialIconKind.TextSearch;
    public static string? DroppedFile;

    public override bool AcceptDrop(IReadOnlyList<string> files)
    {
        if (files.Count != 1) return false;
        var ext = Path.GetExtension(files[0]).ToLowerInvariant();
        if (!(FileTools.IsText(files[0]) || ext is ".docx" or ".pdf")) return false;
        DroppedFile = files[0];
        return true;
    }

    public override Control CreatePanel()
    {
        var source = U.Input("Text to search (selection, clipboard, or drop a .txt/.docx/.pdf on the bar)", multiline: true, height: 110);
        var query = U.Input("Find…");
        var mode = U.Combo(new[] { "Exact words", "Regular expression", "Similar spelling" });
        var matchCase = new CheckBox { Content = "Match case" };
        var whole = new CheckBox { Content = "Whole word" };
        var results = U.Col(4);
        var summary = U.Caption("");
        var origin = U.Caption("");

        source.AttachedToVisualTree += async (_, _) =>
        {
            if (DroppedFile != null)
            {
                try { source.Text = await Task.Run(() => TextSearch.ReadDocument(DroppedFile)); origin.Text = "From " + Path.GetFileName(DroppedFile); }
                catch (Exception ex) { origin.Text = "Couldn't read the file: " + ex.Message; }
                DroppedFile = null;
                return;
            }
            source.Text = await AppHost.SuggestedTextAsync();
            origin.Text = AppHost.Selection != null ? "From your selection" : "From the clipboard";
        };

        void Run()
        {
            results.Children.Clear();
            if (string.IsNullOrEmpty(query.Text)) { summary.Text = ""; return; }
            try
            {
                var m = mode.SelectedIndex switch { 1 => SearchMode.Regex, 2 => SearchMode.Similar, _ => SearchMode.Literal };
                var hits = TextSearch.Find(source.Text ?? "", query.Text, m, matchCase.IsChecked == true, whole.IsChecked == true, max: 200);
                summary.Text = hits.Count == 0 ? "No matches" : $"{hits.Count} match{(hits.Count == 1 ? "" : "es")}";
                foreach (var h in hits.Take(100))
                {
                    var b = new Button { Classes = { "row" }, HorizontalAlignment = HorizontalAlignment.Stretch,
                        Content = U.Col(0, U.Caption($"Line {h.Line}" + (m == SearchMode.Similar ? $" · {h.Score:P0} similar" : "")), new TextBlock { Text = h.Context, TextWrapping = TextWrapping.Wrap }) };
                    b.Click += (_, _) =>
                    {
                        source.Focus();
                        source.SelectionStart = h.Index;
                        source.SelectionEnd = h.Index + h.Length;
                        source.CaretIndex = h.Index + h.Length;
                    };
                    results.Children.Add(b);
                }
            }
            catch (FormatException ex) { summary.Text = ex.Message; }
        }
        query.TextChanged += (_, _) => Run();
        mode.SelectionChanged += (_, _) => Run();
        matchCase.IsCheckedChanged += (_, _) => Run();
        whole.IsCheckedChanged += (_, _) => Run();
        source.TextChanged += (_, _) => Run();
        return U.Col(8, origin, source, query, U.Wrap(mode, matchCase, whole), summary, results);
    }
}

// =========================================================================== Files: zip, PDF, text
public sealed class FilesSill : Sill
{
    public override string Id => "files";
    public override string Title => "File tools";
    public override MaterialIconKind Icon => MaterialIconKind.FolderZipOutline;
    public static readonly List<string> Files = new();

    public override bool AcceptDrop(IReadOnlyList<string> files)
    {
        if (!files.Any(f => FileTools.IsZip(f) || FileTools.IsPdf(f) || FileTools.IsText(f) || Directory.Exists(f))) return false;
        Files.Clear();
        Files.AddRange(files);
        return true;
    }

    public override Control CreatePanel()
    {
        var list = U.Col(2);
        var actions = U.Col(8);
        var result = U.Col(4);
        var password = U.Input("Password");
        password.PasswordChar = '•';
        var pages = U.Input("Pages, e.g. 1-3, 5");

        void Done(IEnumerable<string> outputs)
        {
            result.Children.Clear();
            foreach (var o in outputs) result.Children.Add(U.Btn(Path.GetFileName(o.TrimEnd('\\', '/')), () => AppHost.Platform.ShowInFolder(o), MaterialIconKind.FolderOpenOutline));
            Toast.Show("Done. Saved next to the original.");
        }

        async Task Run(Func<IReadOnlyList<string>> op) { var files = Files.ToList(); Done(await Task.Run(op)); }

        void Render()
        {
            list.Children.Clear();
            actions.Children.Clear();
            if (Files.Count == 0) { list.Children.Add(U.Caption("Drag files onto the bar, or choose them. Zip: view, extract, create. PDF: merge, split, pick pages, add or remove a password. Text: change encoding or line endings.")); return; }
            foreach (var f in Files)
            {
                string info;
                try
                {
                    info = Directory.Exists(f) ? "folder"
                        : FileTools.IsZip(f) ? $"{FileTools.ListZip(f).Count} files inside"
                        : FileTools.IsPdf(f) ? $"{PdfTools.PageCount(f)} pages"
                        : FileTools.IsText(f) ? FileTools.DescribeText(f)
                        : Bytes.Format(new FileInfo(f).Length);
                }
                catch (Exception ex) { info = ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ? "password protected" : ex.Message; }
                list.Children.Add(U.Row(6, U.Icon(FileTools.IsPdf(f) ? MaterialIconKind.FilePdfBox : FileTools.IsZip(f) ? MaterialIconKind.FolderZip : MaterialIconKind.FileOutline, 16), U.Text(Path.GetFileName(f.TrimEnd('\\', '/'))), U.Caption(info)));
            }
            var pdfs = Files.Where(FileTools.IsPdf).ToList();
            var zips = Files.Where(FileTools.IsZip).ToList();
            var texts = Files.Where(FileTools.IsText).ToList();

            if (zips.Count == 1)
            {
                var entries = U.Col(0);
                foreach (var e in FileTools.ListZip(zips[0]).Take(50)) entries.Children.Add(U.Caption($"{e.Name}  ({Bytes.Format(e.Size)})"));
                actions.Children.Add(U.Card(U.Col(6, U.Text("Zip contents"), entries, U.BtnAsync("Extract here", () => Run(() => new[] { FileTools.ExtractZip(zips[0]) }), MaterialIconKind.PackageVariant, accent: true))));
            }
            actions.Children.Add(U.BtnAsync("Compress into .zip", () => Run(() => new[] { FileTools.CreateZip(Files.ToList()) }), MaterialIconKind.FolderZipOutline));
            if (pdfs.Count >= 2) actions.Children.Add(U.BtnAsync($"Merge {pdfs.Count} PDFs", () => Run(() => new[] { PdfTools.Merge(pdfs) }), MaterialIconKind.FileDocumentMultipleOutline, accent: true));
            if (pdfs.Count == 1)
            {
                var p = pdfs[0];
                actions.Children.Add(U.Card(U.Col(6, U.Text("PDF"),
                    U.Wrap(U.BtnAsync("Split into pages", () => Run(() => PdfTools.Split(p)), MaterialIconKind.FileDocumentMultiple)),
                    U.Row(6, pages, U.BtnAsync("Extract pages", () => Run(() => new[] { PdfTools.ExtractPages(p, pages.Text ?? "") }), MaterialIconKind.FileExport)),
                    U.Row(6, password,
                        U.BtnAsync("Protect", () => Run(() => new[] { PdfTools.Protect(p, password.Text ?? "") }), MaterialIconKind.Lock),
                        U.BtnAsync("Unlock", () => Run(() => new[] { PdfTools.Unlock(p, password.Text ?? "") }), MaterialIconKind.LockOpenVariant)))));
            }
            if (texts.Count > 0)
            {
                actions.Children.Add(U.Card(U.Col(6, U.Text("Text files"), U.Wrap(
                    U.BtnAsync("To UTF-8", () => Run(() => texts.Select(t => FileTools.ConvertText(t, new System.Text.UTF8Encoding(false), null)).ToList())),
                    U.BtnAsync("To UTF-16", () => Run(() => texts.Select(t => FileTools.ConvertText(t, System.Text.Encoding.Unicode, null)).ToList())),
                    U.BtnAsync("Windows line endings (CRLF)", () => Run(() => texts.Select(t => FileTools.ConvertText(t, null, LineEnding.CRLF)).ToList())),
                    U.BtnAsync("Unix line endings (LF)", () => Run(() => texts.Select(t => FileTools.ConvertText(t, null, LineEnding.LF)).ToList()))))));
            }
        }
        Render();
        return U.Col(8,
            U.Row(8,
                U.BtnAsync("Choose files…", async () => { var p = await LauncherSill.PickFiles(); if (p.Count > 0) { Files.Clear(); Files.AddRange(p); Render(); } }, MaterialIconKind.FileMultipleOutline),
                U.Btn("Clear", () => { Files.Clear(); result.Children.Clear(); Render(); })),
            list, actions, result,
            U.Caption("Results go next to the originals with a suffix. Nothing is overwritten."));
    }
}

// =========================================================================== Upcoming meetings (calendar feeds)
public sealed class MeetingsSill : Sill
{
    public override string Id => "meetings";
    public override string Title => "Upcoming meetings";
    public override MaterialIconKind Icon => MaterialIconKind.CalendarClock;

    static readonly CalendarFeedService Service = new();
    static IReadOnlyList<CalendarEvent> _events = Array.Empty<CalendarEvent>();
    static IReadOnlyList<string> _errors = Array.Empty<string>();
    static DateTime _lastLoad = DateTime.MinValue;
    static readonly HashSet<string> Alerted = new();
    static bool _loading;

    static MeetingsSill() => AppHost.Tick += OnTick;

    static void OnTick()
    {
        if (AppHost.Settings.CalendarFeeds.Count == 0 || !AppHost.Settings.EnabledSills.Contains("meetings")) return;
        if (!_loading && DateTime.Now - _lastLoad > TimeSpan.FromMinutes(15)) _ = Reload();
        foreach (var e in _events.Where(e => !e.AllDay && e.Start <= DateTime.Now.AddMinutes(1) && e.Start > DateTime.Now.AddMinutes(-2)))
            if (Alerted.Add(e.Uid + e.Start.Ticks)) MeetingAlert(e);
    }

    public static async Task Reload()
    {
        _loading = true;
        try
        {
            (_events, _errors) = await Service.LoadAsync(AppHost.Settings.CalendarFeeds, DateTime.Today, DateTime.Today.AddDays(8));
            _lastLoad = DateTime.Now;
        }
        catch (Exception ex) { _errors = new[] { ex.Message }; Log.Error("calendar", ex); }
        finally { _loading = false; }
    }

    static void MeetingAlert(CalendarEvent e)
    {
        var reminder = new Reminder { Text = e.Summary + (e.JoinUrl is { } u ? "\n" + u : ""), Created = e.Start.AddMinutes(-1), Due = e.Start };
        if (e.Tentative || AppHost.Settings.ReminderStyle == ReminderStyle.Popup) Toast.Show($"Starting now: {e.Summary}", seconds: 10);
        else ReminderAlert.Show(reminder);
    }

    static CalendarEvent? Next => _events.FirstOrDefault(e => !e.AllDay && e.End > DateTime.Now);

    public override bool IsRelevant => Next is { } n && n.Start - DateTime.Now < TimeSpan.FromMinutes(30);
    public override bool IsLive => IsRelevant;

    public override string? BarText
    {
        get
        {
            var n = Next;
            if (n == null || n.Start - DateTime.Now > TimeSpan.FromMinutes(30)) return null;
            var title = n.Summary.Length > 22 ? n.Summary[..21] + "…" : n.Summary;
            var mins = (int)Math.Ceiling((n.Start - DateTime.Now).TotalMinutes);
            return mins > 0 ? $"{title} in {mins} min" : $"{title} now";
        }
    }

    public override Control CreateInline(bool vertical)
    {
        var join = U.IconButton(MaterialIconKind.Video, "Join meeting", () => { if (Next?.JoinUrl is { } u) AppHost.Platform.Open(u); });
        join.Classes.Add("bar");
        return U.Live(join, () => join.IsVisible = IsRelevant && Next?.JoinUrl != null);
    }

    public override Control CreatePanel()
    {
        var list = U.Col(6);
        var feeds = U.Col(4);
        var feed = U.Input("Paste a private iCal address"); feed.Width = 300;
        var status = U.Caption("");

        void Render()
        {
            list.Children.Clear();
            if (AppHost.Settings.CalendarFeeds.Count == 0)
                list.Children.Add(U.Caption("Add your calendar's private iCal address to see upcoming meetings on the bar, get an alert when they start, and join Teams, Zoom, Meet or Webex calls in one click."));
            foreach (var g in _events.Where(e => e.End > DateTime.Now).GroupBy(e => e.Start.Date).Take(7))
            {
                list.Children.Add(U.Caption(g.Key == DateTime.Today ? "Today" : g.Key == DateTime.Today.AddDays(1) ? "Tomorrow" : g.Key.ToString("dddd d MMM")));
                foreach (var e in g)
                {
                    var row = new DockPanel();
                    if (e.JoinUrl is { } url)
                    {
                        var j = U.Btn("Join " + MeetingLinks.Service(url), () => AppHost.Platform.Open(url), MaterialIconKind.Video, accent: e.Start - DateTime.Now < TimeSpan.FromMinutes(10));
                        DockPanel.SetDock(j, Avalonia.Controls.Dock.Right);
                        row.Children.Add(j);
                    }
                    row.Children.Add(U.Col(0, U.Text(e.Summary + (e.Tentative ? " (tentative)" : "")), U.Caption(e.AllDay ? "All day" : $"{e.Start:t} – {e.End:t}" + (e.Location.Length > 0 && !e.Location.StartsWith("http") ? " · " + e.Location : ""))));
                    list.Children.Add(U.Card(row));
                }
            }
            status.Text = _errors.Count > 0 ? "Problems: " + string.Join("; ", _errors) : _lastLoad == DateTime.MinValue ? "" : $"Updated {_lastLoad:t}";
            feeds.Children.Clear();
            foreach (var f in AppHost.Settings.CalendarFeeds.ToList())
            {
                var host = Uri.TryCreate(CalendarFeedService.Normalize(f), UriKind.Absolute, out var u) ? u.Host : f;
                feeds.Children.Add(U.Row(6, U.Icon(MaterialIconKind.Calendar, 14), U.Text(host), U.IconButton(MaterialIconKind.Close, "Remove", () => { AppHost.Settings.CalendarFeeds.Remove(f); AppHost.SaveSettings(); Render(); }, 14)));
            }
        }
        Render();
        return U.Col(8, list, status,
            U.Row(8, U.BtnAsync("Refresh", async () => { await Reload(); Render(); }, MaterialIconKind.Refresh)),
            U.Separator(), U.Caption("Calendars"), feeds,
            U.Row(6, feed, U.BtnAsync("Add", async () =>
            {
                var url = CalendarFeedService.Normalize(feed.Text ?? "");
                if (!Uri.TryCreate(url, UriKind.Absolute, out _)) throw new FormatException("That isn't a web address.");
                AppHost.Settings.CalendarFeeds.Add(url);
                AppHost.SaveSettings();
                feed.Text = "";
                await Reload();
                Render();
            }, MaterialIconKind.Plus)),
            U.Caption("Outlook: Settings → Calendar → Shared calendars → Publish a calendar → ICS link. Google: Calendar settings → your calendar → Secret address in iCal format. The address stays on this PC."));
    }
}
