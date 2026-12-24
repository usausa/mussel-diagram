namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct ManualEnd(LinkEndBox Box, DiagramRect? Former)
{
    public DiagramPoint? Moved =>
        (Former is { } former) && former.Width.Equals(Box.Bounds.Width) && former.Height.Equals(Box.Bounds.Height)
            ? new DiagramPoint(Box.Bounds.X - former.X, Box.Bounds.Y - former.Y)
            : null;
}

internal static class ManualRoute
{
    private const double Slack = 0.01;

    private const double Least = LinkRouting.MarkerLength - Slack;

    public static ImmutableArray<DiagramPoint> Fit(ImmutableArray<DiagramPoint> route, ManualEnd source, ManualEnd target, DiagramLineForm form)
    {
        var shift = (source.Moved is { } from) && (target.Moved is { } to) && (Distance(from, to) <= Slack) ? from : default;
        return form switch
        {
            DiagramLineForm.Orthogonal => FitLines(route, source, target, shift),
            DiagramLineForm.Straight => FitBends(route, source.Box, target.Box, shift),
            _ => default
        };
    }

    public static (ImmutableArray<DiagramPoint> Before, ImmutableArray<DiagramPoint> After) Split(ImmutableArray<DiagramPoint> route, DiagramPoint at)
    {
        var (index, point, least) = (0, route[0], Double.PositiveInfinity);
        for (var i = 1; i < route.Length; i++)
        {
            var near = Nearest(route[i - 1], route[i], at);
            var distance = Distance(near, at);
            if (distance < least)
            {
                (index, point, least) = (i, near, distance);
            }
        }

        return ([.. route[..index], point], [point, .. route[index..]]);
    }

    private static ImmutableArray<DiagramPoint> FitLines(ImmutableArray<DiagramPoint> route, ManualEnd source, ManualEnd target, DiagramPoint shift)
    {
        var lines = LinesOf(route);
        if (lines.Count == 0)
        {
            return default;
        }

        var (first, last) = (Follow(lines[0], source), Follow(lines[^1], target));
        for (var i = 0; i < lines.Count; i++)
        {
            lines[i] = lines[i] with { At = lines[i].At + (lines[i].IsHorizontal ? shift.Y : shift.X) };
        }

        if (lines.Count > 1)
        {
            (lines[0], lines[^1]) = (first, last);
        }

        for (var rounds = lines.Count + 3; rounds > 0; rounds--)
        {
            RouteLine[] before = [.. lines];
            if (!Attach(lines, source.Box, target.Box))
            {
                return default;
            }

            var isKept = lines.SequenceEqual(before);
            lines.Reverse();
            var attached = Attach(lines, target.Box, source.Box);
            lines.Reverse();
            if (!attached)
            {
                return default;
            }

            if (isKept && lines.SequenceEqual(before))
            {
                return PointsOf(lines, source.Box, target.Box);
            }
        }

        return default;
    }

    private static List<RouteLine> LinesOf(ImmutableArray<DiagramPoint> route)
    {
        var lines = new List<RouteLine>(route.Length + 2);
        for (var i = 1; i < route.Length; i++)
        {
            var (from, to) = (route[i - 1], route[i]);
            var (isLevel, isUpright) = (Math.Abs(to.Y - from.Y) <= Slack, Math.Abs(to.X - from.X) <= Slack);
            if (isLevel != isUpright)
            {
                Add(isLevel, from);
            }
            else if (lines.Count > 0)
            {
                Add(!lines[^1].IsHorizontal, isLevel ? from : to);
            }
            else if (!isLevel)
            {
                var isWide = Math.Abs(to.X - from.X) >= Math.Abs(to.Y - from.Y);
                Add(isWide, from);
                Add(!isWide, to);
            }
        }

        return lines;

        void Add(bool isHorizontal, DiagramPoint at)
        {
            if ((lines.Count == 0) || (lines[^1].IsHorizontal != isHorizontal))
            {
                lines.Add(new RouteLine(isHorizontal, isHorizontal ? at.Y : at.X));
            }
        }
    }

    private static RouteLine Follow(RouteLine line, ManualEnd end)
    {
        var (start, size) = AcrossOf(line, end.Box.Bounds);
        if (end.Former is not { } bounds)
        {
            return line with { At = start + (size / 2) };
        }

        var (former, formerSize) = AcrossOf(line, bounds);
        return line with { At = formerSize.Equals(size) ? line.At + (start - former) : start + ((line.At - former) * size / formerSize) };
    }

