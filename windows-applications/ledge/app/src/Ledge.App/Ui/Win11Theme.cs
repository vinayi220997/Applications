using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Ledge.App.Ui;

/// <summary>
/// Windows 11 look (UI1): WinUI colour tokens as theme resources (light and dark), the Windows accent colour
/// (or one picked in Settings), and helpers that bind controls to those resources so they follow theme and accent
/// changes live instead of keeping the colour they had when they were built.
/// </summary>
public static class Win11
{
    /// <summary>Accent choices offered in Settings › Personalization. The first one follows Windows.</summary>
    public static readonly (string Name, string Hex)[] AccentChoices =
    {
        ("Use Windows accent colour", ""),
        ("Blue", "#0078D4"), ("Navy", "#0063B1"), ("Teal", "#00B7C3"), ("Green", "#10893E"), ("Olive", "#498205"),
        ("Purple", "#8764B8"), ("Violet", "#744DA9"), ("Pink", "#E3008C"), ("Red", "#E81123"), ("Orange", "#F7630C"),
        ("Gold", "#CA5010"), ("Graphite", "#69797E"),
    };

    /// <summary>Default accent when Windows reports none (Linux, older Windows).</summary>
    public static readonly Color DefaultAccent = Color.Parse("#0078D4");

    public static Color Accent { get; private set; } = DefaultAccent;
    /// <summary>Where the accent came from: "windows", "custom" or "default". Shown in Settings and checked by the self-test.</summary>
    public static string AccentSource { get; private set; } = "default";
    public static event Action? AccentChanged;

    static bool _installed;

    // WinUI 3 theme tokens (Microsoft.UI.Xaml common resources), light then dark.
    static readonly (string Key, string Light, string Dark)[] Tokens =
    {
        ("LedgeSolidBackground", "#FFF3F3F3", "#FF202020"),          // SolidBackgroundFillColorBase (Mica fallback)
        ("LedgeMicaTint", "#00FFFFFF", "#00000000"),                 // over real Mica: no tint
        ("LedgeLayerBackground", "#80FFFFFF", "#4C3A3A3A"),          // LayerFillColorDefault (content area over Mica)
        ("LedgeLayerStroke", "#12000000", "#19000000"),              // CardStrokeColorDefault used for the layer edge
        ("LedgeCardBackground", "#B3FFFFFF", "#0DFFFFFF"),           // CardBackgroundFillColorDefault
        ("LedgeCardBackgroundHover", "#80F9F9F9", "#15FFFFFF"),      // CardBackgroundFillColorSecondary / ControlFillSecondary
        ("LedgeCardBackgroundPressed", "#4DF9F9F9", "#08FFFFFF"),    // ControlFillColorTertiary
        ("LedgeCardStroke", "#0F000000", "#19000000"),               // CardStrokeColorDefault
        ("LedgeSubtleFill", "#00000000", "#00FFFFFF"),               // SubtleFillColorTransparent
        ("LedgeSubtleFillHover", "#09000000", "#0FFFFFFF"),          // SubtleFillColorSecondary
        ("LedgeSubtleFillSelected", "#06000000", "#0BFFFFFF"),       // SubtleFillColorTertiary (selected nav item)
        ("LedgeTextSecondary", "#9E000000", "#C5FFFFFF"),            // TextFillColorSecondary
        ("LedgeTextTertiary", "#72000000", "#87FFFFFF"),             // TextFillColorTertiary
        ("LedgeDivider", "#0F000000", "#15FFFFFF"),                  // DividerStrokeColorDefault
        ("LedgeSearchBackground", "#B3FFFFFF", "#0FFFFFFF"),         // ControlFillColorDefault
    };

