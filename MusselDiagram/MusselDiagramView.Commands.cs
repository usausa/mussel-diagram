namespace MusselDiagram;

using System.Text.Json;

using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private string? sentCommands;

    private string? sentPalette;

    private IReadOnlyList<string> sentRecentTypes = [];

    private DiagramCommandRegistry? commands;

    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, bool Horizontal, bool Vertical) keyMoves;

    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, int Count) arrangeable;

    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, DiagramPoint Center, bool[] Ahead, bool Parent, bool Child, bool Previous, bool Next) keySelection;

    public DiagramCommandRegistry Commands => commands ??= CreateCommands();

    private bool Editable => !ReadOnly;

    public async Task ZoomToSelectionAsync()
    {
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        if (IsDisposed)
        {
            return;
        }

        await RunViewAsync("fitSelection", FitMargin).ConfigureAwait(true);
    }

    public async Task CenterOnAsync(string id)
    {
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        if (IsDisposed)
        {
            return;
        }

        await RunViewAsync("centerOn", id).ConfigureAwait(true);
    }

    public Task OpenTypePickerAsync(DiagramPoint? position = null) =>
        position is { } point ? RunViewAsync("quickAdd", point.X, point.Y) : RunViewAsync("quickAdd");

    public Task FocusAsync() => RunViewAsync("focus");

    internal async Task ExecuteFromScriptAsync(string name, long version, IEnumerable<string>? selection, DiagramPoint? pointer = null)
    {
        if (selection is not null)
        {
            scriptSelection = [.. selection];
        }

        if (version < stamps.Floor)
        {
            await RunCommandAsync(DiagramOperation.Command, static () => Reason(DiagramReasonKind.Changed), null, static () => { }, null).ConfigureAwait(true);
            return;
        }

        object? argument = (pointer is { } point) && String.Equals(name, DiagramCommands.Paste, StringComparison.Ordinal) ? point : null;
        if (scriptSelection is null)
        {
            await Commands.ExecuteAsync(name, argument).ConfigureAwait(true);
        }
        else
        {
            string[] applied = [.. scriptSelection.Where(IsSelectable)];
            await SetSelectionAsync(applied).ConfigureAwait(true);
            await Commands.ExecuteForSelectionAsync(name, [.. applied.Where(IsSelectable)], argument).ConfigureAwait(true);
        }

        await RefreshCommandsAsync().ConfigureAwait(true);
    }

    private DiagramCommandRegistry CreateCommands()
    {
        commands = new DiagramCommandRegistry((selection, argument) => new DiagramCommandContext(this, selection ?? SelectedIds, argument));
        commands.Changed += (_, _) => selectionBar?.Refresh();
        Register(DiagramCommands.Undo, ["Ctrl+Z"], _ => Editable && Diagram.CanUndo, _ => RestoreAsync(true));
        Register(DiagramCommands.Redo, ["Ctrl+Y", "Ctrl+Shift+Z"], _ => Editable && Diagram.CanRedo, _ => RestoreAsync(false));
        Register(DiagramCommands.Delete, ["Delete", "Backspace"], c => Editable && Deletion.Any(Snapshot, Diagram.Index, c.SelectedIds, true), c => DeleteAsync(c.SelectedIds, false, false));
        Register(DiagramCommands.DeleteAndReconnect, ["Ctrl+Delete"], c => Editable && ConnectEnabled && Deletion.Any(Snapshot, Diagram.Index, c.SelectedIds, false), c => DeleteAsync(c.SelectedIds, false, true));
        Register(DiagramCommands.Cut, ["Ctrl+X"], c => Editable && Internal.Clipboard.CanCopy(Snapshot, c.SelectedIds) && Deletion.Any(Snapshot, Diagram.Index, c.SelectedIds, true), CutAsync);
        Register(DiagramCommands.Copy, ["Ctrl+C"], c => Internal.Clipboard.CanCopy(Snapshot, c.SelectedIds), CopyAsync);
        Register(DiagramCommands.CopyImage, [], _ => OsClipboardEnabled && ((Snapshot.Nodes.Length > 0) || (Snapshot.Groups.Length > 0)), CopyImageAsync);
        Register(DiagramCommands.Paste, ["Ctrl+V"], _ => Editable && (OsClipboardEnabled || (CurrentClipboard.Content is not null)), c => PasteAsync(false, c.Argument as DiagramPoint?));
        Register(DiagramCommands.PasteInPlace, ["Ctrl+Shift+V"], _ => Editable && (CurrentClipboard.Content is not null), _ => PasteAsync(true, null));
        Register(DiagramCommands.Duplicate, ["Ctrl+D"], c => Editable && Internal.Clipboard.CanCopy(Snapshot, c.SelectedIds), DuplicateAsync);
        Register(DiagramCommands.SelectAll, ["Ctrl+A"], _ => SelectionEnabled, _ => RunViewAsync("selectAll"), true);
        Register(DiagramCommands.ClearSelection, ["Ctrl+Shift+A"], c => c.SelectedIds.Count > 0, _ => ClearSelectionAsync(), true);
        Register(DiagramCommands.EditText, ["F2", "Enter"], c => Editable && TextEditEnabled && (FirstEditableSlot(c.SelectedIds) is not null), EditTextAsync);
        Register(DiagramCommands.QuickAdd, ["Ctrl+Enter"], c => Editable && DropEnabled && (c.SelectedIds.Count == 0), c => OpenTypePickerAsync(c.Argument as DiagramPoint?));
        Register(DiagramCommands.Group, ["Ctrl+G"], c => Editable && Grouping.CanGroup(Snapshot, Diagram.Index, c.SelectedIds, c.Argument as string), c => GroupAsync(() => Grouping.Group(Snapshot, Diagram.Index, c.SelectedIds, c.Argument as string)));
        Register(DiagramCommands.Ungroup, ["Ctrl+Shift+U"], c => Editable && Grouping.CanUngroup(Snapshot, Diagram.Index, c.SelectedIds), c => GroupAsync(() => Grouping.Ungroup(Snapshot, Diagram.Index, c.SelectedIds)));
        Register(DiagramCommands.CreateOverlayGroup, [], c => Editable && Grouping.CanCreateOverlay(Snapshot, Diagram.Index, c.SelectedIds, c.Argument as string), c => GroupAsync(() => Grouping.CreateOverlay(Snapshot, Diagram.Index, c.SelectedIds, c.Argument as string)));
        Register(DiagramCommands.AddMembers, [], c => Editable && Grouping.CanAddMembers(Snapshot, c.SelectedIds), c => GroupAsync(() => Grouping.AddMembers(Snapshot, Diagram.Index, c.SelectedIds)));
        Register(DiagramCommands.RemoveMembers, [], c => Editable && Grouping.CanRemoveMembers(Snapshot, c.SelectedIds), c => GroupAsync(() => Grouping.RemoveMembers(Snapshot, Diagram.Index, c.SelectedIds)));
        Register(DiagramCommands.BringToFront, ["Ctrl+Shift+F"], c => CanReorder(c.SelectedIds), c => ReorderAsync(c.SelectedIds, OrderMove.Front));
        Register(DiagramCommands.SendToBack, ["Ctrl+Shift+B"], c => CanReorder(c.SelectedIds), c => ReorderAsync(c.SelectedIds, OrderMove.Back));
        Register(DiagramCommands.BringForward, ["Ctrl+Alt+Shift+F"], c => CanReorder(c.SelectedIds), c => ReorderAsync(c.SelectedIds, OrderMove.Forward));
        Register(DiagramCommands.SendBackward, ["Ctrl+Alt+Shift+B"], c => CanReorder(c.SelectedIds), c => ReorderAsync(c.SelectedIds, OrderMove.Backward));
        RegisterAlign(DiagramCommands.AlignLeft, AlignEdge.Left);
        RegisterAlign(DiagramCommands.AlignCenter, AlignEdge.Center);
        RegisterAlign(DiagramCommands.AlignRight, AlignEdge.Right);
        RegisterAlign(DiagramCommands.AlignTop, AlignEdge.Top);
        RegisterAlign(DiagramCommands.AlignMiddle, AlignEdge.Middle);
        RegisterAlign(DiagramCommands.AlignBottom, AlignEdge.Bottom);
        Register(DiagramCommands.DistributeHorizontally, [], c => CanArrange(c.SelectedIds, 3), c => ArrangeAsync(() => Arrangement.Distribute(Snapshot, Diagram.Index, c.SelectedIds, true)));
        Register(DiagramCommands.DistributeVertically, [], c => CanArrange(c.SelectedIds, 3), c => ArrangeAsync(() => Arrangement.Distribute(Snapshot, Diagram.Index, c.SelectedIds, false)));
        commands.Register(new DiagramCommand
        {
            Name = DiagramCommands.ToggleLock,
            DefaultName = CommandName,
            Keys = ["Ctrl+L"],
            CanExecute = c => (subscribed is not null) && Editable && (Lockable(c.SelectedIds).Count > 0),
            GetIsChecked = c => (Lockable(c.SelectedIds) is { Count: > 0 } items) && items.All(IsLocked),
            Execute = c => ToggleLockAsync(c.SelectedIds)
        });
        Register(DiagramCommands.ResetLabels, [], c => Editable && MoveEnabled && (MovedLabels(c.SelectedIds).Count > 0), c => ResetLabelsAsync(c.SelectedIds));
        Register(DiagramCommands.ResetRoutes, [], c => Editable && MoveEnabled && (ManualLinks(c.SelectedIds).Count > 0), c => ResetRoutesAsync(c.SelectedIds));
        Register(DiagramCommands.ZoomIn, ["Ctrl+Plus"], _ => ZoomEnabled, _ => RunViewAsync("zoomStep", 1), true);
        Register(DiagramCommands.ZoomOut, ["Ctrl+Minus"], _ => ZoomEnabled, _ => RunViewAsync("zoomStep", -1), true);
        Register(DiagramCommands.ResetZoom, ["Ctrl+0"], _ => ZoomEnabled, _ => RunViewAsync("resetZoom"), true);
        Register(DiagramCommands.ZoomToFit, ["Ctrl+Shift+H"], _ => true, _ => ZoomToFitAsync(), true);
        Register(DiagramCommands.ZoomToSelection, [], c => c.SelectedIds.Count > 0, _ => ZoomToSelectionAsync(), true);
        Register(DiagramCommands.NextIssue, ["F8"], _ => SelectionEnabled && HasIssues(), _ => ShowIssueAsync(true));
        Register(DiagramCommands.PreviousIssue, ["Shift+F8"], _ => SelectionEnabled && HasIssues(), _ => ShowIssueAsync(false));
        RegisterMoves(DiagramCommands.MoveLeft, DiagramCommands.MoveLeftLarge, DiagramCommands.MoveLeftByPixel, "ArrowLeft", true);
        RegisterMoves(DiagramCommands.MoveRight, DiagramCommands.MoveRightLarge, DiagramCommands.MoveRightByPixel, "ArrowRight", true);
        RegisterMoves(DiagramCommands.MoveUp, DiagramCommands.MoveUpLarge, DiagramCommands.MoveUpByPixel, "ArrowUp", false);
        RegisterMoves(DiagramCommands.MoveDown, DiagramCommands.MoveDownLarge, DiagramCommands.MoveDownByPixel, "ArrowDown", false);
        RegisterSelect(DiagramCommands.SelectNext, "Tab", static c => c.SelectedIds.Count > 0);
        RegisterSelect(DiagramCommands.SelectPrevious, "Shift+Tab", static c => c.SelectedIds.Count > 0);
        RegisterSelect(DiagramCommands.SelectLeft, "Ctrl+ArrowLeft", c => KeySelectionOf(c.SelectedIds).Ahead[0]);
        RegisterSelect(DiagramCommands.SelectRight, "Ctrl+ArrowRight", c => KeySelectionOf(c.SelectedIds).Ahead[1]);
        RegisterSelect(DiagramCommands.SelectUp, "Ctrl+ArrowUp", c => KeySelectionOf(c.SelectedIds).Ahead[2]);
        RegisterSelect(DiagramCommands.SelectDown, "Ctrl+ArrowDown", c => KeySelectionOf(c.SelectedIds).Ahead[3]);
        RegisterSelect(DiagramCommands.SelectParent, "Ctrl+Shift+ArrowUp", c => KeySelectionOf(c.SelectedIds).Parent);
        RegisterSelect(DiagramCommands.SelectFirstChild, "Ctrl+Shift+ArrowDown", c => KeySelectionOf(c.SelectedIds).Child);
        RegisterSelect(DiagramCommands.SelectPreviousSibling, "Ctrl+Shift+ArrowLeft", c => KeySelectionOf(c.SelectedIds).Previous);
        RegisterSelect(DiagramCommands.SelectNextSibling, "Ctrl+Shift+ArrowRight", c => KeySelectionOf(c.SelectedIds).Next);
        RegisterSelections();
        RegisterTrees();
        commands.Edited += (_, _) => OnCommandsEdited();
        commands.Refresh();
        return commands;
    }

    private void Register(string name, string[] keys, Func<DiagramCommandContext, bool> canExecute, Func<DiagramCommandContext, Task> execute, bool local = false) =>
        commands!.Register(new DiagramCommand { Name = name, DefaultName = CommandName, Keys = keys, CanExecute = c => (subscribed is not null) && canExecute(c), Execute = execute, Local = local, Builtin = true });

    private string CommandName(string name) => Options.Command(name);

    private void RegisterAlign(string name, AlignEdge edge) =>
        Register(name, [], c => CanArrange(c.SelectedIds, 2), c => ArrangeAsync(() => Arrangement.Align(Snapshot, Diagram.Index, c.SelectedIds, edge)));

    private void RegisterMoves(string name, string large, string byPixel, string key, bool horizontal)
    {
        Register(name, [key], c => CanKeyMove(c.SelectedIds, horizontal), _ => KeyMoveAsync(name), true);
        Register(large, ["Shift+" + key], c => CanKeyMove(c.SelectedIds, horizontal), _ => KeyMoveAsync(large), true);
        Register(byPixel, ["Alt+" + key], c => CanKeyMove(c.SelectedIds, horizontal), _ => KeyMoveAsync(byPixel), true);
    }

    private bool CanKeyMove(IReadOnlyList<string> selection, bool horizontal)
    {
        if (!Editable || !MoveEnabled)
        {
            return false;
        }

        if (!ReferenceEquals(keyMoves.Snapshot, Snapshot) || !ReferenceEquals(keyMoves.Index, Diagram.Index) || !ReferenceEquals(keyMoves.Selection, selection))
        {
            var (across, upright) = KeyMoves.Directions(Snapshot, Diagram.Index, selection);
            keyMoves = (Snapshot, Diagram.Index, selection, across, upright);
        }

        return horizontal ? keyMoves.Horizontal : keyMoves.Vertical;
    }

    private void RegisterSelect(string name, string key, Func<DiagramCommandContext, bool> canExecute) =>
        Register(name, [key], c => SelectionEnabled && canExecute(c), _ => KeySelectAsync(name), true);

    private (DiagramSnapshot Snapshot, SchemaIndex Index, IReadOnlyList<string> Selection, DiagramPoint Center, bool[] Ahead, bool Parent, bool Child, bool Previous, bool Next) KeySelectionOf(IReadOnlyList<string> selection)
    {
        var center = Center;
        if (!ReferenceEquals(keySelection.Snapshot, Snapshot) || !ReferenceEquals(keySelection.Index, Diagram.Index) || !ReferenceEquals(keySelection.Selection, selection) || ((selection.Count == 0) && !keySelection.Center.Equals(center)))
        {
            var snapshot = Snapshot;
            var index = Diagram.Index;
            bool[] ahead = [.. new[] { DiagramSide.Left, DiagramSide.Right, DiagramSide.Top, DiagramSide.Bottom }.Select(x => KeySelection.HasNeighbor(snapshot, index, selection, center, x))];
            var (previous, next) = KeySelection.Siblings(snapshot, index, selection);
            keySelection = (snapshot, index, selection, center, ahead, KeySelection.CanSelectParent(snapshot, index, selection), KeySelection.CanSelectFirstChild(snapshot, index, selection), previous, next);
        }

        return keySelection;
    }

    private async Task KeySelectAsync(string name)
    {
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        if (IsDisposed)
        {
            return;
        }

        await RunViewAsync("selectCommand", name).ConfigureAwait(true);
    }

    private async Task KeyMoveAsync(string name)
    {
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        if (IsDisposed)
        {
            return;
        }

        await RunViewAsync("keyCommand", name).ConfigureAwait(true);
    }

    private bool CanArrange(IReadOnlyList<string> selection, int minimum) =>
        Editable && MoveEnabled && (ArrangeableCount(selection) >= minimum);

    private int ArrangeableCount(IReadOnlyList<string> selection)
    {
        if (!ReferenceEquals(arrangeable.Snapshot, Snapshot) || !ReferenceEquals(arrangeable.Index, Diagram.Index) || !ReferenceEquals(arrangeable.Selection, selection))
        {
            arrangeable = (Snapshot, Diagram.Index, selection, Arrangement.Arrangeable(Snapshot, Diagram.Index, selection));
        }

        return arrangeable.Count;
    }

    private bool CanReorder(IEnumerable<string> selection) =>
        Editable && selection.Any(x => Snapshot.Find(x) is DiagramBox { Locked: false } or DiagramLink { Locked: false });

    private List<DiagramElement> Lockable(IEnumerable<string> selection) =>
        [.. selection.Select(Snapshot.Find).Where(static x => x is DiagramBox or DiagramLink).Cast<DiagramElement>()];

    private static bool IsLocked(DiagramElement element) => element is DiagramBox { Locked: true } or DiagramLink { Locked: true };

    private string? FirstEditableSlot(IReadOnlyList<string> selection)
    {
        if ((selection.Count == 1) && (Snapshot.Find(selection[0]) is DiagramLink link))
        {
            return (ScriptTables.PermissionsOf(link, Diagram.Index) & DiagramPermissions.EditText) == 0
                ? null
                : Diagram.Index.FindLinkType(link.Type)?.Slots.FirstOrDefault(static x => x.Editable)?.Name;
        }

        if ((selection.Count != 1) || (Snapshot.Find(selection[0]) is not DiagramBox box) ||
            ((ScriptTables.PermissionsOf(box, Diagram.Index) & DiagramPermissions.EditText) == 0))
        {
            return null;
        }

        return LabelLayout.ShownSlotsOf(box, Diagram.Index.FindBoxType(box)).FirstOrDefault(static x => x.Editable)?.Name;
    }

    private async Task EditTextAsync(DiagramCommandContext context)
    {
        var id = context.SelectedIds[0];
        var slot = FirstEditableSlot(context.SelectedIds);
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        if (IsDisposed)
        {
            return;
        }

        await RunViewAsync("editText", id, slot).ConfigureAwait(true);
    }

    private async Task SyncCommandsAsync(IJSObjectReference current)
    {
        if (subscribed is null)
        {
            return;
        }

        Commands.Refresh();
        var map = JsonSerializer.Serialize(
            Commands.All.Where(static x => (x.Keys.Count > 0) || String.Equals(x.Name, DiagramCommands.EditText, StringComparison.Ordinal)).Select(x => new ScriptCommand { Name = x.Name, Keys = [.. x.Keys], Enabled = x.IsEnabled, Local = x.RunsLocally, AppCanExecute = x.HasAppCanExecute, Builtin = x.Local && (x.Replacement is null), UsesPasteEvent = UsesClipboard(x) && (x.Name is DiagramCommands.Paste), WritesClipboard = UsesClipboard(x) && (x.Name is DiagramCommands.Copy or DiagramCommands.Cut) }).ToList(),
            ScriptJsonContext.Default.ListScriptCommand);
        try
        {
            if (!String.Equals(map, sentCommands, StringComparison.Ordinal))
            {
                sentCommands = map;
                await current.InvokeVoidAsync("setCommands", JsonElement.Parse(map)).ConfigureAwait(true);
                if (IsDisposed)
                {
                    return;
                }
            }

            var palette = Diagram.Index.Schema.Rules.InPalette is null
                ? null
                : JsonSerializer.Serialize(TypeSearch.PaletteTypes(Snapshot, Diagram.Index).Select(static x => x.Name).ToList(), ScriptJsonContext.Default.IReadOnlyListString);
            if (!String.Equals(palette, sentPalette, StringComparison.Ordinal))
            {
                sentPalette = palette;
                await current.InvokeVoidAsync("setPaletteTypes", palette is null ? null : JsonElement.Parse(palette)).ConfigureAwait(true);
                if (IsDisposed)
                {
                    return;
                }
            }

            if (!ReferenceEquals(Recent, sentRecentTypes))
            {
                sentRecentTypes = Recent;
                await current.InvokeVoidAsync("setRecentTypes", ScriptJson.ToElement(sentRecentTypes)).ConfigureAwait(true);
            }
        }
        catch (JSDisconnectedException)
        {
        }
    }

    private bool UsesClipboard(DiagramCommand command) => OsClipboardEnabled && command.Builtin && (command.Replacement is null);

    private async Task RefreshCommandsAsync()
    {
        if (controller is null)
        {
            Commands.Refresh();
            return;
        }

        await SyncCommandsAsync(controller).ConfigureAwait(true);
    }

    private void OnCommandsEdited()
    {
        if (!IsDisposed)
        {
            _ = InvokeAsync(RefreshCommandsAsync);
        }
    }

    private async Task RestoreAsync(bool undo)
    {
        IReadOnlyCollection<string>? targets = null;
        await RunCommandAsync(DiagramOperation.Command, static () => null, null, () => targets = undo ? Diagram.UndoStep() : Diagram.RedoStep(), null).ConfigureAwait(true);
        if (targets is not null)
        {
            await SelectResultAsync(targets).ConfigureAwait(true);
        }
    }

    private async Task<bool> RunCommandAsync(DiagramOperation operation, Func<DiagramReason?> check, Func<Task<DiagramReason?>>? before, Action write, Func<DiagramSnapshot, Task>? after)
    {
        var diagram = Diagram;
        var turn = await EnterGateAsync().ConfigureAwait(true);
        turn?.Begin();
        DiagramReason localized;
        try
        {
            if (IsDisposed)
            {
                return false;
            }

            var reason = Check();
            if ((reason is null) && (before is not null))
            {
                var snapshot = Snapshot;
                reason = await HandleAsync(turn, before).ConfigureAwait(true);
                if ((reason is null) && (!ReferenceEquals(diagram, Diagram) || !ReferenceEquals(snapshot, Snapshot)))
                {
                    reason = Check();
                }
            }

            if (reason is null)
            {
                write();
                if (after is not null)
                {
                    await HandleAsync(turn, () => after(Snapshot)).ConfigureAwait(true);
                }

                return true;
            }

            localized = Options.Localize(reason);
            await HandleAsync(turn, () => CommitRejected.InvokeAsync(new DiagramCommitRejectedEventArgs(operation, localized))).ConfigureAwait(true);
        }
        finally
        {
            turn?.End();
        }

        await RunViewAsync("showReason", localized.Message ?? string.Empty).ConfigureAwait(true);
        return false;

        DiagramReason? Check() => ReferenceEquals(diagram, Diagram) ? check() : Reason(DiagramReasonKind.Changed);
    }

    private async Task GroupAsync(Func<GroupingResult> create)
    {
        var result = GroupingResult.None;
        var accepted = await RunCommandAsync(
            DiagramOperation.Command,
            () =>
            {
                result = create();
                return result.Reason;
            },
            null,
            () =>
            {
                if (result.Edit is { } change)
                {
                    Diagram.Write(null, DiagramChangeOrigin.User, change);
                }
            },
            null).ConfigureAwait(true);
        if (accepted && (result.Edit is not null))
        {
            await SelectResultAsync(result.Selection).ConfigureAwait(true);
        }
    }

    private Task<bool> ReorderAsync(IEnumerable<string> selection, OrderMove move)
    {
        string[] ids = [];
        return RunCommandAsync(
            DiagramOperation.Command,
            () =>
            {
                ids = [.. selection.Where(x => Snapshot.Find(x) is DiagramBox { Locked: false } or DiagramLink { Locked: false })];
                return null;
            },
            null,
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor => editor.Reorder(ids, move)),
            null);
    }

    private bool StaysInRange(IEnumerable<(string Id, DiagramPoint Offset)> moves)
    {
        try
        {
            var editor = new SnapshotEditor(Snapshot, Diagram.Index) { SkipRoutes = true };
            editor.MoveEach(moves);
            editor.Complete();
            return true;
        }
        catch (DiagramException)
        {
            return false;
        }
    }

    private Task<bool> ArrangeAsync(Func<List<(string Id, DiagramPoint Offset)>> arrange)
    {
        List<(string Id, DiagramPoint Offset)> moves = [];
        return RunCommandAsync(
            DiagramOperation.Command,
            () =>
            {
                moves = arrange();
                return StaysInRange(moves) ? null : Reason(DiagramReasonKind.Nesting);
            },
            null,
            () =>
            {
                if (moves.Count == 0)
                {
                    return;
                }

                Diagram.Write(null, DiagramChangeOrigin.User, editor => editor.MoveEach(moves));
            },
            null);
    }

    private List<DiagramLink> MovedLabels(IEnumerable<string> selection) => LinksOf(selection, static link => !link.LabelPositions.IsEmpty);

    private List<DiagramLink> ManualLinks(IEnumerable<string> selection) => LinksOf(selection, static link => link.IsManual);

    private List<DiagramLink> LinksOf(IEnumerable<string> selection, Func<DiagramLink, bool> isTarget) =>
        [.. selection.Select(Snapshot.Find).OfType<DiagramLink>().Where(link => isTarget(link) && ((ScriptTables.PermissionsOf(link, Diagram.Index) & DiagramPermissions.Move) != 0))];

    private Task<bool> ResetLabelsAsync(IEnumerable<string> selection) => ReplaceLinksAsync(() => MovedLabels(selection), static link => link with { LabelPositions = [] });

    private Task<bool> ResetRoutesAsync(IEnumerable<string> selection) => ReplaceLinksAsync(() => ManualLinks(selection), static link => link with { Route = [], RouteState = default });

    private Task<bool> ReplaceLinksAsync(Func<List<DiagramLink>> find, Func<DiagramLink, DiagramLink> change)
    {
        List<DiagramLink> links = [];
        return RunCommandAsync(
            DiagramOperation.Command,
            () =>
            {
                links = find();
                return null;
            },
            null,
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor =>
            {
                foreach (var link in links)
                {
                    editor.Replace(change(link));
                }
            }),
            null);
    }

    private Task<bool> ToggleLockAsync(IEnumerable<string> selection)
    {
        List<DiagramElement> items = [];
        var locking = false;
        return RunCommandAsync(
            DiagramOperation.Command,
            () =>
            {
                items = Lockable(selection);
                locking = !items.All(IsLocked);
                return null;
            },
            null,
            () => Diagram.Write(null, DiagramChangeOrigin.User, editor =>
            {
                foreach (var item in items)
                {
                    editor.Replace(item switch
                    {
                        DiagramBox box => box with { Locked = locking },
                        DiagramLink link => link with { Locked = locking },
                        _ => item
                    });
                }
            }),
            null);
    }
}
