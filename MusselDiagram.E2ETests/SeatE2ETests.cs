namespace MusselDiagram.E2ETests;

using static Microsoft.Playwright.Assertions;

public sealed class SeatE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private SamplePage? opened;

    public static TheoryData<string> Modes => ["server", "wasm"];

    private ILocator People => opened!.View.Locator("g.mussel-diagram-node");

    private ILocator Targets => opened!.View.Locator("[data-drop-target]");

    private ILocator Reason => opened!.View.Locator(".mussel-diagram-reason");

    public async ValueTask DisposeAsync()
    {
        if (opened is not null)
        {
            await opened.DisposeAsync().ConfigureAwait(true);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnEmployeeGoesFromTheListToAnEmptySeat(string mode)
    {
        await OpenAsync(mode);
        var row = opened!.Page.Locator("[data-employee='e10']");

        await PullAsync(row, 90, 80);
        await Expect(Reason).ToHaveTextAsync("ここには配置できません");
        await Expect(Targets).ToHaveCountAsync(0);
        await opened.Page.Mouse.UpAsync();
        await Expect(People).ToHaveCountAsync(11);

        await PullAsync(row, 370, 90);
        await Expect(Targets).ToHaveAttributeAsync("data-id", "A-3");
        await opened.Page.Mouse.UpAsync();

        await Expect(People).ToHaveCountAsync(12);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveAttributeAsync("transform", "translate(310,70)");
        await Expect(opened.Page.Locator("button[data-employee='e10'] .seat-detail")).ToHaveTextAsync("A-3");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected] > text[data-label='加藤 千夏']")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("g.mussel-diagram-badge")).ToHaveCountAsync(12);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task APersonMovesBetweenSeatsButNotToATakenOne(string mode)
    {
        await OpenAsync(mode);
        var person = opened!.View.Locator("g.mussel-diagram-node[data-id='e01']");

        await DragAsync((90, 90), (230, 90));
        await Expect(Targets).ToHaveCountAsync(0);
        await opened.Page.Mouse.UpAsync();
        await Expect(person).ToHaveAttributeAsync("transform", "translate(30,70)");
        await Expect(Reason).ToHaveTextAsync("ここには配置できません");

        await DragAsync((90, 90), (375, 175));
        await Expect(Targets).ToHaveAttributeAsync("data-id", "A-6");
        await opened.Page.Mouse.UpAsync();
        await Expect(person).ToHaveAttributeAsync("transform", "translate(310,150)");
        await Expect(opened.Page.Locator("[data-employee='e01'] .seat-detail")).ToHaveTextAsync("A-6");

        await DragAsync((375, 175), (490, 300));
        await opened.Page.Mouse.UpAsync();
        await Expect(person).ToHaveAttributeAsync("transform", "translate(310,150)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ASearchCentersThePerson(string mode)
    {
        await OpenAsync(mode);
        var search = opened!.Page.Locator("[data-action='search']");

        await search.FillAsync("山");
        await Expect(opened.Page.Locator("[data-employee]")).ToHaveCountAsync(3);
        await search.PressAsync("Enter");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveAttributeAsync("data-id", "e07");
        await search.PressAsync("Enter");

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveAttributeAsync("data-id", "e12");
        await opened.Page.WaitForFunctionAsync(
            """
            () => {
                const view = document.querySelector('.mussel-diagram').getBoundingClientRect();
                const node = document.querySelector("g.mussel-diagram-node[data-id='e12'] > .mussel-diagram-shape").getBoundingClientRect();
                return (Math.abs((node.x + node.width / 2) - (view.x + view.width / 2)) < 2) && (Math.abs((node.y + node.height / 2) - (view.y + view.height / 2)) < 2);
            }
            """);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ADeletedPersonGoesBackToTheListAndACopyIsRefused(string mode)
    {
        await OpenAsync(mode);

        await ClickAsync(90, 90);
        await opened!.Page.Keyboard.PressAsync("Control+d");
        await Expect(Reason).ToHaveTextAsync("ここには配置できません");
        await opened.Page.Keyboard.PressAsync("Control+c");
        var (emptyX, emptyY) = await opened.PointAsync(370, 90);
        await opened.Page.Mouse.MoveAsync(emptyX, emptyY);
        await opened.Page.Keyboard.PressAsync("Control+v");
        await Expect(Reason).ToHaveTextAsync("この社員には座席が割り当てられています");
        await Expect(People).ToHaveCountAsync(11);
        await opened.Page.Keyboard.PressAsync("Delete");

        await Expect(People).ToHaveCountAsync(10);
        await Expect(opened.Page.Locator(".mussel-diagram-drag-source[data-employee='e01']")).ToHaveCountAsync(1);
        await ClickAsync(90, 90);
        await opened.Page.Keyboard.PressAsync("Delete");
        await Expect(opened.View.Locator("g.mussel-diagram-group")).ToHaveCountAsync(18);
    }

    private async Task OpenAsync(string mode)
    {
        opened = await app.OpenAsync("seat", mode).ConfigureAwait(true);
        await Expect(People).ToHaveCountAsync(11).ConfigureAwait(true);
        await Expect(opened.View.Locator("image")).ToHaveAttributeAsync("href", "images/floor.svg").ConfigureAwait(true);
    }

    private async Task PullAsync(ILocator source, double x, double y)
    {
        var box = await source.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The row is not shown.");
        var (toX, toY) = await opened!.PointAsync(x, y).ConfigureAwait(true);
        var mouse = opened.Page.Mouse;
        await mouse.MoveAsync(box.X + 40, box.Y + (box.Height / 2)).ConfigureAwait(true);
        await mouse.DownAsync().ConfigureAwait(true);
        await mouse.MoveAsync(box.X + 60, box.Y + (box.Height / 2), new() { Steps = 3 }).ConfigureAwait(true);
        await mouse.MoveAsync(toX, toY, new() { Steps = 8 }).ConfigureAwait(true);
    }

    private async Task DragAsync((double X, double Y) from, (double X, double Y) to)
    {
        var (startX, startY) = await opened!.PointAsync(from.X, from.Y).ConfigureAwait(true);
        var (endX, endY) = await opened.PointAsync(to.X, to.Y).ConfigureAwait(true);
        await opened.Page.Mouse.MoveAsync(startX, startY).ConfigureAwait(true);
        await opened.Page.Mouse.DownAsync().ConfigureAwait(true);
        await opened.Page.Mouse.MoveAsync(endX, endY, new() { Steps = 8 }).ConfigureAwait(true);
    }

    private async Task ClickAsync(double x, double y)
    {
        var (screenX, screenY) = await opened!.PointAsync(x, y).ConfigureAwait(true);
        await opened.Page.Mouse.ClickAsync(screenX, screenY).ConfigureAwait(true);
    }
}
