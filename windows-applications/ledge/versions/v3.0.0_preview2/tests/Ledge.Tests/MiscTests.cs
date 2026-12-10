using Ledge.Core;

namespace Ledge.Tests;

public class CpuUsageCalculatorTests
{
    [Fact]
    public void FirstSample_ReturnsNull() => Assert.Null(new CpuUsageCalculator().Next(10, 100, 100));

    [Fact]
    public void ComputesBusyPercent()
    {
        var c = new CpuUsageCalculator();
        c.Next(0, 0, 0);
        // delta: idle 50, kernel 100 (includes idle), user 100 => total 200, busy 150
        Assert.Equal(75.0, c.Next(50, 100, 100)!.Value, 6);
    }

    [Fact]
    public void FullyIdle_IsZero()
    {
        var c = new CpuUsageCalculator();
        c.Next(0, 0, 0);
        Assert.Equal(0.0, c.Next(100, 100, 0)!.Value, 6);
    }

    [Fact]
    public void FullyBusy_Is100()
    {
        var c = new CpuUsageCalculator();
        c.Next(0, 0, 0);
        Assert.Equal(100.0, c.Next(0, 50, 50)!.Value, 6);
    }

    [Fact]
    public void NoElapsedTime_IsZero()
    {
        var c = new CpuUsageCalculator();
        c.Next(5, 5, 5);
        Assert.Equal(0.0, c.Next(5, 5, 5));
    }

    [Fact]
    public void UsesDeltasBetweenSuccessiveSamples()
    {
        var c = new CpuUsageCalculator();
        c.Next(0, 0, 0);
        c.Next(50, 100, 100);
        // second delta: idle 0, kernel 50, user 50 => 100% busy
        Assert.Equal(100.0, c.Next(50, 150, 150)!.Value, 6);
    }
}

public class BytesTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1, "1 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1.0 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048576, "1.0 MB")]
    [InlineData(5.5 * 1073741824, "5.5 GB")]
    [InlineData(1099511627776, "1.0 TB")]
    [InlineData(1125899906842624, "1024.0 TB")]
    public void Format(double bytes, string expected) => Assert.Equal(expected, Bytes.Format(bytes));
}
