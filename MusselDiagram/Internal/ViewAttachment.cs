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

    public async Task AttachAsync(IJSRuntime runtime, Func<(ElementReference Element, ElementReference View)?> target)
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
                    attached = await module.InvokeAsync<IJSObjectReference>(identifier, found.Element, found.View).ConfigureAwait(true);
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
