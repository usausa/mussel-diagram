namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.InteropServices;

internal static class OrthogonalRouter
{
    public const double BendPenalty = 30;

    private const int MaxNodes = 250_000;

    private const double EnclosureMargin = 160;

    private static readonly double[] RegionMargins = [40, 160, 640];

    [ThreadStatic]
    private static Scratch? scratch;

    public static ImmutableArray<DiagramPoint> Route(LinkAnchor start, LinkAnchor end, double stub, double margin, ObstacleIndex obstacles, string sourceId, string targetId, double grid, bool turnsBack)
    {
        var simple = LinkRouting.Line(start, end, stub, 0, grid, turnsBack);
        return Find(RunsAlong(simple, start, end) ? null : Leaving(simple, start, end, 0), start, end, stub, margin, Math.Min(margin, stub / 2), obstacles, sourceId, targetId, grid) ?? simple;
    }

    public static ImmutableArray<DiagramPoint>? Wide(LaneRoute lane, ObstacleIndex obstacles)
    {
        var stub = lane.Stub + lane.Spread;
        return Find(Leaving(LinkRouting.Line(lane.From, lane.To, lane.Stub, lane.Spread, lane.Grid, lane.TurnsBack), lane.From, lane.To, stub), lane.From, lane.To, stub, lane.Margin + lane.Spread, stub, obstacles, lane.FromId, lane.ToId, lane.Grid, lane.Spread);
    }

    public static ImmutableArray<DiagramPoint> Narrow(LaneRoute lane, ObstacleIndex obstacles) =>
        Find(Leaving(LinkRouting.Line(lane.From, lane.To, lane.Stub, 0, lane.Grid, lane.TurnsBack), lane.From, lane.To, 0), lane.From, lane.To, lane.Stub, lane.Margin, Math.Min(lane.Margin, lane.Stub / 2), obstacles, lane.FromId, lane.ToId, lane.Grid, 0, lane.Spread) ??
        LinkRouting.Line(lane.From, lane.To, lane.Stub, lane.Spread, lane.Grid, lane.TurnsBack);

    public static ImmutableArray<DiagramPoint>? Around(LaneRoute lane, ObstacleIndex obstacles)
    {
        var (from, to) = (StubWithin(lane, lane.From, lane.To, obstacles), StubWithin(lane, lane.To, lane.From, obstacles));
        return Detour(lane.From, lane.To, from, to, lane.Margin + lane.Spread, from, to, obstacles, lane.FromId, lane.ToId, lane.Grid, lane.Spread, 0, [], true);
    }

    private static double StubWithin(LaneRoute lane, LinkAnchor anchor, LinkAnchor other, ObstacleIndex obstacles)
    {
        var full = lane.Stub + lane.Spread;
        var reach = full + lane.Margin + lane.Spread;
        var (near, far) = (LinkRouting.Step(anchor.Outer, LinkRouting.Turn(anchor.Side, 1), lane.Spread), LinkRouting.Step(LinkRouting.Step(anchor.Outer, LinkRouting.Turn(anchor.Side, -1), lane.Spread), anchor.Side, reach));
        var area = Region(near, far, 0);
        var found = new List<DiagramRect>();
        obstacles.Query(area, lane.FromId, lane.ToId, found);
        var stub = full;
        foreach (var obstacle in found)
        {
            if (RoomTo(obstacle) is { } room)
            {
                stub = Math.Min(stub, room >= lane.Stub + lane.Margin ? (room + lane.Stub - lane.Margin) / 2 : room / 2);
            }
        }

        return RoomTo(other.Box) is { } between ? Math.Min(stub, between / 2) : stub;

        double? RoomTo(DiagramRect rect)
        {
            if ((rect.Right <= area.X) || (rect.X >= area.Right) || (rect.Bottom <= area.Y) || (rect.Y >= area.Bottom))
            {
                return null;
            }

            var room = anchor.Side switch
            {
                DiagramSide.Top => anchor.Outer.Y - rect.Bottom,
                DiagramSide.Right => rect.X - anchor.Outer.X,
                DiagramSide.Bottom => rect.Y - anchor.Outer.Y,
                _ => anchor.Outer.X - rect.Right
            };
            return room > 0 ? room : null;
        }
    }

