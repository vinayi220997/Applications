using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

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
