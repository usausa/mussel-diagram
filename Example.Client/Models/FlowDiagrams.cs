namespace Example.Client.Models;

using System.Collections.Immutable;

public static class FlowDiagrams
{
    public const string SequenceFlow = "sequence";

    public const string MessageFlow = "message";

    private const string PoolType = "pool";

    private const string ExternalType = "external";

    private const string LaneType = "lane";

    private const string StartType = "start";

    private const string EndType = "end";

    private const string UserTaskType = "user-task";

    private const string ServiceTaskType = "service-task";

    private const string ExclusiveType = "exclusive";

    private const string ParallelType = "parallel";

    private const double LaneTop = 80;

    private const double LaneBottom = 840;

    private const double LaneWidth = 220;

    private const string TaskPath = "M0.0667,0H0.9333A0.0667,0.1333 0 0 1 1,0.1333V0.8667A0.0667,0.1333 0 0 1 0.9333,1H0.0667A0.0667,0.1333 0 0 1 0,0.8667V0.1333A0.0667,0.1333 0 0 1 0.0667,0Z";

    private static readonly DiagramThickness LanePadding = new(20, 40, 20, 20);

    private static readonly DiagramGroupHeader CenterName = new() { Form = DiagramHeaderForm.NameOnly, NameAlignment = DiagramTextAlignment.Center, NameTop = 10 };

    private static readonly DiagramLabelSlot HeaderSlot = new() { Name = "name", Placement = DiagramLabelPlacement.Header, MaxLines = 1 };

    private static readonly DiagramLook GroupLook = new() { Fill = "none", Stroke = "var(--example-node-stroke)" };

    private static readonly ImmutableArray<string> InLane = [LaneType];

    public static IReadOnlyList<(string Type, string Name)> TaskKinds { get; } = [(UserTaskType, "ユーザータスク"), (ServiceTaskType, "サービスタスク")];

