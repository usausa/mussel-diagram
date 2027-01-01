namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

internal sealed partial class SnapshotEditor
{
    private readonly Dictionary<string, OpenRoute> reopened = new(StringComparer.Ordinal);

    private Dictionary<string, ImmutableArray<string>>? unsettled;

    private List<DiagramRect>? around;

    private List<string>? aroundIds;

    private Dictionary<string, OpenRoute>? narrow;

    private void KeepOpenRoutes()
    {
        var trees = Trees();
        var former = source.TreesOf(index);
        if (!trees.HasCollapsed && !former.HasCollapsed)
        {
            return;
        }

        ObstacleIndex? shown = null;
        ObstacleIndex? formerShown = null;
        Dictionary<ImmutableArray<string>, ImmutableArray<string>>? waitedFor = null;
        List<FoldedLink>? folded = null;
        bool? opens = null;
        bool? shows = null;
        var hiding = HidingBounds(trees, former);
        var findBefore = source.Find;
        foreach (var link in links.AsSpan())
        {
            if (link.IsManual)
            {
                continue;
            }

            var isClosed = trees.IsInClosedBranch(link.Id);
            var isAway = isClosed || EndsAtFold(link, trees, find);
            if (link.OpenRoute is { } kept)
            {
                if (isAway || AnyHidden(kept.Hidden.AsSpan(), trees.FoldOf(link.Id), trees))
                {
                    continue;
                }

                if (!trees.HasCollapsed || (opens ??= former.Hidden.Any(x => Opens(x, trees, former))))
                {
                    Reopen(link, kept, shown ??= new ObstacleIndex(nodes.Items));
                }
            }
            else if (!isAway && (shows ??= former.HasCollapsed && ((Changes.Updated.Count > 0) || (opens ??= former.Hidden.Any(x => Opens(x, trees, former))))) && !HasOneShape(link) && (source.Find(link.Id) is DiagramLink hiddenBefore) && (former.IsInClosedBranch(link.Id) || EndsAtFold(hiddenBefore, former, findBefore)))
            {
                Unsettle(link, []);
            }
            else if ((isAway ? !isClosed || !former.IsInClosedBranch(link.Id) : hiding is not null) && (OpenBefore(link, former) is { } before) && !KeepsToItsEnds(before))
            {
                var hidden = NodesToWaitFor(before, trees, isAway ? null : hiding, waitedFor ??= []);
                if (isAway || !hidden.IsEmpty)
                {
                    formerShown ??= former.Hidden.Count == 0 ? source.ObstaclesFor(index).In(null) : new ObstacleIndex(source.Nodes);
                    (folded ??= []).Add(new FoldedLink(link, before, former.ShownEnds(before), former.FoldOf(link.Id), HashAround(before, formerShown), hidden, former.Hidden.Count == 0 ? [] : UnseenAlong(before, formerShown, hidden)));
                }
            }
        }

        if (narrow is not null)
        {
            NarrowSets(narrow);
        }

        if (folded is not null)
        {
            Remember(folded, former);
        }
    }

    private ImmutableArray<string> NodesToWaitFor(DiagramLink before, TreeIndex trees, DiagramRect? hiding, Dictionary<ImmutableArray<string>, ImmutableArray<string>> sets)
    {
        var fold = source.TreesOf(index).FoldOf(before.Id);
        if ((hiding is not null) && !String.Equals(trees.FoldOf(before.Id), fold, StringComparison.Ordinal))
        {
            return [];
        }

        var together = source.LanesOf(index).SetOf(before.Id);
        if (together.IsEmpty)
        {
            return HidesAlong(before, fold, hiding, trees) ? [.. aroundIds!] : [];
        }

        if (!sets.TryGetValue(together, out var hidden))
        {
            hidden = HiddenAlong(together, fold, hiding, trees);
            sets.Add(together, hidden);
        }

        return hidden;
    }

    private ImmutableArray<string> UnseenAlong(DiagramLink before, ObstacleIndex all, ImmutableArray<string> seen)
    {
        NodesAlong(before, RoomBeside, all, string.Empty, string.Empty);
        aroundIds!.RemoveAll(seen.Contains);
        return [.. aroundIds];
    }

