namespace MusselDiagram;

using Microsoft.AspNetCore.Components;

public sealed partial class MusselDiagramView
{
    private DiagramTool toolParameter;

    private string? placingTypeParameter;

    private DiagramPaletteItem? placingItemParameter;

    private int toolNumber;

    [Parameter]
    public DiagramTool Tool { get; set; }

    [Parameter]
    public EventCallback<DiagramTool> ToolChanged { get; set; }

    [Parameter]
    public string? PlacingType { get; set; }

    [Parameter]
    public EventCallback<string?> PlacingTypeChanged { get; set; }

    [Parameter]
    public DiagramPaletteItem? PlacingItem { get; set; }

    [Parameter]
    public EventCallback<DiagramPaletteItem?> PlacingItemChanged { get; set; }

    [Parameter]
    public bool ToolLocked { get; set; }

    internal event EventHandler? ToolUpdated;

    internal DiagramTool CurrentTool { get; private set; }

    internal string? CurrentPlacingType { get; private set; }

    internal DiagramPaletteItem? CurrentPlacingItem { get; private set; }

    internal async Task OnToolChangedAsync(bool placing, string? placingType, string? placingItem, int number)
    {
        toolNumber = number;
        var tool = placing ? DiagramTool.Place : DiagramTool.Select;
        var toolChanged = tool != CurrentTool;
        var typeChanged = !String.Equals(placingType, CurrentPlacingType, StringComparison.Ordinal);
        var item = placingItem is null ? null : FindPaletteItem(placingItem);
        var itemChanged = !ReferenceEquals(item, CurrentPlacingItem);
        CurrentTool = tool;
        CurrentPlacingType = placingType;
        CurrentPlacingItem = item;
        ToolUpdated?.Invoke(this, EventArgs.Empty);
        StateHasChanged();
        if (typeChanged)
        {
            await PlacingTypeChanged.InvokeAsync(placingType).ConfigureAwait(true);
        }

        if (itemChanged && ReferenceEquals(item, CurrentPlacingItem))
        {
            await PlacingItemChanged.InvokeAsync(item).ConfigureAwait(true);
        }

        if (toolChanged && (tool == CurrentTool))
        {
            await ToolChanged.InvokeAsync(tool).ConfigureAwait(true);
        }
    }

    private void RefreshTool()
    {
        var updated = false;
        if (Tool != toolParameter)
        {
            toolParameter = Tool;
            updated = CurrentTool != Tool;
            CurrentTool = Tool;
        }

        if (!String.Equals(PlacingType, placingTypeParameter, StringComparison.Ordinal))
        {
            placingTypeParameter = PlacingType;
            updated |= !String.Equals(CurrentPlacingType, PlacingType, StringComparison.Ordinal);
            CurrentPlacingType = PlacingType;
            if ((PlacingType is not null) && (CurrentPlacingItem is not null))
            {
                CurrentPlacingItem = null;
                updated = true;
            }
        }

        if (!ReferenceEquals(PlacingItem, placingItemParameter))
        {
            placingItemParameter = PlacingItem;
            updated |= !ReferenceEquals(CurrentPlacingItem, PlacingItem);
            CurrentPlacingItem = PlacingItem;
        }

        if (updated)
        {
            ToolUpdated?.Invoke(this, EventArgs.Empty);
        }
    }
}
