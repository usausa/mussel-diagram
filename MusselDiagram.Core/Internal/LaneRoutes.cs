namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct LaneRoute(LinkAnchor From, LinkAnchor To, double Stub, double Margin, double Spread, double Grid, string FromId, string ToId, bool TurnsBack);

internal readonly record struct RouteRoom(LinkAnchor Start, LinkAnchor End, double Least, double Spread, Func<ImmutableArray<DiagramPoint>, bool> Fits);

internal delegate ImmutableArray<DiagramPoint> RouteSpacing(ImmutableArray<DiagramPoint> route, RouteRoom room);

internal readonly record struct LanePath(ImmutableArray<DiagramPoint> Points, ImmutableArray<double> Ratios);

internal sealed class LaneRoutes
{
    private readonly Dictionary<(LaneRoute Route, LaneEnds Ends), LanePath> found = [];

    private ObstacleIndex? among;

    public bool TryFind(LaneRoute route, LaneEnds ends, ObstacleIndex obstacles, out LanePath path)
    {
        if (!ReferenceEquals(among, obstacles))
        {
            found.Clear();
            among = obstacles;
        }

        return found.TryGetValue((route, ends), out path);
    }

    public LanePath Find(LaneRoute route, LaneEnds ends, LaneShift shift, ObstacleIndex obstacles, RouteSpacing? space)
    {
        if (!TryFind(route, ends, obstacles, out var path))
        {
            path = route.Spread > 0 ? PathOf(route, shift, obstacles) : new LanePath(OrthogonalRouter.Route(route.From, route.To, route.Stub, route.Margin, obstacles, route.FromId, route.ToId, route.Grid, route.TurnsBack), default);
            path = Keep(path, route, ends, shift, obstacles, space);
        }

        return path;
    }

    public LanePath Keep(LanePath path, LaneRoute route, LaneEnds ends, LaneShift shift, ObstacleIndex obstacles, RouteSpacing? space)
    {
        if ((space is not null) && path.Ratios.IsDefault)
        {
            var least = Math.Min(route.Margin, route.Stub / 2);
            path = path with { Points = space(path.Points, new RouteRoom(route.From, route.To, least, route.Spread, Fits)) };
        }

        found.Add((route, ends), path);
        return path;

        bool Fits(ImmutableArray<DiagramPoint> points) =>
            OrthogonalRouter.Avoids(points, route.From, route.To, obstacles, route.FromId, route.ToId, route.Margin + route.Spread) && !shift.Crosses(new LanePath(points, default), route, obstacles);
    }

    private static LanePath PathOf(LaneRoute route, LaneShift shift, ObstacleIndex obstacles)
    {
        if ((OrthogonalRouter.Wide(route, obstacles) is { } wide) && !shift.Crosses(new LanePath(wide, default), route, obstacles))
        {
            return new LanePath(wide, default);
        }

        var narrow = new LanePath(OrthogonalRouter.Narrow(route, obstacles), default);
        if (!shift.Crosses(narrow, route, obstacles))
        {
            return narrow;
        }

        if ((OrthogonalRouter.Around(route, obstacles) is { } around) && (shift.Narrowed(around, route, obstacles) is { } outer))
        {
            return outer;
        }

        return shift.Narrowed(narrow.Points, route, obstacles) ?? narrow;
    }
}
