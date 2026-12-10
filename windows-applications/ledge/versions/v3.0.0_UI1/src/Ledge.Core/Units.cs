using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ledge.Core;

public sealed record Unit(string Category, string Symbol, string Name, double Factor, string[] Aliases);

public sealed record Conversion(string Category, double Value, Unit Unit)
{
    public string Display => $"{UnitConverter.Format(Value)} {Unit.Symbol}";
}

/// <summary>Linear units (value × factor = base unit) plus temperature, with free-text parsing.</summary>
public static class UnitConverter
{
    public static readonly IReadOnlyList<Unit> Units = new List<Unit>
    {
        // Length, base metre
        new("Length", "nm", "nanometre", 1e-9, new[] { "nanometer", "nanometers", "nanometres" }),
        new("Length", "mm", "millimetre", 0.001, new[] { "millimeter", "millimeters", "millimetres" }),
        new("Length", "cm", "centimetre", 0.01, new[] { "centimeter", "centimeters", "centimetres" }),
        new("Length", "m", "metre", 1, new[] { "meter", "meters", "metres" }),
        new("Length", "km", "kilometre", 1000, new[] { "kilometer", "kilometers", "kilometres" }),
        new("Length", "in", "inch", 0.0254, new[] { "inch", "inches", "\"" }),
        new("Length", "ft", "foot", 0.3048, new[] { "foot", "feet", "'" }),
        new("Length", "yd", "yard", 0.9144, new[] { "yard", "yards" }),
        new("Length", "mi", "mile", 1609.344, new[] { "mile", "miles" }),
        new("Length", "nmi", "nautical mile", 1852, new[] { "nautical mile", "nautical miles" }),
        // Mass, base kilogram
        new("Mass", "mg", "milligram", 1e-6, new[] { "milligram", "milligrams" }),
        new("Mass", "g", "gram", 0.001, new[] { "gram", "grams" }),
        new("Mass", "kg", "kilogram", 1, new[] { "kilogram", "kilograms", "kgs" }),
        new("Mass", "t", "tonne", 1000, new[] { "tonne", "tonnes", "ton" }),
        new("Mass", "oz", "ounce", 0.028349523125, new[] { "ounce", "ounces" }),
        new("Mass", "lb", "pound", 0.45359237, new[] { "lbs", "pound", "pounds" }),
        new("Mass", "st", "stone", 6.35029318, new[] { "stone", "stones" }),
        // Volume, base litre
        new("Volume", "ml", "millilitre", 0.001, new[] { "milliliter", "milliliters", "mL" }),
        new("Volume", "l", "litre", 1, new[] { "liter", "liters", "litres", "L" }),
        new("Volume", "m³", "cubic metre", 1000, new[] { "m3", "cubic meter" }),
        new("Volume", "tsp", "teaspoon (US)", 0.00492892159375, new[] { "teaspoon", "teaspoons" }),
        new("Volume", "tbsp", "tablespoon (US)", 0.01478676478125, new[] { "tablespoon", "tablespoons" }),
        new("Volume", "fl oz", "fluid ounce (US)", 0.0295735295625, new[] { "floz", "fluid ounce", "fluid ounces" }),
        new("Volume", "cup", "cup (US)", 0.2365882365, new[] { "cups" }),
        new("Volume", "pt", "pint (US)", 0.473176473, new[] { "pint", "pints" }),
        new("Volume", "qt", "quart (US)", 0.946352946, new[] { "quart", "quarts" }),
        new("Volume", "gal", "gallon (US)", 3.785411784, new[] { "gallon", "gallons" }),
        // Area, base square metre
        new("Area", "mm²", "square millimetre", 1e-6, new[] { "mm2", "sq mm" }),
        new("Area", "cm²", "square centimetre", 1e-4, new[] { "cm2", "sq cm" }),
        new("Area", "m²", "square metre", 1, new[] { "m2", "sq m", "sqm" }),
        new("Area", "ha", "hectare", 1e4, new[] { "hectare", "hectares" }),
        new("Area", "km²", "square kilometre", 1e6, new[] { "km2", "sq km" }),
        new("Area", "in²", "square inch", 0.00064516, new[] { "in2", "sq in" }),
        new("Area", "ft²", "square foot", 0.09290304, new[] { "ft2", "sq ft", "sqft" }),
        new("Area", "ac", "acre", 4046.8564224, new[] { "acre", "acres" }),
        new("Area", "mi²", "square mile", 2589988.110336, new[] { "mi2", "sq mi" }),
        // Speed, base m/s
        new("Speed", "m/s", "metres per second", 1, new[] { "mps" }),
        new("Speed", "km/h", "kilometres per hour", 1 / 3.6, new[] { "kmh", "kph", "kmph" }),
        new("Speed", "mph", "miles per hour", 0.44704, new[] { "mi/h" }),
        new("Speed", "kn", "knot", 0.514444444, new[] { "knot", "knots", "kt" }),
        // Data, base byte
        new("Data", "bit", "bit", 0.125, new[] { "bits" }),
        new("Data", "B", "byte", 1, new[] { "byte", "bytes" }),
        new("Data", "KB", "kilobyte", 1e3, new[] { "kilobyte", "kilobytes", "kB" }),
        new("Data", "MB", "megabyte", 1e6, new[] { "megabyte", "megabytes" }),
        new("Data", "GB", "gigabyte", 1e9, new[] { "gigabyte", "gigabytes" }),
        new("Data", "TB", "terabyte", 1e12, new[] { "terabyte", "terabytes" }),
        new("Data", "PB", "petabyte", 1e15, new[] { "petabyte", "petabytes" }),
        new("Data", "KiB", "kibibyte", 1024, new[] { "kibibyte" }),
        new("Data", "MiB", "mebibyte", 1048576, new[] { "mebibyte" }),
        new("Data", "GiB", "gibibyte", 1073741824, new[] { "gibibyte" }),
        new("Data", "TiB", "tebibyte", 1099511627776, new[] { "tebibyte" }),
        new("Data", "Mb", "megabit", 125000, new[] { "megabit", "megabits", "Mbit" }),
        new("Data", "Gb", "gigabit", 125000000, new[] { "gigabit", "gigabits", "Gbit" }),
        // Angle, base degree
        new("Angle", "°", "degree", 1, new[] { "deg", "degree", "degrees" }),
        new("Angle", "rad", "radian", 180 / Math.PI, new[] { "radian", "radians" }),
        new("Angle", "grad", "gradian", 0.9, new[] { "gradian", "gradians", "gon" }),
        new("Angle", "turn", "turn", 360, new[] { "turns", "rev" }),
        // Time, base second
        new("Time", "ms", "millisecond", 0.001, new[] { "millisecond", "milliseconds" }),
        new("Time", "s", "second", 1, new[] { "sec", "secs", "second", "seconds" }),
        new("Time", "min", "minute", 60, new[] { "mins", "minute", "minutes" }),
        new("Time", "h", "hour", 3600, new[] { "hr", "hrs", "hour", "hours" }),
        new("Time", "d", "day", 86400, new[] { "day", "days" }),
        new("Time", "wk", "week", 604800, new[] { "week", "weeks" }),
        // Temperature: factor unused, handled specially
        new("Temperature", "°C", "Celsius", double.NaN, new[] { "C", "celsius", "degc" }),
        new("Temperature", "°F", "Fahrenheit", double.NaN, new[] { "F", "fahrenheit", "degf" }),
        new("Temperature", "K", "Kelvin", double.NaN, new[] { "kelvin" }),
        new("Temperature", "°R", "Rankine", double.NaN, new[] { "R", "rankine" }),
        new("Temperature", "°De", "Delisle", double.NaN, new[] { "De", "delisle" }),
    };

