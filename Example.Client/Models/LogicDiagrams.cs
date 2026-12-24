namespace Example.Client.Models;

using System.Collections.Immutable;

public static class LogicDiagrams
{
    public const string Input = "input";

    public const string ValueBadge = "value";

    private const string Output = "output";

    private const string AndGate = "and";

    private const string OrGate = "or";

    private const string XorGate = "xor";

    private const string NotGate = "not";

    private const string Junction = "junction";

    private const string Wire = "wire";

    private const string AndPath = "M0,0L0.667,0A0.333,0.5 0 0 1 0.667,1L0,1Z";

    private const string OrPath = "M0,0Q0.3,0.5 0,1Q0.7,1 1,0.5Q0.7,0 0,0ZM0,0.25L0.11,0.25M0,0.75L0.11,0.75";

    private const string XorPath = "M0.12,0Q0.42,0.5 0.12,1Q0.75,1 1,0.5Q0.75,0 0.12,0ZM0,0Q0.3,0.5 0,1M0,0.25L0.11,0.25M0,0.75L0.11,0.75";

    private const string NotPath = "M0,0L0.8,0.5L0,1ZM0.8,0.5A0.1,0.1 0 1 1 1,0.5A0.1,0.1 0 1 1 0.8,0.5Z";

    private static readonly DiagramPortDefinition Out = new() { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right };

    private static readonly DiagramRenderOverride BoxOn = new() { Fill = "var(--example-green-fill)", Stroke = "var(--example-green-stroke)", StrokeWidth = 2.5 };

    private static readonly DiagramRenderOverride JunctionOn = new() { Fill = "var(--example-green-stroke)", Stroke = "var(--example-green-stroke)" };

    private static readonly DiagramRenderOverride WireOn = new() { Stroke = "var(--example-green-stroke)", StrokeWidth = 2.5 };

