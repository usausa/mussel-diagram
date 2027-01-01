namespace MusselDiagram.Internal;

internal static class KeySelection
{
    private const double RowThreshold = 100;

    private const double ShallowAngle = 20;

    public static bool CanSelectParent(DiagramSnapshot snapshot, TreeIndex trees, IReadOnlyList<string> selection) =>
        (First(snapshot, selection) is { } box) && (Parent(snapshot, trees, box) is { } parent) && Selectable(parent.Box, trees);

    public static bool CanSelectFirstChild(DiagramSnapshot snapshot, TreeIndex trees, IReadOnlyList<string> selection) =>
        (First(snapshot, selection) is { } box) && (Children(snapshot, trees, box).Count > 0);

    public static (bool Previous, bool Next) Siblings(DiagramSnapshot snapshot, TreeIndex trees, IReadOnlyList<string> selection)
    {
        if (First(snapshot, selection) is not { } box)
        {
            return (false, false);
        }

        var siblings = Parent(snapshot, trees, box) switch
        {
            { Tree: true } parent => TreeChildren(snapshot, trees, parent.Box),
            { } parent => snapshot.GetChildren(parent.Box.Id),
            _ => Boxes(snapshot).Where(x => Parent(snapshot, trees, x) is null)
        };
        var order = ReadingOrder(siblings.Where(x => String.Equals(x.Id, box.Id, StringComparison.Ordinal) || Selectable(x, trees)).Select(x => (x.Id, trees.ShownBounds(x).Center)));
        var at = order.IndexOf(box.Id);
        return (at > 0, (at >= 0) && (at < order.Count - 1));
    }

    public static bool HasNeighbor(DiagramSnapshot snapshot, TreeIndex trees, IReadOnlyList<string> selection, DiagramPoint center, DiagramSide direction)
    {
        DiagramRect from;
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        if (First(snapshot, selection) is { } box)
        {
            from = trees.ShownBounds(box);
            excluded.Add(box.Id);
            excluded.UnionWith(snapshot.GetAncestors(box.Id).Select(static x => x.Id));
            excluded.UnionWith(snapshot.GetDescendants(box.Id).Select(static x => x.Id));
        }
        else if (selection.Select(snapshot.Find).OfType<DiagramLink>().FirstOrDefault() is { } link)
        {
            if (Middle(snapshot, trees, link) is not { } middle)
            {
                return false;
            }

            from = new DiagramRect(middle.X, middle.Y, 0, 0);
        }
        else if (selection.Count == 0)
        {
            from = new DiagramRect(center.X, center.Y, 0, 0);
        }
        else
        {
            return false;
        }

        return Boxes(snapshot).Any(x => !excluded.Contains(x.Id) && Selectable(x, trees) && Ahead(from, trees.ShownBounds(x), direction));
    }

    public static List<string> ReadingOrder(IEnumerable<(string Id, DiagramPoint Center)> items)
    {
        var rows = new List<List<(string Id, DiagramPoint Center)>>();
        foreach (var item in items.OrderBy(static x => x.Center.Y).ThenBy(static x => x.Id, StringComparer.Ordinal))
        {
            if ((rows.Count > 0) && ((item.Center.Y - rows[^1][^1].Center.Y) < RowThreshold))
            {
                rows[^1].Add(item);
            }
            else
            {
                rows.Add([item]);
            }
        }

        var order = new List<string>();
        foreach (var row in rows)
        {
            var line = row.OrderBy(static x => x.Center.X).ThenBy(static x => x.Id, StringComparer.Ordinal).ToList();
            for (var i = 0; i < line.Count - 2; i++)
            {
                var current = line[i].Center;
                var next = line[i + 1].Center;
                var after = line[i + 2].Center;
                if ((DistanceSquared(current, after) < (DistanceSquared(current, next) * 0.9)) &&
                    (Math.Abs(Math.Atan2(after.Y - current.Y, after.X - current.X) * 180 / Math.PI) <= ShallowAngle))
                {
                    (line[i + 1], line[i + 2]) = (line[i + 2], line[i + 1]);
                }
            }

            order.AddRange(line.Select(static x => x.Id));
        }

        return order;
    }

