namespace MusselDiagram;

using static MusselDiagram.TestDiagrams;

public sealed class LayoutTests
{
    private static readonly DiagramSchema Plain = Schema with
    {
        GridSize = 0,
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "pin", Attachable = true, Size = new DiagramSize(20, 20) },
            new DiagramNodeType { Name = "icon", Size = new DiagramSize(48, 48), Slots = [new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.Below, Width = 120, MaxLines = 2 }] }
        ],
        GroupTypes =
        [
            .. Schema.GroupTypes,
            new DiagramGroupType { Name = "column", Layout = new DiagramStackLayout { Direction = DiagramStackDirection.Vertical } },
            new DiagramGroupType { Name = "pool", Sizing = DiagramGroupSizing.Content, Padding = new DiagramThickness(0, 0, 0, 0), Arrangement = new DiagramStackLayout { Spacing = 0, Alignment = DiagramStackAlignment.Stretch } }
        ],
        LinkTypes =
        [
            .. Schema.LinkTypes,
            new DiagramLinkType { Name = "labeled", Slots = [new DiagramLinkLabelSlot { Name = "label" }] }
        ]
    };

    [Fact]
    public async Task LayersFollowTheLinksDownward()
    {
        var diagram = Chain(Plain);

        var result = await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(DiagramArrangeOutcome.Arranged, result.Outcome);
        Assert.Equal(new DiagramRect(0, 0, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(0, 110, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(0, 220, 100, 50), Bounds(diagram, "c"));
    }

    [Fact]
    public async Task LayersGoToTheRightWithTheRightDirection()
    {
        var diagram = Chain(Plain);

        await diagram.ArrangeAsync(new DiagramLayeredLayout { Direction = DiagramLayoutDirection.Right }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(0, 0, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(320, 0, 100, 50), Bounds(diagram, "c"));
    }

    [Fact]
    public async Task ACycleIsBrokenAndEveryNodeTakesItsOwnLayer()
    {
        var diagram = Chain(Plain);
        diagram.Connect(Link("ca", "c", "a"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, Bounds(diagram, "a").Y);
        Assert.Equal(110, Bounds(diagram, "b").Y);
        Assert.Equal(220, Bounds(diagram, "c").Y);
    }

    [Fact]
    public async Task TheOrderInALayerRemovesCrossings()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Add(Node("c", 0, 300));
        diagram.Add(Node("d", 300, 300));
        diagram.Connect(Link("ad", "a", "d"));
        diagram.Connect(Link("bc", "b", "c"));
        diagram.Connect(Link("ac", "a", "c"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(Bounds(diagram, "d").X < Bounds(diagram, "c").X);
        Assert.True(Bounds(diagram, "a").X < Bounds(diagram, "b").X);
    }

    [Fact]
    public async Task PartsThatDoNotConnectAreLaidSideBySide()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 0, 300));
        diagram.Add(Node("c", 500, 0));
        diagram.Add(Node("d", 500, 300));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("cd", "c", "d"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(0, 110, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(130, 0, 100, 50), Bounds(diagram, "c"));
        Assert.Equal(new DiagramRect(130, 110, 100, 50), Bounds(diagram, "d"));
    }

    [Fact]
    public async Task ALinkLabelWidensTheGapOfItsLayers()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 0, 300));
        diagram.Connect(Link("ab", "a", "b", type: "labeled") with { Label = "condition" });

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(125, Bounds(diagram, "b").Y, 6);
    }

    [Fact]
    public async Task ALabelOutsideTheNodeTakesItsRoom()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(new DiagramNode { Id = "a", Type = "icon", Bounds = new DiagramRect(0, 0, 48, 48), Label = "A" });
        diagram.Add(new DiagramNode { Id = "b", Type = "icon", Bounds = new DiagramRect(0, 300, 48, 48), Label = "B" });
        diagram.Connect(Link("ab", "a", "b"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(0, 0, 48, 48), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(0, 142, 48, 48), Bounds(diagram, "b"));
    }

    [Fact]
    public async Task ATreeCentersEachParentOverItsChildrenInTheirOrder()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Node("r", 0, 0));
        diagram.Add(Node("z", 0, 300));
        diagram.Add(Node("y", 200, 300));
        diagram.Add(Node("x", 400, 300));
        diagram.Connect(Link("rx", "r", "x"));
        diagram.Connect(Link("ry", "r", "y"));
        diagram.Connect(Link("rz", "r", "z"));

        await diagram.ArrangeAsync(new DiagramTreeLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(120, 0, 100, 50), Bounds(diagram, "r"));
        Assert.Equal(new DiagramRect(0, 110, 100, 50), Bounds(diagram, "z"));
        Assert.Equal(new DiagramRect(120, 110, 100, 50), Bounds(diagram, "y"));
        Assert.Equal(new DiagramRect(240, 110, 100, 50), Bounds(diagram, "x"));
    }

    [Fact]
    public async Task ATreeTakesTheFirstParentAndLeavesTheOtherLinks()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Node("first", 0, 0));
        diagram.Add(Node("second", 300, 0));
        diagram.Add(Node("child", 0, 300));
        diagram.Connect(Link("a", "first", "child"));
        diagram.Connect(Link("b", "second", "child"));

        await diagram.ArrangeAsync(new DiagramTreeLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(Bounds(diagram, "first").X, Bounds(diagram, "child").X);
        Assert.Equal(Bounds(diagram, "first").Y, Bounds(diagram, "second").Y);
        Assert.Equal(110, Bounds(diagram, "child").Y);
    }

    [Fact]
    public async Task ForcesGiveTheSameResultFromTheSameStartWithoutOverlaps()
    {
        var first = Square(Plain);
        var second = Square(Plain);

        await first.ArrangeAsync(new DiagramForceLayout(), cancellationToken: TestContext.Current.CancellationToken);
        await second.ArrangeAsync(new DiagramForceLayout(), cancellationToken: TestContext.Current.CancellationToken);

        var ids = new[] { "a", "b", "c", "d", "e" };
        Assert.Equal(ids.Select(x => Bounds(first, x)), ids.Select(x => Bounds(second, x)));
        foreach (var x in ids)
        {
            foreach (var y in ids.Where(y => String.CompareOrdinal(x, y) < 0))
            {
                Assert.False(Bounds(first, x).Intersects(Bounds(first, y)), $"{x} {y}");
            }
        }
    }

    [Fact]
    public async Task AStackLinesUpTheNodesAndWraps()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 500, 0));
        diagram.Add(Node("c", 200, 0));

        await diagram.ArrangeAsync(new DiagramStackLayout { Wrap = 2 }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(0, 0, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(120, 0, 100, 50), Bounds(diagram, "c"));
        Assert.Equal(new DiagramRect(0, 70, 100, 50), Bounds(diagram, "b"));
    }

    [Fact]
    public async Task GroupsAreArrangedFromTheInsideOut()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("g", 0, 0, 600, 400));
        diagram.Add(Node("n1", 50, 100, "g"));
        diagram.Add(Node("n2", 300, 100, "g"));
        diagram.Add(Node("o", 800, 0));
        diagram.Connect(Link("inner", "n1", "n2"));
        diagram.Connect(Link("outer", "o", "n1"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(20, 0, 100, 50), Bounds(diagram, "o"));
        Assert.Equal(new DiagramRect(0, 110, 140, 220), Bounds(diagram, "g"));
        Assert.Equal(new DiagramRect(20, 150, 100, 50), Bounds(diagram, "n1"));
        Assert.Equal(new DiagramRect(20, 260, 100, 50), Bounds(diagram, "n2"));
    }

    [Fact]
    public async Task FramesAndOverlaysFollowTheArrangedNodes()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("g", 0, 0, 600, 400));
        diagram.Add(Node("n1", 50, 100, "g"));
        diagram.Add(Node("n2", 300, 100, "g"));
        diagram.Add(new DiagramNode { Id = "pin", Type = "pin", Bounds = new DiagramRect(290, -10, 20, 20), ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        diagram.Add(new DiagramGroup { Id = "asg", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["n1", "n2"] });
        diagram.Connect(Link("inner", "n1", "n2"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        var group = Bounds(diagram, "g");
        var pin = Bounds(diagram, "pin");
        Assert.Equal(group.X + (group.Width / 2), pin.X + 10, 6);
        Assert.Equal(group.Y, pin.Y + 10, 6);
        var n1 = Bounds(diagram, "n1");
        var n2 = Bounds(diagram, "n2");
        var overlay = Bounds(diagram, "asg");
        Assert.True((overlay.X < n1.X) && (overlay.Bottom > n2.Bottom));
    }

    [Fact]
    public async Task OneUndoPutsEveryElementBack()
    {
        var diagram = Chain(Plain);
        diagram.ClearHistory();
        var before = diagram.Snapshot;

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);
        diagram.Undo();

        Assert.Equal(before.Nodes.Select(static x => x.Bounds), diagram.Snapshot.Nodes.Select(static x => x.Bounds));
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public async Task TheArrangedDiagramKeepsItsTopLeftAndItsNodesSitOnTheGrid()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 500, 300));
        diagram.Add(Node("b", 800, 700));
        diagram.Connect(Link("ab", "a", "b"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(500, 305, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(500, 415, 100, 50), Bounds(diagram, "b"));
    }

    [Fact]
    public async Task ArrangingAGroupMovesOnlyItsChildren()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("g", 100, 100, 600, 400));
        diagram.Add(Node("n1", 150, 300, "g"));
        diagram.Add(Node("n2", 400, 200, "g"));
        diagram.Add(Node("o", 900, 0));
        diagram.Connect(Link("inner", "n1", "n2"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), "g", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(900, 0, 100, 50), Bounds(diagram, "o"));
        Assert.Equal(new DiagramRect(100, 100, 140, 220), Bounds(diagram, "g"));
        Assert.Equal(new DiagramRect(120, 140, 100, 50), Bounds(diagram, "n1"));
        Assert.Equal(new DiagramRect(120, 250, 100, 50), Bounds(diagram, "n2"));
    }

    [Fact]
    public async Task AGroupTypeLayoutArrangesItsChildren()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(new DiagramGroup { Id = "g", Type = "column", Bounds = new DiagramRect(0, 0, 600, 400) });
        diagram.Add(Node("n1", 300, 100, "g"));
        diagram.Add(Node("n2", 50, 300, "g"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(20, 40, 100, 50), Bounds(diagram, "n1"));
        Assert.Equal(new DiagramRect(20, 110, 100, 50), Bounds(diagram, "n2"));
        Assert.Equal(new DiagramRect(0, 0, 140, 180), Bounds(diagram, "g"));
    }

    [Fact]
    public void AnArrangementKeepsTheChildrenInLineAsTheyChange()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(new DiagramGroup { Id = "pool", Type = "pool", Bounds = new DiagramRect(0, 0, 10, 10) });
        diagram.Add(Group("first", 0, 0, 100, 200, "pool"));
        diagram.Add(Group("second", 500, 0, 150, 300, "pool"));

        Assert.Equal(new DiagramRect(0, 0, 100, 300), Bounds(diagram, "first"));
        Assert.Equal(new DiagramRect(100, 0, 150, 300), Bounds(diagram, "second"));
        Assert.Equal(new DiagramRect(0, 0, 250, 300), Bounds(diagram, "pool"));

        diagram.Move(["second"], new DiagramPoint(-200, 0));
        Assert.Equal(new DiagramRect(0, 0, 150, 300), Bounds(diagram, "second"));
        Assert.Equal(new DiagramRect(150, 0, 100, 300), Bounds(diagram, "first"));

        diagram.Undo();
        Assert.Equal(new DiagramRect(0, 0, 100, 300), Bounds(diagram, "first"));

        diagram.Delete(["first"]);
        Assert.Equal(new DiagramRect(0, 0, 150, 300), Bounds(diagram, "second"));
    }

    [Fact]
    public void AStretchedLineFollowsTheResizedChildAndKeepsTheContent()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(new DiagramGroup { Id = "pool", Type = "pool", Bounds = new DiagramRect(0, 0, 10, 10) });
        diagram.Add(Group("first", 0, 0, 150, 300, "pool"));
        diagram.Add(Group("second", 150, 0, 150, 300, "pool"));
        diagram.Add(Node("n", 170, 100, "second"));

        diagram.Resize("first", new DiagramRect(0, 0, 150, 120));

        Assert.Equal(new DiagramRect(0, 0, 150, 170), Bounds(diagram, "first"));
        Assert.Equal(new DiagramRect(150, 0, 150, 170), Bounds(diagram, "second"));
        Assert.Equal(new DiagramRect(0, 0, 300, 170), Bounds(diagram, "pool"));

        diagram.Resize("second", new DiagramRect(150, 0, 150, 400));

        Assert.Equal(new DiagramRect(0, 0, 150, 400), Bounds(diagram, "first"));
    }

    [Fact]
    public async Task AnOutsideLayoutGetsTheNestedRequestAndItsRoutesAreKept()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("g", 100, 100, 400, 300));
        diagram.Add(Node("a", 150, 200, "g"));
        diagram.Add(Node("b", 500, 600));
        diagram.Connect(Link("ab", "a", "b"));
        var layout = new RecordingLayout(new DiagramLayoutResult
        {
            Positions = ImmutableDictionary.CreateRange(StringComparer.Ordinal, [new KeyValuePair<string, DiagramPoint>("g", new DiagramPoint(0, 0)), new("a", new DiagramPoint(20, 40)), new("b", new DiagramPoint(400, 40))]),
            Routes = ImmutableDictionary.CreateRange(StringComparer.Ordinal, [new KeyValuePair<string, ImmutableArray<DiagramPoint>>("ab", [new DiagramPoint(120, 65), new DiagramPoint(400, 65)])])
        });

        var result = await diagram.ArrangeAsync(layout, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(DiagramArrangeOutcome.Arranged, result.Outcome);
        var request = layout.Request!;
        Assert.Equal(["g", "b"], request.Nodes.Select(static x => x.Id));
        Assert.Equal(new DiagramRect(50, 100, 100, 50), request.Nodes[0].Children.Single().Bounds);
        Assert.Equal(("ab", "a", "b"), (request.Links.Single().Id, request.Links.Single().Source, request.Links.Single().Target));
        Assert.Equal(new DiagramRect(120, 140, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(500, 140, 100, 50), Bounds(diagram, "b"));
        Assert.Equal([new DiagramPoint(220, 165), new DiagramPoint(500, 165)], ((DiagramLink)diagram.Find("ab")!).Route);
    }

    [Fact]
    public async Task AChangeWhileArrangingLeavesTheDiagramAsItIs()
    {
        var diagram = Chain(Plain);
        var layout = new WaitingLayout();
        var arranging = diagram.ArrangeAsync(layout, cancellationToken: TestContext.Current.CancellationToken);
        diagram.Move(["c"], new DiagramPoint(10, 0));
        layout.Release();

        var result = await arranging.ConfigureAwait(true);

        Assert.Equal(DiagramArrangeOutcome.Changed, result.Outcome);
        Assert.Equal(new DiagramRect(610, 0, 100, 50), Bounds(diagram, "c"));
    }

    [Fact]
    public async Task ANewerArrangeSupersedesTheOlder()
    {
        var diagram = Chain(Plain);
        var older = diagram.ArrangeAsync(new WaitingLayout(), cancellationToken: TestContext.Current.CancellationToken);

        var newer = await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(DiagramArrangeOutcome.Superseded, (await older.ConfigureAwait(true)).Outcome);
        Assert.Equal(DiagramArrangeOutcome.Arranged, newer.Outcome);
        Assert.Equal(new DiagramRect(0, 220, 100, 50), Bounds(diagram, "c"));
    }

    [Fact]
    public async Task AFailedLayoutReportsItsErrorAndChangesNothing()
    {
        var diagram = Chain(Plain);
        var before = diagram.Snapshot;

        var result = await diagram.ArrangeAsync(new RecordingLayout(new DiagramLayoutResult { Error = "No engine" }), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramArrangeResult(DiagramArrangeOutcome.Failed, "No engine"), result);
        Assert.Same(before, diagram.Snapshot);
    }

    [Fact]
    public async Task TheRegisteredLayoutIsTheDefault()
    {
        var diagram = new Diagram(Plain with { Layout = new DiagramStackLayout { Direction = DiagramStackDirection.Vertical } });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 300));

        await diagram.ArrangeAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(0, 70, 100, 50), Bounds(diagram, "b"));
    }

    [Fact]
    public async Task ArrangingSomethingThatIsNotAGroupThrows()
    {
        var diagram = Chain(Plain);

        await Assert.ThrowsAsync<DiagramException>(() => diagram.ArrangeAsync(groupId: "a", cancellationToken: TestContext.Current.CancellationToken));
    }

    private static Diagram Chain(DiagramSchema schema)
    {
        var diagram = new Diagram(schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Add(Node("c", 600, 0));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("bc", "b", "c"));
        return diagram;
    }

    private static Diagram Square(DiagramSchema schema)
    {
        var diagram = new Diagram(schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 50, 0));
        diagram.Add(Node("c", 0, 30));
        diagram.Add(Node("d", 50, 30));
        diagram.Add(Node("e", 25, 15));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("bd", "b", "d"));
        diagram.Connect(Link("dc", "d", "c"));
        diagram.Connect(Link("ca", "c", "a"));
        diagram.Connect(Link("ae", "a", "e"));
        return diagram;
    }

    private static DiagramRect Bounds(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds;

    private sealed class RecordingLayout(DiagramLayoutResult result) : IDiagramLayout
    {
        public DiagramLayoutRequest? Request { get; private set; }

        public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            return ValueTask.FromResult(result);
        }
    }

    private sealed class WaitingLayout : IDiagramLayout
    {
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => released.TrySetResult();

        public async ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken)
        {
            await released.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new DiagramLayoutResult { Positions = ImmutableDictionary.CreateRange(StringComparer.Ordinal, request.Nodes.Select(static x => new KeyValuePair<string, DiagramPoint>(x.Id, default))) };
        }
    }
}
