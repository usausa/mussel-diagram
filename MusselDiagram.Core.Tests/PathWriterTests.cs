namespace MusselDiagram;

using System.Collections.Immutable;
using System.Globalization;

using MusselDiagram.Internal;

public sealed class PathWriterTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(7, "7")]
    [InlineData(0.05, "0.05")]
    [InlineData(9.994, "9.99")]
    [InlineData(9.996, "10")]
    [InlineData(40.5, "40.5")]
    [InlineData(99.995, "100")]
    [InlineData(305, "305")]
    [InlineData(999.995, "1000")]
    [InlineData(6040.25, "6040.25")]
    [InlineData(9999.995, "10000")]
    [InlineData(70102.03, "70102.03")]
    [InlineData(99998.99, "99998.99")]
    [InlineData(99999, "99999")]
    [InlineData(99999.995, "100000")]
    [InlineData(1234567.89, "1234567.89")]
    [InlineData(100000000000000.5, "100000000000000.5")]
    [InlineData(1E15, "1000000000000000")]
    [InlineData(-0.005, "0")]
    [InlineData(-0.006, "-0.01")]
    [InlineData(-9.5, "-9.5")]
    [InlineData(-120, "-120")]
    [InlineData(-98765.43, "-98765.43")]
    [InlineData(-1234567.8, "-1234567.8")]
    [InlineData(-2E20, "-2E+20")]
    [InlineData(Double.NaN, "NaN")]
    public void ANumberIsWrittenInHundredths(double value, string expected) => Assert.Equal(expected, LinkRouting.Format(value));

    [Fact]
    public void EveryLengthOfNumberIsWrittenAsADecimalWouldBe()
    {
        var step = 0.013;
        for (var value = step; value < 1e13; value *= 1.0137)
        {
            foreach (var number in new[] { value, -value, Math.Floor(value), Math.Floor(value * 10) / 10 })
            {
                var expected = (decimal)Math.Floor((number * 100) + 0.5) / 100;
                Assert.Equal(expected.ToString("0.##", CultureInfo.InvariantCulture), LinkRouting.Format(number));
            }
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(20)]
    [InlineData(400)]
    public void AnyNumberOfPointsIsWritten(int count)
    {
        var points = Enumerable.Range(0, count).Select(static i => new DiagramPoint(i * 1234.25, i % 2 == 0 ? -i : i * 0.01)).ToImmutableArray();
        var expected = "M" + String.Join('L', points.Select(static x => FormattableString.Invariant($"{x.X:0.##},{x.Y:0.##}")));
        Assert.Equal(expected, LinkRouting.ToPath(points, DiagramLineForm.Orthogonal, 0, 0, 0));
    }

    [Fact]
    public void ATextLongerThanTheBufferIsWritten()
    {
        var writer = new PathWriter(stackalloc char[4]);
        writer.Append("ab");
        writer.Append(new string('c', 300));
        writer.Append('L', new DiagramPoint(1, -2));
        writer.Append("d");
        Assert.Equal("ab" + new string('c', 300) + "L1,-2d", writer.Finish());
    }
}
