namespace MusselDiagram.Internal;

internal static class TreeEdits
{
    private const double Nudge = 1;

    public static IDiagramTreeLayout? ArrangementOf(DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees, string id) =>
        ArrangementOf(id, index, trees, snapshot.Find);

    public static IDiagramTreeLayout? ArrangementOf(string id, SchemaIndex index, TreeIndex trees, Func<string, DiagramElement?> find) =>
        find(trees.RootOf(id)) is DiagramBox root ? index.TreeArrangementOf(root) : null;

    public static bool IsHeld(DiagramBox box, SchemaIndex index, TreeIndex trees, Func<string, DiagramElement?> find)
    {
        var parentId = trees.ParentOf(box.Id);
        for (var current = box; (current.ParentId is { } frameId) && (find(frameId) is DiagramGroup frame); current = frame)
        {
            if (index.FindBoxType(frame) is DiagramGroupType { Arrangement: not null })
            {
                return true;
            }

            if ((parentId is not null) && Encloses(frameId, parentId, find))
            {
                return false;
            }

            if ((trees.ParentOf(frameId) is not null) && (ArrangementOf(frameId, index, trees, find) is not null))
            {
                return true;
            }
        }

        return false;
    }

    public static bool InArrangedTree(DiagramSnapshot snapshot, SchemaIndex index, string id)
    {
        if (!index.HasTreeLinks)
        {
            return false;
        }

        var trees = snapshot.TreesOf(index);
        return (trees.ParentOf(id) is not null) && (ArrangementOf(snapshot, index, trees, id) is not null);
    }

    public static List<string>? Movers(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> ids, string targetId)
    {
        if (!index.HasTreeLinks || (snapshot.Find(targetId) is not DiagramBox))
        {
            return null;
        }

        var trees = snapshot.TreesOf(index);
        if (trees.IsInClosedBranch(targetId) || (ArrangementOf(snapshot, index, trees, targetId) is null))
        {
            return null;
        }

        var chosen = ids.ToHashSet(StringComparer.Ordinal);
        var movers = new List<string>();
        foreach (var id in chosen)
        {
            if (Covered(snapshot, trees, chosen, id))
            {
                continue;
            }

            if ((trees.ParentLinkOf(id) is null) || String.Equals(id, targetId, StringComparison.Ordinal) ||
                String.Equals(trees.ParentOf(id), targetId, StringComparison.Ordinal) || trees.DescendantsOf(id).Contains(targetId, StringComparer.Ordinal))
            {
                return null;
            }

            movers.Add(id);
        }

        return movers.Count > 0 ? movers : null;
    }

    public static DiagramReason? CheckReparent(DiagramSnapshot snapshot, SchemaIndex index, List<string> movers, string targetId)
    {
        var trees = snapshot.TreesOf(index);
        var target = (DiagramBox)snapshot.Find(targetId)!;
        var editor = new SnapshotEditor(snapshot, index) { SkipRoutes = true };
        foreach (var id in movers)
        {
            var link = (DiagramLink)snapshot.Find(trees.ParentLinkOf(id)!)!;
            if (!ElementPermissions.Allows(link, index, DiagramPermissions.Connect))
            {
                return new DiagramReason(DiagramReasonKind.Permission);
            }

            var source = SourceOf(index, target, link);
            var reason = DiagramRules.CheckConnection(editor.Build(snapshot.Version), index, source, link.Target, link.Type, x => !String.Equals(x.Id, link.Id, StringComparison.Ordinal), link.Id, true);
            if (reason is not null)
            {
                return reason;
            }

            editor.Reconnect(link.Id, DiagramLinkEndSide.Source, source);
        }

        return null;
    }

    public static void Reparent(SnapshotEditor editor, DiagramSnapshot snapshot, SchemaIndex index, List<string> movers, string targetId)
    {
        var trees = snapshot.TreesOf(index);
        var layout = ArrangementOf(snapshot, index, trees, targetId);
        var vertical = layout is DiagramTreeLayout { Direction: DiagramLayoutDirection.Down or DiagramLayoutDirection.Up };
        var toRoot = (layout is DiagramMindMapLayout) && String.Equals(trees.RootOf(targetId), targetId, StringComparison.Ordinal);
        var target = (DiagramBox)editor.Find(targetId)!;
        var last = Along(target);
        foreach (var child in trees.ChildrenOf(targetId))
        {
            if (!movers.Contains(child) && (editor.Find(child) is DiagramBox box))
            {
                last = Math.Max(last, Along(box));
            }
        }

        var ordered = movers.Select(editor.Find).OfType<DiagramBox>().OrderBy(Along).ThenBy(static x => x.Id, StringComparer.Ordinal).ToList();
        foreach (var box in ordered)
        {
            var link = (DiagramLink)editor.Find(trees.ParentLinkOf(box.Id)!)!;
            editor.Reconnect(link.Id, DiagramLinkEndSide.Source, SourceOf(index, target, link));
            last += Nudge;
            var center = index.ShownBounds(box).Center;
            var offset = vertical ? new DiagramPoint(last - center.X, 0) : new DiagramPoint(toRoot ? target.Bounds.Center.X - center.X : 0, last - center.Y);
            editor.Move([box.Id], offset);
        }

        double Along(DiagramBox box) => vertical ? index.ShownBounds(box).Center.X : index.ShownBounds(box).Center.Y;
    }

