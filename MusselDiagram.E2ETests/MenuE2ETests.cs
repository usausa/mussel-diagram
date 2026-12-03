namespace MusselDiagram.E2ETests;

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
        await Expect(opened.View).ToBeFocusedAsync();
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
        await Expect(opened.View).ToBeFocusedAsync();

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

    private static async Task AssertAboveAsync(ILocator bar, ILocator shape)
    {
        var above = await bar.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The buttons are not shown.");
        var element = await shape.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The element is not shown.");
        Assert.InRange(element.Y - (above.Y + above.Height), 31, 33);
        Assert.InRange((above.X + (above.Width / 2)) - (element.X + (element.Width / 2)), -1, 1);
    }

    private async Task<(float X, float Y)> CenterAsync(string selector)
    {
        var box = await opened!.View.Locator(selector).First.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The element is not shown.");
        return (box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    private async Task ClickAsync(string selector)
    {
        var (x, y) = await CenterAsync(selector).ConfigureAwait(true);
        await opened!.Page.Mouse.ClickAsync(x, y).ConfigureAwait(true);
    }
}
