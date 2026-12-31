namespace Example.Client.Models;

using System.Collections.Immutable;
using System.Text.Json.Serialization;

public enum LineageTransform
{
    Same,
    Transform,
    Aggregate
}

public sealed record LineageRow(string Id, string Name, string Detail);

public sealed record LineageRows(IReadOnlyList<LineageRow> Rows);

public sealed record LineageFlow(LineageTransform Transform);

public sealed record LineagePoint(string ElementId, string? RowId);

public sealed record LineageTrace(
    LineagePoint Focus,
    IReadOnlyList<LineagePoint> Upstream,
    IReadOnlyList<LineagePoint> Downstream,
    IReadOnlyList<LineagePoint> Before,
    IReadOnlyList<LineagePoint> After,
    IReadOnlySet<string> UpLinks,
    IReadOnlySet<string> DownLinks);

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(LineageRows))]
[JsonSerializable(typeof(LineageFlow))]
public sealed partial class LineageJsonContext : JsonSerializerContext;

public static class LineageDiagrams
{
    public const string TableType = "table";

    public const string JobType = "job";

    public const string ReportType = "report";

    public const double HeaderHeight = 40;

    public const double RowHeight = 20;

    private const string DatabaseType = "database";

    private const string FlowType = "flow";

    private const string CycleBadge = "cycle";

    private const double TableWidth = 200;

    private const double JobWidth = 240;

    private const double ReportWidth = 200;

    private const double Margin = 40;

    private const double StageGap = 160;

    private const double BlockGap = 40;

    private const double TableGap = 20;

    private static readonly DiagramThickness DatabasePadding = new(20, 40, 20, 20);

    private static readonly DiagramBadge CycleMark = new() { Kind = CycleBadge, Text = "循環", Tone = DiagramBadgeTone.Warning, Tooltip = "テーブル単位で循環しています" };

    private static readonly DiagramBadge SameMark = new() { Text = "無変換" };

    private static readonly DiagramBadge TransformMark = new() { Text = "変換", Tone = DiagramBadgeTone.Info };

    private static readonly DiagramBadge AggregateMark = new() { Text = "集計", Tone = DiagramBadgeTone.Success };

