using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Settings › Profiles (2.8): profiles, their picture and tagline, and their spaces (Hug/Fill, tool placement).</summary>
public sealed partial class SettingsWindow
{
    static readonly string[] AlignNames = { "Left", "Center", "Right" };
    static readonly string[] AlignNamesVertical = { "Top", "Middle", "Bottom" };
    static readonly string[] WidthNames = { "Hug", "Fill" };
    static readonly string[] ProfileIcons = { "AccountCircle", "Briefcase", "Home", "School", "Laptop", "CodeBraces", "Palette", "Music", "Headphones", "GamepadVariant", "Brain", "CoffeeOutline", "Rocket", "Star", "Heart", "Leaf", "Book", "Camera", "Chat", "ChartLine", "Calendar", "Flash", "Moon", "WeatherSunny" };
    static readonly string[] ProfileColors = { "#2563EB", "#0D9488", "#9333EA", "#EA580C", "#DB2777", "#65A30D", "#475569", "#B91C1C" };

    /// <summary>The Personalization card that points to Profiles (2.7's section cards moved there).</summary>
    Control ProfilesCard() =>
        Card(MaterialIconKind.Layers, "Profiles and spaces", "The profile space, the spaces on the bar (Hug or Fill, tools left, centre or right), the panel position and which tools are in each space",
            U.Btn("Open", () => Navigate("profiles")));

