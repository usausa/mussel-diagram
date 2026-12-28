namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

public sealed record DiagramPaletteItem
{
    public string Id { get; init; } = DiagramIds.Create();

    public required string Name { get; init; }

    public string? Category { get; init; }

    public string? Description { get; init; }

    public ImmutableArray<DiagramElement> Elements { get; init; } = [];
}

public sealed record DiagramPaletteLoadResult(ImmutableArray<DiagramPaletteItem> Items, ImmutableArray<DiagramIssue> Issues);
