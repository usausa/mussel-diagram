namespace MusselDiagram.Internal;

internal sealed record TypeChange(DiagramBox Box, IReadOnlyList<DiagramLink> Links);

internal static class TypeChanges
{
    public static bool CanChange(DiagramBox box, SchemaIndex index) =>
        (box is DiagramNode or DiagramGroup { Kind: DiagramGroupKind.Tree }) && ElementPermissions.Allows(box, index, DiagramPermissions.Delete) && (index.FindBoxType(box) is not { Undeletable: true });

    public static bool HasOthers(DiagramBox box, SchemaIndex index)
    {
        var former = index.FindBoxType(box);
        return box is DiagramNode
            ? index.Schema.NodeTypes.Any(x => x.InPalette && !ReferenceEquals(x, former))
            : index.Schema.GroupTypes.Any(x => x.InPalette && (x.Kind == DiagramGroupKind.Tree) && !ReferenceEquals(x, former));
    }

    public static IEnumerable<DiagramBoxType> Candidates(DiagramSnapshot snapshot, SchemaIndex index, DiagramBox box) =>
        TypeSearch.PaletteTypes(snapshot, index).Where(x => Find(snapshot, index, box, x).Change is not null);

    public static (TypeChange? Change, DiagramReason? Reason) Find(DiagramSnapshot snapshot, SchemaIndex index, DiagramBox box, DiagramBoxType type)
    {
        var former = index.FindBoxType(box);
        if (ReferenceEquals(former, type) || (type is DiagramNodeType) != (box is DiagramNode) || ((type as DiagramGroupType)?.Kind != (box as DiagramGroup)?.Kind))
        {
            return (null, new DiagramReason(DiagramReasonKind.Permission));
        }

        if ((type.MaxCount is { } max) && (snapshot.Groups.Cast<DiagramBox>().Concat(snapshot.Nodes).Count(x => ReferenceEquals(index.FindBoxType(x), type)) >= max))
        {
            return (null, new DiagramReason(DiagramReasonKind.Count));
        }

        var changed = Retyped(snapshot, box, former, type);
        if (!SnapshotEditor.IsInside(changed.Bounds))
        {
            return (null, new DiagramReason(DiagramReasonKind.Nesting));
        }

        var retyped = Try(snapshot, index, changed, []);
        if (CheckPlace(snapshot, retyped, index, changed) is { } misplaced)
        {
            return (null, misplaced);
        }

        var links = snapshot.GetLinks(box.Id);
        var loose = links.Where(x => CheckLink(snapshot, retyped, index, x, x.Source, x.Target, y => !IsSame(y, x)) is not null).ToList();
        var moved = new List<DiagramLink>(loose.Count);
        var trial = retyped;
        while (loose.Count > 0)
        {
            var link = loose[0];
            DiagramReason? refused = null;
            var ends = EndsOf(index, box, changed, link.Source).SelectMany(x => EndsOf(index, box, changed, link.Target).Select(y => (Source: x, Target: y)));
            var found = false;
            foreach (var (source, target) in ends)
            {
                var reason = CheckLink(snapshot, trial, index, link, source, target, x => !loose.Exists(y => IsSame(x, y)));
                if (reason is null)
                {
                    moved.Add(link with { Source = source, Target = target });
                    found = true;
                    break;
                }

                refused ??= reason;
            }

            if (!found)
            {
                return (null, refused ?? new DiagramReason(DiagramReasonKind.NoConnectionPoint));
            }

            loose.RemoveAt(0);
            if (loose.Count > 0)
            {
                trial = Try(snapshot, index, changed, moved);
            }
        }

        return (new TypeChange(changed, moved), null);
    }

    private static bool IsSame(DiagramLink x, DiagramLink y) => String.Equals(x.Id, y.Id, StringComparison.Ordinal);

