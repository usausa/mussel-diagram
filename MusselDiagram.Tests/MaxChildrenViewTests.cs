namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class MaxChildrenViewTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "person", Attachable = true }],
        GroupTypes = [new DiagramGroupType { Name = "room" }, new DiagramGroupType { Name = "seat", MaxChildren = 1 }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        DefaultLinkType = "arrow"
    };

    private readonly Diagram diagram = new(Schema);

    private readonly List<DiagramReasonKind> rejected = [];

    public MaxChildrenViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        diagram.Add(new DiagramGroup { Id = "seat", Type = "seat", Bounds = new DiagramRect(0, 0, 200, 200) });
        diagram.Add(new DiagramGroup { Id = "empty", Type = "seat", Bounds = new DiagramRect(300, 0, 200, 200) });
        diagram.Add(new DiagramGroup { Id = "room", Type = "room", Bounds = new DiagramRect(600, 0, 200, 200) });
        diagram.Add(Person("a", "seat"));
        diagram.Add(Person("b", null));
        diagram.Add(Person("c", null));
    }

    [Fact]
    public async Task MovesIntoAFullGroupAreRejected()
    {
        var cut = RenderView();

        Assert.False(await MoveAsync(["b"], true, "seat"));
        Assert.False(await MoveAsync(["b", "c"], true, "empty"));
        Assert.True(await MoveAsync(["b", "c"], true, "room"));
        Assert.True(await MoveAsync(["a"], true, "seat"));
        Assert.True(await MoveAsync(["a"], false, null));
        Assert.True(await MoveAsync(["b"], true, "empty"));
        Assert.False(await MoveAsync(["c"], true, "empty", new DiagramAttachment(DiagramSide.Left, 0.5)));
        Assert.Equal([DiagramReasonKind.Nesting, DiagramReasonKind.Nesting, DiagramReasonKind.Nesting], rejected);

        async Task<bool> MoveAsync(string[] ids, bool reparent, string? parentId, DiagramAttachment? attachment = null) =>
            (await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(ids, new DiagramPoint(1, 0), reparent, parentId, null, cut.Instance.ScriptVersion, rejected.Count, attachment)).ConfigureAwait(true)).Accepted;
    }

    [Fact]
    public async Task AFullGroupThatIsOverItsLimitKeepsItsElements()
    {
        diagram.Add(Person("d", "seat"));
        var cut = RenderView();

        var result = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a", "d"], new DiagramPoint(1, 0), true, "seat", null, cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
    }

    [Fact]
    public async Task DropsAndPlacesIntoAFullGroupAreRejected()
    {
        var cut = RenderView();
        var bounds = new DiagramRect(20, 40, 80, 40);

        Assert.False((await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("person", bounds, "seat", null, null, cut.Instance.ScriptVersion, rejected.Count))).Accepted);
        Assert.False((await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("person", bounds, "seat", new DiagramLinkEnd("b"), "arrow", cut.Instance.ScriptVersion, rejected.Count))).Accepted);
        Assert.True((await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("person", bounds, "empty", null, null, cut.Instance.ScriptVersion, rejected.Count))).Accepted);
        Assert.False((await cut.InvokeAsync(() => cut.Instance.CommitPlaceAsync("person", bounds, "empty", new DiagramLinkEnd("b"), "arrow", cut.Instance.ScriptVersion, rejected.Count))).Accepted);
        Assert.Equal([DiagramReasonKind.Nesting, DiagramReasonKind.Nesting, DiagramReasonKind.Nesting], rejected);
    }

    [Fact]
    public void TheScriptGetsTheLimitOfAGroupType()
    {
        var tables = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(diagram.Index, "limit", true), MusselDiagramOptions.Default));
        var types = tables.GetProperty("types").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!, StringComparer.Ordinal);

        Assert.Equal(1, types["seat"].GetProperty("maxChildren").GetInt32());
        Assert.False(types["room"].TryGetProperty("maxChildren", out _));
    }

    private IRenderedComponent<MusselDiagramView> RenderView() =>
        Render<MusselDiagramView>(parameters => parameters.Add(p => p.Diagram, diagram).Add(p => p.CommitRejected, x => rejected.Add(x.Reason.Kind)));

    private static DiagramNode Person(string id, string? parentId) =>
        new() { Id = id, Type = "person", Bounds = new DiagramRect(20, 40, 80, 40), ParentId = parentId };
}