    public static ImmutableArray<DiagramPoint>? Leaving(ImmutableArray<DiagramPoint>? route, LinkAnchor start, LinkAnchor end, double least)
    {
        if (route is not { Length: > 1 } points)
        {
            return route;
        }

        var length = Math.Min(LinkEnds.Ahead(start.Side, points[0], points[1]), LinkEnds.Ahead(end.Side, points[^1], points[^2]));
        return (length > 0) && ((length >= least) || (LinkRouting.Turn(start.Side, 2) == end.Side)) ? points : null;
    }

    private static ImmutableArray<DiagramPoint>? Find(ImmutableArray<DiagramPoint>? simple, LinkAnchor start, LinkAnchor end, double stub, double margin, double endMargin, ObstacleIndex obstacles, string sourceId, string targetId, double grid, double spread = 0, double laneRoom = 0)
    {
        var found = new List<DiagramRect>();
        return (simple is { } route) && IsClear(route, obstacles, sourceId, targetId, margin, start.Box, end.Box, found)
            ? route
            : Detour(start, end, stub, stub, margin, endMargin, endMargin, obstacles, sourceId, targetId, grid, spread, laneRoom, found, false);
    }

    private static ImmutableArray<DiagramPoint>? Detour(LinkAnchor start, LinkAnchor end, double startStub, double endStub, double margin, double sourceMargin, double targetMargin, ObstacleIndex obstacles, string sourceId, string targetId, double grid, double spread, double laneRoom, List<DiagramRect> found, bool trims)
    {
        var source = start.Box;
        var target = end.Box;
        var blockers = new List<DiagramRect>();
        var (startOut, endOut) = LinkRouting.Outs(start, end, startStub - spread, endStub - spread, spread, trims ? 0 : grid);
        startOut = Reachable(LinkRouting.Step(start.Outer, start.Side, startStub), startOut);
        endOut = Reachable(LinkRouting.Step(end.Outer, end.Side, endStub), endOut);
        if ((startOut != endOut) && (Trapped(startOut) || Trapped(endOut) || Enclosed(startOut, endOut) || Enclosed(endOut, startOut)))
        {
            return null;
        }

        foreach (var regionMargin in RegionMargins)
        {
            var region = Region(startOut, endOut, regionMargin + spread);
            Collect(region);
            if (Search(start, end, startOut, endOut, blockers, region, grid) is { } around)
            {
                return Push(around);
            }
        }

        blockers.Clear();
        obstacles.All(sourceId, targetId, blockers);
        var all = Region(startOut, endOut, margin);
        for (var i = 0; i < blockers.Count; i++)
        {
            blockers[i] = Widen(blockers[i]);
            all = Union(all, blockers[i]);
        }

        blockers.Add(Inflate(source, sourceMargin));
        blockers.Add(Inflate(target, targetMargin));
        all = Union(Union(all, blockers[^1]), blockers[^2]);
        return Search(start, end, startOut, endOut, blockers, Inflate(all, 40), grid) is { } far ? Push(far) : null;

        ImmutableArray<DiagramPoint> Push(List<DiagramPoint> route)
        {
            var points = CollectionsMarshal.AsSpan(route);
            var last = LinkRouting.Compact(points[1..^1]).Length + 1;
            points[last] = points[^1];
            points = points[..(last + 1)];
            if (points.Length > 4)
            {
                PushBend(points, 0, 1, start.Side);
                PushBend(points, last, -1, end.Side);
            }

            return LinkRouting.Simplify(points);
        }

        void PushBend(Span<DiagramPoint> points, int from, int step, DiagramSide side)
        {
            var pushed = points[from + step];
            ref var bend = ref points[from + (step * 2)];
            ref var turn = ref points[from + (step * 3)];
            if ((LinkEnds.Ahead(side, pushed, bend) >= 0) || (LinkEnds.Ahead(side, turn, points[from + (step * 4)]) >= 0))
            {
                return;
            }

            var next = LinkRouting.IsHorizontal(side) ? turn with { X = pushed.X } : turn with { Y = pushed.Y };
            for (var i = 0; i < blockers.Count; i++)
            {
                var blocker = i < blockers.Count - 2 ? Inflate(blockers[i], laneRoom) : blockers[i];
                if (SegmentCrosses(pushed, next, blocker) || SegmentCrosses(next, turn, blocker))
                {
                    return;
                }
            }

            (bend, turn) = (pushed, next);
        }

        bool Enclosed(DiagramPoint point, DiagramPoint other)
        {
            var region = Region(point, point, EnclosureMargin);
            Collect(region);
            return !IsOpen(point, blockers) && Separated(point, other, blockers, region, grid);
        }

        void Collect(DiagramRect region)
        {
            blockers.Clear();
            obstacles.Query(Inflate(region, margin), sourceId, targetId, blockers);
            for (var i = 0; i < blockers.Count; i++)
            {
                blockers[i] = Widen(blockers[i]);
            }

            blockers.Add(Inflate(source, sourceMargin));
            blockers.Add(Inflate(target, targetMargin));
        }

        DiagramRect Widen(DiagramRect rect)
        {
            var wide = Inflate(rect, margin);
            return trims ? Trim(Trim(wide, rect, startOut), rect, endOut) : wide;
        }

        DiagramPoint Reachable(DiagramPoint near, DiagramPoint goal)
        {
            if (near == goal)
            {
                return goal;
            }

            found.Clear();
            obstacles.Query(LinkEnds.Union(new DiagramRect(near.X - margin, near.Y - margin, margin * 2, margin * 2), new DiagramRect(goal.X - margin, goal.Y - margin, margin * 2, margin * 2)), sourceId, targetId, found);
            return SegmentCrosses(near, goal, Inflate(source, sourceMargin)) || SegmentCrosses(near, goal, Inflate(target, targetMargin)) || found.Exists(x => SegmentCrosses(near, goal, Inflate(x, margin))) ? near : goal;
        }

        bool Trapped(DiagramPoint point)
        {
            if (Inside(point, Inflate(source, sourceMargin)) || Inside(point, Inflate(target, targetMargin)))
            {
                return true;
            }

            found.Clear();
            obstacles.Query(new DiagramRect(point.X - margin, point.Y - margin, margin * 2, margin * 2), sourceId, targetId, found);
            foreach (var obstacle in found)
            {
                if (Inside(point, Widen(obstacle)))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public static ImmutableArray<DiagramPoint>? Clear(LinkAnchor start, LinkAnchor end, double stub, double spread, double margin, ObstacleIndex obstacles, string sourceId, string targetId, double grid, double least, bool turnsBack)
    {
        var simple = Leaving(LinkRouting.Line(start, end, stub, spread, grid, turnsBack), start, end, least);
        return (simple is { } route) && IsClear(route, obstacles, sourceId, targetId, margin, start.Box, end.Box, []) ? route : null;
    }

    public static bool Avoids(ImmutableArray<DiagramPoint> route, LinkAnchor start, LinkAnchor end, ObstacleIndex obstacles, string sourceId, string targetId, double margin) =>
        IsClear(route, obstacles, sourceId, targetId, margin, start.Box, end.Box, []);

    public static bool Crosses(ImmutableArray<DiagramPoint> route, DiagramRect rect)
    {
        for (var i = 1; i < route.Length; i++)
        {
            if (SegmentCrosses(route[i - 1], route[i], rect))
            {
                return true;
            }
        }

        return false;
    }

    public static bool RunsAlong(ImmutableArray<DiagramPoint> route, LinkAnchor start, LinkAnchor end)
    {
        for (var i = 1; i < route.Length; i++)
        {
            if (((i > 1) && Runs(route[i - 1], route[i], start.Box)) || ((i < route.Length - 1) && Runs(route[i - 1], route[i], end.Box)))
            {
                return true;
            }
        }

        return false;

        static bool Runs(DiagramPoint a, DiagramPoint b, DiagramRect rect) =>
            SegmentCrosses(a, b, a.Y.Equals(b.Y) ? new DiagramRect(rect.X, rect.Y - 0.01, rect.Width, rect.Height + 0.02) : new DiagramRect(rect.X - 0.01, rect.Y, rect.Width + 0.02, rect.Height));
    }

    private static bool IsOpen(DiagramPoint point, List<DiagramRect> blockers)
    {
        var (up, right, down, left) = (true, true, true, true);
        foreach (var blocker in blockers)
        {
            if ((point.X > blocker.X) && (point.X < blocker.Right))
            {
                up &= blocker.Y >= point.Y;
                down &= blocker.Bottom <= point.Y;
            }
            else if ((point.Y > blocker.Y) && (point.Y < blocker.Bottom))
            {
                left &= blocker.X >= point.X;
                right &= blocker.Right <= point.X;
            }
        }

        return up || right || down || left;
    }

    public static bool Separated(DiagramPoint point, DiagramPoint other, List<DiagramRect> blockers, DiagramRect region, double grid)
    {
        var work = scratch ??= new Scratch();
        var otherInside = (other.X >= region.X) && (other.X <= region.Right) && (other.Y >= region.Y) && (other.Y <= region.Bottom);
        var generation = Lay(work, blockers, region, point, otherInside ? other : point, grid, out var xs, out var ys);
        if (generation == 0)
        {
            return false;
        }

        var width = xs.Length;
        var height = ys.Length;
        var blockedNode = work.BlockedNode;
        var blockedRight = work.BlockedRight;
        var blockedDown = work.BlockedDown;
        var seen = work.Closed;
        var pending = work.Pending;
        pending.Clear();
        var startNode = (Array.BinarySearch(ys, point.Y) * width) + Array.BinarySearch(xs, point.X);
        var otherNode = otherInside ? (Array.BinarySearch(ys, other.Y) * width) + Array.BinarySearch(xs, other.X) : -1;
        blockedNode[startNode] = 0;
        if (otherNode >= 0)
        {
            blockedNode[otherNode] = 0;
        }

        seen[startNode] = generation;
        pending.Add(startNode);
        while (pending.Count > 0)
        {
            var node = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            var column = node % width;
            var row = node / width;
            if ((node == otherNode) || (column == 0) || (row == 0) || (column == width - 1) || (row == height - 1))
            {
                return false;
            }

            if (blockedRight[node] != generation)
            {
                Visit(node + 1);
            }

            if (blockedDown[node] != generation)
            {
                Visit(node + width);
            }

            if (blockedRight[node - 1] != generation)
            {
                Visit(node - 1);
            }

            if (blockedDown[node - width] != generation)
            {
                Visit(node - width);
            }
        }

        return true;

        void Visit(int target)
        {
            if ((seen[target] != generation) && (blockedNode[target] != generation))
            {
                seen[target] = generation;
                pending.Add(target);
            }
        }
    }

    private static bool IsClear(ImmutableArray<DiagramPoint> route, ObstacleIndex obstacles, string sourceId, string targetId, double margin, DiagramRect source, DiagramRect target, List<DiagramRect> found)
    {
        if (Crosses(route, source) || Crosses(route, target))
        {
            return false;
        }

        for (var i = 1; i < route.Length; i++)
        {
            var a = route[i - 1];
            var b = route[i];
            var area = new DiagramRect(Math.Min(a.X, b.X) - margin, Math.Min(a.Y, b.Y) - margin, Math.Abs(a.X - b.X) + (margin * 2), Math.Abs(a.Y - b.Y) + (margin * 2));
            found.Clear();
            obstacles.Query(area, sourceId, targetId, found);
            foreach (var obstacle in found)
            {
                if (SegmentCrosses(a, b, Inflate(obstacle, margin)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    public static bool SegmentCrosses(DiagramPoint a, DiagramPoint b, DiagramRect rect)
    {
        var left = Math.Min(a.X, b.X);
        var right = Math.Max(a.X, b.X);
        var top = Math.Min(a.Y, b.Y);
        var bottom = Math.Max(a.Y, b.Y);
        if ((right <= rect.X) || (left >= rect.Right) || (bottom <= rect.Y) || (top >= rect.Bottom))
        {
            return false;
        }

        if (a.X.Equals(b.X) || a.Y.Equals(b.Y))
        {
            return true;
        }

        return Intersects(a, b, new DiagramPoint(rect.X, rect.Y), new DiagramPoint(rect.Right, rect.Bottom)) ||
            Intersects(a, b, new DiagramPoint(rect.Right, rect.Y), new DiagramPoint(rect.X, rect.Bottom)) ||
            Inside(a, rect) || Inside(b, rect);
    }

    private static bool Inside(DiagramPoint point, DiagramRect rect) =>
        (point.X > rect.X) && (point.X < rect.Right) && (point.Y > rect.Y) && (point.Y < rect.Bottom);

    private static bool Intersects(DiagramPoint a, DiagramPoint b, DiagramPoint c, DiagramPoint d)
    {
        var d1 = Cross(c, d, a);
        var d2 = Cross(c, d, b);
        var d3 = Cross(a, b, c);
        var d4 = Cross(a, b, d);
        return (((d1 > 0) && (d2 < 0)) || ((d1 < 0) && (d2 > 0))) && (((d3 > 0) && (d4 < 0)) || ((d3 < 0) && (d4 > 0)));
    }

    private static double Cross(DiagramPoint origin, DiagramPoint a, DiagramPoint b) =>
        ((a.X - origin.X) * (b.Y - origin.Y)) - ((a.Y - origin.Y) * (b.X - origin.X));

    private static DiagramRect Inflate(DiagramRect rect, double amount) =>
        new(rect.X - amount, rect.Y - amount, rect.Width + (amount * 2), rect.Height + (amount * 2));

    private static DiagramRect Trim(DiagramRect wide, DiagramRect rect, DiagramPoint point)
    {
        if (!Inside(point, wide))
        {
            return wide;
        }

        var (above, below, before, after) = (rect.Y - point.Y, point.Y - rect.Bottom, rect.X - point.X, point.X - rect.Right);
        var most = Math.Max(Math.Max(above, below), Math.Max(before, after));
        if (most < 0)
        {
            return wide;
        }

        if (most.Equals(above))
        {
            return wide with { Y = point.Y, Height = wide.Bottom - point.Y };
        }

        if (most.Equals(below))
        {
            return wide with { Height = point.Y - wide.Y };
        }

        return most.Equals(before) ? wide with { X = point.X, Width = wide.Right - point.X } : wide with { Width = point.X - wide.X };
    }

    private static DiagramRect Union(DiagramRect a, DiagramRect b)
    {
        var left = Math.Min(a.X, b.X);
        var top = Math.Min(a.Y, b.Y);
        return new DiagramRect(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
    }

    private static DiagramRect Region(DiagramPoint a, DiagramPoint b, double margin)
    {
        var left = Math.Min(a.X, b.X) - margin;
        var top = Math.Min(a.Y, b.Y) - margin;
        return new DiagramRect(left, top, Math.Abs(a.X - b.X) + (margin * 2), Math.Abs(a.Y - b.Y) + (margin * 2));
    }

    private static double[] Coordinates(List<double> values, List<DiagramRect> blockers, bool horizontal, double first, double second, double low, double high, double grid)
    {
        values.Clear();
        values.Add(first);
        values.Add(second);
        values.Add(Math.Min(LinkRouting.GridUp(low, grid), high));
        values.Add(Math.Max(LinkRouting.GridDown(high, grid), low));
        foreach (var blocker in blockers)
        {
            var a = LinkRouting.GridDown(horizontal ? blocker.X : blocker.Y, grid);
            var b = LinkRouting.GridUp(horizontal ? blocker.Right : blocker.Bottom, grid);
            if ((a > low) && (a < high))
            {
                values.Add(a);
            }

            if ((b > low) && (b < high))
            {
                values.Add(b);
            }
        }

        values.Sort();
        var count = 0;
        for (var i = 0; i < values.Count; i++)
        {
            if ((count == 0) || !values[i].Equals(values[count - 1]))
            {
                values[count++] = values[i];
            }
        }

        var result = new double[count];
        values.CopyTo(0, result, 0, count);
        return result;
    }

    private static int FirstAbove(double[] values, double value)
    {
        var index = Array.BinarySearch(values, value);
        return index >= 0 ? index + 1 : ~index;
    }

    private static int LastAtMost(double[] values, double value)
    {
        var index = Array.BinarySearch(values, value);
        return index >= 0 ? index : ~index - 1;
    }

    private static int LastBelow(double[] values, double value)
    {
        var index = Array.BinarySearch(values, value);
        return index >= 0 ? index - 1 : ~index - 1;
    }

    private static int Lay(Scratch work, List<DiagramRect> blockers, DiagramRect region, DiagramPoint first, DiagramPoint second, double grid, out double[] xs, out double[] ys)
    {
        var inside = work.InRegion;
        inside.Clear();
        foreach (var blocker in blockers)
        {
            if ((blocker.Right > region.X) && (blocker.X < region.Right) && (blocker.Bottom > region.Y) && (blocker.Y < region.Bottom))
            {
                inside.Add(blocker);
            }
        }

        xs = Coordinates(work.Values, inside, true, first.X, second.X, region.X, region.Right, grid);
        ys = Coordinates(work.Values, inside, false, first.Y, second.Y, region.Y, region.Bottom, grid);
        var width = xs.Length;
        var height = ys.Length;
        if (((long)width * height) > MaxNodes)
        {
            return 0;
        }

        var generation = work.Prepare(width * height);
        var blockedNode = work.BlockedNode;
        var blockedRight = work.BlockedRight;
        var blockedDown = work.BlockedDown;
        foreach (var blocker in inside)
        {
            var columnFrom = Math.Max(LastAtMost(xs, blocker.X), 0);
            var columnTo = Math.Min(LastBelow(xs, blocker.Right), width - 2);
            var innerColumnFrom = FirstAbove(xs, blocker.X);
            var innerColumnTo = LastBelow(xs, blocker.Right);
            var rowFrom = Math.Max(LastAtMost(ys, blocker.Y), 0);
            var rowTo = Math.Min(LastBelow(ys, blocker.Bottom), height - 2);
            var innerRowFrom = FirstAbove(ys, blocker.Y);
            var innerRowTo = LastBelow(ys, blocker.Bottom);
            for (var row = innerRowFrom; row <= innerRowTo; row++)
            {
                for (var column = columnFrom; column <= columnTo; column++)
                {
                    blockedRight[(row * width) + column] = generation;
                }

                for (var column = innerColumnFrom; column <= innerColumnTo; column++)
                {
                    blockedNode[(row * width) + column] = generation;
                }
            }

            for (var column = innerColumnFrom; column <= innerColumnTo; column++)
            {
                for (var row = rowFrom; row <= rowTo; row++)
                {
                    blockedDown[(row * width) + column] = generation;
                }
            }
        }

        return generation;
    }

    private static List<DiagramPoint>? Search(LinkAnchor start, LinkAnchor end, DiagramPoint startOut, DiagramPoint endOut, List<DiagramRect> blockers, DiagramRect region, double grid)
    {
        var work = scratch ??= new Scratch();
        var generation = Lay(work, blockers, region, startOut, endOut, grid, out var xs, out var ys);
        if (generation == 0)
        {
            return null;
        }

        var width = xs.Length;
        var height = ys.Length;
        var blockedNode = work.BlockedNode;
        var blockedRight = work.BlockedRight;
        var blockedDown = work.BlockedDown;
        var startNode = (Array.BinarySearch(ys, startOut.Y) * width) + Array.BinarySearch(xs, startOut.X);
        var endNode = (Array.BinarySearch(ys, endOut.Y) * width) + Array.BinarySearch(xs, endOut.X);
        blockedNode[startNode] = 0;
        blockedNode[endNode] = 0;

        var startAxis = LinkRouting.IsHorizontal(start.Side) ? 0 : 1;
        var endAxis = LinkRouting.IsHorizontal(end.Side) ? 0 : 1;
        var goal = width * height * 2;
        var stamp = work.Stamp;
        var cost = work.Cost;
        var parent = work.Parent;
        var closed = work.Closed;
        var queue = work.Queue;
        queue.Clear();
        var order = 0L;
        var first = (startNode * 2) + startAxis;
        Set(first, 0, -1);
        queue.Enqueue(first, (Estimate(startNode, startAxis), Estimate(startNode, startAxis), order++));
        while (queue.TryDequeue(out var state, out _))
        {
            if (state == goal)
            {
                return Build(start, end, startOut, endOut, parent, goal, xs, ys, width);
            }

            if (closed[state] == generation)
            {
                continue;
            }

            closed[state] = generation;
            var node = state / 2;
            var axis = state % 2;
            var current = cost[state];
            if (node == endNode)
            {
                var total = current + (axis == endAxis ? 0 : BendPenalty);
                if (total < CostOf(goal))
                {
                    Set(goal, total, state);
                    queue.Enqueue(goal, (total, 0, order++));
                }

                continue;
            }

            var column = node % width;
            var row = node / width;
            for (var next = 0; next < 4; next++)
            {
                var target = Neighbor(column, row, next);
                if (target < 0)
                {
                    continue;
                }

                var nextAxis = next % 2;
                var nextState = (target * 2) + nextAxis;
                var length = Math.Abs(xs[target % width] - xs[column]) + Math.Abs(ys[target / width] - ys[row]);
                var nextCost = current + length + (nextAxis == axis ? 0 : BendPenalty);
                if (nextCost < CostOf(nextState))
                {
                    Set(nextState, nextCost, state);
                    var estimate = Estimate(target, nextAxis);
                    queue.Enqueue(nextState, (nextCost + estimate, estimate, order++));
                }
            }
        }

        return null;

        double Estimate(int node, int axis)
        {
            var dx = Math.Abs(xs[node % width] - endOut.X);
            var dy = Math.Abs(ys[node / width] - endOut.Y);
            int bends;
            if ((dx == 0) && (dy == 0))
            {
                bends = axis == endAxis ? 0 : 1;
            }
            else if (dy == 0)
            {
                bends = (axis == 0 ? 0 : 1) + (endAxis == 0 ? 0 : 1);
            }
            else if (dx == 0)
            {
                bends = (axis == 1 ? 0 : 1) + (endAxis == 1 ? 0 : 1);
            }
            else
            {
                bends = axis == endAxis ? 2 : 1;
            }

            return dx + dy + (bends * BendPenalty);
        }

        double CostOf(int state) => stamp[state] == generation ? cost[state] : Double.PositiveInfinity;

        void Set(int state, double value, int from)
        {
            stamp[state] = generation;
            cost[state] = value;
            parent[state] = from;
        }

        int Neighbor(int column, int row, int direction)
        {
            int target;
            switch (direction)
            {
                case 0:
                    if ((column + 1 >= width) || (blockedRight[(row * width) + column] == generation))
                    {
                        return -1;
                    }

                    target = (row * width) + column + 1;
                    break;
                case 1:
                    if ((row + 1 >= height) || (blockedDown[(row * width) + column] == generation))
                    {
                        return -1;
                    }

                    target = ((row + 1) * width) + column;
                    break;
                case 2:
                    if ((column == 0) || (blockedRight[(row * width) + column - 1] == generation))
                    {
                        return -1;
                    }

                    target = (row * width) + column - 1;
                    break;
                default:
                    if ((row == 0) || (blockedDown[((row - 1) * width) + column] == generation))
                    {
                        return -1;
                    }

                    target = ((row - 1) * width) + column;
                    break;
            }

            return (blockedNode[target] == generation) && (target != endNode) ? -1 : target;
        }
    }

    private static List<DiagramPoint> Build(LinkAnchor start, LinkAnchor end, DiagramPoint startOut, DiagramPoint endOut, int[] parent, int goal, double[] xs, double[] ys, int width)
    {
        var points = new List<DiagramPoint> { end.Outer, endOut };
        var state = parent[goal];
        while (state >= 0)
        {
            var node = state / 2;
            points.Add(new DiagramPoint(xs[node % width], ys[node / width]));
            state = parent[state];
        }

        points.Add(startOut);
        points.Add(start.Outer);
        points.Reverse();
        return points;
    }

    private sealed class Scratch
    {
        private int generation;

        public List<DiagramRect> InRegion { get; } = [];

        public List<double> Values { get; } = [];

        public List<int> Pending { get; } = [];

        public PriorityQueue<int, (double Total, double Remaining, long Order)> Queue { get; } = new();

        public int[] BlockedNode { get; private set; } = [];

        public int[] BlockedRight { get; private set; } = [];

        public int[] BlockedDown { get; private set; } = [];

        public int[] Stamp { get; private set; } = [];

        public double[] Cost { get; private set; } = [];

        public int[] Parent { get; private set; } = [];

        public int[] Closed { get; private set; } = [];

        public int Prepare(int nodes)
        {
            var states = (nodes * 2) + 1;
            if (BlockedNode.Length < nodes)
            {
                BlockedNode = new int[nodes];
                BlockedRight = new int[nodes];
                BlockedDown = new int[nodes];
            }

            if (Stamp.Length < states)
            {
                Stamp = new int[states];
                Cost = new double[states];
                Parent = new int[states];
                Closed = new int[states];
            }

            if (generation == Int32.MaxValue)
            {
                generation = 0;
                Array.Clear(BlockedNode);
                Array.Clear(BlockedRight);
                Array.Clear(BlockedDown);
                Array.Clear(Stamp);
                Array.Clear(Closed);
            }

            return ++generation;
        }
    }
}
