using Ledge.Core;

namespace Ledge.Tests;

public class UnitConverterTests
{
    static double C(double v, string from, string to) =>
        UnitConverter.Convert(v, UnitConverter.Find(from)!, UnitConverter.Find(to)!);

    [Fact]
    public void Categories_AreAllPresent()
    {
        var cats = UnitConverter.Categories.ToList();
        foreach (var c in new[] { "Length", "Mass", "Volume", "Area", "Speed", "Data", "Angle", "Time", "Temperature" })
            Assert.Contains(c, cats);
        Assert.Equal(cats.Count, cats.Distinct().Count());
    }

    [Fact]
    public void Symbols_AreUnique()
    {
        var syms = UnitConverter.Units.Select(u => u.Symbol).ToList();
        Assert.Equal(syms.Count, syms.Distinct().Count());
    }

    [Theory]
    [InlineData(1, "km", "m", 1000)]
    [InlineData(1, "mi", "m", 1609.344)]
    [InlineData(1, "in", "cm", 2.54)]
    [InlineData(12, "in", "ft", 1)]
    [InlineData(3, "ft", "yd", 1)]
    [InlineData(1, "nmi", "m", 1852)]
    [InlineData(1, "m", "mm", 1000)]
    [InlineData(1, "cm", "mm", 10)]
    [InlineData(1, "mm", "nm", 1e6)]
    public void Length(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 6);

    [Theory]
    [InlineData(1, "kg", "g", 1000)]
    [InlineData(1, "lb", "g", 453.59237)]
    [InlineData(16, "oz", "lb", 1)]
    [InlineData(1, "t", "kg", 1000)]
    [InlineData(1, "st", "lb", 14)]
    [InlineData(1, "g", "mg", 1000)]
    public void Mass(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 5);

    [Theory]
    [InlineData(1, "l", "ml", 1000)]
    [InlineData(1, "gal", "qt", 4)]
    [InlineData(1, "gal", "fl oz", 128)]
    [InlineData(1, "cup", "fl oz", 8)]
    [InlineData(1, "tbsp", "tsp", 3)]
    [InlineData(1, "pt", "cup", 2)]
    [InlineData(1, "m³", "l", 1000)]
    public void Volume(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 6);

    [Theory]
    [InlineData(1, "ha", "m²", 10000)]
    [InlineData(1, "km²", "ha", 100)]
    [InlineData(1, "mi²", "ac", 640)]
    [InlineData(1, "m²", "cm²", 10000)]
    [InlineData(1, "ft²", "in²", 144)]
    public void Area(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 6);

    [Theory]
    [InlineData(36, "km/h", "m/s", 10)]
    [InlineData(1, "mph", "km/h", 1.609344)]
    [InlineData(1, "kn", "km/h", 1.852)]
    public void Speed(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 4);

    [Theory]
    [InlineData(1, "KB", "B", 1000)]
    [InlineData(1, "KiB", "B", 1024)]
    [InlineData(1, "B", "bit", 8)]
    [InlineData(1, "MB", "Mb", 8)]
    [InlineData(1, "GiB", "MiB", 1024)]
    [InlineData(1, "TB", "GB", 1000)]
    [InlineData(1, "PB", "TB", 1000)]
    [InlineData(8, "Mb", "MB", 1)]
    public void Data(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 6);

    [Theory]
    [InlineData(180, "°", "rad", Math.PI)]
    [InlineData(1, "turn", "°", 360)]
    [InlineData(100, "grad", "°", 90)]
    public void Angle(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 6);

    [Theory]
    [InlineData(1, "h", "min", 60)]
    [InlineData(1, "d", "h", 24)]
    [InlineData(1, "wk", "d", 7)]
    [InlineData(1000, "ms", "s", 1)]
    [InlineData(90, "min", "h", 1.5)]
    public void Time(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 6);

