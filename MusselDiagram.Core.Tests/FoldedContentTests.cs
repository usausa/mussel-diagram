namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class FoldedContentTests
{
    private static readonly DiagramSchema FoldSchema = Schema with
    {
        GridSize = 0,
        GroupTypes = [new DiagramGroupType { Name = "vpc", Collapsible = true }]
    };

    [Fact]
    public void ALinkInAFoldedGroupGoesAroundTheNodesOfThatGroupOnly()
    {
        var diagram = Create();
        diagram.Add(Node("over", 250, 130));
        Assert.Equal("150,175 350,175", Text(Route(diagram, "ab")));

        diagram.Move(["wall"], new DiagramPoint(0, -200));
        var route = Route(diagram, "ab");
        Assert.True(route.Length > 2);
        Assert.False(OrthogonalRouter.Crosses(route, Bounds(diagram, "wall")));

        diagram.Move(["wall"], new DiagramPoint(0, 200));
        diagram.Move(["b"], new DiagramPoint(0, 10));
        diagram.Move(["b"], new DiagramPoint(0, -10));
        Assert.Equal("150,175 350,175", Text(Route(diagram, "ab")));
        Assert.True(Box(diagram, "g").Collapsed);
    }

    [Fact]
    public void AChangeInAFoldedGroupLeavesTheLinksOutsideAlone()
    {
        var diagram = Create();
        diagram.Add(Node("left", -300, 125));
        diagram.Add(Node("right", 800, 125));
        diagram.Connect(Link("lr", "left", "right"));
        var outside = diagram.Find("lr");
        Assert.Equal("-200,150 800,150", Text(Route(diagram, "lr")));

        diagram.Move(["wall"], new DiagramPoint(0, -200));
        diagram.Move(["a"], new DiagramPoint(5, 5));

        Assert.Same(outside, diagram.Find("lr"));
    }

    [Fact]
    public void ParallelLinksInAFoldedGroupAreSetApart()
    {
        var diagram = Create();

        diagram.Connect(Link("ab2", "a", "b"));

        Assert.NotEqual(Text(Route(diagram, "ab")), Text(Route(diagram, "ab2")));
        Assert.Equal(["ab", "ab2"], diagram.Snapshot.LanesOf(diagram.Index).SetOf("ab").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void LinksToAFoldedGroupInAFoldedGroupEndAtItsHeader()
    {
        var diagram = Create();
        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.Add(Group("inner", 350, 300, 150, 150, "g"));
            editor.Add(Node("n", 380, 370, "inner"));
            editor.Add(Link("an", "a", "n"));
        });
        var open = Route(diagram, "an")[^1];
        diagram.Replace(Box(diagram, "inner") with { Collapsed = true });

        var end = Route(diagram, "an")[^1];
        Assert.NotEqual(open, end);
        Assert.True(OnEdge(diagram.Index.ShownBounds(Box(diagram, "inner")), end));
        Assert.Equal("inner", Trees(diagram).ShownEnds((DiagramLink)diagram.Find("an")!).Target.ElementId);
        Assert.Equal(("inner", "g"), (Trees(diagram).FoldOf("n"), Trees(diagram).FoldOf("inner")));
        Assert.Equal("g", Trees(diagram).HolderOf("n"));
    }

    [Fact]
    public void TheContentIsTheSameAfterTheGroupOpens()
    {
        var folded = Create();
        var open = Create(false);
        foreach (var diagram in new[] { folded, open })
        {
            diagram.Move(["wall"], new DiagramPoint(0, -200));
            diagram.Move(["a"], new DiagramPoint(10, 30));
        }

        Assert.Equal(Text(Route(open, "ab")), Text(Route(folded, "ab")));
        var route = Route(folded, "ab");
        folded.Replace(Box(folded, "g") with { Collapsed = false });

        Assert.Equal(route, Route(folded, "ab"));
    }

    [Theory]
    [InlineData("g", true)]
    [InlineData("inner", false)]
    [InlineData(null, false)]
    public void OnlyTheKeptGroupStaysFoldedWhenAnElementIsAdded(string? kept, bool folded)
    {
        var diagram = Create();
        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            editor.KeptFold = kept;
            editor.Add(Node("new", 20, 60, "g"));
        });

        Assert.Equal(folded, Box(diagram, "g").Collapsed);
        Assert.Equal(folded, Trees(diagram).IsHidden("new"));
        diagram.Undo();
        Assert.True(Box(diagram, "g").Collapsed);
        diagram.Redo();
        Assert.Equal(folded, Box(diagram, "g").Collapsed);
    }

    [Fact]
    public void MovingAnElementIntoTheKeptGroupLeavesItFolded()
    {
        var diagram = Create();
        diagram.Add(Node("o", 100, 60));

        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.SetParent(["o"], "g");
        });

        Assert.True(Box(diagram, "g").Collapsed);
        Assert.Equal("g", Trees(diagram).FoldOf("o"));
    }

    [Fact]
    public void ALinkThatComesIntoAFoldedGroupIsRoutedAmongItsContent()
    {
        var diagram = Create();
        diagram.Move(["wall"], new DiagramPoint(0, -200));
        diagram.Add(Node("o", 50, 150));
        diagram.Connect(Link("ob", "o", "b"));
        Assert.Null(Trees(diagram).FoldOf("ob"));

        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.SetParent(["o"], "g");
        });

        Assert.Equal("g", Trees(diagram).FoldOf("ob"));
        Assert.True(OnEdge(Bounds(diagram, "b"), Route(diagram, "ob")[^1]));
        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "ob"), Bounds(diagram, "wall")));
    }

    [Fact]
    public void ALinkThatIsMovedOrAddedInAFoldedGroupKeepsClearOfTheNodes()
    {
        var diagram = Create();

        diagram.Move(["a", "b"], new DiagramPoint(0, 200));
        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "ab"), Bounds(diagram, "wall")));

        diagram.Delete(["ab"]);
        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.Add(Link("new", "a", "b") with { Route = [new DiagramPoint(150, 375), new DiagramPoint(350, 375)], RouteState = DiagramRouteState.Routed });
        });
        Assert.True(Box(diagram, "g").Collapsed);
        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "new"), Bounds(diagram, "wall")));
    }

    [Fact]
    public void LinksAddedTogetherInAFoldedGroupKeepClearOfTheNodes()
    {
        var diagram = Create();
        diagram.Delete(["ab"]);
        diagram.Move(["wall"], new DiagramPoint(0, -200));

        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.Add(Link("wb", "wall", "b"));
            editor.Add(Link("ab", "a", "b"));
        });

        Assert.Equal("g", Trees(diagram).FoldOf("ab"));
        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "ab"), Bounds(diagram, "wall")));
    }

    [Fact]
    public void TheContentOfAGroupThatOpensInAFoldedGroupStandsInTheWay()
    {
        var diagram = Create();
        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.Add(Group("inner", 180, 60, 200, 200, "g") with { Collapsed = true });
            editor.Add(Node("n", 200, 150, "inner"));
        });
        diagram.Replace(Box(diagram, "inner") with { Collapsed = true });
        Assert.Equal(("inner", "150,175 350,175"), (Trees(diagram).FoldOf("n"), Text(Route(diagram, "ab"))));

        diagram.Replace(Box(diagram, "inner") with { Collapsed = false });

        Assert.Equal("g", Trees(diagram).FoldOf("n"));
        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "ab"), Bounds(diagram, "n")));
    }

    [Fact]
    public void ANodeFromAnotherFoldedGroupStandsInTheWayOfTheLinks()
    {
        var diagram = Create();
        diagram.Add(Group("other", 180, 120, 200, 200));
        diagram.Add(Node("o", 200, 150, "other"));
        diagram.Replace(Box(diagram, "other") with { Collapsed = true });
        Assert.Equal("150,175 350,175", Text(Route(diagram, "ab")));

        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.SetParent(["o"], "g");
        });

        Assert.Equal("g", Trees(diagram).FoldOf("o"));
        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "ab"), Bounds(diagram, "o")));
    }

    [Fact]
    public void ABranchThatOpensInAFoldedGroupIsAChangeOfWhatIsShown()
    {
        var diagram = new Diagram(FoldSchema with { LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }] });
        diagram.Add(Group("g", 0, 0, 600, 500));
        diagram.Add(Node("a", 50, 150, "g"));
        diagram.Add(Node("b", 350, 150, "g"));
        diagram.Connect(Link("ab", "a", "b") with { Type = "branch" });
        diagram.Replace(Box(diagram, "g") with { Collapsed = true });
        var open = Trees(diagram);
        diagram.Replace(Box(diagram, "a") with { Collapsed = true });
        var closed = Trees(diagram);

        Assert.Equal((true, false), (closed.IsInClosedBranch("b"), open.IsInClosedBranch("b")));
        Assert.Equal((false, false), (closed.SameShown(open), open.SameShown(closed)));
    }

    [Fact]
    public void ATreeInAFoldedGroupIsOrderedAndMovedLikeAnyOther()
    {
        var diagram = new Diagram(FoldSchema with { NodeTypes = [new DiagramNodeType { Name = "server", TreeArrangement = new DiagramMindMapLayout() }], LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }] });
        diagram.Add(Group("g", 0, 0, 900, 600));
        diagram.Add(Node("r", 50, 250, "g"));
        foreach (var (id, y) in new[] { ("s", 100), ("t", 300), ("u", 500) })
        {
            diagram.Add(Node(id, 350, y, "g"));
            diagram.Connect(Link($"r{id}", "r", id) with { Type = "branch" });
        }

        diagram.Replace(Box(diagram, "g") with { Collapsed = true });

        Assert.Equal(["s"], TreeEdits.Movers(diagram.Snapshot, diagram.Index, ["s"], "t"));
        Assert.NotNull(TreeEdits.Step(diagram.Snapshot, diagram.Index, "s", DiagramLayoutDirection.Down));
        diagram.Replace(Box(diagram, "r") with { Collapsed = true });
        Assert.Null(TreeEdits.Movers(diagram.Snapshot, diagram.Index, ["s"], "t"));
        Assert.Null(TreeEdits.Step(diagram.Snapshot, diagram.Index, "s", DiagramLayoutDirection.Down));
    }

    [Fact]
    public void AnElementFoldedOutsideTheShownGroupHasNoBandThere()
    {
        var diagram = Create();
        diagram.Add(Group("other", 0, 600, 300, 200));
        diagram.Add(Node("n", 50, 650, "other"));
        diagram.Replace(Box(diagram, "other") with { Collapsed = true });
        var trees = Trees(diagram);
        var inside = trees.Without([], (DiagramGroup)Box(diagram, "g"), diagram.Snapshot);

        Assert.Equal(("other", null, null), (trees.HolderOf("n"), inside.HolderOf("n"), inside.HolderOf("a")));
    }

    private static Diagram Create(bool folded = true)
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 600, 500));
        diagram.Add(Node("a", 50, 150, "g"));
        diagram.Add(Node("b", 350, 150, "g"));
        diagram.Add(Node("wall", 200, 350, "g"));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Replace(Box(diagram, "g") with { Collapsed = folded });
        return diagram;
    }

    private static bool OnEdge(DiagramRect bounds, DiagramPoint point) =>
        (point.X.Equals(bounds.X) || point.X.Equals(bounds.Right) || point.Y.Equals(bounds.Y) || point.Y.Equals(bounds.Bottom)) &&
        (point.X >= bounds.X) && (point.X <= bounds.Right) && (point.Y >= bounds.Y) && (point.Y <= bounds.Bottom);

    private static TreeIndex Trees(Diagram diagram) => diagram.Snapshot.TreesOf(diagram.Index);

    private static DiagramBox Box(Diagram diagram, string id) => (DiagramBox)diagram.Find(id)!;

    private static DiagramRect Bounds(Diagram diagram, string id) => Box(diagram, id).Bounds;

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;
}
