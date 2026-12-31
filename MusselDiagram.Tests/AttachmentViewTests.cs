namespace MusselDiagram;

using AngleSharp.Dom;

using MusselDiagram.Internal;

public sealed class AttachmentViewTests : BunitContext
{
    private const string Light = "<rect width=\"24\" height=\"24\"/>";

    private const string Dark = "<circle cx=\"12\" cy=\"12\" r=\"8\"/>";

    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "gateway", Size = new DiagramSize(40, 40), Attachable = true, Look = new DiagramLook { Icon = "test:cloud" } },
            new DiagramNodeType { Name = "server", Look = new DiagramLook { Icon = "test:plain" } }
        ],
        GroupTypes = [new DiagramGroupType { Name = "vpc", Look = new DiagramLook { Icon = "test:cloud" } }],
        IconSets = [new DiagramIconSet { Prefix = "test", Icons = [new DiagramIcon { Id = "cloud", Body = Light, DarkBody = Dark }, new DiagramIcon { Id = "plain", Body = Light }] }]
    };

    public AttachmentViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void TheScriptTablesCarryTheAttachmentAndTheTypes()
    {
        var diagram = CreateDiagram();

        var table = ScriptJson.ToElement(ScriptTables.Build(diagram.Snapshot.Version, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index)));
        var schema = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(diagram.Index, "attach", true), MusselDiagramOptions.Default));

        var boxes = table.GetProperty("boxes").EnumerateArray().ToDictionary(static x => x.GetProperty("id").GetString()!);
        var attachment = boxes["gw"].GetProperty("attachment");
        Assert.Equal(("top", 0.5), (attachment.GetProperty("side").GetString(), attachment.GetProperty("ratio").GetDouble()));
        Assert.False(boxes["gw"].GetProperty("resizable").GetBoolean());
        Assert.False(boxes["a"].TryGetProperty("attachment", out _));
        Assert.True(boxes["a"].GetProperty("resizable").GetBoolean());
        var types = schema.GetProperty("types").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);
        Assert.Equal((true, true), (types["gateway"].GetProperty("attachable").GetBoolean(), types["gateway"].GetProperty("darkIcon").GetBoolean()));
        Assert.Equal((false, false), (types["server"].GetProperty("attachable").GetBoolean(), types["server"].GetProperty("darkIcon").GetBoolean()));
    }

    [Fact]
    public void IconsWithADarkFormAreDrawnTwice()
    {
        var overlays = new Dictionary<string, DiagramOverlay> { ["a"] = new() { Badges = [new DiagramBadge { Icon = "test:cloud", Text = "1" }] } };
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.Overlays, overlays));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, cut.Instance));
        var id = cut.Instance.RenderContext.FindIconId("test:cloud");

        Assert.Equal([("mussel-diagram-icon mussel-diagram-icon-light", $"#{id}"), ("mussel-diagram-icon mussel-diagram-icon-dark", $"#{id}-dark")], Uses(cut.FindAll("g.mussel-diagram-node[data-id='gw'] use")));
        Assert.Equal([("mussel-diagram-icon mussel-diagram-icon-light", $"#{id}"), ("mussel-diagram-icon mussel-diagram-icon-dark", $"#{id}-dark")], Uses(cut.FindAll("g.mussel-diagram-group[data-id='vpc'] use")));
        Assert.Equal([("mussel-diagram-badge-icon mussel-diagram-icon-light", $"#{id}"), ("mussel-diagram-badge-icon mussel-diagram-icon-dark", $"#{id}-dark")], Uses(cut.FindAll("use.mussel-diagram-badge-icon")));
        Assert.Equal([("mussel-diagram-icon-light", $"#{id}"), ("mussel-diagram-icon-dark", $"#{id}-dark")], Uses(palette.FindAll(".mussel-diagram-palette-item[data-mussel-type='gateway'] use")));
        Assert.Equal(["mussel-diagram-icon"], cut.FindAll("g.mussel-diagram-node[data-id='a'] use").Select(static x => x.GetAttribute("class")));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find($"defs > symbol[id='{id}-dark'] circle")));
        Assert.NotNull(cut.Find($"defs > symbol[id='{id}'] rect"));
    }

    [Fact]
    public async Task TheDarkFormIsReadWithTheLightOne()
    {
        var reads = new List<string>();
        var schema = Schema with
        {
            IconSets = [new DiagramIconSet { Prefix = "test", Icons = [new DiagramIcon { Id = "cloud", Load = Read("light", Light, reads), DarkLoad = Read("dark", Dark, reads) }] }]
        };
        var diagram = new Diagram(schema);
        diagram.Add(new DiagramNode { Id = "gw", Type = "gateway", Bounds = new DiagramRect(0, 0, 40, 40) });

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var id = cut.Instance.RenderContext.FindIconId("test:cloud");

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Find($"defs > symbol[id='{id}-dark'] circle")));
        Assert.NotNull(cut.Find($"defs > symbol[id='{id}'] rect"));
        Assert.Equal(["dark", "light"], reads.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("faulted")]
    [InlineData("thrown")]
    [InlineData("invalid")]
    public async Task TheLightFormStandsInForADarkFormThatCannotBeRead(string failure)
    {
        Func<CancellationToken, Task<string?>>? load = failure switch
        {
            "missing" => static _ => Task.FromResult<string?>(null),
            "faulted" => static _ => Task.FromException<string?>(new IOException("faulted")),
            "thrown" => static _ => throw new IOException("thrown"),
            _ => null
        };
        var icon = new DiagramIcon { Id = "cloud", Body = Light, DarkLoad = load, DarkBody = load is null ? "<rect" : null };
        var schema = Schema with { IconSets = [new DiagramIconSet { Prefix = "test", Icons = [icon] }] };
        var diagram = new Diagram(schema);
        diagram.Add(new DiagramNode { Id = "gw", Type = "gateway", Bounds = new DiagramRect(0, 0, 40, 40) });

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var id = cut.Instance.RenderContext.FindIconId("test:cloud");

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Find($"defs > symbol[id='{id}-dark'] rect")));
        Assert.NotNull(cut.Find($"defs > symbol[id='{id}'] rect"));
        Assert.Equal([("mussel-diagram-icon mussel-diagram-icon-light", $"#{id}"), ("mussel-diagram-icon mussel-diagram-icon-dark", $"#{id}-dark")], Uses(cut.FindAll("g.mussel-diagram-node[data-id='gw'] use")));
    }

    [Fact]
    public async Task MovesCanAttachAndDetach()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var attached = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["free"], new DiagramPoint(0, 0), true, "vpc", null, cut.Instance.ScriptVersion, 0, new DiagramAttachment(DiagramSide.Right, 0.5)));
        var refused = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(0, 0), false, null, null, cut.Instance.ScriptVersion, attached.Rejections, new DiagramAttachment(DiagramSide.Right, 0.5)));
        var detached = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["gw"], new DiagramPoint(0, 100), false, null, null, cut.Instance.ScriptVersion, refused.Rejections));

        Assert.True(attached.Accepted);
        Assert.False(refused.Accepted);
        Assert.True(detached.Accepted);
        Assert.Equal(("vpc", new DiagramAttachment(DiagramSide.Right, 0.5), new DiagramRect(380, 80, 40, 40)), State(diagram, "free"));
        Assert.Equal(("vpc", null, new DiagramRect(40, 80, 100, 50)), State(diagram, "a"));
        Assert.Equal(("vpc", null, new DiagramRect(180, 80, 40, 40)), State(diagram, "gw"));

        diagram.Undo();
        Assert.Equal(("vpc", new DiagramAttachment(DiagramSide.Top, 0.5), new DiagramRect(180, -20, 40, 40)), State(diagram, "gw"));
    }

    [Fact]
    public async Task DropsCanAttach()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var dropped = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("gateway", new DiagramRect(0, 0, 40, 40), "vpc", null, null, cut.Instance.ScriptVersion, 0, new DiagramAttachment(DiagramSide.Bottom, 0.25)));
        var refused = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("server", new DiagramRect(0, 0, 100, 50), "vpc", null, null, cut.Instance.ScriptVersion, dropped.Rejections, new DiagramAttachment(DiagramSide.Bottom, 0.25)));

        Assert.True(dropped.Accepted);
        Assert.False(refused.Accepted);
        var node = Assert.Single(diagram.Snapshot.Nodes, static x => x.Attachment == new DiagramAttachment(DiagramSide.Bottom, 0.25));
        Assert.Equal(("gateway", "vpc", new DiagramRect(80, 180, 40, 40)), (node.Type, node.ParentId, node.Bounds));
        Assert.Equal(4, diagram.Snapshot.Nodes.Length);
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 200) });
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(40, 80, 100, 50), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "gw", Type = "gateway", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "vpc", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        diagram.Add(new DiagramNode { Id = "free", Type = "gateway", Bounds = new DiagramRect(600, 0, 40, 40) });
        return diagram;
    }

    private static (string? Parent, DiagramAttachment? Attachment, DiagramRect Bounds) State(Diagram diagram, string id) =>
        diagram.Find(id) is DiagramNode node ? (node.ParentId, node.Attachment, node.Bounds) : default;

    private static List<(string? Class, string? Href)> Uses(IEnumerable<IElement> uses) =>
        [.. uses.Select(static x => (x.GetAttribute("class"), x.GetAttribute("href")))];

    private static Func<CancellationToken, Task<string?>> Read(string name, string body, List<string> reads) =>
        _ =>
        {
            reads.Add(name);
            return Task.FromResult<string?>($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\">{body}</svg>");
        };
}
