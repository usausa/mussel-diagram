namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.InteropServices;

internal sealed class LaneShift
{
    public const double Spacing = 10;

    private readonly LinkLane lane;

    private readonly DiagramLineForm form;

    private readonly double grid;

    private readonly double stub;

    private readonly double margin;

    private readonly double offset;

    private readonly double spacing;

    private readonly DiagramPoint bend;

    private readonly LaneRail rail;

    private readonly bool isHeld;

    private readonly bool turnsBack;

    private readonly Join fromJoin;

    private readonly Join toJoin;

    private readonly LinkAnchor from;

    private readonly LinkAnchor to;

    private readonly LinkAnchor first;

    private readonly LinkAnchor last;

    public LaneShift(LinkLane lane, LinkEndBox source, LinkEndBox target, DiagramLinkType? type, DiagramLineForm form, double grid, IDiagramTreeLayout? tree, bool turnsBack = false)
    {
        this.lane = lane;
        this.turnsBack = turnsBack;
        this.form = form;
        this.grid = grid;
        stub = type?.StubLength ?? LinkRouting.DefaultStubLength;
        margin = type?.ObstacleMargin ?? LinkRouting.DefaultObstacleMargin;
        fromJoin = JoinOf(lane.Reversed ? target : source);
        toJoin = JoinOf(lane.Reversed ? source : target);
        var isFree = (fromJoin != Join.Fixed) && (toJoin != Join.Fixed);
        var spread = Spacing * (lane.Set.Ends.Length - 1) / 2;
        var (start, end) = LinkEnds.OnOutline(source, target, form, grid, tree, isFree ? spread : 0);
        if (lane.Reversed)
        {
            (source, target, start, end) = (target, source, end, start);
        }

        LaneShift? whole = null;
        if ((form == DiagramLineForm.Orthogonal) && lane.Ends.IsHalf && !LinkEnds.AreLevel(start, end) && (lane.Set.Ends.IndexOf(default) is >= 0 and var index))
        {
            whole = new LaneShift(lane with { Index = index, Reversed = false }, source with { Port = null }, target with { Port = null }, type, form, grid, null);
            start = (fromJoin == Join.Slide) && (whole.from.Side == start.Side) ? whole.from : start;
            end = (toJoin == Join.Slide) && (whole.to.Side == end.Side) ? whole.to : end;
        }

        (from, to) = (start, end);

        var passes = LinkEnds.Passes(start, end, LinkEnds.PastLabel(source, start), LinkEnds.PastLabel(target, end));
        (From, To) = LinkEnds.PastLabels(source, target, start, end, form, passes);
        if ((form == DiagramLineForm.Orthogonal) || LinkEnds.FollowsTree(tree))
        {
            var isHorizontal = LinkRouting.IsHorizontal(start.Side);
            var isStraight = (form != DiagramLineForm.Orthogonal) || (LinkRouting.Line(From, To, stub, 0, grid, turnsBack).Length == 2);
            var turns = !isStraight && (start.Side != end.Side);
            var (startSide, endSide) = (LinkRouting.Turn(start.Side, -1), LinkRouting.Turn(end.Side, 1));
            var room = Math.Max(0, Math.Min(
                fromJoin == Join.Slide ? LinkEnds.RoomAlong(source, start) : Double.PositiveInfinity,
                toJoin == Join.Slide ? LinkEnds.RoomAlong(target, end) : Double.PositiveInfinity));
            var places = lane.Set.HasPort ? PlacesAlong(source, target, start, end) : [];
            if (lane.Set.HasPort && (!isStraight || !lane.Ends.HasPort))
            {
                AddLevels(places, source, target, start, end, spread);
            }

            rail = new LaneRail(-room, room, places);
            spacing = Math.Min(SpacingOf(turns || (isStraight != isHorizontal) ? 1 : 0, turns || (isStraight == isHorizontal) ? 1 : 0), whole?.spacing ?? Double.PositiveInfinity);
            Spread = SpreadOf();
            isHeld = isStraight && !isFree && (rail.Settle(lane.Index, 0, spacing) == 0);
            offset = isHeld ? Nominal(lane.Index) : rail.Settle(lane.Index, isStraight && !isFree ? 0 : Nominal(lane.Index), spacing);
            if (isHeld)
            {
                (fromJoin, toJoin) = (Join.Fixed, Join.Fixed);
            }

            start = fromJoin == Join.Slide ? LinkEnds.Slide(source, start, startSide, offset) : start;
            end = toJoin == Join.Slide ? LinkEnds.Slide(target, end, endSide, offset) : end;
            bend = BendOf(NormalOf(From.Position, To.Position));
        }
        else
        {
            var (head, tail) = (source.Reference, target.Reference);
            var normal = NormalOf(head, tail);
            var room = Math.Max(0, Math.Min(
                fromJoin == Join.Slide ? LinkEnds.RoomAcross(source, normal) : Double.PositiveInfinity,
                toJoin == Join.Slide ? LinkEnds.RoomAcross(target, normal) : Double.PositiveInfinity));
            if ((fromJoin, toJoin) != (Join.Fixed, Join.Fixed))
            {
                var weight = fromJoin == toJoin ? 1 : 0.5;
                rail = new LaneRail(-room, room, lane.Set.HasPort ? PlacesAcross(source, target, normal) : []);
                spacing = SpacingOf(Math.Abs(normal.X) * weight, Math.Abs(normal.Y) * weight);
                Spread = SpreadOf();
                offset = rail.Settle(lane.Index, Nominal(lane.Index), spacing);
            }

            head = fromJoin == Join.Slide ? Along(head, normal, offset) : head;
            tail = toJoin == Join.Slide ? Along(tail, normal, offset) : tail;
            start = fromJoin == Join.Slide ? LinkEnds.Toward(source, head, tail, start.Side) : start;
            end = toJoin == Join.Slide ? LinkEnds.Toward(target, tail, head, end.Side) : end;
            if (form == DiagramLineForm.Curved)
            {
                start = fromJoin == Join.Slide ? BesidePorts(source, start, LinkRouting.Turn(start.Side, -1), static x => x.From) : start;
                end = toJoin == Join.Slide ? BesidePorts(target, end, LinkRouting.Turn(end.Side, 1), static x => x.To) : end;
            }

            bend = BendOf(normal);
        }

        (first, last) = LinkEnds.PastLabels(source, target, start, end, form, passes);
    }

