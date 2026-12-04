using Ledge.Core;

namespace Ledge.Tests;

public class IslandGeometryTests
{
    static readonly Box Work = new(0, 0, 1920, 1040);

    [Theory]
    [InlineData(-500, -500, 0, 0)]
    [InlineData(5000, 5000, 1520, 1000)]
    [InlineData(100, 200, 100, 200)]
    public void ClampKeepsIslandFullyOnScreen(double x, double y, double ex, double ey)
    {
        var r = IslandGeometry.Clamp(new Box(x, y, 400, 40), Work);
        Assert.Equal((ex, ey), (r.X, r.Y));
    }

    [Fact]
    public void ClampWorksOnSecondMonitorWithNegativeCoordinates()
    {
        var left = new Box(-1280, 0, 1280, 984);
        var r = IslandGeometry.Clamp(new Box(-2000, 900, 300, 40), left);
        Assert.Equal((-1280d, 900d), (r.X, r.Y));
    }

    [Fact]
    public void IslandBiggerThanScreenKeepsTopLeftVisible()
    {
        var r = IslandGeometry.Clamp(new Box(-50, -50, 3000, 40), Work);
        Assert.Equal(0, r.X);
    }

    [Fact]
    public void FreeDoesNotSnap()
    {
        var r = IslandGeometry.Snap(new Box(700, 500, 400, 40), Work, IslandSnap.Free);
        Assert.Equal((700d, 500d), (r.X, r.Y));
    }

    [Theory]
    [InlineData(700, 950, 700, 992)]   // near bottom → bottom edge, x kept
    [InlineData(700, 30, 700, 8)]      // near top
    [InlineData(20, 500, 8, 500)]      // near left
    [InlineData(1500, 500, 1512, 500)] // near right
    public void EdgeSnapsToNearestEdgeKeepingTheOtherCoordinate(double x, double y, double ex, double ey)
    {
        var r = IslandGeometry.Snap(new Box(x, y, 400, 40), Work, IslandSnap.Edge);
        Assert.Equal((ex, ey), (r.X, r.Y));
    }

    [Theory]
    [InlineData(100, 100, 8, 8)]
    [InlineData(1400, 100, 1512, 8)]
    [InlineData(100, 900, 8, 992)]
    [InlineData(1400, 900, 1512, 992)]
    public void CornerSnapsToNearestCorner(double x, double y, double ex, double ey)
    {
        var r = IslandGeometry.Snap(new Box(x, y, 400, 40), Work, IslandSnap.Corner);
        Assert.Equal((ex, ey), (r.X, r.Y));
    }

    [Fact]
    public void FractionRoundTripsAcrossResolutions()
    {
        var island = new Box(1400, 900, 400, 40);
        var (fx, fy) = IslandGeometry.ToFraction(island, Work);
        var same = IslandGeometry.FromFraction(fx, fy, 400, 40, Work);
        Assert.Equal((island.X, island.Y), (same.X, same.Y));
        var small = IslandGeometry.FromFraction(fx, fy, 400, 40, new Box(0, 0, 1280, 680));
        Assert.True(small.Right <= 1280 && small.Bottom <= 680);
        Assert.InRange(small.CenterX / 1280, fx - 0.01, fx + 0.01);
    }

    [Fact]
    public void FromFractionClampsBadValues()
    {
        var r = IslandGeometry.FromFraction(5, -3, 400, 40, Work);
        Assert.Equal((1520d, 0d), (r.X, r.Y));
    }

    [Fact]
    public void OrientationSwitchKeepsCentreWhenFree()
    {
        var horiz = new Box(760, 500, 400, 40);
        var vert = IslandGeometry.Resize(horiz, 40, 400, Work, IslandSnap.Free);
        Assert.Equal(horiz.CenterX, vert.CenterX);
        Assert.Equal(horiz.CenterY, vert.CenterY);
    }

    [Fact]
    public void OrientationSwitchNearEdgeStaysOnScreen()
    {
        var horiz = new Box(760, 1000, 400, 40);
        var vert = IslandGeometry.Resize(horiz, 40, 400, Work, IslandSnap.Free);
        Assert.True(vert.Bottom <= Work.Bottom);
    }

    [Fact]
    public void GrowingIslandStaysAgainstItsCorner()
    {
        var snapped = IslandGeometry.Snap(new Box(1400, 900, 400, 40), Work, IslandSnap.Corner);
        var grown = IslandGeometry.Resize(snapped, 600, 40, Work, IslandSnap.Corner);
        Assert.Equal(Work.Right - IslandGeometry.Margin, grown.Right);
        Assert.Equal(Work.Bottom - IslandGeometry.Margin, grown.Bottom);
    }

    [Fact]
    public void EaseStartsAndEndsExactly()
    {
        Assert.Equal((0d, 0d), IslandGeometry.Ease(0, 0, 100, 50, 0));
        Assert.Equal((100d, 50d), IslandGeometry.Ease(0, 0, 100, 50, 1));
        var mid = IslandGeometry.Ease(0, 0, 100, 50, 0.5);
        Assert.True(mid.X > 50); // ease-out: more than half way at half time
    }

