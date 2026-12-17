namespace MusselDiagram;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramMinimap : IAsyncDisposable
{
    private readonly ViewAttachment attachment = new("attachMinimap");

    private ElementReference root;

    [Parameter]
    [EditorRequired]
    public MusselDiagramView? View { get; set; }

    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject]
    private IJSRuntime Runtime { get; set; } = default!;

    private string RootClass => AdditionalAttributes?.GetValueOrDefault("class") is { } extra ? $"mussel-diagram-minimap {extra}" : "mussel-diagram-minimap";

    public async ValueTask DisposeAsync() => await attachment.DisposeAsync().ConfigureAwait(true);

    protected override Task OnAfterRenderAsync(bool firstRender) =>
        attachment.AttachAsync(Runtime, () => View is { } view ? (root, view.Root) : null);
}