    private enum Join
    {
        Fixed,
        Slide,
        Branch
    }

    public LinkAnchor From { get; }

    public LinkAnchor To { get; }

    public double Spread { get; }

    public LinkAnchor Start => lane.Reversed ? last : first;

    public LinkAnchor End => lane.Reversed ? first : last;

    public (LinkAnchor Start, LinkAnchor End) Plain => lane.Reversed ? (To, From) : (From, To);

    public bool HidesLane => (fromJoin != Join.Slide) && (toJoin != Join.Slide);

    public ImmutableArray<DiagramPoint> Simple()
    {
        if (form == DiagramLineForm.Orthogonal)
        {
            return Lay(LinkRouting.Line(From, To, stub, Spread, grid, turnsBack));
        }

        if (form == DiagramLineForm.Straight)
        {
            return InOrder(Follow([first.Position, last.Position], first.Position, last.Position));
        }

        return InOrder(Bend(LinkRouting.Curve(first, last, stub)));
    }

    public ImmutableArray<DiagramPoint> Route(ObstacleIndex obstacles, string sourceId, string targetId, LaneRoutes routes, RouteSpacing? space)
    {
        if (form != DiagramLineForm.Orthogonal)
        {
            return Simple();
        }

        if (isHeld && (Straight(obstacles, sourceId, targetId) is { } straight))
        {
            return Lay(straight);
        }

        var path = routes.Find(RouteOf(sourceId, targetId), lane.Ends, this, obstacles, space);
        return Lay(path.Points, path.Ratios);
    }

    private LaneRoute RouteOf(string sourceId, string targetId)
    {
        var (fromId, toId) = lane.Reversed ? (targetId, sourceId) : (sourceId, targetId);
        return new LaneRoute(From, To, stub, margin, Spread, grid, fromId, toId, turnsBack);
    }

