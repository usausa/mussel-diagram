namespace MusselDiagram;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed class ApiExampleTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "server",
                DisplayName = "Server",
                Ports = [new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right }]
            },
            new DiagramNodeType
            {
                Name = "database",
                DisplayName = "Database",
                Look = new DiagramLook { Shape = DiagramShape.Ellipse },
                Ports = [new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left }]
            }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        DefaultLinkType = "arrow"
    };

    public ApiExampleTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task DroppedImagesAreUploadedAndPlaced()
    {
        var module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
        var controller = module.SetupModule("attach", static _ => true);
        var diagram = new Diagram(Schema with { NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "picture" }] });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var view = cut.Instance;
        cut.Render(parameters => parameters.Add(static p => p.ExternalDataReceived, ReceiveAsync));
        var content = new PictureReference();
        await using (content)
        {
            controller.Setup<IJSStreamReference>("readExternal", static _ => true).SetResult(content);
            await cut.InvokeAsync(() => new DiagramScriptBridge(view).OnExternalDataAsync(1, false, ["a.png", "b.txt"], [3, 1], ["image/png", "text/plain"], [0, 0], false, null, 200, 100, null, null));

            var picture = Assert.Single(diagram.Snapshot.Nodes);
            Assert.Equal(("a.png", "https://example.com/3"), (picture.Label, picture.Icon));
            Assert.Equal(new DiagramRect(120, 40, 160, 120), picture.Bounds);
        }

        async Task ReceiveAsync(DiagramExternalDataEventArgs e)
        {
            foreach (var file in e.Files.Where(static x => x.ContentType.StartsWith("image/", StringComparison.Ordinal)))
            {
                var stream = file.OpenReadStream(maxAllowedSize: 10 * 1024 * 1024);
                await using (stream.ConfigureAwait(true))
                {
                    var url = await UploadAsync(stream).ConfigureAwait(true);
                    await view.PlaceAsync([new DiagramNode { Type = "picture", Bounds = new DiagramRect(0, 0, 160, 120), Label = file.Name, Icon = url }], e.Position).ConfigureAwait(true);
                }
            }
        }

        static async Task<string> UploadAsync(Stream stream)
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
            return $"https://example.com/{buffer.Length}";
        }
    }

    [Fact]
    public async Task AListIsShownAndTakesTheChangesOfTheUser()
    {
        var diagram = new Diagram(new DiagramSchema { NodeTypes = [new DiagramNodeType { Name = "server" }], LinkTypes = [new DiagramLinkType { Name = "arrow" }], DefaultLinkType = "arrow" });
        List<Device> devices = [new("b", "B", 200, 0, "a"), new("a", "A", 0, 0, null), new("c", "C", 400, 0, null)];
        diagram.Changed += OnChanged;
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(Show);
        Assert.Equal(["b", "a", "c"], diagram.Snapshot.Nodes.Select(static x => x.Id));
        Assert.Equal("b-upstream", Assert.Single(diagram.Snapshot.Links).Id);
        Assert.False(diagram.CanUndo);

        var moved = await cut.InvokeAsync(() => cut.Instance.CommitMoveAsync(["a"], new DiagramPoint(0, 90), false, null, null, cut.Instance.ScriptVersion, 0));
        await cut.InvokeAsync(() => cut.Instance.CommitConnectAsync(new DiagramLinkEnd("b"), new DiagramLinkEnd("c"), "arrow", cut.Instance.ScriptVersion, moved.Rejections));
        Device[] changed = [new("b", "B", 200, 0, "a"), new("a", "A", 0, 90, null), new("c", "C", 400, 0, "b")];
        Assert.Equal(changed, devices);

        await cut.InvokeAsync(diagram.Undo);
        Assert.Null(devices[2].Upstream);
        await cut.InvokeAsync(diagram.Redo);
        Assert.Equal(changed, devices);

        await cut.InvokeAsync(() => diagram.Resize("c", new DiagramRect(400, 0, 200, 90)));
        devices.RemoveAt(1);
        devices[0] = devices[0] with { Name = "B2" };
        await cut.InvokeAsync(Show);
        await cut.InvokeAsync(Show);
        Assert.Equal(["B2", "C"], diagram.Snapshot.Nodes.Select(static x => x.Label));
        Assert.Equal([new DiagramRect(200, 0, 120, 60), new DiagramRect(400, 0, 200, 90)], diagram.Snapshot.Nodes.Select(static x => x.Bounds));
        Assert.Equal("c-upstream", Assert.Single(diagram.Snapshot.Links).Id);

        void Show()
        {
            DiagramElement[] elements = [.. devices.SelectMany(ToElements)];
            using (diagram.BeginUpdate(new DiagramWriteOptions { History = DiagramHistoryMode.Skip }))
            {
                diagram.Merge(elements);
                diagram.Delete(diagram.Snapshot.Nodes.Cast<DiagramElement>().Concat(diagram.Snapshot.Links).Select(static x => x.Id).Except(elements.Select(static x => x.Id)));
            }
        }

        IEnumerable<DiagramElement> ToElements(Device device)
        {
            var node = diagram.Find(device.Id) as DiagramNode ?? new DiagramNode { Id = device.Id, Type = "server", Bounds = new DiagramRect(0, 0, 120, 60) };
            yield return node with { Label = device.Name, Bounds = node.Bounds with { X = device.X, Y = device.Y } };
            if (devices.Find(x => x.Id == device.Upstream) is { } upstream)
            {
                var (source, target) = (new DiagramLinkEnd(upstream.Id), new DiagramLinkEnd(device.Id));
                var link = diagram.Find($"{device.Id}-upstream") as DiagramLink ?? new DiagramLink { Id = $"{device.Id}-upstream", Type = "arrow", Source = source, Target = target };
                yield return link with { Source = source, Target = target };
            }
        }

        void OnChanged(object? sender, DiagramChangedEventArgs e)
        {
            if (e.Origin is DiagramChangeOrigin.User or DiagramChangeOrigin.Undo or DiagramChangeOrigin.Redo)
            {
                devices = [.. e.After.Nodes.Select(x => new Device(x.Id, x.Label ?? string.Empty, x.Bounds.X, x.Bounds.Y, e.After.GetPredecessors(x.Id).FirstOrDefault()?.Id))];
            }
        }
    }

    [Fact]
    public async Task QuickStartWorks()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "web", Type = "server", Bounds = new DiagramRect(0, 0, 120, 60) });
        diagram.Add(new DiagramNode { Id = "db", Type = "database", Bounds = new DiagramRect(300, 0, 120, 60) });
        var connected = new List<string>();
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Connected, e => connected.Add($"{e.Source.ElementId} -> {e.Target.ElementId}")));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        var result = await view.InvokeAsync(() => view.Instance.CommitConnectAsync(new DiagramLinkEnd("web", "out"), new DiagramLinkEnd("db", "in"), "arrow", view.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        Assert.Equal(["web -> db"], connected);
        Assert.Equal(["Server", "Database"], palette.FindAll(".mussel-diagram-palette-item").Select(static x => x.TextContent.Trim()));
        Assert.Equal("ellipse", palette.Find(".mussel-diagram-palette-item[data-mussel-type='database'] .mussel-diagram-palette-shape").LocalName);
        Assert.Empty(diagram.Validate());
        var copy = new Diagram(Schema);
        copy.LoadJson(diagram.ToJson());
        Assert.Equal(new DiagramLinkEnd("db", "in"), Assert.Single(copy.Snapshot.Links).Target);
    }

    [Fact]
    public void TheParametersTheDocumentCallsRequiredAreTheEditorRequiredOnes()
    {
        var components = typeof(MusselDiagramView).Assembly.GetExportedTypes().Where(static x => typeof(IComponent).IsAssignableFrom(x)).ToDictionary(static x => x.Name, StringComparer.Ordinal);
        var expected = new List<string>();
        var documented = new List<string>();
        Type? component = null;
        foreach (var line in File.ReadLines(Path.Combine(TestPaths.Root, "Document", "API.md")))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                component = components.GetValueOrDefault(line.Split(' ')[^1]);
                expected.AddRange(component?.GetProperties().Where(static x => x.IsDefined(typeof(EditorRequiredAttribute), true)).Select(static x => $"{x.ReflectedType!.Name}.{x.Name}") ?? []);
            }
            else if ((component is not null) && (line.Split('|') is [_, var name, _, var value, ..]) && (value.Trim() == "required"))
            {
                documented.Add($"{component.Name}.{name.Trim().Trim('`')}");
            }
        }

        Assert.Equal(["MusselDiagramDragSource.Type", "MusselDiagramMinimap.View", "MusselDiagramPalette.View", "MusselDiagramView.Diagram"], expected.Order(StringComparer.Ordinal));
        Assert.Equal(expected.Order(StringComparer.Ordinal), documented.Order(StringComparer.Ordinal));
    }

    private sealed record Device(string Id, string Name, double X, double Y, string? Upstream);

    private sealed class PictureReference : IJSStreamReference
    {
        public long Length => 3;

        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) => ValueTask.FromResult<Stream>(new MemoryStream([1, 2, 3]));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
