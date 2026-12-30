namespace MusselDiagram;

using System.Text.Json;

using MusselDiagram.Internal;

public sealed class OperationCommitTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "server" },
            new DiagramNodeType { Name = "pinned", StayInParent = true },
            new DiagramNodeType { Name = "small", MinSize = new DiagramSize(40, 40) },
            new DiagramNodeType
            {
                Name = "process",
                MaxCount = 3,
                Ports =
                [
                    new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left, MaxLinks = 1 },
                    new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right }
                ]
            }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc" },
            new DiagramGroupType { Name = "servers", AllowedChildren = ["server"] },
            new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        DefaultLinkType = "arrow",
        Rules = new DiagramAppRules { CanConnect = static x => x.Target.ElementId == "blocked" ? DiagramRuleResult.Reject("Not this one") : DiagramRuleResult.Allow }
    };

    private static readonly DiagramSchema TreeSchema = Schema with
    {
        NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "topic", TreeArrangement = new DiagramMindMapLayout() }],
        GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "column", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout { Direction = DiagramStackDirection.Vertical } }],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }]
    };

    public OperationCommitTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task MovesCanChangeTheParent()
    {
        var diagram = CreateDiagram();
        var moving = new List<DiagramMovingEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moving, moving.Add));

        var accepted = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(400, 0), true, "servers", null, cut.Instance.ScriptVersion, 0));
        var nested = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["p1"], new DiagramPoint(0, 10), true, "servers", null, cut.Instance.ScriptVersion, accepted.Rejections));
        var pinned = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["pin"], new DiagramPoint(0, 10), true, null, null, cut.Instance.ScriptVersion, nested.Rejections));

        Assert.True(accepted.Accepted);
        Assert.Equal("servers", ((DiagramBox)diagram.Find("a")!).ParentId);
        Assert.Equal(accepted.Version, diagram.Snapshot.Version);
        Assert.True(moving[0].ParentChanged);
        Assert.Equal("servers", moving[0].NewParentId);
        Assert.False(nested.Accepted);
        Assert.False(pinned.Accepted);
        diagram.Undo();
        Assert.Equal("vpc", ((DiagramBox)diagram.Find("a")!).ParentId);
    }

    [Fact]
    public async Task AMoveIntoAnotherGroupLeavesTheFormerGroupAsItIs()
    {
        var diagram = CreateDiagram();
        var former = ((DiagramBox)diagram.Find("vpc")!).Bounds;
        var bounds = ((DiagramBox)diagram.Find("a")!).Bounds;
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(400, 0), true, "servers", null, cut.Instance.ScriptVersion, 0));

        Assert.Equal(former, ((DiagramBox)diagram.Find("vpc")!).Bounds);
        Assert.Equal(bounds.Offset(new DiagramPoint(400, 0)), ((DiagramBox)diagram.Find("a")!).Bounds);
    }

    [Fact]
    public async Task AMoveIntoAnotherStackTakesThePlaceWhereItIsDropped()
    {
        var diagram = new Diagram(TreeSchema);
        foreach (var (column, count) in new[] { ("left", 2), ("right", 4) })
        {
            diagram.Add(new DiagramGroup { Id = column, Type = "column", Bounds = new DiagramRect(column == "left" ? 0 : 300, 0, 100, 100) });
            for (var i = 0; i < count; i++)
            {
                diagram.Add(new DiagramNode { Id = $"{column}{i}", Type = "server", Bounds = new DiagramRect(column == "left" ? 20 : 320, 40 + (i * 100), 100, 50), ParentId = column });
            }
        }

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["left0"], new DiagramPoint(300, 400), true, "right", null, cut.Instance.ScriptVersion, 0));

        Assert.Equal(["right0", "right1", "right2", "right3", "left0"], diagram.Snapshot.GetChildren("right").OrderBy(static x => x.Bounds.Y).Select(static x => x.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANodeAddedToATreeLeavesItsGroupAsItIsWhenItsPlaceIsInside(bool split)
    {
        var diagram = new Diagram(TreeSchema);
        var group = new DiagramRect(0, 0, 700, 300);
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = group });
        diagram.Add(new DiagramNode { Id = "root", Type = "topic", Bounds = new DiagramRect(40, 120, 100, 50), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "leaf", Type = "topic", Bounds = new DiagramRect(200, 120, 100, 50), ParentId = "vpc" });
        diagram.Connect(new DiagramLink { Id = "branch", Type = "branch", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd("leaf") });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var outside = new DiagramRect(660, 280, 100, 50);

        var result = split
            ? await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("topic", outside, "vpc", null, "branch", cut.Instance.ScriptVersion, 0))
            : await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("topic", outside, "vpc", new DiagramLinkEnd("root"), "branch", cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        Assert.Equal(2, diagram.Snapshot.Links.Length);
        Assert.Equal(group, ((DiagramBox)diagram.Find("vpc")!).Bounds);
    }

    [Fact]
    public async Task ResizesFollowThePermissionsAndTheMinimum()
    {
        var diagram = CreateDiagram();
        var resized = new List<DiagramResizedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Resized, resized.Add));
        var start = cut.Instance.ScriptVersion;

        var accepted = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("a", new DiagramThickness(0, 0, 50, 30), start, 0));
        var written = ((DiagramBox)diagram.Find("a")!).Bounds;
        await cut.InvokeAsync(() => diagram.Move(["a"], new DiagramPoint(0, 5)));
        var stale = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("a", new DiagramThickness(0, 0, 10, 0), start, accepted.Rejections));
        var tooSmall = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("tiny", new DiagramThickness(0, 0, -40, -40), cut.Instance.ScriptVersion, stale.Rejections));
        var content = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("fit", new DiagramThickness(0, -1000, -90, -1090), cut.Instance.ScriptVersion, tooSmall.Rejections));

        Assert.True(accepted.Accepted);
        Assert.Equal(new DiagramRect(40, 80, 150, 80), written);
        Assert.Equal("a", Assert.Single(resized).ElementId);
        Assert.False(stale.Accepted);
        Assert.False(tooSmall.Accepted);
        Assert.False(content.Accepted);
    }

    [Fact]
    public async Task AResizeMovesEachEdgeFromWhereTheBoxIsWhenItIsChecked()
    {
        var diagram = CreateDiagram();
        var resizing = new List<DiagramResizingEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Resizing, resizing.Add));
        var start = cut.Instance.ScriptVersion;

        var moved = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(20, 10), false, null, null, start, 0));
        var resized = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("a", new DiagramThickness(-10, -5, 50, 30), start, moved.Rejections));

        Assert.True(moved.Accepted);
        Assert.True(resized.Accepted);
        Assert.Equal(new DiagramRect(50, 85, 160, 85), ((DiagramBox)diagram.Find("a")!).Bounds);
        Assert.Equal(new DiagramRect(50, 85, 160, 85), Assert.Single(resizing).Bounds);
    }

    [Fact]
    public async Task ADropTakesASizeTheTypeAllows()
    {
        var diagram = new Diagram(Schema);
        var dropping = new List<DiagramDroppingEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.Dropping, dropping.Add));

        var accepted = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("vpc", new DiagramRect(10, 20, 640, 480), null, null, null, cut.Instance.ScriptVersion, 0));
        var smallest = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("small", new DiagramRect(700, 0, 40, 40), null, null, null, cut.Instance.ScriptVersion, 0));

        Assert.True(accepted.Accepted);
        Assert.True(smallest.Accepted);
        Assert.Equal([new DiagramRect(10, 20, 640, 480), new DiagramRect(700, 0, 40, 40)], dropping.Select(static x => x.Bounds));
        Assert.Equal(new DiagramRect(10, 20, 640, 480), Assert.Single(diagram.Snapshot.Groups).Bounds);
        diagram.Undo();
        diagram.Undo();
        Assert.Empty(diagram.Snapshot.Groups);
    }

    [Theory]
    [InlineData("small", 39, 40, true)]
    [InlineData("small", 40, 39, true)]
    [InlineData("fit", 300, 200, true)]
    [InlineData("fixed", 90, 40, true)]
    [InlineData("fixed", 80, 60, true)]
    [InlineData("server", 200, 50, false)]
    [InlineData("server", 100, 90, false)]
    public async Task ADropWithASizeTheTypeOrTheViewDoesNotAllowIsRejected(string type, double width, double height, bool resizeEnabled)
    {
        var diagram = new Diagram(Schema with { NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "fixed", Size = new DiagramSize(80, 40), Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize }] });
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.ResizeEnabled, resizeEnabled)
            .Add(p => p.CommitRejected, rejected.Add));
        var size = diagram.Schema.NodeTypes.Cast<DiagramBoxType>().Concat(diagram.Schema.GroupTypes).First(x => x.Name == type).Size;

        var refused = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync(type, new DiagramRect(0, 0, width, height), null, null, null, cut.Instance.ScriptVersion, 0));
        var usual = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync(type, new DiagramRect(0, 0, size.Width, size.Height), null, null, null, cut.Instance.ScriptVersion, refused.Rejections));

        Assert.False(refused.Accepted);
        Assert.Equal(DiagramReasonKind.Permission, Assert.Single(rejected).Reason.Kind);
        Assert.True(usual.Accepted);
    }

    [Fact]
    public void TheScriptTypesTellWhichCanBeResized()
    {
        var schema = Schema with
        {
            NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "fixed", Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize }],
            GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "zone", Kind = DiagramGroupKind.Overlay }]
        };

        var tables = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(new Diagram(schema).Index, "size", true), MusselDiagramOptions.Default));

        Assert.Equal(
            ["server", "pinned", "small", "process", "vpc", "servers"],
            tables.GetProperty("types").EnumerateArray().Where(static x => x.GetProperty("resizable").GetBoolean()).Select(static x => x.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task CommitsThatWouldLeaveTheRangeAreRejected()
    {
        var diagram = new Diagram(Schema);
        var edge = new DiagramRect(1e12 - 100, 0, 100, 50);
        diagram.Add(new DiagramNode { Id = "edge", Type = "server", Bounds = edge });
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(-1e12, 0, 400, 300) });
        diagram.Add(new DiagramNode { Id = "inner", Type = "server", Bounds = new DiagramRect(-1e12, 80, 100, 50), ParentId = "vpc" });
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.CommitRejected, rejected.Add));

        var moved = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["edge"], new DiagramPoint(1, 0), false, null, null, cut.Instance.ScriptVersion, 0));
        var group = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["vpc"], new DiagramPoint(-1, 0), false, null, null, cut.Instance.ScriptVersion, moved.Rejections));
        var resized = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("edge", new DiagramThickness(0, 0, 1, 0), cut.Instance.ScriptVersion, group.Rejections));
        var dropped = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("server", new DiagramRect(1e12, 0, 100, 50), null, null, null, cut.Instance.ScriptVersion, resized.Rejections));
        var placed = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("server", new DiagramRect(1e12, 100, 100, 50), null, new DiagramLinkEnd("edge"), "arrow", cut.Instance.ScriptVersion, dropped.Rejections));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["edge"]));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Copy));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Paste));

        Assert.False(moved.Accepted);
        Assert.False(group.Accepted);
        Assert.False(resized.Accepted);
        Assert.False(dropped.Accepted);
        Assert.False(placed.Accepted);
        Assert.Equal(
            [DiagramOperation.Move, DiagramOperation.Move, DiagramOperation.Resize, DiagramOperation.Drop, DiagramOperation.Connect, DiagramOperation.Paste],
            rejected.Select(static x => x.Operation));
        Assert.All(rejected, static x => Assert.Equal(DiagramReasonKind.Nesting, x.Reason.Kind));
        Assert.Equal(edge, ((DiagramBox)diagram.Find("edge")!).Bounds);
        Assert.Equal(-1e12, ((DiagramBox)diagram.Find("inner")!).Bounds.X);
        Assert.Equal(2, diagram.Snapshot.Nodes.Length);
    }

    [Fact]
    public async Task MovesOffTheAxisOfTheTypeAreRejectedAndAligningKeepsTheAxis()
    {
        var diagram = new Diagram(Schema with
        {
            NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "rail", MoveAxis = DiagramMoveAxis.Horizontal }, new DiagramNodeType { Name = "lift", MoveAxis = DiagramMoveAxis.Vertical }],
            GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "team", Kind = DiagramGroupKind.Overlay }]
        });
        diagram.Add(new DiagramNode { Id = "rail", Type = "rail", Bounds = new DiagramRect(0, 100, 100, 10) });
        diagram.Add(new DiagramNode { Id = "lift", Type = "lift", Bounds = new DiagramRect(300, 0, 10, 100) });
        diagram.Add(new DiagramNode { Id = "box", Type = "server", Bounds = new DiagramRect(150, 40, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "team", Type = "team", Kind = DiagramGroupKind.Overlay, MemberIds = ["lift", "box"] });
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 300, 400, 200) });
        diagram.Add(new DiagramNode { Id = "inner", Type = "rail", Bounds = new DiagramRect(20, 350, 100, 10), ParentId = "vpc" });
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.CommitRejected, rejected.Add));

        var across = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["rail"], new DiagramPoint(30, 0), false, null, null, cut.Instance.ScriptVersion, 0));
        var down = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["rail", "box"], new DiagramPoint(0, 10), false, null, null, cut.Instance.ScriptVersion, across.Rejections));
        var team = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["team"], new DiagramPoint(10, 0), false, null, null, cut.Instance.ScriptVersion, down.Rejections));
        var group = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["vpc"], new DiagramPoint(0, 40), false, null, null, cut.Instance.ScriptVersion, team.Rejections));
        var both = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["vpc", "inner"], new DiagramPoint(0, 10), false, null, null, cut.Instance.ScriptVersion, group.Rejections));

        Assert.True(across.Accepted);
        Assert.False(down.Accepted);
        Assert.False(team.Accepted);
        Assert.True(group.Accepted);
        Assert.True(both.Accepted);
        Assert.Equal(2, rejected.Count);
        Assert.All(rejected, static x => Assert.Equal(DiagramReasonKind.Permission, x.Reason.Kind));
        Assert.Equal(new DiagramRect(30, 100, 100, 10), ((DiagramBox)diagram.Find("rail")!).Bounds);
        Assert.Equal(new DiagramRect(20, 400, 100, 10), ((DiagramBox)diagram.Find("inner")!).Bounds);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["rail", "lift", "box"]));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.AlignTop));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.AlignLeft));

        Assert.Equal(new DiagramRect(30, 100, 100, 10), ((DiagramBox)diagram.Find("rail")!).Bounds);
        Assert.Equal(new DiagramRect(300, 0, 10, 100), ((DiagramBox)diagram.Find("lift")!).Bounds);
        Assert.Equal(new DiagramRect(30, 0, 100, 50), ((DiagramBox)diagram.Find("box")!).Bounds);
    }

    [Fact]
    public async Task DistributingBoxesOutOfTheRangeIsRejected()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "left", Type = "server", Bounds = new DiagramRect(-1e12, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "wide", Type = "server", Bounds = new DiagramRect(-0.95e12, 100, 1.9e12, 50) });
        diagram.Add(new DiagramNode { Id = "right", Type = "server", Bounds = new DiagramRect(0.06e12, 200, 100, 50) });
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.CommitRejected, rejected.Add));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["left", "wide", "right"]));

        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.DistributeHorizontally));

        Assert.Equal(DiagramReasonKind.Nesting, Assert.Single(rejected).Reason.Kind);
        Assert.Equal(-0.95e12, ((DiagramBox)diagram.Find("wide")!).Bounds.X);
    }

    [Fact]
    public async Task ADropLooksAtTheCountBeforeTheRange()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "p1", Type = "process", Bounds = new DiagramRect(0, 0, 120, 60) });
        diagram.Add(new DiagramNode { Id = "p2", Type = "process", Bounds = new DiagramRect(200, 0, 120, 60) });
        diagram.Add(new DiagramNode { Id = "p3", Type = "process", Bounds = new DiagramRect(400, 0, 120, 60) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var dropped = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("process", new DiagramRect(1e12, 0, 120, 60), null, null, null, cut.Instance.ScriptVersion, 0));

        Assert.Equal((false, "This type has reached its maximum number of elements."), (dropped.Accepted, dropped.Reason));
    }

    [Fact]
    public async Task MovingAnOverlayGroupOutOfTheRangeIsRejected()
    {
        var diagram = new Diagram(Schema with { GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "scaling", Kind = DiagramGroupKind.Overlay }] });
        diagram.Add(new DiagramNode { Id = "member", Type = "server", Bounds = new DiagramRect(-1e12, 400, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "asg", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["member"] });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var moved = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["asg"], new DiagramPoint(-1, 0), false, null, null, cut.Instance.ScriptVersion, 0));

        Assert.Equal((false, "The element can't be placed here."), (moved.Accepted, moved.Reason));
        Assert.Equal(-1e12, ((DiagramBox)diagram.Find("member")!).Bounds.X);
    }

    [Fact]
    public async Task AHandlerCanAwaitACommand()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        cut.Render(parameters => parameters.Add(p => p.Moved, _ => cut.Instance.Commands.ExecuteAsync(DiagramCommands.ToggleLock)));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));

        var commit = cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(10, 0), false, null, null, cut.Instance.ScriptVersion, 0));
        var result = await commit.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.True(result.Accepted);
        Assert.True(((DiagramBox)diagram.Find("a")!).Locked);
    }

    [Fact]
    public async Task ABeforeHandlerCanAwaitACommand()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        cut.Render(parameters => parameters.Add(p => p.Moving, _ => cut.Instance.Commands.ExecuteAsync(DiagramCommands.ToggleLock)));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));

        var commit = cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(10, 0), false, null, null, cut.Instance.ScriptVersion, 0));
        var result = await commit.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.False(result.Accepted);
        var box = (DiagramBox)diagram.Find("a")!;
        Assert.True(box.Locked);
        Assert.Equal(40, box.Bounds.X);
    }

    [Fact]
    public async Task ARejectionHandlerCanAwaitACommand()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        cut.Render(parameters => parameters.Add(p => p.CommitRejected, _ => cut.Instance.Commands.ExecuteAsync(DiagramCommands.ToggleLock)));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));

        var commit = cut.InvokeAsync(() => cut.Instance.CommitConnectAsync(new DiagramLinkEnd("a"), new DiagramLinkEnd("blocked"), "arrow", cut.Instance.ScriptVersion, 0));
        var result = await commit.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.False(result.Accepted);
        Assert.True(((DiagramBox)diagram.Find("a")!).Locked);
    }

    [Fact]
    public async Task ARejectionHandlerOfACommandRunsItsCommandBeforeTheCommitsThatWait()
    {
        var diagram = CreateDiagram();
        var release = new TaskCompletionSource();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        cut.Render(parameters => parameters
            .Add(p => p.Deleting, static args => args.Cancel = true)
            .Add(p => p.CommitRejected, async args =>
            {
                if (args.Operation == DiagramOperation.Delete)
                {
                    await release.Task.ConfigureAwait(true);
                    await cut.Instance.Commands.ExecuteAsync(DiagramCommands.ToggleLock).ConfigureAwait(true);
                }
            }));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));

        var delete = cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Delete));
        var move = cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(10, 0), false, null, null, cut.Instance.ScriptVersion, 0));
        release.SetResult();
        await delete.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
        var moved = await move.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.False(moved.Accepted);
        var box = (DiagramBox)diagram.Find("a")!;
        Assert.True(box.Locked);
        Assert.Equal(40, box.Bounds.X);
    }

    [Fact]
    public async Task AHandlerOfACommandCanAwaitACommand()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(10, 0), false, null, null, cut.Instance.ScriptVersion, 0));
        cut.Render(parameters => parameters.Add(p => p.Deleting, _ => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Undo)));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["p1"]));

        var delete = cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Delete));
        await delete.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.False(diagram.Snapshot.Contains("p1"));
        Assert.Equal(40, ((DiagramBox)diagram.Find("a")!).Bounds.X);
    }

    [Fact]
    public async Task ACommandThatAHandlerDoesNotAwaitRunsAtOnce()
    {
        var diagram = CreateDiagram();
        var lockedInHandler = false;
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        cut.Render(parameters => parameters.Add(p => p.Moved, args =>
        {
            _ = cut.Instance.Commands.ExecuteAsync(DiagramCommands.ToggleLock);
            lockedInHandler = ((DiagramBox)diagram.Find("a")!).Locked;
        }));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));

        var commit = cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(10, 0), false, null, null, cut.Instance.ScriptVersion, 0));
        var result = await commit.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.True(result.Accepted);
        Assert.True(lockedInHandler);
    }

    [Fact]
    public async Task CallsFromTheScriptAfterTheViewIsGoneDoNothing()
    {
        var diagram = CreateDiagram();
        DiagramViewport? reported = null;
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.ViewportChanged, x => reported = x));
        var bridge = new DiagramScriptBridge(cut.Instance);
        var version = diagram.Snapshot.Version;
        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cut.InvokeAsync(() => bridge.CommitMoveAsync(["a"], 10, 0, false, null, null, default, 0, [], 1, null, 0, null)));
        await cut.InvokeAsync(() => bridge.OnViewportChanged(2, 0, 0, 100, 100));

        Assert.Null(reported);
        Assert.Equal(version, diagram.Snapshot.Version);
    }

    [Fact]
    public async Task ConnectionsPassTheRulesAndTheEvents()
    {
        var diagram = CreateDiagram();
        var connected = new List<DiagramConnectedEventArgs>();
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Connected, connected.Add)
            .Add(p => p.CommitRejected, rejected.Add));

        var accepted = await cut.InvokeAsync(() => cut.Instance.CommitConnectAsync(new DiagramLinkEnd("p1", "out"), new DiagramLinkEnd("p2", "in"), "arrow", cut.Instance.ScriptVersion, 0));
        var full = await cut.InvokeAsync(() => cut.Instance.CommitConnectAsync(new DiagramLinkEnd("a"), new DiagramLinkEnd("p2", "in"), "arrow", cut.Instance.ScriptVersion, accepted.Rejections));
        var app = await cut.InvokeAsync(() => cut.Instance.CommitConnectAsync(new DiagramLinkEnd("a"), new DiagramLinkEnd("blocked"), "arrow", cut.Instance.ScriptVersion, full.Rejections));

        Assert.True(accepted.Accepted);
        var link = (DiagramLink)diagram.Find(Assert.Single(connected).LinkId)!;
        Assert.Equal(new DiagramLinkEnd("p2", "in"), link.Target);
        Assert.False(full.Accepted);
        Assert.Equal(DiagramReasonKind.Limit, rejected[0].Reason.Kind);
        Assert.False(app.Accepted);
        Assert.Equal("Not this one", app.Reason);
        Assert.Equal(DiagramOperation.Connect, rejected[1].Operation);
    }

    [Fact]
    public async Task ReconnectingIgnoresTheMovedLinkForLimits()
    {
        var diagram = CreateDiagram();
        diagram.Connect(new DiagramLink { Id = "l", Type = "arrow", Source = new DiagramLinkEnd("p1", "out"), Target = new DiagramLinkEnd("p2", "in") });
        var reconnected = new List<DiagramReconnectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Reconnected, reconnected.Add));

        var same = await cut.InvokeAsync(() => cut.Instance.CommitReconnectAsync("l", DiagramLinkEndSide.Source, new DiagramLinkEnd("a"), cut.Instance.ScriptVersion, 0));
        var other = await cut.InvokeAsync(() => cut.Instance.CommitReconnectAsync("l", DiagramLinkEndSide.Target, new DiagramLinkEnd("blocked"), cut.Instance.ScriptVersion, same.Rejections));

        Assert.True(same.Accepted);
        Assert.Equal(new DiagramLinkEnd("a"), ((DiagramLink)diagram.Find("l")!).Source);
        Assert.Equal(DiagramLinkEndSide.Source, Assert.Single(reconnected).End);
        Assert.False(other.Accepted);
    }

    [Fact]
    public async Task PlacingConnectsAtTheFirstPointThatFits()
    {
        var diagram = CreateDiagram();
        var connected = new List<DiagramConnectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Connected, connected.Add));
        var version = diagram.Snapshot.Version;

        var placed = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("process", new DiagramRect(900, 0, 120, 60), null, new DiagramLinkEnd("a"), "arrow", cut.Instance.ScriptVersion, 0));
        var full = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("process", new DiagramRect(900, 200, 120, 60), null, new DiagramLinkEnd("a"), "arrow", cut.Instance.ScriptVersion, placed.Rejections));

        Assert.True(placed.Accepted);
        var e = Assert.Single(connected);
        Assert.Equal("process", e.PlacedElement!.Type);
        Assert.Equal(new DiagramLinkEnd(e.PlacedElement.Id, "in"), e.Target);
        Assert.Equal(version + 1, diagram.Snapshot.Version);
        Assert.False(full.Accepted);
        Assert.Equal("This type has reached its maximum number of elements.", full.Reason);
        diagram.Undo();
        Assert.False(diagram.Snapshot.Contains(e.PlacedElement.Id));
        Assert.False(diagram.Snapshot.Contains(e.LinkId));
    }

    [Fact]
    public async Task PlacingFromAnInPortMakesTheNewElementTheSource()
    {
        var diagram = CreateDiagram();
        var connecting = new List<DiagramConnectingEventArgs>();
        var connected = new List<DiagramConnectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Connecting, connecting.Add)
            .Add(p => p.Connected, connected.Add));
        var version = diagram.Snapshot.Version;

        var placed = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("process", new DiagramRect(-200, 400, 120, 60), null, new DiagramLinkEnd("p1", "in"), "arrow", cut.Instance.ScriptVersion, 0));
        var full = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("server", new DiagramRect(-200, 600, 100, 50), null, new DiagramLinkEnd("p1", "in"), "arrow", cut.Instance.ScriptVersion, placed.Rejections));
        var whole = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("server", new DiagramRect(100, 600, 100, 50), null, new DiagramLinkEnd("p2", "in"), "arrow", cut.Instance.ScriptVersion, full.Rejections));

        Assert.True(placed.Accepted);
        Assert.Equal(version + 2, diagram.Snapshot.Version);
        var before = connecting[0];
        var after = connected[0];
        var ends = (new DiagramLinkEnd(after.PlacedElement!.Id, "out"), new DiagramLinkEnd("p1", "in"), "arrow");
        Assert.Equal(ends, (before.Source, before.Target, before.LinkType));
        Assert.Equal(ends, (after.Source, after.Target, after.LinkType));
        var link = (DiagramLink)diagram.Find(after.LinkId)!;
        Assert.Equal(ends, (link.Source, link.Target, link.Type));
        Assert.False(full.Accepted);
        Assert.True(whole.Accepted);
        Assert.Equal((new DiagramLinkEnd(connected[1].PlacedElement!.Id), new DiagramLinkEnd("p2", "in")), (connected[1].Source, connected[1].Target));
    }

    [Fact]
    public async Task PlacingFromAnInPortTakesTheLinkTypeOfThePortThatFits()
    {
        var diagram = new Diagram(new DiagramSchema
        {
            NodeTypes =
            [
                new DiagramNodeType { Name = "model", Ports = [new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, LinkType = "unused" }] },
                new DiagramNodeType
                {
                    Name = "agent",
                    Ports =
                    [
                        new DiagramPortDefinition { Id = "main", Direction = DiagramPortDirection.Out },
                        new DiagramPortDefinition { Id = "back", Direction = DiagramPortDirection.Out, LinkType = "inner" },
                        new DiagramPortDefinition { Id = "model", Direction = DiagramPortDirection.Out, LinkType = "outer" }
                    ]
                }
            ],
            GroupTypes = [new DiagramGroupType { Name = "area" }],
            LinkTypes =
            [
                new DiagramLinkType { Name = "inner", AllowCrossParent = false },
                new DiagramLinkType { Name = "outer", DefaultData = JsonElement.Parse("1") },
                new DiagramLinkType { Name = "unused" }
            ]
        });
        diagram.Add(new DiagramGroup { Id = "area", Type = "area", Bounds = new DiagramRect(0, 0, 400, 300) });
        diagram.Add(new DiagramNode { Id = "m", Type = "model", Bounds = new DiagramRect(100, 100, 100, 50), ParentId = "area" });
        var connected = new List<DiagramConnectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Connected, connected.Add));

        var outside = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("agent", new DiagramRect(600, 0, 100, 50), null, new DiagramLinkEnd("m", "in"), "inner", cut.Instance.ScriptVersion, 0));
        var inside = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("agent", new DiagramRect(200, 200, 100, 50), "area", new DiagramLinkEnd("m", "in"), "inner", cut.Instance.ScriptVersion, outside.Rejections));

        Assert.True(outside.Accepted);
        Assert.True(inside.Accepted);
        Assert.Equal([("model", "outer"), ("main", "inner")], connected.Select(static x => (x.Source.PortId, x.LinkType)));
        Assert.Equal(["1", null], connected.Select(x => ((DiagramLink)diagram.Find(x.LinkId)!).Data?.ToString()));
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema) { RouteLimit = TimeSpan.FromMinutes(1) };
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "servers", Type = "servers", Bounds = new DiagramRect(420, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "fit", Type = "fit", Bounds = new DiagramRect(0, 1000, 100, 100) });
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(40, 80, 100, 50), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "pin", Type = "pinned", Bounds = new DiagramRect(200, 80, 100, 50), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "p1", Type = "process", Bounds = new DiagramRect(0, 400, 120, 60) });
        diagram.Add(new DiagramNode { Id = "p2", Type = "process", Bounds = new DiagramRect(300, 400, 120, 60) });
        diagram.Add(new DiagramNode { Id = "blocked", Type = "server", Bounds = new DiagramRect(600, 400, 100, 50) });
        diagram.Add(new DiagramNode { Id = "tiny", Type = "small", Bounds = new DiagramRect(0, 600, 60, 60) });
        return diagram;
    }
}