    [Fact]
    public void DragThreshold()
    {
        Assert.False(IslandGeometry.IsDrag(2, 2));
        Assert.True(IslandGeometry.IsDrag(4, 0));
    }
}

public class IslandVisibilityTests
{
    [Fact]
    public void HideAndMinimizeAreIndependent()
    {
        var v = new IslandVisibility();
        v.SetHidden(true);
        Assert.False(v.Minimized);
        v.SetMinimized(true);
        Assert.True(v.Hidden);
        v.SetMinimized(false);
        Assert.True(v.Hidden);
        v.SetHidden(false);
        Assert.False(v.Minimized);
    }

    [Fact]
    public void HoverRevealsAfterDelayThenFadesAfterLeaving()
    {
        var c = new FakeClock();
        var v = new IslandVisibility(c);
        v.SetHidden(true);
        Assert.True(v.IsFaded);
        v.PointerEntered();
        c.Advance(TimeSpan.FromSeconds(2.9)); v.Tick();
        Assert.True(v.IsFaded);
        c.Advance(TimeSpan.FromSeconds(0.2)); v.Tick();
        Assert.False(v.IsFaded);
        Assert.True(v.Hidden); // still in Hide mode
        v.PointerExited();
        c.Advance(TimeSpan.FromSeconds(2)); v.Tick();
        Assert.False(v.IsFaded);
        c.Advance(TimeSpan.FromSeconds(1.1)); v.Tick();
        Assert.True(v.IsFaded);
    }

    [Fact]
    public void LeavingBeforeDelayDoesNotReveal()
    {
        var c = new FakeClock();
        var v = new IslandVisibility(c);
        v.SetHidden(true);
        v.PointerEntered(); c.Advance(TimeSpan.FromSeconds(2)); v.PointerExited();
        c.Advance(TimeSpan.FromSeconds(5)); v.Tick();
        Assert.True(v.IsFaded);
    }

    [Fact]
    public void ClickRevealsOnlyWhenFaded()
    {
        var v = new IslandVisibility();
        Assert.False(v.Click());
        v.SetHidden(true);
        Assert.True(v.Click());
        Assert.False(v.IsFaded);
        Assert.True(v.Hidden); // a temporary reveal never changes the Hide setting
        Assert.False(v.Click());
    }

    [Fact]
    public void WithoutAutoTransparencyHiddenStaysFaintAndHideIsUnchanged()
    {
        var c = new FakeClock();
        var v = new IslandVisibility(c) { AutoTransparency = false };
        v.SetHidden(true);
        v.PointerEntered(); c.Advance(TimeSpan.FromSeconds(30)); v.Tick();
        Assert.False(v.Click());
        Assert.True(v.IsFaded);
        Assert.True(v.Hidden);
        v.SetHidden(false); // Unhide always works
        Assert.False(v.IsFaded);
    }

    [Fact]
    public void HidingWhilePointerRestsOnIslandStartsRevealTimer()
    {
        // the old bug: clicking Hide with the pointer on the island never revealed until the pointer left and came back
        var c = new FakeClock();
        var v = new IslandVisibility(c);
        v.PointerEntered();
        c.Advance(TimeSpan.FromSeconds(10));
        v.SetHidden(true);
        c.Advance(TimeSpan.FromSeconds(1)); v.Tick();
        Assert.True(v.IsFaded); // not instantly: the full delay counts from the moment of hiding
        c.Advance(TimeSpan.FromSeconds(2.1)); v.Tick();
        Assert.False(v.IsFaded);
    }

    [Fact]
    public void RepeatedPointerReportsDoNotRestartTimer()
    {
        var c = new FakeClock();
        var v = new IslandVisibility(c);
        v.SetHidden(true);
        v.SetPointerInside(true);
        for (var i = 0; i < 31; i++) { c.Advance(TimeSpan.FromMilliseconds(100)); v.SetPointerInside(true); v.Tick(); }
        Assert.False(v.IsFaded);
    }

    [Fact]
    public void UnhideThenHideAgainStartsFaint()
    {
        var v = new IslandVisibility();
        v.SetHidden(true); v.Click();
        v.SetHidden(false);
        Assert.False(v.IsFaded);
        v.SetHidden(true);
        Assert.True(v.IsFaded);
    }

