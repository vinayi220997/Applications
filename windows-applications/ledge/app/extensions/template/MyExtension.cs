using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Ledge.Sdk;

namespace MyName.MyTool;

public sealed class MyData
{
    public int Count { get; set; }
    public int Step { get; set; } = 1;
}

/// <summary>Ledge creates this class (named in extension.json "entry") and calls Start when the extension is turned on.</summary>
public sealed class MyExtension : ILedgeExtension
{
    IExtensionContext _ctx = null!;
    internal MyData Data = new();

    public void Start(IExtensionContext context)
    {
        _ctx = context;
        Data = _ctx.LoadData<MyData>("mytool");          // %AppData%\Ledge\extension-data\myname.mytool\tally.json
        _ctx.AddTool(new MyTool(this));                 // the tool listed in extension.json "tools"
        _ctx.AddSettingsPage(() =>                         // shown under Settings › Extensions › My tool settings
        {
            var step = new NumericUpDown { Minimum = 1, Maximum = 100, Value = Data.Step, FormatString = "0", Width = 140 };
            AutomationProperties.SetName(step, "My tool step");
            step.ValueChanged += (_, _) => { Data.Step = (int)(step.Value ?? 1); Save(); };
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = "Count up by", VerticalAlignment = VerticalAlignment.Center }, step } };
        });
    }

    public void Stop() => Save();

    internal void Save() { _ctx.SaveData("mytool", Data); _ctx.RefreshBar(); }
}

sealed class MyTool : ExtensionTool
{
    readonly MyExtension _x;
    public MyTool(MyExtension x) { _x = x; }
    public override string Id => "mytool";
    public override string Title => "My tool";
    public override string Icon => "Counter";
    public override string? BarText => _x.Data.Count.ToString();

    public override Control CreatePanel()
    {
        var count = new TextBlock { Text = _x.Data.Count.ToString(), FontSize = 40, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(count, "My tool count");
        Button B(string text, Action a)
        {
            var b = new Button { Content = text, MinWidth = 60, HorizontalContentAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(b, "My tool " + text);
            b.Click += (_, _) => { a(); _x.Save(); count.Text = _x.Data.Count.ToString(); };
            return b;
        }
        return new StackPanel
        {
            Spacing = 10, Width = 220,
            Children =
            {
                count,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center,
                    Children = { B("−", () => _x.Data.Count -= _x.Data.Step), B("+", () => _x.Data.Count += _x.Data.Step), B("Reset", () => _x.Data.Count = 0) } },
            },
        };
    }
}
