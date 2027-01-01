namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class OperationE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task SnappingAlignsEdgesAndShowsGuides(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");

        await DragAsync(250, 170, 60, 40, false, async () =>
            await Expect(opened.View.Locator(".mussel-diagram-overlay line.mussel-diagram-guide").First).ToBeAttachedAsync().ConfigureAwait(true));

        await Expect(node).ToHaveAttributeAsync("transform", "translate(282,190)");
        await Expect(opened.View.Locator(".mussel-diagram-overlay line.mussel-diagram-guide")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBasicPageTurnsTheAlignmentWithOtherShapesOff(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var toggle = opened.Page.Locator("[data-action='snap-to-elements']");
        await Expect(toggle).ToHaveAttributeAsync("aria-pressed", "true");

        await toggle.ClickAsync();
        await Expect(toggle).ToHaveAttributeAsync("aria-pressed", "false");
        await DragAsync(250, 170, 60, 40, false, async () =>
            await Expect(opened.View.Locator(".mussel-diagram-overlay line.mussel-diagram-guide")).ToHaveCountAsync(0).ConfigureAwait(true));

        await Expect(node).ToHaveAttributeAsync("transform", "translate(286,186)");

        await opened.Page.GetByRole(AriaRole.Link, new() { Name = "大規模" }).ClickAsync();
        await Expect(opened.Page).ToHaveURLAsync(new Regex("/large$"));
        await Expect(opened.Page.Locator("[data-action='snap-to-elements']")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheGridTakesTheCenterOfANode(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");

        await DragAsync(250, 170, 427, 117, false, null);

        await Expect(node).ToHaveAttributeAsync("transform", "translate(656,266)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheGridTakesTheFirstMovingNodeWhenThePressedOneStays(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var star = opened.View.Locator("g.mussel-diagram-node[data-id='star2']");
        await ClickAsync(380, 190);
        await page.Keyboard.PressAsync("Control+L");
        await Expect(rect).ToHaveClassAsync(new Regex("mussel-diagram-locked"));
        await Expect(opened.View.Locator(".mussel-diagram-handle[data-id='rect']")).ToHaveCountAsync(0);
        await page.Keyboard.DownAsync("Shift");
        await ClickAsync(250, 300);
        await page.Keyboard.UpAsync("Shift");
        await Expect(star).ToHaveAttributeAsync("data-selected", string.Empty);

        await DragAsync(380, 190, 33, 0, false, null);

        await Expect(star).ToHaveAttributeAsync("transform", "translate(256,276)");
        await Expect(rect).ToHaveAttributeAsync("transform", "translate(330,160)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ResizingANodeChangesItsBounds(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var shape = opened.View.Locator("g.mussel-diagram-node[data-id='rect'] > rect.mussel-diagram-shape");
        await ClickAsync(380, 190);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-handle]")).ToHaveCountAsync(8);

        await DragAsync(430, 220, 30, 70, false, null);

        await Expect(shape).ToHaveAttributeAsync("width", "130");
        await Expect(shape).ToHaveAttributeAsync("height", "130");
        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-resize-frame")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ShiftKeepsTheRatioOfAResize(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var shape = node.Locator(":scope > rect.mussel-diagram-shape");
        await ClickAsync(380, 190);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-handle]")).ToHaveCountAsync(8);

        await page.Keyboard.DownAsync("Shift");
        await DragAsync(430, 220, 30, 90, false, async () =>
            Assert.Equal(0, await opened.View.Locator(".mussel-diagram-overlay line.mussel-diagram-guide").EvaluateAllAsync<int>("lines => lines.filter((line) => line.getAttribute('x1') === line.getAttribute('x2')).length").ConfigureAwait(true)));
        await Expect(shape).ToHaveAttributeAsync("width", "250");
        await Expect(shape).ToHaveAttributeAsync("height", "150");
        var handle = await SamplePage.BoxOfAsync(opened.View.Locator(".mussel-diagram-overlay [data-handle='e']"));
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        await DragAsync(handle.X + (handle.Width / 2) - view.X, handle.Y + (handle.Height / 2) - view.Y, 50, 30, false, null);
        await page.Keyboard.UpAsync("Shift");

        await Expect(shape).Not.ToHaveAttributeAsync("width", "250");
        var width = Double.Parse(await shape.GetAttributeAsync("width") ?? string.Empty, CultureInfo.InvariantCulture);
        var height = Double.Parse(await shape.GetAttributeAsync("height") ?? string.Empty, CultureInfo.InvariantCulture);
        Assert.InRange(width, 280, 320);
        Assert.Equal(width * 0.6, height, 0.01);
        await Expect(node).ToHaveAttributeAsync("transform", "translate(330,160)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ShiftAndAltTakeEffectWhenPressedWithoutMoving(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        var guides = opened.View.Locator(".mussel-diagram-overlay line.mussel-diagram-guide");
        var (left, top) = await OriginAsync();
        await page.Mouse.MoveAsync((float)left + 250, (float)top + 170);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 310, (float)top + 210, new() { Steps = 10 });
        await Expect(guides.First).ToBeAttachedAsync();
        await Expect(node).ToHaveAttributeAsync("transform", "translate(282,190)");

        await page.Keyboard.DownAsync("Alt");
        await Expect(guides).ToHaveCountAsync(0);
        await Expect(node).ToHaveAttributeAsync("transform", "translate(286,186)");
        await page.Keyboard.UpAsync("Alt");
        await Expect(node).ToHaveAttributeAsync("transform", "translate(282,190)");
        await page.Keyboard.DownAsync("Shift");
        await Expect(node).ToHaveAttributeAsync("transform", "translate(282,146)");
        await page.Mouse.UpAsync();
        await page.Keyboard.UpAsync("Shift");

        await Expect(node).ToHaveAttributeAsync("transform", "translate(282,146)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AShiftMoveLooksUnderTheNodeNotUnderThePointer(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='group']");
        var gate = opened.View.Locator("g.mussel-diagram-node[data-id='gate']");
        var (left, top) = await OriginAsync();
        await page.Keyboard.DownAsync("Shift");

        await page.Mouse.MoveAsync((float)left + 250, (float)top + 170);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 550, (float)top + 80, new() { Steps = 10 });
        await Expect(opened.View.Locator("g.mussel-diagram-group[data-id='right']")).ToHaveAttributeAsync("data-drop-target", string.Empty);
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();

        await page.Mouse.MoveAsync((float)left + 460, (float)top + 60);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 610, (float)top + 70, new() { Steps = 10 });
        await Expect(gate).ToHaveAttributeAsync("transform", new Regex(@"^translate\(5[0-9.]+,36\)$"));
        await Expect(group).Not.ToHaveAttributeAsync("data-drop-target", string.Empty);
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();

        await page.Mouse.MoveAsync((float)left + 460, (float)top + 60);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((float)left + 470, (float)top + 160, new() { Steps = 10 });
        await Expect(gate).ToHaveAttributeAsync("transform", new Regex(@"^translate\(436,1[0-9.]+\)$"));
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
        await page.Keyboard.UpAsync("Shift");

        await Expect(gate).ToHaveAttributeAsync("transform", "translate(436,36)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ConnectingFromAPortAddsALink(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var links = opened.View.Locator("g.mussel-diagram-link");
        await Expect(links).ToHaveCountAsync(10);

        await DragAsync(430, 190, 170, 40, false, async () =>
            await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveCountAsync(1).ConfigureAwait(true));

        await Expect(links).ToHaveCountAsync(11);
        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALinkDrawnFromAnInPortEndsThere(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var links = opened.View.Locator("g.mussel-diagram-link");
        await Expect(links).ToHaveCountAsync(10);

        await DragAsync(330, 190, -80, -20, false, async () =>
            await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link[d^='M274,']")).ToHaveAttributeAsync("marker-end", new Regex("^url\\(#")).ConfigureAwait(true));

        await Expect(links).ToHaveCountAsync(11);
        await Expect(opened.View.Locator("g.mussel-diagram-link > path.mussel-diagram-link-hit[d^='M274,'][d$='L330,190']")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='rect']")).ToHaveAttributeAsync("transform", "translate(330,160)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ReleasingALinkOnEmptySpaceOpensTheTypePicker(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var picker = opened.View.Locator(".mussel-diagram-picker");
        var nodes = opened.View.Locator("g.mussel-diagram-node");
        await Expect(nodes).ToHaveCountAsync(13);

        await DragAsync(430, 190, 270, 330, false, null);
        await Expect(picker).ToBeVisibleAsync();
        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(picker).ToHaveCountAsync(0);

        await DragAsync(430, 190, 270, 330, false, null);
        await opened.Page.Keyboard.TypeAsync("tri");
        await Expect(picker.Locator(".mussel-diagram-picker-item")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Enter");

        await Expect(nodes).ToHaveCountAsync(14);
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(11);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-type='triangle']")).ToHaveCountAsync(2);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TwoPressesWithTheConnectToolAddALink(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var view = opened.View;
        var links = view.Locator("g.mussel-diagram-link");
        var preview = view.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link");
        var diamond = view.Locator("g.mussel-diagram-node[data-id='diamond']");
        await Expect(links).ToHaveCountAsync(10);
        await UseTheConnectToolAsync();

        await ClickAsync(250, 300);
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(view.Locator(".mussel-diagram-overlay .mussel-diagram-connect-start")).ToHaveCountAsync(1);
        await Expect(view.Locator("svg.mussel-diagram-canvas")).ToHaveCSSAsync("cursor", "crosshair");
        await MoveAsync(700, 470);
        await Expect(preview).ToHaveCountAsync(1);
        await MoveAsync(550, 340);
        await Expect(diamond).ToHaveAttributeAsync("data-candidate", string.Empty);
        await ClickAsync(550, 340);

        await Expect(links).ToHaveCountAsync(11);
        await Expect(view).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(preview).ToHaveCountAsync(0);
        await Expect(view.Locator("g[data-selected]")).ToHaveCountAsync(0);
        await Expect(opened.Page.Locator("[data-tool='connect']")).ToHaveAttributeAsync("aria-pressed", "true");

        await opened.Page.Locator("[data-action='undo']").ClickAsync();
        await Expect(links).ToHaveCountAsync(10);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheStartEscapeAndAnotherToolEndTheWaitForASecondPress(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var view = opened.View;
        await UseTheConnectToolAsync();

        await ClickAsync(250, 300);
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await ClickAsync(250, 300);
        await Expect(view).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await ClickAsync(250, 300);
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await page.Keyboard.PressAsync("Escape");
        await Expect(view).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await ClickAsync(250, 300);
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await page.Locator("[data-tool='box-select']").ClickAsync();
        await Expect(view).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));

        await ClickAsync(550, 340);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='diamond']")).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ARefusedSecondPressTellsTheReasonAndKeepsWaiting(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var view = opened.View;
        var links = view.Locator("g.mussel-diagram-link");
        await UseTheConnectToolAsync();

        await ClickAsync(250, 300);
        await ClickAsync(576, 236);
        await Expect(view.Locator(".mussel-diagram-reason")).ToBeVisibleAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='triangle']")).ToHaveAttributeAsync("data-not-allowed", string.Empty);
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(links).ToHaveCountAsync(10);

        await ClickAsync(550, 340);
        await Expect(links).ToHaveCountAsync(11);
        await Expect(view.Locator(".mussel-diagram-reason")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ASecondPressOnEmptySpaceOpensTheTypePicker(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var picker = opened.View.Locator(".mussel-diagram-picker");
        await UseTheConnectToolAsync();

        await ClickAsync(430, 190);
        await ClickAsync(700, 470);
        await Expect(picker).ToBeVisibleAsync();
        await opened.Page.Keyboard.TypeAsync("tri");
        await Expect(picker.Locator(".mussel-diagram-picker-item")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Enter");

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-type='triangle']")).ToHaveCountAsync(2);
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(11);
        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task PanningAndZoomingKeepTheWaitForASecondPress(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var view = opened.View;
        var viewport = view.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        await UseTheConnectToolAsync();
        await ClickAsync(250, 300);

        await DragAsync(700, 470, -60, -30, false, null);
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(-60,-30) scale(1)");
        await page.Keyboard.DownAsync("Space");
        await DragAsync(490, 310, 40, 20, false, null);
        await page.Keyboard.UpAsync("Space");
        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(-20,-10) scale(1)");
        await page.Keyboard.DownAsync("Control");
        await page.Mouse.WheelAsync(0, 100);
        await page.Keyboard.UpAsync("Control");
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"scale\(0\.\d+\)$"));
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);

        var diamond = await view.Locator("g.mussel-diagram-node[data-id='diamond'] > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The diamond is not shown.");
        await page.Mouse.ClickAsync(diamond.X + (diamond.Width / 2), diamond.Y + (diamond.Height / 2));

        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(11);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='diamond']")).ToHaveAttributeAsync("transform", "translate(500,300)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ADoubleClickWithTheConnectToolEditsTheText(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await UseTheConnectToolAsync();

        await DoubleClickAsync(550, 340);

        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToBeVisibleAsync();
        await Expect(opened.View).Not.ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TwoLinksBetweenTheSameElementsRunInParallel(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var view = opened.View;
        var first = view.Locator("g.mussel-diagram-link[data-id='star1-triangle'] > path.mussel-diagram-link-hit");
        var second = view.Locator("g.mussel-diagram-link > path.mussel-diagram-link-hit[d^='M576,235L']");
        var undo = opened.Page.Locator("[data-action='undo']");
        var select = opened.Page.Locator("[data-tool='box-select']");
        await Expect(first).ToHaveAttributeAsync("d", "M274,170L300,170L300,230L576,230");
        await UseTheConnectToolAsync();

        await DragAsync(576, 236, -326, -66, false, null);

        await Expect(first).ToHaveAttributeAsync("d", "M274,165L315,165L315,235L540,235L540,225L576,225");
        await Expect(second).ToHaveAttributeAsync("d", "M576,235L550,235L550,245L305,245L305,175L274,175");

        await select.ClickAsync();
        await Expect(select).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(view.Locator("svg.mussel-diagram-canvas")).Not.ToHaveClassAsync(new Regex("mussel-diagram-connect-tool"));
        await DragAsync(250, 170, 0, -80, false, async () =>
        {
            await Expect(first).ToHaveAttributeAsync("d", "M274,79L435,79L435,225L576,225").ConfigureAwait(true);
            await Expect(second).ToHaveAttributeAsync("d", "M576,235L425,235L425,89L274,89").ConfigureAwait(true);
        });

        await Expect(first).ToHaveAttributeAsync("d", "M274,79L455,79L455,225L576,225");
        await Expect(second).ToHaveAttributeAsync("d", "M576,235L445,235L445,89L274,89");

        await undo.ClickAsync();
        await Expect(first).ToHaveAttributeAsync("d", "M274,165L315,165L315,235L540,235L540,225L576,225");
        await undo.ClickAsync();
        await Expect(first).ToHaveAttributeAsync("d", "M274,170L300,170L300,230L576,230");
        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ReconnectingALinkEndMovesIt(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var hit = opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1'] > path.mussel-diagram-link-hit");
        await ClickAsync(200, 180);
        var handle = opened.View.Locator(".mussel-diagram-overlay [data-end='target'][data-id='pin-star1']");
        await Expect(handle).ToHaveCountAsync(1);

        await DragAsync(226, 180, 374, 50, false, null);

        await Expect(hit).ToHaveAttributeAsync("d", new Regex("L576,230$"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task BoxSelectionSelectsTheElementsInside(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);

        await DragAsync(215, 140, 85, 205, false, async () =>
            await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-box-selection")).ToHaveCountAsync(1).ConfigureAwait(true));

        await Expect(opened.View.Locator(".mussel-diagram-overlay rect.mussel-diagram-selection")).ToHaveCountAsync(2);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star2']")).ToHaveAttributeAsync("data-selected", string.Empty);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task MovingANodeIntoAGroupChangesItsParent(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");

        await DragAsync(380, 190, 200, 40, true, async () =>
            await Expect(opened.View.Locator("g.mussel-diagram-group[data-id='right']")).ToHaveAttributeAsync("data-drop-target", string.Empty).ConfigureAwait(true));
        await Expect(rect).ToHaveAttributeAsync("transform", "translate(530,200)");

        var label = opened.View.Locator("g.mussel-diagram-group[data-id='right'] > text.mussel-diagram-label");
        var box = await label.BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not shown.");
        var (left, top) = await OriginAsync();
        await DragAsync((float)(box.X + 10 - left), (float)(box.Y + (box.Height / 2) - top), 0, 20, true, null);

        await Expect(rect).ToHaveAttributeAsync("transform", "translate(530,220)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task DraggingANodeTakesWhatItsTreeLinksReach(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var root = opened.View.Locator("g.mussel-diagram-node[data-id='root']");
        var first = opened.View.Locator("g.mussel-diagram-node[data-id='child1']");
        var second = opened.View.Locator("g.mussel-diagram-node[data-id='child2']");

        await DragAsync(470, 466, -100, 0, true, async () =>
            await Expect(first).ToHaveAttributeAsync("transform", "translate(300,540)").ConfigureAwait(true));

        await Expect(root).ToHaveAttributeAsync("transform", "translate(350,458)");
        await Expect(first).ToHaveAttributeAsync("transform", "translate(300,540)");
        await Expect(second).ToHaveAttributeAsync("transform", "translate(400,540)");

        await opened.Page.Keyboard.PressAsync("Control+Z");

        await Expect(root).ToHaveAttributeAsync("transform", "translate(450,458)");
        await Expect(first).ToHaveAttributeAsync("transform", "translate(400,540)");
        await Expect(second).ToHaveAttributeAsync("transform", "translate(500,540)");
        await Expect(root).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task DuplicatingByDraggingTakesTheTreeChildren(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var first = opened.View.Locator("g.mussel-diagram-node[data-id='child1']");
        var frame = opened.View.Locator(".mussel-diagram-drag-frame");
        var links = await opened.View.Locator("g.mussel-diagram-link").CountAsync();

        await page.Keyboard.DownAsync("Control");
        await DragAsync(470, 466, -100, 0, true, async () =>
        {
            await Expect(frame).ToHaveAttributeAsync("x", "300").ConfigureAwait(true);
            await Expect(frame).ToHaveAttributeAsync("width", "180").ConfigureAwait(true);
            await Expect(frame).ToHaveAttributeAsync("height", "114").ConfigureAwait(true);
        });
        await page.Keyboard.UpAsync("Control");

        await Expect(opened.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(16);
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(links + 2);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveAttributeAsync("transform", "translate(350,458)");
        await Expect(opened.View.Locator("g.mussel-diagram-node[transform='translate(300,540)']")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("g.mussel-diagram-node[transform='translate(400,540)']")).ToHaveCountAsync(2);
        await Expect(first).ToHaveAttributeAsync("transform", "translate(400,540)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task WaitModeCommitsTheMove(string mode)
    {
        opened = await app.OpenAsync("?wait=true", mode);
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");

        await DragAsync(250, 170, 60, 40, true, null);

        await Expect(node).ToHaveAttributeAsync("transform", "translate(286,186)");
        await Expect(node).Not.ToHaveAttributeAsync("data-pending", string.Empty);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task HoldingSpaceKeepsThePageInPlace(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await ClickAsync(700, 470);
        await opened.Page.EvaluateAsync(
            """
            () => {
                window.spaces = [];
                window.addEventListener('keydown', e => {
                    if (e.code === 'Space') {
                        window.spaces.push(`${e.repeat ? 'repeat' : 'first'}:${e.defaultPrevented}`);
                    }
                });
            }
            """);

        await opened.Page.Keyboard.DownAsync("Space");
        await opened.Page.Keyboard.DownAsync("Space");
        await opened.Page.Keyboard.UpAsync("Space");

        Assert.Equal(["first:true", "repeat:true"], await opened.Page.EvaluateAsync<string[]>("() => window.spaces"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task HoldingSpaceDoesNotPanFromInputsInTemplates(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var card = opened.View.Locator("g.mussel-diagram-node[data-id='card']");
        await card.EvaluateAsync(
            """
            node => {
                const box = document.createElementNS('http://www.w3.org/2000/svg', 'foreignObject');
                box.setAttribute('width', '80');
                box.setAttribute('height', '20');
                box.innerHTML = '<div style="display:flex"><input style="width:40px;height:20px;margin:0;padding:0;border:0"><div class="mussel-diagram-nodrag" style="width:40px;height:20px"></div></div>';
                node.append(box);
            }
            """);
        await ClickAsync(700, 470);
        await page.Keyboard.DownAsync("Space");

        await DragFromAsync(card.Locator("input"), 60, 40);
        await DragFromAsync(card.Locator(".mussel-diagram-nodrag"), 60, 40);

        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");

        var shape = await card.Locator(":scope > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The card is not shown.");
        var x = shape.X + shape.Width - 10;
        var y = shape.Y + shape.Height - 10;
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 60, y + 40, new() { Steps = 10 });
        await page.Mouse.UpAsync();
        await page.Keyboard.UpAsync("Space");

        await Expect(viewport).ToHaveAttributeAsync("transform", "translate(60,40) scale(1)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnElementThatIsNotEditableInATemplateStillMovesTheNode(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var card = opened.View.Locator("g.mussel-diagram-node[data-id='card']");
        await card.EvaluateAsync(
            """
            node => {
                const box = document.createElementNS('http://www.w3.org/2000/svg', 'foreignObject');
                box.setAttribute('width', '80');
                box.setAttribute('height', '20');
                box.innerHTML = '<div style="display:flex"><div class="probe-editable" contenteditable="true" style="width:40px;height:20px">a</div><div class="probe-locked" contenteditable="false" style="width:40px;height:20px">b</div></div>';
                node.append(box);
            }
            """);
        var before = await card.GetAttributeAsync("transform");

        await DragFromAsync(card.Locator(".probe-editable"), 60, 40);

        await Expect(card).ToHaveAttributeAsync("transform", before!);
        await Expect(card).Not.ToHaveAttributeAsync("data-selected", string.Empty);

        await DragFromAsync(card.Locator(".probe-locked"), 60, 40);

        await Expect(card).Not.ToHaveAttributeAsync("transform", before!);
        await Expect(card).ToHaveAttributeAsync("data-selected", string.Empty);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ElementsThatDoNotMoveInATemplateKeepTheirOwnCursor(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var card = opened.View.Locator("g.mussel-diagram-node[data-id='card']");
        await card.EvaluateAsync(
            """
            node => {
                const box = document.createElementNS('http://www.w3.org/2000/svg', 'foreignObject');
                box.setAttribute('width', '120');
                box.setAttribute('height', '20');
                box.innerHTML = '<div style="display:flex"><div class="probe-editable" contenteditable="true">a</div><div class="mussel-diagram-nodrag">b</div><div class="probe-plain">c</div></div>';
                node.append(box);
            }
            """);

        await Expect(card.Locator(".probe-editable")).ToHaveCSSAsync("cursor", "auto");
        await Expect(card.Locator(".mussel-diagram-nodrag")).ToHaveCSSAsync("cursor", "auto");
        await Expect(card.Locator(".probe-plain")).ToHaveCSSAsync("cursor", "move");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ThePanToolPansFromNodesAndPorts(string mode)
    {
        opened = await app.OpenAsync("?pan=true", mode);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas")).ToHaveClassAsync(new Regex("mussel-diagram-pan-tool"));

        await DragAsync(250, 170, 100, 0, false, null);
        await DragAsync(530, 190, 0, 50, false, null);

        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", "translate(100,50) scale(1)");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1']")).ToHaveAttributeAsync("transform", "translate(226,146)");
        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);
        await Expect(opened.View.Locator("[data-selected]")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBackgroundPanModeStillMovesNodes(string mode)
    {
        opened = await app.OpenAsync("?backgroundPan=true", mode);
        var star = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas")).ToHaveClassAsync(new Regex("mussel-diagram-pan-drag"));

        await DragAsync(700, 470, -100, 0, false, null);
        await DragAsync(150, 170, 60, 40, true, null);

        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).ToHaveAttributeAsync("transform", "translate(-100,0) scale(1)");
        await Expect(star).ToHaveAttributeAsync("transform", "translate(286,186)");
        await Expect(star).ToHaveAttributeAsync("data-selected", string.Empty);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ThePanToolLeavesClicksToTheApp(string mode)
    {
        opened = await app.OpenAsync("?pan=true", mode);
        var selected = opened.View.Locator("[data-selected]");

        await ClickAsync(250, 170);
        await Expect(selected).ToHaveCountAsync(0);
        await ClickAsync(430, 190);
        await Expect(opened.View.Locator(".mussel-diagram-picker")).ToHaveCountAsync(0);
        await DoubleClickAsync(250, 204);
        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToHaveCountAsync(0);
        await Expect(selected).ToHaveCountAsync(0);

        await opened.Page.Keyboard.PressAsync("Control+A");
        await ClickAsync(700, 470);

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='star1'][data-selected]")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator(".mussel-diagram-overlay rect.mussel-diagram-selection").First).ToBeAttachedAsync();
        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-handle")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALockedGroupInTheSelectionStaysWhileTheRestMoves(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var frame = opened.View.Locator("g.mussel-diagram-group[data-id='frame']");
        var star = opened.View.Locator("g.mussel-diagram-node[data-id='star1']");
        await ClickAsync(20, 300);
        await Expect(frame).ToHaveAttributeAsync("data-selected", string.Empty);
        await opened.Page.Keyboard.PressAsync("Control+L");
        await Expect(frame).ToHaveClassAsync(new Regex("mussel-diagram-locked"));
        await Expect(opened.View.Locator(".mussel-diagram-handle[data-id='frame']")).ToHaveCountAsync(0);
        var (left, top) = await OriginAsync();
        await opened.Page.Keyboard.DownAsync("Shift");
        await opened.Page.Mouse.ClickAsync((float)left + 250, (float)top + 170);
        await opened.Page.Keyboard.UpAsync("Shift");
        await Expect(opened.View.Locator("[data-selected]")).ToHaveCountAsync(2);
        var version = await opened.View.GetAttributeAsync("data-version");

        await DragAsync(250, 170, 60, 40, false, null);

        await Expect(opened.View).Not.ToHaveAttributeAsync("data-version", version!);
        await Expect(star).ToHaveAttributeAsync("transform", "translate(282,190)");
        await Expect(frame).ToHaveAttributeAsync("transform", "translate(20,20)");
    }

    [Fact]
    public async Task MovingAWholeLargeDiagramSendsLittle()
    {
        opened = await app.OpenAsync("large", "server");
        var page = opened.Page;
        var node = opened.View.Locator("g.mussel-diagram-node[data-id='n000']");
        var before = await node.GetAttributeAsync("transform");
        await page.EvaluateAsync(
            """
            () => {
                const send = WebSocket.prototype.send;
                window.sentSizes = [];
                WebSocket.prototype.send = function (data) {
                    window.sentSizes.push(typeof data === 'string' ? data.length : (data.byteLength ?? data.size ?? 0));
                    return send.call(this, data);
                };
            }
            """);
        var box = await node.Locator(".mussel-diagram-shape").First.BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        var (x, y) = (box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await page.Mouse.ClickAsync(x, y);
        await page.Keyboard.PressAsync("Control+A");
        await Expect(opened.View.Locator("g.mussel-diagram-group[data-id='network'][data-selected]")).ToHaveCountAsync(1);
        await page.WaitForFunctionAsync("() => window.sentSizes.some((size) => size > 4096)");
        await page.EvaluateAsync("() => { window.sentSizes = []; }");
        var version = await opened.View.GetAttributeAsync("data-version");

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 40, y + 30, new() { Steps = 10 });
        await page.Mouse.UpAsync();

        await Expect(opened.View).Not.ToHaveAttributeAsync("data-version", version!);
        await Expect(node).Not.ToHaveAttributeAsync("transform", before!);
        Assert.InRange(await page.EvaluateAsync<int>("() => Math.max(0, ...window.sentSizes)"), 0, 4096);
    }

    private async Task<(double X, double Y)> OriginAsync()
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        return (box.X, box.Y);
    }

    private async Task UseTheConnectToolAsync()
    {
        var tool = opened!.Page.Locator("[data-tool='connect']");
        await tool.ClickAsync().ConfigureAwait(true);
        await Expect(tool).ToHaveAttributeAsync("aria-pressed", "true").ConfigureAwait(true);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas")).ToHaveClassAsync(new Regex("mussel-diagram-connect-tool")).ConfigureAwait(true);
    }

    private async Task MoveAsync(float x, float y)
    {
        var (left, top) = await OriginAsync().ConfigureAwait(true);
        await opened!.Page.Mouse.MoveAsync((float)left + x, (float)top + y).ConfigureAwait(true);
    }

    private async Task ClickAsync(float x, float y)
    {
        var (left, top) = await OriginAsync().ConfigureAwait(true);
        await opened!.Page.Mouse.ClickAsync((float)left + x, (float)top + y).ConfigureAwait(true);
    }

    private async Task DoubleClickAsync(float x, float y)
    {
        var (left, top) = await OriginAsync().ConfigureAwait(true);
        await opened!.Page.Mouse.DblClickAsync((float)left + x, (float)top + y).ConfigureAwait(true);
    }

    private async Task DragFromAsync(ILocator target, float dx, float dy)
    {
        var page = opened!.Page;
        var box = await target.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The element is not shown.");
        var x = box.X + (box.Width / 2);
        var y = box.Y + (box.Height / 2);
        await page.Mouse.MoveAsync(x, y).ConfigureAwait(true);
        await page.Mouse.DownAsync().ConfigureAwait(true);
        await page.Mouse.MoveAsync(x + dx, y + dy, new() { Steps = 10 }).ConfigureAwait(true);
        await page.Mouse.UpAsync().ConfigureAwait(true);
    }

    private async Task DragAsync(float x, float y, float dx, float dy, bool alt, Func<Task>? beforeRelease)
    {
        var page = opened!.Page;
        var (left, top) = await OriginAsync().ConfigureAwait(true);
        var startX = (float)left + x;
        var startY = (float)top + y;
        if (alt)
        {
            await page.Keyboard.DownAsync("Alt").ConfigureAwait(true);
        }

        await page.Mouse.MoveAsync(startX, startY).ConfigureAwait(true);
        await page.Mouse.DownAsync().ConfigureAwait(true);
        await page.Mouse.MoveAsync(startX + dx, startY + dy, new() { Steps = 10 }).ConfigureAwait(true);
        if (beforeRelease is not null)
        {
            await beforeRelease().ConfigureAwait(true);
        }

        await page.Mouse.UpAsync().ConfigureAwait(true);
        if (alt)
        {
            await page.Keyboard.UpAsync("Alt").ConfigureAwait(true);
        }
    }
}
