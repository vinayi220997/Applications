using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Custom commands
public sealed class CommandsSill : Sill
{
    public override string Id => "commands";
    public override string Title => "My commands";
    public override MaterialIconKind Icon => MaterialIconKind.LightningBoltOutline;

    public static void Run(CustomCommand c)
    {
        switch (c.Kind)
        {
            case CommandKind.KeyboardShortcut:
                if (KeyChord.Parse(c.Value) is { } k) AppHost.Platform.SendKeysToLastApp(k);
                break;
            case CommandKind.PowerShell:
                var shell = OperatingSystem.IsWindows() ? (File.Exists(Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\PowerShell\7\pwsh.exe")) ? "pwsh.exe" : "powershell.exe") : "pwsh";
                var psi = new System.Diagnostics.ProcessStartInfo(shell) { UseShellExecute = false, CreateNoWindow = true };
                foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command", c.Value }) psi.ArgumentList.Add(a);
                System.Diagnostics.Process.Start(psi);
                Toast.Show($"Ran \"{c.Name}\"");
                break;
            case CommandKind.OpenTarget:
                AppHost.Platform.Open(c.Value);
                break;
        }
    }

    public override Control CreatePanel()
    {
        var list = U.Col(4);
        var name = U.Input("Name, e.g. New tab");
        var kind = U.Combo(new[] { "Keyboard shortcut", "PowerShell", "Open file or link" });
        var value = U.Input("Ctrl+T  ·  Get-Date | Set-Clipboard  ·  C:\\path or https://…");
        var only = U.Input("Only for app (optional), e.g. chrome.exe");

        void Render()
        {
            list.Children.Clear();
            var visible = AppHost.Commands.VisibleFor(AppHost.Platform.LastForegroundProcess).ToList();
            foreach (var c in AppHost.Commands.Commands)
            {
                var row = new DockPanel();
                var x = U.IconButton(MaterialIconKind.Close, "Delete", () => { AppHost.Commands.Remove(c); Render(); }, 16);
                DockPanel.SetDock(x, Avalonia.Controls.Dock.Right);
                row.Children.Add(x);
                var run = U.Btn(c.Name, () => { App.Bar?.OpenFlyout?.Hide(); Run(c); }, c.Kind switch { CommandKind.PowerShell => MaterialIconKind.Powershell, CommandKind.OpenTarget => MaterialIconKind.OpenInNew, _ => MaterialIconKind.KeyboardOutline });
                run.IsEnabled = visible.Contains(c);
                ToolTip.SetTip(run, c.Value + (string.IsNullOrEmpty(c.OnlyForProcess) ? "" : $" (only in {c.OnlyForProcess})"));
                row.Children.Add(run);
                list.Children.Add(row);
            }
            if (AppHost.Commands.Commands.Count == 0) list.Children.Add(U.Caption("Add buttons that press a shortcut in the app you were using, run a PowerShell command, or open something."));
        }
        Render();
        var add = U.Btn("Add command", () =>
        {
            AppHost.Commands.Add(new CustomCommand
            {
                Name = name.Text?.Trim() ?? "",
                Value = value.Text?.Trim() ?? "",
                Kind = kind.SelectedIndex switch { 1 => CommandKind.PowerShell, 2 => CommandKind.OpenTarget, _ => CommandKind.KeyboardShortcut },
                OnlyForProcess = string.IsNullOrWhiteSpace(only.Text) ? null : only.Text.Trim(),
            });
            name.Text = value.Text = only.Text = "";
            Render();
        }, MaterialIconKind.Plus, accent: true);
        return U.Col(8, list, U.Separator(), U.Caption("New command"), name, kind, value, only, add);
    }
}