    public static IReadOnlyList<(string Type, string Name)> GatewayKinds { get; } = [(ExclusiveType, "排他ゲートウェイ"), (ParallelType, "並列ゲートウェイ")];

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            EventNode(StartType, "開始イベント", "フローの開始点(図に 1 つまで)", "var(--example-green-fill)", "var(--example-green-stroke)", 1.5) with
            {
                MaxCount = 1,
                Ports = [new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Bottom, Visibility = DiagramPortVisibility.Hover }]
            },
            EventNode(EndType, "終了イベント", "フローの終了点(図に 1 つ以上必要)", "var(--example-node-fill)", "var(--example-critical)", 3) with
            {
                Required = true,
                Ports = [new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Top, Visibility = DiagramPortVisibility.Hover }]
            },
            TaskNode(UserTaskType, "ユーザータスク", "担当者が実行するタスク", "var(--example-blue-fill)", "var(--example-blue-stroke)"),
            TaskNode(ServiceTaskType, "サービスタスク", "システムが自動で実行するタスク", "var(--example-teal-fill)", "var(--example-teal-stroke)"),
            GatewayNode(ExclusiveType, "排他ゲートウェイ", "条件に一致する 1 つの出口へ分岐", "×"),
            GatewayNode(ParallelType, "並列ゲートウェイ", "すべての出口へ同時に分岐し、合流ではすべての到着を待機", "+")
        ],
        GroupTypes =
        [
            new DiagramGroupType
            {
                Name = PoolType,
                DisplayName = "プール",
                Description = "業務全体。担当者ごとにレーンを配置",
                Category = "pool",
                Sizing = DiagramSizing.Content,
                Padding = new DiagramThickness(0, 40, 0, 0),
                Arrangement = new DiagramStackLayout { Spacing = 0, Alignment = DiagramStackAlignment.Stretch },
                Size = new DiagramSize(660, 400),
                Look = GroupLook,
                Header = CenterName,
                Slots = [HeaderSlot],
                AllowedChildren = [LaneType],
                AllowedParents = [],
                ConnectsAsWhole = true,
                InPalette = false,
                Undeletable = true
            },
            new DiagramGroupType
            {
                Name = LaneType,
                DisplayName = "レーン",
                Description = "プール内の担当者または部署",
                Category = "pool",
                Size = new DiagramSize(LaneWidth, 480),
                Padding = LanePadding,
                Look = GroupLook,
                Header = CenterName,
                Slots = [HeaderSlot],
                AllowedChildren = [StartType, EndType, UserTaskType, ServiceTaskType, ExclusiveType, ParallelType],
                AllowedParents = [PoolType],
                TopLevel = false,
                StayInParent = true,
                Permissions = DiagramPermissions.All & ~DiagramPermissions.Connect,
                CreateContent = static _ => new DiagramContent { Label = "新しい担当者" }
            },
            new DiagramGroupType
            {
                Name = ExternalType,
                DisplayName = "外部プール",
                Description = "取引先などの外部組織。メッセージフローで接続",
                Category = "pool",
                Size = new DiagramSize(160, 140),
                Look = GroupLook,
                Header = CenterName,
                Slots = [HeaderSlot],
                AllowedChildren = [],
                AllowedParents = [],
                ConnectsAsWhole = true,
                CreateContent = static _ => new DiagramContent { Label = "取引先" }
            }
        ],
        LinkTypes =
        [
            new DiagramLinkType
            {
                Name = SequenceFlow,
                DisplayName = "シーケンスフロー",
                Look = new DiagramLook { Stroke = "var(--example-flow-line)" },
                Slots = [new DiagramLinkLabelSlot { Name = "condition" }]
            },
            new DiagramLinkType
            {
                Name = MessageFlow,
                DisplayName = "メッセージフロー",
                Look = new DiagramLook { Stroke = "var(--example-flow-line)", Dash = DiagramDash.Dashed },
                SourceMarker = DiagramMarker.Circle,
                TargetMarker = DiagramMarker.OpenArrow,
                Slots = [new DiagramLinkLabelSlot { Name = "message" }]
            }
        ],
        DefaultLinkType = SequenceFlow,
        Categories =
        [
            new DiagramCategory { Name = "event", DisplayName = "イベント" },
            new DiagramCategory { Name = "task", DisplayName = "タスク" },
            new DiagramCategory { Name = "gateway", DisplayName = "ゲートウェイ" },
            new DiagramCategory { Name = "pool", DisplayName = "プールとレーン" }
        ],
        Rules = new DiagramAppRules { CanConnect = CanConnect, CanDelete = CanDelete, Check = Issues }
    };

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "company", Type = PoolType, Bounds = new DiagramRect(40, 40, 660, LaneBottom - 40), Label = "経費精算" });
        diagram.Add(Lane("applicant", 40, "申請者"));
        diagram.Add(Lane("approver", 260, "承認者"));
        diagram.Add(Lane("accounting", 480, "経理"));
        diagram.Add(new DiagramGroup { Id = "bank", Type = ExternalType, Bounds = new DiagramRect(780, 610, 160, 140), Label = "銀行" });
        diagram.Add(Node("occur", StartType, 132, 122, 36, 36, "applicant", "経費発生"));
        diagram.Add(Node("submit", UserTaskType, 90, 200, 120, 60, "applicant", "経費申請"));
        diagram.Add(Node("fix", UserTaskType, 90, 290, 120, 60, "applicant", "申請修正"));
        diagram.Add(Node("review", UserTaskType, 310, 200, 120, 60, "approver", "上長承認"));
        diagram.Add(Node("decide", ExclusiveType, 345, 295, 50, 50, "approver", "承認可否"));
        diagram.Add(Node("split", ParallelType, 345, 385, 50, 50, "approver", null));
        diagram.Add(Node("manager", UserTaskType, 310, 470, 120, 60, "approver", "部長承認"));
        diagram.Add(Node("budget", UserTaskType, 530, 470, 120, 60, "accounting", "予算確認"));
        diagram.Add(Node("join", ParallelType, 565, 565, 50, 50, "accounting", null));
        diagram.Add(Node("pay", ServiceTaskType, 530, 650, 120, 60, "accounting", "支払登録"));
        diagram.Add(Node("paid", EndType, 572, 752, 36, 36, "accounting", "支払完了"));
        diagram.Connect(Flow("occur-submit", new DiagramLinkEnd("occur", "out"), new DiagramLinkEnd("submit")));
        diagram.Connect(Flow("submit-review", new DiagramLinkEnd("submit"), new DiagramLinkEnd("review")));
        diagram.Connect(Flow("review-decide", new DiagramLinkEnd("review"), new DiagramLinkEnd("decide")));
        diagram.Connect(Flow("decide-fix", new DiagramLinkEnd("decide"), new DiagramLinkEnd("fix")) with { Label = "差し戻し" });
        diagram.Connect(Flow("fix-submit", new DiagramLinkEnd("fix"), new DiagramLinkEnd("submit")));
        diagram.Connect(Flow("decide-split", new DiagramLinkEnd("decide"), new DiagramLinkEnd("split")) with { Label = "承認" });
        diagram.Connect(Flow("split-manager", new DiagramLinkEnd("split"), new DiagramLinkEnd("manager")));
        diagram.Connect(Flow("split-budget", new DiagramLinkEnd("split"), new DiagramLinkEnd("budget")));
        diagram.Connect(Flow("manager-join", new DiagramLinkEnd("manager"), new DiagramLinkEnd("join")));
        diagram.Connect(Flow("budget-join", new DiagramLinkEnd("budget"), new DiagramLinkEnd("join")));
        diagram.Connect(Flow("join-pay", new DiagramLinkEnd("join"), new DiagramLinkEnd("pay")));
        diagram.Connect(Flow("pay-paid", new DiagramLinkEnd("pay"), new DiagramLinkEnd("paid", "in")));
        diagram.Connect(new DiagramLink { Id = "pay-bank", Type = MessageFlow, Source = new DiagramLinkEnd("pay"), Target = new DiagramLinkEnd("bank"), Label = "振込依頼" });
        diagram.ClearHistory();
        return diagram;
    }

    public static (string Label, IReadOnlyList<(string Type, string Name)> Items)? KindsOf(string type) => type switch
    {
        UserTaskType or ServiceTaskType => ("タスクの種類", TaskKinds),
        ExclusiveType or ParallelType => ("ゲートウェイの種類", GatewayKinds),
        _ => null
    };

    private static IEnumerable<DiagramGroup> LanesOf(DiagramSnapshot snapshot, string poolId) =>
        snapshot.Groups.Where(x => (x.Type == LaneType) && String.Equals(x.ParentId, poolId, StringComparison.Ordinal));

    private static DiagramRuleResult CanConnect(DiagramConnectionContext context)
    {
        var same = String.Equals(PoolOf(context.Snapshot, context.Source.ElementId), PoolOf(context.Snapshot, context.Target.ElementId), StringComparison.Ordinal);
        return context.LinkType switch
        {
            SequenceFlow when !same => DiagramRuleResult.Reject("シーケンスフローはプールをまたいで接続できません"),
            MessageFlow when same => DiagramRuleResult.Reject("メッセージフローは同じプール内では接続できません"),
            _ => DiagramRuleResult.Allow
        };
    }

    private static DiagramRuleResult CanDelete(DiagramDeletionContext context)
    {
        var deleting = context.ElementIds.ToHashSet(StringComparer.Ordinal);
        foreach (var pool in context.Snapshot.Groups.Where(static x => x.Type == PoolType))
        {
            var lanes = LanesOf(context.Snapshot, pool.Id).ToList();
            if ((lanes.Count > 0) && lanes.All(x => deleting.Contains(x.Id)))
            {
                return DiagramRuleResult.Reject("プールにはレーンが 1 つ以上必要です");
            }
        }

        return DiagramRuleResult.Allow;
    }

    private static IEnumerable<DiagramIssue> Issues(DiagramSnapshot snapshot)
    {
        foreach (var gateway in snapshot.Nodes.Where(static x => x.Type == ExclusiveType))
        {
            var exits = snapshot.Links.Where(x => (x.Type == SequenceFlow) && String.Equals(x.Source.ElementId, gateway.Id, StringComparison.Ordinal)).ToList();
            if (exits.Count < 2)
            {
                continue;
            }

            foreach (var exit in exits.Where(static x => String.IsNullOrWhiteSpace(x.Label)))
            {
                yield return new DiagramIssue(DiagramIssueSeverity.Warning, DiagramIssueKind.App, "ゲートウェイの出口に条件がありません") { ElementIds = [exit.Id] };
            }
        }
    }

    private static string? PoolOf(DiagramSnapshot snapshot, string id)
    {
        for (var box = snapshot.Find(id) as DiagramBox; box is not null; box = box.ParentId is { } parentId ? snapshot.Find(parentId) as DiagramBox : null)
        {
            if (box.Type is PoolType or ExternalType)
            {
                return box.Id;
            }
        }

        return null;
    }

    private static DiagramNodeType EventNode(string name, string displayName, string description, string fill, string stroke, double strokeWidth) =>
        new()
        {
            Name = name,
            DisplayName = displayName,
            Description = description,
            Category = "event",
            Size = new DiagramSize(36, 36),
            Look = new DiagramLook { Shape = DiagramShape.Ellipse, Fill = fill, Stroke = stroke, StrokeWidth = strokeWidth },
            Slots = [new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.After, Width = 90, MaxLines = 2 }],
            AllowedParents = InLane,
            TopLevel = false,
            Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize,
            CreateContent = _ => new DiagramContent { Label = displayName }
        };

    private static DiagramNodeType TaskNode(string name, string displayName, string description, string fill, string stroke) =>
        new()
        {
            Name = name,
            DisplayName = displayName,
            Description = description,
            Category = "task",
            Size = new DiagramSize(120, 60),
            Look = new DiagramLook { Shape = DiagramShape.Path, Path = TaskPath, Fill = fill, Stroke = stroke },
            Slots = [new DiagramLabelSlot { Name = "name", Width = 104, MaxLines = 2 }],
            AllowedParents = InLane,
            TopLevel = false,
            ConnectsAsWhole = true,
            CreateContent = static _ => new DiagramContent { Label = "新しいタスク" }
        };

    private static DiagramNodeType GatewayNode(string name, string displayName, string description, string mark) =>
        new()
        {
            Name = name,
            DisplayName = displayName,
            Description = description,
            Category = "gateway",
            Size = new DiagramSize(50, 50),
            Look = new DiagramLook { Shape = DiagramShape.Diamond, Fill = "var(--example-orange-fill)", Stroke = "var(--example-orange-stroke)" },
            Slots =
            [
                new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.After, Width = 90, MaxLines = 2 },
                new DiagramLabelSlot { Name = "mark", DefaultText = mark, Editable = false, Format = new DiagramTextFormat { FontSize = 24, FontWeight = "bold" } }
            ],
            AllowedParents = InLane,
            TopLevel = false,
            ConnectsAsWhole = true,
            Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize
        };

    private static DiagramGroup Lane(string id, double x, string label) =>
        new() { Id = id, Type = LaneType, Bounds = new DiagramRect(x, LaneTop, LaneWidth, LaneBottom - LaneTop), ParentId = "company", Label = label };

    private static DiagramNode Node(string id, string type, double x, double y, double width, double height, string parentId, string? label) =>
        new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, width, height), ParentId = parentId, Label = label };

    private static DiagramLink Flow(string id, DiagramLinkEnd source, DiagramLinkEnd target) =>
        new() { Id = id, Type = SequenceFlow, Source = source, Target = target };
}
