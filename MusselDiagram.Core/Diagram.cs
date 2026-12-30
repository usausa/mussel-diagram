namespace MusselDiagram;

using System.Collections.Immutable;
using System.Diagnostics;

using MusselDiagram.Internal;

public sealed class Diagram
{
    private readonly ContentSizes contents = new();

    private readonly DiagramHistory history;

    private readonly Dictionary<string, PendingRoute> routes = new(StringComparer.Ordinal);

    private readonly HashSet<string> deferredLinks = new(StringComparer.Ordinal);

    private readonly Dictionary<string, (DiagramLink Original, DiagramLink Routed, DiagramSnapshot Routing)> routedLinks = new(StringComparer.Ordinal);

    private readonly List<(PendingRoute Route, Task<DiagramRouteResult> Answer)> heldRoutes = [];

    private long unpublishedSince;

    private (DiagramSnapshot Source, SchemaIndex Index, SnapshotEditor Editor)? background;

    private static readonly DiagramWriteOptions SkipHistory = new() { History = DiagramHistoryMode.Skip };

    private static readonly DiagramWriteOptions MergeHistory = new() { History = DiagramHistoryMode.Merge };

    private RouteBudget? updateBudget;

    private bool deferredScheduled;

    private DiagramSnapshot saved;

    private int updateDepth;

    private DiagramSnapshot? updateBefore;

    private ChangeSet? updateChanges;

    private DiagramWriteOptions? updateOptions;

    private MusselDiagramOptions? registeredOptions;

    private CancellationTokenSource? arranging;

    private LinkJumps? jumps;

    public Diagram(DiagramSchema schema)
        : this(schema, DiagramSnapshot.Empty)
    {
    }

    public Diagram(DiagramSchema schema, DiagramSnapshot snapshot)
    {
        history = new DiagramHistory(contents);
        Index = SchemaIndex.For(schema);
        Snapshot = snapshot;
        saved = snapshot;
        DeferProvisional();
    }

    public event EventHandler<DiagramChangedEventArgs>? Changed;

    internal event EventHandler? SchemaChanged;

    public DiagramSchema Schema
    {
        get => Index.Schema;
        set
        {
            var source = Index;
            Index = SchemaIndex.For(value);
            jumps = null;
            contents.Clear();
            var changes = Rename(source);
            SchemaChanged?.Invoke(this, EventArgs.Empty);
            if (changes is not null)
            {
                Changed?.Invoke(this, changes);
            }
        }
    }

    public MusselDiagramOptions? Options { get; init; }

    public DiagramSnapshot Snapshot { get; private set; }

    public bool CanUndo => (updateDepth == 0) && history.CanUndo;

    public bool CanRedo => (updateDepth == 0) && history.CanRedo;

    public int UndoLimit
    {
        get => history.Limit;
        set => history.Limit = value;
    }

    public bool IsModified => !SnapshotContent.Same(Snapshot, saved, true);

    internal SchemaIndex Index { get; private set; }

    internal MusselDiagramOptions EffectiveOptions => Options ?? registeredOptions ?? MusselDiagramOptions.Default;

    internal static readonly TimeSpan DefaultRouteLimit = TimeSpan.FromMilliseconds(20);

    internal TimeSpan RouteLimit { get; set; } = DefaultRouteLimit;

    internal TimeSpan BackgroundRouteLimit { get; set; } = TimeSpan.FromMilliseconds(4);

    internal TimeSpan PublishInterval { get; set; } = TimeSpan.FromSeconds(1);

    internal static bool CanDefer => (SynchronizationContext.Current is not null) || OperatingSystem.IsBrowser();

    public DiagramElement? Find(string id) => Snapshot.Find(id);

    public void Add(DiagramElement element, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Add(element));

    public void Connect(DiagramLink link, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Add(link));

    public void Delete(IEnumerable<string> ids, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Delete(ids));

    public void Replace(DiagramElement element, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Replace(element));

