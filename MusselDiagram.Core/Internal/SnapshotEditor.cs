namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;

internal sealed partial class SnapshotEditor
{
    internal const double Limit = 1e12;

    internal const double RouteRange = 2 * Limit;

    private const double Tolerance = 1e-6;

    private const int MaxPasses = 10;

    private static readonly DiagramThickness DefaultPadding = new DiagramGroupType { Name = string.Empty }.Padding;

    private readonly SchemaIndex index;

    private readonly DiagramSnapshot source;

    private readonly ImmutableDictionary<string, DiagramElement>.Builder elements;

    private readonly Func<string, DiagramElement?> find;

    private readonly ElementList<DiagramNode> nodes;

    private readonly ElementList<DiagramGroup> groups;

    private readonly ElementList<DiagramLink> links;

    private readonly ElementList<DiagramSharedItem> sharedItems;

    private readonly HashSet<string> touched = new(StringComparer.Ordinal);

    private readonly HashSet<string> rerouted = new(StringComparer.Ordinal);

    private readonly List<(string Id, DiagramRect Bounds)> dirty = [];

    private readonly HashSet<string> treeSeeds = new(StringComparer.Ordinal);

    private readonly HashSet<string> newParents = new(StringComparer.Ordinal);

    private DiagramRect? dirtyBounds;

    private readonly List<PendingRoute> pendingRoutes = [];

    private readonly HashSet<string> deferred = new(StringComparer.Ordinal);

    private readonly HashSet<string> staleLinks = new(StringComparer.Ordinal);

    private readonly HashSet<string> editedLinks = new(StringComparer.Ordinal);

    private readonly LaneRoutes laneRoutes = new();

    private readonly Dictionary<string, ImmutableArray<LabelExtent>> formerLabels = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramRect> places = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramRect> grown = new(StringComparer.Ordinal);

    private readonly HashSet<string> carriers = new(StringComparer.Ordinal);

    private ObstacleSet? obstacles;

    private Dictionary<string, ImmutableArray<DiagramPoint>>? providedRoutes;

    private Dictionary<string, List<string>>? allChildren;

    private bool nodesChanged;

    private bool treesEdited;

    private TreeIndex? currentTrees;

    private TreeIndex? shownTrees;

    private bool boxesChanged;

    private bool lanesEdited;

    private LinkLanes? currentLanes;

    private bool reorder;

    private bool arranged;

    private bool restored;

    private (string ParentId, HashSet<string> Above)? sharedAbove;

    public SnapshotEditor(DiagramSnapshot source, SchemaIndex index)
    {
        this.source = source;
        this.index = index;
        elements = source.Elements.ToBuilder();
        find = elements.GetValueOrDefault;
        nodes = new ElementList<DiagramNode>(source.Nodes);
        groups = new ElementList<DiagramGroup>(source.Groups);
        links = new ElementList<DiagramLink>(source.Links);
        sharedItems = new ElementList<DiagramSharedItem>(source.SharedItems);
        lanesEdited = source.Links.IsEmpty;
        manualLinks = source.ManualLinks;
    }

    public ContentSizes? Contents { get; init; }

    public bool OnlyFits { get; init; }

    public string? KeptFold { get; set; }

    public bool SkipKindCheck { get; init; }

    public bool SkipCycleCheck { get; init; }

    public bool KeepMissingPorts { get; init; }

    public bool SkipRoutes { get; init; }

    public bool SkipAppRouter { get; init; }

    public bool DeferRoutes { get; init; }

    public RouteBudget? Budget { get; set; }

    public bool WaitForRoutes { get; init; }

    public IReadOnlyCollection<string> DeferredLinks => deferred;

    public ChangeSet Changes { get; } = new();

    public IReadOnlyList<PendingRoute> PendingRoutes => pendingRoutes;

    public DiagramElement? Find(string id) => elements.GetValueOrDefault(id);

    private ObstacleSet Obstacles => obstacles ??= nodesChanged ? new ObstacleSet(nodes.Items, Trees()) : source.ObstaclesFor(index);

    public DiagramSnapshot Build(long version) =>
        new(version, elements.ToImmutable(), nodes.ToImmutable(), groups.ToImmutable(), links.ToImmutable(), sharedItems.ToImmutable(), nodesChanged ? obstacles : source.CachedObstacles, currentTrees, currentLanes, manualLinks, TakeSegments());

    public void Complete()
    {
        if (reorder)
        {
            ReorderGroups();
        }

        ExpandParents();
        FitContents();
        if (index.HasTreeLinks && (treesEdited || (touched.Count > 0)))
        {
            ArrangeTrees(treesEdited ? treeSeeds.Concat(touched).Concat(Trees().ChangedFrom(shownTrees ?? source.TreesOf(index))) : touched);
        }

        var changed = ResizeGroups();
        for (var i = 0; (i < MaxPasses) && index.HasTreeLinks && changed.Any(x => (Trees().ParentOf(x) is not null) || carriers.Contains(x)); i++)
        {
            arranged = true;
            carriers.Clear();
            ArrangeTrees(changed);
            changed = ResizeGroups();
        }

        PlaceAttachments();
        ResizeOverlays();
        ForgetReturned();
        if (OnlyFits && Changes.Updated.Keys.All(x => SnapshotContent.Same(source.Find(x)!, elements[x])))
        {
            Changes.Updated.Clear();
            return;
        }

        SwitchNearestPorts();
        if (treesEdited)
        {
            UpdateHidden();
        }

        if (!SkipRoutes)
        {
            FitManualLinks();
            FindMovedLanes();
            if (treesEdited)
            {
                KeepOpenRoutes();
                FindStaleLinks();
            }

            RerouteLinks();
        }

        touched.Clear();
        rerouted.Clear();
        dirty.Clear();
        staleLinks.Clear();
        reopened.Clear();
        narrow = null;
        unsettled = null;
        formerLabels.Clear();
        places.Clear();
        grown.Clear();
        carriers.Clear();
        treeSeeds.Clear();
        reorder = false;
        arranged = false;
        laidOut = false;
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
        if ((link.Route.Length < 2) || link.IsManual)
        {
            Add(link, true);
            return;
        }

        (providedRoutes ??= new Dictionary<string, ImmutableArray<DiagramPoint>>(StringComparer.Ordinal))[link.Id] = link.Route;
        Add(link with { RouteState = DiagramRouteState.Routed, RouteError = null }, false);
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

        var content = new DiagramSize(Math.Max(size.Width, type.MinSize?.Width ?? 0), Math.Max(size.Height, type.MinSize?.Height ?? 0));
        Contents?.Set(node, content);
        if (!IsFitted(node, content))
        {
            Replace(node with { Bounds = Around(node.Bounds, content) });
        }
    }

    public bool FitLabel(string id, string slot, DiagramSize size)
    {
        if ((elements.GetValueOrDefault(id) is not DiagramBox box) || (index.FindBoxType(box) is not { } type) ||
            !type.Slots.Any(x => OutsideLabels.Contains(x) && String.Equals(x.Name, slot, StringComparison.Ordinal)))
        {
            return false;
        }

        Replace(box with { LabelSizes = OutsideLabels.IsSize(size) ? box.LabelSizes.SetItem(slot, size) : box.LabelSizes.Remove(slot) });
        return true;
    }

