namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text.Json;

using MusselDiagram.Internal;

public sealed class CollapsedGroupViewTests : BunitContext
{
    private static readonly DiagramGroupType Rich = new()
    {
        Name = "rich",
        Collapsible = true,
        Padding = new DiagramThickness(20, 50, 20, 20),
        Slots =
        [
            new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.BottomRight },
            new DiagramLabelSlot { Name = "note", Placement = DiagramLabelPlacement.Bottom },
            new DiagramLabelSlot { Name = "owner", Placement = DiagramLabelPlacement.TopRight, Width = 1000 },
            new DiagramLabelSlot { Name = "top", Placement = DiagramLabelPlacement.Top },
            new DiagramLabelSlot { Name = "header", Placement = DiagramLabelPlacement.Header },
            new DiagramLabelSlot { Name = "below", Placement = DiagramLabelPlacement.Below, Width = 1000 }
        ]
    };

    private static readonly DiagramSchema Schema = new()
    {
        GridSize = 0,
        NodeTypes =
        [
            new DiagramNodeType { Name = "server" },
            new DiagramNodeType { Name = "central", TreeArrangement = new DiagramMindMapLayout() },
            new DiagramNodeType { Name = "sealed", Permissions = DiagramPermissions.All & ~DiagramPermissions.Connect }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc", Collapsible = true, Look = new DiagramLook { Shape = DiagramShape.Ellipse } },
            new DiagramGroupType { Name = "filled", Collapsible = true, FillHitTest = true },
            new DiagramGroupType { Name = "subnet" },
            new DiagramGroupType { Name = "scaling", Kind = DiagramGroupKind.Overlay, Collapsible = true },
            Rich,
            Rich with { Name = "fixed", Collapsible = false },
            new DiagramGroupType { Name = "ending", Collapsible = true, Header = new DiagramGroupHeader { NameAlignment = DiagramTextAlignment.End } },
            new DiagramGroupType { Name = "side", Collapsible = true, Slots = [new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.Right }] }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "branch", Tree = true }]
    };

    private readonly BunitJSModuleInterop module;

    public CollapsedGroupViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public async Task TheButtonInTheHeaderFoldsTheGroupIntoItsHeader()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram);
        var bridge = new DiagramScriptBridge(cut.Instance);

        Assert.Equal("ellipse", Group(cut, "g").QuerySelector(".mussel-diagram-shape")!.TagName);
        Assert.Equal((null, null, "translate(386,20)"), ButtonOf(cut, "g"));
        Assert.NotNull(Group(cut, "g").QuerySelector(".mussel-diagram-collapse > path"));
        Assert.Equal(("400", "40"), SizeOf(Group(cut, "g").QuerySelector(".mussel-diagram-group-hit")!));
        Assert.DoesNotContain("mussel-diagram-fill-hit", Group(cut, "g").ClassList);

        await cut.InvokeAsync(() => bridge.ToggleCollapseAsync("g", cut.Instance.ScriptVersion));

        Assert.Equal("translate(0,0)", Group(cut, "g").GetAttribute("transform"));
        Assert.Equal(("400", "40"), SizeOf(Group(cut, "g").QuerySelector("rect.mussel-diagram-shape")!));
        Assert.Equal((null, string.Empty, "translate(386,20)"), ButtonOf(cut, "g"));
        Assert.Equal("3", Group(cut, "g").QuerySelector(".mussel-diagram-collapse")!.TextContent);
        Assert.Null(Group(cut, "g").QuerySelector(".mussel-diagram-group-hit"));
        Assert.Contains("mussel-diagram-fill-hit", Group(cut, "g").ClassList);
        Assert.Empty(cut.FindAll("[data-id='k'], [data-id='n'], [data-id='m'], [data-id='nm']"));
        Assert.Equal("M600,20L410,20", cut.Find("[data-id='on'] .mussel-diagram-link-line").GetAttribute("d"));

        await cut.InvokeAsync(() => bridge.ToggleCollapseAsync("g", cut.Instance.ScriptVersion));

        Assert.Equal((null, null, "translate(386,20)"), ButtonOf(cut, "g"));
        Assert.NotEmpty(cut.FindAll("[data-id='nm']"));
    }

    [Fact]
    public void OnlyGroupsThatFoldHaveTheButton()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "filled", Type = "filled", Bounds = new DiagramRect(0, 900, 200, 100) });
        diagram.Add(new DiagramGroup { Id = "empty", Type = "vpc", Bounds = new DiagramRect(0, 1100, 200, 10), Collapsed = true });
        diagram.Add(new DiagramGroup { Id = "missing", Type = "missing", Bounds = new DiagramRect(0, 1200, 200, 100), Collapsed = true });
        diagram.Replace(Box(diagram, "s") with { Collapsed = true });
        var cut = RenderView(diagram);

        Assert.Equal(["empty", "filled", "g", "k", "r"], cut.FindAll(".mussel-diagram-collapse").Select(static x => x.ParentElement!.GetAttribute("data-id")).Order(StringComparer.Ordinal));
        Assert.Equal(["g", "k", "r"], cut.FindAll(".mussel-diagram-group-hit").Select(static x => x.ParentElement!.GetAttribute("data-id")).Order(StringComparer.Ordinal));
        Assert.Equal((null, string.Empty, "translate(186,5)"), ButtonOf(cut, "empty"));
        Assert.Equal("0", Group(cut, "empty").QuerySelector(".mussel-diagram-collapse")!.TextContent);
        Assert.Equal("100", SizeOf(Group(cut, "s").QuerySelector(".mussel-diagram-shape")!).Height);
    }

    [Fact]
    public async Task TheScriptKnowsTheTreesWhoseRootsAreInAFoldedGroup()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
        var diagram = CreateNested();
        diagram.Replace(Box(diagram, "root") with { ParentId = "inner", Type = "central" });
        Assert.False(Table(diagram)["leaf"].TryGetProperty("treeFlow", out _));
        Fold(diagram, "inner");
        Assert.Equal(["mindmap", "mindmap"], FlowsOf("topic", "leaf"));
        var cut = RenderView(diagram);
        var sent = controller.Invocations["setTable"].Count;

        await cut.InvokeAsync(() => diagram.Replace(Box(diagram, "root") with { Type = "server" }));

        Assert.Equal(sent + 1, controller.Invocations["setTable"].Count);
        Assert.False(Table(diagram)["leaf"].TryGetProperty("treeFlow", out _));

        IEnumerable<string?> FlowsOf(params string[] ids) => ids.Select(x => Table(diagram)[x].GetProperty("treeFlow").GetString());
    }

    [Fact]
    public async Task ALinkThatStartsCountingAsATreeLinkIsSentAgain()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
        var diagram = CreateNested();
        diagram.Connect(new DiagramLink { Id = "leaf-root", Type = "branch", Source = new DiagramLinkEnd("leaf"), Target = new DiagramLinkEnd("root") });
        Assert.Equal([true, true, false], TreeLinks());
        var cut = RenderView(diagram);
        var sent = controller.Invocations["setTable"].Count;

        await cut.InvokeAsync(() => diagram.Delete(["root-topic"]));

        Assert.Equal(sent + 1, controller.Invocations["setTable"].Count);
        Assert.Equal([true, true], TreeLinks());

        IEnumerable<bool> TreeLinks() => diagram.Snapshot.Links.Select(x => Table(diagram)[x.Id].TryGetProperty("tree", out _));
    }

    [Fact]
    public async Task AReadOnlyViewShowsTheHeaderWithoutTheButton()
    {
        var diagram = CreateDiagram();
        Fold(diagram, "g");
        var cut = RenderView(diagram, static parameters => parameters.Add(static p => p.ReadOnly, true));

        Assert.Equal(("400", "40"), SizeOf(Group(cut, "g").QuerySelector(".mussel-diagram-shape")!));
        Assert.Empty(cut.FindAll(".mussel-diagram-collapse, .mussel-diagram-group-hit"));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["g"]));
        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).ToggleCollapseAsync("g", cut.Instance.ScriptVersion));

        Assert.True(Box(diagram, "g").Collapsed);
        foreach (var name in new[] { DiagramCommands.ToggleCollapse, DiagramCommands.ExpandAll, DiagramCommands.CollapseAll })
        {
            Assert.False(cut.Instance.Commands[name].IsEnabled);
        }
    }

    [Fact]
    public void AFoldedGroupKeepsItsNameTheLabelsOfTheHeaderAndTheOnesOutside()
    {
        var diagram = CreateDiagram();
        var texts = ImmutableDictionary<string, string>.Empty.Add("note", "n").Add("owner", "o").Add("top", "t").Add("header", "h").Add("below", "b");
        diagram.Replace(Box(diagram, "r") with { Label = "name", Texts = texts });
        diagram.Add(new DiagramGroup { Id = "fixed", Type = "fixed", Bounds = new DiagramRect(800, 0, 400, 200), Label = "name", Texts = texts, Collapsed = true });
        var cut = RenderView(diagram);

        Assert.Equal(
            ["label 394 194 388", "note 200 194 388", "owner 372 6 366", "top 200 6 344", "header 6 6 366", "below 200 204 1000"],
            LabelsOf(cut, "r"));
        Assert.Equal(
            ["label 394 194 388", "note 200 194 388", "owner 394 6 1000", "top 200 6 388", "header 6 6 388", "below 200 204 1000"],
            LabelsOf(cut, "fixed"));

        Fold(diagram, "r");
        cut.Render();

        Assert.Equal(
            ["label 372 44 366", "owner 372 6 366", "top 200 6 344", "header 6 6 366", "below 200 54 1000"],
            LabelsOf(cut, "r"));
    }

    [Fact]
    public void NamesAtTheEndOfTheHeaderLeaveRoomForTheButton()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "ending", Type = "ending", Bounds = new DiagramRect(0, 0, 400, 200), Label = "name" });
        diagram.Add(new DiagramGroup { Id = "side", Type = "side", Bounds = new DiagramRect(0, 300, 400, 200), Label = "name" });
        var cut = RenderView(diagram);

        Assert.Equal(["label 372 6 366"], LabelsOf(cut, "ending"));
        Assert.Equal(["label 394 100 388"], LabelsOf(cut, "side"));

        Fold(diagram, "ending");
        Fold(diagram, "side");
        cut.Render();

        Assert.Equal(["label 372 6 366"], LabelsOf(cut, "ending"));
        Assert.Equal(["label 372 20 366"], LabelsOf(cut, "side"));
    }

    [Fact]
    public async Task EditingTheTextOfAFoldedGroupTakesALabelThatIsShown()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
        var diagram = new Diagram(Schema with
        {
            GroupTypes =
            [
                new DiagramGroupType
                {
                    Name = "vpc",
                    Collapsible = true,
                    Slots = [new DiagramLabelSlot { Name = "label", Editable = false }, new DiagramLabelSlot { Name = "note" }, new DiagramLabelSlot { Name = "owner", Placement = DiagramLabelPlacement.Top }]
                }
            ]
        });
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 300) });
        var cut = RenderView(diagram);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["g"]));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.EditText));
        await cut.InvokeAsync(() => Fold(diagram, "g"));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.EditText));

        await cut.WaitForAssertionAsync(() => Assert.Equal(["note", "owner"], controller.Invocations["editText"].Select(static x => x.Arguments[1])));
    }

    [Fact]
    public void TheScriptGetsTheHeaderAndTheEndsThatLeadToIt()
    {
        var diagram = CreateDiagram();
        var open = Table(diagram);

        Assert.Equal((300, true), (open["g"].GetProperty("h").GetDouble(), open["g"].GetProperty("resizable").GetBoolean()));
        Assert.False(open["g"].TryGetProperty("folded", out _));
        Assert.Equal("ellipse", open["g"].GetProperty("outline").GetString());
        Assert.Equal("""["n","m","o"]""", open["w"].GetProperty("members").GetRawText());
        Assert.False(open["w"].TryGetProperty("bands", out _));
        Assert.False(open["on"].TryGetProperty("targetBand", out _));

        Fold(diagram, "g");
        var folded = Table(diagram);

        Assert.Equal(["g", "o", "on", "oq", "q", "r", "s", "w"], folded.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((40, false, true), (folded["g"].GetProperty("h").GetDouble(), folded["g"].GetProperty("resizable").GetBoolean(), folded["g"].GetProperty("folded").GetBoolean()));
        Assert.False(folded["g"].TryGetProperty("outline", out _));
        Assert.Equal(("""["o"]""", """["g"]"""), (folded["w"].GetProperty("members").GetRawText(), folded["w"].GetProperty("bands").GetRawText()));
        Assert.Equal(("o", "n", "g"), (folded["on"].GetProperty("source").GetString(), folded["on"].GetProperty("target").GetString(), folded["on"].GetProperty("targetBand").GetString()));
        Assert.False(folded["on"].TryGetProperty("sourceBand", out _));
        Assert.False(folded["oq"].TryGetProperty("targetBand", out _));
    }

    [Fact]
    public void ALinkWhoseHiddenEndDoesNotConnectCannotBeReconnected()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "x", Type = "sealed", Bounds = new DiagramRect(40, 200, 100, 50), ParentId = "g" });
        diagram.Connect(new DiagramLink { Id = "xo", Type = "arrow", Source = new DiagramLinkEnd("x"), Target = new DiagramLinkEnd("o") });
        diagram.Connect(new DiagramLink { Id = "ox", Type = "arrow", Source = new DiagramLinkEnd("o"), Target = new DiagramLinkEnd("x") });
        string[] links = ["on", "xo", "ox"];

        Assert.Equal([true, true, true], Connectable());
        Fold(diagram, "g");

        Assert.Equal([true, false, false], Connectable());

        IEnumerable<bool> Connectable()
        {
            var table = Table(diagram);
            return links.Select(x => table[x].GetProperty("connectable").GetBoolean());
        }
    }

    [Fact]
    public async Task FoldingSendsTheWholeTableAndLaterChangesLeaveOutWhatIsHidden()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
        var diagram = CreateDiagram();
        var cut = RenderView(diagram);

        await cut.InvokeAsync(() => diagram.Move(["q"], new DiagramPoint(10, 0)));
        var open = controller.Invocations["setTable"].Count;
        await cut.InvokeAsync(() => Fold(diagram, "g"));
        var folded = controller.Invocations["setTable"].Count;
        await cut.InvokeAsync(() =>
        {
            using (diagram.BeginUpdate())
            {
                diagram.Move(["n", "q"], new DiagramPoint(10, 0));
                diagram.Replace((DiagramLink)diagram.Find("nm")! with { Locked = true });
                diagram.Replace((DiagramLink)diagram.Find("oq")! with { Locked = true });
            }
        });

        Assert.Equal((open + 1, open + 1), (folded, controller.Invocations["setTable"].Count));
        var changes = (JsonElement)controller.Invocations["applyChanges"][^1].Arguments[0]!;
        Assert.Equal(["q"], changes.GetProperty("boxes").EnumerateArray().Select(static x => x.GetProperty("id").GetString()));
        Assert.Equal(["oq"], changes.GetProperty("links").EnumerateArray().Select(static x => x.GetProperty("id").GetString()));
    }

    [Fact]
    public async Task OnlyAShownButtonFolds()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram);
        var bridge = new DiagramScriptBridge(cut.Instance);

        foreach (var id in new[] { "g", "k", "s", "n", "missing" })
        {
            await cut.InvokeAsync(() => bridge.ToggleCollapseAsync(id, cut.Instance.ScriptVersion));
        }

        Assert.Equal(["g"], diagram.Snapshot.Groups.Cast<DiagramBox>().Concat(diagram.Snapshot.Nodes).Where(static x => x.Collapsed).Select(static x => x.Id));
    }

    [Fact]
    public async Task TheArrowKeysGoByTheHeader()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 300) });
        diagram.Add(new DiagramNode { Id = "n", Type = "server", Bounds = new DiagramRect(100, 150, 100, 50), ParentId = "g" });
        diagram.Add(new DiagramNode { Id = "o", Type = "server", Bounds = new DiagramRect(600, -180, 100, 400) });
        diagram.Add(new DiagramNode { Id = "p", Type = "server", Bounds = new DiagramRect(400, 50, 50, 20) });
        foreach (var (source, target) in new[] { ("g", "o"), ("o", "g"), ("o", "n") })
        {
            diagram.Connect(new DiagramLink { Id = source + target, Type = "arrow", Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) });
        }

        Fold(diagram, "g");
        var cut = RenderView(diagram);
        var ahead = new List<bool>();
        foreach (var (id, name) in new[] { ("g", DiagramCommands.SelectDown), ("go", DiagramCommands.SelectDown), ("og", DiagramCommands.SelectDown), ("on", DiagramCommands.SelectDown), ("p", DiagramCommands.SelectUp) })
        {
            await cut.InvokeAsync(() => cut.Instance.SelectAsync([id]));
            ahead.Add(cut.Instance.Commands[name].IsEnabled);
        }

        Assert.Equal([true, true, true, true, true], ahead);
    }

    [Fact]
    public async Task TheCommandsFoldTheSelectedGroups()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram);
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["s", "o"]));
        Assert.False(commands[DiagramCommands.ToggleCollapse].IsEnabled);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["g", "n", "r", "s"]));
        Assert.Equal((true, false), (commands[DiagramCommands.ToggleCollapse].IsEnabled, commands[DiagramCommands.ToggleCollapse].IsChecked));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ToggleCollapse));

        Assert.Equal((true, true, false), (Box(diagram, "g").Collapsed, Box(diagram, "r").Collapsed, Box(diagram, "s").Collapsed));
        Assert.Equal(["g", "r", "s"], cut.Instance.SelectedIds);
        Assert.True(commands[DiagramCommands.ToggleCollapse].IsChecked);

        await cut.InvokeAsync(diagram.Undo);
        Assert.Equal((false, false), (Box(diagram, "g").Collapsed, Box(diagram, "r").Collapsed));
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public async Task ExpandingAndCollapsingAllReachTheGroupsOnEveryLevel()
    {
        var diagram = CreateNested();
        var cut = RenderView(diagram);
        var commands = cut.Instance.Commands;

        Assert.False(commands[DiagramCommands.ExpandAll].IsEnabled);
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.CollapseAll));
        Assert.Equal("inner other outer topic", Folded());
        Assert.False(commands[DiagramCommands.CollapseAll].IsEnabled);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["outer"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ExpandAll));
        Assert.Equal("other", Folded());
        Assert.False(commands[DiagramCommands.ExpandAll].IsEnabled);

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.CollapseAll));
        Assert.Equal("inner other root topic", Folded());

        await cut.InvokeAsync(() => cut.Instance.SelectAsync([]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ExpandAll));
        Assert.Empty(Folded());

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["root"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.CollapseAll));
        Assert.Equal("topic", Folded());

        string Folded() => String.Join(' ', diagram.Snapshot.Groups.Cast<DiagramBox>().Concat(diagram.Snapshot.Nodes).Where(static x => x.Collapsed).Select(static x => x.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task NothingIsDroppedIntoAFoldedGroup()
    {
        var diagram = CreateDiagram();
        Fold(diagram, "g");
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = RenderView(diagram, parameters => parameters.Add(p => p.CommitRejected, rejected.Add));
        var view = cut.Instance;

        var results = new List<bool>();
        foreach (var parent in new[] { "g", "k", "r" })
        {
            var moved = await cut.InvokeAsync(() => view.CommitMoveAsync(["o"], new DiagramPoint(1, 0), true, parent, null, view.ScriptVersion, rejected.Count));
            var dropped = await cut.InvokeAsync(() => view.CommitDropAsync("server", new DiagramRect(100, 500, 100, 50), parent, null, null, view.ScriptVersion, rejected.Count));
            var placed = await cut.InvokeAsync(() => view.CommitPlaceAsync("server", new DiagramRect(250, 500, 100, 50), parent, new DiagramLinkEnd("o"), "arrow", view.ScriptVersion, rejected.Count));
            results.AddRange([moved.Accepted, dropped.Accepted, placed.Accepted]);
        }

        Assert.Equal([false, false, false, false, false, false, true, true, true], results);
        Assert.All(rejected, static x => Assert.Equal(DiagramReasonKind.Nesting, x.Reason.Kind));
        Assert.True(Box(diagram, "g").Collapsed);
    }

    [Fact]
    public async Task AResizeThatStartedBeforeTheGroupFoldedIsRejected()
    {
        var diagram = CreateDiagram();
        diagram.Connect(new DiagramLink { Id = "branch", Type = "branch", Source = new DiagramLinkEnd("o"), Target = new DiagramLinkEnd("q") });
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = RenderView(diagram, parameters => parameters.Add(p => p.CommitRejected, rejected.Add));
        var start = cut.Instance.ScriptVersion;
        await cut.InvokeAsync(() => Fold(diagram, "g"));
        await cut.InvokeAsync(() => Fold(diagram, "o"));

        var stale = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("g", new DiagramThickness(0, 0, 10, 10), start, 0));
        var folded = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("g", new DiagramThickness(0, 0, 10, 10), cut.Instance.ScriptVersion, 1));
        var node = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["o"], new DiagramPoint(0, 10), false, null, null, start, 2));

        Assert.Equal((false, false, true), (stale.Accepted, folded.Accepted, node.Accepted));
        Assert.Equal([DiagramReasonKind.Changed, DiagramReasonKind.Permission], rejected.Select(static x => x.Reason.Kind));
        Assert.Equal(new DiagramRect(0, 0, 400, 300), Box(diagram, "g").Bounds);
    }

    [Fact]
    public async Task ALabelCanBePlacedWhereHiddenNodesAre()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram);
        var position = new DiagramLinkLabelPosition(0.5, new DiagramPoint(-500, -50));

        var over = await cut.InvokeAsync(() => cut.Instance.CommitLabelMoveAsync("oq", ["label"], position, cut.Instance.ScriptVersion, 0));
        await cut.InvokeAsync(() => Fold(diagram, "g"));
        var free = await cut.InvokeAsync(() => cut.Instance.CommitLabelMoveAsync("oq", ["label"], position, cut.Instance.ScriptVersion, 1));

        Assert.Equal((false, true), (over.Accepted, free.Accepted));
    }

    [Fact]
    public async Task FitAllTheBadgesAndTheSelectionUseTheHeader()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 300) });
        diagram.Add(new DiagramNode { Id = "n", Type = "server", Bounds = new DiagramRect(100, 150, 100, 50), ParentId = "g" });
        Fold(diagram, "g");
        var cut = RenderView(diagram, static parameters => parameters
            .Add(static p => p.Overlays, new Dictionary<string, DiagramOverlay> { ["g"] = new() { Badges = [new DiagramBadge { Text = "1" }] }, ["n"] = new() { Badges = [new DiagramBadge { Text = "2" }] } })
            .AddChildContent<DiagramSelectionTemplate>(static template => template.Add(static p => p.ChildContent, static context => $"<i>{context.Bounds.Width} {context.Bounds.Height}</i>")));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["g"]));
        await cut.InvokeAsync(cut.Instance.ZoomToFitAsync);

        var badges = Assert.Single(cut.FindAll(".mussel-diagram-badge-set"));
        Assert.Equal(("g", "400", "40"), (badges.GetAttribute("data-for"), badges.GetAttribute("data-w"), badges.GetAttribute("data-h")));
        Assert.Equal("400 40", cut.Find(".mussel-diagram-selection-bar i").TextContent);
        var fit = (JsonElement)Assert.Single(controller.Invocations["fit"]).Arguments[0]!;
        Assert.Equal((400, 40), (fit.GetProperty("width").GetDouble(), fit.GetProperty("height").GetDouble()));
    }

    [Fact]
    public async Task AFoldedGroupIsDrawnWhenItsHeaderIsInSightOrItIsSelected()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 300) });
        var cut = RenderView(diagram);

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, -200, 400, 60));
        var open = Drawn();
        await cut.InvokeAsync(() => Fold(diagram, "g"));
        var folded = Drawn();
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["g"]));

        Assert.Equal((1, 0, 1), (open, folded, Drawn()));

        int Drawn() => cut.FindAll("g.mussel-diagram-group[data-id='g']").Count;
    }

    [Fact]
    public async Task TheNextIssueStaysWhereItIsWhenTheHeaderIsInSight()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 300) });
        Fold(diagram, "g");
        IReadOnlyList<DiagramIssue> issues = [new(DiagramIssueSeverity.Error, DiagramIssueKind.App, "text") { ElementIds = ["g"] }];
        var cut = RenderView(diagram, parameters => parameters.Add(p => p.Issues, issues));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 400, 100));

        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.NextIssue));
        var folded = controller.Invocations["centerOn"].Count;
        await cut.InvokeAsync(() => diagram.Replace(Box(diagram, "g") with { Collapsed = false }));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.NextIssue));

        await cut.WaitForAssertionAsync(() => Assert.Single(controller.Invocations["centerOn"]));
        Assert.Equal(0, folded);
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        using (diagram.BeginUpdate())
        {
            diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 300) });
            diagram.Add(new DiagramGroup { Id = "k", Type = "vpc", Bounds = new DiagramRect(40, 220, 100, 60), ParentId = "g" });
            diagram.Add(new DiagramNode { Id = "n", Type = "server", Bounds = new DiagramRect(100, 150, 100, 50), ParentId = "g" });
            diagram.Add(new DiagramNode { Id = "m", Type = "server", Bounds = new DiagramRect(250, 150, 100, 50), ParentId = "g" });
            diagram.Add(new DiagramNode { Id = "o", Type = "server", Bounds = new DiagramRect(600, 0, 100, 50) });
            diagram.Add(new DiagramNode { Id = "q", Type = "server", Bounds = new DiagramRect(600, 400, 100, 50) });
            diagram.Add(new DiagramGroup { Id = "r", Type = "rich", Bounds = new DiagramRect(0, 400, 400, 200) });
            diagram.Add(new DiagramGroup { Id = "s", Type = "subnet", Bounds = new DiagramRect(0, 700, 200, 100) });
            diagram.Add(new DiagramGroup { Id = "w", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["n", "m", "o"] });
            diagram.Connect(new DiagramLink { Id = "nm", Type = "arrow", Source = new DiagramLinkEnd("n"), Target = new DiagramLinkEnd("m") });
            diagram.Connect(new DiagramLink { Id = "on", Type = "arrow", Source = new DiagramLinkEnd("o"), Target = new DiagramLinkEnd("n") });
            diagram.Connect(new DiagramLink { Id = "oq", Type = "arrow", Source = new DiagramLinkEnd("o"), Target = new DiagramLinkEnd("q"), Label = "label" });
        }

        diagram.ClearHistory();
        return diagram;
    }

    private static Diagram CreateNested()
    {
        var diagram = new Diagram(Schema);
        using (diagram.BeginUpdate())
        {
            diagram.Add(new DiagramGroup { Id = "outer", Type = "vpc", Bounds = new DiagramRect(0, 0, 900, 600) });
            diagram.Add(new DiagramGroup { Id = "plain", Type = "subnet", Bounds = new DiagramRect(20, 60, 800, 500), ParentId = "outer" });
            diagram.Add(new DiagramGroup { Id = "inner", Type = "vpc", Bounds = new DiagramRect(40, 120, 300, 200), ParentId = "plain" });
            diagram.Add(new DiagramGroup { Id = "other", Type = "vpc", Bounds = new DiagramRect(1000, 0, 300, 200) });
            foreach (var (id, x, y, parent) in new[] { ("root", 400d, 120d, "plain"), ("topic", 600d, 120d, "plain"), ("leaf", 600d, 400d, "plain") })
            {
                diagram.Add(new DiagramNode { Id = id, Type = "server", Bounds = new DiagramRect(x, y, 100, 50), ParentId = parent });
            }

            diagram.Connect(new DiagramLink { Id = "root-topic", Type = "branch", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd("topic") });
            diagram.Connect(new DiagramLink { Id = "topic-leaf", Type = "branch", Source = new DiagramLinkEnd("topic"), Target = new DiagramLinkEnd("leaf") });
        }

        diagram.ClearHistory();
        return diagram;
    }

    private static void Fold(Diagram diagram, string id) => diagram.Replace(Box(diagram, id) with { Collapsed = true });

    private static Dictionary<string, JsonElement> Table(Diagram diagram)
    {
        var table = ScriptJson.ToElement(ScriptTables.Build(0, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index)));
        return table.GetProperty("boxes").EnumerateArray().Concat(table.GetProperty("links").EnumerateArray()).ToDictionary(static x => x.GetProperty("id").GetString()!, StringComparer.Ordinal);
    }

    private static AngleSharp.Dom.IElement Group(IRenderedComponent<MusselDiagramView> cut, string id) => cut.Find($"g.mussel-diagram-group[data-id='{id}']");

    private static (string? Side, string? Collapsed, string? Transform) ButtonOf(IRenderedComponent<MusselDiagramView> cut, string id)
    {
        var button = Group(cut, id).QuerySelector(".mussel-diagram-collapse")!;
        return (button.GetAttribute("data-side"), button.GetAttribute("data-collapsed"), button.GetAttribute("transform"));
    }

    private static (string? Width, string? Height) SizeOf(AngleSharp.Dom.IElement element) => (element.GetAttribute("width"), element.GetAttribute("height"));

    private static IEnumerable<string> LabelsOf(IRenderedComponent<MusselDiagramView> cut, string id) =>
        Group(cut, id).QuerySelectorAll("text.mussel-diagram-label").Select(static x => $"{x.GetAttribute("data-slot")} {x.GetAttribute("x")} {x.GetAttribute("y")} {x.GetAttribute("data-width")}");

    private static DiagramBox Box(Diagram diagram, string id) => (DiagramBox)diagram.Find(id)!;

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram, Action<ComponentParameterCollectionBuilder<MusselDiagramView>>? more = null) =>
        Render<MusselDiagramView>(parameters =>
        {
            parameters.Add(static p => p.Diagram, diagram);
            more?.Invoke(parameters);
        });
}
