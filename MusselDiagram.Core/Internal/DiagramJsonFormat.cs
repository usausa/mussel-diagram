namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

internal static class DiagramJsonFormat
{
    public const string FormatName = "mussel-diagram";

    public const int CurrentVersion = 1;

    private static readonly (DiagramPermissions Value, string Name)[] PermissionNames =
    [
        (DiagramPermissions.Select, "select"),
        (DiagramPermissions.Move, "move"),
        (DiagramPermissions.Resize, "resize"),
        (DiagramPermissions.Delete, "delete"),
        (DiagramPermissions.Connect, "connect"),
        (DiagramPermissions.EditText, "editText")
    ];

    private static readonly DiagramSize DefaultSize = new DiagramNodeType { Name = string.Empty }.Size;

    private static JsonTypeInfo<DiagramJsonDocument> DocumentInfo => DiagramJsonContext.Default.DiagramJsonDocument;

    public static void Write(Stream stream, DiagramSnapshot snapshot, SchemaIndex index) =>
        JsonSerializer.Serialize(stream, ToDocument(snapshot, index), DocumentInfo);

    public static Task WriteAsync(Stream stream, DiagramSnapshot snapshot, SchemaIndex index, CancellationToken cancellationToken) =>
        JsonSerializer.SerializeAsync(stream, ToDocument(snapshot, index), DocumentInfo, cancellationToken);

    public static string ToJson(DiagramSnapshot snapshot, SchemaIndex index) =>
        JsonSerializer.Serialize(ToDocument(snapshot, index), DocumentInfo);

    public static string ToJson(ImmutableArray<DiagramElement> elements, SchemaIndex index) =>
        JsonSerializer.Serialize(ToElements(elements, index) with { Format = FormatName, Version = CurrentVersion }, DocumentInfo);

    public static DiagramJsonDocument Parse(Stream stream)
    {
        using var source = EmbeddedDiagram.Open(stream);
        try
        {
            return Check(JsonSerializer.Deserialize(source, DocumentInfo));
        }
        catch (JsonException ex)
        {
            throw new DiagramException("The text is not the JSON of a diagram.", ex);
        }
    }

    public static async Task<DiagramJsonDocument> ParseAsync(Stream stream, CancellationToken cancellationToken)
    {
        var source = await EmbeddedDiagram.OpenAsync(stream, cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            try
            {
                return Check(await JsonSerializer.DeserializeAsync(source, DocumentInfo, cancellationToken).ConfigureAwait(false));
            }
            catch (JsonException ex)
            {
                throw new DiagramException("The text is not the JSON of a diagram.", ex);
            }
        }
    }

    public static DiagramJsonDocument Parse(string json)
    {
        try
        {
            return Check(JsonSerializer.Deserialize(json, DocumentInfo));
        }
        catch (JsonException ex)
        {
            throw new DiagramException("The text is not the JSON of a diagram.", ex);
        }
    }

    public static DiagramLoadResult Read(DiagramJsonDocument document, SchemaIndex index, long version, RouteBudget? budget = null, bool waitForRoutes = false, MusselDiagramOptions? options = null, bool skipAppRouter = false) =>
        new Reader(index, options ?? MusselDiagramOptions.Default).Read(document, version, budget, waitForRoutes, skipAppRouter);

    public static ImmutableArray<DiagramElement> Convert(ImmutableArray<DiagramElement> elements, SchemaIndex source, SchemaIndex target)
    {
        var reader = new Reader(target, MusselDiagramOptions.Default);
        return [.. elements.Select(x => reader.Convert(x, source))];
    }

    public static object ConvertData(DiagramElement element, SchemaIndex source, JsonTypeInfo dataType)
    {
        var json = WriteData(element, source)!.Value;
        return ReadData(json, dataType) ?? json;
    }

