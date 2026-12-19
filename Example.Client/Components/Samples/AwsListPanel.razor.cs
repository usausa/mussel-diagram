namespace Example.Client.Components.Samples;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

public sealed partial class AwsListPanel
{
    private const int MaxText = 10000;

    private const long MaxFileSize = 4L * 1024 * 1024;

    private string? message;

    [Parameter]
    public MusselDiagramView? View { get; set; }

    [Parameter]
    public string Text { get; set; } = string.Empty;

    [Parameter]
    public EventCallback<string> TextChanged { get; set; }

    private Task OnTextChangedAsync(ChangeEventArgs e) => TextChanged.InvokeAsync(e.Value as string ?? string.Empty);

    private async Task ReadAsync(InputFileChangeEventArgs e)
    {
        if (e.FileCount == 0)
        {
            return;
        }

        if (e.File.Size > MaxFileSize)
        {
            message = String.Create(CultureInfo.InvariantCulture, $"{MaxFileSize / (1024 * 1024)} MB を超えるファイルは読めません。");
            return;
        }

        using var reader = new StreamReader(e.File.OpenReadStream(MaxFileSize));
        await CreateAsync(await reader.ReadToEndAsync());
    }

    private async Task CreateAsync(string text)
    {
        if (View is not { } view)
        {
            return;
        }

        if (AwsInventory.Read(text) is not { Count: > 0 } list)
        {
            message = "一覧を読めませんでした。資源を並べた JSON の配列にしてください。長い一覧はファイルから読めます。";
            return;
        }

        var (next, mistakes) = await AwsInventory.CreateAsync(list, view.Diagram.Schema);
        AwsInventory.Replace(view.Diagram, next);
        message = mistakes > 0 ? String.Create(CultureInfo.InvariantCulture, $"一覧に誤りが {mistakes} 件あります。存在しない ID を参照する所属関係や接続は除外しました。") : null;
        await view.ZoomToFitAsync();
    }
}
