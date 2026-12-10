using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

public sealed partial class SettingsWindow
{
    static readonly string[] PositionNames = { "Left", "Center", "Right" };
    static readonly string[] WidthNames = { "Hug width", "Fill width" };

    /// <summary>Position and width of the bar's two sections (Personalization › Bar content).</summary>
    Control SectionsCards()
    {
        var floating = S.Floating || S.Style == BarStyle.Floating;
        var note = floating ? "Not used while the bar floats: a floating bar is exactly as long as its buttons. Your choice comes back when the bar is docked" : null;
        var vertical = S.Edge is DockEdge.Left or DockEdge.Right;
        var names = vertical ? new[] { "Top", "Center", "Bottom" } : PositionNames;
        ComboBox Pick(string[] items, int i, Action<int> set, string automation)
        {
            var c = Choice(items, i, set);
            c.IsEnabled = !floating;
            Avalonia.Automation.AutomationProperties.SetName(c, automation);
            return c;
        }
        return U.Col(6,
            Card(MaterialIconKind.FormatAlignLeft, "Tools section position", note ?? "Where the tools (All tools, spaces and your tools) sit on the bar" + (vertical ? ". On a side bar Left is the top" : ""),
                Pick(names, (int)S.ToolsSection.Position, i => S.ToolsSection.Position = (SectionPosition)i, "Tools section position")),
            Card(MaterialIconKind.ArrowExpandHorizontal, "Tools section width", note ?? "Hug: as long as its buttons. Fill: takes the free room on the bar. With more tools than room the section scrolls",
                Pick(WidthNames, (int)S.ToolsSection.Width, i => S.ToolsSection.Width = (SectionWidth)i, "Tools section width")),
            Card(MaterialIconKind.FormatAlignRight, "Date and More section position", note ?? "Where the date, time and More (…) button sit",
                Pick(names, (int)S.InfoSection.Position, i => S.InfoSection.Position = (SectionPosition)i, "Date and More section position")),
            Card(MaterialIconKind.ArrowExpandHorizontal, "Date and More section width", note ?? "Hug or Fill, like the tools section. The two sections never overlap: when both sit on the same side they line up one after the other",
                Pick(WidthNames, (int)S.InfoSection.Width, i => S.InfoSection.Width = (SectionWidth)i, "Date and More section width")),
            Card(MaterialIconKind.Restore, "Reset sections", "Tools on the left, date and More on the right, both Hug",
                U.Btn("Reset", () =>
                {
                    S.ToolsSection = new() { Position = SectionPosition.Left };
                    S.InfoSection = new() { Position = SectionPosition.Right };
                    Apply();
                    Dispatcher.UIThread.Post(() => Navigate("personalization"));
                }).Also(b => b.IsEnabled = !floating)));
    }

    /// <summary>Spaces: make, rename, fill and remove sets of tools; pick the one the bar shows.</summary>
    Control SpacesPage()
    {
        var list = U.Col(8);
        var sills = (App.Bar?.Sills ?? Sill.CreateAll()).Where(x => x is not CalendarSill).ToList();
        void Render()
        {
            list.Children.Clear();
            var active = new List<string> { "All tools (no space)" };
            active.AddRange(S.Spaces.Select(x => x.Name));
            var activeIndex = S.CurrentSpace is { } cur ? S.Spaces.IndexOf(cur) + 1 : 0;
            var pick = Choice(active.ToArray(), activeIndex, i => S.ActiveSpace = i == 0 ? "" : S.Spaces[i - 1].Id);
            Avalonia.Automation.AutomationProperties.SetName(pick, "Active space");
            list.Children.Add(Card(MaterialIconKind.Layers, "Space on the bar", "The bar keeps only the space's tools (plus the date and any tool you're using). Switch with the spaces button on the bar or its right-click menu", pick));
            list.Children.Add(Card(MaterialIconKind.EyeOutline, "Show the spaces button", "The layers button after All tools, shown once a space exists",
                Switch(S.ShowSpacesButton, v => S.ShowSpacesButton = v)));
            var add = U.Btn("Add space", () =>
            {
                var sp = new BarSpace { Name = $"Space {S.Spaces.Count + 1}", Tools = S.EnabledSills.Where(id => S.PinnedSills.Contains(id) && id != "calendar").ToList() };
                S.Spaces.Add(sp);
                Apply();
                Render();
            }, MaterialIconKind.Plus, accent: true);
            Avalonia.Automation.AutomationProperties.SetName(add, "Add space");
            list.Children.Add(Card(MaterialIconKind.PlusBoxMultipleOutline, "New space", "Starts with the tools kept on the bar. Untick tools to take them out", add));
            if (S.Spaces.Count == 0) list.Children.Add(U.Caption("No spaces yet. A space is a set of tools for one kind of work, for example Writing or Meetings."));
            foreach (var sp in S.Spaces.ToList())
            {
                var space = sp;
                var name = new TextBox { Text = space.Name, MaxLength = 40, MinWidth = 180 };
                Avalonia.Automation.AutomationProperties.SetName(name, "Name of space " + space.Name);
                name.LostFocus += (_, _) => U.Safe(() =>
                {
                    var n = (name.Text ?? "").Trim();
                    if (n.Length == 0 || n == space.Name) { name.Text = space.Name; return; }
                    space.Name = n; Apply();
                });
                var del = U.IconButton(MaterialIconKind.DeleteOutline, "Delete space " + space.Name, () =>
                {
                    S.Spaces.Remove(space);
                    if (S.ActiveSpace == space.Id) S.ActiveSpace = "";
                    Apply(); Render();
                }, 16);
                var use = U.Btn(S.ActiveSpace == space.Id ? "On the bar" : "Use", () => { S.ActiveSpace = space.Id; Apply(); Render(); });
                use.IsEnabled = S.ActiveSpace != space.Id;
                Avalonia.Automation.AutomationProperties.SetName(use, "Use space " + space.Name);
                var tools = new WrapPanel { ItemSpacing = 6, LineSpacing = 4 };
                foreach (var sill in sills)
                {
                    var id = sill.Id;
                    var cb = new CheckBox { Content = sill.Title, IsChecked = space.Tools.Contains(id), MinWidth = 150 };
                    Avalonia.Automation.AutomationProperties.SetName(cb, $"{sill.Title} in {space.Name}");
                    cb.IsCheckedChanged += (_, _) => U.Safe(() =>
                    {
                        if (cb.IsChecked == true)
                        {
                            if (!space.Tools.Contains(id)) space.Tools.Add(id);
                            if (!S.EnabledSills.Contains(id)) Ui.BarWindow.SetToolEnabled(id, true);
                        }
                        else space.Tools.Remove(id);
                        Apply();
                    });
                    tools.Children.Add(cb);
                }
                var head = new DockPanel();
                var right = U.Row(6, use, del);
                DockPanel.SetDock(right, Avalonia.Controls.Dock.Right);
                head.Children.Add(right);
                head.Children.Add(U.Row(8, U.Icon(MaterialIconKind.Layers, 18), name));
                list.Children.Add(new Border { Classes = { "settingscard" }, Child = U.Col(8, head, tools) });
            }
        }
        Render();
        return U.Col(6, U.Caption("Spaces keep different sets of tools on the bar. The tools section scrolls when a space has more tools than fit (sideways on a horizontal bar, up and down on a side bar)."), list);
    }
}