    Control ProfilesPage()
    {
        var list = U.Col(8);
        var sills = (App.Bar?.Sills ?? Sill.CreateAll()).ToList();
        var vertical = !S.Floating && S.Edge is DockEdge.Left or DockEdge.Right;
        void Changed() { Apply(); Dispatcher.UIThread.Post(Render, DispatcherPriority.Background); }
        string Title(string item) => item == BarProfile.AllToolsItem ? "All tools button" : item == "calendar" ? "Date and time" : sills.FirstOrDefault(x => x.Id == item)?.Title ?? item;
        MaterialIconKind IconOf(string item) => item == BarProfile.AllToolsItem ? MaterialIconKind.ViewGridOutline : sills.FirstOrDefault(x => x.Id == item)?.Icon ?? MaterialIconKind.PuzzleOutline;

        void Render()
        {
            list.Children.Clear();
            var p = S.CurrentProfile;
            // ---- whole panel
            list.Children.Add(Header("Panel"));
            list.Children.Add(Card(MaterialIconKind.FormatHorizontalAlignCenter, "Panel position", S.Floating ? "Not used while floating: the island is as long as its spaces" : "Where the profile space and the spaces sit when no space is Fill. More (…) always stays at the very end",
                Choice(vertical ? AlignNamesVertical : AlignNames, (int)S.PanelPosition, i => S.PanelPosition = (SectionPosition)i).Also(c => { c.IsEnabled = !S.Floating; Avalonia.Automation.AutomationProperties.SetName(c, "Panel position"); })));
            list.Children.Add(Card(MaterialIconKind.NumericOneBoxOutline, "Each tool only once per profile", "On: putting a tool in a space takes it out of the profile's other spaces. Off: a tool can be in several spaces (it shows in the first)",
                Switch(S.OneToolPerProfile, v => S.OneToolPerProfile = v).Also(t => Avalonia.Automation.AutomationProperties.SetName(t, "Each tool only once per profile"))));

            // ---- profiles
            list.Children.Add(Header("Profiles"));
            var pick = Choice(S.Profiles.Select(x => x.Name).ToArray(), S.Profiles.IndexOf(p), i => S.ActiveProfile = S.Profiles[i].Id);
            pick.SelectionChanged += (_, _) => Dispatcher.UIThread.Post(Render, DispatcherPriority.Background);
            Avalonia.Automation.AutomationProperties.SetName(pick, "Profile on the bar");
            list.Children.Add(Card(MaterialIconKind.AccountSwitchOutline, "Profile on the bar", "The profile you see and edit below. Switch on the bar by clicking the profile space", pick));
            var add = U.Btn("New profile", () => { Ui.BarWindow.CreateProfile($"Profile {S.Profiles.Count + 1}"); Render(); }, MaterialIconKind.Plus, accent: true);
            Avalonia.Automation.AutomationProperties.SetName(add, "New profile");
            var del = U.Btn("Delete this profile", () => { S.Profiles.Remove(p); S.ActiveProfile = S.Profiles.FirstOrDefault()?.Id ?? ""; Changed(); }, MaterialIconKind.DeleteOutline);
            del.IsEnabled = S.Profiles.Count > 1;
            Avalonia.Automation.AutomationProperties.SetName(del, "Delete profile");
            list.Children.Add(U.Row(8, add, del));

            // ---- this profile
            var name = new TextBox { Text = p.Name, MaxLength = 40, Width = 200 };
            Avalonia.Automation.AutomationProperties.SetName(name, "Profile name");
            name.LostFocus += (_, _) => { var n = (name.Text ?? "").Trim(); if (n.Length > 0 && n != p.Name) { p.Name = n; Changed(); } else name.Text = p.Name; };
            var tag = new TextBox { Text = p.Tagline, MaxLength = 60, Width = 260, Watermark = "A short line under the name" };
            Avalonia.Automation.AutomationProperties.SetName(tag, "Profile tagline");
            tag.LostFocus += (_, _) => { var t = (tag.Text ?? "").Trim(); if (t != p.Tagline) { p.Tagline = t; Changed(); } };
            list.Children.Add(Card(MaterialIconKind.CardAccountDetailsOutline, "Name", "Shown in the profile space", name));
            list.Children.Add(Card(MaterialIconKind.TextShort, "Tagline", "Shown under the name (on a side bar, when you point at the picture)", tag));

            var picKind = Choice(new[] { "Letter", "Icon", "Picture" }, (int)p.Picture, i => p.Picture = (ProfilePicture)i);
            picKind.SelectionChanged += (_, _) => Dispatcher.UIThread.Post(Render, DispatcherPriority.Background);
            Avalonia.Automation.AutomationProperties.SetName(picKind, "Profile picture kind");
            var picRow = U.Row(8, Ui.BarWindow.ProfilePicture(p, 32), picKind);
            if (p.Picture == ProfilePicture.Icon)
            {
                var icons = Choice(ProfileIcons, Math.Max(0, Array.IndexOf(ProfileIcons, p.Icon)), i => p.Icon = ProfileIcons[i]);
                Avalonia.Automation.AutomationProperties.SetName(icons, "Profile icon");
                icons.SelectionChanged += (_, _) => Dispatcher.UIThread.Post(Render, DispatcherPriority.Background);
                picRow.Children.Add(icons);
            }
            if (p.Picture == ProfilePicture.Image)
                picRow.Children.Add(U.BtnAsync(File.Exists(p.ImagePath) ? "Change picture…" : "Choose picture…", async () =>
                {
                    var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Profile picture", FileTypeFilter = new[] { new FilePickerFileType("Pictures") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" } } } });
                    if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) { SetProfileImage(p, path); Changed(); }
                }).Also(b => Avalonia.Automation.AutomationProperties.SetName(b, "Choose profile picture")));
            list.Children.Add(Card(MaterialIconKind.AccountCircleOutline, "Picture", "A letter, an icon or your own picture, in a circle", picRow));
            var swatches = new WrapPanel { ItemSpacing = 6 };
            foreach (var c in ProfileColors)
            {
                var color = c;
                var sw = new Button { Width = 22, Height = 22, Padding = new Thickness(0), CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(Color.Parse(c)), BorderThickness = new Thickness(p.Color == c ? 2 : 0), BorderBrush = Brushes.White };
                Avalonia.Automation.AutomationProperties.SetName(sw, "Profile colour " + c);
                sw.Click += (_, _) => { p.Color = color; Changed(); };
                swatches.Children.Add(sw);
            }
            list.Children.Add(Card(MaterialIconKind.Palette, "Colour", "Behind the letter or icon", swatches));
            list.Children.Add(Card(MaterialIconKind.PinOutline, "Show the profile space", "Pinned at the start of the bar. When hidden, switch profiles from right-click › Profiles",
                Switch(p.ShowProfileSpace, v => p.ShowProfileSpace = v).Also(t => Avalonia.Automation.AutomationProperties.SetName(t, "Show the profile space"))));

            // ---- spaces
            list.Children.Add(Header($"Spaces in {p.Name} ({(vertical ? "top to bottom" : "left to right")})"));
            list.Children.Add(U.Caption("Hug: as long as its tools. Fill: takes the free room; its tools sit left, centre or right inside it. A space with more tools than room scrolls inside itself (small arrows at its ends). More (…) is always last."));
            for (var idx = 0; idx < p.Spaces.Count; idx++)
            {
                var space = p.Spaces[idx];
                var i0 = idx;
                var sname = new TextBox { Text = space.Name, MaxLength = 30, Width = 140 };
                Avalonia.Automation.AutomationProperties.SetName(sname, "Space name " + space.Name);
                sname.LostFocus += (_, _) => { var n = (sname.Text ?? "").Trim(); if (n.Length > 0 && n != space.Name) { space.Name = n; Changed(); } else sname.Text = space.Name; };
                var width = Choice(WidthNames, (int)space.Width, i => space.Width = (SectionWidth)i);
                width.MinWidth = 90;
                Avalonia.Automation.AutomationProperties.SetName(width, "Width of " + space.Name);
                var align = Choice(vertical ? AlignNamesVertical : AlignNames, (int)space.Align, i => space.Align = (SectionPosition)i);
                align.MinWidth = 100;
                Avalonia.Automation.AutomationProperties.SetName(align, "Tools position in " + space.Name);
                var up = U.IconButton(vertical ? MaterialIconKind.ArrowUp : MaterialIconKind.ArrowLeft, "Move " + space.Name + (vertical ? " up" : " left"), () => { p.Spaces.RemoveAt(i0); p.Spaces.Insert(i0 - 1, space); Changed(); }, 15);
                up.IsEnabled = idx > 0;
                var down = U.IconButton(vertical ? MaterialIconKind.ArrowDown : MaterialIconKind.ArrowRight, "Move " + space.Name + (vertical ? " down" : " right"), () => { p.Spaces.RemoveAt(i0); p.Spaces.Insert(i0 + 1, space); Changed(); }, 15);
                down.IsEnabled = idx < p.Spaces.Count - 1;
                var remove = U.IconButton(MaterialIconKind.DeleteOutline, "Delete space " + space.Name, () => { p.Spaces.Remove(space); Changed(); }, 15);
                var head = U.Row(8, up, down, sname, new TextBlock { Text = "Width", VerticalAlignment = VerticalAlignment.Center }, width, new TextBlock { Text = "Tools", VerticalAlignment = VerticalAlignment.Center }, align, remove);
                var chips = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
                foreach (var item in space.Items)
                {
                    var it = item;
                    var x = U.IconButton(MaterialIconKind.Close, $"Take {Title(it)} out of {space.Name}", () => { space.Items.Remove(it); Changed(); }, 11);
                    x.Padding = new Thickness(2);
                    chips.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 2, 2, 2), BorderThickness = new Thickness(1),
                        Child = U.Row(4, U.Icon(IconOf(it), 14), new TextBlock { Text = Title(it), FontSize = 12, VerticalAlignment = VerticalAlignment.Center }, x),
                    }.Res(Border.BorderBrushProperty, "LedgeCardStroke"));
                }
                // tools that can be added: all tools (turned on ones first); with one tool per profile, not the ones already in the profile
                var addMenu = new MenuFlyout();
                var inProfile = p.AllItems.ToHashSet();
                var candidates = new[] { BarProfile.AllToolsItem }.Concat(sills.Select(x => x.Id))
                    .Where(id => !space.Items.Contains(id) && (id == BarProfile.AllToolsItem ? !inProfile.Contains(id) : !S.OneToolPerProfile || !inProfile.Contains(id)))
                    .OrderBy(id => id == BarProfile.AllToolsItem ? 0 : S.EnabledSills.Contains(id) ? 1 : 2).ToList();
                foreach (var id in candidates)
                {
                    var tool = id;
                    var mi = new MenuItem { Header = Title(tool) + (tool != BarProfile.AllToolsItem && !S.EnabledSills.Contains(tool) ? " (turns it on)" : ""), Icon = U.Icon(IconOf(tool), 14) };
                    Avalonia.Automation.AutomationProperties.SetName(mi, $"Add {Title(tool)} to {space.Name}");
                    mi.Click += (_, _) => U.Safe(() =>
                    {
                        if (tool != BarProfile.AllToolsItem && !S.EnabledSills.Contains(tool)) S.EnabledSills.Add(tool);
                        space.Items.Add(tool);
                        Changed();
                    });
                    addMenu.Items.Add(mi);
                }
                var addTool = new Button { Content = U.Row(4, U.Icon(MaterialIconKind.Plus, 13), new TextBlock { Text = "Add tool", FontSize = 12 }), Flyout = addMenu, Padding = new Thickness(8, 2), CornerRadius = new CornerRadius(12), IsEnabled = candidates.Count > 0 };
                Avalonia.Automation.AutomationProperties.SetName(addTool, "Add tool to " + space.Name);
                chips.Children.Add(addTool);
                list.Children.Add(new Border { Classes = { "settingscard" }, Child = U.Col(8, head, chips) });
            }
            var addSpace = U.Btn("Add space", () => { p.Spaces.Add(new BarSpaceDef { Name = $"Space {p.Spaces.Count + 1}" }); Changed(); }, MaterialIconKind.Plus);
            Avalonia.Automation.AutomationProperties.SetName(addSpace, "Add space");
            list.Children.Add(addSpace);
        }
        Render();
        return list;
    }

    /// <summary>Copies the chosen picture into Ledge's data folder so the profile keeps it if the original moves.</summary>
    static void SetProfileImage(BarProfile p, string source)
    {
        var dir = Path.Combine(AppPaths.DataDir, "profiles");
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, p.Id + Path.GetExtension(source).ToLowerInvariant());
        File.Copy(source, dest, true);
        p.ImagePath = dest;
        p.Picture = ProfilePicture.Image;
    }
}
