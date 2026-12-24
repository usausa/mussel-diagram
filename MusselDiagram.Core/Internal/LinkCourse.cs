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
        Type = type;
        Form = form;
        switch (track)
        {
            case LinkLane place:
                lane = new LaneShift(place, source, target, type, form, grid, tree);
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

    public (LinkAnchor Start, LinkAnchor End) Plain => lane?.Plain ?? (Start, End);

    public double Spread => lane?.Spread ?? 0;

    public bool HidesLane => lane is { HidesLane: true };

    public bool IsLoop => !loop.IsDefault;

    public bool IsRouted => (Form == DiagramLineForm.Orthogonal) && !IsLoop;

    public ImmutableArray<DiagramPoint> Simple() =>
        IsLoop ? loop : lane?.Simple() ?? LinkRouting.Simple(Start, End, Type, Form, grid);

    public ImmutableArray<DiagramPoint> Route(ObstacleIndex obstacles, string sourceId, string targetId, LaneRoutes routes) =>
        IsLoop ? loop : lane?.Route(obstacles, sourceId, targetId, routes) ?? LinkRouting.Route(Start, End, Type, Form, obstacles, sourceId, targetId, grid);

    public ImmutableArray<DiagramPoint>? Clear(ObstacleIndex obstacles, string sourceId, string targetId)
    {
        if (IsLoop)
        {
            return loop;
        }

        return lane is null ? LinkRouting.Clear(Start, End, Type, obstacles, sourceId, targetId, grid) : lane.Clear(obstacles, sourceId, targetId);
    }

    public ImmutableArray<DiagramPoint> Shift(ImmutableArray<DiagramPoint> route) => lane?.Shift(route) ?? route;

    public ImmutableArray<DiagramPoint> Adopt(ImmutableArray<DiagramPoint> route) => lane?.Adopt(route) ?? route;

    public bool Avoids(ImmutableArray<DiagramPoint> route, ObstacleIndex obstacles, string sourceId, string targetId) =>
        LinkRouting.Avoids(route, Start, End, Type, obstacles, sourceId, targetId);
}
