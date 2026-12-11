using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Color picker
public sealed class ColorSill : Sill
{
    public override bool OpensWindows => true;
    public override string Id => "color";
    public override string Title => "Color picker";
    public override MaterialIconKind Icon => MaterialIconKind.Eyedropper;

    public override Control CreatePanel()
    {
        var swatch = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray };
        var hex = U.Input("#RRGGBB");
        var formats = U.Col(4);
        var recent = U.Wrap();

        void Show(Rgba c)
        {
            swatch.Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
            formats.Children.Clear();
            foreach (var f in new[] { c.Hex, c.Rgb, c.Hsl })
            {
                var b = new Button { Classes = { "row" }, Content = U.Row(8, U.Icon(MaterialIconKind.ContentCopy, 14), U.Text(f)), HorizontalAlignment = HorizontalAlignment.Stretch };
                b.Click += async (_, _) => await U.Copy(f, f);
                formats.Children.Add(b);
            }
        }

        void RenderRecent()
        {
            recent.Children.Clear();
            foreach (var h in AppHost.RecentColors)
            {
                if (!Rgba.TryParse(h, out var c)) continue;
                var b = new Button { Width = 28, Height = 28, Padding = new Thickness(0), Background = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B)), CornerRadius = new CornerRadius(6) };
                ToolTip.SetTip(b, h);
                b.Click += (_, _) => hex.Text = h;
                recent.Children.Add(b);
            }
        }

        hex.TextChanged += (_, _) => { if (Rgba.TryParse(hex.Text ?? "", out var c)) Show(c); };
        hex.Text = AppHost.RecentColors.FirstOrDefault() ?? "#3B82F6";
        RenderRecent();

        var pick = U.Btn("Pick from screen", () =>
        {
            App.Bar?.OpenFlyout?.Hide();
            ColorPickOverlay.Pick(c =>
            {
                if (c is not { } color) return;
                AppHost.AddRecentColor(color.Hex);
                _ = AppHost.Platform.SetClipboardTextAsync(color.Hex, addToHistory: true);
                Toast.Show($"{color.Hex} copied");
            });
        }, MaterialIconKind.Eyedropper, accent: true);
        return U.Col(10, U.Row(12, swatch, U.Col(6, pick, hex)), formats, U.Caption("Recent"), recent,
            U.Caption("Pick from screen: move the mouse anywhere, click to take the color (it is copied as HEX), Esc to cancel."));
    }
}
