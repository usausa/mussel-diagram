namespace MusselDiagram;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramPalette : IAsyncDisposable
{
    private const float RowHeight = 32;

    private readonly HashSet<string> toggled = new(StringComparer.Ordinal);

    private readonly ViewAttachment attachment = new("attachSource");

    private List<PaletteRow> rows = [];

    private ElementReference root;

    private Diagram? subscribed;

    private MusselDiagramView? followed;

    private DotNetObjectReference<PaletteScriptBridge>? self;

    private Preview? preview;

    private Preview? placedPreview;

    private string query = string.Empty;

    private bool recentClosed;

    private bool disposed;

    [Parameter]
    [EditorRequired]
    public MusselDiagramView? View { get; set; }

    [Parameter]
    public IReadOnlyList<string>? Categories { get; set; }

    [Parameter]
    public IReadOnlyList<DiagramPaletteItem>? Items { get; set; }

    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject]
    private IJSRuntime Runtime { get; set; } = default!;

    private bool Disabled => View is not { ReadOnly: false, DropEnabled: true };

    private string RootClass => AdditionalAttributes?.GetValueOrDefault("class") is { } extra ? $"mussel-diagram-palette {extra}" : "mussel-diagram-palette";

    public async ValueTask DisposeAsync()
    {
        disposed = true;
        Follow(null);
        Subscribe(null);
        await attachment.DisposeAsync().ConfigureAwait(true);
        self?.Dispose();
        self = null;
    }

    internal void ShowPreview(string? type, string? item, int number)
    {
        if (disposed)
        {
            return;
        }

        var snapshot = View is { } view ? SnapshotOf(view, type, item) : null;
        if ((snapshot is null) && (preview is null))
        {
            return;
        }

        preview = snapshot is null ? null : new Preview(snapshot, number);
        StateHasChanged();
    }

    protected override void OnParametersSet()
    {
        Follow(View);
        Subscribe(View?.Diagram);
        View?.RefreshPlacingItem();
        Build();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (disposed)
        {
            return;
        }

        self ??= DotNetObjectReference.Create(new PaletteScriptBridge(this));
        await attachment.AttachAsync(Runtime, () => View is { } view ? (root, view.Root) : null, self).ConfigureAwait(true);
        if ((preview is { } shown) && !ReferenceEquals(shown, placedPreview))
        {
            placedPreview = shown;
            await attachment.InvokeAsync("placePreview", shown.Sequence).ConfigureAwait(true);
        }
    }

    private static RenderFragment PaletteIconOf(MusselDiagramView view, string icon) => builder =>
    {
        builder.OpenComponent<PaletteIcon>(0);
        builder.AddComponentParameter(1, nameof(PaletteIcon.View), view);
        builder.AddComponentParameter(2, nameof(PaletteIcon.Icon), icon);
        builder.CloseComponent();
    };

    private static RenderFragment PreviewOf(MusselDiagramView view, DiagramSnapshot snapshot) => builder =>
    {
        builder.OpenComponent<PalettePreview>(0);
        builder.AddComponentParameter(1, nameof(PalettePreview.View), view);
        builder.AddComponentParameter(2, nameof(PalettePreview.Snapshot), snapshot);
        builder.CloseComponent();
    };

    private void Subscribe(Diagram? diagram)
    {
        if (ReferenceEquals(subscribed, diagram))
        {
            return;
        }

        if (subscribed is not null)
        {
            subscribed.Changed -= OnChanged;
            subscribed.SchemaChanged -= OnChanged;
        }

        subscribed = diagram;
        if (diagram is not null)
        {
            diagram.Changed += OnChanged;
            diagram.SchemaChanged += OnChanged;
        }
    }

    private void Follow(MusselDiagramView? view)
    {
        if (ReferenceEquals(followed, view))
        {
            return;
        }

        if (followed is not null)
        {
            followed.DiagramReplaced -= OnDiagramReplaced;
            followed.RecentUpdated -= OnChanged;
            followed.ToolUpdated -= OnToolUpdated;
            followed.RemovePalette(this);
        }

        followed = view;
        preview = null;
        if (view is not null)
        {
            view.DiagramReplaced += OnDiagramReplaced;
            view.RecentUpdated += OnChanged;
            view.ToolUpdated += OnToolUpdated;
            view.AddPalette(this);
        }
    }

    private void OnChanged(object? sender, EventArgs e) =>
        _ = InvokeAsync(() =>
        {
            Build();
            StateHasChanged();
        });

    private void OnToolUpdated(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);

    private void OnDiagramReplaced(object? sender, EventArgs e) =>
        _ = InvokeAsync(() =>
        {
            if (disposed)
            {
                return;
            }

            Subscribe(View?.Diagram);
            Build();
            StateHasChanged();
        });

    private void Toggle(string? category)
    {
        if (category is null)
        {
            recentClosed = !recentClosed;
        }
        else if (!toggled.Remove(category))
        {
            toggled.Add(category);
        }

        Build();
    }

    private void Build()
    {
        if (View is not { } view)
        {
            rows = [];
            return;
        }

        var diagram = view.Diagram;
        var index = diagram.Index;
        var types = TypeSearch.PaletteTypes(diagram.Snapshot, index).Where(x => IsListed(x.Category)).ToList();
        var searching = query.Trim().Length > 0;
        List<PaletteEntry> entries = [.. types.Select(static x => new PaletteEntry(x, null)), .. (Items ?? []).Where(x => IsListed(x.Category)).Select(static x => new PaletteEntry(null, x))];
        var shown = searching ? TypeSearch.Search(entries, query, index, view.SearchNormalizer) : entries;
        var result = new List<PaletteRow>();
        result.AddRange(shown.Where(static x => x.Category is null).Select(RowOf));
        var categories = TypeSearch.OrderCategories(shown.Select(static x => x.Category), index);
        if (!searching && (categories.Count > 0))
        {
            var recent = view.Recent.Select(name => types.Find(x => String.Equals(x.Name, name, StringComparison.Ordinal))).OfType<DiagramBoxType>().ToList();
            if (recent.Count > 0)
            {
                result.Add(new PaletteRow(null, null, view.Options.RecentTypes, !recentClosed));
                if (!recentClosed)
                {
                    result.AddRange(recent.Select(static x => RowOf(new PaletteEntry(x, null))));
                }
            }
        }

        foreach (var category in categories)
        {
            var definition = index.Schema.Categories.FirstOrDefault(x => String.Equals(x.Name, category, StringComparison.Ordinal));
            var open = searching || ((definition?.Collapsed ?? false) == toggled.Contains(category));
            result.Add(new PaletteRow(null, category, definition?.DisplayName ?? category, open));
            if (open)
            {
                result.AddRange(shown.Where(x => String.Equals(x.Category, category, StringComparison.Ordinal)).Select(RowOf));
            }
        }

        rows = result;
    }

    private bool IsListed(string? category) =>
        (Categories is null) || ((category is not null) && Categories.Contains(category, StringComparer.Ordinal));

    private static PaletteRow RowOf(PaletteEntry entry) => new(entry, entry.Category, entry.Label, true);

    private static DiagramSnapshot? SnapshotOf(MusselDiagramView view, string? type, string? item)
    {
        if (type is not null)
        {
            return view.Diagram.Index.FindBoxType(type) is { } boxType ? view.PreviewOf(boxType) : null;
        }

        return (item is not null) && (view.FindPaletteItem(item) is { } found) ? view.ContentOf(found).Snapshot : null;
    }

    private static PaletteGlyph GlyphOf(MusselDiagramView view, PaletteEntry entry)
    {
        var index = view.RenderContext.Index;
        if (entry.Type is { } type)
        {
            var look = index.LookOf(type);
            return new PaletteGlyph(IconOf(view, look.Icon), look.Shape, look.Path, Svg.PreviewRadius(index.RadiusOf(type), type.Size), Svg.ShapeStyle(look.Fill, look.Stroke), Svg.PreviewBox(type.Size), null);
        }

        List<DiagramBox> roots = [.. (view.ContentOf(entry.Item!).Content?.Elements ?? []).OfType<DiagramBox>().Where(static x => (x.ParentId is null) && (x is not DiagramGroup { Kind: DiagramGroupKind.Overlay }))];
        if (roots is not [var box])
        {
            return new PaletteGlyph(null, DiagramShape.Rectangle, null, 0, null, Svg.PreviewBox(default), roots.Count == 0 ? null : Svg.Outline(roots.Select(index.ShownBounds)));
        }

        var bounds = index.ShownBounds(box);
        var size = new DiagramSize(bounds.Width, bounds.Height);
        var own = index.FindBoxType(box) is { } boxType ? index.LookOf(boxType) : null;
        return new PaletteGlyph(IconOf(view, box.Icon ?? own?.Icon), index.ShapeOf(box), own?.Path, Svg.PreviewRadius(index.RadiusOf(box), size), Svg.ShapeStyle(box.Look?.Fill ?? own?.Fill, box.Look?.Stroke ?? own?.Stroke), Svg.PreviewBox(size), null);
    }

    private static string? IconOf(MusselDiagramView view, string? reference) =>
        (reference is not null) && (view.RenderContext.FindIconId(reference) is not null) ? reference : null;

    private bool IsPlacing(MusselDiagramView view, PaletteEntry entry)
    {
        if (Disabled || (view.CurrentTool != DiagramTool.Place))
        {
            return false;
        }

        return entry.Item is { } item
            ? String.Equals(view.CurrentPlacingItem?.Id, item.Id, StringComparison.Ordinal)
            : (view.CurrentPlacingItem is null) && String.Equals(view.CurrentPlacingType, entry.Type!.Name, StringComparison.Ordinal);
    }

    private static string TitleOf(MusselDiagramView view, PaletteEntry entry)
    {
        List<string> lines = [entry.Label];
        if (!String.IsNullOrWhiteSpace(entry.Description))
        {
            lines.Add(entry.Description);
        }

        if (entry.Item is { } item)
        {
            lines.AddRange(view.ContentOf(item).MissingTypes.Select(x => view.Options.Issue(DiagramIssueKind.UnregisteredType, [x])));
        }

        return String.Join('\n', lines);
    }

    private static string Number(double value) => Svg.Number(value);

    private static string DiamondPoints(DiagramRect box) =>
        $"12,{Svg.Number(box.Y)} {Svg.Number(box.Right)},12 12,{Svg.Number(box.Bottom)} {Svg.Number(box.X)},12";

    private static string PathTransform(DiagramRect box) =>
        $"translate({Svg.Number(box.X)} {Svg.Number(box.Y)}) scale({Svg.Number(box.Width)} {Svg.Number(box.Height)})";

    private sealed record PaletteRow(PaletteEntry? Entry, string? Category, string Label, bool Open);

    private sealed record PaletteGlyph(string? Icon, DiagramShape Shape, string? Path, double Radius, string? Style, DiagramRect Box, string? Outline);

    private sealed record Preview(DiagramSnapshot Snapshot, int Sequence);
}
