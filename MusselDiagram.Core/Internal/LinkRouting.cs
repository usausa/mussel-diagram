namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

internal sealed record PortPlacement(DiagramPortDefinition Definition, double Ratio, double? Along = null)
{
    public string Id => Definition.Id;

    public DiagramSide Side => Definition.Side;

    public double Offset => Definition.Offset;

    public DiagramPoint PositionIn(DiagramRect bounds) => LinkRouting.PortPosition(bounds, Side, Ratio, Offset, Along);
}

internal static class LinkRouting
{
    public const double DefaultStubLength = 20;

    public const double DefaultObstacleMargin = 10;

    public const double MarkerLength = 10;

    public const double TurnRadius = 10;

    public static DiagramPoint PortPosition(DiagramRect bounds, DiagramSide side, double ratio, double offset, double? along = null) => side switch
    {
        DiagramSide.Top => new(bounds.X + (along ?? (bounds.Width * ratio)), bounds.Y - offset),
        DiagramSide.Right => new(bounds.Right + offset, bounds.Y + (along ?? (bounds.Height * ratio))),
        DiagramSide.Bottom => new(bounds.X + (along ?? (bounds.Width * ratio)), bounds.Bottom + offset),
        _ => new(bounds.X - offset, bounds.Y + (along ?? (bounds.Height * ratio)))
    };

    public static ImmutableArray<PortPlacement> Place(ImmutableArray<DiagramPortDefinition> ports, DiagramBoxType? type = null)
    {
        var builder = ImmutableArray.CreateBuilder<PortPlacement>(ports.Length);
        for (var i = 0; i < ports.Length; i++)
        {
            var port = ports[i];
            var ratio = port.Ratio;
            if (ratio is null)
            {
                var before = 0;
                var count = 0;
                for (var j = 0; j < ports.Length; j++)
                {
                    if ((ports[j].Side == port.Side) && (ports[j].Ratio is null))
                    {
                        count++;
                        if (j < i)
                        {
                            before++;
                        }
                    }
                }

                ratio = (before + 1) / (double)(count + 1);
            }

            var along = (port.Row is { } row) && (port.Side is DiagramSide.Left or DiagramSide.Right)
                ? (type?.RowHeaderHeight ?? 0) + ((row + 0.5) * (type?.RowHeight ?? 20))
                : (double?)null;
            builder.Add(new PortPlacement(port, ratio.Value, along));
        }

        return builder.MoveToImmutable();
    }

    public static ImmutableArray<DiagramPort> GetPorts(DiagramRect bounds, ImmutableArray<PortPlacement> ports)
    {
        var builder = ImmutableArray.CreateBuilder<DiagramPort>(ports.Length);
        foreach (var port in ports)
        {
            var definition = port.Definition;
            builder.Add(new DiagramPort
            {
                Id = definition.Id,
                Direction = definition.Direction,
                Kind = definition.Kind,
                Side = definition.Side,
                Position = port.PositionIn(bounds),
                Label = definition.Label,
                Visibility = definition.Visibility
            });
        }

        return builder.MoveToImmutable();
    }

    public static DiagramLineForm FormOf(DiagramLinkType? linkType, DiagramLinkLook? look) => look?.Form ?? linkType?.Form ?? DiagramLineForm.Orthogonal;

    public static double RadiusOf(DiagramLinkType? linkType, DiagramLinkLook? look)
    {
        var radius = look?.CornerRadius ?? linkType?.CornerRadius ?? 0;
        if (LookValues.IsWidth(radius) && (radius > 0))
        {
            return radius;
        }

        return FormOf(linkType, look) == DiagramLineForm.Curved ? TurnRadius : 0;
    }

    public static DiagramLineJump JumpOf(DiagramLinkType? linkType, DiagramLinkLook? look) => look?.Jump ?? linkType?.Jump ?? DiagramLineJump.None;

    public static DiagramMarker SourceMarkerOf(DiagramLinkType? linkType, DiagramLinkLook? look) => look?.SourceMarker ?? linkType?.SourceMarker ?? DiagramMarker.None;

    public static DiagramMarker TargetMarkerOf(DiagramLinkType? linkType, DiagramLinkLook? look) => look?.TargetMarker ?? linkType?.TargetMarker ?? DiagramMarker.Arrow;

    public static double MarkerSizeOf(DiagramLinkType? linkType, DiagramLinkLook? look)
    {
        var size = look?.MarkerSize ?? linkType?.MarkerSize ?? MarkerLength;
        return LookValues.IsWidth(size) ? size : MarkerLength;
    }