    public static IEnumerable<string> Categories => Units.Select(u => u.Category).Distinct();

    public static Unit? Find(string token)
    {
        var t = token.Trim();
        if (t.Length == 0) return null;
        // Exact (case-sensitive) symbol/alias first so "Mb" (megabit) and "MB" (megabyte) differ.
        var exact = Units.FirstOrDefault(u => u.Symbol == t || u.Aliases.Contains(t));
        if (exact != null) return exact;
        return Units.FirstOrDefault(u =>
            string.Equals(u.Symbol, t, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(u.Name, t, StringComparison.OrdinalIgnoreCase) ||
            u.Aliases.Any(a => a.Length > 2 && string.Equals(a, t, StringComparison.OrdinalIgnoreCase)) ||
            (t.Length > 1 && t.StartsWith('°') && string.Equals(u.Symbol, t, StringComparison.OrdinalIgnoreCase)));
    }

    public static double ToCelsius(double v, string sym) => sym switch
    {
        "°C" => v,
        "°F" => (v - 32) * 5 / 9,
        "K" => v - 273.15,
        "°R" => (v - 491.67) * 5 / 9,
        "°De" => 100 - v * 2 / 3,
        _ => throw new ArgumentException(sym),
    };

    public static double FromCelsius(double c, string sym) => sym switch
    {
        "°C" => c,
        "°F" => c * 9 / 5 + 32,
        "K" => c + 273.15,
        "°R" => (c + 273.15) * 9 / 5,
        "°De" => (100 - c) * 3 / 2,
        _ => throw new ArgumentException(sym),
    };

    public static double Convert(double value, Unit from, Unit to)
    {
        if (from.Category != to.Category) throw new ArgumentException($"Cannot convert {from.Category} to {to.Category}");
        if (from.Category == "Temperature") return FromCelsius(ToCelsius(value, from.Symbol), to.Symbol);
        return value * from.Factor / to.Factor;
    }

    public static IReadOnlyList<Conversion> ConvertAll(double value, Unit from) =>
        Units.Where(u => u.Category == from.Category && u != from)
             .Select(u => new Conversion(u.Category, Convert(value, from, u), u)).ToList();

    /// <summary>A sensible single target, e.g. km→mi, °F→°C, in→cm.</summary>
    public static Unit SmartTarget(Unit from)
    {
        string target = from.Symbol switch
        {
            "°C" => "°F", "°F" => "°C", "K" => "°C", "°R" => "°C", "°De" => "°C",
            "mm" => "in", "cm" => "in", "m" => "ft", "km" => "mi", "in" => "cm", "ft" => "m", "yd" => "m", "mi" => "km", "nmi" => "km", "nm" => "mm",
            "g" => "oz", "kg" => "lb", "oz" => "g", "lb" => "kg", "st" => "kg", "t" => "lb", "mg" => "g",
            "ml" => "fl oz", "l" => "gal", "gal" => "l", "fl oz" => "ml", "cup" => "ml", "pt" => "l", "qt" => "l", "tsp" => "ml", "tbsp" => "ml", "m³" => "l",
            "km/h" => "mph", "mph" => "km/h", "m/s" => "km/h", "kn" => "km/h",
            "m²" => "ft²", "ft²" => "m²", "ha" => "ac", "ac" => "ha", "km²" => "mi²", "mi²" => "km²", "cm²" => "in²", "in²" => "cm²", "mm²" => "in²",
            "MB" => "MiB", "GB" => "GiB", "TB" => "TiB", "KB" => "KiB", "MiB" => "MB", "GiB" => "GB", "TiB" => "TB", "KiB" => "KB", "B" => "bit", "bit" => "B", "Mb" => "MB", "Gb" => "GB", "PB" => "TB",
            "°" => "rad", "rad" => "°", "grad" => "°", "turn" => "°",
            "ms" => "s", "s" => "min", "min" => "h", "h" => "min", "d" => "h", "wk" => "d",
            _ => Units.First(u => u.Category == from.Category && u != from).Symbol,
        };
        return Units.First(u => u.Symbol == target);
    }

    static readonly Regex QuantityRx = new(@"^\s*(?<num>[-+]?\d[\d,]*(?:\.\d+)?|[-+]?\.\d+)\s*(?<unit>[^\d\s][^\d]*?)(?:(?:\s+(?:to|in)\s+|\s*(?:=|->)\s*)(?<to>.+?))?\s*$", RegexOptions.IgnoreCase);

    public sealed record ParseResult(double Value, Unit From, Unit? To);

    /// <summary>Parses "5 km", "72°F", "3.5 lbs to kg", "10 GB in MiB".</summary>
    public static ParseResult? Parse(string text)
    {
        var m = QuantityRx.Match(text);
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups["num"].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return null;
        var unitText = m.Groups["unit"].Value.Trim();
        var from = Find(unitText) ?? (unitText.StartsWith('°') ? Find(unitText.TrimStart('°')) : null);
        if (from == null) return null;
        Unit? to = null;
        if (m.Groups["to"].Success)
        {
            to = Find(m.Groups["to"].Value);
            if (to == null || to.Category != from.Category) return null;
        }
        return new ParseResult(v, from, to);
    }

    public static string Format(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
        var a = Math.Abs(v);
        if (a != 0 && (a >= 1e12 || a < 1e-4)) return v.ToString("0.####E+0", CultureInfo.InvariantCulture);
        return Math.Round(v, a >= 100 ? 2 : 4).ToString("#,0.####", CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Currency rates from the free, key-less fawazahmed0 exchange-api (daily updates), cached on disk for a day.
/// </summary>
public sealed class CurrencyService
{
    public static readonly string[] PrimaryUrls =
    {
        "https://cdn.jsdelivr.net/npm/@fawazahmed0/currency-api@latest/v1/currencies/{0}.min.json",
        "https://latest.currency-api.pages.dev/v1/currencies/{0}.min.json",
    };

    readonly HttpClient _http;
    readonly string _cacheDir;
    readonly IClock _clock;

    public CurrencyService(HttpClient? http = null, string? cacheDir = null, IClock? clock = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        _cacheDir = cacheDir ?? Path.Combine(AppPaths.DataDir, "rates");
        _clock = clock ?? SystemClock.Instance;
        Directory.CreateDirectory(_cacheDir);
    }

    public sealed class RateTable
    {
        public string Base { get; set; } = "usd";
        public string Date { get; set; } = "";
        public DateTime Fetched { get; set; }
        public Dictionary<string, double> Rates { get; set; } = new();
    }

    public static readonly Dictionary<string, string> CommonNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["usd"] = "US dollar", ["eur"] = "Euro", ["gbp"] = "British pound", ["inr"] = "Indian rupee", ["jpy"] = "Japanese yen",
        ["cny"] = "Chinese yuan", ["cad"] = "Canadian dollar", ["aud"] = "Australian dollar", ["chf"] = "Swiss franc",
        ["sek"] = "Swedish krona", ["nok"] = "Norwegian krone", ["dkk"] = "Danish krone", ["nzd"] = "New Zealand dollar",
        ["sgd"] = "Singapore dollar", ["hkd"] = "Hong Kong dollar", ["krw"] = "South Korean won", ["brl"] = "Brazilian real",
        ["mxn"] = "Mexican peso", ["zar"] = "South African rand", ["aed"] = "UAE dirham", ["sar"] = "Saudi riyal",
        ["try"] = "Turkish lira", ["pln"] = "Polish złoty", ["rub"] = "Russian ruble", ["thb"] = "Thai baht",
        ["idr"] = "Indonesian rupiah", ["myr"] = "Malaysian ringgit", ["php"] = "Philippine peso", ["pkr"] = "Pakistani rupee",
        ["bdt"] = "Bangladeshi taka", ["lkr"] = "Sri Lankan rupee", ["npr"] = "Nepalese rupee", ["btc"] = "Bitcoin",
    };

    static readonly Dictionary<string, string> Symbols = new()
    {
        ["$"] = "usd", ["€"] = "eur", ["£"] = "gbp", ["₹"] = "inr", ["¥"] = "jpy", ["₩"] = "krw", ["₽"] = "rub", ["₺"] = "try", ["R$"] = "brl", ["฿"] = "thb", ["₱"] = "php",
    };

    static readonly Regex AmountRx = new(@"^\s*(?<pre>[^\d\s.,+-]{1,3})?\s*(?<num>[-+]?\d[\d,]*(?:\.\d+)?)\s*(?<post>[A-Za-z]{3}|[^\d\s]{1,3})?(?:(?:\s+(?:to|in)\s+|\s*(?:=|->)\s*)(?<to>[A-Za-z]{3}))?\s*$");

    public sealed record MoneyQuery(double Amount, string From, string? To);

    /// <summary>Parses "100 usd", "$25", "€3.50 to inr", "1,000 JPY".</summary>
    public static MoneyQuery? Parse(string text)
    {
        var m = AmountRx.Match(text);
        if (!m.Success) return null;
        if (!double.TryParse(m.Groups["num"].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var amount)) return null;
        string? code = null;
        foreach (var g in new[] { m.Groups["pre"], m.Groups["post"] })
        {
            if (!g.Success) continue;
            var v = g.Value.Trim();
            if (Symbols.TryGetValue(v, out var c)) code = c;
            else if (v.Length == 3 && v.All(char.IsLetter) && CommonNames.ContainsKey(v)) code = v.ToLowerInvariant();
            else if (v.Length == 3 && v.All(char.IsLetter) && v.All(char.IsUpper)) code = v.ToLowerInvariant();
        }
        if (code == null) return null;
        var to = m.Groups["to"].Success ? m.Groups["to"].Value.ToLowerInvariant() : null;
        return new MoneyQuery(amount, code, to);
    }

    string CachePath(string baseCode) => Path.Combine(_cacheDir, baseCode.ToLowerInvariant() + ".json");

    public RateTable? Cached(string baseCode)
    {
        var p = CachePath(baseCode);
        return File.Exists(p) ? JsonStore.Load<RateTable>(p) : null;
    }

    /// <summary>True when the last <see cref="GetRatesAsync"/> had to fall back to saved rates because the internet failed.</summary>
    public bool LastWasOffline { get; private set; }

    /// <summary>Rates for one base currency: saved ones less than a day old, otherwise fresh from the internet
    /// (<paramref name="force"/>: always try the internet first); saved ones when offline.</summary>
    public async Task<RateTable> GetRatesAsync(string baseCode, CancellationToken ct = default, bool force = false)
    {
        baseCode = baseCode.ToLowerInvariant();
        LastWasOffline = false;
        var cached = Cached(baseCode);
        if (!force && cached != null && cached.Rates.Count > 0 && (_clock.Now - cached.Fetched) < TimeSpan.FromHours(24)) return cached;

        Exception? last = null;
        foreach (var template in PrimaryUrls)
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    var json = await _http.GetStringAsync(string.Format(template, baseCode), ct);
                    using var doc = JsonDocument.Parse(json);
                    var table = new RateTable { Base = baseCode, Fetched = _clock.Now };
                    if (doc.RootElement.TryGetProperty("date", out var d)) table.Date = d.GetString() ?? "";
                    foreach (var p in doc.RootElement.GetProperty(baseCode).EnumerateObject())
                        if (p.Value.ValueKind == JsonValueKind.Number) table.Rates[p.Name] = p.Value.GetDouble();
                    JsonStore.Save(CachePath(baseCode), table);
                    return table;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    last = ex;
                    if (attempt < 2) await Task.Delay(TimeSpan.FromMilliseconds(250 * (attempt + 1)), ct);
                }
            }
        }
        if (cached != null && cached.Rates.Count > 0) { LastWasOffline = true; return cached; } // stale but usable offline
        throw new InvalidOperationException("Currency rates are unavailable (offline?)", last);
    }

