namespace MusselDiagram.Internal;

internal sealed partial class SnapshotEditor
{
    private bool merging;

    public void Merge(IReadOnlyList<DiagramElement> merged)
    {
        var ids = new HashSet<string>(merged.Count, StringComparer.Ordinal);
        foreach (var element in merged)
        {
            if (!ids.Add(element.Id))
            {
                throw new DiagramException($"The element '{element.Id}' is listed more than once.");
            }
        }

        merging = true;
        keepsPorts = true;
        var lostPorts = MergeBoxes(merged.Where(static x => x is DiagramNode or DiagramGroup).Cast<DiagramBox>());
        foreach (var element in merged.Where(static x => x is not (DiagramNode or DiagramGroup)))
        {
            if (elements.GetValueOrDefault(element.Id) is not { } current)
            {
                Add(element);
            }
            else if ((current is DiagramLink old) && (element is DiagramLink link))
            {
                if (LosesEnd(link, lostPorts))
                {
                    ValidateLink(link);
                }

                Replace(KeepRoute(old, link));
            }
            else
            {
                Replace(element);
            }
        }

        RemoveLinksTo(lostPorts);
        merging = false;
    }

    private Dictionary<string, HashSet<string>> MergeBoxes(IEnumerable<DiagramBox> merged)
    {
        var changed = new List<(DiagramBox? Before, DiagramBox Box)>();
        foreach (var box in merged)
        {
            var current = elements.GetValueOrDefault(box.Id);
            if (current is null)
            {
                CheckId(box);
                Insert(box);
                Changes.MarkAdded(box.Id);
            }
            else
            {
                CheckKind(current, box);
                if (SnapshotContent.Same(current, box))
                {
                    continue;
                }

                Put(box);
            }

            Changes.Targets.Add(box.Id);
            changed.Add((current as DiagramBox, box));
        }

        var retyped = new HashSet<string>(StringComparer.Ordinal);
        var lostPorts = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (before, box) in changed)
        {
            ValidateData(box);
            ValidateBox(box);
            if ((box is DiagramGroup) && !String.Equals(before?.ParentId, box.ParentId, StringComparison.Ordinal))
            {
                CheckCycle(box);
            }

            if (before is null)
            {
                BoxAdded(box);
                continue;
            }

            BoxReplaced(before, box);
            if (IsRetyped(before, box))
            {
                retyped.Add(box.Id);
            }

            if (LostPorts(before, box) is { } lost)
            {
                lostPorts.Add(box.Id, lost);
            }
        }

        if (retyped.Count > 0)
        {
            touched.UnionWith(ChildrenMap(retyped).Values.SelectMany(static x => x));
        }

        return lostPorts;
    }

    private static DiagramLink KeepRoute(DiagramLink old, DiagramLink link) =>
        !old.IsManual && !link.IsManual
            ? link with { Route = old.Route, RouteState = old.RouteState, RouteError = old.RouteError, HandRoute = old.HandRoute, OpenRoute = old.OpenRoute }
            : link;

    private DiagramLink WithRoute(DiagramLink link)
    {
        if (!merging)
        {
            return Track(RouteOf(link));
        }

        staleLinks.Add(link.Id);
        return Automatic(link);
    }
}