    public void ApplyLayout(List<(string Id, DiagramRect Bounds)> boxes, Dictionary<string, ImmutableArray<DiagramPoint>> routes, string? groupId)
    {
        arranged = true;
        laidOut = true;
        if (elements.GetValueOrDefault(groupId ?? string.Empty) is DiagramBox group)
        {
            places.Add(group.Id, index.ShownBounds(group));
        }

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
            if (!ReferenceEquals(current, original) || !SameTrack(current.Id, routing))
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

    private bool SameRoute(DiagramLink current, DiagramLink routed, DiagramSnapshot routing)
    {
        var ends = ShownEnds(current);
        return (current.Source == routed.Source) && (current.Target == routed.Target) && String.Equals(current.Type, routed.Type, StringComparison.Ordinal) &&
            (FormOf(current) == FormOf(routed)) && (ends == routing.TreesOf(index).ShownEnds(routed)) && SameTrack(current.Id, routing) &&
            SameEnd(ends.Source.ElementId, routing) && SameEnd(ends.Target.ElementId, routing);
    }

    private bool SameEnd(string id, DiagramSnapshot routing) =>
        (elements.GetValueOrDefault(id) is { } mine) && (routing.Find(id) is { } theirs) && SnapshotContent.Same(mine, theirs);

    private bool SameTrack(string id, DiagramSnapshot routing) => Lanes().Find(id) == routing.LanesOf(index).Find(id);

    private bool Avoids(DiagramLink link) => CourseOf(link).Avoids(link.Route, ObstaclesOf(link), link.Source.ElementId, link.Target.ElementId);

    private ObstacleIndex ObstaclesIn(string? fold) => Obstacles.In(fold);

    private ObstacleIndex ObstaclesOf(DiagramLink link) => ObstaclesIn(FoldOf(link));

    public void CompleteRoute(PendingRoute route, Task<DiagramRouteResult> task)
    {
        if (elements.GetValueOrDefault(route.LinkId) is not DiagramLink link)
        {
            return;
        }

        var (course, _, request) = Prepare(link);
        if ((request is null) || !SameRequest(request, route.Request))
        {
            Put(Track(RouteOf(link)));
            Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
            return;
        }

        Put(Routed(link, ResultOf(task), course));
        Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
    }

    private void WaitRoutes()
    {
        while (pendingRoutes.Count > 0)
        {
            PendingRoute[] batch = [.. pendingRoutes];
            pendingRoutes.Clear();
            var latest = new Dictionary<string, PendingRoute>(StringComparer.Ordinal);
            var tasks = new Task[batch.Length];
            for (var i = 0; i < batch.Length; i++)
            {
                if (latest.TryGetValue(batch[i].LinkId, out var replaced))
                {
                    replaced.Cancellation.Cancel();
                }

                latest[batch[i].LinkId] = batch[i];
                tasks[i] = batch[i].Task;
            }

            Task.WhenAll(tasks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
            foreach (var route in batch)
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
        CheckId(element);
        if (elements.ContainsKey(element.Id))
        {
            throw new DiagramException($"The ID '{element.Id}' is already used.");
        }

        ValidateData(element);
        switch (element)
        {
            case DiagramGroup group:
                ValidateBox(group);
                Insert(group);
                BoxAdded(group);
                break;
            case DiagramNode node:
                ValidateBox(node);
                Insert(node);
                BoxAdded(node);
                break;
            case DiagramLink link:
                ValidateLink(link);
                LaneChanged(link.Id);
                Insert(route && !SkipRoutes ? Begin(link) : link);
                LinkChanged(null, link);
                break;
            case DiagramSharedItem item:
                Insert(item);
                break;
            default:
                throw new DiagramException($"The element '{element.Id}' is not supported.");
        }

        Changes.MarkAdded(element.Id);
    }

    private static void CheckId(DiagramElement element)
    {
        if (String.IsNullOrEmpty(element.Id))
        {
            throw new DiagramException("An element has an empty ID.");
        }
    }

    private void Insert(DiagramElement element)
    {
        elements[element.Id] = element;
        switch (element)
        {
            case DiagramNode node:
                nodes.Add(node);
                NodesChanged();
                break;
            case DiagramGroup group:
                groups.Add(group);
                break;
            case DiagramLink link:
                links.Add(link);
                RouteChanged(null, link);
                manualLinks += link.IsManual ? 1 : 0;
                break;
            case DiagramSharedItem item:
                sharedItems.Add(item);
                break;
        }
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

    public void Replace(DiagramElement element) =>
        ReplaceWithRoute((element is DiagramLink { Route.IsDefaultOrEmpty: false } link) && (elements.GetValueOrDefault(link.Id) is DiagramLink current) ? KeepRoute(current, link) : element);

    private void ReplaceWithRoute(DiagramElement element)
    {
        var current = elements.GetValueOrDefault(element.Id) ?? throw new DiagramException($"The element '{element.Id}' does not exist.");
        CheckKind(current, element);
        if (SnapshotContent.Same(current, element))
        {
            return;
        }

        Changes.Targets.Add(element.Id);
        ValidateData(element);
        switch (element)
        {
            case DiagramBox box:
                ReplaceBox((DiagramBox)current, box, []);
                break;
            case DiagramLink link:
                ValidateLink(link);
                ReplaceLink((DiagramLink)current, link);
                break;
            case DiagramSharedItem item:
                Put(item);
                Changes.MarkUpdated(item.Id, SharedItemParts((DiagramSharedItem)current, item));
                break;
        }
    }

    public void Retype(DiagramBox box, IReadOnlyList<DiagramLink> relinked)
    {
        Changes.Targets.Add(box.Id);
        ValidateData(box);
        ReplaceBox((DiagramBox)elements[box.Id], box, relinked);
    }

    private void ReplaceBox(DiagramBox before, DiagramBox box, IEnumerable<DiagramLink> relinked)
    {
        ValidateBox(box);
        if ((box is DiagramGroup) && !String.Equals(before.ParentId, box.ParentId, StringComparison.Ordinal))
        {
            CheckCycle(box);
        }

        Put(box);
        BoxReplaced(before, box);
        if (IsRetyped(before, box))
        {
            touched.UnionWith(ChildrenMap().GetValueOrDefault(box.Id, []));
        }

        foreach (var link in relinked)
        {
            Changes.Targets.Add(link.Id);
            ValidateLink(link);
            ReplaceLink((DiagramLink)elements[link.Id], link);
        }

        if (LostPorts(before, box) is { } lost)
        {
            RemoveLinksTo(new Dictionary<string, HashSet<string>>(StringComparer.Ordinal) { [box.Id] = lost });
        }
    }

    private static void CheckKind(DiagramElement current, DiagramElement element)
    {
        if (current.GetType() != element.GetType())
        {
            throw new DiagramException($"The element '{element.Id}' cannot change into another kind of element.");
        }

        if ((current is DiagramGroup former) && (element is DiagramGroup group) && (former.Kind != group.Kind))
        {
            throw new DiagramException($"The kind of the group '{element.Id}' cannot change.");
        }
    }

    private static bool IsRetyped(DiagramBox before, DiagramBox box) =>
        (box is DiagramGroup) && !String.Equals(before.Type, box.Type, StringComparison.Ordinal);

    private void BoxReplaced(DiagramBox before, DiagramBox box)
    {
        var boxParts = BoxParts(before, box);
        Changes.MarkUpdated(box.Id, boxParts);
        if (((boxParts & DiagramChangeParts.Collapsed) != 0) || (index.IsFolded(before) != index.IsFolded(box)) || (index.TreeArrangementOf(before) != index.TreeArrangementOf(box)))
        {
            TreesChanged(box.Id);
        }
        else if (((boxParts & DiagramChangeParts.Parent) != 0) || (IsAttached(before) != IsAttached(box)))
        {
            TreesChanged();
        }

        if ((boxParts & DiagramChangeParts.Parent) != 0)
        {
            OpenParent(box);
        }

        var reshaped = index.ShownBounds(before) != index.ShownBounds(box);
        if (reshaped || ((boxParts & (DiagramChangeParts.Position | DiagramChangeParts.Size | DiagramChangeParts.Parent | DiagramChangeParts.Members)) != 0) || IsRetyped(before, box))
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
            dirty.Add((box.Id, before.Bounds));
            dirty.Add((box.Id, box.Bounds));
        }

        var labels = index.LabelsOf(before);
        if (!labels.SequenceEqual(index.LabelsOf(box)))
        {
            formerLabels.TryAdd(box.Id, labels);
        }

        if (PortsChanged(before, box) || !SameFigure(before, box))
        {
            rerouted.Add(box.Id);
        }
    }

    private bool SameFigure(DiagramBox before, DiagramBox box) =>
        (index.ShownBounds(before) == index.ShownBounds(box)) && (index.ShapeOf(before) == index.ShapeOf(box)) &&
        index.RadiusOf(before).Equals(index.RadiusOf(box)) && (index.OutlineOf(before) == index.OutlineOf(box));

    private void ForgetReturned()
    {
        if (rerouted.RemoveWhere(IsReturned) == 0)
        {
            return;
        }

        dirty.Clear();
        foreach (var id in Changes.Ids)
        {
            var before = (source.Find(id) as DiagramNode)?.Bounds;
            var after = (elements.GetValueOrDefault(id) as DiagramNode)?.Bounds;
            if (before == after)
            {
                continue;
            }

            if (before is { } from)
            {
                dirty.Add((id, from));
            }

            if (after is { } to)
            {
                dirty.Add((id, to));
            }
        }
    }

    private bool IsReturned(string id) =>
        (source.Find(id) is DiagramBox before) && (elements.GetValueOrDefault(id) is DiagramBox box) && SameFigure(before, box) && index.PortsOf(before).SequenceEqual(index.PortsOf(box));

    private void ReplaceLink(DiagramLink old, DiagramLink link)
    {
        var linkParts = LinkParts(old, link);
        var connects = ((linkParts & DiagramChangeParts.Ends) != 0) || !String.Equals(old.Type, link.Type, StringComparison.Ordinal);
        var turns = old.IsManual != link.IsManual;
        var reroute = connects || turns || (FormOf(old) != FormOf(link)) || (link.Route.Length < 2) || !link.Route.All(IsInRouteRange);
        if (connects || turns)
        {
            LaneChanged(link.Id);
        }

        if (old.IsManual || link.IsManual)
        {
            Put(Redraw(old, link, reroute));
        }
        else
        {
            Put(reroute ? WithRoute(link with { OpenRoute = null }) : link);
        }

        if (connects)
        {
            LinkChanged(old, link);
        }

        Changes.MarkUpdated(link.Id, reroute ? linkParts | DiagramChangeParts.Route : linkParts);
    }

    public void Move(IEnumerable<string> ids, DiagramPoint offset)
    {
        CheckOffset(offset);
        if (offset == default)
        {
            return;
        }

        Move(Collect(ids, ChildrenMap(), BranchTrees(), Changes.Targets), offset);
    }

    public void MoveEach(IEnumerable<(string Id, DiagramPoint Offset)> moves)
    {
        var children = ChildrenMap();
        var branches = BranchTrees();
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
                dirty.Add((box.Id, box.Bounds));
                dirty.Add((box.Id, moved.Bounds));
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

    public HashSet<string> Moving(IEnumerable<string> ids) => Collect(ids, ChildrenMap(), BranchTrees(), null);

    public bool[] Carried(IReadOnlyList<string> ids)
    {
        var children = ChildrenMap();
        var branches = BranchTrees();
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

    private HashSet<string> Collect(IEnumerable<string> ids, Dictionary<string, List<string>> children, TreeIndex? branches, HashSet<string>? targets, HashSet<string>? skip = null)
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
                if ((elements.GetValueOrDefault(current) is not DiagramBox) || ((skip is not null) && skip.Contains(current)) || !moving.Add(current))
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

                if (branches?.ChildrenOf(current) is { } next)
                {
                    for (var i = next.Count - 1; i >= 0; i--)
                    {
                        stack.Push(next[i]);
                    }
                }
            }
        }
    }

    private TreeIndex? BranchTrees() => index.HasTreeLinks ? Trees() : null;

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
            TreesChanged();
            OpenParent(moved);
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

        if (!String.Equals(before.Label, after.Label, StringComparison.Ordinal) || !SnapshotContent.SameTexts(before.Texts, after.Texts) || !SnapshotContent.SameEntries(before.LabelSizes, after.LabelSizes))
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

        if ((before.RouteState != after.RouteState) || !before.Route.SequenceEqual(after.Route) || !String.Equals(before.RouteError, after.RouteError, StringComparison.Ordinal))
        {
            parts |= DiagramChangeParts.Route;
        }

        if (!String.Equals(before.Label, after.Label, StringComparison.Ordinal) || !SnapshotContent.SameTexts(before.Texts, after.Texts) || !SnapshotContent.SameEntries(before.LabelPositions, after.LabelPositions))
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

    private DiagramRect? ContentOf(IEnumerable<DiagramBox> boxes)
    {
        var left = Double.PositiveInfinity;
        var top = Double.PositiveInfinity;
        var right = Double.NegativeInfinity;
        var bottom = Double.NegativeInfinity;
        foreach (var box in boxes)
        {
            if (box is DiagramNode { Attachment: not null })
            {
                continue;
            }

            var rect = index.ShownBounds(box);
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
                dirty.Add((node.Id, node.Bounds));
            }

            if ((removed is DiagramBox { ParentId: { } parentId }) && !targets.Contains(parentId))
            {
                touched.Add(parentId);
            }
        }

        RemoveItems(targets);
    }

    private void RemoveItems(HashSet<string> targets)
    {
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
            if (elements.GetValueOrDefault(id) is DiagramLink link)
            {
                LaneChanged(id);
                RouteChanged(link, null);
                manualLinks -= link.IsManual ? 1 : 0;
            }

            elements.Remove(id);
            touched.Remove(id);
            deferred.Remove(id);
            Changes.MarkDeleted(id);
        }
    }