    private static (double Start, double Size) AcrossOf(RouteLine line, DiagramRect bounds) =>
        line.IsHorizontal ? (bounds.Y, bounds.Height) : (bounds.X, bounds.Width);

    private static bool Attach(List<RouteLine> lines, LinkEndBox box, LinkEndBox other)
    {
        lines.RemoveRange(0, LastThrough(lines, box, other));
        if (box.Port is { } port)
        {
            return AttachToPort(lines, box, port.Side, other);
        }

        lines[0] = Within(lines[0], box);
        while ((lines.Count > 1) && (SideToward(box, lines[0].IsHorizontal, lines[1].At) is null))
        {
            lines.RemoveAt(0);
            lines[0] = Within(lines[0], box);
        }

        return true;
    }

    private static int LastThrough(List<RouteLine> lines, LinkEndBox box, LinkEndBox other)
    {
        if ((lines.Count == 1) || Holds(box.Bounds, other.Bounds))
        {
            return 0;
        }

        var end = EndOf(lines[^1], other, lines[^2].At) ?? CornerOf(lines[^2], lines[^1]);
        for (var i = lines.Count - 1; i > 0; i--)
        {
            var start = CornerOf(lines[i - 1], lines[i]);
            if (LinkEnds.RunsThrough(box.Bounds, start, end))
            {
                return i;
            }

            end = start;
        }

        return 0;
    }

    private static DiagramPoint? EndOf(RouteLine line, LinkEndBox box, double next)
    {
        var at = box.Reference;
        if (box.Port is null)
        {
            if (SideToward(box, line.IsHorizontal, next) is not { } side)
            {
                return null;
            }

            at = LinkEnds.AtMiddle(box, side).Outer;
        }

        return line.IsHorizontal ? at with { Y = line.At } : at with { X = line.At };
    }

    private static bool AttachToPort(List<RouteLine> lines, LinkEndBox box, DiagramSide side, LinkEndBox other)
    {
        var anchor = LinkEnds.AtMiddle(box, side);
        var isHorizontal = LinkRouting.IsHorizontal(side);
        var line = new RouteLine(isHorizontal, isHorizontal ? anchor.Outer.Y : anchor.Outer.X);
        if (lines[0].IsHorizontal == isHorizontal)
        {
            lines[0] = line;
        }
        else
        {
            lines.Insert(0, line);
        }

        if ((lines.Count == 1) || (RoomTo(anchor, lines[1].At) >= Least))
        {
            return true;
        }

        var outer = LinkRouting.Step(LinkEnds.PastLabel(box, anchor).Outer, side, LinkRouting.MarkerLength);
        lines[1] = lines[1] with { At = isHorizontal ? outer.X : outer.Y };
        return (lines.Count > 2) || ((other.Port is null) && (Within(lines[1], other) == lines[1]));
    }

    private static RouteLine Within(RouteLine line, LinkEndBox box)
    {
        var (start, size) = AcrossOf(line, box.Bounds);
        var (from, to) = LinkEnds.Span(start, size);
        return line with { At = Math.Min(Math.Max(line.At, from), to) };
    }

    private static DiagramSide? SideToward(LinkEndBox box, bool isHorizontal, double next)
    {
        var bounds = box.Bounds;
        var (low, high) = isHorizontal ? (bounds.X, bounds.Right) : (bounds.Y, bounds.Bottom);
        if (next >= high + Least)
        {
            return isHorizontal ? DiagramSide.Right : DiagramSide.Bottom;
        }

        if (next <= low - Least)
        {
            return isHorizontal ? DiagramSide.Left : DiagramSide.Top;
        }

        return null;
    }

    private static double RoomTo(LinkAnchor anchor, double next) =>
        LinkEnds.Ahead(anchor.Side, anchor.Outer, LinkRouting.IsHorizontal(anchor.Side) ? anchor.Outer with { X = next } : anchor.Outer with { Y = next });

    private static ImmutableArray<DiagramPoint> PointsOf(List<RouteLine> lines, LinkEndBox source, LinkEndBox target)
    {
        if (((lines.Count == 1) ? Facing(lines[0], source, target) : (AnchorOf(source, lines[0], lines[1].At), AnchorOf(target, lines[^1], lines[^2].At))) is not { } ends)
        {
            return default;
        }

        var points = ImmutableArray.CreateBuilder<DiagramPoint>(lines.Count + 1);
        points.Add(ends.Start.Position);
        for (var i = 1; i < lines.Count; i++)
        {
            points.Add(CornerOf(lines[i - 1], lines[i]));
        }

        points.Add(ends.End.Position);
        return Checked(points.MoveToImmutable());
    }

