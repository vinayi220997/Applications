using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Files: zip, PDF, text
public sealed class FilesSill : Sill
{
    public override string Id => "files";
    public override string Title => "File tools";
    public override MaterialIconKind Icon => MaterialIconKind.FolderZipOutline;
    public static readonly List<string> Files = new();

    public override bool AcceptDrop(IReadOnlyList<string> files)
    {
        if (!files.Any(f => FileTools.IsZip(f) || FileTools.IsPdf(f) || FileTools.IsText(f) || Directory.Exists(f))) return false;
        Files.Clear();
        Files.AddRange(files);
        return true;
    }

    public override Control CreatePanel()
    {
        var list = U.Col(2);
        var actions = U.Col(8);
        var result = U.Col(4);
        var password = U.Input("Password");
        password.PasswordChar = '•';
        var pages = U.Input("Pages, e.g. 1-3, 5");

        void Done(IEnumerable<string> outputs)
        {
            result.Children.Clear();
            foreach (var o in outputs) result.Children.Add(U.Btn(Path.GetFileName(o.TrimEnd('\\', '/')), () => AppHost.Platform.ShowInFolder(o), MaterialIconKind.FolderOpenOutline));
            Toast.Show("Done. Saved next to the original.");
        }

        async Task Run(Func<IReadOnlyList<string>> op) { var files = Files.ToList(); Done(await Task.Run(op)); }

        void Render()
        {
            list.Children.Clear();
            actions.Children.Clear();
            if (Files.Count == 0) { list.Children.Add(U.Caption("Drag files onto the bar, or choose them. Zip: view, extract, create. PDF: merge, split, pick pages, add or remove a password. Text: change encoding or line endings.")); return; }
            foreach (var f in Files)
            {
                string info;
                try
                {
                    info = Directory.Exists(f) ? "folder"
                        : FileTools.IsZip(f) ? $"{FileTools.ListZip(f).Count} files inside"
                        : FileTools.IsPdf(f) ? $"{PdfTools.PageCount(f)} pages"
                        : FileTools.IsText(f) ? FileTools.DescribeText(f)
                        : Bytes.Format(new FileInfo(f).Length);
                }
                catch (Exception ex) { info = ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ? "password protected" : ex.Message; }
                list.Children.Add(U.Row(6, U.Icon(FileTools.IsPdf(f) ? MaterialIconKind.FilePdfBox : FileTools.IsZip(f) ? MaterialIconKind.FolderZip : MaterialIconKind.FileOutline, 16), U.Text(Path.GetFileName(f.TrimEnd('\\', '/'))), U.Caption(info)));
            }
            var pdfs = Files.Where(FileTools.IsPdf).ToList();
            var zips = Files.Where(FileTools.IsZip).ToList();
            var texts = Files.Where(FileTools.IsText).ToList();

            if (zips.Count == 1)
            {
                var entries = U.Col(0);
                foreach (var e in FileTools.ListZip(zips[0]).Take(50)) entries.Children.Add(U.Caption($"{e.Name}  ({Bytes.Format(e.Size)})"));
                actions.Children.Add(U.Card(U.Col(6, U.Text("Zip contents"), entries, U.BtnAsync("Extract here", () => Run(() => new[] { FileTools.ExtractZip(zips[0]) }), MaterialIconKind.PackageVariant, accent: true))));
            }
            actions.Children.Add(U.BtnAsync("Compress into .zip", () => Run(() => new[] { FileTools.CreateZip(Files.ToList()) }), MaterialIconKind.FolderZipOutline));
            if (pdfs.Count >= 2) actions.Children.Add(U.BtnAsync($"Merge {pdfs.Count} PDFs", () => Run(() => new[] { PdfTools.Merge(pdfs) }), MaterialIconKind.FileDocumentMultipleOutline, accent: true));
            if (pdfs.Count == 1)
            {
                var p = pdfs[0];
                actions.Children.Add(U.Card(U.Col(6, U.Text("PDF"),
                    U.Wrap(U.BtnAsync("Split into pages", () => Run(() => PdfTools.Split(p)), MaterialIconKind.FileDocumentMultiple)),
                    U.Row(6, pages, U.BtnAsync("Extract pages", () => Run(() => new[] { PdfTools.ExtractPages(p, pages.Text ?? "") }), MaterialIconKind.FileExport)),
                    U.Row(6, password,
                        U.BtnAsync("Protect", () => Run(() => new[] { PdfTools.Protect(p, password.Text ?? "") }), MaterialIconKind.Lock),
                        U.BtnAsync("Unlock", () => Run(() => new[] { PdfTools.Unlock(p, password.Text ?? "") }), MaterialIconKind.LockOpenVariant)))));
            }
            if (texts.Count > 0)
            {
                actions.Children.Add(U.Card(U.Col(6, U.Text("Text files"), U.Wrap(
                    U.BtnAsync("To UTF-8", () => Run(() => texts.Select(t => FileTools.ConvertText(t, new System.Text.UTF8Encoding(false), null)).ToList())),
                    U.BtnAsync("To UTF-16", () => Run(() => texts.Select(t => FileTools.ConvertText(t, System.Text.Encoding.Unicode, null)).ToList())),
                    U.BtnAsync("Windows line endings (CRLF)", () => Run(() => texts.Select(t => FileTools.ConvertText(t, null, LineEnding.CRLF)).ToList())),
                    U.BtnAsync("Unix line endings (LF)", () => Run(() => texts.Select(t => FileTools.ConvertText(t, null, LineEnding.LF)).ToList()))))));
            }
        }
        Render();
        return U.Col(8,
            U.Row(8,
                U.BtnAsync("Choose files…", async () => { var p = await ToolHooks.PickFiles(); if (p.Count > 0) { Files.Clear(); Files.AddRange(p); Render(); } }, MaterialIconKind.FileMultipleOutline),
                U.Btn("Clear", () => { Files.Clear(); result.Children.Clear(); Render(); })),
            list, actions, result,
            U.Caption("Results go next to the originals with a suffix. Nothing is overwritten."));
    }
}
