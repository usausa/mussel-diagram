namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class OutsideLabelViewTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "icon",
                Size = new DiagramSize(48, 48),
                Slots =
                [
                    new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.Below, Width = 120 },
                    new DiagramLabelSlot { Name = "inside" }
                ]
            },
            new DiagramNodeType { Name = "topic", Sizing = DiagramSizing.Content, Slots = [new DiagramLabelSlot { Name = "label" }, new DiagramLabelSlot { Name = "note", Placement = DiagramLabelPlacement.After }] }
        ],
        GroupTypes = [new DiagramGroupType { Name = "vpc", Collapsible = true }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }]
    };

    private readonly BunitJSModuleInterop module;

    public OutsideLabelViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule("./_content/MusselDiagram/MusselDiagram.js");
    }

    [Fact]
    public async Task NamesOutsideAreMeasuredAndTheScriptGetsTheirExtent()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var bridge = new DiagramScriptBridge(cut.Instance);

        Assert.Equal(string.Empty, Label(cut, "a", "label").GetAttribute("data-size"));
        Assert.False(Label(cut, "a", "inside").HasAttribute("data-size"));
        Assert.False(BoxInScript(diagram, "a").TryGetProperty("labels", out _));

        await cut.InvokeAsync(() => bridge.FitAsync(["a", "a", "a", "a"], ["label", "inside", "label", "label"], [60, 60, Double.NaN, 0], [15, 15, 15, 15]));

        Assert.Equal("60 15", Label(cut, "a", "label").GetAttribute("data-size"));
        Assert.Equal("""[{"side":"bottom","from":-34,"to":34,"far":23}]""", BoxInScript(diagram, "a").GetProperty("labels").GetRawText());
        Assert.Equal("M24,71L24,190", cut.Find(".mussel-diagram-link-line").GetAttribute("d"));
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public async Task OnlyThePlaceOfAMeasuredNameIsSentToTheScript()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var bridge = new DiagramScriptBridge(cut.Instance);

        await cut.InvokeAsync(() => bridge.FitAsync(["a"], ["label"], [60], [15]));

        var changes = (System.Text.Json.JsonElement)Assert.Single(controller.Invocations["applyChanges"]).Arguments[0]!;
        Assert.Equal((0, 0), (changes.GetProperty("boxes").GetArrayLength(), changes.GetProperty("links").GetArrayLength()));
        Assert.Equal("""[{"id":"a","labels":[{"side":"bottom","from":-34,"to":34,"far":23}]}]""", changes.GetProperty("labels").GetRawText());
    }

    [Fact]
    public void AnElementThatAlsoChangesOtherwiseIsSentWhole()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(500, 0, 200, 200) });
        diagram.Add(Node("hidden", "icon", 550, 100) with { ParentId = "g" });
        diagram.Replace(Box(diagram, "g") with { Collapsed = true });
        diagram.Add(Node("after", "icon", 0, 400));
        diagram.Add(Node("before", "icon", 0, 600));
        diagram.Add(Node("deleted", "icon", 0, 800));
        diagram.Replace(Box(diagram, "t") with { Texts = Box(diagram, "t").Texts.SetItem("note", "note") });
        string[] named = ["a", "b", "hidden", "after", "before", "deleted"];
        var queue = new ScriptChangeQueue();
        diagram.Changed += (_, e) => queue.Add(e, e.Before.TreesOf(diagram.Index), e.After.TreesOf(diagram.Index));

        diagram.Move(["before"], new DiagramPoint(10, 0));
        diagram.Fit([.. named.Select(static x => Measured(x, "label")), Measured("t", "note"), Measured("t", null)]);
        diagram.Move(["after"], new DiagramPoint(10, 0));
        diagram.Replace(Box(diagram, "b") with { Label = "other" });
        diagram.Delete(["deleted"]);
        var changes = queue.Take(1, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index), null);

        Assert.Equal(["before", "t", "after", "b"], changes.Boxes.Select(static x => x.Id));
        Assert.Equal(["a"], changes.Labels.Select(static x => x.Id));
        Assert.Equal(["deleted"], changes.Removed);
        Assert.True(queue.IsEmpty);

        static MeasuredSize Measured(string id, string? slot) => new(id, slot, new DiagramSize(60, 15));
    }

    [Fact]
    public async Task ACommittedNameOutsideBringsItsOwnSize()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var bridge = new DiagramScriptBridge(cut.Instance);
        var bounds = Box(diagram, "t").Bounds;

        await cut.InvokeAsync(() => bridge.CommitTextAsync("t", "note", "note", cut.Instance.ScriptVersion, 0, ["t"], 0, 44, 15));

        Assert.Equal(("note", new DiagramSize(44, 15), bounds), (Box(diagram, "t").Texts["note"], Box(diagram, "t").LabelSizes["note"], Box(diagram, "t").Bounds));

        await cut.InvokeAsync(() => bridge.CommitTextAsync("t", "note", string.Empty, cut.Instance.ScriptVersion, 0, ["t"], 0, 0, 15));

        Assert.Empty(Box(diagram, "t").LabelSizes);

        await cut.InvokeAsync(diagram.Undo);
        Assert.Equal(new DiagramSize(44, 15), Box(diagram, "t").LabelSizes["note"]);

        await cut.InvokeAsync(diagram.Undo);
        Assert.Empty(Box(diagram, "t").LabelSizes);
        Assert.False(diagram.CanUndo);
    }

    [Theory]
    [InlineData("a", "label")]
    [InlineData("t", null)]
    public async Task ViewsThatMeasureDifferentlyStopCorrectingEachOther(string id, string? slot)
    {
        var diagram = CreateDiagram();
        var first = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var second = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal("60 64 60 60", await FitAllAsync((first, 60), (second, 64), (first, 60), (second, 64)));
        Assert.Equal("70 60 70 60", await FitAllAsync((first, 70), (first, 60), (first, 70), (first, 60)));

        await first.InvokeAsync(() => diagram.Replace(Box(diagram, id) with { Label = "other", LabelSizes = [], Bounds = new DiagramRect(0, 0, 48, 48) }));
        Assert.Equal("60 64", await FitAllAsync((first, 60), (second, 64)));

        for (var i = 0; i < 2; i++)
        {
            await first.InvokeAsync(() => diagram.LoadJson(diagram.ToJson()));
            Assert.Equal("60 64 64 64", await FitAllAsync((first, 60), (second, 64), (first, 60), (second, 64)));
        }

        async Task<string> FitAllAsync(params (IRenderedComponent<MusselDiagramView> View, double Width)[] fits)
        {
            var widths = new List<double>();
            foreach (var (view, width) in fits)
            {
                await view.InvokeAsync(() => new DiagramScriptBridge(view.Instance).FitAsync([id], [slot], [width], [20])).ConfigureAwait(true);
                widths.Add(slot is null ? Box(diagram, id).Bounds.Width : Box(diagram, id).LabelSizes[slot].Width);
            }

            return String.Join(' ', widths);
        }
    }

    [Fact]
    public async Task AnotherDiagramInTheViewIsMeasuredFromTheBeginning()
    {
        var first = CreateDiagram();
        var second = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, first));
        var bridge = new DiagramScriptBridge(cut.Instance);

        await cut.InvokeAsync(() => bridge.FitAsync(["a"], ["label"], [60], [15]));
        cut.Render(parameters => parameters.Add(static p => p.Diagram, second));
        await cut.InvokeAsync(() => bridge.FitAsync(["a"], ["label"], [60], [15]));

        Assert.Equal((new DiagramSize(60, 15), new DiagramSize(60, 15)), (Box(first, "a").LabelSizes["label"], Box(second, "a").LabelSizes["label"]));
    }

    [Fact]
    public async Task AnExportWaitsForTheNamesThatItShowsForTheFirstTime()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var fitted = controller.SetupVoid("whenFitted");
        controller.Setup<string>("exportDiagram", static _ => true).SetResult("""{"missing":[],"empty":true}""");
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Task<DiagramExportResult>? export = null;

        await cut.InvokeAsync(() =>
        {
            export = cut.Instance.ExportSvgAsync();
        });
        await cut.WaitForAssertionAsync(() => controller.VerifyInvoke("whenFitted"));
        Assert.Empty(controller.Invocations["exportDiagram"]);

        await cut.InvokeAsync(fitted.SetVoidResult);
        await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        controller.VerifyInvoke("exportDiagram");
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", "icon", 0, 0));
        diagram.Add(Node("b", "icon", 0, 200));
        diagram.Add(Node("t", "topic", 300, 0));
        diagram.Connect(new DiagramLink { Id = "ab", Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        diagram.ClearHistory();
        return diagram;
    }

    private static DiagramNode Node(string id, string type, double x, double y) => new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, 48, 48), Label = id };

    private static System.Text.Json.JsonElement BoxInScript(Diagram diagram, string id) =>
        ScriptJson.ToElement(ScriptTables.Build(0, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index))).GetProperty("boxes").EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);

    private static AngleSharp.Dom.IElement Label(IRenderedComponent<MusselDiagramView> cut, string id, string slot) =>
        cut.Find($"g.mussel-diagram-node[data-id='{id}'] text.mussel-diagram-label[data-slot='{slot}']");

    private static DiagramBox Box(Diagram diagram, string id) => (DiagramBox)diagram.Find(id)!;
}
