namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text.Json;

using MusselDiagram.Internal;

public sealed class RootIdTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        GridSize = 10,
        NodeTypes =
        [
            new DiagramNodeType { Name = "box", ConnectsAsWhole = true, Attachable = true },
            new DiagramNodeType { Name = "central", ConnectsAsWhole = true, TreeArrangement = new DiagramMindMapLayout() }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "area", Collapsible = true, ConnectsAsWhole = true },
            new DiagramGroupType { Name = "ring", Kind = DiagramGroupKind.Overlay }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "branch", Tree = true }],
        DefaultLinkType = "arrow"
    };

    private readonly BunitJSModuleInterop controller;

    public RootIdTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        controller = JSInterop.SetupModule(MusselDiagramView.ModulePath).SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
    }

    [Theory]
    [InlineData("g", "c,cd,d,f,h,inner")]
    [InlineData("h", "f")]
    [InlineData("folded", "deep,x,xy,y")]
    [InlineData("deep", "x")]
    public void OnlyTheContentOfTheGroupIsDrawn(string root, string expected)
    {
        var cut = RenderView(CreateDiagram(), root);

        Assert.Equal(expected.Split(','), Drawn(cut));
        Assert.Equal(Drawn(cut), TableIds());
        Assert.Equal(root, Root());
    }

    [Fact]
    public void NodesOnTheEdgeOfAnInnerGroupAreDrawn()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "edge", Type = "box", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "h", Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });

        Assert.Equal(["c", "cd", "d", "edge", "f", "h", "inner"], Drawn(RenderView(diagram, "g")));
        Assert.Equal(["f"], Drawn(RenderView(diagram, "h")));
    }

    [Fact]
    public async Task AGroupInAFoldedBranchIsNotShownAlone()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "central", Type = "central", Bounds = new DiagramRect(0, 1000, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "topic", Type = "area", Bounds = new DiagramRect(300, 1000, 200, 200) });
        diagram.Connect(new DiagramLink { Id = "branch", Type = "branch", Source = new DiagramLinkEnd("central"), Target = new DiagramLinkEnd("topic") });
        var cut = RenderView(diagram, "topic");
        Assert.Equal("topic", Root());

        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("central")! with { Collapsed = true }));

        Assert.Null(Root());
        Assert.Contains("central", Drawn(cut));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("missing")]
    [InlineData("a")]
    [InlineData("ab")]
    [InlineData("ring")]
    public void AnIdThatIsNotAGroupShowsTheWholeDiagram(string? root)
    {
        var changes = new List<string?>();
        var cut = RenderView(CreateDiagram(), root, x => x.Add(static p => p.RootIdChanged, changes.Add));

        Assert.Equal(Drawn(RenderView(CreateDiagram(), null)), Drawn(cut));
        Assert.Null(Root());
        Assert.Empty(changes);
        Assert.False(cut.Instance.Commands[DiagramCommands.ExitGroup].IsEnabled);
    }

    [Fact]
    public async Task TheGroupIsShownOnceItIsInTheDiagram()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "later");
        Assert.Contains("a", Drawn(cut));

        await cut.InvokeAsync(() => diagram.Add(new DiagramGroup { Id = "later", Type = "area", Bounds = new DiagramRect(0, 900, 300, 200) }));

        Assert.Empty(Drawn(cut));
        Assert.Equal("later", Root());
    }

    [Fact]
    public async Task ElementsAddedPastedAndDuplicatedBecomeChildrenOfTheGroup()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, null);
        await SelectAsync(cut, "a");
        await RunAsync(cut, DiagramCommands.Copy);
        cut.Render(static x => x.Add(static p => p.RootId, "g"));
        Assert.Empty(cut.Instance.SelectedIds);

        await RunAsync(cut, DiagramCommands.Paste);
        Assert.Equal("g", ParentOfSelected());

        await SelectAsync(cut, "c");
        await RunAsync(cut, DiagramCommands.Duplicate);
        Assert.Equal("g", ParentOfSelected());

        foreach (var (point, parent) in new[] { (new DiagramPoint(2000, 2000), "g"), (new DiagramPoint(50, 25), "g"), (new DiagramPoint(720, 200), "h") })
        {
            Assert.True(await cut.InvokeAsync(() => cut.Instance.PlaceAsync([new DiagramNode { Id = "new", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) }], point)));
            Assert.Equal(parent, ParentOfSelected());
        }

        var result = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("box", new DiagramRect(2000, 2000, 100, 50), "g", null, null, cut.Instance.ScriptVersion, 0));
        Assert.True(result.Accepted);

        string? ParentOfSelected() => ((DiagramBox)diagram.Find(Assert.Single(cut.Instance.SelectedIds))!).ParentId;
    }

    [Fact]
    public async Task NothingIsAddedToALockedGroup()
    {
        var diagram = CreateDiagram();
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Locked = true });
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = RenderView(diagram, "g", x => x.Add(static p => p.CommitRejected, rejected.Add));
        var version = diagram.Snapshot.Version;
        await SelectAsync(cut, "c");

        await RunAsync(cut, DiagramCommands.Copy);
        await RunAsync(cut, DiagramCommands.Paste);
        await RunAsync(cut, DiagramCommands.Duplicate);
        Assert.False(await PlaceAsync(new DiagramPoint(2000, 2000)));
        Assert.False((await cut.InvokeAsync(() => cut.Instance.CommitDuplicateAsync(["c"], new DiagramPoint(20, 20), false, null, cut.Instance.ScriptVersion, 0))).Accepted);

        Assert.Equal(version, diagram.Snapshot.Version);
        Assert.Equal(Enumerable.Repeat((DiagramOperation.Paste, DiagramReasonKind.Nesting), 4), rejected.Select(static x => (x.Operation, x.Reason.Kind)));
        Assert.True(await PlaceAsync(new DiagramPoint(720, 200)));
        Assert.Equal("h", ((DiagramBox)diagram.Find(Assert.Single(cut.Instance.SelectedIds))!).ParentId);
        cut.Render(static x => x.Add(static p => p.RootId, null));
        await SelectAsync(cut, "c");
        await RunAsync(cut, DiagramCommands.Duplicate);
        Assert.Null(((DiagramBox)diagram.Find(Assert.Single(cut.Instance.SelectedIds))!).ParentId);

        Task<bool> PlaceAsync(DiagramPoint point) => cut.InvokeAsync(() => cut.Instance.PlaceAsync([new DiagramNode { Id = "new", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) }], point));
    }

    [Fact]
    public async Task DeletingTheGroupShowsTheOuterGroupThatIsLeft()
    {
        var diagram = CreateDiagram();
        var changes = new List<string?>();
        var cut = RenderView(diagram, "h", x => x.Add(static p => p.RootIdChanged, changes.Add));

        await cut.InvokeAsync(() => diagram.Delete(["h"]));
        await cut.WaitForAssertionAsync(() => Assert.Equal(["g"], changes));
        Assert.Equal(["c", "cd", "d", "inner"], Drawn(cut));

        await cut.InvokeAsync(() => diagram.Write(null, DiagramChangeOrigin.User, Grouping.Ungroup(diagram.Snapshot, diagram.Index, ["g"]).Edit!));
        await cut.WaitForAssertionAsync(() => Assert.Equal(["g", null], changes));
        Assert.Contains("a", Drawn(cut));
        Assert.Null(Root());

        await cut.InvokeAsync(diagram.Undo);
        await cut.InvokeAsync(diagram.Undo);
        Assert.Contains("a", Drawn(cut));
        Assert.Equal(["g", null], changes);

        diagram.Add(new DiagramGroup { Id = "k", Type = "area", Bounds = new DiagramRect(660, 160, 100, 100), ParentId = "h" });
        cut.Render(static x => x.Add(static p => p.RootId, "k"));
        await cut.InvokeAsync(() => diagram.Write(null, DiagramChangeOrigin.User, Grouping.Ungroup(diagram.Snapshot, diagram.Index, ["k"]).Edit!));
        await cut.WaitForAssertionAsync(() => Assert.Equal("h", changes[^1]));
    }

    [Fact]
    public async Task FoldingTheGroupOrOneAroundItKeepsItShown()
    {
        var diagram = CreateDiagram();
        var changes = new List<string?>();
        var cut = RenderView(diagram, "h", x => x.Add(static p => p.RootIdChanged, changes.Add));

        foreach (var id in new[] { "g", "h" })
        {
            await cut.InvokeAsync(() => diagram.Replace((DiagramGroup)diagram.Find(id)! with { Collapsed = true }));
            Assert.Equal(["f"], Drawn(cut));
        }

        Assert.Equal("h", Root());
        Assert.Empty(changes);
        await RunAsync(cut, DiagramCommands.ExitGroup);
        Assert.Equal(["c", "cd", "d", "h", "inner"], Drawn(cut));
        await RunAsync(cut, DiagramCommands.ExitGroup);
        Assert.DoesNotContain("h", Drawn(cut));
        Assert.Equal(["g"], cut.Instance.SelectedIds);
    }

    [Fact]
    public async Task AFoldedGroupStaysFoldedWhileItsContentIsEdited()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "folded");
        var outside = Outside();

        await SelectAsync(cut, "y");
        await RunAsync(cut, DiagramCommands.Duplicate);
        await RunAsync(cut, DiagramCommands.Copy);
        await RunAsync(cut, DiagramCommands.Paste);
        Assert.True(await cut.InvokeAsync(() => cut.Instance.PlaceAsync([new DiagramNode { Id = "new", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) }], new DiagramPoint(1200, 300))));
        Assert.True((await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("box", new DiagramRect(1100, 270, 80, 20), "folded", null, null, cut.Instance.ScriptVersion, 0))).Accepted);

        Assert.True(((DiagramGroup)diagram.Find("folded")!).Collapsed);
        Assert.Equal(7, diagram.Snapshot.GetDescendants("folded").Length);
        Assert.Equal(outside, Outside());
        Assert.Equal("folded", Root());

        for (var i = 0; i < 4; i++)
        {
            await cut.InvokeAsync(diagram.Undo);
            Assert.True(((DiagramGroup)diagram.Find("folded")!).Collapsed);
        }

        Assert.Equal(["deep", "x", "xy", "y"], Drawn(cut));
        await cut.InvokeAsync(diagram.Redo);
        Assert.True(((DiagramGroup)diagram.Find("folded")!).Collapsed);
        Assert.Equal(5, Drawn(cut).Count);

        List<DiagramElement> Outside() => [.. diagram.Snapshot.Elements.Values.Where(x => (x.Id != "xy") && !diagram.Snapshot.GetDescendants("folded").Contains(x)).OrderBy(static x => x.Id, StringComparer.Ordinal)];
    }

    [Fact]
    public async Task ANestedFoldedGroupIsABandInTheFoldedGroupAndOpensThere()
    {
        var diagram = CreateDiagram();
        diagram.Replace((DiagramGroup)diagram.Find("deep")! with { Collapsed = true });
        var cut = RenderView(diagram, "folded");
        Assert.Equal(["deep", "xy", "y"], Drawn(cut));
        Assert.NotEmpty(cut.FindAll("[data-id=deep] [data-collapsed]"));
        Assert.Equal("deep", SentTable().GetProperty("links").EnumerateArray().Single().GetProperty("sourceBand").GetString());

        await SelectAsync(cut, "deep");
        await RunAsync(cut, DiagramCommands.ToggleCollapse);

        Assert.Equal(["deep", "x", "xy", "y"], Drawn(cut));
        Assert.True(((DiagramGroup)diagram.Find("folded")!).Collapsed);
    }

    [Fact]
    public async Task ARingInAFoldedGroupSurroundsItsMembersThere()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "around", Type = "ring", Kind = DiagramGroupKind.Overlay, Bounds = new DiagramRect(0, 0, 100, 50), MemberIds = ["y", "deep"] });
        var saved = ((DiagramBox)diagram.Find("around")!).Bounds;
        Assert.True(saved.Height <= 100);

        var cut = RenderView(diagram, "folded");

        Assert.Contains("around", Drawn(cut));
        var height = Height();
        Assert.True(height > 260);
        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("y")! with { Bounds = new DiagramRect(1050, 400, 100, 50) }));
        Assert.Equal(height + 180, Height());
        Assert.Equal(["around", "y"], ((JsonElement)controller.Invocations["applyChanges"][^1].Arguments[0]!).GetProperty("boxes").EnumerateArray().Select(static x => x.GetProperty("id").GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(saved, ((DiagramBox)diagram.Find("around")!).Bounds);
        cut.Render(static x => x.Add(static p => p.RootId, null));
        Assert.Equal(saved.Height, Height());

        double Height() => cut.FindComponents<DiagramBoxView>().Single(static x => x.Instance.Box.Id == "around").Instance.Box.Bounds.Height;
    }

    [Fact]
    public async Task ALinkInAFoldedGroupIsDrawnRouted()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "folded");

        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("y")! with { Bounds = new DiagramRect(1050, 400, 100, 50) }));

        var link = (DiagramLink)diagram.Find("xy")!;
        Assert.True(link.Route[0].Y is >= 100 and <= 150);
        Assert.True(link.Route[^1].Y is >= 400 and <= 450);
    }

    [Fact]
    public async Task UndoingTheCreationOfTheGroupLeavesIt()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "later", Type = "area", Bounds = new DiagramRect(0, 900, 300, 200) });
        var changes = new List<string?>();
        var cut = RenderView(diagram, "later", x => x.Add(static p => p.RootIdChanged, changes.Add));
        Assert.Empty(Drawn(cut));

        await cut.InvokeAsync(diagram.Undo);

        await cut.WaitForAssertionAsync(() => Assert.Equal([null], changes));
        Assert.Contains("a", Drawn(cut));
    }

    [Fact]
    public async Task ABoundIdThatTheAppKeepsWinsOverTheGroupThatIsGone()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "h");

        await cut.InvokeAsync(() => diagram.Delete(["h"]));
        cut.Render(static x => x.Add(static p => p.RootId, "h"));
        Assert.Equal("g", Root());

        cut.Render(static x => x.Add(static p => p.RootId, null));
        Assert.Null(Root());
    }

    [Fact]
    public async Task TheCommandsEnterTheSelectedGroupAndLeaveItSelected()
    {
        var changes = new List<string?>();
        var cut = RenderView(CreateDiagram(), null, x => x.Add(static p => p.RootIdChanged, changes.Add));
        foreach (var (ids, enabled) in new[] { (String.Empty, false), ("a", false), ("ring", false), ("folded", true), ("g,h", false), ("g", true) })
        {
            await SelectAsync(cut, ids.Split(',', StringSplitOptions.RemoveEmptyEntries));
            Assert.Equal(enabled, cut.Instance.Commands[DiagramCommands.EnterGroup].IsEnabled);
        }

        Assert.False(cut.Instance.Commands[DiagramCommands.ExitGroup].IsEnabled);
        await SelectAsync(cut);
        var refreshed = false;
        cut.Instance.Commands.Changed += (_, _) => refreshed = true;
        var sending = controller.SetupVoid("setTable", static _ => true);
        cut.Render(static x => x.Add(static p => p.RootId, "folded"));
        Assert.True(refreshed);
        cut.Render(static x => x.Add(static p => p.RootId, null));
        await cut.InvokeAsync(sending.SetVoidResult);
        await SelectAsync(cut, "g");
        await RunAsync(cut, DiagramCommands.EnterGroup);
        Assert.Equal("g", Root());
        Assert.Empty(cut.Instance.SelectedIds);
        await SelectAsync(cut, "h");
        await RunAsync(cut, DiagramCommands.EnterGroup);
        Assert.Equal("h", Root());

        await RunAsync(cut, DiagramCommands.ExitGroup);
        Assert.Equal("g", Root());
        Assert.Equal(["h"], cut.Instance.SelectedIds);
        await RunAsync(cut, DiagramCommands.ExitGroup);
        Assert.Null(Root());
        Assert.Equal(["g"], cut.Instance.SelectedIds);
        Assert.Equal(["g", "h", "g", null], changes);
    }

    [Fact]
    public async Task TheCommandsWorkInAReadOnlyView()
    {
        var cut = RenderView(CreateDiagram(), null, static x => x.Add(static p => p.ReadOnly, true));
        await SelectAsync(cut, "g");

        await RunAsync(cut, DiagramCommands.EnterGroup);

        Assert.Equal("g", Root());
    }

    [Fact]
    public async Task LeavingAGroupReturnsToThePlaceBeforeEnteringIt()
    {
        var cut = RenderView(CreateDiagram(), null);
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(2, -300, -400, 800, 600));
        var before = cut.Instance.Viewport!;

        cut.Render(static x => x.Add(static p => p.RootId, "g"));
        await cut.WaitForAssertionAsync(() => Assert.Single(controller.Invocations["fit"]));
        var bounds = (JsonElement)controller.Invocations["fit"][^1].Arguments[0]!;
        Assert.True(bounds.GetProperty("x").GetDouble() > 400);
        Assert.Equal(1d, controller.Invocations["fit"][^1].Arguments[2]);
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 800, 600));

        cut.Render(static x => x.Add(static p => p.RootId, "h"));
        await cut.WaitForAssertionAsync(() => Assert.Equal(2, controller.Invocations["fit"].Count));
        var sending = controller.SetupVoid("setTable", static _ => true);
        cut.Render(static x => x.Add(static p => p.RootId, null));
        Assert.Empty(controller.Invocations["setView"]);
        await cut.InvokeAsync(sending.SetVoidResult);
        for (var i = 0; (i < 100) && (controller.Invocations["setView"].Count == 0); i++)
        {
            await Task.Delay(20, Xunit.TestContext.Current.CancellationToken);
        }

        Assert.Single(controller.Invocations["setView"]);
        var arguments = controller.Invocations["setView"][^1].Arguments;
        Assert.Equal([before.Zoom, before.Center.X, before.Center.Y], arguments.Take(3).Select(static x => (double)x!));
        Assert.Equal(2, controller.Invocations["fit"].Count);
    }

    [Fact]
    public async Task FittingAnEmptyGroupShowsItsPlace()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "empty", Type = "area", Bounds = new DiagramRect(0, 900, 300, 200) });
        var cut = RenderView(diagram, "empty");

        await cut.InvokeAsync(cut.Instance.ZoomToFitAsync);

        var bounds = (JsonElement)controller.Invocations["fit"][^1].Arguments[0]!;
        Assert.Equal([0, 900, 300, 200], bounds.EnumerateObject().Select(static x => x.Value.GetDouble()));
    }

    [Fact]
    public async Task TheHiddenIdsWorkInTheGroup()
    {
        var cut = RenderView(CreateDiagram(), "g", static x => x.Add(static p => p.HiddenIds, ["h", "d"]));
        Assert.Equal(["c", "inner"], Drawn(cut));

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["g"]));
        Assert.Empty(Drawn(cut));
        cut.Render(static x => x.Add(static p => p.RootId, "h"));
        Assert.Empty(Drawn(cut));

        cut.Render(static x => x.Add(static p => p.RootId, null).Add(static p => p.HiddenIds, null));
        await RunAsync(cut, DiagramCommands.InvertSelection);
        Assert.Contains("a", cut.Instance.SelectedIds);
        cut.Render(static x => x.Add(static p => p.RootId, "g"));
        Assert.Equal(["c", "cd", "d", "f", "h", "inner"], cut.Instance.SelectedIds.Order(StringComparer.Ordinal));
        await RunAsync(cut, DiagramCommands.InvertSelection);
        Assert.DoesNotContain("a", cut.Instance.SelectedIds);
    }

    [Fact]
    public async Task FoldingEverythingLeavesTheGroupsOutsideAlone()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "g");

        await RunAsync(cut, DiagramCommands.CollapseAll);
        Assert.Equal(["folded", "h"], Folded());
        Assert.Equal("g", Root());

        await RunAsync(cut, DiagramCommands.ExpandAll);
        Assert.Equal(["folded"], Folded());

        IEnumerable<string> Folded() => diagram.Snapshot.Groups.Where(static x => x.Collapsed).Select(static x => x.Id).Order(StringComparer.Ordinal);
    }

    [Fact]
    public async Task AnotherDiagramForgetsThePlacesLeft()
    {
        var cut = RenderView(CreateDiagram(), null);
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(2, -300, -400, 800, 600));
        cut.Render(static x => x.Add(static p => p.RootId, "g"));
        await cut.WaitForAssertionAsync(() => Assert.Single(controller.Invocations["fit"]));

        cut.Render(static x => x.Add(static p => p.Diagram, CreateDiagram()));
        Assert.Equal("g", Root());
        cut.Render(static x => x.Add(static p => p.RootId, null));

        await cut.WaitForAssertionAsync(() => Assert.Contains("a", Drawn(cut)));
        Assert.Empty(controller.Invocations["setView"]);
    }

    [Fact]
    public void AnotherDiagramWithoutTheGroupIsShownWhole()
    {
        var changes = new List<string?>();
        var cut = RenderView(CreateDiagram(), "h", x => x.Add(static p => p.RootIdChanged, changes.Add));
        cut.Render(static x => x.Add(static p => p.Diagram, CreateDiagram()));
        Assert.Equal("h", Root());
        Assert.Empty(changes);

        var other = CreateDiagram();
        other.Delete(["h"]);
        cut.Render(x => x.Add(static p => p.Diagram, other));

        Assert.Null(Root());
        Assert.Contains("a", Drawn(cut));
        Assert.Equal([null], changes);
        cut.Render(static x => x.Add(static p => p.Diagram, CreateDiagram()));
        Assert.Null(Root());
        Assert.Equal([null], changes);
    }

    [Theory]
    [InlineData("g", "g")]
    [InlineData(null, null)]
    public void AnotherDiagramWithItsOwnIdRaisesNothing(string? root, string? expected)
    {
        var changes = new List<string?>();
        var cut = RenderView(CreateDiagram(), "h", x => x.Add(static p => p.RootIdChanged, changes.Add));
        var other = CreateDiagram();
        other.Delete(["h"]);

        cut.Render(x => x.Add(static p => p.Diagram, other).Add(static p => p.RootId, root));

        Assert.Equal(expected, Root());
        Assert.Empty(changes);
    }

    [Fact]
    public void AnIdThatWasNotShownWaitsInAnotherDiagram()
    {
        var changes = new List<string?>();
        var cut = RenderView(new Diagram(Schema), "g", x => x.Add(static p => p.RootIdChanged, changes.Add));

        cut.Render(static x => x.Add(static p => p.Diagram, new Diagram(Schema)));
        cut.Render(static x => x.Add(static p => p.Diagram, CreateDiagram()));

        Assert.Equal("g", Root());
        Assert.Empty(changes);
    }

    [Fact]
    public async Task AChangeInTheGroupIsSentWithoutTheWholeTable()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "g");
        var sent = controller.Invocations["setTable"].Count;

        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "outside" }));
        await cut.InvokeAsync(() => diagram.Replace((DiagramGroup)diagram.Find("g")! with { Locked = true }));

        Assert.Equal(sent, controller.Invocations["setTable"].Count);
        var changes = (JsonElement)controller.Invocations["applyChanges"][^1].Arguments[0]!;
        Assert.True(changes.GetProperty("root").GetProperty("locked").GetBoolean());
        Assert.DoesNotContain("a", Drawn(cut));
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        using (diagram.BeginUpdate())
        {
            Group("g", 400, 0, 500, 400, null);
            Group("h", 650, 150, 200, 200, "g");
            Group("folded", 1000, 0, 300, 400, null);
            Group("deep", 1050, 50, 200, 200, "folded");
            Node("a", 0, 0, null);
            Node("b", 200, 0, null);
            Node("c", 450, 50, "g");
            Node("d", 600, 50, "g");
            Node("f", 700, 250, "h");
            Node("x", 1100, 100, "deep");
            Node("y", 1050, 220, "folded");
            diagram.Add(new DiagramNode { Id = "e", Type = "box", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });
            Ring("ring", "b", "c");
            Ring("inner", "c", "d");
            Link("a", "b");
            Link("b", "c");
            Link("c", "d");
            Link("e", "f");
            Link("g", "c");
            Link("x", "y");
        }

        diagram.Replace((DiagramGroup)diagram.Find("folded")! with { Collapsed = true });
        diagram.ClearHistory();
        return diagram;

        void Group(string id, double x, double y, double width, double height, string? parent) => diagram.Add(new DiagramGroup { Id = id, Type = "area", Bounds = new DiagramRect(x, y, width, height), ParentId = parent });

        void Node(string id, double x, double y, string? parent) => diagram.Add(new DiagramNode { Id = id, Type = "box", Bounds = new DiagramRect(x, y, 100, 50), ParentId = parent });

        void Ring(string id, params ImmutableArray<string> members) => diagram.Add(new DiagramGroup { Id = id, Type = "ring", Kind = DiagramGroupKind.Overlay, Bounds = new DiagramRect(0, 0, 100, 50), MemberIds = members });

        void Link(string from, string to) => diagram.Connect(new DiagramLink { Id = from + to, Type = "arrow", Source = new DiagramLinkEnd(from), Target = new DiagramLinkEnd(to) });
    }

    private static List<string> Drawn(IRenderedComponent<MusselDiagramView> cut) =>
        [.. cut.FindAll("g.mussel-diagram-group, g.mussel-diagram-node, g.mussel-diagram-link").Select(static x => x.GetAttribute("data-id")!).Order(StringComparer.Ordinal)];

    private static Task SelectAsync(IRenderedComponent<MusselDiagramView> cut, params string[] ids) => cut.InvokeAsync(() => cut.Instance.SelectAsync(ids));

    private static Task RunAsync(IRenderedComponent<MusselDiagramView> cut, string command) => cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(command));

    private JsonElement SentTable()
    {
        var sent = controller.Invocations["setTable"];
        return (JsonElement)(sent.Count > 0 ? sent[^1].Arguments[0]! : JSInterop.Invocations["attach"][^1].Arguments[3]!);
    }

    private List<string> TableIds()
    {
        var table = SentTable();
        return [.. table.GetProperty("boxes").EnumerateArray().Concat(table.GetProperty("links").EnumerateArray()).Select(static x => x.GetProperty("id").GetString()!).Order(StringComparer.Ordinal)];
    }

    private string? Root() => SentTable().TryGetProperty("root", out var root) && (root.ValueKind == JsonValueKind.Object) ? root.GetProperty("id").GetString() : null;

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram, string? root, Action<ComponentParameterCollectionBuilder<MusselDiagramView>>? more = null) =>
        Render<MusselDiagramView>(parameters =>
        {
            parameters.Add(static p => p.Diagram, diagram);
            parameters.Add(static p => p.RootId, root);
            more?.Invoke(parameters);
        });
}
