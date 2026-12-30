namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class InsertShiftTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "step", ConnectsAsWhole = true, Size = new DiagramSize(100, 50) },
            new DiagramNodeType { Name = "still", ConnectsAsWhole = true, Permissions = ~DiagramPermissions.Move },
            new DiagramNodeType { Name = "rail", ConnectsAsWhole = true, MoveAxis = DiagramMoveAxis.Vertical, Size = new DiagramSize(100, 50) },
            new DiagramNodeType { Name = "pin", ConnectsAsWhole = true, Attachable = true },
            new DiagramNodeType { Name = "staying", ConnectsAsWhole = true, StayInParent = true },
            new DiagramNodeType { Name = "decision", ConnectsAsWhole = true, TreeArrangement = new DiagramTreeLayout { Direction = DiagramLayoutDirection.Right } }
        ],
        GroupTypes = [new DiagramGroupType { Name = "area" }, new DiagramGroupType { Name = "lane", Arrangement = new DiagramStackLayout() }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "branch", Tree = true }],
        DefaultLinkType = "arrow"
    };

    public InsertShiftTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task OnlyWhatIsAheadMovesByTheMissingSpaceAndOneUndoTakesItBack()
    {
        var diagram = Chain();
        var before = diagram.ToJson();
        var cut = RenderView(diagram);

        var placed = await DropAsync(cut, new DiagramRect(120, 0, 100, 50));

        Assert.Equal(new DiagramRect(180, 0, 100, 50), placed.Bounds);
        Assert.Equal("0,360,560", LeftsOf(diagram, "a", "b", "c"));
        Assert.Equal(4, diagram.Snapshot.Nodes.Length);
        Assert.Equal(3, diagram.Snapshot.Links.Length);

        diagram.Undo();

        Assert.Equal(before, diagram.ToJson());
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public async Task NothingMovesWithoutTheSettingOrWithEnoughSpace()
    {
        var narrow = Chain();
        await DropAsync(Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, narrow)), new DiagramRect(120, 0, 100, 50));

        Assert.Equal("0,200,400", LeftsOf(narrow, "a", "b", "c"));

        var wide = Chain(400);
        var placed = await DropAsync(RenderView(wide), new DiagramRect(190, 0, 100, 50));

        Assert.Equal(190, placed.Bounds.X);
        Assert.Equal("0,400,800", LeftsOf(wide, "a", "b", "c"));
    }

    [Fact]
    public async Task ThePlacedElementStaysWhenOnlyTheSpaceAheadIsMissing()
    {
        var diagram = Chain(300);

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(190, 0, 100, 50));

        Assert.Equal(190, placed.Bounds.X);
        Assert.Equal("0,370,670", LeftsOf(diagram, "a", "b", "c"));
    }

    [Theory]
    [InlineData(0, -200, 0, -120, 0, -130, 0, -260)]
    [InlineData(0, 150, 0, 60, 0, 130, 0, 260)]
    [InlineData(0, -150, 0, -60, 0, -130, 0, -260)]
    [InlineData(-200, 0, -120, 0, -180, 0, -360, 0)]
    public async Task TheShiftFollowsTheDirectionOfTheLink(double x, double y, double dropX, double dropY, double placedX, double placedY, double shiftedX, double shiftedY)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0));
        diagram.Add(Node("b", 0) with { Bounds = new DiagramRect(x, y, 100, 50) });
        Link(diagram, "a", "b");

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(dropX, dropY, 100, 50), "ab");

        Assert.Equal((new DiagramPoint(placedX, placedY), new DiagramPoint(shiftedX, shiftedY)), (new DiagramPoint(placed.Bounds.X, placed.Bounds.Y), new DiagramPoint(Box(diagram, "b").Bounds.X, Box(diagram, "b").Bounds.Y)));
    }

    [Fact]
    public async Task TheShiftKeepsTheGridOnlyWhenSnapping()
    {
        var snapped = Chain();
        await DropAsync(RenderView(snapped, spacing: 33), new DiagramRect(120, 0, 100, 50));

        Assert.Equal("0,280,480", LeftsOf(snapped, "a", "b", "c"));

        var free = Chain();
        await DropAsync(RenderView(free, spacing: 33, snap: false), new DiagramRect(120, 0, 100, 50));

        Assert.Equal("0,266,466", LeftsOf(free, "a", "b", "c"));
    }

    [Fact]
    public async Task BranchesMoveTogetherAndALoopDoesNotMoveTheSource()
    {
        var diagram = Chain();
        diagram.Add(Node("d", 400, 200));
        diagram.Add(Node("e", 600, 100));
        diagram.Add(Node("behind", -300));
        diagram.Add(Node("other", 400, 400));
        Link(diagram, "b", "d");
        Link(diagram, "c", "e");
        Link(diagram, "d", "e");
        Link(diagram, "e", "a");
        Link(diagram, "a", "other");
        Link(diagram, "e", "behind");

        await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50));

        Assert.Equal("0,360,560,560,760,-300,400", LeftsOf(diagram, "a", "b", "c", "d", "e", "behind", "other"));
    }

    [Fact]
    public async Task AnElementInAnotherGroupMovesWithItsGroup()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0));
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(180, -40, 200, 150) });
        diagram.Add(Node("b", 200) with { ParentId = "g" });
        diagram.Add(Node("c", 500));
        Link(diagram, "a", "b");
        Link(diagram, "b", "c");

        await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50));

        Assert.Equal("0,360,380,680", LeftsOf(diagram, "a", "g", "b", "c"));
    }

    [Fact]
    public async Task InsideAGroupOnlyTheElementsOfThatGroupMove()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(-40, -40, 800, 200) });
        diagram.Add(Node("a", 0) with { ParentId = "g" });
        diagram.Add(Node("b", 200) with { ParentId = "g" });
        diagram.Add(Node("c", 900));
        Link(diagram, "a", "b");
        Link(diagram, "b", "c");

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50), parentId: "g");

        Assert.Equal(("g", 180), (placed.ParentId, placed.Bounds.X));
        Assert.Equal("0,360,900", LeftsOf(diagram, "a", "b", "c"));
    }

    [Theory]
    [InlineData("still", null)]
    [InlineData("rail", null)]
    [InlineData("step", DiagramPermissions.Move)]
    public async Task ATargetThatCannotMoveKeepsEverythingInPlace(string type, DiagramPermissions? denied)
    {
        var diagram = Chain();
        diagram.Replace(Box(diagram, "b") with { Type = type, Permissions = denied is { } value ? ~value : null });

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50));

        Assert.Equal(120, placed.Bounds.X);
        Assert.Equal("0,200,400", LeftsOf(diagram, "a", "b", "c"));
        Assert.Equal(3, diagram.Snapshot.Links.Length);
    }

    [Fact]
    public async Task AFartherElementThatCannotMoveStaysAlone()
    {
        var diagram = Chain();
        diagram.Add(Node("d", 600));
        Link(diagram, "c", "d");
        diagram.Replace(Box(diagram, "c") with { Type = "still" });

        await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50));

        Assert.Equal("0,360,400,760", LeftsOf(diagram, "a", "b", "c", "d"));
    }

    [Fact]
    public async Task ATargetThatWouldLeaveItsParentKeepsEverythingInPlace()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(-40, -40, 360, 200) });
        diagram.Add(Node("a", 0) with { ParentId = "g" });
        diagram.Add(Node("b", 200) with { ParentId = "g", Type = "staying" });
        Link(diagram, "a", "b");

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50), parentId: "g");

        Assert.Equal((120, "0,200"), (placed.Bounds.X, LeftsOf(diagram, "a", "b")));
    }

    [Fact]
    public async Task ArrangedFramesAndTreesKeepTheirOwnPlaces()
    {
        var lanes = new Diagram(Schema);
        lanes.Add(new DiagramGroup { Id = "g", Type = "lane", Bounds = new DiagramRect(0, 0, 400, 200) });
        lanes.Add(Node("a", 0) with { ParentId = "g" });
        lanes.Add(Node("b", 200) with { ParentId = "g" });
        Link(lanes, "a", "b");
        var expected = CopyOf(lanes);
        await DropAsync(RenderView(expected, enabled: false), new DiagramRect(120, 0, 100, 50), parentId: "g");

        await DropAsync(RenderView(lanes), new DiagramRect(120, 0, 100, 50), parentId: "g");

        Assert.Equal(PlacesOf(expected), PlacesOf(lanes));

        var tree = new Diagram(Schema);
        tree.Add(Node("a", 0) with { Type = "decision" });
        tree.Add(Node("b", 200));
        tree.Add(Node("c", 400));
        Link(tree, "a", "b", "branch");
        Link(tree, "b", "c", "branch");
        var plain = CopyOf(tree);
        await DropAsync(RenderView(plain, enabled: false), new DiagramRect(120, 0, 100, 50));

        await DropAsync(RenderView(tree), new DiagramRect(120, 0, 100, 50));

        Assert.Equal(PlacesOf(plain), PlacesOf(tree));
    }

    [Fact]
    public async Task AShiftDoesNotChangeTheOrderInAnArrangedFrameOrTree()
    {
        var lanes = new Diagram(Schema);
        lanes.Add(new DiagramGroup { Id = "g", Type = "lane", Bounds = new DiagramRect(0, 0, 400, 200) });
        lanes.Add(Node("a", 0) with { ParentId = "g" });
        lanes.Add(Node("b", 0, 100) with { ParentId = "g" });
        lanes.Add(Node("c", 0, 200) with { ParentId = "g" });
        Link(lanes, "a", "b");
        var ordered = CopyOf(lanes);
        var between = Box(lanes, "a").Bounds.Offset(new DiagramPoint(0, 30));
        await DropAsync(RenderView(ordered, enabled: false), between, parentId: "g");

        await DropAsync(RenderView(lanes), between, parentId: "g");

        string[] ids = ["a", "b", "c"];
        Assert.Equal(ids.Select(x => Box(ordered, x).Bounds), ids.Select(x => Box(lanes, x).Bounds));

        var tree = new Diagram(Schema);
        tree.Add(Node("root", 0) with { Type = "decision" });
        foreach (var id in ids)
        {
            tree.Add(Node(id, 200, id[0] * 10));
            Link(tree, "root", id, "branch");
        }

        Link(tree, "a", "b");
        await DropAsync(RenderView(tree), Box(tree, "a").Bounds.Offset(new DiagramPoint(0, 20)));

        Assert.True(Box(tree, "a").Bounds.Y < Box(tree, "b").Bounds.Y);
        Assert.True(Box(tree, "b").Bounds.Y < Box(tree, "c").Bounds.Y);
    }

    [Fact]
    public async Task ATargetOnAFrameKeepsItsPlace()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(-40, -40, 800, 400) });
        diagram.Add(Node("a", 0, -20) with { ParentId = "g" });
        diagram.Add(Node("b", 200, -20) with { ParentId = "g", Type = "pin", Attachment = new DiagramAttachment(DiagramSide.Top, 0.3) });
        Link(diagram, "a", "b");
        var before = Box(diagram, "b");

        await DropAsync(RenderView(diagram), new DiagramRect(110, -20, 60, 50), parentId: "g");

        Assert.Equal(before, Box(diagram, "b"));
    }

    [Fact]
    public async Task APlacedElementThatCannotMoveAheadStaysAndTheTargetMakesTheRoom()
    {
        var diagram = Chain();

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50), type: "rail");

        Assert.Equal(120, placed.Bounds.X);
        Assert.Equal("0,300,500", LeftsOf(diagram, "a", "b", "c"));
    }

    [Fact]
    public async Task ThePlacedElementMakesItsRoomBeforeATargetThatCannotMove()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0));
        diagram.Add(Node("b", 800) with { Type = "still" });
        Link(diagram, "a", "b");

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50));

        Assert.Equal((180, "0,800"), (placed.Bounds.X, LeftsOf(diagram, "a", "b")));
    }

    [Fact]
    public async Task ADropOutsideTheGroupOfBothEndsMovesNothing()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(-40, -40, 400, 200) });
        diagram.Add(Node("a", 0) with { ParentId = "g" });
        diagram.Add(Node("b", 200) with { ParentId = "g" });
        Link(diagram, "a", "b");

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(120, 0, 100, 50));

        Assert.Null(placed.ParentId);
        Assert.Equal((new DiagramRect(120, 0, 100, 50), new DiagramRect(-40, -40, 400, 200)), (placed.Bounds, Box(diagram, "g").Bounds));
        Assert.Equal("0,200", LeftsOf(diagram, "a", "b"));
    }

    [Fact]
    public async Task TheSpaceIsMeasuredFromTheGroupOfTheSource()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(-40, -40, 200, 200) });
        diagram.Add(Node("a", 0) with { ParentId = "g" });
        diagram.Add(Node("b", 300));
        Link(diagram, "a", "b");

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(180, 0, 100, 50));

        Assert.Equal((240, "0,420"), (placed.Bounds.X, LeftsOf(diagram, "a", "b")));
    }

    [Fact]
    public async Task ALinkWithTheSameGapOnBothAxesShiftsToTheSide()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0));
        diagram.Add(Node("b", 200, 150));
        Link(diagram, "a", "b");

        await DropAsync(RenderView(diagram), new DiagramRect(120, 80, 100, 50));

        Assert.Equal(new DiagramRect(360, 150, 100, 50), Box(diagram, "b").Bounds);
    }

    [Fact]
    public async Task ARoundingErrorDoesNotAddAGridStep()
    {
        var diagram = Chain();
        diagram.Replace(Box(diagram, "a") with { Bounds = new DiagramRect(0, 0, 100.3, 50) });

        var placed = await DropAsync(RenderView(diagram), new DiagramRect(120.3, 0, 100, 50));

        Assert.Equal(180.3, placed.Bounds.X, 1e-6);
    }

    [Fact]
    public async Task ATargetAtTheEndOfTheRangeKeepsEverythingInPlace()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 1e12 - 300));
        diagram.Add(Node("b", 1e12 - 100));
        Link(diagram, "a", "b");

        await DropAsync(RenderView(diagram), new DiagramRect(1e12 - 190, 0, 80, 50));

        Assert.Equal(1e12 - 100, Box(diagram, "b").Bounds.X);
    }

    [Fact]
    public async Task AMoveIntoALinkShiftsInTheSameChange()
    {
        var diagram = Chain();
        diagram.Add(Node("n", 100, 300));
        var before = diagram.ToJson();
        var cut = RenderView(diagram);

        var result = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["n"], new DiagramPoint(20, -300), false, null, "ab", cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        Assert.Equal("0,180,360,560", LeftsOf(diagram, "a", "n", "b", "c"));
        Assert.Equal(3, diagram.Snapshot.Links.Length);

        diagram.Undo();

        Assert.Equal(before, diagram.ToJson());
    }

    [Fact]
    public async Task ARejectedOrReadOnlyDropMovesNothing()
    {
        var diagram = Chain();
        var before = diagram.ToJson();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(static p => p.InsertShiftEnabled, true)
            .Add(static p => p.Dropping, static e => e.Cancel = true));

        var refused = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("step", new DiagramRect(120, 0, 100, 50), null, null, "ab", cut.Instance.ScriptVersion, 0));

        Assert.False(refused.Accepted);

        cut.Render(static parameters => parameters.Add(static p => p.Dropping, static _ => { }).Add(static p => p.ReadOnly, true));
        refused = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("step", new DiagramRect(120, 0, 100, 50), null, null, "ab", cut.Instance.ScriptVersion, refused.Rejections));

        Assert.False(refused.Accepted);
        Assert.Equal(before, diagram.ToJson());

        var still = Chain();
        await DropAsync(RenderView(still, move: false), new DiagramRect(120, 0, 100, 50));

        Assert.Equal("0,200,400", LeftsOf(still, "a", "b", "c"));
    }

    private static Diagram Chain(double step = 200)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0));
        diagram.Add(Node("b", step));
        diagram.Add(Node("c", step * 2));
        Link(diagram, "a", "b");
        Link(diagram, "b", "c");
        diagram.ClearHistory();
        return diagram;
    }

    private static DiagramNode Node(string id, double x, double y = 0) => new() { Id = id, Type = "step", Bounds = new DiagramRect(x, y, 100, 50) };

    private static void Link(Diagram diagram, string source, string target, string type = "arrow") =>
        diagram.Connect(new DiagramLink { Id = source + target, Type = type, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) });

    private static DiagramBox Box(Diagram diagram, string id) => (DiagramBox)diagram.Snapshot.Find(id)!;

    private static string LeftsOf(Diagram diagram, params string[] ids) => String.Join(',', ids.Select(x => Box(diagram, x).Bounds.X));

    private static Diagram CopyOf(Diagram diagram) => new(Schema, diagram.Snapshot);

    private static string PlacesOf(Diagram diagram) => String.Join(' ', diagram.Snapshot.Nodes.Select(static x => x.Bounds.ToString()).Order(StringComparer.Ordinal));

    private static async Task<DiagramNode> DropAsync(IRenderedComponent<MusselDiagramView> cut, DiagramRect bounds, string linkId = "ab", string? parentId = null, string type = "step")
    {
        var known = cut.Instance.Diagram.Snapshot.Nodes.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var result = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync(type, bounds, parentId, null, linkId, cut.Instance.ScriptVersion, 0)).ConfigureAwait(true);
        Assert.True(result.Accepted);
        return Assert.Single(cut.Instance.Diagram.Snapshot.Nodes, x => !known.Contains(x.Id));
    }

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram, bool enabled = true, double spacing = 80, bool snap = true, bool move = true) =>
        Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(static p => p.InsertShiftEnabled, enabled)
            .Add(static p => p.QuickAddSpacing, spacing)
            .Add(static p => p.SnapToGrid, snap)
            .Add(static p => p.MoveEnabled, move));
}
