using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using Ledge.Core;
using SkiaSharp;

namespace Ledge.App.Ui;

/// <summary>Plays a Lottie (Bodymovin JSON) animation with Skia's Skottie player, drawn straight on the Skia canvas.</summary>
public sealed class LottieView : Control
{
    readonly SkiaSharp.Skottie.Animation _anim;
    readonly DateTime _start = DateTime.Now;
    readonly DispatcherTimer _timer;
    public bool Loop { get; set; } = true;
    public double DurationSeconds => _anim.Duration.TotalSeconds;

    LottieView(SkiaSharp.Skottie.Animation anim)
    {
        _anim = anim;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(1000.0 / Math.Clamp(anim.Fps, 10, 60)), DispatcherPriority.Render, (_, _) => InvalidateVisual());
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    /// <summary>The player for a Lottie file, or null (with the reason) when the file can't be read or isn't a Lottie animation.</summary>
    public static LottieView? TryLoad(string path, out string? problem)
    {
        problem = null;
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { problem = "The animation file wasn't found."; return null; }
            if (new FileInfo(path).Length > 20_000_000) { problem = "The animation file is too large (over 20 MB)."; return null; }
            var json = File.ReadAllText(path);
            if (!SkiaSharp.Skottie.Animation.TryParse(json, out var anim) || anim == null) { problem = "That file isn't a Lottie animation Ledge can play."; return null; }
            return new LottieView(anim);
        }
        catch (Exception ex) { problem = "The animation couldn't be loaded: " + ex.Message; return null; }
    }

    public override void Render(DrawingContext context)
    {
        var t = (DateTime.Now - _start).TotalSeconds;
        var d = Math.Max(0.01, _anim.Duration.TotalSeconds);
        if (Loop) t %= d; else t = Math.Min(t, d);
        context.Custom(new Draw(new Rect(Bounds.Size), _anim, t));
    }

    sealed class Draw : ICustomDrawOperation
    {
        readonly SkiaSharp.Skottie.Animation _a; readonly double _t;
        public Draw(Rect bounds, SkiaSharp.Skottie.Animation a, double t) { Bounds = bounds; _a = a; _t = t; }
        public Rect Bounds { get; }
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => false;
        public bool HitTest(Point p) => Bounds.Contains(p);
        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (lease == null) return;
            using var l = lease.Lease();
            _a.SeekFrameTime(_t);
            // keep the animation's shape inside the box
            var s = _a.Size; var k = Math.Min(Bounds.Width / Math.Max(1, s.Width), Bounds.Height / Math.Max(1, s.Height));
            var w = (float)(s.Width * k); var h = (float)(s.Height * k);
            var x = (float)((Bounds.Width - w) / 2); var y = (float)((Bounds.Height - h) / 2);
            _a.Render(l.SkCanvas, new SKRect(x, y, x + w, y + h));
        }
    }
}

/// <summary>Built-in animations for alarm pictures: pulse, bounce, shake, fade and confetti.</summary>
public sealed class AnimatedHost : Decorator
{
    readonly AlarmAnimation _kind;
    readonly DateTime _start = DateTime.Now;
    readonly DispatcherTimer _timer;
    readonly List<(double X, double Y, double Vx, double Vy, Color C, double R)> _confetti = new();

    public AnimatedHost(Control child, AlarmAnimation kind)
    {
        Child = child; _kind = kind;
        RenderTransformOrigin = RelativePoint.Center;
        if (kind == AlarmAnimation.Confetti)
        {
            var rnd = new Random();
            var colors = new[] { "#F43F5E", "#F59E0B", "#10B981", "#3B82F6", "#A855F7", "#FACC15" };
            for (var i = 0; i < 70; i++) _confetti.Add((rnd.NextDouble(), -rnd.NextDouble() * 0.6, (rnd.NextDouble() - 0.5) * 0.2, 0.25 + rnd.NextDouble() * 0.35, Color.Parse(colors[i % colors.Length]), rnd.NextDouble() * 360));
        }
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => Tick());
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
        ClipToBounds = false;
    }

    void Tick()
    {
        var t = (DateTime.Now - _start).TotalSeconds;
        var c = Child;
        if (c == null) return;
        switch (_kind)
        {
            case AlarmAnimation.Pulse: var k = 1 + 0.12 * Math.Sin(t * Math.PI * 2 / 1.1); c.RenderTransform = new ScaleTransform(k, k); break;
            case AlarmAnimation.Bounce: c.RenderTransform = new TranslateTransform(0, -28 * Math.Abs(Math.Sin(t * Math.PI / 0.7))); break;
            case AlarmAnimation.Shake: c.RenderTransform = new RotateTransform(10 * Math.Sin(t * Math.PI * 2 * 6) * (0.5 + 0.5 * Math.Abs(Math.Sin(t * Math.PI / 1.2)))); break;
            case AlarmAnimation.Fade: c.Opacity = 0.45 + 0.55 * (0.5 + 0.5 * Math.Cos(t * Math.PI * 2 / 1.6)); break;
            case AlarmAnimation.Confetti: InvalidateVisual(); break;
        }
        c.RenderTransformOrigin = RelativePoint.Center;
    }

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);
        if (_kind != AlarmAnimation.Confetti) return;
        var t = (DateTime.Now - _start).TotalSeconds;
        var w = Math.Max(200, Bounds.Width * 2.5); var h = Math.Max(200, Bounds.Height * 2.5);
        var ox = (Bounds.Width - w) / 2; var oy = (Bounds.Height - h) / 2;
        foreach (var p in _confetti)
        {
            var y = (p.Y + p.Vy * t) % 1.2;
            var x = p.X + p.Vx * Math.Sin(t * 2 + p.R);
            using (ctx.PushTransform(Matrix.CreateRotation((p.R + t * 180) * Math.PI / 180) * Matrix.CreateTranslation(ox + x * w, oy + y * h)))
                ctx.DrawRectangle(new SolidColorBrush(p.C), null, new Rect(-4, -2, 8, 4));
        }
    }

    /// <summary>The picture for an alarm or an action: the Lottie file when it plays, otherwise the built-in animation (and why).</summary>
    public static Control Make(Control picture, AlarmAnimation kind, string lottieFile, out string? fallbackNote, double size = 180)
    {
        fallbackNote = null;
        if (kind == AlarmAnimation.Lottie)
        {
            var lv = LottieView.TryLoad(lottieFile, out var problem);
            if (lv != null) { lv.Width = size; lv.Height = size; return lv; }
            fallbackNote = (problem ?? "The animation couldn't be shown.") + " A built-in animation is shown instead.";
            kind = AlarmAnimation.Pulse;
        }
        return kind == AlarmAnimation.None ? picture : new AnimatedHost(picture, kind);
    }
}
