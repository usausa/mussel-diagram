namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed partial class SnapshotEditor
{
    public void Restore(HistoryStep step, bool checkRoutes)
    {
        var removed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, _, to) in step.Elements)
        {
            var mine = elements.GetValueOrDefault(id);
            AddDirty(mine);
            AddDirty(to);
            if ((mine is not null) && (mine.GetType() != to?.GetType()))
            {
                removed.Add(id);
            }
        }

        if (removed.Count > 0)
        {
            RemoveItems(removed);
        }

        foreach (var (id, _, to) in step.Elements)
        {
            if (to is null)
            {
                continue;
            }

            if (elements.GetValueOrDefault(id) is not { } mine)
            {
                Insert(to);
                Changes.MarkAdded(id);
            }
            else if (!SnapshotContent.Same(mine, to))
            {
                Put(to);
                Changes.MarkUpdated(id, PartsOf(mine, to));
                if ((mine is DiagramBox before) && (to is DiagramBox after))
                {
                    PortsChanged(before, after);
                }
            }
        }

        foreach (var (id, open) in step.OpenRoutes)
        {
            Put((DiagramLink)elements[id] with { OpenRoute = open });
        }

        Place(step.Places);
        TreesChanged();
        if (treesEdited)
        {
            UpdateHidden();
        }

        if (checkRoutes)
        {
            RerouteLinks();
        }

        ShownLanes = Lanes();
        Changes.Targets.UnionWith(step.Targets);

        void AddDirty(DiagramElement? element)
        {
            if (element is DiagramNode node)
            {
                dirty.Add((node.Id, node.Bounds));
            }
        }
    }

    public void Merge(HistoryStep step)
    {
        var missing = new Dictionary<string, DiagramElement>(StringComparer.Ordinal);
        var boxes = new Dictionary<string, ElementChange>(StringComparer.Ordinal);
        foreach (var change in step.Elements)
        {
            if ((change.From is null) && (change.To is { } element) && !elements.ContainsKey(change.Id))
            {
                missing.Add(change.Id, element);
            }
            else if ((change.From is DiagramBox) && (change.To is DiagramBox))
            {
                boxes.Add(change.Id, change);
            }
        }

        DiagramElement[] returning = [.. step.Places.Select(x => missing.GetValueOrDefault(x.Id)).OfType<DiagramElement>()];
        Return(returning.Where(static x => x is DiagramGroup { Kind: DiagramGroupKind.Tree }));
        Return(returning.Where(static x => x is DiagramNode));
        MergeBoxes(boxes);
        RemoveAdded(step);
        Return(returning.Where(static x => x is DiagramGroup { Kind: DiagramGroupKind.Overlay }));
        Return(returning.Where(static x => x is DiagramLink or DiagramSharedItem));
        foreach (var (id, from, to) in step.Elements)
        {
            if ((from is null) || (to is null))
            {
                continue;
            }

            switch (elements.GetValueOrDefault(id))
            {
                case DiagramLink link:
                    MergeLink(link, from, to);
                    break;
                case DiagramSharedItem item:
                    Try(() => Replace(ElementMerge.Merge(item, from, to, Find)));
                    break;
            }
        }

        Place(step.Places);
        reorder |= HasChildBeforeParent();
        newParents.Clear();
        arranged = true;
        restored = true;
        Complete();
        Changes.Targets.Clear();
        Changes.Targets.UnionWith(step.Targets);
    }

    public void Follow(DiagramSnapshot before, DiagramSnapshot after, IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            if ((elements.GetValueOrDefault(id) is not { } mine) || (before.Find(id) is not { } former) || (after.Find(id) is not { } now))
            {
                continue;
            }

            var merged = ElementMerge.Merge(mine, former, now, Find);
            Put((merged is DiagramLink { IsManual: false } link) && (former is DiagramLink a) && (now is DiagramLink b) && !SnapshotContent.SameRoute(a, b)
                ? link with { RouteState = DiagramRouteState.Provisional }
                : merged);
            rerouted.Add(id);
        }

        FitManualLinks();
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (DiagramException)
        {
        }
    }

    private static DiagramBox WithParent(DiagramBox box, string? parentId) =>
        box is DiagramNode { Attachment: not null } node ? node with { ParentId = parentId, Attachment = null } : box with { ParentId = parentId };

    private bool IsTreeGroup(string id) => elements.GetValueOrDefault(id) is DiagramGroup { Kind: DiagramGroupKind.Tree };

    private void Return(IEnumerable<DiagramElement> returning)
    {
        foreach (var element in returning)
        {
            var fitted = element switch
            {
                DiagramGroup { Kind: DiagramGroupKind.Overlay } overlay => overlay with { MemberIds = overlay.MemberIds.RemoveAll(x => (elements.GetValueOrDefault(x) is not DiagramNode) && !IsTreeGroup(x)) },
                DiagramBox { ParentId: { } parentId } box when !IsTreeGroup(parentId) => WithParent(box, null),
                _ => element
            };
            Try(() => Add(fitted));
        }
    }

    private void MergeBoxes(Dictionary<string, ElementChange> boxes)
    {
        var chain = new Stack<ElementChange>();
        foreach (var id in boxes.Keys.ToArray())
        {
            for (var next = id; (next is not null) && boxes.Remove(next, out var change); next = ((DiagramBox)change.To!).ParentId)
            {
                chain.Push(change);
            }

            while (chain.TryPop(out var change))
            {
                if ((elements.GetValueOrDefault(change.Id) is not DiagramBox box) || (ElementMerge.Merge(box, change.From!, change.To!, Find) is not DiagramBox merged))
                {
                    continue;
                }

                if (!String.Equals(merged.ParentId, box.ParentId, StringComparison.Ordinal) && HasCycle(merged))
                {
                    merged = merged with { ParentId = box.ParentId };
                }

                Try(() => Replace(merged));
            }
        }
    }

    private void MergeLink(DiagramLink link, DiagramElement from, DiagramElement to)
    {
        var merged = (DiagramLink)ElementMerge.Merge(link, from, to, Find);
        if (ElementMerge.TakesManualRoute(link, from, to))
        {
            var taken = (DiagramLink)to;
            Try(() => Replace(merged with { Route = taken.OwnRoute, RouteState = taken.RouteState, RouteError = taken.RouteError, HandRoute = default }));
            return;
        }

        var form = FormOf(merged);
        if (!link.IsManual && (from is DiagramLink former) && (to is DiagramLink { IsManual: false } recorded) && !SnapshotContent.SameRoute(former, recorded))
        {
            staleLinks.Add(link.Id);
            if ((form == FormOf(recorded)) && Meets(recorded.Route, AnchorsOf(merged)))
            {
                Try(() => ReplaceWithRoute(merged with { Route = recorded.Route, RouteState = recorded.RouteState, RouteError = recorded.RouteError }));
                return;
            }
        }

        Try(() => Replace((form == FormOf(link)) || link.IsManual ? merged : merged with { Route = [] }));
    }

    private void RemoveAdded(HistoryStep step)
    {
        var added = step.Elements.Where(x => (x.To is null) && elements.ContainsKey(x.Id)).Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        if (added.Count == 0)
        {
            return;
        }

        foreach (var box in groups.Items.Concat<DiagramBox>(nodes.Items).Where(x => (x.ParentId is { } parentId) && added.Contains(parentId) && !added.Contains(x.Id)).ToArray())
        {
            var parentId = box.ParentId;
            while ((parentId is not null) && added.Contains(parentId))
            {
                parentId = ((DiagramBox)elements[parentId]).ParentId;
            }

            Replace(WithParent(box, parentId));
        }

        Delete(added);
    }

    private bool HasChildBeforeParent()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in groups.Items)
        {
            if ((group.ParentId is { } parentId) && !seen.Contains(parentId))
            {
                return true;
            }

            seen.Add(group.Id);
        }

        return false;
    }

    private void Place(ImmutableArray<ElementPlace> order)
    {
        if (order.IsEmpty)
        {
            return;
        }

        Place(nodes, order);
        Place(groups, order);
        Place(links, order);
        Place(sharedItems, order);
        TreesChanged();
        foreach (var place in order)
        {
            if (elements.GetValueOrDefault(place.Id) is DiagramLink)
            {
                LaneChanged(place.Id);
            }
        }
    }

    private void Place<T>(ElementList<T> list, ImmutableArray<ElementPlace> order)
        where T : DiagramElement
    {
        if (ElementOrder.Restore(list.Items, order, Find) is not { } result)
        {
            return;
        }

        foreach (var (former, now) in list.Items.Where(x => source.Contains(x.Id)).Zip(result.Where(x => source.Contains(x.Id))))
        {
            if (!String.Equals(former.Id, now.Id, StringComparison.Ordinal))
            {
                Changes.MarkUpdated(now.Id, DiagramChangeParts.Order);
            }
        }

        list.Reset(result);
    }
}
