namespace MusselDiagram.E2ETests;

using System.Text.Json;
using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class ConformanceE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task ThePickerFollowsThePaletteAndClosesFromOutside(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var picker = opened.View.Locator(".mussel-diagram-picker");
        await opened.View.FocusAsync();

        await opened.Page.Keyboard.PressAsync("Control+Enter");

        await Expect(picker).ToBeVisibleAsync();
        var names = await picker.Locator(".mussel-diagram-picker-item").EvaluateAllAsync<string[]>("items => items.map((x) => x.getAttribute('data-type'))");
        Assert.Equal(["rectangle", "ellipse", "diamond", "hexagon", "card", "star", "triangle", "pin", "frame", "group", "dashed"], names);
        await Expect(picker.Locator(".mussel-diagram-picker-item[data-type='diamond'] polygon.mussel-diagram-picker-shape")).ToHaveCountAsync(1);
        await Expect(picker.Locator(".mussel-diagram-picker-item[data-type='diamond']")).ToHaveAttributeAsync("title", "ひし形");
        await Expect(picker.Locator(".mussel-diagram-picker-description")).ToBeHiddenAsync();

        await opened.Page.Mouse.ClickAsync(4, 4);
        await Expect(picker).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ThePickerScrollsOnlyItsOwnList(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var picker = opened.View.Locator(".mussel-diagram-picker");
        await opened.Page.SetViewportSizeAsync(1280, 360);
        await opened.View.FocusAsync();
        await opened.Page.Keyboard.PressAsync("Control+Enter");
        await Expect(picker).ToBeVisibleAsync();

        for (var i = 0; i < 9; i++)
        {
            await opened.Page.Keyboard.PressAsync("ArrowDown");
        }

        await Expect(picker.Locator(".mussel-diagram-picker-item").Nth(9)).ToHaveAttributeAsync("aria-selected", "true");
        Assert.Equal(0, await opened.View.EvaluateAsync<double>("view => view.scrollTop"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ThePickerShowsTheDescriptionOfTheChosenType(string mode)
    {
        opened = await app.OpenAsync("flow", mode);
        var picker = opened.View.Locator(".mussel-diagram-picker");
        var items = picker.Locator(".mussel-diagram-picker-item");
        var description = picker.Locator(".mussel-diagram-picker-description");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        var lane = await opened.View.Locator("g.mussel-diagram-group[data-id='accounting'] > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The lane is not shown.");
        await opened.Page.Mouse.MoveAsync(lane.X + (lane.Width / 2), lane.Y + (lane.Height / 4));
        await opened.View.FocusAsync();

        await opened.Page.Keyboard.PressAsync("Control+Enter");

        await Expect(picker).ToBeVisibleAsync();
        await Expect(items.Nth(1)).ToBeVisibleAsync();
        var first = await DescriptionOfAsync(items.Nth(0));
        await Expect(description).ToHaveTextAsync(first);
        await opened.Page.Keyboard.PressAsync("ArrowDown");
        var second = await DescriptionOfAsync(items.Nth(1));
        Assert.NotEqual(first, second);
        await Expect(description).ToHaveTextAsync(second);
        await picker.Locator("input").FillAsync("zzz");
        await Expect(picker.Locator(".mussel-diagram-picker-empty")).ToBeVisibleAsync();
        await Expect(description).ToBeHiddenAsync();

        static async Task<string> DescriptionOfAsync(ILocator item)
        {
            var title = await item.GetAttributeAsync("title").ConfigureAwait(true) ?? string.Empty;
            var parts = title.Split('\n', 2);
            Assert.Equal(await item.TextContentAsync().ConfigureAwait(true), parts[0]);
            return parts[1];
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ATypePlacedFromThePaletteLeadsThePalette(string mode)
    {
        opened = await app.OpenAsync("flow", mode);
        var page = opened.Page;
        var palette = page.Locator(".mussel-diagram-palette");
        var nodes = opened.View.Locator("g.mussel-diagram-node");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        var count = await nodes.CountAsync();
        await Expect(palette.Locator(".mussel-diagram-palette-header").First).ToHaveTextAsync("イベント");
        var lane = await opened.View.Locator("g.mussel-diagram-group[data-id='accounting'] > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The lane is not shown.");
        var from = await palette.Locator(".mussel-diagram-palette-item[data-mussel-type='exclusive']").BoundingBoxAsync() ?? throw new InvalidOperationException("The gateway is not in the palette.");

        await page.Mouse.MoveAsync(from.X + (from.Width / 2), from.Y + (from.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(lane.X + (lane.Width / 2), lane.Y + (lane.Height / 4), new() { Steps = 12 });
        await page.Mouse.UpAsync();

        await Expect(nodes).ToHaveCountAsync(count + 1);
        await Expect(palette.Locator(".mussel-diagram-palette-header").First).ToHaveTextAsync("最近使用した項目");
        await Expect(palette.Locator(".mussel-diagram-palette-item").First).ToHaveAttributeAsync("data-mussel-type", "exclusive");
        await Expect(palette.Locator(".mussel-diagram-palette-item[data-mussel-type='exclusive']")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task ATypePlacedFromThePickerLeadsThePickerWhileTheSearchIsEmpty()
    {
        opened = await OpenWithTheControllerAsync("flow");
        var page = opened.Page;
        var picker = opened.View.Locator(".mussel-diagram-picker");
        var search = picker.Locator(".mussel-diagram-picker-search");
        var items = picker.Locator(".mussel-diagram-picker-item");
        var after = picker.Locator(".mussel-diagram-picker-after-recent");
        var nodes = opened.View.Locator("g.mussel-diagram-node");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        var count = await nodes.CountAsync();
        var lane = await opened.View.Locator("g.mussel-diagram-group[data-id='accounting'] > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The lane is not shown.");
        await page.Mouse.MoveAsync(lane.X + (lane.Width / 2), lane.Y + (lane.Height / 4));
        await opened.View.FocusAsync();
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(items.First).ToHaveAttributeAsync("data-type", "end");
        await Expect(after).ToHaveCountAsync(0);

        await search.FillAsync("排他");
        await search.PressAsync("Enter");
        await Expect(nodes).ToHaveCountAsync(count + 1);
        await Expect(page.Locator(".mussel-diagram-palette-item").First).ToHaveAttributeAsync("data-mussel-type", "exclusive");
        await opened.View.FocusAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.WaitForFunctionAsync("() => [...window.diagramController.commandMap.values()].some((c) => (c.name === 'QuickAdd') && c.enabled)");
        await page.Keyboard.PressAsync("Control+Enter");

        await Expect(items.First).ToHaveAttributeAsync("data-type", "exclusive");
        await Expect(after).ToHaveAttributeAsync("data-type", "end");
        await Expect(after).ToHaveCSSAsync("border-top-width", "1px");
        await search.FillAsync("ゲートウェイ");
        await Expect(items).ToHaveCountAsync(2);
        await Expect(after).ToHaveCountAsync(0);
        await search.FillAsync(string.Empty);
        await Expect(after).ToHaveAttributeAsync("data-type", "end");
        await page.EvaluateAsync(
            """
            () => {
                const c = window.diagramController;
                const setOptions = c.setOptions;
                c.setOptions = function (options) {
                    return setOptions.call(this, { ...options, hostSearch: true });
                };
                c.setOptions(c.options);
                const invoke = c.dotnet.invokeMethodAsync;
                window.searches = [];
                c.dotnet.invokeMethodAsync = function (name, ...args) {
                    if (name === 'SearchTypesAsync') {
                        window.searches.push(args[0]);
                    }
                    return invoke.call(this, name, ...args);
                };
            }
            """);
        await search.FillAsync("ゲートウェイ");
        await Expect(items).ToHaveCountAsync(2);
        await Expect(after).ToHaveCountAsync(0);
        await search.FillAsync(string.Empty);
        await Expect(after).ToHaveAttributeAsync("data-type", "end");
        Assert.Equal("[\"ゲートウェイ\",\"\"]", await page.EvaluateAsync<string>("() => JSON.stringify(window.searches)"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task RejectedPortsShowTheReasonWhileAndAfterDragging(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var links = opened.View.Locator("g.mussel-diagram-link");
        await Expect(links).ToHaveCountAsync(9);

        await DragAsync(430, 190, -100, 0, async () =>
        {
            await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='rect'] circle[data-port='in'][data-not-allowed]")).ToHaveCountAsync(1).ConfigureAwait(true);
            await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-not-allowed")).ConfigureAwait(true);
            await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveAttributeAsync("marker-end", new Regex("^url\\(#")).ConfigureAwait(true);
        });

        await Expect(opened.View.Locator(".mussel-diagram-reason")).ToBeVisibleAsync();
        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-not-allowed"));
        await Expect(links).ToHaveCountAsync(9);
    }

    [Fact]
    public async Task ANodeCarryingOthersAlongTreeLinksDoesNotSnapOntoAFrame()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const link of Array.isArray(item.links) ? item.links : []) { if (link.id === 'pin-star1') { link.tree = true; } } }");
        var page = opened.Page;
        var pin = opened.View.Locator("g.mussel-diagram-node[data-id='pin']");
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='group']");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.moves = [];
                window.heldMoves = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    window.moves.push([args[1], args[2], args[10]]);
                    return new Promise((resolve) => window.heldMoves.push(() => resolve(invoke.call(this, name, ...args))));
                };
            }
            """);

        await page.Keyboard.DownAsync("Alt");
        await DragAsync(70, 180, 80, 70, async () =>
        {
            await Expect(pin).ToHaveAttributeAsync("transform", "translate(126,226)").ConfigureAwait(true);
            await Expect(star1).ToHaveAttributeAsync("transform", "translate(306,216)").ConfigureAwait(true);
            await Expect(group).Not.ToHaveAttributeAsync("data-drop-target", string.Empty).ConfigureAwait(true);
        });
        await page.Keyboard.UpAsync("Alt");

        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await Expect(pin).ToHaveAttributeAsync("transform", new Regex(@"^translate\(126,226\) ?$"));
        Assert.Equal("[[80,70,null]]", await page.EvaluateAsync<string>("() => JSON.stringify(window.moves)"));
        await page.EvaluateAsync("() => window.heldMoves[0]()");
    }

    [Fact]
    public async Task ADuplicatingDragOfATreeParentGoesOnWhenAnEarlierMoveIsRejected()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var frame = opened.View.Locator(".mussel-diagram-drag-frame");
        await HoldTheFirstMoveAsync();
        await DragAsync(250, 170, 0, 20, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await page.Keyboard.DownAsync("Control");
        await page.Keyboard.DownAsync("Alt");
        await DragAsync(470, 466, -100, 0, async () =>
        {
            await Expect(frame).ToHaveAttributeAsync("width", "180").ConfigureAwait(true);
            await page.EvaluateAsync("() => window.heldMoves[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.movesDone === 1").ConfigureAwait(true);
            await Expect(frame).ToHaveAttributeAsync("x", "300").ConfigureAwait(true);
        });
        await page.Keyboard.UpAsync("Alt");
        await page.Keyboard.UpAsync("Control");

        await Expect(opened.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(16);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='child1']")).ToHaveAttributeAsync("transform", "translate(400,540)");
    }

    [Fact]
    public async Task HiddenHoverPortsAreNotMarkedAsRejected()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const box of Array.isArray(item.boxes) ? item.boxes : []) { if (box.id === 'rect') { box.ports.find((port) => port.id === 'in').hover = true; } } }");
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(9);

        await DragAsync(430, 190, -100, 0, async () =>
        {
            await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveCountAsync(1).ConfigureAwait(true);
            await opened.Page.WaitForTimeoutAsync(300).ConfigureAwait(true);
            await Expect(opened.View.Locator("circle.mussel-diagram-port[data-not-allowed]")).ToHaveCountAsync(0).ConfigureAwait(true);
            await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-not-allowed")).ConfigureAwait(true);
        });

        Assert.Equal(0, await opened.View.Locator(".mussel-diagram-reason").CountAsync());
    }

    [Fact]
    public async Task AnItemThatCannotBePlacedFliesBackToItsPaletteItemAndTellsWhy()
    {
        opened = await OpenWithFlightsAsync("flow");
        await opened.AllowMotionAsync();
        var page = opened.Page;
        var ghost = page.Locator(".mussel-diagram-drag-ghost");
        var reason = opened.View.Locator(".mussel-diagram-reason");

        await DragATaskOutOfTheLanesAsync(async () => await Expect(reason).ToHaveTextAsync("ここには配置できません").ConfigureAwait(true));

        await page.WaitForFunctionAsync("() => window.flights.length === 1");
        var flight = await page.EvaluateAsync<JsonElement>(
            """
            () => {
                const { element, keyframes, options } = window.flights[0];
                const item = document.querySelector(".mussel-diagram-palette-item[data-mussel-type='user-task']").getBoundingClientRect();
                const [x, y] = keyframes.at(-1).translate.split(' ').map((value) => parseFloat(value));
                return {
                    dx: x - (item.left + (item.width / 2) - parseFloat(element.style.left)),
                    dy: y - (item.top + (item.height / 2) - parseFloat(element.style.top)),
                    duration: options.duration,
                    easing: options.easing,
                };
            }
            """);
        Assert.InRange(flight.GetProperty("dx").GetDouble(), -0.5, 0.5);
        Assert.InRange(flight.GetProperty("dy").GetDouble(), -0.5, 0.5);
        Assert.Equal(200, flight.GetProperty("duration").GetDouble());
        Assert.Equal("ease-out", flight.GetProperty("easing").GetString());
        await Expect(ghost).ToBeVisibleAsync();
        await Expect(reason).ToHaveTextAsync("ここには配置できません");

        await page.EvaluateAsync("() => window.flights[0].animation.finish()");
        await Expect(ghost).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnItemFliesBackWithoutAReasonWhenTheDragIsCancelledOrEndsOutsideTheView(bool cancelled)
    {
        opened = await OpenWithFlightsAsync("flow");
        await opened.AllowMotionAsync();
        var page = opened.Page;
        var ghost = page.Locator(".mussel-diagram-drag-ghost");
        var reason = opened.View.Locator(".mussel-diagram-reason");
        var item = await page.Locator(".mussel-diagram-palette-item[data-mussel-type='user-task']").BoundingBoxAsync() ?? throw new InvalidOperationException("The task is not in the palette.");

        await DragATaskOutOfTheLanesAsync(async () =>
        {
            await Expect(reason).ToHaveTextAsync("ここには配置できません").ConfigureAwait(true);
            if (cancelled)
            {
                await page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
            }
            else
            {
                await page.Mouse.MoveAsync(item.X + (item.Width / 2), item.Y + (item.Height / 2), new() { Steps = 12 }).ConfigureAwait(true);
            }
        });

        await page.WaitForFunctionAsync("() => window.flights.length === 1");
        Assert.Equal(0, await reason.CountAsync());
        await Expect(ghost).ToBeVisibleAsync();
        await page.EvaluateAsync("() => window.flights[0].animation.cancel()");
        await Expect(ghost).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnItemDoesNotFlyWithReducedMotionOrWithoutItsPaletteItem(bool reduced)
    {
        opened = await OpenWithFlightsAsync("flow");
        var page = opened.Page;
        if (!reduced)
        {
            await opened.AllowMotionAsync();
        }

        await DragATaskOutOfTheLanesAsync(reduced ? null : async () => await page.EvaluateAsync("() => { document.querySelector(\".mussel-diagram-palette-item[data-mussel-type='user-task']\").style.display = 'none'; }").ConfigureAwait(true));

        await Expect(page.Locator(".mussel-diagram-drag-ghost")).ToHaveCountAsync(0);
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.flights.length"));
    }

    [Fact]
    public async Task AZoomMovesToItsTargetAndStopsUnderThePointer()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { if ('animationDuration' in item) { item.animationDuration = 5000; } }");
        await opened.AllowMotionAsync();
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var width = await WidthOfAsync("star1");

        await page.Locator("[data-action='zoom-in']").ClickAsync();
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"scale\(1\.2\)$"));

        Assert.InRange(await WidthOfAsync("star1"), width - 0.5, (width * 1.2) - 0.5);
        Assert.NotEmpty(await StageTransformAsync());
        await page.WaitForFunctionAsync("width => document.querySelector(\"g.mussel-diagram-node[data-id='star1'] use\").getBoundingClientRect().width > width", width * 1.05);

        await ClickAsync(650, 520);
        var stopped = await WidthOfAsync("star1");

        Assert.Empty(await StageTransformAsync());
        Assert.InRange(stopped, width * 1.04, (width * 1.2) - 0.5);
        await Expect(page.Locator("[data-action='zoom-menu']")).ToContainTextAsync(new Regex(@"1[01]\d%"));

        await page.WaitForTimeoutAsync(200);
        Assert.Equal(stopped, await WidthOfAsync("star1"), 0.01);
    }

    [Fact]
    public async Task AKeyDuringAMoveOfTheViewActsAtItsTarget()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { if ('animationDuration' in item) { item.animationDuration = 5000; } }");
        await opened.AllowMotionAsync();
        var page = opened.Page;
        await opened.View.Locator("g.mussel-diagram-node[data-id='star1'] use").ClickAsync();
        var width = await WidthOfAsync("star1");
        await page.Keyboard.PressAsync("Control+Equal");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"scale\(1\.2\)$"));
        Assert.NotEmpty(await StageTransformAsync());

        await page.Keyboard.PressAsync("ArrowRight");

        Assert.Empty(await StageTransformAsync());
        Assert.Equal(width * 1.2, await WidthOfAsync("star1"), 0.1);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1']")).Not.ToHaveAttributeAsync("transform", "translate(226,146)");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFitMovesOnlyWithMotion(bool motion)
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        if (motion)
        {
            await opened.AllowMotionAsync();
        }

        await page.EvaluateAsync(
            """
            () => {
                const stage = document.querySelector('.mussel-diagram-stage');
                window.steps = new Set();
                new MutationObserver(() => { if (stage.style.transform !== '') { window.steps.add(stage.style.transform); } }).observe(stage, { attributes: true, attributeFilter: ['style'] });
            }
            """);
        await page.Locator("[data-action='zoom-fit']").ClickAsync();
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        if (motion)
        {
            await page.WaitForFunctionAsync("() => (window.steps.size > 2) && (document.querySelector('.mussel-diagram-stage').style.transform === '')");
        }

        Assert.Equal(motion, await page.EvaluateAsync<int>("() => window.steps.size") > 0);
        Assert.Empty(await StageTransformAsync());
    }

    [Fact]
    public async Task TheWheelIsLeftToThePageUntilTheDiagramHasFocus()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { if ('wheelRequiresFocus' in item) { item.wheelRequiresFocus = true; } }");
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        await page.EvaluateAsync("() => { window.wheels = []; document.addEventListener('wheel', (event) => window.wheels.push(event.defaultPrevented)); }");
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync((float)left + 650, (float)top + 520);

        await page.Mouse.WheelAsync(0, 120);
        await page.WaitForFunctionAsync("() => window.wheels.length === 1");
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await ClickAsync(650, 520);
        await page.Mouse.WheelAsync(0, 120);

        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,-120) scale(1)");
        Assert.Equal("false,true", await page.EvaluateAsync<string>("() => window.wheels.join()"));
    }

    [Fact]
    public async Task TheScrollBarsShowThePlaceOfTheViewAndMoveIt()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { if ('scrollBarsVisible' in item) { item.scrollBarsVisible = true; } }");
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var across = opened.View.Locator(".mussel-diagram-scroll-bar[data-axis='x']");
        var down = opened.View.Locator(".mussel-diagram-scroll-bar[data-axis='y']");
        await Expect(across).ToBeHiddenAsync();
        await Expect(down).ToBeHiddenAsync();

        await page.Mouse.MoveAsync(700, 400);
        await page.Mouse.WheelAsync(200, 300);
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(-200,-300) scale(1)");
        await Expect(across).ToBeVisibleAsync();
        var view = await SamplePage.BoxOfAsync(opened.View);
        var bar = await SamplePage.BoxOfAsync(down);
        Assert.Equal(view.Y + view.Height - 14, bar.Y + bar.Height, 1.0);

        await page.Mouse.MoveAsync(bar.X + 5, bar.Y + (bar.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(bar.X + 5, bar.Y + (bar.Height / 2) - 50, new() { Steps = 5 });
        var held = await SamplePage.BoxOfAsync(down);
        Assert.Equal(bar.Y - 50, held.Y, 1.0);
        Assert.Equal(bar.Height, held.Height, 0.5);
        await page.Mouse.MoveAsync(bar.X + 5, view.Y - 100, new() { Steps = 5 });
        await page.Mouse.UpAsync();

        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"^translate\(-200,-2\d(\.\d+)?\) scale\(1\)$"));
        await Expect(opened.View.Locator("g[data-selected]")).ToHaveCountAsync(0);
        Assert.Equal(2, await opened.View.Locator("svg.mussel-diagram-overlay, svg.mussel-diagram-canvas").CountAsync());
    }

    [Fact]
    public async Task AGroupThatIsSelectedFirstIsTakenAsAWholeUntilItIsPressedAgain()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const type of Array.isArray(item.types) ? item.types : []) { if (type.name === 'dashed') { type.selectsFirst = true; } } }");
        var page = opened.Page;
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='left']");
        var star = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(9);

        await PressTheMiddleOfAsync("rect");
        await Expect(group).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(opened.View.Locator("g[data-selected]")).ToHaveCountAsync(1);

        await PressTheMiddleOfAsync("rect");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='rect']")).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(opened.View.Locator("g[data-selected]")).ToHaveCountAsync(1);

        await PressTheMiddleOfAsync("ellipse");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='ellipse']")).ToHaveAttributeAsync("data-selected", string.Empty);
        await DragAsync(380, 190, 0, 30);

        await Expect(star).ToHaveAttributeAsync("transform", new Regex(@"^translate\(226,17\d(\.\d+)?\)$"));
        await Expect(group).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Locator("[data-action='undo']").ClickAsync();
        await Expect(star).ToHaveAttributeAsync("transform", "translate(226,146)");
    }

    [Fact]
    public async Task AResizeStopsAtTheLargestSizeOfTheType()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const type of Array.isArray(item.types) ? item.types : []) { if (type.name === 'ellipse') { type.maxW = 150; } } }");
        await PressTheMiddleOfAsync("ellipse");
        var handle = await SamplePage.BoxOfAsync(opened.View.Locator(".mussel-diagram-overlay [data-handle='se'][data-id='ellipse']"));
        var (left, top) = await OriginAsync();

        await DragAsync((float)(handle.X + (handle.Width / 2) - left), (float)(handle.Y + (handle.Height / 2) - top), 200, 40);

        var shape = opened.View.Locator("g.mussel-diagram-node[data-id='ellipse'] > .mussel-diagram-shape").First;
        await Expect(shape).ToHaveAttributeAsync("rx", "75");
        Assert.InRange((await SamplePage.BoxOfAsync(shape)).Height, 90, 110);
    }

    [Fact]
    public async Task TheConnectToolStartsAtTheNearestPortThatCanStart()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const box of Array.isArray(item.boxes) ? item.boxes : []) { if (box.id === 'rect') { box.ports.find((port) => port.id === 'in').direction = 'both'; } } }");
        var page = opened.Page;
        var preview = opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link");
        await page.Locator("[data-tool='connect']").ClickAsync();
        await Expect(page.Locator("[data-tool='connect']")).ToHaveAttributeAsync("aria-pressed", "true");

        await DragAsync(345, 190, 0, 200, async () =>
        {
            await Expect(preview).ToHaveAttributeAsync("d", new Regex("^M330,190")).ConfigureAwait(true);
            await page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
        });
        await DragAsync(415, 190, 0, 200, async () =>
        {
            await Expect(preview).ToHaveAttributeAsync("d", new Regex("^M430,190")).ConfigureAwait(true);
            await page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
        });
    }

    [Theory]
    [InlineData("box.connectable = false;")]
    [InlineData("box.ports.find((port) => port.id === 'out').max = 0;")]
    public async Task TheConnectToolLeavesAnElementThatCannotConnectAlone(string change)
    {
        opened = await OpenWithScriptArgumentsChangedAsync($"(item) => {{ for (const box of Array.isArray(item.boxes) ? item.boxes : []) {{ if (box.id === 'rect') {{ {change} }} }} }}");
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        await page.Locator("[data-tool='connect']").ClickAsync();
        await Expect(page.Locator("[data-tool='connect']")).ToHaveAttributeAsync("aria-pressed", "true");

        await DragAsync(360, 190, 0, 200, async () => await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveCountAsync(0).ConfigureAwait(true));
        await page.WaitForTimeoutAsync(500);

        await Expect(rect).ToHaveAttributeAsync("transform", "translate(330,160)");
        await Expect(rect).Not.ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(9);
        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task APressOnAnInPortWaitsForWhereTheLinkStarts()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        await UseTheConnectToolAsync();

        await ClickAsync(330, 190);
        await ClickAsync(250, 300);

        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);
        await Expect(opened.View.Locator("g.mussel-diagram-link > path.mussel-diagram-link-hit[d^='M250,276'][d$='L330,190']")).ToHaveCountAsync(1);
    }

    [Theory]
    [InlineData(330, 190)]
    [InlineData(380, 190)]
    public async Task ASecondPressAnywhereOnTheStartEndsTheWait(float x, float y)
    {
        opened = await app.OpenAsync(string.Empty, "server");
        await UseTheConnectToolAsync();

        await ClickAsync(430, 190);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await ClickAsync(x, y);

        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(opened.View.Locator(".mussel-diagram-reason")).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(9);
    }

    [Fact]
    public async Task ThePressedNamesBelowIconsCountAsTheirElements()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        await UseTheConnectToolAsync();

        await ClickAsync(250, 334);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await ClickAsync(250, 334);
        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await ClickAsync(250, 334);
        await ClickAsync(250, 204);

        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);
        await Expect(opened.View.Locator(".mussel-diagram-picker")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task TheLineOfAWaitHidesWhileThePointerIsOutsideTheView()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var preview = opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link");
        await UseTheConnectToolAsync();
        await ClickAsync(250, 300);
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync((float)left + 700, (float)top + 470);
        await Expect(preview).ToHaveCountAsync(1);

        await page.Locator("[data-tool='connect']").HoverAsync();
        await Expect(preview).ToHaveCountAsync(0);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await page.Mouse.MoveAsync((float)left + 700, (float)top + 470);
        await Expect(preview).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task AWaitHidesTheSelectionButtonsAndKeepsTheSelection()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var bar = opened.View.Locator(".mussel-diagram-selection-bar");
        await ClickAsync(550, 340);
        await Expect(bar).ToBeVisibleAsync();
        await UseTheConnectToolAsync();

        await ClickAsync(250, 300);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(bar).ToBeHiddenAsync();
        await opened.Page.Keyboard.PressAsync("Escape");

        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(bar).ToBeVisibleAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='diamond']")).ToHaveAttributeAsync("data-selected", string.Empty);
    }

    [Fact]
    public async Task ADragWhileWaitingConnectsFromWhereItStarts()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        await UseTheConnectToolAsync();
        await ClickAsync(250, 300);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await DragAsync(250, 170, 300, 170, async () => await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking")).ConfigureAwait(true));

        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);
        await Expect(opened.View.Locator("g.mussel-diagram-link > path.mussel-diagram-link-hit[d^='M274,170']")).ToHaveCountAsync(2);
        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
    }

    [Fact]
    public async Task AWaitEndsWhenItsStartIsRemoved()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        await ClickAsync(250, 300);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star2']")).ToHaveAttributeAsync("data-selected", string.Empty);
        await UseTheConnectToolAsync();
        await ClickAsync(250, 300);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await opened.Page.Keyboard.PressAsync("Delete");

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star2']")).ToHaveCountAsync(0);
        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(opened.View.Locator(".mussel-diagram-overlay :is(.mussel-diagram-candidate, .mussel-diagram-connect-start)")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task ASecondPressConnectsAnElementThatWasFarFromTheView()
    {
        opened = await OpenWithTheControllerAsync("large");
        var page = opened.Page;
        await UseTheConnectToolAsync();
        var links = await page.EvaluateAsync<int>("() => { const c = window.diagramController; c.setView(1, 0, 0); c.centerOn('n000'); return c.table.links.size; }");
        await PressTheMiddleOfAsync("n000");
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='n499']")).ToHaveCountAsync(0);

        await page.EvaluateAsync("() => window.diagramController.centerOn('n499')");
        await PressTheMiddleOfAsync("n499");

        await page.WaitForFunctionAsync("(count) => window.diagramController.table.links.size === count + 1", links);
        Assert.True(await page.EvaluateAsync<bool>("() => [...window.diagramController.table.links.values()].some((link) => (link.source === 'n000') && (link.target === 'n499'))"));
    }

    [Fact]
    public async Task PortsThatOnlyShowWhileConnectingAppearOnElementsDrawnAfterTheFirstPress()
    {
        opened = await OpenWithTheControllerAsync("er");
        var page = opened.Page;
        var revealed = opened.View.Locator("g.mussel-diagram-node[data-id='customers'] > .mussel-diagram-port[data-revealed]");
        await UseTheConnectToolAsync();
        await page.EvaluateAsync("() => window.diagramController.setView(4, 150, 190)");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='customers']")).ToHaveCountAsync(0);
        await PressTheMiddleOfAsync("order_items");
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await page.EvaluateAsync("() => window.diagramController.setView(1, 600, 160)");
        await Expect(revealed.First).ToBeVisibleAsync();

        await page.Keyboard.PressAsync("Escape");
        await Expect(revealed).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task ALinkPulledFarFromTheViewConnects()
    {
        opened = await OpenWithTheControllerAsync("large");
        var page = opened.Page;
        await UseTheConnectToolAsync();
        var links = await page.EvaluateAsync<int>("() => { const c = window.diagramController; c.setView(1, 0, 0); c.centerOn('n000'); return c.table.links.size; }");
        await PullALinkFromAsync("n000");

        await page.EvaluateAsync("() => window.diagramController.centerOn('n499')");
        await ReleaseOverAsync("n499");

        await page.WaitForFunctionAsync("(count) => window.diagramController.table.links.size === count + 1", links);
        Assert.True(await page.EvaluateAsync<bool>("() => [...window.diagramController.table.links.values()].some((link) => (link.source === 'n000') && (link.target === 'n499'))"));
    }

    [Fact]
    public async Task AnEndPulledFarFromTheViewReconnects()
    {
        opened = await OpenWithTheControllerAsync("large");
        var page = opened.Page;
        var link = await page.EvaluateAsync<string>("() => { const c = window.diagramController; c.setView(1, 0, 0); c.centerOn('n000'); const { id } = [...c.table.links.values()].find((x) => x.source === 'n000'); c.setSelection([id]); return id; }");
        var end = await SamplePage.BoxOfAsync(opened.View.Locator($".mussel-diagram-overlay [data-end='source'][data-id='{link}']"));
        await page.Mouse.MoveAsync(end.X + (end.Width / 2), end.Y + (end.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(end.X + 40, end.Y + 30, new() { Steps = 4 });

        await page.EvaluateAsync("() => window.diagramController.centerOn('n499')");
        await ReleaseOverAsync("n499");

        await page.WaitForFunctionAsync("(id) => window.diagramController.table.links.get(id).source === 'n499'", link);
    }

    [Fact]
    public async Task ElementsThatScrollIntoViewAreDrawnWhileALinkIsPulled()
    {
        opened = await OpenWithTheControllerAsync("large");
        var page = opened.Page;
        await UseTheConnectToolAsync();
        await page.EvaluateAsync("() => { const c = window.diagramController; c.setView(1, 0, 0); c.centerOn('n000'); }");
        await PullALinkFromAsync("n000");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var y = view.Y + (view.Height / 2);

        await page.Mouse.MoveAsync(view.X + view.Width - 4, y, new() { Steps = 6 });
        await page.WaitForFunctionAsync("() => window.diagramController.view.x < -1500");
        await page.Mouse.MoveAsync(view.X + (view.Width / 2), y, new() { Steps = 4 });

        await WaitForTheNodesInSightAsync();
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-connecting"));
        await page.Mouse.UpAsync();
    }

    [Theory]
    [InlineData("move")]
    [InlineData("select")]
    public async Task ElementsThatScrollIntoViewAreDrawnDuringADrag(string kind)
    {
        opened = await OpenWithTheControllerAsync("large");
        var page = opened.Page;
        await page.EvaluateAsync("() => { const c = window.diagramController; c.setView(1, 0, 0); c.centerOn('n000'); }");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var (x, y) = await MiddleOfAsync("n000");
        if (kind == "select")
        {
            (x, y) = (view.X + 30, view.Y + 60);
            await page.Keyboard.DownAsync("Shift");
        }

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(view.X + view.Width - 4, view.Y + (view.Height / 2), new() { Steps = 6 });
        await page.WaitForFunctionAsync("() => window.diagramController.view.x < -1500");
        await page.Mouse.MoveAsync(view.X + (view.Width / 2), view.Y + (view.Height / 2), new() { Steps = 4 });

        await WaitForTheNodesInSightAsync();
        Assert.Equal(kind, await page.EvaluateAsync<string>("() => window.diagramController.drag.kind"));
        await page.Mouse.UpAsync();
    }

    [Theory]
    [InlineData("large", "n000", "n001", false)]
    [InlineData("large", "n000", "n001", true)]
    [InlineData("mindmap", "features", "goal", false)]
    public async Task ADraggedElementKeepsItsLinksAndItsTreeDrawnFarFromItsPlace(string path, string id, string other, bool resize)
    {
        opened = await OpenWithTheControllerAsync(path);
        var page = opened.Page;
        await page.EvaluateAsync("(id) => { const c = window.diagramController; c.setView(1, 0, 0); c.centerOn(id); c.setSelection([id]); }", id);
        var (x, y) = await MiddleOfAsync(id);
        if (resize)
        {
            var handle = await SamplePage.BoxOfAsync(opened.View.Locator($".mussel-diagram-overlay [data-handle='se'][data-id='{id}']"));
            (x, y) = (handle.X + (handle.Width / 2), handle.Y + (handle.Height / 2));
        }

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 40, y + 30, new() { Steps = 4 });
        await PanFarFromAsync(other);

        Assert.Equal(resize ? "resize" : "move", await page.EvaluateAsync<string>("() => window.diagramController.drag.kind"));
        Assert.Empty(await page.EvaluateAsync<string[]>("() => { const c = window.diagramController; return [...c.drag.moving, ...[...c.drag.links].map((link) => link.id)].filter((id) => !c.element(id)); }"));
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
        await page.WaitForFunctionAsync("(id) => [...window.diagramController.table.linksOf([id])].every((link) => !window.diagramController.element(link.id))", id);
    }

    [Fact]
    public async Task TheTextUnderTheEditorStaysHiddenWhenTheViewIsPannedAwayAndBack()
    {
        opened = await OpenWithTheControllerAsync("state");
        var page = opened.Page;
        var hidden = opened.View.Locator("g.mussel-diagram-node[data-id='waiting'] .mussel-diagram-label[data-editing]");
        await page.EvaluateAsync("() => { const c = window.diagramController; c.options.selectionEnabled = false; c.setView(1, 0, 0); c.centerOn('waiting'); }");
        var (x, y) = await MiddleOfAsync("waiting");
        await page.Mouse.DblClickAsync(x, y);
        await Expect(hidden).ToHaveCountAsync(1);
        await page.Mouse.MoveAsync(x, y + 90);

        await PanFarFromAsync("ordered");
        await page.EvaluateAsync("() => window.diagramController.centerOn('waiting')");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='ordered']")).ToHaveCountAsync(1);

        await Expect(hidden).ToHaveCountAsync(1);
        await page.Keyboard.PressAsync("Escape");
        await Expect(hidden).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task PortsThatOnlyShowWhileConnectingAppearOnElementsDrawnWhileALinkIsPulled()
    {
        opened = await OpenWithTheControllerAsync("er");
        var page = opened.Page;
        var customers = opened.View.Locator("g.mussel-diagram-node[data-id='customers']");
        var revealed = customers.Locator("> .mussel-diagram-port[data-revealed]");
        await UseTheConnectToolAsync();
        await page.EvaluateAsync("() => window.diagramController.setView(4, 150, 190)");
        await Expect(customers).ToHaveCountAsync(0);
        await PullALinkFromAsync("order_items");

        await page.EvaluateAsync("() => window.diagramController.setView(1, 600, 160)");
        await Expect(revealed.First).ToBeVisibleAsync();

        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
        await Expect(revealed).ToHaveCountAsync(0);
        await page.EvaluateAsync("() => window.diagramController.setView(4, 150, 190)");
        await Expect(customers).ToHaveCountAsync(0);
        await page.EvaluateAsync("() => window.diagramController.setView(1, 600, 160)");
        await Expect(customers).ToHaveCountAsync(1);
        await Expect(revealed).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task CandidatesKeepTheirSizeWhenTheViewIsZoomedWhileALinkIsPulled()
    {
        opened = await OpenWithTheControllerAsync("er");
        var page = opened.Page;
        await UseTheConnectToolAsync();
        await PullALinkFromAsync("order_items");
        var size = await page.EvaluateAsync<double>("() => document.querySelector('circle.mussel-diagram-candidate').getAttribute('r') * window.diagramController.view.zoom");

        await page.Keyboard.DownAsync("Control");
        for (var i = 0; i < 5; i++)
        {
            await page.Mouse.WheelAsync(0, -100);
        }

        await page.Keyboard.UpAsync("Control");

        await page.WaitForFunctionAsync("(size) => { const { zoom } = window.diagramController.view; return (zoom > 1.5) && (Math.abs((document.querySelector('circle.mussel-diagram-candidate').getAttribute('r') * zoom) - size) < 0.01); }", size);
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
    }

    [Fact]
    public async Task PressesOfTheConnectToolSelectInAReadOnlyDiagram()
    {
        opened = await app.OpenAsync("lineage", "server");
        await UseTheConnectToolAsync(false);

        await PressTheMiddleOfAsync("orders");

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='orders']")).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
    }

    [Fact]
    public async Task AnotherDiagramEndsTheWaitForASecondPress()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        await UseTheConnectToolAsync();
        await ClickAsync(250, 300);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await opened.Page.EvaluateAsync("() => { const c = window.diagramController; c.setTable({ version: c.table.version, boxes: [...c.table.boxes.values()], links: [...c.table.links.values()] }, true); }");

        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
    }

    [Fact]
    public async Task AnInPortAtItsLimitMovesItsElementInsteadOfDrawingALink()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const box of Array.isArray(item.boxes) ? item.boxes : []) { if (box.id === 'rect') { box.ports.find((port) => port.id === 'in').max = 0; } } }");
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(9);

        await DragAsync(330, 190, 0, 60, async () =>
        {
            await Expect(rect).Not.ToHaveAttributeAsync("transform", "translate(330,160)").ConfigureAwait(true);
            await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveCountAsync(0).ConfigureAwait(true);
        });

        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(9);
    }

    [Fact]
    public async Task ChangedPanBoundsMoveTheViewAtOnce()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var before = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await opened.Page.EvaluateAsync("() => window.diagramController.setOptions({ ...window.diagramController.options, panBounds: { x: 2000, y: 2000, width: 3000, height: 3000 } })");

        await Expect(viewport).Not.ToHaveAttributeAsync("transform", before);
        Assert.True(await opened.Page.EvaluateAsync<bool>("() => { const view = window.diagramController.view; return (-view.x / view.zoom >= 2000) && (-view.y / view.zoom >= 2000); }"));
    }

    [Fact]
    public async Task AChangedDetailZoomTakesEffectAtOnce()
    {
        opened = await OpenWithTheControllerAsync("large");
        var stage = opened.View.Locator(".mussel-diagram-stage");
        await Expect(stage).ToHaveClassAsync(new Regex("mussel-diagram-low-detail"));

        await opened.Page.EvaluateAsync("() => window.diagramController.setOptions({ ...window.diagramController.options, detailZoom: 0 })");

        await Expect(stage).Not.ToHaveClassAsync(new Regex("mussel-diagram-low-detail"));
    }

    [Fact]
    public async Task ThePreviewLineIsRoundedLikeItsTypeWhileConnectingAndPlacing()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const type of Array.isArray(item.linkTypes) ? item.linkTypes : []) { type.radius = 8; } }");
        var preview = opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link");

        await DragAsync(430, 190, -130, 330, async () => await Expect(preview).ToHaveAttributeAsync("d", new Regex("Q")).ConfigureAwait(true));

        await Expect(opened.View.Locator(".mussel-diagram-picker")).ToBeVisibleAsync();
        await Expect(preview).ToHaveAttributeAsync("d", new Regex("Q"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ACoverHoldsTheCursorOnlyDuringAnOperation(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var cover = opened.View.Locator(".mussel-diagram-cursor");
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(9);
        await Expect(cover).ToBeHiddenAsync();

        await DragAsync(430, 190, -100, 0, async () =>
        {
            await Expect(cover).ToBeVisibleAsync().ConfigureAwait(true);
            await Expect(cover).ToHaveCSSAsync("cursor", "not-allowed").ConfigureAwait(true);
            Assert.True(await cover.EvaluateAsync<bool>("cover => cover.hasPointerCapture(1)").ConfigureAwait(true));
        });

        await Expect(cover).ToBeHiddenAsync();

        await DragAsync(250, 170, 60, 40, async () =>
        {
            await Expect(cover).ToHaveCSSAsync("cursor", "move").ConfigureAwait(true);
            Assert.True(await cover.EvaluateAsync<bool>("cover => cover.hasPointerCapture(1)").ConfigureAwait(true));
        });

        await Expect(cover).ToBeHiddenAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task CommandKeysWaitUntilTheDragEnds(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");

        await DragAsync(250, 170, 60, 40, async () => await opened.Page.Keyboard.PressAsync("Delete").ConfigureAwait(true));

        await Expect(star1).Not.ToHaveAttributeAsync("transform", "translate(226,146)");
        await Expect(star1).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Delete");
        await Expect(star1).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task KeysOutsideTypingWorkWhileEditingText(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var model = await view.Locator("g.mussel-diagram-node[data-id='model'] > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        await opened.Page.Mouse.ClickAsync(model.X + (model.Width / 2), model.Y + (model.Height / 2));
        await Expect(view.Locator("g.mussel-diagram-node[data-id='model'][data-selected]")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Delete");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='agent']")).ToHaveClassAsync(new Regex("mussel-diagram-error"));
        var label = await view.Locator("g.mussel-diagram-node[data-id='reply'] > text.mussel-diagram-label").BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not shown.");

        await opened.Page.Mouse.DblClickAsync(label.X + (label.Width / 2), label.Y + (label.Height / 2));
        var editor = view.Locator("textarea.mussel-diagram-text-editor");
        await Expect(editor).ToBeVisibleAsync();
        await opened.Page.Keyboard.PressAsync("F8");

        await Expect(view.Locator("g.mussel-diagram-node[data-id='agent'][data-selected]")).ToHaveCountAsync(1);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='reply'][data-selected]")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheTextEditorKeepsItsOwnKeys(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await DragAsync(250, 170, 60, 40, null);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", "translate(226,146)");
        var moved = (await star1.GetAttributeAsync("transform") ?? string.Empty).TrimEnd();
        await page.Keyboard.PressAsync("Control+Z");
        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");

        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+Shift+Z");
        await page.WaitForTimeoutAsync(500);
        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");
        await page.Keyboard.PressAsync("Escape");
        await Expect(editor).ToHaveCountAsync(0);
        await page.Keyboard.PressAsync("Control+Shift+Z");
        await Expect(star1).ToHaveAttributeAsync("transform", moved);

        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.TypeAsync("x");
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.View.Locator(".mussel-diagram-picker")).ToHaveCountAsync(0);
        await Expect(star1.Locator("text.mussel-diagram-label[data-label='星 1x']")).ToHaveCountAsync(1);
    }

    [Theory]
    [InlineData("", "Tab")]
    [InlineData("?wait=true", "Shift+Tab")]
    public async Task ATabOfACommandCommitsTheTextAndThenRunsTheCommand(string path, string key)
    {
        opened = await OpenWithScriptArgumentsChangedAsync(KeyGivenTo("Duplicate", key), path);
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var (left, top) = await OriginAsync();

        await page.Mouse.DblClickAsync((float)left + 250, (float)top + 204);
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Star T");
        await page.Keyboard.PressAsync(key);

        await Expect(opened.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(14);
        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='Star T']")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected] > text.mussel-diagram-label[data-label='Star T']")).ToHaveCountAsync(1);
        await Expect(opened.Sink).ToBeFocusedAsync();
    }

    [Fact]
    public async Task ATabOfACommandRunsNothingWhenTheTextIsRejected()
    {
        opened = await OpenWithScriptArgumentsChangedAsync(KeyGivenTo("Duplicate", "Tab"));
        var page = opened.Page;
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.commands = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name === 'ExecuteCommandAsync') {
                        window.commands.push(args[0]);
                    }
                    return name === 'CommitTextAsync' ? invoke.call(this, name, 'missing', ...args.slice(1)) : invoke.call(this, name, ...args);
                };
            }
            """);
        var (left, top) = await OriginAsync();

        await page.Mouse.DblClickAsync((float)left + 250, (float)top + 204);
        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Star T");
        await page.Keyboard.PressAsync("Tab");

        await Expect(opened.View.Locator(".mussel-diagram-reason")).ToBeVisibleAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='星 1']")).ToHaveCountAsync(1);
        await page.WaitForTimeoutAsync(300);
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.commands.length"));
        await Expect(opened.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(13);
    }

    [Fact]
    public async Task ATabOfADisabledCommandCommitsTheTextAndMovesTheFocusOn()
    {
        opened = await OpenWithScriptArgumentsChangedAsync(KeyGivenTo("Ungroup", "Tab"));
        var page = opened.Page;
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.calls = 0;
                proto.invokeMethodAsync = function (...args) {
                    window.calls++;
                    return invoke.apply(this, args).finally(() => window.calls--);
                };
            }
            """);
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var (left, top) = await OriginAsync();

        await page.Mouse.DblClickAsync((float)left + 250, (float)top + 204);
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Star T");
        await page.WaitForFunctionAsync("() => window.calls === 0");
        await page.Keyboard.PressAsync("Tab");

        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='Star T']")).ToHaveCountAsync(1);
        await Expect(opened.Sink).Not.ToBeFocusedAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(13);
    }

    [Fact]
    public async Task ATabOfACommandIsLeftToCSharpWhileTheSelectionIsUnanswered()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const command of Array.isArray(item) ? item : []) { if (command && (command.name === 'Duplicate')) { command.keys = ['Tab']; command.enabled = false; } else if (command && Array.isArray(command.keys)) { command.keys = command.keys.filter((x) => x !== 'Tab'); } } }");
        var page = opened.Page;
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                proto.invokeMethodAsync = function (name, ...args) {
                    const result = invoke.call(this, name, ...args);
                    return name === 'OnSelectionChangedAsync' ? new Promise(() => { }) : result;
                };
            }
            """);
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var (left, top) = await OriginAsync();

        await page.Mouse.DblClickAsync((float)left + 250, (float)top + 204);
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Star T");
        await page.Keyboard.PressAsync("Tab");

        await Expect(opened.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(14);
        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='Star T']")).ToHaveCountAsync(1);
        await Expect(opened.Sink).ToBeFocusedAsync();
    }

    [Fact]
    public async Task ATabOfACommandDoesNothingWhileAWaitCommitAwaitsItsAnswer()
    {
        opened = await OpenWithScriptArgumentsChangedAsync(KeyGivenTo("Duplicate", "Tab"), "?wait=true");
        var page = opened.Page;
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.held = [];
                window.commands = [];
                window.calls = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    window.calls++;
                    if (name === 'ExecuteCommandAsync') {
                        window.commands.push(args[0]);
                    }
                    const call = () => invoke.call(this, name, ...args);
                    const result = name === 'CommitTextAsync' ? new Promise((resolve) => window.held.push(() => resolve(call()))) : call();
                    return result.finally(() => window.calls--);
                };
            }
            """);
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var (left, top) = await OriginAsync();

        await page.Mouse.DblClickAsync((float)left + 250, (float)top + 204);
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Star T");
        await page.Keyboard.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => window.held.length === 1");
        await page.Keyboard.PressAsync("Tab");
        await page.EvaluateAsync("() => window.held[0]()");

        await Expect(editor).ToHaveCountAsync(0);
        await page.WaitForFunctionAsync("() => window.calls === 0");
        Assert.Empty(await page.EvaluateAsync<string[]>("() => window.commands"));
        await Expect(opened.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(13);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='Star T']")).ToHaveCountAsync(1);
        await Expect(opened.Sink).ToBeFocusedAsync();
    }

    [Fact]
    public async Task AnInputPressedOutsideTheViewKeepsTheFocusWhenTheTextIsCommitted()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var search = page.Locator(".mussel-diagram-palette-search");
        var (left, top) = await OriginAsync();

        await page.Mouse.DblClickAsync((float)left + 250, (float)top + 204);
        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Star T");
        await search.ClickAsync();
        await page.Keyboard.TypeAsync("abc");

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='Star T']")).ToHaveCountAsync(1);
        await Expect(search).ToBeFocusedAsync();
        await Expect(search).ToHaveValueAsync("abc");
    }

    [Fact]
    public async Task ARenderOfAnEarlierMoveKeepsTheLaterMoveShown()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldMoves.push(() => resolve(invoke.call(this, name, ...args))));
                };
            }
            """);

        await DragAsync(250, 170, 60, 0, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await DragAsync(310, 170, 0, 40, null);
        var shown = await star1.GetAttributeAsync("transform") ?? string.Empty;
        var version = await opened.View.GetAttributeAsync("data-version");
        await page.EvaluateAsync("() => window.heldMoves[0]()");
        await Expect(opened.View).Not.ToHaveAttributeAsync("data-version", version!);
        var afterEarlier = await star1.GetAttributeAsync("transform");
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 2");
        await page.EvaluateAsync("() => window.heldMoves[1]()");

        Assert.Equal(shown, afterEarlier);
        await Expect(star1).ToHaveAttributeAsync("transform", shown.TrimEnd());
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AMovedLinkShowsTheRouteOfItsOwnRender(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='star1-triangle'] > path.mussel-diagram-link-line");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.answeredMoves = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    const result = invoke.call(this, name, ...args);
                    if (name === 'CommitMoveAsync') {
                        result.then(() => setTimeout(() => window.answeredMoves++));
                    }
                    return result;
                };
            }
            """);

        await DragAsync(250, 170, 0, 20, null);
        await page.WaitForFunctionAsync("() => window.answeredMoves === 1");
        var shown = await line.GetAttributeAsync("d");
        await page.Keyboard.PressAsync("Control+Z");
        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");
        await page.Keyboard.PressAsync("Control+Y");
        await Expect(star1).Not.ToHaveAttributeAsync("transform", "translate(226,146)");

        await Expect(line).ToHaveAttributeAsync("d", shown!);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AResizeLeavesTheRouteOfALinkItDoesNotMoveToTheRender(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='star1-triangle'] > path.mussel-diagram-link-line");
        var route = await line.GetAttributeAsync("d") ?? throw new InvalidOperationException("The link has no path.");
        var handle = opened.View.Locator(".mussel-diagram-overlay [data-handle='e'][data-id='triangle']");
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 600, (float)top + 230);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-handle][data-id='triangle']")).ToHaveCountAsync(8);
        var before = await SamplePage.BoxOfAsync(handle);

        await DragAsync(624, 230, 20, 0, async () => Assert.NotEqual(route, await line.GetAttributeAsync("d").ConfigureAwait(true)));

        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-resize-frame")).ToHaveCountAsync(0);
        var after = await SamplePage.BoxOfAsync(handle);
        Assert.InRange(after.X - before.X, 10, 30);
        await Expect(line).ToHaveAttributeAsync("d", route);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnEscapedDragKeepsWhatARenderDrewDuringIt(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='star1-triangle'] > path.mussel-diagram-link-line");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldMoves.push(() => resolve(invoke.call(this, name, ...args))));
                };
            }
            """);

        await DragAsync(250, 170, 0, 20, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await Expect(line).ToHaveAttributeAsync("d", "M274,190L430,190L430,230L566,230 ");
        await DragAsync(250, 190, 30, 0, async () =>
        {
            await Expect(line).ToHaveAttributeAsync("d", "M298,190L440,190L440,230L566,230 ").ConfigureAwait(true);
            await page.EvaluateAsync("() => window.heldMoves[0]()").ConfigureAwait(true);
            await Expect(line).ToHaveAttributeAsync("d", "M298,190L440,190L440,230L566,230").ConfigureAwait(true);
            await page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
        });

        await Expect(line).ToHaveAttributeAsync("d", "M274,190L294,190L294,230L566,230");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALinkInHandFollowsItsOtherEndWhileThePointerIsStill(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='star1-triangle'] > path.mussel-diagram-link-line");
        await DragAsync(600, 230, 0, 60, null);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='triangle']")).ToHaveAttributeAsync("transform", "translate(576,266)");

        await DragAsync(250, 170, 0, 40, async () =>
        {
            await Expect(line).ToHaveAttributeAsync("d", "M274,214L430,214L430,290L566,290").ConfigureAwait(true);
            await page.EvaluateAsync("() => document.querySelector(\"[data-action='undo']\").click()").ConfigureAwait(true);
            await Expect(line).ToHaveAttributeAsync("d", "M274,220L566,220").ConfigureAwait(true);
            await page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
        });
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALinkStaysOnTheOutlineOfAPathDuringADrag(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var hexagon = opened.View.Locator("g.mussel-diagram-node[data-id='hexagon']");
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='hexagon-card'] > path.mussel-diagram-link-hit");
        await Expect(line).ToHaveAttributeAsync("d", new Regex("^M429.92,686.56L"));

        await DragAsync(360, 690, 0, -40, async () => await Expect(line).ToHaveAttributeAsync("d", new Regex("^M435.22,653.63L")).ConfigureAwait(true));

        await Expect(hexagon).ToHaveAttributeAsync("transform", "translate(320,620)");
        await Expect(line).ToHaveAttributeAsync("d", new Regex("^M435.22,653.63L"));

        await DragAsync(360, 650, 0, 40, async () => await Expect(line).ToHaveAttributeAsync("d", new Regex("^M429.92,686.56L")).ConfigureAwait(true));
    }

    [Fact]
    public async Task WhatARenderLeavesInPlaceGoesBackAfterAMove()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const link of Array.isArray(item.links) ? item.links : []) { if (link.id === 'star1-triangle') { link.tree = true; } } }");
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var triangle = opened.View.Locator("g.mussel-diagram-node[data-id='triangle']");
        var start = await triangle.GetAttributeAsync("transform") ?? throw new InvalidOperationException("The node has no position.");

        await DragAsync(250, 170, 0, 40, async () => await Expect(triangle).Not.ToHaveAttributeAsync("transform", start).ConfigureAwait(true));

        await Expect(triangle).ToHaveAttributeAsync("transform", start);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", "translate(226,146)");
    }

    private static string KeyGivenTo(string command, string key) =>
        $$"""(item) => { for (const command of Array.isArray(item) ? item : []) { if (command && (command.name === '{{command}}')) { command.keys = ['{{key}}']; } else if (command && Array.isArray(command.keys)) { command.keys = command.keys.filter((x) => x !== '{{key}}'); } } }""";

    private async Task<(double X, double Y)> OriginAsync()
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        return (box.X, box.Y);
    }

    [Fact]
    public async Task ACommandThatWaitedSendsTheCurrentSelectionAfterIt()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                window.calls = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if ((name === 'ExecuteCommandAsync') || (name === 'OnSelectionChangedAsync')) {
                        window.calls.push(name + ' ' + JSON.stringify(args[args.length - 2]));
                    }
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldMoves.push(() => resolve(invoke.call(this, name, ...args))));
                };
            }
            """);

        await DragAsync(250, 170, 60, 0, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await page.Keyboard.PressAsync("Control+L");
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await page.WaitForFunctionAsync("() => window.calls.some((x) => x.startsWith('OnSelectionChangedAsync') && x.includes('rect'))");
        await page.EvaluateAsync("() => window.heldMoves[0]()");
        await page.WaitForFunctionAsync("() => window.calls.some((x) => x.startsWith('ExecuteCommandAsync'))");

        await page.WaitForFunctionAsync(
            "() => window.calls[window.calls.length - 1].startsWith('OnSelectionChangedAsync') && window.calls[window.calls.length - 1].includes('rect')",
            null,
            new() { Timeout = 5000 });
    }

    [Fact]
    public async Task ACommandThatChangesTheSelectionSendsNoSelectionBack()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.calls = [];
                window.commandsDone = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    window.calls.push(name);
                    const result = invoke.call(this, name, ...args);
                    if (name === 'ExecuteCommandAsync') {
                        result.then(() => setTimeout(() => window.commandsDone++, 0), () => { });
                    }
                    return result;
                };
            }
            """);
        var start = await star1.GetAttributeAsync("transform") ?? throw new InvalidOperationException("The node has no position.");
        await DragAsync(250, 170, 60, 0, null);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", start);
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.EvaluateAsync("() => { window.calls = []; }");

        await page.Keyboard.PressAsync("Control+Z");
        await Expect(star1).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.WaitForFunctionAsync("() => window.commandsDone === 1");

        var calls = await page.EvaluateAsync<string[]>("() => window.calls");
        Assert.Contains("ExecuteCommandAsync", calls);
        Assert.DoesNotContain("OnSelectionChangedAsync", calls);
    }

    [Fact]
    public async Task ACommandResendsASelectionThatArrivedBeforeItWasSent()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldUndo = null;
                window.selected = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if ((name === 'ExecuteCommandAsync') && (args[0] === 'Undo') && !window.heldUndo) {
                        return new Promise((resolve) => { window.heldUndo = () => resolve(invoke.call(this, name, ...args)); });
                    }
                    const result = invoke.call(this, name, ...args);
                    if (name === 'OnSelectionChangedAsync') {
                        result.then(() => window.selected.push(JSON.stringify(args[0])), () => { });
                    }
                    return result;
                };
            }
            """);
        var start = await star1.GetAttributeAsync("transform") ?? throw new InvalidOperationException("The node has no position.");
        await DragAsync(250, 170, 60, 0, null);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", start);
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.WaitForFunctionAsync("() => window.selected.includes(JSON.stringify(['rect']))");
        await page.EvaluateAsync("() => { window.selected = []; }");

        await page.Keyboard.PressAsync("Control+Z");
        await page.WaitForFunctionAsync("() => window.heldUndo !== null");
        await page.Keyboard.PressAsync("Delete");
        await page.EvaluateAsync("() => window.heldUndo()");
        await Expect(rect).ToHaveCountAsync(0);
        await Expect(star1).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.WaitForFunctionAsync("() => window.selected.includes(JSON.stringify(['star1']))", null, new() { Timeout = 5000 });
        await page.Keyboard.PressAsync("Delete");

        await Expect(star1).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task AResizeStartedOnARejectedMoveResizesTheBoxWhereItWentBack()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var shape = opened.View.Locator("g.mussel-diagram-node[data-id='rect'] > rect.mussel-diagram-shape");
        var start = await rect.GetAttributeAsync("transform") ?? throw new InvalidOperationException("The node has no position.");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldMoves.push(() => resolve(invoke.call(this, name, args[0], 2e12, ...args.slice(2)))));
                };
            }
            """);

        await DragAsync(380, 190, 60, 0, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await Expect(rect).Not.ToHaveAttributeAsync("transform", start);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-handle]")).ToHaveCountAsync(8);
        await DragAsync(490, 220, 30, 70, async () =>
        {
            await page.EvaluateAsync("() => window.heldMoves[0]()").ConfigureAwait(true);
            await Expect(rect).ToHaveAttributeAsync("transform", start).ConfigureAwait(true);
        });

        await Expect(shape).ToHaveAttributeAsync("width", "130");
        await Expect(rect).ToHaveAttributeAsync("transform", start);
        await Expect(shape).ToHaveAttributeAsync("height", "130");
    }

    [Fact]
    public async Task AMoveStartedOnARejectedMoveSnapsFromWhereItWentBack()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        Assert.Equal("translate(330,160)", await rect.GetAttributeAsync("transform"));
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                window.movesDone = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if ((name !== 'CommitMoveAsync') || (window.heldMoves.length > 0)) {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldMoves.push(() => {
                        const result = invoke.call(this, name, args[0], 2e12, ...args.slice(2));
                        result.then(() => setTimeout(() => window.movesDone++, 0), () => { });
                        resolve(result);
                    }));
                };
            }
            """);

        await page.Keyboard.DownAsync("Alt");
        await DragAsync(380, 190, 63, 0, null);
        await page.Keyboard.UpAsync("Alt");
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await Expect(rect).ToHaveAttributeAsync("transform", new Regex(@"^translate\(393,160\) ?$"));
        await DragAsync(443, 190, 40, 0, async () =>
        {
            await page.EvaluateAsync("() => window.heldMoves[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.movesDone === 1").ConfigureAwait(true);
            await Expect(rect).ToHaveAttributeAsync("transform", "translate(370,156)").ConfigureAwait(true);
        });

        await Expect(rect).ToHaveAttributeAsync("transform", "translate(370,156)");
    }

    [Theory]
    [InlineData(2e12, 226)]
    [InlineData(100, 326)]
    public async Task TheTextEditorFollowsItsElementToWhereTheAnswerOfAMovePutsIt(double dx, int x)
    {
        const string offset =
            """
            () => new Promise((resolve) => setTimeout(() => {
                const editor = document.querySelector('textarea.mussel-diagram-text-editor').getBoundingClientRect();
                const label = document.querySelector("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label").getBoundingClientRect();
                resolve((editor.left + (editor.width / 2)) - (label.left + (label.width / 2)));
            }, 300))
            """;
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await page.EvaluateAsync(
            """
            dx => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldMoves.push(() => resolve(invoke.call(this, name, args[0], dx, 0, ...args.slice(3)))));
                };
            }
            """,
            dx);
        await DragAsync(250, 170, 60, 0, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        var label = await opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label").BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not shown.");
        await page.Mouse.DblClickAsync(label.X + (label.Width / 2), label.Y + (label.Height / 2));
        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToBeVisibleAsync();
        var aligned = await page.EvaluateAsync<double>(offset);

        await page.EvaluateAsync("() => window.heldMoves[0]()");

        await Expect(star1).ToHaveAttributeAsync("transform", $"translate({x},146)");
        Assert.InRange(await page.EvaluateAsync<double>(offset), aligned - 1, aligned + 1);
    }

    [Fact]
    public async Task AResizeGrabbedWhileALaterMoveWaitsKeepsThatMove()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var shape = opened.View.Locator("g.mussel-diagram-node[data-id='rect'] > rect.mussel-diagram-shape");
        Assert.Equal("translate(330,160)", await rect.GetAttributeAsync("transform"));
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldMoves.push(() => resolve(invoke.call(this, name, ...args))));
                };
            }
            """);

        await page.Keyboard.DownAsync("Alt");
        await DragAsync(380, 190, 60, 0, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await DragAsync(440, 190, 40, 0, null);
        await Expect(rect).ToHaveAttributeAsync("transform", new Regex(@"^translate\(430,160\) ?$"));
        await page.EvaluateAsync("() => window.heldMoves[0]()");
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 2");
        await page.WaitForFunctionAsync("() => { const handle = document.querySelector(\".mussel-diagram [data-handle='nw']\"); return (handle !== null) && (Number(handle.getAttribute('x')) + (Number(handle.getAttribute('width')) / 2) === 390); }");
        await DragAsync(390, 160, -30, -20, null);
        await page.Keyboard.UpAsync("Alt");
        await page.EvaluateAsync("() => window.heldMoves[1]()");

        await Expect(shape).ToHaveAttributeAsync("width", "130");
        await Expect(shape).ToHaveAttributeAsync("height", "80");
        await Expect(rect).ToHaveAttributeAsync("transform", "translate(400,140)");
    }

    [Fact]
    public async Task AResizeStopsWhenARejectedReconnectTakesALinkOffTheBox()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var hit = opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1'] > path.mussel-diagram-link-hit");
        var shape = opened.View.Locator("g.mussel-diagram-node[data-id='rect'] > rect.mussel-diagram-shape");
        var path = await hit.GetAttributeAsync("d") ?? throw new InvalidOperationException("The link has no path.");
        var width = await shape.GetAttributeAsync("width") ?? throw new InvalidOperationException("The node has no width.");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldReconnects = [];
                window.reconnectsDone = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitReconnectAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldReconnects.push(() => {
                        const result = invoke.call(this, name, args[0], args[1], 'missing', ...args.slice(3));
                        result.then(() => setTimeout(() => window.reconnectsDone++, 0), () => { });
                        resolve(result);
                    }));
                };
            }
            """);
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 200, (float)top + 180);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-end='target'][data-id='pin-star1']")).ToHaveCountAsync(1);
        await DragAsync(226, 180, 104, 10, null);
        await page.WaitForFunctionAsync("() => window.heldReconnects.length === 1");
        await Expect(opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1']")).ToHaveAttributeAsync("data-reconnecting", string.Empty);
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-handle]")).ToHaveCountAsync(8);

        await DragAsync(430, 220, 30, 70, async () =>
        {
            await page.EvaluateAsync("() => window.heldReconnects[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.reconnectsDone === 1").ConfigureAwait(true);
        });

        await Expect(hit).ToHaveAttributeAsync("d", path);
        await Expect(shape).ToHaveAttributeAsync("width", width);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task AMoveStopsUntilTheReleaseWhenARejectedReconnectTakesALinkOffTheBox(bool live, bool moveOn)
    {
        if (live)
        {
            opened = await app.OpenAsync(string.Empty, "server");
        }
        else
        {
            opened = await OpenWithFramedMovesAsync();
        }

        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var star2 = opened.View.Locator("g.mussel-diagram-node[data-id='star2']");
        var hit = opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1'] > path.mussel-diagram-link-hit");
        var path = await hit.GetAttributeAsync("d") ?? throw new InvalidOperationException("The link has no path.");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldReconnects = [];
                window.reconnectsDone = 0;
                window.clicks = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name === 'OnClickedAsync') {
                        window.clicks++;
                    }
                    if (name !== 'CommitReconnectAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldReconnects.push(() => {
                        const result = invoke.call(this, name, args[0], args[1], 'missing', ...args.slice(3));
                        result.then(() => setTimeout(() => window.reconnectsDone++, 0), () => { });
                        resolve(result);
                    }));
                };
            }
            """);
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 200, (float)top + 180);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-end='target'][data-id='pin-star1']")).ToHaveCountAsync(1);
        await DragAsync(226, 180, 104, 10, null);
        await page.WaitForFunctionAsync("() => window.heldReconnects.length === 1");
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await page.Keyboard.DownAsync("Shift");
        await page.Mouse.ClickAsync((float)left + 250, (float)top + 300);
        await page.Keyboard.UpAsync("Shift");
        await Expect(star2).ToHaveAttributeAsync("data-selected", string.Empty);
        var clicks = 0;

        await DragAsync(380, 190, 60, 40, async () =>
        {
            await page.EvaluateAsync("() => window.heldReconnects[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.reconnectsDone === 1").ConfigureAwait(true);
            clicks = await page.EvaluateAsync<int>("() => window.clicks").ConfigureAwait(true);
            if (moveOn)
            {
                await page.Mouse.MoveAsync((float)left + 480, (float)top + 260, new() { Steps = 5 }).ConfigureAwait(true);
            }
        });

        await Expect(hit).ToHaveAttributeAsync("d", path);
        await Expect(rect).ToHaveAttributeAsync("transform", "translate(330,160)");
        await Expect(star2).ToHaveAttributeAsync("transform", "translate(226,276)");
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(star2).ToHaveAttributeAsync("data-selected", string.Empty);
        Assert.Equal(clicks, await page.EvaluateAsync<int>("() => new Promise((resolve) => setTimeout(() => resolve(window.clicks), 300))"));
    }

    [Fact]
    public async Task AGroupMoveStopsWhenARejectedMoveTakesANodeBackOutOfTheGroup()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='right']");
        await HoldTheFirstMoveAsync();
        await DragAsync(380, 190, 200, 40, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await Expect(rect).Not.ToHaveAttributeAsync("transform", "translate(330,160)");
        var label = await opened.View.Locator("g.mussel-diagram-group[data-id='right'] > text.mussel-diagram-label").BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not shown.");
        var (left, top) = await OriginAsync();

        await DragAsync((float)(label.X + 10 - left), (float)(label.Y + (label.Height / 2) - top), 0, 20, async () =>
        {
            await page.EvaluateAsync("() => window.heldMoves[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.movesDone === 1").ConfigureAwait(true);
        });

        await Expect(rect).ToHaveAttributeAsync("transform", "translate(330,160)");
        await Expect(group).ToHaveAttributeAsync("transform", "translate(470,100)");
    }

    [Fact]
    public async Task TheFrameOfAMoveTakesTheSizeOfWhereTheElementsWentBack()
    {
        opened = await OpenWithFramedMovesAsync();
        var page = opened.Page;
        var star2 = opened.View.Locator("g.mussel-diagram-node[data-id='star2']");
        var frame = opened.View.Locator(".mussel-diagram-drag-frame");
        await HoldTheFirstMoveAsync();
        await page.Keyboard.DownAsync("Alt");
        await DragAsync(250, 300, 0, 60, null);
        await page.Keyboard.UpAsync("Alt");
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await Expect(star2).ToHaveAttributeAsync("transform", new Regex(@"^translate\(226,336\) ?$"));
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await page.Keyboard.DownAsync("Shift");
        await page.Mouse.ClickAsync((float)left + 250, (float)top + 360);
        await page.Keyboard.UpAsync("Shift");
        await Expect(star2).ToHaveAttributeAsync("data-selected", string.Empty);

        await DragAsync(380, 190, 40, 0, async () =>
        {
            await Expect(frame).ToHaveAttributeAsync("height", "224").ConfigureAwait(true);
            await page.EvaluateAsync("() => window.heldMoves[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.movesDone === 1").ConfigureAwait(true);
            await Expect(frame).ToHaveAttributeAsync("height", "164").ConfigureAwait(true);
            await page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
        });
    }

    [Fact]
    public async Task AMoveMarksItsDropTargetAgainWhenARejectionTakesTheNodeBackOutOfTheGroup()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='right']");
        await HoldTheFirstMoveAsync();
        await DragAsync(380, 190, 200, 40, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");

        await DragAsync(580, 230, 20, 0, async () =>
        {
            await Expect(group).Not.ToHaveAttributeAsync("data-drop-target", string.Empty).ConfigureAwait(true);
            await page.EvaluateAsync("() => window.heldMoves[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.movesDone === 1").ConfigureAwait(true);
            await Expect(group).ToHaveAttributeAsync("data-drop-target", string.Empty).ConfigureAwait(true);
            await page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
        });
    }

    [Theory]
    [InlineData(350)]
    [InlineData(240)]
    public async Task AMoveDropsItsTargetLookWhenAFailedMoveLeavesItsElementsInTwoParents(float dy)
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const type of Array.isArray(item.types) ? item.types : []) { if (type.name === 'star') { type.topLevel = false; } } }");
        var page = opened.Page;
        var triangle = opened.View.Locator("g.mussel-diagram-node[data-id='triangle']");
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='group']");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                window.movesDone = 0;
                window.moveCalls = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name === 'CommitMoveAsync') {
                        window.moveCalls++;
                    }
                    if ((name !== 'CommitMoveAsync') || (window.heldMoves.length > 0)) {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve, reject) => window.heldMoves.push(() => {
                        reject(new Error(name));
                        setTimeout(() => window.movesDone++, 0);
                    }));
                };
            }
            """);
        await page.Keyboard.DownAsync("Alt");
        await DragAsync(600, 230, -220, 100, null);
        await page.Keyboard.UpAsync("Alt");
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await Expect(triangle).ToHaveAttributeAsync("transform", new Regex(@"^translate\(356,306\) ?$"));
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 250, (float)top + 170);
        await page.Keyboard.DownAsync("Shift");
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 330);
        await page.Keyboard.UpAsync("Shift");
        await Expect(triangle).ToHaveAttributeAsync("data-selected", string.Empty);

        await DragAsync(250, 170, 0, dy, async () =>
        {
            if (dy > 300)
            {
                await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-not-allowed")).ConfigureAwait(true);
            }
            else
            {
                await Expect(group).ToHaveAttributeAsync("data-drop-target", string.Empty).ConfigureAwait(true);
            }

            await page.EvaluateAsync("() => window.heldMoves[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.movesDone === 1").ConfigureAwait(true);
            await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-not-allowed")).ConfigureAwait(true);
            await Expect(opened.View.Locator(".mussel-diagram-reason")).ToHaveCountAsync(0).ConfigureAwait(true);
            await Expect(group).Not.ToHaveAttributeAsync("data-drop-target", string.Empty).ConfigureAwait(true);
        });

        await page.WaitForFunctionAsync("() => window.moveCalls === 2");
    }

    [Fact]
    public async Task ASelectionOfCSharpThatCrossesAClickLeavesTheClickedLink()
    {
        opened = await OpenHoldingTheSelectionsOfCSharpAsync();
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1']");
        await DragAsync(250, 170, 60, 0, null);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", "translate(226,146)");
        await page.EvaluateAsync("() => { window.holdSelects = true; }");
        await page.Keyboard.PressAsync("Control+Z");
        await page.WaitForFunctionAsync("() => window.heldSelects.length === 1");
        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 200, (float)top + 180);
        await Expect(link).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(page.Locator("[data-panel='look'] [data-field='link-dash']")).ToHaveCountAsync(1);

        await page.EvaluateAsync("() => window.heldSelects[0]()");

        await Expect(link).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(star1).Not.ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(page.Locator("[data-panel='look'] [data-field='link-dash']")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task ASelectionOfCSharpThatCrossesAMoveLeavesTheMovedNode()
    {
        opened = await OpenHoldingTheSelectionsOfCSharpAsync();
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1']");
        var hit = opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1'] > path.mussel-diagram-link-hit");
        var path = await hit.GetAttributeAsync("d") ?? throw new InvalidOperationException("The link has no path.");
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 200, (float)top + 180);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-end='target'][data-id='pin-star1']")).ToHaveCountAsync(1);
        await DragAsync(226, 180, 104, 10, null);
        await Expect(hit).Not.ToHaveAttributeAsync("d", path);
        await Expect(link).Not.ToHaveAttributeAsync("data-reconnecting", string.Empty);
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(page.Locator("[data-panel='look'] [data-field='box-fill']")).ToHaveCountAsync(1);
        await page.EvaluateAsync("() => { window.holdSelects = true; }");
        await page.Keyboard.PressAsync("Control+Z");
        await page.WaitForFunctionAsync("() => window.heldSelects.length === 1");

        await DragAsync(380, 190, 40, 0, null);
        await Expect(rect).Not.ToHaveAttributeAsync("transform", "translate(330,160)");
        await page.EvaluateAsync("() => window.heldSelects[0]()");

        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(link).Not.ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(page.Locator("[data-panel='look'] [data-field='box-fill']")).ToHaveCountAsync(1);
        await Expect(page.Locator("[data-panel='look'] [data-field='link-dash']")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AMoveStopsUntilTheReleaseWhenItsNodeIsDeleted(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var errors = new List<string>();
        page.PageError += (_, e) => errors.Add(e);
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var cover = opened.View.Locator(".mussel-diagram-cursor");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldCommands = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'ExecuteCommandAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldCommands.push(() => resolve(invoke.call(this, name, ...args))));
                };
            }
            """);
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 250, (float)top + 170);
        await Expect(star1).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Keyboard.PressAsync("Delete");
        await page.WaitForFunctionAsync("() => window.heldCommands.length === 1");

        await DragAsync(250, 170, 60, 40, async () =>
        {
            await page.EvaluateAsync("() => window.heldCommands[0]()").ConfigureAwait(true);
            await Expect(star1).ToHaveCountAsync(0).ConfigureAwait(true);
            await page.Mouse.MoveAsync((float)left + 330, (float)top + 230, new() { Steps = 5 }).ConfigureAwait(true);
            await Expect(cover).ToBeHiddenAsync().ConfigureAwait(true);
        });

        await Expect(cover).ToBeHiddenAsync();
        Assert.Empty(errors);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALinkWhoseEndIsDraggedStaysHiddenDuringTheDrag(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1']");
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 200, (float)top + 180);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-end='target'][data-id='pin-star1']")).ToHaveCountAsync(1);

        await DragAsync(226, 180, 104, 10, async () =>
        {
            await Expect(link).ToHaveAttributeAsync("data-reconnecting", string.Empty).ConfigureAwait(true);
            await page.Keyboard.PressAsync("Escape").ConfigureAwait(true);
        });

        await Expect(link).Not.ToHaveAttributeAsync("data-reconnecting", string.Empty);
    }

    [Fact]
    public async Task AMoveThatARejectionStopsShowsNoArrowsUntilTheRelease()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var arrows = opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-arrow");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldReconnects = [];
                window.reconnectsDone = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitReconnectAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldReconnects.push(() => {
                        const result = invoke.call(this, name, args[0], args[1], 'missing', ...args.slice(3));
                        result.then(() => setTimeout(() => window.reconnectsDone++, 0), () => { });
                        resolve(result);
                    }));
                };
            }
            """);
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 200, (float)top + 180);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-end='target'][data-id='pin-star1']")).ToHaveCountAsync(1);
        await DragAsync(226, 180, 104, 10, null);
        await page.WaitForFunctionAsync("() => window.heldReconnects.length === 1");

        await DragAsync(380, 190, 60, 40, async () =>
        {
            await page.EvaluateAsync("() => window.heldReconnects[0]()").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.reconnectsDone === 1").ConfigureAwait(true);
            await page.Mouse.MoveAsync((float)left + 250, (float)top + 300, new() { Steps = 5 }).ConfigureAwait(true);
            await page.WaitForTimeoutAsync(400).ConfigureAwait(true);
            await Expect(arrows).ToHaveCountAsync(0).ConfigureAwait(true);
        });
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheConnectArrowsOfAGroupGoToTheElementInsideWhereThePointerRests(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var arrow = opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-arrow").First;
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync((float)left + 200, (float)top + 64);
        await Expect(arrow).ToHaveAttributeAsync("data-id", "group");
        await page.Mouse.MoveAsync((float)left + 250, (float)top + 170);
        await Expect(arrow).ToHaveAttributeAsync("data-id", "star1");

        await page.Mouse.MoveAsync((float)left + 200, (float)top + 64);
        await Expect(arrow).ToHaveAttributeAsync("data-id", "group");
        await page.Mouse.MoveAsync((float)left + 442, (float)top + 40);
        await Expect(arrow).ToHaveAttributeAsync("data-id", "gate");
    }

    [Fact]
    public async Task TheConnectArrowsOfAGroupStayOnTheWayToThem()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var arrows = opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-arrow[data-id='group']");
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync((float)left + 200, (float)top + 64);
        await Expect(arrows).ToHaveCountAsync(4);
        await page.Mouse.MoveAsync((float)left + 250, (float)top + 170);
        await page.Mouse.MoveAsync((float)left + 460, (float)top + 438);
        await page.WaitForTimeoutAsync(700);
        await Expect(arrows).ToHaveCountAsync(4);

        await page.Mouse.MoveAsync((float)left + 460, (float)top + 41);
        await page.WaitForTimeoutAsync(700);
        await Expect(arrows).ToHaveCountAsync(4);
    }

    [Fact]
    public async Task AnElementPressedAsThePointerEntersItStillShowsItsConnectArrows()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync((float)left + 250, (float)top + 170);
        await page.Mouse.DownAsync();
        await page.WaitForTimeoutAsync(300);
        await page.Mouse.UpAsync();
        await page.Mouse.MoveAsync((float)left + 252, (float)top + 172);
        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-arrow[data-id='star1']")).ToHaveCountAsync(4);
    }

    [Fact]
    public async Task AnotherDiagramDropsTheMovesThatWaitForTheirAnswer()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await page.EvaluateAsync("() => { const table = window.diagramController.table; window.rawTable = { version: table.version, boxes: [...table.boxes.values()], links: [...table.links.values()] }; }");
        await HoldTheFirstMoveAsync();
        await DragAsync(250, 170, 60, 0, null);
        await page.WaitForFunctionAsync("() => window.heldMoves.length === 1");
        await Expect(star1).Not.ToHaveAttributeAsync("transform", "translate(226,146)");

        await page.EvaluateAsync("() => window.diagramController.setTable(window.rawTable, true)");

        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");
    }

    [Fact]
    public async Task AnotherDiagramCancelsTheDragUnderWayAndSendsNothing()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await page.EvaluateAsync(
            """
            () => {
                const table = window.diagramController.table;
                window.rawTable = { version: table.version, boxes: [...table.boxes.values()], links: [...table.links.values()] };
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.moves = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name === 'CommitMoveAsync') {
                        window.moves++;
                    }
                    return invoke.call(this, name, ...args);
                };
            }
            """);
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync((float)left + 250, (float)top + 170);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 310, (float)top + 170, new() { Steps = 10 });
        await Expect(star1).Not.ToHaveAttributeAsync("transform", "translate(226,146)");

        await page.EvaluateAsync("() => window.diagramController.setTable(window.rawTable, true)");
        await page.Mouse.MoveAsync((float)left + 370, (float)top + 170, new() { Steps = 10 });
        await page.Mouse.UpAsync();

        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.moves"));
        Assert.True(await page.EvaluateAsync<bool>("() => window.diagramController.drag === null"));
    }

    [Fact]
    public async Task AnotherDiagramClosesTheTextEditorAndSendsNothing()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await page.EvaluateAsync(
            """
            () => {
                const table = window.diagramController.table;
                window.rawTable = { version: table.version, boxes: [...table.boxes.values()], links: [...table.links.values()] };
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.texts = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name === 'CommitTextAsync') {
                        window.texts++;
                    }
                    return invoke.call(this, name, ...args);
                };
            }
            """);
        var (left, top) = await OriginAsync();
        await page.Mouse.DblClickAsync((float)left + 250, (float)top + 204);
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.TypeAsync("x");

        await page.EvaluateAsync("() => window.diagramController.setTable(window.rawTable, true)");

        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("[data-editing]")).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='星 1']")).ToHaveCountAsync(1);
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.texts"));
    }

    [Fact]
    public async Task AnotherDiagramLetsTheDragSourceComeInAgain()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var preview = opened.View.Locator(".mussel-diagram-drop-preview");
        await page.EvaluateAsync("() => { const table = window.diagramController.table; window.rawTable = { version: table.version, boxes: [...table.boxes.values()], links: [...table.links.values()] }; }");
        var source = await page.Locator(".mussel-diagram-drag-source").BoundingBoxAsync() ?? throw new InvalidOperationException("The source is not shown.");
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync(source.X + (source.Width / 2), source.Y + (source.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 300, (float)top + 500, new() { Steps = 12 });
        await Expect(preview).ToHaveCountAsync(1);

        await page.EvaluateAsync("() => window.diagramController.setTable(window.rawTable, true)");
        await Expect(preview).ToHaveCountAsync(0);
        await Expect(page.Locator(".mussel-diagram-drag-ghost")).ToHaveJSPropertyAsync("hidden", false);
        await page.Mouse.MoveAsync((float)left + 304, (float)top + 500, new() { Steps = 2 });
        await Expect(preview).ToHaveCountAsync(1);
        await page.Mouse.UpAsync();

        await Expect(opened.View.Locator("g.mussel-diagram-node > text.mussel-diagram-label[data-label='外部の項目']")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task AnotherDiagramLetsThePaletteDragComeInAgain()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var preview = opened.View.Locator(".mussel-diagram-drop-preview");
        await page.EvaluateAsync("() => { const table = window.diagramController.table; window.rawTable = { version: table.version, boxes: [...table.boxes.values()], links: [...table.links.values()] }; }");
        var item = await page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']").BoundingBoxAsync() ?? throw new InvalidOperationException("The star is not in the palette.");
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync(item.X + (item.Width / 2), item.Y + (item.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 300, (float)top + 500, new() { Steps = 12 });
        await Expect(preview).ToHaveCountAsync(1);

        await page.EvaluateAsync("() => window.diagramController.setTable(window.rawTable, true)");
        await Expect(preview).ToHaveCountAsync(0);
        await Expect(page.Locator(".mussel-diagram-drag-ghost")).ToHaveJSPropertyAsync("hidden", false);
        await page.Mouse.MoveAsync((float)left + 304, (float)top + 500, new() { Steps = 2 });
        await Expect(preview).ToHaveCountAsync(1);
        await page.Mouse.UpAsync();

        await Expect(opened.View.Locator("g.mussel-diagram-node > text.mussel-diagram-label[data-label='星 3']")).ToHaveCountAsync(1);
        await Expect(page.Locator(".mussel-diagram-drag-ghost")).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("palette")]
    public async Task AMoveWithoutTheButtonCancelsADragAndTheNextReleasePlacesNothing(string kind)
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var preview = opened.View.Locator(".mussel-diagram-drop-preview");
        var from = await page.Locator(kind == "source" ? ".mussel-diagram-drag-source" : ".mussel-diagram-palette-item[data-mussel-type='star']").BoundingBoxAsync() ?? throw new InvalidOperationException("The source is not shown.");
        var (left, top) = await OriginAsync();
        var (x, y) = (left + 320, top + 500);
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.drops = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name === 'CommitDropAsync') {
                        window.drops++;
                    }
                    return invoke.call(this, name, ...args);
                };
                window.addEventListener('pointerdown', (e) => { window.pointer = e.pointerId; }, { capture: true, once: true });
            }
            """);

        await page.Mouse.MoveAsync(from.X + (from.Width / 2), from.Y + (from.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 300, (float)top + 500, new() { Steps = 12 });
        await Expect(preview).ToHaveCountAsync(1);
        await page.EvaluateAsync("([x, y]) => window.dispatchEvent(new PointerEvent('pointermove', { pointerId: window.pointer, pointerType: 'mouse', buttons: 0, clientX: x, clientY: y }))", new[] { x, y });
        await Expect(preview).ToHaveCountAsync(0);

        await page.Mouse.MoveAsync((float)x, (float)y);
        await page.Mouse.UpAsync();
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.drops"));
    }

    [Fact]
    public async Task ALinkLabelEditorStaysOpenWhileTheDiagramChanges()
    {
        opened = await OpenWithTheControllerAsync("er");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var customers = opened.View.Locator("g.mussel-diagram-node[data-id='customers']");
        var start = await customers.GetAttributeAsync("transform");
        var label = await opened.View.Locator("g.mussel-diagram-link[data-id='items-order'] > g.mussel-diagram-link-label[data-placement='middle'] text").BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not shown.");
        await page.Mouse.DblClickAsync(label.X + (label.Width / 2), label.Y + (label.Height / 2));
        await Expect(editor).ToHaveValueAsync("注文");
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.TypeAsync("票");
        var version = await page.EvaluateAsync<long>("() => window.diagramController.table.version");

        await page.EvaluateAsync("() => { const c = window.diagramController; return c.dotnet.invokeMethodAsync('CommitMoveAsync', ['customers'], 40, 0, false, null, null, c.table.version, c.rejections, null, c.selectionNumber, null, 0, null); }");
        await Expect(customers).Not.ToHaveAttributeAsync("transform", start ?? string.Empty);
        await page.WaitForFunctionAsync($"() => window.diagramController.table.version > {version}");

        await Expect(editor).ToHaveValueAsync("注文票");
        await Expect(editor).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Backspace");
        await page.Keyboard.TypeAsync("書");
        await page.Keyboard.PressAsync("Enter");
        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("g.mussel-diagram-link[data-id='items-order'] > g.mussel-diagram-link-label[data-placement='middle'] text.mussel-diagram-label")).ToHaveAttributeAsync("data-label", "注文書");
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(3);
    }

    [Fact]
    public async Task ConnectingAndBoxSelectionFindTheElementsWithOneLookUp()
    {
        opened = await OpenWithTheControllerAsync("er");

        var counts = await opened.Page.EvaluateAsync<int[]>(
            """
            () => {
                const c = window.diagramController;
                const targets = [...c.table.boxes.values()].flatMap((box) => (box.ports ?? []).filter((port) => port.hidden).map((port) => ({ box, port })));
                const drag = { targets };
                window.idQueries = 0;
                c.revealPorts(drag);
                const portQueries = window.idQueries;
                for (const element of drag.revealed) {
                    element.removeAttribute('data-revealed');
                }
                let selected = [];
                c.setSelection = (ids) => { selected = ids; };
                window.idQueries = 0;
                c.finishBoxSelection({ startWorld: { x: -1e9, y: -1e9 }, world: { x: 1e9, y: 1e9 }, base: new Set() });
                delete c.setSelection;
                const links = [...c.table.links.values()].filter((link) => link.selectable).map((link) => link.id);
                return [targets.length, drag.revealed.length, portQueries, window.idQueries, links.length, links.filter((id) => selected.includes(id)).length];
            }
            """);

        Assert.NotEqual(0, counts[0]);
        Assert.NotEqual(0, counts[4]);
        Assert.Equal((counts[0], 0, 0, counts[4]), (counts[1], counts[2], counts[3], counts[5]));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnEnterThatEndsAWordOfTheImeInThePickerPlacesNothing(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var picker = opened.View.Locator(".mussel-diagram-picker");
        var nodes = opened.View.Locator("g.mussel-diagram-node");
        var count = await nodes.CountAsync();
        await opened.View.FocusAsync();
        await opened.Page.Keyboard.PressAsync("Control+Enter");
        await Expect(picker).ToBeVisibleAsync();

        await opened.Page.EvaluateAsync(
            """
            () => {
                const event = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
                Object.defineProperty(event, 'keyCode', { get: () => 229 });
                document.querySelector('.mussel-diagram-picker-search').dispatchEvent(event);
            }
            """);

        await Expect(picker).ToBeVisibleAsync();
        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(picker).ToHaveCountAsync(0);
        await Expect(nodes).ToHaveCountAsync(count);
    }

    [Fact]
    public async Task NewZoomLimitsBringTheViewBackAroundItsCenter()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);

        var view = await opened.Page.EvaluateAsync<double[]>(
            """
            () => {
                const c = window.diagramController;
                c.setView(4, 300, 200);
                c.setOptions({ ...c.options, maxZoom: 2 });
                const center = c.toWorld(c.centerPoint());
                return [c.view.zoom, center.x, center.y];
            }
            """);

        Assert.Equal(2, view[0]);
        Assert.Equal(300, view[1], 6);
        Assert.Equal(200, view[2], 6);
    }

    [Fact]
    public async Task QuickAddWaitsUntilTheDragEnds()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var picker = opened.View.Locator(".mussel-diagram-picker");

        await DragAsync(215, 140, 85, 205, async () =>
        {
            await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-box-selection")).ToHaveCountAsync(1).ConfigureAwait(true);
            await opened.Page.EvaluateAsync("() => window.diagramController.quickAdd()").ConfigureAwait(true);
            await Expect(picker).ToHaveCountAsync(0).ConfigureAwait(true);
        });

        await Expect(picker).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task ACommitWithoutAnAnswerGoesBackAfterTheLimitAndTheNextOnesStayInStep()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var start = await star1.GetAttributeAsync("transform") ?? throw new InvalidOperationException("The node has no position.");
        await page.EvaluateAsync(
            """
            () => {
                window.diagramController.answerLimit = 1000;
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.lost = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if ((name === 'CommitMoveAsync') && (window.lost === 0)) {
                        window.lost++;
                        return new Promise(() => { });
                    }
                    return invoke.call(this, name, ...args);
                };
            }
            """);

        await DragAsync(250, 170, 60, 0, null);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", start);
        await Expect(star1).ToHaveAttributeAsync("transform", start);
        await DragAsync(250, 170, 60, 0, null);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", start);
        await page.WaitForFunctionAsync("() => window.diagramController.pending.length === 0");
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 700, (float)top + 470);
        await Expect(star1).Not.ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Keyboard.PressAsync("Control+Z");
        await Expect(star1).ToHaveAttributeAsync("transform", start);
        await Expect(star1).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Keyboard.PressAsync("Delete");

        await Expect(star1).ToHaveCountAsync(0);
        Assert.Equal(1, await page.EvaluateAsync<int>("() => window.lost"));
    }

    [Fact]
    public async Task KeysAfterACommandWithoutAnAnswerRunAfterTheLimit()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.EvaluateAsync(
            """
            () => {
                window.diagramController.answerLimit = 1000;
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.lost = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if ((name === 'ExecuteCommandAsync') && (window.lost === 0)) {
                        window.lost++;
                        return new Promise(() => { });
                    }
                    return invoke.call(this, name, ...args);
                };
            }
            """);

        await page.Keyboard.PressAsync("Control+C");
        await page.WaitForFunctionAsync("() => window.lost === 1");
        await page.Keyboard.PressAsync("Delete");

        await Expect(rect).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task ARejectionThatArrivesAfterTheLimitStillCountsSoTheNextCommitIsTaken()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var pin = opened.View.Locator("g.mussel-diagram-node[data-id='pin']");
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var start = await star1.GetAttributeAsync("transform") ?? throw new InvalidOperationException("The node has no position.");
        await page.EvaluateAsync(
            """
            () => {
                window.diagramController.answerLimit = 500;
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.late = 0;
                window.lateDone = false;
                proto.invokeMethodAsync = function (name, ...args) {
                    const result = invoke.call(this, name, ...args);
                    if ((name !== 'CommitMoveAsync') || (window.late > 0)) {
                        return result;
                    }
                    window.late++;
                    return new Promise((resolve) => setTimeout(() => {
                        resolve(result);
                        setTimeout(() => { window.lateDone = true; }, 0);
                    }, 2000));
                };
            }
            """);
        var box = await pin.Locator("use").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(box.X + (box.Width / 2) + 80, box.Y + (box.Height / 2), new() { Steps = 8 });
        await page.Mouse.UpAsync();
        await Expect(pin).ToHaveAttributeAsync("transform", "translate(46,156)");
        await page.WaitForFunctionAsync("() => window.lateDone");

        await DragAsync(250, 170, 60, 0, null);
        await page.WaitForFunctionAsync("() => window.diagramController.pending.length === 0");

        await Expect(star1).Not.ToHaveAttributeAsync("transform", start);
        Assert.Equal(1, await page.EvaluateAsync<int>("() => window.late"));
    }

    [Fact]
    public async Task TheFirstMoveAfterOneWithoutAnAnswerIsRejectedWhenThatOneIsWrittenLater()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var start = await star1.GetAttributeAsync("transform") ?? throw new InvalidOperationException("The node has no position.");
        await page.EvaluateAsync(
            """
            () => {
                window.diagramController.answerLimit = 500;
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.moves = 0;
                window.held = null;
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    window.moves++;
                    if (window.moves === 1) {
                        return new Promise((resolve) => { window.held = () => resolve(invoke.call(this, name, ...args)); });
                    }
                    window.held();
                    return invoke.call(this, name, ...args);
                };
            }
            """);

        await DragAsync(250, 170, 60, 0, null);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", start);
        var first = (await star1.GetAttributeAsync("transform") ?? string.Empty).TrimEnd();
        await Expect(star1).ToHaveAttributeAsync("transform", start);
        await page.WaitForFunctionAsync("() => window.diagramController.pending.length === 0");
        await DragAsync(250, 170, 0, 60, null);
        await page.WaitForFunctionAsync("() => (window.moves === 2) && (window.diagramController.pending.length === 0)");

        await Expect(star1).ToHaveAttributeAsync("transform", first);
        await Expect(opened.View.Locator(".mussel-diagram-reason")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task TheFirstCommitAfterOneWithoutAnAnswerIsTakenBeforeTheLateRejectionArrives()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var pin = opened.View.Locator("g.mussel-diagram-node[data-id='pin']");
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var start = await star1.GetAttributeAsync("transform") ?? throw new InvalidOperationException("The node has no position.");
        await page.EvaluateAsync(
            """
            () => {
                window.diagramController.answerLimit = 500;
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.late = 0;
                window.lateDone = false;
                proto.invokeMethodAsync = function (name, ...args) {
                    const result = invoke.call(this, name, ...args);
                    if ((name !== 'CommitMoveAsync') || (window.late > 0)) {
                        return result;
                    }
                    window.late++;
                    return new Promise((resolve) => setTimeout(() => {
                        resolve(result);
                        setTimeout(() => { window.lateDone = true; }, 0);
                    }, 5000));
                };
            }
            """);
        var box = await pin.Locator("use").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(box.X + (box.Width / 2) + 80, box.Y + (box.Height / 2), new() { Steps = 8 });
        await page.Mouse.UpAsync();
        await Expect(pin).ToHaveAttributeAsync("transform", "translate(46,156)");
        await page.WaitForFunctionAsync("() => window.diagramController.pending.length === 0");

        await DragAsync(250, 170, 60, 0, null);
        await page.WaitForFunctionAsync("() => window.diagramController.pending.length === 0");

        await Expect(star1).Not.ToHaveAttributeAsync("transform", start, new() { Timeout = 1000 });
        Assert.False(await page.EvaluateAsync<bool>("() => window.lateDone"));
    }

    [Fact]
    public async Task ASelectionChangeWithoutAnAnswerIsNotAwaitedAfterTheLimit()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        await page.EvaluateAsync(
            """
            () => {
                window.diagramController.answerLimit = 1000;
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                proto.invokeMethodAsync = function (name, ...args) {
                    const result = invoke.call(this, name, ...args);
                    return name === 'OnSelectionChangedAsync' ? new Promise(() => { }) : result;
                };
            }
            """);
        var (left, top) = await OriginAsync();

        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        var waiting = await page.EvaluateAsync<bool>("() => window.diagramController.busy()");

        await page.WaitForFunctionAsync("() => !window.diagramController.busy()", null, new() { Timeout = 5000 });
        Assert.True(waiting);
    }

    [Fact]
    public async Task ASelectionThatGotNoAnswerIsSentAgainWithTheNextCommand()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var star1 = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var (left, top) = await OriginAsync();
        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.WaitForFunctionAsync("() => !window.diagramController.busy()");
        await page.EvaluateAsync(
            """
            () => {
                window.diagramController.answerLimit = 500;
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.lost = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if ((name === 'OnSelectionChangedAsync') && (window.lost === 0)) {
                        window.lost++;
                        return new Promise(() => { });
                    }
                    return invoke.call(this, name, ...args);
                };
            }
            """);

        await page.Mouse.ClickAsync((float)left + 250, (float)top + 170);
        await Expect(star1).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.WaitForFunctionAsync("() => !window.diagramController.busy()");
        await page.Keyboard.PressAsync("Delete");

        await Expect(star1).ToHaveCountAsync(0);
        await Expect(rect).ToHaveCountAsync(1);
        Assert.Equal(1, await page.EvaluateAsync<int>("() => window.lost"));
    }

    [Fact]
    public async Task TheTypePickerAndTheTextEditorDoNotOpenDuringADragFromThePalette()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var item = page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']");
        var from = await item.BoundingBoxAsync() ?? throw new InvalidOperationException("The item is not shown.");
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync(from.X + (from.Width / 2), from.Y + (from.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 120, (float)top + 500, new() { Steps = 12 });
        await page.WaitForFunctionAsync("() => window.diagramController.external !== null");

        var shown = await page.EvaluateAsync<bool[]>(
            """
            () => {
                const c = window.diagramController;
                c.quickAdd();
                c.editText('rect', c.editableSlots('rect')[0].name);
                return [c.picker !== null, c.editor !== null];
            }
            """);
        await page.Mouse.MoveAsync(from.X + (from.Width / 2), from.Y + (from.Height / 2), new() { Steps = 12 });
        await page.Mouse.UpAsync();

        Assert.Equal([false, false], shown);
    }

    [Fact]
    public async Task TheFirstZoomIsInsideTheLimits()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { if ('maxZoom' in item) { item.maxZoom = 0.5; } }");

        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"scale\(0\.5\)$"));
    }

    [Fact]
    public async Task AnEnterBeforeTheAnswerOfTheSearchInCSharpPlacesTheTopOfTheAnswer()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var picker = opened.View.Locator(".mussel-diagram-picker");
        var search = picker.Locator(".mussel-diagram-picker-search");
        await page.EvaluateAsync(
            """
            () => {
                const c = window.diagramController;
                const setOptions = c.setOptions;
                c.setOptions = function (options) {
                    return setOptions.call(this, { ...options, hostSearch: true });
                };
                c.setOptions(c.options);
                const invoke = c.dotnet.invokeMethodAsync;
                window.placed = null;
                c.dotnet.invokeMethodAsync = function (name, ...args) {
                    if (name === 'CommitDropAsync') {
                        window.placed = args[0];
                    }
                    const result = invoke.call(this, name, ...args);
                    return name === 'SearchTypesAsync' ? new Promise((resolve) => setTimeout(() => resolve(result), 500)) : result;
                };
            }
            """);
        await opened.View.FocusAsync();
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(picker).ToBeVisibleAsync();

        await search.FillAsync("グループ");
        await search.PressAsync("Enter");

        await page.WaitForFunctionAsync("() => window.placed !== null");
        Assert.Equal("group", await page.EvaluateAsync<string>("() => window.placed"));
    }

    [Fact]
    public async Task AnEnterThatWaitedForASearchWithoutAnAnswerIsDroppedAfterTheLimit()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var picker = opened.View.Locator(".mussel-diagram-picker");
        var search = picker.Locator(".mussel-diagram-picker-search");
        var items = picker.Locator(".mussel-diagram-picker-item");
        await page.EvaluateAsync(
            """
            () => {
                const c = window.diagramController;
                c.answerLimit = 500;
                const setOptions = c.setOptions;
                c.setOptions = function (options) {
                    return setOptions.call(this, { ...options, hostSearch: true });
                };
                c.setOptions(c.options);
                const invoke = c.dotnet.invokeMethodAsync;
                window.placed = null;
                window.answered = false;
                c.dotnet.invokeMethodAsync = function (name, ...args) {
                    if (name === 'CommitDropAsync') {
                        window.placed = args[0];
                    }
                    const result = invoke.call(this, name, ...args);
                    if (name !== 'SearchTypesAsync') {
                        return result;
                    }
                    return new Promise((resolve) => setTimeout(() => {
                        resolve(result);
                        setTimeout(() => { window.answered = true; }, 0);
                    }, 1500));
                };
            }
            """);
        await opened.View.FocusAsync();
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(picker).ToBeVisibleAsync();
        var first = await items.First.GetAttributeAsync("data-type");
        var count = await items.CountAsync();

        await search.FillAsync("グループ");
        await search.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => window.answered");

        Assert.Null(await page.EvaluateAsync<string?>("() => window.placed"));
        await Expect(items).ToHaveCountAsync(count);
        await search.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => window.placed !== null");
        Assert.Equal(first, await page.EvaluateAsync<string>("() => window.placed"));
    }

    [Fact]
    public async Task KeysAfterABadgeClickWithoutAnAnswerRunAfterTheLimit()
    {
        opened = await OpenWithTheControllerAsync("workflow");
        var page = opened.Page;
        var view = opened.View;
        await page.Locator("[data-action='run']").ClickAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"), new() { Timeout = 15000 });
        var runs = view.Locator(".mussel-diagram-badge-set[data-for='fetch'] > .mussel-diagram-badge[data-clickable]");
        await Expect(runs).ToHaveCountAsync(1);
        await page.EvaluateAsync(
            """
            () => {
                window.diagramController.answerLimit = 1000;
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.lost = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if ((name === 'OnBadgeClickedAsync') && (window.lost === 0)) {
                        window.lost++;
                        return new Promise(() => { });
                    }
                    return invoke.call(this, name, ...args);
                };
            }
            """);

        await runs.ClickAsync();
        await page.WaitForFunctionAsync("() => window.lost === 1");
        var model = view.Locator("g.mussel-diagram-node[data-id='model']");
        var box = await model.Locator(":scope > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        await page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await Expect(model).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Keyboard.PressAsync("Delete");

        await Expect(model).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task KeysDoNotWaitForASelectionChangeWithoutAnAnswer()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                proto.invokeMethodAsync = function (name, ...args) {
                    const result = invoke.call(this, name, ...args);
                    return name === 'OnSelectionChangedAsync' ? new Promise(() => { }) : result;
                };
            }
            """);
        var (left, top) = await OriginAsync();

        await page.Mouse.ClickAsync((float)left + 380, (float)top + 190);
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Keyboard.PressAsync("Delete");

        await Expect(rect).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task ThePickerSearchedInCSharpSendsOnlyTheWordsAndKeepsTheOrderOfTheScript()
    {
        opened = await OpenWithTheControllerAsync(string.Empty);
        var page = opened.Page;
        var picker = opened.View.Locator(".mussel-diagram-picker");
        var search = picker.Locator(".mussel-diagram-picker-search");
        var items = picker.Locator(".mussel-diagram-picker-item");
        await opened.View.FocusAsync();
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(picker).ToBeVisibleAsync();
        await search.FillAsync("グループ");
        var inScript = await items.EvaluateAllAsync<string[]>("(xs) => xs.map((x) => x.getAttribute('data-type'))");
        await search.FillAsync(string.Empty);
        await Expect(items).Not.ToHaveCountAsync(inScript.Length);
        await page.EvaluateAsync(
            """
            () => {
                const c = window.diagramController;
                const setOptions = c.setOptions;
                c.setOptions = function (options) {
                    return setOptions.call(this, { ...options, hostSearch: true });
                };
                c.setOptions(c.options);
                const invoke = c.dotnet.invokeMethodAsync;
                window.searches = [];
                c.dotnet.invokeMethodAsync = function (name, ...args) {
                    if (name === 'SearchTypesAsync') {
                        window.searches.push(args);
                    }
                    return invoke.call(this, name, ...args);
                };
            }
            """);

        await search.FillAsync("グループ");

        await Expect(items).ToHaveCountAsync(inScript.Length);
        Assert.Equal(["group", "frame", "dashed"], inScript);
        Assert.Equal(inScript, await items.EvaluateAllAsync<string[]>("(xs) => xs.map((x) => x.getAttribute('data-type'))"));
        Assert.Equal("[[\"グループ\"]]", await page.EvaluateAsync<string>("() => JSON.stringify(window.searches)"));
    }

    [Fact]
    public async Task ABoxSelectionThatPansPastTheDrawnAreaSelectsTheLinksBetweenTheBoxesInside()
    {
        opened = await OpenWithTheControllerAsync("large");
        var page = opened.Page;
        await opened.View.FocusAsync();
        await page.Keyboard.PressAsync("Control+0");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"scale\(1\)$"));
        var start = await page.EvaluateAsync<double[]>(
            """
            () => {
                const c = window.diagramController;
                const finish = c.finishBoxSelection;
                c.finishBoxSelection = function (drag) {
                    const rect = this.selectionRect(drag);
                    const drawn = new Set([...this.canvas.querySelectorAll('g.mussel-diagram-link[data-id]')].map((x) => x.getAttribute('data-id')));
                    const inside = (b) => b && (b.x >= rect.x) && (b.y >= rect.y) && (b.x + b.w <= rect.x + rect.w) && (b.y + b.h <= rect.y + rect.h);
                    window.undrawn = [...this.table.links.values()]
                        .filter((link) => link.selectable && !drawn.has(link.id) && inside(this.table.boxes.get(link.source)) && inside(this.table.boxes.get(link.target)))
                        .map((link) => link.id);
                    return finish.call(this, drag);
                };
                const view = c.root.getBoundingClientRect();
                for (let y = view.top + 60; y < view.top + 300; y += 10) {
                    for (let x = view.left + 60; x < view.left + 300; x += 10) {
                        const target = document.elementFromPoint(x, y);
                        if (c.canvas.contains(target) && !target.closest('.mussel-diagram-node, .mussel-diagram-group, .mussel-diagram-link, .mussel-diagram-label')) {
                            window.startView = { ...c.view };
                            return [x, y, view.right - 8, view.bottom - 8];
                        }
                    }
                }
                return [];
            }
            """);
        Assert.Equal(4, start.Length);

        await page.Mouse.MoveAsync((float)start[0], (float)start[1]);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)start[2], (float)start[3], new() { Steps = 10 });
        await page.WaitForFunctionAsync("() => (window.diagramController.view.x < window.startView.x - 1500) && (window.diagramController.view.y < window.startView.y - 900)");
        await page.Mouse.UpAsync();

        var undrawn = await page.EvaluateAsync<string[]>("() => window.undrawn");
        var selected = await page.EvaluateAsync<string[]>("() => [...window.diagramController.selection]");
        Assert.NotEmpty(undrawn);
        Assert.All(undrawn, id => Assert.Contains(id, selected));
    }

    private async Task HoldTheFirstMoveAsync() =>
        await opened!.Page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.heldMoves = [];
                window.movesDone = 0;
                proto.invokeMethodAsync = function (name, ...args) {
                    if ((name !== 'CommitMoveAsync') || (window.heldMoves.length > 0)) {
                        return invoke.call(this, name, ...args);
                    }
                    return new Promise((resolve) => window.heldMoves.push(() => {
                        const result = invoke.call(this, name, args[0], 2e12, ...args.slice(2));
                        result.then(() => setTimeout(() => window.movesDone++, 0), () => { });
                        resolve(result);
                    }));
                };
            }
            """).ConfigureAwait(true);

    private Task<SamplePage> OpenWithFramedMovesAsync() =>
        OpenWithScriptArgumentsChangedAsync("(item) => { if ('livePreviewLimit' in item) { item.livePreviewLimit = 1; } }");

    private Task<SamplePage> OpenWithScriptArgumentsChangedAsync(string change, string path = "") =>
        OpenWithInitScriptAsync(
            $$"""
            (() => {
                const change = {{change}};
                const parse = JSON.parse;
                JSON.parse = function (text, reviver) {
                    const value = parse.call(this, text, reviver);
                    for (const item of Array.isArray(value) ? value : []) {
                        if (item && (typeof item === 'object')) {
                            change(item);
                        }
                    }
                    return value;
                };
            })();
            """,
            path);

    private Task<SamplePage> OpenHoldingTheSelectionsOfCSharpAsync() =>
        OpenWithInitScriptAsync(
            """
            (() => {
                window.holdSelects = false;
                window.heldSelects = [];
                const set = WeakMap.prototype.set;
                WeakMap.prototype.set = function (key, value) {
                    if ((key instanceof Element) && key.classList.contains('mussel-diagram') && value && (typeof value.select === 'function') && !Object.hasOwn(value, 'select')) {
                        const select = value.select;
                        value.select = function (...args) {
                            if (!window.holdSelects) {
                                return select.apply(this, args);
                            }
                            window.heldSelects.push(() => select.apply(this, args));
                            return undefined;
                        };
                    }
                    return set.call(this, key, value);
                };
            })();
            """);

    private Task<SamplePage> OpenWithTheControllerAsync(string path) =>
        OpenWithInitScriptAsync(
            """
            (() => {
                const set = WeakMap.prototype.set;
                WeakMap.prototype.set = function (key, value) {
                    if ((key instanceof Element) && key.classList.contains('mussel-diagram') && value && (typeof value.setTable === 'function')) {
                        window.diagramController = value;
                    }
                    return set.call(this, key, value);
                };
                const query = Element.prototype.querySelector;
                window.idQueries = 0;
                Element.prototype.querySelector = function (selector) {
                    if ((typeof selector === 'string') && selector.startsWith('[data-id=')) {
                        window.idQueries++;
                    }
                    return query.call(this, selector);
                };
            })();
            """,
            path);

    private Task<SamplePage> OpenWithFlightsAsync(string path) =>
        OpenWithInitScriptAsync(
            """
            (() => {
                const animate = Element.prototype.animate;
                window.flights = [];
                Element.prototype.animate = function (keyframes, options) {
                    const animation = animate.call(this, keyframes, options);
                    if (this.classList.contains('mussel-diagram-drag-ghost')) {
                        animation.pause();
                        window.flights.push({ element: this, keyframes, options, animation });
                    }
                    return animation;
                };
            })();
            """,
            path);

    private async Task<SamplePage> OpenWithInitScriptAsync(string script, string path = "")
    {
        var page = await app.OpenBlankAsync().ConfigureAwait(true);
        await page.Page.AddInitScriptAsync(script).ConfigureAwait(true);
        await page.Page.GotoAsync($"{app.BaseAddress}render-mode/server?redirect={Uri.EscapeDataString($"/{path}")}").ConfigureAwait(true);
        await page.WaitForDiagramAsync().ConfigureAwait(true);
        return page;
    }

    private async Task UseTheConnectToolAsync(bool connects = true)
    {
        var tool = opened!.Page.Locator("[data-tool='connect']");
        await tool.ClickAsync().ConfigureAwait(true);
        await Expect(tool).ToHaveAttributeAsync("aria-pressed", "true").ConfigureAwait(true);
        if (connects)
        {
            await Expect(opened.View.Locator("svg.mussel-diagram-canvas")).ToHaveClassAsync(new Regex("mussel-diagram-connect-tool")).ConfigureAwait(true);
        }
    }

    private async Task<double> WidthOfAsync(string id) =>
        (await SamplePage.BoxOfAsync(opened!.View.Locator($"g.mussel-diagram-node[data-id='{id}'] use")).ConfigureAwait(true)).Width;

    private Task<string> StageTransformAsync() => opened!.Page.EvaluateAsync<string>("() => document.querySelector('.mussel-diagram-stage').style.transform");

    private async Task ClickAsync(float x, float y)
    {
        var (left, top) = await OriginAsync().ConfigureAwait(true);
        await opened!.Page.Mouse.ClickAsync((float)left + x, (float)top + y).ConfigureAwait(true);
    }

    private async Task PressTheMiddleOfAsync(string id)
    {
        var (x, y) = await MiddleOfAsync(id).ConfigureAwait(true);
        await opened!.Page.Mouse.ClickAsync(x, y).ConfigureAwait(true);
    }

    private async Task PanFarFromAsync(string id)
    {
        var node = opened!.View.Locator($"g.mussel-diagram-node[data-id='{id}']");
        await Expect(node).ToHaveCountAsync(1).ConfigureAwait(true);
        for (var i = 0; i < 20; i++)
        {
            await opened.Page.Mouse.WheelAsync(200, 0).ConfigureAwait(true);
        }

        await Expect(node).ToHaveCountAsync(0).ConfigureAwait(true);
    }

    private async Task WaitForTheNodesInSightAsync() =>
        await opened!.Page.WaitForFunctionAsync(
            """
            () => {
                const { x, y, w, h } = window.diagramController.visibleArea();
                const visible = [...window.diagramController.table.boxes.values()].filter((box) => /^n\d+$/.test(box.id) && (box.x < x + w) && (box.x + box.w > x) && (box.y < y + h) && (box.y + box.h > y));
                return (visible.length > 0) && visible.every((box) => document.querySelector(`.mussel-diagram-canvas [data-id='${box.id}']`));
            }
            """).ConfigureAwait(true);

    private async Task PullALinkFromAsync(string id)
    {
        var mouse = opened!.Page.Mouse;
        var (x, y) = await MiddleOfAsync(id).ConfigureAwait(true);
        await mouse.MoveAsync(x, y).ConfigureAwait(true);
        await mouse.DownAsync().ConfigureAwait(true);
        await mouse.MoveAsync(x + 40, y + 30, new() { Steps = 4 }).ConfigureAwait(true);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-connecting")).ConfigureAwait(true);
    }

    private async Task ReleaseOverAsync(string id)
    {
        var mouse = opened!.Page.Mouse;
        var (x, y) = await MiddleOfAsync(id).ConfigureAwait(true);
        await mouse.MoveAsync(x, y, new() { Steps = 4 }).ConfigureAwait(true);
        await Expect(opened.View.Locator($"g.mussel-diagram-node[data-id='{id}']")).ToHaveAttributeAsync("data-candidate", string.Empty).ConfigureAwait(true);
        await mouse.UpAsync().ConfigureAwait(true);
    }

    private async Task<(float X, float Y)> MiddleOfAsync(string id)
    {
        var shape = opened!.View.Locator($"g.mussel-diagram-node[data-id='{id}'] > .mussel-diagram-shape").First;
        await Expect(shape).ToBeVisibleAsync().ConfigureAwait(true);
        var box = await shape.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException($"The element is not shown. id=[{id}]");
        return (box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    private async Task DragATaskOutOfTheLanesAsync(Func<Task>? beforeRelease)
    {
        var page = opened!.Page;
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)").ConfigureAwait(true);
        var from = await page.Locator(".mussel-diagram-palette-item[data-mussel-type='user-task']").BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The task is not in the palette.");
        var view = await opened.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await page.Mouse.MoveAsync(from.X + (from.Width / 2), from.Y + (from.Height / 2)).ConfigureAwait(true);
        await page.Mouse.DownAsync().ConfigureAwait(true);
        await page.Mouse.MoveAsync(view.X + view.Width - 40, view.Y + 60, new() { Steps = 12 }).ConfigureAwait(true);
        if (beforeRelease is not null)
        {
            await beforeRelease().ConfigureAwait(true);
        }

        await page.Mouse.UpAsync().ConfigureAwait(true);
    }

    private async Task DragAsync(float x, float y, float dx, float dy, Func<Task>? beforeRelease = null)
    {
        var page = opened!.Page;
        var (left, top) = await OriginAsync().ConfigureAwait(true);
        var startX = (float)left + x;
        var startY = (float)top + y;
        await page.Mouse.MoveAsync(startX, startY).ConfigureAwait(true);
        await page.Mouse.DownAsync().ConfigureAwait(true);
        await page.Mouse.MoveAsync(startX + dx, startY + dy, new() { Steps = 10 }).ConfigureAwait(true);
        if (beforeRelease is not null)
        {
            await beforeRelease().ConfigureAwait(true);
        }

        await page.Mouse.UpAsync().ConfigureAwait(true);
    }
}