    /// <summary>Adds the theme dictionaries and accent resources to the application. Safe to call more than once.</summary>
    public static void Install(Application app)
    {
        if (_installed) return;
        _installed = true;
        var light = new ResourceDictionary();
        var dark = new ResourceDictionary();
        foreach (var (key, l, d) in Tokens)
        {
            light[key] = new SolidColorBrush(Color.Parse(l));
            dark[key] = new SolidColorBrush(Color.Parse(d));
        }
        app.Resources.ThemeDictionaries[ThemeVariant.Light] = light;
        app.Resources.ThemeDictionaries[ThemeVariant.Dark] = dark;
        // WinUI corner radii (Avalonia's Fluent uses 3 px)
        app.Resources["ControlCornerRadius"] = new CornerRadius(4);
        app.Resources["OverlayCornerRadius"] = new CornerRadius(8);
        if (app.PlatformSettings is { } ps) ps.ColorValuesChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => ApplyAccent());
        ApplyAccent();
    }

    /// <summary>Reads the accent (Settings, else Windows, else the default blue) and updates every accent resource.</summary>
    public static void ApplyAccent()
    {
        var app = Application.Current;
        var chosen = AppHost.Settings?.AccentColor ?? "";
        Color accent;
        string source;
        if (chosen.Length > 0 && Color.TryParse(chosen, out var c)) { accent = c; source = "custom"; }
        else if (Look.PresetAccent is { Length: > 0 } pa && Color.TryParse(pa, out var pc)) { accent = pc; source = "preset"; }
        else if (SystemAccent() is { } sys) { accent = sys; source = "windows"; }
        else { accent = DefaultAccent; source = "default"; }
        var changed = accent != Accent || source != AccentSource;
        Accent = accent;
        AccentSource = source;
        if (app == null) return;
        // the names FluentTheme reads (AccentButtonBackground, ToggleSwitch, selection, focus all use these)
        app.Resources["SystemAccentColor"] = accent;
        app.Resources["SystemAccentColorLight1"] = Shade(accent, 0.18);
        app.Resources["SystemAccentColorLight2"] = Shade(accent, 0.36);
        app.Resources["SystemAccentColorLight3"] = Shade(accent, 0.54);
        app.Resources["SystemAccentColorDark1"] = Shade(accent, -0.16);
        app.Resources["SystemAccentColorDark2"] = Shade(accent, -0.32);
        app.Resources["SystemAccentColorDark3"] = Shade(accent, -0.48);
        app.Resources["LedgeAccentBrush"] = new SolidColorBrush(accent);
        app.Resources["LedgeAccentSoftBrush"] = new SolidColorBrush(Color.FromArgb(0x90, accent.R, accent.G, accent.B));
        // accent text/indicator: lighter on dark backgrounds, darker on light ones, like WinUI's AccentTextFillColorPrimary
        var light = (ResourceDictionary)app.Resources.ThemeDictionaries[ThemeVariant.Light];
        var dark = (ResourceDictionary)app.Resources.ThemeDictionaries[ThemeVariant.Dark];
        light["LedgeAccentIndicator"] = new SolidColorBrush(Shade(accent, -0.16));
        dark["LedgeAccentIndicator"] = new SolidColorBrush(Shade(accent, 0.36));
        light["LedgeAccentText"] = new SolidColorBrush(Shade(accent, -0.32));
        dark["LedgeAccentText"] = new SolidColorBrush(Shade(accent, 0.54));
        Look.Apply(app);
        if (changed) AccentChanged?.Invoke();
    }

    /// <summary>The Windows accent colour, or null where the platform doesn't report one.</summary>
    public static Color? SystemAccent()
    {
        try
        {
            if (Environment.GetEnvironmentVariable("LEDGE_TEST_ACCENT") is { Length: > 0 } t && Color.TryParse(t, out var tc)) return tc;
            var values = Application.Current?.PlatformSettings?.GetColorValues();
            if (values == null || !OperatingSystem.IsWindows()) return null;
            var a = values.AccentColor1;
            return a.A == 0 ? null : a;
        }
        catch { return null; }
    }

    /// <summary>Mixes towards white (amount &gt; 0) or black (amount &lt; 0), the way the Windows accent palette steps.</summary>
    public static Color Shade(Color c, double amount)
    {
        byte Mix(byte v) => amount >= 0 ? (byte)Math.Round(v + (255 - v) * amount) : (byte)Math.Round(v * (1 + amount));
        return Color.FromArgb(c.A, Mix(c.R), Mix(c.G), Mix(c.B));
    }

    /// <summary>Hex like #0078D4 for display.</summary>
    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Binds a property to a theme resource so it follows light/dark and accent changes.</summary>
    public static T Res<T>(this T control, AvaloniaProperty property, string key) where T : AvaloniaObject
    {
        control[!property] = new DynamicResourceExtension(key);
        return control;
    }

    /// <summary>Current value of a brush resource for the app's actual theme (for code that needs a brush now).</summary>
    public static IBrush Brush(string key, IBrush? fallback = null)
    {
        var app = Application.Current;
        if (app != null && app.TryGetResource(key, app.ActualThemeVariant, out var v) && v is IBrush b) return b;
        return fallback ?? Brushes.Transparent;
    }

    /// <summary>True when the window really got Mica (Windows 11). Elsewhere the solid WinUI background is used.</summary>
    public static bool HasMica(TopLevel t) => t.ActualTransparencyLevel == WindowTransparencyLevel.Mica;
}

