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

    private string query = string.Empty;

    private bool recentClosed;

    private bool disposed;

    [Parameter]
    [EditorRequired]
    public MusselDiagramView? View { get; set; }

    [Parameter]
    public IReadOnlyList<string>? Categories { get; set; }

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
    }

    protected override void OnParametersSet()
    {
        Follow(View);
        Subscribe(View?.Diagram);
        Build();
    }

    protected override Task OnAfterRenderAsync(bool firstRender) =>
        attachment.AttachAsync(Runtime, () => View is { } view ? (root, view.Root) : null);

    private static RenderFragment PaletteIconOf(MusselDiagramView view, string icon) => builder =>
    {
        builder.OpenComponent<PaletteIcon>(0);
        builder.AddComponentParameter(1, nameof(PaletteIcon.View), view);
        builder.AddComponentParameter(2, nameof(PaletteIcon.Icon), icon);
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
        }

        followed = view;
        if (view is not null)
        {
            view.DiagramReplaced += OnDiagramReplaced;
            view.RecentUpdated += OnChanged;
        }
    }

    private void OnChanged(object? sender, EventArgs e) =>
        _ = InvokeAsync(() =>
        {
            Build();
            StateHasChanged();
        });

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
        var types = TypeSearch.PaletteTypes(diagram.Snapshot, index)
            .Where(x => (Categories is null) || ((x.Category is not null) && Categories.Contains(x.Category, StringComparer.Ordinal)))
            .ToList();
        var searching = query.Trim().Length > 0;
        var shown = searching ? TypeSearch.Search(types, query, index, view.SearchNormalizer) : types;
        var result = new List<PaletteRow>();
        foreach (var type in shown.Where(static x => x.Category is null))
        {
            result.Add(Item(type));
        }

        var categories = TypeSearch.OrderCategories(shown, index);
        if (!searching && (categories.Count > 0))
        {
            var recent = view.Recent.Select(name => types.Find(x => String.Equals(x.Name, name, StringComparison.Ordinal))).OfType<DiagramBoxType>().ToList();
            if (recent.Count > 0)
            {
                result.Add(new PaletteRow(null, null, view.Options.RecentTypes, null, !recentClosed, DiagramShape.Rectangle, null, 0, null, default));
                if (!recentClosed)
                {
                    result.AddRange(recent.Select(Item));
                }
            }
        }

        foreach (var category in categories)
        {
            var definition = index.Schema.Categories.FirstOrDefault(x => String.Equals(x.Name, category, StringComparison.Ordinal));
            var open = searching || ((definition?.Collapsed ?? false) == toggled.Contains(category));
            result.Add(new PaletteRow(null, category, definition?.DisplayName ?? category, null, open, DiagramShape.Rectangle, null, 0, null, default));
            if (open)
            {
                result.AddRange(shown.Where(x => String.Equals(x.Category, category, StringComparison.Ordinal)).Select(Item));
            }
        }

        rows = result;

        PaletteRow Item(DiagramBoxType type)
        {
            var look = view.RenderContext.Index.LookOf(type);
            var icon = (look.Icon is { } reference) && (view.RenderContext.FindIconId(reference) is not null) ? reference : null;
            return new(type, type.Category, type.DisplayName ?? type.Name, icon, true, look.Shape, look.Path, Svg.PreviewRadius(index.RadiusOf(type), type.Size), Svg.ShapeStyle(look.Fill, look.Stroke), Svg.PreviewBox(type.Size));
        }
    }

    private static string TitleOf(PaletteRow row) =>
        String.IsNullOrWhiteSpace(row.Type?.Description) ? row.Label : $"{row.Label}\n{row.Type.Description}";

    private static string Number(double value) => Svg.Number(value);

    private static string DiamondPoints(DiagramRect box) =>
        $"12,{Svg.Number(box.Y)} {Svg.Number(box.Right)},12 12,{Svg.Number(box.Bottom)} {Svg.Number(box.X)},12";

    private static string PathTransform(DiagramRect box) =>
        $"translate({Svg.Number(box.X)} {Svg.Number(box.Y)}) scale({Svg.Number(box.Width)} {Svg.Number(box.Height)})";

    private sealed record PaletteRow(DiagramBoxType? Type, string? Category, string Label, string? Icon, bool Open, DiagramShape Shape, string? Path, double Radius, string? Style, DiagramRect Box);
}
