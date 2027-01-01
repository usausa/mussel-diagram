namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly struct LinkCourse
{
    private readonly double grid;

    private readonly LaneShift? lane;

    private readonly ImmutableArray<DiagramPoint> loop;

    public LinkCourse(LinkTrack? track, LinkEndBox source, LinkEndBox target, DiagramLinkType? type, DiagramLineForm form, double grid, IDiagramTreeLayout? tree = null)
    {
        this.grid = grid;
        if ((form == DiagramLineForm.Curved) && (track is not LinkLoop))
        {
            var (start, end) = LinkEnds.OnOutline(source, target, form, grid, tree);
            TurnsBack = LinkRouting.TurnsBack(start, end);
            form = TurnsBack ? DiagramLineForm.Orthogonal : form;
        }

        Type = type;
        Form = form;
        switch (track)
        {
            case LinkLane place:
                lane = new LaneShift(place, source, target, type, form, grid, tree, TurnsBack);
                (Start, End) = (lane.Start, lane.End);
                break;
            case LinkLoop place:
                (Start, End, loop) = place.Lay(source, target, type?.StubLength ?? LinkRouting.DefaultStubLength, form);
                break;
            default:
                (Start, End) = LinkEnds.Anchors(source, target, form, grid, tree);
                break;
        }
    }

    public LinkAnchor Start { get; }

    public LinkAnchor End { get; }

    public LinkAnchor From => lane?.From ?? Start;

    public LinkAnchor To => lane?.To ?? End;

    public DiagramLinkType? Type { get; }

    public DiagramLineForm Form { get; }

    public bool TurnsBack { get; }

    public (LinkAnchor Start, LinkAnchor End) Plain => lane?.Plain ?? (Start, End);

    public double Spread => lane?.Spread ?? 0;

    public bool HidesLane => lane is { HidesLane: true };

    public bool IsLoop => !loop.IsDefault;

    public bool IsRouted => (Form == DiagramLineForm.Orthogonal) && !IsLoop;

    public ImmutableArray<DiagramPoint> Simple() =>
        IsLoop ? loop : lane?.Simple() ?? LinkRouting.Simple(Start, End, Type, Form, grid, TurnsBack);

    public ImmutableArray<DiagramPoint> Route(ObstacleIndex obstacles, string sourceId, string targetId, LaneRoutes routes, RouteSpacing? space = null)
    {
        if (IsLoop)
        {
            return loop;
        }

        return lane?.Route(obstacles, sourceId, targetId, routes, space) ?? Spaced(LinkRouting.Route(Start, End, Type, Form, obstacles, sourceId, targetId, grid, TurnsBack), obstacles, sourceId, targetId, space);
    }

    public ImmutableArray<DiagramPoint>? Clear(ObstacleIndex obstacles, string sourceId, string targetId, LaneRoutes routes, RouteSpacing? space = null)
    {
        if (IsLoop)
        {
            return loop;
        }

        if (lane is not null)
        {
            return lane.Clear(obstacles, sourceId, targetId, routes, space);
        }

        return LinkRouting.Clear(Start, End, Type, obstacles, sourceId, targetId, grid, TurnsBack) is { } clear ? Spaced(clear, obstacles, sourceId, targetId, space) : null;
    }

    private ImmutableArray<DiagramPoint> Spaced(ImmutableArray<DiagramPoint> route, ObstacleIndex obstacles, string sourceId, string targetId, RouteSpacing? space)
    {
        if ((space is null) || !IsRouted)
        {
            return route;
        }

        var course = this;
        var least = Math.Min(Type?.ObstacleMargin ?? LinkRouting.DefaultObstacleMargin, (Type?.StubLength ?? LinkRouting.DefaultStubLength) / 2);
        return space(route, new RouteRoom(Start, End, least, 0, OrthogonalRouter.RunsAlong(route, Start, End) ? AvoidsNodes : KeepsOff));

        bool AvoidsNodes(ImmutableArray<DiagramPoint> points) => course.Avoids(points, obstacles, sourceId, targetId);

        bool KeepsOff(ImmutableArray<DiagramPoint> points) => AvoidsNodes(points) && !OrthogonalRouter.RunsAlong(points, course.Start, course.End);
    }

    public bool IsSpaced(ImmutableArray<DiagramPoint> route, ObstacleIndex obstacles, string sourceId, string targetId, RouteSpacing space) =>
        IsLoop || Spaced(route, obstacles, sourceId, targetId, space).SequenceEqual(route);

    public ImmutableArray<DiagramPoint> Shift(ImmutableArray<DiagramPoint> route) => lane?.Shift(route) ?? route;

    public ImmutableArray<DiagramPoint> Adopt(ImmutableArray<DiagramPoint> route) => lane?.Adopt(route) ?? route;

    public bool Avoids(ImmutableArray<DiagramPoint> route, ObstacleIndex obstacles, string sourceId, string targetId) =>
        LinkRouting.Avoids(route, Start, End, Type, obstacles, sourceId, targetId);
}