/// <summary>App-wide styles for the Windows 11 look: navigation items, settings cards, title bar buttons.</summary>
public static class Win11Styles
{
    static Setter Dyn(AvaloniaProperty p, string key) => new(p, new DynamicResourceExtension(key));

    static Style Presenter(string cls, string pseudo, params Setter[] setters)
    {
        var st = new Style(x => x.OfType<Avalonia.Controls.Button>().Class(cls).Class(pseudo).Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"));
        foreach (var s in setters) st.Setters.Add(s);
        return st;
    }

    public static void Add(Styles styles)
    {
        // Navigation view items (Settings sidebar): transparent, subtle fill on hover/press, 4 px corners.
        styles.Add(new Style(x => x.OfType<Avalonia.Controls.Button>().Class("nav"))
        {
            Setters =
            {
                Dyn(Avalonia.Controls.Button.BackgroundProperty, "LedgeSubtleFill"),
                new Setter(Avalonia.Controls.Button.BorderThicknessProperty, new Thickness(0)),
                new Setter(Avalonia.Controls.Button.CornerRadiusProperty, new CornerRadius(4)),
                new Setter(Avalonia.Controls.Button.PaddingProperty, new Thickness(0, 0, 12, 0)),
                new Setter(Avalonia.Controls.Button.MinHeightProperty, 36d),
                new Setter(Avalonia.Controls.Button.HorizontalAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Stretch),
                new Setter(Avalonia.Controls.Button.HorizontalContentAlignmentProperty, Avalonia.Layout.HorizontalAlignment.Stretch),
                new Setter(Avalonia.Controls.Button.VerticalContentAlignmentProperty, Avalonia.Layout.VerticalAlignment.Center),
            },
        });
        styles.Add(Presenter("nav", ":pointerover", Dyn(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, "LedgeSubtleFillHover")));
        styles.Add(Presenter("nav", ":pressed", Dyn(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, "LedgeSubtleFillSelected")));
        styles.Add(new Style(x => x.OfType<Avalonia.Controls.Button>().Class("nav").Class("selected"))
        {
            Setters = { Dyn(Avalonia.Controls.Button.BackgroundProperty, "LedgeSubtleFillHover") },
        });
        // Title bar back button
        styles.Add(new Style(x => x.OfType<Avalonia.Controls.Button>().Class("titlebar"))
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Button.BackgroundProperty, Avalonia.Media.Brushes.Transparent),
                new Setter(Avalonia.Controls.Button.BorderThicknessProperty, new Thickness(0)),
                new Setter(Avalonia.Controls.Button.CornerRadiusProperty, new CornerRadius(4)),
                new Setter(Avalonia.Controls.Button.PaddingProperty, new Thickness(8, 6)),
            },
        });
        styles.Add(Presenter("titlebar", ":pointerover", Dyn(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, "LedgeSubtleFillHover")));
        // Settings cards (WinUI SettingsCard): card fill, 1 px stroke, 4 px corners, hover tint.
        styles.Add(new Style(x => x.OfType<Avalonia.Controls.Border>().Class("settingscard"))
        {
            Setters =
            {
                Dyn(Avalonia.Controls.Border.BackgroundProperty, "LedgeCardBackground"),
                Dyn(Avalonia.Controls.Border.BorderBrushProperty, "LedgeCardStroke"),
                new Setter(Avalonia.Controls.Border.BorderThicknessProperty, new Thickness(1)),
                new Setter(Avalonia.Controls.Border.CornerRadiusProperty, new CornerRadius(4)),
                new Setter(Avalonia.Controls.Border.PaddingProperty, new Thickness(16, 12)),
                new Setter(Avalonia.Controls.Border.MinHeightProperty, 68d),
            },
        });
        styles.Add(new Style(x => x.OfType<Avalonia.Controls.Border>().Class("settingscard").Class(":pointerover"))
        {
            Setters = { Dyn(Avalonia.Controls.Border.BackgroundProperty, "LedgeCardBackgroundHover") },
        });
        // Secondary text in cards
        styles.Add(new Style(x => x.OfType<Avalonia.Controls.TextBlock>().Class("secondary"))
        {
            Setters = { Dyn(Avalonia.Controls.TextBlock.ForegroundProperty, "LedgeTextSecondary") },
        });
    }
}
