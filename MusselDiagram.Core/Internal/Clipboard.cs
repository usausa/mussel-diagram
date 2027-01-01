namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed record ClipboardContent(ImmutableArray<DiagramElement> Elements, ImmutableArray<string> Roots, SchemaIndex Index);

internal sealed record PasteResult(ImmutableArray<DiagramElement> Elements, ImmutableDictionary<string, string> IdMap, ImmutableArray<string> Selection);

internal readonly record struct PasteParent(bool Replaces, string? Id, DiagramPoint? At)
{
    public static PasteParent To(string? id) => new(true, id, null);

    public static PasteParent Under(DiagramPoint point) => new(true, null, point);

    public Func<string, bool>? IsHidden { get; init; }

    public string? OuterId { get; init; }
}

internal static class Clipboard
{
    public static bool CanCopy(DiagramSnapshot snapshot, IEnumerable<string> selection) =>
        selection.Any(x => snapshot.Find(x) is DiagramNode or DiagramGroup { Kind: DiagramGroupKind.Tree });

    public static ClipboardContent? Copy(DiagramSnapshot snapshot, SchemaIndex index, IEnumerable<string> selection)
    {
        var selected = selection.Distinct(StringComparer.Ordinal).Select(snapshot.Find).OfType<DiagramBox>().ToList();
        var trees = index.HasTreeLinks ? snapshot.TreesOf(index) : null;
        var boxes = new HashSet<string>(StringComparer.Ordinal);
        var roots = new List<string>();
        foreach (var box in selected)
        {
            if (box is DiagramGroup { Kind: DiagramGroupKind.Overlay })
            {
                continue;
            }

            roots.Add(box.Id);
            Take(box);
            foreach (var id in trees?.DescendantsOf(box.Id) ?? [])
            {
                if (snapshot.Find(id) is DiagramBox descendant)
                {
                    Take(descendant);
                }
            }
        }

        if (boxes.Count == 0)
        {
            return null;
        }

        var overlays = new List<DiagramGroup>();
        foreach (var group in selected.OfType<DiagramGroup>().Where(static x => x.Kind == DiagramGroupKind.Overlay))
        {
            var members = group.MemberIds.Where(boxes.Contains).ToImmutableArray();
            if (members.Length > 0)
            {
                overlays.Add(group with { MemberIds = members });
                roots.Add(group.Id);
                boxes.Add(group.Id);
            }
        }

        var elements = new List<DiagramElement>();
        elements.AddRange(snapshot.Groups.Where(x => (x.Kind == DiagramGroupKind.Tree) && boxes.Contains(x.Id)));
        elements.AddRange(snapshot.Nodes.Where(x => boxes.Contains(x.Id)));
        elements.AddRange(overlays);
        elements.AddRange(snapshot.Links.Where(x => boxes.Contains(x.Source.ElementId) && boxes.Contains(x.Target.ElementId)));
        var shared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in elements.ToArray())
        {
            foreach (var id in DiagramRules.References(element, index))
            {
                if ((snapshot.Find(id) is DiagramSharedItem item) && shared.Add(id))
                {
                    elements.Add(item);
                }
            }
        }

        return new ClipboardContent([.. elements], [.. roots], index);

