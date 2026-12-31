namespace MusselDiagram.E2ETests;

using System.Text;
using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class ScopeE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private SamplePage? opened;

    public static TheoryData<string> Modes => ["server", "wasm"];

    private ILocator Nodes => opened!.View.Locator("g.mussel-diagram-node");

    private ILocator Links => opened!.View.Locator("g.mussel-diagram-link");

    private ILocator Canvas => opened!.View.Locator("svg.mussel-diagram-canvas");

    private ILocator Path => opened!.Page.Locator(".diagram-path button");

    public async ValueTask DisposeAsync()
    {
        if (opened is not null)
        {
            await opened.DisposeAsync().ConfigureAwait(true);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AGroupIsEnteredAndLeftWithTheKeys(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await Expect(Nodes).ToHaveCountAsync(13);
        var before = await TransformAsync();

        await EnterAsync();

        await Expect(Nodes).ToHaveCountAsync(3);
        await Expect(opened.View.Locator("g.mussel-diagram-group")).ToHaveCountAsync(0);
        await Expect(Links).ToHaveCountAsync(0);
        await Expect(Path).ToHaveTextAsync(["全体", "枠", "グループ", "点線グループ 1"]);
        await Expect(Canvas.Locator("> g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"scale\(1\)$"));

        await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']").ClickAsync();
        await ClickAsync(320, 330);
        await Expect(Nodes).ToHaveCountAsync(4);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Control+d");
        await Expect(Nodes).ToHaveCountAsync(5);
        await opened.Page.Keyboard.PressAsync("Control+a");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveCountAsync(5);

        await opened.Page.Keyboard.PressAsync("Control+Shift+Home");
        await Expect(opened.View.Locator("[data-selected][data-id]")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("g.mussel-diagram-group[data-id='left'][data-selected]")).ToHaveCountAsync(1);
        await Expect(Path).ToHaveCountAsync(3);
        await Path.First.ClickAsync();
        await Expect(Path).ToHaveCountAsync(0);
        await Expect(Nodes).ToHaveCountAsync(15);
        await Expect(Canvas.Locator("> g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", before);
        await ClickAsync(230, 112);
        await opened.Page.Keyboard.PressAsync("Delete");
        await Expect(Nodes).ToHaveCountAsync(10);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ElementsAreMovedAndConnectedInAGroup(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await EnterAsync();
        await Expect(Nodes).ToHaveCountAsync(3);
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var place = await node.GetAttributeAsync("transform") ?? string.Empty;

        await DragAsync(await CenterAsync("star1"), 40, 60);
        await Expect(node).Not.ToHaveAttributeAsync("transform", place);
        await Expect(Nodes).ToHaveCountAsync(3);

        await opened.Page.Locator("[data-tool='connect']").ClickAsync();
        var (from, to) = (await CenterAsync("star1"), await CenterAsync("star2"));
        await DragAsync(from, to.X - from.X, to.Y - from.Y);
        await Expect(Links).ToHaveCountAsync(1);
        await Path.First.ClickAsync();
        await Expect(Links).ToHaveCountAsync(11);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task OnlyTheRelatedElementsAreShownAndExported(string mode)
    {
        opened = await app.OpenAsync("lineage", mode);
        await Expect(Nodes).ToHaveCountAsync(13);
        await opened.View.Locator("g.mussel-diagram-node[data-id='orders']").ClickAsync(new() { Position = new() { X = 40, Y = 8 } });
        await Expect(Canvas).ToHaveAttributeAsync("data-highlighting", string.Empty);

        await opened.Page.Locator("[data-action='related-only']").ClickAsync();
        await Expect(Nodes).ToHaveCountAsync(12);
        await Expect(opened.View.Locator("[data-id='order_items']")).ToHaveCountAsync(0);
        await Expect(Links).ToHaveCountAsync(33);
        await opened.View.FocusAsync();
        await opened.Page.Keyboard.PressAsync("Control+a");
        await Expect(Nodes).ToHaveCountAsync(13);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveCountAsync(12);

        await opened.View.Locator("g.mussel-diagram-node[data-id='orders']").ClickAsync(new() { Position = new() { X = 40, Y = 8 } });
        await Expect(Nodes).ToHaveCountAsync(12);
        await opened.Page.Keyboard.PressAsync("Control+Shift+H");
        var svg = await ExportAsync();
        Assert.Contains("sales-dashboard", svg, StringComparison.Ordinal);
        Assert.DoesNotContain("order_items", svg, StringComparison.Ordinal);
        Assert.DoesNotContain("data-highlight", svg, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AButtonOfANodeRunsTheAppWithoutSelecting(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var button = opened.View.Locator("g.mussel-diagram-node[data-id='start'] .mussel-diagram-button");
        await Expect(button).ToHaveCountAsync(1);
        await Expect(opened.View.Locator(".mussel-diagram-button")).ToHaveCountAsync(1);
        Assert.DoesNotContain("mussel-diagram-button\"", await ExportAsync(), StringComparison.Ordinal);

        await button.ClickAsync();

        await Expect(opened.View.Locator(".mussel-diagram-badge-set[data-for='start']")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("[data-id][data-selected]")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ATargetIsPickedInTheView(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        await opened.View.Locator("g.mussel-diagram-node[data-id='fetch']").ClickAsync();
        await Expect(Links).ToHaveCountAsync(7);
        var pick = opened.Page.Locator("[data-action='pick-target']");

        await pick.ClickAsync();
        await Expect(Canvas).ToHaveAttributeAsync("data-picking", string.Empty);
        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(Canvas).Not.ToHaveAttributeAsync("data-picking", string.Empty);

        await pick.ClickAsync();
        await Expect(Canvas).ToHaveAttributeAsync("data-picking", string.Empty);
        await opened.View.Locator("g.mussel-diagram-node[data-id='model']").ClickAsync();
        await Expect(Canvas).ToHaveAttributeAsync("data-picking", string.Empty);
        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(Canvas).Not.ToHaveAttributeAsync("data-picking", string.Empty);
        await Expect(Links).ToHaveCountAsync(7);

        await pick.ClickAsync();
        await Expect(Canvas).ToHaveAttributeAsync("data-picking", string.Empty);
        await opened.View.Locator("g.mussel-diagram-node[data-id='agent']").ClickAsync();
        await Expect(Links).ToHaveCountAsync(8);
        await Expect(Canvas).Not.ToHaveAttributeAsync("data-picking", string.Empty);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveAttributeAsync("data-id", "fetch");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheKindsOfThePortsColorTheLinksAndTheLinkThatIsDrawn(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var line = Links.Locator("> .mussel-diagram-link-line");
        await Expect(opened.View.Locator("g.mussel-diagram-link[data-id='agent-model'] .mussel-diagram-link-line").First).ToHaveCSSAsync("stroke", "rgb(168, 85, 247)");
        await Expect(opened.View.Locator("g.mussel-diagram-link[data-id='agent-stock'] .mussel-diagram-link-line").First).ToHaveCSSAsync("stroke", "rgb(13, 148, 136)");
        var port = opened.View.Locator("g.mussel-diagram-node[data-id='agent'] .mussel-diagram-port[data-port='tools']");
        await Expect(port).ToHaveCSSAsync("stroke", "rgb(13, 148, 136)");

        var box = await SamplePage.BoxOfAsync(port);
        await opened.Page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(box.X + 30, box.Y + 40, new() { Steps = 5 });
        await Expect(opened.View.Locator(".mussel-diagram-preview-link").First).ToHaveCSSAsync("stroke", "rgb(13, 148, 136)");
        await opened.Page.Keyboard.PressAsync("Escape");
        await opened.Page.Mouse.UpAsync();
        Assert.True(await line.CountAsync() >= 7);
    }

    private async Task EnterAsync()
    {
        await ClickAsync(230, 112).ConfigureAwait(true);
        await Expect(opened!.View.Locator("g.mussel-diagram-group[data-id='left'][data-selected]")).ToHaveCountAsync(1).ConfigureAwait(true);
        await opened.Page.Keyboard.PressAsync("Control+Shift+End").ConfigureAwait(true);
        await Expect(Path).ToHaveCountAsync(4).ConfigureAwait(true);
    }

    private async Task ClickAsync(double x, double y)
    {
        var (left, top) = await opened!.PointAsync(x, y).ConfigureAwait(true);
        await opened.Page.Mouse.ClickAsync(left, top).ConfigureAwait(true);
    }

    private async Task DragAsync((float X, float Y) from, float x, float y)
    {
        await opened!.Page.Mouse.MoveAsync(from.X, from.Y).ConfigureAwait(true);
        await opened.Page.Mouse.DownAsync().ConfigureAwait(true);
        await opened.Page.Mouse.MoveAsync(from.X + x, from.Y + y, new() { Steps = 8 }).ConfigureAwait(true);
        await opened.Page.Mouse.UpAsync().ConfigureAwait(true);
    }

    private async Task<(float X, float Y)> CenterAsync(string id)
    {
        var box = await SamplePage.BoxOfAsync(opened!.View.Locator($"g.mussel-diagram-node[data-id='{id}'] > .mussel-diagram-icon, g.mussel-diagram-node[data-id='{id}'] > .mussel-diagram-shape").First).ConfigureAwait(true);
        return (box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    private async Task<string> TransformAsync() =>
        await Canvas.Locator("> g.mussel-diagram-viewport").GetAttributeAsync("transform").ConfigureAwait(true) ?? string.Empty;

    private async Task<string> ExportAsync()
    {
        var page = opened!.Page;
        await page.Locator("[data-action='export-menu'] button").First.ClickAsync().ConfigureAwait(true);
        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Menuitem, new() { Name = "SVG", Exact = true }).ClickAsync()).ConfigureAwait(true);
        return Encoding.UTF8.GetString(await File.ReadAllBytesAsync(await download.PathAsync().ConfigureAwait(true)).ConfigureAwait(true));
    }
}
