using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Ledge.Sdk;

namespace Sample.Tally;

public sealed class TallyData
{
    public int Count { get; set; }
    public int Step { get; set; } = 1;
}

/// <summary>Ledge creates this class (named in extension.json "entry") and calls Start when the extension is turned on.</summary>
public sealed class TallyExtension : ILedgeExtension
{
    IExtensionContext _ctx = null!;
    internal TallyData Data = new();

    public void Start(IExtensionContext context)
    {
        _ctx = context;
        Data = _ctx.LoadData<TallyData>("tally");          // %AppData%\Ledge\extension-data\sample.tally\tally.json
        _ctx.AddTool(new TallyTool(this));                 // the tool listed in extension.json "tools"
        _ctx.AddSettingsPage(() =>                         // shown under Settings › Extensions › Tally counter settings
        {
            var step = new NumericUpDown { Minimum = 1, Maximum = 100, Value = Data.Step, FormatString = "0", Width = 140 };
            AutomationProperties.SetName(step, "Tally step");
            step.ValueChanged += (_, _) => { Data.Step = (int)(step.Value ?? 1); Save(); };
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = "Count up by", VerticalAlignment = VerticalAlignment.Center }, step } };
        });
    }

    public void Stop() => Save();

    internal void Save() { _ctx.SaveData("tally", Data); _ctx.RefreshBar(); }
}

sealed class TallyTool : ExtensionTool
{
    readonly TallyExtension _x;
    public TallyTool(TallyExtension x) { _x = x; }
    public override string Id => "tally";
    public override string Title => "Tally";
    public override string Icon => "Counter";
    public override string? BarText => _x.Data.Count.ToString();

    public override Control CreatePanel()
    {
        var count = new TextBlock { Text = _x.Data.Count.ToString(), FontSize = 40, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(count, "Tally count");
        Button B(string text, Action a)
        {
            var b = new Button { Content = text, MinWidth = 60, HorizontalContentAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(b, "Tally " + text);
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
