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

// =========================================================================== Teams meeting
public sealed class MeetingSill : Sill
{
    public override string Id => "meeting";
    public override string Title => "Teams meeting";
    public override MaterialIconKind Icon => MaterialIconKind.AccountGroupOutline;
    public override bool IsRelevant => AppHost.Teams.State.IsInMeeting;
    public override bool IsLive => AppHost.Teams.State.IsInMeeting;
    public override string? BarText => AppHost.Teams.State.IsInMeeting ? (AppHost.Teams.State.IsMuted ? "Muted" : "Live") : null;

    static void Send(string action, object? p = null) => _ = SendAsync(action, p);

    static async Task SendAsync(string action, object? p)
    {
        if (!await AppHost.Teams.SendAsync(action, p))
        {
            // Not paired or Teams' API is off: fall back to Teams' own keyboard shortcuts.
            var chord = action switch
            {
                "toggle-mute" => "Ctrl+Shift+M", "toggle-video" => "Ctrl+Shift+O", "toggle-hand" => "Ctrl+Shift+K", "leave-call" => "Ctrl+Shift+H", _ => null,
            };
            if (chord != null && KeyChord.Parse(chord) is { } k) AppHost.Platform.SendKeysToLastApp(k);
            else Toast.Show("Teams isn't connected. See the setup steps in the Teams panel.", true);
        }
    }

    public override Control CreateInline(bool vertical)
    {
        var mute = U.IconButton(MaterialIconKind.Microphone, "Mute / unmute", () => Send("toggle-mute"));
        var leave = U.IconButton(MaterialIconKind.PhoneHangup, "Leave meeting", () => Send("leave-call"));
        mute.Classes.Add("bar"); leave.Classes.Add("bar");
        leave.Foreground = Brushes.IndianRed;
        var p = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };
        p.Children.Add(mute); p.Children.Add(leave);
        return U.Live(p, () =>
        {
            var s = AppHost.Teams.State;
            ((Material.Icons.Avalonia.MaterialIcon)mute.Content!).Kind = s.IsMuted ? MaterialIconKind.MicrophoneOff : MaterialIconKind.Microphone;
            mute.IsVisible = s.IsInMeeting && s.CanToggleMute;
            leave.IsVisible = s.IsInMeeting && s.CanLeave;
        });
    }

    public override Control CreatePanel()
    {
        var status = U.Text("");
        var buttons = U.Wrap(
            U.Btn("Mute / unmute", () => Send("toggle-mute"), MaterialIconKind.Microphone),
            U.Btn("Camera", () => Send("toggle-video"), MaterialIconKind.Video),
            U.Btn("Raise hand", () => Send("toggle-hand"), MaterialIconKind.HandBackRight),
            U.Btn("Blur background", () => Send("toggle-background-blur"), MaterialIconKind.Blur),
            U.Btn("Leave", () => Send("leave-call"), MaterialIconKind.PhoneHangup));
        var reactions = U.Wrap(new[] { ("like", "👍"), ("love", "❤️"), ("applause", "👏"), ("laugh", "😂"), ("wow", "😮") }
            .Select(r => (Control)U.Btn(r.Item2, () => Send("send-reaction", new { type = r.Item1 }))).ToArray());
        void Refresh()
        {
            var s = AppHost.Teams.State;
            status.Text = !AppHost.Teams.Connected ? "Not connected to Teams. Ledge retries every 5 seconds."
                : s.IsInMeeting ? $"In a meeting. Mic {(s.IsMuted ? "muted" : "on")}, camera {(s.IsVideoOn ? "on" : "off")}{(s.IsHandRaised ? ", hand raised" : "")}{(s.IsRecordingOn ? ", recording" : "")}."
                : "Connected. Join a meeting to use the controls.";
        }
        Refresh();
        var help = U.Caption("Setup (once): in new Teams open Settings → Privacy → Manage API, turn on \"Enable API\". Join a meeting and press a button here; Teams asks you to allow Ledge. Without pairing, buttons send Teams' keyboard shortcuts to the Teams window you used last.");
        return U.Live(U.Col(10, status, buttons, U.Caption("Reactions"), reactions, U.Separator(), help,
            U.Btn("Forget pairing", () => { AppHost.Settings.TeamsToken = ""; AppHost.SaveSettings(); Toast.Show("Pairing removed. Teams asks again next time."); }, MaterialIconKind.LinkOff)), Refresh);
    }
}