    public static IReadOnlyList<DiagramBadgeKind> BadgeKinds { get; } = [new() { Name = CycleBadge, Corner = DiagramCorner.TopRight }];

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            RowNode(TableType, "テーブル", TableWidth, true),
            RowNode(JobType, "ジョブ", JobWidth, true),
            RowNode(ReportType, "ダッシュボード", ReportWidth, false)
        ],
        GroupTypes =
        [
            new DiagramGroupType
            {
                Name = DatabaseType,
                DisplayName = "DB",
                Sizing = DiagramSizing.Content,
                Padding = DatabasePadding,
                Look = new DiagramLook { Fill = "none", Stroke = "var(--example-node-stroke)", Dash = DiagramDash.Dashed },
                Header = new DiagramGroupHeader { Form = DiagramHeaderForm.NameOnly, NameTop = 12 },
                Slots = [new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.Header, MaxLines = 1 }],
                AllowedChildren = [TableType]
            }
        ],
        LinkTypes =
        [
            new DiagramLinkType
            {
                Name = FlowType,
                DisplayName = "リネージ",
                Look = new DiagramLook { Stroke = "var(--example-flow-line)" },
                TargetMarker = DiagramMarker.Arrow,
                DataType = LineageJsonContext.Default.LineageFlow
            }
        ],
        DefaultLinkType = FlowType
    };

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        IReadOnlyList<IReadOnlyList<Block>> stages =
        [
            [
                Database("ec-db", "EC DB", Table("orders", ("id", "int"), ("customer_id", "int"), ("ordered_at", "timestamp"), ("status", "text")), Table("order_items", ("order_id", "int"), ("product_id", "int"), ("quantity", "int"), ("price", "decimal"))),
                Database("member-db", "会員 DB", Table("customers", ("id", "int"), ("name", "text"), ("prefecture", "text"), ("rank", "text")))
            ],
            [
                Single(Job("load-sales", "売上取り込み", ("order_id", "id"), ("ordered_on", "DATE(ordered_at)"), ("customer_id", "customer_id"), ("amount", "quantity × price"))),
                Single(Job("shape-customers", "会員整形", ("customer_id", "id"), ("region", "地方(prefecture)")))
            ],
            [
                Database("dwh", "DWH", Table("fact_sales", ("order_id", "int"), ("ordered_on", "date"), ("customer_id", "int"), ("amount", "decimal")), Table("dim_customer", ("customer_id", "int"), ("region", "text")))
            ],
            [
                Single(Job("daily-sales", "日次集計", ("day", "ordered_on"), ("region", "region"), ("revenue", "SUM(amount)"), ("orders", "COUNT(order_id)"))),
                Single(Job("rank-customers", "ランク計算", ("customer_id", "customer_id"), ("region", "region"), ("total", "SUM(amount)"), ("rank", "区分(SUM(amount))")))
            ],
            [
                Database("mart", "マート", Table("daily_sales", ("day", "date"), ("region", "text"), ("revenue", "decimal"), ("orders", "int")), Table("customer_rank", ("customer_id", "int"), ("region", "text"), ("total", "decimal"), ("rank", "text")))
            ],
            [
                Single(Report("sales-dashboard", "売上ダッシュボード", ("trend", "売上推移", "折れ線"), ("by-region", "地方別売上", "棒"))),
                Single(Job("write-back-rank", "ランク書き戻し", ("rank", "rank")))
            ]
        ];
        foreach (var box in Arrange(stages))
        {
            diagram.Add(box);
        }

        foreach (var link in Flows())
        {
            diagram.Connect(link);
        }

        diagram.ClearHistory();
        return diagram;
    }

    public static IReadOnlyList<LineageRow> RowsOf(object? data) => data is LineageRows rows ? rows.Rows : [];

    public static LineagePoint? PointAt(DiagramSnapshot snapshot, string id, DiagramPoint? position)
    {
        if (snapshot.Find(id) is not DiagramNode node)
        {
            return null;
        }

        if (position is not { } at)
        {
            return new LineagePoint(id, null);
        }

        var rows = RowsOf(node.Data);
        var index = (int)Math.Floor((at.Y - node.Bounds.Y - HeaderHeight) / RowHeight);
        return new LineagePoint(id, (index >= 0) && (index < rows.Count) ? rows[index].Id : null);
    }

    public static LineageTrace Trace(DiagramSnapshot snapshot, LineagePoint focus)
    {
        if (focus.RowId is null)
        {
            var upstream = snapshot.GetUpstream(focus.ElementId);
            var downstream = snapshot.GetDownstream(focus.ElementId);
            return new LineageTrace(
                focus,
                Points(upstream),
                Points(downstream),
                Points(snapshot.GetPredecessors(focus.ElementId)),
                Points(snapshot.GetSuccessors(focus.ElementId)),
                LinksWithin(snapshot, upstream, focus.ElementId, false),
                LinksWithin(snapshot, downstream, focus.ElementId, true));
        }

        var upLinks = new HashSet<string>(StringComparer.Ordinal);
        var downLinks = new HashSet<string>(StringComparer.Ordinal);
        var up = Walk(snapshot, focus, false, upLinks);
        var down = Walk(snapshot, focus, true, downLinks);
        return new LineageTrace(focus, up, down, Neighbors(snapshot, focus, false), Neighbors(snapshot, focus, true), upLinks, downLinks);
    }

    public static string NameOf(DiagramSnapshot snapshot, LineagePoint point)
    {
        var box = snapshot.Find(point.ElementId) as DiagramBox;
        var label = box?.Label ?? point.ElementId;
        if (point.RowId is not { } row)
        {
            return label;
        }

        var name = RowsOf(box?.Data).FirstOrDefault(x => String.Equals(x.Id, row, StringComparison.Ordinal))?.Name ?? row;
        return $"{label}.{name}";
    }

    public static string KindOf(DiagramSnapshot snapshot, LineagePoint point) => (snapshot.Find(point.ElementId)?.Type, point.RowId is null) switch
    {
        (TableType, true) => "テーブル",
        (TableType, false) => "列",
        (JobType, true) => "ジョブ",
        (JobType, false) => "ジョブの列",
        (ReportType, true) => "ダッシュボード",
        _ => "グラフ"
    };

    public static HashSet<string> Related(DiagramSnapshot snapshot, LineageTrace trace)
    {
        var ids = trace.Upstream.Concat(trace.Downstream).Append(trace.Focus).Select(static x => x.ElementId).ToHashSet(StringComparer.Ordinal);
        ids.UnionWith(snapshot.Groups.Where(x => snapshot.GetChildren(x.Id).Any(child => ids.Contains(child.Id))).Select(static x => x.Id).ToArray());
        ids.UnionWith(trace.UpLinks);
        ids.UnionWith(trace.DownLinks);
        return ids;
    }

    public static HashSet<string> Unrelated(DiagramSnapshot snapshot, HashSet<string> related) =>
        [.. snapshot.Groups.Concat<DiagramElement>(snapshot.Nodes).Concat(snapshot.Links).Select(static x => x.Id).Where(x => !related.Contains(x))];

    public static Dictionary<string, DiagramOverlay> Overlays(DiagramSnapshot snapshot, LineageTrace? trace)
    {
        var result = new Dictionary<string, DiagramOverlay>(StringComparer.Ordinal);
        if (trace is not null)
        {
            var upstream = trace.Upstream.ToLookup(static x => x.ElementId, StringComparer.Ordinal);
            var downstream = trace.Downstream.ToLookup(static x => x.ElementId, StringComparer.Ordinal);
            foreach (var node in snapshot.Nodes)
            {
                if (NodeOverlay(node, trace, [.. upstream[node.Id]], [.. downstream[node.Id]]) is { } overlay)
                {
                    result[node.Id] = overlay;
                }
            }

            foreach (var link in snapshot.Links)
            {
                if (LinkOverlay(link, trace) is { } overlay)
                {
                    result[link.Id] = overlay;
                }
            }
        }

        foreach (var box in snapshot.Cycles)
        {
            var overlay = result.GetValueOrDefault(box.Id) ?? new DiagramOverlay();
            result[box.Id] = overlay with { Badges = [.. overlay.Badges, CycleMark] };
        }

        return result;
    }

    private static DiagramNodeType RowNode(string name, string displayName, double width, bool outputs) => new()
    {
        Name = name,
        DisplayName = displayName,
        Size = new DiagramSize(width, HeaderHeight + RowHeight),
        RowHeaderHeight = HeaderHeight,
        RowHeight = RowHeight,
        Look = new DiagramLook { Fill = "var(--example-node-fill)", Stroke = "var(--example-node-stroke)" },
        Slots = [new DiagramLabelSlot { Name = "name", MaxLines = 1 }],
        DataType = LineageJsonContext.Default.LineageRows,
        GetPorts = box => [.. RowsOf(box.Data).SelectMany((row, index) => Ports(row, index, outputs))]
    };

    private static IEnumerable<DiagramPortDefinition> Ports(LineageRow row, int index, bool outputs)
    {
        yield return new DiagramPortDefinition { Id = InPort(row.Id), Direction = DiagramPortDirection.In, Side = DiagramSide.Left, Row = index, Visibility = DiagramPortVisibility.WhileConnecting, Label = row.Name };
        if (outputs)
        {
            yield return new DiagramPortDefinition { Id = OutPort(row.Id), Direction = DiagramPortDirection.Out, Side = DiagramSide.Right, Row = index, Visibility = DiagramPortVisibility.WhileConnecting, Label = row.Name };
        }
    }

    private static string InPort(string row) => $"{row}:in";

    private static string OutPort(string row) => $"{row}:out";

    private static Block Database(string id, string label, params DiagramNode[] tables) =>
        new(new DiagramGroup { Id = id, Type = DatabaseType, Label = label }, tables);

    private static Block Single(DiagramNode node) => new(null, [node]);

    private static DiagramNode Table(string id, params (string Name, string Type)[] columns) =>
        Node(id, TableType, TableWidth, id, [.. columns.Select(static x => new LineageRow(x.Name, x.Name, x.Type))]);

    private static DiagramNode Job(string id, string label, params (string Output, string Expression)[] steps) =>
        Node(id, JobType, JobWidth, label, [.. steps.Select(static x => new LineageRow(x.Output, x.Output, x.Expression))]);

    private static DiagramNode Report(string id, string label, params (string Id, string Name, string Kind)[] charts) =>
        Node(id, ReportType, ReportWidth, label, [.. charts.Select(static x => new LineageRow(x.Id, x.Name, x.Kind))]);

    private static DiagramNode Node(string id, string type, double width, string label, IReadOnlyList<LineageRow> rows) =>
        new() { Id = id, Type = type, Bounds = new DiagramRect(0, 0, width, HeaderHeight + (rows.Count * RowHeight)), Label = label, Data = new LineageRows(rows) };

    private static List<DiagramBox> Arrange(IReadOnlyList<IReadOnlyList<Block>> stages)
    {
        var heights = stages.Select(static stage => stage.Sum(HeightOf) + ((stage.Count - 1) * BlockGap)).ToList();
        var tallest = heights.Max();
        var boxes = new List<DiagramBox>();
        var x = Margin;
        for (var i = 0; i < stages.Count; i++)
        {
            var y = Margin + ((tallest - heights[i]) / 2);
            foreach (var block in stages[i])
            {
                Place(boxes, block, x, y);
                y += HeightOf(block) + BlockGap;
            }

            x += stages[i].Max(WidthOf) + StageGap;
        }

        return boxes;
    }

    private static void Place(List<DiagramBox> boxes, Block block, double x, double y)
    {
        if (block.Group is not { } group)
        {
            var node = block.Nodes[0];
            boxes.Add(node with { Bounds = node.Bounds with { X = x, Y = y } });
            return;
        }

        boxes.Add(group with { Bounds = new DiagramRect(x, y, WidthOf(block), HeightOf(block)) });
        var top = y + DatabasePadding.Top;
        foreach (var node in block.Nodes)
        {
            boxes.Add(node with { Bounds = node.Bounds with { X = x + DatabasePadding.Left, Y = top }, ParentId = group.Id });
            top += node.Bounds.Height + TableGap;
        }
    }

    private static double HeightOf(Block block) =>
        block.Group is null
            ? block.Nodes[0].Bounds.Height
            : DatabasePadding.Top + block.Nodes.Sum(static x => x.Bounds.Height) + ((block.Nodes.Count - 1) * TableGap) + DatabasePadding.Bottom;

    private static double WidthOf(Block block) =>
        block.Group is null
            ? block.Nodes[0].Bounds.Width
            : DatabasePadding.Left + block.Nodes.Max(static x => x.Bounds.Width) + DatabasePadding.Right;

    private static IEnumerable<DiagramLink> Flows() =>
    [
        Flow("orders", "id", "load-sales", "order_id", LineageTransform.Same),
        Flow("orders", "ordered_at", "load-sales", "ordered_on", LineageTransform.Transform),
        Flow("orders", "customer_id", "load-sales", "customer_id", LineageTransform.Same),
        Flow("order_items", "quantity", "load-sales", "amount", LineageTransform.Transform),
        Flow("order_items", "price", "load-sales", "amount", LineageTransform.Transform),
        Flow("load-sales", "order_id", "fact_sales", "order_id"),
        Flow("load-sales", "ordered_on", "fact_sales", "ordered_on"),
        Flow("load-sales", "customer_id", "fact_sales", "customer_id"),
        Flow("load-sales", "amount", "fact_sales", "amount"),
        Flow("customers", "id", "shape-customers", "customer_id", LineageTransform.Same),
        Flow("customers", "prefecture", "shape-customers", "region", LineageTransform.Transform),
        Flow("shape-customers", "customer_id", "dim_customer", "customer_id"),
        Flow("shape-customers", "region", "dim_customer", "region"),
        Flow("fact_sales", "ordered_on", "daily-sales", "day", LineageTransform.Same),
        Flow("dim_customer", "region", "daily-sales", "region", LineageTransform.Same),
        Flow("fact_sales", "amount", "daily-sales", "revenue", LineageTransform.Aggregate),
        Flow("fact_sales", "order_id", "daily-sales", "orders", LineageTransform.Aggregate),
        Flow("daily-sales", "day", "daily_sales", "day"),
        Flow("daily-sales", "region", "daily_sales", "region"),
        Flow("daily-sales", "revenue", "daily_sales", "revenue"),
        Flow("daily-sales", "orders", "daily_sales", "orders"),
        Flow("fact_sales", "customer_id", "rank-customers", "customer_id", LineageTransform.Same),
        Flow("dim_customer", "region", "rank-customers", "region", LineageTransform.Same),
        Flow("fact_sales", "amount", "rank-customers", "total", LineageTransform.Aggregate),
        Flow("fact_sales", "amount", "rank-customers", "rank", LineageTransform.Aggregate),
        Flow("rank-customers", "customer_id", "customer_rank", "customer_id"),
        Flow("rank-customers", "region", "customer_rank", "region"),
        Flow("rank-customers", "total", "customer_rank", "total"),
        Flow("rank-customers", "rank", "customer_rank", "rank"),
        Flow("daily_sales", "day", "sales-dashboard", "trend"),
        Flow("daily_sales", "revenue", "sales-dashboard", "trend"),
        Flow("daily_sales", "region", "sales-dashboard", "by-region"),
        Flow("daily_sales", "revenue", "sales-dashboard", "by-region"),
        Flow("customer_rank", "rank", "write-back-rank", "rank", LineageTransform.Same),
        Flow("write-back-rank", "rank", "customers", "rank")
    ];

    private static DiagramLink Flow(string source, string sourceRow, string target, string targetRow, LineageTransform? transform = null) =>
        new()
        {
            Id = $"{source}.{sourceRow}-to-{target}.{targetRow}",
            Type = FlowType,
            Source = new DiagramLinkEnd(source, OutPort(sourceRow)),
            Target = new DiagramLinkEnd(target, InPort(targetRow)),
            Data = transform is { } kind ? new LineageFlow(kind) : null
        };

    private static List<LineagePoint> Points(IEnumerable<DiagramBox> boxes) => [.. boxes.Select(static x => new LineagePoint(x.Id, null))];

    private static HashSet<string> LinksWithin(DiagramSnapshot snapshot, IEnumerable<DiagramBox> reached, string focus, bool forward)
    {
        var ids = reached.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var links = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in snapshot.Links)
        {
            var (from, to) = forward ? (link.Source.ElementId, link.Target.ElementId) : (link.Target.ElementId, link.Source.ElementId);
            if ((String.Equals(from, focus, StringComparison.Ordinal) || ids.Contains(from)) && ids.Contains(to))
            {
                links.Add(link.Id);
            }
        }

        return links;
    }

    private static List<LineagePoint> Walk(DiagramSnapshot snapshot, LineagePoint focus, bool forward, HashSet<string> links)
    {
        var seen = new HashSet<LineagePoint> { focus };
        var queue = new Queue<LineagePoint>([focus]);
        var reached = new List<LineagePoint>();
        while (queue.TryDequeue(out var point))
        {
            foreach (var link in Step(snapshot, point, forward))
            {
                links.Add(link.Id);
                var next = Next(link, forward);
                if (seen.Add(next))
                {
                    reached.Add(next);
                    queue.Enqueue(next);
                }
            }
        }

        return reached;
    }

    private static List<LineagePoint> Neighbors(DiagramSnapshot snapshot, LineagePoint focus, bool forward)
    {
        var through = !IsJob(snapshot, focus.ElementId);
        var result = new List<LineagePoint>();
        foreach (var link in Step(snapshot, focus, forward))
        {
            var next = Next(link, forward);
            if (through && IsJob(snapshot, next.ElementId))
            {
                result.AddRange(Step(snapshot, next, forward).Select(x => Next(x, forward)));
            }
            else
            {
                result.Add(next);
            }
        }

        return [.. result.Distinct()];
    }

    private static ImmutableArray<DiagramLink> Step(DiagramSnapshot snapshot, LineagePoint point, bool forward) =>
        point.RowId is { } row
            ? snapshot.GetLinks(point.ElementId, forward ? DiagramLinkDirection.Out : DiagramLinkDirection.In, forward ? OutPort(row) : InPort(row))
            : [];

    private static LineagePoint Next(DiagramLink link, bool forward)
    {
        var end = forward ? link.Target : link.Source;
        return new LineagePoint(end.ElementId, end.PortId is { } port ? port[..port.LastIndexOf(':', StringComparison.Ordinal)] : null);
    }

    private static bool IsJob(DiagramSnapshot snapshot, string id) => snapshot.Find(id) is DiagramNode { Type: JobType };

    private static DiagramOverlay? NodeOverlay(DiagramNode node, LineageTrace trace, List<LineagePoint> upstream, List<LineagePoint> downstream)
    {
        var selected = String.Equals(node.Id, trace.Focus.ElementId, StringComparison.Ordinal);
        if (!selected && (upstream.Count == 0) && (downstream.Count == 0))
        {
            return null;
        }

        var states = ImmutableArray.CreateBuilder<string>();
        states.Add(selected ? "lineage-selected" : $"lineage-{RelationOf(upstream.Count > 0, downstream.Count > 0)}");
        var rows = RowsOf(node.Data);
        for (var i = 0; i < rows.Count; i++)
        {
            var id = rows[i].Id;
            var up = upstream.Exists(x => String.Equals(x.RowId, id, StringComparison.Ordinal));
            var down = downstream.Exists(x => String.Equals(x.RowId, id, StringComparison.Ordinal));
            if (selected && String.Equals(trace.Focus.RowId, id, StringComparison.Ordinal))
            {
                states.Add(String.Create(CultureInfo.InvariantCulture, $"selected-{i}"));
            }
            else if (up || down)
            {
                states.Add(String.Create(CultureInfo.InvariantCulture, $"{RelationOf(up, down)}-{i}"));
            }
        }

        return new DiagramOverlay { States = states.ToImmutable() };
    }

    private static DiagramOverlay? LinkOverlay(DiagramLink link, LineageTrace trace)
    {
        var up = trace.UpLinks.Contains(link.Id);
        var down = trace.DownLinks.Contains(link.Id);
        if (!up && !down)
        {
            return null;
        }

        var overlay = new DiagramOverlay { States = [$"lineage-{RelationOf(up, down)}"] };
        return (trace.Focus.RowId is not null) && (link.Data is LineageFlow flow) ? overlay with { Badges = [MarkOf(flow.Transform)] } : overlay;
    }

    private static string RelationOf(bool up, bool down) => up ? (down ? "both" : "up") : "down";

    private static DiagramBadge MarkOf(LineageTransform transform) => transform switch
    {
        LineageTransform.Transform => TransformMark,
        LineageTransform.Aggregate => AggregateMark,
        _ => SameMark
    };

    private sealed record Block(DiagramGroup? Group, IReadOnlyList<DiagramNode> Nodes);
}
