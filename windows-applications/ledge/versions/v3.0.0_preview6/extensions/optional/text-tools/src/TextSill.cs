using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Text tools + AI
public sealed class TextSill : Sill
{
    public override string Id => "text";
    public override string Title => "Text tools";
    public override MaterialIconKind Icon => MaterialIconKind.FormatLetterCase;

    public override Control CreatePanel()
    {
        var (input, output, footer) = TextWorkbench.Create("Text to change (copied text is filled in)");
        var stats = U.Caption("");
        void Count() { var s = TextTools.Count(input.Text ?? ""); stats.Text = $"{s.Words} words · {s.Characters} characters ({s.CharactersNoSpaces} without spaces) · {s.Lines} lines · ~{Math.Ceiling(s.ReadingTime.TotalMinutes)} min read"; }
        input.TextChanged += (_, _) => Count();
        Count();
        var actions = U.Wrap(TextTools.Actions.Select(a => (Control)TextWorkbench.Action(a, input, output, t => TextTools.Apply(a, t))).ToArray());

        var aiCombo = U.Combo(AiClient.Prompts.Keys);
        var custom = U.Input("Or your own instruction, e.g. \"Make it shorter\"");
        var hasKey = AppHost.AiWritingReady;
        var ai = U.BtnAsync("Run AI", async () =>
        {
            var instruction = string.IsNullOrWhiteSpace(custom.Text) ? AiClient.Prompts[(string)aiCombo.SelectedItem!] : custom.Text! + " Reply with the resulting text only.";
            output.Text = "Working…";
            try { output.Text = await AppHost.AiWriteAsync(instruction, input.Text ?? ""); }
            catch { output.Text = ""; throw; }
        }, MaterialIconKind.CreationOutline, accent: true);
        var aiSection = U.Col(6, U.Caption("AI: " + AppHost.AiWritingLabel + " (choose in Settings › AI Models)"), U.Row(8, aiCombo, ai), custom);
        if (!hasKey) aiSection.Children.Add(U.Caption("No AI writing model chosen yet. Text is only sent to the model you choose (a cloud API, or Ollama / LM Studio on this PC), when you press Run AI."));
        return U.Col(8, input, stats, actions, U.Separator(), aiSection, output, footer);
    }
}
