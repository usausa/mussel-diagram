namespace MusselDiagram;

using System.Runtime.CompilerServices;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private readonly List<MusselDiagramPalette> palettes = [];

    private ConditionalWeakTable<DiagramPaletteItem, PaletteContent> paletteContents = [];

    private SchemaIndex? paletteIndex;

    private DiagramPaletteItem? shownPlacingItem;

    public DiagramPaletteItem? CreatePaletteItem(string name) =>
        Internal.Clipboard.Copy(Snapshot, Diagram.Index, SelectedIds) is { } content
            ? new DiagramPaletteItem { Name = name, Elements = Internal.Clipboard.Detached(content) }
            : null;

    internal void AddPalette(MusselDiagramPalette palette) => palettes.Add(palette);

    internal void RemovePalette(MusselDiagramPalette palette) => palettes.Remove(palette);

    internal void RefreshPlacingItem()
    {
        if ((CurrentTool == DiagramTool.Place) && (CurrentPlacingItem is { } item) && !ReferenceEquals(FindPaletteItem(item.Id), shownPlacingItem))
        {
            StateHasChanged();
        }
    }

    internal PaletteContent ContentOf(DiagramPaletteItem item)
    {
        var index = Diagram.Index;
        if (!ReferenceEquals(paletteIndex, index))
        {
            paletteIndex = index;
            paletteContents = [];
        }

        return paletteContents.GetValue(item, x => PaletteContent.Of(x, index));
    }

    internal DiagramSnapshot? PreviewOf(DiagramBoxType type) =>
        NewBox(type.Name, new DiagramRect(0, 0, type.Size.Width, type.Size.Height), null) is { } box ? PaletteContent.SnapshotOf([box], Diagram.Index) : null;

    internal void WantLook(DiagramSnapshot snapshot)
    {
        var index = RenderContext.Index;
        foreach (var box in snapshot.Groups.Cast<DiagramBox>().Concat(snapshot.Nodes))
        {
            if ((box.Icon ?? (index.FindBoxType(box) is { } type ? index.LookOf(type).Icon : null)) is { } icon)
            {
                Symbols.Want(icon);
            }
        }

        var markers = RenderContext.Markers.Count;
        foreach (var link in snapshot.Links)
        {
            RenderContext.ResolveMarkers(link);
        }

        if (RenderContext.Markers.Count != markers)
        {
            StateHasChanged();
        }
    }

    internal Task<ScriptCommitResult> CommitItemDropAsync(string itemId, DiagramPoint position, string? parentId, long startVersion, int rejectionsSeen, IReadOnlyList<string>? selection = null)
    {
        var content = FindPaletteItem(itemId) is { } item ? ContentOf(item).Content : null;
        return CommitCopyAsync(
            rejectionsSeen,
            startVersion,
            selection,
            false,
            ids =>
            {
                if (ReadOnly || !DropEnabled)
                {
                    return (null, Reason(DiagramReasonKind.Permission));
                }

                if (content is null)
                {
                    return (null, Reason(DiagramReasonKind.Changed));
                }

                if (!CanBeParent(parentId))
                {
                    return (null, Reason(DiagramReasonKind.Nesting));
                }

                var bounds = Internal.Clipboard.Bounds(content);
                return Internal.Clipboard.Paste(Snapshot, Diagram.Index, content, new DiagramPoint(position.X - bounds.X, position.Y - bounds.Y), ids, PasteParent.To(parentId));
            });
    }

    internal DiagramPaletteItem? FindPaletteItem(string id) =>
        palettes.Select(x => x.Items?.FirstOrDefault(item => String.Equals(item.Id, id, StringComparison.Ordinal))).FirstOrDefault(static x => x is not null) ??
        (String.Equals(CurrentPlacingItem?.Id, id, StringComparison.Ordinal) ? CurrentPlacingItem : null);

    private PaletteContent? ShowPlacingItem()
    {
        shownPlacingItem = CurrentPlacingItem is { } item ? FindPaletteItem(item.Id) : null;
        return shownPlacingItem is { } placed ? ContentOf(placed) : null;
    }
}
