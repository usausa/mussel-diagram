namespace MusselDiagram.E2ETests;

using System.Text.Json;
using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class TouchE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private SamplePage? opened;

    private ICDPSession? session;

    private (double X, double Y) origin;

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
    public async Task OneFingerPansAndTapsSelect(string mode)
    {
        await OpenAsync(mode);
        var viewport = opened!.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");

        await TouchAsync("touchStart", (700, 470));
        await MoveAsync([(700, 470)], [(700, 370)]);
        await TouchAsync("touchEnd");
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"^translate\(0,-9\d\) scale\(1\)$"));

        await TouchAsync("touchStart", (250, 170 - 90));
        await TouchAsync("touchEnd");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'][data-selected]")).ToHaveCountAsync(1);
        await Expect(opened.View).ToBeFocusedAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task HoverPortsShowOnlyWhileTheElementIsSelected(string mode)
    {
        await OpenAsync(mode, path: "flow");
        var view = opened!.View;
        await Expect(view.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        var occur = view.Locator("g.mussel-diagram-node[data-id='occur']");
        var port = occur.Locator("> circle.mussel-diagram-port[data-port='out']");
        var box = await occur.Locator("> .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The start event is not shown.");
        var point = (box.X + (box.Width / 2) - origin.X, box.Y + (box.Height / 2) - origin.Y);
        await Expect(port).ToBeHiddenAsync();

        await TouchAsync("touchStart", point);
        await TouchAsync("touchEnd");
        await Expect(occur).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(port).ToBeVisibleAsync();

        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(view.Locator("g.mussel-diagram-node[data-selected]")).ToHaveCountAsync(0);
        await Expect(port).ToBeHiddenAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AButtonOfANodeIsTappedAndADragFromItMovesTheNode(string mode)
    {
        await OpenAsync(mode, path: "workflow");
        var view = opened!.View;
        await Expect(view.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        var start = view.Locator("g.mussel-diagram-node[data-id='start']");
        await Expect(start).ToHaveAttributeAsync("transform", "translate(40,120)");
        var box = await start.Locator("> .mussel-diagram-button").BoundingBoxAsync() ?? throw new InvalidOperationException("The button is not shown.");
        var point = (X: box.X + (box.Width / 2) - origin.X, Y: box.Y + (box.Height / 2) - origin.Y);

        await TouchAsync("touchStart", point);
        await MoveAsync([point], [(point.X, point.Y + 80)]);
        await TouchAsync("touchEnd");
        await Expect(view.Locator(".mussel-diagram-badge-set[data-for='start']")).ToHaveCountAsync(0);
        await Expect(start).ToHaveAttributeAsync("transform", "translate(40,200)");

        await opened.Page.Keyboard.PressAsync("Escape");
        await opened.Page.Keyboard.PressAsync("Control+Shift+H");
        await Task.Delay(600, TestContext.Current.CancellationToken);
        box = await start.Locator("> .mussel-diagram-button").BoundingBoxAsync() ?? throw new InvalidOperationException("The button is not shown.");
        await TouchAsync("touchStart", (box.X + (box.Width / 2) - origin.X, box.Y + (box.Height / 2) - origin.Y));
        await TouchAsync("touchEnd");
        await Expect(view.Locator(".mussel-diagram-badge-set[data-for='start']")).ToHaveCountAsync(1);
        await Expect(view.Locator("[data-id][data-selected]")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task LongPressesToggleAndThenSelectAnArea(string mode)
    {
        await OpenAsync(mode);
        var selected = opened!.View.Locator("g.mussel-diagram-node[data-selected]");

        await TouchAsync("touchStart", (250, 170));
        await TouchAsync("touchEnd");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'][data-selected]")).ToHaveCountAsync(1);
        await LongPressAsync((250, 300));
        await Expect(selected).ToHaveCountAsync(2);
        await LongPressAsync((250, 170));
        await Expect(selected).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star2'][data-selected]")).ToHaveCountAsync(1);

        await TouchAsync("touchStart", (455, 140));
        await Task.Delay(600, TestContext.Current.CancellationToken);
        await MoveAsync([(455, 140)], [(200, 360)]);
        await TouchAsync("touchEnd");
        await Expect(selected).ToHaveCountAsync(3);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'][data-selected]")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ASegmentOfTheSelectedLinkIsDraggedAndALongPressOnItsHandleLeavesTheSelection(string mode)
    {
        await OpenAsync(mode);
        var line = opened!.View.Locator("g.mussel-diagram-link[data-id='pin-star2'] > .mussel-diagram-link-hit");
        var handles = opened.View.Locator(".mussel-diagram-overlay [data-route]");
        await TapAsync((160, 200));
        await Expect(handles).ToHaveCountAsync(3);

        await TouchAsync("touchStart", (160, 240));
        await MoveAsync([(160, 240)], [(190, 240)]);
        await TouchAsync("touchEnd");
        await Expect(line).ToHaveAttributeAsync("d", "M94,180L190,180L190,300L226,300");
        await Expect(handles).ToHaveCountAsync(3);

        await LongPressAsync((190, 240));
        await Expect(handles).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("[data-selected]")).ToHaveCountAsync(0);
        await Expect(line).ToHaveAttributeAsync("d", "M94,180L190,180L190,300L226,300");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALongPressOnTheBackgroundOpensTheMenuThere(string mode)
    {
        await OpenAsync(mode);
        await TouchAsync("touchStart", (250, 170));
        await TouchAsync("touchEnd");
        await Expect(opened!.View.Locator("g.mussel-diagram-node[data-id='star1'][data-selected]")).ToHaveCountAsync(1);

        await LongPressAsync((700, 470));

        var menu = opened.Page.Locator(".mud-popover-open .diagram-menu");
        await Expect(menu.Locator("[role='menuitem']").First).ToBeFocusedAsync();
        await Expect(menu.Locator("[data-command='SelectAll']")).ToBeVisibleAsync();
        await Expect(opened.View.Locator("[data-selected]")).ToHaveCountAsync(0);
        await opened.Page.WaitForFunctionAsync("() => (document.querySelector('.mud-popover-open .diagram-menu')?.getBoundingClientRect().left ?? -10000) > -1000");
        var box = await menu.BoundingBoxAsync() ?? throw new InvalidOperationException("The menu is not shown.");
        Assert.InRange(box.X, origin.X + 692, origin.X + 708);
        Assert.InRange(box.Y, origin.Y + 462, origin.Y + 478);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AShortHoldIsStillATap(string mode)
    {
        await OpenAsync(mode);
        var selected = opened!.View.Locator("g.mussel-diagram-node[data-selected]");

        await TouchAsync("touchStart", (250, 170));
        await TouchAsync("touchEnd");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'][data-selected]")).ToHaveCountAsync(1);

        await TouchAsync("touchStart", (250, 300));
        await Task.Delay(280, TestContext.Current.CancellationToken);
        await TouchAsync("touchEnd");

        await Expect(selected).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star2'][data-selected]")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ASecondFingerCancelsTheMoveAndPinchZooms(string mode)
    {
        await OpenAsync(mode);
        var star1 = opened!.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");

        await TouchAsync("touchStart", (250, 170));
        await MoveAsync([(250, 170)], [(250, 230)]);
        await Expect(star1).Not.ToHaveAttributeAsync("transform", "translate(226,146)");

        await TouchAsync("touchStart", (250, 230), (450, 230));
        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");
        await MoveAsync([(250, 230), (450, 230)], [(200, 230), (500, 230)]);
        await TouchAsync("touchEnd");

        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"scale\(1\.[45]\d*\)$"));
        await Expect(star1).ToHaveAttributeAsync("transform", "translate(226,146)");
        await Expect(opened.View.Locator(".mussel-diagram-stage")).ToHaveAttributeAsync("style", string.Empty);
    }

    [Fact]
    public async Task APinchKeepsTheMonitorInsideItsBoundsWhileItGoesOn()
    {
        await OpenAsync("server", path: "monitor");
        var box = await opened!.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");

        await TouchAsync("touchStart", (40, 40), (box.Width - 40, box.Height - 40));
        await MoveAsync([(40, 40), (box.Width - 40, box.Height - 40)], [(60, 60), (100, 100)]);
        var offset = await opened.View.EvaluateAsync<JsonElement>(
            """
            (view) => {
                const rect = view.getBoundingClientRect();
                let left = Infinity, top = Infinity, right = -Infinity, bottom = -Infinity;
                for (const shape of view.querySelectorAll('svg.mussel-diagram-canvas :is(g.mussel-diagram-groups, g.mussel-diagram-nodes) > g > .mussel-diagram-shape')) {
                    const box = shape.getBoundingClientRect();
                    left = Math.min(left, box.left);
                    top = Math.min(top, box.top);
                    right = Math.max(right, box.right);
                    bottom = Math.max(bottom, box.bottom);
                }
                return { gesture: view.querySelector('.mussel-diagram-stage').style.transform !== '', dx: ((left + right) / 2) - (rect.left + (rect.width / 2)), dy: ((top + bottom) / 2) - (rect.top + (rect.height / 2)) };
            }
            """);
        await TouchAsync("touchEnd");

        Assert.True(offset.GetProperty("gesture").GetBoolean());
        Assert.InRange(offset.GetProperty("dx").GetDouble(), -1.5, 1.5);
        Assert.InRange(offset.GetProperty("dy").GetDouble(), -1.5, 1.5);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task PaletteItemsAreDraggedAfterALongPress(string mode)
    {
        await OpenAsync(mode);
        var nodes = opened!.View.Locator("g.mussel-diagram-node");
        await Expect(nodes).ToHaveCountAsync(13);
        var item = await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']").BoundingBoxAsync() ?? throw new InvalidOperationException("The item is not shown.");
        var from = (X: item.X + (item.Width / 2) - origin.X, Y: item.Y + (item.Height / 2) - origin.Y);

        await TouchAsync("touchStart", from);
        await MoveAsync([from], [(from.X + 60, from.Y)]);
        await TouchAsync("touchEnd");
        await Expect(nodes).ToHaveCountAsync(13);
        await Task.Delay(1000, TestContext.Current.CancellationToken);

        await TouchAsync("touchStart", from);
        await Task.Delay(600, TestContext.Current.CancellationToken);
        await MoveAsync([from], [(120, 520)]);
        await TouchAsync("touchEnd");
        await Expect(nodes).ToHaveCountAsync(14);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ATappedPaletteItemIsPlacedByATapOnTheView(string mode)
    {
        await OpenAsync(mode);
        var nodes = opened!.View.Locator("g.mussel-diagram-node");
        var placing = opened.Page.Locator(".mussel-diagram-palette-item[data-placing]");
        await Expect(nodes).ToHaveCountAsync(13);

        await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']").TapAsync();
        await Expect(placing).ToHaveCountAsync(1);
        await TapAsync((120, 520));

        await Expect(nodes).ToHaveCountAsync(14);
        await Expect(placing).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AFingerPansWithThePlaceToolAndThenPlacesByATap(string mode)
    {
        await OpenAsync(mode);
        var nodes = opened!.View.Locator("g.mussel-diagram-node");
        var placing = opened.Page.Locator(".mussel-diagram-palette-item[data-placing]");
        await Expect(nodes).ToHaveCountAsync(13);

        await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='rectangle']").TapAsync();
        await TouchAsync("touchStart", (120, 520));
        await MoveAsync([(120, 520)], [(120, 420)]);
        await TouchAsync("touchEnd");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"^translate\(0,-9\d\) scale\(1\)$"));
        await Expect(placing).ToHaveCountAsync(1);
        await Expect(nodes).ToHaveCountAsync(13);

        await TapAsync((220, 520));
        await Expect(nodes).ToHaveCountAsync(14);
        await Expect(placing).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task AFingerMovedWhileThePageIsFrozenPansTheView()
    {
        await OpenAsync("server");

        await TouchAsync("touchStart", (700, 470));
        await MoveWhileThePageIsFrozenAsync((700, 470), (700, 370));

        await Expect(opened!.View.Locator(".mussel-diagram-box-selection")).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", new Regex(@"^translate\(0,-[89]\d\) scale\(1\)$"));
        await TouchAsync("touchEnd");
    }

    [Fact]
    public async Task AFingerMovedWhileThePageIsFrozenDoesNotLiftAPaletteItem()
    {
        await OpenAsync("server");
        var item = await opened!.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']").BoundingBoxAsync() ?? throw new InvalidOperationException("The item is not shown.");
        var from = (X: item.X + (item.Width / 2) - origin.X, Y: item.Y + (item.Height / 2) - origin.Y);

        await TouchAsync("touchStart", from);
        await MoveWhileThePageIsFrozenAsync(from, (from.X, from.Y + 40));

        await Expect(opened.Page.Locator(".mussel-diagram-palette [data-armed]")).ToHaveCountAsync(0);
        await Expect(opened.Page.Locator(".mussel-diagram-drag-ghost")).ToHaveCountAsync(0);
        await TouchAsync("touchEnd");
    }

    [Fact]
    public async Task ATouchedPaletteItemNearAnEdgePansTheViewOnlyOnceTheFingerMovesTowardTheEdge()
    {
        await OpenAsync("server");
        var viewport = opened!.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var item = await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']").BoundingBoxAsync() ?? throw new InvalidOperationException("The item is not shown.");
        var from = (X: item.X + (item.Width / 2) - origin.X, Y: item.Y + (item.Height / 2) - origin.Y);
        var near = (X: view.Width - 20d, Y: 300d);

        await TouchAsync("touchStart", from);
        await Task.Delay(600, TestContext.Current.CancellationToken);
        await MoveAsync([from], [(from.X, -30)]);
        await MoveAsync([(from.X, -30)], [(near.X, -30)]);
        await MoveAsync([(near.X, -30)], [near]);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");

        await TouchAsync("touchMove", (near.X + 6, near.Y));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");

        await TouchAsync("touchMove", (near.X + 12, near.Y));
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        await TouchAsync("touchCancel");
    }

    [Fact]
    public async Task ATouchedNodeNearTheRightEdgePansTheViewOnlyOnceTheFingerMovesTowardTheEdge()
    {
        await OpenAsync("server");
        var page = opened!.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var box = await opened.View.Locator("g.mussel-diagram-node[data-id='star1'] use").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        var near = (X: view.Width - 15d, Y: box.Y + (box.Height / 2) - origin.Y);
        await page.Mouse.MoveAsync((float)origin.X + 400, (float)origin.Y + 400);
        await page.Mouse.WheelAsync((float)(box.X + (box.Width / 2) - origin.X - near.X), 0);
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        var before = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await TouchAsync("touchStart", near);
        await TouchAsync("touchMove", (near.X - 12, near.Y));
        await TouchAsync("touchMove", (near.X + 6, near.Y));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await Expect(viewport).ToHaveAttributeAsync("transform", before);

        await TouchAsync("touchMove", (near.X + 9, near.Y));
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", before);
        await TouchAsync("touchCancel");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TappingAnElementShowsTheConnectArrows(string mode)
    {
        await OpenAsync(mode);
        var arrows = opened!.View.Locator(".mussel-diagram-overlay .mussel-diagram-arrow");

        await TouchAsync("touchStart", (550, 340));
        await TouchAsync("touchEnd");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='diamond'][data-selected]")).ToHaveCountAsync(1);
        await Expect(arrows).ToHaveCountAsync(4);

        await TouchAsync("touchStart", (700, 470));
        await TouchAsync("touchEnd");
        await Expect(arrows).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task DoubleTapsEditText(string mode)
    {
        await OpenAsync(mode);

        var time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d;
        await Task.WhenAll(
            TouchAsync("touchStart", time, (250, 204)),
            TouchAsync("touchEnd", time + 0.06),
            TouchAsync("touchStart", time + 0.16, (250, 204)),
            TouchAsync("touchEnd", time + 0.22));

        await Expect(opened!.View.Locator("textarea.mussel-diagram-text-editor")).ToHaveValueAsync("星 1");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ThePanToolPansFromNodesAndTapsDoNotSelect(string mode)
    {
        await OpenAsync(mode, true);
        var viewport = opened!.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var selected = opened.View.Locator("[data-selected]");

        await TouchAsync("touchStart", (550, 340));
        await TouchAsync("touchEnd");
        await LongPressAsync((250, 170));
        await Expect(selected).ToHaveCountAsync(0);
        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-arrow")).ToHaveCountAsync(0);

        await TouchAsync("touchStart", (250, 170));
        await MoveAsync([(250, 170)], [(250, 270)]);
        await TouchAsync("touchEnd");
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"^translate\(0,9\d\) scale\(1\)$"));
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1']")).ToHaveAttributeAsync("transform", "translate(226,146)");

        await TouchAsync("touchStart", (700, 470));
        await Task.Delay(600, TestContext.Current.CancellationToken);
        await MoveAsync([(700, 470)], [(600, 470)]);
        await TouchAsync("touchEnd");
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"^translate\(-9\d,9\d\) scale\(1\)$"));
        await Expect(selected).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task SwitchingToThePanToolHidesTheConnectArrows(string mode)
    {
        await OpenAsync(mode);
        var arrows = opened!.View.Locator(".mussel-diagram-overlay .mussel-diagram-arrow");
        await TouchAsync("touchStart", (550, 340));
        await TouchAsync("touchEnd");
        await Expect(arrows).ToHaveCountAsync(4);

        await opened.Page.Locator("[data-tool='pan']").TapAsync();

        await Expect(opened.View.Locator("svg.mussel-diagram-canvas")).ToHaveClassAsync(new Regex("mussel-diagram-pan-tool"));
        await Expect(arrows).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='diamond'][data-selected]")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TwoTapsWithTheConnectToolAddALink(string mode)
    {
        await OpenAsync(mode);
        var view = opened!.View;
        var links = view.Locator("g.mussel-diagram-link");
        await UseTheConnectToolAsync();

        await TapAsync((250, 300));
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(view.Locator("g[data-selected]")).ToHaveCountAsync(0);
        await TapAsync((576, 236));
        await Expect(view.Locator(".mussel-diagram-reason")).ToBeVisibleAsync();
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(links).ToHaveCountAsync(10);
        await TapAsync((550, 340));

        await Expect(links).ToHaveCountAsync(11);
        await Expect(view).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(view.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ASecondTapOnTheBodyOfAnElementTakesItsNearestPort(string mode)
    {
        await OpenAsync(mode);
        await UseTheConnectToolAsync();

        await TapAsync((250, 300));
        await TapAsync((355, 200));

        await Expect(opened!.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(11);
        await Expect(opened.View.Locator("g.mussel-diagram-link > path.mussel-diagram-link-hit[d^='M250,276'][d$='L330,190']")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task PanningAndPinchingKeepTheEditorOpen(string mode)
    {
        await OpenAsync(mode);
        var editor = opened!.View.Locator("textarea.mussel-diagram-text-editor");
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        await opened.Page.Mouse.DblClickAsync((float)origin.X + 250, (float)origin.Y + 204);
        await Expect(editor).ToHaveValueAsync("星 1");

        await TouchAsync("touchStart", (700, 470));
        await MoveAsync([(700, 470)], [(640, 470)]);
        await TouchAsync("touchEnd");
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"^translate\(-[1-9]\d*,0\) scale\(1\)$"));
        await Expect(editor).ToBeFocusedAsync();

        await TouchAsync("touchStart", (600, 400), (700, 400));
        await MoveAsync([(600, 400), (700, 400)], [(550, 400), (750, 400)]);
        await TouchAsync("touchEnd");
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", new Regex(@"scale\(1\)$"));
        await Expect(editor).ToBeFocusedAsync();
        await opened.Page.Keyboard.PressAsync("End");
        await opened.Page.Keyboard.TypeAsync("D");
        await opened.Page.Keyboard.PressAsync("Enter");

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='星 1D']")).ToHaveCountAsync(1);
    }

    private async Task OpenAsync(string mode, bool pan = false, string path = "")
    {
        opened = await app.OpenAsync(pan ? "?pan=true" : path, mode, true).ConfigureAwait(true);
        session = await opened.Page.Context.NewCDPSessionAsync(opened.Page).ConfigureAwait(true);
        var box = await opened.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        origin = (box.X, box.Y);
    }

    private async Task UseTheConnectToolAsync()
    {
        await opened!.Page.Locator("[data-tool='connect']").TapAsync().ConfigureAwait(true);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas")).ToHaveClassAsync(new Regex("mussel-diagram-connect-tool")).ConfigureAwait(true);
    }

    private async Task TapAsync((double X, double Y) point)
    {
        var start = TouchAsync("touchStart", point);
        await TouchAsync("touchEnd").ConfigureAwait(true);
        await start.ConfigureAwait(true);
    }

    private async Task LongPressAsync((double X, double Y) point)
    {
        await TouchAsync("touchStart", point).ConfigureAwait(true);
        await Task.Delay(600, TestContext.Current.CancellationToken).ConfigureAwait(true);
        await TouchAsync("touchEnd").ConfigureAwait(true);
    }

    private async Task MoveAsync((double X, double Y)[] from, (double X, double Y)[] to)
    {
        for (var step = 1; step <= 10; step++)
        {
            var points = from.Select((x, i) => (x.X + ((to[i].X - x.X) * step / 10), x.Y + ((to[i].Y - x.Y) * step / 10))).ToArray();
            await TouchAsync("touchMove", points).ConfigureAwait(true);
        }
    }

    private async Task MoveWhileThePageIsFrozenAsync((double X, double Y) from, (double X, double Y) to)
    {
        var frozen = opened!.Page.EvaluateAsync("() => { const end = performance.now() + 600; while (performance.now() < end); }");
        await Task.Delay(150, TestContext.Current.CancellationToken).ConfigureAwait(true);
        var moves = new List<Task>();
        for (var step = 1; step <= 10; step++)
        {
            moves.Add(TouchAsync("touchMove", (from.X + ((to.X - from.X) * step / 10), from.Y + ((to.Y - from.Y) * step / 10))));
            await Task.Delay(16, TestContext.Current.CancellationToken).ConfigureAwait(true);
        }

        await frozen.ConfigureAwait(true);
        await Task.WhenAll(moves).ConfigureAwait(true);
        await Task.Delay(250, TestContext.Current.CancellationToken).ConfigureAwait(true);
    }

    private Task<JsonElement?> TouchAsync(string type, params (double X, double Y)[] points) =>
        session!.SendAsync("Input.dispatchTouchEvent", TouchEvent(type, points));

    private Task<JsonElement?> TouchAsync(string type, double time, params (double X, double Y)[] points)
    {
        var touch = TouchEvent(type, points);
        touch["timestamp"] = time;
        return session!.SendAsync("Input.dispatchTouchEvent", touch);
    }

    private Dictionary<string, object> TouchEvent(string type, IEnumerable<(double X, double Y)> points) => new()
    {
        ["type"] = type,
        ["touchPoints"] = points.Select((p, i) => new Dictionary<string, object> { ["x"] = origin.X + p.X, ["y"] = origin.Y + p.Y, ["id"] = i + 1 }).ToArray()
    };
}
