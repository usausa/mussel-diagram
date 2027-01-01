namespace MusselDiagram.E2ETests;

using System.Text;
using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class ScopeE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private const string Followers =
        """
        {
          "format": "mussel-diagram",
          "version": 1,
          "groups": [
            { "id": "frame", "type": "frame", "x": 20, "y": 20, "width": 760, "height": 420 },
            { "id": "group", "type": "group", "x": 160, "y": 60, "width": 600, "height": 360, "parent": "frame" },
            { "id": "left", "type": "dashed", "label": "点線グループ 1", "x": 180, "y": 100, "width": 270, "height": 300, "parent": "group" }
          ],
          "nodes": [
            { "id": "leader", "type": "rectangle", "x": 200, "y": 150, "width": 100, "height": 60, "parent": "left" },
            { "id": "follower", "type": "rectangle", "x": 200, "y": 250, "width": 100, "height": 60, "parent": "left" },
            { "id": "between", "type": "rectangle", "x": 520, "y": 200, "width": 100, "height": 60, "parent": "group" }
          ],
          "links": [
            { "id": "first", "type": "branch", "source": { "element": "leader" }, "target": { "element": "between" } },
            { "id": "second", "type": "branch", "source": { "element": "between" }, "target": { "element": "follower" } }
          ]
        }
        """;

    private const string Branch =
        """
        {
          "format": "mussel-diagram",
          "version": 1,
          "groups": [{ "id": "group", "type": "group", "x": 400, "y": 40, "width": 300, "height": 300 }],
          "nodes": [
            { "id": "parent", "type": "pin", "x": 40, "y": 160, "width": 48, "height": 48, "collapsed": true },
            { "id": "child", "type": "star", "x": 200, "y": 160, "width": 48, "height": 48 }
          ],
          "links": [{ "id": "link", "type": "branch", "source": { "element": "parent" }, "target": { "element": "child" } }]
        }
        """;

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
        await Expect(Canvas).ToHaveClassAsync(new Regex("mussel-diagram-connect-tool"));
        var (from, to) = (await CenterAsync("star1"), await CenterAsync("star2"));
        await DragAsync(from, to.X - from.X, to.Y - from.Y);
        await Expect(Links).ToHaveCountAsync(1);
        await Path.First.ClickAsync();
        await Expect(Links).ToHaveCountAsync(11);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnElementLinkedToTheOutsideDoesNotSplitALink(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await EnterAsync();
        await opened.Page.Locator("[data-tool='connect']").ClickAsync();
        await Expect(Canvas).ToHaveClassAsync(new Regex("mussel-diagram-connect-tool"));
        var (from, to) = (await CenterAsync("star1"), await CenterAsync("star2"));
        await DragAsync(from, to.X - from.X, to.Y - from.Y);
        await Expect(Links).ToHaveCountAsync(1);
        await opened.Page.Locator("[data-tool='box-select']").ClickAsync();
        await Expect(Canvas).Not.ToHaveClassAsync(new Regex("mussel-diagram-connect-tool"));
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var place = await node.GetAttributeAsync("transform") ?? string.Empty;

        var (x, y) = await CenterAsync("rect");
        await opened.Page.Mouse.MoveAsync(x, y);
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync((from.X + to.X) / 2, (from.Y + to.Y) / 2, new() { Steps = 8 });
        await Expect(node).Not.ToHaveAttributeAsync("transform", place);
        await Expect(opened.View.Locator("[data-split-target]")).ToHaveCountAsync(0);
        var dropped = await node.GetAttributeAsync("transform") ?? string.Empty;
        await opened.Page.Mouse.UpAsync();

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='rect'][data-selected]")).ToHaveCountAsync(1);
        await Path.First.ClickAsync();
        await Expect(Links).ToHaveCountAsync(11);
        await Expect(node).ToHaveAttributeAsync("transform", dropped);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task WhatFollowsThroughAnElementOutsideMovesWithTheDrag(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await Expect(Nodes).ToHaveCountAsync(13);
        var before = await TransformAsync();
        await opened.Page.Locator("[data-action='open-file']").SetInputFilesAsync(new FilePayload { Name = "diagram.json", MimeType = "application/json", Buffer = Encoding.UTF8.GetBytes(Followers) });
        await Expect(Nodes).ToHaveCountAsync(3);
        await Expect(Canvas.Locator("> g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", before);
        await EnterAsync();
        await Expect(Nodes).ToHaveCountAsync(2);
        await Expect(Links).ToHaveCountAsync(0);
        var follower = opened.View.Locator("g.mussel-diagram-node[data-id='follower']");
        var place = await follower.GetAttributeAsync("transform") ?? string.Empty;

        var (x, y) = await CenterAsync("leader");
        await opened.Page.Mouse.MoveAsync(x, y);
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(x + 40, y + 60, new() { Steps = 8 });
        await Expect(follower).Not.ToHaveAttributeAsync("transform", place);
        var dropped = await follower.GetAttributeAsync("transform") ?? string.Empty;
        await opened.Page.Mouse.UpAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='leader'][data-selected]")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Control+Shift+Home");
        await Expect(Nodes).ToHaveCountAsync(3);
        await Expect(follower).ToHaveAttributeAsync("transform", dropped);

        await Expect(opened.View.Locator("g.mussel-diagram-group[data-id='left'][data-selected]")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Control+Shift+End");
        await Expect(Nodes).ToHaveCountAsync(2);
        var (left, top) = await CenterAsync("leader");
        await opened.Page.Mouse.ClickAsync(left, top);
        await opened.Page.Keyboard.PressAsync("ArrowRight");
        await Expect(follower).Not.ToHaveAttributeAsync("transform", dropped);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ACollapsedBranchMovesToTheFrameOfAGroupWithWhatItHides(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await Expect(Nodes).ToHaveCountAsync(13);
        var before = await TransformAsync();
        await opened.Page.Locator("[data-action='open-file']").SetInputFilesAsync(new FilePayload { Name = "diagram.json", MimeType = "application/json", Buffer = Encoding.UTF8.GetBytes(Branch) });
        await Expect(Nodes).ToHaveCountAsync(1);
        await Expect(Canvas.Locator("> g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", before);
        var parent = opened.View.Locator("g.mussel-diagram-node[data-id='parent']");
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='group']");
        var place = await parent.GetAttributeAsync("transform") ?? string.Empty;
        var frame = await SamplePage.BoxOfAsync(group.Locator("> .mussel-diagram-shape").First);

        var (x, y) = await CenterAsync("parent");
        await opened.Page.Mouse.MoveAsync(x, y);
        await opened.Page.Keyboard.DownAsync("Alt");
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(frame.X - 4, frame.Y + (frame.Height * 0.7f), new() { Steps = 8 });
        await Expect(parent).Not.ToHaveAttributeAsync("transform", place);
        await Expect(group).Not.ToHaveAttributeAsync("data-drop-target", string.Empty);
        await opened.Page.Mouse.UpAsync();
        await opened.Page.Keyboard.UpAsync("Alt");

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='parent'][data-selected]")).ToHaveCountAsync(1);
        await Expect(Nodes).ToHaveCountAsync(1);
        await parent.Locator("> .mussel-diagram-collapse > circle").ClickAsync();
        await Expect(Nodes).ToHaveCountAsync(2);
        var (moved, top) = await CenterAsync("parent");
        var (child, level) = await CenterAsync("child");
        Assert.InRange(moved, frame.X - 6, frame.X - 2);
        Assert.InRange(child - moved, ((frame.Width / 300) * 160) - 2, ((frame.Width / 300) * 160) + 2);
        Assert.InRange(level - top, -2, 2);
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
    public async Task NothingIsDraggedInWhileATargetIsPicked(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        await opened.View.Locator("g.mussel-diagram-node[data-id='fetch']").ClickAsync();
        var count = await Nodes.CountAsync();
        await opened.Page.Locator("[data-action='pick-target']").ClickAsync();
        await Expect(Canvas).ToHaveAttributeAsync("data-picking", string.Empty);

        await DragInAsync();
        await Expect(Canvas).ToHaveAttributeAsync("data-picking", string.Empty);
        await Expect(Nodes).ToHaveCountAsync(count);
        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(Canvas).Not.ToHaveAttributeAsync("data-picking", string.Empty);
        await Expect(Nodes).ToHaveCountAsync(count);

        await DragInAsync();
        await Expect(Nodes).ToHaveCountAsync(count + 1);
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

    private async Task DragInAsync()
    {
        var item = await SamplePage.BoxOfAsync(opened!.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='http']")).ConfigureAwait(true);
        var view = await SamplePage.BoxOfAsync(opened.View).ConfigureAwait(true);
        await opened.Page.Mouse.MoveAsync(item.X + (item.Width / 2), item.Y + (item.Height / 2)).ConfigureAwait(true);
        await opened.Page.Mouse.DownAsync().ConfigureAwait(true);
        await opened.Page.Mouse.MoveAsync(view.X + (view.Width / 2), view.Y + view.Height - 80, new() { Steps = 12 }).ConfigureAwait(true);
        await opened.Page.Mouse.UpAsync().ConfigureAwait(true);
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
