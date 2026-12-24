namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct LinkAnchor(DiagramPoint Outer, DiagramSide Side, DiagramRect Box, double Depth = 0)
{
    public DiagramPoint Position => Depth > 0 ? LinkRouting.Step(Outer, Side, -Depth) : Outer;
}

internal readonly record struct LinkEndBox(DiagramRect Bounds, DiagramShape Shape, double Radius, ImmutableArray<OutlineEdge> Outline, PortPlacement? Port, ImmutableArray<LabelExtent> Labels)
{
    public double CornerRadius => LookValues.LimitRadius(Radius, Bounds.Width, Bounds.Height);

    public DiagramPoint Reference => Port?.PositionIn(Bounds) ?? Bounds.Center;

    public DiagramRect Frame => Port?.PositionIn(Bounds) is { } position ? new DiagramRect(position.X, position.Y, 0, 0) : Bounds;

    public bool CanLeave(DiagramSide side) => (Port is null) || (Port.Side == side);
}

internal static class LinkEnds
{
    private const double CornerInset = LinkRouting.MarkerLength / 2;

    private const double OutlineSlack = 0.001;

    public static (LinkAnchor Start, LinkAnchor End) Anchors(LinkEndBox source, LinkEndBox target, DiagramLineForm form, double grid, IDiagramTreeLayout? tree = null)
    {
        var (start, end) = OnOutline(source, target, form, grid, tree);
        if (source.Labels.IsEmpty && target.Labels.IsEmpty)
        {
            return (start, end);
        }

        if (form == DiagramLineForm.Straight)
        {
            return AlongLine(source, target, start, end);
        }

        var first = PastLabel(source, start);
        var last = PastLabel(target, end);
        return Passes(start, end, first, last) ? (first, last) : (start, end);
    }

    public static bool Passes(LinkAnchor start, LinkAnchor end, LinkAnchor first, LinkAnchor last) =>
        !((Room(start, end) >= 0) && (Room(first, last) < LinkRouting.MarkerLength));

    public static (LinkAnchor Start, LinkAnchor End) PastLabels(LinkEndBox source, LinkEndBox target, LinkAnchor start, LinkAnchor end, DiagramLineForm form, bool passes)
    {
        if (form == DiagramLineForm.Straight)
        {
            return AlongLine(source, target, start, end);
        }

        return passes ? (PastLabel(source, start), PastLabel(target, end)) : (start, end);
    }

    public static bool FollowsTree(IDiagramTreeLayout? tree) => tree is DiagramTreeLayout or DiagramMindMapLayout;

    public static (LinkAnchor Start, LinkAnchor End) OnOutline(LinkEndBox source, LinkEndBox target, DiagramLineForm form, double grid, IDiagramTreeLayout? tree, double spread = 0)
    {
        if ((tree is not null) && (TreeSides(tree, source.Bounds, target.Bounds) is { } flow))
        {
            return (AtMiddle(source, flow.Source), AtMiddle(target, flow.Target));
        }

        if (form != DiagramLineForm.Orthogonal)
        {
            return (Toward(source, target.Reference), Toward(target, source.Reference));
        }

        if ((Facing(source.Frame, target.Frame, grid) is { } facing) && source.CanLeave(facing.Source) && target.CanLeave(facing.Target))
        {
            var (start, end) = (At(source, facing.Source, facing.Along), At(target, facing.Target, facing.Along));
            if ((spread <= 0) || (HasRoom(source, start, spread) && HasRoom(target, end, spread)))
            {
                return (start, end);
            }
        }

        return (AtMiddle(source, SideToward(source.Bounds, target.Reference)), AtMiddle(target, SideToward(target.Bounds, source.Reference)));
    }

    public static bool AreLevel(LinkAnchor start, LinkAnchor end) =>
        (start.Side == LinkRouting.Turn(end.Side, 2)) && (Ahead(start.Side, start.Outer, end.Outer) >= 0) && (Ahead(LinkRouting.Turn(start.Side, 1), start.Outer, end.Outer) == 0);

