namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

public sealed partial class LargePage
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;

    private readonly Diagram diagram = LargeDiagram.Create();

    private string query = string.Empty;

    private List<string> matches = [];

    private int current = -1;

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && (view is not null))
        {
            StateHasChanged();
            await view.ZoomToFitAsync();
        }
    }

    private string CountText => matches.Count > 0 ? String.Create(CultureInfo.InvariantCulture, $"{current + 1} / {matches.Count}") : (String.IsNullOrWhiteSpace(query) ? string.Empty : "0");

    private void OnQuery(ChangeEventArgs e)
    {
        query = e.Value as string ?? string.Empty;
        var text = query.Trim();
        var snapshot = diagram.Snapshot;
        matches = text.Length == 0
            ? []
            : [.. snapshot.Nodes.Cast<DiagramBox>().Concat(snapshot.Groups).Where(x => Contains(x.Label, text)).OrderBy(static x => x.Bounds.Y).ThenBy(static x => x.Bounds.X).Select(static x => x.Id)];
        current = -1;
    }

    private Task OnSearchKey(KeyboardEventArgs e) => e.Key == "Enter" ? StepAsync(e.ShiftKey ? -1 : 1) : Task.CompletedTask;

    private async Task StepAsync(int direction)
    {
        if ((view is null) || (matches.Count == 0))
        {
            return;
        }

        current = current < 0 ? (direction > 0 ? 0 : matches.Count - 1) : (current + direction + matches.Count) % matches.Count;
        await view.SelectAsync([matches[current]]);
        await view.CenterOnAsync(matches[current]);
    }

    private static bool Contains(string? value, string text) => (value is not null) && (CultureInfo.InvariantCulture.CompareInfo.IndexOf(value, text, Loose) >= 0);

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
