using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>
/// The 2.9.0_UI1 component set, built on the design tokens (<see cref="Look"/>, <see cref="Ty"/>): section labels, soft groups,
/// icon tiles, segmented controls, pills, setting rows, badges and empty states. Every panel uses these so the same thing
/// always looks and behaves the same way.
/// </summary>
public static class Kit
{
    /// <summary>Small caps label over a group ("CAPTURE FROM").</summary>
    public static TextBlock Label(string text) => new TextBlock { Text = text.ToUpperInvariant(), Classes = { "label" }, Margin = new Thickness(2, 4, 0, 0) };

    /// <summary>A label and its content.</summary>
    public static StackPanel Section(string title, params Control[] items)
    {
        var p = new StackPanel { Spacing = Look.Gap - 2 };
        p.Children.Add(Label(title));
        p.Children.AddRange(items);
        return p;
    }

    /// <summary>A soft filled group (no outline).</summary>
    public static Border Group(Control child, Thickness? padding = null)
    {
        var b = new Border { Child = child, Classes = { "group" } };
        if (padding is { } p) b.Padding = p;
        return b;
    }

    public static TextBlock Title(string text) => new() { Text = text, FontSize = Ty.Subtitle, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Body(string text, bool strong = false) => new() { Text = text, FontSize = Ty.Body, FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Secondary(string text) => new() { Text = text, FontSize = Ty.Caption, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } };

    /// <summary>Selectable icon tiles (modes: Area, Window, Full screen…). <paramref name="onSelect"/> gets the index.</summary>
    public static TileSet Tiles(IEnumerable<(MaterialIconKind Icon, string Title, string Sub)> items, int selected, Action<int> onSelect, int columns = 3)
        => new(items.ToList(), selected, onSelect, columns);

    /// <summary>Segmented control: a few exclusive choices on one filled track.</summary>
    public static Segmented Segments(IReadOnlyList<string> items, int selected, Action<int> onSelect, IReadOnlyList<MaterialIconKind>? icons = null)
        => new(items, selected, onSelect, icons);

    /// <summary>Quick-choice pills ("5m 15m 30m 1h"). <paramref name="selected"/> -1 for none.</summary>
    public static WrapPanel Pills(IReadOnlyList<string> items, int selected, Action<int> onSelect)
    {
        var w = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        for (var i = 0; i < items.Count; i++)
        {
            var idx = i;
            var b = new Button { Content = items[i], Classes = { "pill" } };
            if (i == selected) b.Classes.Add("selected");
            b.Click += (_, _) =>
            {
                foreach (var o in w.Children.OfType<Button>()) o.Classes.Remove("selected");
                b.Classes.Add("selected");
                U.Safe(() => onSelect(idx));
            };
            Avalonia.Automation.AutomationProperties.SetName(b, items[i]);
            w.Children.Add(b);
        }
        return w;
    }

    /// <summary>One pill button (an action, not a choice).</summary>
    public static Button Pill(string text, Action onClick, MaterialIconKind? icon = null)
    {
        object content = icon is { } k ? U.Row(5, U.Icon(k, 14), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }) : text;
        var b = new Button { Content = content, Classes = { "pill" } };
        Avalonia.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => U.Safe(onClick);
        return b;
    }

