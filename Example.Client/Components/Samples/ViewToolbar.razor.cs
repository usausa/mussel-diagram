namespace Example.Client.Components.Samples;

using System.Collections.Immutable;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

using MudBlazor;

public sealed partial class ViewToolbar
{
    private const long MaxOpenSize = 64L * 1024 * 1024;

    private static readonly double[] Levels = [0.25, 0.5, 0.75, 1, 1.5, 2, 4];

    private static readonly DiagramLayeredLayout LayeredDown = new();

    private static readonly DiagramLayeredLayout LayeredRight = new() { Direction = DiagramLayoutDirection.Right };

    private static readonly DiagramTreeLayout TreeDown = new();

    private static readonly DiagramTreeLayout TreeRight = new() { Direction = DiagramLayoutDirection.Right };

    private static readonly DiagramForceLayout Force = new();

    private static readonly CircleLayout Circle = new();

    private string? message;

    private bool embed = true;

    private InputFile? picker;

    private enum ExportRange
    {
        All,
        Selection,
        Visible
    }

    [Parameter]
    public MusselDiagramView? View { get; set; }

    [Parameter]
    public bool ReadOnly { get; set; }

    [Parameter]
    public DiagramTool Tool { get; set; }

    [Parameter]
    public EventCallback<DiagramTool> ToolChanged { get; set; }

    [Parameter]
    public DiagramBackgroundDragMode Mode { get; set; }

    [Parameter]
    public EventCallback<DiagramBackgroundDragMode> ModeChanged { get; set; }

    [Parameter]
    public bool SnapToElements { get; set; }

    [Parameter]
    public EventCallback<bool> SnapToElementsChanged { get; set; }

    [Parameter]
    public bool ToolLocked { get; set; }

    [Parameter]
    public EventCallback<bool> ToolLockedChanged { get; set; }

