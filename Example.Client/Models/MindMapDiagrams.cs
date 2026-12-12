namespace Example.Client.Models;

public static class MindMapDiagrams
{
    public const string Center = "center";

    public const string Topic = "topic";

    public const string Branch = "branch";

    public const string AddChild = nameof(AddChild);

    public const string AddSibling = nameof(AddSibling);

    private const double TopicWidth = 96;

    private const double TopicHeight = 32;

    private static readonly string[] Colors = ["#5794F2", "#73BF69", "#FF9830", "#B877D9", "#F2495C", "#E0B400", "#8AB8FF", "#FF7383"];

    private static readonly DiagramWriteOptions MergeHistory = new() { History = DiagramHistoryMode.Merge };

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = Center,
                DisplayName = "中心",
                Size = new DiagramSize(160, 48),
                MinSize = new DiagramSize(96, 44),
                Sizing = DiagramSizing.Content,
                TreeArrangement = new DiagramMindMapLayout { Spacing = 12, LevelSpacing = 56 },
                Undeletable = true,
                MaxCount = 1,
                InPalette = false,
                Look = new DiagramLook { Fill = "#3274D9", Stroke = "#3274D9" },
                Slots = [new DiagramLabelSlot { Name = "label", Width = 240, DefaultText = "中心", Format = new DiagramTextFormat { FontSize = 16, FontWeight = "600", Color = "#FFFFFF" } }]
            },
            new DiagramNodeType
            {
                Name = Topic,
                DisplayName = "話題",
                Size = new DiagramSize(TopicWidth, TopicHeight),
                MinSize = new DiagramSize(48, 30),
                Sizing = DiagramSizing.Content,
                Slots = [new DiagramLabelSlot { Name = "label", Width = 200, DefaultText = "話題" }]
            }
        ],
        LinkTypes =
        [
            new DiagramLinkType { Name = Branch, DisplayName = "枝", Form = DiagramLineForm.Curved, TargetMarker = DiagramMarker.None, Tree = true, AllowCycles = false, Look = new DiagramLook { StrokeWidth = 2 } }
        ],
        DefaultLinkType = Branch
    };

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        using (diagram.BeginUpdate())
        {
            diagram.Add(new DiagramNode { Id = Center, Type = Center, Label = "新サービスの企画", Bounds = new DiagramRect(-80, -24, 160, 48) });
            AddBranch(diagram, "goal", 1, 0, "目的", ["はじめて使う人が 3 分で最初の結果を得られるように、登録の手順を減らす", "続けて使う人を増やす"]);
            AddBranch(diagram, "users", 1, 1, "利用者", ["小さな店の店主", "店の手伝いをする家族"]);
            AddBranch(diagram, "features", 1, 2, "機能", ["予約の受け付け", "売上の集計", "お知らせの配信"]);
            AddBranch(diagram, "revenue", -1, 3, "収益", ["月額の料金", "決済の手数料"]);
            AddBranch(diagram, "schedule", -1, 4, "日程", ["試作は 1 月", "公開は 4 月"]);
            AddBranch(diagram, "risks", -1, 5, "リスク", ["競合の値下げ", "人手の不足"]);
            diagram.Replace(((DiagramNode)diagram.Find("risks")!) with { Collapsed = true });
        }

        diagram.ClearHistory();
        return diagram;
    }

    public static bool CanAddChild(DiagramSnapshot snapshot, IReadOnlyList<string> ids) =>
        (ids.Count == 1) && (snapshot.Find(ids[0]) is DiagramNode { Type: Center or Topic });

    public static bool CanAddSibling(DiagramSnapshot snapshot, IReadOnlyList<string> ids) =>
        (ids.Count == 1) && (snapshot.Find(ids[0]) is DiagramNode { Type: Topic }) && (ParentOf(snapshot, ids[0]) is not null);

    public static string AddChildTo(Diagram diagram, string parentId)
    {
        var snapshot = diagram.Snapshot;
        var parent = (DiagramNode)snapshot.Find(parentId)!;
        var children = ChildrenOf(snapshot, parentId);
        var isCenter = parent is { Type: Center };
        var x = isCenter ? parent.Bounds.X + ((parent.Bounds.Width - TopicWidth) / 2) : parent.Bounds.X;
        var y = (children.Count == 0 ? parent.Bounds.Y : children.Max(static child => child.Bounds.Bottom)) + 1;
        var color = isCenter ? NextColor(snapshot, parentId, null) : parent.Look?.Stroke;
        return Add(diagram, parent, new DiagramRect(x, y, TopicWidth, TopicHeight), color);
    }

    public static string AddSiblingOf(Diagram diagram, string id)
    {
        var snapshot = diagram.Snapshot;
        var node = (DiagramNode)snapshot.Find(id)!;
        var parent = (DiagramNode)snapshot.Find(ParentOf(snapshot, id)!)!;
        var color = parent is { Type: Center } ? NextColor(snapshot, parent.Id, null) : node.Look?.Stroke;
        return Add(diagram, parent, node.Bounds with { Y = node.Bounds.Y + 1 }, color);
    }

    public static void Recolor(Diagram diagram, IReadOnlyList<string> ids, string targetId)
    {
        if (diagram.Find(targetId) is not DiagramNode target)
        {
            return;
        }

        using (diagram.BeginUpdate(MergeHistory))
        {
            foreach (var id in ids)
            {
                Paint(diagram, id, target is { Type: Center } ? NextColor(diagram.Snapshot, targetId, id) : target.Look?.Stroke);
            }
        }
    }

    private static string Add(Diagram diagram, DiagramNode parent, DiagramRect bounds, string? color)
    {
        var node = new DiagramNode { Type = Topic, Bounds = bounds, Look = color is null ? null : new DiagramBoxLook { Stroke = color } };
        using (diagram.BeginUpdate())
        {
            if (parent.Collapsed)
            {
                diagram.Replace(parent with { Collapsed = false });
            }

            diagram.Add(node);
            diagram.Connect(Link(parent.Id, node.Id, color));
        }

        return node.Id;
    }

    private static void AddBranch(Diagram diagram, string id, int side, int index, string label, string[] children)
    {
        var color = Colors[index % Colors.Length];
        diagram.Add(Node(id, label, color, side * 300, index * 10));
        diagram.Connect(Link(Center, id, color));
        for (var i = 0; i < children.Length; i++)
        {
            var child = String.Create(CultureInfo.InvariantCulture, $"{id}-{i + 1}");
            diagram.Add(Node(child, children[i], color, side * 500, (index * 10) + i));
            diagram.Connect(Link(id, child, color));
        }
    }

    private static void Paint(Diagram diagram, string id, string? color)
    {
        var snapshot = diagram.Snapshot;
        var reached = new HashSet<string>(StringComparer.Ordinal) { id };
        var queue = new Queue<string>([id]);
        while (queue.TryDequeue(out var current))
        {
            if ((snapshot.Find(current) is DiagramNode node) && !String.Equals(node.Look?.Stroke, color, StringComparison.Ordinal))
            {
                diagram.Replace(node with { Look = (node.Look ?? new DiagramBoxLook()) with { Stroke = color } });
            }

            foreach (var link in snapshot.GetLinks(current, DiagramLinkDirection.In))
            {
                if ((link is { Type: Branch }) && !String.Equals(link.Look?.Stroke, color, StringComparison.Ordinal))
                {
                    diagram.Replace(link with { Look = (link.Look ?? new DiagramLinkLook()) with { Stroke = color } });
                }
            }

            foreach (var link in snapshot.GetLinks(current, DiagramLinkDirection.Out))
            {
                if ((link is { Type: Branch }) && reached.Add(link.Target.ElementId))
                {
                    queue.Enqueue(link.Target.ElementId);
                }
            }
        }
    }

    private static string NextColor(DiagramSnapshot snapshot, string centerId, string? exceptId)
    {
        var used = ChildrenOf(snapshot, centerId)
            .Where(x => !String.Equals(x.Id, exceptId, StringComparison.Ordinal))
            .Select(static x => x.Look?.Stroke)
            .ToList();
        return Colors.MinBy(x => used.Count(y => String.Equals(x, y, StringComparison.Ordinal)))!;
    }

    private static string? ParentOf(DiagramSnapshot snapshot, string id) =>
        snapshot.GetLinks(id, DiagramLinkDirection.In).FirstOrDefault(static x => x is { Type: Branch })?.Source.ElementId;

    private static List<DiagramNode> ChildrenOf(DiagramSnapshot snapshot, string id) =>
        [.. snapshot.GetLinks(id, DiagramLinkDirection.Out).Where(static x => x is { Type: Branch }).Select(x => snapshot.Find(x.Target.ElementId)).OfType<DiagramNode>()];

    private static DiagramNode Node(string id, string label, string color, double x, double y) =>
        new() { Id = id, Type = Topic, Label = label, Bounds = new DiagramRect(x, y, TopicWidth, TopicHeight), Look = new DiagramBoxLook { Stroke = color } };

    private static DiagramLink Link(string source, string target, string? color) =>
        new() { Type = Branch, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target), Look = color is null ? null : new DiagramLinkLook { Stroke = color } };
}
