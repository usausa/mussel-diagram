namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class ViewE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task ViewStartsInEveryRenderMode(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);

        await Expect(opened.View.Locator("svg.mussel-diagram-canvas, svg.mussel-diagram-overlay")).ToHaveCountAsync(2);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] text tspan").First).ToHaveTextAsync("星 1");
    }

    [Fact]
    public async Task CallsThatFailLeaveNoUnhandledRejections()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var star = opened.View.Locator("g.mussel-diagram-node[data-id='star1'] use");
        await opened.RejectCallsAsync("OnSelectionChangedAsync", "CommitMoveAsync", "OnViewportChanged");

        await star.ClickAsync();
        await DragAsync(page, star, 40, 0);
        await page.Mouse.MoveAsync(600, 400);
        await page.Mouse.WheelAsync(0, 120);

        Assert.Equal(0, await opened.UnhandledRejectionsAsync(3));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheRootsLoseTheirMarkWhenTheirScriptsAreDisposed(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var count = await opened.Page.EvaluateAsync<int>(
            """
            () => {
                window.lostMarks = 0;
                const roots = document.querySelectorAll('.mussel-diagram, .mussel-diagram-palette, .mussel-diagram-drag-source');
                for (const root of roots) {
                    new MutationObserver(() => {
                        if (!root.hasAttribute('data-attached')) {
                            window.lostMarks++;
                        }
                    }).observe(root, { attributes: true, attributeFilter: ['data-attached'] });
                }
                return roots.length;
            }
            """);

        await opened.Page.Locator(".page-switch a[href='large']").ClickAsync();

        Assert.Equal(3, count);
        await opened.Page.WaitForFunctionAsync("count => window.lostMarks === count", count);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheContentShowsOnlyAfterTheFirstViewIsApplied(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var state = await opened.Page.EvaluateAsync<string[]>(
            """
            () => {
                const root = document.querySelector('.mussel-diagram');
                const stage = root.querySelector('.mussel-diagram-stage');
                const transform = root.querySelector('svg.mussel-diagram-canvas > g.mussel-diagram-viewport').getAttribute('transform');
                const shown = getComputedStyle(stage).visibility;
                root.removeAttribute('data-attached');
                const hidden = getComputedStyle(stage).visibility;
                root.setAttribute('data-attached', '');
                return [transform, shown, hidden];
            }
            """);

        Assert.NotEqual("translate(0,0) scale(1)", state[0]);
        Assert.Equal("visible", state[1]);
        Assert.Equal("hidden", state[2]);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task WheelPansAndControlWheelZooms(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");

        await opened.Page.Mouse.MoveAsync(600, 400);
        await opened.Page.Mouse.WheelAsync(0, 120);
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,-120) scale(1)");

        await opened.Page.Keyboard.DownAsync("Control");
        await opened.Page.Mouse.WheelAsync(0, -100);
        await opened.Page.Keyboard.UpAsync("Control");
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"scale\(1\.16\)$"));
        await Expect(opened.View.Locator(".mussel-diagram-stage")).ToHaveAttributeAsync("style", string.Empty);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ResettingTheZoomRightAfterAWheelZoomEndsAtOneHundredPercent(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await opened.View.FocusAsync();

        await opened.Page.Mouse.MoveAsync(600, 400);
        await opened.Page.Keyboard.DownAsync("Control");
        await opened.Page.Mouse.WheelAsync(0, -100);
        await opened.Page.Keyboard.PressAsync("0");
        await opened.Page.Keyboard.UpAsync("Control");

        await Expect(opened.View.Locator(".mussel-diagram-stage")).ToHaveAttributeAsync("style", string.Empty);
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"scale\(1\)$"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task APressRightAfterAWheelZoomStartsFromTheNewZoom(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await page.EvaluateAsync(
            """
            () => {
                const later = window.setTimeout;
                window.heldSettles = 0;
                window.setTimeout = (callback, delay, ...args) => (delay === 180 ? (window.heldSettles++, 0) : later(callback, delay, ...args));
                window.addEventListener('pointerdown', () => {
                    window.pressedStyle = document.querySelector('.mussel-diagram-stage').getAttribute('style') ?? '';
                });
            }
            """);

        await page.Mouse.MoveAsync(600, 400);
        await page.Keyboard.DownAsync("Control");
        await page.Mouse.WheelAsync(0, -100);
        await page.Keyboard.UpAsync("Control");
        await page.WaitForFunctionAsync("() => window.heldSettles > 0");
        await page.Mouse.DownAsync();
        await page.Mouse.UpAsync();

        Assert.Equal(string.Empty, await page.EvaluateAsync<string>("() => window.pressedStyle"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWheelZoomWhileAPressOrAPanGoesOnIsFoldedAtOnce(bool pan)
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var button = pan ? MouseButton.Middle : MouseButton.Left;
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await page.EvaluateAsync(
            """
            () => {
                const later = window.setTimeout;
                window.heldSettles = 0;
                window.setTimeout = (callback, delay, ...args) => (delay === 180 ? (window.heldSettles++, 0) : later(callback, delay, ...args));
            }
            """);

        await page.Mouse.MoveAsync(600, 400);
        await page.Mouse.DownAsync(new() { Button = button });
        await page.Keyboard.DownAsync("Control");
        await page.Mouse.WheelAsync(0, -100);
        await page.Keyboard.UpAsync("Control");
        await page.WaitForFunctionAsync("() => window.heldSettles > 0");
        var stage = await page.EvaluateAsync<string>("() => document.querySelector('.mussel-diagram-stage').style.transform");
        await page.Mouse.UpAsync(new() { Button = button });

        Assert.Equal(string.Empty, stage);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
    }

    [Fact]
    public async Task ANextPressRoundsTheZoomThatAWheelDuringAPressLeftUnrounded()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await page.EvaluateAsync(
            """
            () => {
                const later = window.setTimeout;
                window.heldSettles = 0;
                window.setTimeout = (callback, delay, ...args) => (delay === 180 ? (window.heldSettles++, 0) : later(callback, delay, ...args));
            }
            """);

        await page.Mouse.MoveAsync(600, 400);
        await page.Mouse.DownAsync();
        await page.Keyboard.DownAsync("Control");
        await page.Mouse.WheelAsync(0, -10);
        await page.Mouse.WheelAsync(0, -10);
        await page.Keyboard.UpAsync("Control");
        await page.WaitForFunctionAsync("() => window.heldSettles > 0");
        await page.Mouse.UpAsync();
        var folded = Scale(await viewport.GetAttributeAsync("transform"));
        await page.Mouse.DownAsync();
        var pressed = Scale(await viewport.GetAttributeAsync("transform"));
        await page.Mouse.UpAsync();

        Assert.True(Math.Abs((folded * 100) - Math.Round(folded * 100)) > 1e-6, $"{folded}");
        Assert.Equal(Math.Round(pressed * 100), pressed * 100, 6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWheelZoomDuringADragFoldsAtOnceAndSettlesOnTheGrid(bool external)
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await page.EvaluateAsync(
            """
            () => {
                const later = window.setTimeout;
                window.heldSettles = [];
                window.setTimeout = (callback, delay, ...args) => (delay === 180 ? (window.heldSettles.push(() => callback(...args)), 0) : later(callback, delay, ...args));
            }
            """);
        var handle = external ? page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']") : opened.View.Locator("g.mussel-diagram-node[data-id='star1'] use");
        var from = await handle.BoundingBoxAsync() ?? throw new InvalidOperationException("The element is not shown.");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");

        await page.Mouse.MoveAsync(from.X + (from.Width / 2), from.Y + (from.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(view.X + 400, view.Y + 300, new() { Steps = 8 });
        await page.Keyboard.DownAsync("Control");
        await page.Mouse.WheelAsync(0, -10);
        await page.Mouse.WheelAsync(0, -10);
        await page.Keyboard.UpAsync("Control");
        await page.WaitForFunctionAsync("() => window.heldSettles.length > 0");
        var folded = Scale(await viewport.GetAttributeAsync("transform"));
        await page.EvaluateAsync("() => window.heldSettles.splice(0).forEach((settle) => settle())");
        var settled = Scale(await viewport.GetAttributeAsync("transform"));
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();

        Assert.True(folded > 1, $"{folded}");
        Assert.True(Math.Abs((folded * 100) - Math.Round(folded * 100)) > 1e-6, $"{folded}");
        Assert.Equal(Math.Round(folded * 100) / 100, settled, 6);
    }

    [Fact]
    public async Task AFrameOnlyMoveKeepsTheSelectionFramesAndMovesItsOwnFrame()
    {
        opened = await app.OpenAsync("large", "server");
        var page = opened.Page;
        await opened.View.FocusAsync();
        await page.Keyboard.PressAsync("Control+0");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"scale\(1\)$"));
        Assert.True(await page.EvaluateAsync<bool>(
            """
            () => {
                const view = document.querySelector('.mussel-diagram').getBoundingClientRect();
                const node = [...document.querySelectorAll('g.mussel-diagram-node')].find((x) => {
                    const r = x.getBoundingClientRect();
                    return (r.width >= 40) && (r.height >= 30) && (r.left > view.left + 100) && (r.right < view.right - 100) && (r.top > view.top + 100) && (r.bottom < view.bottom - 100);
                });
                node?.setAttribute('data-picked', '');
                return !!node;
            }
            """));
        var node = opened.View.Locator("g.mussel-diagram-node[data-picked]");
        await node.ClickAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.WaitForFunctionAsync("() => document.querySelectorAll('.mussel-diagram-overlay rect.mussel-diagram-selection').length > 32");
        var from = await node.BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        var x = from.X + (from.Width / 2);
        var y = from.Y + (from.Height / 2);

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 20, y + 10, new() { Steps = 4 });
        var frame = page.Locator(".mussel-diagram-drag-frame");
        await Expect(frame).ToHaveCountAsync(1);
        var left = await frame.GetAttributeAsync("x");
        await page.EvaluateAsync("() => { window.firstSelection = document.querySelector('.mussel-diagram-overlay rect.mussel-diagram-selection'); }");
        await page.Mouse.MoveAsync(x + 60, y + 30, new() { Steps = 4 });
        await Expect(frame).Not.ToHaveAttributeAsync("x", left ?? string.Empty);
        var kept = await page.EvaluateAsync<bool>("() => document.querySelector('.mussel-diagram-overlay rect.mussel-diagram-selection') === window.firstSelection");
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();

        Assert.True(kept);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task DraggingANodeMovesItWithItsLinks(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='star1-triangle'] > path.mussel-diagram-link-line");
        await Expect(node).ToHaveAttributeAsync("transform", "translate(226,146)");
        var path = await line.GetAttributeAsync("d") ?? string.Empty;
        var version = await opened.View.GetAttributeAsync("data-version") ?? string.Empty;

        await opened.Page.Keyboard.DownAsync("Alt");
        await DragAsync(opened.Page, node.Locator("use"), 60, 40);
        await opened.Page.Keyboard.UpAsync("Alt");

        await Expect(opened.View).Not.ToHaveAttributeAsync("data-version", version);
        await Expect(node).ToHaveAttributeAsync("transform", "translate(286,186)");
        await Expect(line).Not.ToHaveAttributeAsync("d", path);
        await Expect(opened.Page.Locator(".mussel-diagram-overlay rect.mussel-diagram-selection")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task RejectedMoveGoesBackAndShowsTheReason(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='pin']");
        var version = await opened.View.GetAttributeAsync("data-version") ?? string.Empty;

        await DragAsync(opened.Page, node.Locator("use"), 80, 0);

        await Expect(opened.View.Locator(".mussel-diagram-reason")).ToHaveTextAsync("ピンは移動できません");
        await Expect(node).ToHaveAttributeAsync("transform", "translate(46,156)");
        await Expect(opened.View).ToHaveAttributeAsync("data-version", version);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    public async Task ANodePressedNearTheLeftEdgeAndDraggedRightKeepsTheViewStill(int steps)
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var (x, y) = await NearAnEdgeAsync(node.Locator("use"), "left");
        var before = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await page.Keyboard.DownAsync("Alt");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 100, y, new() { Steps = steps });
        await page.WaitForTimeoutAsync(300);
        await Expect(viewport).ToHaveAttributeAsync("transform", before);
        await page.Mouse.UpAsync();
        await page.Keyboard.UpAsync("Alt");

        await Expect(node).ToHaveAttributeAsync("transform", "translate(326,146)");
        await Expect(viewport).ToHaveAttributeAsync("transform", before);
    }

    [Fact]
    public async Task ANodePressedNearTheRightEdgePansTheViewOnceItMovesTowardTheEdge()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var (x, y) = await NearAnEdgeAsync(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] use"), "right");
        var before = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 6, y);
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", before);
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
    }

    [Fact]
    public async Task ANodeDraggedFromInsideTheViewToTheRightEdgePansIt()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var box = await opened.View.Locator("g.mussel-diagram-node[data-id='star1'] use").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        var x = box.X + (box.Width / 2);
        var y = box.Y + (box.Height / 2);

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(view.X + view.Width - 10, y, new() { Steps = 4 });
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
    }

    [Fact]
    public async Task ANodePressedNearTheTopEdgePansTheViewOnlyAfterItHasBeenAwayFromTheEdge()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var (x, y) = await NearAnEdgeAsync(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] use"), "top");
        var before = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x, y + 100, new() { Steps = 20 });
        await page.WaitForTimeoutAsync(300);
        await Expect(viewport).ToHaveAttributeAsync("transform", before);

        await page.Mouse.MoveAsync(x, y, new() { Steps = 4 });
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", before);
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ANodeDraggedWhileTheWheelPansTheViewStaysUnderThePointer(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await Expect(node).ToHaveAttributeAsync("transform", "translate(226,146)");
        var version = await opened.View.GetAttributeAsync("data-version") ?? string.Empty;
        var box = await node.Locator("use").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        var x = box.X + (box.Width / 2);
        var y = box.Y + (box.Height / 2);

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 60, y + 40, new() { Steps = 8 });
        await page.EvaluateAsync("() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))");
        var dragged = TranslateY(await node.GetAttributeAsync("transform"));

        await page.Mouse.WheelAsync(0, 120);
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,-120) scale(1)");
        await page.EvaluateAsync("() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))");
        var shown = await node.GetAttributeAsync("transform") ?? string.Empty;
        await page.Mouse.UpAsync();

        Assert.InRange(TranslateY(shown) - dragged, 100, 140);
        await Expect(opened.View).Not.ToHaveAttributeAsync("data-version", version);
        await Expect(node).ToHaveAttributeAsync("transform", shown);
    }

    [Fact]
    public async Task ANodeDraggedWhileThePageScrollsStaysUnderThePointer()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        await page.EvaluateAsync("() => { const spacer = document.createElement('div'); spacer.style.width = '1px'; spacer.style.height = '3000px'; document.body.appendChild(spacer); }");
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await Expect(node).ToHaveAttributeAsync("transform", "translate(226,146)");
        var box = await node.Locator("use").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        var x = box.X + (box.Width / 2);
        var y = box.Y + (box.Height / 2);

        await page.Keyboard.DownAsync("Alt");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 60, y + 40, new() { Steps = 8 });
        await Expect(node).ToHaveAttributeAsync("transform", "translate(286,186)");

        await page.EvaluateAsync("by => window.scrollBy(0, by)", 100);
        await page.WaitForFunctionAsync("by => window.scrollY >= by - 0.5", 100);
        await Expect(node).ToHaveAttributeAsync("transform", "translate(286,286)");
        await page.Mouse.UpAsync();
        await page.Keyboard.UpAsync("Alt");

        await Expect(node).ToHaveAttributeAsync("transform", "translate(286,286)");
    }

    [Fact]
    public async Task ForcedColorsDrawTheDiagramInTheColorsOfTheSystem()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var view = opened.View;
        var square = view.Locator("g.mussel-diagram-node[data-id='rect']");
        var pin = view.Locator("g.mussel-diagram-node[data-id='pin']");
        var pinShape = pin.Locator(":scope > .mussel-diagram-shape");
        var item = page.Locator(".mussel-diagram-palette-item").First;
        await page.EmulateMediaAsync(new() { ForcedColors = ForcedColors.Active, ColorScheme = ColorScheme.Dark });
        var system = await page.EvaluateAsync<Dictionary<string, string>>(
            """
            () => {
                const probe = document.createElement('div');
                document.body.append(probe);
                const colors = {};
                for (const name of ['Canvas', 'CanvasText', 'Highlight', 'HighlightText']) {
                    probe.style.color = name;
                    colors[name] = getComputedStyle(probe).color;
                }
                probe.remove();
                return colors;
            }
            """);

        await Expect(square.Locator(":scope > .mussel-diagram-shape")).ToHaveCSSAsync("fill", system["Canvas"]);
        await Expect(square.Locator(":scope > .mussel-diagram-shape")).ToHaveCSSAsync("stroke", system["CanvasText"]);
        await Expect(square.Locator(":scope > text.mussel-diagram-label")).ToHaveCSSAsync("fill", system["CanvasText"]);
        await Expect(view.Locator("g.mussel-diagram-link[data-id='star1-triangle'] > path.mussel-diagram-link-line")).ToHaveCSSAsync("stroke", system["CanvasText"]);
        await Expect(pinShape).ToHaveCSSAsync("fill", "none");
        await Expect(pinShape).ToHaveCSSAsync("stroke", "none");

        await pin.EvaluateAsync("node => node.classList.add('mussel-diagram-error')");
        await Expect(pinShape).ToHaveCSSAsync("stroke", system["CanvasText"]);
        await Expect(pinShape).ToHaveCSSAsync("stroke-width", "3px");
        await Expect(pinShape).ToHaveCSSAsync("stroke-dasharray", "none");
        await pin.EvaluateAsync("node => node.classList.replace('mussel-diagram-error', 'mussel-diagram-warning')");
        await Expect(pinShape).ToHaveCSSAsync("stroke-dasharray", "6px, 4px");
        await pin.EvaluateAsync("node => node.classList.remove('mussel-diagram-warning')");

        await pin.EvaluateAsync("node => { node.style.setProperty('--mussel-diagram-override-fill', 'red'); node.style.setProperty('--mussel-diagram-override-stroke', 'red'); }");
        await Expect(pinShape).ToHaveCSSAsync("fill", system["Canvas"]);
        await Expect(pinShape).ToHaveCSSAsync("stroke", system["CanvasText"]);
        await pin.EvaluateAsync("node => { node.style.removeProperty('--mussel-diagram-override-fill'); node.style.removeProperty('--mussel-diagram-override-stroke'); node.style.setProperty('--mussel-diagram-shape-fill', 'transparent'); node.style.setProperty('--mussel-diagram-shape-stroke', 'transparent'); }");
        await Expect(pinShape).ToHaveCSSAsync("fill", "none");
        await Expect(pinShape).ToHaveCSSAsync("stroke", "none");

        await square.Locator(":scope > text.mussel-diagram-label").ClickAsync();
        await Expect(page.Locator(".mussel-diagram-overlay rect.mussel-diagram-selection")).ToHaveCSSAsync("stroke", system["Highlight"]);

        await view.ClickAsync(new() { Position = new() { X = 5, Y = 5 } });
        await page.Keyboard.PressAsync("Control+Enter");
        await Expect(view.Locator(".mussel-diagram-picker-item[aria-selected='true']")).ToHaveCSSAsync("background-color", system["Highlight"]);
        await Expect(view.Locator(".mussel-diagram-picker-item[aria-selected='true']")).ToHaveCSSAsync("color", system["HighlightText"]);
        await page.Keyboard.PressAsync("Escape");

        await item.HoverAsync();
        await Expect(item).ToHaveCSSAsync("background-color", system["Highlight"]);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AFitAskedForWhileTheViewIsHiddenIsDoneWhenItShows(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var fit = page.Locator("[data-action='zoom-fit']");
        await fit.ClickAsync();
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var fitted = await viewport.GetAttributeAsync("transform");

        await opened.View.EvaluateAsync("async view => { view.style.display = 'none'; await new Promise(resolve => setTimeout(resolve, 200)); }");
        await fit.ClickAsync();
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await opened.View.EvaluateAsync("view => { view.style.display = ''; }");

        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(Regex.Escape($"scale({Scale(fitted).ToString(CultureInfo.InvariantCulture)})") + "$"));
        Assert.InRange(TranslateY(await viewport.GetAttributeAsync("transform")) - TranslateY(fitted), -1, 1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AFitAskedForWhileTheViewIsHiddenCoversWhatChangedInTheMeantime(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='reply']");
        var fit = page.Locator("[data-action='zoom-fit']");
        for (var i = 0; i < 4; i++)
        {
            await page.Locator("[data-action='zoom-out']").ClickAsync();
        }

        await Task.Delay(500, TestContext.Current.CancellationToken);
        var start = await node.GetAttributeAsync("transform") ?? string.Empty;
        var box = await node.Locator(":scope > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(box.X + (box.Width / 2) + 250, box.Y + (box.Height / 2), new() { Steps = 8 });
        await page.Mouse.UpAsync();
        await Expect(node).Not.ToHaveAttributeAsync("transform", start);
        await fit.ClickAsync();
        await Task.Delay(500, TestContext.Current.CancellationToken);
        var scale = Scale(await viewport.GetAttributeAsync("transform"));
        await page.Locator("[data-action='undo']").ClickAsync();
        await Expect(node).ToHaveAttributeAsync("transform", start);

        await opened.View.EvaluateAsync("async view => { view.style.display = 'none'; await new Promise(resolve => setTimeout(resolve, 200)); }");
        await fit.ClickAsync();
        await Task.Delay(500, TestContext.Current.CancellationToken);
        await page.Locator("[data-action='redo']").ClickAsync();
        await Expect(node).Not.ToHaveAttributeAsync("transform", start);
        await opened.View.EvaluateAsync("view => { view.style.display = ''; }");

        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(Regex.Escape($"scale({scale.ToString(CultureInfo.InvariantCulture)})") + "$"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AViewOpenedWhileHiddenKeepsItsElementsAndIsShownLikeAVisibleOne(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        await page.AddInitScriptAsync(
            """
            new MutationObserver((_, observer) => {
                if (document.head) {
                    observer.disconnect();
                    document.head.insertAdjacentHTML('beforeend', '<style id="hide">.mussel-diagram { display: none !important; }</style>');
                }
            }).observe(document, { childList: true, subtree: true });
            """);
        var shown = await viewport.GetAttributeAsync("transform");

        await ReloadHiddenAsync(7);
        await ShowAsync();
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(Regex.Escape($"scale({Scale(shown).ToString(CultureInfo.InvariantCulture)})") + "$"));
        Assert.InRange(TranslateY(await viewport.GetAttributeAsync("transform")) - TranslateY(shown), -1, 1);

        await page.GotoAsync(new Uri(new Uri(page.Url), "/").ToString());
        await ReloadHiddenAsync(10);
        await ShowAsync();
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");

        async Task ReloadHiddenAsync(int links)
        {
            await page.ReloadAsync().ConfigureAwait(true);
            await opened.WaitForDiagramAsync().ConfigureAwait(true);
            await Task.Delay(500, TestContext.Current.CancellationToken).ConfigureAwait(true);
            await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(links).ConfigureAwait(true);
        }

        Task ShowAsync() => page.EvaluateAsync("() => document.getElementById('hide').remove()");
    }

    private static double Scale(string? transform)
    {
        var text = transform!;
        return Double.Parse(text[(text.IndexOf("scale(", StringComparison.Ordinal) + "scale(".Length)..^1], CultureInfo.InvariantCulture);
    }

    private static double TranslateY(string? transform)
    {
        var text = transform!;
        return Double.Parse(text[(text.IndexOf(',', StringComparison.Ordinal) + 1)..text.IndexOf(')', StringComparison.Ordinal)], CultureInfo.InvariantCulture);
    }

    private async Task<(float X, float Y)> NearAnEdgeAsync(ILocator handle, string edge)
    {
        var page = opened!.Page;
        var view = await opened.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        var box = await SamplePage.BoxOfAsync(handle).ConfigureAwait(true);
        var x = box.X + (box.Width / 2);
        var y = box.Y + (box.Height / 2);
        var dx = edge switch
        {
            "left" => x - (view.X + 15),
            "right" => x - (view.X + view.Width - 15),
            _ => 0
        };
        var dy = edge == "top" ? y - (view.Y + 15) : 0;
        await page.Mouse.MoveAsync(view.X + (view.Width / 2), view.Y + (view.Height / 2)).ConfigureAwait(true);
        await page.Mouse.WheelAsync(dx, dy).ConfigureAwait(true);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)").ConfigureAwait(true);
        var moved = await SamplePage.BoxOfAsync(handle).ConfigureAwait(true);
        return (moved.X + (moved.Width / 2), moved.Y + (moved.Height / 2));
    }

    private static async Task DragAsync(IPage page, ILocator handle, float dx, float dy)
    {
        var box = await SamplePage.BoxOfAsync(handle).ConfigureAwait(true);
        var x = box.X + (box.Width / 2);
        var y = box.Y + (box.Height / 2);
        await page.Mouse.MoveAsync(x, y).ConfigureAwait(true);
        await page.Mouse.DownAsync().ConfigureAwait(true);
        await page.Mouse.MoveAsync(x + dx, y + dy, new() { Steps = 8 }).ConfigureAwait(true);
        await page.Mouse.UpAsync().ConfigureAwait(true);
    }
}