    public bool Crosses(LanePath path, LaneRoute route, ObstacleIndex obstacles)
    {
        var ends = lane.Set.Ends;
        var found = new List<DiagramRect>();
        var (leaves, enters) = (!OrthogonalRouter.Crosses(path.Points, From.Box), !OrthogonalRouter.Crosses(path.Points, To.Box));
        for (var i = 0; i < ends.Length; i++)
        {
            if (ends[i] != lane.Ends)
            {
                continue;
            }

            var distance = rail.Settle(i, Nominal(i), spacing);
            var points = Displace(path.Points, EndOf(From, fromJoin, LinkRouting.Turn(From.Side, -1), distance), EndOf(To, toJoin, LinkRouting.Turn(To.Side, 1), distance), distance, path.Ratios);
            if ((leaves && OrthogonalRouter.Crosses(points, From.Box)) || (enters && OrthogonalRouter.Crosses(points, To.Box)))
            {
                return true;
            }

            for (var j = 1; j < points.Length; j++)
            {
                found.Clear();
                obstacles.Query(LinkEnds.Union(new DiagramRect(points[j - 1].X, points[j - 1].Y, 0, 0), new DiagramRect(points[j].X, points[j].Y, 0, 0)), route.FromId, route.ToId, found);
                if (found.Exists(x => OrthogonalRouter.Crosses([points[j - 1], points[j]], x)))
                {
                    return true;
                }
            }
        }

        return false;

        static DiagramPoint EndOf(LinkAnchor anchor, Join join, DiagramSide side, double distance) =>
            join == Join.Slide ? LinkRouting.Step(anchor.Outer, side, distance) : anchor.Outer;
    }

    public LanePath? Narrowed(ImmutableArray<DiagramPoint> points, LaneRoute route, ObstacleIndex obstacles)
    {
        if (points.Length < 2)
        {
            return null;
        }

        ReadOnlySpan<(double Beyond, bool AvoidsEnds)> ways = [(0, false), (Spread, false), (0, true)];
        foreach (var (beyond, avoidsEnds) in ways)
        {
            var path = Narrow(points, route, obstacles, beyond, avoidsEnds);
            if (!Crosses(path, route, obstacles))
            {
                return path;
            }
        }

        return null;
    }

    private LanePath Narrow(ImmutableArray<DiagramPoint> points, LaneRoute route, ObstacleIndex obstacles, double beyond, bool avoidsEnds)
    {
        var count = points.Length - 1;
        var rooms = new double[count];
        var found = new List<DiagramRect>();
        for (var i = 0; i < count; i++)
        {
            var (a, b) = (points[i], points[i + 1]);
            var isLevel = a.Y.Equals(b.Y);
            var area = new DiagramRect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
            var reach = Spread + margin;
            found.Clear();
            obstacles.Query(isLevel ? new DiagramRect(area.X - beyond, area.Y - reach, area.Width + (beyond * 2), reach * 2) : new DiagramRect(area.X - reach, area.Y - beyond, reach * 2, area.Height + (beyond * 2)), route.FromId, route.ToId, found);
            var isInner = (i > 0) && (i < count - 1);
            if (isInner || (avoidsEnds && (i > 0)))
            {
                found.Add(From.Box);
            }

            if (isInner || (avoidsEnds && (i < count - 1)))
            {
                found.Add(To.Box);
            }

            rooms[i] = Spread;
            foreach (var rect in found)
            {
                var ahead = isLevel ? Math.Max(rect.X - area.Right, area.X - rect.Right) : Math.Max(rect.Y - area.Bottom, area.Y - rect.Bottom);
                var distance = isLevel ? Math.Max(rect.Y - a.Y, a.Y - rect.Bottom) : Math.Max(rect.X - a.X, a.X - rect.Right);
                if ((ahead >= beyond) || (distance < ahead))
                {
                    continue;
                }

                rooms[i] = Math.Min(rooms[i], Math.Max(0, distance - Math.Min(margin, distance / 2)));
            }
        }

        if (count > 2)
        {
            rooms[1] = Math.Min(rooms[1], Spare(LinkEnds.Ahead(From.Side, points[0], points[1])));
            rooms[^2] = Math.Min(rooms[^2], Spare(LinkEnds.Ahead(To.Side, points[^1], points[^2])));
        }

        for (var i = 1; i < count - 1; i++)
        {
            if (Heading(points[i - 1], points[i]) == LinkRouting.Turn(Heading(points[i + 1], points[i + 2]), 2))
            {
                var room = (Math.Abs(points[i + 1].X - points[i].X) + Math.Abs(points[i + 1].Y - points[i].Y)) / 4;
                rooms[i - 1] = Math.Min(rooms[i - 1], room);
                rooms[i + 1] = Math.Min(rooms[i + 1], room);
            }
        }

        return new LanePath(points, [.. rooms.Select(x => Math.Clamp(x / Spread, 0, 1))]);
    }

