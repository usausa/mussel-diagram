namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal static class ElementMerge
{
    public static DiagramElement Merge(DiagramElement mine, DiagramElement from, DiagramElement to, Func<string, DiagramElement?> find)
    {
        var merged = (mine, from, to) switch
        {
            (DiagramNode x, DiagramNode a, DiagramNode b) => Node(x, a, b, find),
            (DiagramGroup x, DiagramGroup a, DiagramGroup b) => (DiagramGroup)Box(x, a, b, find) with { MemberIds = Members(x.MemberIds, a.MemberIds, b.MemberIds, find) },
            (DiagramLink x, DiagramLink a, DiagramLink b) => x with
            {
                Type = Pick(x.Type, a.Type, b.Type),
                Data = Data(x.Data, a.Data, b.Data),
                Source = End(x.Source, a.Source, b.Source, find),
                Target = End(x.Target, a.Target, b.Target, find),
                Label = Pick(x.Label, a.Label, b.Label),
                Texts = Entries(x.Texts, a.Texts, b.Texts),
                LabelPositions = Entries(x.LabelPositions, a.LabelPositions, b.LabelPositions),
                Look = Pick(x.Look, a.Look, b.Look),
                Locked = Pick(x.Locked, a.Locked, b.Locked),
                Permissions = Pick(x.Permissions, a.Permissions, b.Permissions)
            },
            (DiagramSharedItem x, DiagramSharedItem a, DiagramSharedItem b) => x with
            {
                Type = Pick(x.Type, a.Type, b.Type),
                Data = Data(x.Data, a.Data, b.Data),
                Label = Pick(x.Label, a.Label, b.Label)
            },
            _ => mine
        };
        return SnapshotContent.Same(merged, mine) ? mine : merged;
    }

    public static bool TakesManualRoute(DiagramElement mine, DiagramElement from, DiagramElement to) =>
        (mine is DiagramLink link) && (from is DiagramLink former) && (to is DiagramLink recorded) &&
        (former.IsManual || recorded.IsManual) && (link.IsManual == former.IsManual) && !SnapshotContent.SameRoute(former, recorded);

    private static DiagramNode Node(DiagramNode mine, DiagramNode from, DiagramNode to, Func<string, DiagramElement?> find)
    {
        var node = (DiagramNode)Box(mine, from, to, find);
        return node with { Attachment = node.ParentId is null ? null : Pick(mine.Attachment, from.Attachment, to.Attachment) };
    }

    private static DiagramBox Box(DiagramBox mine, DiagramBox from, DiagramBox to, Func<string, DiagramElement?> find)
    {
        var (x, y) = Pick((mine.Bounds.X, mine.Bounds.Y), (from.Bounds.X, from.Bounds.Y), (to.Bounds.X, to.Bounds.Y));
        var (width, height) = Pick((mine.Bounds.Width, mine.Bounds.Height), (from.Bounds.Width, from.Bounds.Height), (to.Bounds.Width, to.Bounds.Height));
        var parentId = Pick(mine.ParentId, from.ParentId, to.ParentId);
        return mine with
        {
            Type = Pick(mine.Type, from.Type, to.Type),
            Data = Data(mine.Data, from.Data, to.Data),
            Bounds = new DiagramRect(x, y, width, height),
            ParentId = (parentId is null) || (find(parentId) is DiagramGroup { Kind: DiagramGroupKind.Tree }) ? parentId : mine.ParentId,
            Label = Pick(mine.Label, from.Label, to.Label),
            Texts = Entries(mine.Texts, from.Texts, to.Texts),
            LabelSizes = Entries(mine.LabelSizes, from.LabelSizes, to.LabelSizes),
            Icon = Pick(mine.Icon, from.Icon, to.Icon),
            Look = Pick(mine.Look, from.Look, to.Look),
            Locked = Pick(mine.Locked, from.Locked, to.Locked),
            Permissions = Pick(mine.Permissions, from.Permissions, to.Permissions),
            Collapsed = Pick(mine.Collapsed, from.Collapsed, to.Collapsed)
        };
    }

    private static T Pick<T>(T mine, T from, T to) =>
        EqualityComparer<T>.Default.Equals(mine, from) ? to : mine;

    private static object? Data(object? mine, object? from, object? to) =>
        SnapshotContent.SameData(mine, from) ? to : mine;

    private static DiagramLinkEnd End(DiagramLinkEnd mine, DiagramLinkEnd from, DiagramLinkEnd to, Func<string, DiagramElement?> find)
    {
        var end = Pick(mine, from, to);
        return find(end.ElementId) is DiagramBox ? end : mine;
    }

    private static ImmutableDictionary<string, T> Entries<T>(ImmutableDictionary<string, T> mine, ImmutableDictionary<string, T> from, ImmutableDictionary<string, T> to)
    {
        if (ReferenceEquals(from, to))
        {
            return mine;
        }

        var result = mine;
        foreach (var key in from.Keys.Union(to.Keys, StringComparer.Ordinal))
        {
            if ((mine.TryGetValue(key, out var now) != from.TryGetValue(key, out var former)) || !EqualityComparer<T>.Default.Equals(now, former))
            {
                continue;
            }

            result = to.TryGetValue(key, out var value) ? result.SetItem(key, value) : result.Remove(key);
        }

        return result;
    }

    private static ImmutableArray<string> Members(ImmutableArray<string> mine, ImmutableArray<string> from, ImmutableArray<string> to, Func<string, DiagramElement?> find)
    {
        if (from.SequenceEqual(to, StringComparer.Ordinal))
        {
            return mine;
        }

        var kept = mine.Where(x => to.Contains(x, StringComparer.Ordinal) || !from.Contains(x, StringComparer.Ordinal));
        var joined = to.Where(x => !from.Contains(x, StringComparer.Ordinal) && !mine.Contains(x, StringComparer.Ordinal));
        var members = mine.SequenceEqual(from, StringComparer.Ordinal) ? to : kept.Concat(joined);
        ImmutableArray<string> existing = [.. members.Where(x => find(x) is DiagramNode or DiagramGroup { Kind: DiagramGroupKind.Tree })];
        return existing.IsEmpty ? mine : existing;
    }
}
