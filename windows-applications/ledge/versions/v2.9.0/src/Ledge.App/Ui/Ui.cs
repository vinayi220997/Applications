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
    public static MaterialIcon Icon(MaterialIconKind kind, double size = 18) => new() { Kind = kind, Width = size, Height = size };

    public static Button IconButton(MaterialIconKind kind, string tip, Action onClick, double size = 18)
    {
        var b = new Button { Content = Icon(kind, size), Padding = new Thickness(6), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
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
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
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

    public static TextBlock Title(string text) => new() { Text = text, FontSize = 16, FontWeight = FontWeight.SemiBold };
    public static TextBlock Text(string text, double size = 13) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Caption(string text) => new() { Text = text, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };

    public static TextBox Input(string watermark, string text = "", bool multiline = false, double height = 0)
    {
        var t = new TextBox { Watermark = watermark, Text = text, AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap };
        if (height > 0) t.Height = height;
        if (multiline) { t.FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"); t.FontSize = 12; }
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
        Padding = new Thickness(10),
        CornerRadius = new CornerRadius(8),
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

    public static ScrollViewer Scroll(Control c, double maxHeight) => new() { Content = c, MaxHeight = maxHeight, Padding = new Thickness(0, 0, 14, 8), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    public static Control Separator() => new Border { Height = 1, Background = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)), Margin = new Thickness(0, 4) };
}

/// <summary>Short, non-blocking notification near the bottom-right of the primary screen.</summary>
public static class Toast
{
    static Window? _win;
    static DispatcherTimer? _timer;
    public static string? LastMessage { get; private set; }

    public static void Show(string message, bool error = false, int seconds = 3)
    {
        LastMessage = message;
        if (!error && AppHost.Settings is { ShowNotifications: false }) return;   // Settings › General › Notifications
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                _win?.Close();
                var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 340, Foreground = Brushes.White, FontSize = 13 };
                _win = new Window
                {
                    SystemDecorations = SystemDecorations.None,
                    ShowInTaskbar = false,
                    Topmost = true,
                    CanResize = false,
                    ShowActivated = false,
                    SizeToContent = SizeToContent.WidthAndHeight,
                    Background = Brushes.Transparent,
                    TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
                    Content = new Border
                    {
                        Background = new SolidColorBrush(error ? Color.Parse("#E6B3261E") : Color.Parse("#E6202020")),
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(14, 10),
                        Child = U.Row(8, U.Icon(error ? MaterialIconKind.AlertCircleOutline : MaterialIconKind.CheckCircleOutline, 18), text),
                    },
                };
                foreach (var t in _win.GetLogicalDescendants<Material.Icons.Avalonia.MaterialIcon>()) t.Foreground = Brushes.White;
                _win.Opened += (_, _) =>
                {
                    var screen = _win.Screens.Primary;
                    if (screen == null) return;
                    var wa = screen.WorkingArea;
                    var size = PixelSize.FromSize(_win.ClientSize, screen.Scaling);
                    _win.Position = new PixelPoint(wa.Right - size.Width - 24, wa.Bottom - size.Height - 24);
                };
                _win.Show();
                _timer?.Stop();
                _timer = new DispatcherTimer(TimeSpan.FromSeconds(seconds), DispatcherPriority.Normal, (_, _) => { _timer!.Stop(); _win?.Close(); _win = null; });
                _timer.Start();
            }
            catch (Exception ex) { Log.Error("toast", ex); }
        });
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
