namespace MusselDiagram;

using System.Collections.Immutable;

using Microsoft.AspNetCore.Components;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private DiagramClipboard? watchedClipboard;

    private ClipboardContent? pastedContent;

    private int pastes;

    private IReadOnlyList<string> recentTypes = [];

    private IReadOnlyList<string>? recentTypesParameter;

    private SchemaIndex? recentIndex;

    [Parameter]
    public bool DropEnabled { get; set; } = true;

    [Parameter]
    public bool TextEditEnabled { get; set; } = true;

    [Parameter]
    public bool TooltipEnabled { get; set; } = true;

    [Parameter]
    public Func<string, string>? SearchNormalizer { get; set; }

    [Parameter]
    public IReadOnlyList<string>? RecentTypes { get; set; }

    [Parameter]
    public EventCallback<IReadOnlyList<string>> RecentTypesChanged { get; set; }

    [Parameter]
    public int RecentTypeCount { get; set; } = 5;

    [Parameter]
    public DiagramClipboard? Clipboard { get; set; }

    [Parameter]
    public EventCallback<DiagramDroppingEventArgs> Dropping { get; set; }

    [Parameter]
    public EventCallback<DiagramDroppedEventArgs> Dropped { get; set; }

    [Parameter]
    public EventCallback<DiagramDeletingEventArgs> Deleting { get; set; }

    [Parameter]
    public EventCallback<DiagramDeletedEventArgs> Deleted { get; set; }

    [Parameter]
    public EventCallback<DiagramPastingEventArgs> Pasting { get; set; }

    [Parameter]
    public EventCallback<DiagramPastedEventArgs> Pasted { get; set; }

    [Parameter]
    public EventCallback<DiagramTextCommittingEventArgs> TextCommitting { get; set; }

    [Parameter]
    public EventCallback<DiagramTextCommittedEventArgs> TextCommitted { get; set; }

    [Parameter]
    public EventCallback<DiagramElementPointerEventArgs> ElementClicked { get; set; }

    [Parameter]
    public EventCallback<DiagramElementPointerEventArgs> ElementDoubleClicked { get; set; }

    [Parameter]
    public EventCallback<DiagramPointerEventArgs> BackgroundClicked { get; set; }

    [Parameter]
    public EventCallback<DiagramPointerEventArgs> BackgroundDoubleClicked { get; set; }

    internal event EventHandler? RecentUpdated;

    internal IReadOnlyList<string> Recent { get; private set; } = [];

    private DiagramClipboard CurrentClipboard { get => Clipboard ?? field; } = new();

    public Task<bool> PlaceAsync(IEnumerable<DiagramElement> elements, DiagramPoint? at = null) =>
        (Internal.Clipboard.FromElements(elements, Diagram.Index) is { } content) && Editable ? AddCopyAtAsync(content, at ?? Center) : Task.FromResult(false);

    internal async Task<ScriptCommitResult> CommitDropAsync(string type, DiagramRect bounds, string? parentId, string? value, string? splitLinkId, long startVersion, int rejectionsSeen, DiagramAttachment? attachment = null)
    {
        var element = NewBox(type, bounds, parentId, value);
        if ((attachment is not null) && (element is DiagramNode node))
        {
            element = node with { Attachment = attachment };
        }

        Splice? split = null;
        return await CommitAsync(
            DiagramOperation.Drop,
            rejectionsSeen,
            startVersion,
            () =>
            {
                var reason = CheckDrop(element) ?? (attachment is null ? null : DiagramRules.CheckAttachment(Snapshot, Diagram.Index, type, parentId)) ??
                    ((element is DiagramNode) && (attachment is null) ? CheckSplit(splitLinkId, startVersion) : null);
                split = (reason is null) && (element is DiagramNode) && (attachment is null) ? SpliceOf(element.Id, splitLinkId, editor => editor.Add(element)) : null;
                return reason;
            },
            async () =>
            {
                var args = new DiagramDroppingEventArgs(element!.Id, type, bounds, parentId, value, split?.Link.Id);
                await Dropping.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor =>
            {
                editor.Add(element!);
                ApplySplice(editor, split);
            }),
            async snapshot =>
            {
                await UseTypeAsync(type).ConfigureAwait(true);
                await Dropped.InvokeAsync(new DiagramDroppedEventArgs(element!.Id, type, bounds, parentId, value, split?.Link.Id, snapshot)).ConfigureAwait(true);
            },
            element?.Id).ConfigureAwait(true);
    }

    private void RefreshRecentTypes()
    {
        var index = Diagram.Index;
        var replaced = !ReferenceEquals(RecentTypes, recentTypesParameter);
        if (replaced || !ReferenceEquals(index, recentIndex))
        {
            var names = replaced ? RecentTypes ?? [] : recentTypes;
            recentTypesParameter = RecentTypes;
            recentIndex = index;
            recentTypes = [.. names.Where(static x => !String.IsNullOrEmpty(x)).Select(index.BoxTypeNameOf).Distinct(StringComparer.Ordinal)];
        }

        var count = RecentTypeCount;
        var recent = recentTypes.Count <= count ? recentTypes : [.. recentTypes.Take(count)];
        if (!recent.SequenceEqual(Recent, StringComparer.Ordinal))
        {
            Recent = recent;
            RecentUpdated?.Invoke(this, EventArgs.Empty);
        }
    }

    private Task UseTypeAsync(string type)
    {
        var count = RecentTypeCount;
        if ((count <= 0) || ((Recent.Count > 0) && String.Equals(Recent[0], type, StringComparison.Ordinal)))
        {
            return Task.CompletedTask;
        }

        recentTypes = [type, .. recentTypes.Where(x => !String.Equals(x, type, StringComparison.Ordinal)).Take(count - 1)];
        RefreshRecentTypes();
        return NotifyAsync(RecentTypesChanged, recentTypes);
    }

    internal Task<ScriptCommitResult> CommitTextAsync(string elementId, string slot, string text, long startVersion, int rejectionsSeen, DiagramSize? size = null)
    {
        var newText = text.Length == 0 ? null : text;
        string? oldText = null;
        return CommitAsync(
            DiagramOperation.TextEdit,
            rejectionsSeen,
            startVersion,
            () =>
            {
                var reason = CheckText(elementId, slot, startVersion);
                oldText = reason is null ? TextOf(Snapshot.Find(elementId)!, slot) : null;
                return reason;
            },
            async () =>
            {
                if (String.Equals(oldText, newText, StringComparison.Ordinal))
                {
                    return null;
                }

                var args = new DiagramTextCommittingEventArgs(elementId, slot, oldText, newText);
                await TextCommitting.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () =>
            {
                if (!String.Equals(oldText, newText, StringComparison.Ordinal) && (Snapshot.Find(elementId) is { } element))
                {
                    Diagram.Write(null, DiagramChangeOrigin.User, editor =>
                    {
                        editor.Replace(element switch
                        {
                            DiagramBox box => WithText(box, slot, newText),
                            DiagramLink link => WithText(link, slot, newText),
                            _ => element
                        });
                        if (!editor.FitLabel(elementId, slot, size ?? default) && (size is { } fit))
                        {
                            editor.Fit(elementId, fit);
                        }
                    });
                }
            },
            snapshot => String.Equals(oldText, newText, StringComparison.Ordinal)
                ? Task.CompletedTask
                : TextCommitted.InvokeAsync(new DiagramTextCommittedEventArgs(elementId, slot, oldText, newText, snapshot)));
    }

    internal Task FitAsync(IReadOnlyList<string> ids, IReadOnlyList<string?> slots, IReadOnlyList<double> widths, IReadOnlyList<double> heights)
    {
        var count = Math.Min(Math.Min(ids.Count, slots.Count), Math.Min(widths.Count, heights.Count));
        var sizes = new List<MeasuredSize>(count);
        for (var i = 0; i < count; i++)
        {
            var size = new MeasuredSize(ids[i], slots[i], new DiagramSize(widths[i], heights[i]));
            if (Double.IsFinite(widths[i]) && Double.IsFinite(heights[i]) && (widths[i] > 0) && (heights[i] > 0) && corrections.Add(size, Snapshot))
            {
                sizes.Add(size);
            }
        }

        if (sizes.Count > 0)
        {
            Diagram.Fit(sizes);
        }

        return Task.CompletedTask;
    }

    internal async Task OnClickedAsync(string? id, DiagramPoint position, bool shift, bool ctrl, bool alt, bool meta, bool twice) =>
        await ((id, twice) switch
        {
            (null, false) => BackgroundClicked.InvokeAsync(new DiagramPointerEventArgs(position, shift, ctrl, alt, meta)),
            (null, true) => BackgroundDoubleClicked.InvokeAsync(new DiagramPointerEventArgs(position, shift, ctrl, alt, meta)),
            (_, false) => ElementClicked.InvokeAsync(new DiagramElementPointerEventArgs(id, position, shift, ctrl, alt, meta)),
            _ => ElementDoubleClicked.InvokeAsync(new DiagramElementPointerEventArgs(id, position, shift, ctrl, alt, meta))
        }).ConfigureAwait(true);

    internal IReadOnlyList<string> SearchTypes(string query)
    {
        var index = Diagram.Index;
        var types = TypeSearch.InPaletteOrder([.. index.Schema.NodeTypes, .. index.Schema.GroupTypes], index).Select(static x => new PaletteEntry(x, null)).ToList();
        return [.. TypeSearch.Search(types, query, index, SearchNormalizer).Select(static x => x.Type!.Name)];
    }

    private string? TextOf(DiagramElement element, string slot) => element switch
    {
        DiagramBox box => String.Equals(LabelLayout.SlotsOf(box, Diagram.Index.FindBoxType(box))[0].Name, slot, StringComparison.Ordinal) ? box.Label : box.Texts.GetValueOrDefault(slot),
        DiagramLink link => String.Equals(LinkLabels.SlotsOf(Diagram.Index.FindLinkType(link.Type))[0].Name, slot, StringComparison.Ordinal) ? link.Label : link.Texts.GetValueOrDefault(slot),
        _ => null
    };

    private DiagramLink WithText(DiagramLink link, string slot, string? text)
    {
        if (String.Equals(LinkLabels.SlotsOf(Diagram.Index.FindLinkType(link.Type))[0].Name, slot, StringComparison.Ordinal))
        {
            return link with { Label = text };
        }

        return link with { Texts = text is null ? link.Texts.Remove(slot) : link.Texts.SetItem(slot, text) };
    }

    private DiagramBox WithText(DiagramBox box, string slot, string? text)
    {
        var slots = LabelLayout.SlotsOf(box, Diagram.Index.FindBoxType(box));
        if (String.Equals(slots[0].Name, slot, StringComparison.Ordinal))
        {
            return box with { Label = text };
        }

        return box with { Texts = text is null ? box.Texts.Remove(slot) : box.Texts.SetItem(slot, text) };
    }

    private DiagramReason? CheckText(string elementId, string slot, long startVersion)
    {
        if (ReadOnly || !TextEditEnabled)
        {
            return Reason(DiagramReasonKind.Permission);
        }

        if (Snapshot.Find(elementId) is DiagramLink link)
        {
            return CheckLinkText(link, slot, startVersion);
        }

        if (Snapshot.Find(elementId) is not DiagramBox box)
        {
            return Reason(DiagramReasonKind.Changed);
        }

        var type = Diagram.Index.FindBoxType(box);
        var slots = LabelLayout.SlotsOf(box, type);
        var position = -1;
        for (var i = 0; i < slots.Length; i++)
        {
            if (String.Equals(slots[i].Name, slot, StringComparison.Ordinal))
            {
                position = i;
                break;
            }
        }

        if (position < 0)
        {
            return Reason(DiagramReasonKind.Changed);
        }

        if (!slots[position].Editable || ((ScriptTables.PermissionsOf(box, Diagram.Index) & DiagramPermissions.EditText) == 0))
        {
            return Reason(DiagramReasonKind.Permission);
        }

        return stamps.TextChanged(elementId, position == 0 ? null : slot, startVersion) ? Reason(DiagramReasonKind.Changed) : null;
    }

    private DiagramReason? CheckLinkText(DiagramLink link, string slot, long startVersion)
    {
        var slots = Diagram.Index.FindLinkType(link.Type)?.Slots ?? [];
        var position = -1;
        for (var i = 0; i < slots.Length; i++)
        {
            if (String.Equals(slots[i].Name, slot, StringComparison.Ordinal))
            {
                position = i;
                break;
            }
        }

        if (position < 0)
        {
            return Reason(slots.IsEmpty ? DiagramReasonKind.Permission : DiagramReasonKind.Changed);
        }

        if (!slots[position].Editable || ((ScriptTables.PermissionsOf(link, Diagram.Index) & DiagramPermissions.EditText) == 0))
        {
            return Reason(DiagramReasonKind.Permission);
        }

        return stamps.TextChanged(link.Id, position == 0 ? null : slot, startVersion) ? Reason(DiagramReasonKind.Changed) : null;
    }

    private DiagramReason? CheckDrop(DiagramBox? element)
    {
        if (ReadOnly || !DropEnabled || (element is null))
        {
            return Reason(DiagramReasonKind.Permission);
        }

        var current = Snapshot;
        var index = Diagram.Index;
        var type = index.FindBoxType(element)!;
        if ((new DiagramSize(element.Bounds.Width, element.Bounds.Height) != type.Size) &&
            (!ResizeEnabled || !ScriptTables.CanResize(element, index) || !SizeLimits.Allows(current, index, element, element.Bounds with { Width = type.Size.Width, Height = type.Size.Height }, element.Bounds)))
        {
            return Reason(DiagramReasonKind.Permission);
        }

        if ((type.MaxCount is { } max) && (current.Groups.Cast<DiagramBox>().Concat(current.Nodes).Count(x => ReferenceEquals(index.FindBoxType(x), type)) >= max))
        {
            return Reason(DiagramReasonKind.Count);
        }

        if (!CanBeParent(element.ParentId))
        {
            return Reason(DiagramReasonKind.Nesting);
        }

        return DiagramRules.CheckNesting(current, index, null, element.Type, element.ParentId) ??
            DiagramRules.CheckRoom(current, index, element.ParentId, 1) ??
            (SnapshotEditor.IsInside(element.Bounds) ? null : Reason(DiagramReasonKind.Nesting));
    }

    private DiagramReason? CheckSplit(string? splitLinkId, long startVersion) =>
        (splitLinkId is not null) && ((Snapshot.Find(splitLinkId) is not DiagramLink) || stamps.EndsChanged(splitLinkId, startVersion)) ? Reason(DiagramReasonKind.Changed) : null;

    private Splice? SpliceOf(string nodeId, string? splitLinkId, Action<SnapshotEditor> change)
    {
        if ((splitLinkId is null) || (Snapshot.Find(splitLinkId) is not DiagramLink link) ||
            String.Equals(link.Source.ElementId, nodeId, StringComparison.Ordinal) || String.Equals(link.Target.ElementId, nodeId, StringComparison.Ordinal))
        {
            return null;
        }

        var index = Diagram.Index;
        DiagramSnapshot trial;
        try
        {
            var editor = new SnapshotEditor(Snapshot, index) { SkipRoutes = true };
            change(editor);
            editor.Complete();
            trial = editor.Build(Snapshot.Version);
        }
        catch (DiagramException)
        {
            return null;
        }

        if (trial.Find(nodeId) is not DiagramNode node)
        {
            return null;
        }

        var candidates = DiagramRules.EndsOf(index, node);

        bool Others(DiagramLink x) => !String.Equals(x.Id, link.Id, StringComparison.Ordinal);
        var incoming = candidates.Where(x => DiagramRules.CheckConnection(trial, index, link.Source, x, link.Type, Others, link.Id, true) is null).Select(static x => (DiagramLinkEnd?)x).FirstOrDefault();
        var outgoing = candidates.Where(x => DiagramRules.CheckConnection(trial, index, x, link.Target, link.Type, Others, null, true) is null).Select(static x => (DiagramLinkEnd?)x).FirstOrDefault();
        return (incoming is { } into) && (outgoing is { } outOf) ? new Splice(link, into, outOf, DiagramIds.Create(), ShiftsOf(trial, node, link)) : null;
    }

    private List<(string Id, DiagramPoint Offset)> ShiftsOf(DiagramSnapshot trial, DiagramNode node, DiagramLink link) =>
        InsertShiftEnabled && MoveEnabled ? InsertShift.Find(trial, Diagram.Index, node, link, Math.Max(FiniteOr(QuickAddSpacing, DefaultQuickAddSpacing), 0), SnapToGrid ? Diagram.Schema.GridSize : 0) : [];

    private void ApplySplice(SnapshotEditor editor, Splice? splice)
    {
        if (splice is not null)
        {
            editor.Split(splice.Link.Id, splice.In, NewLink(splice.NewLinkId, splice.Out, splice.Link.Target, splice.Link.Type));
            editor.MoveEach(splice.Shifts);
        }
    }

    private void WatchClipboard(DiagramClipboard? clipboard)
    {
        if (ReferenceEquals(watchedClipboard, clipboard))
        {
            return;
        }

        if (watchedClipboard is not null)
        {
            watchedClipboard.Changed -= OnClipboardChanged;
        }

        watchedClipboard = clipboard;
        if (clipboard is not null)
        {
            clipboard.Changed += OnClipboardChanged;
        }
    }

    private void OnClipboardChanged(object? sender, EventArgs e) => _ = InvokeAsync(RefreshCommandsAsync);

    private async Task CutAsync(DiagramCommandContext context)
    {
        var diagram = Diagram;
        await CopyAsync(context).ConfigureAwait(true);
        if (Editable && !IsDisposed && ReferenceEquals(diagram, Diagram))
        {
            await DeleteAsync(context.SelectedIds, true, false).ConfigureAwait(true);
        }
    }

    private Task DeleteAsync(IEnumerable<string> selection, bool isCut, bool reconnect)
    {
        var index = Diagram.Index;
        string[] selected = [.. selection];
        var ids = Deletion.Deletable(Snapshot, index, selected, !reconnect);
        if (ids.Count == 0)
        {
            return Task.CompletedTask;
        }

        ImmutableArray<string> removed = [];
        ImmutableArray<DiagramLink> added = [];
        return RunCommandAsync(
            DiagramOperation.Delete,
            () =>
            {
                ids = Deletion.Deletable(Snapshot, index, selected, !reconnect);
                if (ids.Count == 0)
                {
                    return Reason(DiagramReasonKind.Changed);
                }

                removed = Deletion.Removed(Snapshot, index, ids);
                if (index.Schema.Rules.CanDelete?.Invoke(new DiagramDeletionContext { Snapshot = Snapshot, ElementIds = removed }) is { Allowed: false } result)
                {
                    return new DiagramReason(DiagramReasonKind.App, result.Reason);
                }

                added = reconnect ? Reconnection.Links(Snapshot, index, ids, removed) : [];
                return null;
            },
            async () =>
            {
                var args = new DiagramDeletingEventArgs(removed, isCut);
                await Deleting.InvokeAsync(args).ConfigureAwait(true);
                return Canceled(args.Cancel, args.Reason);
            },
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor =>
            {
                editor.Delete(ids);
                foreach (var link in added)
                {
                    editor.Add(link);
                }
            }),
            snapshot => Deleted.InvokeAsync(new DiagramDeletedEventArgs(removed, isCut, snapshot)));
    }

    private static double Snap(double value, double grid) => grid > 0 ? Math.Floor((value / grid) + 0.5) * grid : value;

    private Task DuplicateAsync(DiagramCommandContext context)
    {
        if (Internal.Clipboard.Copy(Snapshot, Diagram.Index, context.SelectedIds) is not { } content)
        {
            return Task.CompletedTask;
        }

        var step = Diagram.Schema.GridSize * 2;
        return AddCopyAsync(content, new DiagramPoint(step, step), true, default);
    }

    private Task<bool> AddCopyAtAsync(ClipboardContent content, DiagramPoint point)
    {
        var center = Internal.Clipboard.Bounds(content).Center;
        var grid = Diagram.Schema.GridSize;
        return AddCopyAsync(content, new DiagramPoint(Snap(point.X - center.X, grid), Snap(point.Y - center.Y, grid)), false, PasteParent.Under(point));
    }

    private async Task<bool> AddCopyAsync(ClipboardContent content, DiagramPoint offset, bool isDuplicate, PasteParent parent)
    {
        PasteResult? pasted = null;
        var accepted = await RunCommandAsync(
            DiagramOperation.Paste,
            () =>
            {
                var (result, reason) = Internal.Clipboard.Paste(Snapshot, Diagram.Index, content, offset, pasted?.IdMap, parent);
                pasted = result;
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
        if (accepted)
        {
            await SelectResultAsync(pasted!.Selection).ConfigureAwait(true);
        }

        return accepted;
    }

    private sealed record Splice(DiagramLink Link, DiagramLinkEnd In, DiagramLinkEnd Out, string NewLinkId, List<(string Id, DiagramPoint Offset)> Shifts);
}
