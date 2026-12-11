using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Material.Icons;
using Material.Icons.Avalonia;

namespace Ledge.App.Ui;

/// <summary>Small helpers so panels can be written compactly in C#.</summary>
public static class U
{
    // two overloads, not one optional parameter: extensions built for 2.9.0 call Icon(kind, size) and must keep working
    public static MaterialIcon Icon(MaterialIconKind kind, double size = 18) => Icons.Of(kind, size, false);
    public static MaterialIcon Icon(MaterialIconKind kind, double size, bool filled) => Icons.Of(kind, size, filled);

    /// <summary>
    /// A tool's icon in the style picked in Settings › Appearance › Tool icons (3.0.0_UI1): Normal; Colourful (the icon
    /// in the tool's colour on a soft tile of that colour); 3D or Flat (a picture). Takes the same room as the plain icon.
    /// A tool that has nothing for the style keeps its normal icon.
    /// </summary>
    public static Control ToolIcon(Sill sill, double size)
    {
        var style = AppHost.Settings.IconStyle;
        if (Ledge.Core.ToolIconRules.PictureKind(style) is { } kind)
        {
            string? pic = null;
            try { pic = sill.IconPicture(kind); } catch { }
            if (pic != null && Picture(pic) is { } bmp)
                return new Image { Source = bmp, Width = size + 2, Height = size + 2, Margin = new Thickness(-1), VerticalAlignment = VerticalAlignment.Center, Tag = "picture-icon" };
            return Icon(sill.Icon, size);
        }
        string? hex = null;
        try { hex = style == "Colourful" ? sill.IconColor : null; } catch { }
        if (hex == null || !Color.TryParse(hex, out var c)) return Icon(sill.Icon, size);
        var dark = Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        var fg = dark ? Color.FromRgb((byte)(c.R + (255 - c.R) * 0.35), (byte)(c.G + (255 - c.G) * 0.35), (byte)(c.B + (255 - c.B) * 0.35)) : c;
        var icon = Icon(sill.Icon, Math.Round(size * 0.78), true);
        icon.Foreground = new SolidColorBrush(fg);
        return new Border
        {
            Width = size + 4, Height = size + 4, Margin = new Thickness(-2), CornerRadius = new CornerRadius(Math.Round((size + 4) * 0.3)),
            Background = new SolidColorBrush(Color.FromArgb((byte)(dark ? 0x40 : 0x26), c.R, c.G, c.B)),
            Child = icon, VerticalAlignment = VerticalAlignment.Center, Tag = "colour-icon",
        };
    }

