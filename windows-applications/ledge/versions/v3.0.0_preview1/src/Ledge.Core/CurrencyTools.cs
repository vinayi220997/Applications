using System.Globalization;
using System.Text.Json;

namespace Ledge.Core;

// =====================================================================================================
//  Currency converter: amount entry (with thousands separators, k/m/b and simple sums), formatting per
//  currency (yen without decimals, bitcoin with eight), the list of currency names, and a history.
// =====================================================================================================

public sealed class CurrencyOptions
{
    public string From { get; set; } = "usd";
    public string To { get; set; } = "inr";
    public string Amount { get; set; } = "1";
    public bool KeepHistory { get; set; } = true;
    public int HistoryLimit { get; set; } = 50;
    /// <summary>Also show the amount in the favourite currencies (Settings › Currency converter).</summary>
    public bool ShowFavorites { get; set; } = true;

    public void Normalize()
    {
        From = string.IsNullOrWhiteSpace(From) ? "usd" : From.Trim().ToLowerInvariant();
        To = string.IsNullOrWhiteSpace(To) ? "inr" : To.Trim().ToLowerInvariant();
        Amount ??= "1";
        HistoryLimit = Math.Clamp(HistoryLimit, 5, 500);
    }
}

public static class CurrencyAmount
{
    /// <summary>Reads an amount: "1,250.50", "1 250", "2.5k", "3m", "1.2b", "100+25", "12*3.5", "(10+5)/3". Null with a reason when it isn't one.</summary>
    public static double? Parse(string? text, out string? error)
    {
        error = null;
        var t = (text ?? "").Trim();
        if (t.Length == 0) { error = "Enter an amount."; return null; }
        t = t.Replace(" ", "").Replace(" ", "").Replace("_", "").Replace("×", "*").Replace("÷", "/").Replace("−", "-");
        // thousands separators: a comma followed by exactly three digits
        t = System.Text.RegularExpressions.Regex.Replace(t, @"(?<=\d),(?=\d{3}(\D|$))", "");
        if (t.Contains(',')) t = t.Replace(',', '.');   // "12,5" written with a decimal comma
        var pos = 0;
        try
        {
            var v = Expr(t, ref pos);
            if (pos != t.Length) { error = $"\"{text}\" isn't an amount."; return null; }
            if (double.IsNaN(v) || double.IsInfinity(v)) { error = "That sum has no answer (division by zero?)."; return null; }
            if (v < 0) { error = "Enter an amount of zero or more."; return null; }
            if (v > 1e15) { error = "That amount is too large."; return null; }
            return v;
        }
        catch (FormatException) { error = $"\"{text}\" isn't an amount."; return null; }
    }

    static double Expr(string s, ref int i)
    {
        var v = Term(s, ref i);
        while (i < s.Length && (s[i] == '+' || s[i] == '-'))
        {
            var op = s[i++];
            var r = Term(s, ref i);
            v = op == '+' ? v + r : v - r;
        }
        return v;
    }

    static double Term(string s, ref int i)
    {
        var v = Factor(s, ref i);
        while (i < s.Length && (s[i] == '*' || s[i] == '/' || s[i] == 'x'))
        {
            var op = s[i++];
            var r = Factor(s, ref i);
            v = op == '/' ? v / r : v * r;
        }
        return v;
    }

    static double Factor(string s, ref int i)
    {
        if (i < s.Length && s[i] == '(')
        {
            i++;
            var v = Expr(s, ref i);
            if (i >= s.Length || s[i] != ')') throw new FormatException();
            i++;
            return Suffix(s, ref i, v);
        }
        if (i < s.Length && s[i] == '-') { i++; return -Factor(s, ref i); }
        var start = i;
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
        if (start == i || !double.TryParse(s[start..i], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) throw new FormatException();
        return Suffix(s, ref i, n);
    }

    static double Suffix(string s, ref int i, double v)
    {
        if (i < s.Length)
        {
            var c = char.ToLowerInvariant(s[i]);
            if (c == 'k') { i++; return v * 1e3; }
            if (c == 'm') { i++; return v * 1e6; }
            if (c == 'b') { i++; return v * 1e9; }
        }
        return v;
    }
}

public static class CurrencyFormat
{
    static readonly HashSet<string> NoDecimals = new(StringComparer.OrdinalIgnoreCase) { "jpy", "krw", "idr", "vnd", "clp", "isk", "pyg", "ugx", "xaf", "xof", "kmf", "rwf", "bif", "djf", "gnf", "vuv", "xpf", "mga" };
    static readonly HashSet<string> ThreeDecimals = new(StringComparer.OrdinalIgnoreCase) { "kwd", "bhd", "omr", "jod", "tnd", "lyd", "iqd" };
    static readonly HashSet<string> Crypto = new(StringComparer.OrdinalIgnoreCase) { "btc", "eth", "ltc", "xrp", "bch", "doge", "sol", "ada", "dot", "bnb", "usdt", "usdc" };

