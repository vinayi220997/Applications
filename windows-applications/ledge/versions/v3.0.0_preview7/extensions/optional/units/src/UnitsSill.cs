using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Units & currency
public sealed class UnitsSill : Sill
{
    public override string Id => "units";
    public override string Title => "Unit & currency converter";
    public override MaterialIconKind Icon => MaterialIconKind.ScaleBalance;

    public override Control CreatePanel()
    {
        var input = U.Input("Try 5 km, 72 °F, 3.5 lb to kg, 100 USD, €20 to INR");
        var results = U.Col(4);
        var status = U.Caption("");
        CancellationTokenSource? cts = null;

        Control ResultRow(string text, string copy)
        {
            var b = new Button { Classes = { "row" }, Content = U.Row(8, U.Icon(MaterialIconKind.ContentCopy, 14), U.Text(text, 14)), HorizontalAlignment = HorizontalAlignment.Stretch };
            ToolTip.SetTip(b, "Copy " + copy);
            b.Click += async (_, _) => await U.Copy(copy, copy);
            return b;
        }

        async Task Update()
        {
            cts?.Cancel();
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            results.Children.Clear();
            status.Text = "";
            var t = input.Text ?? "";
            if (string.IsNullOrWhiteSpace(t)) { status.Text = "Copied text with a quantity is filled in automatically."; return; }

            if (UnitConverter.Parse(t) is { } q)
            {
                var list = q.To != null ? new[] { new Conversion(q.From.Category, UnitConverter.Convert(q.Value, q.From, q.To), q.To) } : UnitConverter.ConvertAll(q.Value, q.From).ToArray();
                var smart = UnitConverter.SmartTarget(q.From);
                status.Text = $"{UnitConverter.Format(q.Value)} {q.From.Symbol} ({q.From.Name}) · {q.From.Category}";
                foreach (var c in list.OrderByDescending(c => c.Unit == smart))
                    results.Children.Add(ResultRow($"{c.Display}   {c.Unit.Name}", UnitConverter.Format(c.Value)));
                return;
            }
            if (CurrencyService.Parse(t) is { } m)
            {
                status.Text = "Loading rates…";
                try
                {
                    var table = await AppHost.Currency.GetRatesAsync(m.From, ct);
                    if (ct.IsCancellationRequested) return;
                    status.Text = $"{m.Amount:#,0.##} {m.From.ToUpperInvariant()} · rates from {table.Date} (fawazahmed0 exchange-api)";
                    var targets = m.To != null ? new List<string> { m.To }
                        : AppHost.Settings.FavoriteCurrencies.Concat(CurrencyService.CommonNames.Keys).Where(c => c != m.From).Distinct().ToList();
                    foreach (var code in targets)
                    {
                        if (!table.Rates.TryGetValue(code, out var rate)) continue;
                        var v = m.Amount * rate;
                        var name = CurrencyService.CommonNames.GetValueOrDefault(code, "");
                        results.Children.Add(ResultRow($"{v:#,0.00} {code.ToUpperInvariant()}   {name}", v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { status.Text = ex.Message; }
                return;
            }
            status.Text = "Type a number followed by a unit or a currency.";
        }

        input.TextChanged += async (_, _) => await Update();
        input.AttachedToVisualTree += async (_, _) =>
        {
            var clip = await AppHost.SuggestedTextAsync();
            if (clip != null && clip.Length < 60 && (UnitConverter.Parse(clip) != null || CurrencyService.Parse(clip) != null)) input.Text = clip.Trim();
            else await Update();
        };
        var cats = U.Caption("Units: " + string.Join(", ", UnitConverter.Categories) + ", plus 150+ currencies (updated daily).");
        return U.Col(8, input, status, results, cats);
    }
}
