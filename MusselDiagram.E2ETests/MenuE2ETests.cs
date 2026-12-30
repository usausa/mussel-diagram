namespace MusselDiagram.E2ETests;

using System.Globalization;
using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class MenuE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private SamplePage? opened;

    public static TheoryData<string> Modes => ["server", "wasm"];

    private ILocator Menu => opened!.Page.Locator(".mud-popover-open .diagram-menu");

    public async ValueTask DisposeAsync()
    {
        if (opened is not null)
        {
            await opened.DisposeAsync().ConfigureAwait(true);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ARightClickSelectsTheElementAndOpensTheMenuThere(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='star1'] > .mussel-diagram-shape");

        await page.Mouse.ClickAsync(x, y, new() { Button = MouseButton.Right });

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'][data-selected]")).ToHaveCountAsync(1);
        await Expect(Menu.Locator("[data-command='Cut']")).ToBeFocusedAsync();
        await opened.Page.WaitForFunctionAsync("() => (document.querySelector('.mud-popover-open .diagram-menu')?.getBoundingClientRect().left ?? -10000) > -1000");
        var box = await Menu.BoundingBoxAsync() ?? throw new InvalidOperationException("The menu is not shown.");
        Assert.InRange(box.X, x - 8, x + 8);
        Assert.InRange(box.Y, y - 8, y + 8);
        await Menu.Locator("[data-command='Delete']").ClickAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1']")).ToHaveCountAsync(0);
        await Expect(opened.Sink).ToBeFocusedAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ARightClickOnTheBackgroundClearsTheSelectionAndPastesThere(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await ClickAsync("g.mussel-diagram-node[data-id='star1'] > .mussel-diagram-shape");
        await page.Keyboard.PressAsync("Control+C");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var (x, y) = (view.X + 700, view.Y + 470);

        await page.Mouse.ClickAsync(x, y, new() { Button = MouseButton.Right });

        await Expect(opened.View.Locator("[data-selected]")).ToHaveCountAsync(0);
        await Expect(Menu.Locator("[data-command='Cut']")).ToHaveCountAsync(0);
        var paste = Menu.Locator("[data-command='Paste']");
        await Expect(paste).ToHaveTextAsync(new Regex("ここに貼り付け"));
        await paste.ClickAsync();
        var pasted = opened.View.Locator("g.mussel-diagram-node[data-selected]");
        await Expect(pasted).ToHaveCountAsync(1);
        var box = await pasted.Locator(":scope > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The copy is not shown.");
        Assert.InRange(box.X + (box.Width / 2), x - 20, x + 20);
        Assert.InRange(box.Y + (box.Height / 2), y - 20, y + 20);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheMenuKeysOpenTheMenuForTheSelectionOrTheBackground(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect'][data-selected]");
        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");

        await page.Keyboard.PressAsync("Shift+F10");
        await Expect(Menu.Locator("[data-command='Cut']")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Expect(Menu).ToHaveCountAsync(0);
        await Expect(rect).ToHaveCountAsync(1);
        await Expect(opened.Sink).ToBeFocusedAsync();

        await page.Keyboard.PressAsync("ContextMenu");
        await Expect(Menu.Locator("[data-command='Cut']")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Expect(Menu).ToHaveCountAsync(0);

        await page.Keyboard.PressAsync("Escape");
        await Expect(rect).ToHaveCountAsync(0);
        await page.Keyboard.PressAsync("Shift+F10");
        await Expect(Menu.Locator("[data-command='SelectAll']")).ToBeVisibleAsync();
        await Expect(Menu.Locator("[data-command='Cut']")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheSelectionButtonsFollowTheSelectionAndHideWhileDragging(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var bar = opened.View.Locator(".mussel-diagram-selection-bar");
        var shape = opened.View.Locator("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        await Expect(bar).ToBeHiddenAsync();
        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");

        await Expect(bar).ToBeVisibleAsync();
        await AssertAboveAsync(bar, shape);

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 60, y + 40, new() { Steps = 6 });
        await Expect(bar).ToBeHiddenAsync();
        await page.Mouse.UpAsync();
        await Expect(bar).ToBeVisibleAsync();
        await AssertAboveAsync(bar, shape);

        await page.Mouse.WheelAsync(0, 120);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"^translate\(0,-1\d\d\) scale\(1\)$"));
        await AssertAboveAsync(bar, shape);

        await bar.Locator("[data-action='selection-more'] button").ClickAsync();
        await Expect(Menu.Locator("[data-command='Cut']")).ToBeVisibleAsync();
        await Menu.Locator("[data-command='Copy']").ClickAsync();
        await Expect(Menu).ToHaveCountAsync(0);

        await bar.Locator("[data-action='selection-duplicate']").ClickAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(14);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).Not.ToHaveAttributeAsync("data-id", "rect");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheWorkflowRunsFromTheSelectedNode(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var run = opened.Page.Locator("[data-action='run']");
        await ClickAsync("g.mussel-diagram-node[data-id='check'] > .mussel-diagram-shape");

        await view.Locator(".mussel-diagram-selection-bar [data-action='run-from']").ClickAsync();

        await Expect(run).ToBeDisabledAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"), new() { Timeout = 15000 });
        await Expect(run).ToBeEnabledAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='check']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"));
        await Expect(view.Locator("g.mussel-diagram-node[data-id='fetch']")).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-override-opacity: 0.45;"));

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='agent'] > .mussel-diagram-shape");
        await opened.Page.Mouse.ClickAsync(x, y, new() { Button = MouseButton.Right });
        await Menu.Locator("[data-command='run-from']").ClickAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"), new() { Timeout = 15000 });
        await Expect(view.Locator("g.mussel-diagram-node[data-id='check']")).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-override-opacity: 0.45;"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheMenuChangesTheTypeInPlaceAndOneUndoTakesItBack(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var node = view.Locator("g.mussel-diagram-node[data-id='fetch']");
        var before = await CenterAsync("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape");
        var icon = await node.Locator("use").First.GetAttributeAsync("href");
        await OpenMenuAsync("fetch");

        await Menu.Locator("[data-command='ChangeType']").ClickAsync();

        var items = view.Locator(".mussel-diagram-picker .mussel-diagram-picker-item");
        await Expect(items).ToHaveCountAsync(2);
        Assert.Equal("agent,branch", String.Join(',', (await items.EvaluateAllAsync<string[]>("items => items.map((x) => x.getAttribute('data-type'))")).Order(StringComparer.Ordinal)));
        await view.Locator(".mussel-diagram-picker-item[data-type='branch']").ClickAsync();

        await Expect(view.Locator(".mussel-diagram-picker")).ToHaveCountAsync(0);
        await Expect(node.Locator("use").First).Not.ToHaveAttributeAsync("href", icon!);
        await Expect(node).ToContainTextAsync("受注取得");
        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(7);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='fetch'][data-selected]")).ToHaveCountAsync(1);
        Assert.Equal(before, await CenterAsync("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape"));

        await opened.Page.Keyboard.PressAsync("Control+Z");
        await Expect(node.Locator("use").First).ToHaveAttributeAsync("href", icon!);
        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(7);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheMenuSelectsAlongTheLinksAndConnectsTheSelection(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var nodes = view.Locator("g.mussel-diagram-node[data-selected]");
        var links = view.Locator("g.mussel-diagram-link");
        await OpenMenuAsync("check");
        await Expect(Menu.Locator("[data-command='ConnectSelected']")).ToHaveCountAsync(0);

        await ChooseSelectionAsync("SelectDownstream");
        await Expect(nodes).ToHaveCountAsync(6);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='fetch'][data-selected]")).ToHaveCountAsync(0);

        await OpenMenuAsync("agent");
        await ChooseSelectionAsync("InvertSelection");
        await Expect(nodes).ToHaveCountAsync(2);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='start'][data-selected]")).ToHaveCountAsync(1);

        await opened.Page.Keyboard.PressAsync("Escape");
        await ClickAsync("g.mussel-diagram-node[data-id='start'] > .mussel-diagram-shape");
        await OpenMenuAsync("start");
        await ChooseSelectionAsync("SelectLinks");
        await Expect(nodes).ToHaveCountAsync(0);
        await Expect(view.Locator("g.mussel-diagram-link[data-selected]")).ToHaveCountAsync(7);
        await opened.Page.Keyboard.PressAsync("Delete");
        await Expect(links).ToHaveCountAsync(0);

        await ClickAsync("g.mussel-diagram-node[data-id='start'] > .mussel-diagram-shape");
        await opened.Page.Keyboard.DownAsync("Control");
        await ClickAsync("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape");
        await opened.Page.Keyboard.UpAsync("Control");
        await Expect(nodes).ToHaveCountAsync(2);
        await OpenMenuAsync("fetch");
        await Menu.Locator("[data-command='ConnectSelected']").ClickAsync();
        await Expect(links).ToHaveCountAsync(1);
        await Expect(nodes).ToHaveCountAsync(2);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ADropOnANarrowLinkMakesRoomAhead(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var page = opened.Page;
        var view = opened.View;
        var before = await LeftsAsync();
        var start = await SamplePage.BoxOfAsync(view.Locator("g.mussel-diagram-node[data-id='start'] > .mussel-diagram-shape"));
        var fetch = await SamplePage.BoxOfAsync(view.Locator("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape"));
        var source = await SamplePage.BoxOfAsync(page.Locator(".mussel-diagram-palette-item[data-mussel-type='http']"));

        await page.Mouse.MoveAsync(source.X + (source.Width / 2), source.Y + (source.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((start.X + start.Width + fetch.X) / 2, fetch.Y + (fetch.Height / 2), new() { Steps = 12 });
        await Expect(view.Locator("g.mussel-diagram-link[data-split-target]")).ToHaveCountAsync(1);
        await page.Mouse.UpAsync();

        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(8);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='fetch']")).Not.ToHaveAttributeAsync("transform", new Regex(@"^translate\(200,"));
        var after = await LeftsAsync();
        Assert.Equal(before["start"], after["start"]);
        Assert.All(before.Where(static x => !String.Equals(x.Key, "start", StringComparison.Ordinal)), x => Assert.Equal(120, after[x.Key] - x.Value));

        await page.Keyboard.PressAsync("Control+Z");
        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(7);
        Assert.Equal(before, await LeftsAsync());
    }

    private static async Task AssertAboveAsync(ILocator bar, ILocator shape)
    {
        var above = await bar.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The buttons are not shown.");
        var element = await shape.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The element is not shown.");
        Assert.InRange(element.Y - (above.Y + above.Height), 31, 33);
        Assert.InRange((above.X + (above.Width / 2)) - (element.X + (element.Width / 2)), -1, 1);
    }

    private async Task<(float X, float Y)> CenterAsync(string selector)
    {
        var box = await SamplePage.BoxOfAsync(opened!.View.Locator(selector).First).ConfigureAwait(true);
        return (box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    private async Task<Dictionary<string, double>> LeftsAsync() =>
        (await opened!.View.Locator("g.mussel-diagram-node").EvaluateAllAsync<string[]>("nodes => nodes.map((x) => x.dataset.id + ' ' + x.getAttribute('transform').slice(10).split(',')[0])").ConfigureAwait(true))
            .Select(static x => x.Split(' ')).ToDictionary(static x => x[0], static x => Double.Parse(x[1], CultureInfo.InvariantCulture), StringComparer.Ordinal);

    private async Task OpenMenuAsync(string id)
    {
        var (x, y) = await CenterAsync($"g.mussel-diagram-node[data-id='{id}'] > .mussel-diagram-shape").ConfigureAwait(true);
        await opened!.Page.Mouse.ClickAsync(x, y, new() { Button = MouseButton.Right }).ConfigureAwait(true);
        await Expect(Menu.Locator("[role='menuitem']").First).ToBeFocusedAsync().ConfigureAwait(true);
    }

    private async Task ChooseSelectionAsync(string command)
    {
        await Menu.Locator("[data-command='select']").ClickAsync().ConfigureAwait(true);
        await opened!.Page.Locator($".mud-popover-open [data-command='{command}']").ClickAsync().ConfigureAwait(true);
        await Expect(Menu).ToHaveCountAsync(0).ConfigureAwait(true);
    }

    private async Task ClickAsync(string selector)
    {
        var (x, y) = await CenterAsync(selector).ConfigureAwait(true);
        await opened!.Page.Mouse.ClickAsync(x, y).ConfigureAwait(true);
    }
}
