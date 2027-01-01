namespace MusselDiagram;

using Microsoft.AspNetCore.Components;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private readonly List<(string? Id, DiagramViewport View)> leftViews = [];

    private string? rootParameter;

    [Parameter]
    public string? RootId { get; set; }

    [Parameter]
    public EventCallback<string?> RootIdChanged { get; set; }

    internal string? CurrentRootId { get; private set; }

    private DiagramGroup? RootGroup => RootGroupOf(Snapshot, CurrentRootId);

    private DiagramGroup? RootGroupOf(DiagramSnapshot snapshot, string? id) => RootGroupOf(snapshot, Diagram.Index, id);

    private static DiagramGroup? RootGroupOf(DiagramSnapshot snapshot, SchemaIndex index, string? id) =>
        (id is not null) && (snapshot.Find(id) is DiagramGroup { Kind: DiagramGroupKind.Tree } group) && !snapshot.TreesOf(index).IsInClosedBranch(id) ? group : null;

    private void RefreshRoot()
    {
        if (String.Equals(RootId, rootParameter, StringComparison.Ordinal))
        {
            return;
        }

        rootParameter = RootId;
        if (!String.Equals(RootId, CurrentRootId, StringComparison.Ordinal))
        {
            ChangeRoot(RootId);
        }
    }

    private void ChangeRoot(string? id)
    {
        var former = RootGroup?.Id;
        CurrentRootId = id;
        var current = RootGroup?.Id;
        if (String.Equals(current, former, StringComparison.Ordinal))
        {
            return;
        }

        tableChanged = true;
        DeselectHidden(Snapshot, Trees);
        commands?.Refresh();
        ShowRoot(former, current);
    }

    private void LeaveMissingRoot(DiagramGroup? former, Diagram diagram)
    {
        if ((former is null) || (RootGroupOf(diagram.Snapshot, diagram.Index, former.Id) is not null))
        {
            return;
        }

        CurrentRootId = null;
        if (String.Equals(RootId, rootParameter, StringComparison.Ordinal))
        {
            _ = NotifyAsync(RootIdChanged, null);
        }
    }

    private void FollowRoot(DiagramChangedEventArgs change)
    {
        if (CurrentRootId is not { } id)
        {
            return;
        }

        var former = RootGroupOf(change.Before, id)?.Id;
        var current = RootGroupOf(change.After, id)?.Id;
        if (String.Equals(current, former, StringComparison.Ordinal))
        {
            return;
        }

        if (current is null)
        {
            current = OuterRoot(change.Before, change.After, id);
            CurrentRootId = current;
            _ = InvokeAsync(() => NotifyAsync(RootIdChanged, current));
        }

        tableChanged = true;
        _ = InvokeAsync(() => ShowRoot(former, current));
    }

    private string? OuterRoot(DiagramSnapshot former, DiagramSnapshot snapshot, string id) =>
        former.GetAncestors(id).FirstOrDefault(x => RootGroupOf(snapshot, x.Id) is not null)?.Id;

    private void ShowRoot(string? former, string? current)
    {
        if ((controller is null) || (Viewport is not { } view))
        {
            return;
        }

        var index = leftViews.FindIndex(x => String.Equals(x.Id, current, StringComparison.Ordinal));
        if (index < 0)
        {
            leftViews.Add((former, view));
            _ = NotifyAsync(() => FitAsync(1));
            return;
        }

        var left = leftViews[index].View;
        leftViews.RemoveRange(index, leftViews.Count - index);
        _ = NotifyAsync(async () =>
        {
            await WhenScriptSyncedAsync().ConfigureAwait(true);
            await SetViewportAsync(left.Zoom, left.Center).ConfigureAwait(true);
        });
    }

    private void RegisterRoot()
    {
        Register(DiagramCommands.EnterGroup, ["Ctrl+Shift+End"], c => (c.SelectedIds.Count == 1) && (RootGroupOf(Snapshot, c.SelectedIds[0]) is not null), c => MoveRootAsync(c.SelectedIds[0]));
        Register(DiagramCommands.ExitGroup, ["Ctrl+Shift+Home"], _ => RootGroup is not null, _ => ExitGroupAsync());
    }

    private void Write(Action<SnapshotEditor> edit) =>
        Diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            editor.KeptFold = RootGroup?.Id;
            edit(editor);
        });

    private async Task ExitGroupAsync()
    {
        if (RootGroup is not { } group)
        {
            return;
        }

        await MoveRootAsync(OuterRoot(Snapshot, Snapshot, group.Id)).ConfigureAwait(true);
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        await SelectResultAsync([group.Id]).ConfigureAwait(true);
    }

    private async Task MoveRootAsync(string? id)
    {
        ChangeRoot(id);
        StateHasChanged();
        await RootIdChanged.InvokeAsync(id).ConfigureAwait(true);
    }
}
