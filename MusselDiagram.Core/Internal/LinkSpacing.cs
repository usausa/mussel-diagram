namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.InteropServices;

internal sealed class LinkSpacing(LinkSegments segments, double grid, Func<string, bool> isShown, Func<string, bool> isApart)
{
    public const double Gap = LaneShift.Spacing / 2;

    private const double MaxShift = 160;

    public ImmutableArray<DiagramPoint> Space(ImmutableArray<DiagramPoint> route, RouteRoom room)
    {
        for (var i = 1; i < route.Length - 2; i++)
        {
            if (Overlaps(route, i, room.Spread))
            {
                route = Moved(route, i, room) ?? route;
            }
        }

        return route;
    }

    public bool Overlaps(ReadOnlySpan<ImmutableArray<DiagramPoint>> routes)
    {
        for (var i = 1; i < LengthOf(routes) - 2; i++)
        {
            if (TryMiddle(routes, i, out var isLevel, out var middle, out var spread) && segments.Overlaps(isLevel, middle, Gap + spread, isApart))
            {
                return true;
            }
        }

        return false;
    }

    public static int LengthOf(ReadOnlySpan<ImmutableArray<DiagramPoint>> routes)
    {
        var length = routes[0].Length;
        foreach (var route in routes[1..])
        {
            length = Math.Min(length, route.Length);
        }

        return length;
    }

    public static bool TryMiddle(ReadOnlySpan<ImmutableArray<DiagramPoint>> routes, int index, out bool isLevel, out LinkSegment middle, out double spread)
    {
        (isLevel, middle) = LineOf(routes[0], index);
        var (low, high, from, to) = (middle.At, middle.At, middle.From, middle.To);
        foreach (var route in routes[1..])
        {
            var (level, line) = LineOf(route, index);
            if (level != isLevel)
            {
                spread = 0;
                return false;
            }

            (low, high) = (Math.Min(low, line.At), Math.Max(high, line.At));
            (from, to) = (from + line.From, to + line.To);
        }

        middle = new LinkSegment(string.Empty, (low + high) / 2, from / routes.Length, to / routes.Length);
        spread = (high - low) / 2;
        return true;
    }

    public static (bool IsLevel, LinkSegment Line) LineOf(ImmutableArray<DiagramPoint> route, int index)
    {
        var (a, b) = (route[index], route[index + 1]);
        return a.Y.Equals(b.Y)
            ? (true, new LinkSegment(string.Empty, a.Y, Math.Min(a.X, b.X), Math.Max(a.X, b.X)))
            : (false, new LinkSegment(string.Empty, a.X, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)));
    }

    private bool Overlaps(ImmutableArray<DiagramPoint> route, int index, double spread)
    {
        var (isLevel, line) = LineOf(route, index);
        return segments.Overlaps(isLevel, line, Gap + spread, isApart);
    }

    private int Crossings(ImmutableArray<DiagramPoint> route, int index)
    {
        var count = 0;
        for (var i = index - 1; i <= index + 1; i++)
        {
            var (isLevel, line) = LineOf(route, i);
            count += segments.Crossings(isLevel, line, isShown);
        }

        return count;
    }

    private ImmutableArray<DiagramPoint>? Moved(ImmutableArray<DiagramPoint> route, int index, RouteRoom room)
    {
        var (isLevel, line) = LineOf(route, index);
        var (step, up, down) = grid > 0
            ? (grid, (Math.Floor(line.At / grid) + 1) * grid, (Math.Ceiling(line.At / grid) - 1) * grid)
            : (LaneShift.Spacing, line.At + LaneShift.Spacing, line.At - LaneShift.Spacing);
        for (var i = 0; Math.Min(up + (step * i) - line.At, line.At - down + (step * i)) <= MaxShift; i++)
        {
            var above = At(up + (step * i));
            var below = At(down - (step * i));
            if ((above is { } upper) && (below is { } lower))
            {
                var difference = Crossings(upper, index) - Crossings(lower, index);
                return (difference > 0) || ((difference == 0) && (line.At - down < up - line.At)) ? lower : upper;
            }

            if ((above ?? below) is { } only)
            {
                return only;
            }
        }

        return null;

        ImmutableArray<DiagramPoint>? At(double at)
        {
            var (first, last) = (route[index], route[index + 1]);
            var (head, tail) = isLevel ? (first with { Y = at }, last with { Y = at }) : (first with { X = at }, last with { X = at });
            if (!Keeps(route[index - 1], first, head, index == 1 ? room.Least + room.Spread + room.Start.Depth : LaneShift.Spacing + (room.Spread * 2)) ||
                !Keeps(route[index + 2], last, tail, index == route.Length - 3 ? room.Least + room.Spread + room.End.Depth : LaneShift.Spacing + (room.Spread * 2)))
            {
                return null;
            }

            if (segments.Overlaps(isLevel, line with { At = at }, Gap + room.Spread, isApart) || Touches(head, tail, room.Start.Box) || Touches(head, tail, room.End.Box))
            {
                return null;
            }

            var points = route.ToArray();
            (points[index], points[index + 1]) = (head, tail);
            var moved = ImmutableCollectionsMarshal.AsImmutableArray(points);
            return Worsens(moved, index - 1) || Worsens(moved, index + 1) || !room.Fits(moved) ? null : moved;
        }

        bool Worsens(ImmutableArray<DiagramPoint> moved, int at) => Overlaps(moved, at, room.Spread) && !Overlaps(route, at, room.Spread);

        bool Touches(DiagramPoint head, DiagramPoint tail, DiagramRect box)
        {
            var least = room.Least + room.Spread;
            return OrthogonalRouter.SegmentCrosses(head, tail, new DiagramRect(box.X - least, box.Y - least, box.Width + (least * 2), box.Height + (least * 2)));
        }

        static bool Keeps(DiagramPoint start, DiagramPoint before, DiagramPoint after, double least)
        {
            var (was, now) = (before.X - start.X + before.Y - start.Y, after.X - start.X + after.Y - start.Y);
            return (Math.Sign(was) == Math.Sign(now)) && (Math.Abs(now) >= Math.Min(Math.Abs(was), least));
        }
    }
}
