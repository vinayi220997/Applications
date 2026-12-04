using System.IO.Compression;
using System.Text;
using Ledge.Core;

namespace Ledge.Tests;

public class FileToolsTests : TempDirTest
{
    string MakeZip(string name, params (string entry, string content)[] items)
    {
        var path = P(name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (e, c) in items)
        {
            using var w = new StreamWriter(zip.CreateEntry(e).Open());
            w.Write(c);
        }
        return path;
    }

    [Theory]
    [InlineData("a.txt", true)] [InlineData("A.MD", true)] [InlineData("a.png", false)] [InlineData("noext", false)]
    public void IsText(string n, bool e) => Assert.Equal(e, FileTools.IsText(n));

    [Theory]
    [InlineData("a.zip", true)] [InlineData("a.ZIP", true)] [InlineData("a.zipx", false)]
    public void IsZip(string n, bool e) => Assert.Equal(e, FileTools.IsZip(n));

    [Theory]
    [InlineData("a.pdf", true)] [InlineData("a.PDF", true)] [InlineData("a.txt", false)]
    public void IsPdf(string n, bool e) => Assert.Equal(e, FileTools.IsPdf(n));

    [Fact] public void ListZip_ReturnsFilesWithSizes()
    {
        var z = MakeZip("a.zip", ("one.txt", "hello"), ("sub/two.txt", "world!!"));
        var list = FileTools.ListZip(z);
        Assert.Equal(2, list.Count);
        Assert.Equal(5, list.First(e => e.Name == "one.txt").Size);
        Assert.Contains(list, e => e.Name == "sub/two.txt" && e.Size == 7);
    }

