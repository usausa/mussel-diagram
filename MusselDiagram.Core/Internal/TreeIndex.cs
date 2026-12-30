namespace MusselDiagram.Internal;

internal sealed class TreeIndex
{
    private static readonly List<string> NoChildren = [];

    private readonly Dictionary<string, List<string>> children = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramLink> parents = new(StringComparer.Ordinal);

    private readonly HashSet<string> hidden = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> holders = new(StringComparer.Ordinal);

    private readonly Dictionary<string, (string? Source, string? Target)> groupEnds = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);

    private readonly HashSet<string> conflicts = new(StringComparer.Ordinal);

    private TreeIndex(SchemaIndex index)
    {
        Schema = index;
    }

    public SchemaIndex Schema { get; }

    public bool HasTrees => parents.Count > 0;

    public bool HasCollapsed { get; private set; }

    public bool HasHolders => holders.Count > 0;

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

        foreach (var box in collapsed)
        {
            if (index.IsFolded(box))
            {
                trees.HideContent(box.Id, groupChildren);
            }
        }

        trees.HideLinks(all);
        trees.FindGroupEnds(all, find);
        return trees;
    }

    public bool IsTreeLink(DiagramLink link) => (Schema.FindLinkType(link.Type) is { Tree: true }) && !conflicts.Contains(link.Id);

    public IReadOnlyList<string> ChildrenOf(string id) => children.GetValueOrDefault(id, NoChildren);

    public bool HasChildren(string id) => children.ContainsKey(id);

    public string? ParentLinkOf(string id) => parents.GetValueOrDefault(id)?.Id;

    public string? ParentOf(string id) => parents.GetValueOrDefault(id)?.Source.ElementId;

    public bool IsHidden(string id) => hidden.Contains(id);

    public bool IsInClosedBranch(string id) => hidden.Contains(id) && !holders.ContainsKey(id);

    public string? HolderOf(string id) => holders.GetValueOrDefault(id);

    public (string? Source, string? Target) HoldersOf(DiagramLink link) =>
        (holders.Count == 0) || hidden.Contains(link.Id) ? (null, null) : (HolderOf(link.Source.ElementId), HolderOf(link.Target.ElementId));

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

    public int HiddenCount(string id) => counts.GetValueOrDefault(id);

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
        hidden.SetEquals(other.hidden) && (holders.Count == other.holders.Count) && (groupEnds.Count == other.groupEnds.Count) &&
        holders.All(x => String.Equals(other.HolderOf(x.Key), x.Value, StringComparison.Ordinal)) &&
        groupEnds.All(x => other.groupEnds.TryGetValue(x.Key, out var ends) && (ends == x.Value));

    public bool SameConflicts(TreeIndex other) => conflicts.SetEquals(other.conflicts);

    private static bool IsTreeBox(DiagramElement? element) => element is DiagramBox and not DiagramNode { Attachment: not null } and not DiagramGroup { Kind: DiagramGroupKind.Overlay };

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

    private void HideContent(string id, Func<string, IEnumerable<string>> groupChildren)
    {
        if (hidden.Contains(id))
        {
            return;
        }

        var reached = new HashSet<string>(StringComparer.Ordinal) { id };
        var stack = new Stack<string>();
        stack.Push(id);
        while (stack.Count > 0)
        {
            foreach (var child in groupChildren(stack.Pop()))
            {
                if (!reached.Add(child))
                {
                    continue;
                }

                if (!IsInClosedBranch(child))
                {
                    hidden.Add(child);
                    holders[child] = id;
                }

                stack.Push(child);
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
            if (IsInClosedBranch(source) || IsInClosedBranch(target) ||
                ((holders.ContainsKey(source) || holders.ContainsKey(target)) && String.Equals(HolderOf(source) ?? source, HolderOf(target) ?? target, StringComparison.Ordinal)))
            {
                hidden.Add(link.Id);
            }
        }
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
