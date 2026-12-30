namespace Example.Client.Models;

using System.Collections.Immutable;
using System.Text.Json.Serialization;

public enum Presence
{
    Office,
    Away,
    Remote,
    Out
}

public sealed record Employee(string Id, string Name, string Department, Presence Presence);

public sealed record SeatPersonData(string EmployeeId);

[JsonSerializable(typeof(SeatPersonData))]
public sealed partial class SeatJsonContext : JsonSerializerContext;

public static class SeatDiagrams
{
    public const string PersonType = "person";

    public const string PresenceBadge = "presence";

    private const string SeatType = "seat";

    private const double SeatWidth = 140;

    private const double SeatHeight = 80;

    private const double PersonWidth = 120;

    private const double PersonHeight = 40;

    private static readonly DiagramThickness SeatPadding = new(10, 30, 10, 10);

    private static readonly DiagramRenderOverride Absent = new() { Opacity = 0.5 };

    public static IReadOnlyList<DiagramBadgeKind> BadgeKinds { get; } = [new() { Name = PresenceBadge, Corner = DiagramCorner.TopRight }];

    public static IReadOnlyList<Employee> Employees { get; } =
    [
        new("e01", "佐藤 健一", "営業部", Presence.Office),
        new("e02", "鈴木 美咲", "営業部", Presence.Out),
        new("e03", "高橋 直樹", "営業部", Presence.Office),
        new("e04", "田中 由美", "営業部", Presence.Away),
        new("e05", "伊藤 大輔", "開発部", Presence.Office),
        new("e06", "渡辺 彩", "開発部", Presence.Office),
        new("e07", "山本 翔太", "開発部", Presence.Remote),
        new("e08", "中村 恵", "開発部", Presence.Office),
        new("e09", "小林 誠", "開発部", Presence.Away),
        new("e10", "加藤 千夏", "開発部", Presence.Office),
        new("e11", "吉田 浩二", "総務部", Presence.Office),
        new("e12", "山田 真由", "総務部", Presence.Office),
        new("e13", "佐々木 亮", "営業部", Presence.Office),
        new("e14", "山口 理恵", "開発部", Presence.Remote),
        new("e15", "松本 隆", "開発部", Presence.Office),
        new("e16", "井上 さくら", "総務部", Presence.Away)
    ];

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = PersonType,
                DisplayName = "社員",
                Size = new DiagramSize(PersonWidth, PersonHeight),
                Permissions = DiagramPermissions.Select | DiagramPermissions.Move | DiagramPermissions.Delete,
                TopLevel = false,
                AllowedParents = [SeatType],
                InPalette = false,
                Look = new DiagramLook { Fill = "var(--example-blue-fill)", Stroke = "var(--example-blue-stroke)" },
                Slots =
                [
                    new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.Top, Format = new DiagramTextFormat { FontWeight = "600" }, MaxLines = 1 },
                    new DiagramLabelSlot { Name = "department", Placement = DiagramLabelPlacement.Bottom, Format = new DiagramTextFormat { FontSize = 11 }, MaxLines = 1 }
                ],
                DataType = SeatJsonContext.Default.SeatPersonData,
                CreateContent = static context => ContentOf(EmployeeOf(context.Value))
            }
        ],
        GroupTypes =
        [
            new DiagramGroupType
            {
                Name = SeatType,
                DisplayName = "座席",
                Size = new DiagramSize(SeatWidth, SeatHeight),
                Permissions = DiagramPermissions.Select,
                Padding = SeatPadding,
                AllowedChildren = [PersonType],
                MaxChildren = 1,
                FillHitTest = true,
                InPalette = false,
                Arrangement = new DiagramStackLayout(),
                Look = new DiagramLook { Fill = "var(--example-node-fill)", Stroke = "var(--example-node-stroke)" },
                Header = new DiagramGroupHeader { Form = DiagramHeaderForm.NameOnly, NameTop = 8 },
                Slots = [new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.Header, MaxLines = 1 }]
            }
        ],
        Layout = new KeepLayout()
    };

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        AddSeats(diagram, "A", 20, 40);
        AddSeats(diagram, "B", 540, 40);
        AddSeats(diagram, "C", 20, 340);
        Assign(diagram, "e01", "A-1");
        Assign(diagram, "e02", "A-2");
        Assign(diagram, "e03", "A-4");
        Assign(diagram, "e04", "A-5");
        Assign(diagram, "e05", "B-1");
        Assign(diagram, "e06", "B-2");
        Assign(diagram, "e07", "B-3");
        Assign(diagram, "e08", "B-4");
        Assign(diagram, "e09", "B-6");
        Assign(diagram, "e11", "C-1");
        Assign(diagram, "e12", "C-2");
        diagram.ClearHistory();
        return diagram;
    }

    public static Employee? EmployeeOf(string? id) => Employees.FirstOrDefault(x => String.Equals(x.Id, id, StringComparison.Ordinal));

    public static Employee? EmployeeOf(DiagramNode node) => EmployeeOf((node.Data as SeatPersonData)?.EmployeeId);

    public static DiagramNode? PersonOf(DiagramSnapshot snapshot, string employeeId) =>
        snapshot.Nodes.FirstOrDefault(x => (x.Data is SeatPersonData data) && String.Equals(data.EmployeeId, employeeId, StringComparison.Ordinal));

    public static string PresenceText(Presence presence) => presence switch
    {
        Presence.Office => "在席",
        Presence.Away => "離席",
        Presence.Remote => "在宅",
        _ => "外出"
    };

    public static string PresenceName(Presence presence) => presence switch
    {
        Presence.Office => "office",
        Presence.Away => "away",
        Presence.Remote => "remote",
        _ => "out"
    };

    public static Dictionary<string, DiagramOverlay> Overlays(DiagramSnapshot snapshot)
    {
        var result = new Dictionary<string, DiagramOverlay>(StringComparer.Ordinal);
        foreach (var node in snapshot.Nodes)
        {
            if (EmployeeOf(node) is { } employee)
            {
                result[node.Id] = new DiagramOverlay
                {
                    Badges = [new DiagramBadge { Kind = PresenceBadge, Text = PresenceText(employee.Presence), Tone = ToneOf(employee.Presence) }],
                    Style = employee.Presence is Presence.Remote or Presence.Out ? Absent : null
                };
            }
        }

        return result;
    }

    private static DiagramBadgeTone ToneOf(Presence presence) => presence switch
    {
        Presence.Office => DiagramBadgeTone.Success,
        Presence.Away => DiagramBadgeTone.Warning,
        Presence.Remote => DiagramBadgeTone.Info,
        _ => DiagramBadgeTone.Default
    };

    private static DiagramContent ContentOf(Employee? employee) => employee is null
        ? new DiagramContent()
        : new DiagramContent { Label = employee.Name, Texts = Texts(employee), Data = new SeatPersonData(employee.Id) };

    private static ImmutableDictionary<string, string> Texts(Employee employee) =>
        ImmutableDictionary<string, string>.Empty.Add("department", employee.Department);

    private static void AddSeats(Diagram diagram, string island, double x, double y)
    {
        for (var i = 0; i < 6; i++)
        {
            var name = String.Create(CultureInfo.InvariantCulture, $"{island}-{i + 1}");
            var (row, column) = Math.DivRem(i, 3);
            diagram.Add(new DiagramGroup { Id = name, Type = SeatType, Bounds = new DiagramRect(x + (column * SeatWidth), y + (row * SeatHeight), SeatWidth, SeatHeight), Label = name });
        }
    }

    private static void Assign(Diagram diagram, string employeeId, string seat)
    {
        var employee = EmployeeOf(employeeId)!;
        var bounds = ((DiagramGroup)diagram.Find(seat)!).Bounds;
        diagram.Add(new DiagramNode
        {
            Id = employee.Id,
            Type = PersonType,
            Bounds = new DiagramRect(bounds.X + SeatPadding.Left, bounds.Y + SeatPadding.Top, PersonWidth, PersonHeight),
            ParentId = seat,
            Label = employee.Name,
            Texts = Texts(employee),
            Data = new SeatPersonData(employee.Id)
        });
    }
}
