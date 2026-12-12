namespace MusselDiagram.Internal;

internal static class KeyMoves
{
    public static (bool Horizontal, bool Vertical) Directions(DiagramSnapshot snapshot, SchemaIndex index, IReadOnlyList<string> selection)
    {
        var roots = Roots(snapshot, index, selection);
        if (roots.Count == 0)
        {
            return (false, false);
        }

        if ((roots.Count == 1) && (roots[0] is DiagramNode { Attachment: { } attachment }))
        {
            var across = attachment.Side is DiagramSide.Top or DiagramSide.Bottom;
            return (across, !across);
        }

        var starts = roots.SelectMany(x => x is DiagramGroup { Kind: DiagramGroupKind.Overlay } ? snapshot.GetMembers(x.Id).AsEnumerable() : [x]).ToList();
        var ids = starts.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var axes = starts.Where(x => (x.ParentId is null) || !ids.Contains(x.ParentId)).Select(x => index.FindBoxType(x)?.MoveAxis).ToList();
        return (!axes.Contains(DiagramMoveAxis.Vertical), !axes.Contains(DiagramMoveAxis.Horizontal));
    }

    private static List<DiagramBox> Roots(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> selection)
    {
        var movable = selection.Select(snapshot.Find).OfType<DiagramBox>().Where(x => ScriptTables.CanMove(x, index) && !Arranged(snapshot, index, x)).ToList();
        var cover = new AncestorCover(snapshot, movable.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal));
        var outermost = movable.Where(x => !cover.Covers(x.ParentId)).ToList();
        return outermost.Count > 1 ? [.. outermost.Where(static x => x is not DiagramNode { Attachment: not null })] : outermost;
    }

    private static bool Arranged(DiagramSnapshot snapshot, SchemaIndex index, DiagramBox box) =>
        ((snapshot.GetParent(box.Id) is { } parent) && (index.FindBoxType(parent) is DiagramGroupType { Arrangement: not null })) || TreeEdits.InArrangedTree(snapshot, index, box.Id);
}
