namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

public sealed class ElementButtonTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "inject",
                TreeArrangement = new DiagramTreeLayout(),
                Slots = [new DiagramLabelSlot { Name = "label" }, new DiagramLabelSlot { Name = "note", Placement = DiagramLabelPlacement.Below }],
                Buttons =
                [
                    new DiagramElementButton { Name = "run", DisplayName = "Run", Side = DiagramSide.Left, Icon = "test:play" },
                    new DiagramElementButton { Name = "stop", Side = DiagramSide.Left, Icon = "old:play", IsEnabled = static x => x.Label == "running" },
                    new DiagramElementButton { Name = "open", Icon = "test:play", IsVisible = static x => x.Label != "closed" },
                    new DiagramElementButton { Name = "more", Side = DiagramSide.Bottom, Icon = "test:missing" }
                ]
            },
            new DiagramNodeType { Name = "plain" }
        ],
        LinkTypes = [new DiagramLinkType { Name = "branch" }],
        IconSets = [new DiagramIconSet { Prefix = "test", Icons = [new DiagramIcon { Id = "play", Body = "<rect width=\"24\" height=\"24\" />" }] }],
        Renames = ImmutableDictionary<string, string>.Empty.Add("old:play", "test:play")
    };

    public ElementButtonTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void TheButtonsAreDrawnOutsideTheirSides()
    {
        var cut = RenderView(CreateDiagram());

        Assert.Equal(
            [("run", "left", "translate(-28,3)", "28", false), ("stop", "left", "translate(-28,27)", "28", true), ("open", "right", "translate(108,15)", "28", false), ("more", "bottom", "translate(40,58)", "28", false)],
            cut.FindAll("[data-id='a'] > .mussel-diagram-button").Select(static x => (x.GetAttribute("data-button")!, x.GetAttribute("data-side")!, x.GetAttribute("transform")!, x.GetAttribute("data-reach")!, x.HasAttribute("data-disabled"))).OrderBy(static x => x.Item1 switch { "run" => 0, "stop" => 1, "open" => 2, _ => 3 }));
        Assert.Empty(cut.FindAll("[data-id='b'] > .mussel-diagram-button"));
        Assert.Single(cut.FindAll("defs > symbol"));
        Assert.Equal(["Run"], cut.FindAll(".mussel-diagram-button > title").Select(static x => x.TextContent));
        Assert.Equal(["open", "run", "stop"], cut.FindAll(".mussel-diagram-button > use").Select(static x => x.ParentElement!.GetAttribute("data-button")).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheButtonsFollowTheContentOfTheNode()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram);

        await cut.InvokeAsync(() => diagram.Replace(Node(diagram) with { Label = "running" }));
        Assert.Empty(cut.FindAll("[data-disabled]"));

        await cut.InvokeAsync(() => diagram.Replace(Node(diagram) with { Label = "closed" }));
        Assert.Empty(cut.FindAll("[data-button='open']"));
        Assert.Equal(3, cut.FindAll("[data-id='a'] > .mussel-diagram-button").Count);
    }

    [Fact]
    public void AButtonStaysClearOfTheNameOutsideAndTheButtonThatFolds()
    {
        var diagram = CreateDiagram();
        diagram.Replace(Node(diagram) with { Texts = ImmutableDictionary<string, string>.Empty.Add("note", "name"), LabelSizes = ImmutableDictionary<string, DiagramSize>.Empty.Add("note", new DiagramSize(40, 16)) });
        diagram.Add(new DiagramNode { Id = "child", Type = "plain", Bounds = new DiagramRect(300, 0, 100, 50) });
        diagram.Add(new DiagramLink { Id = "ac", Type = "branch", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("child") });
        var cut = RenderView(diagram);
        var far = diagram.Index.LabelsOf(Node(diagram)).Single(static x => x.Side == DiagramSide.Bottom).Far;

        Assert.Equal($"translate(40,{Svg.Number(50 + far + 4)})", cut.Find("[data-button='more']").GetAttribute("transform"));
        var folding = cut.FindAll("[data-id='a'] > .mussel-diagram-collapse").SingleOrDefault()?.GetAttribute("data-side");
        Assert.Equal(folding == "right" ? "translate(120,15)" : "translate(108,15)", cut.Find("[data-button='open']").GetAttribute("transform"));
    }

    [Theory]
    [InlineData(DiagramTextAlignment.Start, 8)]
    [InlineData(DiagramTextAlignment.Center, 28)]
    [InlineData(DiagramTextAlignment.End, 8)]
    public void AButtonIsMovedOnlyByANameInItsWay(DiagramTextAlignment alignment, double gap)
    {
        var diagram = new Diagram(new DiagramSchema
        {
            NodeTypes =
            [
                new DiagramNodeType
                {
                    Name = "box",
                    Slots = [new DiagramLabelSlot { Name = "note", Placement = DiagramLabelPlacement.Below, Format = new DiagramTextFormat { Alignment = alignment } }],
                    Buttons = [new DiagramElementButton { Name = "more", Side = DiagramSide.Bottom, Icon = "test:play" }]
                }
            ]
        });
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Label = "x", Bounds = new DiagramRect(0, 0, 100, 50), LabelSizes = ImmutableDictionary<string, DiagramSize>.Empty.Add("note", new DiagramSize(10, 16)) });

        Assert.Equal($"translate(40,{Svg.Number(50 + gap)})", RenderView(diagram).Find("[data-button='more']").GetAttribute("transform"));
    }

    [Theory]
    [InlineData("a", "run", null, true)]
    [InlineData("a", "stop", null, false)]
    [InlineData("a", "stop", "running", true)]
    [InlineData("a", "open", "closed", false)]
    [InlineData("a", "missing", null, false)]
    [InlineData("b", "run", null, false)]
    [InlineData("missing", "run", null, false)]
    public async Task OnlyAButtonThatCanBeUsedIsTold(string id, string name, string? label, bool isTold)
    {
        var diagram = CreateDiagram();
        diagram.Replace(Node(diagram) with { Label = label });
        var clicked = new List<(string, string)>();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.ReadOnly, true).Add(p => p.ElementButtonClicked, x => clicked.Add((x.ElementId, x.Button.Name))));

        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnElementButtonClickedAsync(id, name));

        Assert.Equal(isTold ? [(id, name)] : [], clicked);
    }

    [Fact]
    public async Task AButtonOfAHiddenElementIsNotTold()
    {
        var clicked = 0;
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.HiddenIds, ["a"]).Add(p => p.ElementButtonClicked, _ => clicked++));

        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnElementButtonClickedAsync("a", "run"));

        Assert.Equal(0, clicked);
        Assert.Empty(cut.FindAll(".mussel-diagram-button"));
    }

    [Fact]
    public async Task ThePreviewOfThePaletteHasNoButtons()
    {
        var view = RenderView(CreateDiagram());
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        await palette.InvokeAsync(() => palette.Instance.ShowPreview("inject", null, 1));

        Assert.NotEmpty(palette.FindAll(".mussel-diagram-palette-preview .mussel-diagram-node"));
        Assert.Empty(palette.FindAll(".mussel-diagram-button"));
    }

    private static DiagramNode Node(Diagram diagram) => (DiagramNode)diagram.Find("a")!;

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "inject", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "plain", Bounds = new DiagramRect(0, 200, 100, 50) });
        return diagram;
    }

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram) => Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
}
