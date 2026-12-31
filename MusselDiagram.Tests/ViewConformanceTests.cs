namespace MusselDiagram;

using System.Text.Json;

using MusselDiagram.Internal;

public sealed class ViewConformanceTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "server" },
            new DiagramNodeType { Name = "start", Look = new DiagramLook { Shape = DiagramShape.Ellipse, Fill = "#fde68a" } },
            new DiagramNodeType
            {
                Name = "process",
                Ports =
                [
                    new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left, Kind = "data" },
                    new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right }
                ]
            }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc", FillHitTest = true },
            new DiagramGroupType { Name = "team", Kind = DiagramGroupKind.Overlay }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        SharedItemTypes = [new DiagramSharedItemType { Name = "config" }],
        DefaultLinkType = "arrow"
    };

    private readonly BunitJSModuleInterop module;

    public ViewConformanceTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public async Task ReconnectingTellsBothEndsAndTheLinkType()
    {
        var diagram = CreateDiagram();
        var reconnecting = new List<DiagramReconnectingEventArgs>();
        var reconnected = new List<DiagramReconnectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Reconnecting, reconnecting.Add)
            .Add(p => p.Reconnected, reconnected.Add));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitReconnectAsync("l", DiagramLinkEndSide.Target, new DiagramLinkEnd("p3", "in"), cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        var before = Assert.Single(reconnecting);
        var after = Assert.Single(reconnected);
        Assert.Equal((new DiagramLinkEnd("p1", "out"), new DiagramLinkEnd("p3", "in"), "arrow"), (before.Source, before.Target, before.LinkType));
        Assert.Equal((new DiagramLinkEnd("p1", "out"), new DiagramLinkEnd("p3", "in"), "arrow"), (after.Source, after.Target, after.LinkType));
    }

    [Fact]
    public async Task PlacingFromALinkAnswersWithTheNewElement()
    {
        var diagram = CreateDiagram();
        var connected = new List<DiagramConnectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Connected, connected.Add));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("process", new DiagramRect(900, 400, 120, 60), null, new DiagramLinkEnd("p3", "out"), "arrow", cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        Assert.Equal(Assert.Single(connected).PlacedElement!.Id, result.ElementId);
    }

    [Fact]
    public async Task SelectedGroupsKeepWhatMovesWithThemDrawn()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 400, 300));

        Assert.Empty(cut.FindAll("g[data-id='far']"));
        Assert.Empty(cut.FindAll("g[data-id='m']"));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["vpc", "o"]));

        Assert.Single(cut.FindAll("g[data-id='far']"));
        Assert.Single(cut.FindAll("g[data-id='m']"));
        Assert.Single(cut.FindAll("g[data-id='o']"));
    }

    [Fact]
    public void PortsAndGroupsCarryWhatStylesNeed()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        var input = cut.Find("g[data-id='p1'] circle[data-port='in']");
        var output = cut.Find("g[data-id='p1'] circle[data-port='out']");

        Assert.Equal(("in", "data"), (input.GetAttribute("data-direction"), input.GetAttribute("data-kind")));
        Assert.Equal("out", output.GetAttribute("data-direction"));
        Assert.False(output.HasAttribute("data-kind"));
        Assert.Contains("mussel-diagram-fill-hit", cut.Find("g[data-id='vpc']").ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void PortsCarryWhenTheyAreShown()
    {
        var schema = new DiagramSchema
        {
            NodeTypes =
            [
                new DiagramNodeType
                {
                    Name = "event",
                    Ports =
                    [
                        new DiagramPortDefinition { Id = "always", Side = DiagramSide.Top },
                        new DiagramPortDefinition { Id = "connecting", Side = DiagramSide.Right, Visibility = DiagramPortVisibility.WhileConnecting },
                        new DiagramPortDefinition { Id = "hover", Side = DiagramSide.Bottom, Visibility = DiagramPortVisibility.Hover }
                    ]
                }
            ]
        };
        var diagram = new Diagram(schema);
        diagram.Add(new DiagramNode { Id = "e", Type = "event", Bounds = new DiagramRect(0, 0, 40, 40) });

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var table = ScriptJson.ToElement(ScriptTables.Build(diagram.Snapshot.Version, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index)));
        var ports = table.GetProperty("boxes")[0].GetProperty("ports").EnumerateArray().ToDictionary(static x => x.GetProperty("id").GetString()!);
        (bool Hidden, bool Hover) Marks(string id)
        {
            var port = cut.Find($"g[data-id='e'] circle[data-port='{id}']");
            return (port.HasAttribute("data-hidden"), port.HasAttribute("data-hover"));
        }

        (bool Hidden, bool Hover) Script(string id) => (ports[id].GetProperty("hidden").GetBoolean(), ports[id].GetProperty("hover").GetBoolean());

        Assert.Equal((false, false), Marks("always"));
        Assert.Equal((true, false), Marks("connecting"));
        Assert.Equal((false, true), Marks("hover"));
        Assert.Equal((false, false), Script("always"));
        Assert.Equal((true, false), Script("connecting"));
        Assert.Equal((false, true), Script("hover"));
    }

    [Fact]
    public async Task SharedItemsAreNotSelected()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["settings", "p1"]));
        Assert.Equal(["p1"], cut.Instance.SelectedIds);

        await cut.InvokeAsync(() => cut.Instance.OnSelectionChangedAsync(["p2", "settings"]));
        Assert.Equal(["p2"], cut.Instance.SelectedIds);
    }

    [Fact]
    public async Task GroupsOfUnregisteredTypesTakeNoChildren()
    {
        var diagram = new Diagram(Schema);
        diagram.LoadJson("""
            {
              "format": "mussel-diagram",
              "version": 1,
              "groups": [{ "id": "x", "type": "gone", "x": 0, "y": 0, "width": 400, "height": 300 }],
              "nodes": [{ "id": "a", "type": "server", "x": 500, "y": 0, "width": 80, "height": 40 }]
            }
            """);
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.CommitRejected, rejected.Add));

        var moved = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(-400, 100), true, "x", null, cut.Instance.ScriptVersion, 0));
        var dropped = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("server", new DiagramRect(20, 20, 80, 40), "x", null, null, cut.Instance.ScriptVersion, moved.Rejections));

        Assert.False(moved.Accepted);
        Assert.False(dropped.Accepted);
        Assert.All(rejected, static x => Assert.Equal(DiagramReasonKind.Nesting, x.Reason.Kind));
        Assert.Null(((DiagramBox)diagram.Find("a")!).ParentId);
    }

    [Fact]
    public async Task UndoAndRedoSelectWhatTheStepChanged()
    {
        var diagram = CreateDiagram();
        diagram.ClearHistory();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["p1"], new DiagramPoint(10, 0), false, null, null, cut.Instance.ScriptVersion, 0));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["p3"]));

        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Undo));
        Assert.Equal(["p1"], cut.Instance.SelectedIds);

        await cut.InvokeAsync(cut.Instance.ClearSelectionAsync);
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Redo));
        Assert.Equal(["p1"], cut.Instance.SelectedIds);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["p2"]));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Delete));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Undo));
        Assert.Equal(["p2"], cut.Instance.SelectedIds);
        Assert.True(diagram.Snapshot.Contains("l"));
    }

    [Fact]
    public async Task ViewsOfOneDiagramCommitOneAtATime()
    {
        var diagram = CreateDiagram();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var first = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moving, _ => release.Task)
            .Add(p => p.Moved, _ => order.Add("first")));
        var second = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moved, _ => order.Add("second")));

        var waiting = first.InvokeAsync(() => first.Instance.CommitMoveAsync(["p1"], new DiagramPoint(10, 0), false, null, null, first.Instance.ScriptVersion, 0));
        var queued = second.InvokeAsync(() => second.Instance.CommitMoveAsync(["p3"], new DiagramPoint(10, 0), false, null, null, second.Instance.ScriptVersion, 0));

        Assert.False(queued.IsCompleted);
        release.SetResult();

        Assert.True((await waiting.ConfigureAwait(true)).Accepted);
        Assert.True((await queued.ConfigureAwait(true)).Accepted);
        Assert.Equal(["first", "second"], order);
    }

    [Fact]
    public async Task ACommitThatWaitsWhileItsViewIsDisposedWritesNothing()
    {
        var diagram = CreateDiagram();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moving, _ => release.Task));
        var second = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var bounds = ((DiagramBox)diagram.Find("p3")!).Bounds;

        var waiting = first.InvokeAsync(() => first.Instance.CommitMoveAsync(["p1"], new DiagramPoint(10, 0), false, null, null, first.Instance.ScriptVersion, 0));
        var queued = second.InvokeAsync(() => second.Instance.CommitMoveAsync(["p3"], new DiagramPoint(10, 0), false, null, null, second.Instance.ScriptVersion, 0));
        await second.InvokeAsync(() => second.Instance.DisposeAsync().AsTask());
        release.SetResult();

        Assert.True((await waiting.ConfigureAwait(true)).Accepted);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
        Assert.Equal(bounds, ((DiagramBox)diagram.Find("p3")!).Bounds);
    }

    [Fact]
    public async Task ACommandThatWaitsWhileItsViewIsDisposedDoesNothing()
    {
        var diagram = CreateDiagram();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moving, _ => release.Task));
        var second = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await second.InvokeAsync(() => second.Instance.SelectAsync(["p3"]));

        var waiting = first.InvokeAsync(() => first.Instance.CommitMoveAsync(["p1"], new DiagramPoint(10, 0), false, null, null, first.Instance.ScriptVersion, 0));
        var queued = second.InvokeAsync(() => second.Instance.Commands.ExecuteAsync(DiagramCommands.Delete));
        await second.InvokeAsync(() => second.Instance.DisposeAsync().AsTask());
        release.SetResult();
        await waiting.ConfigureAwait(true);
        await queued.ConfigureAwait(true);

        Assert.True(diagram.Snapshot.Contains("p3"));
    }

    [Fact]
    public async Task AnUndoThatWaitsWhileItsViewIsDisposedDoesNothing()
    {
        var diagram = CreateDiagram();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moving, _ => release.Task));
        var second = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var waiting = first.InvokeAsync(() => first.Instance.CommitMoveAsync(["p1"], new DiagramPoint(10, 0), false, null, null, first.Instance.ScriptVersion, 0));
        var queued = second.InvokeAsync(() => second.Instance.Commands.ExecuteAsync(DiagramCommands.Undo));
        await second.InvokeAsync(() => second.Instance.DisposeAsync().AsTask());
        release.SetResult();
        await waiting.ConfigureAwait(true);
        await queued.ConfigureAwait(true);

        Assert.Equal(new DiagramRect(10, 400, 120, 60), ((DiagramBox)diagram.Find("p1")!).Bounds);
    }

    [Fact]
    public async Task CommitsActOnTheSelectionTheUserSaw()
    {
        var diagram = CreateDiagram();
        IReadOnlyList<string>? seen = null;
        var views = new List<MusselDiagramView>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moving, _ => seen = views[0].SelectedIds));
        views.Add(cut.Instance);

        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).CommitMoveAsync(["p1"], 10, 0, false, null, null, cut.Instance.ScriptVersion, 0, ["p1", "p2", "settings"], 1, null, 0, null));

        Assert.Equal(["p1", "p2"], seen);
        Assert.Equal(["p1", "p2"], cut.Instance.SelectedIds);
    }

    [Fact]
    public void ElementIconsDrawOnlyImageUrls()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "bad", Type = "server", Bounds = new DiagramRect(0, 0, 48, 48), Icon = "javascript:alert(1)/x" });
        diagram.Add(new DiagramNode { Id = "good", Type = "server", Bounds = new DiagramRect(100, 0, 48, 48), Icon = "images/server.png" });

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Empty(cut.FindAll("g[data-id='bad'] image"));
        Assert.Equal("images/server.png", cut.Find("g[data-id='good'] image").GetAttribute("href"));
    }

    [Fact]
    public void TheHitWidthOfLinksGoesToTheScript()
    {
        Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(static p => p.LinkHitWidth, 16));

        var options = (JsonElement)module.Invocations["attach"][0].Arguments[2]!;
        Assert.Equal(16, options.GetProperty("linkHitWidth").GetDouble());
    }

    [Theory]
    [InlineData(100, 50, true)]
    [InlineData(0, 50, false)]
    [InlineData(100, Double.PositiveInfinity, false)]
    public void AValidPageSizeGoesToTheScript(double width, double height, bool sent)
    {
        Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(static p => p.PageSize, new DiagramSize(width, height)));

        var options = (JsonElement)module.Invocations["attach"][0].Arguments[2]!;
        Assert.Equal(sent, options.TryGetProperty("pageSize", out var page));
        if (sent)
        {
            Assert.Equal((width, height), (page.GetProperty("width").GetDouble(), page.GetProperty("height").GetDouble()));
        }
    }

    [Fact]
    public void TheGridSizeOfTheSchemaGoesToTheScript()
    {
        var diagram = CreateDiagram();
        diagram.Schema = diagram.Schema with { GridSize = 20 };

        Render<MusselDiagramView>(parameters => parameters.Add(p => p.Diagram, diagram));

        var options = (JsonElement)module.Invocations["attach"][0].Arguments[2]!;
        Assert.Equal(20, options.GetProperty("gridSize").GetDouble());
    }

    [Fact]
    public void TheMajorGridLinesGoToTheScript()
    {
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.GridMajorInterval, 5).Add(static p => p.GridMajorLineWidth, 2.5));

        var defaults = (JsonElement)module.Invocations["attach"][0].Arguments[2]!;
        var options = (JsonElement)module.Invocations["attach"][1].Arguments[2]!;
        Assert.Equal((4, 1d), (defaults.GetProperty("gridMajorInterval").GetInt32(), defaults.GetProperty("gridMajorLineWidth").GetDouble()));
        Assert.Equal((5, 2.5), (options.GetProperty("gridMajorInterval").GetInt32(), options.GetProperty("gridMajorLineWidth").GetDouble()));
    }

    [Fact]
    public void TheToolGoesToTheScript()
    {
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.Tool, DiagramTool.Pan));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.Tool, DiagramTool.Connect));

        var tools = module.Invocations["attach"].Select(static x => ((JsonElement)x.Arguments[2]!).GetProperty("tool").GetString()).ToList();
        Assert.Equal(["select", "pan", "connect"], tools);
    }

    [Fact]
    public void ThePanBoundsGoToTheScript()
    {
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.PanBounds, new DiagramRect(-10, 20, 300, 200)));

        var defaults = (JsonElement)module.Invocations["attach"][0].Arguments[2]!;
        var bounds = ((JsonElement)module.Invocations["attach"][1].Arguments[2]!).GetProperty("panBounds");
        Assert.False(defaults.TryGetProperty("panBounds", out _));
        Assert.Equal((-10d, 20d, 300d, 200d), (bounds.GetProperty("x").GetDouble(), bounds.GetProperty("y").GetDouble(), bounds.GetProperty("width").GetDouble(), bounds.GetProperty("height").GetDouble()));
    }

    [Theory]
    [InlineData(0d, 0d, 0d, 200d)]
    [InlineData(0d, 0d, 300d, 0d)]
    [InlineData(Double.NaN, 0d, 300d, 200d)]
    [InlineData(0d, Double.NaN, 300d, 200d)]
    [InlineData(0d, 0d, Double.PositiveInfinity, 200d)]
    [InlineData(0d, 0d, 300d, Double.PositiveInfinity)]
    public void PanBoundsWithoutAFiniteAreaDoNotGoToTheScript(double x, double y, double width, double height)
    {
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.PanBounds, new DiagramRect(x, y, width, height)));

        Assert.False(((JsonElement)module.Invocations["attach"][0].Arguments[2]!).TryGetProperty("panBounds", out _));
    }

    [Fact]
    public void TheDetailZoomGoesToTheScript()
    {
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.DetailZoom, 0.5));

        var defaults = (JsonElement)module.Invocations["attach"][0].Arguments[2]!;
        var options = (JsonElement)module.Invocations["attach"][1].Arguments[2]!;
        Assert.Equal((0d, 0.5), (defaults.GetProperty("detailZoom").GetDouble(), options.GetProperty("detailZoom").GetDouble()));
    }

    [Fact]
    public void ThePaletteDrawsTheShapeOfEachType()
    {
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        var start = palette.Find(".mussel-diagram-palette-item[data-mussel-type='start'] .mussel-diagram-palette-shape");
        var server = palette.Find(".mussel-diagram-palette-item[data-mussel-type='server'] .mussel-diagram-palette-shape");

        Assert.Equal(("ellipse", "--mussel-diagram-shape-fill: #fde68a;"), (start.LocalName, start.GetAttribute("style")));
        Assert.Equal("rect", server.LocalName);
        Assert.False(server.HasAttribute("style"));
    }

    [Fact]
    public void ThePaletteKeepsTheProportionsOfTheDefaultSize()
    {
        var schema = new DiagramSchema
        {
            NodeTypes =
            [
                new DiagramNodeType { Name = "circle", Size = new DiagramSize(34.56, 34.56), Look = new DiagramLook { Shape = DiagramShape.Ellipse } },
                new DiagramNodeType { Name = "wide", Size = new DiagramSize(140, 60) },
                new DiagramNodeType { Name = "round", Size = new DiagramSize(120, 60), Look = new DiagramLook { CornerRadius = 10 } },
                new DiagramNodeType { Name = "pill", Size = new DiagramSize(120, 60), Look = new DiagramLook { CornerRadius = 100 } },
                new DiagramNodeType { Name = "bar", Size = new DiagramSize(800, 8) },
                new DiagramNodeType { Name = "tall", Size = new DiagramSize(40, 120), Look = new DiagramLook { Shape = DiagramShape.Diamond } },
                new DiagramNodeType { Name = "path", Size = new DiagramSize(120, 80), Look = new DiagramLook { Shape = DiagramShape.Path, Path = "M0,0L1,0L1,1Z" } }
            ]
        };
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, new Diagram(schema)));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        var circle = palette.Find(PaletteShape("circle"));
        var wide = palette.Find(PaletteShape("wide"));
        var bar = palette.Find(PaletteShape("bar"));
        Assert.Equal(("12", "12", "6", "6"), (circle.GetAttribute("cx"), circle.GetAttribute("cy"), circle.GetAttribute("rx"), circle.GetAttribute("ry")));
        Assert.Equal(("3", "8.14", "18", "7.71"), (wide.GetAttribute("x"), wide.GetAttribute("y"), wide.GetAttribute("width"), wide.GetAttribute("height")));
        Assert.Equal(("3", "11", "18", "2"), (bar.GetAttribute("x"), bar.GetAttribute("y"), bar.GetAttribute("width"), bar.GetAttribute("height")));
        Assert.Equal((null, "1.5", "4.5"), (wide.GetAttribute("rx"), palette.Find(PaletteShape("round")).GetAttribute("rx"), palette.Find(PaletteShape("pill")).GetAttribute("rx")));
        Assert.Equal("12,6 14,12 12,18 10,12", palette.Find(PaletteShape("tall")).GetAttribute("points"));
        Assert.Equal("translate(3 6) scale(18 12)", palette.Find(PaletteShape("path")).GetAttribute("transform"));
    }

    [Fact]
    public void TheScriptGetsTheEdgesOfAPathWithItsType()
    {
        var schema = new DiagramSchema
        {
            NodeTypes =
            [
                new DiagramNodeType { Name = "plain" },
                new DiagramNodeType { Name = "triangle", Look = new DiagramLook { Shape = DiagramShape.Path, Path = "M0.5,0L1,1H0Z" } },
                new DiagramNodeType { Name = "empty", Look = new DiagramLook { Shape = DiagramShape.Path } }
            ],
            GroupTypes = [new DiagramGroupType { Name = "frame", Collapsible = true, Look = new DiagramLook { Shape = DiagramShape.Path, Path = "M0,0H1V1Z" } }]
        };
        var diagram = new Diagram(schema);
        diagram.Add(new DiagramNode { Id = "t", Type = "triangle", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "open", Type = "frame", Bounds = new DiagramRect(200, 0, 200, 200) });
        diagram.Add(new DiagramGroup { Id = "folded", Type = "frame", Bounds = new DiagramRect(500, 0, 200, 200), Collapsed = true });

        var types = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(diagram.Index, "edges", true), MusselDiagramOptions.Default)).GetProperty("types");
        var boxes = ScriptJson.ToElement(ScriptTables.Build(0, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index))).GetProperty("boxes");

        Assert.Equal([("plain", null), ("triangle", "[0.5,0,1,1,1,1,0,1,0,1,0.5,0]"), ("empty", null), ("frame", "[0,0,1,0,1,0,1,1,1,1,0,0]")], Values(types, "name", "edges"));
        Assert.Equal([("plain", null), ("triangle", "\"path\""), ("empty", "\"path\""), ("frame", "\"path\"")], Values(types, "name", "outline"));
        Assert.Equal([("plain", "\"rectangle\""), ("triangle", "\"path\""), ("empty", "\"path\""), ("frame", "\"path\"")], Values(types, "name", "shape"));
        Assert.Equal([("folded", null), ("open", "\"path\""), ("t", "\"path\"")], Values(boxes, "id", "outline").Order());
        Assert.DoesNotContain(Values(boxes, "id", "edges"), static x => x.Value is not null);

        static IEnumerable<(string? Name, string? Value)> Values(JsonElement list, string name, string property) =>
            list.EnumerateArray().Select(x => (x.GetProperty(name).GetString(), x.TryGetProperty(property, out var value) ? value.GetRawText() : null));
    }

    private static string PaletteShape(string type) => $".mussel-diagram-palette-item[data-mussel-type='{type}'] .mussel-diagram-palette-shape";

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 4000, 300) });
        diagram.Add(new DiagramNode { Id = "far", Type = "server", Bounds = new DiagramRect(3500, 100, 80, 40), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "m", Type = "server", Bounds = new DiagramRect(5000, 0, 80, 40) });
        diagram.Add(new DiagramGroup { Id = "o", Type = "team", Kind = DiagramGroupKind.Overlay, MemberIds = ["m"] });
        diagram.Add(new DiagramNode { Id = "p1", Type = "process", Bounds = new DiagramRect(0, 400, 120, 60) });
        diagram.Add(new DiagramNode { Id = "p2", Type = "process", Bounds = new DiagramRect(300, 400, 120, 60) });
        diagram.Add(new DiagramNode { Id = "p3", Type = "process", Bounds = new DiagramRect(600, 400, 120, 60) });
        diagram.Add(new DiagramSharedItem { Id = "settings", Type = "config" });
        diagram.Connect(new DiagramLink { Id = "l", Type = "arrow", Source = new DiagramLinkEnd("p1", "out"), Target = new DiagramLinkEnd("p2", "in") });
        return diagram;
    }
}
