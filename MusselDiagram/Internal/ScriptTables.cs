namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Text.Json;

internal static class ScriptTables
{
    public static ScriptTable Build(long version, DiagramSnapshot snapshot, TreeIndex trees, DiagramTemplateSet? templates = null, DiagramGroup? root = null)
    {
        var index = trees.Schema;
        var hiddenLinks = HiddenLinks(snapshot, trees);
        return new(
            version,
            [.. snapshot.Groups.Where(x => !trees.IsHidden(x.Id)).Select(x => Box(x, snapshot, index, trees, templates, hiddenLinks)), .. snapshot.Nodes.Where(x => !trees.IsHidden(x.Id)).Select(x => Box(x, snapshot, index, trees, templates, hiddenLinks))],
            [.. snapshot.Links.Where(x => !trees.IsHidden(x.Id)).Select(x => Link(x, snapshot, index, trees))],
            root is null ? null : Outer(root, snapshot, index, trees),
            HiddenCounts(snapshot, index, trees),
            HiddenPassages.Find(snapshot, trees));
    }

    public static ScriptChanges Changes(long version, DiagramSnapshot snapshot, IEnumerable<string> ids, IReadOnlySet<string> listed, IEnumerable<string> measured, IEnumerable<string> removed, TreeIndex trees, DiagramTemplateSet? templates = null, DiagramGroup? root = null)
    {
        var index = trees.Schema;
        var boxes = new List<ScriptBox>();
        var links = new List<ScriptLink>();
        var hiddenLinks = HiddenLinks(snapshot, trees, listed);
        ScriptBox? outer = null;
        foreach (var id in ids)
        {
            if (String.Equals(id, root?.Id, StringComparison.Ordinal))
            {
                outer = Outer(root!, snapshot, index, trees);
                continue;
            }

            if (trees.IsHidden(id))
            {
                continue;
            }

            switch (snapshot.Find(id))
            {
                case DiagramBox box:
                    boxes.Add(Box(box, snapshot, index, trees, templates, hiddenLinks));
                    break;
                case DiagramLink link:
                    links.Add(Link(link, snapshot, index, trees));
                    break;
            }
        }

        var labels = measured.Where(x => !trees.IsHidden(x)).Select(x => new ScriptBoxLabels(x, Labels((DiagramBox)snapshot.Find(x)!, index)));
        return new ScriptChanges(version, boxes, [.. labels], links, [.. removed], outer);
    }

    public static bool SameTrees(DiagramChangedEventArgs change, TreeIndex before, TreeIndex after) =>
        ReferenceEquals(before, after) ||
        (before.SameShown(after) && before.SameConflicts(after) && Flows(change.Before, before).SetEquals(Flows(change.After, after)));

