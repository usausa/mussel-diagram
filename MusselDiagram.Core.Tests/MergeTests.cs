namespace MusselDiagram;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class MergeTests
{
    private static readonly DiagramSchema Stacks = Schema with
    {
        NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "gateway", Attachable = true }],
        GroupTypes =
        [
            .. Schema.GroupTypes,
            new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content },
            new DiagramGroupType { Name = "row", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout() }
        ]
    };

    [Fact]
    public void AnyOrderOfTheListGivesTheSameDiagram()
    {
        var start = new Diagram(Stacks);
        start.Add(Group("old", 0, 0, 300, 200));
        start.Add(Node("a", 20, 40, "old", "service"));
        start.Add(Node("b", 160, 40, "old"));
        start.Connect(Link("ab", "a", "b"));
        DiagramElement[] list =
        [
            Group("region", 400, 0, 10, 10) with { Type = "fit" },
            Group("row", 420, 40, 10, 10, "region") with { Type = "row" },
            Group("old", 0, 300, 200, 100, "region"),
            Node("a", 500, 100, "row", "service"),
            Node("b", 440, 100, "row"),
            Node("c", 460, 100, "row"),
            Node("d", 20, 340, "old"),
            Node("gate", 0, 0, "region", "gateway") with { Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) },
            Node("far", 1200, 60),
            new DiagramGroup { Id = "set", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["c", "d"] },
            Link("ab", "b", "a", targetPort: "in"),
            Link("df", "d", "far"),
            Link("gf", "gate", "far"),
            new DiagramSharedItem { Id = "item", Type = "status", Label = "Up" }
        ];

        var expected = Merged(start.Snapshot, list);

        Assert.Equal(["b", "c", "a"], expected.Snapshot.GetChildren("row").OrderBy(static x => x.Bounds.X).Select(static x => x.Id));
        Assert.Equal(((DiagramBox)expected.Find("region")!).Bounds.Right, ((DiagramBox)expected.Find("gate")!).Bounds.Center.X);
        var random = new RandomNumbers(1);
        for (var i = 0; i < 60; i++)
        {
            var order = i == 0 ? [.. list.Reverse()] : random.Shuffle(list);
            AssertSame(expected, Merged(start.Snapshot, order));
        }
    }

    [Fact]
    public void EveryRouteAndTreeIsMadeOnce()
    {
        var router = new CountingRouter();
        var tree = new CountingTree();
        var schema = Schema with
        {
            Router = router,
            NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "root", TreeArrangement = tree }],
            LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }]
        };
        var diagram = new Diagram(schema);
        diagram.Add(Group("vpc", 0, 0, 100, 100));
        diagram.Add(Node("a", 20, 40, "vpc"));
        diagram.Add(Node("b", 400, 40));
        diagram.Connect(Link("ab", "a", "b"));
        var (routes, places) = (router.Count, tree.Count);

        diagram.Merge(
        [
            Link("ab", "b", "a"),
            Link("ac", "a", "c"),
            Link("r1", "r", "t1", type: "branch"),
            Link("r2", "r", "t2", type: "branch"),
            Node("t1", 0, 900),
            Node("t2", 0, 800),
            Node("r", 0, 600, type: "root"),
            Node("c", 700, 40, "vpc"),
            Node("a", 60, 80, "vpc"),
            Node("b", 400, 300, "vpc")
        ]);

        Assert.Equal((4, 1), (router.Count - routes, tree.Count - places));
        Assert.All(diagram.Snapshot.Links, static x => Assert.Equal(DiagramRouteState.Routed, x.RouteState));
    }

    [Fact]
    public void BuiltInRoutesWaitForTheEndOfTheMerge()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("ab", "a", "b"));
        var editor = new SnapshotEditor(diagram.Snapshot, diagram.Index);

        editor.Merge([Link("ab", "b", "a"), Link("ac", "a", "c"), Node("c", 0, 300)]);
        Assert.All(editor.Build(1).Links, static x => Assert.Empty(x.Route));
        editor.Complete();

        Assert.All(editor.Build(1).Links, static x => Assert.Equal(DiagramRouteState.Routed, x.RouteState));
    }

    [Fact]
    public void AMergeIsOneChangeAndOneUndoStep()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("kept", 0, 200));
        diagram.ClearHistory();
        var before = diagram.Snapshot;
        var events = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => events.Add(e);
        var tag = new object();

        diagram.Merge([Link("ab", "a", "b"), Node("b", 300, 0), Node("a", 0, 0) with { Label = "Web" }, Node("kept", 0, 200)], new DiagramWriteOptions { Tag = tag });

        var change = Assert.Single(events);
        Assert.Same(tag, change.Tag);
        Assert.Equal(DiagramChangeOrigin.Api, change.Origin);
        Assert.Equal(["ab", "b"], change.Added.Order(StringComparer.Ordinal));
        Assert.Equal(["a"], change.Updated);
        Assert.Equal(DiagramChangeParts.Label, change.GetChanges("a"));
        Assert.Equal(before.Version + 1, diagram.Snapshot.Version);
        Assert.NotNull(diagram.Find("kept"));

        Assert.Equal(["a", "ab", "b"], diagram.UndoStep()!.Order(StringComparer.Ordinal));
        Assert.True(SnapshotContent.Same(before, diagram.Snapshot));
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public void AMergeFollowsTheHistoryModeAndTheOuterScope()
    {
        var diagram = new Diagram(Schema);
        var count = 0;
        diagram.Changed += (_, _) => count++;

        diagram.Merge([Node("a", 0, 0)], new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
        Assert.Equal((1, false), (count, diagram.CanUndo));

        using (diagram.BeginUpdate())
        {
            diagram.Merge([Node("b", 300, 0)]);
            diagram.Merge([Link("ab", "a", "b")]);
            Assert.Equal(1, count);
        }

        Assert.Equal(2, count);
        diagram.Undo();
        Assert.Equal(["a"], diagram.Snapshot.Elements.Keys);
    }

    [Fact]
    public void AListWithTheSameContentChangesNothing()
    {
        var diagram = new Diagram(Stacks);
        DiagramElement[] list =
        [
            Group("row", 0, 0, 10, 10) with { Type = "row" },
            Node("a", 0, 0, "row"),
            Node("b", 0, 0, "row"),
            Node("c", 0, 400),
            Link("ab", "a", "b"),
            Link("bc", "b", "c", type: "line") with { Label = "HTTPS" }
        ];
        diagram.Merge(list);
        var before = diagram.Snapshot;
        var count = 0;
        diagram.Changed += (_, _) => count++;

        diagram.Merge(list);
        diagram.Merge([]);

        Assert.Equal(0, count);
        Assert.Same(before, diagram.Snapshot);
        diagram.Undo();
        Assert.Empty(diagram.Snapshot.Elements);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABoxArrangedBackToItsPlaceAsksForNoRoute(bool merges)
    {
        var router = new LateRouter();
        var diagram = new Diagram(Stacks with { Router = router });
        DiagramElement[] list =
        [
            Group("row", 0, 0, 10, 10) with { Type = "row" },
            Node("a", 0, 0, "row"),
            Node("b", 0, 0, "row"),
            Node("c", 0, 400),
            Node("d", 600, 0),
            Node("e", 900, 0),
            Node("f", 1200, 0),
            Link("ac", "a", "c"),
            Link("bc", "b", "c"),
            Link("de", "d", "e")
        ];
        diagram.Merge(list);
        Assert.All(diagram.Snapshot.Links, static x => Assert.Equal(DiagramRouteState.Routed, x.RouteState));
        var before = diagram.Snapshot;
        router.Late = true;
        var former = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new QueueContext());
        try
        {
            if (merges)
            {
                diagram.Merge(list);
                Assert.Same(before, diagram.Snapshot);
            }
            else
            {
                diagram.Replace(list[1]);
            }

            Assert.All(diagram.Snapshot.Links, static x => Assert.Equal(DiagramRouteState.Routed, x.RouteState));

            diagram.Merge([.. list.Where(static x => x.Id is not ("d" or "f")), Node("d", 600, 300), Node("f", 40, 200)]);

            Assert.All(diagram.Snapshot.Links, static x => Assert.Equal(DiagramRouteState.Provisional, x.RouteState));

            router.Late = false;
            diagram.Merge(list);

            Assert.All(diagram.Snapshot.Links, static x => Assert.Equal(DiagramRouteState.Routed, x.RouteState));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(former);
        }
    }

    [Fact]
    public void ALinkFollowsAPortThatMovesAlone()
    {
        var diagram = new Diagram(Schema with
        {
            NodeTypes =
            [
                .. Schema.NodeTypes,
                new DiagramNodeType { Name = "valve", GetPorts = static x => [new DiagramPortDefinition { Id = "in", Side = DiagramSide.Left, Ratio = x.Label == "low" ? 0.8 : 0.2 }] }
            ]
        });
        diagram.Merge([Node("a", 0, 0), Node("b", 300, 0, type: "valve"), Link("ab", "a", "b", targetPort: "in", type: "line")]);
        Assert.Equal(new DiagramPoint(300, 10), ((DiagramLink)diagram.Find("ab")!).Route[^1]);

        diagram.Merge([(DiagramNode)diagram.Find("b")! with { Label = "low" }]);

        Assert.Equal(new DiagramPoint(300, 40), ((DiagramLink)diagram.Find("ab")!).Route[^1]);
    }

    [Fact]
    public void ALinkKeepsItsRouteUntilItsEndsTypeOrFormChange()
    {
        var router = new CountingRouter();
        var diagram = new Diagram(Schema with { Router = router });
        diagram.Merge([Node("a", 0, 0), Node("b", 300, 100), Link("ab", "a", "b")]);
        var route = ((DiagramLink)diagram.Find("ab")!).Route;
        DiagramChangedEventArgs? change = null;
        diagram.Changed += (_, e) => change = e;

        diagram.Merge([Link("ab", "a", "b") with { Label = "HTTPS", Route = [new(1, 1), new(2, 2)] }]);
        Assert.Equal((1, DiagramChangeParts.Label), (router.Count, change!.GetChanges("ab")));
        Assert.Equal(route, ((DiagramLink)diagram.Find("ab")!).Route);

        diagram.Merge([Link("ab", "a", "b") with { Look = new DiagramLinkLook { Form = DiagramLineForm.Straight } }]);
        Assert.Equal(2, router.Count);
        diagram.Merge([Link("ab", "a", "b")]);
        Assert.Equal(3, router.Count);
        diagram.Merge([Link("ab", "a", "b", type: "line")]);
        Assert.Equal(4, router.Count);
        diagram.Merge([Node("c", 600, 300), Link("ab", "c", "b", type: "line")]);
        Assert.Equal(5, router.Count);
        diagram.Merge([Link("ab", "c", "a", type: "line")]);
        Assert.Equal(6, router.Count);
        Assert.Equal(DiagramChangeParts.Ends | DiagramChangeParts.Route, change.GetChanges("ab"));
    }

    [Fact]
    public void AHandmadeRouteIsReadWithTheBoxesOfTheSameList()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 100, 500));
        diagram.Connect(Link("ab", "a", "b"));
        var manual = Link("ab", "a", "b") with { Route = Points("100,25 200,25 200,225 300,225"), RouteState = DiagramRouteState.Manual };

        diagram.Merge([manual, Link("ac", "a", "c") with { Route = Points("50,50 50,525 300,525"), RouteState = DiagramRouteState.Manual }, Node("c", 300, 500), Node("b", 300, 200)]);

        Assert.Equal((DiagramRouteState.Manual, "100,25 200,25 200,225 300,225"), RouteOf(diagram, "ab"));
        Assert.Equal((DiagramRouteState.Manual, "50,50 50,525 300,525"), RouteOf(diagram, "ac"));

        diagram.Merge([Link("ab", "a", "b")]);
        Assert.Equal(DiagramRouteState.Routed, RouteOf(diagram, "ab").State);
    }

    [Fact]
    public void PlaceAndParentChangeWithoutGrowingAGroup()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("left", 0, 0, 200, 200));
        diagram.Add(Group("right", 600, 0, 200, 200));
        diagram.Add(Node("a", 20, 60, "left"));

        diagram.Merge([Node("a", 620, 60, "right")]);

        Assert.Equal((new DiagramRect(0, 0, 200, 200), new DiagramRect(600, 0, 200, 200)), (BoundsOf(diagram, "left"), BoundsOf(diagram, "right")));
    }

    [Fact]
    public void AParentAndAChildCanChangePlaces()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("outer", 0, 0, 400, 400));
        diagram.Add(Group("inner", 50, 50, 200, 200, "outer"));
        DiagramElement[] list = [Group("outer", 50, 50, 200, 200, "inner"), Group("inner", 0, 0, 400, 400)];

        foreach (var order in new[] { list, [list[1], list[0]] })
        {
            var merged = Merged(diagram.Snapshot, order);
            Assert.Equal(["inner", "outer"], merged.Snapshot.Groups.Select(static x => x.Id));
            Assert.Equal((new DiagramRect(0, 0, 400, 400), new DiagramRect(50, 50, 200, 200)), (BoundsOf(merged, "inner"), BoundsOf(merged, "outer")));
        }
    }

    [Fact]
    public void ALostPortTakesOnlyTheLinksThatStillUseIt()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0, type: "service"));
        diagram.Add(Node("c", 300, 300, type: "service"));
        diagram.Connect(Link("ab", "a", "b", targetPort: "in"));
        diagram.Connect(Link("ab2", "a", "b", targetPort: "top"));
        diagram.Connect(Link("cb", "c", "b", "out", "in"));
        diagram.Connect(Link("ac", "a", "c", targetPort: "in"));

        diagram.Merge([Node("b", 300, 0), Link("ab", "a", "b"), Node("c", 300, 300)]);

        Assert.Equal(["ab"], diagram.Snapshot.Links.Select(static x => x.Id));
        diagram.Undo();
        Assert.Equal(["ab", "ab2", "cb", "ac"], diagram.Snapshot.Links.Select(static x => x.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("HTTPS")]
    public void AListedLinkThatLosesItsPortThrows(string? label)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0, type: "service"));
        diagram.Connect(Link("ab", "a", "b", targetPort: "in"));
        var before = diagram.Snapshot;

        var exception = Assert.Throws<DiagramException>(() => diagram.Merge([Node("b", 300, 0), (DiagramLink)before.Find("ab")! with { Label = label }]));

        Assert.Equal("The port 'in' of 'b' does not exist.", exception.Message);
        Assert.Same(before, diagram.Snapshot);
    }

    [Fact]
    public void AListedLinkWhosePortWasGoneBeforeStays()
    {
        var diagram = new Diagram(Schema);
        diagram.Merge([Node("a", 0, 0), Node("b", 300, 0, type: "service"), Link("ab", "a", "b", targetPort: "in")]);
        diagram.Schema = Schema with { NodeTypes = [Schema.NodeTypes[0], Schema.NodeTypes[1] with { Ports = [] }] };
        Assert.Contains(diagram.Validate(), static x => x.Kind == DiagramIssueKind.MissingPort);

        diagram.Merge([.. diagram.Snapshot.Elements.Values, Node("c", 0, 300)]);

        Assert.True(diagram.Snapshot.Contains("ab"));
        Assert.True(diagram.Snapshot.Contains("c"));
    }

    [Fact]
    public void AGroupThatChangesItsTypeArrangesTheChildrenItHas()
    {
        var diagram = new Diagram(Stacks);
        diagram.Add(Group("g", 0, 0, 600, 600));
        diagram.Add(Node("a", 300, 300, "g"));
        diagram.Add(Node("b", 100, 100, "g"));

        diagram.Merge([(DiagramGroup)diagram.Find("g")! with { Type = "row" }]);

        var other = new Diagram(Stacks);
        other.Add(Group("g", 0, 0, 600, 600));
        other.Add(Node("a", 300, 300, "g"));
        other.Add(Node("b", 100, 100, "g"));
        other.Replace((DiagramGroup)other.Find("g")! with { Type = "row" });
        AssertSame(other, diagram);
        Assert.Equal(BoundsOf(diagram, "b").Right + 20, BoundsOf(diagram, "a").X);
    }

    [Fact]
    public void ABrokenListThrowsAndKeepsTheSnapshot()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("vpc", 0, 0, 400, 300));
        diagram.Add(Group("subnet", 20, 40, 200, 200, "vpc"));
        diagram.Add(Node("a", 40, 80, "subnet"));
        diagram.Add(new DiagramGroup { Id = "asg", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["a"] });
        var before = diagram.Snapshot;
        var count = 0;
        diagram.Changed += (_, _) => count++;

        Broken("The element 'b' is listed more than once.", Node("b", 0, 0), Node("b", 300, 0));
        Broken("The element 'a' is listed more than once.", Node("a", 40, 80, "subnet"), Node("a", 40, 80, "subnet"));
        Broken("An element has an empty ID.", Node(string.Empty, 0, 0));
        Broken("The parent 'missing' of 'b' is not a tree group.", Node("b", 0, 0, "missing"));
        Broken("The parent 'c' of 'b' is not a tree group.", Node("b", 0, 0, "c"), Node("c", 0, 0));
        Broken("The parents of 'vpc' form a cycle.", Group("vpc", 0, 0, 400, 300, "subnet"));
        Broken("The parents of 'x' form a cycle.", Group("x", 0, 0, 400, 300, "y"), Group("y", 0, 0, 400, 300, "x"));
        Broken("The element 'a' cannot change into another kind of element.", Group("a", 0, 0, 10, 10));
        Broken("The kind of the group 'asg' cannot change.", Group("asg", 0, 0, 10, 10));
        Broken("The end 'missing' of 'l' is not a node or a group.", Node("b", 0, 0), Link("l", "b", "missing"));
        Broken("The port 'out' of 'b' does not exist.", Link("l", "b", "a", "out"), Node("b", 0, 0));
        Broken("The bounds of 'b' are outside -1e12 to 1e12 or have a size of 0 or less.", Node("b", 0, 0) with { Bounds = default });
        Broken("The data of 'b' is neither the registered data type nor a JsonElement.", Node("b", 0, 0) with { Data = 1 });
        Broken("The member 'l' of 'set' is not a node or a tree group.", new DiagramGroup { Id = "set", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["l"] }, Link("l", "a", "vpc"));

        Assert.Equal(0, count);

        void Broken(string message, params DiagramElement[] list)
        {
            var exception = Assert.Throws<DiagramException>(() => diagram.Merge([Node("fine", 900, 900), .. list]));
            Assert.Equal(message, exception.Message);
            Assert.Same(before, diagram.Snapshot);
        }
    }

    private static Diagram Merged(DiagramSnapshot snapshot, IEnumerable<DiagramElement> list)
    {
        var diagram = new Diagram(Stacks, snapshot);
        diagram.Merge(list);
        return diagram;
    }

    private static void AssertSame(Diagram expected, Diagram actual)
    {
        Assert.Equal(expected.Snapshot.Elements.Keys.Order(StringComparer.Ordinal), actual.Snapshot.Elements.Keys.Order(StringComparer.Ordinal));
        foreach (var element in expected.Snapshot.Elements.Values)
        {
            Assert.True(SnapshotContent.Same(element, actual.Find(element.Id)!), $"{element}\n{actual.Find(element.Id)}");
        }
    }

    private static DiagramRect BoundsOf(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds;

    private static (DiagramRouteState State, string Route) RouteOf(Diagram diagram, string id)
    {
        var link = (DiagramLink)diagram.Find(id)!;
        return (link.RouteState, Text(link.Route));
    }

    private sealed class LateRouter : IDiagramRouter
    {
        public bool Late { get; set; }

        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken) =>
            Late ? new TaskCompletionSource<DiagramRouteResult>().Task : Task.FromResult(new DiagramRouteResult { Points = [request.Source.Position, request.Target.Position] });
    }

    private sealed class CountingTree : IDiagramTreeLayout
    {
        private readonly DiagramTreeLayout layout = new();

        public int Count { get; private set; }

        public Task<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) => layout.ArrangeAsync(request, cancellationToken);

        DiagramPoint[] IDiagramTreeLayout.Place(LevelNode[] nodes, LevelNode[] places, int[] parents)
        {
            Count++;
            return ((IDiagramTreeLayout)layout).Place(nodes, places, parents);
        }
    }
}
