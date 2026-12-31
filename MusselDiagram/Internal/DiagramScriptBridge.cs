namespace MusselDiagram.Internal;

using System.Text.Json;

using Microsoft.JSInterop;

internal sealed class DiagramScriptBridge(MusselDiagramView view)
{
    [JSInvokable]
    public void OnViewportChanged(double zoom, double x, double y, double width, double height)
    {
        if (!view.IsDisposed)
        {
            view.OnViewportChanged(zoom, x, y, width, height);
        }
    }

    [JSInvokable]
    public void OnViewportGlided(double zoom, double x, double y, double width, double height, double fromX, double fromY, double fromWidth, double fromHeight)
    {
        if (!view.IsDisposed)
        {
            view.OnViewportChanged(zoom, x, y, width, height, new DiagramRect(fromX, fromY, fromWidth, fromHeight));
        }
    }

    [JSInvokable]
    public void OnGlideEnded()
    {
        if (!view.IsDisposed)
        {
            view.OnGlideEnded();
        }
    }

    [JSInvokable]
    public void OnGraspChanged(string[] moved, string[] held)
    {
        if (!view.IsDisposed)
        {
            view.OnGraspChanged(moved, held);
        }
    }

    [JSInvokable]
    public Task OnSelectionChangedAsync(string[] ids, int selectionNumber) => RunAsync(selectionNumber, () => view.OnSelectionChangedAsync(ids));

