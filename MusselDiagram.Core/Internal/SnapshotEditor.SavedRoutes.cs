namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed partial class SnapshotEditor
{
    private Dictionary<ImmutableArray<string>, bool>? fittingSets;

    public static SnapshotEditor Open(DiagramSnapshot snapshot, SchemaIndex index) => new(Opened(snapshot, snapshot.Links), index);

    public SavedOpenRoute OpenRouteToSave(DiagramLink link)
    {
        var open = link.OpenRoute!;
        var beside = open.Beside.RemoveAll(x => source.Find(x) is not DiagramLink);
        return ComesBack(link) ? new SavedOpenRoute(open.Route, beside, open.Unseen.RemoveAll(x => source.Find(x) is not DiagramNode)) : new SavedOpenRoute([], beside, []);
    }

    private bool ComesBack(DiagramLink link)
    {
        var together = source.LanesOf(index).SetOf(link.Id);
        if (together.IsEmpty)
        {
            return StillFits(link);
        }

        fittingSets ??= [];
        if (!fittingSets.TryGetValue(together, out var fits))
        {
            fits = together.All(x => StillFits((DiagramLink)source.Find(x)!));
            fittingSets.Add(together, fits);
        }

        return fits;
    }

    private bool StillFits(DiagramLink link) =>
        (link.OpenRoute is { Route.IsEmpty: false } open) && (source.LanesOf(index).Find(link.Id) == open.Track) &&
        (HashAround(Opened(link, open), source.ObstaclesFor(index).In(null)) == open.Around);

    public static DiagramSnapshot LoadOpenRoutes(DiagramSnapshot snapshot, SchemaIndex index, Dictionary<string, SavedOpenRoute> saved)
    {
        var trees = snapshot.TreesOf(index);
        if (!trees.HasCollapsed)
        {
            return snapshot;
        }

        var source = Opened(snapshot, [.. snapshot.Links.Select(x => saved.TryGetValue(x.Id, out var open) && (open.Route.Length >= 2) ? x with { Route = open.Route, RouteState = DiagramRouteState.Routed } : x)]);
        var editor = new SnapshotEditor(source, index);
        var shown = source.ObstaclesFor(index).In(null);
        var sets = new Dictionary<ImmutableArray<string>, ImmutableArray<string>>();
        var elements = snapshot.Elements.ToBuilder();
        var links = snapshot.Links.ToBuilder();
        for (var i = 0; i < links.Count; i++)
        {
            var (link, before) = (links[i], source.Links[i]);
            if (!saved.TryGetValue(link.Id, out var open))
            {
                continue;
            }

            var beside = open.Beside.RemoveAll(x => snapshot.Find(x) is not DiagramLink);
            var hasRoute = !ReferenceEquals(before, link);
            if (!hasRoute && beside.IsEmpty)
            {
                continue;
            }

            links[i] = link with { OpenRoute = hasRoute ? editor.LoadOpenRoute(before, beside, trees, shown, saved, sets) : new OpenRoute([], source.LanesOf(index).Find(link.Id), 0, [], beside, [], []) };
            elements[link.Id] = links[i];
        }

        return new DiagramSnapshot(snapshot.Version, elements.ToImmutable(), snapshot.Nodes, snapshot.Groups, links.MoveToImmutable(), snapshot.SharedItems, snapshot.CachedObstacles, trees, snapshot.CachedLanes, snapshot.ManualLinks, snapshot.TakeSegments());
    }

    private OpenRoute LoadOpenRoute(DiagramLink before, ImmutableArray<string> beside, TreeIndex trees, ObstacleIndex shown, Dictionary<string, SavedOpenRoute> saved, Dictionary<ImmutableArray<string>, ImmutableArray<string>> sets)
    {
        var lanes = source.LanesOf(index);
        var together = lanes.SetOf(before.Id);
        var hidden = NodesToWaitFor(before, trees, null, sets);
        var near = NodesBeside(before, shown);
        var own = saved[before.Id].Unseen;
        var unseen = together.IsEmpty ? own : [.. together.SelectMany(x => saved.TryGetValue(x, out var open) ? open.Unseen : [])];
        if (!unseen.IsEmpty)
        {
            hidden = hidden.RemoveAll(unseen.Contains);
            near = near.RemoveAll(x => unseen.Any(y => (source.Find(y) is DiagramNode node) && (node.Bounds == x)));
        }

        return new OpenRoute(before.Route, lanes.Find(before.Id), HashAround(before, shown), near, beside, hidden, own);
    }

    private static DiagramSnapshot Opened(DiagramSnapshot snapshot, ImmutableArray<DiagramLink> links)
    {
        var elements = snapshot.Elements.ToBuilder();
        foreach (var link in links)
        {
            if (!ReferenceEquals(elements[link.Id], link))
            {
                elements[link.Id] = link;
            }
        }

        return new DiagramSnapshot(snapshot.Version, elements.ToImmutable(), [.. snapshot.Nodes.Select(OpenBox)], [.. snapshot.Groups.Select(OpenBox)], links, snapshot.SharedItems);

        T OpenBox<T>(T box)
            where T : DiagramBox
        {
            if (!box.Collapsed)
            {
                return box;
            }

            var opened = box with { Collapsed = false };
            elements[box.Id] = opened;
            return opened;
        }
    }
}
