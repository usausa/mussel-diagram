namespace MusselDiagram.Internal;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

internal sealed class ViewAttachment(string identifier)
{
    private IJSObjectReference? module;

    private IJSObjectReference? attached;

    private (ElementReference Element, ElementReference View)? current;

    private bool attaching;

    private bool importStarted;

    private bool disposed;

    public async Task AttachAsync(IJSRuntime runtime, Func<(ElementReference Element, ElementReference View)?> target, object? owner = null)
    {
        if (disposed || attaching || ((module is null) && importStarted) || IsCurrent(target()))
        {
            return;
        }

        attaching = true;
        importStarted = true;
        try
        {
            module ??= await runtime.InvokeAsync<IJSObjectReference>("import", MusselDiagramView.ModulePath).ConfigureAwait(true);
            while (!disposed && (target() is var next) && !IsCurrent(next))
            {
                var previous = attached;
                attached = null;
                current = next;
                await ScriptCalls.ReleaseAsync(previous, null).ConfigureAwait(true);
                if (next is { } found)
                {
                    object[] args = owner is null ? [found.Element, found.View] : [found.Element, found.View, owner];
                    attached = await module.InvokeAsync<IJSObjectReference>(identifier, args).ConfigureAwait(true);
                }
            }

            if (disposed)
            {
                await ReleaseAsync().ConfigureAwait(true);
            }
        }
        catch (JSDisconnectedException)
        {
        }
        finally
        {
            attaching = false;
        }
    }

    public async Task InvokeAsync(string method, params object?[] args)
    {
        if (attached is null)
        {
            return;
        }

        try
        {
            await attached.InvokeVoidAsync(method, args).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    public Task DisposeAsync()
    {
        disposed = true;
        return ReleaseAsync();
    }

    private bool IsCurrent((ElementReference Element, ElementReference View)? target) =>
        String.Equals(current?.Element.Id, target?.Element.Id, StringComparison.Ordinal) && String.Equals(current?.View.Id, target?.View.Id, StringComparison.Ordinal);

    private Task ReleaseAsync()
    {
        var part = attached;
        var loaded = module;
        attached = null;
        module = null;
        return ScriptCalls.ReleaseAsync(part, loaded);
    }
}
