namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;

public sealed partial class StatePage : IDisposable
{
    private readonly Diagram diagram = StateDiagrams.Create();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private IReadOnlyList<DiagramIssue> issues = [];

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    public void Dispose() => diagram.Changed -= OnDiagramChanged;

    protected override void OnInitialized()
    {
        issues = diagram.Validate();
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

    private void OnDiagramChanged(object? sender, DiagramChangedEventArgs e)
    {
        issues = diagram.Validate();
        _ = InvokeAsync(StateHasChanged);
    }

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