    public void Merge(IEnumerable<DiagramElement> elements, DiagramWriteOptions? options = null)
    {
        DiagramElement[] merged = [.. elements];
        using (BeginUpdate(options))
        {
            Write(null, DiagramChangeOrigin.Api, editor => editor.Merge(merged));
        }
    }

    public void Move(IEnumerable<string> ids, DiagramPoint offset, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Move(ids, offset));

    public void Resize(string id, DiagramRect bounds, DiagramWriteOptions? options = null) =>
        Resize(id, bounds, options, DiagramChangeOrigin.Api);

    public void Reconnect(string linkId, DiagramLinkEndSide side, DiagramLinkEnd end, DiagramWriteOptions? options = null) =>
        Reconnect(linkId, side, end, options, DiagramChangeOrigin.Api);

    public void SetParent(IEnumerable<string> ids, string? parentId, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.SetParent(ids, parentId));

    public void SetMembers(string groupId, IEnumerable<string> memberIds, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.SetMembers(groupId, memberIds));

    public void BringToFront(IEnumerable<string> ids, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Reorder(ids, OrderMove.Front));

    public void SendToBack(IEnumerable<string> ids, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Reorder(ids, OrderMove.Back));

    public void BringForward(IEnumerable<string> ids, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Reorder(ids, OrderMove.Forward));

    public void SendBackward(IEnumerable<string> ids, DiagramWriteOptions? options = null) =>
        Write(options, DiagramChangeOrigin.Api, editor => editor.Reorder(ids, OrderMove.Backward));

    public IDisposable BeginUpdate(DiagramWriteOptions? options = null)
    {
        if (updateDepth == 0)
        {
            updateBefore = Snapshot;
            updateChanges = new ChangeSet();
            updateOptions = options;
            updateBudget = NewBudget(RouteLimit);
        }

        updateDepth++;
        return new UpdateScope(this);
    }

