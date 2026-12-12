namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, List<string> Expand, List<string> Collapse) folding;

    internal Task ToggleCollapseAsync(string id) =>
        Editable && (Snapshot.Find(id) is DiagramBox box) && !IsHidden(id) && Snapshot.TreesOf(Diagram.Index).HasChildren(id)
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

    private List<DiagramBox> Collapsible(IEnumerable<string> selection)
    {
        var trees = Snapshot.TreesOf(Diagram.Index);
        return [.. selection.Select(Snapshot.Find).OfType<DiagramBox>().Where(x => trees.HasChildren(x.Id))];
    }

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
        var trees = snapshot.TreesOf(Diagram.Index);
        var expand = new List<string>();
        var collapse = new List<string>();
        var chosen = selection.Select(snapshot.Find).OfType<DiagramBox>().Where(x => trees.HasChildren(x.Id)).Select(static x => x.Id).ToList();
        if (selection.Count == 0)
        {
            foreach (var box in snapshot.Nodes.Concat<DiagramBox>(snapshot.Groups))
            {
                if (box.Collapsed && trees.HasChildren(box.Id))
                {
                    expand.Add(box.Id);
                }

                if (trees.HasChildren(box.Id) && (trees.ParentOf(box.Id) is null))
                {
                    chosen.Add(box.Id);
                }
            }
        }
        else
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in chosen.SelectMany(x => trees.DescendantsOf(x).Prepend(x)))
            {
                if (seen.Add(id) && (snapshot.Find(id) is DiagramBox { Collapsed: true }) && trees.HasChildren(id))
                {
                    expand.Add(id);
                }
            }
        }

        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in chosen.SelectMany(trees.DescendantsOf))
        {
            if (reached.Add(id) && trees.HasChildren(id) && (snapshot.Find(id) is DiagramBox { Collapsed: false }))
            {
                collapse.Add(id);
            }
        }

        folding = (snapshot, Diagram.Index, selection, expand, collapse);
        return folding;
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
