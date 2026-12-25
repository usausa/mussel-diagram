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
