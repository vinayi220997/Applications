using Avalonia.Controls;
using Avalonia.Layout;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

/// <summary>3.0 (I1/P9): Settings › Keyboard shortcuts: every global shortcut of Ledge and its tools in one list, with clashes.</summary>
public sealed partial class SettingsWindow
{
    /// <summary>(name, shortcut, owner page, owner name) for every global shortcut that is set now.</summary>
    public static List<(string Name, string Hotkey, string Page, string Owner)> AllShortcuts()
    {
        var list = new List<(string, string, string, string)>
        {
            ("Show or hide the bar", S.ToggleHotkey, "general", "General"),
            ("Open Clipboard history", S.ClipboardHotkey, "general", "General"),
        };
        if (S.KeyboardNavigation)
            list.Add(("Open the tool at a place on the bar", "Win+Ctrl+1 … 9", "general", "General"));
        if (CopyDeckService.DeckOn)
            foreach (var (_, name, hk, _) in CopyDeckService.Shortcuts()) list.Add((name, hk, "deck", "Copy Deck"));
        return list.Where(x => !string.IsNullOrWhiteSpace(x.Item2)).ToList();
    }

    Control ShortcutsPage()
    {
        var all = AllShortcuts();
        var dups = HotkeyConflicts.Duplicates(all.Where(x => !x.Hotkey.Contains('…')).Select(x => (x.Name, x.Hotkey))).ToList();
        var col = U.Col(6, U.Caption("Every shortcut that works anywhere in Windows while Ledge runs. Change one on the page it belongs to."));
        if (dups.Count > 0)
            col.Children.Add(U.Text("Clashes: " + string.Join("; ", dups.Select(d => $"{d.Hotkey} is set for both “{d.A}” and “{d.B}”"))).Also(t => t.Res(TextBlock.ForegroundProperty, "LedgeDanger")));
        foreach (var group in all.GroupBy(x => x.Owner))
        {
            col.Children.Add(Header(group.Key));
            foreach (var (name, hk, page, _) in group)
            {
                var clash = dups.Any(d => d.A == name || d.B == name);
                var common = hk.Contains('…') ? null : HotkeyConflicts.CommonUse(hk);
                var desc = clash ? "Clashes with another Ledge shortcut" : common != null ? "Also used by other apps for " + common : "";
                var keyText = new TextBlock { Text = HotkeyConflicts.Normalize(hk) is { Length: > 0 } n ? n : hk, FontWeight = Avalonia.Media.FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                var target = page;
                var change = U.Btn("Change", () => Navigate(target));
                Avalonia.Automation.AutomationProperties.SetName(change, "Change shortcut " + name);
                col.Children.Add(Card(clash || common != null ? MaterialIconKind.AlertOutline : MaterialIconKind.KeyboardOutline, name, desc, U.Row(12, keyText, change)));
            }
        }
        return col;
    }
}
