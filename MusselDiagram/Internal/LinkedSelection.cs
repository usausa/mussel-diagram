namespace MusselDiagram.Internal;

using System.Runtime.InteropServices;

internal static class LinkedSelection
{
    public static bool HasLinks(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> selection, DiagramLinkDirection direction)
    {
        var trees = snapshot.TreesOf(index);
        return selection.Any(id => snapshot.Find(id) switch
        {
            DiagramLink => true,
            DiagramBox box => Leaves(box.Id) || (index.IsFolded(box) && snapshot.GetDescendants(box.Id).Any(x => Leaves(x.Id))),
            _ => false
        });

        bool Leaves(string id) => snapshot.GetLinks(id, direction).Any(x => !trees.IsHidden(x.Id));
    }

    public static IEnumerable<string> Reached(DiagramSnapshot snapshot, SchemaIndex index, IReadOnlyList<string> selection, DiagramLinkDirection direction) =>
        Follow(snapshot, index, selection, direction).Where(x => ElementPermissions.Allows(x, index, DiagramPermissions.Select)).Select(static x => x.Id);

    public static List<DiagramElement> Follow(DiagramSnapshot snapshot, SchemaIndex index, IReadOnlyList<string> starts, DiagramLinkDirection direction, params ReadOnlySpan<string> closed)
    {
        var trees = snapshot.TreesOf(index);
        var links = new Dictionary<string, List<DiagramLink>>(StringComparer.Ordinal);
        foreach (var link in snapshot.Links)
        {
            if (trees.IsHidden(link.Id))
            {
                continue;
            }

            var (source, target) = trees.VisibleEnds(link);
            if (direction != DiagramLinkDirection.In)
            {
                Leave(source.ElementId, link);
            }

            if (direction != DiagramLinkDirection.Out)
            {
                Leave(target.ElementId, link);
            }
        }

        var reached = new List<DiagramElement>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in closed)
        {
            visited.Add(id);
        }

        var queue = new Queue<string>();
        foreach (var id in starts)
        {
            if (snapshot.Find(id) is DiagramLink link)
            {
                Pass(link);
            }
            else if (visited.Add(id))
            {
                queue.Enqueue(id);
            }
        }

        while (queue.Count > 0)
        {
            foreach (var link in links.GetValueOrDefault(queue.Dequeue()) ?? [])
            {
                Pass(link);
            }
        }

        return reached;

        void Leave(string id, DiagramLink link) => (CollectionsMarshal.GetValueRefOrAddDefault(links, id, out _) ??= []).Add(link);

        void Pass(DiagramLink link)
        {
            if (!visited.Add(link.Id))
            {
                return;
            }

            reached.Add(link);
            var (source, target) = trees.VisibleEnds(link);
            if (direction != DiagramLinkDirection.Out)
            {
                Enter(source.ElementId);
            }

            if (direction != DiagramLinkDirection.In)
            {
                Enter(target.ElementId);
            }
        }

        void Enter(string id)
        {
            if (visited.Add(id) && (snapshot.Find(id) is { } element))
            {
                reached.Add(element);
                queue.Enqueue(id);
            }
        }
    }
}
