namespace MusselDiagram.Internal;

internal static class Visibility
{
    public static HashSet<string> LeftOut(DiagramSnapshot snapshot, IEnumerable<string> hiddenIds, DiagramGroup? root)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in hiddenIds)
        {
            if (snapshot.Contains(id) && ids.Add(id))
            {
                snapshot.AddDescendants(id, ids);
            }
        }

        if (root is not null)
        {
            ids.UnionWith(Outside(snapshot, root));
        }

        if (ids.Count == 0)
        {
            return ids;
        }

        foreach (var link in snapshot.Links)
        {
            if (ids.Contains(link.Source.ElementId) || ids.Contains(link.Target.ElementId))
            {
                ids.Add(link.Id);
            }
        }

        foreach (var group in snapshot.Groups)
        {
            if ((group.Kind == DiagramGroupKind.Overlay) && group.MemberIds.All(ids.Contains))
            {
                ids.Add(group.Id);
            }
        }

        return ids;
    }

    private static HashSet<string> Outside(DiagramSnapshot snapshot, DiagramGroup root)
    {
        var inside = new HashSet<string>(StringComparer.Ordinal);
        snapshot.AddDescendants(root.Id, inside);
        inside.RemoveWhere(x => (snapshot.Find(x) is DiagramNode { Attachment: not null } node) && String.Equals(node.ParentId, root.Id, StringComparison.Ordinal));
        return
        [
            .. snapshot.Nodes.Select(static x => x.Id).Where(x => !inside.Contains(x)),
            .. snapshot.Groups.Where(x => x.Kind == DiagramGroupKind.Overlay ? !x.MemberIds.All(inside.Contains) : !inside.Contains(x.Id)).Select(static x => x.Id)
        ];
    }

    public static HashSet<string> Highlighted(TreeIndex trees, IEnumerable<string> highlightedIds)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in highlightedIds)
        {
            ids.Add(id);
            if (trees.HolderOf(id) is { } holder)
            {
                ids.Add(holder);
            }
        }

        return ids;
    }
}