    private static DiagramBox Retyped(DiagramSnapshot snapshot, DiagramBox box, DiagramBoxType? former, DiagramBoxType type)
    {
        var data = box.Data;
        if (former?.DataType?.Type != type.DataType?.Type)
        {
            data = type.CreateContent is { } create ? create(new DiagramCreateContext { Snapshot = snapshot, Type = type }).Data : type.DefaultData;
        }

        var bounds = box.Bounds;
        if (box is DiagramNode)
        {
            var center = bounds.Center;
            bounds = new DiagramRect(center.X - (type.Size.Width / 2), center.Y - (type.Size.Height / 2), type.Size.Width, type.Size.Height);
        }
        else if (type.MinSize is { } least)
        {
            bounds = bounds with { Width = Math.Max(bounds.Width, least.Width), Height = Math.Max(bounds.Height, least.Height) };
        }

        return box with { Type = type.Name, Bounds = bounds, Icon = null, Data = data };
    }

    private static DiagramSnapshot Try(DiagramSnapshot snapshot, SchemaIndex index, DiagramBox changed, IReadOnlyList<DiagramLink> links)
    {
        var editor = new SnapshotEditor(snapshot, index) { SkipRoutes = true };
        editor.Retype(changed, links);
        return editor.Build(snapshot.Version);
    }

    private static DiagramReason? CheckPlace(DiagramSnapshot snapshot, DiagramSnapshot trial, SchemaIndex index, DiagramBox changed)
    {
        var former = (DiagramBox)snapshot.Find(changed.Id)!;
        var reason = Unless(DiagramRules.CheckNesting(trial, index, changed.Id, changed.Type, changed.ParentId), () => DiagramRules.CheckNesting(snapshot, index, former.Id, former.Type, former.ParentId));
        if ((reason is null) && (changed is DiagramNode { Attachment: not null }))
        {
            reason = Unless(DiagramRules.CheckAttachment(trial, index, changed.Type, changed.ParentId), () => DiagramRules.CheckAttachment(snapshot, index, former.Type, former.ParentId));
        }

        if ((reason is null) && (changed is DiagramGroup))
        {
            reason = snapshot.TryGetChildren(changed.Id, out var children)
                ? children.Select(x => Unless(DiagramRules.CheckNesting(trial, index, x.Id, x.Type, changed.Id), () => DiagramRules.CheckNesting(snapshot, index, x.Id, x.Type, changed.Id))).FirstOrDefault(static x => x is not null) ??
                    Unless(DiagramRules.CheckRoom(trial, index, changed.Id, 0), () => DiagramRules.CheckRoom(snapshot, index, changed.Id, 0))
                : null;
        }

        return reason ?? (snapshot.Groups.Any(x => (x.Kind == DiagramGroupKind.Overlay) && x.MemberIds.Contains(changed.Id) && (index.FindBoxType(x) is DiagramGroupType { AllowedMembers: { } members }) && !members.Contains(changed.Type) && members.Contains(former.Type))
            ? new DiagramReason(DiagramReasonKind.Nesting)
            : null);
    }

    private static DiagramReason? CheckLink(DiagramSnapshot snapshot, DiagramSnapshot trial, SchemaIndex index, DiagramLink link, DiagramLinkEnd source, DiagramLinkEnd target, Func<DiagramLink, bool> counts)
    {
        var reason = DiagramRules.CheckConnection(trial, index, source, target, link.Type, counts, link.Id, false);
        return reason is { Kind: DiagramReasonKind.NoConnectionPoint }
            ? reason
            : Unless(reason, () => DiagramRules.CheckConnection(snapshot, index, link.Source, link.Target, link.Type, x => !IsSame(x, link), link.Id, false));
    }

    private static DiagramReason? Unless(DiagramReason? reason, Func<DiagramReason?> former) =>
        (reason is not null) && (former()?.Kind == reason.Kind) ? null : reason;

    private static IEnumerable<DiagramLinkEnd> EndsOf(SchemaIndex index, DiagramBox box, DiagramBox changed, DiagramLinkEnd end)
    {
        if (!String.Equals(end.ElementId, box.Id, StringComparison.Ordinal))
        {
            return [end];
        }

        var from = index.EndOf(box, end.PortId).Reference;
        return DiagramRules.EndsOf(index, changed)
            .OrderBy(x => String.Equals(x.PortId, end.PortId, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => Distance(from, index.EndOf(changed, x.PortId).Reference));
    }

    private static double Distance(DiagramPoint from, DiagramPoint to) => ((from.X - to.X) * (from.X - to.X)) + ((from.Y - to.Y) * (from.Y - to.Y));
}
