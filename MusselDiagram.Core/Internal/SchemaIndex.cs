namespace MusselDiagram.Internal;

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

internal sealed class SchemaIndex
{
    private const double MinBandHeight = 24;

    private static readonly ConditionalWeakTable<DiagramSchema, SchemaIndex> Cache = [];

    private static readonly ConcurrentDictionary<Type, JsonTypeInfo> KnownDataTypes = new();

    private readonly Dictionary<string, DiagramNodeType> nodeTypes = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramGroupType> groupTypes = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramLinkType> linkTypes = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramSharedItemType> sharedItemTypes = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramIcon> icons = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DiagramLook> presets = new(StringComparer.Ordinal);

    private readonly Dictionary<string, (LinkKind Matched, LinkKind Mismatched)> portKinds = new(StringComparer.Ordinal);

    private readonly Dictionary<DiagramLook, ResolvedLook> looks = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<DiagramBoxType, ImmutableArray<PortPlacement>> typePorts = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<DiagramBoxType, ImmutableArray<OutlineEdge>> outlines = new(ReferenceEqualityComparer.Instance);

    private readonly ConditionalWeakTable<DiagramBox, StrongBox<ImmutableArray<PortPlacement>>> elementPorts = [];

    private SchemaIndex(DiagramSchema schema)
    {
        Schema = schema;
        foreach (var preset in schema.Presets)
        {
            presets.TryAdd(preset.Name, preset.Look);
        }

        foreach (var kind in schema.PortKinds)
        {
            portKinds.TryAdd(kind.Name, (new LinkKind(kind, false), new LinkKind(kind, true)));
        }

        foreach (var set in schema.IconSets)
        {
            foreach (var icon in set.Icons)
            {
                icons.TryAdd($"{set.Prefix}:{icon.Id}", icon);
            }
        }

        foreach (var type in schema.NodeTypes)
        {
            nodeTypes.TryAdd(type.Name, type);
            typePorts.TryAdd(type, LinkRouting.Place(type.Ports, type));
            AddLook(type.Look);
            AddOutline(type);
            Register(type);
        }

        foreach (var type in schema.GroupTypes)
        {
            groupTypes.TryAdd(type.Name, type);
            typePorts.TryAdd(type, LinkRouting.Place(type.Ports, type));
            AddLook(type.Look);
            AddOutline(type);
            Register(type);
        }

        foreach (var type in schema.LinkTypes)
        {
            linkTypes.TryAdd(type.Name, type);
            AddLook(type.Look);
            Register(type);
        }

        HasTreeLinks = linkTypes.Values.Any(static x => x.Tree);
        HasJumps = linkTypes.Values.Any(static x => x.Jump != DiagramLineJump.None);
        HasGroupEnds = linkTypes.Values.Any(static x => x.EndsAtGroup);
        HasCollapsibleGroups = groupTypes.Values.Any(static x => AsCollapsible(x) is not null);

        foreach (var type in schema.SharedItemTypes)
        {
            sharedItemTypes.TryAdd(type.Name, type);
            Register(type);
        }
    }

    public DiagramSchema Schema { get; }

    public bool HasTreeLinks { get; }

    public bool HasJumps { get; }

    public bool HasCollapsibleGroups { get; }

    public bool HasGroupEnds { get; }

    public bool NeedsTrees => HasTreeLinks || HasCollapsibleGroups || HasGroupEnds;

    public IEnumerable<DiagramBoxType> BoxTypes => nodeTypes.Values.Cast<DiagramBoxType>().Concat(groupTypes.Values);

    public IEnumerable<DiagramSharedItemType> SharedItemTypes => sharedItemTypes.Values;

    public static SchemaIndex For(DiagramSchema schema) => Cache.GetValue(schema, static x => new SchemaIndex(x));

    public static DiagramGroupType? AsCollapsible(DiagramBoxType? type) => type is DiagramGroupType { Kind: DiagramGroupKind.Tree, Collapsible: true } group ? group : null;

