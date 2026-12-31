namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;

public sealed partial class WorkflowPage : IDisposable
{
    private static readonly string[] Methods = ["GET", "POST", "PUT", "DELETE"];

    private static readonly TimeSpan StepTime = TimeSpan.FromMilliseconds(600);

    private readonly Diagram diagram = WorkflowDiagrams.Create();

    private readonly CancellationTokenSource stop = new();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private IReadOnlyList<DiagramIssue> issues = [];

    private IReadOnlyList<string> selection = [];

    private WorkflowRun? run;

    private Dictionary<string, DiagramOverlay> overlays = [];

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    private DiagramNode? Selected => (selection.Count == 1) && (diagram.Find(selection[0]) is DiagramNode node) ? node : null;

    public void Dispose()
    {
        diagram.Changed -= OnDiagramChanged;
        stop.Cancel();
        stop.Dispose();
    }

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

    private void OnSelectionChanged(IReadOnlyList<string> ids) => selection = ids;

    private string? StartNode(IReadOnlyList<string> ids) => (ids.Count == 1) && (diagram.Find(ids[0]) is DiagramNode node) ? node.Id : null;

    private async Task RunAsync(string? from)
    {
        var token = stop.Token;
        var current = new WorkflowRun(diagram, from);
        run = current;
        current.Start();
        overlays = current.Overlays();
        try
        {
            while (current.Running)
            {
#pragma warning disable BL0012
                StateHasChanged();
#pragma warning restore BL0012
                await Task.Delay(StepTime, token);
                current.Advance();
                overlays = current.Overlays();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnBadgeClicked(DiagramBadgeClickedEventArgs e)
    {
        if ((run is not null) && String.Equals(e.Badge.Kind, WorkflowDiagrams.RunsBadge, StringComparison.Ordinal) && run.Rerun(e.ElementId))
        {
            overlays = run.Overlays();
        }
    }

    private void OnConnected(DiagramConnectedEventArgs e)
    {
        if ((diagram.Find(e.LinkId) is DiagramLink link) && (diagram.Find(e.Source.ElementId) is DiagramNode { Type: "branch" }) && (e.Source.PortId is { } port))
        {
            diagram.Replace(link with { Label = port }, new DiagramWriteOptions { History = DiagramHistoryMode.Merge });
        }
    }

    private Task OnElementButtonClickedAsync(DiagramElementButtonClickedEventArgs e) =>
        run is { Running: true } ? Task.CompletedTask : RunAsync(e.ElementId);

    private string? FreePort(DiagramNode node)
    {
        var ports = diagram.GetPorts(node.Id).Where(static x => (x.Direction == DiagramPortDirection.Out) && (x.Kind == "main")).Select(static x => x.Id).ToArray();
        return ports.FirstOrDefault(x => diagram.Snapshot.GetLinks(node.Id, DiagramLinkDirection.Out, x).IsEmpty) ?? ports.FirstOrDefault();
    }

    private async Task ConnectAsync(DiagramNode node, string port)
    {
        if (view is null)
        {
            return;
        }

        var excluded = diagram.Snapshot.GetUpstream(node.Id).Concat(diagram.Snapshot.GetSuccessors(node.Id)).Select(static x => x.Id).Append(node.Id).ToHashSet(StringComparer.Ordinal);
        var target = await view.PickAsync(x => (x is DiagramNode { Type: "http" or "branch" or "agent" or "notify" }) && !excluded.Contains(x.Id));
        if ((target is not null) && diagram.Snapshot.Contains(node.Id))
        {
            diagram.Connect(new DiagramLink { Id = $"{node.Id}-{port}-{target}", Type = "main", Source = new DiagramLinkEnd(node.Id, port), Target = new DiagramLinkEnd(target, "in"), Label = node.Type == "branch" ? port : null });
        }
    }

    private void Rename(DiagramNode node, string? name) =>
        diagram.Replace(node with { Label = String.IsNullOrWhiteSpace(name) ? null : name });

    private void Update(DiagramNode node, object data) => diagram.Replace(node with { Data = data });

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
