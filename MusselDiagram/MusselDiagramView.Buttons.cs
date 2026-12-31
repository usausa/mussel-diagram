namespace MusselDiagram;

using Microsoft.AspNetCore.Components;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    [Parameter]
    public EventCallback<DiagramElementButtonClickedEventArgs> ElementButtonClicked { get; set; }

    internal async Task OnElementButtonClickedAsync(string id, string name)
    {
        if (IsHidden(id) || (Snapshot.Find(id) is not DiagramNode node) || (Diagram.Index.FindBoxType(node) is not DiagramNodeType type))
        {
            return;
        }

        if (type.Buttons.FirstOrDefault(x => (x.Name == name) && (x.IsVisible?.Invoke(node) ?? true)) is not { } button)
        {
            return;
        }

        if (ElementButton.IsEnabled(button, node))
        {
            await ElementButtonClicked.InvokeAsync(new DiagramElementButtonClickedEventArgs(id, button)).ConfigureAwait(true);
        }
    }
}