    /// <summary>Setting-style row: tinted icon, title and hint on the left, a control on the right; text wraps, never runs under the control.</summary>
    public static Control Row(MaterialIconKind icon, string title, string? hint, Control? right)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 40 };
        var ic = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(8), Child = U.Icon(icon, 17).Also(x => { x.HorizontalAlignment = HorizontalAlignment.Center; x.Res(TemplatedControl.ForegroundProperty, "LedgeAccent"); }), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        ic.Res(Border.BackgroundProperty, "LedgeAccentSoftFill");
        g.Children.Add(ic);
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Body(title, true));
        if (!string.IsNullOrEmpty(hint)) text.Children.Add(Secondary(hint));
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        if (right != null)
        {
            right.VerticalAlignment = VerticalAlignment.Center;
            right.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(right, 2);
            g.Children.Add(right);
        }
        return g;
    }

    /// <summary>The panel's main action: full width, accent.</summary>
    public static Button Primary(string text, Action onClick, MaterialIconKind? icon = null)
    {
        var b = U.Btn(text, onClick, icon, accent: true);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.MinHeight = 38;
        b.VerticalContentAlignment = VerticalAlignment.Center;
        return b;
    }

    public static Button PrimaryAsync(string text, Func<Task> onClick, MaterialIconKind? icon = null)
    {
        var b = U.BtnAsync(text, onClick, icon, accent: true);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.HorizontalContentAlignment = HorizontalAlignment.Center;
        b.MinHeight = 38;
        b.VerticalContentAlignment = VerticalAlignment.Center;
        return b;
    }

    /// <summary>Tinted secondary button (accent text on a soft accent fill).</summary>
    public static Button Tonal(string text, Action onClick, MaterialIconKind? icon = null)
    {
        var b = U.Btn(text, onClick, icon);
        b.Classes.Add("tonal");
        return b;
    }

    /// <summary>A small rounded badge ("Pre-installed", "Update", "Third-party").</summary>
    public static Border Badge(string text, string tone = "neutral")
    {
        var t = new TextBlock { Text = text, FontSize = Ty.X(11), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border { Child = t, CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 2), VerticalAlignment = VerticalAlignment.Center };
        switch (tone)
        {
            case "accent": b.Res(Border.BackgroundProperty, "LedgeAccentSoftFill"); t.Res(TextBlock.ForegroundProperty, "LedgeAccent"); break;
            case "warning": b.Background = new SolidColorBrush(Color.FromArgb(0x30, 0xF7, 0xA0, 0x0C)); t.Res(TextBlock.ForegroundProperty, "LedgeWarning"); break;
            case "danger": b.Res(Border.BackgroundProperty, "LedgeDangerSoft"); t.Res(TextBlock.ForegroundProperty, "LedgeDanger"); break;
            case "success": b.Background = new SolidColorBrush(Color.FromArgb(0x26, 0x10, 0x89, 0x3E)); t.Res(TextBlock.ForegroundProperty, "LedgeSuccess"); break;
            default: b.Res(Border.BackgroundProperty, "LedgeFill"); t.Res(TextBlock.ForegroundProperty, "LedgeText2"); break;
        }
        return b;
    }

    /// <summary>Friendly empty list: an icon, a line saying what goes here, and the first action.</summary>
    public static Control Empty(MaterialIconKind icon, string title, string? hint = null, Control? action = null)
    {
        var ic = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(24), HorizontalAlignment = HorizontalAlignment.Center, Child = U.Icon(icon, 22).Also(x => { x.HorizontalAlignment = HorizontalAlignment.Center; x.Res(TemplatedControl.ForegroundProperty, "LedgeText2"); }) };
        ic.Res(Border.BackgroundProperty, "LedgeFill");
        var p = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(8, 14) };
        p.Children.Add(ic);
        p.Children.Add(Body(title, true).Also(t => t.TextAlignment = TextAlignment.Center));
        if (!string.IsNullOrEmpty(hint)) p.Children.Add(Secondary(hint).Also(t => t.TextAlignment = TextAlignment.Center));
        if (action != null) { action.HorizontalAlignment = HorizontalAlignment.Center; action.Margin = new Thickness(0, 4, 0, 0); p.Children.Add(action); }
        return Motion.In(p, 0, 6);
    }

    /// <summary>Expandable section (Snooze, Sound…): a soft group whose header opens it with a short animation.</summary>
    public static Expander Expandable(string title, string? hint, Control content, bool open = false, MaterialIconKind? icon = null)
    {
        var head = new StackPanel { Spacing = 1 };
        head.Children.Add(Body(title, true));
        if (!string.IsNullOrEmpty(hint)) head.Children.Add(Secondary(hint));
        object header = icon is { } k ? U.Row(10, U.Icon(k, 18), head) : head;
        return new Expander { Header = header, Content = content, IsExpanded = open, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    }

    /// <summary>Thin divider (used sparingly; spacing separates most things).</summary>
    public static Border Divider() => new Border { Height = 1, Margin = new Thickness(0, 4) }.Also(b => b.Res(Border.BackgroundProperty, "LedgeStroke"));
}

/// <summary>Icon tiles with one selected (accent tint + outline).</summary>
public sealed class TileSet : UniformGrid
{
    readonly List<Button> _tiles = new();
    public int Selected { get; private set; }

