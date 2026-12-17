namespace MusselDiagram;

using MusselDiagram.Internal;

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

    [Fact]
    public void ACurveReachesOutAtMostTheRangeOfBoxesFromItsEnds()
    {
        var diagram = new Diagram(Schema with { LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved, TargetMarker = DiagramMarker.None }] });
        diagram.Add(Node("a", 1e12 - 100, 0, type: "service"));
        diagram.Add(Node("b", -1e12, 1e12 - 50, type: "service"));

        diagram.Connect(Link("ab", "a", "b", "out", "in", "curve"));

        Assert.Equal([new DiagramPoint(1e12, 25), new DiagramPoint(2e12, 25), new DiagramPoint(-2e12, 1e12 - 25), new DiagramPoint(-1e12, 1e12 - 25)], Route(diagram, "ab"));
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

        diagram.Connect(Link("ab", "a", "b", "out", "in", "curve"));
        diagram.Connect(Link("cd", "c", "d", "out", "in", "curve"));

        Assert.Equal([new DiagramPoint(1e12 + 10, 25), new DiagramPoint(2e12, 25), new DiagramPoint(-2e12, 1e12 - 25), new DiagramPoint(-1e12 - 10, 1e12 - 25)], Route(diagram, "ab"));
        Assert.Equal([new DiagramPoint(50, 1e12 + 10), new DiagramPoint(50, 2e12), new DiagramPoint(1e12 - 50, -2e12), new DiagramPoint(1e12 - 50, -1e12 - 10)], Route(diagram, "cd"));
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
        diagram.Connect(Link("ba", "b", "a"));

        var request = Assert.Single(router.Requests, x => x.Source.Position == new DiagramPoint(100, 25));
        Assert.Equal(DiagramSide.Right, request.Source.Direction);
        Assert.Equal([new DiagramRect(200, 300, 100, 50)], request.Obstacles);
        Assert.Equal("arrow", request.LinkType!.Name);
        Assert.Equal(10, request.GridSize);
        var ab = (DiagramLink)diagram.Find("ab")!;
        Assert.Equal(DiagramRouteState.Routed, ab.RouteState);
        Assert.Equal(FixedRouter.Points, ab.Route);
        var ba = (DiagramLink)diagram.Find("ba")!;
        Assert.Equal(DiagramRouteState.Failed, ba.RouteState);
        Assert.Equal("No way", ba.RouteError);
        Assert.Equal(2, ba.Route.Length);
    }

    [Fact]
    public void RoutersThatFailAtOnceGiveFailedRoutes()
    {
        IDiagramRouter[] routers =
        [
            new AnsweringRouter(static () => throw new InvalidOperationException("Broken")),
            new AnsweringRouter(static () => ValueTask.FromException<DiagramRouteResult>(new InvalidOperationException("Broken"))),
            new AnsweringRouter(static () => ValueTask.FromResult<DiagramRouteResult>(null!)),
            new AnsweringRouter(static () => ValueTask.FromResult(new DiagramRouteResult())),
            new AnsweringRouter(static () => ValueTask.FromResult(new DiagramRouteResult { Points = [new DiagramPoint(Double.NaN, 25), new DiagramPoint(400, 25)] })),
            new AnsweringRouter(static () => ValueTask.FromResult(new DiagramRouteResult { Points = [new DiagramPoint(100, 25), new DiagramPoint(1e308, 25), new DiagramPoint(400, 25)] }))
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
        var diagram = new Diagram(Schema with { Router = new AnsweringRouter(() => ValueTask.FromResult(new DiagramRouteResult { Points = [new DiagramPoint(100, 25), new DiagramPoint(x, 25), new DiagramPoint(400, 25)] })) });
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

        var route = OrthogonalRouter.Route(start, end, 20, 10, new ObstacleIndex(nodes), nodes[0].Id, nodes[^1].Id, 10);

        Assert.Equal(LinkRouting.Orthogonal(start, end, 20, 10), route);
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

        var route = OrthogonalRouter.Route(start, end, 20, 10, new ObstacleIndex(nodes), "s", "t", 10);

        Assert.Equal(LinkRouting.Orthogonal(start, end, 20, 10), route);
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

    private static void RunWith(Action<QueueContext> test)
    {
        var previous = SynchronizationContext.Current;
        var context = new QueueContext();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            test(context);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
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

    private static DiagramLink LinkOf(Diagram diagram) => (DiagramLink)diagram.Find("ab")!;

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;

    private static DiagramRect Bounds(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds;

    private sealed class FixedRouter : IDiagramRouter
    {
        public static readonly ImmutableArray<DiagramPoint> Points = [new(100, 25), new(250, 25), new(250, 100), new(400, 100)];

        public List<DiagramRouteRequest> Requests { get; } = [];

        public string? Error { get; set; }

        public ValueTask<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return ValueTask.FromResult(Error is null ? new DiagramRouteResult { Points = Points } : new DiagramRouteResult { Error = Error });
        }
    }

    private sealed class AnsweringRouter(Func<ValueTask<DiagramRouteResult>> answer) : IDiagramRouter
    {
        public ValueTask<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken) => answer();
    }

    private sealed class ManualRouter : IDiagramRouter
    {
        private readonly List<TaskCompletionSource<DiagramRouteResult>> calls = [];

        public int Count => calls.Count;

        public List<CancellationToken> Tokens { get; } = [];

        public ValueTask<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<DiagramRouteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            calls.Add(completion);
            Tokens.Add(cancellationToken);
            return new ValueTask<DiagramRouteResult>(completion.Task);
        }

        public void Complete(int call, ImmutableArray<DiagramPoint> points) => calls[call].SetResult(new DiagramRouteResult { Points = points });
    }

    private sealed class GatheringRouter : IDiagramRouter
    {
        public static readonly DiagramPoint Middle = new(250, 300);

        private readonly List<(TaskCompletionSource<DiagramRouteResult> Completion, DiagramRouteRequest Request)> waiting = [];

        public int Gather { get; set; } = 1;

        public ValueTask<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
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

            return new ValueTask<DiagramRouteResult>(completion.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken));
        }
    }
}
