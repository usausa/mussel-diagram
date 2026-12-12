namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;

internal sealed class SnapshotEditor
{
    internal const double Limit = 1e12;

    internal const double RouteRange = 2 * Limit;

    private const double Tolerance = 1e-6;

    private static readonly DiagramThickness DefaultPadding = new DiagramGroupType { Name = string.Empty }.Padding;

    private readonly SchemaIndex index;

    private readonly DiagramSnapshot source;

    private readonly ImmutableDictionary<string, DiagramElement>.Builder elements;

    private readonly ElementList<DiagramNode> nodes;

    private readonly ElementList<DiagramGroup> groups;

    private readonly ElementList<DiagramLink> links;

    private readonly ElementList<DiagramSharedItem> sharedItems;

    private readonly HashSet<string> touched = new(StringComparer.Ordinal);

    private readonly HashSet<string> rerouted = new(StringComparer.Ordinal);

    private readonly List<DiagramRect> dirty = [];

    private readonly HashSet<string> treeSeeds = new(StringComparer.Ordinal);

    private readonly HashSet<string> newParents = new(StringComparer.Ordinal);

    private DiagramRect? dirtyBounds;

    private readonly List<PendingRoute> pendingRoutes = [];

    private readonly HashSet<string> deferred = new(StringComparer.Ordinal);

    private readonly HashSet<string> staleLinks = new(StringComparer.Ordinal);

    private ObstacleIndex? obstacles;

    private Dictionary<string, ImmutableArray<DiagramPoint>>? providedRoutes;

    private Dictionary<string, List<string>>? allChildren;

    private bool nodesChanged;

    private bool treesEdited;

    private TreeIndex? currentTrees;

    private TreeIndex? shownTrees;

    private bool reorder;

    private (string ParentId, HashSet<string> Above)? sharedAbove;

    public SnapshotEditor(DiagramSnapshot source, SchemaIndex index)
    {
        this.source = source;
        this.index = index;
        elements = source.Elements.ToBuilder();
        nodes = new ElementList<DiagramNode>(source.Nodes);
        groups = new ElementList<DiagramGroup>(source.Groups);
        links = new ElementList<DiagramLink>(source.Links);
        sharedItems = new ElementList<DiagramSharedItem>(source.SharedItems);
    }

    public bool SkipKindCheck { get; init; }

    public bool SkipCycleCheck { get; init; }

    public bool KeepMissingPorts { get; init; }

    public bool SkipRoutes { get; init; }

    public bool SkipAppRouter { get; init; }

    public bool DeferRoutes { get; init; }

    public RouteBudget? Budget { get; init; }

    public bool WaitForRoutes { get; init; }

    public IReadOnlyCollection<string> DeferredLinks => deferred;

    public ChangeSet Changes { get; } = new();

    public IReadOnlyList<PendingRoute> PendingRoutes => pendingRoutes;

    public DiagramElement? Find(string id) => elements.GetValueOrDefault(id);

    private ObstacleIndex Obstacles => obstacles ??= nodesChanged ? new ObstacleIndex(VisibleNodes(), index) : source.ObstaclesFor(index);

    public DiagramSnapshot Build(long version) =>
        new(version, elements.ToImmutable(), nodes.ToImmutable(), groups.ToImmutable(), links.ToImmutable(), sharedItems.ToImmutable(), nodesChanged ? obstacles : source.CachedObstacles, currentTrees);

    public void Complete()
    {
        if (reorder)
        {
            ReorderGroups();
        }

        if (index.HasTreeLinks)
        {
            ExpandParents();
            ArrangeTrees();
        }

        ResizeGroups();
        PlaceAttachments();
        if (treesEdited)
        {
            UpdateHidden();
        }

        if (!SkipRoutes)
        {
            if (treesEdited)
            {
                FindStaleTreeLinks();
            }

            RerouteLinks();
        }

        touched.Clear();
        rerouted.Clear();
        dirty.Clear();
        staleLinks.Clear();
        treeSeeds.Clear();
        reorder = false;
        allChildren = null;
        if (WaitForRoutes)
        {
            WaitRoutes();
        }
    }

    public void Add(DiagramElement element)
    {
        Add(element, true);
        Changes.Targets.Add(element.Id);
    }

    public void AddWithRoute(DiagramLink link)
    {
        Changes.Targets.Add(link.Id);
        if ((link.Route.Length >= 2) &&
            (elements.GetValueOrDefault(link.Source.ElementId) is DiagramBox sourceBox) &&
            (elements.GetValueOrDefault(link.Target.ElementId) is DiagramBox targetBox))
        {
            if (IsTreeLink(link))
            {
                Add(link with { RouteState = DiagramRouteState.Routed, RouteError = null }, false);
                return;
            }

            var (start, end) = AnchorsOf(link, sourceBox, targetBox);
            if (Near(start.Position, link.Route[0]) && Near(end.Position, link.Route[^1]))
            {
                Add(link with { RouteState = DiagramRouteState.Routed, RouteError = null }, false);
                return;
            }
        }

        Add(link, true);
    }

    public void Resize(string id, DiagramRect bounds)
    {
        if (elements.GetValueOrDefault(id) is not DiagramBox box)
        {
            throw new DiagramException($"The element '{id}' is not a node or a group.");
        }

        if ((box.Bounds == bounds) || (box is DiagramGroup { Kind: DiagramGroupKind.Overlay }) || (index.FindBoxType(box) is { Sizing: DiagramSizing.Content }))
        {
            return;
        }

        Replace(box with { Bounds = bounds });
    }

    public void Fit(string id, DiagramSize size)
    {
        if ((elements.GetValueOrDefault(id) is not DiagramNode node) || (index.FindBoxType(node) is not { Sizing: DiagramSizing.Content } type))
        {
            return;
        }

        var width = Math.Max(size.Width, type.MinSize?.Width ?? 0);
        var height = Math.Max(size.Height, type.MinSize?.Height ?? 0);
        var bounds = node.Bounds;
        if (Near(bounds.Width, width) && Near(bounds.Height, height))
        {
            return;
        }

        Replace(node with { Bounds = new DiagramRect(bounds.X + ((bounds.Width - width) / 2), bounds.Y + ((bounds.Height - height) / 2), width, height) });
    }

    public void ApplyLayout(List<(string Id, DiagramRect Bounds)> boxes, Dictionary<string, ImmutableArray<DiagramPoint>> routes)
    {
        foreach (var (id, bounds) in boxes)
        {
            if ((elements.GetValueOrDefault(id) is DiagramBox box) && !Near(box.Bounds, bounds))
            {
                Replace(box with { Bounds = bounds });
            }
        }

        if (routes.Count > 0)
        {
            providedRoutes = routes;
        }
    }

    public void Reconnect(string linkId, DiagramLinkEndSide side, DiagramLinkEnd end)
    {
        if (elements.GetValueOrDefault(linkId) is not DiagramLink link)
        {
            throw new DiagramException($"The element '{linkId}' is not a link.");
        }

        Replace(side == DiagramLinkEndSide.Source ? link with { Source = end } : link with { Target = end });
    }

    public List<string> RouteDeferred(IEnumerable<string> ids)
    {
        var taken = new List<string>();
        foreach (var id in ids)
        {
            if ((taken.Count > 0) && (Budget is { Exceeded: true }))
            {
                break;
            }

            taken.Add(id);
            if (elements.GetValueOrDefault(id) is DiagramLink { RouteState: DiagramRouteState.Provisional } link)
            {
                Reroute(link, true);
            }
        }

        return taken;
    }

