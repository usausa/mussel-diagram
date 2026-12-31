namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text.Json;

using MusselDiagram.Internal;

public sealed class RouteEditTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        GridSize = 0,
        NodeTypes = [new DiagramNodeType { Name = "server" }],
        GroupTypes = [new DiagramGroupType { Name = "vpc", Collapsible = true, ConnectsAsWhole = true }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved }]
    };

    private static readonly ImmutableArray<DiagramPoint> Edited = [new(100, 25), new(140, 25), new(140, 225), new(300, 225)];

    public RouteEditTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public async Task AnEditedRouteIsKeptAndUndoBringsTheAutomaticOneBack()
    {
        var diagram = CreateDiagram();
        var origins = new List<DiagramChangeOrigin>();
        diagram.Changed += (_, e) => origins.Add(e.Origin);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var bridge = new DiagramScriptBridge(cut.Instance);

        var result = await cut.InvokeAsync(() => bridge.CommitRouteAsync("ab", [100, 25, 140, 25, 140, 225, 300, 225], cut.Instance.ScriptVersion, 0, null, 0));

        Assert.True(result.GetProperty("accepted").GetBoolean());
        Assert.Equal([DiagramChangeOrigin.User], origins);
        Assert.Equal(DiagramRouteState.Manual, LinkOf(diagram, "ab").RouteState);
        Assert.Equal(Edited, LinkOf(diagram, "ab").Route);
        Assert.Equal("M100,25L140,25L140,225L300,225", cut.Find("g.mussel-diagram-link[data-id='ab'] > .mussel-diagram-link-hit").GetAttribute("d"));
        await cut.InvokeAsync(diagram.Undo);
        Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram, "ab").RouteState);
        Assert.Equal([new(50, 50), new(50, 125), new(350, 125), new(350, 200)], LinkOf(diagram, "ab").Route);
    }

    [Fact]
    public async Task AnEditWithoutPointsRoutesTheLinkAutomatically()
    {
        var diagram = CreateDiagram();
        var automatic = LinkOf(diagram, "ab").Route;
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await CommitAsync(cut, "ab", Edited);
        var result = await CommitAsync(cut, "ab", []);

        Assert.True(result.Accepted);
        Assert.Equal(DiagramRouteState.Routed, LinkOf(diagram, "ab").RouteState);
        Assert.Equal(automatic, LinkOf(diagram, "ab").Route);
    }

    [Theory]
    [InlineData("none", null)]
    [InlineData("locked", DiagramReasonKind.Permission)]
    [InlineData("read-only", DiagramReasonKind.Permission)]
    [InlineData("move disabled", DiagramReasonKind.Permission)]
    [InlineData("deleted", DiagramReasonKind.Changed)]
    [InlineData("curved", DiagramReasonKind.Changed)]
    [InlineData("hidden source", DiagramReasonKind.Changed)]
    [InlineData("hidden target", DiagramReasonKind.Changed)]
    [InlineData("folded source", DiagramReasonKind.Changed)]
    [InlineData("folded target", DiagramReasonKind.Changed)]
    [InlineData("far", DiagramReasonKind.Changed)]
    public async Task ARouteIsEditedOnlyWhereItsLinkMovesAndIsShownWhole(string state, DiagramReasonKind? expected)
    {
        var diagram = CreateDiagram();
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var link = LinkOf(diagram, "ab");
        var group = (DiagramGroup)diagram.Find("g")!;
        switch (state)
        {
            case "locked":
                diagram.Replace(link with { Locked = true });
                break;
            case "deleted":
                diagram.Delete(["ab"]);
                break;
            case "curved":
                diagram.Replace(link with { Type = "curve" });
                break;
            case "hidden source" or "hidden target":
                diagram.Replace(state == "hidden source" ? link with { Source = new DiagramLinkEnd("n") } : link with { Target = new DiagramLinkEnd("n") });
                diagram.Replace(group with { Collapsed = true });
                break;
            case "folded source" or "folded target":
                diagram.Replace(state == "folded source" ? link with { Source = new DiagramLinkEnd("g") } : link with { Target = new DiagramLinkEnd("g") });
                diagram.Replace(group with { Collapsed = true });
                break;
        }

        var before = diagram.Snapshot;
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(static p => p.ReadOnly, state == "read-only")
            .Add(static p => p.MoveEnabled, state != "move disabled")
            .Add(p => p.CommitRejected, rejected.Add));

        var result = await CommitAsync(cut, "ab", state == "far" ? [new(100, 25), new(1e13, 25), new(1e13, 225), new(300, 225)] : Edited);

        Assert.Equal(expected is null, result.Accepted);
        Assert.Equal(expected is null ? [] : [(DiagramOperation.RouteEdit, expected.Value)], rejected.Select(static x => (x.Operation, x.Reason.Kind)));
        Assert.Equal(expected is not null, ReferenceEquals(before, diagram.Snapshot));
    }

    [Fact]
    public async Task AnEditIsRejectedWhenTheEndsOrTheHandMadeRouteChangedSinceItsStart()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var start = cut.Instance.ScriptVersion;

        await cut.InvokeAsync(() => diagram.Move(["b"], new DiagramPoint(50, 0)));
        var moved = await CommitAsync(cut, "ab", Edited, start);
        start = cut.Instance.ScriptVersion;
        await cut.InvokeAsync(() => diagram.Replace(LinkOf(diagram, "ab") with { Label = "name" }));
        var named = await CommitAsync(cut, "ab", Edited, start, moved);
        start = cut.Instance.ScriptVersion;
        await cut.InvokeAsync(() => diagram.Replace(LinkOf(diagram, "ab") with { Route = [new(100, 25), new(180, 25), new(180, 225), new(350, 225)] }));
        var edited = await CommitAsync(cut, "ab", Edited, start, named);
        var again = await CommitAsync(cut, "ab", Edited, cut.Instance.ScriptVersion, edited);
        start = cut.Instance.ScriptVersion;
        await cut.InvokeAsync(() => diagram.Replace(LinkOf(diagram, "ab") with { Route = [], RouteState = default }));
        var reset = await CommitAsync(cut, "ab", Edited, start, again);
        start = cut.Instance.ScriptVersion;
        await cut.InvokeAsync(() => diagram.Reconnect("ab", DiagramLinkEndSide.Target, new DiagramLinkEnd("g")));
        var reconnected = await CommitAsync(cut, "ab", Edited, start, reset);
        var retried = await CommitAsync(cut, "ab", Edited, cut.Instance.ScriptVersion, reconnected);

        Assert.Equal([true, true, false, true, false, false, true], new[] { moved, named, edited, again, reset, reconnected, retried }.Select(static x => x.Accepted));
        Assert.Equal([new(100, 25), new(140, 25), new(140, 305), new(600, 305)], LinkOf(diagram, "ab").Route);
    }

    [Fact]
    public async Task ResetRoutesMakesTheHandMadeRoutesOfTheSelectedLinksAutomatic()
    {
        var diagram = CreateDiagram();
        var automatic = LinkOf(diagram, "ab").Route;
        diagram.Replace(LinkOf(diagram, "ab") with { Route = Edited, RouteState = DiagramRouteState.Manual });
        diagram.Connect(new DiagramLink { Id = "held", Type = "arrow", Source = new DiagramLinkEnd("b"), Target = new DiagramLinkEnd("g"), Route = [new(400, 225), new(450, 225), new(450, 400), new(600, 400)], RouteState = DiagramRouteState.Manual, Locked = true });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;
        Assert.Empty(commands[DiagramCommands.ResetRoutes].Keys);
        Assert.Equal("Reset routes", commands[DiagramCommands.ResetRoutes].DisplayName);
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a", "held", "an"]));
        Assert.False(commands[DiagramCommands.ResetRoutes].IsEnabled);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["ab", "held"]));
        Assert.True(commands[DiagramCommands.ResetRoutes].IsEnabled);
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ResetRoutes));

        Assert.Equal(automatic, LinkOf(diagram, "ab").Route);
        Assert.Equal((DiagramRouteState.Routed, DiagramRouteState.Manual), (LinkOf(diagram, "ab").RouteState, LinkOf(diagram, "held").RouteState));
        Assert.False(commands[DiagramCommands.ResetRoutes].IsEnabled);
        await cut.InvokeAsync(diagram.Undo);
        Assert.Equal(Edited, LinkOf(diagram, "ab").Route);
        Assert.True(commands[DiagramCommands.ResetRoutes].IsEnabled);
        cut.Render(static parameters => parameters.Add(static p => p.MoveEnabled, false));
        Assert.False(commands[DiagramCommands.ResetRoutes].IsEnabled);
        cut.Render(static parameters => parameters.Add(static p => p.MoveEnabled, true).Add(static p => p.ReadOnly, true));
        Assert.False(commands[DiagramCommands.ResetRoutes].IsEnabled);
    }

    [Fact]
    public async Task ANodeDroppedOnAHandMadeRouteSplitsItAtTheNode()
    {
        var diagram = CreateDiagram();
        diagram.Replace(LinkOf(diagram, "ab") with { Route = Edited, RouteState = DiagramRouteState.Manual });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("server", new DiagramRect(90, 100, 100, 50), null, null, "ab", cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        var added = diagram.Snapshot.Links.Single(static x => x.Target.ElementId == "b");
        Assert.Equal((DiagramRouteState.Manual, DiagramRouteState.Manual), (LinkOf(diagram, "ab").RouteState, added.RouteState));
        Assert.Equal([new(100, 25), new(140, 25), new(140, 100)], LinkOf(diagram, "ab").Route);
        Assert.Equal([new(140, 150), new(140, 225), new(300, 225)], added.Route);
    }

    [Fact]
    public void TheScriptGetsHandMadeRoutesAndTheirChanges()
    {
        var diagram = CreateDiagram();
        Assert.False(InScript(diagram, "ab").TryGetProperty("route", out _));
        Assert.True(InScript(diagram, "ab").GetProperty("movable").GetBoolean());
        var queue = new ScriptChangeQueue();
        diagram.Changed += (_, e) => queue.Add(e, e.Before.TreesOf(diagram.Index), e.After.TreesOf(diagram.Index));

        diagram.Replace(LinkOf(diagram, "ab") with { Route = Edited, RouteState = DiagramRouteState.Manual });
        Assert.Equal(["ab:100 25 140 25 140 225 300 225"], Sent());
        Assert.Equal("[100,25,140,25,140,225,300,225]", InScript(diagram, "ab").GetProperty("route").GetRawText());

        diagram.Move(["a"], new DiagramPoint(0, 10));
        Assert.Equal(["ab:100 35 140 35 140 225 300 225"], Sent());

        diagram.Replace(LinkOf(diagram, "ab") with { RouteState = default });
        Assert.Equal(["ab:"], Sent());

        diagram.Move(["a"], new DiagramPoint(0, 10));
        Assert.Empty(Sent());

        diagram.Replace(LinkOf(diagram, "ab") with { Locked = true });
        Assert.False(InScript(diagram, "ab").GetProperty("movable").GetBoolean());

        IEnumerable<string> Sent() => queue.Take(1, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index), null).Links.Select(static x => $"{x.Id}:{String.Join(' ', x.Route ?? [])}");
    }

    private static Task<ScriptCommitResult> CommitAsync(IRenderedComponent<MusselDiagramView> cut, string linkId, ImmutableArray<DiagramPoint> route, long? start = null, ScriptCommitResult? previous = null) =>
        cut.InvokeAsync(() => cut.Instance.CommitRouteAsync(linkId, route, start ?? cut.Instance.ScriptVersion, previous?.Rejections ?? 0));

    private static DiagramLink LinkOf(Diagram diagram, string id) => (DiagramLink)diagram.Find(id)!;

    private static JsonElement InScript(Diagram diagram, string id) =>
        ScriptJson.ToElement(ScriptTables.Build(0, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index))).GetProperty("links").EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "server", Bounds = new DiagramRect(300, 200, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(600, 300, 300, 300) });
        diagram.Add(new DiagramNode { Id = "n", Type = "server", Bounds = new DiagramRect(700, 400, 100, 50), ParentId = "g" });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        diagram.Connect(new DiagramLink { Id = "an", Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("n") });
        return diagram;
    }
}
