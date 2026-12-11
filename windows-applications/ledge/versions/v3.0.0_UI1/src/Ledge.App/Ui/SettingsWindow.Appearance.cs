using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings › Appearance (2.9.0_UI1): mode, theme preset, accent, density, corners, text size, glass, motion.
/// Everything applies live.</summary>
public sealed partial class SettingsWindow
{
    Control AppearancePage()
    {
        var presets = new WrapPanel { ItemSpacing = 10, LineSpacing = 10 };
        foreach (var p in Look.Presets) presets.Children.Add(PresetCard(p));
        return U.Col(6,
            Card(MaterialIconKind.ThemeLightDark, "App theme", "Light, dark, or follow Windows",
                Kit.Segments(new[] { "Light", "Dark", "Windows" }, S.Theme switch { ThemeMode.Light => 0, ThemeMode.Dark => 1, _ => 2 },
                    i => { S.Theme = i switch { 0 => ThemeMode.Light, 1 => ThemeMode.Dark, _ => ThemeMode.System }; Apply(); },
                    new[] { MaterialIconKind.WhiteBalanceSunny, MaterialIconKind.WeatherNight, MaterialIconKind.Monitor }).Also(s => { s.MinWidth = 300; Avalonia.Automation.AutomationProperties.SetName(s, "App theme"); })),
            Header("Colour theme"),
            Searchable("Colour theme", "Presets change backgrounds, panels and the accent together", presets),
            Card(MaterialIconKind.Palette, "Accent colour", "Used for switches, buttons, the selected item and the bar's highlights. Follows the theme or Windows unless you pick one",
                AccentSwatches()),
            Card(MaterialIconKind.Brush, "Tool icons", "Colourful: each tool's icon in its colour on a soft tile. 3D and Flat: picture icons. A tool that doesn't come with that style keeps its normal icon",
                Kit.Segments(new[] { "Normal", "Colourful", "3D", "Flat" }, Math.Max(0, Array.IndexOf(Ledge.Core.ToolIconRules.Styles, S.IconStyle)),
                    i => { S.IconStyle = Ledge.Core.ToolIconRules.Styles[i]; Apply(); }).Also(s => { s.MinWidth = 300; Avalonia.Automation.AutomationProperties.SetName(s, "Tool icons"); })),
            Header("Layout"),
            Card(MaterialIconKind.ViewColumnOutline, "Density", "Space between items in panels and Settings",
                Kit.Segments(new[] { "Comfortable", "Compact" }, S.CompactDensity ? 1 : 0, i => { S.CompactDensity = i == 1; Win11.ApplyAccent(); Apply(); Navigate("appearance"); }).Also(s => s.MinWidth = 240)),
            Card(MaterialIconKind.RoundedCorner, "Bar corner style", S.Floating ? "Corner roundness of the floating island" : "Flat or rounded ends on the docked bar",
                Choice(new[] { "Flat", "Rounded" }, (int)S.Style, i => S.Style = (BarStyle)i)),
            Card(MaterialIconKind.RoundedCorner, "Corners", "Roundness of cards, buttons, panels and the floating island",
                Kit.Segments(new[] { "Square", "Rounded", "Round" }, S.Corners switch { "Square" => 0, "Round" => 2, _ => 1 }, i => { S.Corners = i switch { 0 => "Square", 2 => "Round", _ => "Rounded" }; Win11.ApplyAccent(); Apply(); }).Also(s => s.MinWidth = 260)),
            Card(MaterialIconKind.FormatSize, "Text size", "Ledge only; Windows' own text size stays the same. 90% to 125%",
                Number(S.TextScale, 90, 125, v => { S.TextScale = v; Win11.ApplyAccent(); }, 5).Also(n => { n.FormatString = "0'%'"; Avalonia.Automation.AutomationProperties.SetName(n, "Text size"); })),
            Card(MaterialIconKind.Blur, "Bar glass", "Same as the taskbar (Mica), frosted acrylic, or solid",
                Kit.Segments(new[] { "Mica", "Acrylic", "Solid" }, (int)S.Backdrop, i => { S.Backdrop = (Backdrop)i; Apply(); }).Also(s => s.MinWidth = 260)),
            Header("Behaviour"),
            Card(MaterialIconKind.Animation, "Animations", "Gentle motion: panels fade and slide in, buttons ease on hover and press, lists ease in",
                Switch(S.Animations, v => S.Animations = v)),
            Card(MaterialIconKind.CursorDefaultOutline, "Close panels when clicking outside", "Off: a tool's panel stays open until you press ✕, click its tool on the bar again, or press Esc",
                Switch(S.PanelsCloseOnOutsideClick, v => S.PanelsCloseOnOutsideClick = v).Also(t => Avalonia.Automation.AutomationProperties.SetName(t, "Close panels when clicking outside"))));
    }