    public ImmutableArray<DiagramPoint>? Clear(ObstacleIndex obstacles, string sourceId, string targetId, LaneRoutes routes, RouteSpacing? space)
    {
        var route = RouteOf(sourceId, targetId);
        if (!isHeld && routes.TryFind(route, lane.Ends, obstacles, out var path))
        {
            return Lay(path.Points, path.Ratios);
        }

        if (Straight(obstacles, sourceId, targetId) is not { } clear)
        {
            return null;
        }

        if (!isHeld && Crosses(new LanePath(clear, default), route, obstacles))
        {
            return null;
        }

        return Lay(isHeld ? clear : routes.Keep(new LanePath(clear, default), route, lane.Ends, this, obstacles, space).Points);
    }

    private ImmutableArray<DiagramPoint>? Straight(ObstacleIndex obstacles, string sourceId, string targetId) =>
        OrthogonalRouter.Clear(From, To, stub, Spread, isHeld ? margin : margin + Spread, obstacles, sourceId, targetId, grid, stub + Spread, turnsBack);

    public ImmutableArray<DiagramPoint> Shift(ImmutableArray<DiagramPoint> route)
    {
        var points = LinkRouting.Simplify([.. route]);
        var start = fromJoin == Join.Slide ? first.Position : points[0];
        var end = toJoin == Join.Slide ? last.Position : points[^1];
        return InOrder((form == DiagramLineForm.Orthogonal) && IsSquare(points) ? Displace(points, start, end, offset, default) : Follow(points, start, end));
    }

    public ImmutableArray<DiagramPoint> Adopt(ImmutableArray<DiagramPoint> route) => Shift(InOrder(route));

    private static DiagramPoint Along(DiagramPoint point, DiagramPoint direction, double distance) =>
        new(point.X + (direction.X * distance), point.Y + (direction.Y * distance));

    private static DiagramPoint NormalOf(DiagramPoint from, DiagramPoint to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        return length > 0 ? new DiagramPoint(dy / length, -dx / length) : new DiagramPoint(0, -1);
    }

    private static DiagramPoint Aside(DiagramPoint point, DiagramSide heading, double distance) =>
        LinkRouting.Step(point, LinkRouting.Turn(heading, -1), distance);

    private static DiagramSide Heading(DiagramPoint from, DiagramPoint to)
    {
        if (from.X.Equals(to.X))
        {
            return to.Y >= from.Y ? DiagramSide.Bottom : DiagramSide.Top;
        }

        return to.X > from.X ? DiagramSide.Right : DiagramSide.Left;
    }

    private Join JoinOf(LinkEndBox box)
    {
        if (box.Port is null)
        {
            return Join.Slide;
        }

        return lane.IsShared ? Join.Branch : Join.Fixed;
    }

    private static double? PlaceOn(LinkEndBox box, LinkAnchor anchor, DiagramSide toward, PortPlacement port) =>
        port.Side == anchor.Side ? LinkEnds.Ahead(toward, anchor.Outer, port.PositionIn(box.Bounds)) : null;

    private static double? PlaceAcross(LinkEndBox box, DiagramPoint normal, PortPlacement port)
    {
        var position = port.PositionIn(box.Bounds);
        return ((position.X - box.Reference.X) * normal.X) + ((position.Y - box.Reference.Y) * normal.Y);
    }

    private List<(int Index, double Place)> PlacesAlong(LinkEndBox source, LinkEndBox target, LinkAnchor start, LinkAnchor end)
    {
        var (startSide, endSide) = (LinkRouting.Turn(start.Side, -1), LinkRouting.Turn(end.Side, 1));
        return PlacesOf(x => PlaceOn(source, start, startSide, x), x => PlaceOn(target, end, endSide, x));
    }

    private List<(int Index, double Place)> PlacesAcross(LinkEndBox source, LinkEndBox target, DiagramPoint normal) =>
        PlacesOf(x => PlaceAcross(source, normal, x), x => PlaceAcross(target, normal, x));

