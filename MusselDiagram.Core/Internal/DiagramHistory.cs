namespace MusselDiagram.Internal;

internal sealed record HistoryStep(DiagramSnapshot Before, DiagramSnapshot After, ChangeSet Changes);

internal sealed class DiagramHistory
{
    private readonly List<HistoryStep> undo = [];

    private readonly List<HistoryStep> redo = [];

    public int Limit { get; set => field = Trim(value); } = 100;

    public bool CanUndo => undo.Count > 0;

    public bool CanRedo => redo.Count > 0;

    public void Clear()
    {
        undo.Clear();
        redo.Clear();
    }

    public void Add(DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes, DiagramHistoryMode mode, SchemaIndex index)
    {
        switch (mode)
        {
            case DiagramHistoryMode.Skip:
                Rebase(before, after, changes, index);
                break;
            case DiagramHistoryMode.Merge when (undo.Count > 0) && (redo.Count == 0):
                var last = undo[^1];
                var merged = last.Changes.Copy();
                merged.Merge(changes);
                undo[^1] = new HistoryStep(last.Before, after, merged);
                break;
            default:
                redo.Clear();
                undo.Add(new HistoryStep(before, after, changes));
                Trim(Limit);
                break;
        }
    }

    public HistoryStep Undo()
    {
        var step = undo[^1];
        undo.RemoveAt(undo.Count - 1);
        redo.Add(step);
        return step;
    }

    public HistoryStep Redo()
    {
        var step = redo[^1];
        redo.RemoveAt(redo.Count - 1);
        undo.Add(step);
        Trim(Limit);
        return step;
    }

    private static DiagramSnapshot Apply(DiagramSnapshot target, DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes, SchemaIndex index)
    {
        var editor = new SnapshotEditor(target, index) { SkipKindCheck = true, SkipAppRouter = true, DeferRoutes = true };
        if (changes.Deleted.Count > 0)
        {
            MoveToNewParents(editor, target, after, changes);
        }

        editor.Delete(changes.Deleted.Where(target.Contains));

        var added = changes.Added.ToHashSet(StringComparer.Ordinal);
        foreach (var group in after.Groups)
        {
            if (added.Contains(group.Id) && (group.Kind == DiagramGroupKind.Tree))
            {
                TryAdd(group);
            }
        }

        foreach (var node in after.Nodes)
        {
            if (added.Contains(node.Id))
            {
                TryAdd(node);
            }
        }

        foreach (var group in after.Groups)
        {
            if (added.Contains(group.Id) && (group.Kind == DiagramGroupKind.Overlay))
            {
                var members = group.MemberIds.Where(x => editor.Find(x) is DiagramNode or DiagramGroup { Kind: DiagramGroupKind.Tree }).ToArray();
                if (members.Length > 0)
                {
                    TryAdd(group with { MemberIds = [.. members] });
                }
            }
        }

        foreach (var link in after.Links)
        {
            if (added.Contains(link.Id))
            {
                TryAdd(link);
            }
        }

        foreach (var item in after.SharedItems)
        {
            if (added.Contains(item.Id))
            {
                TryAdd(item);
            }
        }

        foreach (var id in changes.Updated.Keys)
        {
            if ((editor.Find(id) is { } current) && (before.Find(id) is { } from) && (after.Find(id) is { } to))
            {
                var patched = Patch(from, to, current, editor, after, index);
                if (!ReferenceEquals(patched, current))
                {
                    try
                    {
                        editor.Replace(patched);
                    }
                    catch (DiagramException)
                    {
                    }
                }
            }
        }

        foreach (var (ids, move) in changes.Reorders)
        {
            editor.Reorder(ids.Where(x => editor.Find(x) is not null), move);
        }

        editor.Complete();
        return editor.Changes.HasChanges ? editor.Build(target.Version) : target;

        void TryAdd(DiagramElement element)
        {
            if (editor.Find(element.Id) is not null)
            {
                return;
            }

            try
            {
                editor.Add(element);
            }
            catch (DiagramException)
            {
            }
        }
    }

    private static void MoveToNewParents(SnapshotEditor editor, DiagramSnapshot target, DiagramSnapshot after, ChangeSet changes)
    {
        var deleted = changes.Deleted.ToHashSet(StringComparer.Ordinal);
        var top = new List<string>();
        var inside = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var node in target.Nodes)
        {
            Collect(node);
        }

        foreach (var group in target.Groups)
        {
            Collect(group);
        }

        editor.SetParent(top, null);
        foreach (var (parent, ids) in inside)
        {
            try
            {
                editor.SetParent(ids, parent);
            }
            catch (DiagramException)
            {
                foreach (var id in ids)
                {
                    try
                    {
                        editor.SetParent([id], parent);
                    }
                    catch (DiagramException)
                    {
                        editor.SetParent([id], null);
                    }
                }
            }
        }

