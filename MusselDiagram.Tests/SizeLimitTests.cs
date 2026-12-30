namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class SizeLimitTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "box", Size = new DiagramSize(100, 50), MinSize = new DiagramSize(40, 30), MaxSize = new DiagramSize(200, 100) },
            new DiagramNodeType { Name = "wide", Size = new DiagramSize(100, 50), MaxSize = new DiagramSize(200, Double.PositiveInfinity) },
            new DiagramNodeType { Name = "large", Size = new DiagramSize(500, 400), MaxSize = new DiagramSize(200, 100) },
            new DiagramNodeType { Name = "tight", MinSize = new DiagramSize(100, 20), MaxSize = new DiagramSize(50, 100) },
            new DiagramNodeType { Name = "pin", Attachable = true },
            new DiagramNodeType { Name = "note", Size = new DiagramSize(100, 50), MaxSize = new DiagramSize(120, 60), Sizing = DiagramSizing.Content }
        ],
        GroupTypes = [new DiagramGroupType { Name = "area", Padding = new DiagramThickness(10, 10, 10, 10), MaxSize = new DiagramSize(300, 200) }]
    };

    public SizeLimitTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Theory]
    [InlineData("box", 200, 100, true)]
    [InlineData("box", 200.5, 100, false)]
    [InlineData("box", 200, 100.5, false)]
    [InlineData("box", 40, 30, true)]
    [InlineData("box", 39, 30, false)]
    [InlineData("wide", 200, 5000, true)]
    [InlineData("wide", 201, 50, false)]
    public async Task AResizeStaysWithinTheLimitsOfTheType(string type, double width, double height, bool accepted)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = type, Bounds = new DiagramRect(0, 0, 100, 50) });
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.CommitRejected, rejected.Add));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("a", new DiagramThickness(0, 0, width - 100, height - 50), cut.Instance.ScriptVersion, 0));

        Assert.Equal(accepted, result.Accepted);
        Assert.Equal(accepted ? [] : [DiagramReasonKind.Permission], rejected.Select(static x => x.Reason.Kind));
    }

    [Theory]
    [InlineData(20, 20, 60, 20, true)]
    [InlineData(20, 20, 30, 20, false)]
    [InlineData(20, 20, 20, 40, true)]
    [InlineData(500, 50, 500, 80, true)]
    [InlineData(500, 50, 400, 50, false)]
    [InlineData(500, 50, 180, 50, true)]
    public async Task TheSideLeftAsItIsIsNotChecked(double width, double height, double toWidth, double toHeight, bool accepted)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Bounds = new DiagramRect(0, 0, width, height) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("a", new DiagramThickness(0, 0, toWidth - width, toHeight - height), cut.Instance.ScriptVersion, 0));

        Assert.Equal(accepted, result.Accepted);
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(110, false)]
    public async Task TheMinimumWinsOverTheMaximum(double width, bool accepted)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "tight", Bounds = new DiagramRect(0, 0, 120, 50) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("a", new DiagramThickness(0, 0, width - 120, 0), cut.Instance.ScriptVersion, 0));

        Assert.Equal(accepted, result.Accepted);
    }

    [Theory]
    [InlineData(0, 0, -20, 0, true)]
    [InlineData(0, 0, -10, 0, false)]
    [InlineData(40, 0, 0, 0, true)]
    [InlineData(20, 0, 0, 0, false)]
    [InlineData(0, 0, 0, 100, false)]
    public async Task AGroupOverItsMaximumStopsAtItsChildren(double left, double top, double right, double bottom, bool accepted)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(-40, 0, 460, 150) });
        diagram.Add(new DiagramNode { Id = "x", Type = "wide", Bounds = new DiagramRect(10, 10, 380, 50), ParentId = "g" });
        diagram.Add(new DiagramNode { Id = "p", Type = "pin", Bounds = new DiagramRect(400, 60, 40, 40), ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("g", new DiagramThickness(left, top, right, bottom), cut.Instance.ScriptVersion, 0));

        Assert.Equal(accepted, result.Accepted);
    }

    [Fact]
    public async Task TheAppAndTheContentAreNotLimited()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 200, 200, 100) });
        diagram.Add(new DiagramNode { Id = "x", Type = "box", Bounds = new DiagramRect(10, 210, 100, 50), ParentId = "g" });
        diagram.Add(new DiagramNode { Id = "n", Type = "note", Bounds = new DiagramRect(0, 600, 100, 50) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        diagram.Resize("a", new DiagramRect(0, 0, 900, 700));
        diagram.Move(["x"], new DiagramPoint(500, 400));
        await cut.InvokeAsync(() => cut.Instance.FitAsync(["n"], [null], [400], [300]));

        Assert.Equal(new DiagramRect(0, 0, 900, 700), ((DiagramBox)diagram.Snapshot.Find("a")!).Bounds);
        Assert.Equal(new DiagramRect(0, 200, 620, 470), ((DiagramBox)diagram.Snapshot.Find("g")!).Bounds);
        Assert.Equal((400, 300), (((DiagramBox)diagram.Snapshot.Find("n")!).Bounds.Width, ((DiagramBox)diagram.Snapshot.Find("n")!).Bounds.Height));
        var held = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("g", new DiagramThickness(0, 0, -20, 0), cut.Instance.ScriptVersion, 0));
        var loose = await cut.InvokeAsync(() => cut.Instance.CommitResizeAsync("g", new DiagramThickness(0, 0, 40, 0), cut.Instance.ScriptVersion, held.Rejections));
        Assert.Equal((true, false), (held.Accepted, loose.Accepted));
    }

    [Fact]
    public async Task ADropDrawnWithASizeIsLimitedAndTheOwnSizeOfTheTypeIsNot()
    {
        var diagram = new Diagram(Schema);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var own = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("large", new DiagramRect(0, 0, 500, 400), null, null, null, cut.Instance.ScriptVersion, 0));
        var drawn = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("large", new DiagramRect(600, 0, 200, 100), null, null, null, cut.Instance.ScriptVersion, 0));
        var beyond = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("large", new DiagramRect(900, 0, 210, 100), null, null, null, cut.Instance.ScriptVersion, 0));

        Assert.Equal((true, true, false), (own.Accepted, drawn.Accepted, beyond.Accepted));
    }

    [Fact]
    public void TheScriptGetsTheLimitsThatEnd()
    {
        var types = ScriptTables.Schema(new RenderContext(new Diagram(Schema).Index, "limits", true), MusselDiagramOptions.Default).Types.ToDictionary(static x => x.Name, StringComparer.Ordinal);

        Assert.Equal((40, 30, 200, 100), (types["box"].MinW, types["box"].MinH, types["box"].MaxW, types["box"].MaxH));
        Assert.Equal((200, null), (types["wide"].MaxW, types["wide"].MaxH));
        Assert.Equal((null, null), (types["area"].MinW, types["area"].MinH));
    }

    [Fact]
    public void TheScriptLearnsWhichGroupsAreSelectedFirst()
    {
        var schema = Schema with { GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "part", SelectsFirst = true }] };
        var types = ScriptTables.Schema(new RenderContext(new Diagram(schema).Index, "first", true), MusselDiagramOptions.Default).Types;

        Assert.Equal(["part"], types.Where(static x => x.SelectsFirst).Select(static x => x.Name));
    }
}
