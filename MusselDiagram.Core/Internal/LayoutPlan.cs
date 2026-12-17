namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed class LayoutPlan
{
    private const double LabelGap = 4;

    private const double SideGap = 6;

    private const double DefaultFontSize = 12;

    private const double LineHeightRatio = 1.25;

    private const double CharacterRatio = 0.6;

    private static readonly DiagramThickness DefaultPadding = new DiagramGroupType { Name = string.Empty }.Padding;

    private static readonly DiagramLayeredLayout DefaultLayout = new();

    private static readonly List<DiagramBox> NoChildren = [];

    private readonly SchemaIndex index;

    private readonly DiagramSnapshot snapshot;

    private readonly string? groupId;

    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

    private readonly List<Entry> roots = [];

    private readonly HashSet<string> linkIds = new(StringComparer.Ordinal);

    private readonly List<object> signature;

    private readonly Scope scope;

    private LayoutPlan(DiagramSnapshot snapshot, SchemaIndex index, IDiagramLayout? layout, string? groupId)
    {
        this.index = index;
        this.snapshot = snapshot;
        this.groupId = groupId;
        scope = new Scope(snapshot, index, groupId);
        signature = scope.Signature();
        Layout = layout ?? (groupId is not null ? Arrangement(scope.Roots[0]) : null) ?? index.Schema.Layout ?? DefaultLayout;
        var nodes = ImmutableArray.CreateBuilder<DiagramLayoutNode>(scope.Roots.Count);
        foreach (var root in scope.Roots)
        {
            nodes.Add(Build(root, groupId is not null ? Layout : null));
        }

        var links = ImmutableArray.CreateBuilder<DiagramLayoutLink>();
        foreach (var link in snapshot.Links)
        {
            var source = scope.Map(link.Source.ElementId, out var sourceMoved);
            var target = scope.Map(link.Target.ElementId, out var targetMoved);
            if ((source is null) || (target is null) || !entries.ContainsKey(source) || !entries.ContainsKey(target) ||
                (String.Equals(source, target, StringComparison.Ordinal) && (scope.IsFollower(link.Source.ElementId) || scope.IsFollower(link.Target.ElementId))))
            {
                continue;
            }

            linkIds.Add(link.Id);
            links.Add(new DiagramLayoutLink
            {
                Id = link.Id,
                Type = link.Type,
                Source = source,
                SourcePort = sourceMoved ? null : link.Source.PortId,
                Target = target,
                TargetPort = targetMoved ? null : link.Target.PortId,
                LabelSize = LabelSizeOf(link)
            });
        }

        Request = new DiagramLayoutRequest { Nodes = nodes.MoveToImmutable(), Links = links.ToImmutable(), GridSize = index.Schema.GridSize };
    }

    public IDiagramLayout Layout { get; }

    public DiagramLayoutRequest Request { get; }

    public bool IsEmpty => roots.Count == 0;

    public static LayoutPlan Create(DiagramSnapshot snapshot, SchemaIndex index, IDiagramLayout? layout, string? groupId)
    {
        if ((groupId is not null) && (snapshot.Find(groupId) is not DiagramGroup { Kind: DiagramGroupKind.Tree }))
        {
            throw new DiagramException($"The element '{groupId}' is not a tree group.");
        }

        return new LayoutPlan(snapshot, index, layout, groupId);
    }

    public bool Matches(DiagramSnapshot current) => signature.SequenceEqual(new Scope(current, index, groupId).Signature());

    public (List<(string Id, DiagramRect Bounds)> Boxes, Dictionary<string, ImmutableArray<DiagramPoint>> Routes) Apply(DiagramLayoutResult result)
    {
        var boxes = new List<(string Id, DiagramRect Bounds)>(entries.Count);
        var resultLeft = Double.PositiveInfinity;
        var resultTop = Double.PositiveInfinity;
        var currentLeft = Double.PositiveInfinity;
        var currentTop = Double.PositiveInfinity;
        foreach (var root in roots)
        {
            var position = result.Positions.TryGetValue(root.Box.Id, out var placed) ? placed : new DiagramPoint(root.LayoutBox.X, root.LayoutBox.Y);
            resultLeft = Math.Min(resultLeft, position.X);
            resultTop = Math.Min(resultTop, position.Y);
            currentLeft = Math.Min(currentLeft, root.LayoutBox.X);
            currentTop = Math.Min(currentTop, root.LayoutBox.Y);
        }

        var shift = new DiagramPoint(currentLeft - resultLeft, currentTop - resultTop);
        var snaps = (Layout is ILevelLayout) && (index.Schema.GridSize > 0);
        var stack = new Stack<(Entry Entry, DiagramPoint TopLeft, bool Snap)>();
        foreach (var root in roots)
        {
            var position = result.Positions.TryGetValue(root.Box.Id, out var placed) ? placed : new DiagramPoint(root.LayoutBox.X, root.LayoutBox.Y);
            stack.Push((root, new DiagramPoint(position.X + shift.X, position.Y + shift.Y), snaps && (groupId is null)));
            while (stack.Count > 0)
            {
                var (entry, topLeft, snap) = stack.Pop();
                var bounds = Place(entry, topLeft, snap);
                for (var i = entry.Children.Count - 1; i >= 0; i--)
                {
                    var child = entry.Children[i];
                    var offset = result.Positions.TryGetValue(child.Box.Id, out var moved) ? moved : new DiagramPoint(child.LayoutBox.X - entry.LayoutBox.X, child.LayoutBox.Y - entry.LayoutBox.Y);
                    stack.Push((child, new DiagramPoint(bounds.X + offset.X, bounds.Y + offset.Y), snaps));
                }
            }
        }

        var routes = new Dictionary<string, ImmutableArray<DiagramPoint>>(StringComparer.Ordinal);
        foreach (var (id, points) in result.Routes)
        {
            if (linkIds.Contains(id) && !points.IsDefaultOrEmpty)
            {
                routes[id] = [.. points.Select(x => new DiagramPoint(x.X + shift.X, x.Y + shift.Y))];
            }
        }

        return (boxes, routes);

        DiagramRect Place(Entry entry, DiagramPoint topLeft, bool snap)
        {
            var size = result.Sizes.TryGetValue(entry.Box.Id, out var resized) ? resized : new DiagramSize(entry.LayoutBox.Width, entry.LayoutBox.Height);
            DiagramRect bounds;
            var folded = scope.IsFolded(entry.Box);
            if (folded || (entry.Box is DiagramNode))
            {
                var shown = scope.ShownBounds(entry.Box);
                var width = Math.Max(size.Width - (entry.LayoutBox.Width - shown.Width), 1);
                var height = Math.Max(size.Height - (entry.LayoutBox.Height - shown.Height), 1);
                var x = topLeft.X + (shown.X - entry.LayoutBox.X);
                var y = topLeft.Y + (shown.Y - entry.LayoutBox.Y);
                if (snap)
                {
                    x = folded ? Snap(x) : Snap(x + (width / 2)) - (width / 2);
                    y = folded ? Snap(y) : Snap(y + (height / 2)) - (height / 2);
                }

                bounds = new DiagramRect(x, y, width, folded ? entry.Box.Bounds.Height : height);
            }
            else
            {
                bounds = new DiagramRect(snap ? Snap(topLeft.X) : topLeft.X, snap ? Snap(topLeft.Y) : topLeft.Y, size.Width, size.Height);
            }

            boxes.Add((entry.Box.Id, bounds));
            var delta = new DiagramPoint(bounds.X - entry.Box.Bounds.X, bounds.Y - entry.Box.Bounds.Y);
            var inner = new HashSet<string>(StringComparer.Ordinal);
            if (folded)
            {
                snapshot.AddDescendants(entry.Box.Id, inner);
            }

            foreach (var follower in scope.Followers.GetValueOrDefault(entry.Box.Id, NoChildren))
            {
                boxes.Add((follower.Id, follower.Bounds.Offset(delta)));
                snapshot.AddDescendants(follower.Id, inner);
            }

            foreach (var id in inner)
            {
                if (snapshot.Find(id) is DiagramBox descendant)
                {
                    boxes.Add((id, descendant.Bounds.Offset(delta)));
                }
            }

            return bounds;
        }
    }

    private double Snap(double value) => Math.Floor((value / index.Schema.GridSize) + 0.5) * index.Schema.GridSize;

    private IDiagramLayout? Arrangement(DiagramBox box) =>
        index.FindBoxType(box) is DiagramGroupType type ? (IDiagramLayout?)type.Arrangement ?? type.Layout : null;

    private DiagramLayoutNode Build(DiagramBox root, IDiagramLayout? layout)
    {
        var stack = new Stack<Frame>();
        stack.Push(Open(root, default, null, layout));
        while (true)
        {
            var frame = stack.Peek();
            var children = scope.ChildrenOf(frame.Entry.Box);
            if (frame.Next < children.Count)
            {
                stack.Push(Open(children[frame.Next++], new DiagramPoint(frame.Entry.Box.Bounds.X, frame.Entry.Box.Bounds.Y), frame.Entry, null));
                continue;
            }

            stack.Pop();
            var node = Close(frame);
            if (stack.Count == 0)
            {
                return node;
            }

            stack.Peek().Children.Add(node);
        }
    }

    private Frame Open(DiagramBox box, DiagramPoint origin, Entry? parent, IDiagramLayout? layout)
    {
        var entry = new Entry(box, LayoutBoxOf(box));
        entries[box.Id] = entry;
        if (parent is null)
        {
            roots.Add(entry);
        }
        else
        {
            parent.Children.Add(entry);
        }

        return new Frame(entry, origin, layout);
    }

    private DiagramLayoutNode Close(Frame frame)
    {
        var box = frame.Entry.Box;
        var layoutBox = frame.Entry.LayoutBox;
        var ports = ImmutableArray.CreateBuilder<DiagramLayoutPort>();
        foreach (var port in LinkRouting.GetPorts(scope.ShownBounds(box), index.PortsOf(box)))
        {
            ports.Add(new DiagramLayoutPort { Id = port.Id, Position = new DiagramPoint(port.Position.X - layoutBox.X, port.Position.Y - layoutBox.Y), Side = port.Side });
        }

        var isGroup = (box is DiagramGroup) && !scope.IsFolded(box);
        var groupType = isGroup ? index.FindBoxType(box) as DiagramGroupType : null;
        return new DiagramLayoutNode
        {
            Id = box.Id,
            Type = box.Type,
            Bounds = new DiagramRect(layoutBox.X - frame.Origin.X, layoutBox.Y - frame.Origin.Y, layoutBox.Width, layoutBox.Height),
            IsGroup = isGroup,
            Ports = ports.ToImmutable(),
            Children = frame.Children.ToImmutable(),
            Padding = isGroup ? groupType?.Padding ?? DefaultPadding : default,
            MinSize = groupType?.MinSize,
            Layout = frame.Layout ?? (isGroup ? Arrangement(box) : null)
        };
    }

    private DiagramRect LayoutBoxOf(DiagramBox box)
    {
        var bounds = box is DiagramNode node ? LabelBoxOf(node) : scope.ShownBounds(box);
        if (!scope.Followers.TryGetValue(box.Id, out var followers))
        {
            return bounds;
        }

        var left = bounds.X;
        var top = bounds.Y;
        var right = bounds.Right;
        var bottom = bounds.Bottom;
        foreach (var follower in followers)
        {
            if (scope.Hidden.Contains(follower.Id))
            {
                continue;
            }

            var rect = follower is DiagramNode followerNode ? LabelBoxOf(followerNode) : scope.ShownBounds(follower);
            left = Math.Min(left, rect.X);
            top = Math.Min(top, rect.Y);
            right = Math.Max(right, rect.Right);
            bottom = Math.Max(bottom, rect.Bottom);
        }

        return new DiagramRect(left, top, right - left, bottom - top);
    }

    private DiagramRect LabelBoxOf(DiagramNode node)
    {
        var bounds = node.Bounds;
        if (index.FindBoxType(node) is not { } type)
        {
            return bounds;
        }

        var left = bounds.X;
        var top = bounds.Y;
        var right = bounds.Right;
        var bottom = bounds.Bottom;
        for (var i = 0; i < type.Slots.Length; i++)
        {
            var slot = type.Slots[i];
            var text = i == 0 ? node.Label : node.Texts.GetValueOrDefault(slot.Name);
            if (String.IsNullOrEmpty(text))
            {
                text = slot.DefaultText;
            }

            if (String.IsNullOrEmpty(text) || (slot.Placement is not (DiagramLabelPlacement.Above or DiagramLabelPlacement.Below or DiagramLabelPlacement.Before or DiagramLabelPlacement.After)))
            {
                continue;
            }

            var width = slot.Width ?? bounds.Width;
            var height = Math.Max(slot.MaxLines ?? 1, 1) * (slot.Format?.FontSize ?? DefaultFontSize) * LineHeightRatio;
            var center = bounds.X + (bounds.Width / 2);
            var middle = bounds.Y + (bounds.Height / 2);
            switch (slot.Placement)
            {
                case DiagramLabelPlacement.Above:
                    left = Math.Min(left, center - (width / 2));
                    right = Math.Max(right, center + (width / 2));
                    top = Math.Min(top, bounds.Y - LabelGap - height);
                    break;
                case DiagramLabelPlacement.Below:
                    left = Math.Min(left, center - (width / 2));
                    right = Math.Max(right, center + (width / 2));
                    bottom = Math.Max(bottom, bounds.Bottom + LabelGap + height);
                    break;
                case DiagramLabelPlacement.Before:
                    left = Math.Min(left, bounds.X - SideGap - width);
                    top = Math.Min(top, middle - (height / 2));
                    bottom = Math.Max(bottom, middle + (height / 2));
                    break;
                default:
                    right = Math.Max(right, bounds.Right + SideGap + width);
                    top = Math.Min(top, middle - (height / 2));
                    bottom = Math.Max(bottom, middle + (height / 2));
                    break;
            }
        }

        return new DiagramRect(left, top, right - left, bottom - top);
    }

    private DiagramSize LabelSizeOf(DiagramLink link)
    {
        var type = index.FindLinkType(link.Type);
        var width = 0d;
        var height = 0d;
        if ((type is null) || type.Slots.IsEmpty)
        {
            Measure(link.Label, null);
        }
        else
        {
            for (var i = 0; i < type.Slots.Length; i++)
            {
                Measure(i == 0 ? link.Label : link.Texts.GetValueOrDefault(type.Slots[i].Name), type.Slots[i].Format);
            }
        }

        return new DiagramSize(width, height);

        void Measure(string? text, DiagramTextFormat? format)
        {
            if (String.IsNullOrEmpty(text))
            {
                return;
            }

            var size = format?.FontSize ?? DefaultFontSize;
            width = Math.Max(width, text.Length * size * CharacterRatio);
            height = Math.Max(height, size * LineHeightRatio);
        }
    }

    private sealed record Entry(DiagramBox Box, DiagramRect LayoutBox)
    {
        public List<Entry> Children { get; } = [];
    }

    private sealed record Frame(Entry Entry, DiagramPoint Origin, IDiagramLayout? Layout)
    {
        public ImmutableArray<DiagramLayoutNode>.Builder Children { get; } = ImmutableArray.CreateBuilder<DiagramLayoutNode>();

        public int Next { get; set; }
    }

    private sealed class Scope
    {
        private readonly DiagramSnapshot snapshot;

        private readonly SchemaIndex index;

        private readonly string? groupId;

        private readonly Dictionary<string, List<DiagramBox>> children = new(StringComparer.Ordinal);

        private readonly HashSet<string> included = new(StringComparer.Ordinal);

        private readonly Dictionary<string, string> leaders = new(StringComparer.Ordinal);

        public Scope(DiagramSnapshot snapshot, SchemaIndex index, string? groupId)
        {
            this.snapshot = snapshot;
            this.index = index;
            this.groupId = groupId;
            if (index.HasTreeLinks)
            {
                FindFollowers();
            }

            foreach (var group in snapshot.Groups)
            {
                Add(group);
            }

            foreach (var node in snapshot.Nodes)
            {
                Add(node);
            }

            if (groupId is not null)
            {
                Roots.Add((DiagramBox)snapshot.Find(groupId)!);
            }
            else
            {
                foreach (var group in snapshot.Groups)
                {
                    if ((group.ParentId is null) && (group.Kind == DiagramGroupKind.Tree) && !leaders.ContainsKey(group.Id))
                    {
                        Roots.Add(group);
                    }
                }

                foreach (var node in snapshot.Nodes)
                {
                    if ((node.ParentId is null) && !leaders.ContainsKey(node.Id))
                    {
                        Roots.Add(node);
                    }
                }
            }

            var stack = new Stack<DiagramBox>(Roots);
            while (stack.Count > 0)
            {
                var box = stack.Pop();
                included.Add(box.Id);
                foreach (var child in ChildrenOf(box))
                {
                    stack.Push(child);
                }
            }
        }

        public List<DiagramBox> Roots { get; } = [];

        public Dictionary<string, List<DiagramBox>> Followers { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Hidden { get; } = new(StringComparer.Ordinal);

        public List<DiagramBox> ChildrenOf(DiagramBox box) => IsFolded(box) ? NoChildren : children.GetValueOrDefault(box.Id, NoChildren);

        public bool IsFolded(DiagramBox box) => index.IsFolded(box) && !String.Equals(box.Id, groupId, StringComparison.Ordinal);

        public DiagramRect ShownBounds(DiagramBox box) => IsFolded(box) ? index.ShownBounds(box) : box.Bounds;

        public bool IsFollower(string id) =>
            leaders.ContainsKey(id) || ((snapshot.Find(id) is DiagramNode { Attachment: not null, ParentId: { } parentId }) && leaders.ContainsKey(parentId)) || (HolderOf(id) is not null);

        public string? Map(string id, out bool moved)
        {
            moved = false;
            if (snapshot.Find(id) is DiagramNode { Attachment: not null, ParentId: { } parentId })
            {
                moved = true;
                id = parentId;
            }

            if (leaders.TryGetValue(id, out var leader))
            {
                moved = true;
                id = leader;
            }

            if (included.Contains(id))
            {
                return id;
            }

            moved = true;
            return HolderOf(id);
        }

        public List<object> Signature()
        {
            var items = new List<object>();
            var stack = new Stack<DiagramBox>(Roots);
            while (stack.Count > 0)
            {
                var box = stack.Pop();
                items.Add((box.Id, box.Bounds, box.ParentId, IsFolded(box)));
                foreach (var carried in Followers.GetValueOrDefault(box.Id, NoChildren).Concat(IsFolded(box) ? snapshot.GetDescendants(box.Id) : []))
                {
                    items.Add((carried.Id, carried.Bounds, carried.ParentId));
                }

                foreach (var child in ChildrenOf(box))
                {
                    stack.Push(child);
                }
            }

            foreach (var link in snapshot.Links)
            {
                if ((Map(link.Source.ElementId, out _) is not null) && (Map(link.Target.ElementId, out _) is not null))
                {
                    items.Add((link.Id, link.Source, link.Target));
                }
            }

            return items;
        }

        private string? HolderOf(string id)
        {
            if (included.Contains(id))
            {
                return null;
            }

            var current = snapshot.Find(id) as DiagramBox;
            while ((current is not null) && !included.Contains(current.Id))
            {
                current = current.ParentId is { } parentId ? snapshot.Find(parentId) as DiagramBox : null;
            }

            return (current is not null) && IsFolded(current) ? current.Id : null;
        }

        private void FindFollowers()
        {
            var trees = snapshot.TreesOf(index);
            if (!trees.HasTrees)
            {
                return;
            }

            foreach (var box in snapshot.Groups.Cast<DiagramBox>().Concat(snapshot.Nodes))
            {
                if ((trees.ParentOf(box.Id) is null) || (LeaderOf(box.Id) is not { } leader) || (snapshot.Find(leader) is not DiagramBox head) ||
                    !String.Equals(head.ParentId, box.ParentId, StringComparison.Ordinal))
                {
                    continue;
                }

                leaders[box.Id] = leader;
                if (!Followers.TryGetValue(leader, out var list))
                {
                    list = [];
                    Followers[leader] = list;
                }

                list.Add(box);
                if (trees.IsInClosedBranch(box.Id))
                {
                    Hidden.Add(box.Id);
                }
            }

            string? LeaderOf(string id)
            {
                var current = id;
                var seen = new HashSet<string>(StringComparer.Ordinal) { id };
                while (trees.IsInClosedBranch(current) && (trees.ParentOf(current) is { } parent) && seen.Add(parent))
                {
                    current = parent;
                }

                if (!String.Equals(trees.RootOf(current), current, StringComparison.Ordinal) && (TreeEdits.ArrangementOf(snapshot, index, trees, current) is not null))
                {
                    return trees.RootOf(current);
                }

                return String.Equals(current, id, StringComparison.Ordinal) ? null : current;
            }
        }

        private void Add(DiagramBox box)
        {
            if ((box.ParentId is not { } parentId) || (box is DiagramGroup { Kind: DiagramGroupKind.Overlay }) || (box is DiagramNode { Attachment: not null }) || leaders.ContainsKey(box.Id))
            {
                return;
            }

            if (!children.TryGetValue(parentId, out var list))
            {
                list = [];
                children[parentId] = list;
            }

            list.Add(box);
        }
    }
}