    [Parameter]
    public double Zoom { get; set; } = 1;

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Inject]
    private IJSRuntime Runtime { get; set; } = default!;

    private string ZoomText => String.Create(CultureInfo.InvariantCulture, $"{Math.Round(Zoom * 100)}%");

    private bool EditDisabled => ReadOnly || (View is null) || View.ReadOnly;

    private bool HasSelection => View?.SelectedIds.Count > 0;

    private ExportRange Range
    {
        get => (field == ExportRange.Selection) && !HasSelection ? ExportRange.All : field;
        set;
    }

    private string EmbedIcon => embed ? Icons.Material.Filled.CheckBox : Icons.Material.Filled.CheckBoxOutlineBlank;

    private static string Percent(double level) => String.Create(CultureInfo.InvariantCulture, $"{level * 100}%");

    private static Color ColorOf(bool pressed) => pressed ? Color.Primary : Color.Default;

    private static string PressedOf(bool pressed) => pressed ? "true" : "false";

    private bool Selects(DiagramBackgroundDragMode mode) => (Tool == DiagramTool.Select) && (mode == Mode);

    private Task PanAsync() => ToolChanged.InvokeAsync(DiagramTool.Pan);

    private Task ConnectAsync() => ToolChanged.InvokeAsync(DiagramTool.Connect);

    private Task ToggleSnapAsync() => SnapToElementsChanged.InvokeAsync(!SnapToElements);

    private Task ToggleToolLockAsync() => ToolLockedChanged.InvokeAsync(!ToolLocked);

    private async Task SelectAsync(DiagramBackgroundDragMode mode)
    {
        await ToolChanged.InvokeAsync(DiagramTool.Select);
        await ModeChanged.InvokeAsync(mode);
    }

    private Task ExecuteAsync(string command) => View?.Commands.ExecuteAsync(command) ?? Task.CompletedTask;

    private async Task ArrangeAsync(IDiagramLayout? layout)
    {
        if (View is not { } view)
        {
            return;
        }

        var result = await view.Diagram.ArrangeAsync(layout);
        message = result.Outcome switch
        {
            DiagramArrangeOutcome.Changed => "レイアウト中に図が変更されました。再実行してください。",
            DiagramArrangeOutcome.Failed => result.Error ?? "レイアウトできませんでした。",
            _ => null
        };
        if (result.Outcome == DiagramArrangeOutcome.Arranged)
        {
            await view.ZoomToFitAsync();
        }
    }

    private Task SetZoomAsync(double level) => View?.SetViewportAsync(level, View.Center) ?? Task.CompletedTask;

    private string RangeIcon(ExportRange value) =>
        Range == value ? Icons.Material.Filled.RadioButtonChecked : Icons.Material.Filled.RadioButtonUnchecked;

    private void ChooseRange(ExportRange value) => Range = value;

    private void ToggleEmbed() => embed = !embed;

    private ImmutableArray<string> ExportIds(MusselDiagramView view) =>
        Range == ExportRange.Selection ? [.. view.SelectedIds] : [];

    private DiagramRect? ExportBounds(MusselDiagramView view) =>
        Range == ExportRange.Visible ? view.Viewport?.VisibleBounds : null;

    private double ExportScale(MusselDiagramView view) =>
        (Range == ExportRange.Visible) && (view.Viewport is { } viewport) ? viewport.Zoom * 2 : 2;

    private Task ExportSvgAsync() =>
        ExportAsync(view => view.ExportSvgAsync(new DiagramSvgExportOptions { IncludeOverlays = true, EmbedFonts = true, EmbedDiagram = embed, ElementIds = ExportIds(view), Bounds = ExportBounds(view) }), "diagram.svg", "image/svg+xml");

    private Task ExportImageAsync(DiagramImageFormat format)
    {
        var png = format == DiagramImageFormat.Png;
        return ExportAsync(view => view.ExportImageAsync(new DiagramImageExportOptions { Format = format, Scale = ExportScale(view), IncludeOverlays = true, EmbedDiagram = embed, ElementIds = ExportIds(view), Bounds = ExportBounds(view) }), png ? "diagram.png" : "diagram.jpg", png ? "image/png" : "image/jpeg");
    }

    private async Task PickAsync()
    {
        if (picker?.Element is not { } element)
        {
            return;
        }

        try
        {
            await using var module = await Runtime.InvokeAsync<IJSObjectReference>("import", "./js/pick.js");
            await module.InvokeVoidAsync("pick", element);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    private async Task OpenAsync(InputFileChangeEventArgs e)
    {
        if ((View is not { } view) || (e.FileCount == 0))
        {
            return;
        }

        if (e.File.Size > MaxOpenSize)
        {
            message = String.Create(CultureInfo.InvariantCulture, $"{MaxOpenSize / (1024 * 1024)} MB を超えるファイルは開けません。");
            return;
        }

        try
        {
            await using (var source = e.File.OpenReadStream(MaxOpenSize))
            {
                var issues = await view.Diagram.LoadAsync(source);
                message = issues.IsDefaultOrEmpty ? null : String.Create(CultureInfo.InvariantCulture, $"開くときに {issues.Length} 件の問題を修正しました。");
            }

            await view.ZoomToFitAsync();
        }
        catch (DiagramException)
        {
            message = "図のデータを読み込めませんでした。";
        }
    }

    private async Task ExportAsync(Func<MusselDiagramView, Task<DiagramExportResult>> export, string name, string type)
    {
        if (View is not { } view)
        {
            return;
        }

        try
        {
            await DownloadAsync(await export(view), name, type);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException)
        {
            message = "エクスポートできませんでした。";
        }
    }

    private async Task DownloadAsync(DiagramExportResult result, string name, string type)
    {
        message = result switch
        {
            { Error: { } error } => error.Message ?? "エクスポートできませんでした。",
            { Content: null } => "エクスポートする要素がありません。",
            { Issues.IsDefaultOrEmpty: false } => "一部の画像を埋め込めませんでした。",
            _ => null
        };
        if (result.Content is not { } content)
        {
            return;
        }

        await using (content)
        {
            using var stream = new DotNetStreamReference(content, true);
            try
            {
                await using var module = await Runtime.InvokeAsync<IJSObjectReference>("import", "./js/download.js");
                await module.InvokeVoidAsync("download", name, type, stream);
            }
            catch (JSDisconnectedException)
            {
            }
        }
    }
}
