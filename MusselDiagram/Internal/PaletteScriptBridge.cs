namespace MusselDiagram.Internal;

using Microsoft.JSInterop;

internal sealed class PaletteScriptBridge(MusselDiagramPalette palette)
{
    [JSInvokable]
    public void ShowPreview(string? type, string? item, int number) => palette.ShowPreview(type, item, number);
}
