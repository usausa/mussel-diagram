namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;

public sealed partial class FlowPage : IDisposable
{
    private readonly Diagram diagram = FlowDiagrams.Create();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private IReadOnlyList<DiagramIssue> issues = [];

    private IReadOnlyList<string> selection = [];

    private string linkType = FlowDiagrams.SequenceFlow;

    private string saved = string.Empty;

    private bool arranging;

    [CascadingParameter]
    private GridMode Grid { get; set; }

    private DiagramNode? Selected => (selection.Count == 1) && (diagram.Find(selection[0]) is DiagramNode node) ? node : null;

    public void Dispose() => diagram.Changed -= OnDiagramChanged;

    protected override void OnInitialized()
    {
        saved = diagram.ToJson();
        diagram.MarkSaved();
        issues = diagram.Validate();
        diagram.Changed += OnDiagramChanged;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && (view is not null))
        {
            StateHasChanged();
            await view.ZoomToFitAsync();
        }
    }

    private void OnDiagramChanged(object? sender, DiagramChangedEventArgs e)
    {
        issues = diagram.Validate();
        if (!arranging && (e.Origin is DiagramChangeOrigin.User or DiagramChangeOrigin.Api))
        {
            _ = ArrangeAsync(e.Before);
        }

        _ = InvokeAsync(StateHasChanged);
    }

    private async Task ArrangeAsync(DiagramSnapshot before)
    {
        await Task.Yield();
        await InvokeAsync(() =>
        {
            arranging = true;
            try
            {
                FlowDiagrams.Arrange(diagram, before);
            }
            finally
            {
                arranging = false;
            }
        });
    }

    private void ChangeKind(DiagramNode node, string? type)
    {
        if ((type is not null) && !String.Equals(node.Type, type, StringComparison.Ordinal))
        {
            diagram.Replace(node with { Type = type });
        }
    }

    private void Save()
    {
        saved = diagram.ToJson();
        diagram.MarkSaved();
    }

    private void Restore()
    {
        diagram.LoadJson(saved);
        diagram.MarkSaved();
    }

    private void OnSelectionChanged(IReadOnlyList<string> ids) => selection = ids;

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
