using Avalonia.Controls;
using Avalonia.Layout;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>Spaces (2.7): named sets of tools the bar switches between.</summary>
public sealed partial class BarWindow
{
    /// <summary>The spaces button after All tools: shows the active space and opens the space menu. Only once a space exists.</summary>
    Control? SpacesButton()
    {
        var st = AppHost.Settings;
        if (!st.ShowSpacesButton || st.Spaces.Count == 0) return null;
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(U.Icon(MaterialIconKind.Layers, IconSize));
        var name = st.CurrentSpace?.Name;
        if (!Vertical && name != null)
            content.Children.Add(new TextBlock { Text = name, FontSize = 12, Margin = new Avalonia.Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 110, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis });
        var b = new Button { Classes = { "bar" }, Content = content, Padding = ItemPadding };
        ToolTip.SetTip(b, name == null ? "Spaces: all tools" : "Space: " + name);
        Avalonia.Automation.AutomationProperties.SetName(b, "Spaces");
        b.Click += (_, _) => { var m = new ContextMenu(); foreach (var i in SpaceItems()) m.Items.Add(i); m.PlacementTarget = b; m.Open(b); };
        return b;
    }

    MenuItem SpacesMenuItem()
    {
        var m = new MenuItem { Header = "Spaces" };
        foreach (var i in SpaceItems()) m.Items.Add(i);
        return m;
    }

    List<Control> SpaceItems()
    {
        MenuItem Item(string header, Action a) { var m = new MenuItem { Header = header }; m.Click += (_, _) => U.Safe(a); return m; }
        var st = AppHost.Settings;
        var items = new List<Control> { Item((st.CurrentSpace == null ? "✓ " : "") + "All tools (no space)", () => SwitchSpace("")) };
        foreach (var sp in st.Spaces)
        {
            var id = sp.Id;
            items.Add(Item((st.ActiveSpace == id ? "✓ " : "") + sp.Name, () => SwitchSpace(id)));
        }
        items.Add(new Separator());
        items.Add(Item("New space…", () => _ = NewSpaceAsync()));
        items.Add(Item("Edit spaces…", () => SettingsWindow.ShowPage("spaces")));
        return items;
    }

    /// <summary>Shows a space's tools on the bar ("" = all tools).</summary>
    public static void SwitchSpace(string id)
    {
        var st = AppHost.Settings;
        if (id != "" && st.Spaces.All(x => x.Id != id)) id = "";
        if (st.ActiveSpace == id) return;
        st.ActiveSpace = id;
        AppHost.SaveSettings();
        Toast.Show(st.CurrentSpace is { } sp ? $"Space: {sp.Name}" : "All tools", seconds: 2);
    }

    /// <summary>Asks for a name and makes a space holding the tools on the bar now; then switches to it.</summary>
    public async Task<BarSpace?> NewSpaceAsync()
    {
        var name = await Dialogs.PromptAsync(null, "New space", "Name the space. It starts with the tools on the bar now; right-click a tool to add it or take it out.", $"Space {AppHost.Settings.Spaces.Count + 1}", "Create");
        if (string.IsNullOrWhiteSpace(name)) return null;
        return CreateSpace(name);
    }

    public static BarSpace CreateSpace(string name, IEnumerable<string>? tools = null)
    {
        var st = AppHost.Settings;
        var sp = new BarSpace { Name = name.Trim(), Tools = (tools ?? st.EnabledSills.Where(st.IsKept)).Where(id => id != "calendar").ToList() };
        st.Spaces.Add(sp);
        st.ActiveSpace = sp.Id;
        AppHost.SaveSettings();
        return sp;
    }
}
