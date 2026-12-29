namespace MusselDiagram;

using MusselDiagram.Internal;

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
            new DiagramGroupType { Name = "pool", Sizing = DiagramSizing.Content, Padding = new DiagramThickness(0, 0, 0, 0), Arrangement = new DiagramStackLayout { Spacing = 0, Alignment = DiagramStackAlignment.Stretch } },
            new DiagramGroupType { Name = "rows", Sizing = DiagramSizing.Content, Padding = new DiagramThickness(0, 0, 0, 0), Arrangement = new DiagramStackLayout { Spacing = 0, Wrap = 2 } },
            new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content, Size = new DiagramSize(100, 60) }
        ],
        LinkTypes =
        [
            .. Schema.LinkTypes,
            new DiagramLinkType { Name = "labeled", Slots = [new DiagramLinkLabelSlot { Name = "label" }] },
            new DiagramLinkType { Name = "wrapped", Slots = [new DiagramLinkLabelSlot { Name = "label", Width = 80 }, new DiagramLinkLabelSlot { Name = "note", Format = new DiagramTextFormat { FontSize = 20 } }] }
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

    [Theory]
    [InlineData("arrow", "condition", null, 224.8)]
    [InlineData("labeled", "condition", null, 224.8)]
    [InlineData("labeled", "条件に合うものを次の工程へ", null, 316)]
    [InlineData("labeled", "条件 A", null, 198.4)]
    [InlineData("labeled", "𠮷野家", null, 196)]
    [InlineData("labeled", "yes\ncondition", null, 224.8)]
    [InlineData("wrapped", "条件に合うものを次の工程へ", null, 240)]
    [InlineData("wrapped", "a condition of the next step", null, 240)]
    [InlineData("wrapped", "条件に合うものを次の工程へ", "注記を付ける", 280)]
    [InlineData("wrapped", null, "note", 208)]
    public async Task LayersToTheRightAreAsFarApartAsTheTextOfTheirLabels(string type, string? label, string? note, double expected)
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("ab", "a", "b", type: type) with { Label = label, Texts = note is null ? [] : ImmutableDictionary<string, string>.Empty.Add("note", note) });

        await diagram.ArrangeAsync(new DiagramLayeredLayout { Direction = DiagramLayoutDirection.Right }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(expected, Bounds(diagram, "b").X, 6);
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

    [Theory]
    [InlineData(2, "200,46 0,110 0,200 200,200", "b a|c d")]
    [InlineData(2, "200,0 0,40 100,80", "b a|c")]
    [InlineData(0, "0,100 0,0", "b a")]
    public async Task AStackTakesLooseNodesRowByRow(int wrap, string places, string lines)
    {
        var diagram = new Diagram(Plain);
        foreach (var (i, place) in places.Split(' ').Index())
        {
            var point = place.Split(',');
            diagram.Add(Node(((char)('a' + i)).ToString(), Double.Parse(point[0], CultureInfo.InvariantCulture), Double.Parse(point[1], CultureInfo.InvariantCulture)));
        }

        await diagram.ArrangeAsync(new DiagramStackLayout { Wrap = wrap }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(lines, String.Join('|', diagram.Snapshot.Nodes.GroupBy(static x => x.Bounds.Y).OrderBy(static x => x.Key).Select(static x => String.Join(' ', x.OrderBy(static y => y.Bounds.X).Select(static y => y.Id)))));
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
    public void LinksFollowTheStretchedChildrenOfALine()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(new DiagramGroup { Id = "pool", Type = "pool", Bounds = new DiagramRect(0, 0, 10, 10) });
        diagram.Add(Group("lane", 0, 0, 150, 50, "pool"));
        diagram.Add(Node("a", 150, 0, "pool"));
        diagram.Add(Node("b", 250, 0, "pool"));
        diagram.Add(Node("c", 250, 280));
        diagram.Add(Node("d", 450, 60));
        diagram.Add(Node("e", 25, 500));
        diagram.Connect(Link("cd", "c", "d"));
        diagram.Connect(Link("le", "lane", "e"));
        var direct = Route(diagram, "cd");
        Assert.True(OrthogonalRouter.Crosses(direct, new DiagramRect(250, 0, 100, 250)));

        diagram.Resize("a", new DiagramRect(150, 0, 100, 250));
        Assert.Equal(new DiagramRect(250, 0, 100, 250), Bounds(diagram, "b"));
        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "cd"), Bounds(diagram, "b")));
        Assert.Equal([new(75, 250), new(75, 500)], Route(diagram, "le"));

        diagram.Resize("a", new DiagramRect(150, 0, 100, 50));
        Assert.Equal(direct, Route(diagram, "cd"));
        Assert.Equal([new(75, 50), new(75, 500)], Route(diagram, "le"));
    }

    [Fact]
    public void AStretchedLineShrinksToTheChildrenThatAreLeft()
    {
        var diagram = Pool();
        Assert.Equal([400, 400, 400], Heights(diagram, "tall", "small", "empty"));

        diagram.Delete(["tall"]);

        Assert.Equal([110, 110], Heights(diagram, "small", "empty"));
        Assert.Equal(new DiagramRect(0, 0, 240, 110), Bounds(diagram, "pool"));
        AssertSameAfterLoading(diagram);

        diagram.Delete(["n"]);
        Assert.Equal([60, 60], Heights(diagram, "small", "empty"));
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void AGroupThatFitsItsContentSetsItsLineOnlyWhenItWasTheLargest()
    {
        var diagram = Pool();

        diagram.Add(Node("m", Bounds(diagram, "n").X, Bounds(diagram, "n").Y + 60, "small"));
        Assert.Equal([400, 400, 400], Heights(diagram, "tall", "small", "empty"));
        AssertSameAfterLoading(diagram);

        diagram.Move(["m"], new DiagramPoint(0, 400));
        Assert.Equal([570, 570, 570], Heights(diagram, "tall", "small", "empty"));

        diagram.Move(["m"], new DiagramPoint(0, -300));
        Assert.Equal([270, 270, 270], Heights(diagram, "tall", "small", "empty"));
        AssertSameAfterLoading(diagram);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStretchedChildTakesItsOwnSizeWhenItsParentNoLongerStretches(bool merge)
    {
        var diagram = Pool();
        var pool = (DiagramGroup)diagram.Find("pool")! with { Type = "rows" };

        if (merge)
        {
            diagram.Merge([pool]);
        }
        else
        {
            diagram.Replace(pool);
        }

        Assert.Equal([400, 110, 60], Heights(diagram, "tall", "small", "empty"));
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void AChildThatGrowsPastItsNeighborKeepsItsPlace()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("pool", 0, 0, 10, 10) with { Type = "pool" });
        diagram.Add(Node("a", 0, 0, "pool"));
        diagram.Add(Node("b", 200, 0, "pool"));

        diagram.Resize("a", new DiagramRect(0, 0, 500, 50));

        Assert.Equal(new DiagramRect(0, 0, 500, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(500, 0, 100, 50), Bounds(diagram, "b"));

        diagram.Move(["a"], new DiagramPoint(310, 0));

        Assert.Equal(new DiagramRect(0, 0, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(100, 0, 500, 50), Bounds(diagram, "a"));
    }

    [Fact]
    public void AChildThatGrowsAtItsStartKeepsItsPlace()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("pool", 0, 0, 10, 10) with { Type = "pool" });
        diagram.Add(Node("a", 0, 0, "pool"));
        diagram.Add(Group("b", 200, 0, 10, 10, "pool") with { Type = "fit" });
        diagram.Add(Node("n", 120, 40, "b"));
        diagram.Add(Node("m", 120, 40, "b"));
        diagram.Add(Node("c", 2000, 0, "pool"));
        Assert.Equal([0, 100, 240], Lefts(diagram, "a", "b", "c"));

        diagram.Move(["n"], new DiagramPoint(-400, 0));
        Assert.Equal([0, 100, 640], Lefts(diagram, "a", "b", "c"));

        diagram.Resize("c", new DiagramRect(-360, 0, 1100, 110));
        Assert.Equal([0, 100, 640], Lefts(diagram, "a", "b", "c"));
        Assert.Equal(1100, Bounds(diagram, "c").Width);
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void AnUndoAfterASkippedChangeKeepsTheLinesOfAStack()
    {
        var diagram = Rows(Node("a", 0, 0, "rows"));
        DiagramPoint[] places = [new(0, 0), new(100, 0), new(0, 50), new(100, 50), new(0, 100), new(100, 100)];
        Assert.Equal(places, TopLefts(diagram, "a", "b", "c", "d", "e", "f"));

        diagram.Resize("a", new DiagramRect(0, 0, 500, 300));
        Assert.Equal([new(0, 0), new(500, 0), new(0, 300), new(100, 300), new(0, 350), new(100, 350)], TopLefts(diagram, "a", "b", "c", "d", "e", "f"));

        diagram.Add(Node("other", 2000, 2000), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
        diagram.Undo();

        Assert.Equal(places, TopLefts(diagram, "a", "b", "c", "d", "e", "f"));
    }

    [Fact]
    public void AnUndoAfterASkippedChangePutsADeletedChildBackIntoItsLine()
    {
        var diagram = Rows(Node("a", 0, 0, "rows"));
        var places = TopLefts(diagram, "a", "b", "c", "d", "e", "f");

        diagram.Delete(["b"]);
        Assert.Equal([new(0, 0), new(100, 0), new(0, 50), new(100, 50), new(0, 100)], TopLefts(diagram, "a", "c", "d", "e", "f"));

        diagram.Add(Node("other", 2000, 2000), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
        diagram.Undo();

        Assert.Equal(places, TopLefts(diagram, "a", "b", "c", "d", "e", "f"));
    }

    [Fact]
    public void AnUndoAfterASkippedChangeKeepsTheHeightOfAStretchedLine()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("pool", 0, 0, 10, 10) with { Type = "pool" });
        diagram.Add(Group("a", 0, 0, 10, 10, "pool") with { Type = "fit" });
        diagram.Add(Node("pin", 400, 0, "pool", "pin") with { Bounds = new DiagramRect(400, 0, 100, 200) });
        Assert.Equal([200, 200], Heights(diagram, "a", "pin"));

        using (diagram.BeginUpdate())
        {
            diagram.Add(Node("n", 20, 40, "a"));
            diagram.Replace((DiagramNode)diagram.Find("pin")! with { Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });
        }

        Assert.Equal([110, 200], Heights(diagram, "a", "pin"));
        diagram.Add(Node("other", 2000, 2000), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
        diagram.Undo();

        Assert.Equal([200, 200], Heights(diagram, "a", "pin"));
    }

    [Fact]
    public async Task AStackKeepsItsLinesWhenTheInsideOfAChildIsArranged()
    {
        var diagram = Rows(Group("a", 0, 0, 100, 50, "rows") with { Type = "column" });
        for (var i = 0; i < 4; i++)
        {
            diagram.Add(Node($"a{i}", 20 + (i * 160), 40, "a"));
        }

        Assert.Equal([new(0, 0), new(620, 0), new(0, 110), new(100, 110), new(0, 160), new(100, 160)], TopLefts(diagram, "a", "b", "c", "d", "e", "f"));

        await diagram.ArrangeAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new DiagramRect(0, 0, 140, 320), Bounds(diagram, "a"));
        Assert.Equal([new(0, 0), new(140, 0), new(0, 320), new(100, 320), new(0, 370), new(100, 370)], TopLefts(diagram, "a", "b", "c", "d", "e", "f"));

        await diagram.ArrangeAsync(new DiagramStackLayout(), "a", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new DiagramRect(0, 0, 500, 110), Bounds(diagram, "a"));
        Assert.Equal([new(0, 0), new(500, 0), new(0, 110), new(100, 110), new(0, 160), new(100, 160)], TopLefts(diagram, "a", "b", "c", "d", "e", "f"));
    }

    [Fact]
    public void AWrappedStackKeepsItsLinesWhenTheSecondIsTaller()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("rows", 0, 0, 10, 10) with { Type = "rows" });
        diagram.Add(Node("a", 0, 0, "rows"));
        diagram.Add(Node("b", 200, 0, "rows"));
        diagram.Add(Node("c", 0, 500, "rows") with { Bounds = new DiagramRect(0, 500, 100, 300) });
        diagram.Add(Node("d", 200, 500, "rows") with { Bounds = new DiagramRect(200, 500, 100, 300) });
        DiagramPoint[] places = [new(0, 0), new(100, 0), new(0, 50), new(100, 50)];
        Assert.Equal(places, TopLefts(diagram, "a", "b", "c", "d"));

        diagram.Move(["a"], new DiagramPoint(1, 0));

        Assert.Equal(places, TopLefts(diagram, "a", "b", "c", "d"));
        AssertSameAfterLoading(diagram);
    }

    [Theory]
    [InlineData("stack")]
    [InlineData("layered")]
    [InlineData("layer")]
    [InlineData("tree")]
    [InlineData("mind map")]
    public async Task GroupsKeepTheOrderThatIsSeenWhenTheirInsideTakesAnotherShape(string name)
    {
        IDiagramLayout layout = name switch
        {
            "stack" => new DiagramStackLayout(),
            "layered" or "layer" => new DiagramLayeredLayout(),
            "tree" => new DiagramTreeLayout(),
            _ => new DiagramMindMapLayout()
        };
        var diagram = new Diagram(Plain);
        diagram.Add(Group("a", 0, 0, 140, 500));
        for (var i = 0; i < 6; i++)
        {
            diagram.Add(Node($"a{i}", 20, 40 + (i * 70), "a"));
            if ((layout is DiagramMindMapLayout) && (i > 0))
            {
                diagram.Connect(Link($"l{i}", $"a{i - 1}", $"a{i}"));
            }
        }

        diagram.Add(Group("b", 200, 0, 140, 110));
        diagram.Add(Node("b0", 220, 40, "b"));
        if (name == "layer")
        {
            diagram.Add(Node("top", 120, -200));
            diagram.Connect(Link("ta", "top", "a"));
            diagram.Connect(Link("tb", "top", "b"));
        }

        await diagram.ArrangeAsync(layout, cancellationToken: TestContext.Current.CancellationToken);

        var (a, b) = (Bounds(diagram, "a"), Bounds(diagram, "b"));
        Assert.True(a.Width > 600);
        Assert.True(layout is DiagramMindMapLayout ? b.Bottom < a.Y : a.Right < b.X);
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
        Assert.Equal([new DiagramPoint(220, 165), new DiagramPoint(500, 165)], Route(diagram, "ab"));
    }

    [Theory]
    [InlineData(2e12, true)]
    [InlineData(2.000001e12, false)]
    public async Task ARouteOfALayoutIsKeptUpToTheEdgeOfTheRouteRange(double x, bool isKept)
    {
        var diagram = Pair();
        ImmutableArray<DiagramPoint> route = [new(100, 25), new(x, 25), new(300, 25)];

        await diagram.ArrangeAsync(RouteLayout(route), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(isKept ? route : [new(100, 25), new(300, 25)], Route(diagram, "ab"));
    }

    [Fact]
    public async Task ALayoutThatGivesTheSameRoutesChangesNothing()
    {
        var diagram = Pair();
        var before = diagram.Snapshot;

        await diagram.ArrangeAsync(RouteLayout(Route(diagram, "ab")), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Same(before, diagram.Snapshot);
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

    private static Diagram Pool()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("pool", 0, 0, 10, 10) with { Type = "pool" });
        diagram.Add(Group("small", 400, 0, 10, 10, "pool") with { Type = "fit" });
        diagram.Add(Node("n", 420, 40, "small"));
        diagram.Add(Group("empty", 600, 0, 10, 10, "pool") with { Type = "fit" });
        diagram.Add(Group("tall", 900, 0, 300, 400, "pool"));
        return diagram;
    }

    private static Diagram Rows(DiagramBox first)
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Group("rows", 0, 0, 10, 10) with { Type = "rows" });
        diagram.Add(first);
        diagram.Add(Node("b", 200, 0, "rows"));
        diagram.Add(Node("c", 0, 1000, "rows"));
        diagram.Add(Node("d", 200, 1000, "rows"));
        diagram.Add(Node("e", 0, 2000, "rows"));
        diagram.Add(Node("f", 200, 2000, "rows"));
        return diagram;
    }

    private static double[] Lefts(Diagram diagram, params string[] ids) => [.. ids.Select(x => Bounds(diagram, x).X)];

    private static double[] Heights(Diagram diagram, params string[] ids) => [.. ids.Select(x => Bounds(diagram, x).Height)];

    private static DiagramPoint[] TopLefts(Diagram diagram, params string[] ids) => [.. ids.Select(x => new DiagramPoint(Bounds(diagram, x).X, Bounds(diagram, x).Y))];

    private static void AssertSameAfterLoading(Diagram diagram)
    {
        var loaded = new Diagram(diagram.Schema);
        Assert.Empty(loaded.LoadJson(diagram.ToJson()));
        foreach (var box in diagram.Snapshot.Groups.Concat<DiagramBox>(diagram.Snapshot.Nodes))
        {
            Assert.Equal((box.Id, box.Bounds), (box.Id, Bounds(loaded, box.Id)));
        }
    }

    private static DiagramRect Bounds(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds;

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;

    private static Diagram Pair()
    {
        var diagram = new Diagram(Plain);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("ab", "a", "b"));
        return diagram;
    }

    private static RecordingLayout RouteLayout(ImmutableArray<DiagramPoint> route) =>
        new(new DiagramLayoutResult { Routes = ImmutableDictionary.CreateRange(StringComparer.Ordinal, [new KeyValuePair<string, ImmutableArray<DiagramPoint>>("ab", route)]) });

    private sealed class RecordingLayout(DiagramLayoutResult result) : IDiagramLayout
    {
        public DiagramLayoutRequest? Request { get; private set; }

        public Task<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(result);
        }
    }

    private sealed class WaitingLayout : IDiagramLayout
    {
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => released.TrySetResult();

        public async Task<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken)
        {
            await released.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new DiagramLayoutResult { Positions = ImmutableDictionary.CreateRange(StringComparer.Ordinal, request.Nodes.Select(static x => new KeyValuePair<string, DiagramPoint>(x.Id, default))) };
        }
    }
}
