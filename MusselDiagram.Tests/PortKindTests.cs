namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class PortKindTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "task",
                ConnectsAsWhole = true,
                Ports =
                [
                    new DiagramPortDefinition { Id = "number", Kind = "number", Side = DiagramSide.Right },
                    new DiagramPortDefinition { Id = "text", Kind = "text", Side = DiagramSide.Left },
                    new DiagramPortDefinition { Id = "thick", Kind = "thick", Side = DiagramSide.Top },
                    new DiagramPortDefinition { Id = "other", Kind = "other", Side = DiagramSide.Bottom },
                    new DiagramPortDefinition { Id = "plain", Side = DiagramSide.Bottom, Ratio = 0.2 }
                ]
            },
            new DiagramNodeType
            {
                Name = "changing",
                GetPorts = static x => [new DiagramPortDefinition { Id = "in", Kind = x.Label, Side = DiagramSide.Left }]
            }
        ],
        GroupTypes = [new DiagramGroupType { Name = "area", Collapsible = true }],
        LinkTypes = [new DiagramLinkType { Name = "arrow", Look = new DiagramLook { Stroke = "#111111", StrokeWidth = 2 } }],
        PortKinds =
        [
            new DiagramPortKind { Name = "number", Stroke = "#0000ff" },
            new DiagramPortKind { Name = "text", Stroke = "#00aa00", StrokeWidth = 3 },
            new DiagramPortKind { Name = "thick", StrokeWidth = 5 },
            new DiagramPortKind { Name = "number", Stroke = "#ffffff" }
        ]
    };

    public PortKindTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void ThePortsHaveTheColorOfTheirKind()
    {
        var cut = RenderView(CreateDiagram(("plain", "plain")));

        var styles = cut.FindAll("[data-id='a'] > .mussel-diagram-port").ToDictionary(static x => x.GetAttribute("data-port")!, static x => x.GetAttribute("style"));
        Assert.Equal("--mussel-diagram-port-kind-stroke: #0000ff;", styles["number"]);
        Assert.Equal("--mussel-diagram-port-kind-stroke: #00aa00;", styles["text"]);
        Assert.All(["thick", "other", "plain"], x => Assert.Null(styles[x]));
    }

    [Theory]
    [InlineData("number", "number", "#0000ff", "2", false)]
    [InlineData("text", "text", "#00aa00", "3", false)]
    [InlineData("thick", "thick", "#111111", "5", false)]
    [InlineData("number", null, "#0000ff", "2", false)]
    [InlineData(null, "text", "#00aa00", "3", false)]
    [InlineData("plain", "text", "#00aa00", "3", false)]
    [InlineData("other", "plain", "#111111", "2", false)]
    [InlineData("plain", "plain", "#111111", "2", false)]
    [InlineData(null, null, "#111111", "2", false)]
    [InlineData("number", "text", "#0000ff", "2", true)]
    [InlineData("text", "number", "#00aa00", "3", true)]
    [InlineData("other", "text", "#00aa00", "3", true)]
    public void ALinkHasTheLookOfTheKindOfItsEnds(string? source, string? target, string stroke, string width, bool mismatched)
    {
        var cut = RenderView(CreateDiagram((source, target)));
        var link = cut.Find(".mussel-diagram-link");

        Assert.Equal((stroke, width), LookOf(link));
        Assert.Equal(mismatched, link.ClassList.Contains("mussel-diagram-mismatched"));
        Assert.Equal(stroke, MarkerColorOf(cut, link));
    }

    [Fact]
    public void TheLookOfALinkWinsOverItsKind()
    {
        var diagram = CreateDiagram(("number", "number"));
        diagram.Replace((DiagramLink)diagram.Find("l0")! with { Look = new DiagramLinkLook { Stroke = "#ff8800" } });
        var cut = RenderView(diagram);

        Assert.Equal(("#ff8800", "2"), LookOf(cut.Find(".mussel-diagram-link")));
        Assert.Equal("#ff8800", MarkerColorOf(cut, cut.Find(".mussel-diagram-link")));
    }

    [Fact]
    public void LinksThatDoNotMatchStayAsTheyAreWithoutKinds()
    {
        var diagram = CreateDiagram(("number", "text"));
        diagram.Schema = Schema with { PortKinds = [] };
        var link = RenderView(diagram).Find(".mussel-diagram-link");

        Assert.Equal(("#111111", "2"), LookOf(link));
        Assert.DoesNotContain("mussel-diagram-mismatched", link.ClassList);
    }

    [Fact]
    public async Task OnlyTheLinksOfAPortThatChangesItsKindAreDrawnAgain()
    {
        var diagram = CreateDiagram(("number", "number"));
        diagram.Add(new DiagramNode { Id = "c", Type = "changing", Label = "number", Bounds = new DiagramRect(600, 0, 100, 50) });
        diagram.Connect(new DiagramLink { Id = "changes", Type = "arrow", Source = new DiagramLinkEnd("a", "number"), Target = new DiagramLinkEnd("c", "in") });
        var cut = RenderView(diagram);
        Assert.DoesNotContain("mussel-diagram-mismatched", Link().ClassList);
        var before = Counts();

        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("c")! with { Label = "text" }));

        Assert.Contains("mussel-diagram-mismatched", Link().ClassList);
        Assert.Equal((before["changes"] + 1, before["l0"]), (Counts()["changes"], Counts()["l0"]));
        await cut.InvokeAsync(diagram.Undo);
        Assert.DoesNotContain("mussel-diagram-mismatched", Link().ClassList);

        AngleSharp.Dom.IElement Link() => cut.Find("[data-id='changes']");

        Dictionary<string, int> Counts() => cut.FindComponents<DiagramLinkView>().ToDictionary(static x => x.Instance.Link.Id, static x => x.RenderCount);
    }

    [Fact]
    public async Task ALinkFromAFoldedGroupKeepsItsKind()
    {
        var diagram = CreateDiagram(("number", "number"));
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(-50, -50, 300, 200) });
        diagram.Replace((DiagramNode)diagram.Find("a")! with { ParentId = "g" });
        var cut = RenderView(diagram);

        await cut.InvokeAsync(() => diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true }));

        Assert.Equal(("#0000ff", "2"), LookOf(cut.Find(".mussel-diagram-link")));
    }

    [Fact]
    public void TheScriptGetsTheStyleOfTheKinds()
    {
        var index = SchemaIndex.For(Schema);
        var kinds = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(index, "v", false), MusselDiagramOptions.Default)).GetProperty("portKinds").EnumerateArray().ToList();

        Assert.Equal(["number", "text", "thick", "number"], kinds.Select(static x => x.GetProperty("name").GetString()));
        Assert.Equal("--mussel-diagram-link-stroke: #00aa00;--mussel-diagram-link-stroke-width: 3;", kinds[1].GetProperty("style").GetString());
        Assert.False(ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(SchemaIndex.For(Schema with { PortKinds = [] }), "v", false), MusselDiagramOptions.Default)).TryGetProperty("portKinds", out _));
    }

    private static (string? Stroke, string? Width) LookOf(AngleSharp.Dom.IElement link)
    {
        var values = link.GetAttribute("style")!.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(static x => x.Split(": ")).GroupBy(static x => x[0]).ToDictionary(static x => x.Key, static x => x.Last()[1]);
        return (values.GetValueOrDefault("--mussel-diagram-link-stroke"), values.GetValueOrDefault("--mussel-diagram-link-stroke-width"));
    }

    private static string MarkerColorOf(IRenderedComponent<MusselDiagramView> cut, AngleSharp.Dom.IElement link)
    {
        var id = link.QuerySelector(".mussel-diagram-link-line")!.GetAttribute("marker-end")![5..^1];
        return cut.Find($"marker#{id}").GetAttribute("style")!["--mussel-diagram-marker-color: ".Length..];
    }

    private static Diagram CreateDiagram(params (string? Source, string? Target)[] links)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "task", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "task", Bounds = new DiagramRect(300, 0, 100, 50) });
        foreach (var (source, target) in links)
        {
            diagram.Connect(new DiagramLink { Id = "l0", Type = "arrow", Source = new DiagramLinkEnd("a", source), Target = new DiagramLinkEnd("b", target) });
        }

        diagram.ClearHistory();
        return diagram;
    }

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram) =>
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
}
