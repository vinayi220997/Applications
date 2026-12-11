using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Shared input/output layout for text tools: input (pre-filled from the clipboard), actions, output with Copy / Paste back.</summary>
internal static class TextWorkbench
{
    public static (TextBox Input, TextBox Output, Control Footer) Create(string watermark)
    {
        var input = U.Input(watermark, multiline: true, height: 120);
        var output = U.Input("Result", multiline: true, height: 140);
        output.IsReadOnly = true;
        input.AttachedToVisualTree += async (_, _) =>
        {
            if (!string.IsNullOrEmpty(input.Text)) return;
            var clip = await AppHost.SuggestedTextAsync();
            if (!string.IsNullOrEmpty(clip) && clip.Length < 200_000) input.Text = clip;
        };
        var footer = U.Row(8,
            U.BtnAsync("Copy result", () => U.Copy(output.Text ?? "", "Result"), MaterialIconKind.ContentCopy),
            U.BtnAsync("Paste into app", async () =>
            {
                App.Bar?.OpenFlyout?.Hide();
                await AppHost.Platform.PasteAsync(new ClipItem { Kind = ClipKind.Text, Text = output.Text ?? "" }, "");
            }, MaterialIconKind.ContentPaste),
            U.Btn("Use as input", () => input.Text = output.Text, MaterialIconKind.ArrowUp));
        return (input, output, footer);
    }

    public static Button Action(string label, TextBox input, TextBox output, Func<string, string> f) =>
        U.Btn(label, () =>
        {
            try { output.Text = f(input.Text ?? ""); }
            catch (FormatException ex) { output.Text = "⚠ " + ex.Message; }
        });
}

/// <summary>Full-screen, almost invisible window that reads the pixel under the mouse. It is excluded from capture so it never tints the reading.</summary>
public static class ColorPickOverlay
{
    public static void Pick(Action<Rgba?> done)
    {
        var screens = App.Bar?.Screens.All;
        if (screens == null || screens.Count == 0) { done(null); return; }
        var minX = screens.Min(s => s.Bounds.X); var minY = screens.Min(s => s.Bounds.Y);
        var maxX = screens.Max(s => s.Bounds.Right); var maxY = screens.Max(s => s.Bounds.Bottom);
        var preview = new Border { Width = 120, Height = 44, CornerRadius = new CornerRadius(6), BorderBrush = Brushes.White, BorderThickness = new Thickness(2) };
        var label = new TextBlock { Foreground = Brushes.White, FontSize = Ty.X(14), FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center };
        var tip = new Border { Background = new SolidColorBrush(Color.Parse("#E0202020")), CornerRadius = new CornerRadius(8), Padding = new Thickness(6), Child = U.Row(6, preview, label), IsHitTestVisible = false };
        var canvas = new Canvas { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Children = { tip }, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Cross) };
        var w = new Window
        {
            SystemDecorations = SystemDecorations.None, Topmost = true, ShowInTaskbar = false, CanResize = false,
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent }, Background = Brushes.Transparent,
            Content = canvas, Position = new PixelPoint(minX, minY),
        };
        Rgba? current = null;
        var timer = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(40), Avalonia.Threading.DispatcherPriority.Input, (_, _) =>
        {
            current = AppHost.Platform.PixelAtCursor();
            if (current is { } c)
            {
                preview.Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
                label.Text = c.Hex;
            }
            var p = AppHost.Platform.CursorPosition();
            var local = w.PointToClient(p);
            Canvas.SetLeft(tip, local.X + 18); Canvas.SetTop(tip, local.Y + 18);
        });
        var finished = false;
        void Finish(Rgba? result) { if (finished) return; finished = true; timer.Stop(); w.Close(); done(result); }
        w.Opened += (_, _) =>
        {
            var scale = w.RenderScaling;
            w.Width = (maxX - minX) / scale; w.Height = (maxY - minY) / scale;
            AppHost.Platform.ExcludeFromCapture(w, true);
            timer.Start();
            w.Activate();
        };
        canvas.PointerPressed += (_, e) => Finish(e.GetCurrentPoint(canvas).Properties.IsLeftButtonPressed ? current : null);
        w.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) Finish(null); };
        w.Deactivated += (_, _) => { };
        w.Show();
    }
}
