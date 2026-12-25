namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;

public sealed partial class DecisionPage : IDisposable
{
    private readonly Diagram diagram = DecisionDiagrams.Create();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private IReadOnlyList<DiagramIssue> issues = [];

    private Dictionary<string, DiagramOverlay> overlays = [];

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    public void Dispose() => diagram.Changed -= OnDiagramChanged;

    protected override void OnInitialized()
    {
        Refresh();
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

    private void Refresh()
    {
        issues = diagram.Validate();
        overlays = DecisionDiagrams.Overlays(diagram.Snapshot);
    }

    private void OnDiagramChanged(object? sender, DiagramChangedEventArgs e)
    {
        Refresh();
        _ = InvokeAsync(StateHasChanged);
    }

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
