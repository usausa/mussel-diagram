namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class DiagramClipboard
{
    internal event EventHandler? Changed;

    internal ClipboardContent? Content { get; private set; }

    internal void Set(ClipboardContent? content)
    {
        Content = content;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
