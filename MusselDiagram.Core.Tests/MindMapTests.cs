namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class MindMapTests
{
    private static readonly DiagramSchema MindSchema = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "central", TreeArrangement = new DiagramMindMapLayout() },
            new DiagramNodeType { Name = "decision", TreeArrangement = new DiagramTreeLayout { Direction = DiagramLayoutDirection.Right } },
            new DiagramNodeType { Name = "org", TreeArrangement = new DiagramTreeLayout() },
            new DiagramNodeType { Name = "topic", Sizing = DiagramSizing.Content, MinSize = new DiagramSize(40, 20) },
            new DiagramNodeType { Name = "fixed", Undeletable = true },
            new DiagramNodeType { Name = "pin", Attachable = true }
        ],
        GroupTypes =
        [
            .. Schema.GroupTypes,
            new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content },
            new DiagramGroupType { Name = "column", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout { Direction = DiagramStackDirection.Vertical } },
            new DiagramGroupType { Name = "rows", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout { Wrap = 2 } }
        ],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }]
    };

    [Fact]
    public void ChildrenOfAMindMapRootGoToTheSideTheyArePlacedOn()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, 0);
        AddChild(diagram, "r", "b", -300, 0);

        Assert.Equal(new DiagramRect(0, 0, 100, 50), Bounds(diagram, "r"));
        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(-160, 0, 100, 50), Bounds(diagram, "b"));
    }

    [Fact]
    public void SiblingsStackInTheOrderOfTheirHeightAroundTheirParent()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, 100);
        AddChild(diagram, "r", "c", 300, -100);
        AddChild(diagram, "a", "a1", 500, 0);
        AddChild(diagram, "a", "a2", 500, 100);

        Assert.Equal(new DiagramRect(160, -70, 100, 50), Bounds(diagram, "c"));
        Assert.Equal(new DiagramRect(160, 35, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(320, 0, 100, 50), Bounds(diagram, "a1"));
        Assert.Equal(new DiagramRect(320, 70, 100, 50), Bounds(diagram, "a2"));
    }

    [Fact]
    public void AChildPlacedOnTheRootGoesToTheLighterSideAndToTheRightOnATie()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, 0);
        AddChild(diagram, "r", "d", 0, 0);
        AddChild(diagram, "r", "e", 0, 0);

        Assert.Equal(new DiagramRect(-160, 0, 100, 50), Bounds(diagram, "d"));
        Assert.Equal(new DiagramRect(160, -35, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(160, 35, 100, 50), Bounds(diagram, "e"));
    }

    [Fact]
    public void ATreeLayoutRootArrangesItsTreeInItsDirection()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("q", 0, 0, type: "decision"));
        AddChild(diagram, "q", "x", 300, -100);
        AddChild(diagram, "q", "y", 300, 100);
        AddChild(diagram, "y", "y1", 600, 100);

        Assert.Equal(new DiagramRect(0, 0, 100, 50), Bounds(diagram, "q"));
        Assert.Equal(new DiagramRect(160, -35, 100, 50), Bounds(diagram, "x"));
        Assert.Equal(new DiagramRect(160, 35, 100, 50), Bounds(diagram, "y"));
        Assert.Equal(new DiagramRect(320, 35, 100, 50), Bounds(diagram, "y1"));
    }

    [Fact]
    public void ATreeWithoutAnArrangedRootKeepsItsPositions()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("p", 0, 0));
        AddChild(diagram, "p", "c", 500, 300);

        Assert.Equal(new DiagramRect(500, 300, 100, 50), Bounds(diagram, "c"));
    }

    [Fact]
    public void AnUndoAfterASkippedChangeBringsTheOrderOfTheBranchesBack()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("p", 0, 0));
        AddChild(diagram, "p", "a", 200, 0);
        AddChild(diagram, "p", "b", 200, 100);
        diagram.BringToFront(["pa"]);
        Assert.Equal(["b", "a"], diagram.Snapshot.TreesOf(diagram.Index).ChildrenOf("p"));
        diagram.Replace(Box(diagram, "b") with { Label = "x" }, new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

        diagram.Undo();

        Assert.Equal(["a", "b"], diagram.Snapshot.TreesOf(diagram.Index).ChildrenOf("p"));
    }

    [Fact]
    public void CollapsingHidesTheDescendantsAndArrangesTheRestInTheSameStep()
    {
        var diagram = Branches();
        Assert.Equal(70, Bounds(diagram, "b").Y);
        diagram.ClearHistory();

        diagram.Replace(Box(diagram, "a") with { Collapsed = true });

        var trees = diagram.Snapshot.TreesOf(diagram.Index);
        Assert.True(trees.IsHidden("a1"));
        Assert.True(trees.IsHidden("a2"));
        Assert.True(trees.IsHidden("aa1"));
        Assert.False(trees.IsHidden("a"));
        Assert.False(trees.IsHidden("ra"));
        Assert.Equal(2, trees.HiddenCount("a"));
        Assert.Equal(new DiagramRect(160, -35, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(160, 35, 100, 50), Bounds(diagram, "b"));

        diagram.Undo();
        Assert.False(Box(diagram, "a").Collapsed);
        Assert.Equal(70, Bounds(diagram, "b").Y);
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public void HiddenDescendantsMoveWithTheirCollapsedNode()
    {
        var diagram = Branches();
        diagram.Replace(Box(diagram, "a") with { Collapsed = true });
        var offset = new DiagramPoint(Bounds(diagram, "a1").X - Bounds(diagram, "a").X, Bounds(diagram, "a1").Y - Bounds(diagram, "a").Y);

        AddChild(diagram, "r", "c", 300, -300);

        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(offset, new DiagramPoint(Bounds(diagram, "a1").X - Bounds(diagram, "a").X, Bounds(diagram, "a1").Y - Bounds(diagram, "a").Y));
    }

    [Fact]
    public void AddingAChildToACollapsedNodeExpandsItInTheSameStep()
    {
        var diagram = Branches();
        diagram.Replace(Box(diagram, "a") with { Collapsed = true });
        diagram.Add(Node("a3", 500, 300));

        diagram.Connect(Branch("aa3", "a", "a3"));
        Assert.False(Box(diagram, "a").Collapsed);
        Assert.False(diagram.Snapshot.TreesOf(diagram.Index).IsHidden("a1"));

        diagram.Undo();
        Assert.True(Box(diagram, "a").Collapsed);
        Assert.False(diagram.Snapshot.Contains("aa3"));
    }

    [Fact]
    public void ABoxMovedIntoAHiddenGroupIsHiddenToo()
    {
        var diagram = MindMap();
        diagram.Add(Group("g", 300, 0, 300, 200));
        diagram.Add(Node("n", 800, 0));
        diagram.Connect(Branch("rg", "r", "g"));
        diagram.Replace(Box(diagram, "r") with { Collapsed = true });

        diagram.SetParent(["n"], "g");
        Assert.True(diagram.Snapshot.TreesOf(diagram.Index).IsHidden("n"));

        diagram.SetParent(["n"], null);
        Assert.False(diagram.Snapshot.TreesOf(diagram.Index).IsHidden("n"));
    }

    [Fact]
    public void ACollapseWithoutHistoryStaysAfterAnUnrelatedUndo()
    {
        var diagram = Branches();
        diagram.Add(Node("x", 0, 600));
        diagram.Move(["x"], new DiagramPoint(50, 0));
        diagram.Replace(Box(diagram, "a") with { Collapsed = true }, new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

        diagram.Undo();

        Assert.Equal(0, Bounds(diagram, "x").X);
        Assert.True(Box(diagram, "a").Collapsed);
        Assert.True(diagram.Snapshot.TreesOf(diagram.Index).IsHidden("a1"));
    }

    [Fact]
    public void TheCollapsedStateIsSavedAndLoadedWithoutExpanding()
    {
        var diagram = Branches();
        diagram.Replace(Box(diagram, "a") with { Collapsed = true });

        var loaded = new Diagram(MindSchema);
        loaded.LoadJson(diagram.ToJson());

        Assert.True(Box(loaded, "a").Collapsed);
        Assert.True(loaded.Snapshot.TreesOf(loaded.Index).IsHidden("a1"));
        Assert.Equal(Bounds(diagram, "b"), Bounds(loaded, "b"));
    }

    [Fact]
    public void DeletingANodeTakesItsTreeDescendantsUnlessOneCannotBeDeleted()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, 0);
        AddChild(diagram, "a", "a1", 500, 0);
        AddChild(diagram, "a1", "a11", 700, 0);

        Assert.Equal(["a", "a1", "a11"], Deletion.Deletable(diagram.Snapshot, diagram.Index, ["a"], true));
        Assert.Equal(["a"], Deletion.Deletable(diagram.Snapshot, diagram.Index, ["a"], false));

        AddChild(diagram, "a1", "f", 700, 100, "fixed");
        Assert.Empty(Deletion.Deletable(diagram.Snapshot, diagram.Index, ["a"], true));
        Assert.Equal(["a11"], Deletion.Deletable(diagram.Snapshot, diagram.Index, ["a11"], true));
    }

    [Fact]
    public void CopyingANodeTakesItsTreeDescendantsAndTheLinksBetweenThem()
    {
        var diagram = Branches();

        var content = Clipboard.Copy(diagram.Snapshot, diagram.Index, ["a"])!;

        Assert.Equal(["a", "a1", "a2", "aa1", "aa2"], content.Elements.Select(static x => x.Id));
        Assert.Equal(["a"], content.Roots);
    }

    [Fact]
    public void DroppingANodeOnAnotherNodeOfTheTreeMakesItTheLastChild()
    {
        var diagram = Branches();
        AddChild(diagram, "b", "b1", 500, 100);
        var snapshot = diagram.Snapshot;
        var index = diagram.Index;

        Assert.Null(TreeEdits.Movers(snapshot, index, ["b1"], "b"));
        Assert.Null(TreeEdits.Movers(snapshot, index, ["b"], "b1"));
        Assert.Null(TreeEdits.Movers(snapshot, index, ["r"], "a"));
        Assert.Null(TreeEdits.Movers(snapshot, index, ["b1"], "b1"));
        var movers = TreeEdits.Movers(snapshot, index, ["b1"], "a")!;
        Assert.Equal(["b1"], movers);
        Assert.Null(TreeEdits.CheckReparent(snapshot, index, movers, "a"));

        var target = Bounds(diagram, "a").Center;
        var dropped = Bounds(diagram, "b1").Center;
        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            editor.Move(["b1"], new DiagramPoint(target.X - dropped.X, target.Y - dropped.Y));
            TreeEdits.Reparent(editor, snapshot, index, movers, "a");
        });

        Assert.Equal("a", ((DiagramLink)diagram.Find("bb1")!).Source.ElementId);
        Assert.Equal(new DiagramRect(320, -105, 100, 50), Bounds(diagram, "a1"));
        Assert.Equal(new DiagramRect(320, -35, 100, 50), Bounds(diagram, "a2"));
        Assert.Equal(new DiagramRect(320, 35, 100, 50), Bounds(diagram, "b1"));
        Assert.Equal(new DiagramRect(160, 105, 100, 50), Bounds(diagram, "b"));
        diagram.Undo();
        Assert.Equal("b", ((DiagramLink)diagram.Find("bb1")!).Source.ElementId);
    }

    [Fact]
    public void ABranchStepsAmongItsSiblingsAndMovesBetweenTheSidesOfTheRoot()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, -100);
        AddChild(diagram, "r", "b", 300, 100);
        var index = diagram.Index;

        Assert.Null(TreeEdits.Step(diagram.Snapshot, index, "a", DiagramLayoutDirection.Up));
        Assert.Null(TreeEdits.Step(diagram.Snapshot, index, "a", DiagramLayoutDirection.Right));
        Assert.Null(TreeEdits.Step(diagram.Snapshot, index, "r", DiagramLayoutDirection.Down));

        diagram.Move(["a"], TreeEdits.Step(diagram.Snapshot, index, "a", DiagramLayoutDirection.Down)!.Value);
        Assert.Equal(-35, Bounds(diagram, "b").Y);
        Assert.Equal(35, Bounds(diagram, "a").Y);

        diagram.Move(["a"], TreeEdits.Step(diagram.Snapshot, index, "a", DiagramLayoutDirection.Left)!.Value);
        Assert.Equal(new DiagramRect(-160, 0, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "b"));
    }

    [Fact]
    public void ABranchStepsOnlyAmongTheSiblingsThatTheTreePlaces()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, -100);
        AddChild(diagram, "r", "b", 300, 100);
        diagram.Add(Group("s", 300, 0, 10, 10) with { Type = "column" });
        diagram.Add(Node("n", 320, 40, "s"));
        diagram.Connect(Branch("rn", "r", "n"));

        Assert.Equal(new DiagramPoint(0, Bounds(diagram, "b").Center.Y + 1 - Bounds(diagram, "a").Center.Y), Step("a", DiagramLayoutDirection.Down));
        Assert.Null(Step("n", DiagramLayoutDirection.Up));

        DiagramPoint? Step(string id, DiagramLayoutDirection key) => TreeEdits.Step(diagram.Snapshot, diagram.Index, id, key);
    }

    [Fact]
    public void AContentNodeFitsTheGivenSizeAroundItsCenterAndIgnoresResizing()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("t", 0, 0, type: "topic"));
        diagram.Add(Node("s", 200, 0));

        diagram.Resize("t", new DiagramRect(0, 0, 300, 300));
        Assert.Equal(new DiagramRect(0, 0, 100, 50), Bounds(diagram, "t"));

        diagram.Write(null, DiagramChangeOrigin.Api, editor => editor.Fit("t", new DiagramSize(60, 30)));
        Assert.Equal(new DiagramRect(20, 10, 60, 30), Bounds(diagram, "t"));

        diagram.Write(null, DiagramChangeOrigin.Api, editor => editor.Fit("t", new DiagramSize(10, 10)));
        Assert.Equal(new DiagramRect(30, 15, 40, 20), Bounds(diagram, "t"));

        diagram.Write(null, DiagramChangeOrigin.Api, editor => editor.Fit("s", new DiagramSize(10, 10)));
        Assert.Equal(new DiagramRect(200, 0, 100, 50), Bounds(diagram, "s"));
    }

    [Fact]
    public async Task ArrangingTheDiagramPlacesAnArrangedTreeAsOneBlock()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, 0);
        AddChild(diagram, "r", "b", -300, 0);
        diagram.Add(Node("z", 1000, 1000));
        diagram.Connect(Link("az", "a", "z"));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);

        var root = Bounds(diagram, "r");
        Assert.Equal(new DiagramRect(root.X + 160, root.Y, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(root.X - 160, root.Y, 100, 50), Bounds(diagram, "b"));
        var block = new DiagramRect(root.X - 160, root.Y, 420, 50);
        Assert.False(block.Intersects(Bounds(diagram, "z")));
    }

    [Fact]
    public void LinksOfAnArrangedTreeJoinTheSidesOfItsFlow()
    {
        var diagram = MindMap();
        for (var i = 0; i < 6; i++)
        {
            AddChild(diagram, "r", $"a{i}", 300, i * 100);
        }

        AddChild(diagram, "r", "b", -300, 0);
        AddChild(diagram, "a0", "c", 600, 0);

        for (var i = 0; i < 6; i++)
        {
            var child = Bounds(diagram, $"a{i}");
            AssertEnds(diagram, $"ra{i}", new DiagramPoint(100, 25), new DiagramPoint(child.X, child.Y + 25));
        }

        var left = Bounds(diagram, "b");
        AssertEnds(diagram, "rb", new DiagramPoint(0, 25), new DiagramPoint(left.Right, left.Y + 25));
        var parent = Bounds(diagram, "a0");
        var grandchild = Bounds(diagram, "c");
        AssertEnds(diagram, "a0c", new DiagramPoint(parent.Right, parent.Y + 25), new DiagramPoint(grandchild.X, grandchild.Y + 25));
    }

    [Fact]
    public void ADownwardTreeJoinsTheBottomOfTheParentAndTheTopOfTheChild()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("q", 0, 0, type: "org"));
        AddChild(diagram, "q", "x", -300, 300);
        AddChild(diagram, "q", "y", 300, 300);

        foreach (var id in new[] { "x", "y" })
        {
            var child = Bounds(diagram, id);
            AssertEnds(diagram, "q" + id, new DiagramPoint(50, 50), new DiagramPoint(child.X + 50, child.Y));
        }
    }

    [Fact]
    public void APortOfATreeLinkWinsOverTheSideOfTheFlow()
    {
        var diagram = MindMap();
        diagram.Write(null, DiagramChangeOrigin.Api, editor =>
        {
            editor.Add(Node("s", -300, 0, type: "service"));
            editor.Add(Link("rs", "r", "s", targetPort: "in", type: "branch"));
        });

        var service = Bounds(diagram, "s");
        Assert.True(service.X < 0);
        AssertEnds(diagram, "rs", new DiagramPoint(0, 25), new DiagramPoint(service.X, service.Y + 25));
    }

    [Fact]
    public void TreeLinksFollowTheFlowOnlyWhileTheirTreeIsArranged()
    {
        var diagram = MindMap();
        for (var i = 0; i < 6; i++)
        {
            AddChild(diagram, "r", $"a{i}", 300, i * 100);
        }

        var top = Bounds(diagram, "a0");
        diagram.Add(Node("x", 0, -600));
        diagram.Connect(Branch("xr", "x", "r"));

        Assert.Equal(top, Bounds(diagram, "a0"));
        AssertEnds(diagram, "ra0", new DiagramPoint(50, 0), new DiagramPoint(top.X + 50, top.Bottom));

        diagram.Delete(["xr"]);

        Assert.Equal(top, Bounds(diagram, "a0"));
        AssertEnds(diagram, "ra0", new DiagramPoint(100, 25), new DiagramPoint(top.X, top.Y + 25));
    }

    [Fact]
    public void LoadingKeepsTheRoutesOfAnArrangedTree()
    {
        var diagram = Branches();

        var loaded = new Diagram(MindSchema);
        loaded.LoadJson(diagram.ToJson());

        foreach (var link in diagram.Snapshot.Links)
        {
            var copy = (DiagramLink)loaded.Find(link.Id)!;
            Assert.Equal(DiagramRouteState.Routed, copy.RouteState);
            Assert.Equal(link.Route, copy.Route);
        }
    }

    [Fact]
    public void LoadingKeepsARouteThatPassesAHiddenElement()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("r", 0, 0));
        AddChild(diagram, "r", "a", 300, 200);
        diagram.Add(Node("x", 300, 0));
        diagram.Add(Node("y", 300, 400));
        ImmutableArray<DiagramPoint> route = [new(350, 50), new(350, 120), new(380, 120), new(380, 300), new(350, 300), new(350, 400)];
        diagram.Replace(Box(diagram, "r") with { Collapsed = true });
        diagram.Connect(Link("xy", "x", "y"));
        SetRoute(diagram, "xy", route);
        Assert.Equal(route, RouteOf(diagram, "xy"));

        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void ATreeIsArrangedInTheStepThatChangesTheTypeOfItsRoot()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("r", 0, 0));
        AddChild(diagram, "r", "a", 500, 300);

        diagram.Replace(Box(diagram, "r") with { Type = "central" });

        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "a"));
        AssertEnds(diagram, "ra", new DiagramPoint(100, 25), new DiagramPoint(160, 25));
        AssertSameAfterLoading(diagram);

        diagram.Replace(Box(diagram, "r") with { Type = "org" });

        Assert.Equal(new DiagramRect(0, 110, 100, 50), Bounds(diagram, "a"));
        AssertEnds(diagram, "ra", new DiagramPoint(50, 50), new DiagramPoint(50, 110));
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void ATreeFollowsAMemberGroupThatGrowsWithItsContent()
    {
        var diagram = MindMap();
        diagram.Add(Group("g", 300, 0, 10, 10) with { Type = "fit" });
        diagram.Add(Node("n", 320, 40, "g"));
        diagram.Connect(Branch("rg", "r", "g"));
        AddChild(diagram, "r", "b", 300, 300);
        Assert.Equal(new DiagramRect(160, -65, 140, 110), Bounds(diagram, "g"));

        diagram.Add(Node("m", 180, 75, "g"));

        Assert.Equal(new DiagramRect(160, -115, 140, 210), Bounds(diagram, "g"));
        Assert.Equal(new DiagramRect(180, -75, 100, 50), Bounds(diagram, "n"));
        Assert.Equal(new DiagramRect(180, 25, 100, 50), Bounds(diagram, "m"));
        Assert.Equal(new DiagramRect(160, 115, 100, 50), Bounds(diagram, "b"));
        AssertSameAfterLoading(diagram);
    }

    [Theory]
    [InlineData("central", false)]
    [InlineData("decision", false)]
    [InlineData("org", true)]
    public void ABranchThatGrowsPastItsNeighborKeepsItsPlace(string type, bool across)
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("r", 0, 0, type: type));
        string[] children = ["a", "b", "g"];
        for (var i = 0; i < children.Length; i++)
        {
            var (x, y) = across ? (i * 1000, 400) : (400, i * 1000);
            diagram.Add(i < 2 ? Node(children[i], x, y) : Group(children[i], x, y, 10, 10) with { Type = "fit" });
            diagram.Connect(Branch("r" + children[i], "r", children[i]));
        }

        diagram.Add(Node("n", Bounds(diagram, "g").X + 20, Bounds(diagram, "g").Y + 40, "g"));
        diagram.Add(Node("m", Bounds(diagram, "g").X + 20, Bounds(diagram, "g").Y + 40, "g"));
        var places = Places();
        AssertOrder();

        var first = Bounds(diagram, "a");
        diagram.Resize("a", across ? first with { Width = 600 } : first with { Height = 600 });
        AssertOrder();
        diagram.Add(Node("other", 5000, 5000), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
        diagram.Undo();
        Assert.Equal(places, Places());

        var second = Bounds(diagram, "b");
        diagram.Resize("b", across ? second with { X = second.X - 600, Width = 700 } : second with { Y = second.Y - 600, Height = 650 });
        AssertOrder();
        diagram.Move(["n"], across ? new DiagramPoint(-2000, 0) : new DiagramPoint(0, -2000));
        AssertOrder();
        AssertSameAfterLoading(diagram);

        DiagramRect[] Places() => [.. children.Select(x => Bounds(diagram, x))];

        void AssertOrder()
        {
            var bounds = Places();
            for (var i = 1; i < bounds.Length; i++)
            {
                Assert.Equal(20, across ? bounds[i].X - bounds[i - 1].Right : bounds[i].Y - bounds[i - 1].Bottom, 6);
            }
        }
    }

    [Fact]
    public void BranchesStayOnTheirSideWhenTheyOrTheRootGrow()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", -300, -100);
        AddChild(diagram, "r", "b", -300, 100);
        AddChild(diagram, "r", "c", 300, -100);
        AddChild(diagram, "r", "d", 300, 100);
        AddChild(diagram, "r", "e", -300, 300);

        diagram.Resize("a", Bounds(diagram, "a") with { Width = 500 });
        Assert.Equal(new DiagramRect(-560, -70, 500, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(-160, 0, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(-160, 70, 100, 50), Bounds(diagram, "e"));

        diagram.Resize("r", new DiagramRect(0, 0, 900, 50));
        Assert.Equal([960, 960], [Bounds(diagram, "c").X, Bounds(diagram, "d").X]);
    }

    [Fact]
    public void SizesMeasuredTogetherKeepTheOrderOfTheBranches()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, 0, "topic");
        AddChild(diagram, "r", "b", 300, 1000);
        AddChild(diagram, "r", "c", 300, 2000, "topic");
        diagram.Add(Group("g", 300, 3000, 10, 10) with { Type = "fit" });
        diagram.Add(Node("n", 320, 3040, "g", "topic"));
        diagram.Connect(Branch("rg", "r", "g"));
        diagram.Fit([new("a", null, new DiagramSize(100, 300))]);
        var top = Bounds(diagram, "a").Y;
        AssertColumn(diagram, "a", "b", "c", "g");

        diagram.Fit([new("a", null, new DiagramSize(100, 100)), new("c", null, new DiagramSize(100, 250)), new("n", null, new DiagramSize(100, 70))]);

        Assert.Equal((top - 10, 100), (Bounds(diagram, "a").Y, Bounds(diagram, "a").Height));
        AssertColumn(diagram, "a", "b", "c", "g");
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void AWrappedStackThatMovesWithItsTreeKeepsItsLines()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("r", 0, 0, type: "decision"));
        AddChild(diagram, "r", "a", 300, 0, "topic");
        diagram.Add(Group("g", 300, 1000, 10, 10) with { Type = "rows" });
        foreach (var (id, x, y) in new[] { ("n1", 320d, 1040d), ("n2", 520d, 1040d), ("n3", 320d, 1240d), ("n4", 520d, 1240d) })
        {
            diagram.Add(Node(id, x, y, "g", "topic"));
        }

        diagram.Connect(Branch("rg", "r", "g"));

        diagram.Fit([new("a", null, new DiagramSize(100, 150)), new("n1", null, new DiagramSize(100, 250))]);

        var group = Bounds(diagram, "g");
        Assert.Equal(Bounds(diagram, "a").Bottom + 20, group.Y);
        Assert.Equal([new(20, 40), new(140, 40), new(20, 310), new(140, 310)], PlacesIn(diagram, group, "n1", "n2", "n3", "n4"));
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void AStackThatIsABranchKeepsItsOrderWhenAGroupInItShrinks()
    {
        var diagram = MindMap();
        diagram.Add(Group("s", 300, 0, 10, 10) with { Type = "column" });
        diagram.Add(Group("g", 300, 0, 10, 10, "s") with { Type = "fit" });
        diagram.Add(Node("n", 320, 40, "g") with { Bounds = new DiagramRect(320, 40, 100, 400) });
        diagram.Add(Node("b", 300, 1000, "s"));
        diagram.Connect(Branch("rs", "r", "s"));
        AddChild(diagram, "r", "c", 300, 2000);
        AssertColumn(diagram, "g", "b");

        diagram.Resize("n", Bounds(diagram, "n") with { Height = 50 });

        AssertColumn(diagram, "g", "b");
        AssertColumn(diagram, "s", "c");
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void ATreeThatMovesWithItsGroupKeepsTheOrderOfItsBranches()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Group("s", 0, 0, 10, 10) with { Type = "column" });
        diagram.Add(Node("t", 0, 0, "s", "topic"));
        diagram.Add(Group("p", 0, 500, 10, 10, "s") with { Type = "fit" });
        diagram.Add(Node("r", 20, 600, "p", "central"));
        diagram.Add(Node("b", 300, 500, "p"));
        diagram.Add(Group("g", 300, 700, 10, 10, "p") with { Type = "fit" });
        diagram.Add(Node("n", 320, 740, "g", "topic"));
        diagram.Connect(Branch("rb", "r", "b"));
        diagram.Connect(Branch("rg", "r", "g"));
        AssertColumn(diagram, "b", "g");

        diagram.Fit([new("t", null, new DiagramSize(100, 450)), new("n", null, new DiagramSize(100, 70))]);

        AssertColumn(diagram, "t", "p");
        AssertColumn(diagram, "b", "g");
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public async Task ABranchKeepsItsPlaceWhenItsInsideIsArranged()
    {
        var diagram = MindMap();
        diagram.Add(Group("g", 300, -100, 10, 10) with { Type = "fit" });
        for (var i = 0; i < 4; i++)
        {
            diagram.Add(Node($"n{i}", 320 + (i * 120), -60, "g"));
        }

        diagram.Connect(Branch("rg", "r", "g"));
        AddChild(diagram, "r", "b", 300, 300);
        Assert.Equal(new DiagramRect(160, -65, 500, 110), Bounds(diagram, "g"));
        Assert.Equal(new DiagramRect(160, 65, 100, 50), Bounds(diagram, "b"));

        await diagram.ArrangeAsync(new DiagramStackLayout { Direction = DiagramStackDirection.Vertical }, "g", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(160, -170, 140, 320), Bounds(diagram, "g"));
        Assert.Equal(new DiagramRect(160, 170, 100, 50), Bounds(diagram, "b"));
    }

    [Fact]
    public void AnElementWithTwoParentsFollowsTheFirstLinkInTheOrder()
    {
        var diagram = MindMap();
        diagram.Add(Node("s", 0, 900, type: "central"));
        AddChild(diagram, "r", "a", 300, 0);
        diagram.Connect(Branch("sa", "s", "a"));
        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "a"));

        diagram.BringToFront(["ra"]);

        Assert.Equal(new DiagramRect(160, 900, 100, 50), Bounds(diagram, "a"));
        AssertSameAfterLoading(diagram);

        diagram.SendToBack(["ra"]);

        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "a"));
    }

    [Fact]
    public void AnElementThatAppearsAgainGoesBackToItsPlaceInTheTree()
    {
        var diagram = MindMap();
        diagram.Add(Node("s", 800, 0));
        AddChild(diagram, "r", "a", 300, 0);
        AddChild(diagram, "r", "b", 300, 100);
        diagram.Connect(Branch("sa", "s", "a"));
        Assert.Equal(new DiagramRect(160, -35, 100, 50), Bounds(diagram, "a"));

        diagram.Replace(Box(diagram, "s") with { Collapsed = true });
        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "b"));
        AssertSameAfterLoading(diagram);

        diagram.Move(["s"], new DiagramPoint(40, 200));
        diagram.Replace(Box(diagram, "s") with { Collapsed = false });

        Assert.Equal(new DiagramRect(160, -35, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(160, 35, 100, 50), Bounds(diagram, "a"));
        AssertSameAfterLoading(diagram);
    }

    [Fact]
    public void ATreeClosesUpWhenAMemberIsAttachedToAFrame()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, 0, "pin");
        AddChild(diagram, "r", "b", 300, 100);
        diagram.Add(Group("g", 600, 600, 300, 200));
        Assert.Equal(new DiagramRect(160, 35, 100, 50), Bounds(diagram, "b"));

        diagram.Replace((DiagramNode)Box(diagram, "a") with { ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Left, 0.5) });

        Assert.Equal(new DiagramRect(160, 0, 100, 50), Bounds(diagram, "b"));
        AssertSameAfterLoading(diagram);

        diagram.Replace((DiagramNode)Box(diagram, "a") with { ParentId = null, Attachment = null });

        Assert.Equal(new DiagramRect(160, -35, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(160, 35, 100, 50), Bounds(diagram, "a"));
    }

    [Fact]
    public void FittingJoinsARecordedStepAndOtherwiseLeavesTheHistoryAlone()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("t", 0, 0, type: "topic"));
        diagram.ClearHistory();
        diagram.MarkSaved();

        diagram.Fit([new("t", null, new DiagramSize(60, 30))]);
        Assert.Equal(new DiagramRect(20, 10, 60, 30), Bounds(diagram, "t"));
        Assert.False(diagram.CanUndo);
        Assert.False(diagram.IsModified);

        diagram.Replace(Box(diagram, "t") with { Label = "longer" });
        diagram.Fit([new("t", null, new DiagramSize(120, 30))]);
        Assert.Equal(new DiagramRect(-10, 10, 120, 30), Bounds(diagram, "t"));

        diagram.Undo();
        Assert.Equal(new DiagramRect(20, 10, 60, 30), Bounds(diagram, "t"));
        Assert.Null(((DiagramNode)Box(diagram, "t")).Label);
        Assert.False(diagram.CanUndo);

        diagram.Fit([new("t", null, new DiagramSize(80, 30))]);
        Assert.Equal(new DiagramRect(10, 10, 80, 30), Bounds(diagram, "t"));
        Assert.False(diagram.CanUndo);
        Assert.True(diagram.CanRedo);

        diagram.LoadJson(diagram.ToJson());
        diagram.Fit([new("t", null, new DiagramSize(100, 40))]);
        Assert.Equal(new DiagramRect(0, 5, 100, 40), Bounds(diagram, "t"));
        Assert.False(diagram.CanUndo);
    }

    private static void AssertColumn(Diagram diagram, params string[] ids)
    {
        for (var i = 1; i < ids.Length; i++)
        {
            Assert.Equal((ids[i], 20), (ids[i], Math.Round(Bounds(diagram, ids[i]).Y - Bounds(diagram, ids[i - 1]).Bottom, 6)));
        }
    }

    private static DiagramPoint[] PlacesIn(Diagram diagram, DiagramRect group, params string[] ids) =>
        [.. ids.Select(x => new DiagramPoint(Bounds(diagram, x).X - group.X, Bounds(diagram, x).Y - group.Y))];

    private static void AssertEnds(Diagram diagram, string linkId, DiagramPoint start, DiagramPoint end)
    {
        var route = ((DiagramLink)diagram.Find(linkId)!).Route;
        Assert.Equal(start, route[0]);
        Assert.Equal(end, route[^1]);
    }

    private static void AssertSameAfterLoading(Diagram diagram)
    {
        var loaded = new Diagram(diagram.Schema);
        Assert.Empty(loaded.LoadJson(diagram.ToJson()));
        foreach (var box in diagram.Snapshot.Groups.Concat<DiagramBox>(diagram.Snapshot.Nodes))
        {
            Assert.Equal((box.Id, box.Bounds), (box.Id, Bounds(loaded, box.Id)));
        }

        foreach (var link in diagram.Snapshot.Links)
        {
            Assert.Equal(link.Route, RouteOf(loaded, link.Id));
        }
    }

    private static ImmutableArray<DiagramPoint> RouteOf(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;

    private static Diagram MindMap()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("r", 0, 0, type: "central"));
        return diagram;
    }

    private static Diagram Branches()
    {
        var diagram = MindMap();
        AddChild(diagram, "r", "a", 300, -100);
        AddChild(diagram, "r", "b", 300, 100);
        AddChild(diagram, "a", "a1", 500, -100);
        AddChild(diagram, "a", "a2", 500, 0);
        return diagram;
    }

    private static void AddChild(Diagram diagram, string parent, string id, double x, double y, string type = "server") =>
        diagram.Write(null, DiagramChangeOrigin.Api, editor =>
        {
            editor.Add(Node(id, x, y, type: type));
            editor.Add(Branch(parent + id, parent, id));
        });

    private static DiagramLink Branch(string id, string source, string target) => Link(id, source, target, type: "branch");

    private static DiagramBox Box(Diagram diagram, string id) => (DiagramBox)diagram.Find(id)!;

    private static DiagramRect Bounds(Diagram diagram, string id) => Box(diagram, id).Bounds;
}
