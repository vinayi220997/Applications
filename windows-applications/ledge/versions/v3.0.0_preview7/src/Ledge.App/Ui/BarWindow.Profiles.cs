using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Profiles (2.8): each has its own spaces; the profile space at the start of the bar switches between them.</summary>
public sealed partial class BarWindow
{
    /// <summary>The menu last opened from the profile space (for the self-test).</summary>
    internal static ContextMenu? LastProfileMenu { get; private set; }
    /// <summary>The profile's picture: its letter, a Material icon or an image, in a circle.</summary>
    public static Control ProfilePicture(BarProfile p, double size)
    {
        var circle = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center };
        Color color; try { color = Color.Parse(p.Color); } catch { color = Color.Parse("#2563EB"); }
        circle.Background = new SolidColorBrush(color);
        Control? inner = null;
        if (p.Picture == Core.ProfilePicture.Image && File.Exists(p.ImagePath))
            try { using var f = File.OpenRead(p.ImagePath); inner = new Image { Source = Bitmap.DecodeToWidth(f, (int)Math.Ceiling(size * 3)), Stretch = Stretch.UniformToFill }; } catch { inner = null; }
        if (inner == null && p.Picture == Core.ProfilePicture.Icon && Enum.TryParse<MaterialIconKind>(p.Icon, out var kind))
            inner = new Material.Icons.Avalonia.MaterialIcon { Kind = kind, Width = size * 0.62, Height = size * 0.62, Foreground = Brushes.White };
        inner ??= new TextBlock { Text = p.Letter, Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = size * 0.48, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        inner.HorizontalAlignment = HorizontalAlignment.Center; inner.VerticalAlignment = VerticalAlignment.Center;
        circle.Child = inner;
        return circle;
    }

    /// <summary>The profile space: picture, name and tagline (picture and ▾ only on a side bar); click to switch profile.</summary>
    Control ProfileSpace(BarProfile p)
    {
        var pic = Math.Clamp(AppHost.Settings.Thickness - 8, 18, 40);
        Control content;
        if (Vertical)
            content = new StackPanel { Spacing = 0, HorizontalAlignment = HorizontalAlignment.Center, Children = { ProfilePicture(p, pic), U.Icon(MaterialIconKind.ChevronDown, 12).Also(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.Opacity = 0.7; }) } };
        else
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = -1 };
            text.Children.Add(new TextBlock { Text = p.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis });
            if (p.Tagline.Length > 0 && AppHost.Settings.Thickness >= 36)   // 3.0 (B5): two lines only fit the Large bar
                text.Children.Add(new TextBlock { Text = p.Tagline, FontSize = 10, Opacity = 0.7, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis });
            content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { ProfilePicture(p, pic), text, U.Icon(MaterialIconKind.ChevronDown, 13).Also(i => { i.VerticalAlignment = VerticalAlignment.Center; i.Opacity = 0.7; }) } };
        }
        var b = new Button { Classes = { "bar" }, Content = content, Padding = new Thickness(4, 1), Tag = "profile", ClipToBounds = true };
        if (!Vertical && !Island) b.MaxHeight = AppHost.Settings.Thickness;
        ToolTip.SetTip(b, p.Name + (p.Tagline.Length > 0 ? "\n" + p.Tagline : "") + "\nClick to switch profile");
        Avalonia.Automation.AutomationProperties.SetName(b, "Profile " + p.Name);
        b.Click += (_, _) => { var m = new ContextMenu(); foreach (var i in ProfileItems()) m.Items.Add(i); m.PlacementTarget = b; LastProfileMenu = m; m.Open(b); };
        return b;
    }

    MenuItem ProfilesMenuItem()
    {
        var m = new MenuItem { Header = "Profiles" };
        foreach (var i in ProfileItems()) m.Items.Add(i);
        return m;
    }

    List<Control> ProfileItems()
    {
        MenuItem Item(string header, Action a) { var m = new MenuItem { Header = header }; m.Click += (_, _) => U.Safe(a); return m; }
        var st = AppHost.Settings;
        var items = new List<Control>();
        foreach (var p in st.Profiles)
        {
            var id = p.Id;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ProfilePicture(p, 20), new TextBlock { Text = p.Name + (p.Tagline.Length > 0 ? " · " + p.Tagline : ""), VerticalAlignment = VerticalAlignment.Center } } };
            if (st.ActiveProfile == id) row.Children.Add(U.Icon(MaterialIconKind.Check, 14).Also(i => i.VerticalAlignment = VerticalAlignment.Center));
            var mi = new MenuItem { Header = row };
            Avalonia.Automation.AutomationProperties.SetName(mi, "Switch to profile " + p.Name);
            mi.Click += (_, _) => U.Safe(() => SwitchProfile(id));
            items.Add(mi);
        }
        items.Add(new Separator());
        items.Add(Item("New profile…", () => _ = NewProfileAsync()));
        items.Add(Item("Edit profiles and spaces…", () => SettingsWindow.ShowPage("profiles")));
        var refresh = Item(AppHost.Refreshing ? "Refreshing…" : "Refresh (rebuild the bar, restart stuck tools)", () => _ = AppHost.RefreshAsync());
        refresh.Icon = U.Icon(MaterialIconKind.Refresh, 14);
        refresh.IsEnabled = !AppHost.Refreshing;
        Avalonia.Automation.AutomationProperties.SetName(refresh, "Refresh profile");
        items.Add(refresh);
        return items;
    }

    /// <summary>Shows another profile's spaces on the bar.</summary>
    public static void SwitchProfile(string id)
    {
        var st = AppHost.Settings;
        if (st.Profiles.All(x => x.Id != id) || st.ActiveProfile == id) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        st.ActiveProfile = id;
        AppHost.SaveSettings();
        Log.Info($"profile switch to {st.CurrentProfile.Name}: {sw.ElapsedMilliseconds} ms ({LastBuildTiming})");
        Toast.Show("Profile: " + st.CurrentProfile.Name, seconds: 2);
    }

    public async Task<BarProfile?> NewProfileAsync()
    {
        var name = await Dialogs.PromptAsync(null, "New profile", "Name the profile. It starts as a copy of the spaces on the bar now; change them in Settings › Profiles.", $"Profile {AppHost.Settings.Profiles.Count + 1}", "Create");
        if (string.IsNullOrWhiteSpace(name)) return null;
        return CreateProfile(name);
    }

    /// <summary>Adds a profile (a copy of the current one, or the given spaces) and switches to it.</summary>
    public static BarProfile CreateProfile(string name, List<BarSpaceDef>? spaces = null)
    {
        var st = AppHost.Settings;
        var p = st.CurrentProfile.Clone(name.Trim());
        p.Tagline = "";
        p.Picture = Core.ProfilePicture.Letter;
        var colors = new[] { "#2563EB", "#0D9488", "#9333EA", "#EA580C", "#DB2777", "#65A30D" };
        p.Color = colors[st.Profiles.Count % colors.Length];
        if (spaces != null) p.Spaces = spaces;
        st.Profiles.Add(p);
        st.ActiveProfile = p.Id;
        AppHost.SaveSettings();
        return p;
    }
}
