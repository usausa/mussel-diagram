namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed partial class SnapshotEditor
{
    private readonly HashSet<string> waiting = new(StringComparer.Ordinal);

    private readonly HashSet<string> movedRoutes = new(StringComparer.Ordinal);

    private LinkSegments? segments;

    private LinkSegments Segments()
    {
        if (segments is not null)
        {
            return segments;
        }

        if ((source.TakeSegments() is { } former) && ReferenceEquals(former.Schema, index))
        {
            foreach (var id in movedRoutes)
            {
                if (source.Find(id) is DiagramLink before)
                {
                    former.Remove(before);
                }

                if (elements.GetValueOrDefault(id) is DiagramLink after)
                {
                    former.Add(after);
                }
            }

            segments = former;
        }
        else
        {
            segments = new LinkSegments(index);
            foreach (var link in links.AsSpan())
            {
                segments.Add(link);
            }
        }

        movedRoutes.Clear();
        return segments;
    }

    private LinkSegments? TakeSegments()
    {
        var taken = segments ?? (source.HasSegments && !SkipRoutes ? Segments() : null);
        segments = null;
        return taken;
    }

    private void RouteChanged(DiagramLink? before, DiagramLink? after)
    {
        if ((before is not null) && (after is not null) && (before.Route == after.Route) && (FormOf(before) == FormOf(after)))
        {
            return;
        }

        if (segments is null)
        {
            movedRoutes.Add((before ?? after)!.Id);
            return;
        }

        if (before is not null)
        {
            segments.Remove(before);
        }

        if (after is not null)
        {
            segments.Add(after);
        }
    }

    private ImmutableArray<DiagramPoint> SpaceOut(DiagramLink link, ImmutableArray<DiagramPoint> route, RouteRoom room) =>
        route.Length < 4 ? route : SpacingOf(link).Space(route, room);

    private LinkSpacing SpacingOf(DiagramLink link, IReadOnlyCollection<string>? beside = null)
    {
        var (from, to) = ShownEnds(link);
        var fold = FoldOf(link);
        var together = KnowsLanes ? Lanes().Find(link.Id) is LinkLane lane ? lane.Set.Ids : [] : [];
        return new LinkSpacing(Segments(), index.Schema.GridSize, IsShown, IsSeparate);

        bool IsShown(string id) =>
            !String.Equals(id, link.Id, StringComparison.Ordinal) && !waiting.Contains(id) && !together.Contains(id) &&
            (elements.GetValueOrDefault(id) is DiagramLink { RouteState: not DiagramRouteState.Provisional }) && IsBeside(id);

        bool IsBeside(string id) => !KnowsTrees || (!Trees().IsInClosedBranch(id) && String.Equals(Trees().FoldOf(id), fold, StringComparison.Ordinal));

        bool IsSeparate(string id)
        {
            if (!IsShown(id) || (beside?.Contains(id) == true))
            {
                return false;
            }

            var (start, end) = ShownEnds((DiagramLink)elements[id]);
            return (start != from) && (end != to);
        }
    }

    private bool KnowsTrees => index.NeedsTrees && (!treesEdited || (currentTrees is not null));

    private string? FoldOf(DiagramLink link) => KnowsTrees ? Trees().FoldOf(link) : null;
}