    static readonly Dictionary<string, Bitmap?> Pictures = new();
    static Bitmap? Picture(string source)
    {
        if (Pictures.TryGetValue(source, out var b)) return b;
        try
        {
            b = source.StartsWith("avares://") ? new Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri(source))) : new Bitmap(source);
        }
        catch (Exception ex) { Log.Error("tool icon picture " + source, ex); b = null; }
        return Pictures[source] = b;
    }

    public static Button IconButton(MaterialIconKind kind, string tip, Action onClick, double size = 18)
    {
        var b = new Button { Content = Icon(kind, size), Classes = { "icon" } };
        ToolTip.SetTip(b, tip);
        Avalonia.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => Safe(onClick);
        return b;
    }

    public static Button Btn(string text, Action onClick, MaterialIconKind? icon = null, bool accent = false)
    {
        object content = text;
        if (icon is { } k) content = Row(4, Icon(k, 16), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Content = content, Padding = new Thickness(10, 5) };
        if (accent) b.Classes.Add("accent");
        b.Click += (_, _) => Safe(onClick);
        return b;
    }

    public static Button BtnAsync(string text, Func<Task> onClick, MaterialIconKind? icon = null, bool accent = false)
    {
        var b = Btn(text, () => { }, icon, accent);
        b.Click += async (_, _) =>
        {
            b.IsEnabled = false;
            try { await onClick(); }
            catch (Exception ex) { Toast.Show(ex.Message, error: true); Log.Error("action " + text, ex); }
            finally { b.IsEnabled = true; }
        };
        return b;
    }

    public static async Task SafeAsync(Func<Task> a)
    {
        try { await a(); }
        catch (Exception ex) { Toast.Show(ex.Message, error: true); Log.Error("ui action", ex); }
    }

    public static void Safe(Action a)
    {
        try { a(); }
        catch (Exception ex) { Toast.Show(ex.Message, error: true); Log.Error("ui action", ex); }
    }

    public static StackPanel Row(double spacing, params Control[] children)
    {
        var p = new HRow { Spacing = spacing };
        p.Children.AddRange(children);
        return p;
    }

    public static StackPanel Col(double spacing, params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Vertical, Spacing = spacing };
        p.Children.AddRange(children);
        return p;
    }

    public static WrapPanel Wrap(params Control[] children)
    {
        var p = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 6 };
        p.Children.AddRange(children);
        return p;
    }

    public static TextBlock Title(string text) => new() { Text = text, FontSize = Ty.Subtitle, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Text(string text, double size = 13) => new() { Text = text, FontSize = size == 13 ? Ty.Body : Ty.X(size), TextWrapping = TextWrapping.Wrap };
    public static TextBlock Caption(string text) => new() { Text = text, FontSize = Ty.Caption, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } };

    public static TextBox Input(string watermark, string text = "", bool multiline = false, double height = 0)
    {
        var t = new TextBox { Watermark = watermark, Text = text, AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap };
        if (height > 0) t.Height = height;
        if (multiline) { t.FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"); t.FontSize = Ty.X(12); }
        return t;
    }

    public static NumericUpDown Number(double value, double min, double max, double step = 1) =>
        new() { Value = (decimal)value, Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)step, FormatString = "0", MinWidth = 120 };

    public static ComboBox Combo(IEnumerable<string> items, string? selected = null)
    {
        var list = items.ToList();
        return new ComboBox { ItemsSource = list, SelectedItem = selected != null && list.Contains(selected) ? selected : list.FirstOrDefault(), MinWidth = 120 };
    }

    /// <summary>Rounded card; its background comes from the "card" style so it can highlight on hover.</summary>
    public static Border Card(Control child) => new()
    {
        Child = child,
        Padding = new Thickness(12, 10),
        Classes = { "card" },
    };

    public static Bitmap? Image(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) return null;
        try { using var ms = new MemoryStream(bytes); return new Bitmap(ms); } catch { return null; }
    }

    public static Bitmap? ImageFile(string path)
    {
        try { return File.Exists(path) ? new Bitmap(path) : null; } catch { return null; }
    }

    public static async Task Copy(string text, string? what = null)
    {
        await AppHost.Platform.SetClipboardTextAsync(text, addToHistory: true);
        Toast.Show((what ?? "Text") + " copied");
    }

    /// <summary>Runs <paramref name="refresh"/> every second while the control is on screen.</summary>
    public static T Live<T>(T control, Action refresh) where T : Control
    {
        void Tick() => Safe(refresh);
        control.AttachedToVisualTree += (_, _) => AppHost.Tick += Tick;
        control.DetachedFromVisualTree += (_, _) => AppHost.Tick -= Tick;
        return control;
    }

    /// <summary>Subscribes while the control is on screen, so rebuilt bars don't leak handlers.</summary>
    public static T WhileAttached<T>(T control, Action subscribe, Action unsubscribe) where T : Control
    {
        control.AttachedToVisualTree += (_, _) => subscribe();
        control.DetachedFromVisualTree += (_, _) => unsubscribe();
        return control;
    }

    // The room for the scroll bar and the bottom gap is a Border around the content, not ScrollViewer.Padding: Avalonia leaves
    // ScrollViewer.Padding out of the scroll extent, so content arranged 8 px shorter than it needs and its last line was cut (2.9.0_UI1).
    public static ScrollViewer Scroll(Control c, double maxHeight) => new() { Content = new Border { Child = c, Padding = new Thickness(0, 0, 14, 8) }, MaxHeight = maxHeight, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    public static Control Separator() => new Border { Height = 1, Margin = new Thickness(0, 6) }.Also(b => b.Res(Border.BackgroundProperty, "LedgeStroke"));
}

/// <summary>Short, non-blocking notification near the bottom-right of the primary screen: a raised card with a coloured
/// icon that slides up and fades in, and fades out again (2.9.0_UI1). An optional action button (e.g. Undo).</summary>
public static class Toast
{
    static Window? _win;
    static DispatcherTimer? _timer;
    public static string? LastMessage { get; private set; }

    public static void Show(string message, bool error = false, int seconds = 3) => Show(message, error, seconds, null, null);

