namespace MusselDiagram.Internal;

using Microsoft.JSInterop;

internal static class ScriptCalls
{
    public static async Task DropExportAsync(IJSObjectReference target, params object?[] args)
    {
        try
        {
            await target.InvokeVoidAsync("dropExport", args).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    public static async Task<IJSStreamReference?> TakeExportAsync(IJSObjectReference target, params object?[] args)
    {
        try
        {
            return await target.InvokeAsync<IJSStreamReference>("takeExport", args).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
            return null;
        }
    }

    public static async Task<bool> TryInvokeAsync(IJSObjectReference target, string method, params object?[] args)
    {
        try
        {
            return await target.InvokeAsync<bool>(method, args).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
    }

    public static async Task<string[]?> TakePasteAsync(IJSObjectReference target, double? x, double? y)
    {
        try
        {
            return await target.InvokeAsync<string[]?>("takePaste", x, y).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
            return null;
        }
    }

    public static async Task<IJSStreamReference> ReadExternalAsync(IJSObjectReference target, int number, int? index, CancellationToken cancellationToken)
    {
        try
        {
            return await target.InvokeAsync<IJSStreamReference>("readExternal", cancellationToken, number, index).ConfigureAwait(false);
        }
        catch (JSDisconnectedException ex)
        {
            throw new IOException("The connection to the browser was lost.", ex);
        }
    }

    public static async Task ReleaseStreamAsync(IJSStreamReference? reference)
    {
        try
        {
            if (reference is not null)
            {
                await reference.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    public static async Task ReleaseAsync(IJSObjectReference? attached, IJSObjectReference? loaded)
    {
        try
        {
            if (attached is not null)
            {
                try
                {
                    await attached.InvokeVoidAsync("dispose").ConfigureAwait(true);
                }
                catch (JSException)
                {
                }

                await attached.DisposeAsync().ConfigureAwait(true);
            }

            if (loaded is not null)
            {
                await loaded.DisposeAsync().ConfigureAwait(true);
            }
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException)
        {
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
