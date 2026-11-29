namespace MusselDiagram.Internal;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

internal sealed class PaletteIcon : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public MusselDiagramView View { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public string Icon { get; set; } = default!;

    protected override void OnParametersSet() => View.WantIcon(Icon);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        var id = View.RenderContext.FindIconId(Icon);
        var dark = (id is not null) && View.RenderContext.HasDarkIcon(Icon);
        builder.OpenElement(0, "use");
        if (dark)
        {
            builder.AddAttribute(1, "class", "mussel-diagram-icon-light");
        }

        builder.AddAttribute(2, "href", $"#{id}");
        builder.AddAttribute(3, "width", "24");
        builder.AddAttribute(4, "height", "24");
        builder.CloseElement();
        if (dark)
        {
            Svg.AddDarkIcon(builder, 5, "mussel-diagram-icon-dark", id!, 0, 0, 24, 24);
        }
    }
}
