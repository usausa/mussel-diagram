namespace MusselDiagram.Internal;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

internal sealed class PalettePreview : ComponentBase
{
    private DiagramSnapshot? rendered;

    [Parameter]
    [EditorRequired]
    public MusselDiagramView View { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public DiagramSnapshot Snapshot { get; set; } = default!;

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(Snapshot, rendered))
        {
            View.WantLook(Snapshot);
        }
    }

    protected override bool ShouldRender() => !ReferenceEquals(Snapshot, rendered);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        rendered = Snapshot;
        var trees = Snapshot.TreesOf(View.Diagram.Index);
        builder.OpenElement(0, "g");
        foreach (var group in Snapshot.Groups.Where(static x => x.Kind == DiagramGroupKind.Tree).Concat(Snapshot.Groups.Where(static x => x.Kind == DiagramGroupKind.Overlay)))
        {
            AddBox(builder, trees, group);
        }

        foreach (var link in Snapshot.Links.Where(x => !trees.IsHidden(x.Id)))
        {
            builder.OpenComponent<DiagramLinkView>(1);
            builder.SetKey(link.Id);
            builder.AddComponentParameter(2, nameof(DiagramLinkView.Link), link);
            builder.AddComponentParameter(3, nameof(DiagramLinkView.Context), View.RenderContext);
            builder.AddComponentParameter(4, nameof(DiagramLinkView.JumpPath), View.Diagram.JumpPathOf(Snapshot, link));
            builder.AddComponentParameter(10, nameof(DiagramLinkView.Kind), trees.Schema.KindOf(Snapshot, link));
            builder.CloseComponent();
        }

        foreach (var node in Snapshot.Nodes)
        {
            AddBox(builder, trees, node);
        }

        builder.CloseElement();
    }

    private void AddBox(RenderTreeBuilder builder, TreeIndex trees, DiagramBox box)
    {
        if (trees.IsHidden(box.Id))
        {
            return;
        }

        builder.OpenComponent<DiagramBoxView>(5);
        builder.SetKey(box.Id);
        builder.AddComponentParameter(6, nameof(DiagramBoxView.Box), box);
        builder.AddComponentParameter(7, nameof(DiagramBoxView.Context), View.RenderContext);
        builder.AddComponentParameter(8, nameof(DiagramBoxView.Templates), View.Templates);
        builder.AddComponentParameter(9, nameof(DiagramBoxView.Collapse), CollapseButton.Of(Snapshot, trees, box));
        builder.CloseComponent();
    }
}