    public static ImmutableArray<DiagramPoint> Simple(LinkAnchor start, LinkAnchor end, DiagramLinkType? linkType, DiagramLineForm form, double grid, bool turnsBack)
    {
        var stub = linkType?.StubLength ?? DefaultStubLength;
        return form switch
        {
            DiagramLineForm.Straight => [start.Position, end.Position],
            DiagramLineForm.Curved => Curve(start, end, stub),
            _ => Extend(Line(start, end, stub, 0, grid, turnsBack), start, end)
        };
    }

    public static ImmutableArray<DiagramPoint> Route(LinkAnchor start, LinkAnchor end, DiagramLinkType? linkType, DiagramLineForm form, ObstacleIndex obstacles, string sourceId, string targetId, double grid, bool turnsBack)
    {
        if (form != DiagramLineForm.Orthogonal)
        {
            return Simple(start, end, linkType, form, grid, turnsBack);
        }

        return Extend(OrthogonalRouter.Route(
            start,
            end,
            linkType?.StubLength ?? DefaultStubLength,
            linkType?.ObstacleMargin ?? DefaultObstacleMargin,
            obstacles,
            sourceId,
            targetId,
            grid,
            turnsBack), start, end);
    }

    public static ImmutableArray<DiagramPoint>? Clear(LinkAnchor start, LinkAnchor end, DiagramLinkType? linkType, ObstacleIndex obstacles, string sourceId, string targetId, double grid, bool turnsBack)
    {
        var route = OrthogonalRouter.Clear(
            start,
            end,
            linkType?.StubLength ?? DefaultStubLength,
            0,
            linkType?.ObstacleMargin ?? DefaultObstacleMargin,
            obstacles,
            sourceId,
            targetId,
            grid,
            0,
            turnsBack);
        return (route is { } clear) && !OrthogonalRouter.RunsAlong(clear, start, end) ? Extend(clear, start, end) : null;
    }

    public static bool Avoids(ImmutableArray<DiagramPoint> route, LinkAnchor start, LinkAnchor end, DiagramLinkType? linkType, ObstacleIndex obstacles, string sourceId, string targetId) =>
        OrthogonalRouter.Avoids(
            HasDepth(start, end) ? [start.Outer, .. route[1..^1], end.Outer] : route,
            start,
            end,
            obstacles,
            sourceId,
            targetId,
            linkType?.ObstacleMargin ?? DefaultObstacleMargin);

    public static double Middle(double a, double b, double grid)
    {
        var middle = (a + b) / 2;
        if (!(grid > 0))
        {
            return middle;
        }

        var first = Math.Ceiling(Math.Min(a, b) / grid) * grid;
        var last = Math.Floor(Math.Max(a, b) / grid) * grid;
        return first > last ? middle : Math.Min(Math.Max(RoundHalfUp(middle / grid) * grid, first), last);
    }

    public static double GridDown(double value, double grid) => grid > 0 ? Math.Floor(value / grid) * grid : value;

    public static double GridUp(double value, double grid) => grid > 0 ? Math.Ceiling(value / grid) * grid : value;

    public static ImmutableArray<DiagramPoint> Curve(LinkAnchor start, LinkAnchor end, double stub)
    {
        var dx = end.Position.X - start.Position.X;
        var dy = end.Position.Y - start.Position.Y;
        var distance = Math.Sqrt((dx * dx) + (dy * dy));
        var reach = Math.Min(Math.Max(stub, distance / 2), SnapshotEditor.Limit);
        return [start.Position, Reach(start, reach), Reach(end, reach), end.Position];
    }

    private static bool HasDepth(LinkAnchor start, LinkAnchor end) => (start.Depth > 0) || (end.Depth > 0);

    public static ImmutableArray<DiagramPoint> Extend(ImmutableArray<DiagramPoint> route, LinkAnchor start, LinkAnchor end) =>
        HasDepth(start, end) ? Simplify([start.Position, .. route, end.Position]) : route;

    public static DiagramPoint Reach(LinkAnchor anchor, double reach)
    {
        var along = IsHorizontal(anchor.Side) ? anchor.Position.X : anchor.Position.Y;
        return Step(anchor.Position, anchor.Side, Math.Clamp(SnapshotEditor.RouteRange - Math.Abs(along), 0, reach));
    }

    public static bool TurnsBack(LinkAnchor start, LinkAnchor end) =>
        (start.Side == Turn(end.Side, 2)) && (LinkEnds.Ahead(start.Side, start.Outer, end.Outer) < 0);