    private void Unsettle(DiagramLink link, ImmutableArray<string> beside)
    {
        (unsettled ??= new Dictionary<string, ImmutableArray<string>>(StringComparer.Ordinal)).Add(link.Id, beside);
        if (source.TreesOf(index).IsInClosedBranch(link.Id) && (link.RouteState == DiagramRouteState.Routed) && !HasRouter(link) && Fits(link))
        {
            reopened.Add(link.Id, new OpenRoute(link.Route, null, 0, [], beside, [], []));
        }
    }

    private void GiveWay()
    {
        if (unsettled is null)
        {
            return;
        }

        foreach (var link in links.AsSpan())
        {
            if (!unsettled.ContainsKey(link.Id) && (link.RouteState == DiagramRouteState.Routed) && (link.OpenRoute is null) && (source.Find(link.Id) is DiagramLink before) && (before.Route == link.Route) && !HasRouter(link) &&
                !Trees().IsInClosedBranch(link.Id) && Lanes().SetOf(link.Id).IsEmpty && LiesOnUnsettled(link))
            {
                Reroute(link, false);
            }
        }
    }

    private bool LiesOnUnsettled(DiagramLink link)
    {
        var (from, to) = ShownEnds(link);
        var fold = Trees().FoldOf(link.Id);
        return new LinkSpacing(Segments(), 0, static _ => false, IsNew).Overlaps([link.Route]);

        bool IsNew(string id)
        {
            if (!unsettled!.TryGetValue(id, out var beside) || beside.Contains(link.Id) || !String.Equals(Trees().FoldOf(id), fold, StringComparison.Ordinal) || (elements[id] is not DiagramLink { RouteState: not DiagramRouteState.Provisional } other))
            {
                return false;
            }

            var (start, end) = ShownEnds(other);
            return (start != from) && (end != to);
        }
    }

    private void Remember(List<FoldedLink> folded, TreeIndex former)
    {
        var drawn = Segments();
        var foldedBeside = links.Items.SelectMany(static x => x.OpenRoute?.Beside.Select(y => (Beside: y, x.Id)) ?? []).ToLookup(static x => x.Beside, static x => x.Id, StringComparer.Ordinal);
        FindLinksUnder(folded, former, drawn);
        FindLinksOver(folded, former, drawn);
        foreach (var link in folded)
        {
            link.Beside.UnionWith(foldedBeside[link.Link.Id]);
            Put(link.Link with
            {
                OpenRoute = new OpenRoute(
                    link.Before.Route,
                    source.LanesOf(index).Find(link.Link.Id),
                    link.Around,
                    NodesBeside(link.Before, source.ObstaclesFor(index).In(link.Fold)),
                    link.Beside.Count == 0 ? [] : [.. link.Beside],
                    link.Hidden,
                    link.Unseen)
            });
        }
    }

    private DiagramLink? OpenBefore(DiagramLink link, TreeIndex former) =>
        (source.Find(link.Id) is DiagramLink { RouteState: DiagramRouteState.Routed } before) &&
        String.Equals(before.Type, link.Type, StringComparison.Ordinal) && (FormOf(before) == FormOf(link)) && !EndsAtFold(before, former, source.Find)
            ? before
            : null;

    private bool KeepsToItsEnds(DiagramLink link)
    {
        if (!HasOneShape(link))
        {
            return false;
        }

        foreach (var id in source.LanesOf(index).SetOf(link.Id))
        {
            if (!HasOneShape((DiagramLink)source.Find(id)!))
            {
                return false;
            }
        }

        return true;
    }

    private bool HasRouter(DiagramLink link) => (index.FindLinkType(link.Type)?.Router ?? index.Schema.Router) is not null;

    private bool HasOneShape(DiagramLink link)
    {
        if (HasRouter(link))
        {
            return false;
        }

        var route = link.Route;
        return FormOf(link) switch
        {
            DiagramLineForm.Straight => (route.Length == 2) && !route[0].X.Equals(route[1].X) && !route[0].Y.Equals(route[1].Y),
            DiagramLineForm.Curved => route.Length == 4,
            _ => false
        };
    }

    private bool Opens(string id, TreeIndex trees, TreeIndex former) =>
        trees.IsHidden(id) ? (former.FoldOf(id) is { } fold) && String.Equals(trees.FoldOf(id), former.FoldOf(fold), StringComparison.Ordinal) : elements.ContainsKey(id);

