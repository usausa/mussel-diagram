namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public sealed class PaletteItemViewTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "server", DisplayName = "Server", Category = "Compute", CreateContent = static context => new DiagramContent { Label = $"Server {context.Snapshot.Nodes.Length + 1}" } },
            new DiagramNodeType { Name = "queue", MaxCount = 2 },
            new DiagramNodeType { Name = "bolt", Look = new DiagramLook { Icon = "set:bolt" } },
            new DiagramNodeType { Name = "leaf", InPalette = false, Look = new DiagramLook { Icon = "set:leaf" } }
        ],
        GroupTypes = [new DiagramGroupType { Name = "vpc" }, new DiagramGroupType { Name = "servers", AllowedChildren = ["server"] }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        Categories = [new DiagramCategory { Name = "Compute" }],
        IconSets = [new DiagramIconSet { Prefix = "set", Icons = [new DiagramIcon { Id = "bolt", Body = "<path d=\"M0 0h24v24z\"/>", Width = 24, Height = 24 }, new DiagramIcon { Id = "leaf", Body = "<path d=\"M1 2h3v4z\"/>", Width = 24, Height = 24 }] }]
    };

    private readonly BunitJSModuleInterop module;

    private readonly BunitJSModuleInterop controller;

    private readonly BunitJSModuleInterop source;

    public PaletteItemViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
        controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
        source = module.SetupModule("attachSource", static _ => true);
        source.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task TheSelectionBecomesAnItemWithItsLinks()
    {
        var diagram = CreateDiagram();
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        Assert.Null(view.Instance.CreatePaletteItem("Nothing"));

        await view.InvokeAsync(() => view.Instance.SelectAsync(["a", "b"]));
        var item = view.Instance.CreatePaletteItem("Pair")!;

        Assert.Equal("Pair", item.Name);
        Assert.Equal(["a", "b", "link"], item.Elements.Select(static x => x.Id));
        Assert.All(item.Elements.OfType<DiagramBox>(), static x => Assert.Null(x.ParentId));
        Assert.Equal(4, diagram.Snapshot.Elements.Count);
    }

    [Fact]
    public void ItemsAreListedAfterTheTypesOfTheirCategoryAndFoundByTheSameSearch()
    {
        var view = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)));
        DiagramPaletteItem[] items =
        [
            Pair("web") with { Name = "Web pair", Category = "Compute", Description = "Two servers" },
            Pair("own") with { Category = "Mine" },
            new() { Id = "plain", Name = "plain", Elements = [new DiagramGroup { Id = "group", Type = "vpc", Bounds = new DiagramRect(0, 0, 200, 200) }, Node("inner", 20, 40, "server") with { ParentId = "group" }] },
            new() { Id = "old", Name = "Old", Elements = [Node("x", 0, 0, "gone"), Node("y", 0, 0, "lost") with { Data = 1 }] },
            Pair("cut") with { Elements = [.. Pair("cut").Elements, new DiagramLink { Id = "wire", Type = "wire", Source = new DiagramLinkEnd("cut-a"), Target = new DiagramLinkEnd("cut-b") }] },
            new() { Id = "broken", Name = "Broken", Elements = [new DiagramLink { Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") }] }
        ];
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(p => p.Items, items));

        Assert.Equal(["queue", "bolt", "vpc", "servers", "plain", "Old", "cut", "Broken", "Compute", "Server", "Web pair", "Mine", "own"], Labels(palette));
        Assert.Equal(["Web pair\nTwo servers"], palette.FindAll("[title^=Web]").Select(static x => x.GetAttribute("title")));
        var old = palette.Find("[title^=Old]");
        Assert.Equal("Old\nThe type 'gone' isn't registered.\nThe type 'lost' isn't registered.", old.GetAttribute("title"));
        Assert.Equal([true, true, true, false], new[] { old, palette.Find("[title^=cut]"), palette.Find("[title=Broken]"), palette.Find("[title=plain]") }.Select(static x => x.HasAttribute("data-disabled")));
        Assert.Null(old.GetAttribute("data-mussel-item"));
        Assert.Equal("""{"id":"web","x":10,"y":20,"w":300,"h":50,"types":["server","queue"],"roots":2,"counts":{"queue":1}}""", palette.Find("[title^=Web]").GetAttribute("data-mussel-item"));
        Assert.Null(palette.Find("[title^=Web]").GetAttribute("data-mussel-type"));
        Assert.Contains("\"types\":[\"vpc\"],\"roots\":1", palette.Find("[title=plain]").GetAttribute("data-mussel-item"), StringComparison.Ordinal);

        palette.Find("input").Input("compute");
        Assert.Equal(["Compute", "Server", "Web pair"], Labels(palette));
        palette.Find("input").Input("web pair");
        Assert.Equal(["Compute", "Web pair"], Labels(palette));
        palette.Find("input").Input("servers");
        Assert.Equal(["servers"], Labels(palette));

        palette.Find("input").Input(string.Empty);
        palette.Render(static parameters => parameters.Add(static p => p.Categories, ["Mine"]));
        Assert.Equal(["Mine", "own"], Labels(palette));
    }

    [Fact]
    public void TheIconOfAnItemShowsItsOnlyElementOrTheOutlinesOfAll()
    {
        var view = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)));
        DiagramPaletteItem[] items =
        [
            new() { Id = "icon", Name = "icon", Elements = [Node("a", 0, 0, "bolt")] },
            new() { Id = "look", Name = "look", Elements = [Node("a", 0, 0, "server") with { Look = new DiagramBoxLook { Fill = "#ff0000" } }] },
            new() { Id = "two", Name = "two", Elements = [Node("a", 0, 0, "server"), Node("b", 100, 50, "server")] }
        ];
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(p => p.Items, items));

        Assert.NotNull(palette.Find("[title=icon] use"));
        Assert.Contains("#ff0000", palette.Find("[title=look] rect").GetAttribute("style"), StringComparison.Ordinal);
        Assert.Equal("M2,7h10v5h-10zM12,12h10v5h-10z", palette.Find("[title=two] path").GetAttribute("d"));
    }

    [Fact]
    public async Task ADroppedItemIsPastedWhereItWasShown()
    {
        var diagram = CreateDiagram();
        var pasted = new List<DiagramPastedEventArgs>();
        var dropped = 0;
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Pasted, pasted.Add)
            .Add(p => p.Dropped, _ => dropped++));
        Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(p => p.Items, [Pair("web")]));

        var result = await view.InvokeAsync(() => view.Instance.CommitItemDropAsync("web", new DiagramPoint(103, 207), "vpc", view.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        var args = Assert.Single(pasted);
        Assert.False(args.IsDuplicate);
        Assert.Equal(0, dropped);
        var boxes = args.Elements.OfType<DiagramBox>().ToList();
        Assert.Equal([new DiagramRect(103, 207, 100, 50), new DiagramRect(303, 207, 100, 50)], boxes.Select(static x => x.Bounds));
        Assert.All(boxes, static x => Assert.Equal("vpc", x.ParentId));
        Assert.Equal(boxes.Select(static x => x.Id), view.Instance.SelectedIds);
        Assert.Empty(view.Instance.Recent);
        diagram.Undo();
        Assert.Equal(4, diagram.Snapshot.Elements.Count);
    }

    [Fact]
    public async Task ItemsAreRefusedByTheRulesOfPasting()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "servers", Type = "servers", Bounds = new DiagramRect(0, 500, 400, 200) });
        diagram.Add(new DiagramGroup { Id = "locked", Type = "vpc", Bounds = new DiagramRect(500, 500, 400, 200), Locked = true });
        var rejected = new List<DiagramReasonKind>();
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.CommitRejected, x => rejected.Add(x.Reason.Kind)));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(p => p.Items, [Pair("web")]));
        var version = diagram.Snapshot.Version;

        await DropAsync("servers");
        await DropAsync("locked");
        await DropAsync(null, "none");
        view.Render(static parameters => parameters.Add(static p => p.DropEnabled, false));
        await DropAsync(null);
        view.Render(static parameters => parameters.Add(static p => p.DropEnabled, true).Add(static p => p.ReadOnly, true));
        await DropAsync(null);
        view.Render(static parameters => parameters.Add(static p => p.ReadOnly, false));
        Assert.Equal(version, diagram.Snapshot.Version);
        diagram.Add(Node("q", 0, 900, "queue"));
        diagram.Add(Node("r", 200, 900, "queue"));
        await DropAsync(null);
        await palette.InvokeAsync(palette.Instance.DisposeAsync);
        await DropAsync(null);

        Assert.Equal([DiagramReasonKind.Nesting, DiagramReasonKind.Nesting, DiagramReasonKind.Changed, DiagramReasonKind.Permission, DiagramReasonKind.Permission, DiagramReasonKind.Count, DiagramReasonKind.Changed], rejected);

        Task DropAsync(string? parentId, string id = "web") =>
            view.InvokeAsync(() => view.Instance.CommitItemDropAsync(id, default, parentId, view.Instance.ScriptVersion, rejected.Count));
    }

    [Fact]
    public async Task TheToolPlacesAnItemOfThePalette()
    {
        var item = Pair("web");
        var items = new List<DiagramPaletteItem?>();
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, new Diagram(Schema))
            .Add(p => p.PlacingItemChanged, items.Add));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(p => p.Items, [item]));

        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, null, "web", 1));
        Assert.Equal(("web", null), SentPlacing());
        Assert.Equal("web", palette.Find("[data-placing]").GetAttribute("title"));

        palette.Render(static parameters => parameters.Add(static p => p.Items, null));
        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(false, null, "web", 2));
        Assert.Equal(("web", null), SentPlacing());
        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, "queue", null, 3));
        Assert.Equal((null, "queue"), SentPlacing());
        Assert.Equal([item, null], items);

        view.Render(parameters => parameters.Add(static p => p.PlacingItem, Pair("own")));
        Assert.Equal(("own", "queue"), SentPlacing());
        Assert.Empty(palette.FindAll("[data-placing]"));
        view.Render(static parameters => parameters.Add(static p => p.PlacingType, "server"));
        Assert.Equal((null, "server"), SentPlacing());
        Assert.Equal("server", palette.Find("[data-placing]").GetAttribute("data-mussel-type"));

        (string? Item, string? Type) SentPlacing()
        {
            var options = Assert.IsType<JsonElement>(controller.Invocations["setOptions"][^1].Arguments[0]);
            return (options.TryGetProperty("placingItem", out var sent) ? sent.GetProperty("id").GetString() : null, options.TryGetProperty("placingType", out var type) ? type.GetString() : null);
        }
    }

    [Fact]
    public async Task AnItemReplacedByAnotherWithItsIdPlacesTheNewOne()
    {
        var diagram = new Diagram(Schema);
        var items = new List<DiagramPaletteItem?>();
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.PlacingItemChanged, items.Add));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(static p => p.Items, [Pair("web")]));
        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, null, "web", 1));
        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(false, null, "web", 2));

        var changed = new DiagramPaletteItem { Id = "web", Name = "web", Elements = [Node("only", 0, 0, "bolt")] };
        palette.Render(parameters => parameters.Add(static p => p.Items, [changed]));
        await palette.InvokeAsync(() => palette.Instance.ShowPreview(null, "web", 1));
        Assert.Equal("only", palette.Find(".mussel-diagram-palette-preview [data-id]").GetAttribute("data-id"));
        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, null, "web", 3));
        await view.InvokeAsync(() => view.Instance.CommitItemDropAsync("web", default, null, view.Instance.ScriptVersion, 0));

        Assert.Equal("bolt", Assert.Single(diagram.Snapshot.Nodes).Type);
        Assert.Same(changed, items[^1]);
    }

    [Fact]
    public async Task TheScriptGetsTheNewItemWhileTheToolPlacesIt()
    {
        var view = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(static p => p.Items, [Pair("web")]));
        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, null, "web", 1));
        Assert.Equal(300, SentWidth());
        var renders = view.RenderCount;

        palette.Render(static parameters => parameters.Add(static p => p.Categories, null));
        Assert.Equal(renders, view.RenderCount);
        palette.Render(static parameters => parameters.Add(static p => p.Items, [new DiagramPaletteItem { Id = "web", Name = "web", Elements = [Node("only", 0, 0, "bolt")] }]));
        Assert.Equal(100, SentWidth());

        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(false, null, "web", 2));
        renders = view.RenderCount;
        palette.Render(static parameters => parameters.Add(static p => p.Items, [Pair("web")]));
        Assert.Equal(renders, view.RenderCount);

        double SentWidth() =>
            Assert.IsType<JsonElement>(controller.Invocations["setOptions"][^1].Arguments[0]).GetProperty("placingItem").GetProperty("w").GetDouble();
    }

    [Fact]
    public void AnItemThatCannotBePlacedDoesNotLeaveTheTypeBeforeIt()
    {
        var view = Render<MusselDiagramView>(static parameters => parameters
            .Add(static p => p.Diagram, new Diagram(Schema))
            .Add(static p => p.Tool, DiagramTool.Place));
        view.Render(static parameters => parameters.Add(static p => p.PlacingType, "server"));
        Assert.Equal("server", Sent("placingType"));

        view.Render(static parameters => parameters.Add(static p => p.PlacingItem, new DiagramPaletteItem { Id = "odd", Name = "odd", Elements = [Node("x", 0, 0, "gone")] }));

        Assert.Null(Sent("placingType"));
        Assert.Null(Sent("placingItem"));

        string? Sent(string name) =>
            Assert.IsType<JsonElement>(controller.Invocations["setOptions"][^1].Arguments[0]).TryGetProperty(name, out var value) ? value.ToString() is { Length: > 0 } text ? text : null : null;
    }

    [Fact]
    public void AnItemWhoseDataCannotBeConvertedIsDisabled()
    {
        var schema = Schema with
        {
            NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "count", DataType = JsonMetadataServices.CreateValueInfo<int>(JsonSerializerOptions.Default, JsonMetadataServices.Int32Converter) }],
            Renames = ImmutableDictionary<string, string>.Empty.Add("old", "count")
        };
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, new Diagram(schema)));

        var palette = Render<MusselDiagramPalette>(parameters => parameters
            .Add(p => p.View, view.Instance)
            .Add(static p => p.Items, [new DiagramPaletteItem { Id = "odd", Name = "odd", Elements = [Node("x", 0, 0, "old") with { Data = new Version(1, 0) }] }]));

        Assert.True(palette.Find(".mussel-diagram-palette-item[title=\"odd\"]").HasAttribute("data-disabled"));
    }

    [Fact]
    public async Task ThePreviewOfAnotherViewIsPlacedThoughItsNumberIsTheSame()
    {
        var first = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)));
        var second = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, first.Instance));
        await palette.InvokeAsync(() => palette.Instance.ShowPreview("server", null, 1));
        Assert.Single(source.Invocations["placePreview"]);

        palette.Render(parameters => parameters.Add(p => p.View, second.Instance));
        Assert.Empty(palette.FindAll(".mussel-diagram-palette-preview"));
        await palette.InvokeAsync(() => palette.Instance.ShowPreview("server", null, 1));

        Assert.Equal(2, source.Invocations["placePreview"].Count);
    }

    [Fact]
    public async Task ThePreviewDrawsTheElementsAsTheViewDoes()
    {
        var view = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)).AddUnmatched("class", "mine"));
        var item = Pair("web");
        var linked = item with { Elements = [.. item.Elements, new DiagramLink { Id = "l", Type = "arrow", Source = new DiagramLinkEnd("web-a"), Target = new DiagramLinkEnd("web-b"), Look = new DiagramLinkLook { Stroke = "#123456" } }] };
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(p => p.Items, [linked]));
        Assert.Empty(palette.FindAll(".mussel-diagram-palette-preview"));
        Assert.Equal(3, module.Invocations["attachSource"][0].Arguments.Count);

        await palette.InvokeAsync(() => palette.Instance.ShowPreview("server", null, 1));
        Assert.True(palette.Find(".mussel-diagram-palette-preview").HasAttribute("inert"));
        Assert.Equal("Server 1", palette.Find(".mussel-diagram-palette-preview .mine[data-attached] .mussel-diagram-node text").GetAttribute("data-label"));
        Assert.Equal(1, source.Invocations["placePreview"][^1].Arguments[0]);

        await palette.InvokeAsync(() => palette.Instance.ShowPreview("bolt", null, 2));
        Assert.Equal("bolt", palette.Find(".mussel-diagram-palette-preview [data-id]").GetAttribute("data-type"));
        Assert.NotEmpty(view.FindAll("symbol"));

        await palette.InvokeAsync(() => palette.Instance.ShowPreview(null, "web", 3));
        Assert.Equal(["l", "web-a", "web-b"], palette.FindAll(".mussel-diagram-palette-preview [data-id]").Select(static x => x.GetAttribute("data-id")));
        Assert.Contains("#123456", view.Markup, StringComparison.Ordinal);
        palette.Render();
        Assert.Equal(3, source.Invocations["placePreview"].Count);

        await palette.InvokeAsync(() => palette.Instance.ShowPreview(null, null, 4));
        Assert.Empty(palette.FindAll(".mussel-diagram-palette-preview"));
        Assert.Equal(3, source.Invocations["placePreview"].Count);
        Assert.Empty(view.FindAll(".mussel-diagram-node"));

        Assert.DoesNotContain("M1 2h3v4z", view.Markup, StringComparison.Ordinal);
        palette.Render(static parameters => parameters.Add(static p => p.Items, [new DiagramPaletteItem { Id = "leaves", Name = "leaves", Elements = [Node("a", 0, 0, "leaf"), Node("b", 200, 0, "server")] }]));
        await palette.InvokeAsync(() => palette.Instance.ShowPreview(null, "leaves", 5));
        Assert.Contains("M1 2h3v4z", view.Markup, StringComparison.Ordinal);
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 500, 400) });
        diagram.Add(Node("a", 20, 40, "server") with { ParentId = "vpc" });
        diagram.Add(Node("b", 220, 40, "server") with { ParentId = "vpc" });
        diagram.Connect(new DiagramLink { Id = "link", Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        return diagram;
    }

    private static DiagramPaletteItem Pair(string id) =>
        new() { Id = id, Name = id, Elements = [Node($"{id}-a", 10, 20, "server"), Node($"{id}-b", 210, 20, "queue")] };

    private static DiagramNode Node(string id, double x, double y, string type) =>
        new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, 100, 50) };

    private static IEnumerable<string> Labels(IRenderedComponent<MusselDiagramPalette> palette) =>
        palette.FindAll(".mussel-diagram-palette-header, .mussel-diagram-palette-name").Select(static x => x.TextContent);
}
