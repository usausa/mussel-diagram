namespace MusselDiagram.Internal;

internal static class InsertShift
{
    private const double Tolerance = 1e-6;

    public static List<(string Id, DiagramPoint Offset)> Find(DiagramSnapshot snapshot, SchemaIndex index, DiagramNode node, DiagramLink link, double spacing, double grid)
    {
        var trees = snapshot.TreesOf(index);
        var (sourceEnd, targetEnd) = trees.ShownEnds(link);
        if ((snapshot.Find(sourceEnd.ElementId) is not DiagramBox source) || (snapshot.Find(targetEnd.ElementId) is not DiagramBox target) ||
            (LevelOf(snapshot, target, node.ParentId) is not { } next))
        {
            return [];
        }

        var first = LevelOf(snapshot, source, node.ParentId) ?? source;
        if (ReferenceEquals(first, next))
        {
            return [];
        }

        var from = index.ShownBounds(first);
        var to = index.ShownBounds(next);
        var axis = Axis.Between(from, to);
        var own = Up(axis.End(from) + spacing - axis.Start(node.Bounds), grid);
        if (!Fits(node, axis.Of(own)))
        {
            own = 0;
        }

        var offset = Up(axis.End(node.Bounds) + own + spacing - axis.Start(to), grid);
        if ((offset > 0) && !CanShift(next, axis.Of(offset)))
        {
            return [];
        }

        var shifts = new List<(string Id, DiagramPoint Offset)>();
        if (own > 0)
        {
            shifts.Add((node.Id, axis.Of(own)));
        }

        if (offset > 0)
        {
            var moved = new HashSet<string>(StringComparer.Ordinal) { next.Id };
            foreach (var element in LinkedSelection.Follow(snapshot, index, [target.Id], DiagramLinkDirection.Out, source.Id))
            {
                if ((element is DiagramBox box) && (LevelOf(snapshot, box, node.ParentId) is { } level) && (axis.Middle(index.ShownBounds(level)) > axis.Middle(from)) &&
                    CanShift(level, axis.Of(offset)))
                {
                    moved.Add(level.Id);
                }
            }

            shifts.AddRange(moved.Select(x => (x, axis.Of(offset))));
        }

        return shifts;

        bool CanShift(DiagramBox box, DiagramPoint by) =>
            ScriptTables.CanMove(box, index) && !IsPlaced(box) && Fits(box, by);

        bool Fits(DiagramBox box, DiagramPoint by) =>
            SnapshotEditor.IsInside(box.Bounds.Offset(by)) && StayRules.Allows(snapshot, index, [box.Id], by) && StayRules.AllowsAxis(snapshot, index, [box.Id], by);

        bool IsPlaced(DiagramBox box) =>
            (box is DiagramNode { Attachment: not null }) ||
            ((box.ParentId is { } parentId) && (snapshot.Find(parentId) is DiagramGroup parent) && (index.FindBoxType(parent) is DiagramGroupType { Arrangement: not null })) ||
            ((trees.ParentOf(box.Id) is not null) && (snapshot.Find(trees.RootOf(box.Id)) is DiagramBox root) && (index.TreeArrangementOf(root) is not null));
    }

    private static DiagramBox? LevelOf(DiagramSnapshot snapshot, DiagramBox box, string? parentId)
    {
        var current = box;
        while (!String.Equals(current.ParentId, parentId, StringComparison.Ordinal))
        {
            if ((current.ParentId is not { } id) || (snapshot.Find(id) is not DiagramBox parent))
            {
                return null;
            }

            current = parent;
        }

        return current;
    }

    private static double Up(double value, double grid) =>
        value <= Tolerance ? 0 : grid > 0 ? Math.Ceiling((value - Tolerance) / grid) * grid : value;

    private readonly record struct Axis(bool Horizontal, double Sign)
    {
        public static Axis Between(DiagramRect from, DiagramRect to)
        {
            var (start, end) = (from.Center, to.Center);
            var across = Math.Max(to.X - from.Right, from.X - to.Right);
            var down = Math.Max(to.Y - from.Bottom, from.Y - to.Bottom);
            return across >= down ? new Axis(true, end.X >= start.X ? 1 : -1) : new Axis(false, end.Y >= start.Y ? 1 : -1);
        }

        public double Start(DiagramRect rect) => Sign > 0 ? Low(rect) : -High(rect);

        public double End(DiagramRect rect) => Sign > 0 ? High(rect) : -Low(rect);

        public double Middle(DiagramRect rect) => Sign * (Horizontal ? rect.Center.X : rect.Center.Y);

        public DiagramPoint Of(double distance) => Horizontal ? new DiagramPoint(Sign * distance, 0) : new DiagramPoint(0, Sign * distance);

        private double Low(DiagramRect rect) => Horizontal ? rect.X : rect.Y;

        private double High(DiagramRect rect) => Horizontal ? rect.Right : rect.Bottom;
    }
}
