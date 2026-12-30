namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal static class Reconnection
{
    public static ImmutableArray<DiagramLink> Links(DiagramSnapshot snapshot, SchemaIndex index, IReadOnlyCollection<string> ids, IReadOnlyCollection<string> removed)
    {
        var gone = removed.ToHashSet(StringComparer.Ordinal);
        var chosen = ids.ToHashSet(StringComparer.Ordinal);
        var editor = new SnapshotEditor(snapshot, index) { SkipRoutes = true };
        editor.Delete(ids);
        var made = new HashSet<(DiagramLinkEnd Source, DiagramLinkEnd Target)>();
        var result = ImmutableArray.CreateBuilder<DiagramLink>();
        foreach (var entering in snapshot.Links)
        {
            if (chosen.Contains(entering.Id) || !gone.Contains(entering.Target.ElementId) || gone.Contains(entering.Source.ElementId))
            {
                continue;
            }

            foreach (var target in Targets(snapshot, entering.Target.ElementId, gone, chosen))
            {
                if (!made.Add((entering.Source, target)))
                {
                    continue;
                }

                var link = entering with { Id = DiagramIds.Create(), Target = target, Route = [], RouteState = default, RouteError = null, HandRoute = default, OpenRoute = null, LabelPositions = [] };
                if (DiagramRules.CheckConnection(editor.Build(snapshot.Version), index, link.Source, link.Target, link.Type, static _ => true, null, true) is null)
                {
                    editor.Add(link);
                    result.Add(link);
                }
            }
        }

        return result.ToImmutable();
    }

    private static List<DiagramLinkEnd> Targets(DiagramSnapshot snapshot, string start, HashSet<string> gone, HashSet<string> chosen)
    {
        var targets = new List<DiagramLinkEnd>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { start };
        var stack = new Stack<string>();
        stack.Push(start);
        while (stack.Count > 0)
        {
            foreach (var link in snapshot.GetLinks(stack.Pop(), DiagramLinkDirection.Out))
            {
                if (chosen.Contains(link.Id))
                {
                    continue;
                }

                if (!gone.Contains(link.Target.ElementId))
                {
                    targets.Add(link.Target);
                }
                else if (visited.Add(link.Target.ElementId))
                {
                    stack.Push(link.Target.ElementId);
                }
            }
        }

        return targets;
    }
}
