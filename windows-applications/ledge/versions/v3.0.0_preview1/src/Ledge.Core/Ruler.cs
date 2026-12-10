namespace Ledge.Core;

public enum RulerUnit { Pixels, Millimeters, Centimeters, Inches }

public sealed class RulerOptions
{
    /// <summary>Angle in degrees: 0 = horizontal, 90 = vertical; any angle in between by rotating.</summary>
    public double Angle { get; set; }
    public bool DefaultVertical { get; set; }
    public RulerUnit Unit { get; set; } = RulerUnit.Pixels;
    public string Color { get; set; } = "#FFD54F";
    public double Opacity { get; set; } = 0.9;
    /// <summary>Length and thickness in screen pixels.</summary>
    public int Length { get; set; } = 640;
    public int Thickness { get; set; } = 64;
    public bool ShowLabels { get; set; } = true;
    public bool ShowTicks { get; set; } = true;
    /// <summary>Pixels per millimetre measured by you (0 = not calibrated: use what the monitor reports).</summary>
    public double CalibratedPxPerMm { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }

    public void Normalize()
    {
        Length = Math.Clamp(Length, 100, 8000);
        Thickness = Math.Clamp(Thickness, 32, 200);
        Opacity = Math.Clamp(Opacity, 0.2, 1);
        Angle = RulerMath.NormalizeAngle(Angle);
        if (CalibratedPxPerMm is < 0.5 or > 100) CalibratedPxPerMm = 0;
        if (string.IsNullOrWhiteSpace(Color) || !Color.StartsWith('#')) Color = "#FFD54F";
    }
}

public readonly record struct RulerTick(double Pos, int Level, string? Label);

public static class RulerMath
{
    public const double MmPerInch = 25.4;

    /// <summary>Common objects to calibrate against, with their real length in mm.</summary>
    public static readonly (string Name, double Mm)[] KnownObjects =
    {
        ("Bank or ID card (long side)", 85.60),
        ("A4 paper (short side)", 210),
        ("Letter paper (short side)", 215.9),
        ("₹10 / €1 / US quarter coin (diameter)", 24.26),
    };

    public static double NormalizeAngle(double a) { a %= 360; return a < 0 ? a + 360 : a; }

    /// <summary>Pixels per mm Ledge uses: your calibration, else the monitor's reported size, else Windows' 96 dpi × scaling.</summary>
    public static double PxPerMm(double calibrated, double? reported, double scaling) =>
        calibrated > 0 ? calibrated : reported is > 0.5 and < 100 ? reported.Value : 96 * Math.Max(0.5, scaling) / MmPerInch;

    public static double PxPerUnit(RulerUnit u, double pxPerMm) => u switch
    {
        RulerUnit.Millimeters => pxPerMm,
        RulerUnit.Centimeters => pxPerMm * 10,
        RulerUnit.Inches => pxPerMm * MmPerInch,
        _ => 1,
    };

    public static string Symbol(RulerUnit u) => u switch { RulerUnit.Millimeters => "mm", RulerUnit.Centimeters => "cm", RulerUnit.Inches => "in", _ => "px" };

    public static string Format(double px, RulerUnit u, double pxPerMm)
    {
        var v = px / PxPerUnit(u, pxPerMm);
        return u switch
        {
            RulerUnit.Pixels => $"{Math.Round(v):0} px",
            RulerUnit.Millimeters => $"{v:0.#} mm",
            RulerUnit.Centimeters => $"{v:0.00} cm",
            _ => $"{v:0.00} in",
        };
    }

    /// <summary>Tick marks along a ruler of <paramref name="lengthPx"/>: level 0 = long (labelled), 1 = middle, 2 = short.
    /// Levels too close together to see (under 3 px apart) are left out.</summary>
    public static List<RulerTick> Ticks(double lengthPx, RulerUnit u, double pxPerMm)
    {
        // (step in units, every n-th is middle, every m-th is long)
        var (step, mid, major, labelEvery) = u switch
        {
            RulerUnit.Pixels => (5.0, 2, 20, 20),      // 5 px, 10 px, 100 px
            RulerUnit.Millimeters => (1.0, 5, 10, 10), // 1 mm, 5 mm, 10 mm
            RulerUnit.Centimeters => (0.1, 5, 10, 10), // 1 mm, 5 mm, 1 cm
            _ => (0.125, 4, 8, 8),                     // 1/8 in, 1/2 in, 1 in
        };
        var ppu = PxPerUnit(u, pxPerMm);
        var stepPx = step * ppu;
        var ticks = new List<RulerTick>();
        var labelStride = labelEvery;
        // labels need ~40 px between them
        while (labelStride * stepPx < 40 && labelStride < 100000) labelStride *= 2;
        for (long i = 0; i * stepPx <= lengthPx + 0.01; i++)
        {
            var level = i % major == 0 ? 0 : i % mid == 0 ? 1 : 2;
            if (level == 2 && stepPx < 3) continue;          // too close together to see
            if (level == 1 && mid * stepPx < 3) continue;
            string? label = null;
            if (level == 0 && i % labelStride == 0)
            {
                var v = i * step;
                label = $"{v:0}";
            }
            ticks.Add(new RulerTick(i * stepPx, level, label));
        }
        return ticks;
    }

    /// <summary>Pixels per mm from a ruler length (px) laid over an object of known size (mm).</summary>
    public static double Calibrate(double measuredPx, double realMm)
    {
        if (realMm <= 0 || measuredPx <= 0) throw new ArgumentException("Enter the object's real length.");
        var r = measuredPx / realMm;
        if (r is < 0.5 or > 100) throw new ArgumentException("That doesn't look right: check the ruler covers the whole object.");
        return r;
    }
}
