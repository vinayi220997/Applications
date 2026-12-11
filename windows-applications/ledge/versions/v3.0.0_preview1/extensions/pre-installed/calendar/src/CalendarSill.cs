using Ledge.App;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ledge.Core;
using Material.Icons;

namespace Ledge.App.Ui;

// =========================================================================== Clock & calendar
public sealed class CalendarSill : Sill
{
    public override string Id => "calendar";
    public override string Title => "Clock & calendar";
    public override MaterialIconKind Icon => MaterialIconKind.CalendarMonthOutline;

    public override string? BarText
    {
        get
        {
            var s = AppHost.Settings;
            var now = DateTime.Now;
            var time = now.ToString(s.Use24HourClock ? (s.ShowSeconds ? "HH:mm:ss" : "HH:mm") : (s.ShowSeconds ? "h:mm:ss tt" : "h:mm tt"));
            return s.ShowDate ? $"{time}  {now:ddd d MMM}" : time;
        }
    }

    public override Control? CreateInline(bool vertical)
    {
        if (!vertical) return null;
        var t = new TextBlock { FontSize = Ty.X(11), TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        void Tick() => t.Text = (AppHost.Settings.Use24HourClock ? DateTime.Now.ToString("HH:mm") : DateTime.Now.ToString("h:mm") + "\n" + DateTime.Now.ToString("tt")) + (AppHost.Settings.ShowDate ? "\n" + DateTime.Now.ToString("d MMM") : "");
        Tick();
        return U.Live(t, Tick);
    }

    public override Control CreatePanel()
    {
        var month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var title = U.Title("");
        var grid = new UniformGrid { Columns = 7 };
        var clocks = U.Col(4);

        void RenderMonth()
        {
            title.Text = month.ToString("MMMM yyyy");
            grid.Children.Clear();
            var first = AppHost.Settings.WeekStartsMonday ? DayOfWeek.Monday : DayOfWeek.Sunday;
            for (var i = 0; i < 7; i++)
                grid.Children.Add(new TextBlock { Text = ((DayOfWeek)(((int)first + i) % 7)).ToString()[..2], Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center, FontSize = Ty.X(12) });
            foreach (var d in CalendarTools.MonthGrid(month.Year, month.Month, first))
            {
                var today = d.Date == DateTime.Today;
                var label = new TextBlock
                {
                    Text = d.Day.ToString(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Opacity = d.Month == month.Month ? 1 : 0.35, FontWeight = today ? FontWeight.Bold : FontWeight.Normal,
                };
                if (today) label.Foreground = Brushes.White; // otherwise inherit the theme's text color
                grid.Children.Add(new Border
                {
                    Width = 36, Height = 30, CornerRadius = new CornerRadius(15),
                    Background = today ? new SolidColorBrush(Win11.Accent) : Brushes.Transparent,
                    Child = label,
                });
            }
        }

        void RenderClocks()
        {
            clocks.Children.Clear();
            foreach (var id in AppHost.WorldClocks.Zones.ToList())
            {
                var tz = CalendarTools.FindZone(id);
                if (tz == null) continue;
                var t = TimeZoneInfo.ConvertTime(DateTime.Now, tz);
                var diff = (t - DateTime.Now).TotalHours;
                var row = new DockPanel();
                var x = U.IconButton(MaterialIconKind.Close, "Remove", () => { AppHost.WorldClocks.Remove(id); RenderClocks(); }, 14);
                DockPanel.SetDock(x, Avalonia.Controls.Dock.Right);
                row.Children.Add(x);
                row.Children.Add(U.Row(10, new TextBlock { Text = t.ToString(AppHost.Settings.Use24HourClock ? "HH:mm" : "h:mm tt"), FontSize = Ty.X(16), MinWidth = 80 },
                    U.Col(0, U.Text(CalendarTools.ZoneLabel(id)), U.Caption($"{t:ddd} · " + (Math.Abs(diff) < 0.05 ? "same time" : $"{(diff > 0 ? "+" : "−")}{Math.Abs(Math.Round(diff, 1))} h")))));
                clocks.Children.Add(row);
            }
        }

        RenderMonth();
        RenderClocks();
        var zone = U.Combo(CalendarTools.SuggestedZones.Concat(TimeZoneInfo.GetSystemTimeZones().Select(z => z.Id)).Distinct());
        var nav = new DockPanel();
        var arrows = U.Row(0,
            U.IconButton(MaterialIconKind.ChevronLeft, "Previous month", () => { month = month.AddMonths(-1); RenderMonth(); }),
            U.IconButton(MaterialIconKind.CalendarToday, "Today", () => { month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); RenderMonth(); }),
            U.IconButton(MaterialIconKind.ChevronRight, "Next month", () => { month = month.AddMonths(1); RenderMonth(); }));
        DockPanel.SetDock(arrows, Avalonia.Controls.Dock.Right);
        nav.Children.Add(arrows);
        nav.Children.Add(title);
        var big = new TextBlock { FontSize = Ty.X(30), FontWeight = FontWeight.Light };
        var date = U.Caption("");
        void Tick() { big.Text = DateTime.Now.ToString(AppHost.Settings.Use24HourClock ? "HH:mm:ss" : "h:mm:ss tt"); date.Text = DateTime.Now.ToString("D") + $" · week {CalendarTools.IsoWeek(DateTime.Today)}"; }
        Tick();
        return U.Live(U.Col(8, big, date, nav, grid, U.Separator(), U.Caption("World clocks"), clocks,
            U.Row(6, zone, U.Btn("Add", () => { AppHost.WorldClocks.Add((string)zone.SelectedItem!); RenderClocks(); }, MaterialIconKind.Plus))), Tick);
    }
}
