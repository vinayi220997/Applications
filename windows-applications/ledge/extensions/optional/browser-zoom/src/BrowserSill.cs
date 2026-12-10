using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Browser zoom
public sealed class BrowserSill : Sill
{
    public override string Id => "browser";
    public override string Title => "Browser zoom";
    public override MaterialIconKind Icon => MaterialIconKind.Magnify;
    public override bool IsRelevant => Browsers.FromProcess(AppHost.Platform.LastForegroundProcess) != null;
    public override bool IsLive => IsRelevant;
    public override string? BarText => null;

    static void Zoom(string chord) { if (KeyChord.Parse(chord) is { } k) AppHost.Platform.SendKeysToLastApp(k); }

    public override Control CreateInline(bool vertical)
    {
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        p.Children.Add(U.IconButton(MaterialIconKind.MagnifyMinusOutline, "Zoom out (Ctrl −)", () => Zoom("Ctrl+Subtract")));
        p.Children.Add(U.IconButton(MaterialIconKind.MagnifyClose, "Reset zoom (Ctrl 0)", () => Zoom("Ctrl+0")));
        p.Children.Add(U.IconButton(MaterialIconKind.MagnifyPlusOutline, "Zoom in (Ctrl +)", () => Zoom("Ctrl+Add")));
        foreach (var b in p.Children.OfType<Button>()) b.Classes.Add("bar");
        return p;
    }

    public override Control CreatePanel()
    {
        var name = Browsers.FromProcess(AppHost.Platform.LastForegroundProcess)?.Name;
        return U.Col(8,
            U.Text(name != null ? $"Zoom controls act on {name}." : "Zoom controls appear on the bar while Edge, Chrome, Firefox, Brave, Opera, Vivaldi or Zen is the app you're using."),
            U.Row(8, U.Btn("Zoom out", () => Zoom("Ctrl+Subtract"), MaterialIconKind.MagnifyMinusOutline), U.Btn("Reset", () => Zoom("Ctrl+0")), U.Btn("Zoom in", () => Zoom("Ctrl+Add"), MaterialIconKind.MagnifyPlusOutline)));
    }
}
