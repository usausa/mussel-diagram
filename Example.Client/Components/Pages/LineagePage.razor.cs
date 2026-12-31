namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;

public sealed partial class LineagePage
{
    private static readonly (string Name, string Key)[] NeighborKeys =
    [
        (DiagramCommands.SelectLeft, "ArrowLeft"),
        (DiagramCommands.SelectRight, "ArrowRight"),
        (DiagramCommands.SelectUp, "ArrowUp"),
        (DiagramCommands.SelectDown, "ArrowDown")
    ];

    private readonly Diagram diagram = LineageDiagrams.Create();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private LineageTrace? trace;

    private Dictionary<string, DiagramOverlay> overlays = [];

    private HashSet<string>? related;

    private HashSet<string>? hidden;

    private bool relatedOnly;

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    protected override void OnInitialized() => overlays = LineageDiagrams.Overlays(diagram.Snapshot, null);

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && (view is not null))
        {
            foreach (var (name, key) in NeighborKeys)
            {
                view.Commands.SetKeys(name, [key, .. view.Commands[name].Keys]);
            }

            StateHasChanged();
            return view.ZoomToFitAsync();
        }

        return Task.CompletedTask;
    }

    private static IEnumerable<(string Title, string List, IReadOnlyList<LineagePoint> Points)> Lists(LineageTrace trace) =>
    [
        ("直接の上流", "before", trace.Before),
        ("直接の下流", "after", trace.After),
        (String.Create(CultureInfo.InvariantCulture, $"上流 {trace.Upstream.Count}"), "upstream", trace.Upstream),
        (String.Create(CultureInfo.InvariantCulture, $"下流 {trace.Downstream.Count}"), "downstream", trace.Downstream)
    ];

    private void OnElementClicked(DiagramElementPointerEventArgs e) => Show(LineageDiagrams.PointAt(diagram.Snapshot, e.ElementId, e.Position));

    private void OnSelectionChanged(IReadOnlyList<string> ids)
    {
        if (ids.Count != 1)
        {
            Show(null);
        }
        else if (!String.Equals(trace?.Focus.ElementId, ids[0], StringComparison.Ordinal))
        {
            Show(LineageDiagrams.PointAt(diagram.Snapshot, ids[0], null));
        }
    }

    private void Show(LineagePoint? point)
    {
        trace = point is null ? null : LineageDiagrams.Trace(diagram.Snapshot, point);
        overlays = LineageDiagrams.Overlays(diagram.Snapshot, trace);
        related = trace is null ? null : LineageDiagrams.Related(diagram.Snapshot, trace);
        HideUnrelated();
    }

    private void ToggleRelatedOnly()
    {
        relatedOnly = !relatedOnly;
        HideUnrelated();
    }

    private void HideUnrelated() =>
        hidden = relatedOnly && (related is { } ids) ? LineageDiagrams.Unrelated(diagram.Snapshot, ids) : null;

    private async Task FocusAsync(LineagePoint point)
    {
        Show(point);
        if (view is not null)
        {
            await view.SelectAsync([point.ElementId]);
            await view.CenterOnAsync(point.ElementId);
        }
    }

    private string Name(LineagePoint point) => LineageDiagrams.NameOf(diagram.Snapshot, point);

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
