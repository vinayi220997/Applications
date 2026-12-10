using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Ledge.Ext.Wallet;

/// <summary>Small building blocks shared by the wallet and notes panels.</summary>
public static class W
{
    public static TextBlock Text(string t, double size = 13, bool bold = false) => new() { Text = t, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal };
    public static TextBlock Caption(string t) => Res(new TextBlock { Text = t, FontSize = 12, TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, "LedgeText2");
    public static TextBlock Error() => Res(new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 }, TextBlock.ForegroundProperty, "LedgeDanger");

    /// <summary>Binds a property to a Ledge theme token (2.9.0_UI1 design system) so it follows theme and accent changes.</summary>
    public static T Res<T>(T c, AvaloniaProperty p, string key) where T : AvaloniaObject { c[!p] = new DynamicResourceExtension(key); return c; }

    /// <summary>A rounded tinted tile holding an icon (used for headers and empty states).</summary>
    public static Border IconTile(MaterialIconKind k, double size = 40, bool accent = true)
    {
        var icon = new MaterialIcon { Kind = k, Width = size * 0.5, Height = size * 0.5 };
        if (accent) Res(icon, MaterialIcon.ForegroundProperty, "LedgeAccent");
        var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.3), Child = icon, VerticalAlignment = VerticalAlignment.Top };
        return Res(b, Border.BackgroundProperty, accent ? "LedgeAccentSoftFill" : "LedgeFill");
    }

    /// <summary>Header row: icon tile, title and a caption.</summary>
    public static Control Header(MaterialIconKind k, string title, string? sub = null)
    {
        var text = Col(2, Text(title, 16, true));
        if (sub != null) text.Children.Add(Caption(sub));
        text.VerticalAlignment = VerticalAlignment.Center;
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        g.Children.Add(IconTile(k));
        Grid.SetColumn(text, 1); g.Children.Add(text);
        return g;
    }

    /// <summary>Calm empty state: icon tile, title, hint.</summary>
    public static Control Empty(MaterialIconKind k, string title, string hint)
    {
        var c = Col(6, IconTile(k, 44, false), Text(title, 14, true), Caption(hint));
        foreach (var x in c.Children) x.HorizontalAlignment = HorizontalAlignment.Center;
        ((TextBlock)c.Children[2]).TextAlignment = TextAlignment.Center;
        c.Margin = new Thickness(8, 18);
        return c;
    }

    /// <summary>Two controls on one line: the first takes the room, the second keeps its size.</summary>
    public static Grid Split(Control fill, Control fixedPart, double gap = 8)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = gap };
        g.Children.Add(fill); Grid.SetColumn(fixedPart, 1); g.Children.Add(fixedPart);
        return g;
    }

    public static Button Btn(string text, Action a, MaterialIconKind? icon = null, bool accent = false, string? name = null)
    {
        object content = text;
        if (icon is { } k) content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new MaterialIcon { Kind = k, Width = 16, Height = 16 }, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
        var b = new Button { Content = content };
        if (accent) b.Classes.Add("accent");
        AutomationProperties.SetName(b, name ?? text);
        b.Click += (_, _) => a();
        return b;
    }

    public static Button Icon(MaterialIconKind k, string name, Action a)
    {
        var b = new Button { Content = new MaterialIcon { Kind = k, Width = 16, Height = 16 }, Padding = new Thickness(6) };
        b.Classes.Add("icon");
        AutomationProperties.SetName(b, name);
        ToolTip.SetTip(b, name.Split(" for ")[0]);
        b.Click += (_, _) => a();
        return b;
    }

    public static TextBox Field(string name, string value = "", string watermark = "", bool multiline = false)
    {
        var t = new TextBox { Text = value, Watermark = watermark, AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, MinHeight = multiline ? 70 : 0 };
        AutomationProperties.SetName(t, name);
        return t;
    }

    /// <summary>A password box with a show / hide button.</summary>
    public static (Control Row, TextBox Box) Secret(string name, string value = "", string watermark = "")
    {
        var t = new TextBox { Text = value, Watermark = watermark, PasswordChar = '●', RevealPassword = false };
        AutomationProperties.SetName(t, name);
        var eye = Icon(MaterialIconKind.EyeOutline, "Show " + name, () => { });
        eye.Click += (_, _) => { t.RevealPassword = !t.RevealPassword; ((MaterialIcon)eye.Content!).Kind = t.RevealPassword ? MaterialIconKind.EyeOffOutline : MaterialIconKind.EyeOutline; };
        var row = new DockPanel();
        DockPanel.SetDock(eye, Dock.Right);
        row.Children.Add(eye); row.Children.Add(t);
        return (row, t);
    }

    public static StackPanel Row(params Control[] c) { var p = new HRow { Spacing = 6 }; foreach (var x in c) p.Children.Add(x); return p; }
    public static StackPanel Col(double spacing, params Control[] c) { var p = new StackPanel { Spacing = spacing }; foreach (var x in c) p.Children.Add(x); return p; }
    public static WrapPanel Wrap(params Control[] c) { var p = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 }; foreach (var x in c) p.Children.Add(x); return p; }

    public static Border Card(Control child)
    {
        var b = new Border { Child = child, Padding = new Thickness(12, 9) };
        Res(b, Border.BackgroundProperty, "LedgeFill");
        Res(b, Border.CornerRadiusProperty, "LedgeRadius");
        b.PointerEntered += (_, _) => Res(b, Border.BackgroundProperty, "LedgeFillHover");
        b.PointerExited += (_, _) => Res(b, Border.BackgroundProperty, "LedgeFill");
        return b;
    }

    public static Control Labeled(string label, Control c) => new StackPanel { Spacing = 4, Children = { Res(new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.Medium }, TextBlock.ForegroundProperty, "LedgeText2"), c } };

    /// <summary>A strength meter under a password box.</summary>
    public static Control Meter(TextBox box)
    {
        var bar = new ProgressBar { Minimum = 0, Maximum = 4, Height = 4, MinHeight = 4 };
        var text = Caption("");
        void Update()
        {
            var (s, t) = PasswordStrength.Check(box.Text ?? "");
            bar.Value = Math.Max(0.3, s);
            Res(bar, ProgressBar.ForegroundProperty, s <= 1 ? "LedgeDanger" : s == 2 ? "LedgeWarning" : "LedgeSuccess");
            text.Text = (box.Text ?? "").Length == 0 ? "" : t;
        }
        box.TextChanged += (_, _) => Update();
        Update();
        AutomationProperties.SetName(text, "Password strength");
        return Col(2, bar, text);
    }
}

