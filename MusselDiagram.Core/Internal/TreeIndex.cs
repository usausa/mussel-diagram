namespace MusselDiagram.Internal;

internal sealed class TreeIndex
{
    private static readonly List<string> NoChildren = [];

    private readonly Dictionary<string, List<string>> children;

    private readonly Dictionary<string, DiagramLink> parents;

    private readonly HashSet<string> hidden;

    private readonly Dictionary<string, string> folds;

    private readonly Dictionary<string, (string? Source, string? Target)> groupEnds;

    private readonly Dictionary<string, int> counts;

    private readonly HashSet<string> conflicts;

    private readonly HashSet<string>? leftOut;

    private readonly string? scene;

    private readonly DiagramSnapshot? shown;

    private readonly Dictionary<string, DiagramGroup>? frames;

    private TreeIndex(SchemaIndex index)
    {
        Schema = index;
        children = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        parents = new Dictionary<string, DiagramLink>(StringComparer.Ordinal);
        hidden = new HashSet<string>(StringComparer.Ordinal);
        folds = new Dictionary<string, string>(StringComparer.Ordinal);
        groupEnds = new Dictionary<string, (string? Source, string? Target)>(StringComparer.Ordinal);
        counts = new Dictionary<string, int>(StringComparer.Ordinal);
        conflicts = new HashSet<string>(StringComparer.Ordinal);
    }

    private TreeIndex(TreeIndex origin, HashSet<string> leftOut, string? scene, DiagramSnapshot snapshot)
    {
        Schema = origin.Schema;
        HasCollapsed = origin.HasCollapsed;
        children = origin.children;
        parents = origin.parents;
        folds = origin.folds;
        hidden = new HashSet<string>(origin.hidden, StringComparer.Ordinal);
        if (scene is not null)
        {
            hidden.RemoveWhere(x => String.Equals(FoldOf(x), scene, StringComparison.Ordinal));
        }

        hidden.UnionWith(leftOut);
        groupEnds = origin.groupEnds;
        counts = origin.counts;
        conflicts = origin.conflicts;
        this.leftOut = leftOut;
        this.scene = scene;
        if (scene is not null)
        {
            shown = snapshot;
            frames = FramesOf(snapshot);
        }
    }

    public SchemaIndex Schema { get; }

    public bool HasTrees => parents.Count > 0;

    public bool HasCollapsed { get; private set; }

    public bool HasHolders => folds.Count > 0;

    public bool LeavesOut => leftOut is not null;

    public bool PartsBranches => HasHolders || LeavesOut;

    public IReadOnlyCollection<string> Hidden => hidden;

    public IReadOnlyCollection<string> Children => parents.Keys;

    public static TreeIndex For(DiagramSnapshot snapshot, SchemaIndex index) =>
        Create(index, snapshot.Links, snapshot.Nodes.Cast<DiagramBox>().Concat(snapshot.Groups), snapshot.Find, id => snapshot.TryGetChildren(id, out var list) ? list.Select(static x => x.Id) : []);

    public static TreeIndex Create(SchemaIndex index, IEnumerable<DiagramLink> links, IEnumerable<DiagramBox> boxes, Func<string, DiagramElement?> find, Func<string, IEnumerable<string>> groupChildren)
    {
        var trees = new TreeIndex(index);
        if (!index.NeedsTrees)
        {
            return trees;
        }

        var all = links as IReadOnlyCollection<DiagramLink> ?? [.. links];
        trees.Connect(all, find);
        DiagramBox[] collapsed = [.. boxes.Where(static x => x.Collapsed)];
        trees.HasCollapsed = collapsed.Length > 0;
        foreach (var box in collapsed)
        {
            trees.HideBranches(box.Id, groupChildren);
        }

        var folded = collapsed.Where(index.IsFolded).Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in folded)
        {
            trees.HideContent(id, folded, groupChildren);
        }

