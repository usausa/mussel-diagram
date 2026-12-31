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

        foreach (var id in change.After.LanesOf(after.Schema).ChangedFrom(change.Before.LanesOf(after.Schema)).Concat(after.ReframedFrom(before)))
        {
            if (change.After.Contains(id) && listed.Add(id))
            {
                order.Add(id);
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
        var changes = ScriptTables.Changes(version, snapshot, order, measured.Where(x => !listed.Contains(x)), removed, trees, templates, root);
        Clear();
        return changes;
    }

    private static bool IsOnlyMeasured(DiagramChangedEventArgs change, string id) =>
        change.IsFit && (change.GetChanges(id) == DiagramChangeParts.Label);

    private static bool IsOnlyRouted(DiagramChangedEventArgs change, string id) =>
        (change.GetChanges(id) == DiagramChangeParts.Route) && SnapshotContent.Same(change.Before.Find(id)!, change.After.Find(id)!, true);
}
