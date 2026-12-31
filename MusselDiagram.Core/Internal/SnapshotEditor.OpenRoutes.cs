namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed partial class SnapshotEditor
{
    private readonly HashSet<string> reopened = new(StringComparer.Ordinal);

    private void KeepOpenRoutes()
    {
        var trees = Trees();
        var former = source.TreesOf(index);
        if (!trees.HasCollapsed && !former.HasCollapsed)
        {
            return;
        }

        ObstacleIndex? around = null;
        ObstacleIndex? formerAround = null;
        foreach (var link in links.AsSpan())
        {
            if (link.IsManual || trees.IsInClosedBranch(link.Id))
            {
                continue;
            }

            var isFolded = EndsAtFold(link, trees, find);
            if (isFolded && (source.Find(link.Id) is DiagramLink { RouteState: DiagramRouteState.Routed } before) && !EndsAtFold(before, former, source.Find))
            {
                Put(link with { OpenRoute = new OpenRoute(before.Route, source.LanesOf(index).Find(link.Id), NodesAround(before, formerAround ??= new ObstacleIndex(source.Nodes))) });
            }
            else if (!isFolded && (link.OpenRoute is { } open))
            {
                Reopen(link, open, around ??= new ObstacleIndex(nodes.Items));
            }
        }
    }

    private void Reopen(DiagramLink link, OpenRoute open, ObstacleIndex around)
    {
        var opened = link with { Route = open.Route, RouteState = DiagramRouteState.Routed, RouteError = null, OpenRoute = null };
        var course = CourseOf(opened);
        if (!KeepsShape(open.Route, course) || (Lanes().Find(link.Id) != open.Track) || (course.IsRouted && !Avoids(opened)) || !NodesAround(opened, around).SequenceEqual(open.Around))
        {
            Put(link with { OpenRoute = null });
            return;
        }

        Put(opened);
        reopened.Add(link.Id);
        Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
    }

    private bool Overlaps(string id)
    {
        var link = (DiagramLink)elements[id];
        var course = CourseOf(link);
        var together = Lanes().SetOf(id);
        if (!together.IsEmpty)
        {
            return together.Any(waiting.Contains) || SpacingOf(link).Overlaps([.. together.Select(RouteAlong)]);
        }

        return !course.IsSpaced(link.Route, ObstaclesOf(link), link.Source.ElementId, link.Target.ElementId, (route, room) => SpaceOut(link, route, room));

        ImmutableArray<DiagramPoint> RouteAlong(string member)
        {
            var (other, start) = ((DiagramLink)elements[member], ShownEnds(link).Source.ElementId);
            return String.Equals(ShownEnds(other).Source.ElementId, start, StringComparison.Ordinal) ? other.Route : [.. other.Route.Reverse()];
        }
    }

    private bool EndsAtFold(DiagramLink link, TreeIndex trees, Func<string, DiagramElement?> findIn)
    {
        var (start, end) = trees.ShownEnds(link);
        return ((start, end) != OpenEnds(link, findIn)) || IsFoldedAt(start) || IsFoldedAt(end);

        bool IsFoldedAt(DiagramLinkEnd at) => (findIn(at.ElementId) is DiagramBox box) && index.IsFolded(box);
    }

    private ImmutableArray<DiagramRect> NodesAround(DiagramLink link, ObstacleIndex around)
    {
        var margin = (index.FindLinkType(link.Type)?.ObstacleMargin ?? LinkRouting.DefaultObstacleMargin) + 1;
        var (left, top) = (link.Route.Min(static x => x.X) - margin, link.Route.Min(static x => x.Y) - margin);
        var found = new List<DiagramRect>();
        around.Query(new DiagramRect(left, top, link.Route.Max(static x => x.X) + margin - left, link.Route.Max(static x => x.Y) + margin - top), link.Source.ElementId, link.Target.ElementId, found);
        return [.. found.OrderBy(static x => x.X).ThenBy(static x => x.Y).ThenBy(static x => x.Width).ThenBy(static x => x.Height)];
    }
}
