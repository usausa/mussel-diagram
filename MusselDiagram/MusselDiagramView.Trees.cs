namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, List<string> Expand, List<string> Collapse) folding;

    internal Task ToggleCollapseAsync(string id, long version) =>
        (version >= stamps.Floor) && Editable && (Snapshot.Find(id) is DiagramBox box) && !IsHidden(id) && CanCollapse(box)
            ? SetCollapsedAsync([id], !box.Collapsed)
            : Task.CompletedTask;

    private void RegisterTrees()
    {
        commands!.Register(new DiagramCommand
        {
            Name = DiagramCommands.ToggleCollapse,
            DefaultName = CommandName,
            Keys = ["Ctrl+/"],
            CanExecute = c => (subscribed is not null) && Editable && (Collapsible(c.SelectedIds).Count > 0),
            GetIsChecked = c => (Collapsible(c.SelectedIds) is { Count: > 0 } items) && items.All(static x => x.Collapsed),
            Execute = c => ToggleCollapseAsync(c.SelectedIds)
        });
        Register(DiagramCommands.ExpandAll, [], c => Editable && (FoldingOf(c.SelectedIds).Expand.Count > 0), c => SetCollapsedAsync(FoldingOf(c.SelectedIds).Expand, false));
        Register(DiagramCommands.CollapseAll, [], c => Editable && (FoldingOf(c.SelectedIds).Collapse.Count > 0), c => SetCollapsedAsync(FoldingOf(c.SelectedIds).Collapse, true));
        RegisterBranchMove(DiagramCommands.MoveBranchUp, "Alt+Shift+ArrowUp", DiagramLayoutDirection.Up);
        RegisterBranchMove(DiagramCommands.MoveBranchDown, "Alt+Shift+ArrowDown", DiagramLayoutDirection.Down);
        RegisterBranchMove(DiagramCommands.MoveBranchLeft, "Alt+Shift+ArrowLeft", DiagramLayoutDirection.Left);
        RegisterBranchMove(DiagramCommands.MoveBranchRight, "Alt+Shift+ArrowRight", DiagramLayoutDirection.Right);
    }

    private void RegisterBranchMove(string name, string key, DiagramLayoutDirection direction) =>
        Register(name, [key], c => BranchStep(c.SelectedIds, direction) is not null, c => MoveBranchAsync(c.SelectedIds, direction));

    private DiagramPoint? BranchStep(IReadOnlyList<string> selection, DiagramLayoutDirection direction) =>
        Editable && MoveEnabled && (selection.Count == 1) && (Snapshot.Find(selection[0]) is DiagramBox box) && ScriptTables.CanMove(box, Diagram.Index)
            ? TreeEdits.Step(Snapshot, Diagram.Index, box.Id, direction)
            : null;

    private async Task MoveBranchAsync(IReadOnlyList<string> selection, DiagramLayoutDirection direction)
    {
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        if (IsDisposed || (BranchStep(selection, direction) is not { } offset))
        {
            return;
        }

        var result = await CommitMoveAsync([selection[0]], offset, false, null, null, ScriptVersion, rejections).ConfigureAwait(true);
        if (!result.Accepted && (result.Reason is { } message))
        {
            await RunViewAsync("showReason", message).ConfigureAwait(true);
        }
    }

    private bool CanCollapse(DiagramBox box) =>
        (Diagram.Index.CollapsibleTypeOf(box) is not null) || Snapshot.TreesOf(Diagram.Index).HasChildren(box.Id);

    private List<DiagramBox> Collapsible(IEnumerable<string> selection) =>
        [.. selection.Select(Snapshot.Find).OfType<DiagramBox>().Where(CanCollapse)];

    private Task<bool> ToggleCollapseAsync(IEnumerable<string> selection)
    {
        var boxes = Collapsible(selection);
        return SetCollapsedAsync([.. boxes.Select(static x => x.Id)], !boxes.All(static x => x.Collapsed));
    }

    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, List<string> Expand, List<string> Collapse) FoldingOf(IReadOnlyList<string> selection)
    {
        if (ReferenceEquals(folding.Snapshot, Snapshot) && ReferenceEquals(folding.Index, Diagram.Index) && ReferenceEquals(folding.Selection, selection))
        {
            return folding;
        }

        var snapshot = Snapshot;
        var index = Diagram.Index;
        var trees = snapshot.TreesOf(index);
        IEnumerable<string> all;
        IEnumerable<string> below;
        if (selection.Count == 0)
        {
            DiagramBox[] boxes = [.. snapshot.Nodes, .. snapshot.Groups];
            all = boxes.Select(static x => x.Id);
            below = boxes.Where(x => trees.HasChildren(x.Id) && (trees.ParentOf(x.Id) is null)).SelectMany(x => trees.DescendantsOf(x.Id))
                .Concat(boxes.Where(x => index.CollapsibleTypeOf(x) is not null).Select(static x => x.Id));
        }
        else
        {
            below = selection.SelectMany(x => Below(snapshot, trees, x)).ToList();
            all = selection.Concat(below);
        }

        folding = (snapshot, index, selection, Foldable(all, true), Foldable(below, false));
        return folding;

        List<string> Foldable(IEnumerable<string> ids, bool collapsed) =>
            [.. ids.Distinct(StringComparer.Ordinal).Where(x => (snapshot.Find(x) is DiagramBox box) && (box.Collapsed == collapsed) && CanCollapse(box))];
    }

    private static IEnumerable<string> Below(DiagramSnapshot snapshot, TreeIndex trees, string id)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal) { id };
        var queue = new Queue<string>();
        queue.Enqueue(id);
        while (queue.TryDequeue(out var current))
        {
            foreach (var child in trees.ChildrenOf(current).Concat(snapshot.GetChildren(current).Select(static x => x.Id)))
            {
                if (reached.Add(child))
                {
                    queue.Enqueue(child);
                    yield return child;
                }
            }
        }
    }

    private Task<bool> SetCollapsedAsync(IReadOnlyList<string> ids, bool collapsed) =>
        RunCommandAsync(
            DiagramOperation.Command,
            () => null,
            null,
            () =>
            {
                var changed = ids.Select(Snapshot.Find).OfType<DiagramBox>().Where(x => x.Collapsed != collapsed).ToList();
                if (changed.Count == 0)
                {
                    return;
                }

                Diagram.Write(null, DiagramChangeOrigin.User, editor =>
                {
                    foreach (var box in changed)
                    {
                        editor.Replace(box with { Collapsed = collapsed });
                    }
                });
            },
            null);
}