    private static bool HasRoom(LinkEndBox box, LinkAnchor anchor, double spread) =>
        (box.Port is not null) || (RoomAlong(box, anchor) >= Math.Min(spread, RoomAlong(box, AtMiddle(box, anchor.Side))));

    public static double RoomAlong(LinkEndBox box, LinkAnchor anchor)
    {
        var isHorizontal = LinkRouting.IsHorizontal(anchor.Side);
        var along = isHorizontal ? anchor.Outer.Y : anchor.Outer.X;
        var (from, to) = isHorizontal ? Span(box.Bounds.Y, box.Bounds.Height) : Span(box.Bounds.X, box.Bounds.Width);
        return Math.Min(along - from, to - along);
    }

    public static (double Low, double High) RangeAlong(LinkEndBox box, LinkAnchor anchor, DiagramSide toward)
    {
        var isHorizontal = LinkRouting.IsHorizontal(anchor.Side);
        var along = isHorizontal ? anchor.Outer.Y : anchor.Outer.X;
        var (from, to) = isHorizontal ? Span(box.Bounds.Y, box.Bounds.Height) : Span(box.Bounds.X, box.Bounds.Width);
        var (before, after) = (Math.Min(from - along, 0), Math.Max(to - along, 0));
        return toward is DiagramSide.Right or DiagramSide.Bottom ? (before, after) : (-after, -before);
    }

    public static double RoomAcross(LinkEndBox box, DiagramPoint normal)
    {
        var center = box.Bounds.Center;
        return Math.Min(
            1 / ReachOf(box, center, new DiagramPoint(center.X + normal.X, center.Y + normal.Y)),
            1 / ReachOf(box, center, new DiagramPoint(center.X - normal.X, center.Y - normal.Y))) - CornerInset;
    }

    public static LinkAnchor Slide(LinkEndBox box, LinkAnchor anchor, DiagramSide toward, double distance)
    {
        var point = LinkRouting.Step(anchor.Outer, toward, distance);
        return At(box, anchor.Side, LinkRouting.IsHorizontal(anchor.Side) ? point.Y : point.X);
    }

    public static LinkAnchor PastLabel(LinkEndBox box, LinkAnchor anchor)
    {
        foreach (var label in box.Labels)
        {
            if (label.Side != anchor.Side)
            {
                continue;
            }

            var zone = label.In(box.Bounds);
            var point = anchor.Outer;
            if (LinkRouting.IsHorizontal(anchor.Side) ? (point.Y <= zone.Y) || (point.Y >= zone.Bottom) : (point.X <= zone.X) || (point.X >= zone.Right))
            {
                return anchor;
            }

            var outer = anchor.Side switch
            {
                DiagramSide.Top => point with { Y = zone.Y },
                DiagramSide.Right => point with { X = zone.Right },
                DiagramSide.Bottom => point with { Y = zone.Bottom },
                _ => point with { X = zone.X }
            };
            var depth = box.Port is null ? 0 : Ahead(anchor.Side, point, outer);
            return depth < 0 ? anchor : new LinkAnchor(outer, anchor.Side, Union(box.Bounds, zone), depth);
        }

        return anchor;
    }

    public static LinkAnchor Aim(LinkEndBox box, DiagramPoint toward)
    {
        var anchor = Toward(box, toward);
        var from = anchor.Position;
        var (dx, dy) = (toward.X - from.X, toward.Y - from.Y);
        var exit = Exit(box, from, dx, dy);
        return (1 - exit) * Math.Sqrt((dx * dx) + (dy * dy)) < LinkRouting.MarkerLength
            ? anchor
            : anchor with { Outer = new DiagramPoint(from.X + (dx * exit), from.Y + (dy * exit)), Depth = 0 };
    }

