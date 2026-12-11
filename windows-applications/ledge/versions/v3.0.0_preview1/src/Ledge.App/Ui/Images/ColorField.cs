using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using SkiaSharp;

namespace Ledge.App.Ui.Images;

/// <summary>
/// A colour button for the image editor: shows the current colour; clicking opens swatches, recent colours, a hex box
/// and red / green / blue / opacity sliders. Optionally offers "None" (empty value: no fill, no background).
/// Values are "#AARRGGBB" strings, the format layers store.
/// </summary>
public sealed class ColorField : Button
{
    static readonly string[] Palette =
    {
        "#FFFFFFFF", "#FFE0E0E0", "#FF9E9E9E", "#FF616161", "#FF212121", "#FF000000",
        "#FFE53935", "#FFFF7043", "#FFFFB300", "#FFFDD835", "#FF7CB342", "#FF43A047",
        "#FF00897B", "#FF00ACC1", "#FF1E88E5", "#FF3949AB", "#FF8E24AA", "#FFD81B60",
        "#FFFFCDD2", "#FFFFE0B2", "#FFFFF9C4", "#FFC8E6C9", "#FFBBDEFB", "#FFE1BEE7",
    };

    readonly Border _swatch = new() { Width = 22, Height = 16, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0x80, 0x80, 0x80)) };
    readonly TextBlock _label = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    readonly bool _allowNone;
    string _value;
    bool _syncing;
    Slider _r = null!, _g = null!, _b = null!, _a = null!;
    TextBox _hex = null!;
    WrapPanel _recent = null!;

    /// <summary>Raised with the new value whenever the user changes it.</summary>
    public event Action<string>? Changed;

    public string Value
    {
        get => _value;
        set { _value = value ?? ""; ShowValue(); }
    }

    public ColorField(string value, bool allowNone = false, string? tip = null)
    {
        _value = value ?? "";
        _allowNone = allowNone;
        Padding = new Thickness(6, 3);
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _swatch, _label } };
        if (tip != null) { ToolTip.SetTip(this, tip); Avalonia.Automation.AutomationProperties.SetName(this, tip); }
        Flyout = new Flyout { Content = BuildPicker(), Placement = PlacementMode.Bottom };
        Flyout.Opened += (_, _) => { SyncPicker(); FillRecent(); };
        ShowValue();
    }

    static SKColor Parse(string v) => LayerRenderer.ParseColor(v, SKColors.Transparent);
    static string Hex(SKColor c) => $"#{c.Alpha:X2}{c.Red:X2}{c.Green:X2}{c.Blue:X2}";

    void ShowValue()
    {
        if (string.IsNullOrEmpty(_value))
        {
            _swatch.Background = null;
            _label.Text = "None";
        }
        else
        {
            var c = Parse(_value);
            _swatch.Background = new SolidColorBrush(Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue));
            _label.Text = c.Alpha == 255 ? $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}" : $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2} · {c.Alpha * 100 / 255}%";
        }
    }

    /// <summary>Sets the value as if the user picked it.</summary>
    public void Pick(string value)
    {
        _value = value ?? "";
        ShowValue();
        SyncPicker();
        if (!string.IsNullOrEmpty(_value))
        {
            var c = Parse(_value);
            AppHost.AddRecentColor($"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}");
        }
        Changed?.Invoke(_value);
    }

    Control BuildPicker()
    {
        var col = new StackPanel { Spacing = 8, Width = 236 };
        var grid = new WrapPanel { ItemWidth = 38, ItemHeight = 30 };
        foreach (var p in Palette) grid.Children.Add(Chip(p));
        col.Children.Add(grid);
        col.Children.Add(U.Caption("Recent"));
        _recent = new WrapPanel { ItemWidth = 38, ItemHeight = 30 };
        col.Children.Add(_recent);
        _hex = new TextBox { Watermark = "#RRGGBB", Width = 110, FontSize = 12 };
        _hex.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) ApplyHex(); };
        _hex.LostFocus += (_, _) => ApplyHex();
        col.Children.Add(U.Row(6, U.Text("Hex"), _hex));
        _r = Channel("Red", col); _g = Channel("Green", col); _b = Channel("Blue", col); _a = Channel("Opacity", col);
        if (_allowNone) col.Children.Add(U.Btn("None / transparent", () => { Pick(""); Flyout?.Hide(); }));
        return col;
    }

    Control Chip(string hex)
    {
        var c = Parse(hex);
        var b = new Button
        {
            Width = 32, Height = 24, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4),
            Background = new SolidColorBrush(Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x50, 0x80, 0x80, 0x80)), BorderThickness = new Thickness(1),
        };
        ToolTip.SetTip(b, $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}");
        Avalonia.Automation.AutomationProperties.SetName(b, $"Colour #{c.Red:X2}{c.Green:X2}{c.Blue:X2}");
        b.Click += (_, _) =>
        {
            // keep the current opacity when picking a swatch
            var a = string.IsNullOrEmpty(_value) ? (byte)255 : Parse(_value).Alpha;
            Pick(Hex(c.WithAlpha(a == 0 ? (byte)255 : a)));
        };
        return b;
    }

    void FillRecent()
    {
        _recent.Children.Clear();
        foreach (var h in AppHost.RecentColors.Take(6))
            if (SKColor.TryParse(h, out var c)) _recent.Children.Add(Chip(Hex(c)));
    }

    Slider Channel(string name, StackPanel into)
    {
        var s = new Slider { Minimum = 0, Maximum = 255, Width = 150, SmallChange = 1 };
        var v = new TextBlock { FontSize = 11, Width = 28, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        s.ValueChanged += (_, _) =>
        {
            v.Text = name == "Opacity" ? $"{Math.Round(s.Value * 100 / 255)}%" : ((int)s.Value).ToString();
            if (_syncing) return;
            var c = new SKColor((byte)_r.Value, (byte)_g.Value, (byte)_b.Value, (byte)_a.Value);
            _value = Hex(c); ShowValue(); _hex.Text = $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
            Changed?.Invoke(_value);
        };
        Avalonia.Automation.AutomationProperties.SetName(s, name);
        into.Children.Add(U.Row(4, new TextBlock { Text = name, FontSize = 12, Width = 50, VerticalAlignment = VerticalAlignment.Center }, s, v));
        return s;
    }

    void SyncPicker()
    {
        if (_r == null) return;
        _syncing = true;
        var c = string.IsNullOrEmpty(_value) ? SKColors.White : Parse(_value);
        _r.Value = c.Red; _g.Value = c.Green; _b.Value = c.Blue; _a.Value = string.IsNullOrEmpty(_value) ? 255 : c.Alpha;
        _hex.Text = $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
        _syncing = false;
    }

    void ApplyHex()
    {
        var t = (_hex.Text ?? "").Trim();
        if (t.Length == 0) return;
        if (!t.StartsWith('#')) t = "#" + t;
        if (!SKColor.TryParse(t, out var c)) return;
        if (t.Length <= 7) c = c.WithAlpha((byte)_a.Value); // #RGB / #RRGGBB: keep the opacity slider
        if (Hex(c) != _value) Pick(Hex(c));
    }
}
