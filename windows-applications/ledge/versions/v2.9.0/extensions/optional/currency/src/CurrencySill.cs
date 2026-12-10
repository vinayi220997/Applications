using Ledge.App;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Currency converter
/// <summary>Converts an amount between two currencies with searchable pickers, swap, the rate both ways, how fresh the rates
/// are (refresh, works offline with saved rates), the amount in favourite currencies, and a history of conversions.</summary>
public sealed class CurrencySill : Sill
{
    public override string Id => "currency";
    public override string Title => "Currency converter";
    public override MaterialIconKind Icon => MaterialIconKind.CurrencyUsd;
    public override string Description => "Convert money between 300+ currencies, with daily rates that also work offline";

    static CurrencyHistory? _history;
    public static CurrencyHistory History => _history ??= new CurrencyHistory(AppPaths.File("currency-history.json"));
    public static CurrencyPanel? LastPanel { get; private set; }

    public override Control CreatePanel() => LastPanel = new CurrencyPanel();

    public sealed class CurrencyPanel : StackPanel
    {
        static CurrencyOptions O => AppHost.Settings.Currency;
        readonly TextBox _amount = U.Input("Amount, e.g. 1,250.50, 2.5k or 100+25");
        readonly AutoCompleteBox _from = Picker("From currency");
        readonly AutoCompleteBox _to = Picker("To currency");
        readonly TextBlock _result = new() { FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        readonly TextBlock _rate = U.Caption("");
        readonly TextBlock _info = U.Caption("");
        readonly TextBlock _error = new() { Foreground = new SolidColorBrush(Color.Parse("#D13438")), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        readonly StackPanel _favorites = new() { Spacing = 2 };
        readonly StackPanel _historyList = new() { Spacing = 2 };
        readonly DispatcherTimer _remember = new() { Interval = TimeSpan.FromSeconds(2) };
        Dictionary<string, string> _names = new(CurrencyService.CommonNames, StringComparer.OrdinalIgnoreCase);
        CancellationTokenSource? _cts;
        string _fromCode = O.From, _toCode = O.To;
        bool _sync;
        public double? LastResult { get; private set; }
        public double? LastRate { get; private set; }
        public string ResultText => _result.Text ?? "";
        public string ErrorText => _error.IsVisible ? _error.Text ?? "" : "";
        public string InfoText => _info.Text ?? "";
        /// <summary>Done after each conversion (for tests).</summary>
        public Task Busy { get; private set; } = Task.CompletedTask;

        static AutoCompleteBox Picker(string name)
        {
            var b = new AutoCompleteBox { FilterMode = AutoCompleteFilterMode.ContainsOrdinal, MinimumPrefixLength = 0, MaxDropDownHeight = 260, MinWidth = 150, HorizontalAlignment = HorizontalAlignment.Stretch, Watermark = "Code or name" };
            AutomationProperties.SetName(b, name);
            return b;
        }

        string Label(string code) => $"{code.ToUpperInvariant()} – {_names.GetValueOrDefault(code, code.ToUpperInvariant())}";

        /// <summary>The code typed or picked in a picker ("inr", "INR – Indian Rupee", "indian rupee"), or null.</summary>
        string? CodeOf(string? text)
        {
            var t = (text ?? "").Trim();
            if (t.Length == 0) return null;
            var first = t.Split(new[] { ' ', '–', '-' }, 2, StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
            if (_names.ContainsKey(first)) return first;
            var byName = _names.FirstOrDefault(kv => kv.Value.Equals(t, StringComparison.OrdinalIgnoreCase));
            return byName.Key;
        }

        public CurrencyPanel()
        {
            Spacing = 8;
            AutomationProperties.SetName(_amount, "Currency amount");
            AutomationProperties.SetName(_result, "Currency result");
            _amount.Text = O.Amount;
            _from.Text = Label(_fromCode); _to.Text = Label(_toCode);
            var swap = U.IconButton(MaterialIconKind.SwapHorizontal, "Swap currencies", Swap, 18);
            swap.VerticalAlignment = VerticalAlignment.Center;
            var pickers = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*") };
            pickers.Children.Add(_from); pickers.Children.Add(swap); pickers.Children.Add(_to);
            Grid.SetColumn(swap, 1); Grid.SetColumn(_to, 2);
            swap.Margin = new Thickness(4, 0);
            var copy = U.BtnAsync("Copy", async () => { if (LastResult is { } r) { await U.Copy(CurrencyFormat.Number(r, _toCode).Replace(",", ""), "Result"); Remember(); } }, MaterialIconKind.ContentCopy);
            AutomationProperties.SetName(copy, "Copy result");
            var refresh = U.BtnAsync("Refresh rates", () => Convert(force: true), MaterialIconKind.Refresh);
            AutomationProperties.SetName(refresh, "Refresh rates");
            var clear = U.Btn("Clear history", () => History.Clear(), MaterialIconKind.DeleteSweepOutline);
            Children.Add(_amount);
            Children.Add(pickers);
            Children.Add(_error);
            Children.Add(_result);
            Children.Add(_rate);
            Children.Add(U.Wrap(copy, refresh).Also(w => { foreach (var c in w.Children) c.Margin = new Thickness(0, 0, 6, 0); }));
            Children.Add(_info);
            Children.Add(U.Separator());
            Children.Add(U.Row(8, new TextBlock { Text = "Favourites", FontWeight = FontWeight.SemiBold }, U.IconButton(MaterialIconKind.CogOutline, "Choose favourite currencies", () => { App.Bar?.OpenFlyout?.Hide(); SettingsWindow.ShowPage("currency"); }, 14)));
            Children.Add(_favorites);
            Children.Add(U.Row(8, new TextBlock { Text = "History", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }, clear));
            Children.Add(_historyList);
            Children.Add(U.Caption("Rates: fawazahmed0 exchange-api (daily, free). Saved rates are used when you're offline. Not for trading."));

            _amount.TextChanged += (_, _) => { if (!_sync) Convert(); };
            _amount.KeyDown += (_, e) => { if (e.Key == Key.Enter) Remember(); };
            foreach (var (box, from) in new[] { (_from, true), (_to, false) })
            {
                var b = box; var isFrom = from;
                b.SelectionChanged += (_, _) => { if (!_sync && b.SelectedItem is string s) Pick(isFrom, s); };
                b.LostFocus += (_, _) => { if (!_sync) Pick(isFrom, b.Text); };
                b.AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Enter) Dispatcher.UIThread.Post(() => Pick(isFrom, b.Text)); }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
            }
            _remember.Tick += (_, _) => { _remember.Stop(); Remember(); };
            U.WhileAttached(this, () => History.Changed += RenderHistory, () => { History.Changed -= RenderHistory; _remember.Stop(); });
            RenderHistory();
            AttachedToVisualTree += async (_, _) =>
            {
                try
                {
                    var names = await AppHost.Currency.GetNamesAsync();
                    if (names.Count > 0) _names = new Dictionary<string, string>(names, StringComparer.OrdinalIgnoreCase);
                }
                catch { }
                var items = AppHost.Settings.FavoriteCurrencies.Concat(_names.Keys.OrderBy(k => k)).Distinct().Where(_names.ContainsKey).Select(Label).ToList();
                _sync = true;
                _from.ItemsSource = items; _to.ItemsSource = items;
                _from.Text = Label(_fromCode); _to.Text = Label(_toCode);
                _sync = false;
                Convert();
            };
        }

        void ShowError(string? message)
        {
            _error.Text = message ?? "";
            _error.IsVisible = !string.IsNullOrEmpty(message);
        }

        void Pick(bool from, string? text)
        {
            var code = CodeOf(text);
            var box = from ? _from : _to;
            if (code == null)
            {
                ShowError($"\"{text}\" isn't a currency Ledge knows. Type a code like EUR or a name like Euro.");
                return;
            }
            if (from) _fromCode = code; else _toCode = code;
            _sync = true; box.Text = Label(code); _sync = false;
            Convert();
        }

        public void SetPair(string from, string to, string? amount = null)
        {
            _fromCode = from.ToLowerInvariant(); _toCode = to.ToLowerInvariant();
            _sync = true;
            _from.Text = Label(_fromCode); _to.Text = Label(_toCode);
            if (amount != null) _amount.Text = amount;
            _sync = false;
            Convert();
        }

        public void SetAmount(string text) => _amount.Text = text;

        public void Swap() => SetPair(_toCode, _fromCode);

        public Task Convert(bool force = false)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            return Busy = ConvertAsync(_cts.Token, force);
        }

