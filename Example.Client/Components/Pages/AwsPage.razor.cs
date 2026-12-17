namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

using MudBlazor;

public sealed partial class AwsPage
{
    private const long MaxPackageSize = 256L * 1024 * 1024;

    private readonly Diagram diagram = AwsDiagrams.CreateSample(AwsDiagrams.CreateSchema(null));

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private DiagramIconSet? icons;

    private string list = AwsInventory.Sample;

    private bool listOpen;

    private string? message;

    private Severity severity = Severity.Warning;

    [Inject]
    private IAwsIconPackage Package { get; set; } = default!;

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && (view is not null))
        {
            StateHasChanged();
            await view.ZoomToFitAsync();
            var paths = await Package.ListAsync(CancellationToken.None);
            if (paths.Count > 0)
            {
                Apply(DiagramIconImport.FromFiles(paths, Package.ReadAsync, AwsDiagrams.Prefix, AwsDiagrams.Map), 0);
                StateHasChanged();
            }
        }
    }

    private async Task ImportAsync(InputFileChangeEventArgs e)
    {
        if (e.FileCount == 0)
        {
            return;
        }

        message = null;
        severity = Severity.Warning;
        if (e.File.Size > MaxPackageSize)
        {
            message = String.Create(CultureInfo.InvariantCulture, $"{MaxPackageSize / (1024 * 1024)} MB を超える zip は読み込めません。");
            return;
        }

        try
        {
            using var buffer = new MemoryStream();
            var source = e.File.OpenReadStream(MaxPackageSize);
            await using (source.ConfigureAwait(true))
            {
                await source.CopyToAsync(buffer).ConfigureAwait(true);
            }

            buffer.Position = 0;
            var result = DiagramIconImport.FromZip(buffer, AwsDiagrams.Prefix, AwsDiagrams.Map);
            if (result.IconSet.Icons.IsEmpty)
            {
                message = "この zip には使えるアイコンがありません。";
                return;
            }

            Apply(result.IconSet, result.Issues.Length);
        }
        catch (DiagramException)
        {
            message = "zip ファイルとして読めませんでした。";
        }
    }

    private void Apply(DiagramIconSet next, int issues)
    {
        var previous = icons;
        icons = next;
        diagram.Schema = AwsDiagrams.CreateSchema(next);
        var notes = new List<string>();
        var warning = issues > 0;
        if (previous is null)
        {
            var missing = AwsDiagrams.CountMissing(diagram.Snapshot, next);
            if (missing > 0)
            {
                notes.Add(String.Create(CultureInfo.InvariantCulture, $"パッケージにないアイコンを使う要素が {missing} 個あります。"));
                warning = true;
            }
        }
        else
        {
            var changes = DiagramIconImport.Compare(previous, next);
            notes.Add(changes.Added.IsEmpty && changes.Removed.IsEmpty
                ? "アイコンの増減はありません。"
                : String.Create(CultureInfo.InvariantCulture, $"アイコンが {changes.Added.Length} 個足され、{changes.Removed.Length} 個消えました。"));
            if (!changes.Removed.IsEmpty)
            {
                var affected = AwsDiagrams.CountUsing(diagram.Snapshot, changes.Removed);
                notes.Add(affected > 0 ? String.Create(CultureInfo.InvariantCulture, $"消えたアイコンを使う要素が {affected} 個あります。") : "消えたアイコンを使う要素はありません。");
                warning |= affected > 0;
            }
        }

        if (issues > 0)
        {
            notes.Add(String.Create(CultureInfo.InvariantCulture, $"アイコンの取り込みで {issues} 件の問題がありました。"));
        }

        message = notes.Count > 0 ? String.Concat(notes) : null;
        severity = warning ? Severity.Warning : Severity.Info;
    }

    private void Renumber() => AwsDiagrams.Renumber(diagram);

    private Task PlaceVpcAsync() => view?.PlaceAsync(AwsDiagrams.CreateVpcTemplate()) ?? Task.CompletedTask;

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