    /// <summary>A card body with no row layout (the theme grid), still found by "Find a setting".</summary>
    static Control Searchable(string title, string description, Control body)
    {
        _collect?.Add(new SettingsSearchEntry(_collectPage.Id, _collectPage.Title, title, description, _collectPage.Section));
        return new Border { Classes = { "settingscard" }, Tag = title, Child = U.Col(10, new TextBlock { Text = description, FontSize = Ty.Caption, TextWrapping = TextWrapping.Wrap, Classes = { "secondary" } }, body) };
    }

    Control PresetCard(ThemePreset p)
    {
        // Midnight, Graphite and High contrast are shown dark (that's how they're meant to be used)
        var dark = p.Id is "Midnight" or "Graphite" or "HighContrast" || Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        IBrush B(string h) => new SolidColorBrush(Color.Parse(h));
        var bg = dark ? p.DarkBg : p.LightBg; var surface = dark ? p.DarkSurface : p.LightSurface; var fg = dark ? p.DarkText : p.LightText;
        var acc = p.Accent.Length > 0 ? p.Accent : Win11.Hex(Win11.SystemAccent() ?? Win11.DefaultAccent);
        var preview = new Border
        {
            Height = 64, CornerRadius = new CornerRadius(8), Background = B(bg), Padding = new Thickness(10),
            Child = U.Col(6,
                new Border { Height = 10, Width = 64, CornerRadius = new CornerRadius(5), Background = B(surface), HorizontalAlignment = HorizontalAlignment.Left },
                U.Row(6, new Border { Height = 16, Width = 40, CornerRadius = new CornerRadius(8), Background = B(acc) }, new Border { Height = 16, Width = 28, CornerRadius = new CornerRadius(8), Background = B(surface) }),
                new Border { Height = 5, Width = 84, CornerRadius = new CornerRadius(3), Background = B(fg), Opacity = 0.45, HorizontalAlignment = HorizontalAlignment.Left }),
        };
        var on = S.ThemePreset == p.Id;
        var b = new Button
        {
            Width = 148, Padding = new Thickness(7), Classes = { "tile" },
            Content = U.Col(7, preview, new TextBlock { Text = p.Name, FontSize = Ty.Body, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }),
        };
        b.Classes.Set("selected", on);
        Avalonia.Automation.AutomationProperties.SetName(b, "Theme " + p.Name);
        b.Click += (_, _) => U.Safe(() =>
        {
            S.ThemePreset = p.Id;
            if (p.Id == "HighContrast" || p.Id is "Midnight" or "Graphite") S.Theme = p.Id == "HighContrast" ? S.Theme : ThemeMode.Dark;
            S.AccentColor = "";   // the preset brings its accent; a custom one can be picked again below
            Win11.ApplyAccent();
            Apply();
            Navigate("appearance");
        });
        return b;
    }

    /// <summary>Round swatches: follow theme/Windows, the preset accents, and any colour by hex.</summary>
    static Control AccentSwatches()
    {
        var row = new WrapPanel { ItemSpacing = 8, LineSpacing = 8, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 430 };
        Button Swatch(string hex, string name, IBrush fill, bool on)
        {
            var mark = U.Icon(MaterialIconKind.Check, 14).Also(i => { i.Foreground = Brushes.White; i.HorizontalAlignment = HorizontalAlignment.Center; i.IsVisible = on; });
            var dot = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = fill, Child = mark, BorderThickness = new Thickness(on ? 2 : 0) }.Res(Border.BorderBrushProperty, "LedgeText");
            var b = new Button { Content = dot, Padding = new Thickness(0), Background = Brushes.Transparent, CornerRadius = new CornerRadius(16), Classes = { "icon" } };
            ToolTip.SetTip(b, name);
            Avalonia.Automation.AutomationProperties.SetName(b, "Accent " + name);
            b.Click += (_, _) => U.Safe(() => { S.AccentColor = hex; Apply(); Current?.Navigate("appearance"); });
            return b;
        }
        var follow = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(Win11.Accent, 0.5), new GradientStop(Colors.White, 0.5) } };
        row.Children.Add(Swatch("", "Follow the theme or Windows", follow, S.AccentColor.Length == 0));
        foreach (var (name, hex) in Win11.AccentChoices.Skip(1))
            row.Children.Add(Swatch(hex, name, new SolidColorBrush(Color.Parse(hex)), hex.Equals(S.AccentColor, StringComparison.OrdinalIgnoreCase)));
        var custom = U.Input("#RRGGBB", S.AccentColor.Length > 0 && !Win11.AccentChoices.Any(c => c.Hex.Equals(S.AccentColor, StringComparison.OrdinalIgnoreCase)) ? S.AccentColor : "");
        custom.Width = 100;
        Avalonia.Automation.AutomationProperties.SetName(custom, "Custom accent colour");
        void Commit()
        {
            var t = (custom.Text ?? "").Trim();
            if (t.Length == 0) return;
            var v = LedgeSettings.NormalizeAccent(t);
            if (v.Length == 0) { Toast.Show("Type a colour like #0078D4", error: true); return; }
            if (v == S.AccentColor) return;
            S.AccentColor = v; custom.Text = v; Apply();
        }
        custom.LostFocus += (_, _) => Commit();
        custom.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Commit(); };
        row.Children.Add(custom);
        return row;
    }
}
