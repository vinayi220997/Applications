using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== URL tools
public sealed class UrlSill : Sill
{
    public override string Id => "url";
    public override string Title => "Link tools";
    public override MaterialIconKind Icon => MaterialIconKind.LinkVariant;

    public override Control CreatePanel()
    {
        var input = U.Input("https://example.com");
        var qr = new Image { Width = 220, Height = 220, HorizontalAlignment = HorizontalAlignment.Center };
        var shortOut = U.Input("Short link appears here");
        shortOut.IsReadOnly = true;
        var browsers = U.Wrap();
        byte[]? png = null;

        void Update()
        {
            var url = input.Text?.Trim() ?? "";
            var valid = ClipClassifier.IsUrl(url);
            png = valid || url.Length > 0 ? QrTools.Png(url.Length == 0 ? " " : url, 10) : null;
            qr.Source = U.Image(png);
            qr.IsVisible = png != null;
        }
        input.TextChanged += (_, _) => U.Safe(Update);
        input.AttachedToVisualTree += async (_, _) =>
        {
            var clip = await AppHost.SuggestedTextAsync();
            if (clip != null && ClipClassifier.IsUrl(clip)) input.Text = clip.Trim();
        };

        foreach (var b in AppHost.Platform.InstalledBrowsers())
            browsers.Children.Add(U.Btn(b.Name, () => AppHost.Platform.OpenWith(b.Path, input.Text ?? ""), MaterialIconKind.Web));

        async Task Save()
        {
            var sp = App.Bar?.StorageProvider;
            if (sp == null || string.IsNullOrWhiteSpace(input.Text)) return;
            var file = await BarWindow.HoldPopup(() => sp.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = "qr-code.png",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("PNG image") { Patterns = new[] { "*.png" } },
                    new FilePickerFileType("JPEG image") { Patterns = new[] { "*.jpg" } },
                    new FilePickerFileType("WebP image") { Patterns = new[] { "*.webp" } },
                    new FilePickerFileType("SVG vector") { Patterns = new[] { "*.svg" } },
                },
            }));
            if (file?.TryGetLocalPath() is { } path) { QrTools.Save(input.Text!, path); Toast.Show("Saved " + System.IO.Path.GetFileName(path)); }
        }

        return U.Col(8,
            input,
            U.Wrap(
                U.Btn("Open", () => AppHost.Platform.Open(input.Text ?? ""), MaterialIconKind.OpenInNew, accent: true),
                U.BtnAsync("Shorten", async () => { shortOut.Text = await AppHost.Shortener.ShortenAsync(input.Text ?? ""); await U.Copy(shortOut.Text, "Short link"); }, MaterialIconKind.LinkVariantPlus),
                U.BtnAsync("Copy QR image", async () => { if (png != null) { await AppHost.Platform.SetClipboardImageAsync(QrTools.Png(input.Text ?? "", 20), addToHistory: true); Toast.Show("QR code copied"); } }, MaterialIconKind.ContentCopy),
                U.BtnAsync("Save QR…", Save, MaterialIconKind.ContentSaveOutline)),
            shortOut,
            qr,
            browsers.Children.Count > 0 ? U.Col(4, U.Caption("Open in"), browsers) : U.Caption(""),
            U.Caption("Short links use is.gd. QR codes are made on this PC."));
    }
}

// =========================================================================== Images
