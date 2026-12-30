namespace Example.Client.Models;

using System.Collections.Immutable;
using System.Text.Json.Serialization;

public sealed record RackDeviceData
{
    public string Maker { get; init; } = string.Empty;

    public string Model { get; init; } = string.Empty;

    public string Serial { get; init; } = string.Empty;

    public string Address { get; init; } = string.Empty;
}

[JsonSerializable(typeof(RackDeviceData))]
public sealed partial class RackJsonContext : JsonSerializerContext;

public static class RackDiagrams
{
    public const int Units = 20;

    public const double UnitHeight = 20;

    public const double RackTop = 40;

    public const string Overlap = "ほかの機器と重複しています";

    private const double RackLeft = 40;

    private const double DeviceWidth = 240;

    private const double PortPitch = 14;

    private const string RackType = "rack";

    private const string PduType = "pdu";

    private const string Lan = "lan";

    private const string Power = "power";

    public static ImmutableArray<DiagramRect> Racks { get; } =
    [
        new(0, 0, DeviceWidth + (RackLeft * 2), RackTop + (Units * UnitHeight) + 20),
        new(440, 0, DeviceWidth + (RackLeft * 2), RackTop + (Units * UnitHeight) + 20)
    ];

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            Device("server-1u", "サーバー 1U", 1, "var(--example-orange-fill)", "var(--example-orange-stroke)", [PowerInlet, .. LanPorts(2, 1)]),
            Device("server-2u", "サーバー 2U", 2, "var(--example-orange-fill)", "var(--example-orange-stroke)", [PowerInlet, .. LanPorts(2, 1)]),
            Device("storage", "ストレージ 3U", 3, "var(--example-purple-fill)", "var(--example-purple-stroke)", [PowerInlet, .. LanPorts(2, 1)]),
            Device("switch", "スイッチ 1U", 1, "var(--example-blue-fill)", "var(--example-blue-stroke)", [PowerInlet, Uplink, .. LanPorts(4, 2)]),
            Device(PduType, "PDU 1U", 1, "var(--example-green-fill)", "var(--example-green-stroke)", Outlets(4, 2))
        ],
        GroupTypes =
        [
            new DiagramGroupType
            {
                Name = RackType,
                DisplayName = "ラック",
                Size = new DiagramSize(Racks[0].Width, Racks[0].Height),
                Permissions = DiagramPermissions.Select | DiagramPermissions.EditText,
                Padding = new DiagramThickness(RackLeft, RackTop, RackLeft, 20),
                InPalette = false,
                Look = new DiagramLook { Fill = "none", Stroke = "var(--example-electric-line)", StrokeWidth = 2 },
                Header = new DiagramGroupHeader { Form = DiagramHeaderForm.NameOnly, NameTop = 12, NameAlignment = DiagramTextAlignment.Center },
                Slots = [new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.Header, MaxLines = 1 }]
            }
        ],
        LinkTypes =
        [
            new DiagramLinkType { Name = Lan, DisplayName = "LAN ケーブル", Form = DiagramLineForm.Curved, SourceMarker = DiagramMarker.None, TargetMarker = DiagramMarker.None, Look = new DiagramLook { Stroke = "var(--example-blue-stroke)", StrokeWidth = 2 } },
            new DiagramLinkType { Name = Power, DisplayName = "電源ケーブル", Form = DiagramLineForm.Curved, SourceMarker = DiagramMarker.None, TargetMarker = DiagramMarker.None, Look = new DiagramLook { Stroke = "var(--example-orange-stroke)", StrokeWidth = 2 } }
        ],
        DefaultLinkType = Lan,
        GridSize = UnitHeight / 2,
        Layout = new KeepLayout(),
        Rules = new DiagramAppRules { Check = Issues }
    };

    private static DiagramPortDefinition PowerInlet =>
        new() { Id = "power", Direction = DiagramPortDirection.In, Side = DiagramSide.Left, Ratio = 0.5, Kind = Power, LinkType = Power, Accepts = [PduType], MaxLinks = 1, Label = "電源" };

    private static DiagramPortDefinition Uplink =>
        new() { Id = "uplink", Side = DiagramSide.Left, Ratio = 0.5, Offset = -PortPitch, Kind = Lan, LinkType = Lan, MaxLinks = 1, Label = "アップリンク" };

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "rack-a", Type = RackType, Bounds = Racks[0], Label = "ラック A" });
        diagram.Add(new DiagramGroup { Id = "rack-b", Type = RackType, Bounds = Racks[1], Label = "ラック B" });
        AddDevice(diagram, "sw-a", "switch", 0, 20, "SW-A", "A 社", "SW-24", "S-1001", "10.0.0.2");
        AddDevice(diagram, "web-1", "server-1u", 0, 17, "WEB-1", "B 社", "R110", "R-2001", "10.0.1.11");
        AddDevice(diagram, "web-2", "server-1u", 0, 16, "WEB-2", "B 社", "R110", "R-2002", "10.0.1.12");
        AddDevice(diagram, "db-1", "server-2u", 0, 12, "DB-1", "B 社", "R220", "R-3001", "10.0.1.21");
        AddDevice(diagram, "nas", "storage", 0, 6, "NAS", "C 社", "N312", "N-4001", "10.0.1.31");
        AddDevice(diagram, "pdu-a", PduType, 0, 1, "PDU-A", "D 社", "P-8", "P-5001", string.Empty);
        AddDevice(diagram, "sw-b", "switch", 1, 20, "SW-B", "A 社", "SW-24", "S-1002", "10.0.0.3");
        AddDevice(diagram, "db-2", "server-2u", 1, 16, "DB-2", "B 社", "R220", "R-3002", "10.0.1.22");
        AddDevice(diagram, "backup", "server-1u", 1, 13, "BACKUP", "B 社", "R110", "R-2003", "10.0.1.41");
        AddDevice(diagram, "pdu-b", PduType, 1, 1, "PDU-B", "D 社", "P-8", "P-5002", string.Empty);
        Connect(diagram, Power, "pdu-a", "out1", "sw-a", "power");
        Connect(diagram, Power, "pdu-a", "out2", "web-1", "power");
        Connect(diagram, Power, "pdu-a", "out3", "web-2", "power");
        Connect(diagram, Power, "pdu-a", "out4", "db-1", "power");
        Connect(diagram, Power, "pdu-a", "out5", "nas", "power");
        Connect(diagram, Power, "pdu-b", "out1", "sw-b", "power");
        Connect(diagram, Power, "pdu-b", "out2", "db-2", "power");
        Connect(diagram, Power, "pdu-b", "out3", "backup", "power");
        Connect(diagram, Lan, "sw-a", "lan2", "web-1", "lan1");
        Connect(diagram, Lan, "sw-a", "lan3", "web-2", "lan1");
        Connect(diagram, Lan, "sw-a", "lan4", "db-1", "lan1");
        Connect(diagram, Lan, "sw-a", "lan5", "nas", "lan1");
        Connect(diagram, Lan, "sw-a", "lan1", "sw-b", "uplink");
        Connect(diagram, Lan, "sw-b", "lan1", "db-2", "lan1");
        Connect(diagram, Lan, "sw-b", "lan2", "backup", "lan1");
        diagram.ClearHistory();
        return diagram;
    }

    public static DiagramNode? Place(DiagramSnapshot snapshot, DiagramNode node, double direction)
    {
        if ((node.ParentId is null) || (snapshot.Find(node.ParentId) is not DiagramGroup rack))
        {
            return null;
        }

        var row = (node.Bounds.Y - rack.Bounds.Y - RackTop) / UnitHeight;
        var index = Math.Clamp(direction < 0 ? Math.Ceiling(row - 0.5) : Math.Floor(row + 0.5), 0, Units - UnitsOf(node));
        return node with { Bounds = node.Bounds with { X = rack.Bounds.X + RackLeft, Y = rack.Bounds.Y + RackTop + (index * UnitHeight) } };
    }

    public static bool Overlaps(DiagramSnapshot snapshot, IReadOnlyList<DiagramNode> placed)
    {
        var ids = placed.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var others = snapshot.Nodes.Where(x => !ids.Contains(x.Id)).ToList();
        return placed.Where((x, i) => others.Concat(placed.Skip(i + 1)).Any(y => Overlaps(x, y))).Any();
    }

    public static string PositionOf(DiagramSnapshot snapshot, DiagramNode node)
    {
        if ((node.ParentId is null) || (snapshot.Find(node.ParentId) is not DiagramGroup rack))
        {
            return string.Empty;
        }

        var units = UnitsOf(node);
        var bottom = Units - (int)Math.Round((node.Bounds.Y - rack.Bounds.Y - RackTop) / UnitHeight) - units + 1;
        return units == 1
            ? String.Create(CultureInfo.InvariantCulture, $"{rack.Label} {bottom}U")
            : String.Create(CultureInfo.InvariantCulture, $"{rack.Label} {bottom}～{bottom + units - 1}U");
    }

    private static int UnitsOf(DiagramNode node) => (int)Math.Round(node.Bounds.Height / UnitHeight);

    private static bool Overlaps(DiagramNode a, DiagramNode b) =>
        String.Equals(a.ParentId, b.ParentId, StringComparison.Ordinal) && (a.Bounds.Y < b.Bounds.Bottom) && (b.Bounds.Y < a.Bounds.Bottom);

    private static IEnumerable<DiagramIssue> Issues(DiagramSnapshot snapshot) =>
        snapshot.Nodes.Where(x => snapshot.Nodes.Any(y => !ReferenceEquals(x, y) && Overlaps(x, y)))
            .Select(static x => new DiagramIssue(DiagramIssueSeverity.Error, DiagramIssueKind.App, Overlap) { ElementIds = [x.Id] });

    private static DiagramNodeType Device(string name, string displayName, int units, string fill, string stroke, ImmutableArray<DiagramPortDefinition> ports) => new()
    {
        Name = name,
        DisplayName = displayName,
        Size = new DiagramSize(DeviceWidth, units * UnitHeight),
        Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize,
        TopLevel = false,
        AllowedParents = [RackType],
        Look = new DiagramLook { Fill = fill, Stroke = stroke },
        Slots = [new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.Center, Width = 100, MaxLines = 1 }],
        Ports = ports,
        DataType = RackJsonContext.Default.RackDeviceData,
        DefaultData = new RackDeviceData(),
        CreateContent = _ => new DiagramContent { Label = displayName, Data = new RackDeviceData() }
    };

    private static ImmutableArray<DiagramPortDefinition> LanPorts(int columns, int rows) =>
        Grid(columns, rows, i => new DiagramPortDefinition
        {
            Id = String.Create(CultureInfo.InvariantCulture, $"lan{i}"),
            Side = DiagramSide.Right,
            Kind = Lan,
            LinkType = Lan,
            MaxLinks = 1,
            Label = String.Create(CultureInfo.InvariantCulture, $"LAN {i}")
        });

    private static ImmutableArray<DiagramPortDefinition> Outlets(int columns, int rows) =>
        Grid(columns, rows, i => new DiagramPortDefinition
        {
            Id = String.Create(CultureInfo.InvariantCulture, $"out{i}"),
            Direction = DiagramPortDirection.Out,
            Side = DiagramSide.Left,
            Kind = Power,
            LinkType = Power,
            MaxLinks = 1,
            Label = String.Create(CultureInfo.InvariantCulture, $"コンセント {i}")
        });

    private static ImmutableArray<DiagramPortDefinition> Grid(int columns, int rows, Func<int, DiagramPortDefinition> create) =>
        [.. Enumerable.Range(0, columns).SelectMany(column => Enumerable.Range(0, rows).Select(row => create((column * rows) + row + 1) with { Ratio = (row + 0.5) / rows, Offset = -PortPitch * column }))];

    private static void AddDevice(Diagram diagram, string id, string type, int rack, int unit, string label, string maker, string model, string serial, string address)
    {
        var size = Schema.NodeTypes.First(x => String.Equals(x.Name, type, StringComparison.Ordinal)).Size;
        var bounds = Racks[rack];
        diagram.Add(new DiagramNode
        {
            Id = id,
            Type = type,
            Bounds = new DiagramRect(bounds.X + RackLeft, bounds.Y + RackTop + ((Units - unit + 1) * UnitHeight) - size.Height, size.Width, size.Height),
            ParentId = rack == 0 ? "rack-a" : "rack-b",
            Label = label,
            Data = new RackDeviceData { Maker = maker, Model = model, Serial = serial, Address = address }
        });
    }

    private static void Connect(Diagram diagram, string type, string source, string sourcePort, string target, string targetPort) =>
        diagram.Connect(new DiagramLink { Id = $"{source}-{sourcePort}", Type = type, Source = new DiagramLinkEnd(source, sourcePort), Target = new DiagramLinkEnd(target, targetPort) });
}