/// <summary>
/// A horizontal row that keeps text inside the width it is given (2.9.0_UI1). A plain horizontal StackPanel measures its
/// children with unlimited width, so wrapping text never wraps and runs past the panel's edge or under the next control
/// (the clipped wallet, notes and alarm texts). Here fixed parts (icons, buttons, switches) are measured first and the
/// text parts (TextBlocks and vertical stacks) share the width that is left.
/// </summary>
public class HRow : StackPanel
{
    public HRow()
    {
        Orientation = Orientation.Horizontal;
        // text and icons sit on the row's middle line unless a caller chose otherwise
        Children.CollectionChanged += (_, e) =>
        {
            if (e.NewItems == null) return;
            foreach (var c in e.NewItems.OfType<Control>())
                if (c.VerticalAlignment == VerticalAlignment.Stretch && (c is TextBlock || c.GetType().Name == "MaterialIcon")) c.VerticalAlignment = VerticalAlignment.Center;
        };
    }

    static bool Flexible(Control c) => c is TextBlock || (c is StackPanel { Orientation: Orientation.Vertical } && c is not HRow);

    protected override Size MeasureOverride(Size available)
    {
        if (Orientation != Orientation.Horizontal || double.IsInfinity(available.Width)) return base.MeasureOverride(available);
        var visible = Children.Where(c => c.IsVisible).ToList();
        double used = 0, h = 0;
        var flex = new List<Control>();
        foreach (var c in visible)
        {
            if (Flexible(c)) { flex.Add(c); continue; }
            c.Measure(new Size(double.PositiveInfinity, available.Height));
            used += c.DesiredSize.Width; h = Math.Max(h, c.DesiredSize.Height);
        }
        used += Spacing * Math.Max(0, visible.Count - 1);
        // natural widths first: text that fits keeps its width, the rest shares what is left
        var left = Math.Max(0, available.Width - used);
        var natural = flex.Select(f => { f.Measure(new Size(double.PositiveInfinity, available.Height)); return f.DesiredSize.Width; }).ToList();
        if (natural.Sum() > left && flex.Count > 0)
        {
            var share = left / flex.Count;
            var small = natural.Where(n => n <= share).Sum();
            var bigCount = natural.Count(n => n > share);
            var bigShare = bigCount > 0 ? Math.Max(0, (left - small) / bigCount) : share;
            for (var i = 0; i < flex.Count; i++) flex[i].Measure(new Size(natural[i] <= share ? natural[i] : bigShare, available.Height));
        }
        foreach (var f in flex) { used += f.DesiredSize.Width; h = Math.Max(h, f.DesiredSize.Height); }
        return new Size(Math.Min(used, available.Width), h);
    }
}
