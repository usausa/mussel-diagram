namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class ReplacedDiagramTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "box" }],
        GroupTypes = [new DiagramGroupType { Name = "group", Collapsible = true }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        DefaultLinkType = "arrow"
    };

    private readonly TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly List<DiagramCommitRejectedEventArgs> rejected = [];

    public ReplacedDiagramTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADropWaitingForItsHandlerIsRejectedWhenTheDiagramIsReplaced(bool isSameSnapshot)
    {
        var (first, second) = CreateDiagrams(isSameSnapshot);
        var cut = RenderView(first, parameters => parameters.Add(p => p.Dropping, _ => asked.Task));

        var dropping = cut.InvokeAsync(() => cut.Instance.CommitDropAsync("box", new DiagramRect(400, 0, 100, 50), null, null, null, cut.Instance.ScriptVersion, 0));
        cut.Render(parameters => parameters.Add(static p => p.Diagram, second));
        asked.SetResult();
        var result = await dropping.ConfigureAwait(true);

        Assert.False(result.Accepted);
        AssertUnchanged(first, second);
        AssertRejected(DiagramOperation.Drop);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeletionWaitingForItsHandlerIsRejectedWhenTheDiagramIsReplaced(bool isSameSnapshot)
    {
        var (first, second) = CreateDiagrams(isSameSnapshot);
        var cut = RenderView(first, parameters => parameters.Add(p => p.Deleting, _ => asked.Task));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));

        var deleting = cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Delete));
        cut.Render(parameters => parameters.Add(static p => p.Diagram, second));
        asked.SetResult();
        await deleting.ConfigureAwait(true);

        AssertUnchanged(first, second);
        AssertRejected(DiagramOperation.Delete);
    }

    [Fact]
    public async Task AnUndoWaitingForItsTurnLeavesTheNewDiagramAsItIs()
    {
        var (first, second) = (CreateDiagram(), CreateDiagram());
        first.Move(["a"], new DiagramPoint(20, 0));
        second.Move(["a"], new DiagramPoint(20, 0));
        var cut = RenderView(first, parameters => parameters.Add(p => p.Dropping, _ => asked.Task));

        var dropping = cut.InvokeAsync(() => cut.Instance.CommitDropAsync("box", new DiagramRect(400, 0, 100, 50), null, null, null, cut.Instance.ScriptVersion, 0));
        var undoing = cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Undo));
        cut.Render(parameters => parameters.Add(static p => p.Diagram, second));
        asked.SetResult();
        await dropping.ConfigureAwait(true);
        await undoing.ConfigureAwait(true);

        Assert.True(first.CanUndo);
        Assert.True(second.CanUndo);
        AssertRejected(DiagramOperation.Drop, DiagramOperation.Command);
    }

    [Theory]
    [InlineData("drop")]
    [InlineData("connect")]
    [InlineData("place")]
    [InlineData("delete")]
    [InlineData("collapse")]
    public async Task AnOperationSentBeforeTheDiagramWasReplacedIsRejected(string operation)
    {
        var second = CreateDiagram();
        var cut = RenderView(CreateDiagram(), static _ => { });
        var bridge = new DiagramScriptBridge(cut.Instance);
        var version = cut.Instance.ScriptVersion;
        cut.Render(parameters => parameters.Add(static p => p.Diagram, second));

        await cut.InvokeAsync(() => operation switch
        {
            "drop" => bridge.CommitDropAsync("box", 400, 0, 100, 50, null, null, null, version, 0, ["a"], 1, null, 0),
            "connect" => bridge.CommitConnectAsync("b", null, "a", null, "arrow", version, 0, ["a"], 1),
            "place" => bridge.CommitPlaceAsync("box", 400, 0, 100, 50, null, "a", null, "arrow", version, 0, ["a"], 1),
            "delete" => bridge.ExecuteCommandAsync(DiagramCommands.Delete, version, ["a"], 1, null, null),
            _ => bridge.ToggleCollapseAsync("g", version)
        });

        AssertUnchanged(second);
        Assert.Equal(operation == "collapse" ? 0 : 1, rejected.Count);
        Assert.All(rejected, static x => Assert.Equal(DiagramReasonKind.Changed, x.Reason.Kind));
    }

    [Fact]
    public async Task APasteWaitingForTheOsClipboardIsRejectedWhenTheDiagramIsReplaced()
    {
        var (first, second) = (CreateDiagram(), CreateDiagram());
        JSInterop.Mode = JSRuntimeMode.Strict;
        var module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
        module.Mode = JSRuntimeMode.Loose;
        var controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
        controller.Setup<bool>("writeClipboard", static _ => true).SetResult(true);
        var taking = controller.Setup<string[]?>("takePaste", static _ => true);
        var cut = RenderView(first, static _ => { });
        await cut.WaitForAssertionAsync(() => Assert.NotEmpty(controller.Invocations["ready"]));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Copy));

        var pasting = cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Paste));
        cut.Render(parameters => parameters.Add(static p => p.Diagram, second));
        taking.SetResult(null);
        await pasting.ConfigureAwait(true);

        AssertUnchanged(first, second);
        AssertRejected(DiagramOperation.Paste);
    }

    private static (Diagram First, Diagram Second) CreateDiagrams(bool isSameSnapshot)
    {
        var first = CreateDiagram();
        return (first, isSameSnapshot ? new Diagram(Schema, first.Snapshot) : CreateDiagram());
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "group", Bounds = new DiagramRect(0, 200, 200, 100) });
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "box", Bounds = new DiagramRect(200, 0, 100, 50) });
        diagram.ClearHistory();
        return diagram;
    }

    private static void AssertUnchanged(params Diagram[] diagrams) =>
        Assert.All(diagrams, static x =>
        {
            Assert.False(x.CanUndo);
            Assert.Equal(2, x.Snapshot.Nodes.Length);
            Assert.False(Assert.Single(x.Snapshot.Groups).Collapsed);
        });

    private void AssertRejected(params DiagramOperation[] operations) =>
        Assert.Equal(operations.Select(static x => (x, DiagramReasonKind.Changed)), rejected.Select(static x => (x.Operation, x.Reason.Kind)));

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram, Action<ComponentParameterCollectionBuilder<MusselDiagramView>> more) =>
        Render<MusselDiagramView>(parameters => more(parameters.Add(static p => p.Diagram, diagram).Add(p => p.CommitRejected, rejected.Add)));
}