    private List<(int Index, double Place)> PlacesOf(Func<PortPlacement, double?> fromPlace, Func<PortPlacement, double?> toPlace)
    {
        var places = new List<(int, double)>();
        var ends = lane.Set.Ends;
        for (var i = 0; i < ends.Length; i++)
        {
            if ((fromJoin == Join.Slide) && (ends[i].From is { } fromPort) && (fromPlace(fromPort) is { } start))
            {
                places.Add((i, start));
            }

            if ((toJoin == Join.Slide) && (ends[i].To is { } toPort) && (toPlace(toPort) is { } end))
            {
                places.Add((i, end));
            }
        }

        return places;
    }

    private void AddLevels(List<(int Index, double Place)> places, LinkEndBox source, LinkEndBox target, LinkAnchor start, LinkAnchor end, double spread)
    {
        var ends = lane.Set.Ends;
        for (var i = 0; i < ends.Length; i++)
        {
            if ((i == lane.Index) || !ends[i].IsHalf)
            {
                continue;
            }

            var other = lane with { Index = i, Reversed = false };
            var (head, tail) = (source with { Port = ends[i].From }, target with { Port = ends[i].To });
            var anchors = LinkEnds.OnOutline(head, tail, DiagramLineForm.Orthogonal, grid, null, other.IsShared ? spread : 0);
            if (!LinkEnds.AreLevel(anchors.Start, anchors.End))
            {
                continue;
            }

            var shift = new LaneShift(other, head, tail, null, DiagramLineForm.Orthogonal, grid, null);
            if ((fromJoin == Join.Slide) && (head.Port is null) && (shift.first.Side == start.Side))
            {
                places.Add((i, LinkEnds.Ahead(LinkRouting.Turn(start.Side, -1), start.Outer, shift.first.Outer)));
            }

            if ((toJoin == Join.Slide) && (tail.Port is null) && (shift.last.Side == end.Side))
            {
                places.Add((i, LinkEnds.Ahead(LinkRouting.Turn(end.Side, 1), end.Outer, shift.last.Outer)));
            }
        }
    }

    private LinkAnchor BesidePorts(LinkEndBox box, LinkAnchor anchor, DiagramSide toward, Func<LaneEnds, PortPlacement?> portOf)
    {
        var ends = lane.Set.Ends;
        var places = new List<(int, double)>();
        for (var i = 0; i < ends.Length; i++)
        {
            if ((portOf(ends[i]) is { } port) && (PlaceOn(box, anchor, toward, port) is { } place))
            {
                places.Add((i, place));
            }
        }

        var (low, high) = LinkEnds.RangeAlong(box, anchor, toward);
        var side = new LaneRail(low, high, places);
        return LinkEnds.Slide(box, anchor, toward, side.Settle(lane.Index, 0, side.Narrow(Spacing, ends.Length - 1)));
    }

    private double SpacingOf(double x, double y) =>
        rail.Narrow(Math.Max(Spacing, Math.Min(x > 0 ? lane.Set.Width / x : Double.PositiveInfinity, y > 0 ? lane.Set.Height / y : Double.PositiveInfinity)), lane.Set.Ends.Length - 1);

    private double SpreadOf()
    {
        var ends = lane.Set.Ends;
        var spread = Nominal(0);
        for (var i = 0; (rail.Places.Count > 0) && (i < ends.Length); i++)
        {
            if (ends[i] == lane.Ends)
            {
                spread = Math.Max(spread, Math.Abs(rail.Settle(i, Nominal(i), spacing)));
            }
        }

        return spread;
    }

    private double Nominal(int index) => spacing * (lane.Set.Ends.Length - 1 - (2 * index)) / 2;

