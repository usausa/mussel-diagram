namespace MusselDiagram;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView : IAsyncDisposable
{
    internal const string ModulePath = "./_content/MusselDiagram/MusselDiagram.js";

    private const double FitMargin = 20;
    private const double DefaultMinZoom = 0.05;
    private const double DefaultMaxZoom = 8;
    private const double PassingLimit = 4;

    private readonly string viewId = DiagramIds.Create()[..8];

    private readonly Queue<(string Identifier, object?[] Args)> pendingViews = new();

    private readonly List<TaskCompletionSource> scriptSyncs = [];

    private IJSObjectReference? module;

    private IJSObjectReference? controller;

    private DotNetObjectReference<DiagramScriptBridge>? self;

    private Diagram? subscribed;

    private SchemaIndex? renderedIndex;

    private bool renderedTooltips;

    private DiagramRect? area;

    private DiagramRect? passing;

    private bool parametersSet;

    private string? sentOptions;

    private bool tableChanged;

    private bool replacedDiagram;

    private int generation;

    private bool schemaChanged;

    private ShownSet? shown;

    private string[] movedRoots = [];

    private string[] heldIds = [];

    [Parameter]
    [EditorRequired]
    public Diagram Diagram { get; set; } = default!;

    [Parameter]
    public bool PanEnabled { get; set; } = true;

    [Parameter]
    public bool ZoomEnabled { get; set; } = true;

    [Parameter]
    public DiagramWheelMode WheelMode { get; set; }

    [Parameter]
    public bool WheelRequiresFocus { get; set; }

    [Parameter]
    public bool ScrollBarsVisible { get; set; }

    [Parameter]
    public TimeSpan ViewportAnimationDuration { get; set; } = TimeSpan.FromMilliseconds(200);

    [Parameter]
    public DiagramBackgroundDragMode BackgroundDragMode { get; set; }

    [Parameter]
    public double MinZoom { get; set; } = DefaultMinZoom;

    [Parameter]
    public double MaxZoom { get; set; } = DefaultMaxZoom;

    [Parameter]
    public double DetailZoom { get; set; }

    [Parameter]
    public DiagramSize? PageSize { get; set; }

    [Parameter]
    public DiagramRect? PanBounds { get; set; }

    [Parameter]
    public RenderFragment? Background { get; set; }

    [Parameter]
    public EventCallback<DiagramViewport> ViewportChanged { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    internal event EventHandler? DiagramReplaced;

    public DiagramViewport? Viewport { get; private set; }

    public double Zoom => Viewport?.Zoom ?? 1;

    public DiagramPoint Center => Viewport?.Center ?? default;

    internal RenderContext RenderContext { get; private set; } = default!;

    internal DiagramTemplateSet Templates { get; } = new();

    internal ElementReference Root { get; private set; }

    internal bool IsDisposed { get; private set; }

    internal MusselDiagramOptions Options => Diagram.EffectiveOptions;

    [Inject]
    private IJSRuntime Runtime { get; set; } = default!;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    private DiagramSnapshot Snapshot => Diagram.Snapshot;

    private MusselDiagramOptions? RegisteredOptions => Services.GetService(typeof(MusselDiagramOptions)) as MusselDiagramOptions;

    internal string RootClass => AdditionalAttributes?.GetValueOrDefault("class") is { } extra ? $"mussel-diagram {extra}" : "mussel-diagram";

    private RenderFragment Defs => builder =>
    {
        builder.OpenComponent<DiagramDefsView>(0);
        builder.AddComponentParameter(1, nameof(DiagramDefsView.Context), RenderContext);
        builder.AddComponentParameter(2, nameof(DiagramDefsView.Icons), Symbols);
        builder.CloseComponent();
    };

    private RenderFragment Groups => builder =>
    {
        foreach (var group in Snapshot.Groups)
        {
            if ((group.Kind == DiagramGroupKind.Tree) && IsShown(group))
            {
                AddBox(builder, group);
            }
        }
    };

    private RenderFragment OverlayGroups => builder =>
    {
        foreach (var group in Snapshot.Groups)
        {
            if ((group.Kind == DiagramGroupKind.Overlay) && IsShown(group))
            {
                AddBox(builder, Trees.Framed(group));
            }
        }
    };

    private RenderFragment Links => builder =>
    {
        foreach (var link in Snapshot.Links)
        {
            if (!IsShown(link))
            {
                continue;
            }

            var kind = RenderContext.Index.KindOf(Snapshot, link);
            if ((link.Look is not null) || (kind is not null))
            {
                RenderContext.ResolveMarkers(link, kind);
            }

            builder.OpenComponent<DiagramLinkView>(0);
            builder.SetKey(link.Id);
            builder.AddComponentParameter(1, nameof(DiagramLinkView.Link), link);
            builder.AddComponentParameter(2, nameof(DiagramLinkView.Context), RenderContext);
            builder.AddComponentParameter(3, nameof(DiagramLinkView.Look), overlays.Looks.GetValueOrDefault(link.Id));
            builder.AddComponentParameter(4, nameof(DiagramLinkView.JumpPath), Diagram.JumpPathOf(Snapshot, link));
            builder.AddComponentParameter(5, nameof(DiagramLinkView.Highlighted), IsHighlighted(link.Id) ? Yes : No);
            builder.AddComponentParameter(6, nameof(DiagramLinkView.Kind), kind);
            builder.CloseComponent();
        }
    };

    private RenderFragment Nodes => builder =>
    {
        exportRendered = exporting > 0;
        foreach (var node in Snapshot.Nodes)
        {
            if (IsShown(node))
            {
                AddBox(builder, node);
            }
        }
    };

    public Task SetViewportAsync(double zoom, DiagramPoint center) =>
        RunViewAsync("setView", zoom, center.X, center.Y);

    public Task ZoomToFitAsync() => FitAsync(null);

    private async Task FitAsync(double? maxZoom)
    {
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        var boxes = Snapshot.Groups.Cast<DiagramBox>().Concat(Snapshot.Nodes).Where(x => !IsHidden(x.Id)).Select(Trees.ShownBounds).ToList();
        if ((boxes.Count == 0) && (RootGroup is { } root))
        {
            boxes.Add(root.Bounds);
        }

        if (IsDisposed || (boxes.Count == 0))
        {
            return;
        }

        var left = boxes.Min(static x => x.X);
        var top = boxes.Min(static x => x.Y);
        var bounds = new ScriptBounds(left, top, boxes.Max(static x => x.Right) - left, boxes.Max(static x => x.Bottom) - top);
        await RunViewAsync("fit", maxZoom is { } most ? [ScriptJson.ToElement(bounds), FitMargin, most] : [ScriptJson.ToElement(bounds), FitMargin]).ConfigureAwait(true);
    }

    public async ValueTask DisposeAsync()
    {
        IsDisposed = true;
        EndPick(null);
        EndExportRenders();
        EndScriptSyncs(scriptSyncs);
        Subscribe(null);
        WatchClipboard(null);
        symbols?.Dispose();
        await ReleaseAsync().ConfigureAwait(true);
        self?.Dispose();
        self = null;
    }

    internal void SetTemplate(DiagramTemplate template)
    {
        if (Templates.Set(template))
        {
            OnTemplatesChanged();
        }
    }

    internal void RemoveTemplate(DiagramTemplate template)
    {
        if (Templates.Remove(template))
        {
            OnTemplatesChanged();
        }
    }

    internal void OnViewportChanged(double zoom, double x, double y, double width, double height, DiagramRect? from = null)
    {
        var visible = new DiagramRect(-x / zoom, -y / zoom, width / zoom, height / zoom);
        var previous = Viewport;
        Viewport = new DiagramViewport(zoom, visible.Center, visible);
        if ((SelectedIds.Count == 0) && ((previous is null) || !previous.Center.Equals(visible.Center)))
        {
            _ = InvokeAsync(RefreshCommandsAsync);
        }

        var passed = passing;
        passing = null;
        if ((width <= 0) || (height <= 0) || ((passed is null) && (area is { } drawn) && (previous is { } last) && last.Zoom.Equals(zoom) && Covers(drawn, visible) && ((from is not { } left) || Covers(drawn, left))))
        {
            _ = NotifyAsync(ViewportChanged, Viewport);
            return;
        }

        area = new DiagramRect(visible.X - (visible.Width / 2), visible.Y - (visible.Height / 2), visible.Width * 2, visible.Height * 2);
        passing = from is { } start ? Passing(start, visible) : null;
        parametersSet = false;
        _ = NotifyAsync(ViewportChanged, Viewport);
        if (!parametersSet)
        {
            StateHasChanged();
        }
    }

    internal void OnGlideEnded()
    {
        if (passing is not null)
        {
            passing = null;
            StateHasChanged();
        }
    }

    internal void OnGraspChanged(string[] moved, string[] held)
    {
        var culled = HasCulledShown();
        movedRoots = moved;
        heldIds = held;
        shown = null;
        if (culled || HasCulledShown())
        {
            StateHasChanged();
        }
    }

    protected override void OnParametersSet()
    {
        parametersSet = true;
        var replaced = (subscribed is not null) && !ReferenceEquals(subscribed, Diagram);
        Subscribe(Diagram);
        WatchClipboard(Clipboard);
        RefreshContext();
        RefreshRoot();
        RefreshHidden();
        RefreshHighlighted();
        RefreshOverlays();
        RefreshRecentTypes();
        RefreshTool();
        WantIcons(null);
        if (replaced)
        {
            DiagramReplaced?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (IsDisposed)
        {
            return;
        }

        try
        {
            if (firstRender)
            {
                module = await Runtime.InvokeAsync<IJSObjectReference>("import", ModulePath).ConfigureAwait(true);
                if (IsDisposed)
                {
                    return;
                }

                self ??= DotNetObjectReference.Create(new DiagramScriptBridge(this));
                var attachOptions = ScriptJson.ToElement(CreateOptions());
                sentOptions = attachOptions.GetRawText();
                tableChanged = false;
                replacedDiagram = false;
                schemaChanged = false;
                pendingChanges.Clear();
                var table = ScriptJson.ToElement(ScriptTables.Build(++ScriptVersion, Snapshot, Trees, Templates, RootGroup));
                var schema = ScriptJson.ToElement(ScriptTables.Schema(RenderContext, Options, Templates));
                controller = await module.InvokeAsync<IJSObjectReference>("attach", Root, self, attachOptions, table, schema).ConfigureAwait(true);
                await SyncCommandsAsync(controller).ConfigureAwait(true);
                if (IsDisposed)
                {
                    return;
                }

                if (SelectedIds.Count > 0)
                {
                    await controller.InvokeVoidAsync("select", SelectedIds, SelectionNumber).ConfigureAwait(true);
                }

                while (!IsDisposed && pendingViews.TryDequeue(out var view))
                {
                    try
                    {
                        await controller.InvokeVoidAsync(view.Identifier, view.Args).ConfigureAwait(true);
                    }
                    catch (Exception ex) when (ex is JSException or OperationCanceledException)
                    {
                    }
                }

                if (IsDisposed)
                {
                    return;
                }

                await controller.InvokeVoidAsync("ready").ConfigureAwait(true);
                if (IsDisposed)
                {
                    return;
                }
            }

            if (controller is not { } current)
            {
                return;
            }

            var options = ScriptJson.ToElement(CreateOptions());

            if (!String.Equals(sentOptions, options.GetRawText(), StringComparison.Ordinal))
            {
                sentOptions = options.GetRawText();
                await current.InvokeVoidAsync("setOptions", options).ConfigureAwait(true);
                if (IsDisposed)
                {
                    return;
                }
            }

            if (schemaChanged)
            {
                schemaChanged = false;
                await current.InvokeVoidAsync("setSchema", ScriptJson.ToElement(ScriptTables.Schema(RenderContext, Options, Templates))).ConfigureAwait(true);
                if (IsDisposed)
                {
                    return;
                }
            }

            var changed = tableChanged;
            tableChanged = false;
            var syncs = scriptSyncs.Count > 0 ? scriptSyncs.ToList() : null;
            scriptSyncs.Clear();
            try
            {
                await SyncScriptAsync(current, changed).ConfigureAwait(true);
            }
            finally
            {
                EndScriptSyncs(syncs);
            }

            if (IsDisposed)
            {
                return;
            }

            await SyncCommandsAsync(current).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
        }
        finally
        {
            if (IsDisposed)
            {
                await ReleaseAsync().ConfigureAwait(true);
            }

            CompleteExportRender();
        }
    }

    private static bool Covers(DiagramRect outer, DiagramRect inner) =>
        (inner.X >= outer.X) && (inner.Y >= outer.Y) && (inner.Right <= outer.Right) && (inner.Bottom <= outer.Bottom);

    private static DiagramRect Passing(DiagramRect from, DiagramRect to)
    {
        var left = Math.Min(from.X, to.X);
        var top = Math.Min(from.Y, to.Y);
        var all = new DiagramRect(left, top, Math.Max(from.Right, to.Right) - left, Math.Max(from.Bottom, to.Bottom) - top);
        return (all.Width <= Math.Max(from.Width, to.Width) * PassingLimit) && (all.Height <= Math.Max(from.Height, to.Height) * PassingLimit) ? all : from;
    }

    private static DiagramRect RouteBounds(DiagramLink link)
    {
        if (link.Route.IsDefaultOrEmpty)
        {
            return default;
        }

        var left = Double.PositiveInfinity;
        var top = Double.PositiveInfinity;
        var right = Double.NegativeInfinity;
        var bottom = Double.NegativeInfinity;
        foreach (var point in link.Route)
        {
            left = Math.Min(left, point.X);
            top = Math.Min(top, point.Y);
            right = Math.Max(right, point.X);
            bottom = Math.Max(bottom, point.Y);
        }

        return new DiagramRect(left, top, right - left, bottom - top);
    }

    private bool IsShown(DiagramBox box) =>
        !IsHidden(box.Id) && ((exporting > 0) || (area is not { } visible) || Trees.ShownBounds(box).Intersects(visible) || ((passing is { } passed) && Trees.ShownBounds(box).Intersects(passed)) || AlwaysShown().Contains(box.Id));

    private bool IsShown(DiagramLink link) =>
        !IsHidden(link.Id) && ((exporting > 0) || (area is not { } visible) || RouteBounds(link).Intersects(visible) || ((passing is { } passed) && RouteBounds(link).Intersects(passed)) || AlwaysShown().Contains(link.Id));

    private bool IsHidden(string id) => Trees.IsHidden(id);

    private bool HasCulledShown() =>
        (area is { } visible) && AlwaysShown().Any(id => Snapshot.Find(id) switch
        {
            DiagramBox box => !Trees.ShownBounds(box).Intersects(visible),
            DiagramLink link => !RouteBounds(link).Intersects(visible),
            _ => false
        });

    private HashSet<string> AlwaysShown()
    {
        if ((shown is { } cached) && ReferenceEquals(cached.Snapshot, Snapshot) && ReferenceEquals(cached.Selection, SelectedIds))
        {
            return cached.Ids;
        }

        var snapshot = Snapshot;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in SelectedIds)
        {
            Add(id);
        }

        foreach (var id in Grasped(snapshot))
        {
            ids.Add(id);
            ids.UnionWith(snapshot.GetLinks(id).Select(static x => x.Id));
        }

        shown = new ShownSet(snapshot, SelectedIds, ids);
        return ids;

        void Add(string id)
        {
            if (!ids.Add(id))
            {
                return;
            }

            if (snapshot.Find(id) is DiagramGroup { Kind: DiagramGroupKind.Overlay } overlay)
            {
                foreach (var member in overlay.MemberIds)
                {
                    Add(member);
                }

                return;
            }

            snapshot.AddDescendants(id, ids);
        }
    }

    private HashSet<string> Grasped(DiagramSnapshot snapshot)
    {
        if ((movedRoots.Length == 0) && (heldIds.Length == 0))
        {
            return [];
        }

        var ids = new SnapshotEditor(snapshot, Diagram.Index).Moving(movedRoots);
        ids.UnionWith(heldIds);
        foreach (var group in snapshot.Groups)
        {
            if ((group.Kind == DiagramGroupKind.Overlay) && group.MemberIds.All(ids.Contains))
            {
                ids.Add(group.Id);
            }
        }

        return ids;
    }

    private static void EndScriptSyncs(List<TaskCompletionSource>? syncs)
    {
        if (syncs is null)
        {
            return;
        }

        foreach (var synced in syncs)
        {
            synced.TrySetResult();
        }

        syncs.Clear();
    }

    private Task WhenScriptSyncedAsync()
    {
        if ((controller is null) || IsDisposed || (pendingChanges.IsEmpty && !tableChanged))
        {
            return Task.CompletedTask;
        }

        var synced = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        scriptSyncs.Add(synced);
        StateHasChanged();
        return synced.Task;
    }

    private async Task RunViewAsync(string identifier, params object?[] args)
    {
        if ((controller is null) || (pendingViews.Count > 0))
        {
            pendingViews.Enqueue((identifier, args));
            return;
        }

        try
        {
            await controller.InvokeVoidAsync(identifier, args).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    private void AddBox(RenderTreeBuilder builder, DiagramBox box)
    {
        builder.OpenComponent<DiagramBoxView>(0);
        builder.SetKey(box.Id);
        builder.AddComponentParameter(1, nameof(DiagramBoxView.Box), box);
        builder.AddComponentParameter(2, nameof(DiagramBoxView.Context), RenderContext);
        builder.AddComponentParameter(3, nameof(DiagramBoxView.Templates), Templates);
        builder.AddComponentParameter(4, nameof(DiagramBoxView.Look), overlays.Looks.GetValueOrDefault(box.Id));
        builder.AddComponentParameter(5, nameof(DiagramBoxView.Collapse), ReadOnly ? null : CollapseButton.Of(Snapshot, Trees, box));
        builder.AddComponentParameter(6, nameof(DiagramBoxView.Highlighted), IsHighlighted(box.Id) ? Yes : No);
        builder.AddComponentParameter(7, nameof(DiagramBoxView.Buttons), Yes);
        builder.CloseComponent();
    }

    private void OnTemplatesChanged()
    {
        if (IsDisposed)
        {
            return;
        }

        tableChanged = true;
        schemaChanged = true;
        StateHasChanged();
    }

    private void Subscribe(Diagram? diagram)
    {
        if (ReferenceEquals(subscribed, diagram))
        {
            return;
        }

        var previous = subscribed;
        if (previous is not null)
        {
            EndPick(null);
            previous.Changed -= OnDiagramChanged;
            previous.SchemaChanged -= OnSchemaChanged;
        }

        var formerRoot = previous is null ? null : RootGroupOf(previous.Snapshot, previous.Index, CurrentRootId);
        subscribed = diagram;
        pendingChanges.Clear();
        corrections.Clear();
        stamps.Reset(ScriptVersion + 1);
        changedVersion = ScriptVersion + 1;
        if (diagram is null)
        {
            return;
        }

        diagram.UseRegisteredOptions(RegisteredOptions);
        diagram.Changed += OnDiagramChanged;
        diagram.SchemaChanged += OnSchemaChanged;
        tableChanged = true;
        if (previous is null)
        {
            return;
        }

        replacedDiagram = true;
        leftViews.Clear();
        LeaveMissingRoot(formerRoot, diagram);
        generation++;
        if (SelectedIds.Count > 0)
        {
            SelectedIds = [];
            _ = NotifyAsync(RaiseSelectionChangedAsync);
            _ = RunViewAsync("select", Array.Empty<string>(), SelectionNumber);
        }

        if (!ReferenceEquals(previous.EffectiveOptions, diagram.EffectiveOptions))
        {
            schemaChanged = true;
            commands?.NotifyChanged();
        }
    }

    private void OnSchemaChanged(object? sender, EventArgs e) =>
        _ = InvokeAsync(() =>
        {
            RefreshContext();
            RefreshRecentTypes();
            WantIcons(null);
            StateHasChanged();
        });

    private void RefreshContext()
    {
        if (ReferenceEquals(renderedIndex, Diagram.Index) && (renderedTooltips == TooltipEnabled))
        {
            return;
        }

        renderedIndex = Diagram.Index;
        renderedTooltips = TooltipEnabled;
        RenderContext = new RenderContext(Diagram.Index, viewId, TooltipEnabled);
        tableChanged = true;
        schemaChanged = true;
    }

    private static ScriptBounds? BoundsOf(DiagramRect? rect) =>
        (rect is { } bounds) && Double.IsFinite(bounds.X) && Double.IsFinite(bounds.Y) && Double.IsFinite(bounds.Width) && Double.IsFinite(bounds.Height) && (bounds.Width > 0) && (bounds.Height > 0)
            ? new ScriptBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height)
            : null;

    private static ScriptSize? SizeOf(DiagramSize? size) =>
        (size is { } page) && Double.IsFinite(page.Width) && Double.IsFinite(page.Height) && (page.Width > 0) && (page.Height > 0)
            ? new ScriptSize(page.Width, page.Height)
            : null;

    private ScriptOptions CreateOptions() => CreateOptions(ShowPlacingItem());

    private ScriptOptions CreateOptions(PaletteContent? placing) => new()
    {
        MinZoom = FiniteOr(MinZoom, DefaultMinZoom),
        MaxZoom = FiniteOr(MaxZoom, DefaultMaxZoom),
        DetailZoom = FiniteOr(DetailZoom, 0),
        PanBounds = BoundsOf(PanBounds),
        PageSize = SizeOf(PageSize),
        WheelMode = WheelMode == DiagramWheelMode.Zoom ? "zoom" : "pan",
        WheelRequiresFocus = WheelRequiresFocus,
        ScrollBarsVisible = ScrollBarsVisible,
        AnimationDuration = Math.Max(ViewportAnimationDuration.TotalMilliseconds, 0),
        BackgroundDrag = BackgroundDragMode switch
        {
            DiagramBackgroundDragMode.Pan => "pan",
            DiagramBackgroundDragMode.None => "none",
            _ => "boxSelect"
        },
        Tool = CurrentTool switch
        {
            DiagramTool.Pan => "pan",
            DiagramTool.Connect => "connect",
            DiagramTool.Place => "place",
            _ => "select"
        },
        PlacingType = placing is { Script: null } ? null : CurrentPlacingType,
        PlacingItem = placing?.Script,
        ToolLocked = ToolLocked,
        ToolNumber = toolNumber,
        Picking = pick?.Number,
        PanEnabled = PanEnabled,
        ZoomEnabled = ZoomEnabled,
        SelectionEnabled = SelectionEnabled,
        BoxSelectionEnabled = SelectionEnabled && BoxSelectionEnabled,
        MoveEnabled = MoveEnabled && !ReadOnly,
        ResizeEnabled = ResizeEnabled && !ReadOnly,
        ConnectEnabled = ConnectEnabled && !ReadOnly,
        LivePreviewLimit = LivePreviewLimit,
        Optimistic = CommitMode == DiagramCommitMode.Optimistic,
        GridVisible = GridVisible,
        GridStyle = GridStyle == DiagramGridStyle.Lines ? "lines" : "dots",
        GridMajorInterval = GridMajorInterval,
        GridMajorLineWidth = FiniteOr(GridMajorLineWidth, DefaultGridMajorLineWidth),
        GridSize = Diagram.Schema.GridSize,
        SnapToGrid = SnapToGrid,
        SnapToElements = SnapToElements,
        SnapTolerance = FiniteOr(SnapTolerance, DefaultSnapTolerance),
        ConnectionRadius = FiniteOr(ConnectionRadius, DefaultConnectionRadius),
        LinkHitWidth = FiniteOr(LinkHitWidth, DefaultLinkHitWidth),
        QuickAddSpacing = FiniteOr(QuickAddSpacing, DefaultQuickAddSpacing),
        LinkType = LinkType,
        DropEnabled = DropEnabled && !ReadOnly,
        ExternalDrop = DropEnabled && !ReadOnly && ExternalDataReceived.HasDelegate && (pick is null),
        ExternalPaste = !ReadOnly && ExternalDataReceived.HasDelegate,
        TextEditEnabled = TextEditEnabled && !ReadOnly,
        TooltipEnabled = TooltipEnabled,
        HostSearch = SearchNormalizer is not null,
        ContextMenu = ContextMenuRequested.HasDelegate,
        SelectionBar = SelectionTemplate is not null
    };

    private static double FiniteOr(double value, double defaultValue) => Double.IsFinite(value) ? value : defaultValue;

    private Task ReleaseAsync()
    {
        var attached = controller;
        var loaded = module;
        controller = null;
        module = null;
        return ScriptCalls.ReleaseAsync(attached, loaded);
    }

    private sealed record ShownSet(DiagramSnapshot Snapshot, IReadOnlyList<string> Selection, HashSet<string> Ids);
}