        void Collect(DiagramBox box)
        {
            if ((box.ParentId is not { } former) || !deleted.Contains(former) || deleted.Contains(box.Id))
            {
                return;
            }

            if ((after.Find(box.Id) is DiagramBox { ParentId: { } parent }) && target.Contains(parent))
            {
                if (!inside.TryGetValue(parent, out var ids))
                {
                    ids = [];
                    inside[parent] = ids;
                }

                ids.Add(box.Id);
            }
            else
            {
                top.Add(box.Id);
            }
        }
    }

    private static bool RoutesOnly(ChangeSet changes) =>
        (changes.Added.Count == 0) && (changes.Deleted.Count == 0) && changes.Updated.Values.All(static x => x == DiagramChangeParts.Route);

    internal static DiagramSnapshot ApplyRoutes(DiagramSnapshot target, DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes, SchemaIndex index)
    {
        if (target.Nodes != before.Nodes)
        {
            return target;
        }

        var patched = new Dictionary<string, DiagramLink>(StringComparer.Ordinal);
        foreach (var id in changes.Updated.Keys)
        {
            if ((target.Find(id) is DiagramLink mine) && (after.Find(id) is DiagramLink theirs) &&
                (mine.Source == theirs.Source) && (mine.Target == theirs.Target) && String.Equals(mine.Type, theirs.Type, StringComparison.Ordinal) &&
                SameForm(mine, theirs, index) && SameEnd(mine.Source.ElementId) && SameEnd(mine.Target.ElementId))
            {
                patched[id] = mine with { Route = theirs.Route, RouteState = theirs.RouteState, RouteError = theirs.RouteError };
            }
        }

        if (patched.Count == 0)
        {
            return target;
        }

        var links = target.Links.ToBuilder();
        for (var i = 0; i < links.Count; i++)
        {
            if (patched.TryGetValue(links[i].Id, out var link))
            {
                links[i] = link;
            }
        }

        var elements = target.Elements.SetItems(patched.Select(static x => new KeyValuePair<string, DiagramElement>(x.Key, x.Value)));
        return new DiagramSnapshot(target.Version, elements, target.Nodes, target.Groups, links.MoveToImmutable(), target.SharedItems, target.CachedObstacles);

        bool SameEnd(string id) =>
            (target.Find(id) is { } mine) && (after.Find(id) is { } theirs) && SnapshotContent.Same(mine, theirs);
    }

    private static DiagramElement Patch(DiagramElement from, DiagramElement to, DiagramElement current, SnapshotEditor editor, DiagramSnapshot after, SchemaIndex index)
    {
        switch (current)
        {
            case DiagramBox box when (from is DiagramBox a) && (to is DiagramBox b):
                var bounds = box.Bounds;
                if (new DiagramPoint(a.Bounds.X, a.Bounds.Y) != new DiagramPoint(b.Bounds.X, b.Bounds.Y))
                {
                    bounds = bounds with { X = b.Bounds.X, Y = b.Bounds.Y };
                }

                if (new DiagramSize(a.Bounds.Width, a.Bounds.Height) != new DiagramSize(b.Bounds.Width, b.Bounds.Height))
                {
                    bounds = bounds with { Width = b.Bounds.Width, Height = b.Bounds.Height };
                }

                var parentId = Pick(a.ParentId, b.ParentId, box.ParentId);
                if ((parentId is not null) && (editor.Find(parentId) is not DiagramGroup { Kind: DiagramGroupKind.Tree }))
                {
                    parentId = box.ParentId;
                }

                var patched = box with
                {
                    Type = Pick(a.Type, b.Type, box.Type),
                    Data = PickData(a.Data, b.Data, box.Data),
                    Bounds = bounds,
                    ParentId = parentId,
                    Label = Pick(a.Label, b.Label, box.Label),
                    Texts = SnapshotContent.SameTexts(a.Texts, b.Texts) ? box.Texts : b.Texts,
                    Icon = Pick(a.Icon, b.Icon, box.Icon),
                    Look = Pick(a.Look, b.Look, box.Look),
                    Locked = Pick(a.Locked, b.Locked, box.Locked),
                    Permissions = Pick(a.Permissions, b.Permissions, box.Permissions)
                };
                if ((patched is DiagramNode node) && (a is DiagramNode nodeA) && (b is DiagramNode nodeB))
                {
                    patched = node with { Attachment = node.ParentId is null ? null : Pick(nodeA.Attachment, nodeB.Attachment, node.Attachment) };
                }

                if ((patched is DiagramGroup group) && (a is DiagramGroup groupA) && (b is DiagramGroup groupB) && !groupA.MemberIds.SequenceEqual(groupB.MemberIds, StringComparer.Ordinal))
                {
                    var members = groupB.MemberIds.Where(x => editor.Find(x) is DiagramNode or DiagramGroup { Kind: DiagramGroupKind.Tree }).ToArray();
                    if (members.Length > 0)
                    {
                        patched = group with { MemberIds = [.. members] };
                    }
                }

                return SnapshotContent.Same(patched, box) ? box : patched;
            case DiagramLink link when (from is DiagramLink a) && (to is DiagramLink b):
                var patchedLink = link with
                {
                    Type = Pick(a.Type, b.Type, link.Type),
                    Data = PickData(a.Data, b.Data, link.Data),
                    Source = (a.Source != b.Source) && (editor.Find(b.Source.ElementId) is DiagramBox) ? b.Source : link.Source,
                    Target = (a.Target != b.Target) && (editor.Find(b.Target.ElementId) is DiagramBox) ? b.Target : link.Target,
                    Label = Pick(a.Label, b.Label, link.Label),
                    Texts = SnapshotContent.SameTexts(a.Texts, b.Texts) ? link.Texts : b.Texts,
                    LabelPositions = SnapshotContent.SamePositions(a.LabelPositions, b.LabelPositions) ? link.LabelPositions : b.LabelPositions,
                    Look = Pick(a.Look, b.Look, link.Look),
                    Locked = Pick(a.Locked, b.Locked, link.Locked),
                    Permissions = Pick(a.Permissions, b.Permissions, link.Permissions)
                };
                if ((!a.Route.SequenceEqual(b.Route) || (a.RouteState != b.RouteState)) &&
                    (patchedLink.Source == b.Source) && (patchedLink.Target == b.Target) && SameForm(patchedLink, b, index) &&
                    SameEnd(b.Source.ElementId) && SameEnd(b.Target.ElementId))
                {
                    patchedLink = patchedLink with { Route = b.Route, RouteState = b.RouteState, RouteError = b.RouteError };
                }

                return SnapshotContent.Same(patchedLink, link) ? link : patchedLink;
            case DiagramSharedItem item when (from is DiagramSharedItem a) && (to is DiagramSharedItem b):
                var patchedItem = item with
                {
                    Type = Pick(a.Type, b.Type, item.Type),
                    Data = PickData(a.Data, b.Data, item.Data),
                    Label = Pick(a.Label, b.Label, item.Label)
                };
                return SnapshotContent.Same(patchedItem, item) ? item : patchedItem;
            default:
                return current;
        }

        bool SameEnd(string id) =>
            (editor.Find(id) is { } mine) && (after.Find(id) is { } theirs) && SnapshotContent.Same(mine, theirs);
    }

    private static T Pick<T>(T from, T to, T current) => EqualityComparer<T>.Default.Equals(from, to) ? current : to;

    private static bool SameForm(DiagramLink mine, DiagramLink theirs, SchemaIndex index) =>
        LinkRouting.FormOf(index.FindLinkType(mine.Type), mine.Look) == LinkRouting.FormOf(index.FindLinkType(theirs.Type), theirs.Look);

    private static object? PickData(object? from, object? to, object? current) => SnapshotContent.SameData(from, to) ? current : to;

    private void Rebase(DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes, SchemaIndex index)
    {
        var rebased = new Dictionary<DiagramSnapshot, DiagramSnapshot>(ReferenceEqualityComparer.Instance) { [before] = after };
        RebaseSteps(undo);
        RebaseSteps(redo);

        void RebaseSteps(List<HistoryStep> steps)
        {
            for (var i = steps.Count - 1; i >= 0; i--)
            {
                var step = steps[i];
                var stepBefore = Map(step.Before);
                var stepAfter = Map(step.After);
                if (SnapshotContent.Same(stepBefore, stepAfter))
                {
                    steps.RemoveAt(i);
                }
                else
                {
                    steps[i] = step with { Before = stepBefore, After = stepAfter };
                }
            }
        }

        DiagramSnapshot Map(DiagramSnapshot snapshot)
        {
            if (!rebased.TryGetValue(snapshot, out var result))
            {
                result = RoutesOnly(changes) ? ApplyRoutes(snapshot, before, after, changes, index) : Apply(snapshot, before, after, changes, index);
                rebased[snapshot] = result;
            }

            return result;
        }
    }

    private int Trim(int limit)
    {
        var count = Math.Max(limit, 0);
        if (undo.Count > count)
        {
            undo.RemoveRange(0, undo.Count - count);
        }

        return limit;
    }
}
