namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;

public sealed partial class MindMapPage
{
    private static readonly string[] AddCommands = [MindMapDiagrams.AddChild, MindMapDiagrams.AddSibling];

    private static readonly (string Name, string Key)[] NeighborKeys =
    [
        (DiagramCommands.SelectLeft, "ArrowLeft"),
        (DiagramCommands.SelectRight, "ArrowRight"),
        (DiagramCommands.SelectUp, "ArrowUp"),
        (DiagramCommands.SelectDown, "ArrowDown")
    ];

    private readonly Diagram diagram = MindMapDiagrams.Create();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && (view is not null))
        {
            view.Commands.Add(new DiagramCommand
            {
                Name = MindMapDiagrams.AddChild,
                DisplayName = "子を追加",
                Keys = ["Tab"],
                CanExecute = static c => MindMapDiagrams.CanAddChild(c.Diagram.Snapshot, c.SelectedIds),
                Execute = static c => EditAsync(c.View, MindMapDiagrams.AddChildTo(c.Diagram, c.SelectedIds[0]))
            });
            view.Commands.Add(new DiagramCommand
            {
                Name = MindMapDiagrams.AddSibling,
                DisplayName = "兄弟を追加",
                Keys = ["Enter"],
                CanExecute = static c => MindMapDiagrams.CanAddSibling(c.Diagram.Snapshot, c.SelectedIds),
                Execute = static c => EditAsync(c.View, MindMapDiagrams.AddSiblingOf(c.Diagram, c.SelectedIds[0]))
            });
            foreach (var (name, key) in NeighborKeys)
            {
                view.Commands.SetKeys(name, [key, .. view.Commands[name].Keys]);
            }

            StateHasChanged();
            return view.ZoomToFitAsync();
        }

        return Task.CompletedTask;
    }

    private static async Task EditAsync(MusselDiagramView view, string id)
    {
        await view.SelectAsync([id]);
        await view.Commands.ExecuteAsync(DiagramCommands.EditText);
    }

    private void OnMoved(DiagramMovedEventArgs e)
    {
        if (e.TargetId is { } target)
        {
            MindMapDiagrams.Recolor(diagram, e.ElementIds, target);
        }
    }

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
