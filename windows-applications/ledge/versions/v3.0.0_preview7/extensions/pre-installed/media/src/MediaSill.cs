using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ledge.App.Platform;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Media
public sealed class MediaSill : Sill
{
    public override string Id => "media";
    public override string Title => "Now playing";
    public override MaterialIconKind Icon => MaterialIconKind.MusicNoteOutline;
    public override bool IsRelevant => AppHost.Media != null;
    public override bool IsLive => AppHost.Media?.IsPlaying == true;
    public override string? BarText => AppHost.Settings.ShowMediaTitle && AppHost.Media is { } m ? Trim(m.Title + (m.Artist.Length > 0 ? " · " + m.Artist : ""), 32) : null;

    static string Trim(string s, int n) => s.Length > n ? s[..(n - 1)] + "…" : s;

    public override Control CreateInline(bool vertical)
    {
        var play = U.IconButton(MaterialIconKind.Play, "Play / pause", () => _ = AppHost.Platform.MediaAsync(MediaAction.PlayPause));
        var panel = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        var cover = new Image { Width = 26, Height = 26, Margin = new Thickness(2, 0), VerticalAlignment = VerticalAlignment.Center };
        var coverHost = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = cover, VerticalAlignment = VerticalAlignment.Center };
        byte[]? shownCover = null;
        panel.Children.Add(coverHost);
        panel.Children.Add(U.IconButton(MaterialIconKind.SkipPrevious, "Previous", () => _ = AppHost.Platform.MediaAsync(MediaAction.Previous)));
        panel.Children.Add(play);
        panel.Children.Add(U.IconButton(MaterialIconKind.SkipNext, "Next", () => _ = AppHost.Platform.MediaAsync(MediaAction.Next)));
        foreach (var b in panel.Children.OfType<Button>()) b.Classes.Add("bar");
        return U.Live(panel, () =>
        {
            ((Material.Icons.Avalonia.MaterialIcon)play.Content!).Kind = AppHost.Media?.IsPlaying == true ? MaterialIconKind.Pause : MaterialIconKind.Play;
            var t = AppHost.Media?.Thumbnail;
            if (!ReferenceEquals(t, shownCover)) { shownCover = t; cover.Source = U.Image(t); }
            coverHost.IsVisible = cover.Source != null && AppHost.Settings.ShowMediaTitle;
        });
    }

    public override Control CreatePanel()
    {
        var art = new Image { Width = 200, Height = 200, HorizontalAlignment = HorizontalAlignment.Center };
        var title = U.Title("");
        var artist = U.Caption("");
        var app = U.Caption("");
        var play = U.IconButton(MaterialIconKind.PlayCircleOutline, "Play / pause", () => _ = AppHost.Platform.MediaAsync(MediaAction.PlayPause), 36);
        byte[]? shown = null;
        void Refresh()
        {
            var m = AppHost.Media;
            title.Text = m?.Title ?? "Nothing is playing";
            artist.Text = m?.Artist ?? "Start music or a video in any app that supports Windows media controls.";
            app.Text = m == null ? "" : "From " + m.AppId;
            ((Material.Icons.Avalonia.MaterialIcon)play.Content!).Kind = m?.IsPlaying == true ? MaterialIconKind.PauseCircleOutline : MaterialIconKind.PlayCircleOutline;
            if (!ReferenceEquals(shown, m?.Thumbnail)) { shown = m?.Thumbnail; art.Source = U.Image(shown); }
            art.IsVisible = art.Source != null;
        }
        Refresh();
        var controls = U.Row(8,
            U.IconButton(MaterialIconKind.SkipPreviousCircleOutline, "Previous", () => _ = AppHost.Platform.MediaAsync(MediaAction.Previous), 36),
            play,
            U.IconButton(MaterialIconKind.SkipNextCircleOutline, "Next", () => _ = AppHost.Platform.MediaAsync(MediaAction.Next), 36));
        controls.HorizontalAlignment = HorizontalAlignment.Center;
        return U.Live(U.Col(8, art, title, artist, app, controls), Refresh);
    }
}