    public TileSet(IReadOnlyList<(MaterialIconKind Icon, string Title, string Sub)> items, int selected, Action<int> onSelect, int columns)
    {
        Columns = Math.Max(1, Math.Min(columns, items.Count));
        for (var i = 0; i < items.Count; i++)
        {
            var idx = i;
            var (icon, title, sub) = items[i];
            var ic = U.Icon(icon, 22);
            var content = new StackPanel { Spacing = 3, Children = { ic, new TextBlock { Text = title, FontSize = Ty.Body, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap } } };
            if (!string.IsNullOrEmpty(sub)) content.Children.Add(new TextBlock { Text = sub, FontSize = Ty.X(11), TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } });
            var b = new Button { Content = content, Classes = { "tile" }, Margin = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, MinHeight = 84 };
            ToolTip.SetTip(b, string.IsNullOrEmpty(sub) ? title : title + ": " + sub);
            Avalonia.Automation.AutomationProperties.SetName(b, title);
            b.Click += (_, _) => { Select(idx); U.Safe(() => onSelect(idx)); };
            _tiles.Add(b);
            Children.Add(b);
        }
        Select(selected);
        // tiles often act at once (Read area, Capture window): arrows only move the focus; Enter or Space picks
        ArrowKeys(this, _tiles, () => Selected, _ => { }, Columns);
    }

    public void Select(int i)
    {
        Selected = i;
        for (var k = 0; k < _tiles.Count; k++)
        {
            _tiles[k].Classes.Set("selected", k == i);
            if (_tiles[k].Content is StackPanel sp && sp.Children.FirstOrDefault() is Material.Icons.Avalonia.MaterialIcon ic)
            {
                ic.Classes.Set("filled", k == i);
                if (k == i) ic.Res(TemplatedControl.ForegroundProperty, "LedgeAccent"); else ic.ClearValue(TemplatedControl.ForegroundProperty);
            }
        }
    }

    public IReadOnlyList<Button> Buttons => _tiles;

    /// <summary>Left / Right (and Up / Down) move the choice like a Windows radio group (2.9.0_UI1).</summary>
    internal static void ArrowKeys(Control owner, IReadOnlyList<Button> buttons, Func<int> selected, Action<int> pick, int columns)
    {
        owner.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            var step = e.Key switch { Avalonia.Input.Key.Left => -1, Avalonia.Input.Key.Right => 1, Avalonia.Input.Key.Up => -columns, Avalonia.Input.Key.Down => columns, _ => 0 };
            if (step == 0 || buttons.Count == 0) return;
            var cur = buttons.ToList().FindIndex(b => b.IsFocused);
            if (cur < 0) cur = selected();
            var next = Math.Clamp(cur + step, 0, buttons.Count - 1);
            if (next == cur || !buttons[next].IsEffectivelyEnabled) return;
            buttons[next].Focus(Avalonia.Input.NavigationMethod.Directional);
            pick(next);
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }
}

/// <summary>Segmented control: the selected segment is a raised surface on a filled track.</summary>
public sealed class Segmented : Border
{
    readonly List<Button> _buttons = new();
    public int Selected { get; private set; }

    public Segmented(IReadOnlyList<string> items, int selected, Action<int> onSelect, IReadOnlyList<MaterialIconKind>? icons)
    {
        var g = new UniformGrid { Rows = 1 };
        for (var i = 0; i < items.Count; i++)
        {
            var idx = i;
            object content = icons != null && i < icons.Count ? U.Row(6, U.Icon(icons[i], 15), new TextBlock { Text = items[i], VerticalAlignment = VerticalAlignment.Center }) : items[i];
            var b = new Button { Content = content, Classes = { "seg" }, HorizontalAlignment = HorizontalAlignment.Stretch };
            Avalonia.Automation.AutomationProperties.SetName(b, items[i]);
            b.Click += (_, _) => { if (Selected == idx) return; Select(idx); U.Safe(() => onSelect(idx)); };
            _buttons.Add(b);
            g.Children.Add(b);
        }
        Child = g;
        Padding = new Thickness(3);
        CornerRadius = new CornerRadius(10);
        this.Res(BackgroundProperty, "LedgeFill");
        Select(selected);
        TileSet.ArrowKeys(this, _buttons, () => Selected, i => { if (Selected == i) return; Select(i); U.Safe(() => onSelect(i)); }, _buttons.Count);
    }

    public void Select(int i)
    {
        Selected = i;
        for (var k = 0; k < _buttons.Count; k++) _buttons[k].Classes.Set("selected", k == i);
    }

    public IReadOnlyList<Button> Buttons => _buttons;
}