    private ImmutableArray<DiagramPoint> Bend(ImmutableArray<DiagramPoint> curve)
    {
        if ((fromJoin, toJoin) == (Join.Branch, Join.Branch))
        {
            return [curve[0], Along(curve[1], bend, 4d / 3), Along(curve[2], bend, 4d / 3), curve[3]];
        }

        var normal = NormalOf(new DiagramPoint(curve[0].X + curve[1].X, curve[0].Y + curve[1].Y), new DiagramPoint(curve[2].X + curve[3].X, curve[2].Y + curve[3].Y));
        var (head, tail) = (LinkRouting.Step(default, first.Side, 1), LinkRouting.Step(default, last.Side, 1));
        var headAcross = (head.X * normal.X) + (head.Y * normal.Y);
        var tailAcross = (tail.X * normal.X) + (tail.Y * normal.Y);
        var ahead = ((head.Y - tail.Y) * normal.X) - ((head.X - tail.X) * normal.Y);
        var across = (headAcross * headAcross) + (tailAcross * tailAcross);
        var bulge = across > 1E-9 ? offset * (2 - ahead) * 4 / 3 / across : 0;
        return [curve[0], Further(first, bulge * headAcross), Further(last, bulge * tailAcross), curve[3]];

        DiagramPoint Further(LinkAnchor anchor, double distance)
        {
            var reach = LinkEnds.Ahead(anchor.Side, anchor.Position, anchor == first ? curve[1] : curve[2]);
            return LinkRouting.Reach(anchor, reach + Math.Clamp(distance, -reach / 2, Math.Abs(offset) * 2));
        }
    }

    private DiagramPoint BendOf(DiagramPoint normal) =>
        (fromJoin, toJoin) == (Join.Branch, Join.Branch) ? new DiagramPoint(normal.X * offset, normal.Y * offset) : default;

    private ImmutableArray<DiagramPoint> InOrder(ImmutableArray<DiagramPoint> route) => lane.Reversed ? [.. route.Reverse()] : route;

    private ImmutableArray<DiagramPoint> Lay(ImmutableArray<DiagramPoint> route, ImmutableArray<double> ratios = default) =>
        InOrder(LinkRouting.Extend(Displace(route, first.Outer, last.Outer, offset, ratios), first, last));

    private ImmutableArray<DiagramPoint> Displace(ImmutableArray<DiagramPoint> route, DiagramPoint start, DiagramPoint end, double distance, ImmutableArray<double> ratios)
    {
        var count = route.Length - 1;
        if (count == 0)
        {
            return LinkRouting.Simplify([start, end]);
        }

        var head = LinkEnds.Ahead(From.Side, route[0], route[1]);
        var tail = LinkEnds.Ahead(To.Side, route[^1], route[^2]);
        var isPlain = ratios.IsDefault;
        var ratio = isPlain ? RatioOf(route, head, tail) : 0;
        var points = new List<DiagramPoint>(route.Length + 4) { start };
        if (isPlain && (count == 1) && (LinkEnds.Ahead(LinkRouting.Turn(From.Side, -1), start, end) is var step) && (step != 0) && (fromJoin != Join.Branch) && (toJoin != Join.Branch))
        {
            var across = LinkRouting.Turn(From.Side, step > 0 ? -1 : 1);
            var middle = Aside(LinkRouting.Step(start, From.Side, head / 2), across, distance);
            points.Add(middle);
            points.Add(LinkRouting.Step(middle, across, Math.Abs(step)));
            points.Add(end);
            return LinkRouting.Simplify(CollectionsMarshal.AsSpan(points));
        }

        if ((count == 1) && (From.Side != LinkRouting.Turn(To.Side, 2)) && ((fromJoin == Join.Branch) || (toJoin == Join.Branch)))
        {
            var along = Heading(route[0], route[1]);
            var side = fromJoin == Join.Slide ? From.Side : LinkRouting.Turn(To.Side, 2);
            var reach = Math.Min(stub, LinkEnds.Ahead(along, route[0], route[1]) / 3);
            if (fromJoin == Join.Branch)
            {
                var branch = LinkRouting.Step(start, along, reach);
                points.Add(branch);
                points.Add(Aside(branch, side, distance));
            }

            if (toJoin == Join.Branch)
            {
                var branch = LinkRouting.Step(end, along, -reach);
                points.Add(Aside(branch, side, distance));
                points.Add(branch);
            }

            points.Add(end);
            return LinkRouting.Simplify(CollectionsMarshal.AsSpan(points));
        }

        var heading = From.Side;
        var shift = ShiftOf(fromJoin, 0);
        if ((fromJoin == Join.Branch) || Narrows(fromJoin, 0))
        {
            var branch = LinkRouting.Step(start, From.Side, BranchAt(head, 1));
            points.Add(branch);
            points.Add(Aside(branch, From.Side, fromJoin == Join.Branch ? shift : shift - distance));
        }

        if (!isPlain && (count == 1) && ((fromJoin == Join.Fixed) != (toJoin == Join.Fixed)))
        {
            var leaves = fromJoin == Join.Fixed;
            var along = Heading(route[0], route[1]);
            var length = LinkEnds.Ahead(along, route[0], route[1]);
            var room = (length - BranchAt(leaves ? tail : head, 0)) / 2;
            var reach = Math.Max(room - Math.Abs(distance), room / 2);
            var corner = LinkRouting.Step(route[0], along, leaves ? reach : length - reach);
            var slid = Aside(corner, leaves ? LinkRouting.Turn(To.Side, 2) : From.Side, distance * ratios[0]);
            points.Add(leaves ? corner : slid);
            points.Add(leaves ? slid : corner);
        }

        for (var i = 1; i < count; i++)
        {
            var isLast = i == count - 1;
            var next = isLast ? LinkRouting.Turn(To.Side, 2) : Heading(route[i], route[i + 1]);
            var nextShift = isLast ? ShiftOf(toJoin, count - 1) : distance * RatioAt(i);
            points.Add(Aside(Aside(route[i], heading, shift), next, nextShift));
            (heading, shift) = (next, nextShift);
        }

        if ((toJoin == Join.Branch) || Narrows(toJoin, count - 1))
        {
            var branch = LinkRouting.Step(end, To.Side, BranchAt(tail, count - 2));
            shift = ShiftOf(toJoin, count - 1);
            points.Add(Aside(branch, LinkRouting.Turn(To.Side, 2), toJoin == Join.Branch ? shift : shift - distance));
            points.Add(branch);
        }

        points.Add(end);
        return LinkRouting.Simplify(CollectionsMarshal.AsSpan(points));

        double RatioAt(int i) => isPlain ? ratio : ratios[i];

        bool Narrows(Join join, int i) => !isPlain && (join == Join.Slide) && (ratios[i] < 1);

        double ShiftOf(Join join, int i) => join switch
        {
            Join.Slide => isPlain ? distance : distance * ratios[i],
            Join.Branch => distance * RatioAt(i),
            _ => 0
        };

        double BranchAt(double length, int i) => Math.Max(Math.Min(stub, count == 1 ? length / 3 : (length - (Spread * RatioAt(i))) / 2), 0);
    }