    [JSInvokable]
    public async Task<JsonElement> CommitMoveAsync(string[] ids, double dx, double dy, bool reparent, string? parentId, string? splitLinkId, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber, string? attachSide, double attachRatio, string? targetId) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitMoveAsync(ids, new DiagramPoint(dx, dy), reparent, parentId, splitLinkId, startVersion, rejectionsSeen, AttachmentOf(attachSide, attachRatio), targetId)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitDuplicateAsync(string[] ids, double dx, double dy, bool reparent, string? parentId, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitDuplicateAsync(ids, new DiagramPoint(dx, dy), reparent, parentId, startVersion, rejectionsSeen)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitDropAsync(string type, double x, double y, double width, double height, string? parentId, string? value, string? splitLinkId, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber, string? attachSide, double attachRatio) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitDropAsync(type, new DiagramRect(x, y, width, height), parentId, value, splitLinkId, startVersion, rejectionsSeen, AttachmentOf(attachSide, attachRatio))).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitItemDropAsync(string itemId, double x, double y, string? parentId, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitItemDropAsync(itemId, new DiagramPoint(x, y), parentId, startVersion, rejectionsSeen)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitTextAsync(string id, string slot, string text, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber, double? width, double? height) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitTextAsync(id, slot, text, startVersion, rejectionsSeen, (width is { } w) && (height is { } h) ? new DiagramSize(w, h) : null)).ConfigureAwait(true));

    [JSInvokable]
    public Task ExecuteCommandAsync(string name, long version, string[]? selection, int selectionNumber, double? x, double? y) =>
        RunAsync(selectionNumber, () => view.ExecuteFromScriptAsync(name, version, selection, (x is { } px) && (y is { } py) ? new DiagramPoint(px, py) : null));

    [JSInvokable]
    public Task OnClickedAsync(string? id, double x, double y, bool shift, bool ctrl, bool alt, bool meta, bool twice) =>
        RunAsync(() => view.OnClickedAsync(id, new DiagramPoint(x, y), shift, ctrl, alt, meta, twice));

    [JSInvokable]
    public Task OnBadgeClickedAsync(string id, int index) => RunAsync(() => view.OnBadgeClickedAsync(id, index));

    [JSInvokable]
    public Task OnElementButtonClickedAsync(string id, string name) => RunAsync(() => view.OnElementButtonClickedAsync(id, name));

    [JSInvokable]
    public Task OnPickedAsync(string? id, int number) => RunAsync(() =>
    {
        view.OnPicked(id, number);
        return Task.CompletedTask;
    });

    [JSInvokable]
    public Task OnToolChangedAsync(bool placing, string? placingType, string? placingItem, int number) => RunAsync(() => view.OnToolChangedAsync(placing, placingType, placingItem, number));

    [JSInvokable]
    public Task ToggleCollapseAsync(string id, long version) => RunAsync(() => view.ToggleCollapseAsync(id, version));

    [JSInvokable]
    public Task FitAsync(string[] ids, string?[] slots, double[] widths, double[] heights) => RunAsync(() => view.FitAsync(ids, slots, widths, heights));

    [JSInvokable]
    public Task OnContextMenuAsync(string? id, string[]? selection, int selectionNumber, double x, double y, double left, double top, double width, double height, string input) =>
        RunAsync(selectionNumber, () => view.OnContextMenuAsync(id, selection, new DiagramPoint(x, y), new DiagramAnchor(left, top, width, height), InputOf(input)));

    [JSInvokable]
    public Task OnExternalDataAsync(int number, bool paste, string[] names, long[] sizes, string[] types, long[] modified, bool hasText, string? url, double x, double y, string? elementId, string? groupId) =>
        RunAsync(() => view.OnExternalDataAsync(number, paste, names, sizes, types, modified, hasText, url, new DiagramPoint(x, y), elementId, groupId));

    [JSInvokable]
    public Task<JsonElement> SearchTypesAsync(string query) => RunAsync(() => Task.FromResult(ScriptJson.ToElement(view.SearchTypes(query))));

    [JSInvokable]
    public void WantIcons(string[] ids)
    {
        if (!view.IsDisposed)
        {
            view.WantIconIds(ids);
        }
    }

    [JSInvokable]
    public async Task<JsonElement> CommitLabelMoveAsync(string linkId, string[] slots, double along, double x, double y, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitLabelMoveAsync(linkId, slots, new DiagramLinkLabelPosition(along, new DiagramPoint(x, y)), startVersion, rejectionsSeen)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitRouteAsync(string linkId, double[] route, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitRouteAsync(linkId, [.. route.Chunk(2).Select(static x => new DiagramPoint(x[0], x[^1]))], startVersion, rejectionsSeen)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitResizeAsync(string id, double left, double top, double right, double bottom, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitResizeAsync(id, new DiagramThickness(left, top, right, bottom), startVersion, rejectionsSeen)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitConnectAsync(string source, string? sourcePort, string target, string? targetPort, string linkType, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitConnectAsync(new DiagramLinkEnd(source, sourcePort), new DiagramLinkEnd(target, targetPort), linkType, startVersion, rejectionsSeen)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitReconnectAsync(string linkId, string side, string element, string? port, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitReconnectAsync(
            linkId,
            String.Equals(side, "source", StringComparison.Ordinal) ? DiagramLinkEndSide.Source : DiagramLinkEndSide.Target,
            new DiagramLinkEnd(element, port),
            startVersion,
            rejectionsSeen)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitPlaceAsync(string type, double x, double y, double width, double height, string? parentId, string fromElement, string? fromPort, string linkType, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitPlaceAsync(type, new DiagramRect(x, y, width, height), parentId, new DiagramLinkEnd(fromElement, fromPort), linkType, startVersion, rejectionsSeen)).ConfigureAwait(true));

    [JSInvokable]
    public async Task<JsonElement> CommitTypeAsync(string id, string type, long startVersion, int rejectionsSeen, string[]? selection, int selectionNumber) =>
        ScriptJson.ToElement(await RunAsync(selectionNumber, selection, () => view.CommitTypeAsync(id, type, startVersion, rejectionsSeen)).ConfigureAwait(true));

    private Task RunAsync(Func<Task> operation) => view.IsDisposed ? Task.CompletedTask : view.ReportAsync(StartAsync(operation));

    private Task RunAsync(int selectionNumber, Func<Task> operation)
    {
        view.SelectionNumber = selectionNumber;
        return RunAsync(operation);
    }

    private Task<T> RunAsync<T>(Func<Task<T>> operation) =>
        view.IsDisposed ? Task.FromCanceled<T>(new CancellationToken(true)) : view.ReportAsync(StartAsync(operation));

    private Task<T> RunAsync<T>(int selectionNumber, Func<Task<T>> operation)
    {
        view.SelectionNumber = selectionNumber;
        return RunAsync(operation);
    }

    private Task<T> RunAsync<T>(int selectionNumber, string[]? selection, Func<Task<T>> operation) =>
        RunAsync(selectionNumber, async () =>
        {
            await view.TakeSelectionAsync(selection).ConfigureAwait(true);
            return await operation().ConfigureAwait(true);
        });

    private static DiagramAttachment? AttachmentOf(string? side, double ratio) => side switch
    {
        "top" => new DiagramAttachment(DiagramSide.Top, ratio),
        "right" => new DiagramAttachment(DiagramSide.Right, ratio),
        "bottom" => new DiagramAttachment(DiagramSide.Bottom, ratio),
        "left" => new DiagramAttachment(DiagramSide.Left, ratio),
        _ => null
    };

    private static DiagramInput InputOf(string input) => input switch
    {
        "pen" => DiagramInput.Pen,
        "touch" => DiagramInput.Touch,
        "keyboard" => DiagramInput.Keyboard,
        _ => DiagramInput.Mouse
    };

    private static async Task StartAsync(Func<Task> operation) => await operation().ConfigureAwait(true);

    private static async Task<T> StartAsync<T>(Func<Task<T>> operation) => await operation().ConfigureAwait(true);
}
