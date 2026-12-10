using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Ledge.Ext.Wallet;

/// <summary>Small building blocks shared by the wallet and notes panels.</summary>
public static class W
{
    public static TextBlock Text(string t, double size = 13, bool bold = false) => new() { Text = t, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal };
    public static TextBlock Caption(string t) => new() { Text = t, FontSize = 12, Opacity = 0.72, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Error() => new() { Foreground = new SolidColorBrush(Color.Parse("#D13438")), TextWrapping = TextWrapping.Wrap, FontSize = 12 };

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
        var b = new Button { Content = new MaterialIcon { Kind = k, Width = 16, Height = 16 }, Padding = new Thickness(5), Background = Brushes.Transparent };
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

    public static StackPanel Row(params Control[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 }; foreach (var x in c) p.Children.Add(x); return p; }
    public static StackPanel Col(double spacing, params Control[] c) { var p = new StackPanel { Spacing = spacing }; foreach (var x in c) p.Children.Add(x); return p; }
    public static WrapPanel Wrap(params Control[] c) { var p = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 }; foreach (var x in c) p.Children.Add(x); return p; }

    public static Border Card(Control child) => new() { Child = child, Padding = new Thickness(8, 6), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(0x14, 0x80, 0x80, 0x80)) };

    public static Control Labeled(string label, Control c) => new StackPanel { Spacing = 2, Children = { new TextBlock { Text = label, FontSize = 12, Opacity = 0.8 }, c } };

    /// <summary>A strength meter under a password box.</summary>
    public static Control Meter(TextBox box)
    {
        var bar = new ProgressBar { Minimum = 0, Maximum = 4, Height = 4, MinHeight = 4 };
        var text = Caption("");
        void Update()
        {
            var (s, t) = PasswordStrength.Check(box.Text ?? "");
            bar.Value = Math.Max(0.3, s);
            bar.Foreground = new SolidColorBrush(Color.Parse(s <= 1 ? "#D13438" : s == 2 ? "#CA8A04" : "#16A34A"));
            text.Text = (box.Text ?? "").Length == 0 ? "" : t;
        }
        box.TextChanged += (_, _) => Update();
        Update();
        AutomationProperties.SetName(text, "Password strength");
        return Col(2, bar, text);
    }
}
