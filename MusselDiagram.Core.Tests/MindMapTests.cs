namespace MusselDiagram;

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
            new DiagramNodeType { Name = "fixed", Undeletable = true }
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
    public void FittingJoinsARecordedStepAndOtherwiseLeavesTheHistoryAlone()
    {
        var diagram = new Diagram(MindSchema);
        diagram.Add(Node("t", 0, 0, type: "topic"));
        diagram.ClearHistory();
        diagram.MarkSaved();

        diagram.FitContent([("t", new DiagramSize(60, 30))]);
        Assert.Equal(new DiagramRect(20, 10, 60, 30), Bounds(diagram, "t"));
        Assert.False(diagram.CanUndo);
        Assert.False(diagram.IsModified);

        diagram.Replace(Box(diagram, "t") with { Label = "longer" });
        diagram.FitContent([("t", new DiagramSize(120, 30))]);
        Assert.Equal(new DiagramRect(-10, 10, 120, 30), Bounds(diagram, "t"));

        diagram.Undo();
        Assert.Equal(new DiagramRect(20, 10, 60, 30), Bounds(diagram, "t"));
        Assert.Null(((DiagramNode)Box(diagram, "t")).Label);
        Assert.False(diagram.CanUndo);

        diagram.FitContent([("t", new DiagramSize(80, 30))]);
        Assert.Equal(new DiagramRect(10, 10, 80, 30), Bounds(diagram, "t"));
        Assert.False(diagram.CanUndo);
        Assert.True(diagram.CanRedo);

        diagram.LoadJson(diagram.ToJson());
        diagram.FitContent([("t", new DiagramSize(100, 40))]);
        Assert.Equal(new DiagramRect(0, 5, 100, 40), Bounds(diagram, "t"));
        Assert.False(diagram.CanUndo);
    }

    private static void AssertEnds(Diagram diagram, string linkId, DiagramPoint start, DiagramPoint end)
    {
        var route = ((DiagramLink)diagram.Find(linkId)!).Route;
        Assert.Equal(start, route[0]);
        Assert.Equal(end, route[^1]);
    }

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
