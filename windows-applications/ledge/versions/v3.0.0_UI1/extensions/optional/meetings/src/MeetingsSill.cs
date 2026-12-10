using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Upcoming meetings (calendar feeds)
public sealed class MeetingsSill : Sill
{
    public override string Id => "meetings";
    public override string Title => "Upcoming meetings";
    public override MaterialIconKind Icon => MaterialIconKind.CalendarClock;

    static readonly CalendarFeedService Service = new();
    static IReadOnlyList<CalendarEvent> _events = Array.Empty<CalendarEvent>();
    static IReadOnlyList<string> _errors = Array.Empty<string>();
    static DateTime _lastLoad = DateTime.MinValue;
    static readonly HashSet<string> Alerted = new();
    static bool _loading;

    static MeetingsSill() => AppHost.Tick += OnTick;

    static void OnTick()
    {
        if (AppHost.Settings.CalendarFeeds.Count == 0 || !AppHost.Settings.EnabledSills.Contains("meetings")) return;
        if (!_loading && DateTime.Now - _lastLoad > TimeSpan.FromMinutes(15)) _ = Reload();
        foreach (var e in _events.Where(e => !e.AllDay && e.Start <= DateTime.Now.AddMinutes(1) && e.Start > DateTime.Now.AddMinutes(-2)))
            if (Alerted.Add(e.Uid + e.Start.Ticks)) MeetingAlert(e);
    }

    public static async Task Reload()
    {
        _loading = true;
        try
        {
            (_events, _errors) = await Service.LoadAsync(AppHost.Settings.CalendarFeeds, DateTime.Today, DateTime.Today.AddDays(8));
            _lastLoad = DateTime.Now;
        }
        catch (Exception ex) { _errors = new[] { ex.Message }; Log.Error("calendar", ex); }
        finally { _loading = false; }
    }

    static void MeetingAlert(CalendarEvent e)
    {
        var reminder = new Reminder { Text = e.Summary + (e.JoinUrl is { } u ? "\n" + u : ""), Created = e.Start.AddMinutes(-1), Due = e.Start };
        if (e.Tentative || AppHost.Settings.ReminderStyle == ReminderStyle.Popup) Toast.Show($"Starting now: {e.Summary}", seconds: 10);
        else ReminderAlert.Show(reminder);
    }

    static CalendarEvent? Next => _events.FirstOrDefault(e => !e.AllDay && e.End > DateTime.Now);

    public override bool IsRelevant => Next is { } n && n.Start - DateTime.Now < TimeSpan.FromMinutes(30);
    public override bool IsLive => IsRelevant;

    public override string? BarText
    {
        get
        {
            var n = Next;
            if (n == null || n.Start - DateTime.Now > TimeSpan.FromMinutes(30)) return null;
            var title = n.Summary.Length > 22 ? n.Summary[..21] + "…" : n.Summary;
            var mins = (int)Math.Ceiling((n.Start - DateTime.Now).TotalMinutes);
            return mins > 0 ? $"{title} in {mins} min" : $"{title} now";
        }
    }

    public override Control CreateInline(bool vertical)
    {
        var join = U.IconButton(MaterialIconKind.Video, "Join meeting", () => { if (Next?.JoinUrl is { } u) AppHost.Platform.Open(u); });
        join.Classes.Add("bar");
        return U.Live(join, () => join.IsVisible = IsRelevant && Next?.JoinUrl != null);
    }

    public override Control CreatePanel()
    {
        var list = U.Col(6);
        var feeds = U.Col(4);
        var feed = U.Input("Paste a private iCal address"); feed.Width = 300;
        var status = U.Caption("");

        void Render()
        {
            list.Children.Clear();
            if (AppHost.Settings.CalendarFeeds.Count == 0)
                list.Children.Add(U.Caption("Add your calendar's private iCal address to see upcoming meetings on the bar, get an alert when they start, and join Teams, Zoom, Meet or Webex calls in one click."));
            foreach (var g in _events.Where(e => e.End > DateTime.Now).GroupBy(e => e.Start.Date).Take(7))
            {
                list.Children.Add(U.Caption(g.Key == DateTime.Today ? "Today" : g.Key == DateTime.Today.AddDays(1) ? "Tomorrow" : g.Key.ToString("dddd d MMM")));
                foreach (var e in g)
                {
                    var row = new DockPanel();
                    if (e.JoinUrl is { } url)
                    {
                        var j = U.Btn("Join " + MeetingLinks.Service(url), () => AppHost.Platform.Open(url), MaterialIconKind.Video, accent: e.Start - DateTime.Now < TimeSpan.FromMinutes(10));
                        DockPanel.SetDock(j, Avalonia.Controls.Dock.Right);
                        row.Children.Add(j);
                    }
                    row.Children.Add(U.Col(0, U.Text(e.Summary + (e.Tentative ? " (tentative)" : "")), U.Caption(e.AllDay ? "All day" : $"{e.Start:t} – {e.End:t}" + (e.Location.Length > 0 && !e.Location.StartsWith("http") ? " · " + e.Location : ""))));
                    list.Children.Add(U.Card(row));
                }
            }
            status.Text = _errors.Count > 0 ? "Problems: " + string.Join("; ", _errors) : _lastLoad == DateTime.MinValue ? "" : $"Updated {_lastLoad:t}";
            feeds.Children.Clear();
            foreach (var f in AppHost.Settings.CalendarFeeds.ToList())
            {
                var host = Uri.TryCreate(CalendarFeedService.Normalize(f), UriKind.Absolute, out var u) ? u.Host : f;
                feeds.Children.Add(U.Row(6, U.Icon(MaterialIconKind.Calendar, 14), U.Text(host), U.IconButton(MaterialIconKind.Close, "Remove", () => { AppHost.Settings.CalendarFeeds.Remove(f); AppHost.SaveSettings(); Render(); }, 14)));
            }
        }
        Render();
        return U.Col(8, list, status,
            U.Row(8, U.BtnAsync("Refresh", async () => { await Reload(); Render(); }, MaterialIconKind.Refresh)),
            U.Separator(), U.Caption("Calendars"), feeds,
            U.Row(6, feed, U.BtnAsync("Add", async () =>
            {
                var url = CalendarFeedService.Normalize(feed.Text ?? "");
                if (!Uri.TryCreate(url, UriKind.Absolute, out _)) throw new FormatException("That isn't a web address.");
                AppHost.Settings.CalendarFeeds.Add(url);
                AppHost.SaveSettings();
                feed.Text = "";
                await Reload();
                Render();
            }, MaterialIconKind.Plus)),
            U.Caption("Outlook: Settings → Calendar → Shared calendars → Publish a calendar → ICS link. Google: Calendar settings → your calendar → Secret address in iCal format. The address stays on this PC."));
    }
}
