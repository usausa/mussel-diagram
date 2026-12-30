namespace MusselDiagram.E2ETests;

using static Microsoft.Playwright.Assertions;

public sealed class CapitalE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task LinesBetweenTheSameCompaniesRunSideBySide(string mode)
    {
        await OpenAsync(mode);

        await ExpectRouteAsync("bank-holdings", "M190,45L420,45");
        await ExpectRouteAsync("holdings-bank", "M420,65L190,65");
        await ExpectRouteAsync("bank-loan", "M190,85L420,85");
        await ExpectRouteAsync("holdings-sales", "M510,90L510,280");
        await ExpectRouteAsync("holdings-sales-board", "M480,90L480,280");
        await ExpectRouteAsync("maker-sales", "M270,305L420,305");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task NewLinesTakeTheChosenKind(string mode)
    {
        await OpenAsync(mode);
        var trades = opened!.View.Locator("g.mussel-diagram-link[data-type='trade']");
        await Expect(trades).ToHaveCountAsync(4);
        await opened.WatchLinkTypeAsync();

        await opened.Page.Locator("[data-panel='capital'] [data-field='link-type']").ClickAsync();
        await opened.Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option, new() { Name = "取引", Exact = true }).ClickAsync();
        await opened.WaitForLinkTypeAsync("trade");
        await PullArrowAsync(875, 65, "left", 495, 65);

        await Expect(trades).ToHaveCountAsync(5);
        await Expect(trades.Last.Locator("> .mussel-diagram-link-hit")).ToHaveAttributeAsync("d", "M800,65L570,65");
        await Expect(trades.Last.Locator(".mussel-diagram-link-label")).ToHaveTextAsync("内容");
    }

    private async Task OpenAsync(string mode)
    {
        opened = await app.OpenAsync("capital", mode).ConfigureAwait(true);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)").ConfigureAwait(true);
    }

    private Task ExpectRouteAsync(string id, string route) =>
        Expect(opened!.View.Locator($"g.mussel-diagram-link[data-id='{id}'] > .mussel-diagram-link-hit")).ToHaveAttributeAsync("d", route);

    private async Task PullArrowAsync(double x, double y, string side, double toX, double toY)
    {
        var mouse = opened!.Page.Mouse;
        var (overX, overY) = await opened.PointAsync(x, y).ConfigureAwait(true);
        await mouse.MoveAsync(overX - 2, overY - 2).ConfigureAwait(true);
        await mouse.MoveAsync(overX, overY).ConfigureAwait(true);
        var arrow = await SamplePage.BoxOfAsync(opened.View.Locator($".mussel-diagram-overlay [data-arrow='{side}']")).ConfigureAwait(true);
        var (endX, endY) = await opened.PointAsync(toX, toY).ConfigureAwait(true);
        await mouse.MoveAsync(arrow.X + (arrow.Width / 2), arrow.Y + (arrow.Height / 2)).ConfigureAwait(true);
        await mouse.DownAsync().ConfigureAwait(true);
        await mouse.MoveAsync(endX, endY, new() { Steps = 10 }).ConfigureAwait(true);
        await mouse.UpAsync().ConfigureAwait(true);
    }
}
