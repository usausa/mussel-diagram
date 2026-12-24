namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class StateE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private SamplePage? opened;

    public static TheoryData<string> Modes => ["server", "wasm"];

    public async ValueTask DisposeAsync()
    {
        if (opened is not null)
        {
            await opened.DisposeAsync().ConfigureAwait(true);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task SelfTransitionsAndPairsAreDrawnApart(string mode)
    {
        await OpenAsync(mode);

        await ExpectRouteAsync("waiting-reminded", "M427.5,110L427.5,98Q427.5,90 435.5,90L492,90Q500,90 500,98L500,114.5Q500,122.5 492,122.5L479.92,122.5");
        await ExpectRouteAsync("preparing-held", "M706,160L706,300");
        await ExpectRouteAsync("held-preparing", "M664,300L664,160");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnArrowPulledOntoItsOwnStateMakesASelfTransition(string mode)
    {
        await OpenAsync(mode);
        var links = opened!.View.Locator("g.mussel-diagram-link");
        await Expect(links).ToHaveCountAsync(13);

        await PullArrowAsync(1225, 135, "top", 1225, 135);

        await Expect(links).ToHaveCountAsync(14);
        await Expect(links.Last.Locator("> .mussel-diagram-link-hit")).ToHaveAttributeAsync("d", "M1237.5,110L1237.5,98Q1237.5,90 1245.5,90L1302,90Q1310,90 1310,98L1310,114.5Q1310,122.5 1302,122.5L1289.92,122.5");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task StatesOutOfReachOfTheStartAreWarned(string mode)
    {
        await OpenAsync(mode);
        var warned = opened!.View.Locator("g.mussel-diagram-node.mussel-diagram-warning");
        await Expect(warned).ToHaveCountAsync(0);

        await ClickAsync(92, 135);
        await opened.Page.Keyboard.PressAsync("Delete");

        await Expect(warned).ToHaveCountAsync(9);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='start']")).Not.ToHaveClassAsync(new Regex("mussel-diagram-warning"));
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='waiting'] > title")).ToHaveTextAsync("入金待ち\n開始から到達できません");
        await opened.Page.Locator("[data-action='undo']").ClickAsync();
        await Expect(warned).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ACollapsedCompositeStateTakesTheTransitionsOfItsStates(string mode)
    {
        await OpenAsync(mode);
        var nodes = opened!.View.Locator("g.mussel-diagram-node");
        await Expect(nodes).ToHaveCountAsync(10);
        await ExpectRouteAsync("preparing-shipping", "M750,135L900,135");

        await ClickAsync(965, 75);
        await PressCollapseAsync();
        await Expect(nodes).ToHaveCountAsync(8);
        await ExpectRouteAsync("preparing-shipping", "M750,135L957,135Q965,135 965,127L965,100");
        await ExpectRouteAsync("shipping-completed", "M965,100L965,127Q965,135 973,135L1160,135");

        await PressCollapseAsync();
        await Expect(nodes).ToHaveCountAsync(10);
        await ExpectRouteAsync("preparing-shipping", "M750,135L900,135");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AMovedTransitionGoesBackWithTheButtonAndTheMenu(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        await ClickAsync(415, 185);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-route='segment']")).ToHaveCountAsync(1);
        var (startX, startY) = await opened.PointAsync(415, 212.5);
        var (endX, endY) = await opened.PointAsync(440, 212.5);
        await page.Mouse.MoveAsync(startX, startY);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(endX, endY, new() { Steps = 10 });
        await page.Mouse.UpAsync();
        await ExpectRouteAsync("waiting-canceled", "M440,160L440,300");

        await page.Locator("[data-action='reset-routes']").ClickAsync();
        await ExpectRouteAsync("waiting-canceled", "M415,160L415,300");

        await page.Locator("[data-action='undo']").ClickAsync();
        await ExpectRouteAsync("waiting-canceled", "M440,160L440,300");
        var (menuX, menuY) = await opened.PointAsync(440, 185);
        await page.Mouse.ClickAsync(menuX, menuY, new() { Button = MouseButton.Right });
        await page.Locator(".mud-popover-open .diagram-menu [data-command='ResetRoutes']").ClickAsync();
        await ExpectRouteAsync("waiting-canceled", "M415,160L415,300");
    }

    private async Task OpenAsync(string mode)
    {
        opened = await app.OpenAsync("state", mode).ConfigureAwait(true);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)").ConfigureAwait(true);
    }

    private Task ExpectRouteAsync(string id, string route) =>
        Expect(opened!.View.Locator($"g.mussel-diagram-link[data-id='{id}'] > .mussel-diagram-link-hit")).ToHaveAttributeAsync("d", route);

    private async Task ClickAsync(double x, double y)
    {
        var (pageX, pageY) = await opened!.PointAsync(x, y).ConfigureAwait(true);
        await opened.Page.Mouse.ClickAsync(pageX, pageY).ConfigureAwait(true);
    }

    private async Task PressCollapseAsync()
    {
        var button = opened!.View.Locator("g.mussel-diagram-group[data-id='delivery'] > .mussel-diagram-collapse > circle");
        await Expect(button).ToBeVisibleAsync().ConfigureAwait(true);
        var box = await button.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The button is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2)).ConfigureAwait(true);
    }

    private async Task PullArrowAsync(double x, double y, string side, double toX, double toY)
    {
        var mouse = opened!.Page.Mouse;
        var (overX, overY) = await opened.PointAsync(x, y).ConfigureAwait(true);
        await mouse.MoveAsync(overX - 2, overY - 2).ConfigureAwait(true);
        await mouse.MoveAsync(overX, overY).ConfigureAwait(true);
        var arrow = await opened.View.Locator($".mussel-diagram-overlay [data-arrow='{side}']").BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The arrow is not shown.");
        var (endX, endY) = await opened.PointAsync(toX, toY).ConfigureAwait(true);
        await mouse.MoveAsync(arrow.X + (arrow.Width / 2), arrow.Y + (arrow.Height / 2)).ConfigureAwait(true);
        await mouse.DownAsync().ConfigureAwait(true);
        await mouse.MoveAsync(endX, endY, new() { Steps = 10 }).ConfigureAwait(true);
        await mouse.UpAsync().ConfigureAwait(true);
    }
}
