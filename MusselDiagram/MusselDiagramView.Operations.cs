namespace MusselDiagram;

using System.Collections.Immutable;

using Microsoft.AspNetCore.Components;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private const double DefaultGridMajorLineWidth = 1;
    private const double DefaultSnapTolerance = 8;
    private const double DefaultConnectionRadius = 20;
    private const double DefaultLinkHitWidth = 10;
    private const double DefaultQuickAddSpacing = 80;

    [Parameter]
    public bool BoxSelectionEnabled { get; set; } = true;

    [Parameter]
    public bool ResizeEnabled { get; set; } = true;

    [Parameter]
    public bool ConnectEnabled { get; set; } = true;

    [Parameter]
    public string? LinkType { get; set; }

    [Parameter]
    public bool GridVisible { get; set; }

    [Parameter]
    public DiagramGridStyle GridStyle { get; set; }

    [Parameter]
    public int GridMajorInterval { get; set; } = 4;

    [Parameter]
    public double GridMajorLineWidth { get; set; } = DefaultGridMajorLineWidth;

    [Parameter]
    public bool SnapToGrid { get; set; } = true;

    [Parameter]
    public bool SnapToElements { get; set; } = true;

    [Parameter]
    public double SnapTolerance { get; set; } = DefaultSnapTolerance;

    [Parameter]
    public double ConnectionRadius { get; set; } = DefaultConnectionRadius;

    [Parameter]
    public double LinkHitWidth { get; set; } = DefaultLinkHitWidth;

    [Parameter]
    public double QuickAddSpacing { get; set; } = DefaultQuickAddSpacing;

    [Parameter]
    public EventCallback<DiagramResizingEventArgs> Resizing { get; set; }

    [Parameter]
    public EventCallback<DiagramResizedEventArgs> Resized { get; set; }

    [Parameter]
    public EventCallback<DiagramConnectingEventArgs> Connecting { get; set; }

    [Parameter]
    public EventCallback<DiagramConnectedEventArgs> Connected { get; set; }

    [Parameter]
    public EventCallback<DiagramReconnectingEventArgs> Reconnecting { get; set; }

    [Parameter]
    public EventCallback<DiagramReconnectedEventArgs> Reconnected { get; set; }

    internal Task<ScriptCommitResult> CommitMoveAsync(string[] ids, DiagramPoint offset, bool reparent, string? parentId, string? splitLinkId, long startVersion, int rejectionsSeen, IReadOnlyList<string>? selection = null, DiagramAttachment? attachment = null, string? targetId = null)
    {
        Splice? split = null;
        DiagramNode? placed = null;
        List<string>? movers = null;
        return CommitAsync(
            DiagramOperation.Move,
            rejectionsSeen,
            startVersion,
            selection,
            () =>
            {
                var reason = CheckMove(ids, offset, startVersion) ?? (reparent ? CheckParent(ids, parentId) : null) ??
                    (StayRules.Allows(Snapshot, Diagram.Index, ids, offset) ? null : Reason(DiagramReasonKind.Nesting)) ??
                    (StayRules.AllowsAxis(Snapshot, Diagram.Index, ids, offset) ? null : Reason(DiagramReasonKind.Permission));
                movers = (reason is null) && (targetId is not null) ? TreeEdits.Movers(Snapshot, Diagram.Index, ids, targetId) : null;
                if ((reason is null) && (targetId is not null))
                {
                    reason = (movers is null) || (attachment is not null) || (splitLinkId is not null) ? Reason(DiagramReasonKind.Changed) : TreeEdits.CheckReparent(Snapshot, Diagram.Index, movers, targetId);
                }

                var node = ids.Length == 1 ? Snapshot.Find(ids[0]) as DiagramNode : null;
                if ((reason is null) && (attachment is not null))
                {
                    reason = node is null ? Reason(DiagramReasonKind.Changed) : DiagramRules.CheckAttachment(Snapshot, Diagram.Index, node.Type, reparent ? parentId : node.ParentId);
                }

                placed = (reason is null) && (node is not null) && ((attachment is not null) || (node.Attachment is not null))
                    ? node with { ParentId = reparent ? parentId : node.ParentId, Attachment = attachment, Bounds = attachment is null ? node.Bounds.Offset(offset) : node.Bounds }
                    : null;
                var splits = (reason is null) && (splitLinkId is not null) && (placed is null);
                if (splits)
                {
                    reason = (ids.Length == 1) && (Snapshot.GetLinks(ids[0]).Length == 0) ? CheckSplit(splitLinkId, startVersion) : Reason(DiagramReasonKind.Changed);
                }

                split = splits && (reason is null) ? SpliceOf(ids[0], splitLinkId, Move) : null;
                return reason;
            },
            async () =>
            {
                var args = new DiagramMovingEventArgs(ids, offset, reparent, reparent ? parentId : null, targetId);
                await Moving.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () =>
            {
                var before = Snapshot;
                Diagram.Write(null, DiagramChangeOrigin.User, editor =>
                {
                    if (placed is not null)
                    {
                        editor.Replace(placed);
                        return;
                    }

                    Move(editor);
                    if (movers is not null)
                    {
                        TreeEdits.Reparent(editor, before, Diagram.Index, movers, targetId!);
                    }

                    ApplySplice(editor, split);
                });
            },
            snapshot => Moved.InvokeAsync(new DiagramMovedEventArgs(ids, offset, reparent, reparent ? parentId : null, targetId, snapshot)));

        void Move(SnapshotEditor editor)
        {
            editor.Move(ids, offset);
            if (reparent)
            {
                editor.SetParent(ids, parentId);
            }
        }
    }

    internal Task<ScriptCommitResult> CommitDuplicateAsync(string[] ids, DiagramPoint offset, bool reparent, string? parentId, long startVersion, int rejectionsSeen, IReadOnlyList<string>? selection = null) =>
        CommitCopyAsync(
            rejectionsSeen,
            startVersion,
            selection,
            true,
            idMap =>
            {
                if ((CheckDuplicate(ids, startVersion) ?? (reparent ? CheckParent(ids, parentId) : null)) is { } reason)
                {
                    return (null, reason);
                }

                return Internal.Clipboard.Copy(Snapshot, Diagram.Index, ids) is { } content
                    ? Internal.Clipboard.Paste(Snapshot, Diagram.Index, content, offset, idMap, reparent ? PasteParent.To(parentId) : default)
                    : (null, Reason(DiagramReasonKind.Changed));
            });

    private async Task<ScriptCommitResult> CommitCopyAsync(int rejectionsSeen, long startVersion, IReadOnlyList<string>? selection, bool isDuplicate, Func<IReadOnlyDictionary<string, string>?, (PasteResult? Result, DiagramReason? Reason)> paste)
    {
        PasteResult? pasted = null;
        var result = await CommitAsync(
            DiagramOperation.Paste,
            rejectionsSeen,
            startVersion,
            selection,
            () =>
            {
                (pasted, var reason) = paste(pasted?.IdMap);
                return reason;
            },
            async () =>
            {
                var args = new DiagramPastingEventArgs(pasted!.Elements, pasted.IdMap, isDuplicate);
                await Pasting.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor =>
            {
                foreach (var element in pasted!.Elements)
                {
                    editor.Add(element);
                }
            }),
            snapshot => Pasted.InvokeAsync(new DiagramPastedEventArgs(pasted!.Elements, pasted.IdMap, isDuplicate, snapshot))).ConfigureAwait(true);
        if (result.Accepted)
        {
            await SelectAsync(pasted!.Selection).ConfigureAwait(true);
        }

        return result;
    }

    internal Task<ScriptCommitResult> CommitResizeAsync(string id, DiagramThickness edges, long startVersion, int rejectionsSeen, IReadOnlyList<string>? selection = null)
    {
        var bounds = default(DiagramRect);
        return CommitAsync(
            DiagramOperation.Resize,
            rejectionsSeen,
            startVersion,
            selection,
            () =>
            {
                bounds = Snapshot.Find(id) is DiagramBox { Bounds: var current }
                    ? new DiagramRect(current.X + edges.Left, current.Y + edges.Top, current.Width - edges.Left + edges.Right, current.Height - edges.Top + edges.Bottom)
                    : default;
                return CheckResize(id, bounds, startVersion);
            },
            async () =>
            {
                var args = new DiagramResizingEventArgs(id, bounds);
                await Resizing.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () => Diagram.Resize(id, bounds, null, DiagramChangeOrigin.User),
            snapshot => Resized.InvokeAsync(new DiagramResizedEventArgs(id, bounds, snapshot)));
    }

    internal Task<ScriptCommitResult> CommitConnectAsync(DiagramLinkEnd source, DiagramLinkEnd target, string linkType, int rejectionsSeen, IReadOnlyList<string>? selection = null)
    {
        var linkId = DiagramIds.Create();
        return CommitAsync(
            DiagramOperation.Connect,
            rejectionsSeen,
            null,
            selection,
            () => CheckConnect(source, target, linkType),
            async () =>
            {
                var args = new DiagramConnectingEventArgs(source, target, linkType, null);
                await Connecting.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor => editor.Add(NewLink(linkId, source, target, linkType))),
            snapshot => Connected.InvokeAsync(new DiagramConnectedEventArgs(linkId, source, target, linkType, null, snapshot)));
    }

    internal Task<ScriptCommitResult> CommitReconnectAsync(string linkId, DiagramLinkEndSide side, DiagramLinkEnd end, long startVersion, int rejectionsSeen, IReadOnlyList<string>? selection = null)
    {
        DiagramLink? link = null;
        return CommitAsync(
            DiagramOperation.Reconnect,
            rejectionsSeen,
            startVersion,
            selection,
            () => CheckReconnect(linkId, side, end, startVersion, out link),
            async () =>
            {
                var args = new DiagramReconnectingEventArgs(linkId, side, end, EndOf(link!, side, end, DiagramLinkEndSide.Source), EndOf(link!, side, end, DiagramLinkEndSide.Target), link!.Type);
                await Reconnecting.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () => Diagram.Reconnect(linkId, side, end, null, DiagramChangeOrigin.User),
            snapshot => Reconnected.InvokeAsync(new DiagramReconnectedEventArgs(linkId, side, end, EndOf(link!, side, end, DiagramLinkEndSide.Source), EndOf(link!, side, end, DiagramLinkEndSide.Target), link!.Type, snapshot)));
    }

    internal Task<ScriptCommitResult> CommitLabelMoveAsync(string linkId, string[] slots, DiagramLinkLabelPosition position, long startVersion, int rejectionsSeen, IReadOnlyList<string>? selection = null) =>
        CommitAsync(
            DiagramOperation.LabelMove,
            rejectionsSeen,
            startVersion,
            selection,
            () => CheckLabelMove(linkId, slots, position, startVersion),
            static () => Task.FromResult<DiagramReason?>(null),
            () =>
            {
                if (Snapshot.Find(linkId) is DiagramLink link)
                {
                    Diagram.Write(null, DiagramChangeOrigin.User, editor => editor.Replace(link with { LabelPositions = link.LabelPositions.SetItems(slots.Select(slot => KeyValuePair.Create(slot, position))) }));
                }
            },
            static _ => Task.CompletedTask);

    internal Task<ScriptCommitResult> CommitRouteAsync(string linkId, ImmutableArray<DiagramPoint> route, long startVersion, int rejectionsSeen, IReadOnlyList<string>? selection = null) =>
        CommitAsync(
            DiagramOperation.RouteEdit,
            rejectionsSeen,
            startVersion,
            selection,
            () => CheckRoute(linkId, route, startVersion),
            static () => Task.FromResult<DiagramReason?>(null),
            () =>
            {
                if (Snapshot.Find(linkId) is DiagramLink link)
                {
                    Diagram.Write(null, DiagramChangeOrigin.User, editor => editor.Replace(link with { Route = route, RouteState = route.IsEmpty ? default : DiagramRouteState.Manual }));
                }
            },
            static _ => Task.CompletedTask);

    internal async Task<ScriptCommitResult> CommitPlaceAsync(string type, DiagramRect bounds, string? parentId, DiagramLinkEnd from, string linkType, int rejectionsSeen, IReadOnlyList<string>? selection = null)
    {
        var element = NewBox(type, bounds, parentId);
        var linkId = DiagramIds.Create();
        DiagramLink? link = null;
        return await CommitAsync(
            DiagramOperation.Connect,
            rejectionsSeen,
            null,
            selection,
            () => CheckPlace(element, from, linkType, linkId, out link),
            async () =>
            {
                var args = new DiagramConnectingEventArgs(link!.Source, link.Target, link.Type, element);
                await Connecting.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor =>
            {
                editor.Add(element!);
                editor.Add(link!);
            }),
            async snapshot =>
            {
                await UseTypeAsync(type).ConfigureAwait(true);
                await Connected.InvokeAsync(new DiagramConnectedEventArgs(linkId, link!.Source, link.Target, link.Type, element, snapshot)).ConfigureAwait(true);
            },
            element?.Id).ConfigureAwait(true);
    }

    private static DiagramLinkEnd EndOf(DiagramLink link, DiagramLinkEndSide side, DiagramLinkEnd end, DiagramLinkEndSide wanted) =>
        side == wanted ? end : wanted == DiagramLinkEndSide.Source ? link.Source : link.Target;

    private static DiagramReason? Canceled(bool cancel, string? reason) =>
        cancel ? new DiagramReason(reason is null ? DiagramReasonKind.Canceled : DiagramReasonKind.App, reason) : null;

    private static DiagramReason Reason(DiagramReasonKind kind) => new(kind);

    private async Task<ScriptCommitResult> CommitAsync(
        DiagramOperation operation,
        int rejectionsSeen,
        long? startVersion,
        IReadOnlyList<string>? selection,
        Func<DiagramReason?> check,
        Func<Task<DiagramReason?>> before,
        Action write,
        Func<DiagramSnapshot, Task> after,
        string? elementId = null)
    {
        if (selection is not null)
        {
            scriptSelection = selection;
        }

        if (scriptSelection is not null)
        {
            await SetSelectionAsync([.. scriptSelection.Where(IsSelectable)]).ConfigureAwait(true);
        }

        var turn = await EnterGateAsync().ConfigureAwait(true);
        turn?.Begin();
        try
        {
            if (IsDisposed)
            {
                throw new OperationCanceledException();
            }

            if (rejectionsSeen < rejections)
            {
                return new ScriptCommitResult(false, Snapshot.Version, null, rejections);
            }

            var reason = Check();
            if (reason is null)
            {
                var snapshot = Snapshot;
                reason = await HandleAsync(turn, before).ConfigureAwait(true);
                if ((reason is null) && !ReferenceEquals(snapshot, Snapshot))
                {
                    reason = Check();
                }
            }

            if (reason is not null)
            {
                rejections++;
                var localized = Options.Localize(reason);
                await HandleAsync(turn, () => CommitRejected.InvokeAsync(new DiagramCommitRejectedEventArgs(operation, localized))).ConfigureAwait(true);
                return new ScriptCommitResult(false, Snapshot.Version, localized.Message, rejections);
            }

            writing = true;
            try
            {
                write();
            }
            finally
            {
                writing = false;
            }

            var result = Snapshot;
            await HandleAsync(turn, () => after(result)).ConfigureAwait(true);
            await RefreshCommandsAsync().ConfigureAwait(true);
            return new ScriptCommitResult(true, result.Version, null, rejections, elementId);
        }
        finally
        {
            turn?.End();
        }

        DiagramReason? Check() => (rejectionsSeen == Int32.MaxValue) && (startVersion < changedVersion) ? Reason(DiagramReasonKind.Changed) : check();
    }

    private DiagramLink NewLink(string id, DiagramLinkEnd source, DiagramLinkEnd target, string linkType) =>
        new() { Id = id, Type = linkType, Source = source, Target = target, Data = Diagram.Index.FindLinkType(linkType)?.DefaultData };

    private DiagramBox? NewBox(string type, DiagramRect bounds, string? parentId, string? value = null)
    {
        var boxType = Diagram.Index.FindBoxType(type);
        if (boxType is not (DiagramNodeType or DiagramGroupType { Kind: DiagramGroupKind.Tree }))
        {
            return null;
        }

        var content = boxType.CreateContent?.Invoke(new DiagramCreateContext { Snapshot = Snapshot, Type = boxType, Value = value });
        var data = content is null ? boxType.DefaultData : content.Data;
        return boxType is DiagramNodeType
            ? new DiagramNode { Type = boxType.Name, Bounds = bounds, ParentId = parentId, Label = content?.Label, Texts = content?.Texts ?? [], Data = data }
            : new DiagramGroup { Type = boxType.Name, Bounds = bounds, ParentId = parentId, Label = content?.Label, Texts = content?.Texts ?? [], Data = data };
    }

    private DiagramReason? CheckMove(IReadOnlyList<string> ids, DiagramPoint offset, long startVersion)
    {
        if (ReadOnly || !MoveEnabled)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        var current = Snapshot;
        foreach (var id in ids)
        {
            if (current.Find(id) is not DiagramBox box)
            {
                return Reason(DiagramReasonKind.Changed);
            }

            if (!ScriptTables.CanMove(box, Diagram.Index))
            {
                return Reason(DiagramReasonKind.Permission);
            }

            if (stamps.BoxChanged(id, startVersion))
            {
                return Reason(DiagramReasonKind.Changed);
            }
        }

        var moving = new SnapshotEditor(current, Diagram.Index).Moving(ids);
        if (moving.Any(x => stamps.BoxChanged(x, startVersion)))
        {
            return Reason(DiagramReasonKind.Changed);
        }

        return moving.All(x => (current.Find(x) is not DiagramBox box) || Fits(box)) ? null : Reason(DiagramReasonKind.Nesting);

        bool Fits(DiagramBox moved) => SnapshotEditor.IsInside(moved.Bounds.Offset(offset));
    }

    private DiagramReason? CheckDuplicate(IEnumerable<string> ids, long startVersion)
    {
        if (ReadOnly || !MoveEnabled)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        var current = Snapshot;
        foreach (var id in ids)
        {
            if (current.Find(id) is not DiagramBox box)
            {
                return Reason(DiagramReasonKind.Changed);
            }

            if (!ScriptTables.CanMove(box, Diagram.Index))
            {
                return Reason(DiagramReasonKind.Permission);
            }

            if (stamps.BoxChanged(id, startVersion) || current.GetDescendants(id).Any(x => stamps.BoxChanged(x.Id, startVersion)))
            {
                return Reason(DiagramReasonKind.Changed);
            }
        }

        return null;
    }

    private DiagramReason? CheckParent(IEnumerable<string> ids, string? parentId)
    {
        var current = Snapshot;
        var index = Diagram.Index;
        if (!CanBeParent(parentId))
        {
            return Reason(DiagramReasonKind.Nesting);
        }

        var lineage = (parentId is null) ? [] : current.GetAncestors(parentId).Select(static x => x.Id).Append(parentId).ToHashSet(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (current.Find(id) is not DiagramBox box)
            {
                return Reason(DiagramReasonKind.Changed);
            }

            if (String.Equals(box.ParentId, parentId, StringComparison.Ordinal))
            {
                continue;
            }

            if ((box is DiagramGroup { Kind: DiagramGroupKind.Overlay }) ||
                (index.FindBoxType(box) is not { StayInParent: false }) ||
                lineage.Contains(id))
            {
                return Reason(DiagramReasonKind.Nesting);
            }

            if (DiagramRules.CheckNesting(current, index, id, box.Type, parentId) is { } reason)
            {
                return reason;
            }
        }

        return null;
    }

    private DiagramReason? CheckResize(string id, DiagramRect bounds, long startVersion)
    {
        if (ReadOnly || !ResizeEnabled)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        if ((Snapshot.Find(id) is not DiagramBox box) || stamps.BoundsChanged(id, startVersion))
        {
            return Reason(DiagramReasonKind.Changed);
        }

        if (!CanTakeSize(box, bounds))
        {
            return Reason(DiagramReasonKind.Permission);
        }

        return SnapshotEditor.IsInside(bounds) ? null : Reason(DiagramReasonKind.Nesting);
    }

    private bool CanTakeSize(DiagramBox box, DiagramRect bounds) =>
        ScriptTables.CanResize(box, Diagram.Index) &&
        ((Diagram.Index.FindBoxType(box)?.MinSize is not { } minimum) || ((bounds.Width >= minimum.Width - 0.001) && (bounds.Height >= minimum.Height - 0.001)));

    private DiagramReason? CheckLabelMove(string linkId, string[] slots, DiagramLinkLabelPosition position, long startVersion)
    {
        if (ReadOnly || !MoveEnabled)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        if ((Snapshot.Find(linkId) is not DiagramLink link) || stamps.LabelPositionsChanged(linkId, startVersion))
        {
            return Reason(DiagramReasonKind.Changed);
        }

        if ((ScriptTables.PermissionsOf(link, Diagram.Index) & DiagramPermissions.Move) == 0)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        var type = Diagram.Index.FindLinkType(link.Type);
        var known = LinkLabels.SlotsOf(type);
        var inRange = (Math.Abs(position.Along) <= SnapshotEditor.Limit) && (Math.Abs(position.Offset.X) <= SnapshotEditor.Limit) && (Math.Abs(position.Offset.Y) <= SnapshotEditor.Limit);
        var placement = known.FirstOrDefault(x => String.Equals(x.Name, slots.FirstOrDefault(), StringComparison.Ordinal))?.Placement;
        if (!inRange || (placement is not { } at) || !slots.All(slot => known.Any(x => String.Equals(x.Name, slot, StringComparison.Ordinal))))
        {
            return Reason(DiagramReasonKind.Changed);
        }

        var line = LinkLabelLayout.Polyline(link.Route, LinkRouting.FormOf(type, link.Look));
        var (point, _) = LinkLabelLayout.PointAlong(line, at, Math.Max(position.Along, 0), Math.Clamp(position.Along, 0, 1));
        var center = new DiagramPoint(point.X + position.Offset.X, point.Y + position.Offset.Y);
        return Snapshot.Nodes.Any(node => !IsHidden(node.Id) && (center.X >= node.Bounds.X) && (center.X <= node.Bounds.Right) && (center.Y >= node.Bounds.Y) && (center.Y <= node.Bounds.Bottom)) ? Reason(DiagramReasonKind.Nesting) : null;
    }

    private DiagramReason? CheckRoute(string linkId, ImmutableArray<DiagramPoint> route, long startVersion)
    {
        if (ReadOnly || !MoveEnabled)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        if ((Snapshot.Find(linkId) is not DiagramLink link) || stamps.EndsChanged(linkId, startVersion) || stamps.ManualRouteChanged(linkId, startVersion))
        {
            return Reason(DiagramReasonKind.Changed);
        }

        if ((ScriptTables.PermissionsOf(link, Diagram.Index) & DiagramPermissions.Move) == 0)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        var isEditable = (LinkRouting.FormOf(Diagram.Index.FindLinkType(link.Type), link.Look) != DiagramLineForm.Curved) && (Snapshot.TreesOf(Diagram.Index).HoldersOf(link) == default) && !IsFolded(link.Source) && !IsFolded(link.Target);
        return isEditable && route.All(SnapshotEditor.IsInRouteRange) ? null : Reason(DiagramReasonKind.Changed);

        bool IsFolded(DiagramLinkEnd end) => (Snapshot.Find(end.ElementId) is DiagramBox box) && Diagram.Index.IsFolded(box);
    }

    private DiagramReason? CheckConnect(DiagramLinkEnd source, DiagramLinkEnd target, string linkType)
    {
        if (ReadOnly || !ConnectEnabled)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        return DiagramRules.CheckConnection(Snapshot, Diagram.Index, source, target, linkType, static _ => true, null, true);
    }

    private bool CanBeParent(string? parentId) =>
        (parentId is null) || ((Snapshot.Find(parentId) is DiagramGroup { Kind: DiagramGroupKind.Tree, Locked: false } parent) && (Diagram.Index.FindBoxType(parent) is not null) && !Diagram.Index.IsFolded(parent) && !IsHidden(parentId));

    private DiagramReason? CheckReconnect(string linkId, DiagramLinkEndSide side, DiagramLinkEnd end, long startVersion, out DiagramLink? current)
    {
        current = null;
        if (ReadOnly || !ConnectEnabled)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        if ((Snapshot.Find(linkId) is not DiagramLink link) || stamps.EndsChanged(linkId, startVersion) || !Snapshot.Contains(end.ElementId))
        {
            return Reason(DiagramReasonKind.Changed);
        }

        if ((ScriptTables.PermissionsOf(link, Diagram.Index) & DiagramPermissions.Connect) == 0)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        current = link;
        var source = EndOf(link, side, end, DiagramLinkEndSide.Source);
        var target = EndOf(link, side, end, DiagramLinkEndSide.Target);
        return DiagramRules.CheckConnection(Snapshot, Diagram.Index, source, target, link.Type, x => !String.Equals(x.Id, linkId, StringComparison.Ordinal), linkId, true);
    }

    private DiagramReason? CheckPlace(DiagramBox? element, DiagramLinkEnd from, string linkType, string linkId, out DiagramLink? link)
    {
        link = null;
        if (ReadOnly || !ConnectEnabled || (element is null))
        {
            return Reason(DiagramReasonKind.Permission);
        }

        var current = Snapshot;
        var index = Diagram.Index;
        if (!current.Contains(from.ElementId))
        {
            return Reason(DiagramReasonKind.Changed);
        }

        var type = index.FindBoxType(element)!;
        if ((type.MaxCount is { } max) && (current.Groups.Cast<DiagramBox>().Concat(current.Nodes).Count(x => ReferenceEquals(index.FindBoxType(x), type)) >= max))
        {
            return Reason(DiagramReasonKind.Count);
        }

        if (!CanBeParent(element.ParentId))
        {
            return Reason(DiagramReasonKind.Nesting);
        }

        if (DiagramRules.CheckNesting(current, index, null, element.Type, element.ParentId) is { } nesting)
        {
            return nesting;
        }

        DiagramSnapshot trial;
        try
        {
            var editor = new SnapshotEditor(current, index) { SkipRoutes = true };
            editor.Add(element);
            editor.Complete();
            trial = editor.Build(current.Version);
        }
        catch (DiagramException)
        {
            return Reason(DiagramReasonKind.Nesting);
        }

        var placed = (DiagramBox)trial.Find(element.Id)!;
        var candidates = index.PortsOf(placed).Select(x => new DiagramLinkEnd(placed.Id, x.Id)).ToList();
        if (type.ConnectsAsWhole || (candidates.Count == 0))
        {
            candidates.Add(new DiagramLinkEnd(placed.Id));
        }

        var reversed = DiagramRules.Resolve(trial, index, from)?.Port?.Definition.Direction == DiagramPortDirection.In;
        DiagramReason? first = null;
        foreach (var candidate in candidates)
        {
            var made = reversed
                ? NewLink(linkId, candidate, from, index.FindPort(placed, candidate.PortId)?.Definition.LinkType ?? linkType)
                : NewLink(linkId, from, candidate, linkType);
            var reason = DiagramRules.CheckConnection(trial, index, made.Source, made.Target, made.Type, static _ => true, null, true);
            if (reason is null)
            {
                link = made;
                return null;
            }

            first ??= reason;
        }

        return first ?? Reason(DiagramReasonKind.NoConnectionPoint);
    }
}
