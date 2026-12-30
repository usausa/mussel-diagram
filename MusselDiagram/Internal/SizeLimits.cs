namespace MusselDiagram.Internal;

internal static class SizeLimits
{
    private const double Tolerance = 0.001;

    private const double SmallestSide = 10;

    public static bool Allows(DiagramSnapshot snapshot, SchemaIndex index, DiagramBox box, DiagramRect before, DiagramRect after)
    {
        var type = index.FindBoxType(box);
        var least = type?.MinSize ?? default;
        var most = type?.MaxSize ?? new DiagramSize(Double.PositiveInfinity, Double.PositiveInfinity);
        var wider = !Same(before.Width, after.Width);
        var taller = !Same(before.Height, after.Height);
        if ((wider && (after.Width < least.Width - Tolerance)) || (taller && (after.Height < least.Height - Tolerance)))
        {
            return false;
        }

        if ((!wider || (after.Width <= most.Width + Tolerance)) && (!taller || (after.Height <= most.Height + Tolerance)))
        {
            return true;
        }

        if ((wider && (after.Width <= Math.Max(least.Width, SmallestSide) + Tolerance)) || (taller && (after.Height <= Math.Max(least.Height, SmallestSide) + Tolerance)))
        {
            return true;
        }

        return (InnerBounds(snapshot, index, box) is { } inner) &&
            ((wider && Follows(before.X, after.X, inner.X, before.Right, after.Right, inner.Right)) ||
            (taller && Follows(before.Y, after.Y, inner.Y, before.Bottom, after.Bottom, inner.Bottom)));
    }

    private static bool Same(double x, double y) => Math.Abs(x - y) <= Tolerance;

    private static bool Follows(double startBefore, double start, double innerStart, double endBefore, double end, double innerEnd) =>
        (Same(startBefore, start) || (start >= innerStart - Tolerance)) && (Same(endBefore, end) || (end <= innerEnd + Tolerance));

    private static DiagramRect? InnerBounds(DiagramSnapshot snapshot, SchemaIndex index, DiagramBox box)
    {
        if ((box is not DiagramGroup { Kind: DiagramGroupKind.Tree }) || !snapshot.TryGetChildren(box.Id, out var children))
        {
            return null;
        }

        var shown = children.Where(static x => x is not DiagramNode { Attachment: not null }).Select(index.ShownBounds).ToList();
        if (shown.Count == 0)
        {
            return null;
        }

        var padding = (index.FindBoxType(box) as DiagramGroupType)?.Padding ?? default;
        var left = shown.Min(static x => x.X) - padding.Left;
        var top = shown.Min(static x => x.Y) - padding.Top;
        return new DiagramRect(left, top, shown.Max(static x => x.Right) + padding.Right - left, shown.Max(static x => x.Bottom) + padding.Bottom - top);
    }
}
