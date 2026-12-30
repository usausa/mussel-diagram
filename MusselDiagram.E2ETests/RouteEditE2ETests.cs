namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class RouteEditE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task ASegmentOfTheSelectedLinkIsDragged(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var handles = opened.View.Locator(".mussel-diagram-overlay [data-route]");
        await Expect(handles).ToHaveCountAsync(0);

        await ClickAsync(160, 200);
        await Expect(handles).ToHaveCountAsync(3);
        await Expect(Handle("segment", 1)).ToHaveCSSAsync("cursor", "ew-resize");
        await Expect(Handle("segment", 0)).ToHaveCSSAsync("cursor", "ns-resize");
        await DragHandleAsync("segment", 1, 30, 0, async () =>
        {
            await ExpectRouteAsync("pin-star2", "M94,180L190,180L190,300L226,300").ConfigureAwait(true);
            await Expect(handles).ToHaveCountAsync(0).ConfigureAwait(true);
        });

        await ExpectRouteAsync("pin-star2", "M94,180L190,180L190,300L226,300");
        await Expect(handles).ToHaveCountAsync(3);
        await DragHandleAsync("segment", 1, -30, 0, async () =>
        {
            await ExpectRouteAsync("pin-star2", "M94,180L160,180L160,300L226,300").ConfigureAwait(true);
            await opened.Page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
        });
        await ExpectRouteAsync("pin-star2", "M94,180L190,180L190,300L226,300");
        await opened.Page.Locator("[data-action='undo']").ClickAsync();
        await ExpectRouteAsync("pin-star2", "M94,180L160,180L160,300L226,300");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnEndSegmentSlidesAlongItsElementAndLeavesItWithAStep(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await ClickAsync(160, 200);
        await DragHandleAsync("segment", 1, 30, 0, null);
        await ExpectRouteAsync("pin-star2", "M94,180L190,180L190,300L226,300");

        await DragHandleAsync("segment", 0, 0, 12, null);
        await ExpectRouteAsync("pin-star2", "M94,190L190,190L190,300L226,300");
        await DragHandleAsync("segment", 0, 0, 70, null);
        await ExpectRouteAsync("pin-star2", "M94,190L114,190L114,260L190,260L190,300L226,300");
        await DragHandleAsync("segment", 2, 0, -68, null);

        await ExpectRouteAsync("pin-star2", "M94,190L190,190L190,300L226,300");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AHandMadeRouteFollowsItsElementsAndKeepsItsMiddleWhenAnEndIsConnectedElsewhere(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await ClickAsync(300, 200);
        await DragHandleAsync("segment", 1, 20, 0, null);
        await ExpectRouteAsync("star1-triangle", "M274,170L320,170L320,230L576,230");
        await DragHandleAsync("segment", 2, 0, 30, null);
        await ExpectRouteAsync("star1-triangle", "M274,170L320,170L320,260L556,260L556,230L576,230");

        await DragAsync(576, 230, -26, 110, async () =>
            await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveAttributeAsync("d", "M274,170L320,170L320,260L556,260L556,294.8").ConfigureAwait(true));
        await ExpectRouteAsync("star1-triangle", "M274,170L320,170L320,260L556,260L556,304.8");
        await opened.Page.Locator("[data-action='undo']").ClickAsync();
        await ExpectRouteAsync("star1-triangle", "M274,170L320,170L320,260L556,260L556,230L576,230");

        await opened.Page.Keyboard.DownAsync("Alt");
        await DragAsync(250, 170, 0, -40, async () => await ExpectRouteAsync("star1-triangle", "M274,130L320,130L320,260L556,260L556,230L576,230").ConfigureAwait(true));
        await opened.Page.Keyboard.UpAsync("Alt");

        await ExpectRouteAsync("star1-triangle", "M274,130L320,130L320,260L556,260L556,230L576,230");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task BendsOfAStraightLinkAreAddedMovedAndRemoved(string mode)
    {
        const string straight = "M429.92,686.56L560,651.54";
        opened = await app.OpenAsync(string.Empty, mode);
        await opened.Page.SetViewportSizeAsync(1280, 1000);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", "translate(0,50) scale(1)");
        await ExpectRouteAsync("hexagon-card", straight);
        var (x, y) = await opened.PointAsync(490, 670.4);
        await opened.Page.Mouse.ClickAsync(x, y);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-route]")).ToHaveCountAsync(1);

        await DragHandleAsync("add", 0, 14, 80, null);
        await ExpectRouteAsync("hexagon-card", "M426.57,717.91L510,750L607.5,660");
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-route]")).ToHaveCountAsync(3);
        await DragHandleAsync("bend", 1, 60, 20, null);
        await ExpectRouteAsync("hexagon-card", "M427.01,717.32L570,770L625,660");
        await Handle("bend", 1).DblClickAsync();

        await ExpectRouteAsync("hexagon-card", straight);
        await opened.Page.Locator("[data-action='undo']").ClickAsync();
        await ExpectRouteAsync("hexagon-card", "M427.01,717.32L570,770L625,660");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ABendOfAStraightLinkTurnsBy45DegreesWhileShiftIsHeld(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await opened.Page.SetViewportSizeAsync(1280, 1000);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", "translate(0,50) scale(1)");
        var (x, y) = await opened.PointAsync(490, 670.4);
        await opened.Page.Mouse.ClickAsync(x, y);

        await opened.Page.Keyboard.DownAsync("Shift");
        await DragHandleAsync("add", 0, 14, 116, async () => await ExpectRouteAsync("hexagon-card", "M421.74,724.35L500,770L610,660").ConfigureAwait(true));
        await opened.Page.Keyboard.UpAsync("Shift");

        await ExpectRouteAsync("hexagon-card", "M421.74,724.35L500,770L610,660");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AHandlePressedWithoutDraggingActsAsItsLink(string mode)
    {
        opened = await app.OpenAsync("flow", mode);
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='submit-review']");
        var box = await link.Locator("> .mussel-diagram-link-hit").BoundingBoxAsync() ?? throw new InvalidOperationException("The link is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + (box.Width / 4), box.Y + (box.Height / 2));
        await Expect(link).ToHaveAttributeAsync("data-selected", string.Empty);

        await opened.Page.Keyboard.DownAsync("Control");
        await Handle("segment", 0).ClickAsync();
        await opened.Page.Keyboard.UpAsync("Control");
        await Expect(link).Not.ToHaveAttributeAsync("data-selected", string.Empty);

        await opened.Page.Mouse.ClickAsync(box.X + (box.Width / 4), box.Y + (box.Height / 2));
        await Handle("segment", 0).DblClickAsync();
        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToBeVisibleAsync();
        await opened.Page.Keyboard.TypeAsync("name");
        await opened.Page.Keyboard.PressAsync("Enter");

        await Expect(link.Locator("text.mussel-diagram-label")).ToHaveTextAsync("name");
        await Expect(link).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(Handle("segment", 0)).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALockedLinkAndThePanToolShowNoHandlesOfTheRoute(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var handles = opened.View.Locator(".mussel-diagram-overlay [data-route]");
        await ClickAsync(160, 200);
        await Expect(handles).ToHaveCountAsync(3);

        await opened.Page.Locator("[data-tool='pan']").ClickAsync();
        await Expect(handles).ToHaveCountAsync(0);
        await opened.Page.Locator("[data-tool='box-select']").ClickAsync();
        await Expect(handles).ToHaveCountAsync(3);
        await opened.Page.Locator("[data-action='lock']").ClickAsync();
        await Expect(handles).ToHaveCountAsync(0);
        await opened.Page.Locator("[data-action='lock']").ClickAsync();

        await Expect(handles).ToHaveCountAsync(3);
        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-resizing"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AChangeOfTheRouteWhileItIsDraggedEndsTheDrag(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await ClickAsync(160, 200);
        await DragHandleAsync("segment", 1, 30, 0, null);
        await ExpectRouteAsync("pin-star2", "M94,180L190,180L190,300L226,300");

        await DragHandleAsync("segment", 1, 10, 0, async () =>
        {
            await ExpectRouteAsync("pin-star2", "M94,180L200,180L200,300L226,300").ConfigureAwait(true);
            await opened.Page.EvaluateAsync("() => document.querySelector(\"[data-action='undo']\").click()").ConfigureAwait(true);
            await ExpectRouteAsync("pin-star2", "M94,180L160,180L160,300L226,300").ConfigureAwait(true);
        });

        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-route]")).ToHaveCountAsync(3);
        await ExpectRouteAsync("pin-star2", "M94,180L160,180L160,300L226,300");
    }

    private ILocator Handle(string part, int index) => opened!.View.Locator($".mussel-diagram-overlay [data-route='{part}'][data-index='{index}']");

    private Task ExpectRouteAsync(string id, string route) =>
        Expect(opened!.View.Locator($"g.mussel-diagram-link[data-id='{id}'] > .mussel-diagram-link-hit")).ToHaveAttributeAsync("d", route);

    private async Task ClickAsync(float x, float y)
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + x, box.Y + y).ConfigureAwait(true);
    }

    private async Task DragAsync(float x, float y, float dx, float dy, Func<Task>? beforeRelease)
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await PullAsync(box.X + x, box.Y + y, dx, dy, beforeRelease).ConfigureAwait(true);
    }

    private async Task DragHandleAsync(string part, int index, float dx, float dy, Func<Task>? beforeRelease)
    {
        var box = await SamplePage.BoxOfAsync(Handle(part, index)).ConfigureAwait(true);
        await PullAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2), dx, dy, beforeRelease).ConfigureAwait(true);
    }

    private async Task PullAsync(float x, float y, float dx, float dy, Func<Task>? beforeRelease)
    {
        var mouse = opened!.Page.Mouse;
        await mouse.MoveAsync(x, y).ConfigureAwait(true);
        await mouse.DownAsync().ConfigureAwait(true);
        await mouse.MoveAsync(x + dx, y + dy, new() { Steps = 10 }).ConfigureAwait(true);
        if (beforeRelease is not null)
        {
            await beforeRelease().ConfigureAwait(true);
        }

        await mouse.UpAsync().ConfigureAwait(true);
    }
}