    public static readonly Dictionary<string, string> Symbols = new(StringComparer.OrdinalIgnoreCase)
    {
        ["usd"] = "$", ["eur"] = "€", ["gbp"] = "£", ["inr"] = "₹", ["jpy"] = "¥", ["cny"] = "¥", ["krw"] = "₩", ["rub"] = "₽", ["try"] = "₺",
        ["brl"] = "R$", ["thb"] = "฿", ["php"] = "₱", ["ils"] = "₪", ["ngn"] = "₦", ["uah"] = "₴", ["vnd"] = "₫", ["pln"] = "zł", ["btc"] = "₿",
        ["cad"] = "CA$", ["aud"] = "A$", ["nzd"] = "NZ$", ["hkd"] = "HK$", ["sgd"] = "S$", ["mxn"] = "MX$", ["chf"] = "CHF", ["zar"] = "R",
        ["aed"] = "د.إ", ["sar"] = "﷼", ["pkr"] = "₨", ["lkr"] = "Rs", ["npr"] = "Rs", ["bdt"] = "৳",
    };

    public static int Decimals(string code) => NoDecimals.Contains(code) ? 0 : ThreeDecimals.Contains(code) ? 3 : Crypto.Contains(code) ? 8 : 2;

    /// <summary>"1,234.50": the currency's usual decimals, more significant digits for tiny amounts (0.000123).</summary>
    public static string Number(double v, string code)
    {
        var d = Decimals(code);
        if (v != 0 && Math.Abs(v) < Math.Pow(10, -d))
        {
            var digits = Math.Min(12, (int)Math.Ceiling(-Math.Log10(Math.Abs(v))) + 3);
            return v.ToString("0." + new string('#', digits), CultureInfo.InvariantCulture);
        }
        return v.ToString(d == 0 ? "#,0" : "#,0." + new string('0', d), CultureInfo.InvariantCulture);
    }

    /// <summary>"₹ 1,234.50" / "1,234.50 CHF"-style display with the code.</summary>
    public static string Money(double v, string code) => $"{Number(v, code)} {code.ToUpperInvariant()}";

    /// <summary>A rate with enough significant digits: 93.0389, 0.010748, 0.00000123.</summary>
    public static string Rate(double r)
    {
        if (r == 0) return "0";
        var digits = Math.Max(4, (int)Math.Ceiling(-Math.Log10(Math.Abs(r))) + 4);
        return r.ToString("#,0." + new string('#', Math.Min(digits, 12)), CultureInfo.InvariantCulture);
    }

    /// <summary>How old the rates are, in words.</summary>
    public static string Age(TimeSpan age) =>
        age.TotalMinutes < 2 ? "just now" : age.TotalHours < 1 ? $"{(int)age.TotalMinutes} minutes ago" : age.TotalHours < 48 ? $"{(int)age.TotalHours} hours ago" : $"{(int)age.TotalDays} days ago";
}

public sealed class CurrencyHistoryEntry
{
    public DateTime Time { get; set; }
    public double Amount { get; set; }
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public double Result { get; set; }
    public double Rate { get; set; }
    public string RateDate { get; set; } = "";
}

/// <summary>The last conversions, newest first, saved as JSON. A conversion of the same pair and amount just moves to the top.</summary>
public sealed class CurrencyHistory
{
    readonly string _path;
    readonly List<CurrencyHistoryEntry> _items;
    public event Action? Changed;
    public IReadOnlyList<CurrencyHistoryEntry> Items => _items;

    public CurrencyHistory(string path)
    {
        _path = path;
        _items = File.Exists(path) ? JsonStore.Load<List<CurrencyHistoryEntry>>(path) ?? new() : new();
    }

    public void Add(CurrencyHistoryEntry e, int limit)
    {
        _items.RemoveAll(x => x.From == e.From && x.To == e.To && Math.Abs(x.Amount - e.Amount) < 1e-9);
        _items.Insert(0, e);
        if (_items.Count > limit) _items.RemoveRange(limit, _items.Count - limit);
        Save();
    }

    public void Remove(CurrencyHistoryEntry e) { _items.Remove(e); Save(); }
    public void Clear() { _items.Clear(); Save(); }

    void Save()
    {
        try { JsonStore.Save(_path, _items); } catch { }
        Changed?.Invoke();
    }
}
