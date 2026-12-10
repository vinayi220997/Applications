using Ledge.App;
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
            if (AppHost.AiWritingReady)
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
            var result = await AppHost.AiWriteAsync(AiClient.Prompts[action], t);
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
        if (AppHost.AiWritingReady)
            foreach (var a in AiClient.Prompts.Keys)
                actions.Children.Add(U.BtnAsync("✨ " + a, async () => output.Text = await AppHost.AiWriteAsync(AiClient.Prompts[a], t)));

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
