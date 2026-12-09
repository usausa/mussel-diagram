namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class TreeLinkViewTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "topic" },
            new DiagramNodeType { Name = "rail", MoveAxis = DiagramMoveAxis.Horizontal }
        ],
        GroupTypes = [new DiagramGroupType { Name = "area" }],
        LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }, new DiagramLinkType { Name = "arrow" }]
    };

    public TreeLinkViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task ADraggedNodeTakesItsTreeDescendantsWhateverTheyAllowAndLeavesTheirParents()
    {
        var diagram = CreateDiagram();
        var moving = new List<DiagramMovingEventArgs>();
        var moved = new List<DiagramMovedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moving, moving.Add)
            .Add(p => p.Moved, moved.Add));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["root"], new DiagramPoint(10, 20), true, "area", null, cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        Assert.Equal(new DiagramRect(10, 20, 100, 50), Bounds(diagram, "root"));
        Assert.Equal("area", ((DiagramBox)diagram.Find("root")!).ParentId);
        Assert.Equal(new DiagramRect(210, 20, 100, 50), Bounds(diagram, "child"));
        Assert.Null(((DiagramBox)diagram.Find("child")!).ParentId);
        Assert.Equal(new DiagramRect(210, 120, 100, 50), Bounds(diagram, "rail"));
        Assert.Equal(new DiagramRect(40, 460, 100, 50), Bounds(diagram, "kid"));
        Assert.Equal("other", ((DiagramBox)diagram.Find("kid")!).ParentId);
        Assert.Equal(new DiagramRect(0, 200, 100, 50), Bounds(diagram, "free"));
        Assert.Equal(["root"], Assert.Single(moving).ElementIds);
        Assert.Equal(["root"], Assert.Single(moved).ElementIds);
    }

    [Fact]
    public async Task AMoveIsCheckedOverTheTreeDescendantsToo()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "far", Type = "topic", Bounds = new DiagramRect(SnapshotEditor.Limit - 150, 0, 100, 50) });
        diagram.Connect(Link("free-far", "branch", "free", "far"));
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.CommitRejected, rejected.Add));
        var seen = cut.Instance.ScriptVersion;
        await cut.InvokeAsync(() => diagram.Move(["kid"], new DiagramPoint(0, 5)));

        var stale = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["root"], new DiagramPoint(10, 0), false, null, null, seen, 0));
        var outside = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["free"], new DiagramPoint(100, 0), false, null, null, cut.Instance.ScriptVersion, stale.Rejections));
        var locked = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["child"], new DiagramPoint(10, 0), false, null, null, cut.Instance.ScriptVersion, outside.Rejections));

        Assert.False(stale.Accepted);
        Assert.False(outside.Accepted);
        Assert.False(locked.Accepted);
        Assert.Equal([DiagramReasonKind.Changed, DiagramReasonKind.Nesting, DiagramReasonKind.Permission], rejected.Select(static x => x.Reason.Kind));
        Assert.Equal(new DiagramRect(0, 0, 100, 50), Bounds(diagram, "root"));
        Assert.Equal(new DiagramRect(0, 200, 100, 50), Bounds(diagram, "free"));
    }

    [Fact]
    public async Task AligningMovesTheTreeDescendantsAndLeavesOutCarriedTargets()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["root", "child"]).AsTask());
        Assert.False(commands[DiagramCommands.AlignLeft].IsEnabled);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["root", "free"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.AlignBottom));

        Assert.Equal(new DiagramRect(0, 200, 100, 50), Bounds(diagram, "root"));
        Assert.Equal(new DiagramRect(200, 200, 100, 50), Bounds(diagram, "child"));
        Assert.Equal(new DiagramRect(200, 300, 100, 50), Bounds(diagram, "rail"));
        Assert.Equal(new DiagramRect(30, 640, 100, 50), Bounds(diagram, "kid"));
        Assert.Equal(new DiagramRect(0, 200, 100, 50), Bounds(diagram, "free"));
    }

    [Fact]
    public async Task AligningMovesAnElementThatTwoTargetsReachOnceWithTheFirst()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "second", Type = "topic", Bounds = new DiagramRect(400, 100, 100, 50) });
        diagram.Connect(Link("second-rail", "branch", "second", "rail"));
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["root", "second"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.AlignMiddle));

        Assert.Equal(new DiagramRect(0, 50, 100, 50), Bounds(diagram, "root"));
        Assert.Equal(new DiagramRect(400, 50, 100, 50), Bounds(diagram, "second"));
        Assert.Equal(new DiagramRect(200, 150, 100, 50), Bounds(diagram, "rail"));

        await cut.InvokeAsync(diagram.Undo);
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["root", "other"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.AlignMiddle));

        Assert.Equal(new DiagramRect(0, 275, 100, 50), Bounds(diagram, "root"));
        Assert.Equal(new DiagramRect(0, 200, 300, 585), Bounds(diagram, "other"));
        Assert.Equal(new DiagramRect(30, 715, 100, 50), Bounds(diagram, "kid"));
    }

    [Fact]
    public async Task TheArrangeCommandsFollowTheDiagramUnderTheSameSelection()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["root", "free"]).AsTask());

        Assert.True(commands[DiagramCommands.AlignLeft].IsEnabled);
        Assert.False(commands[DiagramCommands.DistributeHorizontally].IsEnabled);

        await cut.InvokeAsync(() => diagram.Connect(Link("root-free-branch", "branch", "root", "free")));

        Assert.False(commands[DiagramCommands.AlignLeft].IsEnabled);
    }

    [Fact]
    public void OnlyTreeLinksAreMarkedForTheScript()
    {
        var diagram = CreateDiagram();

        var table = ScriptJson.ToElement(ScriptTables.Build(diagram.Snapshot.Version, diagram.Snapshot, diagram.Index));

        var marks = table.GetProperty("links").EnumerateArray().ToDictionary(
            static x => x.GetProperty("id").GetString()!,
            static x => x.TryGetProperty("tree", out var tree) ? tree.GetBoolean() : (bool?)null);
        Assert.True(marks["root-child"]);
        Assert.Null(marks["root-free"]);
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "area", Type = "area", Bounds = new DiagramRect(600, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "other", Type = "area", Bounds = new DiagramRect(0, 400, 300, 200) });
        diagram.Add(new DiagramNode { Id = "root", Type = "topic", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "child", Type = "topic", Bounds = new DiagramRect(200, 0, 100, 50), Locked = true });
        diagram.Add(new DiagramNode { Id = "rail", Type = "rail", Bounds = new DiagramRect(200, 100, 100, 50) });
        diagram.Add(new DiagramNode { Id = "kid", Type = "topic", Bounds = new DiagramRect(30, 440, 100, 50), ParentId = "other" });
        diagram.Add(new DiagramNode { Id = "free", Type = "topic", Bounds = new DiagramRect(0, 200, 100, 50) });
        diagram.Connect(Link("root-child", "branch", "root", "child"));
        diagram.Connect(Link("root-rail", "branch", "root", "rail"));
        diagram.Connect(Link("child-kid", "branch", "child", "kid"));
        diagram.Connect(Link("root-free", "arrow", "root", "free"));
        diagram.ClearHistory();
        return diagram;
    }

    private static DiagramLink Link(string id, string type, string source, string target) =>
        new() { Id = id, Type = type, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) };

    private static DiagramRect Bounds(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds;
}