    private static (LinkAnchor Start, LinkAnchor End) AlongLine(LinkEndBox source, LinkEndBox target, LinkAnchor start, LinkAnchor end)
    {
        var (from, to) = (start.Position, end.Position);
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var head = Exit(source, from, dx, dy);
        var tail = Exit(target, to, -dx, -dy);
        if ((1 - head - tail) * Math.Sqrt((dx * dx) + (dy * dy)) < LinkRouting.MarkerLength)
        {
            return (start, end);
        }

        return (
            start with { Outer = new DiagramPoint(from.X + (dx * head), from.Y + (dy * head)), Depth = 0 },
            end with { Outer = new DiagramPoint(to.X - (dx * tail), to.Y - (dy * tail)), Depth = 0 });
    }

    private static double Exit(LinkEndBox box, DiagramPoint from, double dx, double dy)
    {
        var exit = 0d;
        if (box.Port is not null)
        {
            return exit;
        }

        foreach (var label in box.Labels)
        {
            var zone = label.In(box.Bounds);
            var (enterX, leaveX) = Crossing(from.X, dx, zone.X, zone.Right);
            var (enterY, leaveY) = Crossing(from.Y, dy, zone.Y, zone.Bottom);
            var leave = Math.Min(leaveX, leaveY);
            if (Math.Max(enterX, enterY) < leave)
            {
                exit = Math.Max(exit, leave);
            }
        }

        return exit;
    }

    public static bool RunsThrough(DiagramRect bounds, DiagramPoint from, DiagramPoint to)
    {
        var (enterX, leaveX) = Crossing(from.X, to.X - from.X, bounds.X, bounds.Right);
        var (enterY, leaveY) = Crossing(from.Y, to.Y - from.Y, bounds.Y, bounds.Bottom);
        return Math.Max(Math.Max(enterX, enterY), 0) < Math.Min(Math.Min(leaveX, leaveY), 1);
    }

    private static (double Enter, double Leave) Crossing(double from, double delta, double low, double high)
    {
        if (delta == 0)
        {
            return (from > low) && (from < high) ? (Double.NegativeInfinity, Double.PositiveInfinity) : (Double.PositiveInfinity, Double.NegativeInfinity);
        }

        var first = (low - from) / delta;
        var second = (high - from) / delta;
        return (Math.Min(first, second), Math.Max(first, second));
    }

    private static double? Room(LinkAnchor start, LinkAnchor end) =>
        (start.Side, end.Side) is (DiagramSide.Top, DiagramSide.Bottom) or (DiagramSide.Bottom, DiagramSide.Top) or (DiagramSide.Left, DiagramSide.Right) or (DiagramSide.Right, DiagramSide.Left)
            ? Ahead(start.Side, start.Outer, end.Outer)
            : null;

    public static double Ahead(DiagramSide side, DiagramPoint from, DiagramPoint to) => side switch
    {
        DiagramSide.Top => from.Y - to.Y,
        DiagramSide.Right => to.X - from.X,
        DiagramSide.Bottom => to.Y - from.Y,
        _ => from.X - to.X
    };