    private HashSet<string>? LostPorts(DiagramBox before, DiagramBox after)
    {
        if (index.FindBoxType(after) is null)
        {
            return null;
        }

        var beforePorts = index.PortsOf(before);
        var afterPorts = index.PortsOf(after);
        if (beforePorts == afterPorts)
        {
            return null;
        }

        var kept = afterPorts.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var lost = beforePorts.Select(static x => x.Id).Where(x => !kept.Contains(x)).ToHashSet(StringComparer.Ordinal);
        return lost.Count > 0 ? lost : null;
    }

    private void RemoveLinksTo(Dictionary<string, HashSet<string>> lost)
    {
        var targets = links.Items.Where(x => LosesEnd(x, lost)).Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        if (targets.Count > 0)
        {
            Remove(targets);
        }
    }

    private static bool LosesEnd(DiagramLink link, Dictionary<string, HashSet<string>> lost)
    {
        return Loses(link.Source) || Loses(link.Target);

        bool Loses(DiagramLinkEnd end) =>
            (end.PortId is { } portId) && lost.TryGetValue(end.ElementId, out var ports) && ports.Contains(portId);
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

    internal static bool IsInside(DiagramLinkLabelPosition position) =>
        (Math.Abs(position.Along) <= Limit) && (Math.Abs(position.Offset.X) <= Limit) && (Math.Abs(position.Offset.Y) <= Limit);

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
        foreach (var (slot, size) in box.LabelSizes)
        {
            if (!OutsideLabels.IsSize(size))
            {
                throw new DiagramException($"The size of the label '{slot}' of '{box.Id}' is not greater than 0 and at most 1e12.");
            }
        }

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
        if (!SkipCycleCheck && HasCycle(box))
        {
            throw new DiagramException($"The parents of '{box.Id}' form a cycle.");
        }
    }

