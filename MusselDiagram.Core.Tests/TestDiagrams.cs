namespace MusselDiagram;

using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Nodes;

internal static class TestDiagrams
{
    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "server" },
            new DiagramNodeType
            {
                Name = "service",
                Ports =
                [
                    new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left },
                    new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right },
                    new DiagramPortDefinition { Id = "top", Side = DiagramSide.Top, Ratio = 0.25 },
                    new DiagramPortDefinition { Id = "bottom", Side = DiagramSide.Bottom, Offset = 4 }
                ]
            }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc" },
            new DiagramGroupType { Name = "subnet" },
            new DiagramGroupType { Name = "scaling", Kind = DiagramGroupKind.Overlay }
        ],
        LinkTypes =
        [
            new DiagramLinkType { Name = "arrow" },
            new DiagramLinkType { Name = "line", Form = DiagramLineForm.Straight }
        ],
        DefaultLinkType = "arrow"
    };

    public static DiagramNode Node(string id, double x, double y, string? parentId = null, string type = "server") =>
        new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, 100, 50), ParentId = parentId };

    public static DiagramGroup Group(string id, double x, double y, double width, double height, string? parentId = null) =>
        new() { Id = id, Type = "vpc", Bounds = new DiagramRect(x, y, width, height), ParentId = parentId };

    public static DiagramLink Link(string id, string source, string target, string? sourcePort = null, string? targetPort = null, string type = "arrow") =>
        new() { Id = id, Type = type, Source = new DiagramLinkEnd(source, sourcePort), Target = new DiagramLinkEnd(target, targetPort) };

    public static void SetRoute(Diagram diagram, string id, ImmutableArray<DiagramPoint> route, DiagramRouteState state = DiagramRouteState.Routed)
    {
        var link = (DiagramLink)diagram.Find(id)!;
        diagram.Write(null, DiagramChangeOrigin.Api, editor => editor.ApplyRoutes([(link, link with { Route = route, RouteState = state }, diagram.Snapshot)]));
    }

    public static string WithoutOpenRoutes(string json)
    {
        var document = JsonNode.Parse(json)!;
        foreach (var link in document["links"]!.AsArray())
        {
            link!.AsObject().Remove("openRoute");
            link.AsObject().Remove("openBeside");
        }

        return document.ToJsonString();
    }

    public static DiagramRect Rect(string text)
    {
        var values = text.Split(',').Select(static x => Double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        return new DiagramRect(values[0], values[1], values[2], values[3]);
    }

    public static ImmutableArray<DiagramPoint> Points(string text) =>
        [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static x => x.Split(',')).Select(static x => new DiagramPoint(Double.Parse(x[0], CultureInfo.InvariantCulture), Double.Parse(x[1], CultureInfo.InvariantCulture)))];

    public static string Text(ImmutableArray<DiagramPoint> route) =>
        String.Join(' ', route.Select(static x => String.Create(CultureInfo.InvariantCulture, $"{Math.Round(x.X, 2)},{Math.Round(x.Y, 2)}")));
}