    private static DiagramPoint CornerOf(RouteLine line, RouteLine next) =>
        next.IsHorizontal ? new DiagramPoint(line.At, next.At) : new DiagramPoint(next.At, line.At);

    private static (LinkAnchor Start, LinkAnchor End)? Facing(RouteLine line, LinkEndBox source, LinkEndBox target)
    {
        var (from, to) = (source.Frame, target.Frame);
        var (isAhead, isBehind) = line.IsHorizontal ? (to.X - from.Right > Slack, from.X - to.Right > Slack) : (to.Y - from.Bottom > Slack, from.Y - to.Bottom > Slack);
        var side = line.IsHorizontal ? (isAhead ? DiagramSide.Right : DiagramSide.Left) : (isAhead ? DiagramSide.Bottom : DiagramSide.Top);
        var opposite = LinkRouting.Turn(side, 2);
        if ((isAhead == isBehind) || !source.CanLeave(side) || !target.CanLeave(opposite))
        {
            return null;
        }

        var (start, end) = (LinkEnds.At(source, side, line.At), LinkEnds.At(target, opposite, line.At));
        var (first, last) = (LinkEnds.PastLabel(source, start), LinkEnds.PastLabel(target, end));
        return LinkEnds.Passes(start, end, first, last) ? (first, last) : (start, end);
    }

    private static LinkAnchor AnchorOf(LinkEndBox box, RouteLine line, double next)
    {
        var anchor = LinkEnds.At(box, box.Port?.Side ?? SideToward(box, line.IsHorizontal, next).GetValueOrDefault(), line.At);
        var past = LinkEnds.PastLabel(box, anchor);
        return RoomTo(past, next) >= Least ? past : anchor;
    }

    private static ImmutableArray<DiagramPoint> FitBends(ImmutableArray<DiagramPoint> route, LinkEndBox source, LinkEndBox target, DiagramPoint shift)
    {
        var bends = new List<DiagramPoint>(route.Length);
        for (var i = 1; i < route.Length - 1; i++)
        {
            bends.Add(new DiagramPoint(route[i].X + shift.X, route[i].Y + shift.Y));
        }

        int count;
        do
        {
            count = bends.Count;
            Uncover(bends, source, target);
            bends.Reverse();
            Uncover(bends, target, source);
            bends.Reverse();
        }
        while (count != bends.Count);

        return count == 0 ? default : Checked([LinkEnds.Aim(source, bends[0]).Position, .. bends, LinkEnds.Aim(target, bends[^1]).Position]);
    }

    private static void Uncover(List<DiagramPoint> bends, LinkEndBox box, LinkEndBox other)
    {
        if ((bends.Count > 0) && !Holds(box.Bounds, other.Bounds))
        {
            bends.RemoveRange(0, LastThrough(bends, box, LinkEnds.Aim(other, bends[^1]).Position));
        }

        while ((bends.Count > 0) && (Distance(LinkEnds.Aim(box, bends[0]).Position, bends[0]) < Least))
        {
            bends.RemoveAt(0);
        }
    }

    private static int LastThrough(List<DiagramPoint> bends, LinkEndBox box, DiagramPoint end)
    {
        for (var i = bends.Count; i > 0; i--)
        {
            var start = bends[i - 1];
            if (LinkEnds.RunsThrough(box.Bounds, start, end))
            {
                return i;
            }

            end = start;
        }

        return 0;
    }

    private static bool Holds(DiagramRect outer, DiagramRect inner) =>
        (outer.X <= inner.X) && (outer.Y <= inner.Y) && (outer.Right >= inner.Right) && (outer.Bottom >= inner.Bottom);

    private static ImmutableArray<DiagramPoint> Checked(ImmutableArray<DiagramPoint> route) => route.All(SnapshotEditor.IsInRouteRange) ? route : default;

    private static DiagramPoint Nearest(DiagramPoint from, DiagramPoint to, DiagramPoint at)
    {
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        var square = (dx * dx) + (dy * dy);
        var ratio = square > 0 ? Math.Clamp((((at.X - from.X) * dx) + ((at.Y - from.Y) * dy)) / square, 0, 1) : 0;
        return new DiagramPoint(from.X + (dx * ratio), from.Y + (dy * ratio));
    }

    private static double Distance(DiagramPoint from, DiagramPoint to)
    {
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private readonly record struct RouteLine(bool IsHorizontal, double At);
}
