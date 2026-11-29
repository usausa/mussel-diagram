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

    private const double MinimumLaneHeight = 160;

    private const string TaskPath = "M0.0667,0H0.9333A0.0667,0.1333 0 0 1 1,0.1333V0.8667A0.0667,0.1333 0 0 1 0.9333,1H0.0667A0.0667,0.1333 0 0 1 0,0.8667V0.1333A0.0667,0.1333 0 0 1 0.0667,0Z";

    private static readonly DiagramThickness LanePadding = new(20, 40, 20, 20);

    private static readonly DiagramWriteOptions MergeHistory = new() { History = DiagramHistoryMode.Merge };

    private static readonly DiagramGroupHeader CenterName = new() { Form = DiagramHeaderForm.NameOnly, NameAlignment = DiagramTextAlignment.Center, NameTop = 10 };

    private static readonly DiagramLabelSlot HeaderSlot = new() { Name = "name", Placement = DiagramLabelPlacement.Header, MaxLines = 1 };

    private static readonly DiagramLook GroupLook = new() { Fill = "none", Stroke = "var(--example-node-stroke)" };

    private static readonly ImmutableArray<string> InLane = [LaneType];

    public static IReadOnlyList<(string Type, string Name)> TaskKinds { get; } = [(UserTaskType, "人の作業"), (ServiceTaskType, "システムの処理")];

    public static IReadOnlyList<(string Type, string Name)> GatewayKinds { get; } = [(ExclusiveType, "排他の分岐"), (ParallelType, "並列の分岐")];

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            EventNode(StartType, "開始", "var(--example-green-fill)", "var(--example-green-stroke)", 1.5) with
            {
                MaxCount = 1,
                Ports = [new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Bottom }]
            },
            EventNode(EndType, "終了", "var(--example-node-fill)", "var(--example-critical)", 3) with
            {
                Required = true,
                Ports = [new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Top }]
            },
            TaskNode(UserTaskType, "人の作業", "var(--example-blue-fill)", "var(--example-blue-stroke)"),
            TaskNode(ServiceTaskType, "システムの処理", "var(--example-teal-fill)", "var(--example-teal-stroke)"),
            GatewayNode(ExclusiveType, "排他の分岐", "×"),
            GatewayNode(ParallelType, "並列の分岐", "+")
        ],
        GroupTypes =
        [
            new DiagramGroupType
            {
                Name = PoolType,
                DisplayName = "プール",
                Category = "pool",
                Sizing = DiagramGroupSizing.Content,
                Padding = new DiagramThickness(0, 40, 0, 0),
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
                CreateContent = static _ => new DiagramContent { Label = "新しい担当" }
            },
            new DiagramGroupType
            {
                Name = ExternalType,
                DisplayName = "相手のプール",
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
                DisplayName = "順序の流れ",
                Look = new DiagramLook { Stroke = "var(--example-flow-line)" },
                Slots = [new DiagramLinkLabelSlot { Name = "condition" }]
            },
            new DiagramLinkType
            {
                Name = MessageFlow,
                DisplayName = "メッセージの流れ",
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
            new DiagramCategory { Name = "task", DisplayName = "作業" },
            new DiagramCategory { Name = "gateway", DisplayName = "分岐" },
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
        diagram.Add(Node("occur", StartType, 132, 122, 36, 36, "applicant", "経費の発生"));
        diagram.Add(Node("submit", UserTaskType, 90, 200, 120, 60, "applicant", "経費の申請"));
        diagram.Add(Node("fix", UserTaskType, 90, 290, 120, 60, "applicant", "申請の修正"));
        diagram.Add(Node("review", UserTaskType, 310, 200, 120, 60, "approver", "上長の承認"));
        diagram.Add(Node("decide", ExclusiveType, 345, 295, 50, 50, "approver", "承認する?"));
        diagram.Add(Node("split", ParallelType, 345, 385, 50, 50, "approver", null));
        diagram.Add(Node("manager", UserTaskType, 310, 470, 120, 60, "approver", "部長の承認"));
        diagram.Add(Node("budget", UserTaskType, 530, 470, 120, 60, "accounting", "予算の確認"));
        diagram.Add(Node("join", ParallelType, 565, 565, 50, 50, "accounting", null));
        diagram.Add(Node("pay", ServiceTaskType, 530, 650, 120, 60, "accounting", "支払いの登録"));
        diagram.Add(Node("paid", EndType, 572, 752, 36, 36, "accounting", "支払いの完了"));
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
        diagram.Connect(new DiagramLink { Id = "pay-bank", Type = MessageFlow, Source = new DiagramLinkEnd("pay"), Target = new DiagramLinkEnd("bank"), Label = "振込の依頼" });
        diagram.ClearHistory();
        return diagram;
    }

    public static IReadOnlyList<(string Type, string Name)>? KindsOf(string type) => type switch
    {
        UserTaskType or ServiceTaskType => TaskKinds,
        ExclusiveType or ParallelType => GatewayKinds,
        _ => null
    };

    public static void Arrange(Diagram diagram, DiagramSnapshot before)
    {
        var snapshot = diagram.Snapshot;
        using (diagram.BeginUpdate(MergeHistory))
        {
            foreach (var pool in snapshot.Groups.Where(static x => x.Type == PoolType))
            {
                ArrangeLanes(diagram, snapshot, before, pool.Id);
            }
        }
    }

    private static void ArrangeLanes(Diagram diagram, DiagramSnapshot snapshot, DiagramSnapshot before, string poolId)
    {
        var lanes = LanesOf(snapshot, poolId).OrderBy(static x => x.Bounds.Center.X).ToList();
        if ((lanes.Count == 0) || Arranged(lanes))
        {
            return;
        }

        var earlier = LanesOf(before, poolId).ToDictionary(static x => x.Id, static x => x.Bounds, StringComparer.Ordinal);
        var moved = lanes.Where(x => earlier.TryGetValue(x.Id, out var bounds) && SameSize(bounds, x.Bounds) && !SamePlace(bounds, x.Bounds)).Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var resized = lanes.Where(x => earlier.TryGetValue(x.Id, out var bounds) && !SameSize(bounds, x.Bounds)).Select(static x => x.Bounds).ToList();
        var kept = lanes.Where(x => earlier.ContainsKey(x.Id) && !moved.Contains(x.Id)).Select(static x => x.Bounds).ToList();
        var known = earlier.Count > 0 ? earlier.Values.ToList() : lanes.Select(static x => x.Bounds).ToList();
        var left = Math.Min(known.Min(static x => x.X), kept.Count > 0 ? kept.Min(static x => x.X) : Double.PositiveInfinity);
        var top = resized.Count > 0 ? resized.Min(static x => x.Y) : known.Min(static x => x.Y);
        var bottom = resized.Count > 0 ? resized.Max(static x => x.Bottom) : known.Max(static x => x.Bottom);
        foreach (var lane in lanes)
        {
            var children = snapshot.Nodes.Where(x => String.Equals(x.ParentId, lane.Id, StringComparison.Ordinal)).Select(static x => x.Bounds).ToList();
            if (children.Count > 0)
            {
                top = Math.Min(top, children.Min(static x => x.Y) - LanePadding.Top);
                bottom = Math.Max(bottom, children.Max(static x => x.Bottom) + LanePadding.Bottom);
            }
        }

        bottom = Math.Max(bottom, top + MinimumLaneHeight);
        var next = left;
        foreach (var lane in lanes)
        {
            var offset = new DiagramPoint(next - lane.Bounds.X, moved.Contains(lane.Id) ? top - lane.Bounds.Y : 0);
            if (!Near(offset.X, 0) || !Near(offset.Y, 0))
            {
                diagram.Move([lane.Id], offset);
            }

            var target = new DiagramRect(next, top, lane.Bounds.Width, bottom - top);
            if ((diagram.Find(lane.Id) is DiagramGroup current) && !(SamePlace(current.Bounds, target) && SameSize(current.Bounds, target)))
            {
                diagram.Resize(lane.Id, target);
            }

            next += lane.Bounds.Width;
        }
    }

    private static bool Arranged(List<DiagramGroup> lanes)
    {
        for (var i = 0; i < lanes.Count; i++)
        {
            var bounds = lanes[i].Bounds;
            if (!Near(bounds.Y, lanes[0].Bounds.Y) || !Near(bounds.Bottom, lanes[0].Bounds.Bottom) || ((i > 0) && !Near(bounds.X, lanes[i - 1].Bounds.Right)))
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<DiagramGroup> LanesOf(DiagramSnapshot snapshot, string poolId) =>
        snapshot.Groups.Where(x => (x.Type == LaneType) && String.Equals(x.ParentId, poolId, StringComparison.Ordinal));

    private static bool SameSize(DiagramRect x, DiagramRect y) => Near(x.Width, y.Width) && Near(x.Height, y.Height);

    private static bool SamePlace(DiagramRect x, DiagramRect y) => Near(x.X, y.X) && Near(x.Y, y.Y);

    private static bool Near(double x, double y) => Math.Abs(x - y) < 0.5;

    private static DiagramRuleResult CanConnect(DiagramConnectionContext context)
    {
        var same = String.Equals(PoolOf(context.Snapshot, context.Source.ElementId), PoolOf(context.Snapshot, context.Target.ElementId), StringComparison.Ordinal);
        return context.LinkType switch
        {
            SequenceFlow when !same => DiagramRuleResult.Reject("順序の流れは同じプールの中でつなぎます"),
            MessageFlow when same => DiagramRuleResult.Reject("メッセージの流れは別のプールとつなぎます"),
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
                return DiagramRuleResult.Reject("プールにはレーンが 1 つ要ります");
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
                yield return new DiagramIssue(DiagramIssueSeverity.Warning, DiagramIssueKind.App, "分岐の出口に条件がありません") { ElementIds = [exit.Id] };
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

    private static DiagramNodeType EventNode(string name, string displayName, string fill, string stroke, double strokeWidth) =>
        new()
        {
            Name = name,
            DisplayName = displayName,
            Category = "event",
            Size = new DiagramSize(36, 36),
            Look = new DiagramLook { Shape = DiagramShape.Ellipse, Fill = fill, Stroke = stroke, StrokeWidth = strokeWidth },
            Slots = [new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.After, Width = 90, MaxLines = 2 }],
            AllowedParents = InLane,
            TopLevel = false,
            Permissions = DiagramPermissions.All & ~DiagramPermissions.Resize,
            CreateContent = _ => new DiagramContent { Label = displayName }
        };

    private static DiagramNodeType TaskNode(string name, string displayName, string fill, string stroke) =>
        new()
        {
            Name = name,
            DisplayName = displayName,
            Category = "task",
            Size = new DiagramSize(120, 60),
            Look = new DiagramLook { Shape = DiagramShape.Path, Path = TaskPath, Fill = fill, Stroke = stroke },
            Slots = [new DiagramLabelSlot { Name = "name", Width = 104, MaxLines = 2 }],
            AllowedParents = InLane,
            TopLevel = false,
            ConnectsAsWhole = true,
            CreateContent = static _ => new DiagramContent { Label = "新しい作業" }
        };

    private static DiagramNodeType GatewayNode(string name, string displayName, string mark) =>
        new()
        {
            Name = name,
            DisplayName = displayName,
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