    public static (DiagramPoint Start, DiagramPoint End) Outs(LinkAnchor start, LinkAnchor end, double startStub, double endStub, double spread, double grid)
    {
        var startOut = Step(start.Outer, start.Side, startStub + spread);
        var endOut = Step(end.Outer, end.Side, endStub + spread);
        if (!(grid > 0))
        {
            return (startOut, endOut);
        }

        var startFar = Step(Further(Step(start.Outer, start.Side, startStub), start.Side, grid), start.Side, spread);
        var endFar = Step(Further(Step(end.Outer, end.Side, endStub), end.Side, grid), end.Side, spread);
        if (start.Side == end.Side)
        {
            return (startFar, endFar);
        }

        if (start.Side == Turn(end.Side, 2))
        {
            var isShort = (LinkEnds.Ahead(start.Side, start.Outer, end.Outer) > 0) && (LinkEnds.Ahead(start.Side, startFar, endFar) < 0);
            return isShort ? (startOut, endOut) : (startFar, endFar);
        }

        return (Passes(start.Side, startOut, startFar, end.Outer) ? startOut : startFar, Passes(end.Side, endOut, endFar, start.Outer) ? endOut : endFar);

        static bool Passes(DiagramSide side, DiagramPoint near, DiagramPoint far, DiagramPoint line) =>
            (LinkEnds.Ahead(side, near, line) >= 0) && (LinkEnds.Ahead(side, far, line) < 0);
    }

    private static DiagramPoint Further(DiagramPoint point, DiagramSide side, double grid) => side switch
    {
        DiagramSide.Top => point with { Y = GridDown(point.Y, grid) },
        DiagramSide.Right => point with { X = GridUp(point.X, grid) },
        DiagramSide.Bottom => point with { Y = GridUp(point.Y, grid) },
        _ => point with { X = GridDown(point.X, grid) }
    };

    public static ImmutableArray<DiagramPoint> Line(LinkAnchor start, LinkAnchor end, double stub, double spread, double grid, bool turnsBack) =>
        turnsBack ? Around(start, end, stub, spread, grid) : Orthogonal(start, end, stub, spread, grid);

    private static ImmutableArray<DiagramPoint> Around(LinkAnchor start, LinkAnchor end, double stub, double spread, double grid)
    {
        var (startOut, endOut) = Outs(start, end, stub, stub, spread, grid);
        var (from, to) = (start.Box, end.Box);
        if (IsHorizontal(start.Side))
        {
            var y = Between(from.Y, from.Bottom, to.Y, to.Bottom, stub, spread, grid);
            return Simplify([start.Outer, startOut, startOut with { Y = y }, endOut with { Y = y }, endOut, end.Outer]);
        }

        var x = Between(from.X, from.Right, to.X, to.Right, stub, spread, grid);
        return Simplify([start.Outer, startOut, startOut with { X = x }, endOut with { X = x }, endOut, end.Outer]);
    }

    private static double Between(double from, double fromEnd, double to, double toEnd, double stub, double spread, double grid)
    {
        var (low, high) = fromEnd <= to ? (fromEnd, to) : (toEnd, from);
        return high - low >= stub + (spread * 2) ? Middle(low, high, grid) : GridUp(Math.Max(fromEnd, toEnd) + stub, grid) + spread;
    }

    public static ImmutableArray<DiagramPoint> Orthogonal(LinkAnchor start, LinkAnchor end, double stub, double spread, double grid)
    {
        var (startOut, endOut) = Outs(start, end, stub, stub, spread, grid);
        var isHorizontal = IsHorizontal(start.Side);
        if (isHorizontal != IsHorizontal(end.Side))
        {
            var corner = isHorizontal ? new DiagramPoint(endOut.X, startOut.Y) : new DiagramPoint(startOut.X, endOut.Y);
            return Simplify([start.Outer, startOut, corner, endOut, end.Outer]);
        }

        if (isHorizontal)
        {
            var x = BendBetween(start.Side, end.Side, start.Outer.X, startOut.X, endOut.X, end.Outer.X, grid);
            return Simplify([start.Outer, startOut, startOut with { X = x }, endOut with { X = x }, endOut, end.Outer]);
        }

        var y = BendBetween(start.Side, end.Side, start.Outer.Y, startOut.Y, endOut.Y, end.Outer.Y, grid);
        return Simplify([start.Outer, startOut, startOut with { Y = y }, endOut with { Y = y }, endOut, end.Outer]);
    }