        void Take(DiagramBox box)
        {
            if (boxes.Add(box.Id) && (box is DiagramGroup))
            {
                snapshot.AddDescendants(box.Id, boxes);
            }
        }
    }

    public static ClipboardContent? FromElements(IEnumerable<DiagramElement> elements, SchemaIndex index)
    {
        var list = ElementRenames.Rename([.. elements], index);
        var ids = list.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        var tree = new List<DiagramGroup>();
        var nodes = new List<DiagramNode>();
        var rest = new List<DiagramElement>();
        foreach (var element in list)
        {
            switch (element)
            {
                case DiagramGroup { Kind: DiagramGroupKind.Tree } group:
                    tree.Add(IsInside(group.ParentId) ? group : group with { ParentId = null });
                    break;
                case DiagramNode node:
                    nodes.Add(IsInside(node.ParentId) ? node : node with { ParentId = null });
                    break;
                default:
                    rest.Add(element);
                    break;
            }
        }

        var editor = new SnapshotEditor(DiagramSnapshot.Empty, index) { SkipRoutes = true };
        foreach (var element in SnapshotEditor.TreeOrder(tree).Concat<DiagramElement>(nodes).Concat(rest.OrderBy(static x => x is DiagramGroup ? 0 : 1)))
        {
            editor.Add(element);
        }

        editor.Complete();
        return CopyAll(editor.Build(0), index);

        bool IsInside(string? parentId) => (parentId is null) || ids.Contains(parentId);
    }

    public static ClipboardContent? CopyAll(DiagramSnapshot snapshot, SchemaIndex index) =>
        Copy(snapshot, index, snapshot.Groups.Cast<DiagramBox>().Concat(snapshot.Nodes).Where(static x => x.ParentId is null).Select(static x => x.Id));

    public static ImmutableArray<DiagramElement> Detached(ClipboardContent content)
    {
        var ids = content.Elements.Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. content.Elements.Select(x => x switch
            {
                DiagramNode { ParentId: { } parentId } node when !ids.Contains(parentId) => node with { ParentId = null, Attachment = null },
                DiagramGroup { ParentId: { } parentId } group when !ids.Contains(parentId) => group with { ParentId = null },
                _ => x
            })
        ];
    }

    public static DiagramRect Bounds(ClipboardContent content)
    {
        var folded = new HashSet<string>(StringComparer.Ordinal);
        var boxes = new List<DiagramRect>();
        foreach (var box in content.Elements.OfType<DiagramBox>().Where(static x => x is not DiagramGroup { Kind: DiagramGroupKind.Overlay }))
        {
            var hidden = (box.ParentId is { } parentId) && folded.Contains(parentId);
            if (hidden || content.Index.IsFolded(box))
            {
                folded.Add(box.Id);
            }

            if (!hidden)
            {
                boxes.Add(content.Index.ShownBounds(box));
            }
        }

        var left = boxes.Min(static x => x.X);
        var top = boxes.Min(static x => x.Y);
        return new DiagramRect(left, top, boxes.Max(static x => x.Right) - left, boxes.Max(static x => x.Bottom) - top);
    }

    public static (PasteResult? Result, DiagramReason? Reason) Paste(DiagramSnapshot snapshot, SchemaIndex index, ClipboardContent content, DiagramPoint offset, IReadOnlyDictionary<string, string>? ids = null, PasteParent parent = default)
    {
        var elements = ReferenceEquals(content.Index.Schema, index.Schema) ? ElementRenames.Rename(content.Elements, index) : DiagramJsonFormat.Convert(content.Elements, content.Index, index);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in elements)
        {
            if (element is not DiagramSharedItem)
            {
                map[element.Id] = ids?.GetValueOrDefault(element.Id) ?? DiagramIds.Create();
            }
        }

        var target = (parent.At is { } point ? ParentAt(snapshot, index, parent.IsHidden, elements.OfType<DiagramBox>().Where(x => (x is not DiagramGroup { Kind: DiagramGroupKind.Overlay }) && !IsCopied(x.ParentId)), point) : parent.Id) ?? parent.OuterId;

        var added = new List<DiagramElement>();
        foreach (var element in elements)
        {
            switch (element)
            {
                case DiagramGroup { Kind: DiagramGroupKind.Overlay } group:
                    added.Add(group with { Id = map[group.Id], MemberIds = [.. group.MemberIds.Select(x => map[x])] });
                    break;
                case DiagramNode { Attachment: not null } attached when !IsCopied(attached.ParentId):
                    added.Add(attached with { Id = map[attached.Id], ParentId = ParentOf(attached), Bounds = attached.Bounds.Offset(offset), Attachment = null });
                    break;
                case DiagramBox box:
                    added.Add(box with { Id = map[box.Id], ParentId = ParentOf(box), Bounds = box.Bounds.Offset(offset) });
                    break;
                case DiagramLink link:
                    added.Add(link with
                    {
                        Id = map[link.Id],
                        Source = link.Source with { ElementId = map[link.Source.ElementId] },
                        Target = link.Target with { ElementId = map[link.Target.ElementId] },
                        Route = link.IsManual ? [.. link.OwnRoute.Select(x => new DiagramPoint(x.X + offset.X, x.Y + offset.Y))] : [],
                        RouteState = link.IsManual ? DiagramRouteState.Manual : DiagramRouteState.Provisional,
                        RouteError = null,
                        HandRoute = default,
                        OpenRoute = null
                    });
                    break;
                case DiagramSharedItem item when !snapshot.Contains(item.Id):
                    added.Add(item);
                    break;
            }
        }

        if ((parent.OuterId is { } outerId) && (snapshot.Find(outerId) is DiagramGroup { Locked: true }) && added.Exists(x => x is DiagramBox { ParentId: { } id } && String.Equals(id, outerId, StringComparison.Ordinal)))
        {
            return (null, Reason(DiagramReasonKind.Nesting));
        }

        DiagramSnapshot trial;
        try
        {
            var editor = new SnapshotEditor(snapshot, index) { SkipRoutes = true };
            foreach (var element in added)
            {
                editor.Add(element);
            }

            editor.Complete();
            trial = editor.Build(snapshot.Version);
        }
        catch (DiagramException)
        {
            return (null, Reason(DiagramReasonKind.Nesting));
        }

        foreach (var type in added.OfType<DiagramBox>().Select(index.FindBoxType).OfType<DiagramBoxType>().DistinctBy(static x => x.Name, StringComparer.Ordinal))
        {
            if ((type.MaxCount is { } max) && (trial.Groups.Cast<DiagramBox>().Concat(trial.Nodes).Count(x => ReferenceEquals(index.FindBoxType(x), type)) > max))
            {
                return (null, Reason(DiagramReasonKind.Count));
            }
        }

        foreach (var box in added.OfType<DiagramBox>())
        {
            if ((box is not DiagramGroup { Kind: DiagramGroupKind.Overlay }) && (DiagramRules.CheckNesting(trial, index, box.Id, box.Type, box.ParentId) is { } reason))
            {
                return (null, reason);
            }
        }

        foreach (var parentId in added.OfType<DiagramBox>().Select(static x => x.ParentId).Distinct(StringComparer.Ordinal))
        {
            if (DiagramRules.CheckRoom(trial, index, parentId, 0) is { } full)
            {
                return (null, full);
            }
        }

        return (new PasteResult([.. added], map.ToImmutableDictionary(StringComparer.Ordinal), [.. content.Roots.Select(x => map[x])]), null);

        bool IsCopied(string? id) => (id is not null) && map.ContainsKey(id);

        string? ParentOf(DiagramBox box)
        {
            if ((box.ParentId is { } parentId) && map.TryGetValue(parentId, out var copied))
            {
                return copied;
            }

            if (parent.Replaces)
            {
                return target;
            }

            return (box.ParentId is { } original) && (parent.IsHidden?.Invoke(original) != true) &&
                (snapshot.Find(original) is DiagramGroup { Kind: DiagramGroupKind.Tree, Locked: false }) &&
                (DiagramRules.CheckNesting(snapshot, index, null, box.Type, original) is null)
                    ? original
                    : parent.OuterId;
        }
    }

    private static string? ParentAt(DiagramSnapshot snapshot, SchemaIndex index, Func<string, bool>? isHidden, IEnumerable<DiagramBox> roots, DiagramPoint point)
    {
        DiagramBox[] placed = [.. roots];
        var hidden = isHidden ?? snapshot.TreesOf(index).IsHidden;
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);
        return snapshot.Groups
            .Select(static (group, order) => (Group: group, Order: order))
            .Where(x => (x.Group.Kind == DiagramGroupKind.Tree) && !x.Group.Locked && !index.IsFolded(x.Group) && !hidden(x.Group.Id) &&
                (point.X >= x.Group.Bounds.X) && (point.X <= x.Group.Bounds.Right) && (point.Y >= x.Group.Bounds.Y) && (point.Y <= x.Group.Bounds.Bottom))
            .OrderByDescending(x => Depth(snapshot, x.Group, depths))
            .ThenByDescending(static x => x.Order)
            .Select(static x => x.Group.Id)
            .FirstOrDefault(id => placed.All(box => DiagramRules.CheckNesting(snapshot, index, null, box.Type, id) is null));
    }

    private static int Depth(DiagramSnapshot snapshot, DiagramBox box, Dictionary<string, int> depths)
    {
        var chain = new List<string>();
        var depth = -1;
        for (var current = box; current is not null; current = (current.ParentId is { } parent) ? snapshot.Find(parent) as DiagramBox : null)
        {
            if (depths.TryGetValue(current.Id, out var known))
            {
                depth = known;
                break;
            }

            chain.Add(current.Id);
        }

        for (var i = chain.Count - 1; i >= 0; i--)
        {
            depth++;
            depths[chain[i]] = depth;
        }

        return depth;
    }

    private static DiagramReason Reason(DiagramReasonKind kind) => new(kind);
}
