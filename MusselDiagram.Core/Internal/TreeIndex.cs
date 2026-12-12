namespace MusselDiagram.Internal;

internal sealed class TreeIndex
{
    private static readonly List<string> NoChildren = [];

    private readonly Dictionary<string, List<string>> children = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramLink> parents = new(StringComparer.Ordinal);

    private readonly HashSet<string> hidden = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);

    private TreeIndex(SchemaIndex index)
    {
        Schema = index;
    }

    public SchemaIndex Schema { get; }

    public bool HasTrees => parents.Count > 0;

    public IReadOnlyCollection<string> Hidden => hidden;

    public static TreeIndex For(DiagramSnapshot snapshot, SchemaIndex index) =>
        Create(index, snapshot.Links, snapshot.Nodes.Cast<DiagramBox>().Concat(snapshot.Groups), snapshot.Find, id => snapshot.TryGetChildren(id, out var list) ? list.Select(static x => x.Id) : []);

    public static TreeIndex Create(SchemaIndex index, IEnumerable<DiagramLink> links, IEnumerable<DiagramBox> boxes, Func<string, DiagramElement?> find, Func<string, IEnumerable<string>> groupChildren)
    {
        var trees = new TreeIndex(index);
        if (!index.HasTreeLinks)
        {
            return trees;
        }

        var all = links as IReadOnlyCollection<DiagramLink> ?? [.. links];
        foreach (var link in all)
        {
            if ((index.FindLinkType(link.Type) is not { Tree: true }) || String.Equals(link.Source.ElementId, link.Target.ElementId, StringComparison.Ordinal) ||
                !IsTreeBox(find(link.Source.ElementId)) || !IsTreeBox(find(link.Target.ElementId)))
            {
                continue;
            }

            if (!trees.children.TryGetValue(link.Source.ElementId, out var list))
            {
                list = [];
                trees.children[link.Source.ElementId] = list;
            }

            if (!list.Contains(link.Target.ElementId, StringComparer.Ordinal))
            {
                list.Add(link.Target.ElementId);
            }

            trees.parents.TryAdd(link.Target.ElementId, link);
        }

        if (trees.parents.Count == 0)
        {
            return trees;
        }

        var stack = new Stack<string>();
        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (var box in boxes)
        {
            if (!box.Collapsed || !trees.children.ContainsKey(box.Id))
            {
                continue;
            }

            reached.Clear();
            reached.Add(box.Id);
            var count = 0;
            stack.Push(box.Id);
            while (stack.Count > 0)
            {
                foreach (var child in trees.ChildrenOf(stack.Pop()))
                {
                    if (!reached.Add(child))
                    {
                        continue;
                    }

                    count++;
                    trees.Hide(child, groupChildren);
                    stack.Push(child);
                }
            }

            trees.counts[box.Id] = count;
        }

        if (trees.hidden.Count > 0)
        {
            foreach (var link in all)
            {
                if (trees.hidden.Contains(link.Source.ElementId) || trees.hidden.Contains(link.Target.ElementId))
                {
                    trees.hidden.Add(link.Id);
                }
            }
        }

        return trees;
    }

    public IReadOnlyList<string> ChildrenOf(string id) => children.GetValueOrDefault(id, NoChildren);

    public bool HasChildren(string id) => children.ContainsKey(id);

    public string? ParentLinkOf(string id) => parents.GetValueOrDefault(id)?.Id;

    public string? ParentOf(string id) => parents.GetValueOrDefault(id)?.Source.ElementId;

    public bool IsHidden(string id) => hidden.Contains(id);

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

    public bool SameHidden(TreeIndex other) => hidden.SetEquals(other.hidden);

    private static bool IsTreeBox(DiagramElement? element) => element is DiagramBox and not DiagramNode { Attachment: not null } and not DiagramGroup { Kind: DiagramGroupKind.Overlay };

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
