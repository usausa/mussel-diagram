namespace MusselDiagram;

using Microsoft.AspNetCore.Components;

public enum DiagramInput
{
    Mouse,
    Pen,
    Touch,
    Keyboard
}

public readonly record struct DiagramAnchor(double Left, double Top, double Width, double Height);

public sealed class DiagramContextMenuEventArgs : EventArgs
{
    internal DiagramContextMenuEventArgs(string? elementId, IReadOnlyList<string> selectedIds, DiagramPoint position, DiagramAnchor anchor, DiagramInput input, long version)
    {
        ElementId = elementId;
        SelectedIds = selectedIds;
        Position = position;
        Anchor = anchor;
        Input = input;
        Version = version;
    }

    public string? ElementId { get; }

    public IReadOnlyList<string> SelectedIds { get; }

    public DiagramPoint Position { get; }

    public DiagramAnchor Anchor { get; }

    public DiagramInput Input { get; }

    public long Version { get; }
}

public sealed record DiagramSelectionContext(IReadOnlyList<string> SelectedIds, IReadOnlyList<DiagramElement> Elements, DiagramRect Bounds);

public sealed class DiagramSelectionTemplate : ComponentBase, IDisposable
{
    private MusselDiagramView? registeredView;

    [Parameter]
    public RenderFragment<DiagramSelectionContext>? ChildContent { get; set; }

    [CascadingParameter]
    private MusselDiagramView? View { get; set; }

    public void Dispose() => registeredView?.RemoveSelectionTemplate(this);

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(registeredView, View))
        {
            registeredView?.RemoveSelectionTemplate(this);
            registeredView = View;
        }

        registeredView?.SetSelectionTemplate(this);
    }

    protected override bool ShouldRender() => false;
}