    [Theory]
    [InlineData(0, "°C", "°F", 32)]
    [InlineData(100, "°C", "°F", 212)]
    [InlineData(-40, "°F", "°C", -40)]
    [InlineData(0, "°C", "K", 273.15)]
    [InlineData(0, "K", "°C", -273.15)]
    [InlineData(212, "°F", "K", 373.15)]
    [InlineData(0, "°C", "°R", 491.67)]
    [InlineData(491.67, "°R", "°C", 0)]
    [InlineData(459.67, "°R", "°F", 0)]
    [InlineData(0, "°C", "°De", 150)]
    [InlineData(100, "°C", "°De", 0)]
    [InlineData(150, "°De", "°C", 0)]
    [InlineData(0, "°De", "°C", 100)]
    [InlineData(37, "°C", "°F", 98.6)]
    [InlineData(300, "K", "°F", 80.33)]
    public void Temperature(double v, string from, string to, double expected) => Assert.Equal(expected, C(v, from, to), 2);

    [Fact]
    public void Temperature_RoundTripsThroughEveryScale()
    {
        foreach (var a in new[] { "°C", "°F", "K", "°R", "°De" })
            foreach (var b in new[] { "°C", "°F", "K", "°R", "°De" })
                Assert.Equal(25.0, C(C(25, a, b), b, a), 9);
    }

    [Fact]
    public void Convert_DifferentCategories_Throws() =>
        Assert.Throws<ArgumentException>(() => C(1, "km", "kg"));

    [Fact]
    public void ConvertAll_ReturnsOthersInCategory()
    {
        var km = UnitConverter.Find("km")!;
        var all = UnitConverter.ConvertAll(1, km);
        Assert.DoesNotContain(all, c => c.Unit == km);
        Assert.All(all, c => Assert.Equal("Length", c.Category));
        Assert.Equal(UnitConverter.Units.Count(u => u.Category == "Length") - 1, all.Count);
        Assert.Equal(1000, all.First(c => c.Unit.Symbol == "m").Value, 6);
    }

    [Fact]
    public void Find_CaseSensitiveBeforeInsensitive()
    {
        Assert.Equal("Mb", UnitConverter.Find("Mb")!.Symbol);
        Assert.Equal("MB", UnitConverter.Find("MB")!.Symbol);
        Assert.Equal("Gb", UnitConverter.Find("Gb")!.Symbol);
        Assert.Equal("GB", UnitConverter.Find("GB")!.Symbol);
        Assert.Equal("KB", UnitConverter.Find("kB")!.Symbol);
        Assert.Equal("l", UnitConverter.Find("L")!.Symbol);
        Assert.Equal("ml", UnitConverter.Find("mL")!.Symbol);
    }

