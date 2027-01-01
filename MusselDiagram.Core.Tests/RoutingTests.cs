namespace MusselDiagram;

using MusselDiagram.Internal;

using static MusselDiagram.QueueContext;
using static MusselDiagram.TestDiagrams;

public sealed class RoutingTests
{
    private static readonly EventHandler<DiagramChangedEventArgs> Fail = static (_, _) => throw new InvalidOperationException();

    [Fact]
    public void RoutesGoAroundNodesTheSameWayEachTime()
    {
        var first = CreateBlocked();
        var second = CreateBlocked();

        var route = Route(first, "ab");

        Assert.Equal(new DiagramPoint(100, 25), route[0]);
        Assert.Equal(new DiagramPoint(400, 25), route[^1]);
        Assert.False(OrthogonalRouter.Crosses(route, new DiagramRect(190, -60, 70, 170)));
        Assert.True(route.Length > 2);
        Assert.Equal(route, Route(second, "ab"));
    }

    [Fact]
    public void BendsOfSimpleRoutesLieOnTheGrid()
    {
        var onGrid = new Diagram(Schema);
        var free = new Diagram(Schema with { GridSize = 0 });
        foreach (var diagram in new[] { onGrid, free })
        {
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 403, 100));
            diagram.Connect(Link("ab", "a", "b"));
        }

        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(250, 25), new DiagramPoint(250, 125), new DiagramPoint(403, 125)], Route(onGrid, "ab"));
        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(251.5, 25), new DiagramPoint(251.5, 125), new DiagramPoint(403, 125)], Route(free, "ab"));
    }

    [Fact]
    public void BendsStayInTheMiddleWhenNoGridLineIsBetweenTheStubs()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0) with { Bounds = new DiagramRect(0, 0, 101, 50) });
        diagram.Add(Node("b", 145, 60));

        diagram.Connect(Link("ab", "a", "b"));

        Assert.Equal([new DiagramPoint(101, 25), new DiagramPoint(123, 25), new DiagramPoint(123, 85), new DiagramPoint(145, 85)], Route(diagram, "ab"));
    }

    [Theory]
    [InlineData("0,0 Right|200,100 Top", "20,0 200,80")]
    [InlineData("5,0 Right|200,105 Top", "30,0 200,80")]
    [InlineData("5,0 Right|27,105 Top", "25,0 27,80")]
    [InlineData("5,0 Right|24,105 Top", "30,0 24,80")]
    [InlineData("0,83 Right|205,105 Top", "20,83 205,85")]
    [InlineData("0,86 Right|205,105 Top", "20,86 205,80")]
    [InlineData("0,0 Right|45,50 Left", "20,0 20,50")]
    [InlineData("0,0 Right|65,50 Left", "20,0 40,50")]
    [InlineData("3,0 Right|45,50 Left", "23,0 25,50")]
    [InlineData("3,0 Right|5,50 Right", "30,0 30,50")]
    public void TheStubsReachTheNextGridLineWhereTheOtherEndLeavesRoom(string ends, string expected)
    {
        var anchors = ends.Split('|').Select(static x => x.Split(' ')).Select(static x => new Internal.LinkAnchor(Points(x[0])[0], Enum.Parse<DiagramSide>(x[1]), default)).ToArray();

        var (start, end) = Internal.LinkRouting.Outs(anchors[0], anchors[1], 20, 20, 0, 10);

        Assert.Equal(expected, Text([start, end]));
    }

    [Theory]
    [InlineData(false, "100,25 585,25 585,225 605,225")]
    [InlineData(true, "605,225 585,225 585,25 100,25")]
    public void AStubStaysShortWhereANodeIsOnTheNextGridLine(bool reversed, string expected)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 605, 200));
        diagram.Add(Node("wall", 0, 0) with { Bounds = new DiagramRect(472, 180, 100, 90) });

        diagram.Connect(reversed ? Link("ab", "b", "a") : Link("ab", "a", "b"));

        Assert.Equal(expected, Text(Route(diagram, "ab")));
    }

    [Fact]
    public void CurvesThatTurnBackGoBelowWhenTheyDoNotAllFitBetweenTheElements()
    {
        var diagram = new Diagram(Schema with { LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved }] });
        diagram.Add(Node("a", 0, 0, type: "service"));
        diagram.Add(Node("b", -300, 75, type: "service"));

        diagram.Connect(Link("1", "a", "b", "out", "in", "curve"));
        Assert.Equal("100,25 120,25 120,60 -320,60 -320,100 -300,100", Text(Route(diagram, "1")));

        diagram.Connect(Link("2", "b", "a", "in", "out", "curve"));
        Assert.Equal(160, Route(diagram, "1").Max(static x => x.Y));
        Assert.Equal(150, Route(diagram, "2").Max(static x => x.Y));
        Assert.All([Route(diagram, "1"), Route(diagram, "2")], static x => Assert.DoesNotContain(x, static y => (y.Y > 50) && (y.Y < 75)));
    }

    [Fact]
    public void ACurvedLoopFromAPortStaysRound()
    {
        var diagram = new Diagram(Schema with { LinkTypes = [new DiagramLinkType { Name = "arrow", AllowSelf = true }, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved, AllowSelf = true, AllowDuplicate = true }] });
        diagram.Add(Node("a", 0, 0, type: "service"));

        diagram.Connect(Link("in", "a", "a", "in", null, "curve"));
        diagram.Connect(Link("out", "a", "a", "out", null, "curve"));

        Assert.Equal(["0,25 -66.88,25 37.5,109.58 37.5,50", "100,25 166.88,25 62.5,-59.58 62.5,0"], [Text(Route(diagram, "in")), Text(Route(diagram, "out"))]);
    }

    [Theory]
    [InlineData("out", "out", 0, 200, "100,25 120,25 120,225 100,225")]
    [InlineData("out", "out", 40, 200, "100,25 160,25 160,225 140,225")]
    [InlineData("out", "out", -53, 200, "100,25 120,25 120,225 47,225")]
    [InlineData("in", "in", -47, 200, "0,25 -70,25 -70,225 -47,225")]
    [InlineData("in", "in", 40, 200, "0,25 -20,25 -20,225 40,225")]
    [InlineData("top", "top", 200, -40, "25,0 25,-60 225,-60 225,-40")]
    [InlineData("top", "top", 200, 40, "25,0 25,-20 225,-20 225,40")]
    [InlineData("bottom", "bottom", 200, 40, "50,54 50,120 250,120 250,94")]
    [InlineData("bottom", "bottom", 200, -40, "50,54 50,80 250,80 250,14")]
    public void LinksBetweenPortsOfTheSameSideTurnBeyondBothElements(string source, string target, double x, double y, string expected)
    {
        var diagram = Pair(x, y);

        diagram.Connect(Link("ab", "a", "b", source, target));

        Assert.Equal(expected, Text(Route(diagram, "ab")));
    }

    [Theory]
    [InlineData("out", "in", 107, 200, "100,25 103.5,25 103.5,225 107,225")]
    [InlineData("out", "in", 110, 200, "100,25 105,25 105,225 110,225")]
    [InlineData("out", "in", 120, 200, "100,25 110,25 110,225 120,225")]
    [InlineData("bottom", "top", 200, 60, "50,54 50,57 225,57 225,60")]
    public void LinksThroughANarrowGapTurnBetweenTheElements(string source, string target, double x, double y, string expected)
    {
        var diagram = Pair(x, y);

        diagram.Connect(Link("ab", "a", "b", source, target));

        Assert.Equal(expected, Text(Route(diagram, "ab")));
    }

    [Fact]
    public void RoutesNeverRunAlongTheSidesTheyLeaveFrom()
    {
        var ports = new[] { ("in", DiagramSide.Left), ("out", DiagramSide.Right), ("top", DiagramSide.Top), ("bottom", DiagramSide.Bottom) };
        var routes =
            from source in ports
            from target in ports
            from x in new double[] { -250, -150, -140, -130, -125, -100, -75, -50, -25, 0, 25, 50, 75, 100, 130, 140, 150, 250 }
            from y in new double[] { -200, -100, -90, -85, -75, -54, -50, -25, 0, 25, 29, 50, 54, 75, 85, 90, 100, 200 }
            where (Math.Abs(x) >= 130) || (Math.Abs(y) >= 85)
            select (source, target, x, y);

        Assert.All(routes, static at =>
        {
            var (source, target, x, y) = at;
            var diagram = Pair(x, y);

            diagram.Connect(Link("ab", "a", "b", source.Item1, target.Item1));

            var route = Route(diagram, "ab");
            Assert.True((LinkEnds.Ahead(source.Item2, route[0], route[1]) > 0) && (LinkEnds.Ahead(target.Item2, route[^1], route[^2]) > 0), Text(route));
            Assert.False(OrthogonalRouter.Crosses(route, Bounds(diagram, "a")) || OrthogonalRouter.Crosses(route, Bounds(diagram, "b")), Text(route));
        });
    }

    [Theory]
    [InlineData("out", "out", 200, 25, "100,25 190,25 190,10 320,10 320,50 300,50")]
    [InlineData("out", "out", 200, -25, "100,25 190,25 190,40 320,40 320,0 300,0")]
    [InlineData("in", "in", 200, 25, "0,25 -20,25 -20,60 180,60 180,50 200,50")]
    [InlineData("top", "top", 75, 120, "25,0 25,-20 110,-20 110,100 100,100 100,120")]
    [InlineData("out", "out", 120, 25, "100,25 240,25 240,50 220,50")]
    public void ALinkKeepsAwayFromTheEdgesOfItsEndsWhereThereIsRoom(string source, string target, double x, double y, string expected)
    {
        var diagram = Pair(x, y);

        diagram.Connect(Link("ab", "a", "b", source, target));

        Assert.Equal(expected, Text(Route(diagram, "ab")));
    }

    [Theory]
    [InlineData("80,240,120,80 220,330,60,90", "0.out>0.bottom 1.out>0.in", "280,375 300,375 300,320 210,320 210,330 60,330 60,280 80,280")]
    [InlineData("590,430,60,40 620,480,70,60 520,330,100,90", "1.bottom>2.bottom 0.bottom>1.bottom", "620,474 620,560 655,560 655,544")]
    public void ALinkThatMovesOffAnotherKeepsAwayFromTheEdgesOfItsEndsWhereThereIsRoom(string nodes, string links, string expected)
    {
        var diagram = new Diagram(Schema);
        foreach (var (index, node) in nodes.Split(' ').Index())
        {
            double[] at = [.. node.Split(',').Select(static x => Double.Parse(x, CultureInfo.InvariantCulture))];
            diagram.Add(Node($"{index}", 0, 0, type: "service") with { Bounds = new DiagramRect(at[0], at[1], at[2], at[3]) });
        }

        using (diagram.BeginUpdate())
        {
            foreach (var link in links.Split(' '))
            {
                var ends = link.Split('.', '>');
                diagram.Connect(Link(link, ends[0], ends[2], ends[1], ends[3]));
            }
        }

        Assert.Equal(expected, Text(diagram.Snapshot.Links[^1].Route));
    }

    [Theory]
    [InlineData("out", "out", 200, 25, false)]
    [InlineData("out", "in", 100, 200, false)]
    [InlineData("out", "in", 110, 200, true)]
    [InlineData("out", "top", 75, 200, false)]
    [InlineData("out", "top", 85, 200, true)]
    [InlineData("bottom", "in", 50, 200, false)]
    [InlineData("bottom", "in", 60, 200, true)]
    public void RoutesOverTheBudgetWaitWhenTheSimpleRouteRunsAlongASide(string source, string target, double x, double y, bool isRouted)
    {
        RunWith(_ =>
        {
            var diagram = Pair(x, y);
            diagram.RouteLimit = TimeSpan.Zero;

            diagram.Connect(Link("ab", "a", "b", source, target));

            Assert.Equal(isRouted ? DiagramRouteState.Routed : DiagramRouteState.Provisional, ((DiagramLink)diagram.Find("ab")!).RouteState);
        });
    }

    [Fact]
    public void RoutesAroundNodesTurnOnTheGrid()
    {
        var wall = new DiagramRect(183, -37, 94, 121);
        var onGrid = new Diagram(Schema);
        var free = new Diagram(Schema with { GridSize = 0 });
        foreach (var diagram in new[] { onGrid, free })
        {
            diagram.Add(Node("a", 0, -5));
            diagram.Add(Node("b", 400, -5));
            diagram.Add(Node("wall", 0, 0) with { Bounds = wall });
            diagram.Connect(Link("ab", "a", "b"));
        }

        var route = Route(onGrid, "ab");
        Assert.True(route.Length > 2);
        Assert.False(OrthogonalRouter.Crosses(route, wall));
        Assert.All(route, static x => Assert.Equal((0d, 0d), (x.X % 10, x.Y % 10)));
        Assert.Contains(Route(free, "ab"), static x => (x.Y % 10) != 0);
    }

    [Fact]
    public void RouteWithoutAWayAroundCrossesTheNodes()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Add(Node("wall", 110, -500) with { Bounds = new DiagramRect(110, -500, 280, 1000) });

        diagram.Connect(Link("ab", "a", "b"));

        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(400, 25)], Route(diagram, "ab"));
        Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("ab")!).RouteState);
    }

    [Fact]
    public void LinksCrossingAChangedNodeAreRoutedAgain()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Add(Node("c", 200, 300));
        diagram.Add(Node("d", 0, 600));
        diagram.Add(Node("e", 400, 600));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("de", "d", "e"));
        var far = diagram.Find("de");

        diagram.Move(["c"], new DiagramPoint(0, -300));

        Assert.True(Route(diagram, "ab").Length > 2);
        Assert.Same(far, diagram.Find("de"));

        diagram.Delete(["c"]);

        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(400, 25)], Route(diagram, "ab"));
    }

    [Fact]
    public void ResizeChangesTheBoundsAndTheLinks()
    {
        var diagram = new Diagram(Schema with
        {
            GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content }]
        });
        diagram.Add(Group("vpc", 0, 0, 600, 400));
        diagram.Add(Node("a", 40, 80, "vpc"));
        diagram.Add(Node("b", 400, 80, "vpc"));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Add(new DiagramGroup { Id = "fit", Type = "fit", Bounds = new DiagramRect(1000, 0, 100, 100) });
        var version = diagram.Snapshot.Version;

        diagram.Resize("a", new DiagramRect(40, 80, 200, 100));
        Assert.Equal(new DiagramRect(40, 80, 200, 100), Bounds(diagram, "a"));
        Assert.Equal([new DiagramPoint(240, 105), new DiagramPoint(400, 105)], Route(diagram, "ab"));

        diagram.Resize("vpc", new DiagramRect(0, 0, 100, 100));
        Assert.Equal(new DiagramRect(0, 0, 520, 200), Bounds(diagram, "vpc"));

        diagram.Resize("fit", new DiagramRect(0, 0, 10, 10));
        Assert.Equal(version + 2, diagram.Snapshot.Version);
        Assert.Throws<DiagramException>(() => diagram.Resize("a", new DiagramRect(0, 0, 0, 10)));
        Assert.Throws<DiagramException>(() => diagram.Resize("ab", new DiagramRect(0, 0, 10, 10)));
    }

    [Fact]
    public void ReconnectMovesOneEnd()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Add(Node("s", 0, 300, type: "service"));
        diagram.Connect(Link("ab", "a", "b"));
        DiagramChangedEventArgs? change = null;
        diagram.Changed += (_, e) => change = e;

        diagram.Reconnect("ab", DiagramLinkEndSide.Target, new DiagramLinkEnd("s", "in"));

        var link = (DiagramLink)diagram.Find("ab")!;
        Assert.Equal(new DiagramLinkEnd("s", "in"), link.Target);
        Assert.Equal(new DiagramPoint(0, 325), link.Route[^1]);
        Assert.Equal(DiagramChangeParts.Ends | DiagramChangeParts.Route, change!.GetChanges("ab"));
        Assert.Throws<DiagramException>(() => diagram.Reconnect("ab", DiagramLinkEndSide.Source, new DiagramLinkEnd("s", "missing")));
        Assert.Throws<DiagramException>(() => diagram.Reconnect("a", DiagramLinkEndSide.Source, new DiagramLinkEnd("b")));
    }

    [Fact]
    public void CurvedLinksHaveTwoControlPoints()
    {
        var diagram = new Diagram(Schema with { LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved, TargetMarker = DiagramMarker.None }] });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));

        diagram.Connect(Link("ab", "a", "b", type: "curve"));

        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(250, 25), new DiagramPoint(250, 25), new DiagramPoint(400, 25)], Route(diagram, "ab"));
        Assert.Equal("M100,25C250,25 250,25 400,25", diagram.GetLinkGeometry("ab")!.Path);
    }

    [Theory]
    [InlineData(-300, 200, null, "100,25 120,25 120,130 -320,130 -320,225 -300,225")]
    [InlineData(-300, 20, null, "100,25 120,25 120,90 -320,90 -320,45 -300,45")]
    [InlineData(-300, 200, "-120,60,40,120", "100,25 120,25 120,190 -320,190 -320,225 -300,225")]
    [InlineData(300, 200, null, "100,25 241.42,25 158.58,225 300,225")]
    public void ACurveThatHasToTurnBackGoesAroundTheElements(double x, double y, string? wall, string expected)
    {
        var diagram = new Diagram(Schema with { LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved }] });
        diagram.Add(Node("a", 0, 0, type: "service"));
        diagram.Add(Node("b", x, y, type: "service"));
        if (wall is not null)
        {
            diagram.Add(Node("wall", 0, 0) with { Bounds = Rect(wall) });
        }

        diagram.Connect(Link("ab", "a", "b", "out", "in", "curve"));

        Assert.Equal(expected, Text(Route(diagram, "ab")));
        Assert.Equal(x > 0, diagram.GetLinkGeometry("ab")!.Path.Contains('C', StringComparison.Ordinal));
        Assert.Equal(x < 0, diagram.GetLinkGeometry("ab")!.Path.StartsWith("M100,25L110,25Q120,25 120,35", StringComparison.Ordinal));
    }

    [Fact]
    public void ACurveReachesOutAtMostTheRangeOfBoxesFromItsEnds()
    {
        var diagram = new Diagram(Schema with { LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved, TargetMarker = DiagramMarker.None }] });
        diagram.Add(Node("a", 1e12 - 100, 0, type: "service"));
        diagram.Add(Node("b", -1e12, 1e12 - 50, type: "service"));

        diagram.Connect(Link("ab", "a", "b", "out", "out", "curve"));

        Assert.Equal([new DiagramPoint(1e12, 25), new DiagramPoint(2e12, 25), new DiagramPoint(100, 1e12 - 25), new DiagramPoint(-1e12 + 100, 1e12 - 25)], Route(diagram, "ab"));
    }

    [Fact]
    public void ACurveFromPortsThatStandOutStaysInsideTheRouteRange()
    {
        var outward = new DiagramNodeType
        {
            Name = "outward",
            Ports =
            [
                new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left, Offset = 10 },
                new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right, Offset = 10 }
            ]
        };
        var upright = new DiagramNodeType
        {
            Name = "upright",
            Ports =
            [
                new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Top, Offset = 10 },
                new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Bottom, Offset = 10 }
            ]
        };
        var diagram = new Diagram(Schema with
        {
            NodeTypes = [.. Schema.NodeTypes, outward, upright],
            LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved, TargetMarker = DiagramMarker.None }]
        });
        diagram.Add(Node("a", 1e12 - 100, 0, type: "outward"));
        diagram.Add(Node("b", -1e12, 1e12 - 50, type: "outward"));
        diagram.Add(Node("c", 0, 1e12 - 50, type: "upright"));
        diagram.Add(Node("d", 1e12 - 100, -1e12, type: "upright"));

        diagram.Connect(Link("ab", "a", "b", "out", "out", "curve"));
        diagram.Connect(Link("cd", "c", "d", "out", "out", "curve"));

        Assert.Equal([new DiagramPoint(1e12 + 10, 25), new DiagramPoint(2e12, 25), new DiagramPoint(110, 1e12 - 25), new DiagramPoint(-1e12 + 110, 1e12 - 25)], Route(diagram, "ab"));
        Assert.Equal([new DiagramPoint(50, 1e12 + 10), new DiagramPoint(50, 2e12), new DiagramPoint(1e12 - 50, 60), new DiagramPoint(1e12 - 50, -1e12 + 60)], Route(diagram, "cd"));
    }

    [Fact]
    public void SynchronousRoutersGiveTheRouteAtOnce()
    {
        var router = new FixedRouter();
        var diagram = new Diagram(Schema with { Router = router });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Add(Node("c", 200, 300));

        diagram.Connect(Link("ab", "a", "b"));
        router.Error = "No way";
        diagram.Connect(Link("bc", "b", "c"));

        var request = Assert.Single(router.Requests, x => x.Source.Position == new DiagramPoint(100, 25));
        Assert.Equal(DiagramSide.Right, request.Source.Direction);
        Assert.Equal([new DiagramRect(200, 300, 100, 50)], request.Obstacles);
        Assert.Equal("arrow", request.LinkType!.Name);
        Assert.Equal(10, request.GridSize);
        var ab = (DiagramLink)diagram.Find("ab")!;
        Assert.Equal(DiagramRouteState.Routed, ab.RouteState);
        Assert.Equal(FixedRouter.Points, ab.Route);
        var bc = (DiagramLink)diagram.Find("bc")!;
        Assert.Equal(DiagramRouteState.Failed, bc.RouteState);
        Assert.Equal("No way", bc.RouteError);
        Assert.Equal(4, bc.Route.Length);
    }

    [Fact]
    public void RoutersThatFailAtOnceGiveFailedRoutes()
    {
        IDiagramRouter[] routers =
        [
            new AnsweringRouter(static () => throw new InvalidOperationException("Broken")),
            new AnsweringRouter(static () => Task.FromException<DiagramRouteResult>(new InvalidOperationException("Broken"))),
            new AnsweringRouter(static () => null!),
            new AnsweringRouter(static () => Task.FromResult<DiagramRouteResult>(null!)),
            new AnsweringRouter(static () => Task.FromResult(new DiagramRouteResult())),
            new AnsweringRouter(static () => Task.FromResult(new DiagramRouteResult { Points = [new DiagramPoint(Double.NaN, 25), new DiagramPoint(400, 25)] })),
            new AnsweringRouter(static () => Task.FromResult(new DiagramRouteResult { Points = [new DiagramPoint(100, 25), new DiagramPoint(1e308, 25), new DiagramPoint(400, 25)] }))
        ];

        var errors = new List<string?>();
        foreach (var router in routers)
        {
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));

            diagram.Connect(Link("ab", "a", "b"));

            Assert.Equal(DiagramRouteState.Failed, LinkOf(diagram).RouteState);
            Assert.NotNull(diagram.ToJson());
            errors.Add(LinkOf(diagram).RouteError);
        }

        Assert.Equal(["Broken", "Broken"], errors[..2]);
    }

    [Theory]
    [InlineData(2e12, DiagramRouteState.Routed)]
    [InlineData(2.000001e12, DiagramRouteState.Failed)]
    public void ARouterPointIsKeptUpToTheEdgeOfTheRouteRange(double x, DiagramRouteState expected)
    {
        var diagram = new Diagram(Schema with { Router = new AnsweringRouter(() => Task.FromResult(new DiagramRouteResult { Points = [new DiagramPoint(100, 25), new DiagramPoint(x, 25), new DiagramPoint(400, 25)] })) });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));

        diagram.Connect(Link("ab", "a", "b"));

        Assert.Equal(expected, LinkOf(diagram).RouteState);
    }

    [Fact]
    public void ARouteReplacedWithPointsOutsideTheRangeIsRoutedAgain()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Connect(Link("ab", "a", "b"));
        var routed = LinkOf(diagram).Route;

        diagram.Replace(LinkOf(diagram) with { Route = [routed[0], new DiagramPoint(5e12, 25), routed[^1]] });

        Assert.Equal(routed, LinkOf(diagram).Route);
    }

    [Fact]
    public void ReplacingABoxReroutesItsLinksOnlyWhenTheirEndsCanMove()
    {
        var router = new FixedRouter();
        var diagram = new Diagram(Schema with { Router = router });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Connect(Link("ab", "a", "b"));
        var asked = router.Requests.Count;

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "Web", Locked = true, Look = new DiagramBoxLook { Fill = "#ffeecc" } });
        var kept = router.Requests.Count;
        diagram.Replace((DiagramNode)diagram.Find("a")! with { Bounds = new DiagramRect(0, 40, 100, 50) });

        Assert.Equal(asked, kept);
        Assert.Equal(asked + 1, router.Requests.Count);
    }

    [Fact]
    public void AsynchronousRoutesReplaceTheSimpleRoute()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));
            Assert.Equal(DiagramRouteState.Provisional, LinkOf(diagram).RouteState);

            router.Complete(0, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.Equal(3, LinkOf(diagram).Route.Length);
            diagram.Undo();
            Assert.False(diagram.Snapshot.Contains("ab"));
            diagram.Redo();
            Assert.Equal(3, LinkOf(diagram).Route.Length);
        });
    }

    [Fact]
    public void ARouteOfALayoutTakesThePlaceOfTheAnswerOfTheRouter()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));
            var route = Route(diagram, "ab");

            var arranging = diagram.ArrangeAsync(new RouteLayout(route), cancellationToken: TestContext.Current.CancellationToken);
            router.Complete(0, [route[0], new DiagramPoint(250, 100), route[^1]]);
            context.RunOne();

            Assert.True(arranging.IsCompletedSuccessfully);
            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.Equal(route, Route(diagram, "ab"));
        });
    }

    [Fact]
    public void LinksThatWaitForTheirRoutesAreShiftedWhenTheRoutesArrive()
    {
        RunWith(static context =>
        {
            ImmutableArray<DiagramPoint> points = [new(100, 25), new(200, 25), new(200, 100), new(300, 100), new(300, 25), new(400, 25)];
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Connect(Link("ba", "b", "a"));
            Assert.Equal((3, true), (router.Count, router.Tokens[0].IsCancellationRequested));
            Assert.Equal((DiagramRouteState.Provisional, new DiagramPoint(100, 20)), (LinkOf(diagram).RouteState, Route(diagram, "ab")[0]));

            router.Complete(1, points);
            router.Complete(2, points);
            context.RunOne();
            context.RunOne();

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.Equal([new(100, 20), new(205, 20), new(205, 95), new(295, 95), new(295, 20), new(400, 20)], Route(diagram, "ab"));
            Assert.Equal([new(400, 30), new(305, 30), new(305, 105), new(195, 105), new(195, 30), new(100, 30)], Route(diagram, "ba"));
        });
    }

    [Fact]
    public void ADiagramMadeFromASnapshotAsksForItsProvisionalRoutes()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var first = new Diagram(Schema with { Router = router });
            first.Add(Node("a", 0, 0));
            first.Add(Node("b", 400, 0));
            first.Connect(Link("ab", "a", "b"));

            var second = new Diagram(first.Schema, first.Snapshot);

            Assert.Equal(2, router.Count);
            router.Complete(1, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();
            Assert.Equal(DiagramRouteState.Routed, LinkOf(second).RouteState);
        });
    }

    [Fact]
    public void RoutesThatArriveLaterDoNotMarkAnUnchangedDiagramModified()
    {
        RunWith(static context =>
        {
            ImmutableArray<DiagramPoint> points = [new(100, 25), new(250, 100), new(400, 25)];
            var router = new ManualRouter();
            var first = new Diagram(Schema with { Router = router });
            first.Add(Node("a", 0, 0));
            first.Add(Node("b", 400, 0));
            first.Connect(Link("ab", "a", "b"));
            var json = first.ToJson();

            var copy = new Diagram(first.Schema, first.Snapshot);
            router.Complete(1, points);
            context.RunOne();
            var loaded = new Diagram(first.Schema);
            loaded.LoadJson(json);
            router.Complete(2, points);
            context.RunOne();
            first.MarkSaved();
            router.Complete(0, points);
            context.RunOne();
            var unchanged = (copy.IsModified, loaded.IsModified, first.IsModified);
            first.Move(["b"], new DiagramPoint(0, 50));
            router.Complete(router.Count - 1, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 75)]);
            context.RunOne();

            Assert.Equal((false, false, false), unchanged);
            Assert.Equal(DiagramRouteState.Routed, LinkOf(loaded).RouteState);
            Assert.True(first.IsModified);
        });
    }

    [Theory]
    [InlineData("g")]
    [InlineData("a")]
    public void RoutesThatArriveBeforeAnUndoLeaveTheSavedContentUnmodified(string id)
    {
        RunWith(context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Group("g", 0, 300, 200, 100));
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));
            diagram.MarkSaved();
            diagram.Replace((DiagramBox)diagram.Find(id)! with { Label = "Renamed" });
            router.Complete(router.Count - 1, [new(100, 25), new(250, 100), new(400, 25)]);
            context.RunOne();
            var renamed = diagram.IsModified;

            diagram.Undo();

            Assert.Equal((true, false), (renamed, diagram.IsModified));
            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
        });
    }

    [Fact]
    public void RoutesThatARouterGivesAtOnceDoNotMarkANewDiagramModified()
    {
        RunWith(static _ =>
        {
            var waiting = new Diagram(Schema with { Router = new ManualRouter() });
            waiting.Add(Node("a", 0, 0));
            waiting.Add(Node("b", 400, 0));
            waiting.Connect(Link("ab", "a", "b"));

            var copy = new Diagram(Schema with { Router = new FixedRouter() }, waiting.Snapshot);

            Assert.Equal((DiagramRouteState.Routed, false), (LinkOf(copy).RouteState, copy.IsModified));
        });
    }

    [Fact]
    public void LateRoutesAreThrownAwayWhenTheEndsMoved()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Move(["b"], new DiagramPoint(0, 200));
            Assert.Equal(2, router.Count);
            Assert.True(router.Tokens[0].IsCancellationRequested);
            Assert.False(router.Tokens[1].IsCancellationRequested);
            var version = diagram.Snapshot.Version;

            router.Complete(0, [new DiagramPoint(0, 0), new DiagramPoint(1, 1)]);
            context.RunOne();
            Assert.Equal(version, diagram.Snapshot.Version);

            router.Complete(1, [new DiagramPoint(100, 25), new DiagramPoint(250, 225), new DiagramPoint(400, 225)]);
            context.RunOne();
            Assert.Equal(new DiagramPoint(250, 225), LinkOf(diagram).Route[1]);
            Assert.Equal(2, router.Count);
        });
    }

    [Fact]
    public void LateRoutesDoNotReachVersionsOfAnotherForm()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b") with { Look = new DiagramLinkLook { Form = DiagramLineForm.Straight } });
            diagram.Replace(LinkOf(diagram) with { Look = new DiagramLinkLook { Form = DiagramLineForm.Orthogonal } });

            router.Complete(router.Count - 1, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();
            Assert.Equal(3, LinkOf(diagram).Route.Length);

            diagram.Undo();

            Assert.Equal(DiagramLineForm.Straight, LinkOf(diagram).Look?.Form);
            Assert.Equal(2, LinkOf(diagram).Route.Length);
        });
    }

    [Fact]
    public void RoutesWaitingAtUndoAreAskedForAgainAtRedo()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));

            diagram.Undo();

            Assert.True(router.Tokens[0].IsCancellationRequested);

            diagram.Redo();

            Assert.Equal(2, router.Count);
            Assert.Equal(DiagramRouteState.Provisional, LinkOf(diagram).RouteState);
            router.Complete(1, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();
            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.Equal(3, LinkOf(diagram).Route.Length);
        });
    }

    [Fact]
    public void RoutesThatArriveInAnUpdateWaitUntilItEnds()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));
            diagram.ClearHistory();
            diagram.MarkSaved();
            var scope = diagram.BeginUpdate();

            router.Complete(0, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();
            var inside = LinkOf(diagram).RouteState;
            scope.Dispose();
            context.RunOne();

            Assert.Equal(DiagramRouteState.Provisional, inside);
            Assert.Equal((DiagramRouteState.Routed, 3, false, false), (LinkOf(diagram).RouteState, LinkOf(diagram).Route.Length, diagram.IsModified, diagram.CanUndo));
        });
    }

    [Fact]
    public void RoutesThatArriveInAnUpdateAreHeldInsteadOfPostedAgain()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));
            var scope = diagram.BeginUpdate();

            router.Complete(0, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();
            var waiting = context.Count;
            scope.Dispose();
            context.RunOne();

            Assert.Equal((0, DiagramRouteState.Routed), (waiting, LinkOf(diagram).RouteState));
        });
    }

    [Fact]
    public void RoutesOverTheBudgetInAnUpdateFollowAfterItWithoutBeingPostedAgain()
    {
        RunWith(static context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            var scope = diagram.BeginUpdate();
            diagram.Connect(Link("ab", "a", "b"));

            context.RunOne();
            var waiting = context.Count;
            scope.Dispose();
            context.RunOne();

            Assert.Equal((0, DiagramRouteState.Routed), (waiting, LinkOf(diagram).RouteState));
        });
    }

    [Fact]
    public void RoutesAskedForInAWriteArriveWhenAChangedHandlerThrows()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Changed += Fail;

            Assert.Throws<InvalidOperationException>(() => diagram.Connect(Link("ab", "a", "b")));
            diagram.Changed -= Fail;
            router.Complete(0, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
        });
    }

    [Fact]
    public void RoutesOverTheBudgetFollowWhenAChangedHandlerThrows()
    {
        RunWith(static context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Changed += Fail;

            Assert.Throws<InvalidOperationException>(() => diagram.Connect(Link("ab", "a", "b")));
            diagram.Changed -= Fail;
            context.RunOne();

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
        });
    }

    [Fact]
    public void ProvisionalRoutesAreAskedForAgainAtRedoWhenAChangedHandlerThrows()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Undo();
            diagram.Changed += Fail;

            Assert.Throws<InvalidOperationException>(diagram.Redo);
            diagram.Changed -= Fail;
            Assert.Equal(2, router.Count);
            router.Complete(1, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
        });
    }

    [Fact]
    public void LoadedRoutesFollowWhenAChangedHandlerThrows()
    {
        RunWith(static context =>
        {
            var json = CreateBlocked().ToJson().Replace("\"route\":", "\"ignored\":", StringComparison.Ordinal);
            var router = new ManualRouter();
            var asked = new Diagram(Schema with { Router = router });
            var budgeted = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };
            asked.Changed += Fail;
            budgeted.Changed += Fail;

            Assert.Throws<InvalidOperationException>(() => asked.LoadJson(json));
            Assert.Throws<InvalidOperationException>(() => budgeted.LoadJson(json));
            asked.Changed -= Fail;
            budgeted.Changed -= Fail;
            router.Complete(0, [new DiagramPoint(100, 25), new DiagramPoint(250, 100), new DiagramPoint(400, 25)]);
            context.RunOne();
            context.RunOne();

            Assert.Equal((DiagramRouteState.Routed, DiagramRouteState.Routed), (LinkOf(asked).RouteState, LinkOf(budgeted).RouteState));
        });
    }

    [Fact]
    public void ManyNodesAcrossTheWayKeepTheSimpleRoute()
    {
        var nodes = Enumerable.Range(0, 23_200).Select(static i => Node($"n{i}", 0, 0) with { Bounds = new DiagramRect(30 * i, 30 * i, 20, 20) }).ToArray();
        var first = nodes[0].Bounds;
        var last = nodes[^1].Bounds;
        var start = new LinkAnchor(new DiagramPoint(first.Right, first.Y + 10), DiagramSide.Right, first);
        var end = new LinkAnchor(new DiagramPoint(last.X, last.Y + 10), DiagramSide.Left, last);

        var route = OrthogonalRouter.Route(start, end, 20, 10, new ObstacleIndex(nodes), nodes[0].Id, nodes[^1].Id, 10, false);

        Assert.Equal(LinkRouting.Orthogonal(start, end, 20, 0, 10), route);
    }

    [Fact]
    public void AnEndBoxedInByNodesIsSeparatedFromTheOtherEnd()
    {
        List<DiagramRect> closed = [new(0, 0, 100, 30), new(0, 70, 100, 30), new(0, 0, 30, 100), new(70, 0, 30, 100)];
        List<DiagramRect> open = [new(0, 0, 100, 30), new(0, 70, 100, 30), new(0, 0, 30, 100)];
        var region = new DiagramRect(-110, -110, 320, 320);
        var inside = new DiagramPoint(50, 50);

        Assert.True(OrthogonalRouter.Separated(inside, new DiagramPoint(400, 50), closed, region, 10));
        Assert.False(OrthogonalRouter.Separated(inside, new DiagramPoint(60, 50), closed, region, 10));
        Assert.False(OrthogonalRouter.Separated(inside, new DiagramPoint(400, 50), open, region, 10));
    }

    [Fact]
    public void ALinkToAnEndBoxedInByNodesKeepsTheSimpleRoute()
    {
        DiagramNode[] nodes =
        [
            Node("s", 0, 200) with { Bounds = new DiagramRect(0, 200, 40, 40) },
            Node("t", 300, 200) with { Bounds = new DiagramRect(300, 200, 40, 40) },
            Node("top", 240, 150) with { Bounds = new DiagramRect(240, 150, 160, 20) },
            Node("bottom", 240, 270) with { Bounds = new DiagramRect(240, 270, 160, 20) },
            Node("left", 240, 150) with { Bounds = new DiagramRect(240, 150, 20, 140) },
            Node("right", 380, 150) with { Bounds = new DiagramRect(380, 150, 20, 140) }
        ];
        var start = new LinkAnchor(new DiagramPoint(40, 220), DiagramSide.Right, nodes[0].Bounds);
        var end = new LinkAnchor(new DiagramPoint(300, 220), DiagramSide.Left, nodes[1].Bounds);

        var route = OrthogonalRouter.Route(start, end, 20, 10, new ObstacleIndex(nodes), "s", "t", 10, false);

        Assert.Equal(LinkRouting.Orthogonal(start, end, 20, 0, 10), route);
    }

    [Theory]
    [InlineData(DiagramSide.Right, DiagramSide.Left, 20, 10, 0, "0,0,100,50 -300,0,100,50", "100,25 120,25 120,60 -320,60 -320,25 -300,25")]
    [InlineData(DiagramSide.Right, DiagramSide.Left, 20, 0, 0, "0,0,100,50 -300,0,100,50", "100,25 120,25 120,50 -320,50 -320,25 -300,25")]
    [InlineData(DiagramSide.Right, DiagramSide.Right, 20, 10, 0, "-10,-100,100,50 0,0,100,10 0,14,100,30", "90,-75 120,-75 120,5 100,5")]
    [InlineData(DiagramSide.Right, DiagramSide.Top, 20, 10, 5, "0,0,100,50 130,-50,100,60", "100,25 120,25 120,-70 180,-70 180,-50")]
    [InlineData(DiagramSide.Top, DiagramSide.Bottom, 20, 10, 0, "0,0,100,50 0,200,100,50", "50,0 50,-20 110,-20 110,270 50,270 50,250")]
    [InlineData(DiagramSide.Bottom, DiagramSide.Left, 40, 10, 0, "0,0,100,50 -200,-150,100,50", "50,50 50,90 -240,90 -240,-125 -200,-125")]
    [InlineData(DiagramSide.Left, DiagramSide.Right, 20, 10, 0, "0,0,100,50 300,0,100,50 180,-800,40,1650", "0,25 -20,25 -20,860 420,860 420,25 400,25")]
    public void RoutesAroundElementsTurnAtTheEndsOfTheirStubs(DiagramSide source, DiagramSide target, double stub, double margin, double spread, string boxes, string expected) =>
        Assert.Equal(expected, Text(Route(source, target, stub, margin, spread, boxes)));

    [Theory]
    [InlineData(DiagramSide.Right, DiagramSide.Left, 20, 10, 0, "0,0,100,50 -300,-200,100,50 125,-100,50,60", "100,25 110,25 110,-140 -320,-140 -320,-175 -300,-175")]
    [InlineData(DiagramSide.Right, DiagramSide.Left, 20, 10, 0, "0,0,100,10 130,0,100,10 0,14,100,30", "100,5 130,5")]
    [InlineData(DiagramSide.Right, DiagramSide.Left, 20, 10, 5, "0,0,100,50 -300,0,100,50 130,-100,50,250", "100,25 110,25 110,60 -320,60 -320,25 -300,25")]
    [InlineData(DiagramSide.Right, DiagramSide.Top, 40, 10, 0, "0,0,100,50 -200,-150,100,50 120,-250,10,150", "100,25 110,25 110,-190 -150,-190 -150,-150")]
    [InlineData(DiagramSide.Top, DiagramSide.Bottom, 40, 10, 0, "370,110,60,50 0,20,70,50 200,20,100,70", "400,110 400,100 35,100 35,70")]
    [InlineData(DiagramSide.Bottom, DiagramSide.Top, 20, 10, 0, "100,0,10,50 0,80,60,50 114,0,60,50", "105,50 105,70 30,70 30,80")]
    public void RoutesTurnBeforeTheEndOfAStubWithoutRoom(DiagramSide source, DiagramSide target, double stub, double margin, double spread, string boxes, string expected) =>
        Assert.Equal(expected, Text(Route(source, target, stub, margin, spread, boxes)));

    [Fact]
    public void AShortStubStillGoesAroundANode()
    {
        var diagram = new Diagram(Schema with { LinkTypes = [new DiagramLinkType { Name = "arrow", StubLength = 5 }] });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });

        diagram.Connect(Link("ab", "a", "b"));

        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "ab"), Bounds(diagram, "x")));
    }

    [Fact]
    public void RoutesOverTheBudgetFollowInSteps()
    {
        RunWith(static context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Add(Node("c", 0, 300));
            diagram.Add(Node("d", 400, 300));
            using (diagram.BeginUpdate())
            {
                diagram.Connect(Link("ab", "a", "b"));
                diagram.Connect(Link("cd", "c", "d"));
            }

            Assert.Equal(DiagramRouteState.Provisional, LinkOf(diagram).RouteState);
            Assert.Equal(2, LinkOf(diagram).Route.Length);
            Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("cd")!).RouteState);
            var version = diagram.Snapshot.Version;

            context.RunOne();

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.True(LinkOf(diagram).Route.Length > 2);
            Assert.Equal(version + 1, diagram.Snapshot.Version);
            diagram.Undo();
            Assert.Empty(diagram.Snapshot.Links);
            diagram.Redo();
            Assert.True(LinkOf(diagram).Route.Length > 2);
        });
    }

    [Fact]
    public void BuiltInRoutesThatFollowLaterDoNotMarkASavedDiagramModified()
    {
        RunWith(static context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Connect(Link("ab", "a", "b"));
            diagram.MarkSaved();

            context.RunOne();

            Assert.Equal((DiagramRouteState.Routed, false), (LinkOf(diagram).RouteState, diagram.IsModified));
        });
    }

    [Fact]
    public void EachStepLeavesTheRestForTheNextStep()
    {
        RunWith(static context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero, BackgroundRouteLimit = TimeSpan.Zero, PublishInterval = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Add(Node("c", 0, 300));
            diagram.Add(Node("d", 400, 300));
            diagram.Add(Node("y", 200, 250) with { Bounds = new DiagramRect(200, 250, 50, 150) });
            using (diagram.BeginUpdate())
            {
                diagram.Connect(Link("ab", "a", "b"));
                diagram.Connect(Link("cd", "c", "d"));
            }

            context.RunOne();

            Assert.Single(diagram.Snapshot.Links, static x => x.RouteState == DiagramRouteState.Provisional);

            context.RunOne();

            Assert.All(diagram.Snapshot.Links, static x => Assert.True((x.RouteState == DiagramRouteState.Routed) && (x.Route.Length > 2)));
        });
    }

    [Fact]
    public void RoutesThatFollowLaterReachLinksReplacedWhileTheyWait()
    {
        RunWith(static context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero, BackgroundRouteLimit = TimeSpan.Zero, PublishInterval = TimeSpan.FromHours(1) };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Add(Node("c", 0, 300));
            diagram.Add(Node("d", 400, 300));
            diagram.Add(Node("y", 200, 250) with { Bounds = new DiagramRect(200, 250, 50, 150) });
            using (diagram.BeginUpdate())
            {
                diagram.Connect(Link("ab", "a", "b"));
                diagram.Connect(Link("cd", "c", "d"));
            }

            context.RunOne();
            foreach (var link in diagram.Snapshot.Links.ToArray())
            {
                diagram.Replace(link with { Locked = true });
            }

            context.RunOne();

            Assert.All(diagram.Snapshot.Links, static x => Assert.True(x.Locked && (x.RouteState == DiagramRouteState.Routed) && (x.Route.Length > 2)));
        });
    }

    [Theory]
    [InlineData(400, 0, "in", null, true)]
    [InlineData(400, 0, "in", 44d, false)]
    [InlineData(400, 0, "in", 38d, false)]
    [InlineData(0, 200, "out", null, true)]
    [InlineData(40, 200, "out", null, true)]
    [InlineData(105, 200, "top", null, true)]
    [InlineData(95, 200, "top", null, false)]
    public void ParallelLinksOverTheBudgetWaitWhereTheyNeedMoreRoom(double x, double y, string port, double? wall, bool isRouted)
    {
        var expected = new Diagram(Schema);
        Connect(expected);
        RunWith(context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };

            Connect(diagram);

            Assert.All(diagram.Snapshot.Links, link => Assert.Equal(isRouted ? DiagramRouteState.Routed : DiagramRouteState.Provisional, link.RouteState));
            while (context.Count > 0)
            {
                context.RunOne();
            }

            Assert.Equal(expected.Snapshot.Links.Select(static link => link.Route), diagram.Snapshot.Links.Select(static link => link.Route));
        });

        void Connect(Diagram diagram)
        {
            diagram.Add(Node("a", 0, 0, type: "service"));
            diagram.Add(Node("b", x, y, type: "service"));
            if (wall is { } top)
            {
                diagram.Add(Node("wall", 200, top));
            }

            using (diagram.BeginUpdate())
            {
                diagram.Connect(Link("1", "a", "b", "out", port));
                diagram.Connect(Link("2", "a", "b", "out", port));
                diagram.Connect(Link("3", "a", "b", "out", port));
            }
        }
    }

    [Fact]
    public void AWaitingRouteIsLaidAgainWhenLinksComeBesideIt()
    {
        RunWith(static context =>
        {
            var expected = new Diagram(Schema);
            AddNodes(expected);
            expected.Connect(Link("ab", "a", "b", "out", "in"));
            var alone = Route(expected, "ab");
            expected.Connect(Link("beside", "a", "b"));
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero, BackgroundRouteLimit = TimeSpan.Zero, PublishInterval = TimeSpan.FromHours(1) };
            AddNodes(diagram);
            using (diagram.BeginUpdate())
            {
                diagram.Connect(Link("ab", "a", "b", "out", "in"));
                diagram.Connect(Link("cd", "c", "d"));
            }

            context.RunOne();
            diagram.Connect(Link("beside", "a", "b"));
            diagram.PublishInterval = TimeSpan.Zero;
            while (context.Count > 0)
            {
                context.RunOne();
            }

            Assert.NotEqual(alone, Route(expected, "ab"));
            Assert.All(expected.Snapshot.Links, x => Assert.Equal(x.Route, Route(diagram, x.Id)));
        });

        static void AddNodes(Diagram diagram)
        {
            diagram.Add(Node("a", 0, 0, type: "service"));
            diagram.Add(Node("b", 400, 0, type: "service"));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Add(Node("c", 0, 300));
            diagram.Add(Node("d", 400, 300));
            diagram.Add(Node("y", 200, 250) with { Bounds = new DiagramRect(200, 250, 50, 150) });
        }
    }

    [Fact]
    public void AnAnswerForALinkThatNoLongerHasTheRouterIsNotUsed()
    {
        RunWith(static context =>
        {
            var router = new ManualRouter();
            var diagram = new Diagram(Schema with { LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "asked", Router = router }] }) { RouteLimit = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Connect(Link("ab", "a", "b", type: "asked"));
            router.Complete(0, [new(100, 25), new(400, 25)]);
            Assert.True(SpinWait.SpinUntil(() => context.Count > 0, TimeSpan.FromSeconds(10)));

            diagram.Replace(LinkOf(diagram) with { Type = "arrow" });
            while (context.Count > 0)
            {
                context.RunOne();
            }

            Assert.Equal(1, router.Count);
            Assert.Equal(Route(CreateBlocked(), "ab"), Route(diagram, "ab"));
        });
    }

    [Fact]
    public void LinksThatComeBackAfterALaterRouteRunInParallel()
    {
        RunWith(static context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("c", 0, 300));
            diagram.Add(Node("d", 400, 300));
            diagram.Add(Node("y", 200, 250) with { Bounds = new DiagramRect(200, 250, 50, 150) });
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Connect(Link("beside", "a", "b"));
            diagram.Connect(Link("cd", "c", "d"));
            using (diagram.BeginUpdate())
            {
                diagram.Replace((DiagramLink)diagram.Find("beside")! with { Target = new DiagramLinkEnd("d") });
                diagram.Move(["y"], new DiagramPoint(0, 10));
            }

            context.RunOne();
            diagram.Undo();
            diagram.Move(["a", "b"], new DiagramPoint(0, 10));

            Assert.Equal((30, 40), (Route(diagram, "ab")[0].Y, Route(diagram, "beside")[0].Y));
        });
    }

    [Fact]
    public void WaitingRoutesThatANewNodeBlocksAreRoutedAgain()
    {
        RunWith(static context =>
        {
            var blocker = OnDetour(Route(CreateBlocked(), "ab"));
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero, BackgroundRouteLimit = TimeSpan.Zero, PublishInterval = TimeSpan.FromHours(1) };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Add(Node("c", 0, 300));
            diagram.Add(Node("d", 400, 300));
            diagram.Add(Node("y", 200, 250) with { Bounds = new DiagramRect(200, 250, 50, 150) });
            using (diagram.BeginUpdate())
            {
                diagram.Connect(Link("ab", "a", "b"));
                diagram.Connect(Link("cd", "c", "d"));
            }

            context.RunOne();
            diagram.Add(Node("z", 0, 0) with { Bounds = blocker });
            context.RunOne();

            Assert.Equal(DiagramRouteState.Provisional, LinkOf(diagram).RouteState);
            Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("cd")!).RouteState);

            context.RunOne();

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.False(OrthogonalRouter.Crosses(Route(diagram, "ab"), blocker));
        });
    }

    [Fact]
    public void RoutesFromLaterStepsStayOutOfStepsWithOtherNodes()
    {
        RunWith(static context =>
        {
            var blocker = OnDetour(Route(CreateBlocked(), "ab"));
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
            diagram.Add(Node("w", 0, 0) with { Bounds = blocker });
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Move(["w"], new DiagramPoint(0, 1000));
            context.RunOne();

            diagram.Undo();
            context.RunOne();

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.False(OrthogonalRouter.Crosses(Route(diagram, "ab"), blocker));
        });
    }

    [Fact]
    public void SkipChangesLeaveTheRoutesOfOlderStepsForLater()
    {
        RunWithoutContext(static () =>
        {
            var diagram = new Diagram(Schema);
            using (diagram.BeginUpdate(new DiagramWriteOptions { History = DiagramHistoryMode.Skip }))
            {
                diagram.Add(Node("a", 0, 0));
                diagram.Add(Node("c", 0, 300));
                diagram.Add(Node("d", 300, 300));
                diagram.Connect(Link("ad", "a", "d"));
                diagram.Connect(Link("cd", "c", "d"));
            }

            diagram.Move(["a"], new DiagramPoint(0, 100));
            diagram.Move(["d"], new DiagramPoint(0, 60), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
            var moved = Route(diagram, "cd");
            DiagramSnapshot? undone = null;
            diagram.Changed += (_, e) =>
            {
                if (e.Origin == DiagramChangeOrigin.Undo)
                {
                    undone = e.After;
                }
            };

            diagram.Undo();

            Assert.Equal(DiagramRouteState.Provisional, ((DiagramLink)undone!.Find("ad")!).RouteState);
            Assert.Equal(moved, ((DiagramLink)undone.Find("cd")!).Route);
            Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("ad")!).RouteState);
        });
    }

    [Fact]
    public void LoadedRoutesOverTheBudgetFollowInSteps()
    {
        RunWith(static context =>
        {
            var source = CreateBlocked();
            var json = source.ToJson().Replace("\"route\":", "\"ignored\":", StringComparison.Ordinal);
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };

            diagram.LoadJson(json);

            Assert.Equal(DiagramRouteState.Provisional, LinkOf(diagram).RouteState);
            context.RunOne();
            Assert.Equal(Route(source, "ab"), LinkOf(diagram).Route);
            Assert.False(diagram.CanUndo);
        });
    }

    [Fact]
    public void AsynchronousRoutesAreInTheChangeWithoutAContext()
    {
        RunWithoutContext(static () =>
        {
            var diagram = new Diagram(Schema with { Router = new GatheringRouter() });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            var changes = 0;
            diagram.Changed += (_, _) => changes++;

            diagram.Connect(Link("ab", "a", "b"));

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.Equal(GatheringRouter.Middle, LinkOf(diagram).Route[1]);
            Assert.Equal(1, changes);
        });
    }

    [Fact]
    public void RoutesWithoutAContextAreAllAskedForBeforeWaiting()
    {
        RunWithoutContext(static () =>
        {
            var router = new GatheringRouter();
            var diagram = new Diagram(Schema with { Router = router });
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("c", 400, 200));
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Connect(Link("ac", "a", "c"));
            router.Gather = 2;

            diagram.Move(["a"], new DiagramPoint(0, 10));

            Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("ab")!).RouteState);
            Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("ac")!).RouteState);
        });
    }

    [Fact]
    public void LoadingWithoutAContextWaitsForTheRoutes()
    {
        RunWithoutContext(static () =>
        {
            var json = CreateBlocked().ToJson().Replace("\"route\":", "\"ignored\":", StringComparison.Ordinal);
            var diagram = new Diagram(Schema with { Router = new GatheringRouter() });

            diagram.LoadJson(json);

            Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram).RouteState);
            Assert.Equal(GatheringRouter.Middle, LinkOf(diagram).Route[1]);
        });
    }

    private static Diagram CreateBlocked()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Add(Node("x", 200, -50) with { Bounds = new DiagramRect(200, -50, 50, 150) });
        diagram.Connect(Link("ab", "a", "b"));
        return diagram;
    }

    private static DiagramRect OnDetour(ImmutableArray<DiagramPoint> route)
    {
        var longest = Enumerable.Range(1, route.Length - 1).MaxBy(i => Math.Abs(route[i].X - route[i - 1].X) + Math.Abs(route[i].Y - route[i - 1].Y));
        var middle = new DiagramPoint((route[longest].X + route[longest - 1].X) / 2, (route[longest].Y + route[longest - 1].Y) / 2);
        return new DiagramRect(middle.X - 10, middle.Y - 10, 20, 20);
    }

    private static void RunWithoutContext(Action test)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            test();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [Fact]
    public void ReplacingALinkKeepsTheRouteThatItHasNow()
    {
        var diagram = Pair(300, 0);
        diagram.Connect(Link("ab", "a", "b"));
        var old = LinkOf(diagram);
        diagram.Move(["b"], new DiagramPoint(0, 200));
        var route = LinkOf(diagram).Route;

        diagram.Replace(old with { Label = "x" });

        Assert.Equal((route, "x"), (LinkOf(diagram).Route, LinkOf(diagram).Label));

        diagram.Replace(LinkOf(diagram) with { Route = Points("100,25 200,25 200,225 300,225") });

        Assert.Equal(route, LinkOf(diagram).Route);

        diagram.Replace(LinkOf(diagram) with { Route = Points("100,25 210,25 210,225 300,225"), RouteState = DiagramRouteState.Manual });

        Assert.Equal("100,25 210,25 210,225 300,225", Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void ReplacingALinkWithoutARouteFindsItsRouteAgain()
    {
        var router = new CountingRouter();
        var diagram = new Diagram(Schema with { Router = router });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("ab", "a", "b"));
        var count = router.Count;

        diagram.Replace(LinkOf(diagram) with { Label = "x" });

        Assert.Equal(count, router.Count);

        diagram.Replace(LinkOf(diagram) with { Route = [] });

        Assert.Equal(count + 1, router.Count);
    }

    [Fact]
    public void ReplacingALinkKeepsTheRouteThatWasFoundLater() =>
        RunWith(static context =>
        {
            var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.Zero };
            diagram.Add(Node("a", 0, 0));
            diagram.Add(Node("b", 400, 0));
            diagram.Add(Node("c", 200, 0));
            diagram.Connect(Link("ab", "a", "b"));
            var old = LinkOf(diagram);
            RunAll(context);
            var found = LinkOf(diagram);
            Assert.Equal((DiagramRouteState.Provisional, DiagramRouteState.Routed), (old.RouteState, found.RouteState));

            diagram.Replace(old with { Label = "x" });
            RunAll(context);

            Assert.Equal((found.Route, found.RouteState), (LinkOf(diagram).Route, LinkOf(diagram).RouteState));
        });

    private static void RunAll(QueueContext context)
    {
        while (context.Count > 0)
        {
            context.RunOne();
        }
    }

    private static DiagramLink LinkOf(Diagram diagram) => (DiagramLink)diagram.Find("ab")!;

    private static Diagram Pair(double x, double y)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0, type: "service"));
        diagram.Add(Node("b", x, y, type: "service"));
        return diagram;
    }

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;

    private static ImmutableArray<DiagramPoint> Route(DiagramSide source, DiagramSide target, double stub, double margin, double spread, string boxes)
    {
        var nodes = boxes.Split(' ').Select(static (x, i) => Node($"{i}", 0, 0) with { Bounds = Rect(x) }).ToArray();
        var (start, end, obstacles) = (AnchorOn(source, nodes[0].Bounds), AnchorOn(target, nodes[1].Bounds), new ObstacleIndex(nodes));
        if (spread == 0)
        {
            return OrthogonalRouter.Route(start, end, stub, margin, obstacles, nodes[0].Id, nodes[1].Id, 10, false);
        }

        var lane = new LaneRoute(start, end, stub, margin, spread, 10, nodes[0].Id, nodes[1].Id, false);
        return OrthogonalRouter.Wide(lane, obstacles) ?? OrthogonalRouter.Narrow(lane, obstacles);
    }

    private static LinkAnchor AnchorOn(DiagramSide side, DiagramRect box) => new(side switch
    {
        DiagramSide.Top => box.Center with { Y = box.Y },
        DiagramSide.Right => box.Center with { X = box.Right },
        DiagramSide.Bottom => box.Center with { Y = box.Bottom },
        _ => box.Center with { X = box.X }
    }, side, box);

    private static DiagramRect Bounds(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds;

    [Fact]
    public void AStateOrAnErrorThatChangesAloneChangesTheRoute()
    {
        var router = new FixedRouter { Error = "First" };
        var diagram = new Diagram(Schema with { Router = router });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 75));
        diagram.Connect(Link("ab", "a", "b"));
        var parts = new List<DiagramChangeParts>();
        diagram.Changed += (_, e) => parts.Add(e.GetChanges("ab"));
        var failed = Current();

        router.Error = "Second";
        diagram.Replace(failed with { Route = [] });
        Assert.Equal((DiagramRouteState.Failed, "Second"), (Current().RouteState, Current().RouteError));

        router.Error = null;
        diagram.Replace(Current() with { Route = [] });
        diagram.Replace(Current() with { RouteState = DiagramRouteState.Manual });
        Assert.Equal(DiagramRouteState.Manual, Current().RouteState);

        Assert.Equal(failed.Route, Current().Route);
        Assert.Equal([DiagramChangeParts.Route, DiagramChangeParts.Route, DiagramChangeParts.Route], parts);

        DiagramLink Current() => (DiagramLink)diagram.Find("ab")!;
    }

    private sealed class FixedRouter : IDiagramRouter
    {
        public static readonly ImmutableArray<DiagramPoint> Points = [new(100, 25), new(250, 25), new(250, 100), new(400, 100)];

        public List<DiagramRouteRequest> Requests { get; } = [];

        public string? Error { get; set; }

        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(Error is null ? new DiagramRouteResult { Points = Points } : new DiagramRouteResult { Error = Error });
        }
    }

    private sealed class AnsweringRouter(Func<Task<DiagramRouteResult>> answer) : IDiagramRouter
    {
        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken) => answer();
    }

    private sealed class RouteLayout(ImmutableArray<DiagramPoint> route) : IDiagramLayout
    {
        public Task<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new DiagramLayoutResult { Routes = ImmutableDictionary.CreateRange(StringComparer.Ordinal, [new KeyValuePair<string, ImmutableArray<DiagramPoint>>("ab", route)]) });
    }

    private sealed class ManualRouter : IDiagramRouter
    {
        private readonly List<TaskCompletionSource<DiagramRouteResult>> calls = [];

        public int Count => calls.Count;

        public List<CancellationToken> Tokens { get; } = [];

        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<DiagramRouteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            calls.Add(completion);
            Tokens.Add(cancellationToken);
            return completion.Task;
        }

        public void Complete(int call, ImmutableArray<DiagramPoint> points) => calls[call].SetResult(new DiagramRouteResult { Points = points });
    }

    private sealed class GatheringRouter : IDiagramRouter
    {
        public static readonly DiagramPoint Middle = new(250, 300);

        private readonly List<(TaskCompletionSource<DiagramRouteResult> Completion, DiagramRouteRequest Request)> waiting = [];

        public int Gather { get; set; } = 1;

        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<DiagramRouteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            waiting.Add((completion, request));
            if (waiting.Count >= Gather)
            {
                var ready = waiting.ToArray();
                waiting.Clear();
                _ = Task.Run(
                    async () =>
                    {
                        await Task.Delay(20, CancellationToken.None).ConfigureAwait(false);
                        foreach (var (each, asked) in ready)
                        {
                            each.SetResult(new DiagramRouteResult { Points = [asked.Source.Position, Middle, asked.Target.Position] });
                        }
                    },
                    CancellationToken.None);
            }

            return completion.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
    }
}
