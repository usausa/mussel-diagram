namespace MusselDiagram;

using System.Text;
using System.Text.Json;

using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed class ExternalDataTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "server" }],
        GroupTypes = [new DiagramGroupType { Name = "vpc" }]
    };

    private readonly BunitJSModuleInterop module;

    private readonly BunitJSModuleInterop controller;

    public ExternalDataTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
        controller = module.SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public void OnlyAViewWithAHandlerThatTakesDropsReceives(bool handled, bool dropEnabled, bool readOnly, bool expected)
    {
        Render<MusselDiagramView>(parameters =>
        {
            parameters.Add(static p => p.Diagram, CreateDiagram()).Add(p => p.DropEnabled, dropEnabled).Add(p => p.ReadOnly, readOnly);
            if (handled)
            {
                parameters.Add(static p => p.ExternalDataReceived, static _ => { });
            }
        });

        var options = module.Invocations["attach"][0].Arguments.OfType<JsonElement>().First(static x => x.TryGetProperty("dropEnabled", out _));
        Assert.Equal(expected, options.GetProperty("externalDrop").GetBoolean());
    }

    [Fact]
    public async Task TheHandlerGetsWhatWasDroppedAndWhere()
    {
        var received = new List<DiagramExternalDataEventArgs>();
        var view = RenderView(received.Add);

        await SendAsync(view, url: "https://example.com/a", elementId: "a", groupId: "vpc");
        await SendAsync(view, url: "not a url", elementId: "gone", groupId: "gone", hasText: false);

        var args = received[0];
        Assert.False(args.IsPaste);
        Assert.Equal(new Uri("https://example.com/a"), args.Url);
        Assert.Equal((new DiagramPoint(30, 50), "a", "vpc", true), (args.Position, args.ElementId, args.GroupId, args.HasText));
        var file = Assert.Single(args.Files);
        Assert.Equal(("photo.png", 5L, "image/png", DateTimeOffset.UnixEpoch.AddSeconds(2)), (file.Name, file.Size, file.ContentType, file.LastModified));
        Assert.Equal((null, null, null, false), (received[1].Url, received[1].ElementId, received[1].GroupId, received[1].HasText));
        Assert.Empty(await received[1].ReadTextAsync(cancellationToken: Cancel));
        Assert.Empty(controller.Invocations["readExternal"]);
    }

    [Fact]
    public async Task ADropThatArrivesAfterTheViewStoppedTakingDropsIsIgnored()
    {
        var received = new List<DiagramExternalDataEventArgs>();
        var view = RenderView(received.Add);

        view.Render(static parameters => parameters.Add(static p => p.DropEnabled, false));
        await SendAsync(view);
        await SendAsync(view, paste: true);
        view.Render(static parameters => parameters.Add(static p => p.DropEnabled, true).Add(static p => p.ReadOnly, true));
        await SendAsync(view);
        await SendAsync(view, paste: true);

        Assert.True(Assert.Single(received).IsPaste);
    }

    [Fact]
    public async Task ContentsAreReadOnlyWhenTheHandlerReadsThem()
    {
        var file = Reference("hello");
        var text = Reference("\u65e5\u672c");
        controller.Setup<IJSStreamReference>("readExternal", 7, 0).SetResult(file);
        controller.Setup<IJSStreamReference>("readExternal", 7, null).SetResult(text);
        string? content = null;
        string? read = null;
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ExternalDataReceived, async args =>
            {
                Assert.Throws<IOException>(() => args.Files[0].OpenReadStream(4, Cancel));
                using var reader = new StreamReader(args.Files[0].OpenReadStream(5, Cancel));
                Assert.Equal(5, reader.BaseStream.Length);
                Assert.Empty(controller.Invocations["readExternal"]);
                content = await reader.ReadToEndAsync(Cancel).ConfigureAwait(true);
                Assert.Equal(5, reader.BaseStream.Position);
                await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => args.ReadTextAsync(5, Cancel)).ConfigureAwait(true);
                read = await args.ReadTextAsync(6, Cancel).ConfigureAwait(true);
            }));

        await SendAsync(view, number: 7);

        Assert.Equal(("hello", "\u65e5\u672c"), (content, read));
        Assert.Equal((1, 2), (file.Disposed, text.Disposed));
    }

    [Fact]
    public async Task AnEmptyFileIsReadWithoutAskingTheScript()
    {
        controller.Setup<IJSStreamReference>("readExternal", static _ => true).SetException(new JSException("empty"));
        int? count = null;
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ExternalDataReceived, async args =>
            {
                using var content = new MemoryStream();
                var stream = args.Files[0].OpenReadStream(cancellationToken: Cancel);
                await using (stream.ConfigureAwait(true))
                {
                    await stream.CopyToAsync(content, Cancel).ConfigureAwait(true);
                }

                count = content.ToArray().Length;
            }));

        await view.InvokeAsync(() => new DiagramScriptBridge(view.Instance).OnExternalDataAsync(1, false, ["empty.txt"], [0], ["text/plain"], [2000], false, null, 30, 50, null, null));

        Assert.Equal(0, count);
        Assert.Empty(controller.Invocations["readExternal"]);
    }

    [Fact]
    public async Task ALostConnectionIsAnIoException()
    {
        controller.Setup<IJSStreamReference>("readExternal", static _ => true).SetException(new JSDisconnectedException("gone"));
        IOException? error = null;
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ExternalDataReceived, async args => error = await Assert.ThrowsAsync<IOException>(() => args.ReadTextAsync(cancellationToken: Cancel)).ConfigureAwait(true)));

        await SendAsync(view);

        Assert.IsType<JSDisconnectedException>(error?.InnerException);
    }

    private static CancellationToken Cancel => Xunit.TestContext.Current.CancellationToken;

    private static StreamReference Reference(string text) => new(Encoding.UTF8.GetBytes(text));

    private static Task SendAsync(IRenderedComponent<MusselDiagramView> view, int number = 1, bool paste = false, string? url = null, string? elementId = null, string? groupId = null, bool hasText = true) =>
        view.InvokeAsync(() => new DiagramScriptBridge(view.Instance).OnExternalDataAsync(number, paste, ["photo.png"], [5], ["image/png"], [2000], hasText, url, 30, 50, elementId, groupId));

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 500, 400) });
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(20, 40, 100, 50), ParentId = "vpc" });
        return diagram;
    }

    private IRenderedComponent<MusselDiagramView> RenderView(Action<DiagramExternalDataEventArgs> received) =>
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(p => p.ExternalDataReceived, received));

    private sealed class StreamReference(byte[] data) : IJSStreamReference
    {
        public long Length => data.Length;

        public int Disposed { get; private set; }

        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
            data.Length > maxAllowedSize ? throw new ArgumentOutOfRangeException(nameof(maxAllowedSize)) : ValueTask.FromResult<Stream>(new MemoryStream(data));

        public ValueTask DisposeAsync()
        {
            Disposed++;
            return ValueTask.CompletedTask;
        }
    }
}
