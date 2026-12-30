namespace MusselDiagram;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class TreeGroupTests
{
    private static readonly DiagramSchema TreeSchema = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "central", TreeArrangement = new DiagramMindMapLayout() },
            new DiagramNodeType { Name = "decision", TreeArrangement = new DiagramTreeLayout { Direction = DiagramLayoutDirection.Right } }
        ],
        GroupTypes =
        [
            .. Schema.GroupTypes,
            new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content },
            new DiagramGroupType { Name = "fold", Collapsible = true },
            new DiagramGroupType { Name = "column", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout { Direction = DiagramStackDirection.Vertical } }
        ],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }]
    };

    [Theory]
    [InlineData("central")]
    [InlineData("decision")]
    public void ALinkThatClosesACycleOfATreeIsDrawnButDoesNotCount(string type)
    {
        var diagram = Create(Node("a", 0, 0, type: type), Node("b", 300, 0, type: type), Node("c", 600, 0, type: type));
        Connect(diagram, "a", "b");
        Connect(diagram, "b", "c");
        var boxes = Boxes(diagram);

        Connect(diagram, "c", "a");

        Assert.Equal(boxes, Boxes(diagram));
        AssertStill(diagram);
        AssertParents(diagram, ("b", "a"), ("c", "b"));
        Assert.Equal([true, true, false], diagram.Snapshot.Links.Select(Trees(diagram).IsTreeLink));

        diagram.Delete(["ab"]);

        AssertParents(diagram, ("c", "b"), ("a", "c"));
        AssertStill(diagram);
    }

    [Fact]
    public void ASecondParentThatClosesACycleDoesNotCount()
    {
        var diagram = Create(Node("r", 0, 0, type: "central"), Node("a", 300, 0), Node("b", 600, 0), Node("c", 900, 0));
        Connect(diagram, "r", "a");
        Connect(diagram, "a", "b");
        Connect(diagram, "b", "c");

        Connect(diagram, "c", "a");
        Connect(diagram, "r", "c");

        Assert.Equal(["a", "c"], Trees(diagram).ChildrenOf("r"));
        Assert.Empty(Trees(diagram).ChildrenOf("c"));
        AssertStill(diagram);
    }

    [Fact]
    public void ALinkThatClosesACycleThroughASecondParentDoesNotCount()
    {
        var diagram = Create(Node("r", 0, 0), Node("a", 300, 0), Node("x", 600, 0));
        Connect(diagram, "r", "a");
        Connect(diagram, "x", "a");

        Connect(diagram, "a", "x");

        Assert.Empty(Trees(diagram).ChildrenOf("a"));
        AssertParents(diagram, ("a", "r"));
    }

    [Fact]
    public void ASecondParentThatAGroupAroundTheElementLeadsToDoesNotCount()
    {
        var diagram = Create(Group("g", 300, 0, 200, 200), Node("n", 340, 80, "g"), Node("q", 0, 0), Node("x", 600, 0));
        Connect(diagram, "g", "x");
        Connect(diagram, "q", "n");

        Connect(diagram, "x", "n");

        Assert.Empty(Trees(diagram).ChildrenOf("x"));
        AssertParents(diagram, ("n", "q"), ("x", "g"));
    }

    [Fact]
    public void AnElementPlacedByItsGroupIsNotMovedAlongItsTree()
    {
        var diagram = Create(Node("r", 0, 300, type: "central"), Group("s", 400, 260, 10, 10) with { Type = "column" }, Node("a", 420, 300, "s"), Node("b", 400, 0), Node("c", 400, 600));
        Connect(diagram, "r", "a");
        Connect(diagram, "r", "b");
        Connect(diagram, "r", "c");

        Assert.InRange(Bounds(diagram, "a").Y, Bounds(diagram, "b").Y + 1, Bounds(diagram, "c").Y - 1);
        Assert.Null(Step("a", DiagramLayoutDirection.Left));
        Assert.Null(Step("a", DiagramLayoutDirection.Down));
        Assert.Equal(Bounds(diagram, "c").Y + 1 - Bounds(diagram, "b").Y, Step("b", DiagramLayoutDirection.Down)!.Value.Y);

        DiagramPoint? Step(string id, DiagramLayoutDirection key) => TreeEdits.Step(diagram.Snapshot, diagram.Index, id, key);
    }

    [Theory]
    [InlineData("g", "n")]
    [InlineData("n", "g")]
    public void AGroupAndItsContentDoNotBelongToOneTree(string first, string second)
    {
        var diagram = Create(Node("r", 0, 0, type: "central"), Group("g", 300, 0, 200, 200) with { Type = "fit" }, Group("h", 320, 40, 150, 150, "g") with { Type = "fit" }, Node("n", 340, 80, "h"));
        Connect(diagram, "r", first);

        Connect(diagram, "r", second);

        Assert.Equal([first], Trees(diagram).ChildrenOf("r"));
        AssertStill(diagram);
    }

    [Theory]
    [InlineData("g", "n")]
    [InlineData("n", "g")]
    public void ALinkBetweenAGroupAndItsContentDoesNotCount(string source, string target)
    {
        var diagram = Create(Node("r", 0, 0, type: "central"), Group("g", 300, 0, 200, 200) with { Type = "fit" }, Node("n", 340, 80, "g", "central"));
        Connect(diagram, "r", "g");

        Connect(diagram, source, target);

        AssertParents(diagram, ("g", "r"));
        AssertStill(diagram);
    }

    [Fact]
    public void TwoTreesDoNotSurroundTheRootsOfEachOther()
    {
        var diagram = Create(
            Group("g", 300, 0, 200, 200), Group("h", 300, 600, 200, 200),
            Node("a", 340, 640, "h", "central"), Node("b", 340, 80, "g", "central"));
        Connect(diagram, "a", "g");

        Connect(diagram, "b", "h");

        AssertParents(diagram, ("g", "a"));
        AssertStill(diagram);
    }

    [Fact]
    public void ALinkStopsCountingWhileAGroupTakesItsEndIn()
    {
        var diagram = Create(Node("r", 0, 0, type: "central"), Group("g", 300, 0, 200, 200) with { Type = "fit" }, Node("m", 340, 80, "g"), Node("n", 300, 400));
        Connect(diagram, "r", "g");
        Connect(diagram, "r", "n");
        Assert.Equal(["g", "n"], Trees(diagram).ChildrenOf("r"));

        diagram.SetParent(["n"], "g");
        Assert.Equal(["g"], Trees(diagram).ChildrenOf("r"));
        AssertStill(diagram);

        diagram.SetParent(["n"], null);
        Assert.Equal(["g", "n"], Trees(diagram).ChildrenOf("r"));
        AssertStill(diagram);
    }

    [Fact]
    public void MovingANodeLeavesWhatOnlyAnUncountedLinkReaches()
    {
        var diagram = Create(Node("a", 0, 0), Node("b", 300, 0), Node("c", 600, 0));
        Connect(diagram, "a", "b");
        Connect(diagram, "b", "c");
        Connect(diagram, "c", "a");

        diagram.Move(["b"], new DiagramPoint(0, 100));

        Assert.Equal([0, 100, 100], [Bounds(diagram, "a").Y, Bounds(diagram, "b").Y, Bounds(diagram, "c").Y]);
    }

    [Fact]
    public void AnArrangedGroupDecidesThePlaceOfItsChildAndTheBranchesFollowTheChild()
    {
        var diagram = Create(Node("r", 0, 0, type: "central"), Group("s", 400, 400, 10, 10) with { Type = "column" }, Node("a", 420, 440, "s"), Node("b", 420, 600, "s"), Node("c", 900, 600), Node("d", 300, 0));
        var place = Bounds(diagram, "b");

        Connect(diagram, "r", "b");
        Connect(diagram, "b", "c");
        Connect(diagram, "r", "d");

        Assert.Equal(place, Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(place.Right + 60, place.Y, 100, 50), Bounds(diagram, "c"));
        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "d"));
        AssertStill(diagram);

        diagram.Move(["b"], new DiagramPoint(0, -200));

        Assert.Equal(new DiagramPoint(420, 440), new DiagramPoint(Bounds(diagram, "b").X, Bounds(diagram, "b").Y));
        Assert.Equal(new DiagramRect(580, 440, 100, 50), Bounds(diagram, "c"));
        AssertStill(diagram);
    }

    [Fact]
    public void BranchesOfAChildOfAnArrangedGroupGrowAwayFromTheRoot()
    {
        var diagram = Create(Node("r", 0, 0, type: "central"), Group("s", -500, 0, 10, 10) with { Type = "column" }, Node("a", -480, 40, "s"), Node("b", -200, 0), Node("c", -200, 100));
        Connect(diagram, "r", "a");

        Connect(diagram, "a", "b");
        Connect(diagram, "a", "c");

        Assert.Equal(-480, Bounds(diagram, "a").X);
        Assert.Equal([-640, -640], [Bounds(diagram, "b").X, Bounds(diagram, "c").X]);
        AssertStill(diagram);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnElementStaysWhereItIsInAGroupThatIsPlacedByOthers(bool stacked)
    {
        var diagram = Create(
            Node("r", 0, 0, type: "central"), Group("s", 1000, 1000, 10, 10) with { Type = "column" }, Group("g", 1020, 1040, 200, 200, stacked ? "s" : null),
            Node("a", 1060, 1100, "g"), Node("t", 0, 600, type: "central"), Node("b", 2000, 2000));
        if (!stacked)
        {
            Connect(diagram, "r", "g");
        }

        var (group, place) = (Bounds(diagram, "g"), Bounds(diagram, "a"));

        Connect(diagram, "t", "a");
        Connect(diagram, "a", "b");

        Assert.Equal((group, place), (Bounds(diagram, "g"), Bounds(diagram, "a")));
        Assert.Equal(new DiagramRect(place.Right + 60, place.Y, 100, 50), Bounds(diagram, "b"));
        AssertStill(diagram);
    }

    [Theory]
    [InlineData("central")]
    [InlineData("decision")]
    public void ATreeFollowsARootThatItsArrangedGroupMoves(string type)
    {
        var diagram = Create(Group("s", 0, 0, 10, 10) with { Type = "column" }, Node("a", 20, 40, "s"), Node("r", 20, 200, "s", type), Node("b", 400, 200), Node("c", 400, 300), Node("d", 700, 300));
        Connect(diagram, "r", "b");
        Connect(diagram, "r", "c");
        Connect(diagram, "c", "d");
        var (root, b, c, d) = (Bounds(diagram, "r"), Bounds(diagram, "b"), Bounds(diagram, "c"), Bounds(diagram, "d"));

        diagram.Resize("a", Bounds(diagram, "a") with { Height = 250 });

        var offset = new DiagramPoint(0, 200);
        Assert.Equal([root.Offset(offset), b.Offset(offset), c.Offset(offset), d.Offset(offset)], [Bounds(diagram, "r"), Bounds(diagram, "b"), Bounds(diagram, "c"), Bounds(diagram, "d")]);
        AssertStill(diagram);
    }

    [Fact]
    public void AGroupAroundABranchFollowsARootThatItsArrangedGroupMoves()
    {
        var diagram = Create(Group("s", 0, 0, 10, 10) with { Type = "column" }, Node("a", 20, 40, "s"), Node("r", 20, 200, "s", "central"), Group("g", 400, 200, 10, 10) with { Type = "fit" }, Node("b", 420, 240, "g"));
        Connect(diagram, "r", "b");
        var group = Bounds(diagram, "g");

        diagram.Resize("a", Bounds(diagram, "a") with { Height = 250 });

        Assert.Equal(group.Offset(new DiagramPoint(0, 200)), Bounds(diagram, "g"));
        AssertStill(diagram);
    }

    [Fact]
    public void AnElementPlacedByOthersStaysWhenItsRootMoves()
    {
        var diagram = Create(Group("s", 0, 0, 10, 10) with { Type = "column" }, Node("a", 20, 40, "s"), Node("r", 20, 200, "s", "central"),
            Node("q", 300, 200, type: "decision"), Group("g", 600, 200, 10, 10) with { Type = "fit" }, Node("b", 620, 240, "g"), Node("c", 620, 400, "g"));
        Connect(diagram, "q", "g");
        Connect(diagram, "r", "b");
        var boxes = Boxes(diagram).Where(static x => !"sar".Contains(x[0], StringComparison.Ordinal)).ToArray();

        diagram.Resize("a", Bounds(diagram, "a") with { Height = 250 });

        Assert.Equal(boxes, Boxes(diagram).Where(static x => !"sar".Contains(x[0], StringComparison.Ordinal)));
        AssertStill(diagram);
    }

    [Fact]
    public void AnElementOfAnotherTreeStaysWhenItsSecondParentMoves()
    {
        var diagram = Create(Group("s", 0, 0, 10, 10) with { Type = "column" }, Node("a", 20, 40, "s"), Node("r", 20, 200, "s", "central"), Node("q", 300, 500, type: "decision"), Node("b", 600, 500), Node("c", 600, 600));
        Connect(diagram, "q", "b");
        Connect(diagram, "q", "c");
        Connect(diagram, "r", "b");
        var (q, b, c) = (Bounds(diagram, "q"), Bounds(diagram, "b"), Bounds(diagram, "c"));

        diagram.Resize("a", Bounds(diagram, "a") with { Height = 250 });

        Assert.Equal([q, b, c], [Bounds(diagram, "q"), Bounds(diagram, "b"), Bounds(diagram, "c")]);
        AssertStill(diagram);
    }

    [Fact]
    public void HiddenBranchesFollowARootThatItsArrangedGroupMoves()
    {
        var diagram = Create(Group("s", 0, 0, 10, 10) with { Type = "column" }, Node("a", 20, 40, "s"), Node("r", 20, 200, "s", "central"), Node("b", 400, 200));
        Connect(diagram, "r", "b");
        var place = Bounds(diagram, "b");
        diagram.Replace(Box(diagram, "r") with { Collapsed = true });

        diagram.Resize("a", Bounds(diagram, "a") with { Height = 250 });
        diagram.Replace(Box(diagram, "r") with { Collapsed = false });

        Assert.Equal(place.Offset(new DiagramPoint(0, 200)), Bounds(diagram, "b"));
        AssertStill(diagram);
    }

    [Fact]
    public void ATreeFollowsARootInsideAGroupThatAnotherTreeMoves()
    {
        var diagram = Create(Node("r", 0, 0, type: "central"), Node("a", 300, 0), Group("g", 300, 300, 10, 10) with { Type = "fit" }, Node("t", 320, 340, "g", "central"), Node("b", 700, 340));
        Connect(diagram, "r", "a");
        Connect(diagram, "r", "g");
        Connect(diagram, "t", "b");
        AssertBranch();

        diagram.Resize("a", Bounds(diagram, "a") with { Height = 400 });

        AssertBranch();
        AssertStill(diagram);

        void AssertBranch() => Assert.Equal(new DiagramRect(Bounds(diagram, "t").Right + 60, Bounds(diagram, "t").Y, 100, 50), Bounds(diagram, "b"));
    }

    [Fact]
    public void GrowthInsideNestedGroupsReachesEveryTreeAroundIt()
    {
        var diagram = Create(
            Node("d", 0, 0, type: "decision"),
            Group("outer", 300, 0, 400, 400) with { Type = "fit" },
            Node("e", 300, 600),
            Node("a", 320, 40, "outer", type: "decision"),
            Group("inner", 600, 40, 200, 200, "outer") with { Type = "fit" },
            Node("f", 600, 400, "outer"),
            Node("b", 620, 80, "inner", type: "decision"),
            Node("c", 900, 80, "inner"));
        Connect(diagram, "d", "outer");
        Connect(diagram, "d", "e");
        Connect(diagram, "a", "inner");
        Connect(diagram, "a", "f");
        Connect(diagram, "b", "c");

        for (var i = 0; i < 3; i++)
        {
            diagram.Add(Node($"x{i}", 900, 300 + (i * 100), "inner"));
            Connect(diagram, "b", $"x{i}");

            Assert.Equal(20, Bounds(diagram, "f").Y - Bounds(diagram, "inner").Bottom, 6);
            Assert.Equal(20, Bounds(diagram, "e").Y - Bounds(diagram, "outer").Bottom, 6);
        }

        AssertStill(diagram);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(60d)]
    [InlineData(300d)]
    public void OpeningAGroupOfATreeGrowsTheGroupAroundItOnlyAsFarAsItsContent(double? y)
    {
        var diagram = Create(
            Group("o", -20, -200, 600, 400), Node("r", 0, 0, "o", "central"), Node("a", 300, -150, "o"),
            Group("g", 300, 0, 200, 150, "o") with { Type = "fold" }, Node("n", 320, 40, "g"));
        Connect(diagram, "r", "a");
        Connect(diagram, "r", "g");
        DiagramRect[] needed = [Bounds(diagram, "r"), Bounds(diagram, "a"), Bounds(diagram, "g")];
        diagram.Resize("o", Around(needed));
        var outer = Bounds(diagram, "o");
        diagram.Replace(Box(diagram, "g") with { Collapsed = true });
        Assert.Equal(outer, Bounds(diagram, "o"));

        if (y is { } offset)
        {
            diagram.Add(Node("m", Bounds(diagram, "g").X + 80, Bounds(diagram, "g").Y + offset, "g"));
        }
        else
        {
            diagram.Replace(Box(diagram, "g") with { Collapsed = false });
        }

        Assert.False(Box(diagram, "g").Collapsed);
        var content = Around([Bounds(diagram, "r"), Bounds(diagram, "a"), Bounds(diagram, "g")]);
        Assert.Equal(y > 100, content.Height > outer.Height);
        Assert.Equal(new DiagramRect(outer.X, Math.Min(outer.Y, content.Y), outer.Width, Math.Max(outer.Bottom, content.Bottom) - Math.Min(outer.Y, content.Y)), Bounds(diagram, "o"));

        static DiagramRect Around(DiagramRect[] boxes)
        {
            var (left, top) = (boxes.Min(static x => x.X) - 20, boxes.Min(static x => x.Y) - 40);
            return new DiagramRect(left, top, boxes.Max(static x => x.Right) + 20 - left, boxes.Max(static x => x.Bottom) + 20 - top);
        }
    }

    private static Diagram Create(params DiagramElement[] elements)
    {
        var diagram = new Diagram(TreeSchema);
        foreach (var element in elements)
        {
            diagram.Add(element);
        }

        return diagram;
    }

    private static void AssertStill(Diagram diagram)
    {
        var boxes = Boxes(diagram);
        foreach (var box in diagram.Snapshot.Nodes.Concat<DiagramBox>(diagram.Snapshot.Groups).ToArray())
        {
            diagram.Move([box.Id], new DiagramPoint(0, 1));
            diagram.Move([box.Id], new DiagramPoint(0, -1));
            Assert.Equal(boxes, Boxes(diagram));
        }
    }

    private static void AssertParents(Diagram diagram, params (string Id, string Parent)[] parents) =>
        Assert.Equal(parents, diagram.Snapshot.Groups.Concat<DiagramBox>(diagram.Snapshot.Nodes).Where(x => Trees(diagram).ParentOf(x.Id) is not null).Select(x => (x.Id, Trees(diagram).ParentOf(x.Id)!)).OrderBy(x => Array.IndexOf(parents, x)));

    private static string[] Boxes(Diagram diagram) =>
        [.. diagram.Snapshot.Groups.Concat<DiagramBox>(diagram.Snapshot.Nodes).Select(static x => $"{x.Id} {x.Bounds.X:0.######} {x.Bounds.Y:0.######} {x.Bounds.Width:0.######} {x.Bounds.Height:0.######}").Order(StringComparer.Ordinal)];

    private static TreeIndex Trees(Diagram diagram) => diagram.Snapshot.TreesOf(diagram.Index);

    private static void Connect(Diagram diagram, string source, string target) => diagram.Connect(Link(source + target, source, target, type: "branch"));

    private static DiagramBox Box(Diagram diagram, string id) => (DiagramBox)diagram.Find(id)!;

    private static DiagramRect Bounds(Diagram diagram, string id) => Box(diagram, id).Bounds;
}
