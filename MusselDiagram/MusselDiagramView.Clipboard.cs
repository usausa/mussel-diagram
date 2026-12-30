namespace MusselDiagram;

using System.Globalization;

using Microsoft.AspNetCore.Components;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    [Parameter]
    public bool OsClipboardEnabled { get; set; } = true;

    private async Task CopyAsync(DiagramCommandContext context)
    {
        var clipboard = CurrentClipboard;
        var content = Internal.Clipboard.Copy(Snapshot, Diagram.Index, context.SelectedIds);
        var copyId = DiagramIds.Create();
        clipboard.Set(content, copyId, false);
        if (OsClipboardEnabled && (content is not null) && (controller is { } attached) &&
            await ScriptCalls.TryInvokeAsync(attached, "writeClipboard", ClipboardFormat.ToHtml(content, copyId), ClipboardFormat.ToText(content)).ConfigureAwait(true))
        {
            clipboard.MarkWritten(copyId);
        }

        await RefreshCommandsAsync().ConfigureAwait(true);
    }

    private async Task CopyImageAsync(DiagramCommandContext context)
    {
        var options = new DiagramImageExportOptions { Background = DiagramExportBackground.Theme, ElementIds = [.. context.SelectedIds] };
        if ((await ExportAsync(ImageOptions(options), false, true, default).ConfigureAwait(true)).Error is { } error)
        {
            await RunCommandAsync(DiagramOperation.Command, () => error, null, static () => { }, null).ConfigureAwait(true);
        }
    }

    private async Task PasteAsync(bool inPlace, DiagramPoint? at)
    {
        var diagram = Diagram;
        if (!inPlace && !await TakePasteAsync(at).ConfigureAwait(true))
        {
            return;
        }

        if (!ReferenceEquals(diagram, Diagram))
        {
            await RunCommandAsync(DiagramOperation.Paste, static () => Reason(DiagramReasonKind.Changed), null, static () => { }, null).ConfigureAwait(true);
            return;
        }

        if (CurrentClipboard.Content is not { } content)
        {
            return;
        }

        if (at is { } point)
        {
            await AddCopyAtAsync(content, point).ConfigureAwait(true);
            return;
        }

        if (!ReferenceEquals(content, pastedContent))
        {
            pastedContent = content;
            pastes = 0;
        }

        if (!inPlace)
        {
            pastes++;
        }

        var step = inPlace ? 0 : Diagram.Schema.GridSize * 2 * pastes;
        await AddCopyAsync(content, new DiagramPoint(step, step), false, default).ConfigureAwait(true);
    }

    private async Task<bool> TakePasteAsync(DiagramPoint? at)
    {
        var clipboard = CurrentClipboard;
        if (!OsClipboardEnabled || ((clipboard.Content is not null) && !clipboard.IsWritten) || (controller is not { } attached))
        {
            return true;
        }

        var taken = await ScriptCalls.TakePasteAsync(attached, at?.X, at?.Y).ConfigureAwait(true);
        if (taken is not [var received, var copyId])
        {
            return (taken is null) && Editable && !IsDisposed;
        }

        var number = Int32.Parse(received, CultureInfo.InvariantCulture);
        try
        {
            if (!String.Equals(copyId, clipboard.CopyId, StringComparison.Ordinal))
            {
                if (await ReadCopiedAsync(number).ConfigureAwait(true) is not { } content)
                {
                    return false;
                }

                clipboard.Set(content, copyId, true);
            }
        }
        finally
        {
            await ScriptCalls.TryInvokeAsync(attached, "releaseExternal", number).ConfigureAwait(true);
        }

        return Editable && !IsDisposed;
    }

    private async Task<ClipboardContent?> ReadCopiedAsync(int number)
    {
        try
        {
            var reference = await ReadExternalAsync(number, null, default).ConfigureAwait(true);
            await using (reference.ConfigureAwait(true))
            {
                if (reference.Length > EmbeddedDiagram.MaxLength)
                {
                    return null;
                }

                var stream = await reference.OpenReadStreamAsync(EmbeddedDiagram.MaxLength).ConfigureAwait(true);
                await using (stream.ConfigureAwait(true))
                {
                    return await ClipboardFormat.ReadAsync(stream, Diagram.Index).ConfigureAwait(true);
                }
            }
        }
        catch (IOException)
        {
            return null;
        }
    }
}