    public static DiagramRect Union(DiagramRect a, DiagramRect b)
    {
        var left = Math.Min(a.X, b.X);
        var top = Math.Min(a.Y, b.Y);
        return new DiagramRect(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
    }

    private static (DiagramSide Source, DiagramSide Target, double Along)? Facing(DiagramRect source, DiagramRect target, double grid)
    {
        if ((source.Right <= target.X) || (target.Right <= source.X))
        {
            if (Shared(Span(source.Y, source.Height), Span(target.Y, target.Height), grid) is not { } y)
            {
                return null;
            }

            return source.Right <= target.X ? (DiagramSide.Right, DiagramSide.Left, y) : (DiagramSide.Left, DiagramSide.Right, y);
        }

        if (((source.Bottom > target.Y) && (target.Bottom > source.Y)) || (Shared(Span(source.X, source.Width), Span(target.X, target.Width), grid) is not { } x))
        {
            return null;
        }

        return source.Bottom <= target.Y ? (DiagramSide.Bottom, DiagramSide.Top, x) : (DiagramSide.Top, DiagramSide.Bottom, x);
    }

    public static (double From, double To) Span(double from, double size)
    {
        var inset = Math.Min(CornerInset, size / 2);
        return (from + inset, from + size - inset);
    }

    private static double? Shared((double From, double To) a, (double From, double To) b, double grid)
    {
        var shared = (From: Math.Max(a.From, b.From), To: Math.Min(a.To, b.To));
        if (shared.From > shared.To)
        {
            return null;
        }

        return LinkRouting.Middle(shared.From, shared.To, (shared == a) || (shared == b) ? 0 : grid);
    }

    public static LinkAnchor At(LinkEndBox box, DiagramSide side, double along)
    {
        if (box.Port is { } port)
        {
            return new LinkAnchor(port.PositionIn(box.Bounds), port.Side, box.Bounds);
        }

        var bounds = box.Bounds;
        var center = bounds.Center;
        var (position, offset, half, across) = LinkRouting.IsHorizontal(side)
            ? (new DiagramPoint(side == DiagramSide.Left ? bounds.X : bounds.Right, along), along - center.Y, bounds.Height / 2, bounds.Width / 2)
            : (new DiagramPoint(along, side == DiagramSide.Top ? bounds.Y : bounds.Bottom), along - center.X, bounds.Width / 2, bounds.Height / 2);
        var ratio = Math.Min(Math.Abs(offset) / half, 1);
        var length = across * (1 + ratio);
        var depth = box.Shape switch
        {
            DiagramShape.Ellipse => across - (across * Math.Sqrt(1 - (ratio * ratio))),
            DiagramShape.Diamond => across * ratio,
            DiagramShape.Path when Reach(box, LinkRouting.Step(position, side, -length), position) is { } reach => length * (1 - reach),
            DiagramShape.Rectangle => CornerDepth(box.CornerRadius, half - Math.Min(Math.Abs(offset), half)),
            _ => 0
        };
        return new LinkAnchor(position, side, bounds, depth);
    }

    private static double CornerDepth(double radius, double distance) =>
        distance < radius ? radius - Math.Sqrt((radius * radius) - ((radius - distance) * (radius - distance))) : 0;

    private static double? Reach(LinkEndBox box, DiagramPoint from, DiagramPoint to)
    {
        var bounds = box.Bounds;
        var x = (from.X - bounds.X) / bounds.Width;
        var y = (from.Y - bounds.Y) / bounds.Height;
        var dx = (to.X - from.X) / bounds.Width;
        var dy = (to.Y - from.Y) / bounds.Height;
        double? reach = null;
        foreach (var (start, end) in box.Outline)
        {
            var before = ((start.X - x) * dy) - ((start.Y - y) * dx);
            var after = ((end.X - x) * dy) - ((end.Y - y) * dx);
            if (before * after <= 0)
            {
                var ratio = before / (before - after);
                var px = start.X + ((end.X - start.X) * ratio) - x;
                var py = start.Y + ((end.Y - start.Y) * ratio) - y;
                var distance = ((px * dx) + (py * dy)) / ((dx * dx) + (dy * dy));
                if (distance > -OutlineSlack)
                {
                    reach = Math.Max(reach ?? 0, distance);
                }
            }
        }

        return reach;
    }

    public static LinkAnchor AtMiddle(LinkEndBox box, DiagramSide side) =>
        At(box, side, LinkRouting.IsHorizontal(side) ? box.Bounds.Center.Y : box.Bounds.Center.X);

    private static LinkAnchor Toward(LinkEndBox box, DiagramPoint toward)
    {
        var side = SideToward(box.Bounds, toward);
        return Toward(box, box.Bounds.Center, toward, side) with { Side = box.Port?.Side ?? side };
    }

    public static LinkAnchor Toward(LinkEndBox box, DiagramPoint from, DiagramPoint toward, DiagramSide side)
    {
        var reach = box.Port is null ? ReachOf(box, from, toward) : 0;
        if (!(reach > 0))
        {
            return AtMiddle(box, side);
        }

        var point = new DiagramPoint(from.X + ((toward.X - from.X) / reach), from.Y + ((toward.Y - from.Y) / reach));
        return new LinkAnchor(point, SideToward(box.Bounds, point), box.Bounds);
    }

    private static double ReachOf(LinkEndBox box, DiagramPoint from, DiagramPoint toward)
    {
        var center = box.Bounds.Center;
        var (halfWidth, halfHeight) = (box.Bounds.Width / 2, box.Bounds.Height / 2);
        var (dx, dy) = ((toward.X - from.X) / halfWidth, (toward.Y - from.Y) / halfHeight);
        var (x, y) = ((from.X - center.X) / halfWidth, (from.Y - center.Y) / halfHeight);
        var reach = Math.Max(Math.Abs(dx) / (1 - (Math.Sign(dx) * x)), Math.Abs(dy) / (1 - (Math.Sign(dy) * y)));
        return box.Shape switch
        {
            DiagramShape.Ellipse => EllipseReach(dx, dy, x, y),
            DiagramShape.Diamond => DiamondReach(dx, dy, x, y),
            DiagramShape.Path when Reach(box, from, toward) is { } distance => Math.Max(reach, 1 / distance),
            DiagramShape.Rectangle => CornerReach(box, from, toward, reach),
            _ => reach
        };
    }

    private static double EllipseReach(double dx, double dy, double x, double y)
    {
        var inside = 1 - ((x * x) + (y * y));
        var ahead = (dx * x) + (dy * y);
        return (ahead + Math.Sqrt((ahead * ahead) + (((dx * dx) + (dy * dy)) * inside))) / inside;
    }

    private static double DiamondReach(double dx, double dy, double x, double y)
    {
        return Math.Max(Math.Max(Edge(1, 1), Edge(1, -1)), Math.Max(Edge(-1, 1), Edge(-1, -1)));

        double Edge(int right, int down) => ((dx * right) + (dy * down)) / (1 - ((x * right) + (y * down)));
    }

    private static double CornerReach(LinkEndBox box, DiagramPoint from, DiagramPoint toward, double reach)
    {
        var radius = box.CornerRadius;
        var center = box.Bounds.Center;
        var (dx, dy) = (toward.X - from.X, toward.Y - from.Y);
        var (x, y) = (from.X - center.X, from.Y - center.Y);
        var (exitX, exitY) = (dx + (x * reach), dy + (y * reach));
        var (cornerX, cornerY) = ((box.Bounds.Width / 2) - radius, (box.Bounds.Height / 2) - radius);
        if ((radius <= 0) || (Math.Abs(exitX) <= cornerX * reach) || (Math.Abs(exitY) <= cornerY * reach))
        {
            return reach;
        }

        cornerX = (Math.Sign(exitX) * cornerX) - x;
        cornerY = (Math.Sign(exitY) * cornerY) - y;
        var length = (dx * dx) + (dy * dy);
        var across = (dx * cornerY) - (dy * cornerX);
        return length / ((dx * cornerX) + (dy * cornerY) + Math.Sqrt(Math.Max((length * radius * radius) - (across * across), 0)));
    }

    private static DiagramSide SideToward(DiagramRect bounds, DiagramPoint toward)
    {
        var center = bounds.Center;
        var dx = toward.X - center.X;
        var dy = toward.Y - center.Y;
        return (Math.Abs(dx) * bounds.Height) >= (Math.Abs(dy) * bounds.Width)
            ? (dx >= 0 ? DiagramSide.Right : DiagramSide.Left)
            : (dy >= 0 ? DiagramSide.Bottom : DiagramSide.Top);
    }

    private static (DiagramSide Source, DiagramSide Target)? TreeSides(IDiagramTreeLayout tree, DiagramRect source, DiagramRect target) => tree switch
    {
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Right } => (DiagramSide.Right, DiagramSide.Left),
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Left } => (DiagramSide.Left, DiagramSide.Right),
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Up } => (DiagramSide.Top, DiagramSide.Bottom),
        DiagramTreeLayout => (DiagramSide.Bottom, DiagramSide.Top),
        DiagramMindMapLayout => target.Center.X < source.Center.X ? (DiagramSide.Left, DiagramSide.Right) : (DiagramSide.Right, DiagramSide.Left),
        _ => null
    };
}