    public void RequestRoutes(IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            if (elements.GetValueOrDefault(id) is DiagramLink { RouteState: DiagramRouteState.Provisional } link)
            {
                Reroute(link, false);
            }
        }
    }

    public void ApplyRoutes(IEnumerable<(DiagramLink Original, DiagramLink Routed, DiagramSnapshot Routing)> results)
    {
        foreach (var (original, routed, routing) in results)
        {
            if (elements.GetValueOrDefault(original.Id) is not DiagramLink current)
            {
                continue;
            }

            var link = routed;
            if (!ReferenceEquals(current, original))
            {
                if (current.RouteState != DiagramRouteState.Provisional)
                {
                    continue;
                }

                if (!SameRoute(current, routed, routing))
                {
                    deferred.Add(current.Id);
                    continue;
                }

                link = current with { Route = routed.Route, RouteState = routed.RouteState, RouteError = routed.RouteError };
            }

            if (!ReferenceEquals(routing.ObstaclesFor(index), Obstacles) && !Avoids(link))
            {
                deferred.Add(link.Id);
                continue;
            }

            Put(link);
            Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
        }
    }

    private bool SameRoute(DiagramLink current, DiagramLink routed, DiagramSnapshot routing) =>
        (current.Source == routed.Source) && (current.Target == routed.Target) && String.Equals(current.Type, routed.Type, StringComparison.Ordinal) &&
        (LinkRouting.FormOf(index.FindLinkType(current.Type), current.Look) == LinkRouting.FormOf(index.FindLinkType(routed.Type), routed.Look)) &&
        SameEnd(current.Source.ElementId, routing) && SameEnd(current.Target.ElementId, routing);

    private bool SameEnd(string id, DiagramSnapshot routing) =>
        (elements.GetValueOrDefault(id) is { } mine) && (routing.Find(id) is { } theirs) && SnapshotContent.Same(mine, theirs);

    private bool Avoids(DiagramLink link)
    {
        var sourceBox = (DiagramBox)elements[link.Source.ElementId];
        var targetBox = (DiagramBox)elements[link.Target.ElementId];
        var margin = index.FindLinkType(link.Type)?.ObstacleMargin ?? LinkRouting.DefaultObstacleMargin;
        return OrthogonalRouter.Avoids(link.Route, Obstacles, sourceBox.Id, targetBox.Id, margin, sourceBox.Bounds, targetBox.Bounds);
    }

    public void CompleteRoute(PendingRoute route, Task<DiagramRouteResult> task)
    {
        if (elements.GetValueOrDefault(route.LinkId) is not DiagramLink link)
        {
            return;
        }

        var current = Prepare(link);
        if ((current.Request is not { } request) || !SameRequest(request, route.Request))
        {
            Put(Track(RouteOf(link)));
            Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
            return;
        }

        Put(Routed(link, ResultOf(task), current.Simple));
        Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
    }

    private void WaitRoutes()
    {
        while (pendingRoutes.Count > 0)
        {
            PendingRoute[] waiting = [.. pendingRoutes];
            pendingRoutes.Clear();
            var latest = new Dictionary<string, PendingRoute>(StringComparer.Ordinal);
            var tasks = new Task[waiting.Length];
            for (var i = 0; i < waiting.Length; i++)
            {
                if (latest.TryGetValue(waiting[i].LinkId, out var replaced))
                {
                    replaced.Cancellation.Cancel();
                }

                latest[waiting[i].LinkId] = waiting[i];
                tasks[i] = waiting[i].Task;
            }

            Task.WhenAll(tasks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
            foreach (var route in waiting)
            {
                route.Cancellation.Dispose();
                if (ReferenceEquals(latest[route.LinkId], route))
                {
                    CompleteRoute(route, route.Task);
                }
            }
        }
    }

    private void Add(DiagramElement element, bool route)
    {
        if (String.IsNullOrEmpty(element.Id))
        {
            throw new DiagramException("An element has an empty ID.");
        }

        if (elements.ContainsKey(element.Id))
        {
            throw new DiagramException($"The ID '{element.Id}' is already used.");
        }

        ValidateData(element);
        switch (element)
        {
            case DiagramGroup group:
                ValidateBox(group);
                elements[group.Id] = group;
                groups.Add(group);
                TreesChanged();
                reorder |= group.ParentId is not null;
                touched.Add(group.Id);
                break;
            case DiagramNode node:
                ValidateBox(node);
                elements[node.Id] = node;
                nodes.Add(node);
                TreesChanged();
                NodesChanged();
                touched.Add(node.Id);
                dirty.Add(node.Bounds);
                break;
            case DiagramLink link:
                ValidateLink(link);
                var routed = route && !SkipRoutes ? Track(RouteOf(link)) : link;
                elements[routed.Id] = routed;
                links.Add(routed);
                LinkChanged(null, link);
                break;
            case DiagramSharedItem item:
                elements[item.Id] = item;
                sharedItems.Add(item);
                break;
            default:
                throw new DiagramException($"The element '{element.Id}' is not supported.");
        }

        Changes.MarkAdded(element.Id);
    }

    public void Delete(IEnumerable<string> ids)
    {
        var targets = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, List<string>>? children = null;
        var stack = new Stack<string>();
        foreach (var id in ids)
        {
            children ??= ChildrenMap();
            Changes.Targets.Add(id);
            stack.Push(id);
            while (stack.Count > 0)
            {
                var current = stack.Pop();
                if (!elements.ContainsKey(current) || !targets.Add(current) || !children.TryGetValue(current, out var list))
                {
                    continue;
                }

                for (var i = list.Count - 1; i >= 0; i--)
                {
                    stack.Push(list[i]);
                }
            }
        }

        if (targets.Count > 0)
        {
            Remove(targets);
        }
    }

    public void Replace(DiagramElement element)
    {
        var current = elements.GetValueOrDefault(element.Id) ?? throw new DiagramException($"The element '{element.Id}' does not exist.");
        if (current.GetType() != element.GetType())
        {
            throw new DiagramException($"The element '{element.Id}' cannot change into another kind of element.");
        }

        if (SnapshotContent.Same(current, element))
        {
            return;
        }

        Changes.Targets.Add(element.Id);

        if ((current is DiagramGroup currentGroup) && (element is DiagramGroup newGroup) && (currentGroup.Kind != newGroup.Kind))
        {
            throw new DiagramException($"The kind of the group '{element.Id}' cannot change.");
        }

        ValidateData(element);
        switch (element)
        {
            case DiagramBox box:
                ValidateBox(box);
                var before = (DiagramBox)current;
                if ((box is DiagramGroup) && !String.Equals(before.ParentId, box.ParentId, StringComparison.Ordinal))
                {
                    CheckCycle(box);
                }

                var boxParts = BoxParts(before, box);
                Put(box);
                Changes.MarkUpdated(box.Id, boxParts);
                if ((boxParts & DiagramChangeParts.Collapsed) != 0)
                {
                    TreesChanged(box.Id);
                }
                else if ((boxParts & DiagramChangeParts.Parent) != 0)
                {
                    TreesChanged();
                }

                if (((boxParts & (DiagramChangeParts.Position | DiagramChangeParts.Size | DiagramChangeParts.Parent | DiagramChangeParts.Members)) != 0) || ((box is DiagramGroup) && !String.Equals(before.Type, box.Type, StringComparison.Ordinal)))
                {
                    touched.Add(box.Id);
                    if (before.ParentId is { } formerParent)
                    {
                        touched.Add(formerParent);
                    }
                }

                reorder |= (box is DiagramGroup) && ((boxParts & DiagramChangeParts.Parent) != 0);
                if ((box is DiagramNode) && ((boxParts & (DiagramChangeParts.Position | DiagramChangeParts.Size)) != 0))
                {
                    dirty.Add(before.Bounds);
                    dirty.Add(box.Bounds);
                }

                RemoveLinksToLostPorts(before, box);
                if (((boxParts & (DiagramChangeParts.Position | DiagramChangeParts.Size)) != 0) || !index.PortsOf(before).SequenceEqual(index.PortsOf(box)))
                {
                    rerouted.Add(box.Id);
                }

                break;
            case DiagramLink link:
                ValidateLink(link);
                var old = (DiagramLink)current;
                var linkParts = LinkParts(old, link);
                var linkType = index.FindLinkType(link.Type);
                var connects = ((linkParts & DiagramChangeParts.Ends) != 0) || !String.Equals(old.Type, link.Type, StringComparison.Ordinal);
                var reroute = connects || (LinkRouting.FormOf(linkType, old.Look) != LinkRouting.FormOf(linkType, link.Look)) || !link.Route.All(IsInRouteRange);
                Put(reroute ? Track(RouteOf(link)) : link);
                if (connects)
                {
                    LinkChanged(old, link);
                }

                Changes.MarkUpdated(link.Id, reroute ? linkParts | DiagramChangeParts.Route : linkParts);
                break;
            case DiagramSharedItem item:
                Put(item);
                Changes.MarkUpdated(item.Id, SharedItemParts((DiagramSharedItem)current, item));
                break;
        }
    }

    public void Move(IEnumerable<string> ids, DiagramPoint offset)
    {
        CheckOffset(offset);
        if (offset == default)
        {
            return;
        }

        Move(Collect(ids, ChildrenMap(), Branches(), Changes.Targets), offset);
    }

    public void MoveEach(IEnumerable<(string Id, DiagramPoint Offset)> moves)
    {
        var children = ChildrenMap();
        var branches = Branches();
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, offset) in moves)
        {
            CheckOffset(offset);
            var still = offset == default;
            var moving = Collect([id], children, branches, still ? null : Changes.Targets, done);
            done.UnionWith(moving);
            if (!still)
            {
                Move(moving, offset);
            }
        }
    }

    private static void CheckOffset(DiagramPoint offset)
    {
        if (!Double.IsFinite(offset.X) || !Double.IsFinite(offset.Y))
        {
            throw new DiagramException("The offset is not a pair of finite numbers.");
        }
    }

    private void Move(HashSet<string> moving, DiagramPoint offset)
    {
        if (moving.Count == 0)
        {
            return;
        }

        foreach (var id in moving)
        {
            var box = (DiagramBox)elements[id];
            var moved = box with { Bounds = box.Bounds.Offset(offset) };
            CheckBounds(id, moved.Bounds);

            Put(moved);
            Changes.MarkUpdated(id, DiagramChangeParts.Position);
            touched.Add(id);
            if (box is DiagramNode)
            {
                dirty.Add(box.Bounds);
                dirty.Add(moved.Bounds);
            }
        }

        foreach (var id in moving)
        {
            if ((elements[id] is DiagramNode { Attachment: not null, ParentId: { } parentId } node) && !moving.Contains(parentId) &&
                (elements.GetValueOrDefault(parentId) is DiagramGroup { Kind: DiagramGroupKind.Tree } parent))
            {
                Put(node with { Attachment = Attachments.Nearest(parent.Bounds, node.Bounds.Center) });
            }
        }

        rerouted.UnionWith(moving);
    }

    public HashSet<string> Moving(IEnumerable<string> ids) => Collect(ids, ChildrenMap(), Branches(), null);

    public bool[] Carried(IReadOnlyList<string> ids)
    {
        var children = ChildrenMap();
        var branches = Branches();
        var carried = new bool[ids.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var roots = new List<int>();
        for (var i = 0; i < ids.Count; i++)
        {
            if (seen.Contains(ids[i]))
            {
                carried[i] = true;
                continue;
            }

            roots.Add(i);
            seen.UnionWith(Collect([ids[i]], children, branches, null, seen));
        }

        seen.Clear();
        for (var k = roots.Count - 1; k >= 0; k--)
        {
            var i = roots[k];
            if (seen.Contains(ids[i]))
            {
                carried[i] = true;
                continue;
            }

            seen.UnionWith(Collect([ids[i]], children, branches, null, seen));
        }

        return carried;
    }

    private static bool IsAttached(DiagramElement? element) => element is DiagramNode { Attachment: not null };

    private HashSet<string> Collect(IEnumerable<string> ids, Dictionary<string, List<string>> children, Dictionary<string, List<string>>? branches, HashSet<string>? targets, HashSet<string>? skip = null)
    {
        var moving = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        foreach (var id in ids)
        {
            switch (elements.GetValueOrDefault(id))
            {
                case DiagramGroup { Kind: DiagramGroupKind.Overlay } overlay:
                    targets?.Add(id);
                    foreach (var member in overlay.MemberIds)
                    {
                        Visit(member);
                    }

                    break;
                case DiagramBox box:
                    targets?.Add(id);
                    Visit(box.Id);
                    break;
            }
        }

        return moving;

        void Visit(string id)
        {
            stack.Push(id);
            while (stack.Count > 0)
            {
                var current = stack.Pop();
                if ((elements.GetValueOrDefault(current) is not DiagramBox element) || ((skip is not null) && skip.Contains(current)) || !moving.Add(current))
                {
                    continue;
                }

                if (children.TryGetValue(current, out var list))
                {
                    for (var i = list.Count - 1; i >= 0; i--)
                    {
                        stack.Push(list[i]);
                    }
                }

                if ((branches is not null) && !IsAttached(element) && branches.TryGetValue(current, out var next))
                {
                    for (var i = next.Count - 1; i >= 0; i--)
                    {
                        if (!IsAttached(elements.GetValueOrDefault(next[i])))
                        {
                            stack.Push(next[i]);
                        }
                    }
                }
            }
        }
    }

    private Dictionary<string, List<string>>? Branches()
    {
        if (!index.HasTreeLinks)
        {
            return null;
        }

        var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var link in links.Items)
        {
            if (index.FindLinkType(link.Type) is { Tree: true })
            {
                ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(map, link.Source.ElementId, out _);
                list ??= [];
                list.Add(link.Target.ElementId);
            }
        }

        return map;
    }

    public void SetParent(IEnumerable<string> ids, string? parentId, bool checkCycle = true)
    {
        foreach (var id in ids)
        {
            if (elements.GetValueOrDefault(id) is not DiagramBox box)
            {
                throw new DiagramException($"The element '{id}' is not a node or a group.");
            }

            if (String.Equals(box.ParentId, parentId, StringComparison.Ordinal))
            {
                continue;
            }

            var moved = (box is DiagramNode { Attachment: not null } attached) && (parentId is null) ? attached with { ParentId = null, Attachment = null } : box with { ParentId = parentId };
            ValidateBox(moved);
            if (checkCycle && (box is DiagramGroup))
            {
                CheckCycle(moved);
            }

            if (box.ParentId is { } formerParent)
            {
                touched.Add(formerParent);
            }

            Put(moved);
            Changes.MarkUpdated(id, DiagramChangeParts.Parent);
            Changes.Targets.Add(id);
            touched.Add(id);
            reorder |= box is DiagramGroup;
        }
    }

    public void SetMembers(string groupId, IEnumerable<string> memberIds)
    {
        if (elements.GetValueOrDefault(groupId) is not DiagramGroup { Kind: DiagramGroupKind.Overlay } group)
        {
            throw new DiagramException($"The element '{groupId}' is not an overlay group.");
        }

        ImmutableArray<string> members = [.. memberIds.Distinct(StringComparer.Ordinal)];
        if (members.SequenceEqual(group.MemberIds, StringComparer.Ordinal))
        {
            return;
        }

        Changes.Targets.Add(groupId);

        if (members.IsEmpty)
        {
            Remove(new HashSet<string>(StringComparer.Ordinal) { groupId });
            return;
        }

        var changed = group with { MemberIds = members };
        ValidateBox(changed);
        Put(changed);
        Changes.MarkUpdated(groupId, DiagramChangeParts.Members);
        touched.Add(groupId);
    }

    internal static DiagramChangeParts PartsOf(DiagramElement before, DiagramElement after) => (before, after) switch
    {
        (DiagramBox x, DiagramBox y) => BoxParts(x, y),
        (DiagramLink x, DiagramLink y) => LinkParts(x, y),
        (DiagramSharedItem x, DiagramSharedItem y) => SharedItemParts(x, y),
        _ => DiagramChangeParts.None
    };

    private static DiagramChangeParts BoxParts(DiagramBox before, DiagramBox after)
    {
        var parts = DiagramChangeParts.None;
        if (new DiagramPoint(before.Bounds.X, before.Bounds.Y) != new DiagramPoint(after.Bounds.X, after.Bounds.Y))
        {
            parts |= DiagramChangeParts.Position;
        }

        if (new DiagramSize(before.Bounds.Width, before.Bounds.Height) != new DiagramSize(after.Bounds.Width, after.Bounds.Height))
        {
            parts |= DiagramChangeParts.Size;
        }

        if (!String.Equals(before.ParentId, after.ParentId, StringComparison.Ordinal))
        {
            parts |= DiagramChangeParts.Parent;
        }

        if (!String.Equals(before.Label, after.Label, StringComparison.Ordinal) || !SnapshotContent.SameTexts(before.Texts, after.Texts))
        {
            parts |= DiagramChangeParts.Label;
        }

        if (!SnapshotContent.SameData(before.Data, after.Data))
        {
            parts |= DiagramChangeParts.Data;
        }

        if ((before is DiagramGroup beforeGroup) && (after is DiagramGroup afterGroup) && !beforeGroup.MemberIds.SequenceEqual(afterGroup.MemberIds, StringComparer.Ordinal))
        {
            parts |= DiagramChangeParts.Members;
        }

        if (before.Look != after.Look)
        {
            parts |= DiagramChangeParts.Look;
        }

        if ((before as DiagramNode)?.Attachment != (after as DiagramNode)?.Attachment)
        {
            parts |= DiagramChangeParts.Position;
        }

        if (before.Collapsed != after.Collapsed)
        {
            parts |= DiagramChangeParts.Collapsed;
        }

        return parts;
    }

    private static DiagramChangeParts LinkParts(DiagramLink before, DiagramLink after)
    {
        var parts = DiagramChangeParts.None;
        if ((before.Source != after.Source) || (before.Target != after.Target))
        {
            parts |= DiagramChangeParts.Ends;
        }

        if (!before.Route.SequenceEqual(after.Route))
        {
            parts |= DiagramChangeParts.Route;
        }

        if (!String.Equals(before.Label, after.Label, StringComparison.Ordinal) || !SnapshotContent.SameTexts(before.Texts, after.Texts) || !SnapshotContent.SamePositions(before.LabelPositions, after.LabelPositions))
        {
            parts |= DiagramChangeParts.Label;
        }

        if (!SnapshotContent.SameData(before.Data, after.Data))
        {
            parts |= DiagramChangeParts.Data;
        }

        if (before.Look != after.Look)
        {
            parts |= DiagramChangeParts.Look;
        }

        return parts;
    }

    private static DiagramChangeParts SharedItemParts(DiagramSharedItem before, DiagramSharedItem after)
    {
        var parts = DiagramChangeParts.None;
        if (!String.Equals(before.Label, after.Label, StringComparison.Ordinal))
        {
            parts |= DiagramChangeParts.Label;
        }

        if (!SnapshotContent.SameData(before.Data, after.Data))
        {
            parts |= DiagramChangeParts.Data;
        }

        return parts;
    }

    private static DiagramRect Union(IEnumerable<DiagramRect> rects)
    {
        var left = Double.PositiveInfinity;
        var top = Double.PositiveInfinity;
        var right = Double.NegativeInfinity;
        var bottom = Double.NegativeInfinity;
        foreach (var rect in rects)
        {
            left = Math.Min(left, rect.X);
            top = Math.Min(top, rect.Y);
            right = Math.Max(right, rect.Right);
            bottom = Math.Max(bottom, rect.Bottom);
        }

        return new DiagramRect(left, top, right - left, bottom - top);
    }

    private static DiagramRect Union(DiagramRect first, DiagramRect second)
    {
        var left = Math.Min(first.X, second.X);
        var top = Math.Min(first.Y, second.Y);
        return new DiagramRect(left, top, Math.Max(first.Right, second.Right) - left, Math.Max(first.Bottom, second.Bottom) - top);
    }

    private DiagramRect? ContentOf(List<string> ids)
    {
        var left = Double.PositiveInfinity;
        var top = Double.PositiveInfinity;
        var right = Double.NegativeInfinity;
        var bottom = Double.NegativeInfinity;
        foreach (var id in ids)
        {
            var box = (DiagramBox)elements[id];
            if (box is DiagramNode { Attachment: not null })
            {
                continue;
            }

            var rect = box.Bounds;
            left = Math.Min(left, rect.X);
            top = Math.Min(top, rect.Y);
            right = Math.Max(right, rect.Right);
            bottom = Math.Max(bottom, rect.Bottom);
        }

        return left <= right ? new DiagramRect(left, top, right - left, bottom - top) : null;
    }

    private static DiagramRect Expand(DiagramRect rect, DiagramThickness padding) =>
        new(rect.X - padding.Left, rect.Y - padding.Top, rect.Width + padding.Left + padding.Right, rect.Height + padding.Top + padding.Bottom);

    private static bool Contains(DiagramRect outer, DiagramRect inner) =>
        (outer.X <= inner.X + Tolerance) && (outer.Y <= inner.Y + Tolerance) && (outer.Right >= inner.Right - Tolerance) && (outer.Bottom >= inner.Bottom - Tolerance);

    private static bool Near(double x, double y) => Math.Abs(x - y) <= Tolerance;

    private static bool Near(DiagramPoint x, DiagramPoint y) => Near(x.X, y.X) && Near(x.Y, y.Y);

    private static bool Near(DiagramRect x, DiagramRect y) =>
        Near(x.X, y.X) && Near(x.Y, y.Y) && Near(x.Width, y.Width) && Near(x.Height, y.Height);

    private void Remove(HashSet<string> targets)
    {
        foreach (var group in groups.Items.ToArray())
        {
            if ((group.Kind != DiagramGroupKind.Overlay) || targets.Contains(group.Id) || !group.MemberIds.Any(targets.Contains))
            {
                continue;
            }

            var remaining = group.MemberIds.RemoveAll(targets.Contains);
            if (remaining.IsEmpty)
            {
                targets.Add(group.Id);
            }
            else
            {
                Put(group with { MemberIds = remaining });
                Changes.MarkUpdated(group.Id, DiagramChangeParts.Members);
                touched.Add(group.Id);
            }
        }

        foreach (var link in links.Items)
        {
            if (targets.Contains(link.Source.ElementId) || targets.Contains(link.Target.ElementId))
            {
                targets.Add(link.Id);
            }

            if (targets.Contains(link.Id) && IsTreeLink(link))
            {
                TreesChanged(link.Source.ElementId, link.Target.ElementId);
            }
        }

        TreesChanged();

        foreach (var id in targets)
        {
            var removed = elements.GetValueOrDefault(id);
            if (removed is DiagramNode node)
            {
                dirty.Add(node.Bounds);
            }

            if ((removed is DiagramBox { ParentId: { } parentId }) && !targets.Contains(parentId))
            {
                touched.Add(parentId);
            }
        }

        if (nodes.RemoveAll(x => targets.Contains(x.Id)) > 0)
        {
            NodesChanged();
        }

        groups.RemoveAll(x => targets.Contains(x.Id));
        sharedAbove = null;
        links.RemoveAll(x => targets.Contains(x.Id));
        sharedItems.RemoveAll(x => targets.Contains(x.Id));
        foreach (var id in targets)
        {
            elements.Remove(id);
            touched.Remove(id);
            deferred.Remove(id);
            Changes.MarkDeleted(id);
        }
    }

    private void RemoveLinksToLostPorts(DiagramBox before, DiagramBox after)
    {
        if (index.FindBoxType(after) is null)
        {
            return;
        }

        var beforePorts = index.PortsOf(before);
        var afterPorts = index.PortsOf(after);
        if (beforePorts == afterPorts)
        {
            return;
        }

        var kept = afterPorts.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var lost = beforePorts.Select(static x => x.Id).Where(x => !kept.Contains(x)).ToHashSet(StringComparer.Ordinal);
        if (lost.Count == 0)
        {
            return;
        }

        var targets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in links.Items)
        {
            if (LosesEnd(link.Source) || LosesEnd(link.Target))
            {
                targets.Add(link.Id);
            }
        }

        if (targets.Count > 0)
        {
            Remove(targets);
        }

        bool LosesEnd(DiagramLinkEnd end) =>
            String.Equals(end.ElementId, after.Id, StringComparison.Ordinal) && (end.PortId is not null) && lost.Contains(end.PortId);
    }

    private void ValidateData(DiagramElement element)
    {
        if (element.Data is null or JsonElement)
        {
            return;
        }

        if ((index.FindType(element)?.DataType is { } dataType) && dataType.Type.IsInstanceOfType(element.Data))
        {
            return;
        }

        throw new DiagramException($"The data of '{element.Id}' is neither the registered data type nor a JsonElement.");
    }

    internal static bool IsInside(DiagramRect bounds) =>
        (bounds.X >= -Limit) && (bounds.Y >= -Limit) && (bounds.Width > 0) && (bounds.Height > 0) && (bounds.Width <= Limit - bounds.X) && (bounds.Height <= Limit - bounds.Y);

    internal static DiagramRect Clamp(DiagramRect bounds)
    {
        var left = Math.Max(bounds.X, -Limit);
        var top = Math.Max(bounds.Y, -Limit);
        return new DiagramRect(left, top, Math.Min(bounds.Right, Limit) - left, Math.Min(bounds.Bottom, Limit) - top);
    }

    internal static bool IsInRouteRange(DiagramPoint point) => (Math.Abs(point.X) <= RouteRange) && (Math.Abs(point.Y) <= RouteRange);

    private static void CheckBounds(string id, DiagramRect bounds)
    {
        if (!IsInside(bounds))
        {
            throw new DiagramException($"The bounds of '{id}' are outside -1e12 to 1e12 or have a size of 0 or less.");
        }
    }

    private void ValidateBox(DiagramBox box)
    {
        if (box is not DiagramGroup { Kind: DiagramGroupKind.Overlay })
        {
            CheckBounds(box.Id, box.Bounds);
        }

        ValidateLook(box.Id, box.Look);
        if (box is DiagramGroup group)
        {
            ValidateGroup(group);
        }

        if ((box is DiagramNode { Attachment: { } attachment }) && !Attachments.IsValid(attachment))
        {
            throw new DiagramException($"The attachment of '{box.Id}' has an unknown side or a ratio outside 0 to 1.");
        }

        if (box.ParentId is not { } parentId)
        {
            return;
        }

        if (elements.GetValueOrDefault(parentId) is not DiagramGroup { Kind: DiagramGroupKind.Tree })
        {
            throw new DiagramException($"The parent '{parentId}' of '{box.Id}' is not a tree group.");
        }
    }

    private void CheckCycle(DiagramBox box)
    {
        if (SkipCycleCheck || (box.ParentId is not { } parentId))
        {
            return;
        }

        if ((sharedAbove is not { } shared) || !String.Equals(shared.ParentId, parentId, StringComparison.Ordinal))
        {
            shared = (parentId, Above(parentId));
            sharedAbove = shared;
        }

        if (shared.Above.Contains(box.Id))
        {
            throw new DiagramException($"The parents of '{box.Id}' form a cycle.");
        }
    }

    private HashSet<string> Above(string parentId)
    {
        var above = new HashSet<string>(StringComparer.Ordinal);
        var current = (string?)parentId;
        while ((current is not null) && above.Add(current))
        {
            current = (elements.GetValueOrDefault(current) as DiagramBox)?.ParentId;
        }

        return above;
    }

    private void ValidateGroup(DiagramGroup group)
    {
        if (!SkipKindCheck && (index.FindGroupType(group.Type) is { } type) && (type.Kind != group.Kind))
        {
            throw new DiagramException($"The kind of the group '{group.Id}' differs from the kind of its type.");
        }

        if (group.Kind == DiagramGroupKind.Tree)
        {
            if (!group.MemberIds.IsEmpty)
            {
                throw new DiagramException($"The tree group '{group.Id}' has members.");
            }

            return;
        }

        if (group.ParentId is not null)
        {
            throw new DiagramException($"The overlay group '{group.Id}' has a parent.");
        }

        if (group.MemberIds.IsEmpty)
        {
            throw new DiagramException($"The overlay group '{group.Id}' has no members.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var memberId in group.MemberIds)
        {
            if (elements.GetValueOrDefault(memberId) is not (DiagramNode or DiagramGroup { Kind: DiagramGroupKind.Tree }))
            {
                throw new DiagramException($"The member '{memberId}' of '{group.Id}' is not a node or a tree group.");
            }

            if (!seen.Add(memberId))
            {
                throw new DiagramException($"The member '{memberId}' of '{group.Id}' is listed more than once.");
            }
        }
    }

    private static void ValidateLook(string id, DiagramBoxLook? look)
    {
        if (look is null)
        {
            return;
        }

        ValidateColor(id, look.Fill);
        ValidateColor(id, look.Stroke);
        ValidateColor(id, look.TextColor);
        ValidateWidth(id, look.StrokeWidth);
        if ((look.Dash is { } dash) && !LookValues.IsKnown(dash, LookValues.DashNames))
        {
            throw new DiagramException($"The look of '{id}' has an unknown dash.");
        }
    }

    private static void ValidateLook(string id, DiagramLinkLook? look)
    {
        if (look is null)
        {
            return;
        }

        ValidateColor(id, look.Stroke);
        ValidateWidth(id, look.StrokeWidth);
        if ((look.CornerRadius is { } radius) && !LookValues.IsWidth(radius))
        {
            throw new DiagramException($"The look of '{id}' has a corner radius that is not a finite number of zero or more.");
        }

        if (((look.Dash is { } dash) && !LookValues.IsKnown(dash, LookValues.DashNames)) ||
            ((look.SourceMarker is { } source) && !LookValues.IsKnown(source, LookValues.MarkerNames)) ||
            ((look.TargetMarker is { } target) && !LookValues.IsKnown(target, LookValues.MarkerNames)) ||
            ((look.Form is { } form) && !LookValues.IsKnown(form, LookValues.FormNames)))
        {
            throw new DiagramException($"The look of '{id}' has an unknown dash, marker or form.");
        }
    }

    private static void ValidateColor(string id, string? color)
    {
        if ((color is not null) && !LookValues.IsColor(color))
        {
            throw new DiagramException($"The look of '{id}' has '{color}', which is not a CSS color.");
        }
    }

    private static void ValidateWidth(string id, double? width)
    {
        if ((width is { } value) && !LookValues.IsWidth(value))
        {
            throw new DiagramException($"The look of '{id}' has a stroke width that is not a finite number of zero or more.");
        }
    }

    private void ValidateLink(DiagramLink link)
    {
        ValidateLook(link.Id, link.Look);
        ValidateEnd(link, link.Source);
        ValidateEnd(link, link.Target);
    }

    private void ValidateEnd(DiagramLink link, DiagramLinkEnd end)
    {
        if (elements.GetValueOrDefault(end.ElementId) is not DiagramBox box)
        {
            throw new DiagramException($"The end '{end.ElementId}' of '{link.Id}' is not a node or a group.");
        }

        if (!KeepMissingPorts && (end.PortId is { } portId) && (index.FindBoxType(box) is not null) && (index.FindPort(box, portId) is null))
        {
            throw new DiagramException($"The port '{portId}' of '{box.Id}' does not exist.");
        }
    }

    private static DiagramLink Routed(DiagramLink link, DiagramRouteResult? result, ImmutableArray<DiagramPoint> simple) =>
        (result is { Error: null, Points: { IsDefault: false, Length: >= 2 } points }) && points.All(IsInRouteRange)
            ? link with { Route = points, RouteState = DiagramRouteState.Routed, RouteError = null }
            : link with { Route = simple, RouteState = DiagramRouteState.Failed, RouteError = result?.Error ?? "The router returned no route." };

    private static DiagramRouteResult ResultOf(Task<DiagramRouteResult> task) =>
        task.IsCompletedSuccessfully ? task.Result : new DiagramRouteResult { Error = task.Exception?.GetBaseException().Message ?? "The route was canceled." };

    private static async Task<DiagramRouteResult> RequestAsync(IDiagramRouter router, DiagramRouteRequest request, CancellationToken cancellationToken) =>
        await router.RouteAsync(request, cancellationToken).ConfigureAwait(false);

    private static bool SameRequest(DiagramRouteRequest x, DiagramRouteRequest y) =>
        (x.Source == y.Source) && (x.Target == y.Target) && ReferenceEquals(x.LinkType, y.LinkType) && (x.Form == y.Form) && x.Obstacles.SequenceEqual(y.Obstacles);

    private DiagramLink Track((DiagramLink Link, PendingRoute? Pending) routed)
    {
        if (routed.Pending is { } pending)
        {
            pendingRoutes.Add(pending);
        }

        return routed.Link;
    }

    private (LinkAnchor Start, LinkAnchor End) AnchorsOf(DiagramLink link, DiagramBox sourceBox, DiagramBox targetBox) =>
        AnchorsOf(link, sourceBox, targetBox, IsTreeLink(link) && (!treesEdited || (currentTrees is not null)) ? TreeLayoutOf(link, Trees()) : null);

    private (LinkAnchor Start, LinkAnchor End) AnchorsOf(DiagramLink link, DiagramBox sourceBox, DiagramBox targetBox, IDiagramTreeLayout? tree) =>
        LinkRouting.Anchors(sourceBox.Bounds, index.FindPort(sourceBox, link.Source.PortId), targetBox.Bounds, index.FindPort(targetBox, link.Target.PortId), tree);

    private IDiagramTreeLayout? TreeLayoutOf(DiagramLink link, TreeIndex trees) =>
        String.Equals(trees.ParentLinkOf(link.Target.ElementId), link.Id, StringComparison.Ordinal) &&
        (elements.GetValueOrDefault(trees.RootOf(link.Target.ElementId)) is DiagramNode { Attachment: null } root) &&
        (index.FindBoxType(root) is DiagramNodeType { TreeArrangement: { } layout })
            ? layout
            : null;

    private void FindStaleTreeLinks()
    {
        var trees = Trees();
        foreach (var link in links.Items)
        {
            if (!IsTreeLink(link) || (link.Route.Length < 2) ||
                (elements.GetValueOrDefault(link.Source.ElementId) is not DiagramBox sourceBox) ||
                (elements.GetValueOrDefault(link.Target.ElementId) is not DiagramBox targetBox))
            {
                continue;
            }

            var (start, end) = AnchorsOf(link, sourceBox, targetBox, TreeLayoutOf(link, trees));
            if (!Near(start.Position, link.Route[0]) || !Near(end.Position, link.Route[^1]))
            {
                staleLinks.Add(link.Id);
            }
        }
    }

    private (LinkAnchor Start, LinkAnchor End, DiagramBox Source, DiagramBox Target, DiagramLinkType? Type, DiagramLineForm Form) Ends(DiagramLink link)
    {
        var sourceBox = (DiagramBox)elements[link.Source.ElementId];
        var targetBox = (DiagramBox)elements[link.Target.ElementId];
        var type = index.FindLinkType(link.Type);
        var (start, end) = AnchorsOf(link, sourceBox, targetBox);
        return (start, end, sourceBox, targetBox, type, LinkRouting.FormOf(type, link.Look));
    }

    private (LinkAnchor Start, LinkAnchor End, DiagramBox Source, DiagramBox Target, DiagramLinkType? Type, DiagramLineForm Form, IDiagramRouter? Router, ImmutableArray<DiagramPoint> Simple, DiagramRouteRequest? Request) Prepare(DiagramLink link)
    {
        var (start, end, sourceBox, targetBox, type, form) = Ends(link);
        var router = type?.Router ?? index.Schema.Router;
        DiagramRouteRequest? request = null;
        if ((router is not null) && !SkipAppRouter)
        {
            var obstacleList = new List<DiagramRect>();
            Obstacles.All(sourceBox.Id, targetBox.Id, obstacleList);
            request = new DiagramRouteRequest
            {
                Source = new DiagramRouteEnd { Position = start.Position, Direction = start.Side },
                Target = new DiagramRouteEnd { Position = end.Position, Direction = end.Side },
                Obstacles = [.. obstacleList],
                LinkType = type,
                Form = form,
                GridSize = index.Schema.GridSize
            };
        }

        return (start, end, sourceBox, targetBox, type, form, router, LinkRouting.Simple(start, end, type, form, index.Schema.GridSize), request);
    }

    private (DiagramLink Link, PendingRoute? Pending) RouteOf(DiagramLink link, bool force = false)
    {
        if (DeferRoutes)
        {
            return (Deferred(link), null);
        }

        var prepared = Prepare(link);
        if (prepared.Router is not { } router)
        {
            var type = prepared.Type;
            if (!force && (Budget is { Exceeded: true }) && (prepared.Form == DiagramLineForm.Orthogonal))
            {
                var clear = OrthogonalRouter.Clear(
                    prepared.Start,
                    prepared.End,
                    type?.StubLength ?? LinkRouting.DefaultStubLength,
                    type?.ObstacleMargin ?? LinkRouting.DefaultObstacleMargin,
                    Obstacles,
                    prepared.Source.Id,
                    prepared.Target.Id,
                    prepared.Source.Bounds,
                    prepared.Target.Bounds,
                    index.Schema.GridSize);
                if (clear is null)
                {
                    deferred.Add(link.Id);
                    return (link with { Route = prepared.Simple, RouteState = DiagramRouteState.Provisional, RouteError = null }, null);
                }

                deferred.Remove(link.Id);
                return (link with { Route = clear.Value, RouteState = DiagramRouteState.Routed, RouteError = null }, null);
            }

            deferred.Remove(link.Id);
            var route = LinkRouting.Route(prepared.Start, prepared.End, type, prepared.Form, Obstacles, prepared.Source, prepared.Target, index.Schema.GridSize);
            return (link with { Route = route, RouteState = DiagramRouteState.Routed, RouteError = null }, null);
        }

        var provisional = link with { Route = prepared.Simple, RouteState = DiagramRouteState.Provisional, RouteError = null };
        if (prepared.Request is not { } request)
        {
            return (provisional, null);
        }

        CancellationTokenSource? cancellation = null;
        try
        {
            cancellation = new CancellationTokenSource();
            var task = RequestAsync(router, request, cancellation.Token);
            if (task.IsCompleted)
            {
                return (Routed(link, ResultOf(task), prepared.Simple), null);
            }

            var pending = new PendingRoute(link.Id, request, task, cancellation);
            cancellation = null;
            return (provisional, pending);
        }
        finally
        {
            cancellation?.Dispose();
        }
    }

    private DiagramLink Deferred(DiagramLink link)
    {
        var (start, end, _, _, type, form) = Ends(link);
        return (link.Route.Length >= 2) && Near(start.Position, link.Route[0]) && Near(end.Position, link.Route[^1]) && ((form != DiagramLineForm.Orthogonal) || Avoids(link))
            ? link
            : link with { Route = LinkRouting.Simple(start, end, type, form, index.Schema.GridSize), RouteState = DiagramRouteState.Provisional, RouteError = null };
    }

    private void RerouteLinks()
    {
        if ((rerouted.Count == 0) && (dirty.Count == 0) && (staleLinks.Count == 0))
        {
            return;
        }

        dirtyBounds = null;
        foreach (var rect in dirty)
        {
            dirtyBounds = dirtyBounds is { } bounds ? Union(bounds, rect) : rect;
        }

        DiagramRect? reach = null;
        if (dirtyBounds is { } dirtyArea)
        {
            var margin = MaxMargin() + 1;
            reach = new DiagramRect(dirtyArea.X - margin, dirtyArea.Y - margin, dirtyArea.Width + (margin * 2), dirtyArea.Height + (margin * 2));
        }

        foreach (var link in links.Items.ToArray())
        {
            if ((providedRoutes is not null) && providedRoutes.TryGetValue(link.Id, out var provided) && TakeRoute(link, provided))
            {
                continue;
            }

            if (!rerouted.Contains(link.Source.ElementId) && !rerouted.Contains(link.Target.ElementId) && !staleLinks.Contains(link.Id) &&
                ((reach is not { } area) || !OverlapsRoute(link.Route, area) || !CrossesDirty(link)))
            {
                continue;
            }

            Reroute(link, false);
        }

        providedRoutes = null;
    }

    private bool TakeRoute(DiagramLink link, ImmutableArray<DiagramPoint> route)
    {
        if ((route.Length < 2) || !route.All(IsInRouteRange) ||
            (elements.GetValueOrDefault(link.Source.ElementId) is not DiagramBox sourceBox) ||
            (elements.GetValueOrDefault(link.Target.ElementId) is not DiagramBox targetBox))
        {
            return false;
        }

        var (start, end) = AnchorsOf(link, sourceBox, targetBox);
        if (!Near(start.Position, route[0]) || !Near(end.Position, route[^1]))
        {
            return false;
        }

        if ((link.RouteState != DiagramRouteState.Routed) || !link.Route.SequenceEqual(route))
        {
            Put(link with { Route = route, RouteState = DiagramRouteState.Routed, RouteError = null });
            Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
        }

        return true;
    }

    private double MaxMargin()
    {
        var margin = LinkRouting.DefaultObstacleMargin;
        foreach (var type in index.Schema.LinkTypes)
        {
            margin = Math.Max(margin, type.ObstacleMargin);
        }

        return margin;
    }

    private void Reroute(DiagramLink link, bool force)
    {
        var routed = Track(RouteOf(link, force));
        if ((routed.RouteState == link.RouteState) && routed.Route.SequenceEqual(link.Route))
        {
            return;
        }

        Put(routed);
        Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
    }

    private static bool OverlapsRoute(ImmutableArray<DiagramPoint> route, DiagramRect area)
    {
        if (route.IsEmpty)
        {
            return false;
        }

        var left = Double.PositiveInfinity;
        var top = Double.PositiveInfinity;
        var right = Double.NegativeInfinity;
        var bottom = Double.NegativeInfinity;
        foreach (var point in route)
        {
            left = Math.Min(left, point.X);
            top = Math.Min(top, point.Y);
            right = Math.Max(right, point.X);
            bottom = Math.Max(bottom, point.Y);
        }

        return (right >= area.X) && (left <= area.Right) && (bottom >= area.Y) && (top <= area.Bottom);
    }

    private void NodesChanged()
    {
        nodesChanged = true;
        obstacles = null;
    }

    private bool IsTreeLink(DiagramLink link) => index.FindLinkType(link.Type) is { Tree: true };

    private void TreesChanged(params ReadOnlySpan<string> ids)
    {
        if (!index.HasTreeLinks)
        {
            return;
        }

        treesEdited = true;
        currentTrees = null;
        foreach (var id in ids)
        {
            treeSeeds.Add(id);
        }
    }

    private void LinkChanged(DiagramLink? before, DiagramLink after)
    {
        if (!index.HasTreeLinks)
        {
            return;
        }

        TreesChanged();
        if ((before is not null) && IsTreeLink(before))
        {
            treeSeeds.Add(before.Source.ElementId);
            treeSeeds.Add(before.Target.ElementId);
        }

        if (IsTreeLink(after))
        {
            treeSeeds.Add(after.Source.ElementId);
            treeSeeds.Add(after.Target.ElementId);
            newParents.Add(after.Source.ElementId);
        }
    }

    private TreeIndex Trees()
    {
        if (currentTrees is null)
        {
            if (treesEdited)
            {
                Dictionary<string, List<string>>? children = null;
                currentTrees = TreeIndex.Create(index, links.Items, nodes.Items.Concat<DiagramBox>(groups.Items), elements.GetValueOrDefault, x => (children ??= ChildrenMap()).TryGetValue(x, out var list) ? list : []);
            }
            else
            {
                currentTrees = source.TreesOf(index);
            }
        }

        return currentTrees;
    }

    private IReadOnlyList<DiagramNode> VisibleNodes()
    {
        if (!index.HasTreeLinks)
        {
            return nodes.Items;
        }

        var trees = Trees();
        return trees.Hidden.Count == 0 ? nodes.Items : [.. nodes.Items.Where(x => !trees.IsHidden(x.Id))];
    }

    private void ExpandParents()
    {
        if (newParents.Count == 0)
        {
            return;
        }

        string[] parents = [.. newParents];
        newParents.Clear();
        foreach (var id in parents)
        {
            if ((elements.GetValueOrDefault(id) is DiagramBox { Collapsed: true } box) && (source.Find(id) is DiagramBox { Collapsed: true }))
            {
                Put(box with { Collapsed = false });
                Changes.MarkUpdated(id, DiagramChangeParts.Collapsed);
                TreesChanged(id);
            }
        }
    }

    private void ArrangeTrees()
    {
        if ((treeSeeds.Count == 0) && (touched.Count == 0))
        {
            return;
        }

        var trees = Trees();
        if (!trees.HasTrees)
        {
            return;
        }

        var roots = new List<(DiagramNode Root, IDiagramTreeLayout Layout)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in treeSeeds.Concat(touched))
        {
            if (!elements.ContainsKey(id))
            {
                continue;
            }

            var rootId = trees.RootOf(id);
            if (seen.Add(rootId) && trees.HasChildren(rootId) && (elements.GetValueOrDefault(rootId) is DiagramNode { Attachment: null } root) &&
                (index.FindBoxType(root) is DiagramNodeType { TreeArrangement: { } layout }))
            {
                roots.Add((root, layout));
            }
        }

        foreach (var (root, layout) in roots)
        {
            ArrangeTree(root, layout, trees);
        }
    }

    private void ArrangeTree(DiagramNode root, IDiagramTreeLayout layout, TreeIndex trees)
    {
        var members = new List<DiagramBox> { root };
        var parents = new List<int> { -1 };
        var reached = new HashSet<string>(StringComparer.Ordinal) { root.Id };
        for (var i = 0; i < members.Count; i++)
        {
            var id = members[i].Id;
            foreach (var child in trees.ChildrenOf(id))
            {
                if (!trees.IsHidden(child) && String.Equals(trees.ParentOf(child), id, StringComparison.Ordinal) && reached.Add(child) &&
                    (elements.GetValueOrDefault(child) is DiagramBox box))
                {
                    members.Add(box);
                    parents.Add(i);
                }
            }
        }

        if (members.Count < 2)
        {
            return;
        }

        var entries = new LevelNode[members.Count];
        for (var i = 0; i < members.Count; i++)
        {
            var bounds = members[i].Bounds;
            entries[i] = new LevelNode(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }

        var positions = layout.Place(entries, [.. parents]);
        var done = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 1; i < members.Count; i++)
        {
            var box = members[i];
            var offset = new DiagramPoint(positions[i].X - box.Bounds.X, positions[i].Y - box.Bounds.Y);
            if (!Double.IsFinite(offset.X) || !Double.IsFinite(offset.Y) || Near(offset, default))
            {
                continue;
            }

            Shift(box.Id, offset, done);
            if (box.Collapsed)
            {
                foreach (var hidden in trees.DescendantsOf(box.Id))
                {
                    Shift(hidden, offset, done);
                }
            }
        }
    }

    private void UpdateHidden()
    {
        var before = shownTrees ?? source.TreesOf(index);
        var after = Trees();
        if (ReferenceEquals(before, after))
        {
            return;
        }

        shownTrees = after;
        if (before.SameHidden(after))
        {
            return;
        }

        NodesChanged();
        foreach (var node in nodes.Items)
        {
            if (before.IsHidden(node.Id) != after.IsHidden(node.Id))
            {
                dirty.Add(node.Bounds);
            }
        }
    }

    private bool CrossesDirty(DiagramLink link)
    {
        if (dirty.Count == 0)
        {
            return false;
        }

        var margin = (index.FindLinkType(link.Type)?.ObstacleMargin ?? LinkRouting.DefaultObstacleMargin) + 1;
        if ((dirtyBounds is not { } bounds) || !OverlapsRoute(link.Route, new DiagramRect(bounds.X - margin, bounds.Y - margin, bounds.Width + (margin * 2), bounds.Height + (margin * 2))))
        {
            return false;
        }

        foreach (var rect in dirty)
        {
            if (OrthogonalRouter.Crosses(link.Route, new DiagramRect(rect.X - margin, rect.Y - margin, rect.Width + (margin * 2), rect.Height + (margin * 2))))
            {
                return true;
            }
        }

        return false;
    }

    private void ResizeGroups()
    {
        var tree = new HashSet<string>(StringComparer.Ordinal);
        var walked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in touched)
        {
            var current = elements.GetValueOrDefault(id) as DiagramBox;
            if (current is DiagramGroup { Kind: DiagramGroupKind.Tree })
            {
                tree.Add(current.Id);
            }

            for (var steps = 0; (current?.ParentId is { } parentId) && (steps <= elements.Count); steps++)
            {
                tree.Add(parentId);
                if (!walked.Add(parentId))
                {
                    break;
                }

                current = elements.GetValueOrDefault(parentId) as DiagramBox;
            }
        }

        var resized = new HashSet<string>(StringComparer.Ordinal);
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);
        if (tree.Count > 0)
        {
            var children = ChildrenMap(tree);
            foreach (var id in tree.OrderByDescending(Depth))
            {
                if (elements.GetValueOrDefault(id) is not DiagramGroup { Kind: DiagramGroupKind.Tree } group)
                {
                    continue;
                }

                var type = index.FindBoxType(group) as DiagramGroupType;
                var padding = type?.Padding ?? DefaultPadding;
                if ((type?.Arrangement is { } arrangement) && children.TryGetValue(id, out var members))
                {
                    ArrangeChildren(group, padding, arrangement, members);
                }

                var content = children.TryGetValue(id, out var list) ? ContentOf(list) : null;
                DiagramRect bounds;
                if (type?.Sizing == DiagramSizing.Content)
                {
                    bounds = content is { } inner ? Expand(inner, padding) : group.Bounds with { Width = type.Size.Width, Height = type.Size.Height };
                }
                else
                {
                    var needed = content is { } inner ? Expand(inner, padding) : group.Bounds;
                    bounds = Contains(group.Bounds, needed) ? group.Bounds : Union(group.Bounds, needed);
                }

                if (FitGroup(group, bounds))
                {
                    resized.Add(id);
                }
            }
        }

        var overlays = new List<DiagramGroup>();
        foreach (var group in groups.Items)
        {
            if ((group.Kind == DiagramGroupKind.Overlay) && (touched.Contains(group.Id) || group.MemberIds.Any(x => touched.Contains(x) || resized.Contains(x))))
            {
                overlays.Add(group);
            }
        }

        foreach (var group in overlays)
        {
            var members = group.MemberIds.Select(elements.GetValueOrDefault).OfType<DiagramBox>().Select(static x => x.Bounds).ToList();
            var padding = (index.FindBoxType(group) as DiagramGroupType)?.Padding ?? DefaultPadding;
            if ((members.Count > 0) && FitGroup(group, Expand(Union(members), padding)))
            {
                resized.Add(group.Id);
            }
        }

        rerouted.UnionWith(resized);

        int Depth(string id)
        {
            var chain = new List<string>();
            var current = id;
            int depth;
            while (!depths.TryGetValue(current, out depth))
            {
                chain.Add(current);
                if ((chain.Count > elements.Count) || ((elements.GetValueOrDefault(current) as DiagramBox)?.ParentId is not { } parentId))
                {
                    depth = -1;
                    break;
                }

                current = parentId;
            }

            for (var i = chain.Count - 1; i >= 0; i--)
            {
                depth++;
                depths[chain[i]] = depth;
            }

            return depths[id];
        }
    }

    private void ArrangeChildren(DiagramGroup group, DiagramThickness padding, DiagramStackLayout arrangement, List<string> members)
    {
        var boxes = new List<DiagramBox>(members.Count);
        foreach (var member in members)
        {
            if ((elements[member] is DiagramBox box) && (box is not DiagramNode { Attachment: not null }))
            {
                boxes.Add(box);
            }
        }

        if (boxes.Count == 0)
        {
            return;
        }

        var entries = new LevelNode[boxes.Count];
        var stretch = arrangement.Alignment == DiagramStackAlignment.Stretch;
        var horizontal = arrangement.Direction == DiagramStackDirection.Horizontal;
        var resized = stretch ? new bool[boxes.Count] : null;
        var least = stretch ? new double[boxes.Count] : null;
        for (var i = 0; i < boxes.Count; i++)
        {
            var box = boxes[i];
            var bounds = box.Bounds;
            entries[i] = new LevelNode(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            if ((resized is not null) && (least is not null))
            {
                resized[i] = (source.Find(box.Id) is DiagramBox before) && String.Equals(before.ParentId, group.Id, StringComparison.Ordinal) &&
                    !Near(horizontal ? before.Bounds.Height : before.Bounds.Width, horizontal ? bounds.Height : bounds.Width);
                least[i] = LeastAcross(box, horizontal);
            }
        }

        var placement = StackLayouter.Arrange(new LayoutLevel(entries, [], 0), arrangement, resized, least);
        var left = group.Bounds.X + padding.Left;
        var top = group.Bounds.Y + padding.Top;
        for (var i = 0; i < boxes.Count; i++)
        {
            var box = boxes[i];
            var offset = new DiagramPoint(left + placement.Positions[i].X - box.Bounds.X, top + placement.Positions[i].Y - box.Bounds.Y);
            if (!Near(offset, default))
            {
                Shift(box.Id, offset);
            }

            if ((placement.Sizes is { } sizes) && (!Near(sizes[i].Width, box.Bounds.Width) || !Near(sizes[i].Height, box.Bounds.Height)))
            {
                var current = (DiagramBox)elements[box.Id];
                var stretched = current with { Bounds = current.Bounds with { Width = sizes[i].Width, Height = sizes[i].Height } };
                Put(stretched);
                Changes.MarkUpdated(box.Id, DiagramChangeParts.Size);
                touched.Add(box.Id);
                rerouted.Add(box.Id);
                if (current is DiagramNode)
                {
                    dirty.Add(current.Bounds);
                    dirty.Add(stretched.Bounds);
                }
            }
        }
    }

    private double LeastAcross(DiagramBox box, bool horizontal)
    {
        var type = index.FindBoxType(box);
        var least = type?.MinSize is { } minimum ? (horizontal ? minimum.Height : minimum.Width) : 0;
        if ((box is DiagramGroup { Kind: DiagramGroupKind.Tree }) && (allChildren ??= ChildrenMap()).TryGetValue(box.Id, out var children) && (ContentOf(children) is { } content))
        {
            var padding = (type as DiagramGroupType)?.Padding ?? DefaultPadding;
            least = Math.Max(least, horizontal ? content.Bottom + padding.Bottom - box.Bounds.Y : content.Right + padding.Right - box.Bounds.X);
        }

        return least;
    }

    private void Shift(string id, DiagramPoint offset, HashSet<string>? done = null)
    {
        var children = allChildren ??= ChildrenMap();
        var stack = new Stack<string>();
        stack.Push(id);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if ((elements.GetValueOrDefault(current) is not DiagramBox box) || ((done is not null) && !done.Add(current)))
            {
                continue;
            }

            var moved = box with { Bounds = box.Bounds.Offset(offset) };
            Put(moved);
            Changes.MarkUpdated(current, DiagramChangeParts.Position);
            touched.Add(current);
            rerouted.Add(current);
            if (box is DiagramNode)
            {
                dirty.Add(box.Bounds);
                dirty.Add(moved.Bounds);
            }

            if (children.TryGetValue(current, out var list))
            {
                foreach (var child in list)
                {
                    stack.Push(child);
                }
            }
        }
    }

    private void PlaceAttachments()
    {
        List<DiagramNode>? placed = null;
        foreach (var node in nodes.Items)
        {
            if ((node.Attachment is not { } attachment) || (node.ParentId is not { } parentId) ||
                (!touched.Contains(node.Id) && !touched.Contains(parentId) && !rerouted.Contains(parentId)) ||
                (elements.GetValueOrDefault(parentId) is not DiagramGroup { Kind: DiagramGroupKind.Tree } parent))
            {
                continue;
            }

            var bounds = Clamp(Attachments.BoundsOf(parent.Bounds, attachment, node.Bounds));
            if (!Near(bounds, node.Bounds))
            {
                (placed ??= []).Add(node with { Bounds = bounds });
            }
        }

        foreach (var node in placed ?? [])
        {
            var before = (DiagramNode)elements[node.Id];
            Put(node);
            Changes.MarkUpdated(node.Id, DiagramChangeParts.Position);
            dirty.Add(before.Bounds);
            dirty.Add(node.Bounds);
            rerouted.Add(node.Id);
        }
    }

    private bool FitGroup(DiagramGroup group, DiagramRect bounds)
    {
        var inside = Clamp(bounds);
        if (Near(inside, group.Bounds))
        {
            return false;
        }

        var resized = group with { Bounds = inside };
        Put(resized);
        Changes.MarkUpdated(group.Id, BoxParts(group, resized));
        return true;
    }

    public void Reorder(IEnumerable<string> ids, OrderMove move)
    {
        var targets = ids.ToHashSet(StringComparer.Ordinal);
        Changes.Targets.UnionWith(targets);
        Changes.Reorders.Add(([.. targets], move));
        Shift(nodes, targets, move, static _ => string.Empty);
        Shift(links, targets, move, static _ => string.Empty);
        if (!groups.Items.Any(x => targets.Contains(x.Id)))
        {
            return;
        }

        var original = groups.Items.ToArray();
        var shifted = Rearrange(original, targets, move, static x => x.Kind == DiagramGroupKind.Overlay ? null : x.ParentId ?? string.Empty);
        var final = TreeOrder(shifted);
        for (var i = 0; i < final.Count; i++)
        {
            if (!ReferenceEquals(final[i], original[i]))
            {
                Changes.MarkUpdated(final[i].Id, DiagramChangeParts.Order);
            }
        }

        groups.Reset(final);
    }

    private static List<T> Rearrange<T>(IReadOnlyList<T> items, HashSet<string> targets, OrderMove move, Func<T, string?> sibling)
        where T : DiagramElement
    {
        if (move == OrderMove.Front)
        {
            return [.. items.Where(x => !targets.Contains(x.Id)), .. items.Where(x => targets.Contains(x.Id))];
        }

        if (move == OrderMove.Back)
        {
            return [.. items.Where(x => targets.Contains(x.Id)), .. items.Where(x => !targets.Contains(x.Id))];
        }

        var order = items.ToList();
        var step = move == OrderMove.Forward ? 1 : -1;
        var start = move == OrderMove.Forward ? order.Count - 1 : 0;
        for (var i = start; (i >= 0) && (i < order.Count); i -= step)
        {
            if (!targets.Contains(order[i].Id))
            {
                continue;
            }

            var key = sibling(order[i]);
            var j = i + step;
            while ((j >= 0) && (j < order.Count) && !String.Equals(sibling(order[j]), key, StringComparison.Ordinal))
            {
                j += step;
            }

            if ((j >= 0) && (j < order.Count) && !targets.Contains(order[j].Id))
            {
                (order[i], order[j]) = (order[j], order[i]);
            }
        }

        return order;
    }

    private void Shift<T>(ElementList<T> list, HashSet<string> targets, OrderMove move, Func<T, string?> sibling)
        where T : DiagramElement
    {
        if (!list.Items.Any(x => targets.Contains(x.Id)))
        {
            return;
        }

        var original = list.Items.ToArray();
        var order = Rearrange(original, targets, move, sibling);
        for (var i = 0; i < order.Count; i++)
        {
            if (!ReferenceEquals(order[i], original[i]))
            {
                Changes.MarkUpdated(order[i].Id, DiagramChangeParts.Order);
            }
        }

        list.Reset(order);
    }

    internal static List<DiagramGroup> TreeOrder(IReadOnlyList<DiagramGroup> groups)
    {
        var tree = groups.Where(static x => x.Kind == DiagramGroupKind.Tree).ToList();
        var ids = tree.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var childGroups = new Dictionary<string, List<DiagramGroup>>(StringComparer.Ordinal);
        foreach (var group in tree)
        {
            if ((group.ParentId is { } parentId) && ids.Contains(parentId))
            {
                if (!childGroups.TryGetValue(parentId, out var list))
                {
                    list = [];
                    childGroups[parentId] = list;
                }

                list.Add(group);
            }
        }

        var ordered = new List<DiagramGroup>(groups.Count);
        var placed = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<DiagramGroup>();
        foreach (var root in tree.Where(x => (x.ParentId is null) || !ids.Contains(x.ParentId)))
        {
            stack.Push(root);
            while (stack.Count > 0)
            {
                var group = stack.Pop();
                if (!placed.Add(group.Id))
                {
                    continue;
                }

                ordered.Add(group);
                if (childGroups.TryGetValue(group.Id, out var list))
                {
                    for (var i = list.Count - 1; i >= 0; i--)
                    {
                        stack.Push(list[i]);
                    }
                }
            }
        }

        ordered.AddRange(tree.Where(x => !placed.Contains(x.Id)));
        ordered.AddRange(groups.Where(static x => x.Kind == DiagramGroupKind.Overlay));
        return ordered;
    }

    private void ReorderGroups()
    {
        var ordered = TreeOrder(groups.Items);
        for (var i = 0; i < ordered.Count; i++)
        {
            if (!ReferenceEquals(ordered[i], groups[i]))
            {
                Changes.MarkUpdated(ordered[i].Id, DiagramChangeParts.Order);
            }
        }

        groups.Reset(ordered);
    }

    private static void AddChildren<T>(Dictionary<string, List<string>> map, IEnumerable<T> boxes, HashSet<string>? parents)
        where T : DiagramBox
    {
        foreach (var box in boxes)
        {
            if ((box.ParentId is not { } parentId) || ((parents is not null) && !parents.Contains(parentId)))
            {
                continue;
            }

            ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(map, parentId, out _);
            list ??= [];
            list.Add(box.Id);
        }
    }

    private Dictionary<string, List<string>> ChildrenMap(HashSet<string>? parents = null)
    {
        var map = new Dictionary<string, List<string>>(parents?.Count ?? groups.Count, StringComparer.Ordinal);
        AddChildren(map, groups.Items, parents);
        AddChildren(map, nodes.Items, parents);
        return map;
    }

    private void Put(DiagramElement element)
    {
        var old = elements[element.Id];
        elements[element.Id] = element;
        switch (element)
        {
            case DiagramNode node:
                nodes.Set((DiagramNode)old, node);
                NodesChanged();
                break;
            case DiagramGroup group:
                groups.Set((DiagramGroup)old, group);
                if ((sharedAbove is { } shared) && shared.Above.Contains(group.Id) && !String.Equals(((DiagramGroup)old).ParentId, group.ParentId, StringComparison.Ordinal))
                {
                    sharedAbove = null;
                }

                break;
            case DiagramLink link:
                links.Set((DiagramLink)old, link);
                break;
            case DiagramSharedItem item:
                sharedItems.Set((DiagramSharedItem)old, item);
                break;
        }
    }

    private sealed class ElementList<T>(ImmutableArray<T> source)
        where T : DiagramElement
    {
        private const int ScanLimit = 8;

        private List<T>? items;

        private Dictionary<string, int>? positions;

        private int scans;

        public IReadOnlyList<T> Items => items ?? (IReadOnlyList<T>)source;

        public int Count => items?.Count ?? source.Length;

        public T this[int index] => items is null ? source[index] : items[index];

        public void Add(T element)
        {
            positions?.Add(element.Id, Count);
            Edit().Add(element);
        }

        public void Set(T old, T element)
        {
            var list = Edit();
            if ((positions is null) && (scans < ScanLimit))
            {
                scans++;
                for (var i = 0; i < list.Count; i++)
                {
                    if (ReferenceEquals(list[i], old))
                    {
                        list[i] = element;
                        return;
                    }
                }
            }

            if (positions is null)
            {
                positions = new Dictionary<string, int>(list.Count, StringComparer.Ordinal);
                for (var i = 0; i < list.Count; i++)
                {
                    positions[list[i].Id] = i;
                }
            }

            list[positions[element.Id]] = element;
        }

        public int RemoveAll(Predicate<T> match)
        {
            if (!Items.Any(x => match(x)))
            {
                return 0;
            }

            positions = null;
            return Edit().RemoveAll(match);
        }

        public void Reset(IEnumerable<T> ordered)
        {
            var list = Edit();
            list.Clear();
            list.AddRange(ordered);
            positions = null;
        }

        public ImmutableArray<T> ToImmutable() => items is null ? source : [.. items];

        private List<T> Edit() => items ??= [.. source.AsSpan()];
    }
}

internal sealed record PendingRoute(string LinkId, DiagramRouteRequest Request, Task<DiagramRouteResult> Task, CancellationTokenSource Cancellation);
