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

    /// <summary>A segmented control whose buttons get names unique on the page ("Fill width of Space 2").</summary>
    static Segmented Seg(string[] items, int selected, Action<int> set, string name, Func<string, string> buttonName, IReadOnlyList<MaterialIconKind>? icons = null)
    {
        var seg = Kit.Segments(items, selected, set, icons);
        Avalonia.Automation.AutomationProperties.SetName(seg, name);
        for (var i = 0; i < seg.Buttons.Count; i++) Avalonia.Automation.AutomationProperties.SetName(seg.Buttons[i], buttonName(items[i]));
        return seg;
    }

    /// <summary>
    /// A small drawing of the bar for the current profile (2.9.0_UI1): the profile space, each space as long as it would be
    /// (Hug = its tools, Fill = the free room, tools left / centre / right inside) and More at the end. Changes show at once.
    /// </summary>
    Control BarPreview(BarProfile p, Func<string, MaterialIconKind> iconOf)
    {
        var row = new Grid { Height = 40 };
        var cols = new List<string>();
        var cells = new List<Control>();
        Border Box(Control child, bool accent = false) => new Border { Child = child, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 0), Margin = new Thickness(2, 4) }
            .Res(Border.BackgroundProperty, accent ? "LedgeAccentSoftFill" : "LedgeFillHover");
        if (p.ShowProfileSpace)
        {
            cols.Add("Auto");
            cells.Add(Box(U.Row(6, Ui.BarWindow.ProfilePicture(p, 20), new TextBlock { Text = p.Name, FontSize = Ty.Caption, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }).Also(r => r.VerticalAlignment = VerticalAlignment.Center), true));
        }
        var anyFill = p.Spaces.Any(x => x.Width == SectionWidth.Fill);
        if (!anyFill && S.PanelPosition != SectionPosition.Left) { cols.Add("*"); cells.Add(new Control()); }
        foreach (var sp in p.Spaces)
        {
            cols.Add(sp.Width == SectionWidth.Fill ? "*" : "Auto");
            var icons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = sp.Width == SectionWidth.Hug ? HorizontalAlignment.Left : sp.Align switch { SectionPosition.Center => HorizontalAlignment.Center, SectionPosition.Right => HorizontalAlignment.Right, _ => HorizontalAlignment.Left } };
            foreach (var it in sp.Items.Take(8)) icons.Children.Add(it == "calendar" ? new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = Ty.Caption, VerticalAlignment = VerticalAlignment.Center } : U.Icon(iconOf(it), 15));
            if (sp.Items.Count > 8) icons.Children.Add(new TextBlock { Text = $"+{sp.Items.Count - 8}", FontSize = Ty.Caption, VerticalAlignment = VerticalAlignment.Center });
            if (sp.Items.Count == 0) icons.Children.Add(new TextBlock { Text = sp.Name, FontSize = Ty.Caption, VerticalAlignment = VerticalAlignment.Center }.Also(t => t.Classes.Add("secondary")));
            var box = Box(icons);
            ToolTip.SetTip(box, $"{sp.Name}: {(sp.Width == SectionWidth.Fill ? "Fill" : "Hug")}");
            cells.Add(box);
        }
        if (!anyFill && S.PanelPosition == SectionPosition.Center) { cols.Add("*"); cells.Add(new Control()); }
        cols.Add("Auto");
        cells.Add(Box(U.Icon(MaterialIconKind.DotsHorizontal, 15).Also(i => i.VerticalAlignment = VerticalAlignment.Center)));
        row.ColumnDefinitions = new ColumnDefinitions(string.Join(",", cols));
        for (var i = 0; i < cells.Count; i++) { Grid.SetColumn(cells[i], i); row.Children.Add(cells[i]); }
        var frame = new Border { Child = row, Padding = new Thickness(4, 2), CornerRadius = new CornerRadius(12) }.Res(Border.BackgroundProperty, "LedgeSurface");
        var caption = new TextBlock { Text = "Preview of the bar for " + p.Name, FontSize = Ty.Caption }.Also(t => t.Classes.Add("secondary"));
        var card = new Border { Child = U.Col(8, caption, frame), Padding = new Thickness(12), CornerRadius = new CornerRadius(Look.Radius + 2) }.Res(Border.BackgroundProperty, "LedgeFill");
        Avalonia.Automation.AutomationProperties.SetName(card, "Bar preview");
        return card;
    }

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
            list.Children.Add(BarPreview(p, IconOf));
            // ---- whole panel
            list.Children.Add(Header("Panel"));
            list.Children.Add(Card(MaterialIconKind.FormatHorizontalAlignCenter, "Panel position", S.Floating ? "Not used while floating: the island is as long as its spaces" : "Where the profile space and the spaces sit when no space is Fill. More (…) always stays at the very end",
                Seg(vertical ? AlignNamesVertical : AlignNames, (int)S.PanelPosition, i => { S.PanelPosition = (SectionPosition)i; Changed(); }, "Panel position", n => "Panel position " + n,
                    vertical ? new[] { MaterialIconKind.FormatVerticalAlignTop, MaterialIconKind.FormatVerticalAlignCenter, MaterialIconKind.FormatVerticalAlignBottom } : new[] { MaterialIconKind.FormatAlignLeft, MaterialIconKind.FormatAlignCenter, MaterialIconKind.FormatAlignRight })
                    .Also(c => { c.IsEnabled = !S.Floating; c.MinWidth = 260; })));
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
                var sw = new Button { Width = 22, Height = 22, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(Color.Parse(c)), BorderThickness = new Thickness(p.Color == c ? 2 : 0), BorderBrush = Brushes.White };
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
                var width = Seg(WidthNames, (int)space.Width, i => { space.Width = (SectionWidth)i; Changed(); }, "Width of " + space.Name, n => $"{n} width of {space.Name}");
                var align = Seg(vertical ? AlignNamesVertical : AlignNames, (int)space.Align, i => { space.Align = (SectionPosition)i; Changed(); }, "Tools position in " + space.Name, n => $"Tools {n} in {space.Name}",
                    vertical ? new[] { MaterialIconKind.FormatVerticalAlignTop, MaterialIconKind.FormatVerticalAlignCenter, MaterialIconKind.FormatVerticalAlignBottom } : new[] { MaterialIconKind.FormatAlignLeft, MaterialIconKind.FormatAlignCenter, MaterialIconKind.FormatAlignRight });
                align.IsEnabled = space.Width == SectionWidth.Fill;
                ToolTip.SetTip(align, space.Width == SectionWidth.Fill ? "Where the tools sit inside this space" : "Only for a Fill space (a Hug space is as long as its tools)");
                var up = U.IconButton(vertical ? MaterialIconKind.ArrowUp : MaterialIconKind.ArrowLeft, "Move " + space.Name + (vertical ? " up" : " left"), () => { p.Spaces.RemoveAt(i0); p.Spaces.Insert(i0 - 1, space); Changed(); }, 15);
                up.IsEnabled = idx > 0;
                var down = U.IconButton(vertical ? MaterialIconKind.ArrowDown : MaterialIconKind.ArrowRight, "Move " + space.Name + (vertical ? " down" : " right"), () => { p.Spaces.RemoveAt(i0); p.Spaces.Insert(i0 + 1, space); Changed(); }, 15);
                down.IsEnabled = idx < p.Spaces.Count - 1;
                var remove = U.IconButton(MaterialIconKind.DeleteOutline, "Delete space " + space.Name, () => { p.Spaces.Remove(space); Changed(); }, 15);
                sname.Width = double.NaN;
                var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
                var moves = U.Row(0, up, down);
                head.Children.Add(moves);
                Grid.SetColumn(sname, 1); head.Children.Add(sname);
                Grid.SetColumn(remove, 2); head.Children.Add(remove);
                var opts = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,16,Auto,Auto"), ColumnSpacing = 8 };
                void Lbl(string t, int c) { var tb = new TextBlock { Text = t, VerticalAlignment = VerticalAlignment.Center, FontSize = Ty.Caption }; tb.Classes.Add("secondary"); Grid.SetColumn(tb, c); opts.Children.Add(tb); }
                Lbl("Width", 0); Grid.SetColumn(width, 1); opts.Children.Add(width);
                Lbl("Tools", 3); Grid.SetColumn(align, 4); opts.Children.Add(align);
                width.MinWidth = 130; align.MinWidth = 210;
                var chips = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
                foreach (var item in space.Items)
                {
                    var it = item;
                    var x = U.IconButton(MaterialIconKind.Close, $"Take {Title(it)} out of {space.Name}", () => { space.Items.Remove(it); Changed(); }, 11);
                    x.Padding = new Thickness(2);
                    chips.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 3, 3, 3),
                        Child = U.Row(6, U.Icon(IconOf(it), 14).Also(i => i.VerticalAlignment = VerticalAlignment.Center), new TextBlock { Text = Title(it), FontSize = Ty.Caption, VerticalAlignment = VerticalAlignment.Center }, x),
                    }.Res(Border.BackgroundProperty, "LedgeFillHover"));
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
                var addTool = new Button { Content = U.Row(4, U.Icon(MaterialIconKind.Plus, 13), new TextBlock { Text = "Add tool", FontSize = Ty.X(12) }), Flyout = addMenu, Padding = new Thickness(10, 4), CornerRadius = new CornerRadius(14), IsEnabled = candidates.Count > 0 };
                addTool.Classes.Add("tonal");
                Avalonia.Automation.AutomationProperties.SetName(addTool, "Add tool to " + space.Name);
                chips.Children.Add(addTool);
                list.Children.Add(new Border { Classes = { "settingscard" }, Child = U.Col(10, head, opts, chips) });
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
