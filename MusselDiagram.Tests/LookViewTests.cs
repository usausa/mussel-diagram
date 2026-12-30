namespace MusselDiagram;

using System.Text.Json;

using AngleSharp.Dom;

public sealed class LookViewTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "service",
                Look = new DiagramLook { Fill = "#ffeecc" },
                Slots = [new DiagramLabelSlot { Name = "name", Format = new DiagramTextFormat { Color = "#333333" } }]
            }
        ],
        LinkTypes =
        [
            new DiagramLinkType { Name = "flow", SourceMarker = DiagramMarker.Circle, Look = new DiagramLook { Stroke = "#57606a", Dash = DiagramDash.Dashed } },
            new DiagramLinkType { Name = "round", CornerRadius = 6 }
        ]
    };

    private readonly BunitJSModuleInterop module;

    public LookViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public void LinkLooksComeAfterTheTypeAndDrawTheirOwnMarkers()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        var ab = cut.Find("g.mussel-diagram-link[data-id='ab']");
        var style = ab.GetAttribute("style")!;
        Assert.True(style.IndexOf("--mussel-diagram-link-stroke: #e53935;", StringComparison.Ordinal) > style.IndexOf("--mussel-diagram-link-stroke: #57606a;", StringComparison.Ordinal));
        Assert.Contains("--mussel-diagram-link-stroke-width: 3;", style, StringComparison.Ordinal);
        Assert.True(style.IndexOf("--mussel-diagram-link-dash: none;", StringComparison.Ordinal) > style.IndexOf("--mussel-diagram-link-dash: 6 4;", StringComparison.Ordinal));
        var line = ab.QuerySelector("path.mussel-diagram-link-line")!;
        var hit = ab.QuerySelector("path.mussel-diagram-link-hit")!;
        Assert.False(line.HasAttribute("marker-end"));
        Assert.EndsWith(hit.GetAttribute("d")!.Split('L')[^1], line.GetAttribute("d"), StringComparison.Ordinal);
        var start = Marker(cut, line.GetAttribute("marker-start"));
        Assert.Equal("--mussel-diagram-marker-color: #e53935", start.GetAttribute("style"));
        Assert.Equal("M0,5L5,0L10,5L5,10Z", start.QuerySelector("path")!.GetAttribute("d"));

        var plain = cut.Find("g.mussel-diagram-link[data-id='ba'] > path.mussel-diagram-link-line");
        Assert.Equal("--mussel-diagram-marker-color: #57606a", Marker(cut, plain.GetAttribute("marker-start")).GetAttribute("style"));
    }

    [Fact]
    public async Task ChangingALookPutsItsMarkerInTheDefsAtOnce()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await cut.InvokeAsync(() => diagram.Replace((DiagramLink)diagram.Find("ba")! with { Look = new DiagramLinkLook { Stroke = "#1e88e5", TargetMarker = DiagramMarker.OpenArrow } }));

        var line = cut.Find("g.mussel-diagram-link[data-id='ba'] > path.mussel-diagram-link-line");
        var end = Marker(cut, line.GetAttribute("marker-end"));
        Assert.Contains("mussel-diagram-marker-open", end.ClassList);
        Assert.Equal("--mussel-diagram-marker-color: #1e88e5", end.GetAttribute("style"));
    }

    [Fact]
    public void BoxLooksComeAfterTheTypeAndOverridesStillWin()
    {
        var overlays = new Dictionary<string, DiagramOverlay> { ["a"] = new() { Style = new DiagramRenderOverride { Fill = "#ff0000" } } };
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.Overlays, overlays));

        var a = cut.Find("g.mussel-diagram-node[data-id='a']");
        var style = a.GetAttribute("style")!;
        Assert.True(style.IndexOf("--mussel-diagram-shape-fill: #e3f2fd;", StringComparison.Ordinal) > style.IndexOf("--mussel-diagram-shape-fill: #ffeecc;", StringComparison.Ordinal));
        Assert.Contains("--mussel-diagram-shape-stroke: #1e88e5;", style, StringComparison.Ordinal);
        Assert.Contains("--mussel-diagram-shape-stroke-width: 2;", style, StringComparison.Ordinal);
        Assert.Contains("--mussel-diagram-shape-dash: 2 3;", style, StringComparison.Ordinal);
        Assert.Contains("--mussel-diagram-text-color: #0d47a1;", style, StringComparison.Ordinal);
        Assert.Contains("--mussel-diagram-override-fill: #ff0000;", style, StringComparison.Ordinal);
        Assert.False(a.QuerySelector("text.mussel-diagram-label")!.HasAttribute("style"));
        Assert.Equal("fill: #333333;", cut.Find("g.mussel-diagram-node[data-id='b'] text.mussel-diagram-label").GetAttribute("style"));
    }

    [Fact]
    public void TheScriptGetsTheFormAndEndsOfEachLink()
    {
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        var links = ((JsonElement)module.Invocations["attach"][0].Arguments[3]!).GetProperty("links").EnumerateArray().ToDictionary(static x => x.GetProperty("id").GetString()!);
        Assert.Equal(("straight", 0d), (links["ab"].GetProperty("form").GetString(), links["ab"].GetProperty("targetCut").GetDouble()));
        Assert.Equal("orthogonal", links["ba"].GetProperty("form").GetString());
        Assert.True(links["ba"].GetProperty("targetCut").GetDouble() > 0);
    }

    [Fact]
    public void ACornerRadiusRoundsBothPathsOfALinkAndReachesTheScript()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "service", Bounds = new DiagramRect(0, 0, 80, 40) });
        diagram.Add(new DiagramNode { Id = "b", Type = "service", Bounds = new DiagramRect(300, 200, 80, 40) });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "round", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        diagram.Connect(new DiagramLink { Id = "ba", Type = "round", Source = new DiagramLinkEnd("b"), Target = new DiagramLinkEnd("a"), Look = new DiagramLinkLook { CornerRadius = 0 } });

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Contains("Q", cut.Find("g.mussel-diagram-link[data-id='ab'] > path.mussel-diagram-link-line").GetAttribute("d"), StringComparison.Ordinal);
        Assert.Contains("Q", cut.Find("g.mussel-diagram-link[data-id='ab'] > path.mussel-diagram-link-hit").GetAttribute("d"), StringComparison.Ordinal);
        Assert.DoesNotContain("Q", cut.Find("g.mussel-diagram-link[data-id='ba'] > path.mussel-diagram-link-line").GetAttribute("d"), StringComparison.Ordinal);
        var links = ((JsonElement)module.Invocations["attach"][0].Arguments[3]!).GetProperty("links").EnumerateArray().ToDictionary(static x => x.GetProperty("id").GetString()!);
        var types = ((JsonElement)module.Invocations["attach"][0].Arguments[4]!).GetProperty("linkTypes").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);
        Assert.Equal(6, links["ab"].GetProperty("radius").GetDouble());
        Assert.False(links["ba"].TryGetProperty("radius", out _));
        Assert.Equal(6, types["round"].GetProperty("radius").GetDouble());
        Assert.False(types["flow"].TryGetProperty("radius", out _));
    }

    [Fact]
    public void AMarkerSizeGivesTheMarkersAndTheEndsOfTheLine()
    {
        var diagram = new Diagram(new DiagramSchema
        {
            NodeTypes = Schema.NodeTypes,
            LinkTypes = [new DiagramLinkType { Name = "plain" }, new DiagramLinkType { Name = "big", SourceMarker = DiagramMarker.Arrow, MarkerSize = 16 }]
        });
        diagram.Add(new DiagramNode { Id = "a", Type = "service", Bounds = new DiagramRect(0, 0, 80, 40) });
        diagram.Add(new DiagramNode { Id = "b", Type = "service", Bounds = new DiagramRect(300, 0, 80, 40) });
        diagram.Add(new DiagramNode { Id = "c", Type = "service", Bounds = new DiagramRect(0, 200, 80, 40) });
        diagram.Add(new DiagramNode { Id = "d", Type = "service", Bounds = new DiagramRect(300, 200, 80, 40) });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "big", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        diagram.Connect(new DiagramLink { Id = "cd", Type = "big", Source = new DiagramLinkEnd("c"), Target = new DiagramLinkEnd("d"), Look = new DiagramLinkLook { MarkerSize = 6.5 } });
        diagram.Connect(new DiagramLink { Id = "ad", Type = "plain", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("d") });
        diagram.Connect(new DiagramLink { Id = "bc", Type = "plain", Source = new DiagramLinkEnd("b"), Target = new DiagramLinkEnd("c"), Look = new DiagramLinkLook { MarkerSize = 0 } });

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        string[] marked = ["ab", "cd", "ad"];
        var sizes = marked.Select(x => Marker(cut, cut.Find($"g.mussel-diagram-link[data-id='{x}'] > path.mussel-diagram-link-line").GetAttribute("marker-end"))).Select(static x => (x.GetAttribute("markerWidth"), x.GetAttribute("markerHeight"), x.GetAttribute("viewBox"))).ToArray();
        Assert.Equal([("16", "16", "0 0 10 10"), ("6.5", "6.5", "0 0 10 10"), ("10", "10", "0 0 10 10")], sizes);
        Assert.False(cut.Find("g.mussel-diagram-link[data-id='bc'] > path.mussel-diagram-link-line").HasAttribute("marker-end"));
        Assert.Equal("M96,20L284,20", cut.Find("g.mussel-diagram-link[data-id='ab'] > path.mussel-diagram-link-line").GetAttribute("d"));
        var links = ((JsonElement)module.Invocations["attach"][0].Arguments[3]!).GetProperty("links").EnumerateArray().ToDictionary(static x => x.GetProperty("id").GetString()!);
        var types = ((JsonElement)module.Invocations["attach"][0].Arguments[4]!).GetProperty("linkTypes").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);
        Assert.Equal((16d, 6.5, 0d), (links["ab"].GetProperty("sourceCut").GetDouble(), links["cd"].GetProperty("targetCut").GetDouble(), links["bc"].GetProperty("targetCut").GetDouble()));
        Assert.Equal((16d, 10d), (types["big"].GetProperty("targetCut").GetDouble(), types["plain"].GetProperty("targetCut").GetDouble()));
        Assert.NotEqual(types["big"].GetProperty("targetMarker").GetString(), types["plain"].GetProperty("targetMarker").GetString());
    }

    [Fact]
    public async Task ACornerRadiusRoundsRectanglesOnlyAndReachesTheScript()
    {
        var diagram = new Diagram(new DiagramSchema
        {
            NodeTypes =
            [
                new DiagramNodeType { Name = "plain" },
                new DiagramNodeType { Name = "round", Look = new DiagramLook { CornerRadius = 8 } },
                new DiagramNodeType { Name = "pill", Look = new DiagramLook { CornerRadius = 100 } },
                new DiagramNodeType { Name = "oval", Look = new DiagramLook { Shape = DiagramShape.Ellipse, CornerRadius = 8 } }
            ],
            GroupTypes = [new DiagramGroupType { Name = "zone", Collapsible = true, Look = new DiagramLook { CornerRadius = 30 } }]
        });
        foreach (var (id, y) in new[] { ("plain", 0d), ("round", 100d), ("pill", 200d), ("oval", 300d) })
        {
            diagram.Add(new DiagramNode { Id = id, Type = id, Bounds = new DiagramRect(0, y, 80, 40) });
        }

        var zone = new DiagramGroup { Id = "zone", Type = "zone", Bounds = new DiagramRect(200, 0, 300, 200) };
        diagram.Add(zone);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal([null, "8", "20", "40", "30"], diagram.Snapshot.Nodes.Select(static x => x.Id).Append("zone").Select(Radius));

        await cut.InvokeAsync(() =>
        {
            diagram.Replace((DiagramNode)diagram.Find("pill")! with { Bounds = new DiagramRect(0, 200, 30, 90) });
            diagram.Replace(zone with { Collapsed = true });
        });
        Assert.Equal(("15", "20"), (Radius("pill"), Radius("zone")));

        var boxes = ((JsonElement)module.Invocations["attach"][0].Arguments[3]!).GetProperty("boxes");
        var types = ((JsonElement)module.Invocations["attach"][0].Arguments[4]!).GetProperty("types");
        Assert.Equal([("oval", null), ("pill", 100), ("plain", null), ("round", 8), ("zone", 30)], Values(boxes, "id").Order());
        Assert.Equal([("oval", null), ("pill", 100), ("plain", null), ("round", 8), ("zone", 30)], Values(types, "name").Order());

        string? Radius(string id) => cut.Find($"g[data-id='{id}'] > .mussel-diagram-shape").GetAttribute("rx");

        static IEnumerable<(string? Name, double? Radius)> Values(JsonElement list, string name) =>
            list.EnumerateArray().Select(x => (x.GetProperty(name).GetString(), x.TryGetProperty("radius", out var radius) ? radius.GetDouble() : (double?)null));
    }

    private static IElement Marker(IRenderedComponent<MusselDiagramView> cut, string? reference)
    {
        Assert.NotNull(reference);
        return cut.Find($"defs > marker#{reference["url(#".Length..^1]}");
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode
        {
            Id = "a",
            Type = "service",
            Bounds = new DiagramRect(0, 0, 80, 40),
            Label = "A",
            Look = new DiagramBoxLook { Fill = "#e3f2fd", Stroke = "#1e88e5", StrokeWidth = 2, Dash = DiagramDash.Dotted, TextColor = "#0d47a1" }
        });
        diagram.Add(new DiagramNode { Id = "b", Type = "service", Bounds = new DiagramRect(300, 0, 80, 40), Label = "B" });
        diagram.Connect(new DiagramLink
        {
            Id = "ab",
            Type = "flow",
            Source = new DiagramLinkEnd("a"),
            Target = new DiagramLinkEnd("b"),
            Look = new DiagramLinkLook { Stroke = "#e53935", StrokeWidth = 3, Dash = DiagramDash.Solid, SourceMarker = DiagramMarker.Diamond, TargetMarker = DiagramMarker.None, Form = DiagramLineForm.Straight }
        });
        diagram.Connect(new DiagramLink { Id = "ba", Type = "flow", Source = new DiagramLinkEnd("b"), Target = new DiagramLinkEnd("a") });
        return diagram;
    }
}
