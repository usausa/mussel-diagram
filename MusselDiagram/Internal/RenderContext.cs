namespace MusselDiagram.Internal;

internal sealed record MarkerDefinition(string Id, DiagramMarker Kind, string? Color, double Size);

internal sealed record IconEntry(string Id, string Reference, DiagramIconSet Set, DiagramIcon Icon);

internal sealed class RenderContext
{
    private readonly Dictionary<string, IconEntry> icons = new(StringComparer.Ordinal);

    private readonly Dictionary<string, IconEntry> iconsById = new(StringComparer.Ordinal);

    private readonly Dictionary<(DiagramMarker Kind, string? Color, double Size), string> markerIds = [];

    private readonly List<MarkerDefinition> markers = [];

    private readonly string viewId;

    public RenderContext(SchemaIndex index, string viewId, bool tooltips)
    {
        Index = index;
        Tooltips = tooltips;
        this.viewId = viewId;
        foreach (var set in index.Schema.IconSets)
        {
            foreach (var icon in set.Icons)
            {
                var reference = $"{set.Prefix}:{icon.Id}";
                if (icons.ContainsKey(reference))
                {
                    continue;
                }

                var entry = new IconEntry($"mussel-diagram-{viewId}-i{icons.Count}", reference, set, icon);
                icons[reference] = entry;
                iconsById[entry.Id] = entry;
            }
        }

        var defaultId = $"mussel-diagram-{viewId}-m";
        markerIds[(DiagramMarker.Arrow, null, LinkRouting.MarkerLength)] = defaultId;
        markers.Add(new MarkerDefinition(defaultId, DiagramMarker.Arrow, null, LinkRouting.MarkerLength));
        foreach (var type in index.Schema.LinkTypes)
        {
            ResolveMarkers(type, null, null);
        }
    }

    public SchemaIndex Index { get; }

    public bool Tooltips { get; }

    public IReadOnlyList<MarkerDefinition> Markers => markers;

    public string? FindIconId(string reference) => icons.GetValueOrDefault(reference)?.Id;

    public IconEntry? FindIcon(string reference) => icons.GetValueOrDefault(reference);

    public bool HasDarkIcon(string reference) => (icons.GetValueOrDefault(reference)?.Icon is { } icon) && ((icon.DarkBody is not null) || (icon.DarkLoad is not null));

    public IconEntry? FindIconById(string id) => iconsById.GetValueOrDefault(id);

    public (string? Source, string? Target) ResolveMarkers(DiagramLink link, LinkKind? kind) => ResolveMarkers(Index.FindLinkType(link.Type), link.Look, kind);

    public (string? Source, string? Target) ResolveMarkers(DiagramLinkType? type, DiagramLinkLook? look, LinkKind? kind)
    {
        var color = look?.Stroke ?? kind?.Kind?.Stroke ?? (type is null ? null : Index.LookOf(type).Stroke);
        var size = LinkRouting.MarkerSizeOf(type, look);
        return (ResolveMarker(LinkRouting.SourceMarkerOf(type, look), color, size), ResolveMarker(LinkRouting.TargetMarkerOf(type, look), color, size));
    }

    private string? ResolveMarker(DiagramMarker kind, string? color, double size)
    {
        if ((kind == DiagramMarker.None) || (size <= 0))
        {
            return null;
        }

        if (markerIds.TryGetValue((kind, color, size), out var id))
        {
            return id;
        }

        id = $"mussel-diagram-{viewId}-m{markers.Count}";
        markerIds[(kind, color, size)] = id;
        markers.Add(new MarkerDefinition(id, kind, color, size));
        return id;
    }
}
