namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;

public sealed partial class LogicPage : IDisposable
{
    private readonly Diagram diagram = LogicDiagrams.Create();

    private readonly HashSet<string> inputs = new(["a", "c"], StringComparer.Ordinal);

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private Dictionary<string, DiagramOverlay> overlays = [];

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    public void Dispose() => diagram.Changed -= OnDiagramChanged;

    protected override void OnInitialized()
    {
        overlays = LogicDiagrams.Overlays(diagram.Snapshot, inputs);
        diagram.Changed += OnDiagramChanged;
    }

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && (view is not null))
        {
            StateHasChanged();
            return view.ZoomToFitAsync();
        }

        return Task.CompletedTask;
    }

    private void OnElementClicked(DiagramElementPointerEventArgs e)
    {
        if (diagram.Find(e.ElementId) is not DiagramNode { Type: LogicDiagrams.Input })
        {
            return;
        }

        if (!inputs.Remove(e.ElementId))
        {
            inputs.Add(e.ElementId);
        }

        overlays = LogicDiagrams.Overlays(diagram.Snapshot, inputs);
    }

    private void OnDiagramChanged(object? sender, DiagramChangedEventArgs e)
    {
        overlays = LogicDiagrams.Overlays(diagram.Snapshot, inputs);
        _ = InvokeAsync(StateHasChanged);
    }

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
