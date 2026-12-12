namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Globalization;
using System.Text;

internal readonly record struct LinkAnchor(DiagramPoint Position, DiagramSide Side);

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

    public static ImmutableArray<DiagramPort> GetPorts(DiagramBox box, ImmutableArray<PortPlacement> ports)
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
                Position = port.PositionIn(box.Bounds),
                Label = definition.Label,
                Visibility = definition.Visibility
            });
        }

        return builder.MoveToImmutable();
    }

    public static (LinkAnchor Start, LinkAnchor End) Anchors(DiagramRect source, PortPlacement? sourcePort, DiagramRect target, PortPlacement? targetPort, IDiagramTreeLayout? tree = null)
    {
        var sourceToward = targetPort?.PositionIn(target) ?? target.Center;
        var targetToward = sourcePort?.PositionIn(source) ?? source.Center;
        var sides = tree is null ? null : TreeSides(tree, source, target);
        return (Anchor(source, sourcePort, sourceToward, sides?.Source), Anchor(target, targetPort, targetToward, sides?.Target));
    }

    public static LinkAnchor Anchor(DiagramRect bounds, PortPlacement? port, DiagramPoint toward, DiagramSide? fixedSide = null)
    {
        if (port is not null)
        {
            return new LinkAnchor(port.PositionIn(bounds), port.Side);
        }

        var center = bounds.Center;
        var dx = toward.X - center.X;
        var dy = toward.Y - center.Y;
        var side = fixedSide ?? ((Math.Abs(dx) * bounds.Height) >= (Math.Abs(dy) * bounds.Width)
            ? (dx >= 0 ? DiagramSide.Right : DiagramSide.Left)
            : (dy >= 0 ? DiagramSide.Bottom : DiagramSide.Top));
        return new LinkAnchor(PortPosition(bounds, side, 0.5, 0), side);
    }

    public static (DiagramSide Source, DiagramSide Target)? TreeSides(IDiagramTreeLayout tree, DiagramRect source, DiagramRect target) => tree switch
    {
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Right } => (DiagramSide.Right, DiagramSide.Left),
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Left } => (DiagramSide.Left, DiagramSide.Right),
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Up } => (DiagramSide.Top, DiagramSide.Bottom),
        DiagramTreeLayout => (DiagramSide.Bottom, DiagramSide.Top),
        DiagramMindMapLayout => target.Center.X < source.Center.X ? (DiagramSide.Left, DiagramSide.Right) : (DiagramSide.Right, DiagramSide.Left),
        _ => null
    };

    public static DiagramLineForm FormOf(DiagramLinkType? linkType, DiagramLinkLook? look) => look?.Form ?? linkType?.Form ?? DiagramLineForm.Orthogonal;

    public static double RadiusOf(DiagramLinkType? linkType, DiagramLinkLook? look)
    {
        var radius = look?.CornerRadius ?? linkType?.CornerRadius ?? 0;
        return LookValues.IsWidth(radius) ? radius : 0;
    }

    public static DiagramMarker SourceMarkerOf(DiagramLinkType? linkType, DiagramLinkLook? look) => look?.SourceMarker ?? linkType?.SourceMarker ?? DiagramMarker.None;

    public static DiagramMarker TargetMarkerOf(DiagramLinkType? linkType, DiagramLinkLook? look) => look?.TargetMarker ?? linkType?.TargetMarker ?? DiagramMarker.Arrow;

    public static ImmutableArray<DiagramPoint> Simple(LinkAnchor start, LinkAnchor end, DiagramLinkType? linkType, DiagramLineForm form, double grid)
    {
        var stub = linkType?.StubLength ?? DefaultStubLength;
        return form switch
        {
            DiagramLineForm.Straight => [start.Position, end.Position],
            DiagramLineForm.Curved => Curve(start, end, stub),
            _ => Orthogonal(start, end, stub, grid)
        };
    }

    public static ImmutableArray<DiagramPoint> Route(LinkAnchor start, LinkAnchor end, DiagramLinkType? linkType, DiagramLineForm form, ObstacleIndex obstacles, DiagramBox source, DiagramBox target, double grid)
    {
        if (form != DiagramLineForm.Orthogonal)
        {
            return Simple(start, end, linkType, form, grid);
        }

        return OrthogonalRouter.Route(
            start,
            end,
            linkType?.StubLength ?? DefaultStubLength,
            linkType?.ObstacleMargin ?? DefaultObstacleMargin,
            obstacles,
            source.Id,
            target.Id,
            source.Bounds,
            target.Bounds,
            grid);
    }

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

    private static DiagramPoint Reach(LinkAnchor anchor, double reach)
    {
        var along = IsHorizontal(anchor.Side) ? anchor.Position.X : anchor.Position.Y;
        return Step(anchor.Position, anchor.Side, Math.Clamp(SnapshotEditor.RouteRange - Math.Abs(along), 0, reach));
    }

    public static ImmutableArray<DiagramPoint> Orthogonal(LinkAnchor start, LinkAnchor end, double stub, double grid)
    {
        var startOut = Step(start.Position, start.Side, stub);
        var endOut = Step(end.Position, end.Side, stub);
        var points = new List<DiagramPoint>(8) { start.Position, startOut };
        var startHorizontal = IsHorizontal(start.Side);
        var endHorizontal = IsHorizontal(end.Side);
        if (startHorizontal && endHorizontal)
        {
            var middle = Middle(startOut.X, endOut.X, grid);
            points.Add(startOut with { X = middle });
            points.Add(endOut with { X = middle });
        }
        else if (!startHorizontal && !endHorizontal)
        {
            var middle = Middle(startOut.Y, endOut.Y, grid);
            points.Add(startOut with { Y = middle });
            points.Add(endOut with { Y = middle });
        }
        else if (startHorizontal)
        {
            points.Add(new DiagramPoint(endOut.X, startOut.Y));
        }
        else
        {
            points.Add(new DiagramPoint(startOut.X, endOut.Y));
        }

        points.Add(endOut);
        points.Add(end.Position);
        return Simplify(points);
    }

    public static string ToPath(ImmutableArray<DiagramPoint> points, DiagramLineForm form, double sourceCut, double targetCut, double radius)
    {
        if (points.Length < 2)
        {
            return string.Empty;
        }

        var first = Cut(points[0], points[1], sourceCut);
        var last = Cut(points[^1], points[^2], targetCut);
        var builder = new StringBuilder();
        Append(builder, 'M', first);
        if ((form == DiagramLineForm.Curved) && (points.Length == 4))
        {
            Append(builder, 'C', points[1]);
            builder.Append(' ');
            Append(builder, null, points[2]);
            builder.Append(' ');
            Append(builder, null, last);
            return builder.ToString();
        }

        for (var i = 1; i < points.Length - 1; i++)
        {
            var corner = points[i];
            var previous = i == 1 ? first : points[i - 1];
            var next = i == points.Length - 2 ? last : points[i + 1];
            var bend = radius > 0 ? Math.Min(radius, Math.Min(Distance(previous, corner), Distance(corner, next)) / 2) : 0;
            if (bend > 0)
            {
                Append(builder, 'L', Cut(corner, previous, bend));
                Append(builder, 'Q', corner);
                builder.Append(' ');
                Append(builder, null, Cut(corner, next, bend));
            }
            else
            {
                Append(builder, 'L', corner);
            }
        }

        Append(builder, 'L', last);
        return builder.ToString();
    }

    public static (double Source, double Target) Cuts(DiagramLinkType? type, DiagramLinkLook? look = null) =>
        (SourceMarkerOf(type, look) == DiagramMarker.None ? 0 : MarkerLength, TargetMarkerOf(type, look) == DiagramMarker.None ? 0 : MarkerLength);

    public static double Angle(DiagramPoint from, DiagramPoint to) =>
        Math.Round(Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI, 2);

    public static string Format(double value)
    {
        Span<char> buffer = stackalloc char[24];
        return new string(buffer[..Write(buffer, value)]);
    }

    public static DiagramPoint Step(DiagramPoint point, DiagramSide side, double length) => side switch
    {
        DiagramSide.Top => point with { Y = point.Y - length },
        DiagramSide.Right => point with { X = point.X + length },
        DiagramSide.Bottom => point with { Y = point.Y + length },
        _ => point with { X = point.X - length }
    };

    public static bool IsHorizontal(DiagramSide side) => side is DiagramSide.Left or DiagramSide.Right;

    public static ImmutableArray<DiagramPoint> Simplify(List<DiagramPoint> points)
    {
        var builder = ImmutableArray.CreateBuilder<DiagramPoint>(points.Count);
        foreach (var point in points)
        {
            if ((builder.Count > 0) && (builder[^1] == point))
            {
                continue;
            }

            if ((builder.Count >= 2) && IsCollinear(builder[^2], builder[^1], point))
            {
                builder[^1] = point;
                continue;
            }

            builder.Add(point);
        }

        return builder.ToImmutable();
    }

    private static DiagramPoint Cut(DiagramPoint end, DiagramPoint toward, double length)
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

    private static double Distance(DiagramPoint from, DiagramPoint to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static void Append(StringBuilder builder, char? command, DiagramPoint point)
    {
        if (command is { } value)
        {
            builder.Append(value);
        }

        Span<char> buffer = stackalloc char[24];
        builder.Append(buffer[..Write(buffer, point.X)]);
        builder.Append(',');
        builder.Append(buffer[..Write(buffer, point.Y)]);
    }

    private static double RoundHalfUp(double value)
    {
        var floor = Math.Floor(value);
        return (value - floor) >= 0.5 ? floor + 1 : floor;
    }

    private static int Write(Span<char> buffer, double value)
    {
        int written;
        if (!(Math.Abs(value) < 1e15))
        {
            (Math.Floor((value * 100) + 0.5) / 100).TryFormat(buffer, out written, default, CultureInfo.InvariantCulture);
            return written;
        }

        var scaled = (long)Math.Floor((value * 100) + 0.5);
        var length = 0;
        if (scaled < 0)
        {
            buffer[length++] = '-';
            scaled = -scaled;
        }

        (scaled / 100).TryFormat(buffer[length..], out written, default, CultureInfo.InvariantCulture);
        length += written;
        var fraction = (int)(scaled % 100);
        if (fraction != 0)
        {
            buffer[length++] = '.';
            buffer[length++] = (char)('0' + (fraction / 10));
            if ((fraction % 10) != 0)
            {
                buffer[length++] = (char)('0' + (fraction % 10));
            }
        }

        return length;
    }

    private static bool IsCollinear(DiagramPoint a, DiagramPoint b, DiagramPoint c) =>
        (a.X.Equals(b.X) && b.X.Equals(c.X)) || (a.Y.Equals(b.Y) && b.Y.Equals(c.Y));
}
