namespace MusselDiagram.E2ETests;

using static Microsoft.Playwright.Assertions;

public sealed class RackE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private SamplePage? opened;

    public static TheoryData<string> Modes => ["server", "wasm"];

    private ILocator Devices => opened!.View.Locator("g.mussel-diagram-node");

    private ILocator Links => opened!.View.Locator("g.mussel-diagram-link");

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
    public async Task AMovedDeviceTakesTheNearestUnitInOneUndoStep(string mode)
    {
        await OpenAsync(mode);

        await DragAsync((160, 110), (171, 166));
        await ExpectAtAsync("web-1", 40, 160);
        await Expect(opened!.Page.Locator("[data-field='position']")).ToHaveTextAsync("ラック A 14U");

        await opened.Page.Keyboard.PressAsync("Control+z");
        await ExpectAtAsync("web-1", 40, 100);
        await opened.Page.Keyboard.PressAsync("Control+y");
        await ExpectAtAsync("web-1", 40, 160);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ADeviceDoesNotOverlapAnother(string mode)
    {
        await OpenAsync(mode);

        await DragAsync((160, 110), (160, 205));
        await Expect(Reason).ToHaveTextAsync("ほかの機器と重複しています");
        await ExpectAtAsync("web-1", 40, 100);

        await DragAsync((160, 110), (600, 122));
        await Expect(Reason).ToHaveTextAsync("ほかの機器と重複しています");
        await ExpectAtAsync("web-1", 40, 100);

        await DragAsync((160, 110), (595, 252));
        await ExpectAtAsync("web-1", 480, 240);
        await Expect(opened!.Page.Locator("[data-field='position']")).ToHaveTextAsync("ラック B 10U");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnArrowMovesADeviceByAUnit(string mode)
    {
        await OpenAsync(mode);

        await ClickAsync(160, 210);
        await opened!.Page.Keyboard.PressAsync("ArrowDown");
        await ExpectAtAsync("db-1", 40, 200);
        await opened.Page.Keyboard.PressAsync("ArrowDown");
        await ExpectAtAsync("db-1", 40, 220);
        await opened.Page.Keyboard.PressAsync("ArrowUp");
        await ExpectAtAsync("db-1", 40, 200);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ADroppedDeviceTakesAUnitAndIsWiredOnlyToAPdu(string mode)
    {
        await OpenAsync(mode);

        await PullAsync(opened!.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='server-2u']"), 160, 120);
        await opened.Page.Mouse.UpAsync();
        await Expect(Reason).ToHaveTextAsync("ほかの機器と重複しています");
        await Expect(Devices).ToHaveCountAsync(10);
        await PullAsync(opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='server-2u']"), 175, 362);
        await opened.Page.Mouse.UpAsync();

        await Expect(Devices).ToHaveCountAsync(11);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveAttributeAsync("transform", "translate(40,340)");
        await Expect(Links).ToHaveCountAsync(15);
        await DragAsync((40, 360), (40, 50));
        await Expect(Links).ToHaveCountAsync(15);
        await DragAsync((40, 360), (68, 435));
        await Expect(Links).ToHaveCountAsync(16);
        await DragAsync((280, 360), (82, 425));
        await Expect(Links).ToHaveCountAsync(16);
        await DragAsync((280, 360), (706, 45));
        await Expect(Links).ToHaveCountAsync(17);
    }

    private async Task OpenAsync(string mode)
    {
        opened = await app.OpenAsync("rack", mode).ConfigureAwait(true);
        await Expect(Devices).ToHaveCountAsync(10).ConfigureAwait(true);
        await Expect(Links).ToHaveCountAsync(15).ConfigureAwait(true);
    }

    private Task ExpectAtAsync(string id, int x, int y) =>
        Expect(opened!.View.Locator($"g.mussel-diagram-node[data-id='{id}']")).ToHaveAttributeAsync("transform", String.Create(CultureInfo.InvariantCulture, $"translate({x},{y})"));

    private async Task PullAsync(ILocator source, double x, double y)
    {
        var box = await source.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The item is not shown.");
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
        await opened.Page.Mouse.UpAsync().ConfigureAwait(true);
    }

    private async Task ClickAsync(double x, double y)
    {
        var (screenX, screenY) = await opened!.PointAsync(x, y).ConfigureAwait(true);
        await opened.Page.Mouse.ClickAsync(screenX, screenY).ConfigureAwait(true);
    }
}