    private static DiagramBox? First(DiagramSnapshot snapshot, IEnumerable<string> selection) =>
        selection.Select(snapshot.Find).OfType<DiagramBox>().FirstOrDefault();

    private static IEnumerable<DiagramBox> Boxes(DiagramSnapshot snapshot) =>
        snapshot.Groups.Concat<DiagramBox>(snapshot.Nodes);

    private static (DiagramBox Box, bool Tree)? Parent(DiagramSnapshot snapshot, TreeIndex trees, DiagramBox box)
    {
        foreach (var link in snapshot.GetLinks(box.Id, DiagramLinkDirection.In))
        {
            if (trees.IsTreeLink(link) && !trees.IsHidden(link.Id) && !String.Equals(link.Source.ElementId, box.Id, StringComparison.Ordinal) && (snapshot.Find(link.Source.ElementId) is DiagramBox source) && !trees.IsHidden(source.Id))
            {
                return (source, true);
            }
        }

        return (snapshot.GetParent(box.Id) is { } parent) && !trees.IsHidden(parent.Id) ? (parent, false) : null;
    }

    private static List<DiagramBox> Children(DiagramSnapshot snapshot, TreeIndex trees, DiagramBox box)
    {
        var tree = TreeChildren(snapshot, trees, box).Where(x => Selectable(x, trees)).ToList();
        return tree.Count > 0 ? tree : [.. snapshot.GetChildren(box.Id).Where(x => Selectable(x, trees))];
    }

    private static IEnumerable<DiagramBox> TreeChildren(DiagramSnapshot snapshot, TreeIndex trees, DiagramBox box) =>
        snapshot.GetLinks(box.Id, DiagramLinkDirection.Out)
            .Where(x => trees.IsTreeLink(x) && !trees.IsHidden(x.Id) && !String.Equals(x.Target.ElementId, box.Id, StringComparison.Ordinal))
            .Select(x => snapshot.Find(x.Target.ElementId))
            .OfType<DiagramBox>()
            .DistinctBy(static x => x.Id, StringComparer.Ordinal);

    private static bool Selectable(DiagramBox box, TreeIndex trees) =>
        ((ScriptTables.PermissionsOf(box, trees.Schema) & DiagramPermissions.Select) != 0) && !trees.IsHidden(box.Id);

    private static DiagramPoint? Middle(DiagramSnapshot snapshot, TreeIndex trees, DiagramLink link)
    {
        var (from, to) = trees.VisibleEnds(link);
        if ((snapshot.Find(from.ElementId) is not DiagramBox source) || (snapshot.Find(to.ElementId) is not DiagramBox target))
        {
            return null;
        }

        var start = trees.ShownBounds(source).Center;
        var end = trees.ShownBounds(target).Center;
        return new DiagramPoint((start.X + end.X) / 2, (start.Y + end.Y) / 2);
    }

    private static bool Ahead(DiagramRect from, DiagramRect to, DiagramSide direction)
    {
        var horizontal = direction is DiagramSide.Left or DiagramSide.Right;
        var sign = direction is DiagramSide.Right or DiagramSide.Bottom ? 1 : -1;
        var (start, size, otherStart, otherSize) = horizontal ? (from.X, from.Width, to.X, to.Width) : (from.Y, from.Height, to.Y, to.Height);
        var forward = (((otherStart + (otherSize / 2)) - (start + (size / 2))) * sign) - (Math.Abs(otherSize - size) / 2);
        return forward > (Math.Min(otherSize, size) / 2);
    }

    private static double DistanceSquared(DiagramPoint a, DiagramPoint b) =>
        ((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y));
}
