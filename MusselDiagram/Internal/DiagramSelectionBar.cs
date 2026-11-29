namespace MusselDiagram.Internal;

using System.Globalization;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

internal sealed class DiagramSelectionBar : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public MusselDiagramView View { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public DiagramSelectionTemplate Template { get; set; } = default!;

    public void Refresh() => StateHasChanged();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "mussel-diagram-selection-bar");
        builder.AddAttribute(2, "data-selection", View.SelectionNumber.ToString(CultureInfo.InvariantCulture));
        if ((View.SelectedIds.Count > 0) && (Template.ChildContent is { } content))
        {
            builder.AddContent(3, content(View.CreateSelectionContext()));
        }

        builder.CloseElement();
    }
}