    [Theory]
    [InlineData("Kilometers", "km")]
    [InlineData("feet", "ft")]
    [InlineData("lbs", "lb")]
    [InlineData("celsius", "°C")]
    [InlineData("°f", "°F")]
    [InlineData("F", "°F")]
    [InlineData("kelvin", "K")]
    [InlineData("mph", "mph")]
    [InlineData("hours", "h")]
    public void Find_ByAliasOrName(string token, string symbol) => Assert.Equal(symbol, UnitConverter.Find(token)!.Symbol);

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("florb")]
    public void Find_Unknown_ReturnsNull(string token) => Assert.Null(UnitConverter.Find(token));

    [Fact]
    public void Parse_Simple()
    {
        var r = UnitConverter.Parse("5 km")!;
        Assert.Equal(5, r.Value);
        Assert.Equal("km", r.From.Symbol);
        Assert.Null(r.To);
    }

    [Fact]
    public void Parse_NoSpaceTemperature()
    {
        var r = UnitConverter.Parse("72°F")!;
        Assert.Equal(72, r.Value);
        Assert.Equal("°F", r.From.Symbol);
    }

    [Fact]
    public void Parse_WithTarget()
    {
        var r = UnitConverter.Parse("3.5 lbs to kg")!;
        Assert.Equal(3.5, r.Value);
        Assert.Equal("lb", r.From.Symbol);
        Assert.Equal("kg", r.To!.Symbol);
    }

    [Fact]
    public void Parse_InKeyword_DataUnits()
    {
        var r = UnitConverter.Parse("10 GB in MiB")!;
        Assert.Equal("GB", r.From.Symbol);
        Assert.Equal("MiB", r.To!.Symbol);
    }

    [Fact]
    public void Parse_MegabitVersusMegabyte()
    {
        Assert.Equal("Mb", UnitConverter.Parse("10 Mb")!.From.Symbol);
        Assert.Equal("MB", UnitConverter.Parse("10 MB")!.From.Symbol);
        var r = UnitConverter.Parse("10 MB to Mb")!;
        Assert.Equal("MB", r.From.Symbol);
        Assert.Equal("Mb", r.To!.Symbol);
    }

    [Theory]
    [InlineData("1,000 m", 1000)]
    [InlineData("-5 °C", -5)]
    [InlineData(".5 kg", 0.5)]
    [InlineData("+2 h", 2)]
    public void Parse_Numbers(string text, double value) => Assert.Equal(value, UnitConverter.Parse(text)!.Value);

    [Theory]
    [InlineData("100 °C -> °F", "°C", "°F")]
    [InlineData("5 kg = lb", "kg", "lb")]
    [InlineData("1 h to min", "h", "min")]
    public void Parse_Arrows(string text, string from, string to)
    {
        var r = UnitConverter.Parse(text)!;
        Assert.Equal(from, r.From.Symbol);
        Assert.Equal(to, r.To!.Symbol);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("5")]
    [InlineData("5 florb")]
    [InlineData("5 km to kg")]
    [InlineData("5 km to florb")]
    public void Parse_Invalid_ReturnsNull(string text) => Assert.Null(UnitConverter.Parse(text));

    [Fact]
    public void Parse_Minutes_Alone()
    {
        Assert.Equal("min", UnitConverter.Parse("10 min")!.From.Symbol);
    }

    [Fact]
    public void Parse_MinutesWord_Alone()
    {
        // "minutes" must not be mis-read as unit "m" followed by the "in" keyword.
        var r = UnitConverter.Parse("5 minutes");
        Assert.NotNull(r);
        Assert.Equal("min", r!.From.Symbol);
    }

    [Fact]
    public void Parse_MinutesWithTarget()
    {
        var r = UnitConverter.Parse("2 min to s");
        Assert.NotNull(r);
        Assert.Equal("min", r!.From.Symbol);
        Assert.Equal("s", r.To!.Symbol);
    }

    [Theory]
    [InlineData("°C", "°F")]
    [InlineData("°F", "°C")]
    [InlineData("K", "°C")]
    [InlineData("km", "mi")]
    [InlineData("mi", "km")]
    [InlineData("in", "cm")]
    [InlineData("kg", "lb")]
    [InlineData("lb", "kg")]
    [InlineData("l", "gal")]
    [InlineData("km/h", "mph")]
    [InlineData("MB", "MiB")]
    [InlineData("Mb", "MB")]
    [InlineData("°", "rad")]
    [InlineData("h", "min")]
    public void SmartTarget_Known(string from, string to) =>
        Assert.Equal(to, UnitConverter.SmartTarget(UnitConverter.Find(from)!).Symbol);

    [Fact]
    public void SmartTarget_AlwaysSameCategoryAndDifferent()
    {
        foreach (var u in UnitConverter.Units)
        {
            var t = UnitConverter.SmartTarget(u);
            Assert.Equal(u.Category, t.Category);
            Assert.NotEqual(u.Symbol, t.Symbol);
        }
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(1, "1")]
    [InlineData(1.5, "1.5")]
    [InlineData(1234.5678, "1,234.57")]
    [InlineData(0.123456, "0.1235")]
    [InlineData(1000000, "1,000,000")]
    [InlineData(1e-5, "1E-5")]
    [InlineData(2.5e12, "2.5E+12")]
    [InlineData(-3.25, "-3.25")]
    public void Format(double v, string expected) => Assert.Equal(expected, UnitConverter.Format(v));

    [Fact]
    public void Format_NonFinite() => Assert.Equal("—", UnitConverter.Format(double.NaN));

    [Fact]
    public void Conversion_Display() =>
        Assert.Equal("1,000 m", new Conversion("Length", 1000, UnitConverter.Find("m")!).Display);
}
