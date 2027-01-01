namespace MusselDiagram;

using System.Text.Json;

using MusselDiagram.Internal;

public sealed class HiddenLimitTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "box", Attachable = true },
            new DiagramNodeType { Name = "few", MaxCount = 3 },
            new DiagramNodeType { Name = "plug", Ports = [new DiagramPortDefinition { Id = "in", Side = DiagramSide.Left, MaxLinks = 2 }, new DiagramPortDefinition { Id = "out", Side = DiagramSide.Right }] }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "area", Collapsible = true, MaxChildren = 4, Padding = new DiagramThickness(10, 10, 10, 10) },
            new DiagramGroupType { Name = "open", Collapsible = true }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        DefaultLinkType = "arrow"
    };

    private readonly BunitJSModuleInterop controller;

    public HiddenLimitTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        controller = JSInterop.SetupModule(MusselDiagramView.ModulePath).SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void WhatIsHiddenCountsWhereThereIsALimit()
    {
        Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.HiddenIds, ["a", "b", "p"]));

        var table = SentTable();
        Assert.Equal("""{"few":1}""", table.GetProperty("hiddenCounts").GetRawText());
        Assert.Equal((2, "[20,20,300,170]"), Limits(Box(table, "g")));
        Assert.Equal("""{"in":1}""", Box(table, "q").GetProperty("hiddenLinks").GetRawText());
        Assert.False(Box(table, "q").TryGetProperty("hiddenChildren", out _));
    }

    [Fact]
    public void AViewThatHidesNothingSendsNoCounts()
    {
        Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        var text = SentTable().GetRawText();
        Assert.DoesNotMatch("hidden[A-Z]", text);
    }

    [Fact]
    public void ACollapsedGroupCountsWithoutItsBounds()
    {
        var diagram = CreateDiagram();
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var table = SentTable();
        Assert.Equal("""{"few":1}""", table.GetProperty("hiddenCounts").GetRawText());
        Assert.Equal((3, null), Limits(Box(table, "g")));
    }

    [Fact]
    public void TheEnteredGroupCountsTheElementsOnItsFrame()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "edge", Type = "box", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.RootId, "g"));

        Assert.Equal((1, null), Limits(SentTable().GetProperty("root")));
    }

    [Theory]
    [InlineData("move", "g", 2, "[20,20,350,170]")]
    [InlineData("leave", "g", 1, "[20,20,120,70]")]
    [InlineData("enter", "h", 1, "[200,120,300,170]")]
    public async Task AChangeOfAHiddenChildIsSentWithItsGroup(string change, string id, int count, string bounds)
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, ["a", "b", "p"]));
        var sent = controller.Invocations["setTable"].Count;

        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("b")! with { ParentId = change == "move" ? "g" : "h", Bounds = new DiagramRect(change == "move" ? 250 : 200, 120, 100, 50) }));

        Assert.Equal(sent, controller.Invocations["setTable"].Count);
        Assert.Equal((count, bounds), Limits(Box(SentChanges(), id)));
    }

    [Fact]
    public async Task AHiddenLinkThatIsReconnectedIsSentWithItsEnds()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "r", Type = "plug", Bounds = new DiagramRect(600, 500, 100, 50) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, ["p"]));

        await cut.InvokeAsync(() => diagram.Reconnect("pq", DiagramLinkEndSide.Target, new DiagramLinkEnd("r", "in")));

        Assert.False(Box(SentChanges(), "q").TryGetProperty("hiddenLinks", out _));
        Assert.Equal("""{"in":1}""", Box(SentChanges(), "r").GetProperty("hiddenLinks").GetRawText());
    }

    [Fact]
    public async Task AHiddenElementThatTakesAnotherTypeIsCountedAgain()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, ["a", "b"]));
        var sent = controller.Invocations["setTable"].Count;

        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "a" }));
        Assert.Equal(sent, controller.Invocations["setTable"].Count);
        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("a")! with { Type = "few" }));

        Assert.Equal(sent + 1, controller.Invocations["setTable"].Count);
        Assert.Equal("""{"few":2}""", SentTable().GetProperty("hiddenCounts").GetRawText());
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "h", Type = "area", Bounds = new DiagramRect(0, 400, 400, 300) });
        Add("a", "box", 20, 20, "g");
        Add("b", "few", 200, 120, "g");
        Add("c", "box", 20, 200, "g");
        Add("d", "few", 600, 0, null);
        Add("p", "plug", 600, 200, null);
        Add("q", "plug", 900, 200, null);
        Add("s", "plug", 600, 350, null);
        Connect("pq", "p");
        Connect("sq", "s");
        return diagram;

        void Add(string id, string type, double x, double y, string? parent) => diagram.Add(new DiagramNode { Id = id, Type = type, Bounds = new DiagramRect(x, y, 100, 50), ParentId = parent });

        void Connect(string id, string source) => diagram.Connect(new DiagramLink { Id = id, Type = "arrow", Source = new DiagramLinkEnd(source, "out"), Target = new DiagramLinkEnd("q", "in") });
    }

    private static (int? Count, string? Bounds) Limits(JsonElement box) =>
        (box.TryGetProperty("hiddenChildren", out var count) ? count.GetInt32() : null, box.TryGetProperty("hiddenBounds", out var bounds) ? bounds.GetRawText() : null);

    private static JsonElement Box(JsonElement table, string id) => table.GetProperty("boxes").EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);

    private JsonElement SentChanges() => (JsonElement)controller.Invocations["applyChanges"][^1].Arguments[0]!;

    private JsonElement SentTable()
    {
        var sent = controller.Invocations["setTable"];
        return (JsonElement)(sent.Count > 0 ? sent[^1].Arguments[0]! : JSInterop.Invocations["attach"][^1].Arguments[3]!);
    }
}
