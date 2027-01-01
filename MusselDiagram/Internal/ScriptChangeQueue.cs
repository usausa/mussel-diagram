namespace MusselDiagram.Internal;

internal sealed class ScriptChangeQueue
{
    private readonly List<string> order = [];

    private readonly HashSet<string> listed = new(StringComparer.Ordinal);

    private readonly HashSet<string> measured = new(StringComparer.Ordinal);

    private readonly HashSet<string> removed = new(StringComparer.Ordinal);

    public bool IsEmpty => (order.Count == 0) && (measured.Count == 0) && (removed.Count == 0);

    public void Add(DiagramChangedEventArgs change, TreeIndex before, TreeIndex after)
    {
        foreach (var id in change.Deleted)
        {
            removed.Add(id);
            measured.Remove(id);
            if (listed.Remove(id))
            {
                order.Remove(id);
            }
        }

        foreach (var id in change.Added)
        {
            if (!listed.Add(id))
            {
                order.Remove(id);
            }

            order.Add(id);
        }

        foreach (var id in change.Updated)
        {
            if (IsOnlyMeasured(change, id))
            {
                measured.Add(id);
            }
            else if (!IsOnlyRouted(change, id) && listed.Add(id))
            {
                order.Add(id);
            }
        }

        foreach (var id in change.After.LanesOf(after.Schema).ChangedFrom(change.Before.LanesOf(after.Schema)).Concat(after.ReframedFrom(before)).Concat(HoldersOfHidden(change, after)))
        {
            if (change.After.Contains(id) && listed.Add(id))
            {
                order.Add(id);
            }
        }

        if ((after.Hidden.Count > 0) && !before.SharesTrees(after) && after.Schema.Schema.NodeTypes.Any(static x => x.Attachable))
        {
            foreach (var node in change.After.Nodes)
            {
                if ((ScriptTables.HidesBranch(node, before) != ScriptTables.HidesBranch(node, after)) && listed.Add(node.Id))
                {
                    order.Add(node.Id);
                }
            }
        }
    }

    public void Clear()
    {
        order.Clear();
        listed.Clear();
        measured.Clear();
        removed.Clear();
    }

    public ScriptChanges Take(long version, DiagramSnapshot snapshot, TreeIndex trees, DiagramTemplateSet? templates, DiagramGroup? root = null)
    {
        var changes = ScriptTables.Changes(version, snapshot, order, listed, measured.Where(x => !listed.Contains(x)), removed, trees, templates, root);
        Clear();
        return changes;
    }

    private static IEnumerable<string> HoldersOfHidden(DiagramChangedEventArgs change, TreeIndex trees) =>
        trees.Hidden.Count == 0 ? [] : change.Updated.Where(trees.IsHidden).SelectMany(x => HoldersOf(change.Before.Find(x), change.After.Find(x), id => (change.After.Find(id) is DiagramBox box) && !trees.Schema.IsFolded(box)));

    private static IEnumerable<string> HoldersOf(DiagramElement? before, DiagramElement? after, Func<string, bool> isOpen) => (before, after) switch
    {
        (DiagramBox from, DiagramBox to) when !String.Equals(from.ParentId, to.ParentId, StringComparison.Ordinal) => new[] { from.ParentId, to.ParentId }.OfType<string>(),
        (DiagramBox from, DiagramBox { ParentId: { } parentId } to) when (from.Bounds != to.Bounds) && isOpen(parentId) => [parentId],
        (DiagramLink from, DiagramLink to) when (from.Source != to.Source) || (from.Target != to.Target) => [from.Source.ElementId, from.Target.ElementId, to.Source.ElementId, to.Target.ElementId],
        _ => []
    };

    private static bool IsOnlyMeasured(DiagramChangedEventArgs change, string id) =>
        change.IsFit && (change.GetChanges(id) == DiagramChangeParts.Label);

    private static bool IsOnlyRouted(DiagramChangedEventArgs change, string id) =>
        (change.GetChanges(id) == DiagramChangeParts.Route) && SnapshotContent.Same(change.Before.Find(id)!, change.After.Find(id)!, true);
}