    [Fact]
    public void FourCombinations()
    {
        var c = new FakeClock();
        var v = new IslandVisibility(c);
        // Maximize + Unhide
        Assert.False(v.IsFaded); Assert.False(v.ShowMaximize);
        // Maximize + Hide
        v.SetHidden(true);
        Assert.True(v.IsFaded); Assert.False(v.Minimized);
        // Minimize + Hide: faint square, no Maximize button until revealed
        v.SetMinimized(true);
        Assert.True(v.IsFaded); Assert.True(v.Hidden);
        v.PointerEntered();
        Assert.False(v.ShowMaximize);
        c.Advance(TimeSpan.FromSeconds(3)); v.Tick();
        Assert.False(v.IsFaded); Assert.True(v.ShowMaximize);
        Assert.True(v.Minimized); // hovering never maximizes
        v.PointerExited();
        Assert.False(v.ShowMaximize);
        c.Advance(TimeSpan.FromSeconds(3)); v.Tick();
        Assert.True(v.IsFaded);
        // Minimize + Unhide: Maximize shows directly on hover
        v.SetHidden(false);
        Assert.True(v.Minimized);
        v.PointerEntered();
        Assert.True(v.ShowMaximize);
        c.Advance(TimeSpan.FromSeconds(30)); v.Tick();
        Assert.True(v.Minimized);
        v.PointerExited();
        Assert.False(v.ShowMaximize);
    }

    [Fact]
    public void MaximizeKeepsHideAndReveal()
    {
        var c = new FakeClock();
        var v = new IslandVisibility(c);
        v.SetHidden(true); v.SetMinimized(true);
        v.PointerEntered(); c.Advance(TimeSpan.FromSeconds(3)); v.Tick();
        v.SetMinimized(false);
        Assert.True(v.Hidden);
        Assert.False(v.IsFaded); // still revealed under the pointer after maximizing
        v.PointerExited(); c.Advance(TimeSpan.FromSeconds(3)); v.Tick();
        Assert.True(v.IsFaded);
    }

    [Fact]
    public void ReEnteringCancelsFadeBack()
    {
        var c = new FakeClock();
        var v = new IslandVisibility(c);
        v.SetHidden(true); v.Click();
        v.PointerExited(); c.Advance(TimeSpan.FromSeconds(2));
        v.PointerEntered(); c.Advance(TimeSpan.FromSeconds(10)); v.Tick();
        Assert.False(v.IsFaded);
    }

    [Fact]
    public void ChangedFiresOncePerRealChange()
    {
        var v = new IslandVisibility(); var n = 0; v.Changed += () => n++;
        v.SetHidden(true); v.SetHidden(true); v.SetMinimized(true); v.SetMinimized(true);
        Assert.Equal(2, n);
        v.SetPointerInside(true); v.SetPointerInside(true);
        Assert.Equal(3, n);
    }
}

public class IslandSettingsTests
{
    [Fact]
    public void DefaultsAndClamp()
    {
        var s = new LedgeSettings();
        Assert.False(s.Floating);
        Assert.Equal(IslandSnap.Free, s.IslandSnap);
        var bad = new LedgeSettings { IslandX = double.NaN, IslandY = 7, IslandHiddenOpacity = 99, IslandIconOpacity = 1, IslandRevealSeconds = -1, IslandIconX = 4 };
        bad.Normalize();
        Assert.Equal(0.5, bad.IslandX);
        Assert.Equal(1, bad.IslandY);
        Assert.Equal(60, bad.IslandHiddenOpacity);
        var low = new LedgeSettings { IslandHiddenOpacity = 0 }; low.Normalize();
        Assert.Equal(5, low.IslandHiddenOpacity); // never fully invisible
        Assert.Equal(30, bad.IslandIconOpacity);
        Assert.Equal(2, bad.IslandRevealSeconds);
        var high = new LedgeSettings { IslandRevealSeconds = 30, IslandFadeSeconds = 60 }; high.Normalize();
        Assert.Equal(10, high.IslandRevealSeconds);
        Assert.Equal(10, high.IslandFadeSeconds);
        var lowT = new LedgeSettings { IslandFadeSeconds = 1 }; lowT.Normalize();
        Assert.Equal(2, lowT.IslandFadeSeconds);
        Assert.Equal(-1, bad.IslandIconX);
    }

    [Fact]
    public void FloatingKeepsDockedSettingsForSwitchingBack()
    {
        var path = Path.Combine(Path.GetTempPath(), "ledge-island-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var s = new LedgeSettings { Edge = DockEdge.Right, ReserveSpace = true, Floating = true, IslandOrientation = IslandOrientation.Vertical, IslandSnap = IslandSnap.Corner, IslandX = 0.2, IslandY = 0.3, IslandHidden = true, IslandMinimized = true };
            s.Save(path);
            var r = LedgeSettings.Load(path);
            Assert.True(r.Floating);
            Assert.Equal(DockEdge.Right, r.Edge);
            Assert.True(r.ReserveSpace);
            Assert.Equal(IslandOrientation.Vertical, r.IslandOrientation);
            Assert.Equal(IslandSnap.Corner, r.IslandSnap);
            Assert.Equal((0.2, 0.3), (r.IslandX, r.IslandY));
            Assert.True(r.IslandHidden && r.IslandMinimized);
        }
        finally { File.Delete(path); }
    }
}
