namespace MusselDiagram;

using System.Text;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    [Parameter]
    public EventCallback<DiagramExternalDataEventArgs> ExternalDataReceived { get; set; }

    internal Task OnExternalDataAsync(int number, bool paste, string[] names, long[] sizes, string[] types, long[] modified, bool hasText, string? url, DiagramPoint position, string? elementId, string? groupId)
    {
        if (ReadOnly || (!paste && !DropEnabled))
        {
            return Task.CompletedTask;
        }

        var snapshot = Snapshot;
        var files = names.Select((name, i) => new ExternalFile(name, sizes[i], types[i], DateTimeOffset.FromUnixTimeMilliseconds(modified[i]), cancellationToken => ReadExternalAsync(number, i, cancellationToken))).ToList();
        return ExternalDataReceived.InvokeAsync(new DiagramExternalDataEventArgs(
            paste,
            files,
            hasText,
            Uri.TryCreate(url, UriKind.Absolute, out var address) ? address : null,
            position,
            (elementId is not null) && (snapshot.Find(elementId) is not null) ? elementId : null,
            (groupId is not null) && (snapshot.Find(groupId) is not null) ? groupId : null,
            (maxAllowedSize, cancellationToken) => ReadTextAsync(number, maxAllowedSize, cancellationToken)));
    }

    private Task<IJSStreamReference> ReadExternalAsync(int number, int? index, CancellationToken cancellationToken) =>
        ScriptCalls.ReadExternalAsync(controller ?? throw new InvalidOperationException("The view is disposed."), number, index, cancellationToken);

    private async Task<string> ReadTextAsync(int number, long maxAllowedSize, CancellationToken cancellationToken)
    {
        var reference = await ReadExternalAsync(number, null, cancellationToken).ConfigureAwait(false);
        await using (reference.ConfigureAwait(false))
        {
            var stream = await reference.OpenReadStreamAsync(maxAllowedSize, cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                using var reader = new StreamReader(stream, Encoding.UTF8);
                return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
