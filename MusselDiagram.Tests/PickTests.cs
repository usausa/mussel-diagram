namespace MusselDiagram;

using System.Text.Json;

using MusselDiagram.Internal;

public sealed class PickTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "box", ConnectsAsWhole = true }],
        GroupTypes = [new DiagramGroupType { Name = "area", Collapsible = true }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }]
    };

    private readonly BunitJSModuleInterop controller;

    private readonly CancellationTokenSource source = new();

    private static CancellationToken Cancel => Xunit.TestContext.Current.CancellationToken;

    public PickTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        controller = JSInterop.SetupModule("./_content/MusselDiagram/MusselDiagram.js").SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
    }

    protected override void Dispose(bool disposing)
    {
        source.Dispose();
        base.Dispose(disposing);
    }

    [Fact]
    public async Task TheIdOfTheChosenElementComesBackAndTheSelectionStays()
    {
        var cut = RenderView(CreateDiagram());
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b"]));

        var picked = Start(cut, static x => x is DiagramNode);
        Assert.Equal(["a", "b", "c"], Marked(cut));
        Assert.NotNull(cut.Find("svg.mussel-diagram-canvas").GetAttribute("data-picking"));
        var number = SentPicking();
        Assert.NotNull(number);

        await PressAsync(cut, "ab", number.Value);
        await PressAsync(cut, "missing", number.Value);
        Assert.False(picked.IsCompleted);

        await PressAsync(cut, "a", number.Value);
        Assert.Equal("a", await picked.ConfigureAwait(true));
        Assert.Equal(["b"], cut.Instance.SelectedIds);
        Assert.Empty(Marked(cut));
        Assert.Null(cut.Find("svg.mussel-diagram-canvas").GetAttribute("data-picking"));
        Assert.Null(cut.Find("svg.mussel-diagram-canvas").GetAttribute("data-highlighting"));
        Assert.Null(SentPicking());
    }

    [Theory]
    [InlineData("area", "c", "h")]
    [InlineData("area", "h", "h")]
    [InlineData("area", "a", null)]
    [InlineData("outer", "c", "g")]
    [InlineData("box", "c", "c")]
    [InlineData("arrow", "ab", "ab")]
    public async Task AnElementStandsForTheGroupItIsIn(string wanted, string pressed, string? expected)
    {
        var cut = RenderView(CreateDiagram());
        var picked = Start(cut, x => wanted == "outer" ? x.Id == "g" : x.Type == wanted);

        await PressAsync(cut, pressed, SentPicking()!.Value);

        Assert.Equal(expected is not null, picked.IsCompleted);
        Assert.Equal(expected, picked.IsCompleted ? await picked.ConfigureAwait(true) : null);
    }

    [Fact]
    public async Task AnotherPickEndsTheFormerOneAndItsLateAnswerIsNotUsed()
    {
        var cut = RenderView(CreateDiagram());
        var first = Start(cut, static x => x.Id == "a");
        var number = SentPicking()!.Value;
        var second = Start(cut, static x => (x.Id == "a") || (x.Id == "b"));

        Assert.Null(await first.ConfigureAwait(true));
        Assert.Equal(["a", "b"], Marked(cut));
        await PressAsync(cut, "a", number);
        Assert.False(second.IsCompleted);

        await PressAsync(cut, "b", SentPicking()!.Value);
        Assert.Equal("b", await second.ConfigureAwait(true));
    }

    [Theory]
    [InlineData("escape")]
    [InlineData("diagram")]
    [InlineData("dispose")]
    public async Task APickThatIsGivenUpReturnsNothing(string way)
    {
        var cut = RenderView(CreateDiagram());
        var picked = Start(cut, static _ => true);

        switch (way)
        {
            case "escape":
                await PressAsync(cut, null, SentPicking()!.Value);
                break;
            case "diagram":
                cut.Render(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
                break;
            default:
                await cut.InvokeAsync(async () => await cut.Instance.DisposeAsync().ConfigureAwait(true));
                Assert.Null(await cut.Instance.PickAsync(static _ => true, Cancel));
                break;
        }

        Assert.Null(await picked.ConfigureAwait(true));
        if (way != "dispose")
        {
            Assert.Empty(Marked(cut));
        }
    }

    [Fact]
    public async Task ACanceledTokenEndsThePick()
    {
        var cut = RenderView(CreateDiagram());
        var token = source.Token;
        var picked = Start(cut, static _ => true, token);
        Assert.NotEmpty(Marked(cut));

        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => picked);
        await cut.WaitForAssertionAsync(() => Assert.Empty(Marked(cut)));
        var next = Start(cut, static x => x.Id == "a");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cut.InvokeAsync(() => cut.Instance.PickAsync(static _ => true, token)));
        Assert.Equal(["a"], Marked(cut));
        Assert.False(next.IsCompleted);
    }

    [Fact]
    public async Task TheChoicesFollowTheDiagramAndWhatIsShown()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, highlighted: ["ab"], hidden: ["b"]);
        Assert.Equal(["ab"], Marked(RenderView(diagram, ["ab"])));
        var picked = Start(cut, static x => (x is DiagramNode) && (x.Id != "c"));
        Assert.Equal(["a"], Marked(cut));

        await cut.InvokeAsync(() => diagram.Add(new DiagramNode { Id = "later", Type = "box", Bounds = new DiagramRect(0, 300, 100, 50) }));
        await cut.InvokeAsync(() => diagram.Delete(["a"]));
        Assert.Equal(["later"], Marked(cut));
        await PressAsync(cut, "b", SentPicking()!.Value);
        Assert.False(picked.IsCompleted);

        await PressAsync(cut, "later", SentPicking()!.Value);
        Assert.Equal("later", await picked.ConfigureAwait(true));
    }

    [Fact]
    public async Task TheConditionIsAskedAgainWhenAnElementChanges()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram);
        var picked = Start(cut, static x => x is DiagramNode { Locked: true });
        Assert.Empty(Marked(cut));

        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("a")! with { Locked = true }));

        Assert.Equal(["a"], Marked(cut));
        cut.Render(static x => x.Add(static p => p.HiddenIds, ["a"]));
        await PressAsync(cut, "a", SentPicking()!.Value);
        Assert.False(picked.IsCompleted);
        cut.Render(static x => x.Add(static p => p.HiddenIds, null));
        Assert.Equal(["a"], Marked(cut));
    }

    [Fact]
    public async Task ThePickWorksInAReadOnlyViewWithoutSelection()
    {
        var cut = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.ReadOnly, true).Add(static p => p.SelectionEnabled, false));
        var picked = Start(cut, static x => x.Id == "a");

        await PressAsync(cut, "a", SentPicking()!.Value);

        Assert.Equal("a", await picked.ConfigureAwait(true));
    }

    [Fact]
    public async Task NothingIsDroppedFromOutsideWhileItWaits()
    {
        var cut = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.ExternalDataReceived, static _ => { }));
        var picked = Start(cut, static x => x.Id == "a");
        Assert.False(Sent("externalDrop"));
        Assert.True(Sent("dropEnabled"));

        await PressAsync(cut, "a", SentPicking()!.Value);

        Assert.Equal("a", await picked.ConfigureAwait(true));
        Assert.True(Sent("externalDrop"));

        bool Sent(string name) => ((JsonElement)controller.Invocations["setOptions"][^1].Arguments[0]!).GetProperty(name).GetBoolean();
    }

    private static Task<string?> Start(IRenderedComponent<MusselDiagramView> cut, Func<DiagramElement, bool> condition, CancellationToken? cancellationToken = null)
    {
        Task<string?>? picked = null;
        cut.InvokeAsync(() => picked = cut.Instance.PickAsync(condition, cancellationToken ?? Cancel));
        return picked!;
    }

    private static Task PressAsync(IRenderedComponent<MusselDiagramView> cut, string? id, int number) => cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnPickedAsync(id, number));

    private static IEnumerable<string> Marked(IRenderedComponent<MusselDiagramView> cut) => cut.FindAll("[data-highlighted]").Select(static x => x.GetAttribute("data-id")!).Order(StringComparer.Ordinal);

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(400, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "h", Type = "area", Bounds = new DiagramRect(450, 50, 300, 200), ParentId = "g" });
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "box", Bounds = new DiagramRect(0, 200, 100, 50) });
        diagram.Add(new DiagramNode { Id = "c", Type = "box", Bounds = new DiagramRect(500, 100, 100, 50), ParentId = "h" });
        diagram.Add(new DiagramLink { Id = "ab", Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        return diagram;
    }

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram, IReadOnlyCollection<string>? highlighted = null, IReadOnlyCollection<string>? hidden = null) =>
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.HighlightedIds, highlighted).Add(p => p.HiddenIds, hidden));

    private int? SentPicking()
    {
        var options = Assert.IsType<JsonElement>(controller.Invocations["setOptions"][^1].Arguments[0]);
        return options.TryGetProperty("picking", out var number) && (number.ValueKind == JsonValueKind.Number) ? number.GetInt32() : null;
    }
}