    public static double BandHeight(DiagramGroupType type, double height) => Math.Min(height, Math.Max(type.Padding.Top, MinBandHeight));

    public static JsonTypeInfo? FindDataType(Type type) => KnownDataTypes.GetValueOrDefault(type);

    public string NodeTypeNameOf(string name) => NewNameOf(name, nodeTypes);

    public string GroupTypeNameOf(string name) => NewNameOf(name, groupTypes);

    public string BoxTypeNameOf(string name)
    {
        if (groupTypes.ContainsKey(name))
        {
            return name;
        }

        var node = NodeTypeNameOf(name);
        return nodeTypes.ContainsKey(node) ? node : GroupTypeNameOf(name);
    }

    public string LinkTypeNameOf(string name) => NewNameOf(name, linkTypes);

    public string SharedItemTypeNameOf(string name) => NewNameOf(name, sharedItemTypes);

    public string IconNameOf(string name) => NewNameOf(name, icons);

    public DiagramType? FindType(DiagramElement element) => element switch
    {
        DiagramBox box => FindBoxType(box),
        DiagramLink link => FindLinkType(link.Type),
        DiagramSharedItem item => FindSharedItemType(item.Type),
        _ => null
    };

    public DiagramBoxType? FindBoxType(DiagramBox box) => box is DiagramGroup group
        ? (groupTypes.GetValueOrDefault(group.Type) is { } type) && (type.Kind == group.Kind) ? type : null
        : nodeTypes.GetValueOrDefault(box.Type);

    public DiagramBoxType? FindBoxType(string name) =>
        nodeTypes.GetValueOrDefault(name) ?? (DiagramBoxType?)groupTypes.GetValueOrDefault(name);

    public DiagramGroupType? FindGroupType(string name) => groupTypes.GetValueOrDefault(name);

    public DiagramLinkType? FindLinkType(string name) => linkTypes.GetValueOrDefault(name);

    public DiagramSharedItemType? FindSharedItemType(string name) => sharedItemTypes.GetValueOrDefault(name);

    public DiagramIcon? FindIcon(string reference) => icons.GetValueOrDefault(reference);

    public ResolvedLook LookOf(DiagramBoxType type) => Resolve(type.Look);

    public ResolvedLook LookOf(DiagramLinkType type) => Resolve(type.Look);

    public IDiagramTreeLayout? TreeArrangementOf(DiagramBox box) => box is DiagramNode { Attachment: null } ? (FindBoxType(box) as DiagramNodeType)?.TreeArrangement : null;

    public DiagramGroupType? CollapsibleTypeOf(DiagramBox box) => AsCollapsible(FindBoxType(box));

    public bool IsFolded(DiagramBox box) => box.Collapsed && (CollapsibleTypeOf(box) is not null);

    public DiagramRect ShownBounds(DiagramBox box) =>
        box.Collapsed && (CollapsibleTypeOf(box) is { } type) ? box.Bounds with { Height = BandHeight(type, box.Bounds.Height) } : box.Bounds;

    public DiagramShape ShapeOf(DiagramBox box) => (FindBoxType(box) is { } type) && !IsFolded(box) ? LookOf(type).Shape : DiagramShape.Rectangle;

    public double RadiusOf(DiagramBoxType type) =>
        (LookOf(type) is { Shape: DiagramShape.Rectangle, CornerRadius: var radius }) && LookValues.IsWidth(radius) ? radius : 0;

    public double RadiusOf(DiagramBox box) => FindBoxType(box) is { } type ? RadiusOf(type) : 0;

    public ImmutableArray<OutlineEdge> OutlineOf(DiagramBoxType type) => outlines.GetValueOrDefault(type, []);

    public ImmutableArray<OutlineEdge> OutlineOf(DiagramBox box) => FindBoxType(box) is { } type ? OutlineOf(type) : [];

