using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>A colour theme: background, surface (panels, cards on the page), fill (inputs, groups) for light and dark, and an accent.</summary>
public sealed record ThemePreset(string Id, string Name, string Accent,
    string LightBg, string LightSurface, string LightFill, string LightText,
    string DarkBg, string DarkSurface, string DarkFill, string DarkText);

/// <summary>
/// 2.9.0_UI1 design system: colour tokens (from the theme preset, light and dark), the type scale, spacing, corner radii,
/// density, Fluent System Icons, and app-wide styles that give every stock control the calm, mostly borderless look:
/// filled surfaces instead of outlines, − value + steppers instead of ▲▼ boxes, menu-like dropdowns, gentle motion.
/// </summary>
public static class Look
{
    public static readonly ThemePreset[] Presets =
    {
        new("Windows", "Windows (default)", "", "#F3F3F6", "#FFFFFF", "#EEEEF2", "#1B1B1F", "#202024", "#2B2B30", "#36363C", "#F5F5F7"),
        new("Midnight", "Midnight", "#4CC2FF", "#EEF0F6", "#FFFFFF", "#E6E8F0", "#14151C", "#16161A", "#26262C", "#303038", "#F5F5F7"),
        new("Graphite", "Graphite", "#9AA0A6", "#F1F2F3", "#FFFFFF", "#E8E9EB", "#1E1F22", "#1E1F22", "#2D2E33", "#38393F", "#E8EAED"),
        new("Ocean", "Ocean", "#007C89", "#EAF4F8", "#FFFFFF", "#DFEDF2", "#0E2A33", "#0F1B20", "#17262D", "#20343C", "#E6F3F6"),
        new("Sunset", "Sunset", "#D9480F", "#FBF1EC", "#FFFFFF", "#F4E6DE", "#3A1D12", "#1F1612", "#2B1F1A", "#382924", "#F8ECE6"),
        new("Rose", "Rose", "#C2185B", "#FBEFF4", "#FFFFFF", "#F3E2E9", "#3A1022", "#1F1418", "#2B1C22", "#38252D", "#F8E9EF"),
        new("Forest", "Forest", "#2E7D32", "#EEF5EE", "#FFFFFF", "#E1ECE2", "#16301A", "#121A15", "#1A261F", "#24332A", "#E7F2E8"),
        new("HighContrast", "High contrast", "#FFFF00", "#FFFFFF", "#FFFFFF", "#F0F0F0", "#000000", "#000000", "#000000", "#1A1A1A", "#FFFFFF"),
    };

    public static ThemePreset Current => Presets.FirstOrDefault(p => p.Id == AppHost.Settings?.ThemePreset) ?? Presets[0];
    /// <summary>Accent a preset brings (empty: Windows accent / the one picked in Settings).</summary>
    public static string PresetAccent => Current.Accent;
    public static bool HighContrast => Current.Id == "HighContrast";

    // ---- spacing (4 px grid)
    public const double S1 = 4, S2 = 8, S3 = 12, S4 = 16, S5 = 24, S6 = 32;
    static bool Compact => AppHost.Settings?.CompactDensity == true;
    /// <summary>Gap between items in a panel (density aware).</summary>
    public static double Gap => Compact ? 6 : 10;
    /// <summary>Corner radius of cards, inputs and buttons.</summary>
    public static double Radius => (AppHost.Settings?.Corners ?? "Rounded") switch { "Square" => 4, "Round" => 14, _ => 10 };
    public static double RadiusSmall => Math.Max(4, Radius - 4);

    /// <summary>Applies preset, corners, density and text size to the application resources. Live: everything bound with
    /// DynamicResource follows at once; panels pick the type scale up when they are next built.</summary>
    public static void Apply(Application? app = null)
    {
        app ??= Application.Current;
        if (app == null) return;
        var p = Current;
        var accent = Win11.Accent;
        var light = (ResourceDictionary)app.Resources.ThemeDictionaries[ThemeVariant.Light];
        var dark = (ResourceDictionary)app.Resources.ThemeDictionaries[ThemeVariant.Dark];
        Fill(light, false, p.LightBg, p.LightSurface, p.LightFill, p.LightText, accent);
        Fill(dark, true, p.DarkBg, p.DarkSurface, p.DarkFill, p.DarkText, accent);
        var r = Radius;
        app.Resources["ControlCornerRadius"] = new CornerRadius(RadiusSmall);
        app.Resources["OverlayCornerRadius"] = new CornerRadius(r + 2);
        app.Resources["LedgeRadius"] = new CornerRadius(r);
        app.Resources["LedgeRadiusSmall"] = new CornerRadius(RadiusSmall);
        app.Resources["LedgeRadiusLarge"] = new CornerRadius(r + 4);
        app.Resources["LedgeButtonPadding"] = Compact ? new Thickness(10, 4) : new Thickness(14, 7);
        app.Resources["LedgeControlHeight"] = Compact ? 30d : 36d;
        app.Resources["ControlContentThemeFontSize"] = Ty.Body;
        app.Resources["LedgeBodySize"] = Ty.Body;
    }