        async Task ConvertAsync(CancellationToken ct, bool force)
        {
            O.From = _fromCode; O.To = _toCode; O.Amount = _amount.Text ?? "";
            AppHost.Settings.Save();
            var amount = CurrencyAmount.Parse(_amount.Text, out var err);
            if (amount == null)
            {
                LastResult = null; _result.Text = "—"; _rate.Text = ""; _favorites.Children.Clear();
                ShowError(string.IsNullOrWhiteSpace(_amount.Text) ? null : err);
                return;
            }
            ShowError(null);
            _info.Text = force ? "Getting the latest rates…" : _info.Text;
            try
            {
                var table = await AppHost.Currency.GetRatesAsync(_fromCode, ct, force);
                if (ct.IsCancellationRequested) return;
                var offline = AppHost.Currency.LastWasOffline;
                double rate;
                if (_fromCode == _toCode) rate = 1;
                else if (!table.Rates.TryGetValue(_toCode, out rate))
                {
                    LastResult = null; _result.Text = "—"; _rate.Text = "";
                    ShowError($"There's no rate from {_fromCode.ToUpperInvariant()} to {_toCode.ToUpperInvariant()} today.");
                    return;
                }
                var v = amount.Value * rate;
                LastResult = v; LastRate = rate;
                var fromText = $"{CurrencyFormat.Number(amount.Value, _fromCode)} {_fromCode.ToUpperInvariant()}";
                _result.Text = $"{fromText} = {CurrencyFormat.Money(v, _toCode)}";
                _rate.Text = $"1 {_fromCode.ToUpperInvariant()} = {CurrencyFormat.Rate(rate)} {_toCode.ToUpperInvariant()}" + (rate > 0 ? $"   ·   1 {_toCode.ToUpperInvariant()} = {CurrencyFormat.Rate(1 / rate)} {_fromCode.ToUpperInvariant()}" : "");
                var age = DateTime.Now - table.Fetched;
                _info.Text = $"Rates of {table.Date}, downloaded {CurrencyFormat.Age(age)}"
                             + (offline ? ". You're offline, so the saved rates are used." : age > TimeSpan.FromDays(2) ? ". These rates are old; press Refresh rates." : ".");
                RenderFavorites(amount.Value, table);
                _remember.Stop(); _remember.Start();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                LastResult = null; _result.Text = "—"; _rate.Text = "";
                ShowError("No rates: " + ex.Message + " Check the internet connection and press Refresh rates.");
            }
        }

