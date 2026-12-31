namespace Example.Client.Components.Pages;

using System.Collections.Immutable;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

public sealed partial class HomePage
{
    private const long MaxImageSize = 2L * 1024 * 1024;

    private const int MaxTitleLength = 12;

    private const int MaxNoteLength = 20;

    private static readonly string[] RootCommands = [DiagramCommands.EnterGroup, DiagramCommands.ExitGroup];

    private readonly Diagram diagram = SampleDiagrams.CreateBasic();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private bool snapToElements = true;

    private bool toolLocked;

    private string? message;

    private string? root;

    private ImmutableArray<DiagramPaletteItem> items = SampleDiagrams.PaletteItems;

    private double zoom = 1;

    private IReadOnlyList<string> selection = [];

    private List<DiagramBox> Path => (root is not null) && (diagram.Find(root) is DiagramGroup group) ? [.. diagram.Snapshot.GetAncestors(root).Reverse(), group] : [];

    private bool CanRegister => view?.Commands[DiagramCommands.Copy].IsEnabled ?? false;

    [SupplyParameterFromQuery]
    public bool Wait { get; set; }

    [SupplyParameterFromQuery]
    public bool Pan { get; set; }

    [SupplyParameterFromQuery]
    public bool BackgroundPan { get; set; }

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    protected override void OnInitialized()
    {
        tool = Pan ? DiagramTool.Pan : DiagramTool.Select;
        dragMode = BackgroundPan ? DiagramBackgroundDragMode.Pan : DiagramBackgroundDragMode.BoxSelect;
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender)
        {
            StateHasChanged();
        }
    }

    private static void OnMoving(DiagramMovingEventArgs e)
    {
        if (e.ElementIds.Contains("pin"))
        {
            e.Cancel = true;
            e.Reason = "ピンは移動できません";
        }
    }

    private static DiagramNode Card(string title, string? note)
    {
        var card = new DiagramNode { Type = "card", Bounds = new DiagramRect(0, 0, 160, 60), Label = Shorten(title, MaxTitleLength) };
        return note is null ? card : card with { Texts = card.Texts.Add("note", Shorten(note, MaxNoteLength)) };
    }

    private static string Shorten(string text, int length)
    {
        var line = text.Trim().Split('\n')[0].TrimEnd();
        return line.Length > length ? line[..length] + "…" : line;
    }

    private static async Task<DiagramNode> PictureAsync(IBrowserFile file)
    {
        await using var source = file.OpenReadStream(MaxImageSize);
        using var content = new MemoryStream();
        await source.CopyToAsync(content);
        return new DiagramNode
        {
            Type = "picture",
            Bounds = new DiagramRect(0, 0, 160, 120),
            Label = file.Name,
            Icon = $"data:{file.ContentType};base64,{Convert.ToBase64String(content.GetBuffer(), 0, (int)content.Length)}"
        };
    }

    private void Register()
    {
        if (view?.CreatePaletteItem($"項目 {items.Length + 1}") is { } item)
        {
            items = items.Add(item with { Name = item.Elements.OfType<DiagramBox>().Select(static x => x.Label).FirstOrDefault(static x => !String.IsNullOrEmpty(x)) ?? item.Name, Category = "registered" });
        }
    }

    private async Task ReceiveAsync(DiagramExternalDataEventArgs e)
    {
        message = null;
        var nodes = new List<DiagramNode>();
        try
        {
            foreach (var file in e.Files)
            {
                if (!file.ContentType.StartsWith("image/", StringComparison.Ordinal))
                {
                    message = "画像以外のファイルは配置できません。";
                }
                else if (file.Size > MaxImageSize)
                {
                    message = "2 MB を超える画像は配置できません。";
                }
                else
                {
                    nodes.Add(await PictureAsync(file));
                }
            }

            if ((e.Files.Count == 0) && (e.Url is { } url))
            {
                nodes.Add(Card(url.Host, url.AbsoluteUri));
            }
            else if ((e.Files.Count == 0) && e.HasText)
            {
                nodes.Add(Card(await e.ReadTextAsync(), null));
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentOutOfRangeException)
        {
            message = "データを読み込めませんでした。";
        }

        if ((nodes.Count > 0) && (view is not null))
        {
            await view.PlaceAsync(nodes.Select(static (x, i) => x with { Bounds = x.Bounds with { X = i * (x.Bounds.Width + 20) } }), e.Position);
        }
    }

    private void OnSelectionChanged(IReadOnlyList<string> ids) => selection = ids;

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
