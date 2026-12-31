namespace MusselDiagram;

using System.Collections.Immutable;

using static MusselDiagram.TestDiagrams;

internal sealed class RandomChanges(int seed, bool trees = true, bool hand = false, bool ends = false, bool kept = false)
{
    private static readonly DiagramSchema PlainSchema = Schema with
    {
        NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "gateway", Attachable = true }, new DiagramNodeType { Name = "topic" }],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc", Collapsible = true },
            .. Schema.GroupTypes.Skip(1),
            new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content },
            new DiagramGroupType { Name = "stack", Sizing = DiagramSizing.Content, Collapsible = true, Arrangement = new DiagramStackLayout() },
            new DiagramGroupType { Name = "pool", Arrangement = new DiagramStackLayout { Wrap = 2, Alignment = DiagramStackAlignment.Stretch } }
        ],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Form = DiagramLineForm.Curved }]
    };

    private static readonly DiagramSchema TreeSchema = PlainSchema with
    {
        NodeTypes = [.. PlainSchema.NodeTypes.SkipLast(1), new DiagramNodeType { Name = "topic", TreeArrangement = new DiagramMindMapLayout() }],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Form = DiagramLineForm.Curved, Tree = true }]
    };

    private uint state = (uint)seed + 1;

    private int created;

    public Diagram Diagram { get; } = new(WithEnds(trees ? TreeSchema : PlainSchema, ends));

    public void Apply(int count, DiagramWriteOptions? options)
    {
        for (var i = 0; i < count; i++)
        {
            try
            {
                if (Next(6) == 0)
                {
                    using (Diagram.BeginUpdate(options))
                    {
                        Change(null);
                        Change(null);
                        Change(null);
                    }
                }
                else
                {
                    Change(options);
                }
            }
            catch (DiagramException)
            {
            }
        }
    }

    private static DiagramSchema WithEnds(DiagramSchema schema, bool ends) =>
        ends
            ? schema with
            {
                NodeTypes = [.. schema.NodeTypes.Select(static x => x with { Ports = [.. x.Ports.Select(static y => y with { SwitchGroup = y.Direction == DiagramPortDirection.Both ? "side" : null })] })],
                LinkTypes = [.. schema.LinkTypes.Select(static x => x with { EndsAtGroup = x.Name != "line" })]
            }
            : schema;

    private int Next(int count)
    {
        state = (state * 1664525) + 1013904223;
        return (int)(state >> 16) % count;
    }

    private T Pick<T>(IReadOnlyList<T> items) => items.Count > 0 ? items[Next(items.Count)] : throw new DiagramException("There is nothing to pick.");

    private DiagramLinkEnd PortOf(DiagramLinkEnd end) =>
        ((DiagramBox)Diagram.Find(end.ElementId)!).Type == "service" ? end with { PortId = Pick([null, "top", "bottom"]) } : end;

    private void Change(DiagramWriteOptions? options)
    {
        if (kept && (Next(3) == 0))
        {
            ChangeContent(options);
            return;
        }

        var snapshot = Diagram.Snapshot;
        DiagramBox[] boxes = [.. snapshot.Nodes, .. snapshot.Groups];
        DiagramElement[] all = [.. boxes, .. snapshot.Links];
        var groups = snapshot.Groups.Where(static x => x.Kind == DiagramGroupKind.Tree).ToArray();
        var id = $"e{created}";
        var point = new DiagramPoint(Next(80) * 10, Next(80) * 10);
        switch (Next(hand ? 20 : 16))
        {
            case 0:
            case 1:
                created++;
                Diagram.Add(Node(id, point.X, point.Y, Next(2) == 0 ? null : Pick(groups).Id, Pick(["server", "service", "gateway", "topic", "topic"])), options);
                break;
            case 2:
                created++;
                Diagram.Add(Group(id, point.X, point.Y, 300, 200, Next(2) == 0 ? null : Pick(groups).Id) with { Type = Pick(["vpc", "fit", "stack", "pool"]) }, options);
                break;
            case 3:
                created++;
                Diagram.Add(new DiagramGroup { Id = id, Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = [Pick(snapshot.Nodes).Id] }, options);
                break;
            case 4:
            case 5:
                created++;
                var (source, target) = (new DiagramLinkEnd(Pick(boxes).Id), new DiagramLinkEnd(Pick(boxes).Id));
                if (Next(3) == 0)
                {
                    var other = Pick(snapshot.Links);
                    (source, target) = Next(2) == 0 ? (other.Source, other.Target) : (other.Target, other.Source);
                }

                Diagram.Connect(new DiagramLink { Id = id, Type = Pick(["arrow", "line", "branch", "branch"]), Source = PortOf(source), Target = PortOf(target) }, options);
                break;
            case 6:
                Diagram.Delete([Pick(all).Id], options);
                break;
            case 7:
                Diagram.Move([Pick(boxes).Id, Pick(boxes).Id], new DiagramPoint((Next(21) - 10) * 10, (Next(21) - 10) * 10), options);
                break;
            case 8:
                var resized = Pick(boxes);
                Diagram.Resize(resized.Id, resized.Bounds with { Width = 100 + (Next(30) * 10) }, options);
                break;
            case 9:
                Diagram.SetParent([Pick(boxes).Id], Next(3) == 0 ? null : Pick(groups).Id, options);
                break;
            case 10:
                Diagram.BringToFront([Pick(all).Id], options);
                break;
            case 11:
                Diagram.SendBackward([Pick(all).Id, Pick(all).Id], options);
                break;
            case 12:
                var box = Pick(boxes);
                Diagram.Replace(box with { Label = id, Collapsed = !box.Collapsed }, options);
                break;
            case 13:
                Diagram.Replace(Pick(snapshot.Nodes) with { ParentId = Pick(groups).Id, Attachment = new DiagramAttachment(DiagramSide.Right, Next(11) / 10d) }, options);
                break;
            case 14:
                Diagram.Replace(Next(2) == 0 ? Pick(groups) with { Type = Pick(["vpc", "fit", "stack", "pool"]) } : Pick(snapshot.Nodes) with { Type = Pick(["server", "topic"]), Attachment = null }, options);
                break;
            case 15:
                Diagram.Replace(Pick(snapshot.Links) with { Type = Pick(["arrow", "line", "branch"]), Target = new DiagramLinkEnd(Pick(boxes).Id) }, options);
                break;
            default:
                var edited = Pick(snapshot.Links);
                Diagram.Replace(Next(4) == 0 ? edited with { Route = [], RouteState = default } : edited with { Route = Bend(edited.OwnRoute), RouteState = DiagramRouteState.Manual }, options);
                break;
        }
    }

    private void ChangeContent(DiagramWriteOptions? options)
    {
        var snapshot = Diagram.Snapshot;
        var group = Pick([.. snapshot.Groups.Where(static x => x.Kind == DiagramGroupKind.Tree)]);
        var id = $"e{created++}";
        var node = Node(id, group.Bounds.X + (Next(30) * 10), group.Bounds.Y + (Next(30) * 10), group.Id, Pick(["server", "gateway", "topic"]));
        var link = Link($"{id}l", id, Pick(snapshot.Nodes).Id, type: Pick(["arrow", "line", "branch"]));
        var moved = Pick(snapshot.Nodes).Id;
        var kind = Next(3);
        Diagram.Write(options, DiagramChangeOrigin.User, editor =>
        {
            editor.KeptFold = group.Id;
            if (kind == 0)
            {
                editor.SetParent([moved], group.Id);
                return;
            }

            editor.Add(node);
            if (kind == 1)
            {
                editor.Add(link);
            }
        });
    }

    private ImmutableArray<DiagramPoint> Bend(ImmutableArray<DiagramPoint> route)
    {
        var at = Next(Math.Max(route.Length - 1, 1));
        var (x, y) = ((Next(21) - 10) * 10, (Next(21) - 10) * 10);
        return
        [
            .. route[..(at + 1)],
            .. route.Slice(at, Math.Min(route.Length - at, 2)).Select(point => new DiagramPoint(point.X + x, point.Y + y)),
            .. route[(at + 1)..]
        ];
    }
}
