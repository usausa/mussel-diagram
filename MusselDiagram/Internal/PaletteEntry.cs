namespace MusselDiagram.Internal;

internal readonly record struct PaletteEntry(DiagramBoxType? Type, DiagramPaletteItem? Item)
{
    public string Label => Type is { } type ? type.DisplayName ?? type.Name : Item!.Name;

    public string? Category => Type is { } type ? type.Category : Item!.Category;

    public string? Description => Type is { } type ? type.Description : Item!.Description;

    public IEnumerable<string> SearchWords => Type is { } type ? [type.Name, .. type.SearchWords] : [];
}
