using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Ledge.Ext.Tasks.Ui;

/// <summary>Small building blocks in Ledge's look (theme tokens from Ledge, so light/dark and accent follow the app).</summary>
public static class K
{
    public static T Res<T>(T c, AvaloniaProperty p, string key) where T : AvaloniaObject { c[!p] = new DynamicResourceExtension(key); return c; }

    public static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
    public static IBrush Soft(string hex, byte alpha = 0x26) { var c = Color.Parse(hex); return new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)); }

    public static TextBlock Text(string t, double size = 13, bool bold = false, bool wrap = true) =>
        new() { Text = t, FontSize = size, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center };
    public static TextBlock Dim(string t, double size = 12) => Res(Text(t, size), TextBlock.ForegroundProperty, "LedgeText2");
    public static TextBlock Faint(string t, double size = 11.5) => Res(Text(t, size), TextBlock.ForegroundProperty, "LedgeTextTertiary");
    public static TextBlock Label(string t) { var x = Dim(t.ToUpperInvariant(), 11); x.FontWeight = FontWeight.SemiBold; x.LetterSpacing = 0.6; x.Margin = new Thickness(0, 10, 0, 4); return x; }
    public static TextBlock Mono(string t, double size = 12) => new() { Text = t, FontSize = size, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"), VerticalAlignment = VerticalAlignment.Center };

    public static MaterialIcon Icon(MaterialIconKind k, double size = 16) => new() { Kind = k, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>A coloured rounded label (status, category).</summary>
    public static Border Pill(string text, string color, bool small = true)
    {
        var tb = new TextBlock { Text = text, FontSize = small ? 11 : 12.5, FontWeight = FontWeight.SemiBold, Foreground = Brush(color), VerticalAlignment = VerticalAlignment.Center };
        return new Border { Child = tb, Background = Soft(color, 0x2E), CornerRadius = new CornerRadius(10), Padding = new Thickness(small ? 7 : 9, small ? 1.5 : 3), VerticalAlignment = VerticalAlignment.Center };
    }

    public static Border Dot(string color, double size = 9) => new() { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Brush(color), VerticalAlignment = VerticalAlignment.Center };

    public static Border IdChip(string id)
    {
        var b = new Border { Child = Mono(id, 11.5), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 1.5), VerticalAlignment = VerticalAlignment.Center };
        return Res(b, Border.BackgroundProperty, "LedgeFill");
    }

    public static Button Btn(string text, Action a, MaterialIconKind? icon = null, bool accent = false, string? name = null, string? tip = null)
    {
        object content = text;
        if (icon is { } k) content = text.Length == 0 ? Icon(k) : new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Icon(k), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
        var b = new Button { Content = content, VerticalAlignment = VerticalAlignment.Center };
        if (accent) b.Classes.Add("accent");
        AutomationProperties.SetName(b, name ?? (text.Length > 0 ? text : tip ?? ""));
        if (tip != null) ToolTip.SetTip(b, tip);
        b.Click += (_, _) => a();
        return b;
    }

    public static Button IconBtn(MaterialIconKind k, string tip, Action a, double size = 16)
    {
        var b = new Button { Content = Icon(k, size), Padding = new Thickness(6), VerticalAlignment = VerticalAlignment.Center };
        b.Classes.Add("icon");
        AutomationProperties.SetName(b, tip);
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => a();
        return b;
    }

    /// <summary>A link-looking button (accent text, no box).</summary>
    public static Button Link(string text, Action a, MaterialIconKind? icon = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        if (icon is { } k) sp.Children.Add(Res(Icon(k, 14), MaterialIcon.ForegroundProperty, "LedgeAccent"));
        sp.Children.Add(Res(Text(text, 12.5), TextBlock.ForegroundProperty, "LedgeAccent"));
        var b = new Button { Content = sp, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(4, 3), Cursor = new Cursor(StandardCursorType.Hand) };
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => a();
        return b;
    }

    /// <summary>Segmented control (List | Board | Calendar).</summary>
    public static Border Segments(string[] items, int selected, Action<int> pick)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (var i = 0; i < items.Length; i++)
        {
            var idx = i;
            var b = new Button { Content = items[i], Padding = new Thickness(10, 0), Height = 26, MinHeight = 0, MinWidth = 0, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(0) };
            if (i == selected) { Res(b, Button.BackgroundProperty, "LedgeCardBackground"); Res(b, Button.ForegroundProperty, "LedgeAccent"); b.FontWeight = FontWeight.SemiBold; }
            else b.Background = Brushes.Transparent;
            AutomationProperties.SetName(b, items[i]);
            b.Click += (_, _) => pick(idx);
            sp.Children.Add(b);
        }
        var border = new Border { Child = sp, Padding = new Thickness(2), CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Center };
        return Res(border, Border.BackgroundProperty, "LedgeFill");
    }

    public static StackPanel Row(double spacing, params Control[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing }; foreach (var x in c) p.Children.Add(x); return p; }
    public static StackPanel Col(double spacing, params Control[] c) { var p = new StackPanel { Spacing = spacing }; foreach (var x in c) p.Children.Add(x); return p; }
    public static WrapPanel Wrap(params Control[] c) { var p = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 }; foreach (var x in c) p.Children.Add(x); return p; }

    /// <summary>A grid row: fill on the left, fixed parts on the right.</summary>
    public static Grid Split(Control fill, params Control[] right)
    {
        var g = new Grid { ColumnSpacing = 8 };
        g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        g.Children.Add(fill);
        foreach (var r in right) { g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto)); Grid.SetColumn(r, g.ColumnDefinitions.Count - 1); g.Children.Add(r); }
        return g;
    }

    public static Border Card(Control child, double pad = 10)
    {
        var b = new Border { Child = child, Padding = new Thickness(pad, pad * 0.8), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
        Res(b, Border.BackgroundProperty, "LedgeCardBackground");
        Res(b, Border.BorderBrushProperty, "LedgeStroke");
        return b;
    }

    /// <summary>Makes a border act like a button (hover tint, click).</summary>
    public static T Clickable<T>(T b, Action click, string? name = null) where T : Border
    {
        b.Cursor = new Cursor(StandardCursorType.Hand);
        if (b.Background == null) b.Background = Brushes.Transparent;
        IBrush? before = null;
        b.PointerEntered += (_, _) => { before = b.Background; Res(b, Border.BackgroundProperty, "LedgeSubtleFillHover"); };
        b.PointerExited += (_, _) => { if (before is { } x) b.Background = x; else b.ClearValue(Border.BackgroundProperty); };
        b.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) click(); };
        if (name != null) AutomationProperties.SetName(b, name);
        return b;
    }

    /// <summary>Lets a control be dragged (after the mouse moves a few pixels, so a click still works). Carries a task id.</summary>
    public static void DragSource(Control c, string taskId)
    {
        Point? down = null;
        c.PointerPressed += (_, e) => { if (e.GetCurrentPoint(c).Properties.IsLeftButtonPressed) down = e.GetPosition(c); };
        c.PointerReleased += (_, _) => down = null;
        c.PointerMoved += async (_, e) =>
        {
            if (down is not { } d || !e.GetCurrentPoint(c).Properties.IsLeftButtonPressed) return;
            var p = e.GetPosition(c);
            if (Math.Abs(p.X - d.X) + Math.Abs(p.Y - d.Y) < 8) return;
            down = null;
#pragma warning disable CS0618
            var data = new DataObject(); data.Set("ledge-task", taskId);
            await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
#pragma warning restore CS0618
        };
    }

    /// <summary>The task id being dropped, or null.</summary>
    public static string? DroppedTask(DragEventArgs e)
    {
#pragma warning disable CS0618
        return e.Data.Get("ledge-task") as string;
#pragma warning restore CS0618
    }

    public static Border Divider() => Res(new Border { Height = 1, Margin = new Thickness(0, 6) }, Border.BackgroundProperty, "LedgeDivider");

    public static TextBox Field(string name, string value = "", string watermark = "", bool multiline = false)
    {
        var t = new TextBox { Text = value, Watermark = watermark, AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap };
        AutomationProperties.SetName(t, name);
        return t;
    }

    public static ToggleSwitch Switch(string name, bool on, Action<bool> changed)
    {
        var s = new ToggleSwitch { IsChecked = on, OnContent = "", OffContent = "", VerticalAlignment = VerticalAlignment.Center, MinWidth = 0 };
        AutomationProperties.SetName(s, name);
        s.IsCheckedChanged += (_, _) => changed(s.IsChecked == true);
        return s;
    }

    /// <summary>A settings row: title + hint on the left, a control on the right.</summary>
    public static Control SettingRow(string title, string hint, Control right)
    {
        var left = Col(1, Text(title, 13));
        if (hint.Length > 0) left.Children.Add(Dim(hint, 11.5));
        var g = Split(left, right);
        g.Margin = new Thickness(0, 6);
        return g;
    }

    public static ComboBox Combo<T>(IEnumerable<T> items, T? selected, Func<T, string> label, Action<T> picked, string name)
    {
        var list = items.ToList();
        var c = new ComboBox { ItemsSource = list.Select(label).ToList(), SelectedIndex = selected == null ? -1 : list.IndexOf(selected), MinWidth = 120, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(c, name);
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex >= 0 && c.SelectedIndex < list.Count) picked(list[c.SelectedIndex]); };
        return c;
    }

    /// <summary>A menu that opens under a control.</summary>
    public static void ShowMenu(Control anchor, params (string Text, MaterialIconKind Icon, Action Run)[] items)
    {
        var menu = new ContextMenu();
        foreach (var (text, icon, run) in items)
        {
            if (text == "-") { menu.Items.Add(new Separator()); continue; }
            var mi = new MenuItem { Header = text, Icon = Icon(icon) };
            mi.Click += (_, _) => run();
            menu.Items.Add(mi);
        }
        menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
        menu.Open(anchor);
    }

    public static readonly string[] PriorityNames = { "None", "Low", "Medium", "High" };
    public static readonly string[] PriorityColors = { "#94A3B8", "#0EA5E9", "#D97706", "#DC2626" };
}