    private static double BendBetween(DiagramSide side, DiagramSide other, double from, double fromOut, double toOut, double to, double grid)
    {
        if (side == other)
        {
            return side is DiagramSide.Right or DiagramSide.Bottom ? Math.Max(fromOut, toOut) : Math.Min(fromOut, toOut);
        }

        var middle = Middle(fromOut, toOut, grid);
        return (middle - from) * (to - middle) > 0 ? middle : (from + to) / 2;
    }

    public static string ToPath(ImmutableArray<DiagramPoint> points, DiagramLineForm form, double sourceCut, double targetCut, double radius)
    {
        if (points.Length < 2)
        {
            return string.Empty;
        }

        var first = Cut(points[0], points[1], sourceCut);
        var last = Cut(points[^1], points[^2], targetCut);
        var writer = new PathWriter(stackalloc char[PathWriter.StartLength]);
        writer.Append('M', first);
        if ((form == DiagramLineForm.Curved) && (points.Length == 4))
        {
            writer.Append('C', points[1]);
            writer.Append(' ', points[2]);
            writer.Append(' ', last);
            return writer.Finish();
        }

        for (var i = 1; i < points.Length - 1; i++)
        {
            var corner = points[i];
            var previous = i == 1 ? first : points[i - 1];
            var next = i == points.Length - 2 ? last : points[i + 1];
            var bend = Bend(previous, corner, next, radius);
            if (bend > 0)
            {
                writer.Append('L', Cut(corner, previous, bend));
                writer.Append('Q', corner);
                writer.Append(' ', Cut(corner, next, bend));
            }
            else
            {
                writer.Append('L', corner);
            }
        }

        writer.Append('L', last);
        return writer.Finish();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Bend(DiagramPoint previous, DiagramPoint corner, DiagramPoint next, double radius) =>
        radius > 0 ? Math.Min(radius, Math.Min(Distance(previous, corner), Distance(corner, next)) / 2) : 0;

    public static (double Source, double Target) Cuts(DiagramLinkType? type, DiagramLinkLook? look = null)
    {
        var size = MarkerSizeOf(type, look);
        return (SourceMarkerOf(type, look) == DiagramMarker.None ? 0 : size, TargetMarkerOf(type, look) == DiagramMarker.None ? 0 : size);
    }

    public static double Angle(DiagramPoint from, DiagramPoint to) =>
        Math.Round(Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI, 2);

    public static string Format(double value)
    {
        Span<char> buffer = stackalloc char[PathWriter.NumberLength];
        return new string(buffer[..PathWriter.Write(buffer, value)]);
    }

    public static DiagramPoint Step(DiagramPoint point, DiagramSide side, double length) => side switch
    {
        DiagramSide.Top => point with { Y = point.Y - length },
        DiagramSide.Right => point with { X = point.X + length },
        DiagramSide.Bottom => point with { Y = point.Y + length },
        _ => point with { X = point.X - length }
    };

    public static bool IsHorizontal(DiagramSide side) => side is DiagramSide.Left or DiagramSide.Right;

    public static DiagramSide Turn(DiagramSide side, int quarters) => (DiagramSide)(((int)side + quarters) & 3);

    public static ImmutableArray<DiagramPoint> Simplify(Span<DiagramPoint> points) => [.. Compact(points)];

    public static Span<DiagramPoint> Compact(Span<DiagramPoint> points)
    {
        var count = 0;
        foreach (var point in points)
        {
            if ((count > 0) && (points[count - 1] == point))
            {
                continue;
            }

            if ((count >= 2) && IsCollinear(points[count - 2], points[count - 1], point))
            {
                points[count - 1] = point;
                continue;
            }

            points[count++] = point;
        }

        return points[..count];
    }

    public static DiagramPoint Cut(DiagramPoint end, DiagramPoint toward, double length)
    {
        if (length <= 0)
        {
            return end;
        }

        var dx = toward.X - end.X;
        var dy = toward.Y - end.Y;
        var distance = Math.Sqrt((dx * dx) + (dy * dy));
        if (distance <= 0)
        {
            return end;
        }

        var ratio = Math.Min(length, distance) / distance;
        return new DiagramPoint(end.X + (dx * ratio), end.Y + (dy * ratio));
    }

    public static double Distance(DiagramPoint from, DiagramPoint to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static double RoundHalfUp(double value)
    {
        var floor = Math.Floor(value);
        return (value - floor) >= 0.5 ? floor + 1 : floor;
    }

    private static bool IsCollinear(DiagramPoint a, DiagramPoint b, DiagramPoint c) =>
        (a.X.Equals(b.X) && b.X.Equals(c.X)) || (a.Y.Equals(b.Y) && b.Y.Equals(c.Y));
}
