using Ledge.Core;

namespace Ledge.Tests;

/// <summary>2.9.0_UI1: the Launcher's "can't open" checks and reasons.</summary>
public class LaunchHealthTests : TempDirTest
{
    [Fact]
    public void ExistingFileAndFolder_AreFine()
    {
        File.WriteAllText(P("app.exe"), "x");
        Assert.Null(LaunchHealth.Check(LaunchItem.FromTarget(P("app.exe"))));
        Assert.Null(LaunchHealth.Check(new LaunchItem { Target = Dir, Kind = LaunchKind.Folder, Name = "d" }));
    }

    [Fact]
    public void UrlsToolsAndBareNames_AreNotChecked()
    {
        Assert.Null(LaunchHealth.Check(LaunchItem.FromTarget("https://example.com")));
        Assert.Null(LaunchHealth.Check(LaunchItem.ForTool("units", "Units")));
        Assert.Null(LaunchHealth.Check(new LaunchItem { Target = "notepad.exe", Kind = LaunchKind.App, Name = "Notepad" }));
        Assert.Null(LaunchHealth.Check(new LaunchItem { Target = "shell:AppsFolder\\Microsoft.WindowsCalculator", Kind = LaunchKind.App, Name = "Calc" }));
    }

    [Fact]
    public void MissingApp_InItsFolder_SaysUninstalledOrRenamed_AndFindsSimilar()
    {
        File.WriteAllText(P("Figma Setup.exe"), "x");
        File.WriteAllText(P("FigmaAgent.exe"), "x");
        File.WriteAllText(P("other.exe"), "x");
        var i = LaunchItem.FromTarget(P("Figma.exe"));
        var m = LaunchHealth.Check(i)!;
        Assert.Equal("Can't find Figma", m.Headline);
        Assert.Contains("uninstalled", m.Reason);
        Assert.Equal(P("Figma.exe"), m.LookedFor);
        Assert.Equal(2, m.Nearby.Count);
        Assert.DoesNotContain(P("other.exe"), m.Nearby);
    }

    [Fact]
    public void MissingFolderAround_And_InstallFolders()
    {
        var gone = LaunchItem.FromTarget(Path.Combine(Dir, "Moved", "report.pdf"));
        Assert.Contains("was moved, renamed or deleted", LaunchHealth.Check(gone)!.Reason);
        Assert.Contains("(Moved)", LaunchHealth.Check(gone)!.Reason);
        var app = LaunchItem.FromTarget("/opt/ledge-test-gone-" + Guid.NewGuid().ToString("N") + "/tool.exe");
        Assert.Contains("probably uninstalled", LaunchHealth.Check(app)!.Reason);
    }

    [Fact]
    public void Shortcut_And_Folder_Reasons()
    {
        Assert.Contains("shortcut", LaunchHealth.Check(LaunchItem.FromTarget(P("Zoom.lnk")))!.Reason);
        var f = new LaunchItem { Target = P("Photos"), Kind = LaunchKind.Folder, Name = "Photos" };
        Assert.Equal("The folder was moved, renamed or deleted.", LaunchHealth.Check(f)!.Reason);
    }

    [Fact]
    public void DriveNotConnected()
    {
        var oldDir = LaunchHealth.DirExists;
        try
        {
            LaunchHealth.DirExists = p => !p.StartsWith("/media/usb");
            var i = LaunchItem.FromTarget("/media/usb/notes.txt");
            // on Linux the root is "/", which exists; simulate a Windows drive with a fake root check instead
            LaunchHealth.DirExists = p => p != Path.GetPathRoot("/media/usb/notes.txt") && !p.StartsWith("/media");
            Assert.Contains("isn't connected", LaunchHealth.Check(i)!.Reason);
        }
        finally { LaunchHealth.DirExists = oldDir; }
    }

    [Fact]
    public void Error_ExplainsWhatWindowsSaid()
    {
        var m = LaunchHealth.Explain(new LaunchItem { Name = "Tool", Kind = LaunchKind.App, Target = "C:\\x\\tool.exe" }, "C:\\x\\tool.exe", "Access is denied.");
        Assert.Equal("Tool didn't open", m.Headline);
        Assert.Contains("Access is denied", m.Reason);
        Assert.Contains("Run as administrator", m.Reason);
    }

    [Fact]
    public void Relink_KeepsCustomName_ButUpdatesFileName()
    {
        var custom = new LaunchItem { Name = "My editor", Target = "/old/code.exe", Kind = LaunchKind.App };
        LaunchHealth.Relink(custom, "/new/Code Insiders.exe");
        Assert.Equal("My editor", custom.Name);
        Assert.Equal("/new/Code Insiders.exe", custom.Target);
        var plain = LaunchItem.FromTarget("/old/code.exe");
        LaunchHealth.Relink(plain, "/new/codium.exe");
        Assert.Equal("codium", plain.Name);
        var folder = new LaunchItem { Name = "Docs", Target = "/a/Docs", Kind = LaunchKind.Folder };
        Directory.CreateDirectory(P("Docs2"));
        LaunchHealth.Relink(folder, P("Docs2"));
        Assert.Equal(LaunchKind.Folder, folder.Kind);
    }
}
