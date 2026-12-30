namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class FlowE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task SequenceFlowsStayInThePoolAndMessageFlowsLeaveIt(string mode)
    {
        await OpenAsync(mode);
        var view = opened!.View;
        var links = view.Locator("g.mussel-diagram-link");
        await Expect(links).ToHaveCountAsync(13);

        await ConnectAsync("g.mussel-diagram-node[data-id='budget']", "right", "g.mussel-diagram-group[data-id='bank'] > text.mussel-diagram-label");
        await Expect(view.Locator(".mussel-diagram-reason")).ToHaveTextAsync("シーケンスフローはプールをまたいで接続できません");
        await Expect(links).ToHaveCountAsync(13);

        await opened!.WatchLinkTypeAsync();
        await ChooseAsync("link-type", "メッセージフロー");
        await opened.WaitForLinkTypeAsync("message");
        await ConnectAsync("g.mussel-diagram-node[data-id='budget']", "right", "g.mussel-diagram-group[data-id='bank'] > text.mussel-diagram-label");
        await Expect(links).ToHaveCountAsync(14);
        await Expect(view.Locator("g.mussel-diagram-link[data-type='message']")).ToHaveCountAsync(2);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheEventPortsShowWhileHoveredSelectedOrLookedForAsATarget(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        var view = opened.View;
        var start = view.Locator("g.mussel-diagram-node[data-id='occur'] > circle.mussel-diagram-port[data-port='out']");
        var end = view.Locator("g.mussel-diagram-node[data-id='paid'] > circle.mussel-diagram-port[data-port='in']");
        var box = await view.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var (awayX, awayY) = (box.X + box.Width - 40, box.Y + 60);
        await Expect(start).ToBeHiddenAsync();
        await Expect(end).ToBeHiddenAsync();

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='occur'] > .mussel-diagram-shape");
        await page.Mouse.MoveAsync(x, y);
        await Expect(start).ToBeVisibleAsync();
        await Expect(end).ToBeHiddenAsync();
        await page.Mouse.MoveAsync(awayX, awayY);
        await Expect(start).ToBeHiddenAsync();

        await page.Mouse.ClickAsync(x, y);
        await page.Mouse.MoveAsync(awayX, awayY);
        await Expect(start).ToBeVisibleAsync();
        await ClickBackgroundAsync();
        await Expect(start).ToBeHiddenAsync();

        await page.Locator("[data-tool='connect']").ClickAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='budget'] > .mussel-diagram-shape")).ToHaveCSSAsync("cursor", "crosshair");
        var (budgetX, budgetY) = await CenterAsync("g.mussel-diagram-node[data-id='budget'] > .mussel-diagram-shape");
        await page.Mouse.MoveAsync(budgetX, budgetY);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(budgetX - 100, budgetY, new() { Steps = 6 });
        await Expect(end).ToHaveAttributeAsync("data-revealed", string.Empty);
        await Expect(end).ToBeVisibleAsync();
        await Expect(start).ToBeHiddenAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
        await Expect(end).ToBeHiddenAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task LanesAreStackedAgainAfterAResizeAndAReorder(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        var view = opened.View;
        var applicant = view.Locator("g.mussel-diagram-group[data-id='applicant']");
        var approver = view.Locator("g.mussel-diagram-group[data-id='approver']");
        var accounting = view.Locator("g.mussel-diagram-group[data-id='accounting']");
        var scale = await ScaleAsync();
        await ClickAsync("g.mussel-diagram-group[data-id='applicant'] > text.mussel-diagram-label");
        await Expect(view.Locator(".mussel-diagram-overlay [data-handle]")).ToHaveCountAsync(8);

        await DragAsync(".mussel-diagram-overlay [data-handle='e']", (float)(60 * scale), 0);

        await Expect(approver).ToHaveAttributeAsync("transform", "translate(320,80)");
        await Expect(accounting).ToHaveAttributeAsync("transform", "translate(540,80)");
        await Expect(applicant.Locator("> rect.mussel-diagram-shape")).ToHaveAttributeAsync("width", "280");

        await page.Locator("[data-action='undo']").ClickAsync();
        await Expect(approver).ToHaveAttributeAsync("transform", "translate(260,80)");
        await Expect(applicant.Locator("> rect.mussel-diagram-shape")).ToHaveAttributeAsync("width", "220");

        await page.Keyboard.PressAsync("Escape");
        await ClickBackgroundAsync();
        await Expect(view.Locator("g[data-selected]")).ToHaveCountAsync(0);
        await DragAsync("g.mussel-diagram-group[data-id='accounting'] > text.mussel-diagram-label", (float)(-450 * scale), 0);

        await Expect(accounting).ToHaveAttributeAsync("transform", "translate(40,80)");
        await Expect(applicant).ToHaveAttributeAsync("transform", "translate(260,80)");
        await Expect(approver).ToHaveAttributeAsync("transform", "translate(480,80)");
        await Expect(view.Locator("g.mussel-diagram-group[data-id='company']")).ToHaveAttributeAsync("transform", "translate(40,40)");

        await DragAsync("g.mussel-diagram-group[data-id='approver'] > text.mussel-diagram-label", (float)(30 * scale), (float)(10 * scale));
        await Expect(approver).ToHaveAttributeAsync("transform", "translate(480,80)");
        await Expect(view.Locator("g.mussel-diagram-group[data-id='approver'][data-selected]")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task LaneHeightsFollowTheResizedLaneAndKeepTheirContent(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        var view = opened.View;
        var scale = await ScaleAsync();
        await ClickAsync("g.mussel-diagram-group[data-id='applicant'] > text.mussel-diagram-label");
        await Expect(view.Locator(".mussel-diagram-overlay [data-handle]")).ToHaveCountAsync(8);

        await DragAsync(".mussel-diagram-overlay [data-handle='s']", 0, (float)(-100 * scale));

        await ExpectHeightsAsync("728");
        await Expect(view.Locator("g.mussel-diagram-group[data-id='company'] > rect.mussel-diagram-shape")).ToHaveAttributeAsync("height", "768");

        await page.Keyboard.PressAsync("Escape");
        var viewport = view.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var fitted = await viewport.GetAttributeAsync("transform") ?? string.Empty;
        await page.Locator("[data-action='zoom-out']").ClickAsync();
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", fitted);
        scale = await ScaleAsync();
        await ClickAsync("g.mussel-diagram-group[data-id='approver'] > text.mussel-diagram-label");
        await Expect(view.Locator("g.mussel-diagram-group[data-id='approver'][data-selected]")).ToHaveCountAsync(1);
        await DragAsync(".mussel-diagram-overlay [data-handle='s']", 0, (float)(100 * scale));

        await ExpectHeightsAsync("830");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheLastLaneAndThePoolStay(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        var view = opened.View;
        var lanes = view.Locator("g.mussel-diagram-group[data-type='lane']");
        await ClickAsync("g.mussel-diagram-group[data-id='applicant'] > text.mussel-diagram-label");
        await ShiftClickAsync("g.mussel-diagram-group[data-id='approver'] > text.mussel-diagram-label");
        await ShiftClickAsync("g.mussel-diagram-group[data-id='accounting'] > text.mussel-diagram-label");
        await Expect(view.Locator("g.mussel-diagram-group[data-selected]")).ToHaveCountAsync(3);

        await page.Keyboard.PressAsync("Delete");

        await Expect(view.Locator(".mussel-diagram-reason")).ToHaveTextAsync("プールにはレーンが 1 つ以上必要です");
        await Expect(lanes).ToHaveCountAsync(3);

        await ClickAsync("g.mussel-diagram-group[data-id='company'] > text.mussel-diagram-label");
        await Expect(view.Locator("g.mussel-diagram-group[data-id='company'][data-selected]")).ToHaveCountAsync(1);
        await page.Keyboard.PressAsync("Delete");
        await page.Locator("[data-action='zoom-in']").ClickAsync();

        await Expect(view.Locator("g.mussel-diagram-group[data-id='company']")).ToHaveCountAsync(1);
        await Expect(lanes).ToHaveCountAsync(3);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ThereIsOneStartAndTheEndIsRequired(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        var issues = page.Locator("[data-panel='flow'] [data-issue]");
        await Expect(page.Locator(".mussel-diagram-palette-item[data-mussel-type='end']")).ToHaveCountAsync(1);
        await Expect(page.Locator(".mussel-diagram-palette-item[data-mussel-type='start']")).ToHaveCountAsync(0);
        await Expect(issues).ToHaveCountAsync(0);

        await ClickAsync("g.mussel-diagram-node[data-id='paid'] > .mussel-diagram-shape");
        await page.Keyboard.PressAsync("Delete");

        await Expect(issues).ToHaveTextAsync("型「終了イベント」の要素を追加してください");
        await page.Locator("[data-action='undo']").ClickAsync();
        await Expect(issues).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task KindsAreReplacedAndTheSavedDiagramComesBack(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        var submit = opened.View.Locator("g.mussel-diagram-node[data-id='submit']");
        var save = page.Locator("[data-action='save']");
        var restore = page.Locator("[data-action='restore']");
        await Expect(save).ToBeDisabledAsync();
        await ClickAsync("g.mussel-diagram-node[data-id='submit'] > .mussel-diagram-shape");

        await ChooseAsync("kind", "サービスタスク");

        await Expect(submit).ToHaveAttributeAsync("data-type", "service-task");
        await Expect(save).ToBeEnabledAsync();
        await save.ClickAsync();
        await Expect(save).ToBeDisabledAsync();
        await ChooseAsync("kind", "ユーザータスク");
        await Expect(submit).ToHaveAttributeAsync("data-type", "user-task");
        await Expect(restore).ToBeEnabledAsync();

        await restore.ClickAsync();

        await Expect(submit).ToHaveAttributeAsync("data-type", "service-task");
        await Expect(save).ToBeDisabledAsync();
        await Expect(restore).ToBeDisabledAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnExitOfAnExclusiveGatewayWithoutAConditionIsWarned(string mode)
    {
        await OpenAsync(mode);
        var view = opened!.View;
        var warned = view.Locator("g.mussel-diagram-link.mussel-diagram-warning");
        await Expect(warned).ToHaveCountAsync(0);

        await ConnectAsync("g.mussel-diagram-node[data-id='decide']", "right", "g.mussel-diagram-node[data-id='budget'] > .mussel-diagram-shape");

        await Expect(view.Locator("g.mussel-diagram-link")).ToHaveCountAsync(14);
        await Expect(warned).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ATaskHasItsRoundCornersInTheViewTheListsAndTheFrameToPlace(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        var view = opened.View;
        await Expect(view.Locator("g.mussel-diagram-node[data-id='budget'] > rect.mussel-diagram-shape")).ToHaveAttributeAsync("rx", "8");
        await Expect(page.Locator(".mussel-diagram-palette-item[data-mussel-type='user-task'] rect.mussel-diagram-palette-shape")).ToHaveAttributeAsync("rx", "1.2");

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='budget']");
        await page.Mouse.MoveAsync(x - 2, y - 2);
        await page.Mouse.MoveAsync(x, y);
        await Expect(view.Locator(".mussel-diagram-overlay [data-arrow='bottom']")).ToHaveCountAsync(1);
        await ClickAsync(".mussel-diagram-overlay [data-arrow='bottom']");
        await Expect(view.Locator(".mussel-diagram-picker")).ToBeVisibleAsync();
        await page.Keyboard.TypeAsync("user-task");

        await Expect(view.Locator(".mussel-diagram-picker-item[data-type='user-task'] rect.mussel-diagram-picker-shape")).ToHaveAttributeAsync("rx", "1.2");
        await Expect(view.Locator("rect.mussel-diagram-place-frame")).ToHaveAttributeAsync("rx", "8");
    }

    private async Task OpenAsync(string mode)
    {
        opened = await app.OpenAsync("flow", mode).ConfigureAwait(true);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)").ConfigureAwait(true);
    }

    private async Task<double> ScaleAsync()
    {
        var transform = await opened!.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport").GetAttributeAsync("transform").ConfigureAwait(true) ?? string.Empty;
        return Double.Parse(Regex.Match(transform, @"scale\((?<scale>[-0-9.e]+)\)").Groups["scale"].Value, CultureInfo.InvariantCulture);
    }

    private async Task ExpectHeightsAsync(string height)
    {
        foreach (var lane in new[] { "applicant", "approver", "accounting" })
        {
            await Expect(opened!.View.Locator($"g.mussel-diagram-group[data-id='{lane}'] > rect.mussel-diagram-shape")).ToHaveAttributeAsync("height", height).ConfigureAwait(true);
        }
    }

    private async Task<(float X, float Y)> CenterAsync(string selector)
    {
        var box = await SamplePage.BoxOfAsync(opened!.View.Locator(selector).First).ConfigureAwait(true);
        return (box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    private async Task ClickAsync(string selector)
    {
        var (x, y) = await CenterAsync(selector).ConfigureAwait(true);
        await opened!.Page.Mouse.ClickAsync(x, y).ConfigureAwait(true);
    }

    private async Task ShiftClickAsync(string selector)
    {
        var (x, y) = await CenterAsync(selector).ConfigureAwait(true);
        await opened!.Page.Keyboard.DownAsync("Shift").ConfigureAwait(true);
        await opened.Page.Mouse.ClickAsync(x, y).ConfigureAwait(true);
        await opened.Page.Keyboard.UpAsync("Shift").ConfigureAwait(true);
    }

    private async Task ClickBackgroundAsync()
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + box.Width - 40, box.Y + 60).ConfigureAwait(true);
    }

    private async Task DragAsync(string selector, float dx, float dy)
    {
        var page = opened!.Page;
        var (x, y) = await CenterAsync(selector).ConfigureAwait(true);
        await page.Mouse.MoveAsync(x, y).ConfigureAwait(true);
        await page.Mouse.DownAsync().ConfigureAwait(true);
        await page.Mouse.MoveAsync(x + dx, y + dy, new() { Steps = 10 }).ConfigureAwait(true);
        await page.Mouse.UpAsync().ConfigureAwait(true);
    }

    private async Task ConnectAsync(string source, string side, string target)
    {
        var page = opened!.Page;
        var (x, y) = await CenterAsync(source).ConfigureAwait(true);
        await page.Mouse.MoveAsync(x - 2, y - 2).ConfigureAwait(true);
        await page.Mouse.MoveAsync(x, y).ConfigureAwait(true);
        var arrow = opened.View.Locator($".mussel-diagram-overlay [data-arrow='{side}']");
        await Expect(arrow).ToHaveCountAsync(1).ConfigureAwait(true);
        var (startX, startY) = await CenterAsync($".mussel-diagram-overlay [data-arrow='{side}']").ConfigureAwait(true);
        var (endX, endY) = await CenterAsync(target).ConfigureAwait(true);
        await page.Mouse.MoveAsync(startX, startY).ConfigureAwait(true);
        await page.Mouse.DownAsync().ConfigureAwait(true);
        await page.Mouse.MoveAsync(endX, endY, new() { Steps = 10 }).ConfigureAwait(true);
        await page.Mouse.UpAsync().ConfigureAwait(true);
    }

    private async Task ChooseAsync(string field, string option)
    {
        await opened!.Page.Locator($"[data-panel='flow'] [data-field='{field}']").ClickAsync().ConfigureAwait(true);
        await opened.Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option, new() { Name = option, Exact = true }).ClickAsync().ConfigureAwait(true);
    }
}
