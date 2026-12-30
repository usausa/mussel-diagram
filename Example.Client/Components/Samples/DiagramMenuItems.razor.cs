namespace Example.Client.Components.Samples;

using Microsoft.AspNetCore.Components;

public sealed partial class DiagramMenuItems
{
    private static readonly string[][] SelectionGroups =
    [
        [DiagramCommands.Cut, DiagramCommands.Copy, DiagramCommands.CopyImage, DiagramCommands.Duplicate, DiagramCommands.Delete, DiagramCommands.DeleteAndReconnect],
        [DiagramCommands.EditText, DiagramCommands.ChangeType, DiagramCommands.ConnectSelected],
        [DiagramCommands.ToggleCollapse, DiagramCommands.ExpandAll, DiagramCommands.CollapseAll],
        [DiagramCommands.Group, DiagramCommands.Ungroup, DiagramCommands.CreateOverlayGroup, DiagramCommands.AddMembers, DiagramCommands.RemoveMembers],
        [DiagramCommands.BringToFront, DiagramCommands.BringForward, DiagramCommands.SendBackward, DiagramCommands.SendToBack],
        [DiagramCommands.ToggleLock, DiagramCommands.ResetLabels, DiagramCommands.ResetRoutes, DiagramCommands.ZoomToSelection]
    ];

    private static readonly string[][] BackgroundGroups =
    [
        [DiagramCommands.Paste, DiagramCommands.PasteInPlace, DiagramCommands.QuickAdd],
        [DiagramCommands.Undo, DiagramCommands.Redo],
        [DiagramCommands.SelectAll, DiagramCommands.CopyImage],
        [DiagramCommands.ExpandAll, DiagramCommands.CollapseAll],
        [DiagramCommands.ZoomToFit, DiagramCommands.ResetZoom]
    ];

    private static readonly string[] ArrangeCommands =
    [
        DiagramCommands.AlignLeft,
        DiagramCommands.AlignCenter,
        DiagramCommands.AlignRight,
        DiagramCommands.AlignTop,
        DiagramCommands.AlignMiddle,
        DiagramCommands.AlignBottom,
        DiagramCommands.DistributeHorizontally,
        DiagramCommands.DistributeVertically
    ];

    private static readonly string[] SelectCommands =
    [
        DiagramCommands.InvertSelection,
        DiagramCommands.SelectNodes,
        DiagramCommands.SelectLinks,
        DiagramCommands.SelectUpstream,
        DiagramCommands.SelectDownstream,
        DiagramCommands.SelectConnected
    ];

    [Parameter]
    [EditorRequired]
    public MusselDiagramView View { get; set; } = default!;

    [Parameter]
    public IReadOnlyList<string> SelectedIds { get; set; } = [];

    [Parameter]
    public DiagramPoint? Position { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Parameter]
    public IReadOnlyList<string> Leading { get; set; } = [];

    [Parameter]
    public EventCallback Ran { get; set; }

    private IEnumerable<IReadOnlyList<Entry>> Groups =>
        ((IReadOnlyList<string>[])[Leading, .. SelectedIds.Count == 0 ? BackgroundGroups : SelectionGroups])
            .Select(x => (IReadOnlyList<Entry>)[.. x.Select(Find).OfType<Entry>()])
            .Where(static x => x.Count > 0);

    private List<Submenu> Submenus =>
        [.. ((Submenu[])[new("select", "選択", FindAll(SelectCommands)), new("arrange", "整列", FindAll(SelectedIds.Count == 0 ? [] : ArrangeCommands))]).Where(static x => x.Entries.Count > 0)];

    private List<Entry> FindAll(IEnumerable<string> names) => [.. names.Select(Find).OfType<Entry>()];

    private Entry? Find(string name)
    {
        if (!View.Commands.TryGet(name, out var command) || !command.IsEnabled)
        {
            return null;
        }

        var placed = (Position is not null) && (name is DiagramCommands.Paste or DiagramCommands.QuickAdd);
        var label = placed && String.Equals(name, DiagramCommands.Paste, StringComparison.Ordinal) ? "ここに貼り付け" : command.DisplayName ?? name;
        return new Entry(name, label, command.Keys.Count > 0 ? command.Keys[0] : null, placed ? Position : null);
    }

    private async Task RunAsync(Entry entry)
    {
        await Ran.InvokeAsync();
        await View.FocusAsync();
        await View.Commands.ExecuteAsync(entry.Command, entry.Argument);
    }

    private sealed record Entry(string Command, string Label, string? Key, object? Argument);

    private sealed record Submenu(string Name, string Label, List<Entry> Entries);
}
