namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class DiagramClipboard
{
    internal event EventHandler? Changed;

    internal ClipboardContent? Content { get; private set; }

    internal string? CopyId { get; private set; }

    internal bool IsWritten { get; private set; }

    internal void MarkWritten(string copyId) => IsWritten = String.Equals(copyId, CopyId, StringComparison.Ordinal);

    internal void Set(ClipboardContent? content, string? copyId, bool isWritten)
    {
        Content = content;
        CopyId = copyId;
        IsWritten = isWritten;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