    private static bool AnyHidden(ReadOnlySpan<string> ids, string? fold, TreeIndex trees)
    {
        foreach (var id in ids)
        {
            if (trees.IsInClosedBranch(id) || !String.Equals(trees.FoldOf(id), fold, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private DiagramRect? HidingBounds(TreeIndex trees, TreeIndex former)
    {
        DiagramRect? bounds = null;
        foreach (var node in nodes.AsSpan())
        {
            if (trees.IsHidden(node.Id) && (!former.IsHidden(node.Id) || !String.Equals(trees.FoldOf(node.Id), former.FoldOf(node.Id), StringComparison.Ordinal)) && (source.Find(node.Id) is DiagramNode before))
            {
                bounds = bounds is { } hiding ? Union(hiding, before.Bounds) : before.Bounds;
            }
        }

        return bounds;
    }

    private ImmutableArray<string> HiddenAlong(ImmutableArray<string> together, string? fold, DiagramRect? hiding, TreeIndex trees)
    {
        DiagramLink[] lines = [.. together.Select(x => (DiagramLink)source.Find(x)!)];
        return lines.Any(x => HidesAlong(x, fold, hiding, trees)) ? [.. lines.SelectMany(x => IdsAlong(x, fold)).Distinct(StringComparer.Ordinal)] : [];
    }

    private bool HidesAlong(DiagramLink link, string? fold, DiagramRect? hiding, TreeIndex trees) =>
        hiding is { } area ? OverlapsRoute(link.Route, Expanded(area, MarginOf(link) + RoomBeside)) && AnyHidden(CollectionsMarshal.AsSpan(IdsAlong(link, fold)), fold, trees) : IdsAlong(link, fold).Count > 0;

    private List<string> IdsAlong(DiagramLink link, string? fold)
    {
        NodesAlong(link, RoomBeside, source.ObstaclesFor(index).In(fold), string.Empty, string.Empty);
        return aroundIds!;
    }

    private double RoomBeside => (source.LanesOf(index).MaxSpread * 2) + 1;

    private static DiagramLink Opened(DiagramLink link, OpenRoute open) =>
        link with { Route = open.Route, RouteState = DiagramRouteState.Routed, RouteError = null, OpenRoute = null };

    private void Reopen(DiagramLink link, OpenRoute open, ObstacleIndex shown)
    {
        var opened = Opened(link, open);
        var course = CourseOf(opened);
        var keepsTrack = Lanes().Find(link.Id) == open.Track;
        if (!keepsTrack || !KeepsShape(open.Route, course) || (HashAround(opened, shown) != open.Around))
        {
            Put(link with { OpenRoute = null });
            if (!keepsTrack)
            {
                staleLinks.Add(link.Id);
            }
            else
            {
                Unsettle((DiagramLink)elements[link.Id], open.Beside);
            }

            return;
        }

        if (course.IsRouted && !course.Avoids(opened.Route, ObstaclesOf(link), link.Source.ElementId, link.Target.ElementId))
        {
            Put(link with { OpenRoute = null });
            narrow ??= new Dictionary<string, OpenRoute>(StringComparer.Ordinal);
            TryNarrow(narrow, opened, course, open);
            return;
        }

        Put(opened);
        reopened.Add(link.Id, open);
        Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
    }

    private bool TryNarrow(Dictionary<string, OpenRoute> routes, DiagramLink link, LinkCourse course, OpenRoute open)
    {
        if (NodesAlong(link, (course.Spread * 2) + 1, ObstaclesOf(link), string.Empty, string.Empty).Exists(x => !open.Near.Contains(x)))
        {
            return false;
        }

        routes.Add(link.Id, open);
        staleLinks.Add(link.Id);
        return true;
    }

    private void NarrowSets(Dictionary<string, OpenRoute> routes)
    {
        foreach (var id in routes.Keys.ToArray().SelectMany(x => Lanes().SetOf(x)))
        {
            if (reopened.TryGetValue(id, out var open) && (elements[id] is DiagramLink link) && TryNarrow(routes, link, CourseOf(link), open))
            {
                reopened.Remove(id);
            }
        }
    }

    private bool ReturnsInTurn(string id)
    {
        if ((narrow is null) || !narrow.ContainsKey(id))
        {
            return false;
        }

        if (reopened.ContainsKey(id))
        {
            return true;
        }

        var together = Lanes().SetOf(id);
        var all = together.IsEmpty ? [id] : together;
        if (!all.All(narrow.ContainsKey))
        {
            return false;
        }

        foreach (var x in all)
        {
            Put(Opened((DiagramLink)elements[x], narrow[x]));
            reopened.Add(x, narrow[x]);
            Changes.MarkUpdated(x, DiagramChangeParts.Route);
        }

        if (!Overlaps(id))
        {
            return true;
        }

        foreach (var x in all)
        {
            KeepWhileFolded(x, narrow[x]);
            narrow.Remove(x);
            reopened.Remove(x);
        }

        return false;
    }

    private void KeepWhileFolded(string id, OpenRoute open)
    {
        if (Trees().HasCollapsed && (unsettled?.ContainsKey(id) != true))
        {
            Put((DiagramLink)elements[id] with { OpenRoute = open });
        }
    }

    private void FindLinksUnder(List<FoldedLink> folded, TreeIndex trees, LinkSegments drawn)
    {
        var current = new StrongBox<FoldedLink>(folded[0]);
        var spacing = new LinkSpacing(drawn, 0, static _ => false, Note);
        foreach (var link in folded)
        {
            current.Value = link;
            var together = source.LanesOf(index).SetOf(link.Before.Id);
            ReadOnlySpan<ImmutableArray<DiagramPoint>> own = [link.Before.Route];
            spacing.Overlaps(together.IsEmpty ? own : RoutesAlong(together, link.Ends.Source, trees, source.Find));
        }

        bool Note(string id)
        {
            var link = current.Value!;
            if (!link.Beside.Contains(id) && IsApart(link, id, trees))
            {
                link.Beside.Add(id);
            }

            return false;
        }
    }

    private void FindLinksOver(List<FoldedLink> folded, TreeIndex trees, LinkSegments drawn)
    {
        var lanes = source.LanesOf(index);
        var lines = new FoldedLines(folded, lanes);
        HashSet<ImmutableArray<string>>? sets = null;
        var under = new List<FoldedLink>();
        foreach (var other in source.Links)
        {
            if (!lines.IsNear(other.Route, LinkSpacing.Gap + lanes.MaxSpread))
            {
                continue;
            }

            under.Clear();
            var together = lanes.SetOf(other.Id);
            if (together.IsEmpty)
            {
                lines.FindUnder([other.Route], under);
                Note(other.Id, 0);
            }
            else if ((sets ??= []).Add(together))
            {
                lines.FindUnder(RoutesAlong(together, trees.ShownEnds(other).Source, trees, source.Find), under);
                foreach (var id in together)
                {
                    Note(id, lanes.MaxSpread);
                }
            }
        }

        void Note(string id, double reach)
        {
            foreach (var link in under)
            {
                if (!link.Beside.Contains(id) && (find(id) is DiagramLink other) && drawn.Touches(other, link.Before.Route, reach) && IsApart(link, id, trees))
                {
                    link.Beside.Add(id);
                }
            }
        }
    }

    private bool IsApart(FoldedLink link, string id, TreeIndex trees)
    {
        if (trees.IsInClosedBranch(id) || !String.Equals(trees.FoldOf(id), link.Fold, StringComparison.Ordinal) || (source.Find(id) is not DiagramLink other))
        {
            return false;
        }

        var (start, end) = trees.ShownEnds(other);
        return (start != link.Ends.Source) && (end != link.Ends.Target);
    }

    private bool Overlaps(string id)
    {
        var link = (DiagramLink)elements[id];
        var together = Lanes().SetOf(id);
        if (!together.IsEmpty)
        {
            return SpacingOf(link, [.. together.SelectMany(x => reopened.GetValueOrDefault(x)?.Beside ?? [])]).Overlaps(RoutesAlong(together, ShownEnds(link).Source, Trees(), find));
        }

        var spacing = SpacingOf(link, reopened[id].Beside);
        return spacing.Overlaps([link.Route]) &&
            !CourseOf(link).IsSpaced(link.Route, ObstaclesOf(link), link.Source.ElementId, link.Target.ElementId, (route, room) => route.Length < 4 ? route : spacing.Space(route, room));
    }

    private bool WaitsForSet(string id) => Lanes().SetOf(id).Any(waiting.Contains);

    private static ImmutableArray<DiagramPoint>[] RoutesAlong(ImmutableArray<string> set, DiagramLinkEnd start, TreeIndex trees, Func<string, DiagramElement?> findIn)
    {
        var routes = new ImmutableArray<DiagramPoint>[set.Length];
        for (var i = 0; i < routes.Length; i++)
        {
            var link = (DiagramLink)findIn(set[i])!;
            routes[i] = String.Equals(trees.ShownEnds(link).Source.ElementId, start.ElementId, StringComparison.Ordinal) ? link.Route : [.. link.Route.Reverse()];
        }

        return routes;
    }

    private bool EndsAtFold(DiagramLink link, TreeIndex trees, Func<string, DiagramElement?> findIn)
    {
        var (start, end) = trees.ShownEnds(link);
        return ((start, end) != OpenEnds(link, findIn)) || IsFoldedAt(start) || IsFoldedAt(end);

        bool IsFoldedAt(DiagramLinkEnd at) => (findIn(at.ElementId) is DiagramBox box) && index.IsFolded(box);
    }

    private long HashAround(DiagramLink link, ObstacleIndex shown)
    {
        var hash = 0L;
        foreach (var node in NodesWithin(link, MarginOf(link) + 1, shown, link.Source.ElementId, link.Target.ElementId))
        {
            hash += ((long)HashCode.Combine(node.X, node.Y, node.Width, node.Height) << 32) ^ HashCode.Combine(node.Height, node.Width, node.Y, node.X);
        }

        return hash;
    }

    private ImmutableArray<DiagramRect> NodesBeside(DiagramLink link, ObstacleIndex shown)
    {
        var lanes = source.LanesOf(index);
        var together = lanes.SetOf(link.Id);
        return (together.IsEmpty ? IsNarrow(link) : together.Any(x => IsNarrow((DiagramLink)source.Find(x)!)))
            ? [.. NodesAlong(link, (lanes.MaxSpread * 2) + 1, shown, string.Empty, string.Empty)]
            : [];

        bool IsNarrow(DiagramLink line) =>
            (NodesAlong(line, 0, shown, line.Source.ElementId, line.Target.ElementId).Count > 0) || RunsInto(line, line.Source) || RunsInto(line, line.Target);

        bool RunsInto(DiagramLink line, DiagramLinkEnd end) => OrthogonalRouter.Crosses(line.Route, ((DiagramBox)source.Find(end.ElementId)!).Bounds);
    }

    private List<DiagramRect> NodesAlong(DiagramLink link, double room, ObstacleIndex shown, string exceptA, string exceptB)
    {
        var margin = MarginOf(link) + room;
        var found = NodesWithin(link, margin, shown, exceptA, exceptB);
        for (var i = found.Count - 1; i >= 0; i--)
        {
            if (!OrthogonalRouter.Crosses(link.Route, Expanded(found[i], margin)))
            {
                found.RemoveAt(i);
                aroundIds!.RemoveAt(i);
            }
        }

        return found;
    }

    private List<DiagramRect> NodesWithin(DiagramLink link, double margin, ObstacleIndex shown, string exceptA, string exceptB)
    {
        var (left, top, right, bottom) = (Double.PositiveInfinity, Double.PositiveInfinity, Double.NegativeInfinity, Double.NegativeInfinity);
        foreach (var point in link.Route)
        {
            (left, top, right, bottom) = (Math.Min(left, point.X), Math.Min(top, point.Y), Math.Max(right, point.X), Math.Max(bottom, point.Y));
        }

        around ??= [];
        around.Clear();
        aroundIds ??= [];
        aroundIds.Clear();
        shown.Query(new DiagramRect(left - margin, top - margin, right - left + (margin * 2), bottom - top + (margin * 2)), exceptA, exceptB, around, aroundIds);
        return around;
    }

    private bool FitsAsBefore(DiagramLink link, string? fold)
    {
        HashSet<DiagramRect> known = [.. NodesAlong(link, 0, source.ObstaclesFor(index).In(fold), string.Empty, string.Empty)];
        return NodesAlong(link, 0, ObstaclesOf(link), string.Empty, string.Empty).TrueForAll(known.Contains);
    }

    private static DiagramRect Expanded(DiagramRect rect, double margin) => new(rect.X - margin, rect.Y - margin, rect.Width + (margin * 2), rect.Height + (margin * 2));

    private double MarginOf(DiagramLink link) => index.FindLinkType(link.Type)?.ObstacleMargin ?? LinkRouting.DefaultObstacleMargin;
}