    public static IReadOnlyList<DiagramBadgeKind> BadgeKinds { get; } = [new() { Name = ValueBadge, Corner = DiagramCorner.TopRight }];

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            Terminal(Input, "入力", DiagramShape.Rectangle, Out),
            Gate(AndGate, "AND", AndPath, 60, [In("a", 0.25), In("b", 0.75)]),
            Gate(OrGate, "OR", OrPath, 60, [In("a", 0.25), In("b", 0.75)]),
            Gate(XorGate, "XOR", XorPath, 60, [In("a", 0.25), In("b", 0.75)]),
            Gate(NotGate, "NOT", NotPath, 40, [In("a", 0.5)]),
            Terminal(Output, "出力", DiagramShape.Ellipse, In("in", 0.5)),
            new DiagramNodeType
            {
                Name = Junction,
                DisplayName = "分岐点",
                Size = new DiagramSize(8, 8),
                Look = new DiagramLook { Shape = DiagramShape.Ellipse, Fill = "var(--example-electric-line)", Stroke = "var(--example-electric-line)" },
                Ports = [Contact("left", DiagramSide.Left), Contact("top", DiagramSide.Top), Contact("right", DiagramSide.Right), Contact("bottom", DiagramSide.Bottom)],
                Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize
            }
        ],
        LinkTypes =
        [
            new DiagramLinkType
            {
                Name = Wire,
                DisplayName = "配線",
                Jump = DiagramLineJump.Arc,
                TargetMarker = DiagramMarker.None,
                Look = new DiagramLook { Stroke = "var(--example-electric-line)" }
            }
        ],
        DefaultLinkType = Wire
    };

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", Input, 40, 42, 36, 36, "A"));
        diagram.Add(Node("b", Input, 40, 142, 36, 36, "B"));
        diagram.Add(Node("c", Input, 40, 242, 36, 36, "C"));
        diagram.Add(Node("half", XorGate, 220, 50, 60, 40, null));
        diagram.Add(Node("sum", XorGate, 460, 60, 60, 40, null));
        diagram.Add(Node("carry-half", AndGate, 460, 230, 60, 40, null));
        diagram.Add(Node("carry-input", AndGate, 460, 330, 60, 40, null));
        diagram.Add(Node("carry", OrGate, 620, 280, 60, 40, null));
        diagram.Add(Node("s", Output, 780, 62, 36, 36, "S"));
        diagram.Add(Node("c-out", Output, 780, 282, 36, 36, "Co"));
        diagram.Add(Node("a-fork", Junction, 176, 56, 8, 8, null));
        diagram.Add(Node("b-fork", Junction, 116, 156, 8, 8, null));
        diagram.Add(Node("c-fork", Junction, 406, 256, 8, 8, null));
        diagram.Add(Node("half-fork", Junction, 336, 66, 8, 8, null));
        diagram.Connect(Link("a-in", "a", "out", "a-fork", "left"));
        diagram.Connect(Link("a-half", "a-fork", "right", "half", "a"));
        diagram.Connect(Link("a-carry", "a-fork", "bottom", "carry-input", "a"));
        diagram.Connect(Link("b-in", "b", "out", "b-fork", "left"));
        diagram.Connect(Link("b-half", "b-fork", "top", "half", "b"));
        diagram.Connect(Link("b-carry", "b-fork", "bottom", "carry-input", "b"));
        diagram.Connect(Link("c-in", "c", "out", "c-fork", "left"));
        diagram.Connect(Link("c-sum", "c-fork", "top", "sum", "b"));
        diagram.Connect(Link("c-carry", "c-fork", "right", "carry-half", "b"));
        diagram.Connect(Link("half-in", "half", "out", "half-fork", "left"));
        diagram.Connect(Link("half-sum", "half-fork", "right", "sum", "a"));
        diagram.Connect(Link("half-carry", "half-fork", "bottom", "carry-half", "a"));
        diagram.Connect(Link("half-or", "carry-half", "out", "carry", "a"));
        diagram.Connect(Link("input-or", "carry-input", "out", "carry", "b"));
        diagram.Connect(Link("sum-s", "sum", "out", "s", "in"));
        diagram.Connect(Link("carry-out", "carry", "out", "c-out", "in"));
        diagram.ClearHistory();
        return diagram;
    }

    public static Dictionary<string, DiagramOverlay> Overlays(DiagramSnapshot snapshot, IReadOnlySet<string> inputs)
    {
        var values = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var node in snapshot.Nodes)
        {
            Evaluate(snapshot, node, inputs, values);
        }

        var overlays = new Dictionary<string, DiagramOverlay>(StringComparer.Ordinal);
        foreach (var node in snapshot.Nodes.Where(static x => x.Type is Input or Output))
        {
            var on = values[node.Id];
            overlays[node.Id] = new DiagramOverlay { Style = on ? BoxOn : null, Badges = [new DiagramBadge { Kind = ValueBadge, Text = on ? "1" : "0" }] };
        }

        foreach (var node in snapshot.Nodes.Where(x => (x.Type == Junction) && values[x.Id]))
        {
            overlays[node.Id] = new DiagramOverlay { Style = JunctionOn };
        }

        foreach (var link in snapshot.Links.Where(x => values.GetValueOrDefault(x.Source.ElementId)))
        {
            overlays[link.Id] = new DiagramOverlay { Style = WireOn };
        }

        return overlays;
    }

    private static bool Evaluate(DiagramSnapshot snapshot, DiagramNode node, IReadOnlySet<string> inputs, Dictionary<string, bool> values)
    {
        if (values.TryGetValue(node.Id, out var known))
        {
            return known;
        }

        values[node.Id] = false;
        var value = node.Type switch
        {
            Input => inputs.Contains(node.Id),
            AndGate => Read("a") && Read("b"),
            OrGate => Read("a") || Read("b"),
            XorGate => Read("a") != Read("b"),
            NotGate => !Read("a"),
            _ => Read(null)
        };
        values[node.Id] = value;
        return value;

        bool Read(string? port) =>
            (snapshot.Links.FirstOrDefault(x => (x.Target.ElementId == node.Id) && ((port is null) || (x.Target.PortId == port))) is { } link) &&
            (snapshot.Find(link.Source.ElementId) is DiagramNode source) &&
            Evaluate(snapshot, source, inputs, values);
    }

    private static DiagramPortDefinition In(string id, double ratio) =>
        new() { Id = id, Direction = DiagramPortDirection.In, Side = DiagramSide.Left, Ratio = ratio, MaxLinks = 1 };

    private static DiagramPortDefinition Contact(string id, DiagramSide side) =>
        new() { Id = id, Side = side, Visibility = DiagramPortVisibility.Hover };

    private static DiagramNodeType Terminal(string name, string displayName, DiagramShape shape, DiagramPortDefinition port) => new()
    {
        Name = name,
        DisplayName = displayName,
        Size = new DiagramSize(36, 36),
        Look = new DiagramLook { Shape = shape, Fill = "var(--example-node-fill)", Stroke = "var(--example-electric-line)" },
        Slots = [new DiagramLabelSlot { Name = "name", Width = 32, MaxLines = 1 }],
        Ports = [port],
        Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize,
        CreateContent = _ => new DiagramContent { Label = displayName }
    };

    private static DiagramNodeType Gate(string name, string displayName, string path, double width, ImmutableArray<DiagramPortDefinition> inputs) => new()
    {
        Name = name,
        DisplayName = displayName,
        Size = new DiagramSize(width, 40),
        Look = new DiagramLook { Shape = DiagramShape.Path, Path = path, Fill = "var(--example-node-fill)", Stroke = "var(--example-electric-line)" },
        Ports = [.. inputs, Out],
        Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize
    };

    private static DiagramNode Node(string id, string type, double x, double y, double width, double height, string? label) =>
        new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, width, height), Label = label };

    private static DiagramLink Link(string id, string source, string? sourcePort, string target, string? targetPort) =>
        new() { Id = id, Type = Wire, Source = new DiagramLinkEnd(source, sourcePort), Target = new DiagramLinkEnd(target, targetPort) };
}
