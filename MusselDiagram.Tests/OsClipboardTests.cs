namespace MusselDiagram;

using System.Net;
using System.Text;
using System.Text.Json;

using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed class OsClipboardTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        GridSize = 10,
        NodeTypes = [new DiagramNodeType { Name = "server" }]
    };

    private static readonly string[] PasteOrCopy = [DiagramCommands.Copy, DiagramCommands.Cut, DiagramCommands.Paste];

    private readonly BunitJSModuleInterop module;

    private readonly BunitJSModuleInterop controller;

    public OsClipboardTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
        controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
    }

    [Theory]
    [InlineData(DiagramCommands.Copy)]
    [InlineData(DiagramCommands.Cut)]
    public async Task CopyingWritesToTheOsAndItsOwnCopyIsPastedFromTheView(string command)
    {
        controller.Setup<bool>("writeClipboard", static _ => true).SetResult(true);
        object data = JsonElement.Parse("1");
        var diagram = CreateDiagram(data);
        var view = RenderView(diagram);

        await RunAsync(view, command, ["a"]);
        var written = Assert.Single(controller.Invocations["writeClipboard"]).Arguments;
        Answer("3", CopyIdOf(written));
        await RunAsync(view, DiagramCommands.Paste);

        Assert.Equal("Web", written[1]);
        Assert.Contains("<div>Web</div>", (string)written[0]!, StringComparison.Ordinal);
        var pasted = Assert.Single(diagram.Snapshot.Nodes, static x => (x.Label == "Web") && (x.Id != "a"));
        Assert.Same(data, pasted.Data);
        Assert.Empty(controller.Invocations["readExternal"]);
        Assert.Equal([3], controller.Invocations["releaseExternal"].Select(static x => x.Arguments[0]));
    }

    [Fact]
    public async Task ACopyTheOsDidNotTakeIsPastedWithoutReadingTheOs()
    {
        controller.Setup<bool>("writeClipboard", static _ => true).SetResult(false);
        var diagram = CreateDiagram();
        var view = RenderView(diagram);

        await RunAsync(view, DiagramCommands.Copy, ["a"]);
        await RunAsync(view, DiagramCommands.Paste);

        Assert.Empty(controller.Invocations["takePaste"]);
        Assert.Equal(3, diagram.Snapshot.Nodes.Length);
    }

    [Fact]
    public void AWriteThatEndsAfterAnotherCopyDoesNotMarkTheOther()
    {
        var clipboard = new DiagramClipboard();
        clipboard.Set(null, "first", false);
        clipboard.Set(null, "second", false);
        clipboard.MarkWritten("first");
        Assert.False(clipboard.IsWritten);
        clipboard.MarkWritten("second");
        Assert.True(clipboard.IsWritten);
    }

    [Fact]
    public async Task ACopyOfAnotherTabIsReadOnceAndPastedLikeACopyOfTheView()
    {
        var file = Reference(await CopiedAsync());
        controller.Setup<IJSStreamReference>("readExternal", 4, null).SetResult(file);
        Answer("4", "other");
        var clipboard = new DiagramClipboard();
        var diagram = new Diagram(Schema);
        var view = RenderView(diagram, clipboard);
        Assert.True(view.Instance.Commands[DiagramCommands.Paste].IsEnabled);
        Assert.False(view.Instance.Commands[DiagramCommands.PasteInPlace].IsEnabled);

        await RunAsync(view, DiagramCommands.Paste);
        await RunAsync(view, DiagramCommands.Paste);
        await RunAsync(view, DiagramCommands.PasteInPlace);

        Assert.Equal([(40d, 60d), (60d, 80d), (20d, 40d)], diagram.Snapshot.Nodes.Select(static x => (x.Bounds.X, x.Bounds.Y)));
        Assert.All(diagram.Snapshot.Nodes, static x => Assert.Equal("Web", x.Label));
        Assert.Single(controller.Invocations["readExternal"]);
        Assert.Equal(2, controller.Invocations["takePaste"].Count);
        Assert.Equal([4, 4], controller.Invocations["releaseExternal"].Select(static x => x.Arguments[0]));
        Assert.Equal(("other", true, 1), (clipboard.CopyId, clipboard.IsWritten, file.Disposed));
    }

    [Fact]
    public async Task TheScriptIsToldWhereToPaste()
    {
        var file = Reference(await CopiedAsync());
        controller.Setup<IJSStreamReference>("readExternal", 4, null).SetResult(file);
        Answer("4", "other");
        var diagram = new Diagram(Schema);
        var view = RenderView(diagram);

        await view.InvokeAsync(() => new DiagramScriptBridge(view.Instance).ExecuteCommandAsync(DiagramCommands.Paste, view.Instance.ScriptVersion, null, 1, 300, 200));

        Assert.Equal([300d, 200d], controller.Invocations["takePaste"][0].Arguments);
        var bounds = Assert.Single(diagram.Snapshot.Nodes).Bounds;
        Assert.Equal((300, 200), (bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)));
    }

    [Fact]
    public async Task ARefusedReadPastesTheCopyOfTheViewAndAnythingElseDoesNot()
    {
        controller.Setup<bool>("writeClipboard", static _ => true).SetResult(true);
        var diagram = CreateDiagram();
        var view = RenderView(diagram);
        await RunAsync(view, DiagramCommands.Copy, ["a"]);

        Answer();
        await RunAsync(view, DiagramCommands.Paste);
        Assert.Equal(2, diagram.Snapshot.Nodes.Length);

        controller.Setup<string[]?>("takePaste", static _ => true).SetResult(null);
        await RunAsync(view, DiagramCommands.Paste);
        Assert.Equal(3, diagram.Snapshot.Nodes.Length);

        controller.Setup<string[]?>("takePaste", static _ => true).SetException(new JSException("no"));
        await RunAsync(view, DiagramCommands.Paste);
        Assert.Equal(4, diagram.Snapshot.Nodes.Length);
    }

    [Theory]
    [InlineData("hello", 0)]
    [InlineData("{}", (64 * 1024 * 1024) + 1)]
    [InlineData(null, 0)]
    public async Task ACopyThatCannotBeReadPastesNothingAndKeepsTheCopyOfTheView(string? text, long length)
    {
        controller.Setup<bool>("writeClipboard", static _ => true).SetResult(true);
        if (text is null)
        {
            controller.Setup<IJSStreamReference>("readExternal", static _ => true).SetException(new JSDisconnectedException("gone"));
        }
        else
        {
            controller.Setup<IJSStreamReference>("readExternal", static _ => true).SetResult(Reference(text, length));
        }

        var clipboard = new DiagramClipboard();
        var diagram = CreateDiagram();
        var view = RenderView(diagram, clipboard);
        await RunAsync(view, DiagramCommands.Copy, ["a"]);
        var content = clipboard.Content;
        Answer("5", "other");

        await RunAsync(view, DiagramCommands.Paste);

        Assert.Equal(2, diagram.Snapshot.Nodes.Length);
        Assert.Same(content, clipboard.Content);
        Assert.Equal([5], controller.Invocations["releaseExternal"].Select(static x => x.Arguments[0]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AViewThatBecomesReadOnlyWhileTheOsIsReadPastesNothing(bool refused)
    {
        controller.Setup<bool>("writeClipboard", static _ => true).SetResult(true);
        var diagram = CreateDiagram();
        var view = RenderView(diagram);
        await RunAsync(view, DiagramCommands.Copy, ["a"]);
        var id = CopyIdOf(controller.Invocations["writeClipboard"][0].Arguments);
        var take = controller.Setup<string[]?>("takePaste", static _ => true);
        Task? pasting = null;
        await view.InvokeAsync(() =>
        {
            pasting = view.Instance.Commands.ExecuteAsync(DiagramCommands.Paste);
        });

        view.Render(static parameters => parameters.Add(static p => p.ReadOnly, true));
        await view.InvokeAsync(() => take.SetResult(refused ? null : ["1", id]));
        await pasting!.WaitAsync(TimeSpan.FromSeconds(10), Cancel);

        Assert.Equal(2, diagram.Snapshot.Nodes.Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACutDeletesNothingFromAViewThatChangedWhileTheOsWasWritten(bool replaced)
    {
        var write = controller.Setup<bool>("writeClipboard", static _ => true);
        var diagram = CreateDiagram();
        var other = CreateDiagram();
        var clipboard = new DiagramClipboard();
        var view = RenderView(diagram, clipboard);
        await view.InvokeAsync(() => view.Instance.SelectAsync(["a"]));
        Task? cutting = null;
        await view.InvokeAsync(() =>
        {
            cutting = view.Instance.Commands.ExecuteAsync(DiagramCommands.Cut);
        });

        view.Render(parameters => parameters.Add(p => p.ReadOnly, !replaced).Add(p => p.Diagram, replaced ? other : diagram));
        await view.InvokeAsync(() => write.SetResult(true));
        await cutting!.WaitAsync(TimeSpan.FromSeconds(10), Cancel);

        Assert.Equal((2, 2), (diagram.Snapshot.Nodes.Length, other.Snapshot.Nodes.Length));
        Assert.True(clipboard.IsWritten);
    }

    [Fact]
    public async Task ACopyOfAnotherTabThatBreaksTheStructureIsRefusedWithTheReason()
    {
        controller.Setup<IJSStreamReference>("readExternal", static _ => true).SetResult(Reference("""{"format":"mussel-diagram","version":1,"groups":[{"id":"g","type":"zone","x":0,"y":0,"width":100,"height":80}]}"""));
        Answer("4", "other");
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var diagram = new Diagram(Schema with { GroupTypes = [new DiagramGroupType { Name = "zone", Kind = DiagramGroupKind.Overlay }] });
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.CommitRejected, rejected.Add));

        await RunAsync(view, DiagramCommands.Paste);

        Assert.Empty(diagram.Snapshot.Groups);
        Assert.Equal(DiagramReasonKind.Nesting, Assert.Single(rejected).Reason.Kind);
    }

    [Fact]
    public async Task AViewWithoutTheOsUsesOnlyItsOwnClipboard()
    {
        var diagram = CreateDiagram();
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.OsClipboardEnabled, false));
        var commands = view.Instance.Commands;
        Assert.False(commands[DiagramCommands.Paste].IsEnabled);
        Assert.False(commands[DiagramCommands.CopyImage].IsEnabled);

        await RunAsync(view, DiagramCommands.Copy, ["a"]);
        Assert.True(commands[DiagramCommands.Paste].IsEnabled);
        await RunAsync(view, DiagramCommands.Paste);

        Assert.Equal(3, diagram.Snapshot.Nodes.Length);
        Assert.Empty(controller.Invocations["writeClipboard"]);
        Assert.Empty(controller.Invocations["takePaste"]);
        Assert.All(PasteOrCopy, x => Assert.Equal((false, false), UsesOf(x)));

        view.Render(static parameters => parameters.Add(static p => p.OsClipboardEnabled, true));
        Assert.True(commands[DiagramCommands.CopyImage].IsEnabled);
        Assert.Equal((true, false), UsesOf(DiagramCommands.Paste));
    }

    [Fact]
    public async Task AViewWithoutTheOsPastesTheCopyOfAViewWithIt()
    {
        controller.Setup<bool>("writeClipboard", static _ => true).SetResult(true);
        var clipboard = new DiagramClipboard();
        var source = RenderView(CreateDiagram(), clipboard);
        var diagram = new Diagram(Schema);
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.OsClipboardEnabled, false).Add(p => p.Clipboard, clipboard));

        await RunAsync(source, DiagramCommands.Copy, ["a"]);
        Answer();
        await RunAsync(view, DiagramCommands.Paste);

        Assert.True(clipboard.IsWritten);
        Assert.Single(diagram.Snapshot.Nodes);
        Assert.Empty(controller.Invocations["takePaste"]);
    }

    [Fact]
    public async Task TheScriptHearsWhichCommandsUseTheOs()
    {
        var view = RenderView(CreateDiagram());
        Assert.Equal([(false, true), (false, true), (true, false), (false, false)], [.. PasteOrCopy.Select(UsesOf), UsesOf(DiagramCommands.PasteInPlace)]);

        await view.InvokeAsync(() =>
        {
            foreach (var name in PasteOrCopy)
            {
                view.Instance.Commands.SetExecute(name, static _ => Task.CompletedTask);
            }
        });

        Assert.All(PasteOrCopy, x => Assert.Equal((false, false), UsesOf(x)));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public void PastedDataGoesToAnEditableViewWithAHandler(bool handled, bool readOnly, bool expected)
    {
        Render<MusselDiagramView>(parameters =>
        {
            parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.DropEnabled, false).Add(p => p.ReadOnly, readOnly);
            if (handled)
            {
                parameters.Add(static p => p.ExternalDataReceived, static _ => { });
            }
        });

        var options = module.Invocations["attach"][0].Arguments.OfType<JsonElement>().First(static x => x.TryGetProperty("dropEnabled", out _));
        Assert.Equal(expected, options.GetProperty("externalPaste").GetBoolean());
    }

    [Theory]
    [InlineData(true, false, null)]
    [InlineData(false, false, DiagramReasonKind.Clipboard)]
    [InlineData(true, true, DiagramReasonKind.TooLarge)]
    public async Task AnImageOfTheSelectionOrOfTheDiagramIsCopied(bool copied, bool tooLarge, DiagramReasonKind? reason)
    {
        controller.Setup<string>("exportDiagram", static _ => true).SetResult($$"""{"empty":false,"tooLarge":{{(tooLarge ? "true" : "false")}},"missing":[]}""");
        controller.Setup<bool>("copyExport", static _ => true).SetResult(copied);
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.ReadOnly, true).Add(p => p.CommitRejected, rejected.Add));
        Assert.Empty(view.Instance.Commands[DiagramCommands.CopyImage].Keys);

        await RunAsync(view, DiagramCommands.CopyImage);
        await RunAsync(view, DiagramCommands.CopyImage, ["a"]);

        var sent = controller.Invocations["exportDiagram"].Select(static x => (JsonElement)x.Arguments[0]!).ToList();
        Assert.All(sent, static x => Assert.Equal(("png", true), (x.GetProperty("format").GetString(), x.GetProperty("background").GetBoolean())));
        Assert.Equal([null, "a"], sent.Select(static x => x.TryGetProperty("ids", out var ids) && (ids.ValueKind == JsonValueKind.Array) ? Assert.Single(ids.EnumerateArray()).GetString() : null));
        Assert.Equal(tooLarge ? [] : sent.Select(static x => (object?)x.GetProperty("number").GetInt32()), controller.Invocations["copyExport"].Select(static x => x.Arguments[0]));
        Assert.Equal(tooLarge ? 2 : 0, controller.Invocations["dropExport"].Count);
        Assert.Empty(controller.Invocations["takeExport"]);
        Assert.Equal(reason is { } kind ? [kind, kind] : [], rejected.Select(static x => x.Reason.Kind));
        Assert.All(rejected, static x => Assert.Equal(DiagramOperation.Command, x.Operation));
    }

    private static CancellationToken Cancel => Xunit.TestContext.Current.CancellationToken;

    private static string CopyIdOf(IReadOnlyList<object?> written) => ValueOf((string)written[0]!, "data-mussel-copy");

    private static string ValueOf(string html, string name)
    {
        var start = html.IndexOf(name + "=\"", StringComparison.Ordinal) + name.Length + 2;
        return WebUtility.HtmlDecode(html[start..html.IndexOf('"', start, StringComparison.Ordinal)]);
    }

    private static StreamReference Reference(string text, long length = 0) => new(Encoding.UTF8.GetBytes(text), length);

    private static async Task RunAsync(IRenderedComponent<MusselDiagramView> view, string name, string[]? selection = null)
    {
        if (selection is not null)
        {
            await view.InvokeAsync(() => view.Instance.SelectAsync(selection)).ConfigureAwait(true);
        }

        await view.InvokeAsync(() => view.Instance.Commands.ExecuteAsync(name)).ConfigureAwait(true);
    }

    private static Diagram CreateDiagram(object? data = null)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(20, 40, 100, 60), Label = "Web", Data = data });
        diagram.Add(new DiagramNode { Id = "b", Type = "server", Bounds = new DiagramRect(220, 40, 100, 60) });
        return diagram;
    }

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram, DiagramClipboard? clipboard = null) =>
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.Clipboard, clipboard));

    private void Answer(params string[] taken) => controller.Setup<string[]?>("takePaste", static _ => true).SetResult(taken);

    private async Task<string> CopiedAsync()
    {
        var view = RenderView(CreateDiagram());
        await RunAsync(view, DiagramCommands.Copy, ["a"]).ConfigureAwait(true);
        return ValueOf((string)controller.Invocations["writeClipboard"][^1].Arguments[0]!, "data-mussel-diagram");
    }

    private (bool Paste, bool Write) UsesOf(string name)
    {
        var sent = ((JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!).EnumerateArray().Single(x => x.GetProperty("name").GetString() == name);
        return (sent.GetProperty("usesPasteEvent").GetBoolean(), sent.GetProperty("writesClipboard").GetBoolean());
    }

    private sealed class StreamReference(byte[] data, long length) : IJSStreamReference
    {
        public long Length => length == 0 ? data.Length : length;

        public int Disposed { get; private set; }

        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
            Length > maxAllowedSize ? throw new ArgumentOutOfRangeException(nameof(maxAllowedSize)) : ValueTask.FromResult<Stream>(new MemoryStream(data));

        public ValueTask DisposeAsync()
        {
            Disposed++;
            return ValueTask.CompletedTask;
        }
    }
}