    public static void Show(string message, bool error, int seconds, string? actionText, Action? action)
    {
        LastMessage = message;
        if (!error && AppHost.Settings is { ShowNotifications: false }) return;   // Settings › General › Notifications
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var old = _win; _win = null;
                if (old != null) { try { old.Close(); } catch { } }
                var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 320, FontSize = Ty.Body, VerticalAlignment = VerticalAlignment.Center };
                text.Res(TextBlock.ForegroundProperty, "LedgeText");
                var icon = U.Icon(error ? MaterialIconKind.AlertCircleOutline : MaterialIconKind.CheckCircleOutline, 20, filled: true);
                icon.Res(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, error ? "LedgeDanger" : "LedgeAccent");
                var row = new DockPanel { LastChildFill = true };
                DockPanel.SetDock(icon, Dock.Left); icon.Margin = new Thickness(0, 0, 10, 0); row.Children.Add(icon);
                Window? me = null;
                if (actionText != null && action != null)
                {
                    var act = new Button { Content = actionText, Classes = { "tonal" }, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    act.Click += (_, _) => { U.Safe(action); me?.Close(); };
                    DockPanel.SetDock(act, Dock.Right); row.Children.Add(act);
                }
                row.Children.Add(text);
                var card = new Border { Child = row, Padding = new Thickness(14, 11), Margin = new Thickness(16), MinWidth = 220, BorderThickness = new Thickness(1) };
                card.Res(Border.BackgroundProperty, "LedgeSurface").Res(Border.BorderBrushProperty, "LedgeStroke").Res(Border.CornerRadiusProperty, "LedgeRadiusLarge").Res(Border.BoxShadowProperty, "LedgeShadow");
                me = _win = new Window
                {
                    SystemDecorations = SystemDecorations.None,
                    ShowInTaskbar = false,
                    Topmost = true,
                    CanResize = false,
                    ShowActivated = false,
                    SizeToContent = SizeToContent.WidthAndHeight,
                    Background = Brushes.Transparent,
                    TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
                    Content = Motion.In(card, 0, 14),
                };
                var w = _win;
                w.Opened += (_, _) =>
                {
                    var screen = w.Screens.Primary;
                    if (screen == null) return;
                    var wa = screen.WorkingArea;
                    var size = PixelSize.FromSize(w.ClientSize, screen.Scaling);
                    w.Position = new PixelPoint(wa.Right - size.Width - 8, wa.Bottom - size.Height - 8);
                };
                w.Show();
                _timer?.Stop();
                _timer = new DispatcherTimer(TimeSpan.FromSeconds(seconds), DispatcherPriority.Normal, (_, _) =>
                {
                    _timer!.Stop();
                    if (_win != w) return;
                    _win = null;
                    Motion.Out(card, () => { try { w.Close(); } catch { } }, 0, 10);
                });
                _timer.Start();
            }
            catch (Exception ex) { Log.Error("toast", ex); }
        });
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

internal static class LogicalExtensions
{
    public static IEnumerable<T> GetLogicalDescendants<T>(this Avalonia.LogicalTree.ILogical root) where T : class
    {
        foreach (var c in root.LogicalChildren)
        {
            if (c is T t) yield return t;
            foreach (var d in c.GetLogicalDescendants<T>()) yield return d;
        }
    }
}

internal static class FluentExtensions
{
    /// <summary>Runs <paramref name="configure"/> on the object and returns it, for inline setup.</summary>
    public static T Also<T>(this T obj, Action<T> configure) { configure(obj); return obj; }
}

/// <summary>Subtle Fluent-style motion. Everything is skipped when animations are off in Settings.</summary>
public static class Motion
{
    static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(180);
    static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(240);
    static bool On => AppHost.Settings.Animations;
    public static bool Enabled => On;

    static void Ensure(Control c)
    {
        if (c.Transitions is { Count: > 0 }) return;
        c.Transitions = new Avalonia.Animation.Transitions
        {
            new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty, Duration = Fast, Easing = new Avalonia.Animation.Easings.CubicEaseOut() },
            new Avalonia.Animation.TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = Slow, Easing = new Avalonia.Animation.Easings.CubicEaseOut() },
        };
    }

    /// <summary>Slides and fades a control in once it is on screen. <paramref name="dx"/>/<paramref name="dy"/>: where it starts from.</summary>
    public static T In<T>(T c, double dx = -10, double dy = 0) where T : Control
    {
        if (!On) return c;
        c.Opacity = 0;
        c.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse($"translate({dx}px, {dy}px)");
        void Go(object? s, VisualTreeAttachmentEventArgs e)
        {
            c.AttachedToVisualTree -= Go;
            Ensure(c);
            Dispatcher.UIThread.Post(() =>
            {
                c.Opacity = 1;
                c.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse("translate(0px, 0px)");
            }, DispatcherPriority.Background);
        }
        if (c.IsAttachedToVisualTree()) Go(null, null!); else c.AttachedToVisualTree += Go;
        return c;
    }

    /// <summary>Fades and slides a control out, then runs <paramref name="done"/> (usually removing it).</summary>
    public static void Out(Control c, Action done, double dx = 10, double dy = 0)
    {
        if (!On || !c.IsAttachedToVisualTree()) { done(); return; }
        Ensure(c);
        c.Opacity = 0;
        c.RenderTransform = Avalonia.Media.Transformation.TransformOperations.Parse($"translate({dx}px, {dy}px)");
        DispatcherTimer.RunOnce(() => { done(); c.Opacity = 1; c.RenderTransform = null; }, Slow);
    }

    /// <summary>Shows a control's children (e.g. card actions) only while the pointer is over <paramref name="host"/>; keeps the space so nothing jumps.</summary>
    public static void RevealOnHover(Control host, Control reveal)
    {
        reveal.Opacity = 0;
        reveal.IsHitTestVisible = false;
        if (On) reveal.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) } };
        host.PointerEntered += (_, _) => { reveal.Opacity = 1; reveal.IsHitTestVisible = true; };
        host.PointerExited += (_, _) => { reveal.Opacity = 0; reveal.IsHitTestVisible = false; };
        host.GotFocus += (_, _) => { reveal.Opacity = 1; reveal.IsHitTestVisible = true; };
    }
}