    private bool HasCycle(DiagramBox box)
    {
        if (box.ParentId is not { } parentId)
        {
            return false;
        }

        if ((sharedAbove is not { } shared) || !String.Equals(shared.ParentId, parentId, StringComparison.Ordinal))
        {
            shared = (parentId, Above(parentId));
            sharedAbove = shared;
        }

        return shared.Above.Contains(box.Id);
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

        if ((look.MarkerSize is { } size) && !LookValues.IsWidth(size))
        {
            throw new DiagramException($"The look of '{id}' has a marker size that is not a finite number of zero or more.");
        }

        if (((look.Dash is { } dash) && !LookValues.IsKnown(dash, LookValues.DashNames)) ||
            ((look.SourceMarker is { } source) && !LookValues.IsKnown(source, LookValues.MarkerNames)) ||
            ((look.TargetMarker is { } target) && !LookValues.IsKnown(target, LookValues.MarkerNames)) ||
            ((look.Form is { } form) && !LookValues.IsKnown(form, LookValues.FormNames)) ||
            ((look.Jump is { } jump) && !LookValues.IsKnown(jump, LookValues.JumpNames)))
        {
            throw new DiagramException($"The look of '{id}' has an unknown dash, marker, form or jump.");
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
        foreach (var (slot, position) in link.LabelPositions)
        {
            if (!IsInside(position))
            {
                throw new DiagramException($"The position of the label '{slot}' of '{link.Id}' is outside -1e12 to 1e12.");
            }
        }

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

    private static DiagramLink Routed(DiagramLink link, DiagramRouteResult? result, LinkCourse course) =>
        (result is { Error: null, Points: { IsDefault: false, Length: >= 2 } points }) && points.All(IsInRouteRange)
            ? link with { Route = course.Shift(points), RouteState = DiagramRouteState.Routed, RouteError = null }
            : link with { Route = course.Simple(), RouteState = DiagramRouteState.Failed, RouteError = result?.Error ?? "The router returned no route." };

    private static DiagramRouteResult ResultOf(Task<DiagramRouteResult> task) =>
        task.IsCompletedSuccessfully ? task.Result : new DiagramRouteResult { Error = task.Exception?.GetBaseException().Message ?? "The route was canceled." };

    private static async ValueTask<DiagramRouteResult> RequestAsync(IDiagramRouter router, DiagramRouteRequest request, CancellationToken cancellationToken) =>
        await router.RouteAsync(request, cancellationToken).ConfigureAwait(false);

    private static bool SameRequest(DiagramRouteRequest x, DiagramRouteRequest y) =>
        (x.Source == y.Source) && (x.Target == y.Target) && ReferenceEquals(x.LinkType, y.LinkType) && (x.Form == y.Form) && x.Obstacles.SequenceEqual(y.Obstacles);

    private static bool Meets(ImmutableArray<DiagramPoint> route, (LinkAnchor Start, LinkAnchor End) ends) =>
        (route.Length >= 2) && Near(ends.Start.Position, route[0]) && Near(ends.End.Position, route[^1]);

    private static bool Near(ImmutableArray<DiagramPoint> route, ImmutableArray<DiagramPoint> other)
    {
        if (route.Length != other.Length)
        {
            return false;
        }

        for (var i = 0; i < route.Length; i++)
        {
            if (!Near(route[i], other[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Overlap(ImmutableArray<DiagramPoint> route, ImmutableArray<DiagramPoint> other)
    {
        if (route.SequenceEqual(other) || route.SequenceEqual(other.Reverse()))
        {
            return true;
        }

        for (var i = 2; i < route.Length - 1; i++)
        {
            for (var j = 2; j < other.Length - 1; j++)
            {
                if (OverlapOn(route[i - 1].X, route[i].X, other[j - 1].X, other[j].X, route[i - 1].Y, route[i].Y, other[j - 1].Y, other[j].Y) ||
                    OverlapOn(route[i - 1].Y, route[i].Y, other[j - 1].Y, other[j].Y, route[i - 1].X, route[i].X, other[j - 1].X, other[j].X))
                {
                    return true;
                }
            }
        }

        return false;

        static bool OverlapOn(double a, double b, double c, double d, double from, double to, double start, double end) =>
            Near(a, b) && Near(a, c) && Near(a, d) && (Math.Min(Math.Max(from, to), Math.Max(start, end)) - Math.Max(Math.Min(from, to), Math.Min(start, end)) > Tolerance);
    }

    private DiagramLineForm FormOf(DiagramLink link) => LinkRouting.FormOf(index.FindLinkType(link.Type), link.Look);

    private DiagramLink Track((DiagramLink Link, PendingRoute? Pending) routed)
    {
        if (routed.Pending is { } pending)
        {
            pendingRoutes.Add(pending);
        }

        return routed.Link;
    }

    private bool HasEnds(DiagramLink link) =>
        (elements.GetValueOrDefault(link.Source.ElementId) is DiagramBox) && (elements.GetValueOrDefault(link.Target.ElementId) is DiagramBox);

    private (DiagramLinkEnd Source, DiagramLinkEnd Target) ShownEnds(DiagramLink link) =>
        (index.HasCollapsibleGroups || index.HasGroupEnds) && (!treesEdited || (currentTrees is not null)) ? Trees().ShownEnds(link) : (link.Source, link.Target);

    private (LinkAnchor Start, LinkAnchor End) AnchorsOf(DiagramLink link)
    {
        var course = CourseOf(link);
        return (course.Start, course.End);
    }

    private LinkCourse CourseOf(DiagramLink link)
    {
        var (start, end) = ShownEnds(link);
        return CourseOf(link, EndOf(start), EndOf(end));
    }

    private LinkCourse CourseOf(DiagramLink link, LinkEndBox start, LinkEndBox end)
    {
        var type = index.FindLinkType(link.Type);
        return new LinkCourse(KnowsLanes ? Lanes().Find(link.Id) : null, start, end, type, LinkRouting.FormOf(type, link.Look), index.Schema.GridSize, TreeLayoutOf(link));
    }

    private LinkEndBox EndOf(DiagramLinkEnd end) => index.EndOf((DiagramBox)elements[end.ElementId], end.PortId);

    private LinkEndBox FormerEndOf(DiagramLinkEnd end) =>
        formerLabels.TryGetValue(end.ElementId, out var labels) ? EndOf(end) with { Labels = labels } : EndOf(end);

    private bool EndsMove(DiagramLink link)
    {
        var (start, end) = ShownEnds(link);
        if (rerouted.Contains(start.ElementId) || rerouted.Contains(end.ElementId))
        {
            return true;
        }

        return (formerLabels.ContainsKey(start.ElementId) || formerLabels.ContainsKey(end.ElementId)) && LabelsMove(link, start, end);
    }

    private bool LabelsMove(DiagramLink link, DiagramLinkEnd start, DiagramLinkEnd end)
    {
        var former = CourseOf(link, FormerEndOf(start), FormerEndOf(end));
        return AnchorsOf(link) != (former.Start, former.End);
    }

    private IDiagramTreeLayout? TreeLayoutOf(DiagramLink link) =>
        IsTreeLink(link) && (!treesEdited || (currentTrees is not null)) ? TreeLayoutOf(link, Trees()) : null;

    private IDiagramTreeLayout? TreeLayoutOf(DiagramLink link, TreeIndex trees) =>
        (trees.ShownEnds(link) == (link.Source, link.Target)) &&
        String.Equals(trees.ParentLinkOf(link.Target.ElementId), link.Id, StringComparison.Ordinal) &&
        (elements.GetValueOrDefault(trees.RootOf(link.Target.ElementId)) is DiagramBox root)
            ? index.TreeArrangementOf(root)
            : null;

    private void FindStaleLinks()
    {
        var trees = Trees();
        var former = source.TreesOf(index);
        var folds = trees.HasHolders || former.HasHolders || index.HasGroupEnds;
        if (!folds && !index.HasTreeLinks)
        {
            return;
        }

        foreach (var link in links.Items)
        {
            var before = folds ? source.Find(link.Id) as DiagramLink : null;
            if (((before is not null) && !SameEnds(before, former, link, trees)) ||
                (folds && (before is null) && !link.IsManual && (trees.FoldOf(link.Id) is not null) && !Fits(link)) ||
                ((IsTreeLink(link) || (folds && Changes.HasNewRoute(link.Id))) && (link.Route.Length >= 2) && HasEnds(link) && !Meets(link.Route, AnchorsOf(link))))
            {
                staleLinks.Add(link.Id);
            }
        }
    }

    private static bool SameEnds(DiagramLink before, TreeIndex former, DiagramLink link, TreeIndex trees) =>
        former.ShownEnds(before) == trees.ShownEnds(link);

    private void FindMovedLanes()
    {
        var lanes = Lanes();
        var trees = Trees();
        foreach (var id in lanes.ChangedFrom(ShownLanes))
        {
            if (!trees.IsInClosedBranch(id))
            {
                staleLinks.Add(id);
            }
        }

        ShownLanes = lanes;
    }

    private (LinkCourse Course, IDiagramRouter? Router, DiagramRouteRequest? Request) Prepare(DiagramLink link)
    {
        var course = CourseOf(link);
        var router = RouterOf(course);
        DiagramRouteRequest? request = null;
        if ((router is not null) && !SkipAppRouter)
        {
            var obstacleList = new List<DiagramRect>();
            ObstaclesOf(link).All(link.Source.ElementId, link.Target.ElementId, obstacleList);
            request = new DiagramRouteRequest
            {
                Source = new DiagramRouteEnd { Position = course.From.Position, Direction = course.From.Side },
                Target = new DiagramRouteEnd { Position = course.To.Position, Direction = course.To.Side },
                Obstacles = [.. obstacleList],
                LinkType = course.Type,
                Form = course.Form,
                GridSize = index.Schema.GridSize
            };
        }

        return (course, router, request);
    }

    private IDiagramRouter? RouterOf(LinkCourse course) => course.IsLoop ? null : course.Type?.Router ?? index.Schema.Router;

    private (DiagramLink Link, PendingRoute? Pending) RouteOf(DiagramLink link, bool force = false)
    {
        var isPlain = !KnowsLanes;
        if (isPlain && (ShownLanes.Find(link.Id) is not null))
        {
            staleLinks.Add(link.Id);
        }

        if (DeferRoutes)
        {
            return (Deferred(link), null);
        }

        var (course, router, request) = Prepare(link);
        if (router is null)
        {
            if (!force && (Budget is { Exceeded: true }) && (course.Form == DiagramLineForm.Orthogonal))
            {
                if (course.Clear(ObstaclesOf(link), link.Source.ElementId, link.Target.ElementId, laneRoutes, Space) is not { } clear)
                {
                    deferred.Add(link.Id);
                    return (Provisional(link, course), null);
                }

                deferred.Remove(link.Id);
                return (link with { Route = clear, RouteState = DiagramRouteState.Routed, RouteError = null }, null);
            }

            deferred.Remove(link.Id);
            var route = course.Route(ObstaclesOf(link), link.Source.ElementId, link.Target.ElementId, laneRoutes, Space);
            return (link with { Route = route, RouteState = DiagramRouteState.Routed, RouteError = null }, null);
        }

        if (request is null)
        {
            return (Provisional(link, course), null);
        }

        if (isPlain)
        {
            staleLinks.Add(link.Id);
            return (Provisional(link, course), null);
        }

        CancellationTokenSource? cancellation = null;
        try
        {
            cancellation = new CancellationTokenSource();
            var answer = RequestAsync(router, request, cancellation.Token);
            if (answer.IsCompletedSuccessfully)
            {
                return (Routed(link, answer.Result, course), null);
            }

            var task = answer.AsTask();
            if (task.IsCompleted)
            {
                return (Routed(link, ResultOf(task), course), null);
            }

            var pending = new PendingRoute(link.Id, request, task, cancellation);
            cancellation = null;
            return (Provisional(link, course), pending);
        }
        finally
        {
            cancellation?.Dispose();
        }

        ImmutableArray<DiagramPoint> Space(ImmutableArray<DiagramPoint> route, RouteRoom room) => SpaceOut(link, route, room);
    }

    private static DiagramLink Provisional(DiagramLink link, LinkCourse course) =>
        link with { Route = course.Simple(), RouteState = DiagramRouteState.Provisional, RouteError = null };

    private DiagramLink Deferred(DiagramLink link) => Fits(link) ? link : Provisional(link, CourseOf(link));

    private bool Fits(DiagramLink link)
    {
        var course = CourseOf(link);
        return KeepsShape(link.Route, course) && (!course.IsRouted || (KeepsLane(link) && course.Avoids(link.Route, ObstaclesOf(link), link.Source.ElementId, link.Target.ElementId)));
    }

    private bool KeepsShape(ImmutableArray<DiagramPoint> route, LinkCourse course) =>
        Meets(route, (course.Start, course.End)) && (course.IsRouted || (RouterOf(course) is not null) || Near(route, course.Simple()));

    private bool KeepsLane(DiagramLink link)
    {
        var track = Lanes().Find(link.Id);
        return (source.Find(link.Id) is DiagramLink former) && (former.Route == link.Route) ? track == source.LanesOf(index).Find(link.Id) : track is null;
    }

    private bool Carry(DiagramLink link)
    {
        if (link.Route.Length < 2)
        {
            return false;
        }

        var course = CourseOf(link);
        var start = course.Start.Position;
        var (x, y) = (start.X - link.Route[0].X, start.Y - link.Route[0].Y);
        ImmutableArray<DiagramPoint> route = [.. link.Route.Select(point => new DiagramPoint(point.X + x, point.Y + y))];
        if (!KeepsShape(route, course) || !route.All(IsInRouteRange))
        {
            return false;
        }

        if (!route.SequenceEqual(link.Route))
        {
            Put(link with { Route = route });
            Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
        }

        return true;
    }

    private void RerouteLinks()
    {
        if ((rerouted.Count == 0) && (dirty.Count == 0) && (staleLinks.Count == 0) && (formerLabels.Count == 0) && (providedRoutes is null))
        {
            return;
        }

        dirtyBounds = null;
        foreach (var (_, rect) in dirty)
        {
            dirtyBounds = dirtyBounds is { } bounds ? Union(bounds, rect) : rect;
        }

        var lanes = Lanes();
        DiagramRect? reach = null;
        if (dirtyBounds is { } dirtyArea)
        {
            var margin = MaxMargin() + ((lanes.HasPort ? Math.Max(lanes.MaxSpread, LongestSide()) : lanes.MaxSpread) * 2) + 1;
            reach = new DiagramRect(dirtyArea.X - margin, dirtyArea.Y - margin, dirtyArea.Width + (margin * 2), dirtyArea.Height + (margin * 2));
        }

        var trees = Trees();
        var former = source.TreesOf(index);
        var laid = new HashSet<string>(StringComparer.Ordinal);
        var partners = new HashSet<string>(StringComparer.Ordinal);
        var turns = new List<string>();
        foreach (var link in links.AsSpan())
        {
            if (link.IsManual)
            {
                continue;
            }

            if (reopened.ContainsKey(link.Id))
            {
                laid.Add(link.Id);
                continue;
            }

            ImmutableArray<DiagramPoint> provided = default;
            if ((providedRoutes is not null) && providedRoutes.TryGetValue(link.Id, out provided) && TakeRoute(link, provided))
            {
                if (lanes.Find(link.Id) is LinkLane)
                {
                    laid.Add(link.Id);
                }

                continue;
            }

            if (!staleLinks.Contains(link.Id) && (provided.IsDefault || (link.Route != provided)))
            {
                var isClosed = trees.IsInClosedBranch(link.Id);
                var fold = trees.FoldOf(link.Id);
                if (EndsMove(link))
                {
                    if ((isClosed || (fold is not null)) && Carry(link) && (isClosed || Suits(link.Id)))
                    {
                        continue;
                    }
                }
                else if (isClosed || (reach is not { } area) || !OverlapsRoute(link.Route, area) ||
                    StaysInPlace(link, fold, former, lanes))
                {
                    continue;
                }
            }

            turns.Add(link.Id);
            if (lanes.Find(link.Id) is LinkLane lane)
            {
                laid.Add(link.Id);
                partners.UnionWith(lane.Set.Ids);
            }
        }

        providedRoutes = null;
        partners.ExceptWith(laid);
        turns.AddRange(partners);
        waiting.UnionWith(turns);
        turns.AddRange(reopened.Keys.Where(x => WaitsForSet(x) || Overlaps(x)));
        foreach (var id in turns)
        {
            waiting.Remove(id);
            if (!ReturnsInTurn(id))
            {
                if (reopened.TryGetValue(id, out var open))
                {
                    KeepWhileFolded(id, open);
                }

                Reroute((DiagramLink)elements[id], false);
            }
        }

        GiveWay();
    }

    private bool StaysInPlace(DiagramLink link, string? fold, TreeIndex former, LinkLanes lanes)
    {
        var isRouted = link.RouteState == DiagramRouteState.Routed;
        if (former.IsInClosedBranch(link.Id))
        {
            return isRouted && Fits(link);
        }

        var formerFold = former.FoldOf(link.Id);
        if (!String.Equals(formerFold, fold, StringComparison.Ordinal))
        {
            return isRouted && (Fits(link) || FitsAsBefore(link, formerFold));
        }

        return !CrossesDirty(link, lanes, false) || (treesEdited && (RouterOf(CourseOf(link)) is null) && !CrossesDirty(link, lanes, true) && Fits(link));
    }

    private bool Suits(string id)
    {
        var link = (DiagramLink)elements[id];
        return (link.RouteState == DiagramRouteState.Routed) && (!CourseOf(link).IsRouted || Avoids(link));
    }

    private double LongestSide()
    {
        var longest = 0d;
        foreach (var node in nodes.AsSpan())
        {
            longest = Math.Max(longest, LongestSideOf(node));
        }

        foreach (var group in groups.AsSpan())
        {
            longest = Math.Max(longest, LongestSideOf(group));
        }

        return longest;
    }

    private static double LongestSideOf(DiagramBox box) => Math.Max(box.Bounds.Width, box.Bounds.Height);

    private bool TakeRoute(DiagramLink link, ImmutableArray<DiagramPoint> route)
    {
        var (start, end) = ShownEnds(link);
        if ((route.Length < 2) || !route.All(IsInRouteRange) ||
            (elements.GetValueOrDefault(start.ElementId) is not DiagramBox from) || (elements.GetValueOrDefault(end.ElementId) is not DiagramBox to))
        {
            return false;
        }

        var course = CourseOf(link, index.EndOf(from, start.PortId), index.EndOf(to, end.PortId));
        if (!Meets(route, (course.Start, course.End)))
        {
            if (!Meets(route, course.Plain))
            {
                return false;
            }

            route = course.Adopt(route);
        }
        else if (course.HidesLane && OverlapsSet(link.Id, route))
        {
            return false;
        }

        if ((link.RouteState != DiagramRouteState.Routed) || ((link.Route != route) && !link.Route.SequenceEqual(route)))
        {
            Put(link with { Route = route, RouteState = DiagramRouteState.Routed, RouteError = null });
            Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
        }

        return true;
    }

    private bool OverlapsSet(string id, ImmutableArray<DiagramPoint> route) =>
        Lanes().SetOf(id).Any(x => !String.Equals(x, id, StringComparison.Ordinal) && Overlap(route, providedRoutes!.GetValueOrDefault(x, ((DiagramLink)elements[x]).Route)));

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
        BoxesChanged();
    }

    private void BoxesChanged()
    {
        boxesChanged = true;
        currentLanes = null;
    }

    private bool PortsChanged(DiagramBox before, DiagramBox after)
    {
        if (index.PortsOf(before).SequenceEqual(index.PortsOf(after)))
        {
            return false;
        }

        lanesEdited = true;
        currentLanes = null;
        return true;
    }

    private void LaneChanged(string id)
    {
        if (!lanesEdited)
        {
            editedLinks.Add(id);
        }

        currentLanes = null;
    }

    private bool ChangesLane(DiagramLink before, DiagramLink after) =>
        (before.Source != after.Source) || (before.Target != after.Target) || (before.IsManual != after.IsManual) ||
        ((!String.Equals(before.Type, after.Type, StringComparison.Ordinal) || !String.Equals(before.Label, after.Label, StringComparison.Ordinal) || (before.Texts != after.Texts) || (before.LabelPositions != after.LabelPositions)) &&
            ((currentLanes ?? source.LanesOf(index)).Find(after.Id) is not null));

    private bool KnowsLanes => (currentLanes is not null) || (!lanesEdited && !treesEdited && (editedLinks.Count == 0));

    private LinkLanes ShownLanes { get => field ??= source.LanesOf(index); set; }

    private LinkLanes Lanes()
    {
        if (currentLanes is null)
        {
            var scene = new LinkScene(index, Trees(), elements.GetValueOrDefault, ObstaclesIn);
            currentLanes = lanesEdited || (treesEdited && !scene.Trees.SameShown(source.TreesOf(index)))
                ? LinkLanes.Create(links.AsSpan(), scene)
                : source.LanesOf(index).With(editedLinks, boxesChanged, source.Links.AsSpan(), links.AsSpan(), scene);
        }

        return currentLanes;
    }

    private bool IsTreeLink(DiagramLink link) => index.FindLinkType(link.Type) is { Tree: true };

    private bool EndsAtGroup(DiagramLink link) => index.FindLinkType(link.Type) is { EndsAtGroup: true };

    private void TreesChanged(params ReadOnlySpan<string> ids)
    {
        if (!index.NeedsTrees)
        {
            return;
        }

        treesEdited = true;
        currentTrees = null;
        currentLanes = null;
        foreach (var id in ids)
        {
            treeSeeds.Add(id);
        }
    }

    private void BoxAdded(DiagramBox box)
    {
        if (box.Collapsed || HasCollapsed())
        {
            TreesChanged();
        }

        OpenParent(box);
        touched.Add(box.Id);
        if (box is DiagramNode)
        {
            dirty.Add((box.Id, box.Bounds));
        }
        else
        {
            reorder |= box.ParentId is not null;
        }
    }

    private void OpenParent(DiagramBox box)
    {
        if ((box.ParentId is { } parentId) && (elements.GetValueOrDefault(parentId) is DiagramGroup parent) && index.IsFolded(parent))
        {
            newParents.Add(parentId);
        }
    }

    private void LinkChanged(DiagramLink? before, DiagramLink after)
    {
        if (!IsTreeLink(after) && !EndsAtGroup(after) && ((before is null) || (!IsTreeLink(before) && !EndsAtGroup(before))) && !HasCollapsed())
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

    private bool HasCollapsed() => index.NeedsTrees && ((treesEdited && (currentTrees is null)) || Trees().HasCollapsed);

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
            if (!String.Equals(id, KeptFold, StringComparison.Ordinal) && (elements.GetValueOrDefault(id) is DiagramBox { Collapsed: true } box) && (source.Find(id) is DiagramBox { Collapsed: true }))
            {
                var opened = box with { Collapsed = false };
                Put(opened);
                PortsChanged(box, opened);
                Changes.MarkUpdated(id, DiagramChangeParts.Collapsed);
                TreesChanged(id);
                if (index.IsFolded(box))
                {
                    touched.Add(id);
                    rerouted.Add(id);
                }
            }
        }
    }

    private void ArrangeTrees(IEnumerable<string> seeds)
    {
        var trees = Trees();
        if (!trees.HasTrees)
        {
            return;
        }

        var roots = new List<(DiagramNode Root, IDiagramTreeLayout Layout)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in seeds)
        {
            if (!elements.ContainsKey(id))
            {
                continue;
            }

            var rootId = trees.RootOf(id);
            if (seen.Add(rootId) && trees.HasChildren(rootId) && (elements.GetValueOrDefault(rootId) is DiagramNode root) && (index.TreeArrangementOf(root) is { } layout))
            {
                roots.Add((root, layout));
            }
        }

        foreach (var (root, layout) in roots)
        {
            var bases = new Queue<string>();
            bases.Enqueue(root.Id);
            while (bases.TryDequeue(out var id))
            {
                ArrangeTree((DiagramBox)elements[id], root, layout, trees, bases);
            }
        }
    }

    private void ArrangeTree(DiagramBox start, DiagramNode root, IDiagramTreeLayout layout, TreeIndex trees, Queue<string> bases)
    {
        var members = new List<DiagramBox> { start };
        var parents = new List<int> { -1 };
        for (var i = 0; i < members.Count; i++)
        {
            var id = members[i].Id;
            foreach (var child in trees.ChildrenOf(id))
            {
                if (trees.IsInClosedBranch(child) || !String.Equals(trees.ParentOf(child), id, StringComparison.Ordinal) || (elements.GetValueOrDefault(child) is not DiagramBox box))
                {
                    continue;
                }

                if (TreeEdits.IsHeld(box, index, trees, find))
                {
                    bases.Enqueue(child);
                    continue;
                }

                members.Add(box);
                parents.Add(i);
            }
        }

        if (members.Count < 2)
        {
            return;
        }

        var entries = new LevelNode[members.Count];
        var formers = new LevelNode[members.Count];
        for (var i = 0; i < members.Count; i++)
        {
            entries[i] = LevelNode.Of(index.ShownBounds(members[i]));
            formers[i] = LevelNode.Of(TakePlace(members[i]));
        }

        if ((layout is DiagramMindMapLayout) && !String.Equals(start.Id, root.Id, StringComparison.Ordinal))
        {
            KeepSide(entries[0], LevelNode.Of(index.ShownBounds(root)), formers, parents);
        }

        var positions = layout.Place(entries, formers, [.. parents]);
        var done = new HashSet<string>(StringComparer.Ordinal);
        var moved = new List<string>();
        for (var i = 1; i < members.Count; i++)
        {
            var box = members[i];
            var offset = new DiagramPoint(positions[i].X - box.Bounds.X, positions[i].Y - box.Bounds.Y);
            if (!Double.IsFinite(offset.X) || !Double.IsFinite(offset.Y) || Near(offset, default))
            {
                continue;
            }

            moved.Clear();
            Shift(box.Id, offset, done, moved);
            if (box.Collapsed)
            {
                ShiftBranches(box.Id, offset, done, moved, trees);
            }

            CarryBranches(box.Id, offset, done, moved, trees);
        }
    }

    private static void KeepSide(LevelNode start, LevelNode root, LevelNode[] formers, List<int> parents)
    {
        var side = start.X + (start.Width / 2) >= root.X + (root.Width / 2) ? 1 : -1;
        for (var i = 1; i < formers.Length; i++)
        {
            if (parents[i] == 0)
            {
                formers[i] = formers[i] with { X = formers[0].X + (side * (formers[0].Width + formers[i].Width)) };
            }
        }
    }

    private void ShiftBranches(string id, DiagramPoint offset, HashSet<string> done, List<string> moved, TreeIndex trees)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal) { id };
        var open = new Queue<string>();
        open.Enqueue(id);
        while (open.TryDequeue(out var current))
        {
            foreach (var child in trees.ChildrenOf(current))
            {
                if ((trees.IsInClosedBranch(child) || String.Equals(trees.ParentOf(child), current, StringComparison.Ordinal)) &&
                    (elements.GetValueOrDefault(child) is DiagramBox box) && !TreeEdits.IsHeld(box, index, trees, find) && reached.Add(child))
                {
                    open.Enqueue(child);
                    Shift(child, offset, done, moved);
                }
            }
        }
    }

    private void CarryBranches(string own, DiagramPoint offset, HashSet<string> done, List<string> moved, TreeIndex trees)
    {
        var next = 0;
        while (next < moved.Count)
        {
            var id = moved[next++];
            if (!String.Equals(id, own, StringComparison.Ordinal) && IsBranchBase(id, trees))
            {
                carriers.Add(id);
                ShiftBranches(id, offset, done, moved, trees);
            }
        }
    }

    private bool IsBranchBase(string id, TreeIndex trees) =>
        trees.HasChildren(id) && (elements.GetValueOrDefault(id) is DiagramBox box) && ((trees.ParentOf(id) is null) || TreeEdits.IsHeld(box, index, trees, find)) && (TreeEdits.ArrangementOf(id, index, trees, find) is not null);

    private DiagramRect PlaceOf(DiagramBox box)
    {
        if (places.TryGetValue(box.Id, out var place))
        {
            return place;
        }

        return index.ShownBounds(!arranged && (source.Find(box.Id) is DiagramBox before) && KeepsCorner(before.Bounds, box.Bounds) ? before : box);
    }

    private DiagramRect TakePlace(DiagramBox box)
    {
        var place = PlaceOf(box);
        places.Remove(box.Id);
        return place;
    }

    private static bool KeepsCorner(DiagramRect before, DiagramRect after) =>
        (Near(before.X, after.X) || Near(before.Right, after.Right)) && (Near(before.Y, after.Y) || Near(before.Bottom, after.Bottom));

    private void UpdateHidden()
    {
        var before = shownTrees ?? source.TreesOf(index);
        var after = Trees();
        if (ReferenceEquals(before, after))
        {
            return;
        }

        shownTrees = after;
        if (before.SameShown(after))
        {
            return;
        }

        NodesChanged();
        foreach (var node in nodes.Items)
        {
            if ((before.IsHidden(node.Id) != after.IsHidden(node.Id)) || !String.Equals(before.FoldOf(node.Id), after.FoldOf(node.Id), StringComparison.Ordinal))
            {
                dirty.Add((node.Id, node.Bounds));
            }
        }
    }

    private bool CrossesDirty(DiagramLink link, LinkLanes lanes, bool skipsShown)
    {
        if (lanes.Find(link.Id) is not LinkLane lane)
        {
            return CrossesDirty(link, 0d, skipsShown);
        }

        var (start, end) = ShownEnds(link);
        var side = Math.Max(LongestSideOf((DiagramBox)elements[start.ElementId]), LongestSideOf((DiagramBox)elements[end.ElementId]));
        return CrossesDirty(link, lane.Set.SpreadWithin(side) * 2, skipsShown) && CrossesDirty(link, CourseOf(link).Spread * 2, skipsShown);
    }

    private bool CrossesDirty(DiagramLink link, double spread, bool skipsShown)
    {
        if (dirty.Count == 0)
        {
            return false;
        }

        var margin = (index.FindLinkType(link.Type)?.ObstacleMargin ?? LinkRouting.DefaultObstacleMargin) + spread + 1;
        if ((dirtyBounds is not { } bounds) || !OverlapsRoute(link.Route, new DiagramRect(bounds.X - margin, bounds.Y - margin, bounds.Width + (margin * 2), bounds.Height + (margin * 2))))
        {
            return false;
        }

        var (trees, former) = (Trees(), source.TreesOf(index));
        var folds = trees.HasHolders || former.HasHolders;
        var fold = trees.FoldOf(link.Id);
        foreach (var (id, rect) in dirty)
        {
            if ((!folds || IsBeside(id)) && !(skipsShown && Shows(id)) && OrthogonalRouter.Crosses(link.Route, new DiagramRect(rect.X - margin, rect.Y - margin, rect.Width + (margin * 2), rect.Height + (margin * 2))))
            {
                return true;
            }
        }

        return false;

        bool Shows(string id) => !trees.IsInClosedBranch(id) && (former.IsInClosedBranch(id) || !String.Equals(former.FoldOf(id), fold, StringComparison.Ordinal));

        bool IsBeside(string id) =>
            (elements.ContainsKey(id) && String.Equals(trees.FoldOf(id), fold, StringComparison.Ordinal)) || (source.Contains(id) && String.Equals(former.FoldOf(id), fold, StringComparison.Ordinal));
    }

    private HashSet<string> ResizeGroups()
    {
        if (touched.Count == 0)
        {
            return [];
        }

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

                var content = ContentOf(BoxesOf(children, id));
                DiagramRect bounds;
                if (type?.Sizing == DiagramSizing.Content)
                {
                    bounds = content is { } inner ? Expand(inner, padding) : group.Bounds with { Width = type.Size.Width, Height = type.Size.Height };
                }
                else
                {
                    var own = grown.GetValueOrDefault(id, group.Bounds);
                    var needed = content is { } inner ? Expand(inner, padding) : own;
                    bounds = Contains(own, needed) ? own : Union(own, needed);
                    grown.TryAdd(id, own);
                }

                if (FitGroup(group, bounds))
                {
                    resized.Add(id);
                }
            }
        }

        rerouted.UnionWith(resized);
        resized.UnionWith(carriers);
        return resized;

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

    private void ResizeOverlays()
    {
        if (groups.Count == 0)
        {
            return;
        }

        var trees = Trees();
        var former = shownTrees ?? source.TreesOf(index);
        var overlays = groups.Items.Where(x => (x.Kind == DiagramGroupKind.Overlay) && (touched.Contains(x.Id) || x.MemberIds.Any(Moves))).ToArray();
        foreach (var group in overlays)
        {
            if ((OverlayBounds(group, trees, find) is { } bounds) && FitGroup(group, bounds))
            {
                rerouted.Add(group.Id);
            }
        }

        bool Moves(string id)
        {
            var holder = trees.HolderOf(id);
            var shown = holder ?? id;
            return touched.Contains(shown) || rerouted.Contains(shown) || !String.Equals(holder, former.HolderOf(id), StringComparison.Ordinal);
        }
    }

    public static DiagramRect? OverlayBounds(DiagramGroup group, TreeIndex trees, Func<string, DiagramElement?> find)
    {
        var members = group.MemberIds.Select(x => find(trees.HolderOf(x) ?? x)).OfType<DiagramBox>().Select(trees.Schema.ShownBounds).ToList();
        var padding = (trees.Schema.FindBoxType(group) as DiagramGroupType)?.Padding ?? DefaultPadding;
        return members.Count > 0 ? Expand(Union(members), padding) : null;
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
        var formers = new LevelNode[boxes.Count];
        var settled = new bool[boxes.Count];
        var horizontal = arrangement.Direction == DiagramStackDirection.Horizontal;
        var (resized, least) = arrangement.Alignment == DiagramStackAlignment.Stretch ? (new bool[boxes.Count], new double[boxes.Count]) : (null, null);
        for (var i = 0; i < boxes.Count; i++)
        {
            var box = boxes[i];
            var place = TakePlace(box);
            entries[i] = LevelNode.Of(index.ShownBounds(box));
            formers[i] = LevelNode.Of(place);
            var before = (source.Find(box.Id) is DiagramBox other) && String.Equals(other.ParentId, group.Id, StringComparison.Ordinal) ? other : null;
            settled[i] = !arranged && (before is not null) && IsSettled(before, place, group);
            if ((resized is null) || (least is null))
            {
                continue;
            }

            least[i] = LeastAcross(box, horizontal, BoxesOf(allChildren ??= ChildrenMap(), box.Id));
            if (ContentSizeOf(box) is { } size)
            {
                least[i] = Math.Max(least[i], horizontal ? size.Height : size.Width);
                entries[i] = entries[i] with { Width = size.Width, Height = size.Height };
                continue;
            }

            var across = horizontal ? box.Bounds.Height : box.Bounds.Width;
            var content = index.FindBoxType(box) is DiagramGroupType { Sizing: DiagramSizing.Content };
            if (content)
            {
                across = least[i];
                entries[i] = horizontal ? entries[i] with { Height = across } : entries[i] with { Width = across };
            }

            if ((before is not null) && !restored && !(horizontal && index.IsFolded(box)))
            {
                var formerAcross = horizontal ? before.Bounds.Height : before.Bounds.Width;
                resized[i] = !Near(across, formerAcross) && (!content || Near(formerAcross, LeastAcross(before, horizontal, source.TryGetChildren(box.Id, out var children) ? children : [])));
            }
        }

        var level = new LayoutLevel(entries, [], 0) { Places = formers, Settled = settled.Contains(true) ? settled : null };
        var placement = StackLayouter.Arrange(level, arrangement, resized, least);
        var left = group.Bounds.X + padding.Left;
        var top = group.Bounds.Y + padding.Top;
        for (var i = 0; i < boxes.Count; i++)
        {
            var box = boxes[i];
            var offset = new DiagramPoint(left + placement.Positions[i].X - box.Bounds.X, top + placement.Positions[i].Y - box.Bounds.Y);
            if (!Near(offset, default))
            {
                var done = new HashSet<string>(StringComparer.Ordinal);
                var moved = new List<string>();
                Shift(box.Id, offset, done, moved);
                if (index.HasTreeLinks && Trees().HasTrees)
                {
                    CarryBranches(group.Id, offset, done, moved, Trees());
                }
            }

            if (placement.Sizes is not { } sizes)
            {
                continue;
            }

            var height = index.IsFolded(box) ? box.Bounds.Height : sizes[i].Height;
            if (!Near(sizes[i].Width, box.Bounds.Width) || !Near(height, box.Bounds.Height))
            {
                var current = (DiagramBox)elements[box.Id];
                Reshape(current, current.Bounds with { Width = sizes[i].Width, Height = height });
            }
        }
    }

    private void Reshape(DiagramBox box, DiagramRect bounds)
    {
        var reshaped = box with { Bounds = bounds };
        grown.Remove(box.Id);
        Put(reshaped);
        PortsChanged(box, reshaped);
        Changes.MarkUpdated(box.Id, BoxParts(box, reshaped));
        touched.Add(box.Id);
        rerouted.Add(box.Id);
        if (box is DiagramNode)
        {
            dirty.Add((box.Id, box.Bounds));
            dirty.Add((box.Id, bounds));
        }
    }

    private DiagramSize? ContentSizeOf(DiagramBox box) => box is DiagramNode node ? Contents?.Find(node) : null;

    private static bool IsFitted(DiagramNode node, DiagramSize content) => Near(node.Bounds.Width, content.Width) && Near(node.Bounds.Height, content.Height);

    private static DiagramRect Around(DiagramRect bounds, DiagramSize size) =>
        new(bounds.X + ((bounds.Width - size.Width) / 2), bounds.Y + ((bounds.Height - size.Height) / 2), size.Width, size.Height);

    private void FitContents()
    {
        foreach (var id in touched.ToArray())
        {
            if ((elements.GetValueOrDefault(id) is DiagramNode node) && (ContentSizeOf(node) is { } content) && !IsFitted(node, content) && !IsStretched(node))
            {
                Reshape(node, Around(node.Bounds, content));
            }
        }
    }

    private bool IsStretched(DiagramNode node) =>
        (node.Attachment is null) && (node.ParentId is { } parentId) && (elements.GetValueOrDefault(parentId) is DiagramGroup { Kind: DiagramGroupKind.Tree } parent) &&
        (index.FindBoxType(parent) is DiagramGroupType { Arrangement.Alignment: DiagramStackAlignment.Stretch });

    private bool IsSettled(DiagramBox before, DiagramRect place, DiagramGroup group)
    {
        var former = index.ShownBounds(before);
        return Near(place, former) || ((source.Find(group.Id) is DiagramBox parent) && Near(place, former.Offset(OffsetOf(parent, group))));
    }

    private static DiagramPoint OffsetOf(DiagramBox before, DiagramBox after) => new(after.Bounds.X - before.Bounds.X, after.Bounds.Y - before.Bounds.Y);

    private IEnumerable<DiagramBox> BoxesOf(Dictionary<string, List<string>> children, string id) =>
        children.TryGetValue(id, out var ids) ? ids.Select(x => (DiagramBox)elements[x]) : [];

    private double LeastAcross(DiagramBox box, bool horizontal, IEnumerable<DiagramBox> children)
    {
        if (horizontal && index.IsFolded(box))
        {
            return index.ShownBounds(box).Height;
        }

        var type = index.FindBoxType(box);
        var least = type?.MinSize is { } minimum ? (horizontal ? minimum.Height : minimum.Width) : 0;
        if (ContentOf(children) is { } content)
        {
            var padding = (type as DiagramGroupType)?.Padding ?? DefaultPadding;
            least = Math.Max(least, horizontal ? content.Bottom + padding.Bottom - box.Bounds.Y : content.Right + padding.Right - box.Bounds.X);
        }
        else if (type is DiagramGroupType { Sizing: DiagramSizing.Content })
        {
            least = Math.Max(least, horizontal ? type.Size.Height : type.Size.Width);
        }

        return least;
    }

    private void Shift(string id, DiagramPoint offset, HashSet<string> done, List<string> moved)
    {
        var children = allChildren ??= ChildrenMap();
        var stack = new Stack<string>();
        stack.Push(id);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if ((elements.GetValueOrDefault(current) is not DiagramBox box) || !done.Add(current))
            {
                continue;
            }

            var shifted = box with { Bounds = box.Bounds.Offset(offset) };
            Put(shifted);
            moved.Add(current);
            if (places.TryGetValue(current, out var place))
            {
                places[current] = place.Offset(offset);
            }

            if (grown.TryGetValue(current, out var own))
            {
                grown[current] = own.Offset(offset);
            }

            Changes.MarkUpdated(current, DiagramChangeParts.Position);
            touched.Add(current);
            rerouted.Add(current);
            if (box is DiagramNode)
            {
                dirty.Add((box.Id, box.Bounds));
                dirty.Add((box.Id, shifted.Bounds));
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
        if ((touched.Count == 0) && (rerouted.Count == 0))
        {
            return;
        }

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
            dirty.Add((node.Id, before.Bounds));
            dirty.Add((node.Id, node.Bounds));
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

        places.TryAdd(group.Id, PlaceOf(group));
        var resized = group with { Bounds = inside };
        Put(resized);
        PortsChanged(group, resized);
        Changes.MarkUpdated(group.Id, BoxParts(group, resized));
        return true;
    }

    public void Reorder(IEnumerable<string> ids, OrderMove move)
    {
        var targets = ids.ToHashSet(StringComparer.Ordinal);
        Changes.Targets.UnionWith(targets);
        Shift(nodes, targets, move, static _ => string.Empty);
        Shift(links, targets, move, static _ => string.Empty);
        foreach (var link in targets.Select(elements.GetValueOrDefault).OfType<DiagramLink>())
        {
            LaneChanged(link.Id);
            if (IsTreeLink(link))
            {
                TreesChanged(link.Source.ElementId, link.Target.ElementId);
            }
        }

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
                BoxesChanged();
                if ((sharedAbove is { } shared) && shared.Above.Contains(group.Id) && !String.Equals(((DiagramGroup)old).ParentId, group.ParentId, StringComparison.Ordinal))
                {
                    sharedAbove = null;
                }

                break;
            case DiagramLink link:
                var former = (DiagramLink)old;
                links.Set(former, link);
                RouteChanged(former, link);
                if (!ReferenceEquals(former.OpenRoute, link.OpenRoute))
                {
                    Changes.OpenRoutes.Add(link.Id);
                }

                manualLinks += (link.IsManual ? 1 : 0) - (former.IsManual ? 1 : 0);
                if (ChangesLane(former, link))
                {
                    LaneChanged(link.Id);
                }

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
            Edit(1).Add(element);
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

        public ReadOnlySpan<T> AsSpan() => items is null ? source.AsSpan() : CollectionsMarshal.AsSpan(items);

        public ImmutableArray<T> ToImmutable() => items is null ? source : [.. items];

        private List<T> Edit(int more = 0)
        {
            if (items is null)
            {
                items = new List<T>(source.Length + more);
                items.AddRange(source.AsSpan());
            }

            return items;
        }
    }
}

internal sealed record PendingRoute(string LinkId, DiagramRouteRequest Request, Task<DiagramRouteResult> Task, CancellationTokenSource Cancellation);