    [Fact] public void ListZip_SkipsDirectoryEntries()
    {
        var path = P("d.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) { zip.CreateEntry("dir/"); zip.CreateEntry("dir/f.txt"); }
        Assert.Single(FileTools.ListZip(path));
    }

    [Fact] public void ExtractZip_CreatesFolderNextToZip()
    {
        var z = MakeZip("pack.zip", ("one.txt", "hello"), ("sub/two.txt", "x"));
        var dest = FileTools.ExtractZip(z);
        Assert.Equal(P("pack"), dest);
        Assert.Equal("hello", File.ReadAllText(Path.Combine(dest, "one.txt")));
        Assert.True(File.Exists(Path.Combine(dest, "sub", "two.txt")));
    }

    [Fact] public void ExtractZip_ExistingFolder_UsesCounter()
    {
        var z = MakeZip("pack.zip", ("one.txt", "hello"));
        var d1 = FileTools.ExtractZip(z);
        var d2 = FileTools.ExtractZip(z);
        var d3 = FileTools.ExtractZip(z);
        Assert.Equal(P("pack"), d1);
        Assert.Equal(P("pack") + " (2)", d2);
        Assert.Equal(P("pack") + " (3)", d3);
    }

    [Fact] public void ExtractZip_ExistingFileWithSameName_UsesCounter()
    {
        var z = MakeZip("pack.zip", ("one.txt", "hello"));
        File.WriteAllText(P("pack"), "i am a file");
        Assert.Equal(P("pack") + " (2)", FileTools.ExtractZip(z));
    }

    [Fact] public void ExtractZip_ZipSlip_Rejected()
    {
        var z = MakeZip("evil.zip", ("../evil.txt", "bad"));
        Assert.Throws<InvalidDataException>(() => FileTools.ExtractZip(z));
        Assert.False(File.Exists(P("evil.txt")));
    }

    [Fact] public void ExtractZip_ZipSlipNested_Rejected()
    {
        var z = MakeZip("evil2.zip", ("ok/../../evil.txt", "bad"));
        Assert.Throws<InvalidDataException>(() => FileTools.ExtractZip(z));
        Assert.False(File.Exists(P("evil.txt")));
    }

    [Fact] public void ExtractZip_EntryNamedLikeSiblingPrefix_Rejected()
    {
        // "../evil2/x" resolves to a sibling whose name starts with the dest name
        var z = MakeZip("evil3.zip", ("../evil3x/x.txt", "bad"));
        Assert.Throws<InvalidDataException>(() => FileTools.ExtractZip(z));
    }

    [Fact] public void CreateZip_SingleFile()
    {
        File.WriteAllText(P("note.txt"), "hi");
        var z = FileTools.CreateZip(new[] { P("note.txt") });
        Assert.Equal(P("note.zip"), z);
        Assert.Equal("note.txt", Assert.Single(FileTools.ListZip(z)).Name);
    }

    [Fact] public void CreateZip_MultipleFiles_NamedArchive()
    {
        File.WriteAllText(P("a.txt"), "1");
        File.WriteAllText(P("b.txt"), "2");
        var z = FileTools.CreateZip(new[] { P("a.txt"), P("b.txt") });
        Assert.Equal(P("Archive.zip"), z);
        Assert.Equal(new[] { "a.txt", "b.txt" }, FileTools.ListZip(z).Select(e => e.Name).OrderBy(x => x));
    }

    [Fact] public void CreateZip_Folder_KeepsFolderNameAsRoot()
    {
        Directory.CreateDirectory(P("docs/inner"));
        File.WriteAllText(P("docs/a.txt"), "1");
        File.WriteAllText(P("docs/inner/b.txt"), "2");
        var z = FileTools.CreateZip(new[] { P("docs") });
        Assert.Equal(P("docs.zip"), z);
        Assert.Equal(new[] { "docs/a.txt", "docs/inner/b.txt" }, FileTools.ListZip(z).Select(e => e.Name).OrderBy(x => x));
    }

    [Fact] public void CreateZip_FolderWithTrailingSlash()
    {
        Directory.CreateDirectory(P("docs"));
        File.WriteAllText(P("docs/a.txt"), "1");
        var z = FileTools.CreateZip(new[] { P("docs") + "/" });
        Assert.Equal("docs/a.txt", Assert.Single(FileTools.ListZip(z)).Name);
    }

    [Fact] public void CreateZip_DoesNotOverwrite()
    {
        File.WriteAllText(P("note.txt"), "hi");
        var z1 = FileTools.CreateZip(new[] { P("note.txt") });
        var z2 = FileTools.CreateZip(new[] { P("note.txt") });
        Assert.NotEqual(z1, z2);
        Assert.True(File.Exists(z1) && File.Exists(z2));
    }

    [Fact] public void CreateZip_Empty_Throws() => Assert.Throws<ArgumentException>(() => FileTools.CreateZip(Array.Empty<string>()));

    [Fact] public void CreateZip_ThenExtract_RoundTrips()
    {
        Directory.CreateDirectory(P("src"));
        File.WriteAllText(P("src/a.txt"), "content");
        var z = FileTools.CreateZip(new[] { P("src") });
        Directory.Move(P("src"), P("src_old"));
        var dest = FileTools.ExtractZip(z);
        Assert.Equal("content", File.ReadAllText(Path.Combine(dest, "src", "a.txt")));
    }

    [Fact] public void DetectEncoding_Utf8Bom()
    {
        var e = FileTools.DetectEncoding(new byte[] { 0xEF, 0xBB, 0xBF, 0x41 });
        Assert.IsType<UTF8Encoding>(e);
        Assert.True(e.GetPreamble().Length > 0);
    }

    [Fact] public void DetectEncoding_Utf16LE() => Assert.Equal(Encoding.Unicode, FileTools.DetectEncoding(new byte[] { 0xFF, 0xFE, 0x41, 0 }));
    [Fact] public void DetectEncoding_Utf16BE() => Assert.Equal(Encoding.BigEndianUnicode, FileTools.DetectEncoding(new byte[] { 0xFE, 0xFF, 0, 0x41 }));

    [Fact] public void DetectEncoding_PlainAscii_Utf8NoBom()
    {
        var e = FileTools.DetectEncoding(Encoding.ASCII.GetBytes("hello"));
        Assert.IsType<UTF8Encoding>(e);
        Assert.Empty(e.GetPreamble());
    }

    [Fact] public void DetectEncoding_ValidUtf8Multibyte() =>
        Assert.Empty(FileTools.DetectEncoding(Encoding.UTF8.GetBytes("héllo €")).GetPreamble());

    [Fact] public void DetectEncoding_InvalidUtf8_Latin1() =>
        Assert.Equal(Encoding.Latin1, FileTools.DetectEncoding(new byte[] { 0x63, 0x61, 0x66, 0xE9 }));

    [Fact] public void DetectEncoding_Empty_Utf8() => Assert.IsType<UTF8Encoding>(FileTools.DetectEncoding(Array.Empty<byte>()));

    [Theory]
    [InlineData("a\r\nb", "UTF-8, CRLF (Windows)")]
    [InlineData("a\nb", "UTF-8, LF (Unix)")]
    [InlineData("a\r\nb\nc", "UTF-8, mixed line endings")]
    [InlineData("abc", "UTF-8, single line")]
    public void DescribeText_LineEndings(string content, string expected)
    {
        File.WriteAllBytes(P("t.txt"), Encoding.UTF8.GetBytes(content));
        Assert.Equal(expected, FileTools.DescribeText(P("t.txt")));
    }

    [Fact] public void DescribeText_Bom()
    {
        File.WriteAllBytes(P("t.txt"), new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("a\n")).ToArray());
        Assert.Equal("UTF-8 with BOM, LF (Unix)", FileTools.DescribeText(P("t.txt")));
    }

