namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct LaneRoute(LinkAnchor From, LinkAnchor To, double Stub, double Margin, double Spread, double Grid, string FromId, string ToId);

internal sealed class LaneRoutes
{
    private readonly Dictionary<LaneRoute, ImmutableArray<DiagramPoint>> found = [];

    private ObstacleIndex? among;

    public ImmutableArray<DiagramPoint> Find(LaneRoute route, ObstacleIndex obstacles)
    {
        if (!ReferenceEquals(among, obstacles))
        {
            found.Clear();
            among = obstacles;
        }

        if (!found.TryGetValue(route, out var points))
        {
            points = OrthogonalRouter.Route(route.From, route.To, route.Stub, route.Margin, obstacles, route.FromId, route.ToId, route.Grid, route.Spread);
            found.Add(route, points);
        }

        return points;
    }
}
