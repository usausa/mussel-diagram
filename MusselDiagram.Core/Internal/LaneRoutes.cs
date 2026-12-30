namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct LaneRoute(LinkAnchor From, LinkAnchor To, double Stub, double Margin, double Spread, double Grid, string FromId, string ToId);

internal readonly record struct LanePath(ImmutableArray<DiagramPoint> Points, ImmutableArray<double> Ratios);

internal sealed class LaneRoutes
{
    private readonly Dictionary<(LaneRoute Route, LaneEnds Ends), LanePath> found = [];

    private ObstacleIndex? among;

    public LanePath Find(LaneRoute route, LaneEnds ends, LaneShift shift, ObstacleIndex obstacles)
    {
        if (!ReferenceEquals(among, obstacles))
        {
            found.Clear();
            among = obstacles;
        }

        if (!found.TryGetValue((route, ends), out var path))
        {
            path = route.Spread > 0 ? PathOf(route, shift, obstacles) : new LanePath(OrthogonalRouter.Route(route.From, route.To, route.Stub, route.Margin, obstacles, route.FromId, route.ToId, route.Grid), default);
            found.Add((route, ends), path);
        }

        return path;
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