    public static readonly string[] NameUrls =
    {
        "https://cdn.jsdelivr.net/npm/@fawazahmed0/currency-api@latest/v1/currencies.min.json",
        "https://latest.currency-api.pages.dev/v1/currencies.min.json",
    };

    /// <summary>Every currency code with its name (saved for a week); the common ones when offline.</summary>
    public async Task<Dictionary<string, string>> GetNamesAsync(CancellationToken ct = default)
    {
        var path = Path.Combine(_cacheDir, "currencies.json");
        Dictionary<string, string>? saved = File.Exists(path) ? JsonStore.Load<Dictionary<string, string>>(path) : null;
        if (saved is { Count: > 0 } && (_clock.Now - File.GetLastWriteTime(path)) < TimeSpan.FromDays(7)) return saved;
        foreach (var url in NameUrls)
        {
            try
            {
                var json = await _http.GetStringAsync(url, ct);
                var d = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                if (d is { Count: > 0 })
                {
                    var clean = d.Where(kv => kv.Key.Length is >= 2 and <= 12).ToDictionary(kv => kv.Key.ToLowerInvariant(), kv => string.IsNullOrWhiteSpace(kv.Value) ? kv.Key.ToUpperInvariant() : kv.Value.Trim());
                    JsonStore.Save(path, clean);
                    return clean;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { }
        }
        return saved is { Count: > 0 } ? saved : new Dictionary<string, string>(CommonNames.ToDictionary(kv => kv.Key, kv => kv.Value));
    }

    public async Task<double> ConvertAsync(double amount, string from, string to, CancellationToken ct = default)
    {
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return amount;
        var table = await GetRatesAsync(from, ct);
        if (!table.Rates.TryGetValue(to.ToLowerInvariant(), out var rate)) throw new KeyNotFoundException($"No rate for {to}");
        return amount * rate;
    }
}