    [Fact] public void DescribeText_Utf16()
    {
        File.WriteAllBytes(P("t.txt"), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("a\r\n")).ToArray());
        Assert.Equal("UTF-16 LE, CRLF (Windows)", FileTools.DescribeText(P("t.txt")));
    }

    [Fact] public void DescribeText_Latin1()
    {
        File.WriteAllBytes(P("t.txt"), new byte[] { 0x63, 0xE9 });
        Assert.StartsWith("ANSI/Latin-1", FileTools.DescribeText(P("t.txt")));
    }

    [Fact] public void ConvertText_ToUtf16_HasBomAndSuffix()
    {
        File.WriteAllText(P("t.txt"), "héllo");
        var o = FileTools.ConvertText(P("t.txt"), Encoding.Unicode, null);
        Assert.Equal(P("t_utf16.txt"), o);
        var bytes = File.ReadAllBytes(o);
        Assert.Equal(0xFF, bytes[0]);
        Assert.Equal(0xFE, bytes[1]);
        Assert.Equal("héllo", Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2));
    }

    [Fact] public void ConvertText_ToCrlf()
    {
        File.WriteAllText(P("t.txt"), "a\nb\r\nc");
        var o = FileTools.ConvertText(P("t.txt"), null, LineEnding.CRLF);
        Assert.Equal(P("t_crlf.txt"), o);
        Assert.Equal("a\r\nb\r\nc", File.ReadAllText(o));
    }

    [Fact] public void ConvertText_ToLf()
    {
        File.WriteAllText(P("t.txt"), "a\r\nb\r\nc");
        var o = FileTools.ConvertText(P("t.txt"), null, LineEnding.LF);
        Assert.Equal(P("t_lf.txt"), o);
        Assert.Equal("a\nb\nc", File.ReadAllText(o));
    }

    [Fact] public void ConvertText_Utf8AndLf_CombinedSuffix()
    {
        File.WriteAllText(P("t.txt"), "a\r\nb");
        var o = FileTools.ConvertText(P("t.txt"), new UTF8Encoding(false), LineEnding.LF);
        Assert.Equal(P("t_utf8_lf.txt"), o);
    }

    [Fact] public void ConvertText_Utf16Crlf_CombinedSuffix()
    {
        File.WriteAllText(P("t.txt"), "a\nb");
        Assert.Equal(P("t_utf16_crlf.txt"), FileTools.ConvertText(P("t.txt"), Encoding.Unicode, LineEnding.CRLF));
    }

    [Fact] public void ConvertText_Utf8WithBom_WritesBomOnce()
    {
        File.WriteAllText(P("t.txt"), "abc");
        var o = FileTools.ConvertText(P("t.txt"), new UTF8Encoding(true), null);
        var b = File.ReadAllBytes(o);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0x62, 0x63 }, b);
    }

    [Fact] public void ConvertText_Latin1Source_ToUtf8()
    {
        File.WriteAllBytes(P("t.txt"), new byte[] { 0x63, 0x61, 0x66, 0xE9 });
        var o = FileTools.ConvertText(P("t.txt"), new UTF8Encoding(false), null);
        Assert.Equal("café", File.ReadAllText(o));
    }

    [Fact] public void ConvertText_Utf16Source_StripsBomFromText()
    {
        File.WriteAllBytes(P("t.txt"), Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("hi")).ToArray());
        var o = FileTools.ConvertText(P("t.txt"), new UTF8Encoding(false), null);
        Assert.Equal(new byte[] { 0x68, 0x69 }, File.ReadAllBytes(o));
    }

    [Fact] public void ConvertText_NeverOverwrites()
    {
        File.WriteAllText(P("t.txt"), "a\nb");
        var o1 = FileTools.ConvertText(P("t.txt"), null, LineEnding.CRLF);
        var o2 = FileTools.ConvertText(P("t.txt"), null, LineEnding.CRLF);
        Assert.NotEqual(o1, o2);
        Assert.Equal(P("t_crlf_2.txt"), o2);
        Assert.Equal("a\nb", File.ReadAllText(P("t.txt")));
    }

    [Fact] public void ConvertText_NoOptions_UsesConvertedSuffix()
    {
        File.WriteAllText(P("t.txt"), "a");
        Assert.Equal(P("t_converted.txt"), FileTools.ConvertText(P("t.txt"), null, null));
    }
}