    private static object? ReadData(JsonElement json, JsonTypeInfo dataType)
    {
        try
        {
            return json.Deserialize(dataType);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    private static DiagramJsonDocument Check(DiagramJsonDocument? document)
    {
        if ((document is null) || !String.Equals(document.Format, FormatName, StringComparison.Ordinal))
        {
            throw new DiagramException("The JSON is not a diagram.");
        }

        if (document.Version > CurrentVersion)
        {
            throw new DiagramException($"The version {document.Version} of the diagram is newer than {CurrentVersion}.");
        }

        if (document.Version < 1)
        {
            throw new DiagramException($"The version {document.Version} of the diagram is not supported.");
        }

        return document;
    }

    public static DiagramJsonDocument ToElements(ImmutableArray<DiagramElement> elements, SchemaIndex index) => new()
    {
        Groups = [.. elements.OfType<DiagramGroup>().Select(x => ToJson(x, index))],
        Nodes = [.. elements.OfType<DiagramNode>().Select(x => ToJson(x, index))],
        Links = [.. elements.OfType<DiagramLink>().Select(x => ToJson(x, index))],
        SharedItems = [.. elements.OfType<DiagramSharedItem>().Select(x => ToJson(x, index))]
    };

    private static DiagramJsonDocument ToDocument(DiagramSnapshot snapshot, SchemaIndex index) => new()
    {
        Format = FormatName,
        Version = CurrentVersion,
        Groups = [.. snapshot.Groups.Select(x => ToJson(x, index))],
        Nodes = [.. snapshot.Nodes.Select(x => ToJson(x, index))],
        Links = WriteLinks(snapshot, index),
        SharedItems = [.. snapshot.SharedItems.Select(x => ToJson(x, index))]
    };

    private static List<DiagramJsonLink?> WriteLinks(DiagramSnapshot snapshot, SchemaIndex index)
    {
        SnapshotEditor? editor = null;
        var links = new List<DiagramJsonLink?>(snapshot.Links.Length);
        foreach (var link in snapshot.Links)
        {
            links.Add(ToJson(link, index, link.OpenRoute is null ? default : (editor ??= SnapshotEditor.Open(snapshot, index)).OpenRouteToSave(link)));
        }

        return links;
    }

    private static List<IReadOnlyList<double>> WriteRoute(ImmutableArray<DiagramPoint> route) => [.. route.Select(static x => (double[])[x.X, x.Y])];

    private static DiagramJsonBox ToJson(DiagramBox box, SchemaIndex index)
    {
        var overlay = box is DiagramGroup { Kind: DiagramGroupKind.Overlay };
        return new DiagramJsonBox
        {
            Id = box.Id,
            Type = box.Type,
            Kind = box is DiagramGroup ? (overlay ? "overlay" : "tree") : null,
            X = overlay ? null : box.Bounds.X,
            Y = overlay ? null : box.Bounds.Y,
            Width = overlay ? null : box.Bounds.Width,
            Height = overlay ? null : box.Bounds.Height,
            Parent = overlay ? null : box.ParentId,
            Label = String.IsNullOrEmpty(box.Label) ? null : box.Label,
            Texts = WriteTexts(box.Texts),
            LabelSizes = box.LabelSizes.IsEmpty ? null : box.LabelSizes.OrderBy(static x => x.Key, StringComparer.Ordinal).ToDictionary(static x => x.Key, static x => (DiagramJsonSize?)new DiagramJsonSize { Width = x.Value.Width, Height = x.Value.Height }, StringComparer.Ordinal),
            Icon = box.Icon,
            Look = WriteLook(box.Look),
            Data = WriteData(box, index),
            Locked = box.Locked,
            Permissions = WritePermissions(box.Permissions),
            Collapsed = box.Collapsed,
            Members = box is DiagramGroup { MemberIds.IsEmpty: false } group ? [.. group.MemberIds] : null,
            Attachment = box is DiagramNode { Attachment: { } attachment } ? new DiagramJsonAttachment { Side = SideName(attachment.Side), Ratio = attachment.Ratio } : null
        };
    }

    private static string SideName(DiagramSide side) => side switch
    {
        DiagramSide.Right => "right",
        DiagramSide.Bottom => "bottom",
        DiagramSide.Left => "left",
        _ => "top"
    };

    private static DiagramJsonLink ToJson(DiagramLink link, SchemaIndex index, SavedOpenRoute open = default) => new()
    {
        Id = link.Id,
        Type = link.Type,
        Source = new DiagramJsonEnd { Element = link.Source.ElementId, Port = link.Source.PortId },
        Target = new DiagramJsonEnd { Element = link.Target.ElementId, Port = link.Target.PortId },
        Route = (link.RouteState is DiagramRouteState.Routed or DiagramRouteState.Manual) && !link.Route.IsEmpty ? WriteRoute(link.OwnRoute) : null,
        OpenRoute = open.Route.IsDefaultOrEmpty ? null : (link.RouteState == DiagramRouteState.Routed) && open.Route.SequenceEqual(link.Route) ? [] : WriteRoute(open.Route),
        OpenBeside = open.Beside.IsDefaultOrEmpty ? null : open.Beside,
        OpenUnseen = open.Unseen.IsDefaultOrEmpty ? null : open.Unseen,
        Manual = link.IsManual,
        Label = String.IsNullOrEmpty(link.Label) ? null : link.Label,
        Texts = WriteTexts(link.Texts),
        LabelPositions = link.LabelPositions.IsEmpty ? null : link.LabelPositions.OrderBy(static x => x.Key, StringComparer.Ordinal).ToDictionary(static x => x.Key, static x => (DiagramJsonLabelPosition?)new DiagramJsonLabelPosition { Along = x.Value.Along, X = x.Value.Offset.X, Y = x.Value.Offset.Y }, StringComparer.Ordinal),
        Look = WriteLook(link.Look),
        Data = WriteData(link, index),
        Locked = link.Locked,
        Permissions = WritePermissions(link.Permissions)
    };

    private static DiagramJsonSharedItem ToJson(DiagramSharedItem item, SchemaIndex index) => new()
    {
        Id = item.Id,
        Type = item.Type,
        Label = String.IsNullOrEmpty(item.Label) ? null : item.Label,
        Data = WriteData(item, index)
    };

    private static DiagramJsonBoxLook? WriteLook(DiagramBoxLook? look) =>
        (look is null) || LookValues.IsEmpty(look)
            ? null
            : new DiagramJsonBoxLook
            {
                Fill = look.Fill,
                Stroke = look.Stroke,
                StrokeWidth = look.StrokeWidth,
                Dash = LookValues.NameOf(look.Dash, LookValues.DashNames),
                TextColor = look.TextColor
            };

    private static DiagramJsonLinkLook? WriteLook(DiagramLinkLook? look) =>
        (look is null) || LookValues.IsEmpty(look)
            ? null
            : new DiagramJsonLinkLook
            {
                Stroke = look.Stroke,
                StrokeWidth = look.StrokeWidth,
                Dash = LookValues.NameOf(look.Dash, LookValues.DashNames),
                SourceMarker = LookValues.NameOf(look.SourceMarker, LookValues.MarkerNames),
                TargetMarker = LookValues.NameOf(look.TargetMarker, LookValues.MarkerNames),
                MarkerSize = look.MarkerSize,
                Form = LookValues.NameOf(look.Form, LookValues.FormNames),
                CornerRadius = look.CornerRadius,
                Jump = LookValues.NameOf(look.Jump, LookValues.JumpNames)
            };

    private static Dictionary<string, string?>? WriteTexts(ImmutableDictionary<string, string> texts) =>
        texts.IsEmpty ? null : texts.OrderBy(static x => x.Key, StringComparer.Ordinal).ToDictionary(static x => x.Key, static x => (string?)x.Value, StringComparer.Ordinal);

    private static JsonElement? WriteData(DiagramElement element, SchemaIndex index) => element.Data switch
    {
        null => null,
        JsonElement json => json,
        var data => JsonSerializer.SerializeToElement(data, DataTypeOf(element, data, index))
    };

    private static JsonTypeInfo DataTypeOf(DiagramElement element, object data, SchemaIndex index) =>
        (index.FindType(element)?.DataType is { } dataType) && dataType.Type.IsInstanceOfType(data)
            ? dataType
            : SchemaIndex.FindDataType(data.GetType()) ?? throw new DiagramException($"The data of '{element.Id}' has no registered data type.");

    private static List<string>? WritePermissions(DiagramPermissions? permissions)
    {
        if (permissions is not { } value)
        {
            return null;
        }

        var names = new List<string>();
        foreach (var (flag, name) in PermissionNames)
        {
            if ((value & flag) == flag)
            {
                names.Add(name);
            }
        }

        return names;
    }

    private sealed class Reader(SchemaIndex index, MusselDiagramOptions options)
    {
        private readonly ImmutableArray<DiagramIssue>.Builder issues = ImmutableArray.CreateBuilder<DiagramIssue>();

        private readonly HashSet<string> seen = new(StringComparer.Ordinal);

        public DiagramLoadResult Read(DiagramJsonDocument document, long version, RouteBudget? budget, bool waitForRoutes, bool skipAppRouter)
        {
            var boxes = new List<DiagramBox>();
            var links = new List<DiagramLink>(document.Links?.Count ?? 0);
            var items = new List<DiagramSharedItem>();
            Dictionary<string, SavedOpenRoute>? opens = null;
            seen.EnsureCapacity((document.Nodes?.Count ?? 0) + links.Capacity);
            foreach (var json in document.Groups ?? [])
            {
                if ((json is not null) && (Claim(json.Id) is { } id))
                {
                    boxes.Add(ReadBox(json, id, true));
                }
            }

            foreach (var json in document.Nodes ?? [])
            {
                if ((json is not null) && (Claim(json.Id) is { } id))
                {
                    boxes.Add(ReadBox(json, id, false));
                }
            }

            foreach (var json in document.Links ?? [])
            {
                if ((json is not null) && (Claim(json.Id) is { } id) && (ReadLink(json, id) is { } link))
                {
                    links.Add(link);
                    if (((json.OpenRoute is not null) || (json.OpenBeside is not null)) && !link.IsManual)
                    {
                        (opens ??= new Dictionary<string, SavedOpenRoute>(StringComparer.Ordinal)).Add(id, ReadOpenRoute(json, link));
                    }
                }
            }

            foreach (var json in document.SharedItems ?? [])
            {
                if ((json is not null) && (Claim(json.Id) is { } id))
                {
                    items.Add(ReadSharedItem(json, id));
                }
            }

            var byId = boxes.ToDictionary(static x => x.Id, StringComparer.Ordinal);
            FixParents(boxes, byId);
            FixMembers(boxes, byId);

            var editor = new SnapshotEditor(DiagramSnapshot.Empty, index) { SkipKindCheck = true, SkipCycleCheck = true, KeepMissingPorts = true, Budget = budget, WaitForRoutes = waitForRoutes, SkipAppRouter = skipAppRouter };
            foreach (var group in ParentsFirst(boxes, byId))
            {
                editor.Add(group);
            }

            foreach (var box in boxes)
            {
                if (box is DiagramNode)
                {
                    editor.Add(box);
                }
            }

            foreach (var box in boxes)
            {
                if (box is DiagramGroup { Kind: DiagramGroupKind.Overlay })
                {
                    editor.Add(box);
                }
            }

            editor.Complete();
            foreach (var link in links)
            {
                if (byId.ContainsKey(link.Source.ElementId) && byId.ContainsKey(link.Target.ElementId))
                {
                    editor.AddWithRoute(link);
                }
                else
                {
                    Report(DiagramIssueSeverity.Error, DiagramIssueKind.MissingEnd, link.Id);
                }
            }

            foreach (var item in items)
            {
                editor.Add(item);
            }

            editor.Complete();
            var snapshot = editor.Build(version);
            return new DiagramLoadResult(opens is null ? snapshot : SnapshotEditor.LoadOpenRoutes(snapshot, index, opens), issues.ToImmutable()) { PendingRoutes = editor.PendingRoutes };
        }

        public DiagramElement Convert(DiagramElement element, SchemaIndex source) => element switch
        {
            DiagramBox box => ReadBox(ToJson(box, source), box.Id, box is DiagramGroup),
            DiagramLink link => ReadLink(ToJson(link, source), link.Id)!,
            DiagramSharedItem item => ReadSharedItem(ToJson(item, source), item.Id),
            _ => element
        };

        private static IEnumerable<DiagramGroup> ParentsFirst(List<DiagramBox> boxes, Dictionary<string, DiagramBox> byId)
        {
            var placed = new HashSet<string>(StringComparer.Ordinal);
            var chain = new List<DiagramGroup>();
            foreach (var box in boxes)
            {
                if (box is not DiagramGroup { Kind: DiagramGroupKind.Tree } group)
                {
                    continue;
                }

                chain.Clear();
                var current = group;
                while ((current is not null) && !placed.Contains(current.Id))
                {
                    chain.Add(current);
                    current = current.ParentId is { } parentId ? byId[parentId] as DiagramGroup : null;
                }

                for (var i = chain.Count - 1; i >= 0; i--)
                {
                    placed.Add(chain[i].Id);
                    yield return chain[i];
                }
            }
        }

        private static ImmutableArray<DiagramPoint> ReadRoute(IReadOnlyList<IReadOnlyList<double>>? route)
        {
            if (route is null)
            {
                return [];
            }

            var builder = ImmutableArray.CreateBuilder<DiagramPoint>(route.Count);
            foreach (var point in route)
            {
                if ((point is not { Count: 2 }) || !SnapshotEditor.IsInRouteRange(new DiagramPoint(point[0], point[1])))
                {
                    return [];
                }

                builder.Add(new DiagramPoint(point[0], point[1]));
            }

            return builder.MoveToImmutable();
        }

        private static SavedOpenRoute ReadOpenRoute(DiagramJsonLink json, DiagramLink link) =>
            new(json.OpenRoute is { Count: 0 } ? link.Route : ReadRoute(json.OpenRoute), [.. (json.OpenBeside ?? []).OfType<string>()], [.. (json.OpenUnseen ?? []).OfType<string>()]);

        private ImmutableDictionary<string, DiagramLinkLabelPosition> ReadLabelPositions(IReadOnlyDictionary<string, DiagramJsonLabelPosition?>? positions, string id)
        {
            if (positions is null)
            {
                return [];
            }

            var builder = ImmutableDictionary.CreateBuilder<string, DiagramLinkLabelPosition>(StringComparer.Ordinal);
            var invalid = false;
            foreach (var (slot, position) in positions)
            {
                if (position is null)
                {
                    continue;
                }

                var place = new DiagramLinkLabelPosition(position.Along, new DiagramPoint(position.X, position.Y));
                if (!SnapshotEditor.IsInside(place))
                {
                    invalid = true;
                    continue;
                }

                builder[slot] = place;
            }

            if (invalid)
            {
                Report(DiagramIssueSeverity.Warning, DiagramIssueKind.InvalidLook, id);
            }

            return builder.ToImmutable();
        }

        private static ImmutableDictionary<string, DiagramSize> ReadLabelSizes(IReadOnlyDictionary<string, DiagramJsonSize?>? sizes)
        {
            if (sizes is null)
            {
                return [];
            }

            var builder = ImmutableDictionary.CreateBuilder<string, DiagramSize>(StringComparer.Ordinal);
            foreach (var (slot, value) in sizes)
            {
                var size = new DiagramSize(value?.Width ?? 0, value?.Height ?? 0);
                if (OutsideLabels.IsSize(size))
                {
                    builder[slot] = size;
                }
            }

            return builder.ToImmutable();
        }

        private static ImmutableDictionary<string, string>? ReadTexts(IReadOnlyDictionary<string, string?>? texts) =>
            texts?.Where(static x => x.Value is not null).ToImmutableDictionary(static x => x.Key, static x => x.Value!, StringComparer.Ordinal) is { IsEmpty: false } result ? result : null;

        private static string? NullIfEmpty(string? value) => String.IsNullOrEmpty(value) ? null : value;

        private static string? ReadColor(string? color, ref bool invalid)
        {
            if ((color is null) || LookValues.IsColor(color))
            {
                return color;
            }

            invalid = true;
            return null;
        }

        private static double? ReadWidth(double? width, ref bool invalid)
        {
            if ((width is not { } value) || LookValues.IsWidth(value))
            {
                return width;
            }

            invalid = true;
            return null;
        }

        private static T? ReadName<T>(string? name, (T Value, string Name)[] names, ref bool invalid)
            where T : struct
        {
            if (name is null)
            {
                return null;
            }

            if (LookValues.TryRead(name, names, out var value))
            {
                return value;
            }

            invalid = true;
            return null;
        }

        private DiagramBoxLook? ReadLook(DiagramJsonBoxLook? json, string id)
        {
            if (json is null)
            {
                return null;
            }

            var invalid = false;
            var look = new DiagramBoxLook
            {
                Fill = ReadColor(json.Fill, ref invalid),
                Stroke = ReadColor(json.Stroke, ref invalid),
                StrokeWidth = ReadWidth(json.StrokeWidth, ref invalid),
                Dash = ReadName(json.Dash, LookValues.DashNames, ref invalid),
                TextColor = ReadColor(json.TextColor, ref invalid)
            };
            if (invalid)
            {
                Report(DiagramIssueSeverity.Warning, DiagramIssueKind.InvalidLook, id);
            }

            return LookValues.IsEmpty(look) ? null : look;
        }

        private DiagramLinkLook? ReadLook(DiagramJsonLinkLook? json, string id)
        {
            if (json is null)
            {
                return null;
            }

            var invalid = false;
            var look = new DiagramLinkLook
            {
                Stroke = ReadColor(json.Stroke, ref invalid),
                StrokeWidth = ReadWidth(json.StrokeWidth, ref invalid),
                Dash = ReadName(json.Dash, LookValues.DashNames, ref invalid),
                SourceMarker = ReadName(json.SourceMarker, LookValues.MarkerNames, ref invalid),
                TargetMarker = ReadName(json.TargetMarker, LookValues.MarkerNames, ref invalid),
                MarkerSize = ReadWidth(json.MarkerSize, ref invalid),
                Form = ReadName(json.Form, LookValues.FormNames, ref invalid),
                CornerRadius = ReadWidth(json.CornerRadius, ref invalid),
                Jump = ReadName(json.Jump, LookValues.JumpNames, ref invalid)
            };
            if (invalid)
            {
                Report(DiagramIssueSeverity.Warning, DiagramIssueKind.InvalidLook, id);
            }

            return LookValues.IsEmpty(look) ? null : look;
        }

        private static double Finite(double? value) => (value is { } number) && Double.IsFinite(number) ? number : 0;

        private static DiagramRect MoveInside(DiagramRect bounds, DiagramSize size)
        {
            var fits = CanFit(bounds.Width) && CanFit(bounds.Height);
            var width = fits ? bounds.Width : size.Width;
            var height = fits ? bounds.Height : size.Height;
            return new DiagramRect(PositionInside(bounds.X, width), PositionInside(bounds.Y, height), width, height);
        }

        private static bool CanFit(double size) => (size > 0) && (size <= 2 * SnapshotEditor.Limit);

        private static double PositionInside(double position, double size)
        {
            var inside = Math.Max(position, -SnapshotEditor.Limit);
            if (size <= SnapshotEditor.Limit - inside)
            {
                return inside;
            }

            var last = Math.Max(-SnapshotEditor.Limit, SnapshotEditor.Limit - size);
            return size <= SnapshotEditor.Limit - last ? last : Math.BitDecrement(last);
        }

        private string? Claim(string? id)
        {
            var value = String.IsNullOrEmpty(id) ? DiagramIds.Create() : id;
            if (seen.Add(value))
            {
                return value;
            }

            Report(DiagramIssueSeverity.Error, DiagramIssueKind.DuplicateId, value, value);
            return null;
        }

        private DiagramBox ReadBox(DiagramJsonBox json, string id, bool isGroup)
        {
            var name = json.Type ?? string.Empty;
            var type = isGroup ? index.GroupTypeNameOf(name) : index.NodeTypeNameOf(name);
            var kind = isGroup && String.Equals(json.Kind, "overlay", StringComparison.OrdinalIgnoreCase) ? DiagramGroupKind.Overlay : DiagramGroupKind.Tree;
            DiagramBox box = isGroup
                ? new DiagramGroup { Id = id, Type = type, Kind = kind, MemberIds = kind == DiagramGroupKind.Overlay ? [.. (json.Members ?? []).Where(static x => !String.IsNullOrEmpty(x))] : [] }
                : new DiagramNode { Id = id, Type = type };
            var known = String.IsNullOrEmpty(json.Kind) || (kind == DiagramGroupKind.Overlay) || String.Equals(json.Kind, "tree", StringComparison.OrdinalIgnoreCase);
            if (isGroup && (!known || ((index.FindGroupType(type) is { } groupType) && (groupType.Kind != kind))))
            {
                Report(DiagramIssueSeverity.Warning, DiagramIssueKind.KindMismatch, id, type);
            }

            var boxType = index.FindBoxType(box);
            var bounds = default(DiagramRect);
            if (kind != DiagramGroupKind.Overlay)
            {
                var size = boxType?.Size ?? DefaultSize;
                bounds = new DiagramRect(Finite(json.X), Finite(json.Y), json.Width ?? size.Width, json.Height ?? size.Height);
                if (!SnapshotEditor.IsInside(bounds))
                {
                    Report(DiagramIssueSeverity.Error, DiagramIssueKind.InvalidSize, id);
                    bounds = MoveInside(bounds, size);
                }
            }

            var read = box with
            {
                Bounds = bounds,
                ParentId = kind == DiagramGroupKind.Overlay ? null : NullIfEmpty(json.Parent),
                Label = json.Label,
                Texts = ReadTexts(json.Texts) ?? box.Texts,
                LabelSizes = ReadLabelSizes(json.LabelSizes),
                Icon = json.Icon is { } icon ? index.IconNameOf(icon) : null,
                Look = ReadLook(json.Look, id),
                Data = ReadData(json.Data, id, type, boxType),
                Locked = json.Locked,
                Permissions = ReadPermissions(json.Permissions, id),
                Collapsed = json.Collapsed
            };
            return (read is DiagramNode node) && (json.Attachment is { } attachment) ? node with { Attachment = ReadAttachment(attachment, id) } : read;
        }

        private DiagramAttachment? ReadAttachment(DiagramJsonAttachment json, string id)
        {
            DiagramSide? side = json.Side switch
            {
                "top" => DiagramSide.Top,
                "right" => DiagramSide.Right,
                "bottom" => DiagramSide.Bottom,
                "left" => DiagramSide.Left,
                _ => null
            };
            if ((side is { } known) && Attachments.IsValid(new DiagramAttachment(known, json.Ratio)))
            {
                return new DiagramAttachment(known, json.Ratio);
            }

            Report(DiagramIssueSeverity.Warning, DiagramIssueKind.InvalidSize, id);
            return null;
        }

        private DiagramLink? ReadLink(DiagramJsonLink json, string id)
        {
            if ((json.Source?.Element is not { Length: > 0 } source) || (json.Target?.Element is not { Length: > 0 } target))
            {
                Report(DiagramIssueSeverity.Error, DiagramIssueKind.MissingEnd, id);
                return null;
            }

            var type = index.LinkTypeNameOf(json.Type ?? string.Empty);
            return new DiagramLink
            {
                Id = id,
                Type = type,
                Source = new DiagramLinkEnd(source, NullIfEmpty(json.Source.Port)),
                Target = new DiagramLinkEnd(target, NullIfEmpty(json.Target.Port)),
                Route = ReadRoute(json.Route),
                RouteState = json.Manual ? DiagramRouteState.Manual : default,
                Label = json.Label,
                Texts = ReadTexts(json.Texts) ?? [],
                LabelPositions = ReadLabelPositions(json.LabelPositions, id),
                Look = ReadLook(json.Look, id),
                Data = ReadData(json.Data, id, type, index.FindLinkType(type)),
                Locked = json.Locked,
                Permissions = ReadPermissions(json.Permissions, id)
            };
        }

        private DiagramPermissions? ReadPermissions(IReadOnlyList<string?>? names, string id)
        {
            if (names is null)
            {
                return null;
            }

            var value = DiagramPermissions.None;
            var unknown = new List<string>();
            foreach (var name in names)
            {
                if (name is null)
                {
                    continue;
                }

                if (LookValues.TryRead(name, PermissionNames, out var flag))
                {
                    value |= flag;
                }
                else
                {
                    unknown.Add(name);
                }
            }

            if (unknown.Count > 0)
            {
                Report(DiagramIssueSeverity.Warning, DiagramIssueKind.InvalidPermissions, id, String.Join(", ", unknown));
            }

            return value;
        }

        private DiagramSharedItem ReadSharedItem(DiagramJsonSharedItem json, string id)
        {
            var type = index.SharedItemTypeNameOf(json.Type ?? string.Empty);
            return new DiagramSharedItem
            {
                Id = id,
                Type = type,
                Label = json.Label,
                Data = ReadData(json.Data, id, type, index.FindSharedItemType(type))
            };
        }

        private object? ReadData(JsonElement? json, string id, string typeName, DiagramType? type)
        {
            if ((json is not { } value) || (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined))
            {
                return null;
            }

            if (type?.DataType is not { } dataType)
            {
                return value;
            }

            if (DiagramJsonFormat.ReadData(value, dataType) is { } data)
            {
                return data;
            }

            Report(DiagramIssueSeverity.Warning, DiagramIssueKind.UnreadableData, id, typeName);
            return value;
        }

        private void FixParents(List<DiagramBox> boxes, Dictionary<string, DiagramBox> byId)
        {
            for (var i = 0; i < boxes.Count; i++)
            {
                var box = boxes[i];
                if ((box.ParentId is { } parentId) && (byId.GetValueOrDefault(parentId) is not DiagramGroup { Kind: DiagramGroupKind.Tree }))
                {
                    Report(DiagramIssueSeverity.Error, DiagramIssueKind.InvalidParent, box.Id, parentId);
                    Set(i, Detached(box));
                }
            }

            var positions = new Dictionary<string, int>(boxes.Count, StringComparer.Ordinal);
            for (var i = 0; i < boxes.Count; i++)
            {
                positions[boxes[i].Id] = i;
            }

            var states = new byte[boxes.Count];
            var path = new List<int>();
            var cycles = new List<int>();
            for (var i = 0; i < boxes.Count; i++)
            {
                path.Clear();
                var current = i;
                while ((current >= 0) && (states[current] == 0))
                {
                    states[current] = 1;
                    path.Add(current);
                    current = (boxes[current].ParentId is { } parentId) && positions.TryGetValue(parentId, out var next) ? next : -1;
                }

                if ((current >= 0) && (states[current] == 1))
                {
                    var first = current;
                    for (var k = path.IndexOf(current); k < path.Count; k++)
                    {
                        first = Math.Min(first, path[k]);
                    }

                    cycles.Add(first);
                }

                foreach (var visited in path)
                {
                    states[visited] = 2;
                }
            }

            cycles.Sort();
            foreach (var position in cycles)
            {
                var box = boxes[position];
                Report(DiagramIssueSeverity.Error, DiagramIssueKind.InvalidParent, box.Id, box.ParentId!);
                Set(position, Detached(box));
            }

            static DiagramBox Detached(DiagramBox box) => box is DiagramNode node ? node with { ParentId = null, Attachment = null } : box with { ParentId = null };

            void Set(int position, DiagramBox box)
            {
                boxes[position] = box;
                byId[box.Id] = box;
            }
        }

        private void FixMembers(List<DiagramBox> boxes, Dictionary<string, DiagramBox> byId)
        {
            var dropped = new HashSet<string>(StringComparer.Ordinal);
            var added = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < boxes.Count; i++)
            {
                if (boxes[i] is not DiagramGroup { Kind: DiagramGroupKind.Overlay } group)
                {
                    continue;
                }

                var members = new List<string>();
                foreach (var memberId in group.MemberIds)
                {
                    if (byId.GetValueOrDefault(memberId) is DiagramNode or DiagramGroup { Kind: DiagramGroupKind.Tree })
                    {
                        if (added.Add(memberId))
                        {
                            members.Add(memberId);
                        }
                    }
                    else
                    {
                        Report(DiagramIssueSeverity.Error, DiagramIssueKind.InvalidMember, group.Id, memberId);
                    }
                }

                foreach (var member in members)
                {
                    added.Remove(member);
                }

                if (members.Count == 0)
                {
                    if (group.MemberIds.IsEmpty)
                    {
                        Report(DiagramIssueSeverity.Error, DiagramIssueKind.NoMembers, group.Id);
                    }

                    dropped.Add(group.Id);
                    byId.Remove(group.Id);
                }
                else if (members.Count != group.MemberIds.Length)
                {
                    boxes[i] = group with { MemberIds = [.. members] };
                    byId[group.Id] = boxes[i];
                }
            }

            boxes.RemoveAll(x => dropped.Contains(x.Id));
        }

        private void Report(DiagramIssueSeverity severity, DiagramIssueKind kind, string elementId, params string[] arguments) =>
            issues.Add(options.Localize(DiagramValidator.Issue(severity, kind, [elementId], [.. arguments])));
    }
}
