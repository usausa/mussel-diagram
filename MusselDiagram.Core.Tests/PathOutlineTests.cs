namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class PathOutlineTests
{
    [Theory]
    [InlineData("M0,0L1,0L1,1L0,1Z")]
    [InlineData("M0 0 1 0 1 1 0 1z")]
    [InlineData("m0,0 1,0 0,1 -1,0")]
    [InlineData("M0,0H1V1H0Z")]
    [InlineData("\tM 0 0 h 1\r\nv 1 h -1 v -1 ")]
    [InlineData("M0-0h+1v1.e0h-10e-1Z")]
    [InlineData("M0,0H1V1H0L0.5")]
    [InlineData("M0,0H1V1H0 x L9,9")]
    public void TheLinesOfAPathAreItsEdges(string path)
    {
        Assert.Equal([Edge(0, 0, 1, 0), Edge(1, 0, 1, 1), Edge(1, 1, 0, 1), Edge(0, 1, 0, 0)], PathOutline.Read(path));
    }

    [Theory]
    [InlineData("M0.5,0H1V1M0,0.5H0.25V1")]
    [InlineData("M0.5,0H1V1ZM0,0.5H0.25V1Z")]
    [InlineData("m0.5,0h0.5v1zm-0.5,0.5h0.25v0.5")]
    public void EveryPartOfAPathIsClosed(string path)
    {
        Assert.Equal([Edge(0.5, 0, 1, 0), Edge(1, 0, 1, 1), Edge(1, 1, 0.5, 0), Edge(0, 0.5, 0.25, 0.5), Edge(0.25, 0.5, 0.25, 1), Edge(0.25, 1, 0, 0.5)], PathOutline.Read(path));
    }

    [Fact]
    public void APathGoesOnFromItsStartAfterItWasClosed()
    {
        Assert.Equal([Edge(0.5, 0, 1, 0), Edge(1, 0, 1, 1), Edge(1, 1, 0.5, 0), Edge(0.5, 0, 0.5, 1), Edge(0.5, 1, 0.5, 0)], PathOutline.Read("M0.5,0H1V1Zv1"));
    }

    [Theory]
    [InlineData("M0,0C0,1 1,1 1,0", 0, 0.5, 0.75)]
    [InlineData("m0,0c0,1 1,1 1,0", 0, 0.5, 0.75)]
    [InlineData("M0,0C0,1 1,1 1,0S2,-1 2,0", 1, 1.5, -0.75)]
    [InlineData("m0,0c0,1 1,1 1,0s1,-1 1,0", 1, 1.5, -0.75)]
    [InlineData("M0,0S1,1 1,0", 0, 0.5, 0.375)]
    [InlineData("M0,0C0,1 1,1 1,0S2,-1 2,0S3,1 3,0", 2, 2.5, 0.75)]
    [InlineData("M0,0Q0.5,1 1,0", 0, 0.5, 0.5)]
    [InlineData("m0,0q0.5,1 1,0", 0, 0.5, 0.5)]
    [InlineData("M0,0Q0.5,1 1,0T2,0", 1, 1.5, -0.5)]
    [InlineData("m0,0q0.5,1 1,0t1,0t1,0", 2, 2.5, 0.5)]
    [InlineData("M0,0T1,1", 0, 0.25, 0.25)]
    [InlineData("M0,0C0,1 1,1 1,0T2,1", 1, 1.25, 0.25)]
    [InlineData("M0,0Q0.5,1 1,0S2,1 2,0", 1, 1.5, 0.375)]
    public void ACurveBecomesShortEdges(string path, int curve, double x, double y)
    {
        var edges = PathOutline.Read(path);

        Assert.Equal(new DiagramPoint(x, y), edges[(curve * 16) + 7].To);
        Assert.Equal((0, 0), (edges[^1].To.X, edges[^1].To.Y));
        Assert.All(edges.Zip(edges.Skip(1)), static x => Assert.Equal(x.First.To, x.Second.From));
    }

    [Fact]
    public void ACurveBendsToItsPointsInTheirOrder()
    {
        Assert.Equal(new DiagramPoint(0.245, 0.415), PathOutline.Read("M0,0C0.32,0.64 0.64,0.96 1.28,0.64")[3].To);
    }

    [Theory]
    [InlineData(false, true, 0.5, 0.5, 16)]
    [InlineData(true, false, 0.5, 0.5, 48)]
    [InlineData(false, false, 1, 0, 16)]
    [InlineData(true, true, 1, 0, 48)]
    public void AnArcGoesTheWayItsFlagsSay(bool large, bool sweep, double centerX, double centerY, int count)
    {
        var edges = PathOutline.Read($"M0.5,0A0.5,0.5 0 {(large ? 1 : 0)} {(sweep ? 1 : 0)} 1,0.5");

        Assert.Equal(count + 1, edges.Length);
        Assert.Equal(new DiagramPoint(1, 0.5), edges[^1].From);
        Assert.All(edges, x => Assert.Equal(0.5, Distance(x.From, new DiagramPoint(centerX, centerY)), 4));
        var turn = Math.Sign(((edges[0].To.X - centerX) * (0 - centerY)) - ((edges[0].To.Y - centerY) * (0.5 - centerX)));
        Assert.Equal(sweep ? -1 : 1, turn);
    }

    [Theory]
    [InlineData("M.5 0a.5.5 0 01 0 1 .5.5 0 010-1z")]
    [InlineData("M0.5,0A0.1,0.1 0 1 1 0.5,1A-0.2,0.2 0 0 1 0.5,0")]
    [InlineData("M0.5,0A0.1,0.1 0 1 1 0.5,1A0.2,-0.2 0 0 1 0.5,0")]
    [InlineData("M0.5,0a.5,.5,30,1,1,0,1a.5,.5,-30,0,1,0,-1")]
    public void AnArcTooSmallForItsEndsGrows(string path)
    {
        var edges = PathOutline.Read(path);

        Assert.Equal(64, edges.Length);
        Assert.All(edges, static x => Assert.Equal(0.5, Distance(x.From, new DiagramPoint(0.5, 0.5)), 4));
        Assert.Equal((new DiagramPoint(1, 0.5), new DiagramPoint(0.5, 1), new DiagramPoint(0, 0.5)), (edges[16].From, edges[32].From, edges[48].From));
    }

    [Fact]
    public void AnArcTurnsWithItsEllipse()
    {
        var (sin, cos) = Math.SinCos(Math.PI / 6);

        var edges = PathOutline.Read("M0.9330127,0.75A0.5,0.2 30 0 1 0.0669873,0.25Z");

        Assert.Equal(33, edges.Length);
        Assert.All(edges, x =>
        {
            var (dx, dy) = (x.From.X - 0.5, x.From.Y - 0.5);
            Assert.Equal(1, Math.Pow(((dx * cos) + (dy * sin)) / 0.5, 2) + Math.Pow(((dy * cos) - (dx * sin)) / 0.2, 2), 3);
        });
        Assert.Equal((0.4, 0.6732), (Math.Round(edges[16].From.X, 4), Math.Round(edges[16].From.Y, 4)));
    }

    [Theory]
    [InlineData("M0,0A0,1 0 0 1 1,1Z")]
    [InlineData("M0,0A1,0 0 0 1 1,1Z")]
    [InlineData("M0,0A1e-320,1 0 0 1 1,1Z")]
    public void AnArcWithoutARadiusIsALine(string path)
    {
        Assert.Equal([Edge(0, 0, 1, 1), Edge(1, 1, 0, 0)], PathOutline.Read(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("Z")]
    [InlineData("1,1")]
    [InlineData("L1,1L0,1")]
    [InlineData("M0")]
    [InlineData("M0.5,0.5")]
    [InlineData("M0,0M1,1")]
    [InlineData("M0.5,0.5A1,1 0 0 1 0.5,0.5")]
    [InlineData("M0,0A1,1 0 2 1 1,1")]
    public void APathThatDrawsNothingHasNoEdges(string path)
    {
        Assert.Empty(PathOutline.Read(path));
    }

    [Theory]
    [InlineData("M0,0H1V1H1e999M0.5,0.5V1")]
    [InlineData("M0,0H1V1V1e999M0.5,0.5V1")]
    public void EdgesBeyondTheRangeOfNumbersAreLeftOut(string path)
    {
        Assert.Equal([Edge(0, 0, 1, 0), Edge(1, 0, 1, 1), Edge(0.5, 0.5, 0.5, 1), Edge(0.5, 1, 0.5, 0.5)], PathOutline.Read(path));
    }

    private static OutlineEdge Edge(double fromX, double fromY, double toX, double toY) => new(new DiagramPoint(fromX, fromY), new DiagramPoint(toX, toY));

    private static double Distance(DiagramPoint from, DiagramPoint to) => Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
}