    private double RatioOf(ImmutableArray<DiagramPoint> route, double head, double tail)
    {
        if ((Spread <= 0) || (route.Length < 3))
        {
            return 1;
        }

        var room = Math.Min(Spare(head), Spare(tail));
        for (var i = 2; i < route.Length - 1; i++)
        {
            if (Heading(route[i - 2], route[i - 1]) == LinkRouting.Turn(Heading(route[i], route[i + 1]), 2))
            {
                room = Math.Min(room, (Math.Abs(route[i].X - route[i - 1].X) + Math.Abs(route[i].Y - route[i - 1].Y)) / 4);
            }
        }

        return Math.Clamp(room / Spread, 0, 1);
    }

    private static double Spare(double length) => length - Math.Min(Spacing, length / 2);

    private bool IsSquare(ImmutableArray<DiagramPoint> route)
    {
        var isHorizontal = LinkRouting.IsHorizontal(From.Side);
        for (var i = 1; i < route.Length; i++)
        {
            if (isHorizontal ? !route[i].Y.Equals(route[i - 1].Y) : !route[i].X.Equals(route[i - 1].X))
            {
                return false;
            }

            isHorizontal = !isHorizontal;
        }

        return isHorizontal != LinkRouting.IsHorizontal(To.Side);
    }

    private ImmutableArray<DiagramPoint> Follow(ImmutableArray<DiagramPoint> route, DiagramPoint start, DiagramPoint end)
    {
        var points = ImmutableArray.CreateBuilder<DiagramPoint>(route.Length + 1);
        points.Add(start);
        if ((route.Length == 2) && (bend != default))
        {
            points.Add(new DiagramPoint(((start.X + end.X) / 2) + bend.X, ((start.Y + end.Y) / 2) + bend.Y));
        }

        for (var i = 1; i < route.Length - 1; i++)
        {
            var before = NormalOf(route[i - 1], route[i]);
            var after = NormalOf(route[i], route[i + 1]);
            var scale = offset / Math.Max(1 + (before.X * after.X) + (before.Y * after.Y), 0.5);
            points.Add(Along(Along(route[i], before, scale), after, scale));
        }

        points.Add(end);
        return points.ToImmutable();
    }
}