        void RenderFavorites(double amount, CurrencyService.RateTable table)
        {
            _favorites.Children.Clear();
            if (!O.ShowFavorites) return;
            foreach (var code in AppHost.Settings.FavoriteCurrencies.Where(c => c != _fromCode && c != _toCode))
            {
                if (!table.Rates.TryGetValue(code, out var r)) continue;
                var v = amount * r;
                var c = code;
                var b = new Button { Classes = { "row" }, HorizontalAlignment = HorizontalAlignment.Stretch, Content = U.Row(8, U.Text(CurrencyFormat.Money(v, code), 14), U.Caption(_names.GetValueOrDefault(code, ""))) };
                ToolTip.SetTip(b, $"Convert to {code.ToUpperInvariant()}");
                AutomationProperties.SetName(b, "Favourite " + code.ToUpperInvariant());
                b.Click += (_, _) => SetPair(_fromCode, c);
                _favorites.Children.Add(b);
            }
            if (_favorites.Children.Count == 0) _favorites.Children.Add(U.Caption("Add favourite currencies in Settings to see them here."));
        }

        /// <summary>Puts the shown conversion in the history.</summary>
        public void Remember()
        {
            if (!O.KeepHistory || LastResult is not { } r || LastRate is not { } rate) return;
            var amount = CurrencyAmount.Parse(_amount.Text, out _);
            if (amount == null) return;
            History.Add(new CurrencyHistoryEntry { Time = DateTime.Now, Amount = amount.Value, From = _fromCode, To = _toCode, Result = r, Rate = rate, RateDate = AppHost.Currency.Cached(_fromCode)?.Date ?? "" }, O.HistoryLimit);
        }

        void RenderHistory()
        {
            _historyList.Children.Clear();
            var items = History.Items.Take(10).ToList();
            if (items.Count == 0) { _historyList.Children.Add(U.Caption("Conversions you make are listed here.")); return; }
            foreach (var e in items)
            {
                var entry = e;
                var b = new Button
                {
                    Classes = { "row" }, HorizontalAlignment = HorizontalAlignment.Stretch,
                    Content = U.Row(8, U.Text($"{CurrencyFormat.Money(e.Amount, e.From)} → {CurrencyFormat.Money(e.Result, e.To)}", 13), U.Caption($"{e.Time:g}")),
                };
                ToolTip.SetTip(b, $"Rate {CurrencyFormat.Rate(e.Rate)} ({e.RateDate}). Click to convert again with today's rate.");
                AutomationProperties.SetName(b, "History " + e.From.ToUpperInvariant() + " " + e.To.ToUpperInvariant());
                b.Click += (_, _) => SetPair(entry.From, entry.To, entry.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                var remove = U.IconButton(MaterialIconKind.Close, "Remove from history", () => History.Remove(entry), 12);
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                row.Children.Add(b); row.Children.Add(remove); Grid.SetColumn(remove, 1);
                _historyList.Children.Add(row);
            }
        }
    }
}
