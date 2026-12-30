namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;

public sealed partial class RackPage : IDisposable
{
    private static readonly DiagramWriteOptions Merged = new() { History = DiagramHistoryMode.Merge };

    private readonly Diagram diagram = RackDiagrams.Create();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private IReadOnlyList<DiagramIssue> issues = [];

    private IReadOnlyList<string> selection = [];

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    private DiagramNode? Selected => (selection.Count == 1) && (diagram.Find(selection[0]) is DiagramNode node) ? node : null;

    private IEnumerable<DiagramNode> Devices =>
        diagram.Snapshot.Nodes.OrderBy(static x => x.ParentId, StringComparer.Ordinal).ThenBy(static x => x.Bounds.Y);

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

    private static string TransformOf(DiagramRect rack) => String.Create(CultureInfo.InvariantCulture, $"translate({rack.X},{rack.Y + RackDiagrams.RackTop})");

    private static string UnitTransform(int index) => String.Create(CultureInfo.InvariantCulture, $"translate(0,{index * RackDiagrams.UnitHeight})");

    private void OnDiagramChanged(object? sender, DiagramChangedEventArgs e)
    {
        issues = diagram.Validate();
        _ = InvokeAsync(StateHasChanged);
    }

    private void OnSelectionChanged(IReadOnlyList<string> ids) => selection = ids;

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;

    private void OnDropping(DiagramDroppingEventArgs e)
    {
        if (Overlaps([new DiagramNode { Id = e.ElementId, Type = e.Type, Bounds = e.Bounds, ParentId = e.ParentId }], 0))
        {
            e.Cancel = true;
            e.Reason = RackDiagrams.Overlap;
        }
    }

    private void OnDropped(DiagramDroppedEventArgs e) => Snap([e.ElementId], 0);

    private void OnMoving(DiagramMovingEventArgs e)
    {
        var moved = e.ElementIds.Select(diagram.Find).OfType<DiagramNode>()
            .Select(x => x with { Bounds = x.Bounds.Offset(e.Offset), ParentId = e.ParentChanged ? e.NewParentId : x.ParentId });
        if (Overlaps(moved, e.Offset.Y))
        {
            e.Cancel = true;
            e.Reason = RackDiagrams.Overlap;
        }
    }

    private void OnMoved(DiagramMovedEventArgs e) => Snap(e.ElementIds, e.Offset.Y);

    private void OnConnecting(DiagramConnectingEventArgs e)
    {
        if ((e.PlacedElement is DiagramNode node) && Overlaps([node], 0))
        {
            e.Cancel = true;
            e.Reason = RackDiagrams.Overlap;
        }
    }

    private void OnConnected(DiagramConnectedEventArgs e)
    {
        if (e.PlacedElement is { } placed)
        {
            Snap([placed.Id], 0);
        }
    }

    private void OnPasting(DiagramPastingEventArgs e)
    {
        if (Overlaps(e.Elements.OfType<DiagramNode>(), 0))
        {
            e.Cancel = true;
            e.Reason = RackDiagrams.Overlap;
        }
    }

    private void OnPasted(DiagramPastedEventArgs e) => Snap(e.Elements.Select(static x => x.Id), 0);

    private bool Overlaps(IEnumerable<DiagramNode> nodes, double direction) =>
        RackDiagrams.Overlaps(diagram.Snapshot, [.. nodes.Select(x => RackDiagrams.Place(diagram.Snapshot, x, direction) ?? x)]);

    private void Snap(IEnumerable<string> ids, double direction)
    {
        using (diagram.BeginUpdate(Merged))
        {
            foreach (var node in ids.Select(diagram.Find).OfType<DiagramNode>())
            {
                if ((RackDiagrams.Place(diagram.Snapshot, node, direction) is { } placed) && (placed.Bounds != node.Bounds))
                {
                    diagram.Move([node.Id], new DiagramPoint(placed.Bounds.X - node.Bounds.X, placed.Bounds.Y - node.Bounds.Y));
                }
            }
        }
    }

    private string? TypeName(DiagramNode node) =>
        diagram.Schema.NodeTypes.FirstOrDefault(x => String.Equals(x.Name, node.Type, StringComparison.Ordinal))?.DisplayName;

    private void Rename(DiagramNode node, string? name) =>
        diagram.Replace(node with { Label = String.IsNullOrWhiteSpace(name) ? null : name });

    private void Update(DiagramNode node, RackDeviceData data) => diagram.Replace(node with { Data = data });

    private async Task FocusAsync(string id)
    {
        if (view is null)
        {
            return;
        }

        await view.SelectAsync([id]);
        await view.CenterOnAsync(id);
    }
}