        trees.HideLinks(all);
        trees.FindGroupEnds(all, find);
        return trees;
    }

    public TreeIndex Without(HashSet<string> elements, DiagramGroup? root, DiagramSnapshot snapshot)
    {
        var inner = root is null ? null : Schema.IsFolded(root) ? root.Id : FoldOf(root.Id);
        return (elements.Count == 0) && (inner is null) ? this : new TreeIndex(this, elements, inner, snapshot);
    }

    public bool IsTreeLink(DiagramLink link) => (Schema.FindLinkType(link.Type) is { Tree: true }) && !conflicts.Contains(link.Id);

    public IReadOnlyList<string> ChildrenOf(string id) => children.GetValueOrDefault(id, NoChildren);

    public bool HasChildren(string id) => children.ContainsKey(id);

    public string? ParentLinkOf(string id) => parents.GetValueOrDefault(id)?.Id;

    public string? ParentOf(string id) => parents.GetValueOrDefault(id)?.Source.ElementId;

    public bool IsHidden(string id) => hidden.Contains(id);

    public bool IsLeftOut(string id) => (leftOut is not null) && leftOut.Contains(id);

    public bool IsInClosedBranch(string id) => hidden.Contains(id) && !folds.ContainsKey(id);

    public string? FoldOf(string id) => folds.GetValueOrDefault(id);

    public string? FoldOf(DiagramLink link) => folds.Count == 0 ? null : PlaceOf(link).Fold;

    public string? HolderOf(string id)
    {
        string? holder = null;
        var fold = FoldOf(id);
        for (; (fold is not null) && !String.Equals(fold, scene, StringComparison.Ordinal); fold = FoldOf(fold))
        {
            holder = fold;
        }

        return String.Equals(fold, scene, StringComparison.Ordinal) ? holder : null;
    }

    public (string? Source, string? Target) HoldersOf(DiagramLink link)
    {
        if ((folds.Count == 0) || IsInClosedBranch(link.Id))
        {
            return (null, null);
        }

        var (_, source, target) = PlaceOf(link);
        return (source, target);
    }

    public DiagramBox Framed(DiagramBox box) => (frames is not null) && frames.TryGetValue(box.Id, out var framed) ? framed : box;

    public DiagramRect ShownBounds(DiagramBox box) => Schema.ShownBounds(Framed(box));

    public (string? Source, string? Target) GroupEndsOf(DiagramLink link) => groupEnds.GetValueOrDefault(link.Id);

    public (DiagramLinkEnd Source, DiagramLinkEnd Target) ShownEnds(DiagramLink link)
    {
        var (source, target) = GroupEndsOf(link);
        var (from, to) = VisibleEnds(link);
        return (source is null ? from : new DiagramLinkEnd(source), target is null ? to : new DiagramLinkEnd(target));
    }

    public (DiagramLinkEnd Source, DiagramLinkEnd Target) VisibleEnds(DiagramLink link)
    {
        var (source, target) = HoldersOf(link);
        return (source is null ? link.Source : new DiagramLinkEnd(source), target is null ? link.Target : new DiagramLinkEnd(target));
    }

    public int HiddenCount(string id)
    {
        if (counts.TryGetValue(id, out var count) || (shown is null))
        {
            return count;
        }

        var reached = new HashSet<string>(StringComparer.Ordinal) { id };
        shown.AddDescendants(id, reached);
        reached.UnionWith(DescendantsOf(id));
        return reached.Count - 1;
    }

    public string RootOf(string id)
    {
        var current = id;
        var seen = new HashSet<string>(StringComparer.Ordinal) { id };
        while ((ParentOf(current) is { } parent) && seen.Add(parent))
        {
            current = parent;
        }

        return current;
    }

    public bool HasHiddenAncestor(string id)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { id };
        for (var parent = ParentOf(id); (parent is not null) && seen.Add(parent); parent = ParentOf(parent))
        {
            if (hidden.Contains(parent))
            {
                return true;
            }
        }

        return false;
    }

    public List<string> DescendantsOf(string id)
    {
        var result = new List<string>();
        var reached = new HashSet<string>(StringComparer.Ordinal) { id };
        var queue = new Queue<string>();
        queue.Enqueue(id);
        while (queue.Count > 0)
        {
            foreach (var child in ChildrenOf(queue.Dequeue()))
            {
                if (reached.Add(child))
                {
                    result.Add(child);
                    queue.Enqueue(child);
                }
            }
        }

        return result;
    }

    public IEnumerable<string> ChangedFrom(TreeIndex former)
    {
        foreach (var id in former.parents.Keys.Union(parents.Keys, StringComparer.Ordinal))
        {
            var parent = former.ParentOf(id);
            if (!String.Equals(ParentOf(id), parent, StringComparison.Ordinal))
            {
                yield return id;
                if (parent is not null)
                {
                    yield return parent;
                }
            }
            else if (Appears(id) && ((parent is null) || !Appears(parent)))
            {
                yield return id;
            }
        }

        bool Appears(string id) => IsInClosedBranch(id) != former.IsInClosedBranch(id);
    }

    public bool SameShown(TreeIndex other) =>
        hidden.SetEquals(other.hidden) && SameLeftOut(other) && (folds.Count == other.folds.Count) && (groupEnds.Count == other.groupEnds.Count) &&
        folds.All(x => String.Equals(other.FoldOf(x.Key), x.Value, StringComparison.Ordinal)) &&
        groupEnds.All(x => other.groupEnds.TryGetValue(x.Key, out var ends) && (ends == x.Value));

    private bool SameLeftOut(TreeIndex other) => leftOut is null ? other.leftOut is null : (other.leftOut is not null) && leftOut.SetEquals(other.leftOut);

    public IEnumerable<string> ReframedFrom(TreeIndex former) =>
        frames is null ? [] : frames.Values.Where(x => (former.frames?.GetValueOrDefault(x.Id) is not { } frame) || (frame.Bounds != x.Bounds)).Select(static x => x.Id);

    public bool SharesTrees(TreeIndex other) => ReferenceEquals(children, other.children) || ((children.Count == 0) && (other.children.Count == 0));

    public bool SameConflicts(TreeIndex other) => conflicts.SetEquals(other.conflicts);

    public static bool IsTreeBox(DiagramElement? element) => element is DiagramBox and not DiagramNode { Attachment: not null } and not DiagramGroup { Kind: DiagramGroupKind.Overlay };

    private void Connect(IEnumerable<DiagramLink> links, Func<string, DiagramElement?> find)
    {
        if (!Schema.HasTreeLinks)
        {
            return;
        }

        DiagramLink[] candidates =
        [
            .. links.Where(x => (Schema.FindLinkType(x.Type) is { Tree: true }) && !String.Equals(x.Source.ElementId, x.Target.ElementId, StringComparison.Ordinal) &&
                IsTreeBox(find(x.Source.ElementId)) && IsTreeBox(find(x.Target.ElementId)))
        ];
        var accepted = new TreeLinks(candidates, find);
        foreach (var link in candidates)
        {
            if (!accepted.Accept(link.Source.ElementId, link.Target.ElementId))
            {
                conflicts.Add(link.Id);
                continue;
            }

            if (!children.TryGetValue(link.Source.ElementId, out var list))
            {
                list = [];
                children[link.Source.ElementId] = list;
            }

            if (!list.Contains(link.Target.ElementId, StringComparer.Ordinal))
            {
                list.Add(link.Target.ElementId);
            }

            parents.TryAdd(link.Target.ElementId, link);
        }
    }

    private void HideBranches(string id, Func<string, IEnumerable<string>> groupChildren)
    {
        if (!HasChildren(id))
        {
            return;
        }

        var descendants = DescendantsOf(id);
        foreach (var descendant in descendants)
        {
            Hide(descendant, groupChildren);
        }

        counts[id] = descendants.Count;
    }

    private void HideContent(string id, HashSet<string> folded, Func<string, IEnumerable<string>> groupChildren)
    {
        if (hidden.Contains(id))
        {
            return;
        }

        var reached = new HashSet<string>(StringComparer.Ordinal) { id };
        var stack = new Stack<(string Id, string Fold)>();
        stack.Push((id, id));
        while (stack.TryPop(out var parent))
        {
            foreach (var child in groupChildren(parent.Id))
            {
                if (!reached.Add(child))
                {
                    continue;
                }

                if (hidden.Add(child))
                {
                    folds[child] = parent.Fold;
                }

                stack.Push((child, folded.Contains(child) ? child : parent.Fold));
            }
        }

        reached.UnionWith(DescendantsOf(id));
        counts[id] = reached.Count - 1;
    }

    private void HideLinks(IEnumerable<DiagramLink> links)
    {
        if (hidden.Count == 0)
        {
            return;
        }

        foreach (var link in links)
        {
            var (source, target) = (link.Source.ElementId, link.Target.ElementId);
            if (IsInClosedBranch(source) || IsInClosedBranch(target))
            {
                hidden.Add(link.Id);
            }
            else if (folds.ContainsKey(source) || folds.ContainsKey(target))
            {
                var (fold, from, to) = PlaceOf(link);
                if (((from is not null) || (to is not null)) && String.Equals(from ?? source, to ?? target, StringComparison.Ordinal))
                {
                    hidden.Add(link.Id);
                }
                else if (fold is not null)
                {
                    hidden.Add(link.Id);
                    folds[link.Id] = fold;
                }
            }
        }
    }

    private (string? Fold, string? Source, string? Target) PlaceOf(DiagramLink link)
    {
        string? from = null;
        var fold = FoldOf(link.Source.ElementId);
        while (true)
        {
            string? to = null;
            var other = FoldOf(link.Target.ElementId);
            while ((other is not null) && !String.Equals(other, fold, StringComparison.Ordinal))
            {
                to = other;
                other = FoldOf(other);
            }

            if (String.Equals(other, fold, StringComparison.Ordinal))
            {
                return (fold, from, to);
            }

            from = fold;
            fold = FoldOf(fold!);
        }
    }

    private Dictionary<string, DiagramGroup> FramesOf(DiagramSnapshot snapshot)
    {
        var result = new Dictionary<string, DiagramGroup>(StringComparer.Ordinal);
        foreach (var group in snapshot.Groups)
        {
            if ((group.Kind == DiagramGroupKind.Overlay) && !hidden.Contains(group.Id) && (SnapshotEditor.OverlayBounds(group, this, snapshot.Find) is { } bounds))
            {
                result[group.Id] = group with { Bounds = bounds };
            }
        }

        return result;
    }

    private void FindGroupEnds(IEnumerable<DiagramLink> links, Func<string, DiagramElement?> find)
    {
        if (!Schema.HasGroupEnds)
        {
            return;
        }

        foreach (var link in links)
        {
            if ((Schema.FindLinkType(link.Type) is { EndsAtGroup: true }) && (GroupEnds.Of(link, find) is var ends) && (ends != default))
            {
                groupEnds[link.Id] = ends;
            }
        }
    }

    private void Hide(string id, Func<string, IEnumerable<string>> groupChildren)
    {
        if (!hidden.Add(id))
        {
            return;
        }

        var stack = new Stack<string>();
        stack.Push(id);
        while (stack.Count > 0)
        {
            foreach (var child in groupChildren(stack.Pop()))
            {
                if (hidden.Add(child))
                {
                    stack.Push(child);
                }
            }
        }
    }
}
