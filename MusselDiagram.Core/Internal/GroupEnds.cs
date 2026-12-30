namespace MusselDiagram.Internal;

internal static class GroupEnds
{
    public static (string? Source, string? Target) Of(DiagramLink link, Func<string, DiagramElement?> find)
    {
        var (source, target) = (link.Source.ElementId, link.Target.ElementId);
        var (from, to) = (source, target);
        var (start, end) = (source, target);
        var (fromDepth, toDepth) = (DepthOf(source, find), DepthOf(target, find));
        while (!String.Equals(from, to, StringComparison.Ordinal))
        {
            var difference = fromDepth - toDepth;
            if ((difference >= 0) && (from is not null))
            {
                start = from;
                from = ParentOf(from, find);
                fromDepth--;
            }

            if ((difference <= 0) && (to is not null))
            {
                end = to;
                to = ParentOf(to, find);
                toDepth--;
            }
        }

        return (Taken(source, start, find), Taken(target, end, find));
    }

    private static string? Taken(string id, string group, Func<string, DiagramElement?> find) =>
        String.Equals(id, group, StringComparison.Ordinal) || ((find(id) is DiagramNode { Attachment: not null } node) && String.Equals(node.ParentId, group, StringComparison.Ordinal)) ? null : group;

    private static int DepthOf(string id, Func<string, DiagramElement?> find)
    {
        var depth = 0;
        for (var current = id; current is not null; current = ParentOf(current, find))
        {
            depth++;
        }

        return depth;
    }

    private static string? ParentOf(string id, Func<string, DiagramElement?> find) => (find(id) as DiagramBox)?.ParentId;
}