    static void Fill(ResourceDictionary d, bool dark, string bg, string surface, string fill, string text, Color accent)
    {
        Color C(string h) => Color.Parse(h);
        IBrush B(Color c) => new SolidColorBrush(c);
        Color Mix(Color a, Color b, double t) => Color.FromArgb(255, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        var fillC = C(fill); var textC = C(text); var surfC = C(surface);
        var hover = Mix(fillC, textC, dark ? 0.07 : 0.05);
        var pressed = Mix(fillC, textC, dark ? 0.12 : 0.09);
        var stroke = Color.FromArgb((byte)(HighContrast ? 0xFF : dark ? 0x1F : 0x14), textC.R, textC.G, textC.B);
        var text2 = Color.FromArgb((byte)(HighContrast ? 0xFF : dark ? 0xA8 : 0x9A), textC.R, textC.G, textC.B);
        var text3 = Color.FromArgb((byte)(HighContrast ? 0xFF : dark ? 0x80 : 0x70), textC.R, textC.G, textC.B);
        var acc = dark ? Win11.Shade(accent, 0.25) : accent;
        var soft = Color.FromArgb((byte)(dark ? 0x38 : 0x1C), acc.R, acc.G, acc.B);
        var onAccent = Luma(acc) > 0.6 ? Color.Parse("#111114") : Colors.White;
        void Set(string k, Color c) => d[k] = B(c);
        Set("LedgeBg", C(bg)); Set("LedgeSurface", surfC); Set("LedgeFill", fillC); Set("LedgeFillHover", hover); Set("LedgeFillPressed", pressed);
        Set("LedgeStroke", stroke); Set("LedgeText", textC); Set("LedgeText2", text2); Set("LedgeText3", text3);
        Set("LedgeAccent", acc); Set("LedgeAccentSoftFill", soft); Set("LedgeOnAccent", onAccent);
        Set("LedgeSuccess", C(dark ? "#6CCB5F" : "#0F7B0F")); Set("LedgeWarning", C(dark ? "#FCE100" : "#9D5D00")); Set("LedgeDanger", C(dark ? "#FF99A4" : "#C42B1C"));
        Set("LedgeDangerSoft", Color.FromArgb((byte)(dark ? 0x38 : 0x1A), 0xE8, 0x11, 0x23));
        d["LedgeShadow"] = BoxShadows.Parse(dark ? "0 1 2 0 #40000000, 0 6 20 0 #40000000" : "0 1 2 0 #0F000000, 0 6 20 0 #14000000");
        // the UI1 tokens, redirected to the new palette: cards become soft filled groups with no outline
        Set("LedgeSolidBackground", C(bg)); Set("LedgeLayerBackground", C(bg)); d["LedgeLayerStroke"] = Brushes.Transparent;
        Set("LedgeCardBackground", fillC); Set("LedgeCardBackgroundHover", hover); Set("LedgeCardBackgroundPressed", pressed);
        d["LedgeCardStroke"] = Brushes.Transparent;
        Set("LedgeSubtleFillHover", hover); Set("LedgeSubtleFillSelected", pressed); Set("LedgeSearchBackground", fillC);
        Set("LedgeTextSecondary", text2); Set("LedgeTextTertiary", text3); Set("LedgeDivider", stroke);
        // Fluent control resources: filled, borderless controls
        foreach (var k in new[] { "ButtonBackground", "RepeatButtonBackground", "ToggleButtonBackground", "ComboBoxBackground", "TextControlBackground", "SplitButtonBackground", "DropDownButtonBackground" }) Set(k, fillC);
        foreach (var k in new[] { "ButtonBackgroundPointerOver", "RepeatButtonBackgroundPointerOver", "ToggleButtonBackgroundPointerOver", "ComboBoxBackgroundPointerOver", "TextControlBackgroundPointerOver", "DropDownButtonBackgroundPointerOver" }) Set(k, hover);
        foreach (var k in new[] { "ButtonBackgroundPressed", "RepeatButtonBackgroundPressed", "ToggleButtonBackgroundPressed", "ComboBoxBackgroundPressed", "DropDownButtonBackgroundPressed" }) Set(k, pressed);
        Set("TextControlBackgroundFocused", dark ? Mix(fillC, textC, 0.02) : surfC);
        foreach (var k in new[] { "ButtonBorderBrush", "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed", "ButtonBorderBrushDisabled", "RepeatButtonBorderBrush", "RepeatButtonBorderBrushPointerOver", "RepeatButtonBorderBrushPressed",
                     "ToggleButtonBorderBrush", "ToggleButtonBorderBrushPointerOver", "ToggleButtonBorderBrushPressed", "ToggleButtonBorderBrushChecked", "ToggleButtonBorderBrushCheckedPointerOver",
                     "ComboBoxBorderBrush", "ComboBoxBorderBrushPointerOver", "ComboBoxBorderBrushPressed", "ComboBoxBorderBrushDisabled",
                     "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushDisabled",
                     "DropDownButtonBorderBrush", "DropDownButtonBorderBrushPointerOver", "DropDownButtonBorderBrushPressed",
                     "ExpanderHeaderBorderBrush", "ExpanderHeaderBorderBrushPointerOver", "ExpanderHeaderBorderBrushPressed", "ExpanderContentBorderBrush",
                     "AccentButtonBorderBrush", "AccentButtonBorderBrushPointerOver", "AccentButtonBorderBrushPressed" })
            d[k] = Brushes.Transparent;
        Set("TextControlBorderBrushFocused", acc);
        Set("ComboBoxDropDownBackground", surfC); Set("ComboBoxDropDownBorderBrush", stroke);
        Set("ComboBoxItemBackgroundPointerOver", fillC); Set("ComboBoxItemBackgroundPressed", hover);
        Set("ComboBoxItemBackgroundSelected", soft); Set("ComboBoxItemBackgroundSelectedPointerOver", soft); Set("ComboBoxItemBackgroundSelectedPressed", soft);
        Set("MenuFlyoutPresenterBackground", surfC); Set("MenuFlyoutPresenterBorderBrush", stroke);
        Set("MenuFlyoutItemBackgroundPointerOver", fillC); Set("MenuFlyoutItemBackgroundPressed", hover);
        Set("FlyoutPresenterBackground", surfC); Set("FlyoutBorderThemeBrush", stroke);
        Set("ToolTipBackground", surfC); Set("ToolTipBorderBrush", stroke); Set("ToolTipForeground", textC);
        Set("ExpanderHeaderBackground", fillC); Set("ExpanderHeaderBackgroundPointerOver", hover); Set("ExpanderHeaderBackgroundPressed", pressed);
        Set("ExpanderContentBackground", fillC);
        Set("AccentButtonBackground", acc); Set("AccentButtonBackgroundPointerOver", Win11.Shade(acc, dark ? 0.12 : -0.08)); Set("AccentButtonBackgroundPressed", Win11.Shade(acc, dark ? -0.1 : -0.16));
        Set("AccentButtonForeground", onAccent); Set("AccentButtonForegroundPointerOver", onAccent); Set("AccentButtonForegroundPressed", onAccent);
        Set("ToggleButtonBackgroundChecked", acc); Set("ToggleButtonBackgroundCheckedPointerOver", Win11.Shade(acc, dark ? 0.12 : -0.08)); Set("ToggleButtonForegroundChecked", onAccent); Set("ToggleButtonForegroundCheckedPointerOver", onAccent);
        Set("ListBoxItemBackgroundSelected", soft); Set("ListBoxItemBackgroundSelectedPointerOver", soft); Set("ListBoxItemBackgroundPointerOver", fillC);
        Set("SystemControlHighlightListAccentLowBrush", soft); Set("SystemControlHighlightListAccentMediumBrush", soft); Set("SystemControlHighlightListLowBrush", fillC);
        if (HighContrast)
        {
            Set("SystemControlForegroundBaseHighBrush", textC); Set("TextFillColorPrimaryBrush", textC);
            Set("ButtonForeground", textC); Set("TextControlForeground", textC);
        }
    }

    static double Luma(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;

    static Setter Dyn(AvaloniaProperty p, string key) => new(p, new DynamicResourceExtension(key));
    static Transitions T(params ITransition[] t) { var x = new Transitions(); x.AddRange(t); return x; }
    static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(140);

    /// <summary>App-wide styles. Added after FluentTheme so they win.</summary>
    public static void AddStyles(Styles styles)
    {
        var ease = new CubicEaseOut();
        // windows: the base text size follows Settings › Appearance › Text size
        styles.Add(new Style(x => x.OfType<Window>()) { Setters = { Dyn(TemplatedControl.FontSizeProperty, "LedgeBodySize") } });
        styles.Add(new Style(x => x.OfType<PopupRoot>()) { Setters = { Dyn(TemplatedControl.FontSizeProperty, "LedgeBodySize") } });

        // buttons: filled, no outline, density padding; a soft colour fade on hover and a small press-in
        styles.Add(new Style(x => x.OfType<Button>()) { Setters = { Dyn(Button.CornerRadiusProperty, "LedgeRadiusSmall"), new Setter(Button.BorderThicknessProperty, new Thickness(0)) } });
        styles.Add(new Style(x => x.OfType<Button>().Not(y => y.Class("bar")).Not(y => y.Class("row")).Not(y => y.Class("pill")).Not(y => y.Class("nav")).Not(y => y.Class("titlebar")).Not(y => y.Class("icon")).Not(y => y.Class("tile")))
        { Setters = { Dyn(Button.PaddingProperty, "LedgeButtonPadding"), Dyn(Button.MinHeightProperty, "LedgeControlHeight") } });
        styles.Add(new Style(x => x.OfType<Button>().Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"))
        {
            Setters =
            {
                new Setter(Visual.RenderTransformProperty, Avalonia.Media.Transformation.TransformOperations.Parse("scale(1)")),
                new Setter(Animatable.TransitionsProperty, T(
                    new BrushTransition { Property = ContentPresenter.BackgroundProperty, Duration = Quick },
                    new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(110), Easing = ease })),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"))
        { Setters = { new Setter(Visual.RenderTransformProperty, Avalonia.Media.Transformation.TransformOperations.Parse("scale(0.96)")) } });
        // icon-only buttons: transparent until hovered, round-ish
        styles.Add(new Style(x => x.OfType<Button>().Class("icon"))
        {
            Setters = { new Setter(Button.BackgroundProperty, Brushes.Transparent), new Setter(Button.PaddingProperty, new Thickness(7)), new Setter(Button.CornerRadiusProperty, new CornerRadius(8)) },
        });
        // text boxes: filled, accent ring when focused
        styles.Add(new Style(x => x.OfType<TextBox>()) { Setters = { Dyn(TextBox.CornerRadiusProperty, "LedgeRadiusSmall"), Dyn(TextBox.MinHeightProperty, "LedgeControlHeight") } });
        styles.Add(new Style(x => x.OfType<TextBox>().Class(":focus").Template().OfType<Border>().Name("PART_BorderElement")) { Setters = { new Setter(Border.BorderThicknessProperty, new Thickness(1.5)) } });
        // dropdowns: filled, the list looks like a menu (rounded items, tinted selection)
        styles.Add(new Style(x => x.OfType<ComboBox>()) { Setters = { Dyn(ComboBox.CornerRadiusProperty, "LedgeRadiusSmall"), Dyn(ComboBox.MinHeightProperty, "LedgeControlHeight") } });
        styles.Add(new Style(x => x.OfType<ComboBoxItem>()) { Setters = { new Setter(ComboBoxItem.CornerRadiusProperty, new CornerRadius(6)), new Setter(Layoutable.MarginProperty, new Thickness(4, 1)), new Setter(ComboBoxItem.PaddingProperty, new Thickness(10, 7)) } });
        styles.Add(new Style(x => x.OfType<ComboBoxItem>().Class(":selected")) { Setters = { Dyn(ComboBoxItem.ForegroundProperty, "LedgeAccent"), new Setter(TextBlock.FontWeightProperty, FontWeight.SemiBold) } });
        styles.Add(new Style(x => x.OfType<ComboBox>().Template().OfType<Border>().Name("PopupBorder")) { Setters = { new Setter(Border.PaddingProperty, new Thickness(0, 4)), new Setter(Border.BorderThicknessProperty, new Thickness(1)) } });
        // menus and context menus
        styles.Add(new Style(x => x.OfType<MenuItem>()) { Setters = { new Setter(MenuItem.CornerRadiusProperty, new CornerRadius(6)), new Setter(Layoutable.MarginProperty, new Thickness(4, 1)) } });
        styles.Add(new Style(x => x.OfType<MenuFlyoutPresenter>()) { Setters = { new Setter(MenuFlyoutPresenter.PaddingProperty, new Thickness(0, 4)), new Setter(MenuFlyoutPresenter.CornerRadiusProperty, new CornerRadius(12)) } });
        styles.Add(new Style(x => x.OfType<ContextMenu>()) { Setters = { new Setter(ContextMenu.PaddingProperty, new Thickness(0, 4)), new Setter(ContextMenu.CornerRadiusProperty, new CornerRadius(12)), Dyn(ContextMenu.BackgroundProperty, "LedgeSurface"), Dyn(ContextMenu.BorderBrushProperty, "LedgeStroke") } });
        styles.Add(new Style(x => x.OfType<ToolTip>()) { Setters = { new Setter(ToolTip.CornerRadiusProperty, new CornerRadius(8)), new Setter(ToolTip.PaddingProperty, new Thickness(10, 6)) } });
        // list items: rounded, tinted when selected
        styles.Add(new Style(x => x.OfType<ListBoxItem>()) { Setters = { new Setter(ListBoxItem.CornerRadiusProperty, new CornerRadius(8)), new Setter(Layoutable.MarginProperty, new Thickness(0, 1)) } });
        // expandable sections
        styles.Add(new Style(x => x.OfType<Expander>()) { Setters = { Dyn(Expander.CornerRadiusProperty, "LedgeRadius"), new Setter(Expander.BorderThicknessProperty, new Thickness(0)), new Setter(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch) } });
        // number boxes become − value + steppers (no ▲▼ arrows)
        styles.Add(new Style(x => x.OfType<NumericUpDown>()) { Setters = { new Setter(NumericUpDown.BackgroundProperty, Brushes.Transparent), new Setter(NumericUpDown.BorderThicknessProperty, new Thickness(0)) } });
        styles.Add(new Style(x => x.OfType<NumericUpDown>().Template().OfType<ButtonSpinner>()) { Setters = { new Setter(TemplatedControl.TemplateProperty, StepperTemplate()) } });
        styles.Add(new Style(x => x.OfType<NumericUpDown>().Template().OfType<TextBox>())
        {
            Setters =
            {
                new Setter(TextBox.BackgroundProperty, Brushes.Transparent), new Setter(TextBox.BorderThicknessProperty, new Thickness(0)),
                new Setter(TextBox.TextAlignmentProperty, TextAlignment.Center), new Setter(TextBox.MinWidthProperty, 44d), new Setter(TextBox.PaddingProperty, new Thickness(2, 0)),
                new Setter(TextBox.MinHeightProperty, 28d), new Setter(TextBlock.FontWeightProperty, FontWeight.SemiBold), new Setter(Layoutable.VerticalAlignmentProperty, VerticalAlignment.Center),
            },
        });
        foreach (var state in new[] { ":pointerover", ":focus" })
            styles.Add(new Style(x => x.OfType<NumericUpDown>().Template().OfType<TextBox>().Class(state).Template().OfType<Border>().Name("PART_BorderElement"))
            { Setters = { new Setter(Border.BackgroundProperty, Brushes.Transparent), new Setter(Border.BorderBrushProperty, Brushes.Transparent) } });
        styles.Add(new Style(x => x.OfType<RepeatButton>().Class("step"))
        {
            Setters =
            {
                Dyn(RepeatButton.BackgroundProperty, "LedgeSurface"), new Setter(RepeatButton.CornerRadiusProperty, new CornerRadius(14)), new Setter(Layoutable.WidthProperty, 28d), new Setter(Layoutable.HeightProperty, 28d),
                new Setter(RepeatButton.PaddingProperty, new Thickness(0)), new Setter(RepeatButton.BorderThicknessProperty, new Thickness(0)),
                new Setter(RepeatButton.HorizontalContentAlignmentProperty, HorizontalAlignment.Center), new Setter(RepeatButton.VerticalContentAlignmentProperty, VerticalAlignment.Center),
            },
        });
        // switches: a short slide for the knob (Fluent already animates colour)
        // cards: soft filled groups, no outline (popups); settings cards: white surfaces on the page background
        styles.Add(new Style(x => x.OfType<Border>().Class("card")) { Setters = { Dyn(Border.CornerRadiusProperty, "LedgeRadius"), new Setter(Border.BorderThicknessProperty, new Thickness(0)),
            new Setter(Animatable.TransitionsProperty, T(new BrushTransition { Property = Border.BackgroundProperty, Duration = Quick })) } });
        styles.Add(new Style(x => x.OfType<Border>().Class("settingscard")) { Setters = { Dyn(Border.BackgroundProperty, "LedgeSurface"), new Setter(Border.BorderThicknessProperty, new Thickness(0)), Dyn(Border.CornerRadiusProperty, "LedgeRadius"),
            new Setter(Animatable.TransitionsProperty, T(new BrushTransition { Property = Border.BackgroundProperty, Duration = Quick })) } });
        styles.Add(new Style(x => x.OfType<Border>().Class("settingscard").Class(":pointerover")) { Setters = { Dyn(Border.BackgroundProperty, "LedgeSurface") } });
        // every Material icon (Ledge's and extensions') is drawn with the Fluent System Icons
        styles.Add(new Style(x => x.OfType<Material.Icons.Avalonia.MaterialIcon>()) { Setters = { new Setter(TemplatedControl.TemplateProperty, Icons.Template()) } });
        styles.Add(new Style(x => x.OfType<Material.Icons.Avalonia.MaterialIcon>().Class("filled").Template().OfType<SymbolIcon>()) { Setters = { new Setter(SymbolIcon.IconVariantProperty, IconVariant.Filled) } });
        // bar buttons: no box; soft fill on hover; accent tint + filled accent icon while the tool's panel is open
        styles.Add(new Style(x => x.OfType<Button>().Class("bar").Class("open")) { Setters = { Dyn(Button.BackgroundProperty, "LedgeAccentSoftFill") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("bar").Class("open").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { Dyn(ContentPresenter.BackgroundProperty, "LedgeAccentSoftFill") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("bar").Class("open").Descendant().OfType<Material.Icons.Avalonia.MaterialIcon>()) { Setters = { Dyn(TemplatedControl.ForegroundProperty, "LedgeAccent") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("bar").Class("open").Descendant().OfType<Material.Icons.Avalonia.MaterialIcon>().Template().OfType<SymbolIcon>()) { Setters = { new Setter(SymbolIcon.IconVariantProperty, IconVariant.Filled) } });
        // design-system pieces (UiKit)
        styles.Add(new Style(x => x.OfType<Border>().Class("group")) { Setters = { Dyn(Border.BackgroundProperty, "LedgeFill"), Dyn(Border.CornerRadiusProperty, "LedgeRadius"), new Setter(Border.PaddingProperty, new Thickness(12, 10)) } });
        styles.Add(new Style(x => x.OfType<TextBlock>().Class("label")) { Setters = { Dyn(TextBlock.ForegroundProperty, "LedgeText2"), new Setter(TextBlock.FontWeightProperty, FontWeight.SemiBold), new Setter(TextBlock.FontSizeProperty, 11d), new Setter(TextBlock.LetterSpacingProperty, 0.4) } });
        styles.Add(new Style(x => x.OfType<TextBlock>().Class("secondary")) { Setters = { Dyn(TextBlock.ForegroundProperty, "LedgeText2") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("tile"))
        {
            Setters =
            {
                Dyn(Button.BackgroundProperty, "LedgeFill"), Dyn(Button.CornerRadiusProperty, "LedgeRadius"), new Setter(Button.PaddingProperty, new Thickness(10, 9)),
                new Setter(Button.BorderThicknessProperty, new Thickness(2)), new Setter(Button.BorderBrushProperty, Brushes.Transparent),
                new Setter(Button.HorizontalContentAlignmentProperty, HorizontalAlignment.Left), new Setter(Button.VerticalContentAlignmentProperty, VerticalAlignment.Top),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("tile").Class("selected")) { Setters = { Dyn(Button.BackgroundProperty, "LedgeAccentSoftFill"), Dyn(Button.BorderBrushProperty, "LedgeAccent") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("tile").Class("selected").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { Dyn(ContentPresenter.BackgroundProperty, "LedgeAccentSoftFill"), Dyn(ContentPresenter.BorderBrushProperty, "LedgeAccent") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("pill")) { Setters = { new Setter(Button.CornerRadiusProperty, new CornerRadius(15)), Dyn(Button.BackgroundProperty, "LedgeFill"), new Setter(Button.PaddingProperty, new Thickness(12, 4)), new Setter(Button.MinHeightProperty, 28d) } });
        styles.Add(new Style(x => x.OfType<Button>().Class("pill").Class("selected")) { Setters = { Dyn(Button.BackgroundProperty, "LedgeAccent"), Dyn(Button.ForegroundProperty, "LedgeOnAccent") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("pill").Class("selected").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { Dyn(ContentPresenter.BackgroundProperty, "LedgeAccent"), Dyn(ContentPresenter.ForegroundProperty, "LedgeOnAccent") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("tonal")) { Setters = { Dyn(Button.BackgroundProperty, "LedgeAccentSoftFill"), Dyn(Button.ForegroundProperty, "LedgeAccent") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("tonal").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { Dyn(ContentPresenter.ForegroundProperty, "LedgeAccent") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("danger")) { Setters = { Dyn(Button.BackgroundProperty, "LedgeDangerSoft"), Dyn(Button.ForegroundProperty, "LedgeDanger") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("danger").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { Dyn(ContentPresenter.ForegroundProperty, "LedgeDanger") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("seg")) { Setters = { new Setter(Button.BackgroundProperty, Brushes.Transparent), new Setter(Button.CornerRadiusProperty, new CornerRadius(7)), new Setter(Button.PaddingProperty, new Thickness(10, 4)), new Setter(Button.MinHeightProperty, 28d), new Setter(Button.HorizontalContentAlignmentProperty, HorizontalAlignment.Center), Dyn(Button.ForegroundProperty, "LedgeText2") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("seg").Class("selected")) { Setters = { Dyn(Button.BackgroundProperty, "LedgeSurface"), Dyn(Button.ForegroundProperty, "LedgeText"), new Setter(TextBlock.FontWeightProperty, FontWeight.SemiBold) } });
        // a solid red button for a "really delete?" answer
        styles.Add(new Style(x => x.OfType<Button>().Class("danger-solid")) { Setters = { new Setter(Button.BackgroundProperty, new SolidColorBrush(Color.Parse("#C42B1C"))), new Setter(Button.ForegroundProperty, Brushes.White) } });
        styles.Add(new Style(x => x.OfType<Button>().Class("danger-solid").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Color.Parse("#B02718"))), new Setter(ContentPresenter.ForegroundProperty, Brushes.White) } });
        // disabled: quiet and see-through, never a grey slab (2.9.0_UI1)
        foreach (var cls in new[] { "seg", "icon" })
            styles.Add(new Style(x => x.OfType<Button>().Class(cls).Class(":disabled").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { new Setter(ContentPresenter.BackgroundProperty, Brushes.Transparent) } });
        styles.Add(new Style(x => x.OfType<Button>().Class("seg").Class("selected").Class(":disabled").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { Dyn(ContentPresenter.BackgroundProperty, "LedgeSurface") } });
        styles.Add(new Style(x => x.OfType<Button>().Class("icon").Class(":disabled")) { Setters = { new Setter(Visual.OpacityProperty, 0.35) } });
        styles.Add(new Style(x => x.OfType<Segmented>().Class(":disabled")) { Setters = { new Setter(Visual.OpacityProperty, 0.45) } });
        styles.Add(new Style(x => x.OfType<Button>().Class("seg").Class("selected").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { Dyn(ContentPresenter.BackgroundProperty, "LedgeSurface") } });
    }

    /// <summary>ButtonSpinner template for NumericUpDown: [ − ] value [ + ] on a filled pill.</summary>
    static IControlTemplate StepperTemplate() => new FuncControlTemplate<ButtonSpinner>((s, ns) =>
    {
        RepeatButton Btn(string name, MaterialIconKind k, string tip)
        {
            var b = new RepeatButton { Name = name, Content = Icons.Of(k, 14), Classes = { "step" }, Focusable = false };
            ToolTip.SetTip(b, tip);
            Avalonia.Automation.AutomationProperties.SetName(b, tip);
            b.RegisterInNameScope(ns);
            return b;
        }
        var dec = Btn("PART_DecreaseButton", MaterialIconKind.Minus, "Less");
        var inc = Btn("PART_IncreaseButton", MaterialIconKind.Plus, "More");
        var cp = new ContentPresenter { Name = "PART_ContentPresenter", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0) };
        cp[!ContentPresenter.ContentProperty] = s[!ContentControl.ContentProperty];
        cp.RegisterInNameScope(ns);
        Grid.SetColumn(cp, 1); Grid.SetColumn(inc, 2);
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { dec, cp, inc } };
        var border = new Border { Child = g, CornerRadius = new CornerRadius(18), Padding = new Thickness(4), MinHeight = 36 };
        border[!Border.BackgroundProperty] = new DynamicResourceExtension("LedgeFill");
        return border;
    });
}

/// <summary>The type scale (Settings › Appearance › Text size multiplies it). Six steps.</summary>
public static class Ty
{
    static double S => (AppHost.Settings?.TextScale ?? 100) / 100.0;
    public static double Caption => 12 * S;
    public static double Body => 13 * S;
    public static double Subtitle => 15 * S;
    public static double Title => 20 * S;
    public static double Display => 28 * S;
    /// <summary>Any other size (big clocks, alarm screens), scaled the same way.</summary>
    public static double X(double v) => v * S;
}

/// <summary>Fluent System Icons for every icon Ledge names (Material names map onto the Fluent set).</summary>
public static class Icons
{
    static readonly Dictionary<MaterialIconKind, Symbol> Map = new()
    {
        [MaterialIconKind.AccountBoxOutline] = Symbol.PersonSquare,
        [MaterialIconKind.AccountCircleOutline] = Symbol.PersonCircle,
        [MaterialIconKind.AccountGroupOutline] = Symbol.People,
        [MaterialIconKind.AccountOutline] = Symbol.Person,
        [MaterialIconKind.AccountSwitchOutline] = Symbol.PersonSwap,
        [MaterialIconKind.AlarmOff] = Symbol.AlertOff,
        [MaterialIconKind.AlarmPlus] = Symbol.ClockAlarm,
        [MaterialIconKind.AlertCircleOutline] = Symbol.ErrorCircle,
        [MaterialIconKind.AlertOutline] = Symbol.Warning,
        [MaterialIconKind.Alert] = Symbol.Warning,
        [MaterialIconKind.AlignHorizontalLeft] = Symbol.AlignLeft,
        [MaterialIconKind.AllInclusive] = Symbol.ArrowRepeatAll,
        [MaterialIconKind.Animation] = Symbol.Sparkle,
        [MaterialIconKind.Application] = Symbol.Apps,
        [MaterialIconKind.ApplicationCogOutline] = Symbol.AppsSettings,
        [MaterialIconKind.ApplicationOutline] = Symbol.Window,
        [MaterialIconKind.ArrowCollapse] = Symbol.ArrowMinimize,
        [MaterialIconKind.ArrowCollapseAll] = Symbol.ArrowCollapseAll,
        [MaterialIconKind.ArrowCollapseDown] = Symbol.ArrowDown,
        [MaterialIconKind.ArrowDown] = Symbol.ArrowDown,
        [MaterialIconKind.ArrowExpand] = Symbol.ArrowExpand,
        [MaterialIconKind.ArrowExpandHorizontal] = Symbol.ArrowAutofitWidth,
        [MaterialIconKind.ArrowExpandVertical] = Symbol.ArrowAutofitHeight,
        [MaterialIconKind.ArrowLeft] = Symbol.ArrowLeft,
        [MaterialIconKind.ArrowLeftRight] = Symbol.ArrowSwap,
        [MaterialIconKind.ArrowRight] = Symbol.ArrowRight,
        [MaterialIconKind.ArrowRightBoldBoxOutline] = Symbol.ArrowCircleRight,
        [MaterialIconKind.ArrowSplitVertical] = Symbol.SplitVertical,
        [MaterialIconKind.ArrowUp] = Symbol.ArrowUp,
        [MaterialIconKind.ArrowUpDown] = Symbol.ArrowSort,
        [MaterialIconKind.AutoFix] = Symbol.Wand,
        [MaterialIconKind.Autorenew] = Symbol.ArrowSync,
        [MaterialIconKind.BackupRestore] = Symbol.History,
        [MaterialIconKind.BatteryAlertVariantOutline] = Symbol.BatteryWarning,
        [MaterialIconKind.BatteryOutline] = Symbol.Battery5,
        [MaterialIconKind.BellOutline] = Symbol.Alert,
        [MaterialIconKind.BellPlusOutline] = Symbol.AlertBadge,
        [MaterialIconKind.BellRingOutline] = Symbol.AlertOn,
        [MaterialIconKind.Blur] = Symbol.Blur,
        [MaterialIconKind.BookOpenPageVariantOutline] = Symbol.BookOpen,
        [MaterialIconKind.BookmarkPlusOutline] = Symbol.BookmarkAdd,
        [MaterialIconKind.Brain] = Symbol.Brain,
        [MaterialIconKind.Broom] = Symbol.Broom,
        [MaterialIconKind.Brush] = Symbol.PaintBrush,
        [MaterialIconKind.Calendar] = Symbol.Calendar,
        [MaterialIconKind.CalendarClock] = Symbol.CalendarClock,
        [MaterialIconKind.CalendarMonthOutline] = Symbol.CalendarMonth,
        [MaterialIconKind.CalendarRange] = Symbol.CalendarDate,
        [MaterialIconKind.CalendarToday] = Symbol.CalendarToday,
        [MaterialIconKind.CalendarWeek] = Symbol.CalendarWorkWeek,
        [MaterialIconKind.CardAccountDetailsOutline] = Symbol.ContactCard,
        [MaterialIconKind.CardsOutline] = Symbol.Stack,
        [MaterialIconKind.CashMultiple] = Symbol.Money,
        [MaterialIconKind.ChartLine] = Symbol.DataLine,
        [MaterialIconKind.Check] = Symbol.Check,
        [MaterialIconKind.CheckCircleOutline] = Symbol.CheckmarkCircle,
        [MaterialIconKind.CheckboxBlankOutline] = Symbol.CheckboxUnchecked,
        [MaterialIconKind.ChevronDown] = Symbol.ChevronDown,
        [MaterialIconKind.ChevronLeft] = Symbol.ChevronLeft,
        [MaterialIconKind.ChevronRight] = Symbol.ChevronRight,
        [MaterialIconKind.ChevronUp] = Symbol.ChevronUp,
        [MaterialIconKind.Chip] = Symbol.DeveloperBoard,
        [MaterialIconKind.ClipboardClockOutline] = Symbol.ClipboardClock,
        [MaterialIconKind.ClipboardTextClockOutline] = Symbol.ClipboardClock,
        [MaterialIconKind.ClipboardTextMultipleOutline] = Symbol.ClipboardBulletList,
        [MaterialIconKind.ClockOutline] = Symbol.Clock,
        [MaterialIconKind.Close] = Symbol.Dismiss,
        [MaterialIconKind.CloudDownloadOutline] = Symbol.CloudArrowDown,
        [MaterialIconKind.CloudOutline] = Symbol.Cloud,
        [MaterialIconKind.CloudSearchOutline] = Symbol.CloudSync,
        [MaterialIconKind.CloudUploadOutline] = Symbol.CloudArrowUp,
        [MaterialIconKind.CodeBraces] = Symbol.Braces,
        [MaterialIconKind.CodeJson] = Symbol.Code,
        [MaterialIconKind.Coffee] = Symbol.DrinkCoffee,
        [MaterialIconKind.CoffeeOutline] = Symbol.DrinkCoffee,
        [MaterialIconKind.CogOutline] = Symbol.Settings,
        [MaterialIconKind.Compare] = Symbol.SplitVertical,
        [MaterialIconKind.ContentCopy] = Symbol.Copy,
        [MaterialIconKind.ContentCut] = Symbol.Cut,
        [MaterialIconKind.CameraOutline] = Symbol.Camera,
        [MaterialIconKind.ContentDuplicate] = Symbol.DocumentCopy,
        [MaterialIconKind.ContentPaste] = Symbol.ClipboardPaste,
        [MaterialIconKind.ContentSave] = Symbol.Save,
        [MaterialIconKind.ContentSaveEditOutline] = Symbol.SaveEdit,
        [MaterialIconKind.ContentSaveOutline] = Symbol.Save,
        [MaterialIconKind.Counter] = Symbol.NumberSymbol,
        [MaterialIconKind.Cpu64Bit] = Symbol.DeveloperBoard,
        [MaterialIconKind.CreationOutline] = Symbol.Sparkle,
        [MaterialIconKind.Crop] = Symbol.Crop,
        [MaterialIconKind.CrosshairsGps] = Symbol.Target,
        [MaterialIconKind.CubeOutline] = Symbol.Cube,
        [MaterialIconKind.CurrencyUsd] = Symbol.CurrencyDollarEuro,
        [MaterialIconKind.CursorDefaultOutline] = Symbol.Cursor,
        [MaterialIconKind.DeleteForeverOutline] = Symbol.DeleteDismiss,
        [MaterialIconKind.DeleteOutline] = Symbol.Delete,
        [MaterialIconKind.DeleteSweepOutline] = Symbol.Broom,
        [MaterialIconKind.DiceMultipleOutline] = Symbol.ArrowShuffle,
        [MaterialIconKind.DockBottom] = Symbol.PanelBottom,
        [MaterialIconKind.DockLeft] = Symbol.PanelLeft,
        [MaterialIconKind.DockRight] = Symbol.PanelRight,
        [MaterialIconKind.DockWindow] = Symbol.WindowNew,
        [MaterialIconKind.DotsHorizontal] = Symbol.MoreHorizontal,
        [MaterialIconKind.DragHorizontal] = Symbol.ReOrderDotsHorizontal,
        [MaterialIconKind.DragVertical] = Symbol.ReOrderDotsVertical,
        [MaterialIconKind.EllipseOutline] = Symbol.Circle,
        [MaterialIconKind.Engine] = Symbol.Engine,
        [MaterialIconKind.Eraser] = Symbol.Eraser,
        [MaterialIconKind.ExpansionCardVariant] = Symbol.PuzzlePiece,
        [MaterialIconKind.EyeLockOutline] = Symbol.EyeOff,
        [MaterialIconKind.EyeOffOutline] = Symbol.EyeOff,
        [MaterialIconKind.EyeOutline] = Symbol.Eye,
        [MaterialIconKind.Eyedropper] = Symbol.Eyedropper,
        [MaterialIconKind.FileClockOutline] = Symbol.DocumentLightning,
        [MaterialIconKind.FileDocumentMultiple] = Symbol.DocumentMultiple,
        [MaterialIconKind.FileDocumentMultipleOutline] = Symbol.DocumentMultiple,
        [MaterialIconKind.FileDocumentOutline] = Symbol.Document,
        [MaterialIconKind.FileExport] = Symbol.DocumentArrowRight,
        [MaterialIconKind.FileImageOutline] = Symbol.DocumentImage,
        [MaterialIconKind.FileImportOutline] = Symbol.DocumentArrowLeft,
        [MaterialIconKind.FileMultipleOutline] = Symbol.DocumentMultiple,
        [MaterialIconKind.FileOutline] = Symbol.Document,
        [MaterialIconKind.FilePdfBox] = Symbol.DocumentPdf,
        [MaterialIconKind.FileRemoveOutline] = Symbol.DocumentDismiss,
        [MaterialIconKind.FitToScreenOutline] = Symbol.ScaleFit,
        [MaterialIconKind.FlipHorizontal] = Symbol.FlipHorizontal,
        [MaterialIconKind.FlipVertical] = Symbol.FlipVertical,
        [MaterialIconKind.Folder] = Symbol.Folder,
        [MaterialIconKind.FolderEditOutline] = Symbol.FolderOpen,
        [MaterialIconKind.FolderImage] = Symbol.FolderOpen,
        [MaterialIconKind.FolderOpenOutline] = Symbol.FolderOpen,
        [MaterialIconKind.FolderOutline] = Symbol.Folder,
        [MaterialIconKind.FolderPlusOutline] = Symbol.FolderAdd,
        [MaterialIconKind.FolderSearchOutline] = Symbol.FolderSearch,
        [MaterialIconKind.FolderStarOutline] = Symbol.FolderOpen,
        [MaterialIconKind.FolderTableOutline] = Symbol.FolderOpen,
        [MaterialIconKind.FolderZip] = Symbol.FolderZip,
        [MaterialIconKind.FolderZipOutline] = Symbol.FolderZip,
        [MaterialIconKind.FormTextboxPassword] = Symbol.Password,
        [MaterialIconKind.FormatAlignCenter] = Symbol.TextAlignCenter,
        [MaterialIconKind.FormatAlignLeft] = Symbol.TextAlignLeft,
        [MaterialIconKind.FormatAlignRight] = Symbol.TextAlignRight,
        [MaterialIconKind.FormatBold] = Symbol.TextBold,
        [MaterialIconKind.FormatHorizontalAlignCenter] = Symbol.AlignCenterHorizontal,
        [MaterialIconKind.FormatItalic] = Symbol.TextItalic,
        [MaterialIconKind.FormatLetterCase] = Symbol.TextCaseTitle,
        [MaterialIconKind.FormatLineSpacing] = Symbol.TextLineSpacing,
        [MaterialIconKind.FormatListBulleted] = Symbol.TextBulletList,
        [MaterialIconKind.FormatListNumbered] = Symbol.TextNumberList,
        [MaterialIconKind.FormatRotate90] = Symbol.RotateRight,
        [MaterialIconKind.FormatText] = Symbol.TextFont,
        [MaterialIconKind.FormatTextVariant] = Symbol.TextFont,
        [MaterialIconKind.FormatTextVariantOutline] = Symbol.TextFont,
        [MaterialIconKind.FormatUnderline] = Symbol.TextUnderline,
        [MaterialIconKind.Fullscreen] = Symbol.FullScreenMaximize,
        [MaterialIconKind.Gesture] = Symbol.Gesture,
        [MaterialIconKind.GestureTapHold] = Symbol.HandLeft,
        [MaterialIconKind.Google] = Symbol.Globe,
        [MaterialIconKind.HandBackRight] = Symbol.HandRight,
        [MaterialIconKind.HandBackRightOutline] = Symbol.HandRight,
        [MaterialIconKind.Harddisk] = Symbol.HardDrive,
        [MaterialIconKind.History] = Symbol.History,
        [MaterialIconKind.HomeOutline] = Symbol.Home,
        [MaterialIconKind.ImageEditOutline] = Symbol.ImageEdit,
        [MaterialIconKind.ImageFilterCenterFocus] = Symbol.CenterVertical,
        [MaterialIconKind.ImageFilterHdr] = Symbol.Image,
        [MaterialIconKind.ImageOutline] = Symbol.Image,
        [MaterialIconKind.ImagePlusOutline] = Symbol.ImageAdd,
        [MaterialIconKind.ImageSearchOutline] = Symbol.ImageSearch,
        [MaterialIconKind.Import] = Symbol.ArrowImport,
        [MaterialIconKind.InformationOutline] = Symbol.Info,
        [MaterialIconKind.InvertColors] = Symbol.Color,
        [MaterialIconKind.KeyChange] = Symbol.KeyReset,
        [MaterialIconKind.KeyOutline] = Symbol.Key,
        [MaterialIconKind.KeyboardOutline] = Symbol.Keyboard,
        [MaterialIconKind.KeyboardReturn] = Symbol.ArrowEnterLeft,
        [MaterialIconKind.Label] = Symbol.Tag,
        [MaterialIconKind.LanguageHtml5] = Symbol.Code,
        [MaterialIconKind.Laptop] = Symbol.Laptop,
        [MaterialIconKind.Layers] = Symbol.Layer,
        [MaterialIconKind.LayersPlus] = Symbol.LayerDiagonalAdd,
        [MaterialIconKind.LightningBoltOutline] = Symbol.Flash,
        [MaterialIconKind.Link] = Symbol.Link,
        [MaterialIconKind.LinkOff] = Symbol.LinkDismiss,
        [MaterialIconKind.LinkVariant] = Symbol.Link,
        [MaterialIconKind.LinkVariantPlus] = Symbol.LinkAdd,
        [MaterialIconKind.Lock] = Symbol.LockClosed,
        [MaterialIconKind.LockOpenVariant] = Symbol.LockOpen,
        [MaterialIconKind.LockOpenVariantOutline] = Symbol.LockOpen,
        [MaterialIconKind.LockOutline] = Symbol.LockClosed,
        [MaterialIconKind.Magnet] = Symbol.Pin,
        [MaterialIconKind.Magnify] = Symbol.Search,
        [MaterialIconKind.MagnifyClose] = Symbol.SearchInfo,
        [MaterialIconKind.MagnifyMinusOutline] = Symbol.ZoomOut,
        [MaterialIconKind.MagnifyPlusOutline] = Symbol.ZoomIn,
        [MaterialIconKind.Memory] = Symbol.Ram,
        [MaterialIconKind.MessageAlertOutline] = Symbol.ChatWarning,
        [MaterialIconKind.Microphone] = Symbol.Mic,
        [MaterialIconKind.MicrophoneOff] = Symbol.MicOff,
        [MaterialIconKind.MicrophoneOutline] = Symbol.Mic,
        [MaterialIconKind.MinusBoxOutline] = Symbol.SubtractSquare,
        [MaterialIconKind.Monitor] = Symbol.Desktop,
        [MaterialIconKind.MonitorEye] = Symbol.DesktopPulse,
        [MaterialIconKind.MonitorScreenshot] = Symbol.Screenshot,
        [MaterialIconKind.MonitorShimmer] = Symbol.DesktopSync,
        [MaterialIconKind.MusicNoteOutline] = Symbol.MusicNote2,
        [MaterialIconKind.NotebookOutline] = Symbol.Notebook,
        [MaterialIconKind.Numeric] = Symbol.NumberSymbol,
        [MaterialIconKind.Numeric1BoxOutline] = Symbol.NumberSymbolSquare,
        [MaterialIconKind.NumericOneBoxOutline] = Symbol.NumberSymbolSquare,
        [MaterialIconKind.Opacity] = Symbol.Drop,
        [MaterialIconKind.OpenInNew] = Symbol.Open,
        [MaterialIconKind.PackageVariant] = Symbol.Box,
        [MaterialIconKind.PackageVariantPlus] = Symbol.BoxMultiple,
        [MaterialIconKind.Palette] = Symbol.Color,
        [MaterialIconKind.Pause] = Symbol.Pause,
        [MaterialIconKind.PauseCircleOutline] = Symbol.PauseCircle,
        [MaterialIconKind.Pencil] = Symbol.Edit,
        [MaterialIconKind.PencilOutline] = Symbol.Edit,
        [MaterialIconKind.PhoneHangup] = Symbol.CallEnd,
        [MaterialIconKind.Pin] = Symbol.Pin,
        [MaterialIconKind.PinOutline] = Symbol.Pin,
        [MaterialIconKind.Play] = Symbol.Play,
        [MaterialIconKind.PlayCircleOutline] = Symbol.PlayCircle,
        [MaterialIconKind.PlayOutline] = Symbol.Play,
        [MaterialIconKind.Plus] = Symbol.Add,
        [MaterialIconKind.PlusBoxOutline] = Symbol.AddSquare,
        [MaterialIconKind.Pound] = Symbol.NumberSymbol,
        [MaterialIconKind.Power] = Symbol.Power,
        [MaterialIconKind.PowerPlugOutline] = Symbol.PlugConnected,
        [MaterialIconKind.PowerSleep] = Symbol.WeatherMoon,
        [MaterialIconKind.Powershell] = Symbol.WindowConsole,
        [MaterialIconKind.PuzzleOutline] = Symbol.PuzzlePiece,
        [MaterialIconKind.Qrcode] = Symbol.QrCode,
        [MaterialIconKind.RecordCircleOutline] = Symbol.Record,
        [MaterialIconKind.RecordRec] = Symbol.Record,
        [MaterialIconKind.Redo] = Symbol.ArrowRedo,
        [MaterialIconKind.Refresh] = Symbol.ArrowClockwise,
        [MaterialIconKind.RenameOutline] = Symbol.Rename,
        [MaterialIconKind.Repeat] = Symbol.ArrowRepeatAll,
        [MaterialIconKind.Resize] = Symbol.Resize,
        [MaterialIconKind.Restart] = Symbol.ArrowCounterclockwise,
        [MaterialIconKind.Restore] = Symbol.ArrowReset,
        [MaterialIconKind.RocketLaunchOutline] = Symbol.Rocket,
        [MaterialIconKind.Rotate3dVariant] = Symbol.ArrowRotateClockwise,
        [MaterialIconKind.RotateLeft] = Symbol.RotateLeft,
        [MaterialIconKind.RotateRight] = Symbol.RotateRight,
        [MaterialIconKind.RoundedCorner] = Symbol.BorderOutside,
        [MaterialIconKind.Ruler] = Symbol.Ruler,
        [MaterialIconKind.ScaleBalance] = Symbol.Scales,
        [MaterialIconKind.SelectDrag] = Symbol.SelectObject,
        [MaterialIconKind.SelectionMultiple] = Symbol.SelectAllOn,
        [MaterialIconKind.SelectionOff] = Symbol.SelectAllOff,
        [MaterialIconKind.SelectionRemove] = Symbol.SelectAllOff,
        [MaterialIconKind.Server] = Symbol.Server,
        [MaterialIconKind.ShapeOutline] = Symbol.Shapes,
        [MaterialIconKind.ShareVariantOutline] = Symbol.Share,
        [MaterialIconKind.ShieldAccountOutline] = Symbol.ShieldPerson,
        [MaterialIconKind.ShieldCheckOutline] = Symbol.ShieldCheckmark,
        [MaterialIconKind.ShieldLockOutline] = Symbol.ShieldLock,
        [MaterialIconKind.ShieldOffOutline] = Symbol.ShieldDismiss,
        [MaterialIconKind.ShieldPlusOutline] = Symbol.ShieldAdd,
        [MaterialIconKind.SkipNext] = Symbol.Next,
        [MaterialIconKind.SkipNextCircleOutline] = Symbol.Next,
        [MaterialIconKind.SkipPrevious] = Symbol.Previous,
        [MaterialIconKind.SkipPreviousCircleOutline] = Symbol.Previous,
        [MaterialIconKind.Sleep] = Symbol.Sleep,
        [MaterialIconKind.Sofa] = Symbol.Couch,
        [MaterialIconKind.SpeakerWireless] = Symbol.Speaker2,
        [MaterialIconKind.Speedometer] = Symbol.TopSpeed,
        [MaterialIconKind.StarOutline] = Symbol.Star,
        [MaterialIconKind.Stop] = Symbol.Stop,
        [MaterialIconKind.StopCircleOutline] = Symbol.RecordStop,
        [MaterialIconKind.SwapHorizontal] = Symbol.ArrowSwap,
        [MaterialIconKind.TabPlus] = Symbol.TabAdd,
        [MaterialIconKind.TagOutline] = Symbol.Tag,
        [MaterialIconKind.TapeMeasure] = Symbol.Ruler,
        [MaterialIconKind.TextBoxMultipleOutline] = Symbol.DocumentText,
        [MaterialIconKind.TextBoxOutline] = Symbol.TextDescription,
        [MaterialIconKind.TextBoxSearchOutline] = Symbol.DocumentSearch,
        [MaterialIconKind.TextRecognition] = Symbol.ScanText,
        [MaterialIconKind.TextSearch] = Symbol.TextGrammarCheckmark,
        [MaterialIconKind.TextShort] = Symbol.TextT,
        [MaterialIconKind.ThemeLightDark] = Symbol.DarkTheme,
        [MaterialIconKind.Timer] = Symbol.Timer,
        [MaterialIconKind.Timer3] = Symbol.Timer3,
        [MaterialIconKind.TimerCogOutline] = Symbol.TimerOff,
        [MaterialIconKind.TimerOutline] = Symbol.Timer,
        [MaterialIconKind.TimerPlusOutline] = Symbol.Timer,
        [MaterialIconKind.TimerSand] = Symbol.HourglassHalf,
        [MaterialIconKind.TimerSandEmpty] = Symbol.Hourglass,
        [MaterialIconKind.ToggleSwitchOutline] = Symbol.ToggleLeft,
        [MaterialIconKind.Tools] = Symbol.Wrench,
        [MaterialIconKind.Translate] = Symbol.Translate,
        [MaterialIconKind.TrayArrowDown] = Symbol.ArrowDownload,
        [MaterialIconKind.Tune] = Symbol.Options,
        [MaterialIconKind.TuneVariant] = Symbol.Options,
        [MaterialIconKind.Undo] = Symbol.ArrowUndo,
        [MaterialIconKind.Upload] = Symbol.ArrowUpload,
        [MaterialIconKind.VectorLine] = Symbol.Line,
        [MaterialIconKind.VectorPoint] = Symbol.Circle,
        [MaterialIconKind.VectorPolygon] = Symbol.Pentagon,
        [MaterialIconKind.VectorSquare] = Symbol.Square,
        [MaterialIconKind.Vibrate] = Symbol.PhoneVibrate,
        [MaterialIconKind.Video] = Symbol.Video,
        [MaterialIconKind.VideoOutline] = Symbol.Video,
        [MaterialIconKind.ViewColumnOutline] = Symbol.ColumnTriple,
        [MaterialIconKind.ViewGrid] = Symbol.Grid,
        [MaterialIconKind.ViewGridOutline] = Symbol.Grid,
        [MaterialIconKind.VolumeHigh] = Symbol.Speaker2,
        [MaterialIconKind.VolumeMedium] = Symbol.Speaker1,
        [MaterialIconKind.Waveform] = Symbol.Pulse,
        [MaterialIconKind.Web] = Symbol.Globe,
        [MaterialIconKind.WindowMaximize] = Symbol.Maximize,
        [MaterialIconKind.WindowMinimize] = Symbol.Subtract,
        [MaterialIconKind.FormatSize] = Symbol.TextFontSize,
        [MaterialIconKind.Minus] = Symbol.Subtract,
        [MaterialIconKind.WeatherNight] = Symbol.WeatherMoon,
        [MaterialIconKind.WhiteBalanceSunny] = Symbol.WeatherSunny
    };

    public static Symbol? SymbolFor(MaterialIconKind k) => Map.TryGetValue(k, out var s) ? s : null;

    /// <summary>Icons whose solid and outline Material forms mean two states (pinned / not pinned) but map to one Fluent
    /// symbol: the solid form is drawn filled so the states never look the same (3.0, B2). Kept short on purpose: other
    /// pairs (Folder, Play…) are not states and keep their look.</summary>
    static readonly HashSet<MaterialIconKind> StateSolid = new() { MaterialIconKind.Pin };
    public static bool IsSolidOfPair(MaterialIconKind k) => StateSolid.Contains(k);

    /// <summary>An icon for <paramref name="k"/>. It is a MaterialIcon (so code and extensions that set Kind keep working),
    /// drawn with the matching Fluent System Icon by <see cref="Template"/>; "filled" for the selected/open state.</summary>
    public static Material.Icons.Avalonia.MaterialIcon Of(MaterialIconKind k, double size = 18, bool filled = false)
    {
        var m = new Material.Icons.Avalonia.MaterialIcon { Kind = k, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        if (filled) m.Classes.Add("filled");
        return m;
    }

    /// <summary>MaterialIcon template: the Fluent icon for its Kind, or the Material shape when the Fluent set has none.</summary>
    public static IControlTemplate Template() => new FuncControlTemplate<Material.Icons.Avalonia.MaterialIcon>((m, ns) =>
    {
        var sym = new SymbolIcon { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var path = new Avalonia.Controls.Shapes.Path { Stretch = Stretch.Uniform, IsHitTestVisible = false };
        path[!Avalonia.Controls.Shapes.Shape.FillProperty] = m[!TemplatedControl.ForegroundProperty];
        sym[!TemplatedControl.ForegroundProperty] = m[!TemplatedControl.ForegroundProperty];
        void Update()
        {
            var size = double.IsNaN(m.Width) ? (double.IsNaN(m.Height) ? 18 : m.Height) : double.IsNaN(m.Height) ? m.Width : Math.Min(m.Width, m.Height);
            if (Map.TryGetValue(m.Kind, out var s))
            {
                sym.Symbol = s; sym.FontSize = size; sym.Width = size; sym.Height = size; sym.IsVisible = true; path.IsVisible = false;
                // Material pairs like Pin / PinOutline map to one Fluent symbol: the solid one is drawn filled, so the
                // two states never look the same (3.0, B2). Others keep the style's variant ("filled" class, open state).
                if (IsSolidOfPair(m.Kind)) sym.IconVariant = IconVariant.Filled; else sym.ClearValue(SymbolIcon.IconVariantProperty);
            }
            else
            {
                sym.IsVisible = false; path.IsVisible = true;
                try { path.Data = StreamGeometry.Parse(Material.Icons.MaterialIconDataProvider.GetData(m.Kind)); } catch { path.Data = null; }
            }
        }
        m.GetObservable(Material.Icons.Avalonia.MaterialIcon.KindProperty).Subscribe(new Obs(Update));
        m.GetObservable(Layoutable.WidthProperty).Subscribe(new Obs(Update));
        m.GetObservable(Layoutable.HeightProperty).Subscribe(new Obs(Update));
        return new Panel { Children = { sym, path } };
    });

    sealed class Obs : IObserver<object?>, IObserver<MaterialIconKind>, IObserver<double>
    {
        readonly Action _a; public Obs(Action a) => _a = a;
        public void OnCompleted() { } public void OnError(Exception e) { }
        public void OnNext(object? v) => _a(); public void OnNext(MaterialIconKind v) => _a(); public void OnNext(double v) => _a();
    }
}