    public static DiagramPoint? Step(DiagramSnapshot snapshot, SchemaIndex index, string id, DiagramLayoutDirection key)
    {
        if (!index.HasTreeLinks || (snapshot.Find(id) is not DiagramBox box))
        {
            return null;
        }

        var trees = snapshot.TreesOf(index);
        if ((trees.ParentOf(id) is not { } parentId) || (ArrangementOf(snapshot, index, trees, id) is not { } layout) || (snapshot.Find(trees.RootOf(id)) is not DiagramBox root) || IsHeld(box, index, trees, snapshot.Find))
        {
            return null;
        }

        var center = index.ShownBounds(box).Center;
        var sideways = key is DiagramLayoutDirection.Left or DiagramLayoutDirection.Right;
        var mindMap = layout as DiagramMindMapLayout;
        var split = (mindMap is not null) && String.Equals(parentId, root.Id, StringComparison.Ordinal);
        if ((mindMap is not null) && sideways)
        {
            var side = key == DiagramLayoutDirection.Right ? 1 : -1;
            if (!split || (SideOf(root, box) == side))
            {
                return null;
            }

            var x = root.Bounds.Center.X + (side * ((root.Bounds.Width / 2) + LayoutValues.Positive(mindMap.LevelSpacing) + (box.Bounds.Width / 2)));
            return new DiagramPoint(x - center.X, 0);
        }

        if ((mindMap is null) && (sideways != (layout is DiagramTreeLayout { Direction: DiagramLayoutDirection.Down or DiagramLayoutDirection.Up })))
        {
            return null;
        }

        var siblings = new List<DiagramBox>();
        foreach (var child in trees.ChildrenOf(parentId))
        {
            if (!trees.IsInClosedBranch(child) && String.Equals(trees.ParentOf(child), parentId, StringComparison.Ordinal) && (snapshot.Find(child) is DiagramBox sibling) && !IsHeld(sibling, index, trees, snapshot.Find) &&
                (!split || (SideOf(root, sibling) == SideOf(root, box))))
            {
                siblings.Add(sibling);
            }
        }

        var sorted = siblings.Select(static (x, i) => (Box: x, Index: i)).OrderBy(x => Along(x.Box)).ThenBy(static x => x.Index).Select(static x => x.Box).ToList();
        var at = sorted.FindIndex(x => String.Equals(x.Id, id, StringComparison.Ordinal));
        var forward = key is DiagramLayoutDirection.Down or DiagramLayoutDirection.Right;
        var neighbor = forward ? at + 1 : at - 1;
        if ((at < 0) || (neighbor < 0) || (neighbor >= sorted.Count))
        {
            return null;
        }

        var along = Along(sorted[neighbor]) + (forward ? Nudge : -Nudge);
        return sideways ? new DiagramPoint(along - center.X, 0) : new DiagramPoint(0, along - center.Y);

        double Along(DiagramBox x) => sideways ? index.ShownBounds(x).Center.X : index.ShownBounds(x).Center.Y;
    }

    private static int SideOf(DiagramBox root, DiagramBox box) => box.Bounds.Center.X >= root.Bounds.Center.X ? 1 : -1;

    private static DiagramLinkEnd SourceOf(SchemaIndex index, DiagramBox target, DiagramLink link) =>
        new(target.Id, index.FindPort(target, link.Source.PortId) is null ? null : link.Source.PortId);

    private static bool Encloses(string groupId, string id, Func<string, DiagramElement?> find)
    {
        for (var current = id; current is not null; current = (find(current) as DiagramBox)?.ParentId)
        {
            if (String.Equals(current, groupId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Covered(DiagramSnapshot snapshot, TreeIndex trees, HashSet<string> chosen, string id)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { id };
        var stack = new Stack<string>();
        stack.Push(id);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (Visit(trees.ParentOf(current)) || Visit((snapshot.Find(current) as DiagramBox)?.ParentId))
            {
                return true;
            }
        }

        return false;

        bool Visit(string? next)
        {
            if ((next is null) || !seen.Add(next))
            {
                return false;
            }

            if (chosen.Contains(next))
            {
                return true;
            }

            stack.Push(next);
            return false;
        }
    }
}