    public async Task<DiagramArrangeResult> ArrangeAsync(IDiagramLayout? layout = null, string? groupId = null, DiagramWriteOptions? options = null, CancellationToken cancellationToken = default)
    {
        var plan = LayoutPlan.Create(Snapshot, Index, layout, groupId);
        if (plan.IsEmpty)
        {
            return new DiagramArrangeResult(DiagramArrangeOutcome.Arranged);
        }

        if (arranging is { } previous)
        {
            await previous.CancelAsync().ConfigureAwait(true);
        }

        using var own = new CancellationTokenSource();
        arranging = own;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, own.Token);
        DiagramLayoutResult result;
        try
        {
            result = await plan.Layout.ArrangeAsync(plan.Request, linked.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (own.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return new DiagramArrangeResult(DiagramArrangeOutcome.Superseded);
        }
        finally
        {
            if (ReferenceEquals(arranging, own))
            {
                arranging = null;
            }
        }

        if (own.IsCancellationRequested)
        {
            return new DiagramArrangeResult(DiagramArrangeOutcome.Superseded);
        }

        if (result.Error is { } error)
        {
            return new DiagramArrangeResult(DiagramArrangeOutcome.Failed, error);
        }

        if (!plan.Matches(Snapshot))
        {
            return new DiagramArrangeResult(DiagramArrangeOutcome.Changed);
        }

        var (boxes, paths) = plan.Apply(result);
        try
        {
            Write(options, DiagramChangeOrigin.Api, editor => editor.ApplyLayout(boxes, paths, groupId));
        }
        catch (DiagramException exception)
        {
            return new DiagramArrangeResult(DiagramArrangeOutcome.Failed, exception.Message);
        }

        return new DiagramArrangeResult(DiagramArrangeOutcome.Arranged);
    }

    public void Undo() => UndoStep();

    public void Redo() => RedoStep();

    public void ClearHistory() => history.Clear();

    public ImmutableArray<DiagramIssue> Validate() => DiagramValidator.Validate(Snapshot, Index, EffectiveOptions);

    public void Save(Stream stream) => DiagramJsonFormat.Write(stream, Snapshot, Index);

    public Task SaveAsync(Stream stream, CancellationToken cancellationToken = default) =>
        DiagramJsonFormat.WriteAsync(stream, Snapshot, Index, cancellationToken);

    public string ToJson() => DiagramJsonFormat.ToJson(Snapshot, Index);

    public string ToJson(DiagramSnapshot snapshot) => DiagramJsonFormat.ToJson(snapshot, Index);

    public ImmutableArray<DiagramIssue> Load(Stream stream, DiagramWriteOptions? options = null) =>
        Reset(DiagramJsonFormat.Parse(stream), options);

    public async Task<ImmutableArray<DiagramIssue>> LoadAsync(Stream stream, DiagramWriteOptions? options = null, CancellationToken cancellationToken = default) =>
        Reset(await DiagramJsonFormat.ParseAsync(stream, cancellationToken).ConfigureAwait(true), options);

    public ImmutableArray<DiagramIssue> LoadJson(string json, DiagramWriteOptions? options = null) =>
        Reset(DiagramJsonFormat.Parse(json), options);

    public void MarkSaved() => saved = Snapshot;

    public ImmutableArray<DiagramPort> GetPorts(string id) =>
        Snapshot.Find(id) is DiagramBox box ? LinkRouting.GetPorts(Index.ShownBounds(box), Index.PortsOf(box)) : [];

    public DiagramLinkGeometry? GetLinkGeometry(string id)
    {
        var snapshot = Snapshot;
        if (snapshot.Find(id) is not DiagramLink { Route.Length: >= 2 } link)
        {
            return null;
        }

        var type = Index.FindLinkType(link.Type);
        var (sourceCut, targetCut) = LinkRouting.Cuts(type, link.Look);
        var route = link.Route;
        return new DiagramLinkGeometry
        {
            Points = route,
            SourcePoint = route[0],
            TargetPoint = route[^1],
            SourceAngle = LinkRouting.Angle(route[1], route[0]),
            TargetAngle = LinkRouting.Angle(route[^2], route[^1]),
            Path = JumpPathOf(snapshot, link) ?? LinkRouting.ToPath(route, LinkRouting.FormOf(type, link.Look), sourceCut, targetCut, LinkRouting.RadiusOf(type, link.Look))
        };
    }

    internal string? JumpPathOf(DiagramSnapshot snapshot, DiagramLink link) =>
        (Index.HasJumps || (link.Look?.Jump is not null)) && (LinkRouting.JumpOf(Index.FindLinkType(link.Type), link.Look) != DiagramLineJump.None)
            ? (jumps ??= new LinkJumps(Index)).PathOf(snapshot, link.Id)
            : null;

    internal IReadOnlyCollection<string>? UndoStep() =>
        CanUndo ? Restore(history.Undo(Snapshot, Index), DiagramChangeOrigin.Undo) : null;

    internal IReadOnlyCollection<string>? RedoStep() =>
        CanRedo ? Restore(history.Redo(Snapshot, Index), DiagramChangeOrigin.Redo) : null;

    internal void Resize(string id, DiagramRect bounds, DiagramWriteOptions? options, DiagramChangeOrigin origin) =>
        Write(options, origin, editor => editor.Resize(id, bounds));

    internal void Reconnect(string linkId, DiagramLinkEndSide side, DiagramLinkEnd end, DiagramWriteOptions? options, DiagramChangeOrigin origin) =>
        Write(options, origin, editor => editor.Reconnect(linkId, side, end));

    internal void Fit(IReadOnlyList<MeasuredSize> sizes)
    {
        var reshaped = history.Reshaped();
        Fit([.. sizes.Where(x => reshaped.Contains(x.Id))], MergeHistory);
        Fit([.. sizes.Where(x => !reshaped.Contains(x.Id))], SkipHistory);
    }

    internal void Write(DiagramWriteOptions? options, DiagramChangeOrigin origin, Action<SnapshotEditor> edit, bool fromRouter = false, bool fit = false)
    {
        var before = Snapshot;
        var editor = new SnapshotEditor(before, Index) { Contents = contents, OnlyFits = fit, SwitchPorts = !fit, Budget = updateDepth > 0 ? updateBudget : NewBudget(RouteLimit), WaitForRoutes = !CanDefer };
        edit(editor);
        editor.Complete();
        if (fit)
        {
            editor.Changes.Targets.Clear();
        }

        if (!editor.Changes.HasChanges)
        {
            Track(editor.PendingRoutes);
            Defer(editor.DeferredLinks);
            return;
        }

        if (updateDepth > 0)
        {
            Snapshot = editor.Build(updateBefore!.Version + 1);
            updateChanges!.Merge(editor.Changes);
            Track(editor.PendingRoutes);
            Defer(editor.DeferredLinks);
            return;
        }

        var after = editor.Build(before.Version + 1);
        var changes = ChangeSet.Between(before, after, editor.Changes);
        try
        {
            if (changes.HasChanges)
            {
                Commit(before, after, changes, origin, options, fromRouter, fit);
            }
        }
        finally
        {
            Track(editor.PendingRoutes);
            Defer(editor.DeferredLinks);
        }
    }

    internal void UseRegisteredOptions(MusselDiagramOptions? registered) => registeredOptions ??= registered;

    private DiagramChangedEventArgs? Rename(SchemaIndex source)
    {
        if (Index.Schema.Renames.IsEmpty)
        {
            return null;
        }

        var renames = new ElementRenames(source, Index);
        saved = renames.Rename(saved, saved.Version);
        history.Rename(renames);
        var before = updateBefore ?? Snapshot;
        var changes = new ChangeSet();
        var after = renames.Rename(before, before.Version + 1, changes);
        if (updateDepth == 0)
        {
            Snapshot = after;
        }
        else
        {
            updateBefore = after;
            Snapshot = ReferenceEquals(Snapshot, before) ? after : renames.Rename(Snapshot, after.Version + 1).WithVersion(after.Version + 1);
        }

        return changes.HasChanges ? changes.ToArgs(before, after, DiagramChangeOrigin.Api, null) : null;
    }

    private void EndUpdate()
    {
        updateDepth--;
        if (updateDepth > 0)
        {
            return;
        }

        try
        {
            CommitUpdate();
        }
        finally
        {
            ReleaseHeld();
        }
    }

    private void CommitUpdate()
    {
        var before = updateBefore!;
        var changes = updateChanges!;
        var options = updateOptions;
        updateBefore = null;
        updateChanges = null;
        updateOptions = null;
        updateBudget = null;
        if (!changes.HasChanges)
        {
            return;
        }

        var net = ChangeSet.Between(before, Snapshot, changes);
        if (!net.HasChanges)
        {
            Snapshot = before;
            return;
        }

        Commit(before, Snapshot, net, DiagramChangeOrigin.Api, options);
    }

    private void ReleaseHeld()
    {
        if (heldRoutes.Count > 0)
        {
            (PendingRoute Route, Task<DiagramRouteResult> Answer)[] held = [.. heldRoutes];
            heldRoutes.Clear();
            Post(() =>
            {
                foreach (var (route, answer) in held)
                {
                    ApplyRoute(route, answer);
                }
            });
        }

        if ((deferredLinks.Count > 0) || (routedLinks.Count > 0))
        {
            Schedule();
        }
    }

    private void Track(IReadOnlyList<PendingRoute> pending)
    {
        if (pending.Count == 0)
        {
            return;
        }

        var context = SynchronizationContext.Current;
        foreach (var route in pending)
        {
            if (routes.TryGetValue(route.LinkId, out var replaced))
            {
                replaced.Cancellation.Cancel();
            }

            routes[route.LinkId] = route;
            _ = route.Task.ContinueWith(
                task =>
                {
                    if (context is null)
                    {
                        ApplyRoute(route, task);
                    }
                    else
                    {
                        context.Post(_ => ApplyRoute(route, task), null);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }
    }

    private void ApplyRoute(PendingRoute route, Task<DiagramRouteResult> task)
    {
        if (updateDepth > 0)
        {
            heldRoutes.Add((route, task));
            return;
        }

        route.Cancellation.Dispose();
        if (!routes.TryGetValue(route.LinkId, out var latest) || !ReferenceEquals(latest, route))
        {
            return;
        }

        routes.Remove(route.LinkId);
        if (Snapshot.Find(route.LinkId) is not DiagramLink { RouteState: DiagramRouteState.Provisional })
        {
            return;
        }

        Write(SkipHistory, DiagramChangeOrigin.Api, editor => editor.CompleteRoute(route, task), true);
    }

    private void Commit(DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes, DiagramChangeOrigin origin, DiagramWriteOptions? options, bool fromRouter = false, bool fit = false)
    {
        Snapshot = after;
        contents.Remove(changes.Deleted);
        if (fromRouter)
        {
            history.AddAnswers();
        }
        else if (fit)
        {
            var mode = options!.History;
            if (SnapshotContent.Same(before, saved, true))
            {
                saved = after;
            }
            else if (mode == DiagramHistoryMode.Skip)
            {
                saved = Follow(before, after, changes);
            }

            history.AddFit(before, after, changes, mode, Index);
        }
        else
        {
            history.Add(before, after, changes, options?.History ?? DiagramHistoryMode.Record, Index);
        }

        CancelRemovedRoutes();
        Changed?.Invoke(this, changes.ToArgs(before, after, origin, options?.Tag, fit));
    }

    private void Fit(ImmutableArray<MeasuredSize> sizes, DiagramWriteOptions options)
    {
        if (sizes.IsEmpty)
        {
            return;
        }

        Write(
            options,
            DiagramChangeOrigin.Api,
            editor =>
            {
                foreach (var (id, slot, size) in sizes)
                {
                    if (slot is null)
                    {
                        editor.Fit(id, size);
                    }
                    else
                    {
                        editor.FitLabel(id, slot, size);
                    }
                }
            },
            fit: true);
    }

    private DiagramSnapshot Follow(DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes)
    {
        var editor = new SnapshotEditor(saved, Index);
        editor.Follow(before, after, changes.Updated.Keys);
        return editor.Build(saved.Version);
    }

    private void CancelRemovedRoutes()
    {
        if (routes.Count == 0)
        {
            return;
        }

        foreach (var route in routes.Values.ToArray())
        {
            if (Snapshot.Find(route.LinkId) is not DiagramLink)
            {
                routes.Remove(route.LinkId);
                route.Cancellation.Cancel();
            }
        }
    }

    private HashSet<string>? Restore(RestoredStep? step, DiagramChangeOrigin origin)
    {
        if (step is null)
        {
            return null;
        }

        var before = Snapshot;
        Snapshot = step.After;
        contents.Remove(step.Changes.Deleted);
        CancelRemovedRoutes();
        try
        {
            Changed?.Invoke(this, step.Changes.ToArgs(before, step.After, origin, null));
        }
        finally
        {
            DeferProvisional();
        }

        return step.Changes.Targets;
    }

    private static RouteBudget? NewBudget(TimeSpan limit) => CanDefer ? new RouteBudget(limit) : null;

    private void DeferProvisional()
    {
        var ids = new List<string>();
        var requests = new List<string>();
        foreach (var link in Snapshot.Links)
        {
            if ((link.RouteState != DiagramRouteState.Provisional) || routes.ContainsKey(link.Id))
            {
                continue;
            }

            if ((Index.FindLinkType(link.Type)?.Router ?? Index.Schema.Router) is null)
            {
                ids.Add(link.Id);
            }
            else
            {
                requests.Add(link.Id);
            }
        }

        Defer(ids);
        if (requests.Count > 0)
        {
            Write(SkipHistory, DiagramChangeOrigin.Api, editor => editor.RequestRoutes(requests), true);
        }
    }

    private void Defer(IReadOnlyCollection<string> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        deferredLinks.UnionWith(ids);
        Schedule();
    }

    private static void Post(Action action)
    {
        if (SynchronizationContext.Current is { } context)
        {
            context.Post(_ => action(), null);
        }
        else if (OperatingSystem.IsBrowser())
        {
            _ = Task.Delay(1).ContinueWith(_ => action(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
        else
        {
            action();
        }
    }

    private void Schedule()
    {
        if (deferredScheduled)
        {
            return;
        }

        deferredScheduled = true;
        Post(RouteDeferred);
    }

    private void RouteDeferred()
    {
        deferredScheduled = false;
        if ((deferredLinks.Count == 0) && (routedLinks.Count == 0))
        {
            return;
        }

        if (updateDepth > 0)
        {
            return;
        }

        if (routedLinks.Count == 0)
        {
            unpublishedSince = Stopwatch.GetTimestamp();
        }

        var source = Snapshot;
        var editor = (background is { } running) && ReferenceEquals(running.Source, source) && ReferenceEquals(running.Index, Index) ? running.Editor : new SnapshotEditor(source, Index);
        editor.Budget = NewBudget(BackgroundRouteLimit);
        background = (source, Index, editor);
        deferredLinks.ExceptWith(editor.RouteDeferred(deferredLinks));
        foreach (var id in editor.Changes.Updated.Keys)
        {
            if ((source.Find(id) is DiagramLink original) && (editor.Find(id) is DiagramLink { RouteState: not DiagramRouteState.Provisional } routed))
            {
                routedLinks[id] = (original, routed, source);
            }
        }

        if ((deferredLinks.Count == 0) || (Stopwatch.GetElapsedTime(unpublishedSince) > PublishInterval))
        {
            Publish();
        }

        if (deferredLinks.Count > 0)
        {
            Schedule();
        }
        else
        {
            background = null;
        }
    }

    private void Publish()
    {
        if (routedLinks.Count == 0)
        {
            return;
        }

        (DiagramLink Original, DiagramLink Routed, DiagramSnapshot Routing)[] results = [.. routedLinks.Values];
        routedLinks.Clear();
        Write(SkipHistory, DiagramChangeOrigin.Api, editor => editor.ApplyRoutes(results), true);
    }

    private ImmutableArray<DiagramIssue> Reset(DiagramJsonDocument document, DiagramWriteOptions? options)
    {
        var result = DiagramJsonFormat.Read(document, Index, Snapshot.Version + 1, NewBudget(RouteLimit), !CanDefer, EffectiveOptions);
        var before = Snapshot;
        Snapshot = result.Snapshot;
        contents.Clear();
        history.Clear();
        foreach (var route in routes.Values)
        {
            route.Cancellation.Cancel();
        }

        routes.Clear();
        routedLinks.Clear();
        MarkSaved();
        if (updateDepth > 0)
        {
            updateBefore = Snapshot;
            updateChanges = new ChangeSet();
        }

        try
        {
            Changed?.Invoke(this, new DiagramChangedEventArgs(before, Snapshot, DiagramChangeOrigin.Load, options?.Tag, [], [], []) { IsReset = true });
        }
        finally
        {
            Track(result.PendingRoutes);
            deferredLinks.Clear();
            DeferProvisional();
        }

        return result.Issues;
    }

    private sealed class UpdateScope(Diagram diagram) : IDisposable
    {
        private Diagram? owner = diagram;

        public void Dispose()
        {
            var current = owner;
            owner = null;
            current?.EndUpdate();
        }
    }
}
