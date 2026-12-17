namespace MusselDiagram;

using Microsoft.AspNetCore.Components;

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

        var result = await view.InvokeAsync(() => view.Instance.CommitConnectAsync(new DiagramLinkEnd("web", "out"), new DiagramLinkEnd("db", "in"), "arrow", 0));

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
}