    public ImmutableArray<PortPlacement> PortsOf(DiagramBox box)
    {
        var type = FindBoxType(box);
        if (type is null)
        {
            return [];
        }

        var ports = type.GetPorts is not null
            ? elementPorts.GetOrAdd(
                box,
                static (x, t) => new StrongBox<ImmutableArray<PortPlacement>>(LinkRouting.Place(t.GetPorts?.Invoke(x) ?? [], t)),
                type).Value
            : typePorts.GetValueOrDefault(type, []);
        return IsFolded(box) ? InBand(ports, ShownBounds(box).Height) : ports;
    }

    public PortPlacement? FindPort(DiagramBox box, string? portId)
    {
        if (portId is null)
        {
            return null;
        }

        foreach (var port in PortsOf(box))
        {
            if (String.Equals(port.Id, portId, StringComparison.Ordinal))
            {
                return port;
            }
        }

        return null;
    }

    public ImmutableArray<LabelExtent> LabelsOf(DiagramBox box) => FindBoxType(box) is { } type ? OutsideLabels.Of(box, type) : [];

    public DiagramPortKind? PortKindOf(PortPlacement port) => (port.Definition.Kind is { } name) && portKinds.TryGetValue(name, out var kinds) ? kinds.Matched.Kind : null;

    public LinkKind? KindOf(DiagramSnapshot snapshot, DiagramLink link)
    {
        if (portKinds.Count == 0)
        {
            return null;
        }

        var source = KindAt(link.Source);
        var target = KindAt(link.Target);
        var mismatched = (source is not null) && (target is not null) && !String.Equals(source, target, StringComparison.Ordinal);
        if (((source is null) || !portKinds.TryGetValue(source, out var kinds)) && ((target is null) || !portKinds.TryGetValue(target, out kinds)))
        {
            return mismatched ? LinkKind.Unknown : null;
        }

        return mismatched ? kinds.Mismatched : kinds.Matched;

        string? KindAt(DiagramLinkEnd end) => (end.PortId is not null) && (snapshot.Find(end.ElementId) is DiagramBox box) ? FindPort(box, end.PortId)?.Definition.Kind : null;
    }

    public LinkEndBox EndOf(DiagramBox box, string? portId) => new(ShownBounds(box), ShapeOf(box), RadiusOf(box), OutlineOf(box), FindPort(box, portId), LabelsOf(box));

    private static ImmutableArray<PortPlacement> InBand(ImmutableArray<PortPlacement> ports, double height) =>
        ports.Any(x => x.Along > height) ? [.. ports.Select(x => x.Along > height ? x with { Along = height } : x)] : ports;

    private string NewNameOf<T>(string name, Dictionary<string, T> known)
    {
        var renames = Schema.Renames;
        if (renames.IsEmpty || known.ContainsKey(name))
        {
            return name;
        }

        var last = name;
        for (var i = 0; renames.TryGetValue(last, out var next); i++)
        {
            if (i == renames.Count)
            {
                return name;
            }

            last = next;
        }

        return known.ContainsKey(last) ? last : name;
    }

    private ResolvedLook Resolve(DiagramLook look)
    {
        if (looks.TryGetValue(look, out var known))
        {
            return known;
        }

        var resolved = ResolvedLook.Of(look, look.Preset is { } name ? presets.GetValueOrDefault(name) : null);
        return resolved.Icon is { } icon ? resolved with { Icon = IconNameOf(icon) } : resolved;
    }

    private void AddLook(DiagramLook look) => looks[look] = Resolve(look);

    private void AddOutline(DiagramBoxType type)
    {
        if (LookOf(type) is { Shape: DiagramShape.Path, Path: { } path })
        {
            outlines.TryAdd(type, PathOutline.Read(path));
        }
    }

    private static void Register(DiagramType type)
    {
        if (type.DataType is { } dataType)
        {
            KnownDataTypes[dataType.Type] = dataType;
        }
    }
}
