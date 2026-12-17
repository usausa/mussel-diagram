namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class MindMapViewTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "central", TreeArrangement = new DiagramMindMapLayout() },
            new DiagramNodeType { Name = "decision", TreeArrangement = new DiagramTreeLayout { Direction = DiagramLayoutDirection.Right } },
            new DiagramNodeType { Name = "plan", TreeArrangement = new DiagramTreeLayout() },
            new DiagramNodeType
            {
                Name = "topic",
                Sizing = DiagramSizing.Content,
                MinSize = new DiagramSize(40, 20),
                Slots = [new DiagramLabelSlot { Name = "label" }, new DiagramLabelSlot { Name = "note", Placement = DiagramLabelPlacement.Below }]
            },
            new DiagramNodeType { Name = "card", Sizing = DiagramSizing.Content, Slots = [new DiagramLabelSlot { Name = "label", Width = 200 }] },
            new DiagramNodeType { Name = "box" }
        ],
        LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }]
    };

    public MindMapViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task CollapsingHidesTheBranchAndTakesItOutOfTheSelection()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a", "a1"]).AsTask());
        Assert.True(commands[DiagramCommands.ToggleCollapse].IsEnabled);
        Assert.False(commands[DiagramCommands.ToggleCollapse].IsChecked);

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ToggleCollapse));

        Assert.True(Box(diagram, "a").Collapsed);
        Assert.Equal(["a"], cut.Instance.SelectedIds);
        Assert.True(commands[DiagramCommands.ToggleCollapse].IsChecked);
        Assert.Empty(cut.FindAll("[data-id='a1']"));
        Assert.Empty(cut.FindAll("[data-id='a-a1']"));
        Assert.NotEmpty(cut.FindAll("[data-id='b']"));
        var button = cut.Find("g.mussel-diagram-node[data-id='a'] .mussel-diagram-collapse");
        Assert.Equal("right", button.GetAttribute("data-side"));
        Assert.True(button.HasAttribute("data-collapsed"));
        Assert.Equal("2", button.TextContent);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a1"]).AsTask());
        Assert.Empty(cut.Instance.SelectedIds);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ToggleCollapse));
        Assert.False(Box(diagram, "a").Collapsed);
        Assert.NotEmpty(cut.FindAll("[data-id='a1']"));
    }

    [Fact]
    public void TheCollapseButtonSitsOnTheSideOfTheBranch()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Empty(cut.FindAll("g.mussel-diagram-node[data-id='r'] .mussel-diagram-collapse"));
        Assert.Equal("left", cut.Find("g.mussel-diagram-node[data-id='c'] .mussel-diagram-collapse").GetAttribute("data-side"));
        Assert.Equal("right", cut.Find("g.mussel-diagram-node[data-id='a'] .mussel-diagram-collapse").GetAttribute("data-side"));
        Assert.Empty(cut.FindAll("g.mussel-diagram-node[data-id='a1'] .mussel-diagram-collapse"));

        cut.Render(parameters => parameters.Add(static p => p.ReadOnly, true));

        Assert.Empty(cut.FindAll(".mussel-diagram-collapse"));
    }

    [Fact]
    public async Task ExpandingAndCollapsingAllFollowTheSelection()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;

        Assert.False(commands[DiagramCommands.ExpandAll].IsEnabled);
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.CollapseAll));

        Assert.Equal((false, true, true), (Box(diagram, "r").Collapsed, Box(diagram, "a").Collapsed, Box(diagram, "c").Collapsed));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]).AsTask());
        Assert.False(commands[DiagramCommands.CollapseAll].IsEnabled);
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ExpandAll));

        Assert.Equal((false, true), (Box(diagram, "a").Collapsed, Box(diagram, "c").Collapsed));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync([]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ExpandAll));

        Assert.False(Box(diagram, "c").Collapsed);
        Assert.False(commands[DiagramCommands.ExpandAll].IsEnabled);
    }

    [Fact]
    public async Task MovingABranchStepsAmongItsSiblingsAndBetweenTheSides()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b"]).AsTask());
        Assert.False(commands[DiagramCommands.MoveBranchDown].IsEnabled);
        Assert.False(commands[DiagramCommands.MoveBranchRight].IsEnabled);

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.MoveBranchUp));

        Assert.True(Bounds(diagram, "b").Y < Bounds(diagram, "a").Y);

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.MoveBranchLeft));

        Assert.True(Bounds(diagram, "b").Right < 0);
        Assert.Equal(["b"], cut.Instance.SelectedIds);

        var lower = Bounds(diagram, "a1").Y > Bounds(diagram, "a2").Y ? "a1" : "a2";
        await cut.InvokeAsync(() => cut.Instance.SelectAsync([lower]).AsTask());
        Assert.False(commands[DiagramCommands.MoveBranchLeft].IsEnabled);
        Assert.False(commands[DiagramCommands.MoveBranchDown].IsEnabled);
        Assert.True(commands[DiagramCommands.MoveBranchUp].IsEnabled);
    }

    [Fact]
    public async Task DroppingOnANodeOfTheTreeReportsTheNewParent()
    {
        var diagram = CreateDiagram();
        var moving = new List<DiagramMovingEventArgs>();
        var moved = new List<DiagramMovedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Moving, moving.Add)
            .Add(p => p.Moved, moved.Add));

        var plain = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["b"], new DiagramPoint(0, -400), false, null, null, cut.Instance.ScriptVersion, 0));
        var target = Bounds(diagram, "b").Center;
        var from = Bounds(diagram, "a1").Center;
        var dropped = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a1"], new DiagramPoint(target.X - from.X, target.Y - from.Y), false, null, null, cut.Instance.ScriptVersion, plain.Rejections, targetId: "b"));

        Assert.True(plain.Accepted);
        Assert.True(dropped.Accepted);
        Assert.Equal([null, "b"], moving.Select(static x => x.TargetId));
        Assert.Equal([null, "b"], moved.Select(static x => x.TargetId));
        Assert.Equal("b", ((DiagramLink)diagram.Find("a-a1")!).Source.ElementId);
        Assert.Equal(Bounds(diagram, "b").Right + 60, Bounds(diagram, "a1").X);
        Assert.Equal(Bounds(diagram, "b").Center.Y, Bounds(diagram, "a1").Center.Y);
    }

    [Fact]
    public async Task FittingFromTheScriptSizesContentNodesOnlyAndKeepsTheHistory()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.ReadOnly, true));
        var bridge = new DiagramScriptBridge(cut.Instance);
        var before = Bounds(diagram, "t");

        await cut.InvokeAsync(() => bridge.FitAsync(["t", "box", "missing", "t", "t"], [null, null, null, null, null], [60, 300, 10, Double.NaN, -5], [30, 300, 10, 20, 20]));

        var after = Bounds(diagram, "t");
        Assert.Equal((60, 30), (after.Width, after.Height));
        Assert.Equal(before.Center, after.Center);
        Assert.Equal(new DiagramRect(600, 600, 100, 50), Bounds(diagram, "box"));
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public async Task CommittingTextWithItsSizeIsOneStep()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var bridge = new DiagramScriptBridge(cut.Instance);
        var before = Bounds(diagram, "t");

        var result = await cut.InvokeAsync(() => bridge.CommitTextAsync("t", "label", "longer text", cut.Instance.ScriptVersion, 0, ["t"], 0, 140, 40));

        Assert.True(result.GetProperty("accepted").GetBoolean());
        Assert.Equal("longer text", Box(diagram, "t").Label);
        Assert.Equal((140, 40), (Bounds(diagram, "t").Width, Bounds(diagram, "t").Height));
        Assert.Equal(before.Center, Bounds(diagram, "t").Center);

        await cut.InvokeAsync(diagram.Undo);

        Assert.Null(Box(diagram, "t").Label);
        Assert.Equal(before, Bounds(diagram, "t"));
    }

    [Fact]
    public void ContentNodesAskTheScriptToFitThemAndWrapOnlyAtTheWidthOfTheSlot()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal("100 50", cut.Find("g.mussel-diagram-node[data-id='t']").GetAttribute("data-fit"));
        Assert.Null(cut.Find("g.mussel-diagram-node[data-id='box']").GetAttribute("data-fit"));
        Assert.Equal("0", Label(cut, "t", "label").GetAttribute("data-width"));
        Assert.Equal("100", Label(cut, "t", "note").GetAttribute("data-width"));
        Assert.Equal("200", Label(cut, "card", "label").GetAttribute("data-width"));
        Assert.Equal("88", Label(cut, "box", "label").GetAttribute("data-width"));
    }

    [Fact]
    public void TheScriptSchemaCarriesTheFlowOfArrangedTreesAndTheOutsideSlots()
    {
        var diagram = CreateDiagram();

        var schema = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(diagram.Index, "mind", true), MusselDiagramOptions.Default));

        var types = schema.GetProperty("types").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);
        Assert.Equal("mindmap", types["central"].GetProperty("treeFlow").GetString());
        Assert.Equal("right", types["decision"].GetProperty("treeFlow").GetString());
        Assert.Equal("down", types["plan"].GetProperty("treeFlow").GetString());
        Assert.False(types["topic"].TryGetProperty("treeFlow", out _));
        var slots = types["topic"].GetProperty("slots").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);
        Assert.False(slots["label"].TryGetProperty("outside", out _));
        Assert.True(slots["note"].GetProperty("outside").GetBoolean());
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        using (diagram.BeginUpdate())
        {
            diagram.Add(Node("r", "central", 0, 0));
            foreach (var (id, parent, x, y) in new[] { ("a", "r", 300d, -100d), ("b", "r", 300d, 100d), ("c", "r", -300d, 0d), ("a1", "a", 600d, -150d), ("a2", "a", 600d, -50d), ("c1", "c", -600d, 0d) })
            {
                diagram.Add(Node(id, "box", x, y));
                diagram.Connect(new DiagramLink { Id = $"{parent}-{id}", Type = "branch", Source = new DiagramLinkEnd(parent), Target = new DiagramLinkEnd(id) });
            }

            diagram.Add(Node("t", "topic", 0, 600));
            diagram.Add(Node("card", "card", 300, 600));
            diagram.Add(Node("box", "box", 600, 600));
        }

        diagram.ClearHistory();
        return diagram;
    }

    private static DiagramNode Node(string id, string type, double x, double y) => new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, 100, 50) };

    private static AngleSharp.Dom.IElement Label(IRenderedComponent<MusselDiagramView> cut, string id, string slot) =>
        cut.Find($"g.mussel-diagram-node[data-id='{id}'] text.mussel-diagram-label[data-slot='{slot}']");

    private static DiagramBox Box(Diagram diagram, string id) => (DiagramBox)diagram.Find(id)!;

    private static DiagramRect Bounds(Diagram diagram, string id) => Box(diagram, id).Bounds;
}
