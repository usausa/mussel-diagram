namespace MusselDiagram;

using System.Text;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView : IAsyncDisposable
{
    internal const string ModulePath = "./_content/MusselDiagram/MusselDiagram.js";

    private const double FitMargin = 20;

    private readonly string viewId = DiagramIds.Create()[..8];

    private readonly DiagramTemplateSet templates = new();

    private readonly Queue<(string Identifier, object?[] Args)> pendingViews = new();

    private readonly List<TaskCompletionSource> scriptSyncs = [];

    private IJSObjectReference? module;

    private IJSObjectReference? controller;

    private DotNetObjectReference<DiagramScriptBridge>? self;

    private Diagram? subscribed;

    private SchemaIndex? renderedIndex;

    private bool renderedTooltips;

    private DiagramRect? area;

    private bool parametersSet;

    private string? sentOptions;

    private bool tableChanged;

    private bool replacedDiagram;

    private int generation;

    private bool schemaChanged;

    private ShownSet? shown;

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
    public DiagramBackgroundDragMode BackgroundDragMode { get; set; }

    [Parameter]
    public DiagramTool Tool { get; set; }

    [Parameter]
    public double MinZoom { get; set; } = 0.05;

    [Parameter]
    public double MaxZoom { get; set; } = 8;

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

    internal ElementReference Root { get; private set; }

    internal bool IsDisposed { get; private set; }

    internal MusselDiagramOptions Options => Diagram.EffectiveOptions;

    [Inject]
    private IJSRuntime Runtime { get; set; } = default!;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    private DiagramSnapshot Snapshot => Diagram.Snapshot;

    private MusselDiagramOptions? RegisteredOptions => Services.GetService(typeof(MusselDiagramOptions)) as MusselDiagramOptions;

    private string RootClass => AdditionalAttributes?.GetValueOrDefault("class") is { } extra ? $"mussel-diagram {extra}" : "mussel-diagram";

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
            if ((group.Kind == DiagramGroupKind.Tree) && IsShown(group.Id, group.Bounds))
            {
                AddBox(builder, group);
            }
        }
    };

    private RenderFragment OverlayGroups => builder =>
    {
        foreach (var group in Snapshot.Groups)
        {
            if ((group.Kind == DiagramGroupKind.Overlay) && IsShown(group.Id, group.Bounds))
            {
                AddBox(builder, group);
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

            if (link.Look is not null)
            {
                RenderContext.ResolveMarkers(link);
            }

            builder.OpenComponent<DiagramLinkView>(0);
            builder.SetKey(link.Id);
            builder.AddComponentParameter(1, nameof(DiagramLinkView.Link), link);
            builder.AddComponentParameter(2, nameof(DiagramLinkView.Context), RenderContext);
            builder.AddComponentParameter(3, nameof(DiagramLinkView.Look), overlays.Looks.GetValueOrDefault(link.Id));
            builder.CloseComponent();
        }
    };

    private RenderFragment Nodes => builder =>
    {
        exportRendered = exporting > 0;
        foreach (var node in Snapshot.Nodes)
        {
            if (IsShown(node.Id, node.Bounds))
            {
                AddBox(builder, node);
            }
        }
    };

    private string? PagePath()
    {
        if ((PageSize is not { } page) || !IsLength(page.Width) || !IsLength(page.Height))
        {
            return null;
        }

        var (left, top, right, bottom) = (0d, 0d, 1d, 1d);
        void Cover(DiagramRect bounds)
        {
            left = Math.Min(left, Math.Floor(bounds.X / page.Width));
            top = Math.Min(top, Math.Floor(bounds.Y / page.Height));
            right = Math.Max(right, Math.Ceiling(bounds.Right / page.Width));
            bottom = Math.Max(bottom, Math.Ceiling(bounds.Bottom / page.Height));
        }

        foreach (var group in Snapshot.Groups)
        {
            Cover(group.Bounds);
        }

        foreach (var node in Snapshot.Nodes)
        {
            Cover(node.Bounds);
        }

        var builder = new StringBuilder();
        for (var column = left; column <= right; column++)
        {
            builder.Append('M').Append(Svg.Number(column * page.Width)).Append(',').Append(Svg.Number(top * page.Height)).Append('V').Append(Svg.Number(bottom * page.Height));
        }

        for (var row = top; row <= bottom; row++)
        {
            builder.Append('M').Append(Svg.Number(left * page.Width)).Append(',').Append(Svg.Number(row * page.Height)).Append('H').Append(Svg.Number(right * page.Width));
        }

        return builder.ToString();

        static bool IsLength(double value) => Double.IsFinite(value) && (value > 0);
    }

    public ValueTask SetViewportAsync(double zoom, DiagramPoint center) =>
        RunViewAsync("setView", zoom, center.X, center.Y);

    public async ValueTask ZoomToFitAsync()
    {
        await WhenScriptSyncedAsync().ConfigureAwait(true);
        var boxes = Snapshot.Groups.Cast<DiagramBox>().Concat(Snapshot.Nodes).Select(static x => x.Bounds).ToList();
        if (IsDisposed || (boxes.Count == 0))
        {
            return;
        }

        var left = boxes.Min(static x => x.X);
        var top = boxes.Min(static x => x.Y);
        var bounds = new ScriptBounds(left, top, boxes.Max(static x => x.Right) - left, boxes.Max(static x => x.Bottom) - top);
        await RunViewAsync("fit", ScriptJson.ToElement(bounds), FitMargin).ConfigureAwait(true);
    }

    public async ValueTask DisposeAsync()
    {
        IsDisposed = true;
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
        if (templates.Set(template))
        {
            OnTemplatesChanged();
        }
    }

    internal void RemoveTemplate(DiagramTemplate template)
    {
        if (templates.Remove(template))
        {
            OnTemplatesChanged();
        }
    }

    internal void OnViewportChanged(double zoom, double x, double y, double width, double height)
    {
        var visible = new DiagramRect(-x / zoom, -y / zoom, width / zoom, height / zoom);
        var previous = Viewport;
        Viewport = new DiagramViewport(zoom, visible.Center, visible);
        if ((SelectedIds.Count == 0) && ((previous is null) || !previous.Center.Equals(visible.Center)))
        {
            _ = InvokeAsync(RefreshCommandsAsync);
        }

        if ((area is { } drawn) && (previous is { } last) && last.Zoom.Equals(zoom) && Covers(drawn, visible))
        {
            _ = NotifyAsync(ViewportChanged, Viewport);
            return;
        }

        area = new DiagramRect(visible.X - (visible.Width / 2), visible.Y - (visible.Height / 2), visible.Width * 2, visible.Height * 2);
        parametersSet = false;
        _ = NotifyAsync(ViewportChanged, Viewport);
        if (!parametersSet)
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
        RefreshOverlays();
        RefreshRecentTypes();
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
                var table = ScriptJson.ToElement(ScriptTables.Build(++ScriptVersion, Snapshot, Diagram.Index, templates));
                var schema = ScriptJson.ToElement(ScriptTables.Schema(RenderContext, Options, templates));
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
                await current.InvokeVoidAsync("setSchema", ScriptJson.ToElement(ScriptTables.Schema(RenderContext, Options, templates))).ConfigureAwait(true);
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

    private bool IsShown(string id, DiagramRect bounds) =>
        (exporting > 0) || (area is not { } visible) || bounds.Intersects(visible) || AlwaysShown().Contains(id);

    private bool IsShown(DiagramLink link) =>
        (exporting > 0) || (area is not { } visible) || RouteBounds(link).Intersects(visible) || AlwaysShown().Contains(link.Id);

    private bool HasCulledShown() =>
        (area is { } visible) && AlwaysShown().Any(id => Snapshot.Find(id) switch
        {
            DiagramBox box => !box.Bounds.Intersects(visible),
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

    private async ValueTask RunViewAsync(string identifier, params object?[] args)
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
        builder.AddComponentParameter(3, nameof(DiagramBoxView.Templates), templates);
        builder.AddComponentParameter(4, nameof(DiagramBoxView.Look), overlays.Looks.GetValueOrDefault(box.Id));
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
            previous.Changed -= OnDiagramChanged;
            previous.SchemaChanged -= OnSchemaChanged;
        }

        subscribed = diagram;
        pendingChanges.Clear();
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
        generation++;
        if (SelectedIds.Count > 0)
        {
            SelectedIds = [];
            _ = NotifyAsync(SelectionChanged, SelectedIds);
            _ = RunViewAsync("select", Array.Empty<string>(), SelectionNumber).AsTask();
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

    private ScriptOptions CreateOptions() => new()
    {
        MinZoom = MinZoom,
        MaxZoom = MaxZoom,
        DetailZoom = DetailZoom,
        PanBounds = BoundsOf(PanBounds),
        WheelMode = WheelMode == DiagramWheelMode.Zoom ? "zoom" : "pan",
        BackgroundDrag = BackgroundDragMode switch
        {
            DiagramBackgroundDragMode.Pan => "pan",
            DiagramBackgroundDragMode.None => "none",
            _ => "boxSelect"
        },
        Tool = Tool switch
        {
            DiagramTool.Pan => "pan",
            DiagramTool.Connect => "connect",
            _ => "select"
        },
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
        GridMajorLineWidth = GridMajorLineWidth,
        GridSize = Diagram.Schema.GridSize,
        SnapToGrid = SnapToGrid,
        SnapToElements = SnapToElements,
        SnapTolerance = SnapTolerance,
        ConnectionRadius = ConnectionRadius,
        LinkHitWidth = LinkHitWidth,
        QuickAddSpacing = QuickAddSpacing,
        LinkType = LinkType,
        DropEnabled = DropEnabled && !ReadOnly,
        TextEditEnabled = TextEditEnabled && !ReadOnly,
        TooltipEnabled = TooltipEnabled,
        HostSearch = SearchNormalizer is not null,
        ContextMenu = ContextMenuRequested.HasDelegate,
        SelectionBar = SelectionTemplate is not null
    };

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
