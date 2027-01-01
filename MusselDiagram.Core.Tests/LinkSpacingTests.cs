namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

using static MusselDiagram.QueueContext;
using static MusselDiagram.TestDiagrams;

public sealed class LinkSpacingTests
{
    private static readonly DiagramWriteOptions Skip = new() { History = DiagramHistoryMode.Skip };

    private static readonly DiagramSchema Spaced = Schema with
    {
        GroupTypes = [.. Schema.GroupTypes.Select(static x => x with { Collapsible = x.Kind == DiagramGroupKind.Tree })],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved }]
    };

    [Fact]
    public void ALinkGivesWayToALinkOfOtherElementsThatIsAlreadyThere()
    {
        var diagram = Crossing();
        var first = Route(diagram, "ab");

        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal("100,25 350,25 350,125 600,125", Text(first));
        Assert.Equal(first, Route(diagram, "ab"));
        Assert.Equal("100,225 360,225 360,-75 600,-75", Text(Route(diagram, "cd")));
    }

    [Theory]
    [InlineData("a", "e")]
    [InlineData("f", "b")]
    public void LinksThatBranchOrMeetShareTheirLine(string source, string target)
    {
        var diagram = Crossing();
        diagram.Add(Node("f", 0, -100));

        diagram.Connect(Link("cd", source, target));

        Assert.Equal((350d, 350d), (Route(diagram, "cd")[1].X, Route(diagram, "cd")[2].X));
    }

    [Fact]
    public void ALinkIntoAnElementKeepsApartFromALinkOutOfIt()
    {
        var diagram = Crossing();

        diagram.Connect(Link("da", "e", "a"));

        Assert.Equal("600,225 340,225 340,25 100,25", Text(Route(diagram, "da")));
    }

    [Fact]
    public void TheSideWithFewerCrossingsIsTaken()
    {
        var diagram = Crossing();
        diagram.Add(Node("p", 800, -5));
        diagram.Add(Node("q", 800, 35));
        diagram.Connect(Link("pq", "p", "q") with { Route = Points("800,20 355,20 355,60 800,60"), RouteState = DiagramRouteState.Manual });

        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal("800,20 355,20 355,60 800,60", Text(Route(diagram, "pq")));
        Assert.Equal("100,225 340,225 340,-75 600,-75", Text(Route(diagram, "cd")));
    }

    [Fact]
    public void ALinkDoesNotCountItsFormerLine()
    {
        var diagram = Crossing();
        diagram.Add(Node("p", 800, -5));
        diagram.Add(Node("q", 800, 35));
        diagram.Connect(Link("pq", "p", "q") with { Route = Points("800,20 355,20 355,60 800,60"), RouteState = DiagramRouteState.Manual });
        diagram.Move(["d"], new DiagramPoint(0, 40));
        diagram.Connect(Link("cd", "c", "d"));
        Assert.Equal(340, Route(diagram, "cd")[1].X);
        diagram.Delete(["pq"]);

        diagram.Move(["d"], new DiagramPoint(0, -40));

        Assert.Equal("100,225 360,225 360,-75 600,-75", Text(Route(diagram, "cd")));
    }

    [Fact]
    public void ACurveThatBecomesOrthogonalOnTheSameLineIsInTheWay()
    {
        var diagram = Crossing(Spaced);
        diagram.Delete(["ab"]);
        diagram.Connect(Link("ab", "a", "b", type: "curve"));
        SetRoute(diagram, "ab", Points("100,25 350,25 350,125 600,125"));
        diagram.Connect(Link("cd", "c", "d"));
        Assert.Equal(350, Route(diagram, "cd")[1].X);
        diagram.Delete(["cd"]);

        diagram.Merge([(DiagramLink)diagram.Find("ab")! with { Look = new DiagramLinkLook { Form = DiagramLineForm.Orthogonal } }]);
        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal((350d, 360d), (Route(diagram, "ab")[1].X, Route(diagram, "cd")[1].X));
    }

    [Fact]
    public void SeveralLinksTakeTheNextFreeLines()
    {
        var diagram = Crossing();
        diagram.Connect(Link("cd", "c", "d"));
        diagram.Add(Node("g", 0, 300, type: "service"));
        diagram.Add(Node("h", 600, -200, type: "service"));

        diagram.Connect(Link("gh", "g", "h", "out", "in"));

        Assert.Equal("100,325 340,325 340,-175 600,-175", Text(Route(diagram, "gh")));
    }

    [Fact]
    public void WithoutAGridTheLinksKeepTheSpaceOfParallelLinks()
    {
        var diagram = Crossing(Spaced with { GridSize = 0 });

        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal("100,225 360,225 360,-75 600,-75", Text(Route(diagram, "cd")));
    }

    [Fact]
    public void WithoutRoomTheLinksStayOnTheSameLine()
    {
        var diagram = new Diagram(Spaced);
        diagram.Add(Node("a", 0, 0, type: "service"));
        diagram.Add(Node("b", 125, 100, type: "service"));
        diagram.Add(Node("c", 0, 200, type: "service"));
        diagram.Add(Node("d", 125, -100, type: "service"));
        diagram.Connect(Link("ab", "a", "b", "out", "in"));

        diagram.Connect(Link("cd", "c", "d", "out", "in"));

        Assert.Equal((110d, 110d), (Route(diagram, "ab")[1].X, Route(diagram, "cd")[1].X));
    }

    [Fact]
    public void OnlyTheLinkThatIsRoutedAgainChanges()
    {
        var diagram = Crossing();
        diagram.Connect(Link("cd", "c", "d"));
        var second = Route(diagram, "cd");

        diagram.Move(["a"], new DiagramPoint(0, 10));

        Assert.Equal(second, Route(diagram, "cd"));
        Assert.Equal("100,35 350,35 350,125 600,125", Text(Route(diagram, "ab")));

        diagram.Move(["b"], new DiagramPoint(20, 0));

        Assert.Equal(second, Route(diagram, "cd"));
        Assert.Equal("100,35 370,35 370,125 620,125", Text(Route(diagram, "ab")));
    }

    [Fact]
    public void ALinkRoutedLaterInTheChangeIsNotInTheWay()
    {
        var diagram = Crossing();
        diagram.Connect(Link("cd", "c", "d"));

        diagram.Move(["b", "d"], new DiagramPoint(20, 0));

        Assert.Equal("100,25 360,25 360,125 620,125", Text(Route(diagram, "ab")));
        Assert.Equal("100,225 370,225 370,-75 620,-75", Text(Route(diagram, "cd")));
    }

    [Fact]
    public void AProvisionalRouteIsNotInTheWay()
    {
        RunWith(static _ =>
        {
            var diagram = Crossing(Spaced with { LinkTypes = [.. Spaced.LinkTypes, new DiagramLinkType { Name = "slow", Router = new WaitingRouter() }] });
            diagram.Connect(Link("cd", "c", "d", type: "slow"));
            diagram.Delete(["ab"]);

            diagram.Connect(Link("ab", "a", "b"));

            Assert.Equal((DiagramRouteState.Provisional, 350d, 350d), (((DiagramLink)diagram.Find("cd")!).RouteState, Route(diagram, "cd")[1].X, Route(diagram, "ab")[1].X));
        });
    }

    [Fact]
    public void ALinkThatIsNoLongerCurvedIsInTheWay()
    {
        var diagram = new Diagram(Spaced);
        diagram.Add(Node("a", 0, 5));
        diagram.Add(Node("b", 600, 5));
        diagram.Add(Node("c", 200, -150));
        diagram.Add(Node("d", 350, 160));
        diagram.Connect(Link("ab", "a", "b", type: "curve"));
        diagram.Connect(Link("cd", "c", "d"));
        Assert.Equal(30, Route(diagram, "cd")[1].Y);
        diagram.Delete(["cd"]);
        diagram.Schema = Spaced with { LinkTypes = [.. Spaced.LinkTypes.Select(static x => x with { Form = DiagramLineForm.Orthogonal })] };

        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal(40, Route(diagram, "cd")[1].Y);
    }

    [Fact]
    public void UndoAndRedoPutTheRoutesBack()
    {
        var diagram = Crossing();
        diagram.Connect(Link("cd", "c", "d"));
        var before = Routes(diagram);

        diagram.Move(["a", "c"], new DiagramPoint(0, 30));
        var after = Routes(diagram);
        diagram.Undo();

        Assert.Equal(before, Routes(diagram));

        diagram.Redo();

        Assert.Equal(after, Routes(diagram));
    }

    [Fact]
    public void ASavedDiagramKeepsItsRoutesAndItsLinksGiveWayToThem()
    {
        var diagram = Crossing();
        diagram.Connect(Link("cd", "c", "d"));

        var loaded = new Diagram(Spaced);
        loaded.LoadJson(diagram.ToJson());

        Assert.Equal(Routes(diagram), Routes(loaded));
        diagram.Delete(["ab"]);
        loaded.Delete(["ab"]);
        diagram.Connect(Link("ab", "a", "b"));
        loaded.Connect(Link("ab", "a", "b"));
        Assert.Equal("100,25 350,25 350,125 600,125", Text(Route(loaded, "ab")));
        Assert.Equal(Routes(diagram), Routes(loaded));
    }

    [Fact]
    public void ALinkGivesWayToAHandmadeRouteThatStays()
    {
        var diagram = Crossing();
        diagram.Replace((DiagramLink)diagram.Find("ab")! with { Route = Points("100,25 380,25 380,125 600,125"), RouteState = DiagramRouteState.Manual });
        var hand = Route(diagram, "ab");
        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal(350, Route(diagram, "cd")[1].X);
        diagram.Move(["d"], new DiagramPoint(60, 0));

        Assert.Equal("100,225 390,225 390,-75 660,-75", Text(Route(diagram, "cd")));
        Assert.Equal(hand, Route(diagram, "ab"));
    }

    [Fact]
    public void AHiddenLinkIsNotInTheWay()
    {
        var diagram = new Diagram(Spaced);
        diagram.Add(Group("g", -20, -120, 740, 280));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("b", 600, 100, "g"));
        diagram.Add(Node("c", 0, 200));
        diagram.Add(Node("d", 600, 250));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        diagram.Move(["c"], new DiagramPoint(0, -200));

        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal("100,25 350,25 350,275 600,275", Text(Route(diagram, "cd")));
    }

    [Fact]
    public void TheMembersOfASetMoveTogether()
    {
        var diagram = Crossing();

        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("1", "c", "d"));
            diagram.Connect(Link("2", "c", "d"));
        }

        var (first, second) = (Route(diagram, "1"), Route(diagram, "2"));
        Assert.Equal((4, 4, 10d), (first.Length, second.Length, Math.Abs(first[1].X - second[1].X)));
        Assert.All([first, second], static x => Assert.True(Math.Abs(x[1].X - 350) >= 5));
        Assert.Equal((10d, 10d), (Math.Abs(first[0].Y - second[0].Y), Math.Abs(first[^1].Y - second[^1].Y)));
    }

    [Theory]
    [InlineData(1, 372, 100, 360)]
    [InlineData(2, 375, 100, 360)]
    [InlineData(2, 372, 100, 490)]
    [InlineData(2, 372, 200, 350)]
    [InlineData(3, 375, 100, 210)]
    public void ASetThatMovesKeepsItsLinksClearOfTheNodes(int count, double near, double width, double middle)
    {
        var diagram = new Diagram(Spaced);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 600, 200));
        diagram.Add(Node("near", 0, 0) with { Bounds = new DiagramRect(near, 90, width, 50) });
        diagram.Add(Node("far", 0, 0) with { Bounds = new DiagramRect(330 - width, 90, width, 50) });
        diagram.Add(Node("up", 300, -400));
        diagram.Add(Node("down", 300, 400));
        diagram.Connect(Link("line", "up", "down", type: "line"));

        using (diagram.BeginUpdate())
        {
            for (var i = 0; i < count; i++)
            {
                diagram.Connect(Link($"{i}", "a", "b"));
            }
        }

        double[] lines = [.. diagram.Snapshot.Links.Skip(1).Select(static x => x.Route[1].X)];
        Assert.Equal(middle, lines.Average());
        Assert.All(lines, x => Assert.True((x <= near - 10) || (x >= near + width + 10), $"{x}"));
        Assert.All(lines, x => Assert.True((x >= 340) || (x <= 320 - width), $"{x}"));
    }

    [Fact]
    public void ACurveThatGoesAroundGivesWay()
    {
        var diagram = new Diagram(Spaced);
        diagram.Add(Node("a", -400, 50, type: "service"));
        diagram.Add(Node("b", -150, 250, type: "service"));
        diagram.Add(Node("c", 0, 300, type: "service"));
        diagram.Add(Node("d", -600, 0, type: "service"));
        diagram.Connect(Link("ab", "a", "b", "bottom", "top"));

        diagram.Connect(Link("cd", "c", "d", "out", "in", "curve"));

        Assert.Equal(180, Route(diagram, "ab")[1].Y);
        Assert.Equal("100,325 120,325 120,190 -620,190 -620,25 -600,25", Text(Route(diagram, "cd")));
        Assert.False(Overlap(diagram, "cd", "ab"));
    }

    [Theory]
    [InlineData("curve", 30)]
    [InlineData("arrow", 40)]
    public void ACurveIsNotInTheWay(string type, double expected)
    {
        var diagram = new Diagram(Spaced);
        diagram.Add(Node("a", 0, 5));
        diagram.Add(Node("b", 600, 5));
        diagram.Add(Node("c", 200, -150));
        diagram.Add(Node("d", 350, 160));
        diagram.Connect(Link("ab", "a", "b", type: type));

        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal(expected, Route(diagram, "cd")[1].Y);
    }

    [Fact]
    public void TheRoutesOfTheApplicationStay()
    {
        var diagram = Crossing(Spaced with { Router = new FixedRouter() });

        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal("100,225 350,225 350,-75 600,-75", Text(Route(diagram, "cd")));
    }

    [Fact]
    public void ALinkInFrontOfANodeTakesTheOtherSide()
    {
        var diagram = Crossing();
        diagram.Add(Node("wall", 0, 0) with { Bounds = new DiagramRect(365, -20, 30, 30) });

        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal("100,225 340,225 340,-75 600,-75", Text(Route(diagram, "cd")));
    }

    [Fact]
    public void LinksFarApartAreFound()
    {
        var diagram = new Diagram(Spaced);
        diagram.Add(Node("a", -1e12, 0));
        diagram.Add(Node("b", 1e12 - 100, 100));
        diagram.Add(Node("c", -1e12, 200));
        diagram.Add(Node("d", 1e12 - 100, -100));

        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("cd", "c", "d"));

        Assert.Equal((0d, 10d), (Route(diagram, "ab")[1].X, Route(diagram, "cd")[1].X));
    }

    [Fact]
    public void TheRestOfTheRoutesGiveWayWhenTheyFollowLater()
    {
        RunWith(static context =>
        {
            var diagram = Crossing();
            diagram.RouteLimit = TimeSpan.Zero;
            diagram.BackgroundRouteLimit = TimeSpan.Zero;
            diagram.Add(Node("wall", 0, 0) with { Bounds = new DiagramRect(130, 170, 20, 80) });

            diagram.Connect(Link("cd", "c", "d"));

            Assert.Equal(DiagramRouteState.Provisional, ((DiagramLink)diagram.Find("cd")!).RouteState);
            while (context.Count > 0)
            {
                context.RunOne();
            }

            Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("cd")!).RouteState);
            Assert.False(Overlap(diagram, "cd", "ab"));
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void ADiagramMadeAnewGivesTheSameRoutes(int first)
    {
        var kept = 0;
        for (var seed = first; seed < first + 10; seed++)
        {
            var changes = new RandomChanges(seed, seed % 2 == 0, seed % 3 == 0, seed % 5 == 0);
            var diagram = changes.Diagram;
            for (var i = 0; i < 60; i++)
            {
                changes.Apply(1, i % 5 == 0 ? Skip : null);
                if (i % 6 == 0)
                {
                    diagram.Undo();
                }

                if (diagram.Snapshot.Nodes.IsEmpty)
                {
                    continue;
                }

                var node = diagram.Snapshot.Nodes[i % diagram.Snapshot.Nodes.Length];
                var before = diagram.Snapshot;
                kept += before.HasSegments ? 1 : 0;
                Move(diagram, node.Id);
                var other = new Diagram(diagram.Schema, before);
                Move(other, node.Id);
                Assert.Equal(Routes(other), Routes(diagram));
            }
        }

        Assert.InRange(kept, 30, Int32.MaxValue);

        static void Move(Diagram diagram, string id)
        {
            try
            {
                diagram.Move([id], new DiagramPoint(30, 20));
            }
            catch (DiagramException)
            {
            }
        }
    }

    [Theory]
    [InlineData(20, "0,0 348,0 348,100 700,100", "300,20 348,20 348,80 400,80", 340)]
    [InlineData(20, "0,0 352,0 352,100 700,100", "300,20 352,20 352,80 400,80", 360)]
    [InlineData(200, "0,0 300,0 300,100 700,100", "250,20 300,20 300,80 350,80|390,20 400,20 400,80 410,80|190,20 200,20 200,80 210,80", 300)]
    [InlineData(160, "0,0 320,0 320,100 700,100", "250,20 320,20 320,80 350,80|150,20 160,20 160,80 170,80", 480)]
    [InlineData(10, "0,0 350,0 350,100 700,100", "300,20 357,20 357,80 400,80", 350)]
    [InlineData(10, "0,0 350,0 350,100 700,100", "300,-49 350,-49 350,1 400,1", 350)]
    [InlineData(10, "0,0 350,0 350,100 700,100", "300,-48 350,-48 350,2 400,2|300,150 346,150 346,50 347,50|300,170 347,170 347,60 348,60", 340)]
    [InlineData(10, "0,0 322,0 322,100 700,100", "300,20 318,20 318,80 400,80", 330)]
    [InlineData(10, "0,0 318,0 318,100 700,100", "300,20 322,20 322,80 400,80", 310)]
    [InlineData(10, "0,0 350,0 350,100 700,100", "300,20 350,20 350,80 400,80|363,20 363,80 380,80 380,20|330,160 330,98 345,98 345,160", 370)]
    [InlineData(10, "0,0 350,0 350,100 700,100", "300,20 350,20 350,80 400,80|300,-50 355,-50 355,50 345,50", 340)]
    [InlineData(20, "0,0 348,0 348,100 700,100", "300,20 348,20 348,80 400,80|300,150 346,150 346,50 347,50", 360)]
    public void ASegmentMovesToTheNearestFreeLine(double grid, string route, string others, double expected)
    {
        var spaced = Space(route, others, grid, new RouteRoom(End(0, 0), End(700, 100), 10, 0, static _ => true));

        Assert.Equal((expected, expected), (spaced[1].X, spaced[2].X));
    }

    [Fact]
    public void ASetKeepsItsWidthFree()
    {
        const string route = "0,0 350,0 350,100 700,100";
        var spaced = Space(route, "300,20 357,20 357,80 400,80", 10, new RouteRoom(End(0, 0), End(700, 100), 10, 5, static _ => true));

        Assert.Equal(340, spaced[1].X);
    }

    [Theory]
    [InlineData(15, 0, 40)]
    [InlineData(5, 8, 40)]
    [InlineData(10, 0, 10)]
    public void AMovedSegmentKeepsTheStubs(double least, double depth, double expected)
    {
        const string others = "5,20 20,20 20,80 60,80|33,20 33,80 50,80 50,20";

        var spaced = Space("0,0 20,0 20,100 200,100", others, 10, new RouteRoom(End(0, 0, depth), End(200, 100), least, 0, static _ => true));
        var turned = Space("200,100 20,100 20,0 0,0", others, 10, new RouteRoom(End(200, 100), End(0, 0, depth), least, 0, static _ => true));

        Assert.Equal((expected, expected), (spaced[1].X, turned[1].X));
    }

    [Fact]
    public void AMovedSegmentStaysOnItsSideOfTheEnds()
    {
        const string others = "5,20 20,20 20,80 60,80|50,20 50,80 60,80 60,20";

        var spaced = Space("0,0 20,0 20,100 200,100", others, 50, new RouteRoom(End(0, 0), End(200, 100), 10, 0, static _ => true));

        Assert.Equal(100, spaced[1].X);
    }

    [Fact]
    public void AMovedSegmentKeepsClearOfTheEndElements()
    {
        const string others = "-90,60 -10,60 -10,300 -5,300|-90,80 -10,80 -10,300 -5,300|-90,40 -10,40 -10,300 -5,300|-90,100 -10,100 -10,300 -5,300";
        var box = new DiagramRect(-100, -25, 100, 50);
        var start = End(0, 0) with { Box = box };
        var end = End(-150, 200);

        var spaced = Space("0,0 20,0 20,60 -200,60 -200,200 -150,200", others, 20, new RouteRoom(start, end, 10, 0, static _ => true));
        var turned = Space("-150,200 -200,200 -200,60 20,60 20,0 0,0", others, 20, new RouteRoom(end, start, 10, 0, static _ => true));

        Assert.Equal((120d, 120d), (spaced[2].Y, turned[2].Y));
    }

    [Fact]
    public void AMovedSegmentLeavesRoomBetweenItsNeighbours()
    {
        const string others = "50,60 100,60 100,300 105,300|50,75 100,75 100,300 105,300";

        var spaced = Space("0,40 20,40 20,60 150,60 150,200 300,200", others, 15, new RouteRoom(End(0, 40), End(300, 200), 10, 0, static _ => true));

        Assert.Equal(90, spaced[2].Y);
    }

    private static ImmutableArray<DiagramPoint> Space(string route, string others, double grid, RouteRoom room)
    {
        var segments = new LinkSegments(SchemaIndex.For(Spaced));
        foreach (var (i, other) in others.Split('|').Index())
        {
            segments.Add(Link($"{i}", "a", "b") with { Route = Points(other) });
        }

        return new LinkSpacing(segments, grid, static _ => true, static _ => true).Space(Points(route), room);
    }

    private static LinkAnchor End(double x, double y, double depth = 0) =>
        new(new DiagramPoint(x, y), DiagramSide.Right, new DiagramRect(x - 10, y - 10, 10, 20), depth);

    private static Diagram Crossing(DiagramSchema? schema = null)
    {
        var diagram = new Diagram(schema ?? Spaced);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 600, 100));
        diagram.Add(Node("c", 0, 200));
        diagram.Add(Node("d", 600, -100));
        diagram.Add(Node("e", 600, 200));
        diagram.Connect(Link("ab", "a", "b"));
        return diagram;
    }

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;

    private static string[] Routes(Diagram diagram) => [.. diagram.Snapshot.Links.Select(static x => $"{x.Id}: {Text(x.Route)}")];

    private static bool Overlap(Diagram diagram, string first, string second) =>
        Lines(diagram, first).Any(x => Lines(diagram, second).Any(y => (x.IsLevel == y.IsLevel) && (Math.Abs(x.At - y.At) < 5) && (Math.Min(x.To, y.To) - Math.Max(x.From, y.From) > 1)));

    private static IEnumerable<(bool IsLevel, double At, double From, double To)> Lines(Diagram diagram, string id) =>
        Route(diagram, id).Zip(Route(diagram, id).Skip(1), static (a, b) => a.Y.Equals(b.Y) ? (true, a.Y, Math.Min(a.X, b.X), Math.Max(a.X, b.X)) : (false, a.X, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)));

    private sealed class WaitingRouter : IDiagramRouter
    {
        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken) =>
            new TaskCompletionSource<DiagramRouteResult>().Task.WaitAsync(cancellationToken);
    }

    private sealed class FixedRouter : IDiagramRouter
    {
        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            var (start, end) = (request.Source.Position, request.Target.Position);
            return Task.FromResult(new DiagramRouteResult { Points = [start, start with { X = 350 }, end with { X = 350 }, end] });
        }
    }
}
