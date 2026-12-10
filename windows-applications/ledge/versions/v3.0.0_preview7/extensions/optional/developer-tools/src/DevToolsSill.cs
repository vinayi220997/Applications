using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Developer tools
public sealed class DevToolsSill : Sill
{
    public override string Id => "devtools";
    public override string Title => "Developer tools";
    public override MaterialIconKind Icon => MaterialIconKind.CodeBraces;

    public override Control CreatePanel()
    {
        var (input, output, footer) = TextWorkbench.Create("Paste JSON, XML, Base64, escaped text…");
        var indent = U.Combo(new[] { "2 spaces", "4 spaces", "Tab", "Minified" }, "2 spaces");
        Indent Ind() => (string?)indent.SelectedItem switch { "4 spaces" => Indent.FourSpaces, "Tab" => Indent.Tab, "Minified" => Indent.Minified, _ => Indent.TwoSpaces };
        var hash = U.Combo(new[] { "SHA256", "SHA1", "MD5", "SHA512" }, "SHA256");
        var detected = U.Caption("");
        void Detect()
        {
            var t = input.Text ?? "";
            var kinds = new List<string>();
            if (DevTools.IsJson(t)) kinds.Add("JSON");
            if (DevTools.IsXml(t)) kinds.Add("XML");
            if (DevTools.IsBase64(t)) kinds.Add("Base64");
            if (DevTools.HasEscapes(t)) kinds.Add("escaped text");
            detected.Text = kinds.Count > 0 ? "Looks like: " + string.Join(", ", kinds) : "";
        }
        input.TextChanged += (_, _) => Detect();
        TextBox i = input, o = output;
        return U.Col(8,
            input, detected,
            U.Row(8, U.Text("Indent"), indent),
            U.Caption("JSON"),
            U.Wrap(TextWorkbench.Action("Format", i, o, t => DevTools.FormatJson(t, Ind())), TextWorkbench.Action("Sort keys", i, o, t => DevTools.SortJson(t, Ind())), TextWorkbench.Action("To YAML", i, o, DevTools.JsonToYaml)),
            U.Caption("XML"),
            U.Wrap(TextWorkbench.Action("Format XML", i, o, t => DevTools.FormatXml(t, Ind()))),
            U.Caption("Encode / decode"),
            U.Wrap(
                TextWorkbench.Action("Base64 encode", i, o, DevTools.Base64Encode), TextWorkbench.Action("Base64 decode", i, o, DevTools.Base64Decode),
                TextWorkbench.Action("Unescape", i, o, DevTools.Unescape), TextWorkbench.Action("Escape", i, o, DevTools.Escape),
                TextWorkbench.Action("URL encode", i, o, DevTools.UrlEncode), TextWorkbench.Action("URL decode", i, o, DevTools.UrlDecode),
                TextWorkbench.Action("HTML encode", i, o, DevTools.HtmlEncode), TextWorkbench.Action("HTML decode", i, o, DevTools.HtmlDecode)),
            U.Caption("Generate"),
            U.Wrap(U.Row(4, hash, TextWorkbench.Action("Hash", i, o, t => DevTools.Hash(t, (string)hash.SelectedItem!))),
                U.Btn("New GUID", () => o.Text = DevTools.NewGuid()), TextWorkbench.Action("Unix time ⇄ date", i, o, DevTools.Timestamp)),
            output, footer);
    }
}