    public static bool SameHiddenTypes(DiagramChangedEventArgs change, TreeIndex after)
    {
        if (after.Hidden.Count == 0)
        {
            return true;
        }

        foreach (var id in change.Updated)
        {
            if (after.IsHidden(id) && (change.After.Find(id) is DiagramBox box) && !String.Equals((change.Before.Find(id) as DiagramBox)?.Type, box.Type, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public static bool HidesBranch(DiagramBox box, TreeIndex trees)
    {
        if ((trees.Hidden.Count == 0) || (trees.Schema.FindBoxType(box) is not DiagramNodeType { Attachable: true }))
        {
            return false;
        }

        var children = trees.ChildrenOf(box.Id);
        for (var i = 0; i < children.Count; i++)
        {
            if (trees.IsHidden(children[i]))
            {
                return true;
            }
        }

        return false;
    }

    public static bool KeepsOrder(DiagramChangedEventArgs change)
    {
        foreach (var id in change.Updated)
        {
            if (((change.GetChanges(id) & DiagramChangeParts.Order) != 0) && (change.After.Find(id) is DiagramBox))
            {
                return false;
            }
        }

        return EndsWithAdded(change, change.After.Groups) && EndsWithAdded(change, change.After.Nodes);
    }

    public static ScriptSchema Schema(RenderContext context, MusselDiagramOptions options, DiagramTemplateSet? templates = null)
    {
        var schema = context.Index.Schema;
        return new ScriptSchema(
            [.. schema.NodeTypes.Select(x => Type(x, false, context, templates)), .. schema.GroupTypes.Select(x => Type(x, true, context, null))],
            [.. schema.LinkTypes.Select(x => LinkType(x, context))],
            schema.PortKinds.IsEmpty ? null : [.. schema.PortKinds.Select(static x => new ScriptPortKind(x.Name, DiagramLinkView.StyleOf(null, x, null, null)))],
            schema.DefaultLinkType,
            Enum.GetValues<DiagramReasonKind>()
                .Select(x => (Kind: x, Text: options.Reason(x)))
                .Where(static x => x.Text is not null)
                .ToDictionary(static x => JsonNamingPolicy.CamelCase.ConvertName(x.Kind.ToString()), static x => x.Text!, StringComparer.Ordinal),
            new ScriptTexts { SearchPlaceholder = options.SearchPlaceholder, NoMatches = options.NoMatches },
            [.. TypeSearch.InPaletteOrder([.. schema.NodeTypes, .. schema.GroupTypes], context.Index).Select(static x => x.Name)]);
    }

    public static DiagramPermissions PermissionsOf(DiagramBox box, SchemaIndex index) => ElementPermissions.Of(box, index);

    public static DiagramPermissions PermissionsOf(DiagramLink link, SchemaIndex index) => ElementPermissions.Of(link, index);

    public static bool CanMove(DiagramBox box, SchemaIndex index) => (PermissionsOf(box, index) & DiagramPermissions.Move) != 0;

    public static bool CanResize(DiagramBox box, SchemaIndex index) =>
        ((PermissionsOf(box, index) & DiagramPermissions.Resize) != 0) &&
        (box is not DiagramGroup { Kind: DiagramGroupKind.Overlay }) &&
        (box is not DiagramNode { Attachment: not null }) &&
        !index.IsFolded(box) &&
        (index.FindBoxType(box) is not { Sizing: DiagramSizing.Content });

    private static bool CanResize(DiagramBoxType type) =>
        ((type.Permissions & DiagramPermissions.Resize) != 0) &&
        (type is not DiagramGroupType { Kind: DiagramGroupKind.Overlay }) &&
        (type.Sizing != DiagramSizing.Content);

    public static string FormName(DiagramLineForm? form) => form switch
    {
        DiagramLineForm.Straight => "straight",
        DiagramLineForm.Curved => "curved",
        _ => "orthogonal"
    };

    public static string? FlowName(IDiagramTreeLayout? layout) => layout switch
    {
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Right } => "right",
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Left } => "left",
        DiagramTreeLayout { Direction: DiagramLayoutDirection.Up } => "up",
        DiagramTreeLayout => "down",
        DiagramMindMapLayout => "mindmap",
        _ => null
    };

    public static string? OutlineName(DiagramShape shape) => shape switch
    {
        DiagramShape.Ellipse => "ellipse",
        DiagramShape.Diamond => "diamond",
        DiagramShape.Path => "path",
        _ => null
    };

    private static double? RadiusOrNull(double radius) => radius > 0 ? radius : null;

    private static bool EndsWithAdded<T>(DiagramChangedEventArgs change, ImmutableArray<T> boxes)
        where T : DiagramBox
    {
        var index = boxes.Length;
        foreach (var id in change.Added)
        {
            if (change.After.Find(id) is T)
            {
                index--;
            }
        }

        foreach (var id in change.Added)
        {
            if (change.After.Find(id) is not T)
            {
                continue;
            }

            if (!String.Equals(boxes[index].Id, id, StringComparison.Ordinal))
            {
                return false;
            }

            index++;
        }

        return true;
    }

    private static ScriptBox Outer(DiagramGroup root, DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees) =>
        Box(root with { Collapsed = false }, snapshot, index, trees, null, null);

    private static ScriptBox Box(DiagramBox box, DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees, DiagramTemplateSet? templates, Dictionary<string, Dictionary<string, int>>? hiddenLinks)
    {
        var type = index.FindBoxType(box);
        var bounds = trees.ShownBounds(box);
        var members = (box as DiagramGroup)?.MemberIds ?? [];
        var bands = trees.HasHolders ? members.Select(trees.HolderOf).OfType<string>().Where(x => !trees.IsHidden(x)).Distinct(StringComparer.Ordinal).ToList() : [];
        var permissions = PermissionsOf(box, index);
        var ports = index.PortsOf(box);
        var kind = box switch
        {
            DiagramGroup { Kind: DiagramGroupKind.Overlay } => "overlay",
            DiagramGroup => "group",
            _ => "node"
        };
        return new ScriptBox
        {
            Id = box.Id,
            Type = box.Type,
            Kind = kind,
            X = bounds.X,
            Y = bounds.Y,
            W = bounds.Width,
            H = bounds.Height,
            Folded = index.IsFolded(box) ? true : null,
            Parent = box.ParentId,
            TreeFlow = trees.PartsBranches ? HiddenFlow(box.Id, snapshot, index, trees) : null,
            Members = members.IsEmpty ? null : [.. members.Where(x => !trees.IsHidden(x))],
            Bands = bands.Count > 0 ? bands : null,
            HiddenFrames = (trees.Hidden.Count > 0) && !members.IsEmpty && (HiddenPassages.FramesOf(members, trees) is { Count: > 0 } frames) ? frames : null,
            Outline = OutlineName(index.ShapeOf(box)),
            Radius = RadiusOrNull(index.RadiusOf(box)),
            Style = Svg.ShapeStyle(box.Look?.Fill, box.Look?.Stroke),
            Registered = type is not null,
            Locked = box.Locked,
            Selectable = (permissions & DiagramPermissions.Select) != 0,
            Movable = (permissions & DiagramPermissions.Move) != 0,
            Resizable = CanResize(box, index),
            Connectable = (type is not null) && ((permissions & DiagramPermissions.Connect) != 0),
            Whole = (type is not null) && (type.ConnectsAsWhole || ports.IsEmpty),
            Editable = (type is not null) && ((permissions & DiagramPermissions.EditText) != 0),
            Ports = ports.IsEmpty ? null : [.. ports.Select(Port)],
            Texts = (box is DiagramNode) && (type is not null) && (templates?.Find(box.Type) is not null) ? SlotTexts(box, type) : null,
            Labels = Labels(box, index),
            Attachment = box is DiagramNode { Attachment: { } attachment } ? new ScriptAttachment(Side(attachment.Side), attachment.Ratio) : null,
            HiddenChildren = (type is DiagramGroupType { MaxChildren: not null }) && (HiddenChildrenOf(box, snapshot, trees).Count() is > 0 and var count) ? count : null,
            HiddenBounds = (box is DiagramGroup { Kind: DiagramGroupKind.Tree }) && !index.IsFolded(box) ? HiddenBounds(box, snapshot, index, trees) : null,
            HiddenLinks = hiddenLinks?.GetValueOrDefault(box.Id),
            HiddenBranch = HidesBranch(box, trees) ? true : null
        };
    }

    private static Dictionary<string, int>? HiddenCounts(DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees)
    {
        if ((trees.Hidden.Count == 0) || !index.Schema.NodeTypes.Concat<DiagramBoxType>(index.Schema.GroupTypes).Any(static x => x.MaxCount is not null))
        {
            return null;
        }

        var counts = trees.Hidden.Select(snapshot.Find).OfType<DiagramBox>().Select(index.FindBoxType).Where(static x => x?.MaxCount is not null).CountBy(static x => x!.Name, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
        return counts.Count == 0 ? null : counts;
    }

    private static IEnumerable<DiagramBox> HiddenChildrenOf(DiagramBox box, DiagramSnapshot snapshot, TreeIndex trees) =>
        (trees.Hidden.Count > 0) && snapshot.TryGetChildren(box.Id, out var children) ? children.Where(x => trees.IsHidden(x.Id)) : [];

    private static double[]? HiddenBounds(DiagramBox box, DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees)
    {
        var bounds = HiddenChildrenOf(box, snapshot, trees).Where(static x => x is not DiagramNode { Attachment: not null }).Select(index.ShownBounds).ToList();
        return bounds.Count == 0 ? null : [bounds.Min(static x => x.X), bounds.Min(static x => x.Y), bounds.Max(static x => x.Right), bounds.Max(static x => x.Bottom)];
    }

    private static Dictionary<string, Dictionary<string, int>>? HiddenLinks(DiagramSnapshot snapshot, TreeIndex trees, IReadOnlySet<string>? ids = null)
    {
        if (trees.Hidden.Count == 0)
        {
            return null;
        }

        Dictionary<string, Dictionary<string, int>>? counts = null;
        foreach (var id in trees.Hidden)
        {
            if (snapshot.Find(id) is DiagramLink link)
            {
                Count(link.Source);
                if (link.Source != link.Target)
                {
                    Count(link.Target);
                }
            }
        }

        return counts;

        void Count(DiagramLinkEnd end)
        {
            if (trees.IsHidden(end.ElementId) || (ids?.Contains(end.ElementId) == false))
            {
                return;
            }

            counts ??= new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            if (!counts.TryGetValue(end.ElementId, out var ports))
            {
                ports = new Dictionary<string, int>(StringComparer.Ordinal);
                counts.Add(end.ElementId, ports);
            }

            var port = end.PortId ?? string.Empty;
            ports[port] = ports.GetValueOrDefault(port) + 1;
        }
    }

    private static string? HiddenFlow(string id, DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees) =>
        trees.HasHiddenAncestor(id) ? FlowName(TreeEdits.ArrangementOf(snapshot, index, trees, id)) : null;

    private static HashSet<(string Id, string? Flow)> Flows(DiagramSnapshot snapshot, TreeIndex trees) =>
        trees.PartsBranches ? [.. trees.Children.Where(x => !trees.IsHidden(x)).Select(x => (x, HiddenFlow(x, snapshot, trees.Schema, trees)))] : [];

    private static List<ScriptLabel>? Labels(DiagramBox box, SchemaIndex index) =>
        index.LabelsOf(box) is { IsEmpty: false } labels ? [.. labels.Select(static x => new ScriptLabel(Side(x.Side), x.From, x.To, x.Far))] : null;

    private static Dictionary<string, string> SlotTexts(DiagramBox box, DiagramBoxType type)
    {
        var slots = LabelLayout.SlotsOf(box, type);
        var texts = new Dictionary<string, string>(slots.Length, StringComparer.Ordinal);
        for (var i = 0; i < slots.Length; i++)
        {
            texts[slots[i].Name] = (i == 0 ? box.Label : box.Texts.GetValueOrDefault(slots[i].Name)) ?? string.Empty;
        }

        return texts;
    }

    private static ScriptLink Link(DiagramLink link, DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees)
    {
        var type = index.FindLinkType(link.Type);
        var permissions = PermissionsOf(link, index);
        var (sourceBand, targetBand) = trees.HoldersOf(link);
        var (sourceGroup, targetGroup) = trees.GroupEndsOf(link);
        var (sourceCut, targetCut) = LinkRouting.Cuts(type, link.Look);
        var track = snapshot.LanesOf(index).Find(link.Id);
        return new ScriptLink
        {
            Id = link.Id,
            Type = link.Type,
            Source = link.Source.ElementId,
            SourcePort = link.Source.PortId,
            SourceBand = sourceBand,
            SourceGroup = sourceGroup,
            Target = link.Target.ElementId,
            TargetPort = link.Target.PortId,
            TargetBand = targetBand,
            TargetGroup = targetGroup,
            Stub = type?.StubLength ?? LinkRouting.DefaultStubLength,
            Form = FormName(LinkRouting.FormOf(type, link.Look)),
            Radius = RadiusOrNull(LinkRouting.RadiusOf(type, link.Look)),
            SourceCut = sourceCut,
            TargetCut = targetCut,
            Selectable = (permissions & DiagramPermissions.Select) != 0,
            Connectable = (type is not null) && ((permissions & DiagramPermissions.Connect) != 0) && IsFreeInside(sourceBand, link.Source) && IsFreeInside(targetBand, link.Target),
            Movable = (permissions & DiagramPermissions.Move) != 0,
            Editable = (type is not null) && !type.Slots.IsEmpty && ((permissions & DiagramPermissions.EditText) != 0),
            Tree = trees.IsTreeLink(link) ? true : null,
            Switches = Switches(link, snapshot, index) ? true : null,
            Lane = track is LinkLane lane ? Lane(lane) : null,
            Loop = track is LinkLoop loop ? Loop(loop) : null,
            Route = link.IsManual ? [.. link.Route.SelectMany(static x => new[] { x.X, x.Y })] : null
        };

        bool IsFreeInside(string? band, DiagramLinkEnd end) =>
            (band is null) || ((snapshot.Find(end.ElementId) is DiagramBox box) && ((PermissionsOf(box, index) & DiagramPermissions.Connect) != 0));
    }

    private static bool Switches(DiagramLink link, DiagramSnapshot snapshot, SchemaIndex index) =>
        ((link.Source.PortId is not null) || (link.Target.PortId is not null)) && !link.IsManual &&
        ((PermissionsOf(link, index) & DiagramPermissions.Connect) != 0) &&
        (snapshot.Find(link.Source.ElementId) is DiagramBox source) && (snapshot.Find(link.Target.ElementId) is DiagramBox target) && NearestPorts.Switches(index, source, target, link);

    public static ScriptLane Lane(LinkLane lane) =>
        new(lane.Index, lane.Reversed, [.. lane.Set.Ends.Select(static x => new[] { x.From?.Id, x.To?.Id })], lane.Set.Width, lane.Set.Height);

    public static ScriptLoop Loop(LinkLoop loop) => new(Side(loop.Side), loop.Lap, loop.Step);

    private static ScriptType Type(DiagramBoxType type, bool isGroup, RenderContext context, DiagramTemplateSet? templates)
    {
        var group = type as DiagramGroupType;
        var ports = LinkRouting.Place(type.Ports, type);
        var look = context.Index.LookOf(type);
        return new ScriptType
        {
            Name = type.Name,
            Label = type.DisplayName ?? type.Name,
            Description = String.IsNullOrWhiteSpace(type.Description) ? null : type.Description,
            Category = type.Category,
            CategoryLabel = TypeSearch.CategoryLabel(type.Category, context.Index),
            Search = type.SearchWords.IsEmpty ? null : [.. type.SearchWords],
            Slots = [.. LabelLayout.SlotsOf(type, isGroup).Select(static x => new ScriptSlot { Name = x.Name, Editable = x.Editable, MaxLines = x.MaxLines ?? 0, Placeholder = x.DefaultText, Outside = OutsideLabels.Contains(x) ? true : null })],
            Group = isGroup,
            Overlay = group?.Kind == DiagramGroupKind.Overlay,
            Content = group?.Sizing == DiagramSizing.Content,
            Arranged = group?.Arrangement is not null,
            SelectsFirst = group is { SelectsFirst: true },
            Padding = group is null ? null : [group.Padding.Left, group.Padding.Top, group.Padding.Right, group.Padding.Bottom],
            W = type.Size.Width,
            H = type.Size.Height,
            MinW = type.MinSize?.Width,
            MinH = type.MinSize?.Height,
            MaxW = FiniteOrNull(type.MaxSize?.Width),
            MaxH = FiniteOrNull(type.MaxSize?.Height),
            Icon = look.Icon is { } icon ? context.FindIconId(icon) : null,
            HeaderForm = group is null
                ? null
                : (group.Header?.Form ?? DiagramHeaderForm.TopLeft) switch
                {
                    DiagramHeaderForm.TopCenter => "top-center",
                    DiagramHeaderForm.NameOnly => "name-only",
                    _ => "top-left"
                },
            HeaderIcon = group is null ? null : group.Header?.IconSize ?? LabelLayout.HeaderIconSize,
            Shape = templates?.Find(type.Name) is not null ? "rectangle" : OutlineName(look.Shape) ?? "rectangle",
            Path = (templates?.Find(type.Name) is null) && (look.Shape == DiagramShape.Path) ? look.Path : null,
            Outline = OutlineName(look.Shape),
            Radius = RadiusOrNull(context.Index.RadiusOf(type)),
            Edges = context.Index.OutlineOf(type) is { IsEmpty: false } edges ? [.. edges.SelectMany(static x => new[] { x.From.X, x.From.Y, x.To.X, x.To.Y })] : null,
            Style = Svg.ShapeStyle(look.Fill, look.Stroke),
            Pictured = (group is null) && (look.Icon is not null) ? true : null,
            Palette = type.InPalette,
            Parents = type.AllowedParents is { } parents ? [.. parents] : null,
            Children = group?.AllowedChildren is { } children ? [.. children] : null,
            TopLevel = type.TopLevel,
            Stay = type.StayInParent,
            Axis = type.MoveAxis switch
            {
                DiagramMoveAxis.Horizontal => "x",
                DiagramMoveAxis.Vertical => "y",
                _ => null
            },
            Attachable = type is DiagramNodeType { Attachable: true },
            Resizable = CanResize(type),
            TreeFlow = FlowName((type as DiagramNodeType)?.TreeArrangement),
            DarkIcon = (look.Icon is { } reference) && context.HasDarkIcon(reference),
            Max = type.MaxCount,
            MaxChildren = group?.MaxChildren,
            Whole = type.ConnectsAsWhole || (type.Ports.IsEmpty && (type.GetPorts is null)),
            Connectable = (type.Permissions & DiagramPermissions.Connect) != 0,
            Ports = ports.IsEmpty ? null : [.. ports.Select(Port)]
        };
    }

    private static double? FiniteOrNull(double? value) => (value is { } number) && Double.IsFinite(number) ? number : null;

    private static ScriptLinkType LinkType(DiagramLinkType type, RenderContext context)
    {
        var (sourceCut, targetCut) = LinkRouting.Cuts(type);
        var (sourceMarker, targetMarker) = context.ResolveMarkers(type, null, null);
        return new ScriptLinkType
        {
            Name = type.Name,
            Form = FormName(type.Form),
            Radius = RadiusOrNull(LinkRouting.RadiusOf(type, null)),
            Stub = type.StubLength,
            SourceCut = sourceCut,
            TargetCut = targetCut,
            AllowSelf = type.AllowSelf,
            AllowDuplicate = type.AllowDuplicate,
            AllowCrossParent = type.AllowCrossParent,
            AllowCycles = type.AllowCycles,
            EndsAtGroup = type.EndsAtGroup ? true : null,
            Style = DiagramLinkView.StyleOf(context.Index.LookOf(type), null, null, null),
            SourceMarker = sourceMarker,
            TargetMarker = targetMarker,
            Slots = type.Slots.IsEmpty ? null : [.. type.Slots.Select(LinkSlot)]
        };
    }

    private static ScriptSlot LinkSlot(DiagramLinkLabelSlot slot) => new()
    {
        Name = slot.Name,
        Editable = slot.Editable,
        MaxLines = slot.MaxLines ?? 0,
        Placeholder = slot.DefaultText,
        Placement = DiagramLinkView.PlacementName(slot.Placement),
        Distance = slot.Placement == DiagramLinkLabelPlacement.Middle ? 0 : Math.Max(slot.Distance, 0),
        Width = slot.Width
    };

    private static ScriptPort Port(PortPlacement port)
    {
        var definition = port.Definition;
        return new ScriptPort
        {
            Id = port.Id,
            Side = Side(port.Side),
            Ratio = port.Ratio,
            Along = port.Along,
            Offset = port.Offset,
            Direction = definition.Direction switch
            {
                DiagramPortDirection.In => "in",
                DiagramPortDirection.Out => "out",
                _ => "both"
            },
            Kind = definition.Kind,
            Max = definition.MaxLinks,
            Accepts = definition.Accepts is { } accepts ? [.. accepts] : null,
            Rejects = definition.Rejects is { } rejects ? [.. rejects] : null,
            LinkType = definition.LinkType,
            Label = definition.Label,
            Hidden = definition.Visibility == DiagramPortVisibility.WhileConnecting,
            Hover = definition.Visibility == DiagramPortVisibility.Hover,
            Group = definition.SwitchGroup
        };
    }

    private static string Side(DiagramSide side) => side switch
    {
        DiagramSide.Top => "top",
        DiagramSide.Right => "right",
        DiagramSide.Bottom => "bottom",
        _ => "left"
    };
}
