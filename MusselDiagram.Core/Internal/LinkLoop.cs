namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed record LinkLoop(DiagramSide Side, int Lap, double Step) : LinkTrack
{
    public (LinkAnchor Start, LinkAnchor End, ImmutableArray<DiagramPoint> Route) Lay(LinkEndBox source, LinkEndBox target, double stub, DiagramLineForm form)
    {
        var next = LinkRouting.Turn(Side, 1);
        var reversed = source.Port is { } port ? port.Side != Side : target.Port?.Side == Side;
        var (first, second) = reversed ? (target, source) : (source, target);
        var bounds = source.Bounds;
        var quarter = Math.Min(bounds.Width, bounds.Height) / 4;
        var shift = Math.Max(quarter - (LaneShift.Spacing * Lap), quarter / (1 + Lap));
        var start = LinkEnds.PastLabel(first, LinkEnds.Slide(first, LinkEnds.AtMiddle(first, Side), next, shift));
        var end = LinkEnds.PastLabel(second, LinkEnds.Slide(second, LinkEnds.AtMiddle(second, next), Side, shift));
        var box = LinkEnds.Union(start.Box, end.Box);
        var reach = stub + (Lap * Step);
        var route = form == DiagramLineForm.Curved
            ? Round(start, end, ReachOf(start, box, reach), ReachOf(end, box, reach))
            : Square(start, end, ReachOf(start, box, reach), ReachOf(end, box, reach));
        (start, end) = (start with { Box = bounds }, end with { Box = bounds });
        return reversed ? (end, start, [.. route.Reverse()]) : (start, end, route);
    }

    public bool IsFree(LinkEndBox source, LinkEndBox target, DiagramLinkType? type, ObstacleIndex obstacles, string id)
    {
        var (start, end, route) = Lay(source, target, type?.StubLength ?? LinkRouting.DefaultStubLength, DiagramLineForm.Orthogonal);
        return LinkRouting.Avoids(route, start, end, type, obstacles, id, id);
    }

    public double DistanceTo(LinkEndBox source, LinkEndBox target)
    {
        if ((source.Port ?? target.Port) is not { } port)
        {
            return 0;
        }

        var bounds = source.Bounds;
        var position = port.PositionIn(bounds);
        return LinkRouting.IsHorizontal(port.Side)
            ? Math.Abs(position.Y - (Side is DiagramSide.Top or DiagramSide.Left ? bounds.Y : bounds.Bottom))
            : Math.Abs(position.X - (Side is DiagramSide.Top or DiagramSide.Right ? bounds.Right : bounds.X));
    }

    private static double ReachOf(LinkAnchor anchor, DiagramRect box, double reach) =>
        Math.Max(LinkEnds.Ahead(anchor.Side, anchor.Outer, LinkRouting.PortPosition(box, anchor.Side, 0, 0)), 0) + reach;

    private static ImmutableArray<DiagramPoint> Square(LinkAnchor start, LinkAnchor end, double startReach, double endReach)
    {
        var startOut = LinkRouting.Step(start.Outer, start.Side, startReach);
        var endOut = LinkRouting.Step(end.Outer, end.Side, endReach);
        var corner = LinkRouting.IsHorizontal(start.Side) ? new DiagramPoint(startOut.X, endOut.Y) : new DiagramPoint(endOut.X, startOut.Y);
        return LinkRouting.Simplify([start.Position, start.Outer, startOut, corner, endOut, end.Outer, end.Position]);
    }

    private static ImmutableArray<DiagramPoint> Round(LinkAnchor start, LinkAnchor end, double startReach, double endReach)
    {
        return [start.Position, Control(start, end, startReach), Control(end, start, endReach), end.Position];

        static DiagramPoint Control(LinkAnchor anchor, LinkAnchor other, double reach)
        {
            var across = Math.Max(LinkEnds.Ahead(anchor.Side, other.Position, anchor.Position), 0);
            return LinkRouting.Reach(anchor, ((reach + anchor.Depth) * 9 / 4) + (across * 7 / 12));
        }
    }
}
