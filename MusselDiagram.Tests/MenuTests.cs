namespace MusselDiagram;

using System.Text.Json;

using MusselDiagram.Internal;

public sealed class MenuTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "service", Ports = [new DiagramPortDefinition { Id = "out", Side = DiagramSide.Right }] }],
        LinkTypes = [new DiagramLinkType { Name = "flow" }]
    };

    private readonly BunitJSModuleInterop module;

    private int drawn;

    public MenuTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public async Task ContextMenuRequestedReportsTheElementTheSelectionAndThePlace()
    {
        var diagram = CreateDiagram();
        DiagramContextMenuEventArgs? requested = null;
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.ContextMenuRequested, e => requested = e));

        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnContextMenuAsync("b", ["b"], 1, 10, 20, 110, 220, 0, 0, "mouse"));

        Assert.NotNull(requested);
        Assert.Equal("b", requested.ElementId);
        Assert.Equal(["b"], requested.SelectedIds);
        Assert.Equal(new DiagramPoint(10, 20), requested.Position);
        Assert.Equal(new DiagramAnchor(110, 220, 0, 0), requested.Anchor);
        Assert.Equal(DiagramInput.Mouse, requested.Input);
        Assert.Equal(diagram.Snapshot.Version, requested.Version);
        Assert.Equal(["b"], cut.Instance.SelectedIds);
    }

    [Fact]
    public async Task AMenuWithoutASelectionUsesTheSelectionTheScriptSentLast()
    {
        DiagramContextMenuEventArgs? requested = null;
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ContextMenuRequested, e => requested = e));
        var bridge = new DiagramScriptBridge(cut.Instance);

        await cut.InvokeAsync(() => bridge.OnSelectionChangedAsync(["a", "b"], 1));
        await cut.InvokeAsync(() => bridge.OnContextMenuAsync(null, null, 2, 210, 80, 300, 400, 120, 40, "keyboard"));

        Assert.NotNull(requested);
        Assert.Null(requested.ElementId);
        Assert.Equal(["a", "b"], requested.SelectedIds);
        Assert.Equal(new DiagramAnchor(300, 400, 120, 40), requested.Anchor);
        Assert.Equal(DiagramInput.Keyboard, requested.Input);
    }

    [Theory]
    [InlineData("mouse", DiagramInput.Mouse)]
    [InlineData("pen", DiagramInput.Pen)]
    [InlineData("touch", DiagramInput.Touch)]
    [InlineData("keyboard", DiagramInput.Keyboard)]
    public async Task InputsArriveAsTheirKinds(string input, DiagramInput expected)
    {
        DiagramContextMenuEventArgs? requested = null;
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ContextMenuRequested, e => requested = e));

        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnContextMenuAsync(null, [], 1, 0, 0, 0, 0, 0, 0, input));

        Assert.Equal(expected, requested?.Input);
    }

    [Fact]
    public async Task AnElementThatIsGoneArrivesAsTheBackground()
    {
        DiagramContextMenuEventArgs? requested = null;
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ContextMenuRequested, e => requested = e));

        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnContextMenuAsync("removed", ["removed"], 1, 0, 0, 0, 0, 0, 0, "mouse"));

        Assert.NotNull(requested);
        Assert.Null(requested.ElementId);
        Assert.Empty(requested.SelectedIds);
    }

    [Fact]
    public void ScriptKnowsWhetherTheAppTakesMenusAndHasASelectionTemplate()
    {
        var plain = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var both = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ContextMenuRequested, static _ => { })
            .AddChildContent<DiagramSelectionTemplate>());

        var options = module.Invocations["attach"].Select(static x => (JsonElement)x.Arguments[2]!).ToList();
        Assert.False(options[0].GetProperty("contextMenu").GetBoolean());
        Assert.False(options[0].GetProperty("selectionBar").GetBoolean());
        Assert.True(options[1].GetProperty("contextMenu").GetBoolean());
        Assert.True(options[1].GetProperty("selectionBar").GetBoolean());
        Assert.Empty(plain.FindAll(".mussel-diagram-selection-bar"));
        Assert.Single(both.FindAll(".mussel-diagram > .mussel-diagram-selection-bar"));
    }

    [Fact]
    public async Task TheSelectionTemplateDrawsTheSelectionWithTheNumberOfTheLastSelection()
    {
        var cut = RenderWithBar(CreateDiagram());
        var bridge = new DiagramScriptBridge(cut.Instance);
        Assert.Equal("0", cut.Find(".mussel-diagram-selection-bar").GetAttribute("data-selection"));
        Assert.Empty(cut.Find(".mussel-diagram-selection-bar").Children);

        await cut.InvokeAsync(() => bridge.OnSelectionChangedAsync(["a", "b"], 3));

        var bar = cut.Find(".mussel-diagram-selection-bar");
        Assert.Equal("3", bar.GetAttribute("data-selection"));
        Assert.Equal("a b", bar.QuerySelector(".ids")!.TextContent);
        Assert.Equal("2", bar.QuerySelector(".count")!.TextContent);
        Assert.Equal("40,60,340,40", bar.QuerySelector(".bounds")!.TextContent);

        await cut.InvokeAsync(() => bridge.OnSelectionChangedAsync(["a", "b"], 5));
        Assert.Equal("5", cut.Find(".mussel-diagram-selection-bar").GetAttribute("data-selection"));

        await cut.InvokeAsync(() => bridge.OnSelectionChangedAsync([], 6));
        Assert.Empty(cut.Find(".mussel-diagram-selection-bar").Children);
    }

    [Fact]
    public async Task TheBoundsOfALinkFollowItsRoute()
    {
        var diagram = CreateDiagram();
        var cut = RenderWithBar(diagram);

        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnSelectionChangedAsync(["ab"], 1));

        var route = ((DiagramLink)diagram.Find("ab")!).Route;
        Assert.NotEmpty(route);
        var left = route.Min(static x => x.X);
        var top = route.Min(static x => x.Y);
        var expected = new DiagramRect(left, top, route.Max(static x => x.X) - left, route.Max(static x => x.Y) - top);
        Assert.Equal(Format(expected), cut.Find(".mussel-diagram-selection-bar .bounds").TextContent);
    }

    [Fact]
    public async Task TheSelectionTemplateIsDrawnAgainForTheDiagramAndTheCommands()
    {
        var diagram = CreateDiagram();
        var cut = RenderWithBar(diagram);
        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnSelectionChangedAsync(["a"], 1));

        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("a")! with { Bounds = new DiagramRect(0, 0, 50, 30) }));
        await cut.WaitForAssertionAsync(() => Assert.Equal("0,0,50,30", cut.Find(".mussel-diagram-selection-bar .bounds").TextContent));

        var before = drawn;
        await cut.InvokeAsync(() => cut.Instance.Commands.SetCanExecute(DiagramCommands.Delete, static _ => false));
        Assert.True(drawn > before);
    }

    [Fact]
    public void RemovingTheTemplateRemovesTheBar()
    {
        var cut = RenderWithBar(CreateDiagram());

        cut.Render(static parameters => parameters.Add(static p => p.ChildContent, static _ => { }));

        Assert.Empty(cut.FindAll(".mussel-diagram-selection-bar"));
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "service", Bounds = new DiagramRect(40, 60, 80, 40) });
        diagram.Add(new DiagramNode { Id = "b", Type = "service", Bounds = new DiagramRect(300, 60, 80, 40) });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "flow", Source = new DiagramLinkEnd("a", "out"), Target = new DiagramLinkEnd("b") });
        return diagram;
    }

    private static string Format(DiagramRect rect) =>
        String.Create(CultureInfo.InvariantCulture, $"{rect.X},{rect.Y},{rect.Width},{rect.Height}");

    private IRenderedComponent<MusselDiagramView> RenderWithBar(Diagram diagram) =>
        Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .AddChildContent<DiagramSelectionTemplate>(template => template
                .Add(static p => p.ChildContent, context =>
                {
                    drawn++;
                    return $"<span class=\"ids\">{String.Join(' ', context.SelectedIds)}</span><span class=\"count\">{context.Elements.Count}</span><span class=\"bounds\">{Format(context.Bounds)}</span>";
                })));
}
