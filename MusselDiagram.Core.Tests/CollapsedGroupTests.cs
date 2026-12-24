namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class CollapsedGroupTests
{
    private static readonly DiagramSchema FoldSchema = Schema with
    {
        GridSize = 0,
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "pin", Attachable = true, Size = new DiagramSize(20, 20) },
            new DiagramNodeType { Name = "central", TreeArrangement = new DiagramMindMapLayout() }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc", Collapsible = true },
            new DiagramGroupType { Name = "subnet" },
            new DiagramGroupType { Name = "flat", Collapsible = true, Padding = new DiagramThickness(0, 0, 0, 0) },
            new DiagramGroupType
            {
                Name = "gate",
                Collapsible = true,
                Ports = [new DiagramPortDefinition { Id = "low", Side = DiagramSide.Right, Row = 9 }, new DiagramPortDefinition { Id = "middle", Side = DiagramSide.Right, Ratio = 0.5 }]
            },
            new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content },
            new DiagramGroupType { Name = "column", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout { Direction = DiagramStackDirection.Vertical } },
            new DiagramGroupType { Name = "rows", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout { Wrap = 2 } },
            new DiagramGroupType { Name = "pool", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout { Alignment = DiagramStackAlignment.Stretch } },
            new DiagramGroupType { Name = "staying", Collapsible = true, StayInParent = true },
            new DiagramGroupType { Name = "oval", Collapsible = true, Look = new DiagramLook { Shape = DiagramShape.Ellipse } },
            new DiagramGroupType { Name = "scaling", Kind = DiagramGroupKind.Overlay, Collapsible = true }
        ],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }]
    };

    [Fact]
    public void ACollapsedGroupShowsItsHeaderAndKeepsItsBounds()
    {
        var diagram = Site();

        Collapse(diagram, "g");

        var trees = Trees(diagram);
        Assert.Equal(new DiagramRect(0, 0, 400, 300), Bounds(diagram, "g"));
        Assert.Equal(new DiagramRect(0, 0, 400, 40), Shown(diagram, "g"));
        Assert.True(trees.IsHidden("n"));
        Assert.True(trees.IsHidden("m"));
        Assert.True(trees.IsHidden("nm"));
        Assert.False(trees.IsHidden("g"));
        Assert.False(trees.IsHidden("on"));
        Assert.Equal(2, trees.HiddenCount("g"));
    }

    [Theory]
    [InlineData("subnet")]
    [InlineData("missing")]
    public void AGroupOfATypeThatDoesNotCollapseStaysOpen(string type)
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 400, 300) with { Type = type, Collapsed = true });
        diagram.Add(Node("n", 100, 150, "g"));

        Assert.Equal(new DiagramRect(0, 0, 400, 300), Shown(diagram, "g"));
        Assert.False(Trees(diagram).IsHidden("n"));
    }

    [Theory]
    [InlineData(300, 24)]
    [InlineData(10, 10)]
    public void TheHeaderIsAtLeastTwentyFourHighButNotHigherThanTheGroup(double height, double band)
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 400, height) with { Type = "flat", Collapsed = true });

        Assert.Equal(new DiagramRect(0, 0, 400, band), Shown(diagram, "g"));
    }

    [Fact]
    public void LinksToHiddenElementsGoToTheHeaderAndComeBack()
    {
        var diagram = Site();
        var open = Route(diagram, "on");
        var inner = Route(diagram, "nm");
        diagram.ClearHistory();

        Collapse(diagram, "g");
        Assert.Equal([new DiagramPoint(600, 20), new DiagramPoint(400, 20)], Route(diagram, "on"));
        Assert.Equal(new DiagramLinkEnd("n"), LinkOf(diagram, "on").Target);
        Assert.Equal(inner, Route(diagram, "nm"));

        Expand(diagram, "g");
        Assert.Equal(open, Route(diagram, "on"));
        Assert.Equal(inner, Route(diagram, "nm"));

        diagram.Undo();
        Assert.Equal([new DiagramPoint(600, 20), new DiagramPoint(400, 20)], Route(diagram, "on"));
        diagram.Undo();
        Assert.Equal(open, Route(diagram, "on"));
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public void LinksAddedToACollapsedGroupGoToTheHeaderOrAreHidden()
    {
        var diagram = Site();
        Collapse(diagram, "g");

        diagram.Connect(Link("om", "o", "m"));
        diagram.Connect(Link("mn", "m", "n"));

        Assert.Equal([new DiagramPoint(600, 25), new DiagramPoint(400, 25)], Route(diagram, "on"));
        Assert.Equal([new DiagramPoint(600, 15), new DiagramPoint(400, 15)], Route(diagram, "om"));
        Assert.Equal("g", Trees(diagram).ShownEnds(LinkOf(diagram, "om")).Target.ElementId);
        Assert.False(Trees(diagram).IsHidden("om"));
        Assert.True(Trees(diagram).IsHidden("mn"));

        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.Add(Node("p", 600, 100));
            editor.Add(Link("pn", "p", "n"));
        });

        Assert.Equal(new DiagramPoint(200, 40), Route(diagram, "pn")[^1]);
    }

    [Fact]
    public void ALinkEndsAtTheHeaderWhateverTheShapeOfTheGroup()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 400, 300) with { Type = "oval" });
        diagram.Add(Node("p", 20, 400));
        diagram.Connect(Link("pg", "p", "g"));
        Assert.NotEqual(300, Route(diagram, "pg")[^1].Y);

        Collapse(diagram, "g");

        Assert.Equal([new DiagramPoint(70, 400), new DiagramPoint(70, 40)], Route(diagram, "pg"));
    }

    [Fact]
    public void ARouteMadeForTheHeaderIsNotTakenAfterTheGroupOpened()
    {
        var diagram = Site();
        Collapse(diagram, "g");
        var folded = diagram.Snapshot;
        var routed = LinkOf(diagram, "on");
        Expand(diagram, "g");
        diagram.Replace(LinkOf(diagram, "on") with { RouteState = DiagramRouteState.Provisional });

        var editor = new SnapshotEditor(diagram.Snapshot, diagram.Index);
        editor.ApplyRoutes([(routed with { RouteState = DiagramRouteState.Provisional }, routed, folded)]);

        Assert.Equal(["on"], editor.DeferredLinks);
        Assert.False(editor.Changes.HasChanges);
    }

    [Fact]
    public void TheTableOfHiddenElementsIsKeptWhileNothingIsCollapsed()
    {
        var diagram = Site();
        var trees = Trees(diagram);

        diagram.Add(Group("h", 0, 400, 400, 300));
        diagram.Add(Node("p", 100, 550, "h"));
        diagram.Connect(Link("op", "o", "p"));
        diagram.Move(["o"], new DiagramPoint(10, 0));
        Assert.Same(trees, Trees(diagram));

        diagram.Replace(Box(diagram, "o") with { Label = "Web" });
        Assert.Same(trees, Trees(diagram));
    }

    [Fact]
    public void TheSameElementsHiddenByAnotherGroupMakeAnotherTable()
    {
        var diagram = Site();
        diagram.Add(Group("h", 0, 400, 400, 300));
        Collapse(diagram, "g");
        var before = Trees(diagram);
        Expand(diagram, "g");

        diagram.SetParent(["n", "m"], "h");
        Collapse(diagram, "h");

        Assert.True(Trees(diagram).Hidden.ToHashSet(StringComparer.Ordinal).SetEquals(before.Hidden));
        Assert.False(Trees(diagram).SameHidden(before));
    }

    [Fact]
    public void AnotherTypeCollapsesOrOpensTheGroup()
    {
        var diagram = Site();
        var open = Route(diagram, "on");
        diagram.Replace(Box(diagram, "g") with { Type = "subnet", Collapsed = true });
        Assert.False(Trees(diagram).IsHidden("n"));

        diagram.Replace(Box(diagram, "g") with { Type = "vpc" });
        Assert.Equal("g", Trees(diagram).HolderOf("n"));
        Assert.Equal([new DiagramPoint(600, 20), new DiagramPoint(400, 20)], Route(diagram, "on"));

        diagram.Replace(Box(diagram, "g") with { Type = "subnet" });
        Assert.False(Trees(diagram).IsHidden("n"));
        Assert.Equal(open, Route(diagram, "on"));
    }

    [Fact]
    public void AMemberOfAClosedBranchStaysHiddenWithItsLinksInsideACollapsedGroup()
    {
        var diagram = Site();
        diagram.Add(Node("r", 600, 400));
        diagram.Connect(Link("rn", "r", "n", type: "branch"));
        diagram.Connect(Link("no", "n", "o"));
        Collapse(diagram, "r");
        Assert.Equal((true, true), (Trees(diagram).IsHidden("on"), Trees(diagram).IsHidden("no")));

        Collapse(diagram, "g");

        Assert.Equal((null, "g"), (Trees(diagram).HolderOf("n"), Trees(diagram).HolderOf("m")));
        Assert.Equal((true, true), (Trees(diagram).IsHidden("on"), Trees(diagram).IsHidden("no")));
    }

    [Fact]
    public void ACollapsedGroupThatIsAlsoAParentInATreeHidesAndCountsBoth()
    {
        var diagram = Site();
        diagram.Add(Node("p", 600, 200));
        diagram.Connect(Link("gp", "g", "p", type: "branch"));

        Collapse(diagram, "g");

        Assert.Equal((true, true, 3), (Trees(diagram).IsHidden("n"), Trees(diagram).IsHidden("p"), Trees(diagram).HiddenCount("g")));
    }

    [Fact]
    public void LinksGoToTheOutermostCollapsedGroupThatIsShown()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("outer", 0, 0, 600, 500));
        diagram.Add(Group("inner", 50, 100, 300, 200, "outer"));
        diagram.Add(Node("n", 100, 200, "inner"));
        diagram.Add(Node("m", 450, 400, "outer"));
        diagram.Add(Node("o", 800, 100));
        diagram.Connect(Link("on", "o", "n"));
        diagram.Connect(Link("mn", "m", "n"));

        Collapse(diagram, "inner");
        Assert.Equal(("inner", "inner"), (Trees(diagram).HolderOf("n"), Trees(diagram).ShownEnds(LinkOf(diagram, "on")).Target.ElementId));
        Assert.Equal(new DiagramPoint(350, 120), Route(diagram, "on")[^1]);
        Assert.False(Trees(diagram).IsHidden("mn"));

        Collapse(diagram, "outer");
        Assert.Equal(("outer", "outer", "outer"), (Trees(diagram).HolderOf("n"), Trees(diagram).HolderOf("inner"), Trees(diagram).HolderOf("m")));
        Assert.Equal([new DiagramPoint(800, 125), new DiagramPoint(300, 125), new DiagramPoint(300, 40)], Route(diagram, "on"));
        Assert.True(Trees(diagram).IsHidden("mn"));
        Assert.Equal(3, Trees(diagram).HiddenCount("outer"));

        Expand(diagram, "outer");
        Assert.Equal(new DiagramPoint(350, 120), Route(diagram, "on")[^1]);
        Assert.False(Trees(diagram).IsHidden("mn"));
    }

    [Fact]
    public void ALinkBetweenAGroupAndItsContentIsHiddenAndALoopStays()
    {
        var diagram = Site();
        diagram.Connect(Link("gn", "g", "n"));
        diagram.Connect(Link("ng", "n", "g"));
        diagram.Connect(Link("gg", "g", "g"));

        Collapse(diagram, "g");

        Assert.True(Trees(diagram).IsHidden("gn"));
        Assert.True(Trees(diagram).IsHidden("ng"));
        Assert.False(Trees(diagram).IsHidden("gg"));
    }

    [Fact]
    public void PortsStayOnTheHeader()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 400, 300) with { Type = "gate" });
        diagram.Add(Node("o", 600, 200));
        diagram.Connect(Link("ol", "o", "g", targetPort: "low"));
        Assert.Equal([new DiagramPoint(400, 190), new DiagramPoint(400, 150)], diagram.GetPorts("g").Select(static x => x.Position));

        Collapse(diagram, "g");

        Assert.Equal([new DiagramPoint(400, 40), new DiagramPoint(400, 20)], diagram.GetPorts("g").Select(static x => x.Position));
        Assert.Equal(new DiagramPoint(400, 40), Route(diagram, "ol")[^1]);
    }

    [Fact]
    public void MovingACollapsedGroupCarriesItsContentAndTheHiddenLinks()
    {
        var diagram = Site();
        var inner = Route(diagram, "nm");
        Collapse(diagram, "g");

        diagram.Move(["g"], new DiagramPoint(0, 500));

        Assert.Equal(new DiagramRect(100, 650, 100, 50), Bounds(diagram, "n"));
        Assert.Equal([.. inner.Select(static x => x with { Y = x.Y + 500 })], Route(diagram, "nm"));
        Assert.Equal(new DiagramRect(0, 500, 400, 40), Shown(diagram, "g"));
        Assert.Equal(new DiagramPoint(200, 500), Route(diagram, "on")[^1]);
    }

    [Fact]
    public void AHiddenLinkKeepsItsRouteUntilSomethingIsInItsWay()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 500, 300));
        diagram.Add(Node("n", 50, 150, "g"));
        diagram.Add(Node("m", 350, 150, "g"));
        diagram.Add(Node("o", 800, 600));
        ImmutableArray<DiagramPoint> route = [new(150, 175), new(200, 175), new(200, 100), new(300, 100), new(300, 175), new(350, 175)];
        ImmutableArray<DiagramPoint> moved = [.. route.Select(static x => x with { Y = x.Y + 500 })];
        diagram.Write(null, DiagramChangeOrigin.User, editor => editor.AddWithRoute(Link("nm", "n", "m") with { Route = route }));
        Assert.Equal(route, Route(diagram, "nm"));

        Collapse(diagram, "g");
        diagram.Move(["g"], new DiagramPoint(0, 500));
        diagram.Move(["o"], new DiagramPoint(-600, 0));
        diagram.Move(["o"], new DiagramPoint(600, 0));
        Expand(diagram, "g");
        Assert.Equal(moved, Route(diagram, "nm"));

        Collapse(diagram, "g");
        diagram.Move(["o"], new DiagramPoint(-600, 0));
        Assert.Equal(moved, Route(diagram, "nm"));
        Expand(diagram, "g");
        Assert.NotEqual(moved, Route(diagram, "nm"));
        Assert.False(OrthogonalRouter.Crosses(Route(diagram, "nm"), Bounds(diagram, "o")));
    }

    [Fact]
    public void ABranchThatLeavesACollapsedGroupIsAnOrdinaryLine()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("r", 100, 100, "g", "central"));
        diagram.Add(Node("c", 300, 100));
        diagram.Connect(Link("rc", "r", "c", type: "branch"));
        Assert.Equal([new DiagramPoint(200, 125), new DiagramPoint(260, 125)], Route(diagram, "rc"));

        Collapse(diagram, "g");

        Assert.Equal([new DiagramPoint(310, 40), new DiagramPoint(310, 100)], Route(diagram, "rc"));
    }

    [Fact]
    public void ElementsInsideACollapsedGroupAreNotInTheWayOfLinks()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("n", 150, 125, "g"));
        diagram.Add(Node("left", -300, 125));
        diagram.Add(Node("right", 600, 125));
        diagram.Connect(Link("l", "left", "right"));
        Assert.True(Route(diagram, "l").Length > 2);

        Collapse(diagram, "g");
        Assert.Equal([new DiagramPoint(-200, 150), new DiagramPoint(600, 150)], Route(diagram, "l"));

        Expand(diagram, "g");
        Assert.True(Route(diagram, "l").Length > 2);
    }

    [Fact]
    public void AddingAnElementToACollapsedGroupOpensItInTheSameStep()
    {
        var diagram = Site();
        Collapse(diagram, "g");
        diagram.ClearHistory();

        diagram.Add(Node("new", 250, 50, "g"));
        Assert.False(Box(diagram, "g").Collapsed);
        Assert.False(Trees(diagram).IsHidden("new"));
        Assert.NotEqual([new DiagramPoint(600, 20), new DiagramPoint(400, 20)], Route(diagram, "on"));

        diagram.Undo();
        Assert.True(Box(diagram, "g").Collapsed);
        Assert.False(diagram.Snapshot.Contains("new"));
        Assert.Equal([new DiagramPoint(600, 20), new DiagramPoint(400, 20)], Route(diagram, "on"));
    }

    [Fact]
    public void ACollapsedGroupStaysCollapsedWhenItsContentComesBack()
    {
        var diagram = Site();
        Collapse(diagram, "g");
        diagram.ClearHistory();
        diagram.Delete(["n"]);
        diagram.Move(["o"], new DiagramPoint(0, 10), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

        diagram.Undo();

        Assert.True(Box(diagram, "g").Collapsed);
        Assert.Equal("g", Trees(diagram).HolderOf("n"));
        Assert.Equal([new DiagramPoint(600, 25), new DiagramPoint(400, 25)], Route(diagram, "on"));
    }

    [Fact]
    public void ALinkAddedMeanwhileGoesToTheHeaderWhenItsEndComesBackIntoTheGroup()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Group("inner", 100, 150, 100, 60, "g"));
        diagram.Add(Node("o", 600, 0));
        Collapse(diagram, "g");
        diagram.SetParent(["inner"], null);
        diagram.Connect(Link("on", "o", "inner"), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

        diagram.Undo();

        Assert.True(Box(diagram, "g").Collapsed);
        Assert.Equal("g", Trees(diagram).HolderOf("inner"));
        Assert.Equal([new DiagramPoint(600, 20), new DiagramPoint(400, 20)], Route(diagram, "on"));
    }

    [Fact]
    public void ABranchFromACollapsedGroupOpensItAndItsParentGrows()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("fit", 0, 0, 10, 10) with { Type = "fit" });
        diagram.Add(Group("g", 100, 100, 400, 300, "fit"));
        diagram.Add(Node("p", 900, 0));
        var open = Bounds(diagram, "fit");
        Collapse(diagram, "g");

        diagram.Connect(Link("gp", "g", "p", type: "branch"));

        Assert.False(Box(diagram, "g").Collapsed);
        Assert.Equal(open, Bounds(diagram, "fit"));
    }

    [Fact]
    public void MovingAnElementIntoACollapsedGroupOpensOnlyThatGroup()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("outer", 0, 0, 600, 500));
        diagram.Add(Group("inner", 50, 100, 300, 200, "outer"));
        Collapse(diagram, "outer");
        Collapse(diagram, "inner");
        diagram.Add(Node("n", 900, 0));
        diagram.Add(Node("m", 900, 100));

        diagram.SetParent(["n"], "inner");
        Assert.False(Box(diagram, "inner").Collapsed);
        Assert.True(Box(diagram, "outer").Collapsed);
        Assert.Equal("outer", Trees(diagram).HolderOf("n"));

        diagram.Replace(Box(diagram, "m") with { ParentId = "outer" });
        Assert.False(Box(diagram, "outer").Collapsed);
    }

    [Fact]
    public void ACollapsedGroupIsLoadedCollapsed()
    {
        var diagram = Site();
        Collapse(diagram, "g");
        var loaded = new Diagram(FoldSchema);
        var changes = 0;
        loaded.Changed += (_, _) => changes++;

        Assert.Empty(loaded.LoadJson(diagram.ToJson()));

        Assert.Equal(1, changes);
        Assert.True(SnapshotContent.Same(diagram.Snapshot, loaded.Snapshot));
        Assert.True(Trees(loaded).SameHidden(Trees(diagram)));
    }

    [Fact]
    public void ACollapsedGroupIsPastedCollapsed()
    {
        var diagram = Site();
        Collapse(diagram, "g");
        var content = Clipboard.Copy(diagram.Snapshot, diagram.Index, ["g", "o"])!;
        Assert.Equal(new DiagramRect(0, 0, 700, 50), Clipboard.Bounds(content));

        Paste(diagram, content, new DiagramPoint(0, 600));

        var group = diagram.Snapshot.Groups.Single(static x => !String.Equals(x.Id, "g", StringComparison.Ordinal));
        Assert.True(group.Collapsed);
        Assert.Equal(new DiagramRect(0, 600, 400, 40), Shown(diagram, group.Id));
        Assert.Equal(2, Trees(diagram).HiddenCount(group.Id));
        var link = diagram.Snapshot.Links.Single(x => !String.Equals(x.Id, "on", StringComparison.Ordinal) && !Trees(diagram).IsHidden(x.Id));
        Assert.Equal([new DiagramPoint(600, 620), new DiagramPoint(400, 620)], link.Route);
    }

    [Fact]
    public void ElementsArePastedBesideACollapsedGroupAndNotIntoIt()
    {
        var diagram = Site();
        diagram.Add(Group("inner", 20, 60, 60, 200, "g"));
        var content = Clipboard.Copy(diagram.Snapshot, diagram.Index, ["o"])!;

        Assert.Equal("g", ParentOfPasted(new DiagramPoint(300, 100)));
        Assert.Equal("g", ParentOfPasted(new DiagramPoint(300, 20)));
        Assert.Equal("inner", ParentOfPasted(new DiagramPoint(50, 100)));

        Collapse(diagram, "g");
        Assert.Null(ParentOfPasted(new DiagramPoint(300, 100)));
        Assert.Null(ParentOfPasted(new DiagramPoint(300, 20)));
        Assert.Null(ParentOfPasted(new DiagramPoint(50, 100)));

        string? ParentOfPasted(DiagramPoint point)
        {
            var copy = new Diagram(FoldSchema);
            copy.LoadJson(diagram.ToJson());
            Paste(copy, content, point, PasteParent.Under(point));
            return copy.Snapshot.Nodes.Single(static x => x.Id is not ("n" or "m" or "o")).ParentId;
        }
    }

    [Fact]
    public void AlignmentAndGroupingUseTheHeader()
    {
        var diagram = Site();
        Collapse(diagram, "g");

        var grouped = Grouping.Group(diagram.Snapshot, diagram.Index, ["g", "o"], "vpc");
        diagram.Write(null, DiagramChangeOrigin.User, grouped.Edit!);
        var outer = Assert.Single(diagram.Snapshot.Groups, static x => !String.Equals(x.Id, "g", StringComparison.Ordinal));
        Assert.Equal(new DiagramRect(-20, -40, 740, 110), outer.Bounds);
        Assert.True(Box(diagram, "g").Collapsed);

        diagram.Undo();
        Assert.Equal([("g", new DiagramPoint(0, 10)), ("o", default)], Arrangement.Align(diagram.Snapshot, diagram.Index, ["g", "o"], AlignEdge.Bottom));

        diagram.Add(Node("p", 600, 100));
        diagram.Add(Node("q", 600, 400));
        Assert.Equal([("g", default), ("p", new DiagramPoint(0, 97.5))], Arrangement.Distribute(diagram.Snapshot, diagram.Index, ["g", "p", "q"], false));
    }

    [Fact]
    public void ASavedRouteThatDoesNotMeetTheHeaderIsMadeAgain()
    {
        var diagram = Site();
        Collapse(diagram, "g");
        var json = diagram.ToJson();

        var loaded = new Diagram(FoldSchema with { GroupTypes = [FoldSchema.GroupTypes[0] with { Padding = new DiagramThickness(20, 60, 20, 20) }, .. FoldSchema.GroupTypes.Skip(1)] });
        Assert.Empty(loaded.LoadJson(json));

        Assert.Equal(new DiagramRect(0, 0, 400, 60), Shown(loaded, "g"));
        Assert.Equal([new DiagramPoint(600, 25), new DiagramPoint(400, 25)], Route(loaded, "on"));
    }

    [Fact]
    public void ParentsThatFitTheirContentFollowTheHeader()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("fit", 0, 0, 10, 10) with { Type = "fit" });
        diagram.Add(Group("g", 100, 100, 400, 300, "fit"));
        diagram.Add(Node("n", 150, 200, "g"));
        diagram.Add(Node("s", 100, 60, "fit"));
        var open = Bounds(diagram, "fit");
        Assert.Equal(new DiagramRect(80, 20, 440, 400), open);

        Collapse(diagram, "g");
        Assert.Equal(new DiagramRect(80, 20, 440, 140), Bounds(diagram, "fit"));

        Expand(diagram, "g");
        Assert.Equal(open, Bounds(diagram, "fit"));
    }

    [Fact]
    public void AFixedParentKeepsItsSizeAndGrowsAgainWhenItMust()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("outer", 0, 0, 600, 500));
        diagram.Add(Group("g", 100, 100, 400, 300, "outer"));
        diagram.Add(Node("n", 150, 200, "g"));
        Collapse(diagram, "g");
        Assert.Equal(new DiagramRect(0, 0, 600, 500), Bounds(diagram, "outer"));

        diagram.Move(["g"], new DiagramPoint(0, 300));
        Assert.Equal(new DiagramRect(0, 0, 600, 500), Bounds(diagram, "outer"));

        Expand(diagram, "g");
        Assert.Equal(new DiagramRect(0, 0, 600, 720), Bounds(diagram, "outer"));
    }

    [Fact]
    public void AStackClosesUpAndOpensAgainInTheSameOrder()
    {
        var diagram = Stack("column", ("a", 300), ("b", 100), ("c", 100));
        var open = Positions(diagram);
        Assert.Equal([40, 360, 480], open.Select(static x => x.Y));

        Collapse(diagram, "a");
        Assert.Equal([40, 100, 220], Positions(diagram).Select(static x => x.Y));
        Collapse(diagram, "b");
        Collapse(diagram, "c");
        Assert.Equal([40, 100, 160], Positions(diagram).Select(static x => x.Y));
        Assert.Equal(new DiagramRect(0, 0, 240, 220), Bounds(diagram, "stack"));

        Expand(diagram, "a");
        Assert.Equal([40, 360, 420], Positions(diagram).Select(static x => x.Y));
        Expand(diagram, "c");
        Expand(diagram, "b");
        Assert.Equal(open, Positions(diagram));
    }

    [Fact]
    public void AMovedChildOfAStackTakesItsPlaceAmongTheHeaders()
    {
        var diagram = Stack("column", ("a", 300), ("b", 100), ("c", 100));
        Collapse(diagram, "a");
        Collapse(diagram, "b");
        Collapse(diagram, "c");

        diagram.Move(["a"], new DiagramPoint(0, 70));

        Assert.Equal([100, 40, 160], Positions(diagram).Select(static x => x.Y));
    }

    [Fact]
    public void AWrappedStackKeepsItsLinesWhenGroupsCollapse()
    {
        var diagram = Stack("rows", ("a", 300), ("b", 100), ("c", 100), ("d", 60), ("e", 200));
        var open = Positions(diagram);
        Assert.Equal([new(20, 40), new(240, 40), new(20, 360), new(240, 360), new(20, 480)], open);

        Collapse(diagram, "c");
        Collapse(diagram, "d");
        Assert.Equal([new(20, 40), new(240, 40), new(20, 360), new(240, 360), new(20, 420)], Positions(diagram));
        Collapse(diagram, "b");
        Collapse(diagram, "a");
        Assert.Equal([new(20, 40), new(240, 40), new(20, 100), new(240, 100), new(20, 160)], Positions(diagram));

        Expand(diagram, "a");
        Expand(diagram, "d");
        Expand(diagram, "c");
        Expand(diagram, "b");
        Assert.Equal(open, Positions(diagram));
    }

    [Theory]
    [InlineData("a", 0, 340, "b,c,d,a,e")]
    [InlineData("e", 200, -120, "a,b,c,e,d")]
    [InlineData("d", 0, 400, "a,b,c,e,d")]
    [InlineData("c", 0, -500, "c,a,b,d,e")]
    [InlineData("d", 0, -500, "d,a,b,c,e")]
    [InlineData("e", -100, -235, "e,a,b,c,d")]
    [InlineData("e", -100, -225, "a,b,e,c,d")]
    public void AMovedChildOfAWrappedStackGoesToTheNearestLine(string id, double x, double y, string order)
    {
        var diagram = Stack("rows", ("a", 300), ("b", 100), ("c", 100), ("d", 60), ("e", 200));

        diagram.Move([id], new DiagramPoint(x, y));

        Assert.Equal(order, String.Join(',', diagram.Snapshot.Groups.Where(static x => x.ParentId is not null).OrderBy(static x => x.Bounds.Y).ThenBy(static x => x.Bounds.X).Select(static x => x.Id)));
    }

    [Fact]
    public void AWrappedStackIsLoadedAndArrangedInTheSameOrder()
    {
        var diagram = Stack("rows", ("a", 300), ("b", 100), ("c", 100), ("d", 60), ("e", 200));
        Collapse(diagram, "c");
        Collapse(diagram, "d");
        var positions = Positions(diagram);

        var loaded = new Diagram(FoldSchema);
        Assert.Empty(loaded.LoadJson(diagram.ToJson()));

        Assert.Equal(positions, Positions(loaded));
    }

    [Fact]
    public void AStretchedStackLeavesTheHeightOfAHeader()
    {
        var diagram = Stack("pool", ("a", 300), ("b", 100));
        diagram.Add(Node("n", 40, 270, "a"));
        Assert.Equal([300, 300], Heights(diagram));

        Collapse(diagram, "a");
        Assert.Equal([300, 300], Heights(diagram));
        Assert.Equal(40, Shown(diagram, "a").Height);

        diagram.Resize("b", Bounds(diagram, "b") with { Height = 150 });
        Assert.Equal([300, 150], Heights(diagram));
        Assert.Equal(new DiagramRect(0, 0, 460, 210), Bounds(diagram, "stack"));
        diagram.Resize("a", Bounds(diagram, "a") with { Height = 350 });
        Assert.Equal([350, 150], Heights(diagram));

        Expand(diagram, "a");
        Assert.Equal([350, 350], Heights(diagram));
    }

    [Fact]
    public void AStretchedStackComesBackWhenAGroupInsideAChildCollapses()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("stack", 0, 0, 10, 10) with { Type = "pool" });
        diagram.Add(Group("a", 0, 0, 10, 10, "stack") with { Type = "fit" });
        diagram.Add(Group("inner", 20, 40, 200, 100, "a"));
        diagram.Add(Group("b", 400, 0, 200, 300, "stack"));
        var before = diagram.Snapshot.Groups.Select(static x => x.Bounds).ToArray();
        Assert.Equal(300, Bounds(diagram, "a").Height);

        Collapse(diagram, "inner");
        Assert.Equal((300, 300), (Bounds(diagram, "a").Height, Bounds(diagram, "b").Height));
        Expand(diagram, "inner");
        Assert.Equal(before, diagram.Snapshot.Groups.Select(static x => x.Bounds));

        diagram.Resize("inner", Bounds(diagram, "inner") with { Height = 500 });
        Assert.Equal((560, 560), (Bounds(diagram, "a").Height, Bounds(diagram, "b").Height));
        Collapse(diagram, "inner");
        Assert.Equal((100, 100), (Bounds(diagram, "a").Height, Bounds(diagram, "b").Height));
        Expand(diagram, "inner");
        Assert.Equal((560, 560), (Bounds(diagram, "a").Height, Bounds(diagram, "b").Height));
    }

    [Fact]
    public void TheMembersOfATreeInsideACollapsedGroupKeepTheirPlaces()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Node("r", 0, 0, type: "central"));
        diagram.Add(Group("g", 140, -200, 200, 400));
        string[] children = ["a", "b", "c"];
        for (var i = 0; i < children.Length; i++)
        {
            diagram.Add(Node(children[i], 160, i * 200, i < 2 ? "g" : null));
            diagram.Connect(Link($"r{children[i]}", "r", children[i], type: "branch"));
        }

        DiagramRect[] places = [new(160, -70, 100, 50), new(160, 0, 100, 50), new(160, 70, 100, 50)];
        Assert.Equal(places, children.Select(x => Bounds(diagram, x)));

        Collapse(diagram, "g");
        Assert.Equal(places, children.Select(x => Bounds(diagram, x)));
        Assert.Equal((true, true, false), (Trees(diagram).IsHidden("a"), Trees(diagram).IsHidden("b"), Trees(diagram).IsHidden("c")));

        diagram.Add(Node("d", 160, 300));
        diagram.Connect(Link("rd", "r", "d", type: "branch"));
        Expand(diagram, "g");
        Assert.Equal([-105, -35, 35], children.Select(x => Bounds(diagram, x).Y));
        Assert.Equal(105, Bounds(diagram, "d").Y);
    }

    [Fact]
    public void ACollapsedGroupStaysInItsParentWithItsHeader()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("outer", 0, 0, 600, 500));
        diagram.Add(Group("g", 100, 100, 200, 300, "outer") with { Type = "staying" });
        Assert.True(StayRules.Allows(diagram.Snapshot, diagram.Index, ["g"], new DiagramPoint(0, 80)));
        Assert.False(StayRules.Allows(diagram.Snapshot, diagram.Index, ["g"], new DiagramPoint(0, 90)));

        Collapse(diagram, "g");

        Assert.True(StayRules.Allows(diagram.Snapshot, diagram.Index, ["g"], new DiagramPoint(0, 340)));
        Assert.False(StayRules.Allows(diagram.Snapshot, diagram.Index, ["g"], new DiagramPoint(0, 350)));

        diagram.Add(Node("n", 400, 420, "outer"));
        Assert.Equal([("g", new DiagramPoint(0, 330)), ("n", default)], Arrangement.Align(diagram.Snapshot, diagram.Index, ["g", "n"], AlignEdge.Bottom));
    }

    [Fact]
    public void CollapsedBranchesMoveByTheirHeaders()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Node("r", 0, 0, type: "central"));
        diagram.Add(Group("a", 300, -300, 200, 300));
        diagram.Add(Node("b", 300, 100));
        diagram.Add(Node("c", 300, 200));
        diagram.Add(Node("child", 600, 200));
        foreach (var (id, source, target) in new[] { ("ra", "r", "a"), ("rb", "r", "b"), ("rc", "r", "c"), ("cc", "c", "child") })
        {
            diagram.Connect(Link(id, source, target, type: "branch"));
        }

        Collapse(diagram, "a");
        var down = TreeEdits.Step(diagram.Snapshot, diagram.Index, "a", DiagramLayoutDirection.Down)!.Value;
        Assert.Equal(Bounds(diagram, "b").Center.Y + 1, Shown(diagram, "a").Center.Y + down.Y);
        var up = TreeEdits.Step(diagram.Snapshot, diagram.Index, "b", DiagramLayoutDirection.Up)!.Value;
        Assert.Equal(Shown(diagram, "a").Center.Y - 1, Bounds(diagram, "b").Center.Y + up.Y);

        var snapshot = diagram.Snapshot;
        var movers = TreeEdits.Movers(snapshot, diagram.Index, ["b", "a"], "c")!;
        diagram.Write(null, DiagramChangeOrigin.User, editor => TreeEdits.Reparent(editor, snapshot, diagram.Index, movers, "c"));

        string[] children = ["child", "a", "b"];
        Assert.Equal(children, children.OrderBy(x => Shown(diagram, x).Y));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void LoadingAndCollapsingMoveNothingElse(int seed)
    {
        var changes = new RandomChanges(seed, false);
        var diagram = changes.Diagram;
        for (var i = 0; i < 120; i++)
        {
            changes.Apply(1, null);
            var loaded = new Diagram(diagram.Schema);
            Assert.Empty(loaded.LoadJson(diagram.ToJson()));
            Assert.Equal(AllBounds(diagram), AllBounds(loaded));

            var trees = Trees(diagram);
            foreach (var group in diagram.Snapshot.Groups.Where(x => !x.Collapsed && (diagram.Index.CollapsibleTypeOf(x) is not null) && !trees.IsHidden(x.Id)))
            {
                Collapse(loaded, group.Id);
                Expand(loaded, group.Id);
                Assert.Equal(AllBounds(diagram), AllBounds(loaded));
            }
        }

        static (string Id, DiagramRect Bounds)[] AllBounds(Diagram diagram) =>
            [.. diagram.Snapshot.Groups.Concat<DiagramBox>(diagram.Snapshot.Nodes).OrderBy(static x => x.Id, StringComparer.Ordinal).Select(static x => (x.Id, Rounded(x.Bounds)))];

        static DiagramRect Rounded(DiagramRect bounds) => new(Math.Round(bounds.X, 6), Math.Round(bounds.Y, 6), Math.Round(bounds.Width, 6), Math.Round(bounds.Height, 6));
    }

    [Fact]
    public void ACollapsedChildOfAMindMapKeepsItsPlaceAmongItsSiblings()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Node("r", 0, 0, type: "central"));
        diagram.Add(Group("a", 300, -300, 200, 300));
        diagram.Add(Node("b", 300, 100));
        diagram.Add(Node("c", 300, 200));
        string[] children = ["a", "b", "c"];
        foreach (var child in children)
        {
            diagram.Connect(Link($"r{child}", "r", child, type: "branch"));
        }

        var open = children.Select(x => Bounds(diagram, x)).ToArray();
        Assert.True((open[0].Y < open[1].Y) && (open[1].Y < open[2].Y));

        Collapse(diagram, "a");
        Assert.Equal(Shown(diagram, "a").Bottom + 20, Bounds(diagram, "b").Y);
        Expand(diagram, "a");

        Assert.Equal(open, children.Select(x => Bounds(diagram, x)));
    }

    [Fact]
    public void TheChildrenOfAMindMapKeepTheirOrderWhenSeveralGroupsCollapseAtOnce()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Node("r", 0, 0, type: "central"));
        diagram.Add(Group("a", 300, -300, 200, 300));
        diagram.Add(Node("b", 300, 100));
        diagram.Add(Group("c", 300, 300, 10, 10) with { Type = "fit" });
        diagram.Add(Group("inner", 320, 340, 200, 300, "c"));
        string[] children = ["a", "b", "c"];
        foreach (var child in children)
        {
            diagram.Connect(Link($"r{child}", "r", child, type: "branch"));
        }

        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            editor.Replace(Box(diagram, "a") with { Collapsed = true });
            editor.Replace(Box(diagram, "inner") with { Collapsed = true });
        });

        Assert.Equal(children, children.OrderBy(x => Shown(diagram, x).Y));
        Assert.Equal(Shown(diagram, "b").Bottom + 20, Bounds(diagram, "c").Y);
    }

    [Fact]
    public void AStackThatIsABranchKeepsItsOrderWhenAChildCollapses()
    {
        var diagram = Stack("column", ("a", 300), ("b", 100));
        diagram.Add(Node("r", -400, 0, type: "central"));
        diagram.Add(Node("d", 0, 900));
        diagram.Connect(Link("rs", "r", "stack", type: "branch"));
        diagram.Connect(Link("rd", "r", "d", type: "branch"));

        Collapse(diagram, "a");

        Assert.Equal(Shown(diagram, "a").Bottom + 20, Bounds(diagram, "b").Y);
        Assert.Equal(Bounds(diagram, "stack").Bottom + 20, Bounds(diagram, "d").Y);
    }

    [Fact]
    public void AGroupAroundAMindMapFollowsItWhenABranchGrows()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("fit", 0, 0, 10, 10) with { Type = "fit" });
        diagram.Add(Node("r", 0, 0, "fit", "central"));
        diagram.Add(Group("g", 300, -200, 200, 150, "fit"));
        diagram.Add(Node("b", 300, 100, "fit"));
        diagram.Connect(Link("rg", "r", "g", type: "branch"));
        diagram.Connect(Link("rb", "r", "b", type: "branch"));
        diagram.Add(Node("n", Bounds(diagram, "g").X + 50, Bounds(diagram, "g").Y + 50, "g"));

        diagram.Move(["n"], new DiagramPoint(0, 400));

        var (branch, last) = (Bounds(diagram, "g"), Bounds(diagram, "b"));
        Assert.Equal(520, branch.Height);
        Assert.Equal(branch.Bottom + 20, last.Y);
        Assert.Equal((branch.Y - 40, last.Bottom + 20), (Bounds(diagram, "fit").Y, Bounds(diagram, "fit").Bottom));
    }

    [Fact]
    public void AnOverlayGoesAroundTheHeaderOfItsHiddenMembers()
    {
        var diagram = Site();
        diagram.Add(new DiagramGroup { Id = "asg", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["n", "o"], Collapsed = true });
        Assert.Equal(new DiagramRect(80, -40, 640, 260), Bounds(diagram, "asg"));
        Assert.Equal(Bounds(diagram, "asg"), Shown(diagram, "asg"));

        Collapse(diagram, "g");
        Assert.Equal(new DiagramRect(-20, -40, 740, 110), Bounds(diagram, "asg"));

        diagram.Move(["g"], new DiagramPoint(0, 500));
        Assert.Equal(new DiagramRect(-20, -40, 740, 600), Bounds(diagram, "asg"));

        Expand(diagram, "g");
        Assert.Equal(new DiagramRect(80, -40, 640, 760), Bounds(diagram, "asg"));
    }

    [Fact]
    public void AnAttachedNodeIsHiddenWithItsCollapsedGroup()
    {
        var diagram = Site();
        diagram.Add(new DiagramNode { Id = "pin", Type = "pin", Bounds = new DiagramRect(390, 140, 20, 20), ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });
        diagram.Connect(Link("op", "o", "pin"));

        Collapse(diagram, "g");

        Assert.True(Trees(diagram).IsHidden("pin"));
        Assert.Equal([new DiagramPoint(400, 25), new DiagramPoint(400, 15)], [Route(diagram, "on")[^1], Route(diagram, "op")[^1]]);
        Assert.Equal(new DiagramRect(390, 140, 20, 20), Bounds(diagram, "pin"));
    }

    [Fact]
    public async Task ALayoutPlacesACollapsedGroupAsOneBox()
    {
        var diagram = Site();
        Collapse(diagram, "g");
        var requests = new List<DiagramLayoutRequest>();

        await diagram.ArrangeAsync(new Recorder(requests), cancellationToken: TestContext.Current.CancellationToken);
        var group = Assert.Single(requests).Nodes.Single(static x => String.Equals(x.Id, "g", StringComparison.Ordinal));
        Assert.Equal(new DiagramRect(0, 0, 400, 40), group.Bounds);
        Assert.False(group.IsGroup);
        Assert.Empty(group.Children);
        Assert.Equal(["on"], requests[0].Links.Select(static x => x.Id));
        Assert.Equal("g", requests[0].Links[0].Target);

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new DiagramRect(150, 0, 100, 50), Bounds(diagram, "o"));
        Assert.Equal(new DiagramRect(0, 110, 400, 300), Bounds(diagram, "g"));
        Assert.Equal(new DiagramRect(100, 260, 100, 50), Bounds(diagram, "n"));
        Assert.Equal([new DiagramPoint(200, 50), new DiagramPoint(200, 110)], Route(diagram, "on"));
    }

    [Fact]
    public async Task ALayoutGetsThePortsOnTheHeaderAndPutsTheHeaderOnTheGrid()
    {
        var diagram = new Diagram(FoldSchema with { GridSize = 20 });
        diagram.Add(Group("g", 0, 0, 410, 300) with { Type = "gate", Collapsed = true });
        diagram.Add(Node("o", 600, 200));
        diagram.Connect(Link("og", "o", "g"));
        var requests = new List<DiagramLayoutRequest>();

        await diagram.ArrangeAsync(new Recorder(requests), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([new DiagramPoint(410, 40), new DiagramPoint(410, 20)], requests[0].Nodes.Single(static x => String.Equals(x.Id, "g", StringComparison.Ordinal)).Ports.Select(static x => x.Position));

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((0, 0), (Bounds(diagram, "g").X % 20, Bounds(diagram, "g").Y % 20));
    }

    [Fact]
    public async Task AChangeOfWhatIsHiddenWhileArrangingLeavesTheDiagramAsItIs()
    {
        var diagram = Site();
        diagram.Add(Group("empty", 0, 400, 200, 100));
        Collapse(diagram, "g");

        Assert.Equal(DiagramArrangeOutcome.Changed, await ArrangeAsync(() => Collapse(diagram, "empty")));
        Assert.Equal(DiagramArrangeOutcome.Changed, await ArrangeAsync(() => diagram.Move(["n"], new DiagramPoint(10, 0))));
        Assert.Equal(DiagramArrangeOutcome.Arranged, await ArrangeAsync(static () => { }));
        Assert.Equal(new DiagramRect(110, 150, 100, 50), Bounds(diagram, "n"));

        async Task<DiagramArrangeOutcome> ArrangeAsync(Action change) =>
            (await diagram.ArrangeAsync(new Recorder([], change), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true)).Outcome;
    }

    [Fact]
    public async Task TheContentOfACollapsedGroupCanBeArranged()
    {
        var diagram = Site();
        Collapse(diagram, "g");

        await diagram.ArrangeAsync(new DiagramLayeredLayout(), "g", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new DiagramRect(20, 40, 100, 50), Bounds(diagram, "n"));
        Assert.Equal(new DiagramRect(20, 150, 100, 50), Bounds(diagram, "m"));
        Assert.Equal(new DiagramRect(0, 0, 140, 220), Bounds(diagram, "g"));
        Assert.True(Box(diagram, "g").Collapsed);
    }

    private static Diagram Site()
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("n", 100, 150, "g"));
        diagram.Add(Node("m", 250, 220, "g"));
        diagram.Add(Node("o", 600, 0));
        diagram.Connect(Link("on", "o", "n"));
        diagram.Connect(Link("nm", "n", "m"));
        return diagram;
    }

    private static Diagram Stack(string type, params (string Id, double Height)[] children)
    {
        var diagram = new Diagram(FoldSchema);
        diagram.Add(Group("stack", 0, 0, 10, 10) with { Type = type });
        var x = 0d;
        foreach (var (id, height) in children)
        {
            diagram.Add(Group(id, 10_000 + x, 10_000 + x, 200, height, "stack"));
            x += 10_000;
        }

        return diagram;
    }

    private static DiagramPoint[] Positions(Diagram diagram) =>
        [.. diagram.Snapshot.Groups.Where(static x => x.ParentId is not null).OrderBy(static x => x.Id, StringComparer.Ordinal).Select(static x => new DiagramPoint(x.Bounds.X, x.Bounds.Y))];

    private static double[] Heights(Diagram diagram) =>
        [.. diagram.Snapshot.Groups.Where(static x => x.ParentId is not null).OrderBy(static x => x.Id, StringComparer.Ordinal).Select(static x => x.Bounds.Height)];

    private static void Paste(Diagram diagram, ClipboardContent content, DiagramPoint offset, PasteParent parent = default)
    {
        var (pasted, _) = Clipboard.Paste(diagram.Snapshot, diagram.Index, content, offset, parent: parent);
        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            foreach (var element in pasted!.Elements)
            {
                editor.Add(element);
            }
        });
    }

    private static void Collapse(Diagram diagram, string id) => diagram.Replace(Box(diagram, id) with { Collapsed = true });

    private static void Expand(Diagram diagram, string id) => diagram.Replace(Box(diagram, id) with { Collapsed = false });

    private static TreeIndex Trees(Diagram diagram) => diagram.Snapshot.TreesOf(diagram.Index);

    private static DiagramBox Box(Diagram diagram, string id) => (DiagramBox)diagram.Find(id)!;

    private static DiagramLink LinkOf(Diagram diagram, string id) => (DiagramLink)diagram.Find(id)!;

    private static DiagramRect Bounds(Diagram diagram, string id) => Box(diagram, id).Bounds;

    private static DiagramRect Shown(Diagram diagram, string id) => diagram.Index.ShownBounds(Box(diagram, id));

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => LinkOf(diagram, id).Route;

    private sealed class Recorder(List<DiagramLayoutRequest> requests, Action? change = null) : IDiagramLayout
    {
        public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken)
        {
            requests.Add(request);
            change?.Invoke();
            return ValueTask.FromResult(new DiagramLayoutResult());
        }
    }
}
