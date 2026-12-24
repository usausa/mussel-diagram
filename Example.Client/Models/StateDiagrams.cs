namespace Example.Client.Models;

using System.Collections.Immutable;

public static class StateDiagrams
{
    private const string Prefix = "state";

    private const string InitialType = "initial";

    private const string FinalType = "final";

    private const string StateType = "state";

    private const string CompositeType = "composite";

    private const string TransitionType = "transition";

    private const string FinalIcon = "<circle cx=\"12\" cy=\"12\" r=\"11\" fill=\"none\" stroke=\"var(--example-flow-line)\" stroke-width=\"2\" /><circle cx=\"12\" cy=\"12\" r=\"7\" fill=\"var(--example-flow-line)\" />";

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = InitialType,
                DisplayName = "開始",
                Size = new DiagramSize(24, 24),
                Look = new DiagramLook { Shape = DiagramShape.Ellipse, Fill = "var(--example-flow-line)", Stroke = "none" },
                Ports = EndPorts(DiagramPortDirection.Out),
                Start = true,
                MaxCount = 1,
                Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize
            },
            new DiagramNodeType
            {
                Name = StateType,
                DisplayName = "状態",
                Size = new DiagramSize(130, 50),
                Look = new DiagramLook { CornerRadius = 14, Fill = "var(--example-blue-fill)", Stroke = "var(--example-blue-stroke)" },
                Slots = [new DiagramLabelSlot { Name = "name", Width = 114, MaxLines = 2 }],
                CreateContent = static _ => new DiagramContent { Label = "新しい状態" }
            },
            new DiagramNodeType
            {
                Name = FinalType,
                DisplayName = "終了",
                Size = new DiagramSize(24, 24),
                Look = new DiagramLook { Shape = DiagramShape.Ellipse, Icon = $"{Prefix}:{FinalType}", Fill = "none", Stroke = "none" },
                Ports = EndPorts(DiagramPortDirection.In),
                Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize
            }
        ],
        GroupTypes =
        [
            new DiagramGroupType
            {
                Name = CompositeType,
                DisplayName = "複合状態",
                Size = new DiagramSize(210, 180),
                Look = new DiagramLook { CornerRadius = 14, Fill = "none", Stroke = "var(--example-blue-stroke)" },
                Header = new DiagramGroupHeader { Form = DiagramHeaderForm.NameOnly, NameAlignment = DiagramTextAlignment.Center, NameTop = 10 },
                Slots = [new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.Header, MaxLines = 1 }],
                ConnectsAsWhole = true,
                Collapsible = true,
                CreateContent = static _ => new DiagramContent { Label = "新しい複合状態" }
            }
        ],
        LinkTypes =
        [
            new DiagramLinkType
            {
                Name = TransitionType,
                DisplayName = "遷移",
                CornerRadius = 8,
                AllowSelf = true,
                AllowDuplicate = true,
                Look = new DiagramLook { Stroke = "var(--example-flow-line)" },
                Slots = [new DiagramLinkLabelSlot { Name = "event" }]
            }
        ],
        DefaultLinkType = TransitionType,
        Rules = new DiagramAppRules { Check = Issues },
        IconSets = [new DiagramIconSet { Prefix = Prefix, Icons = [new DiagramIcon { Id = FinalType, Body = FinalIcon }] }]
    };

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "delivery", Type = CompositeType, Bounds = new DiagramRect(860, 60, 210, 250), Label = "配送" });
        diagram.Add(Node("start", InitialType, 40, 123));
        diagram.Add(State("ordered", 120, 110, "受付済み"));
        diagram.Add(State("waiting", 350, 110, "入金待ち"));
        diagram.Add(State("preparing", 620, 110, "出荷準備中"));
        diagram.Add(State("shipping", 900, 110, "配送中") with { ParentId = "delivery" });
        diagram.Add(State("absent", 900, 230, "再配達待ち") with { ParentId = "delivery" });
        diagram.Add(State("held", 620, 300, "保留中"));
        diagram.Add(State("canceled", 350, 300, "キャンセル済み"));
        diagram.Add(State("completed", 1160, 110, "完了"));
        diagram.Add(Node("end", FinalType, 1213, 313));
        diagram.Connect(new DiagramLink { Id = "start-ordered", Type = TransitionType, Source = new DiagramLinkEnd("start", "right"), Target = new DiagramLinkEnd("ordered") });
        diagram.Connect(Transition("ordered-waiting", "ordered", "waiting", "注文確定"));
        diagram.Connect(Transition("waiting-reminded", "waiting", "waiting", "督促"));
        diagram.Connect(Transition("waiting-preparing", "waiting", "preparing", "入金"));
        diagram.Connect(Transition("waiting-canceled", "waiting", "canceled", "期限切れ"));
        diagram.Connect(Transition("preparing-held", "preparing", "held", "在庫切れ"));
        diagram.Connect(Transition("held-preparing", "held", "preparing", "入荷"));
        diagram.Connect(Transition("held-canceled", "held", "canceled", "販売終了"));
        diagram.Connect(Transition("preparing-shipping", "preparing", "shipping", "出荷"));
        diagram.Connect(Transition("shipping-absent", "shipping", "absent", "不在"));
        diagram.Connect(Transition("absent-shipping", "absent", "shipping", "再配達"));
        diagram.Connect(Transition("shipping-completed", "shipping", "completed", "受領"));
        diagram.Connect(new DiagramLink { Id = "completed-end", Type = TransitionType, Source = new DiagramLinkEnd("completed"), Target = new DiagramLinkEnd("end", "top") });
        diagram.ClearHistory();
        return diagram;
    }

    private static IEnumerable<DiagramIssue> Issues(DiagramSnapshot snapshot) =>
        snapshot.GetUnreachable(Schema).Select(static x => new DiagramIssue(DiagramIssueSeverity.Warning, DiagramIssueKind.App, "開始から到達できません") { ElementIds = [x.Id] });

    private static ImmutableArray<DiagramPortDefinition> EndPorts(DiagramPortDirection direction) =>
    [
        EndPort("left", direction, DiagramSide.Left),
        EndPort("top", direction, DiagramSide.Top),
        EndPort("right", direction, DiagramSide.Right),
        EndPort("bottom", direction, DiagramSide.Bottom)
    ];

    private static DiagramPortDefinition EndPort(string id, DiagramPortDirection direction, DiagramSide side) =>
        new() { Id = id, Direction = direction, Side = side, Visibility = DiagramPortVisibility.Hover };

    private static DiagramNode Node(string id, string type, double x, double y) =>
        new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, 24, 24) };

    private static DiagramNode State(string id, double x, double y, string label) =>
        new() { Id = id, Type = StateType, Bounds = new DiagramRect(x, y, 130, 50), Label = label };

    private static DiagramLink Transition(string id, string source, string target, string label) =>
        new() { Id = id, Type = TransitionType, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target), Label = label };
}
