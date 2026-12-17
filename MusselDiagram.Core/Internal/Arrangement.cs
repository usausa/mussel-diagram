namespace MusselDiagram.Internal;

internal enum AlignEdge
{
    Left,
    Center,
    Right,
    Top,
    Middle,
    Bottom
}

internal static class Arrangement
{
    public static List<(string Id, DiagramPoint Offset)> Align(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> selection, AlignEdge edge)
    {
        var targets = Targets(snapshot, index, selection);
        if (targets.Count < 2)
        {
            return [];
        }

        var left = targets.Min(x => index.ShownBounds(x).X);
        var top = targets.Min(x => index.ShownBounds(x).Y);
        var right = targets.Max(x => index.ShownBounds(x).Right);
        var bottom = targets.Max(x => index.ShownBounds(x).Bottom);
        var result = new List<(string Id, DiagramPoint Offset)>();
        foreach (var box in targets)
        {
            var bounds = index.ShownBounds(box);
            var offset = edge switch
            {
                AlignEdge.Left => new DiagramPoint(left - bounds.X, 0),
                AlignEdge.Center => new DiagramPoint(((left + right) / 2) - bounds.Center.X, 0),
                AlignEdge.Right => new DiagramPoint(right - bounds.Right, 0),
                AlignEdge.Top => new DiagramPoint(0, top - bounds.Y),
                AlignEdge.Middle => new DiagramPoint(0, ((top + bottom) / 2) - bounds.Center.Y),
                _ => new DiagramPoint(0, bottom - bounds.Bottom)
            };
            Add(result, snapshot, box, offset, index);
        }

        return Moving(result);
    }

    public static List<(string Id, DiagramPoint Offset)> Distribute(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> selection, bool horizontal)
    {
        var targets = Targets(snapshot, index, selection);
        if (targets.Count < 3)
        {
            return [];
        }

        var sorted = targets.OrderBy(Center).ToList();
        var first = Center(sorted[0]);
        var last = Center(sorted[^1]);
        var result = new List<(string Id, DiagramPoint Offset)> { (sorted[0].Id, default) };
        for (var i = 1; i < sorted.Count - 1; i++)
        {
            var delta = first + ((last - first) * i / (sorted.Count - 1)) - Center(sorted[i]);
            Add(result, snapshot, sorted[i], horizontal ? new DiagramPoint(delta, 0) : new DiagramPoint(0, delta), index);
        }

        return Moving(result);

        double Center(DiagramBox box) => horizontal ? index.ShownBounds(box).Center.X : index.ShownBounds(box).Center.Y;
    }

    public static int Arrangeable(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> selection)
    {
        var targets = Targets(snapshot, index, selection);
        return targets.Any(x => ElementPermissions.Allows(x, index, DiagramPermissions.Move)) ? targets.Count : 0;
    }

    private static List<DiagramBox> Targets(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> selection)
    {
        var selected = selection.Distinct(StringComparer.Ordinal).Select(snapshot.Find).OfType<DiagramBox>()
            .Where(static x => x is DiagramNode or DiagramGroup { Kind: DiagramGroupKind.Tree }).ToList();
        var cover = new AncestorCover(snapshot, selected.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal));
        List<DiagramBox> targets = [.. selected.Where(x => !cover.Covers(x.ParentId))];
        return index.HasTreeLinks ? Uncarried(snapshot, index, targets) : targets;
    }

    private static List<DiagramBox> Uncarried(DiagramSnapshot snapshot, SchemaIndex index, List<DiagramBox> targets)
    {
        var carried = new SnapshotEditor(snapshot, index).Carried([.. targets.Select(static x => x.Id)]);
        return [.. targets.Where((_, i) => !carried[i])];
    }

    private static void Add(List<(string Id, DiagramPoint Offset)> result, DiagramSnapshot snapshot, DiagramBox box, DiagramPoint offset, SchemaIndex index)
    {
        offset = StayRules.LimitAxis(index.FindBoxType(box), offset);
        if (StayRules.Frame(snapshot, index, box) is { } frame)
        {
            offset = StayRules.Clamp(frame, index.ShownBounds(box), offset);
        }

        result.Add((box.Id, ElementPermissions.Allows(box, index, DiagramPermissions.Move) ? offset : default));
    }

    private static List<(string Id, DiagramPoint Offset)> Moving(List<(string Id, DiagramPoint Offset)> result) =>
        result.Exists(static x => x.Offset != default) ? result : [];
}
