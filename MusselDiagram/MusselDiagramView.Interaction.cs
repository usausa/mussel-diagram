namespace MusselDiagram;

using System.Runtime.CompilerServices;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private static readonly ConditionalWeakTable<Diagram, SemaphoreSlim> Gates = [];

    private static readonly AsyncLocal<GateTurn?> CurrentTurn = new();

    private readonly ScriptChangeQueue pendingChanges = new();

    private readonly ScriptStamps stamps = new();

    private readonly SizeCorrections corrections = new();

    private int rejections;

    private long changedVersion;

    private bool writing;

    private IReadOnlyList<string>? scriptSelection;

    [Parameter]
    public bool ReadOnly { get; set; }

    [Parameter]
    public bool SelectionEnabled { get; set; } = true;

    [Parameter]
    public bool MoveEnabled { get; set; } = true;

    [Parameter]
    public DiagramCommitMode CommitMode { get; set; }

    [Parameter]
    public int LivePreviewLimit { get; set; } = 32;

    [Parameter]
    public EventCallback<IReadOnlyList<string>> SelectionChanged { get; set; }

    [Parameter]
    public EventCallback<DiagramMovingEventArgs> Moving { get; set; }

    [Parameter]
    public EventCallback<DiagramMovedEventArgs> Moved { get; set; }

    [Parameter]
    public EventCallback<DiagramCommitRejectedEventArgs> CommitRejected { get; set; }

    public IReadOnlyList<string> SelectedIds { get; private set; } = [];

    internal long ScriptVersion { get; private set; }

    internal int SelectionNumber { get; set; }

    private SemaphoreSlim Gate => Gates.GetValue(Diagram, static _ => new SemaphoreSlim(1, 1));

    public async Task SelectAsync(IEnumerable<string> ids)
    {
        string[] list = [.. ids.Where(IsSelectable).Distinct(StringComparer.Ordinal)];
        await SetSelectionAsync(list).ConfigureAwait(true);
        if (controller is null)
        {
            return;
        }

        try
        {
            await controller.InvokeVoidAsync("select", SelectedIds, SelectionNumber).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    public Task ClearSelectionAsync() => SelectAsync([]);

    internal async Task TakeSelectionAsync(IReadOnlyList<string>? selection)
    {
        scriptSelection = selection ?? scriptSelection;
        if (scriptSelection is not null)
        {
            await SetSelectionAsync([.. scriptSelection.Where(IsSelectable)]).ConfigureAwait(true);
        }
    }

    internal async Task OnSelectionChangedAsync(IEnumerable<string> ids)
    {
        string[] list = [.. ids];
        scriptSelection = list;
        if (!await SetSelectionAsync([.. list.Where(IsSelectable)]).ConfigureAwait(true))
        {
            selectionBar?.Refresh();
        }
    }

    internal async Task ReportAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not (JSDisconnectedException or OperationCanceledException))
        {
            if (!IsDisposed)
            {
                await DispatchExceptionAsync(ex).ConfigureAwait(true);
            }

            throw;
        }
    }

    internal async Task<T> ReportAsync<T>(Task<T> task)
    {
        try
        {
            return await task.ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not (JSDisconnectedException or OperationCanceledException))
        {
            if (!IsDisposed)
            {
                await DispatchExceptionAsync(ex).ConfigureAwait(true);
            }

            throw;
        }
    }

    private static async Task<T> HandleAsync<T>(GateTurn? turn, Func<Task<T>> handler)
    {
        if (turn is null)
        {
            return await handler().ConfigureAwait(true);
        }

        turn.Handling = true;
        try
        {
            return await handler().ConfigureAwait(true);
        }
        finally
        {
            turn.Handling = false;
        }
    }

    private static async Task HandleAsync(GateTurn? turn, Func<Task> handler)
    {
        if (turn is null)
        {
            await handler().ConfigureAwait(true);
            return;
        }

        turn.Handling = true;
        try
        {
            await handler().ConfigureAwait(true);
        }
        finally
        {
            turn.Handling = false;
        }
    }

    private async Task<GateTurn?> EnterGateAsync()
    {
        var gate = Gate;
        if ((CurrentTurn.Value is { Handling: true } turn) && ReferenceEquals(turn.Gate, gate))
        {
            return null;
        }

        await gate.WaitAsync().ConfigureAwait(true);
        return new GateTurn(gate);
    }

    private Task NotifyAsync<T>(EventCallback<T> callback, T args) => NotifyAsync(() => callback.InvokeAsync(args));

    private async Task NotifyAsync(Func<Task> notify)
    {
        try
        {
            await notify().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not (JSDisconnectedException or OperationCanceledException))
        {
            if (!IsDisposed)
            {
                await DispatchExceptionAsync(ex).ConfigureAwait(true);
            }
        }
    }

    private bool IsSelectable(string id) => (Snapshot.Find(id) is DiagramBox or DiagramLink) && !Snapshot.TreesOf(Diagram.Index).IsHidden(id);

    private Task SelectResultAsync(IEnumerable<string> ids) => SelectionEnabled ? SelectAsync(ids) : Task.CompletedTask;

    private async Task<bool> SetSelectionAsync(IReadOnlyList<string> ids)
    {
        if (ids.SequenceEqual(SelectedIds, StringComparer.Ordinal))
        {
            return false;
        }

        SelectedIds = ids;
        selectionBar?.Refresh();
        if (HasCulledShown())
        {
            StateHasChanged();
        }

        await RaiseSelectionChangedAsync().ConfigureAwait(true);
        await RefreshCommandsAsync().ConfigureAwait(true);
        return true;
    }

    private Task RaiseSelectionChangedAsync()
    {
        if (!SelectionChanged.HasDelegate)
        {
            return Task.CompletedTask;
        }

        Commands.Refresh();
        return SelectionChanged.InvokeAsync(SelectedIds);
    }

    private void OnDiagramChanged(object? sender, DiagramChangedEventArgs e)
    {
        corrections.Follow(e);
        if (writing && (e.Origin == DiagramChangeOrigin.User))
        {
            changedVersion = ScriptVersion + 1;
        }
        else
        {
            stamps.Record(e, ScriptVersion + 1);
        }

        if (e.IsReset || !ScriptTables.KeepsOrder(e) || !ScriptTables.SameTrees(e, Diagram.Index))
        {
            pendingChanges.Clear();
            tableChanged = true;
        }
        else
        {
            pendingChanges.Add(e, Diagram.Index);
        }

        var trees = e.After.TreesOf(Diagram.Index);
        if (SelectedIds.Any(x => !e.After.Contains(x) || trees.IsHidden(x)))
        {
            SelectedIds = [.. SelectedIds.Where(x => e.After.Contains(x) && !trees.IsHidden(x))];
            _ = NotifyAsync(RaiseSelectionChangedAsync);
        }

        _ = InvokeAsync(() =>
        {
            WantIcons(e);
            StateHasChanged();
        });
    }

    private async Task SyncScriptAsync(IJSObjectReference current, bool resend)
    {
        try
        {
            if (resend)
            {
                pendingChanges.Clear();
                var replaced = replacedDiagram;
                replacedDiagram = false;
                await current.InvokeVoidAsync("setTable", ScriptJson.ToElement(ScriptTables.Build(++ScriptVersion, Snapshot, Diagram.Index, Templates)), replaced).ConfigureAwait(true);
                return;
            }

            if (pendingChanges.IsEmpty)
            {
                return;
            }

            await current.InvokeVoidAsync("applyChanges", ScriptJson.ToElement(pendingChanges.Take(++ScriptVersion, Snapshot, Diagram.Index, Templates))).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    private sealed class GateTurn(SemaphoreSlim gate)
    {
        public SemaphoreSlim Gate => gate;

        public bool Handling { get; set; }

        public void Begin() => CurrentTurn.Value = this;

        public void End()
        {
            Handling = false;
            CurrentTurn.Value = null;
            gate.Release();
        }
    }
}
