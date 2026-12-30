namespace MusselDiagram.E2ETests;

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using static Microsoft.Playwright.Assertions;

public sealed class ExampleAppsE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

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
    public async Task TheGridSwitchesBetweenLinesAndNone(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var button = opened.Page.Locator("button[aria-label='グリッド']");
        var pattern = opened.View.Locator("g.mussel-diagram-grid pattern");
        await Expect(button).ToHaveAttributeAsync("data-grid", "lines");
        await Expect(pattern.Locator("path").First).ToBeAttachedAsync();
        await Expect(pattern.Locator("circle")).ToHaveCountAsync(0);
        await Expect(pattern).ToHaveAttributeAsync("x", "-5");
        await Expect(pattern).ToHaveAttributeAsync("width", "50");
        await Expect(pattern.Locator("path.mussel-diagram-grid-major")).ToHaveAttributeAsync("d", "M5,0V50M0,5H50");
        await Expect(pattern.Locator("path.mussel-diagram-grid-major")).ToHaveAttributeAsync("stroke-width", "2");
        await Expect(pattern.Locator("path.mussel-diagram-grid-major")).ToHaveCSSAsync("shape-rendering", "crispedges");
        await Expect(pattern.Locator("path.mussel-diagram-grid-minor")).ToHaveCSSAsync("shape-rendering", "crispedges");

        await button.ClickAsync();
        await Expect(button).ToHaveAttributeAsync("data-grid", "none");
        await Expect(pattern).ToHaveCountAsync(0);

        await button.ClickAsync();
        await Expect(button).ToHaveAttributeAsync("data-grid", "lines");
        await Expect(pattern.Locator("path").First).ToBeAttachedAsync();
    }

    [Fact]
    public async Task TheDarkThemeMakesTheScrollbarsDark()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        await opened.Page.Locator("button[aria-label='ダークモード']").ClickAsync();
        await Expect(opened.View).ToHaveCSSAsync("color-scheme", "dark");
        await Expect(opened.Page.Locator(".mussel-diagram-palette").First).ToHaveCSSAsync("color-scheme", "dark");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheWorkflowChecksPortsAndReachAndEditsSettings(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var agent = view.Locator("g.mussel-diagram-node[data-id='agent']");
        await Expect(view.Locator("g.mussel-diagram-node.mussel-diagram-error, g.mussel-diagram-node.mussel-diagram-warning")).ToHaveCountAsync(0);

        await ClickAsync("g.mussel-diagram-node[data-id='model'] > .mussel-diagram-shape");
        await opened.Page.Keyboard.PressAsync("Delete");
        await Expect(agent).ToHaveClassAsync(new Regex("mussel-diagram-error"));
        await opened.Page.Keyboard.PressAsync("Control+Z");
        await Expect(agent).Not.ToHaveClassAsync(new Regex("mussel-diagram-error"));

        await ClickAsync("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape");
        var name = opened.Page.Locator("[data-panel='settings'] input").First;
        await Expect(name).ToHaveValueAsync("受注取得");
        await name.FillAsync("注文を取る");
        await name.PressAsync("Tab");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='fetch'] > text.mussel-diagram-label[data-label='注文を取る']")).ToHaveCountAsync(1);

        await ClickAsync("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape");
        await opened.Page.Keyboard.PressAsync("Delete");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='check']")).ToHaveClassAsync(new Regex("mussel-diagram-warning"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheWorkflowIsConnectedBackwardsFromInPorts(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var page = opened.Page;
        var links = view.Locator("g.mussel-diagram-link");
        var tools = view.Locator("g.mussel-diagram-link[data-type='ai']");
        var preview = view.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link");
        var items = view.Locator(".mussel-diagram-picker-item");
        await Expect(tools).ToHaveCountAsync(2);
        await ClickAsync("g.mussel-diagram-link[data-id='agent-stock'] > .mussel-diagram-link-hit");
        await page.Keyboard.PressAsync("Delete");
        await Expect(tools).ToHaveCountAsync(1);

        var (stockX, stockY) = await CenterAsync("g.mussel-diagram-node[data-id='stock'] > circle.mussel-diagram-port[data-port='in']");
        var (toolsX, toolsY) = await CenterAsync("g.mussel-diagram-node[data-id='agent'] > circle.mussel-diagram-port[data-port='tools']");
        await page.Mouse.MoveAsync(stockX, stockY);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync((stockX + toolsX) / 2, (stockY + toolsY) / 2, new() { Steps = 6 });
        await Expect(preview).ToHaveAttributeAsync("style", new Regex("--example-flow-line"));
        await page.Mouse.MoveAsync(toolsX, toolsY, new() { Steps = 6 });
        await Expect(preview).ToHaveAttributeAsync("style", new Regex("#A855F7"));
        await page.Mouse.UpAsync();
        await Expect(tools).ToHaveCountAsync(2);

        await DragBetweenAsync(stockX, stockY, stockX - 100, stockY + 140);
        await Expect(items).ToHaveCountAsync(1);
        await Expect(items).ToHaveAttributeAsync("data-type", "agent");
        await Expect(preview).ToHaveAttributeAsync("style", new Regex("#A855F7"));
        await page.Keyboard.PressAsync("Enter");
        await Expect(view.Locator("g.mussel-diagram-node[data-type='agent']")).ToHaveCountAsync(2);
        await Expect(tools).ToHaveCountAsync(3);

        await ClickAsync("g.mussel-diagram-node[data-id='fetch'] > circle.mussel-diagram-port[data-port='in']");
        await Expect(items).ToHaveCountAsync(4);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='fetch']")).Not.ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Keyboard.TypeAsync("HTTP");
        await Expect(items).ToHaveCountAsync(1);
        await page.Keyboard.PressAsync("Enter");
        await Expect(view.Locator("g.mussel-diagram-node[data-type='http'][data-selected]")).ToHaveAttributeAsync("transform", "translate(60,120)");
        await Expect(links).ToHaveCountAsync(9);
        await Expect(view.Locator("g.mussel-diagram-link > path.mussel-diagram-link-hit[d^='M120,150'][d$='200,150']")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheErDiagramRevealsKeysAndEditsColumns(string mode)
    {
        opened = await app.OpenAsync("er", mode);
        var view = opened.View;
        var page = opened.Page;
        var links = view.Locator("g.mussel-diagram-link");
        var revealed = view.Locator("circle.mussel-diagram-port[data-revealed]");
        await Expect(links).ToHaveCountAsync(3);
        await Expect(view.Locator("circle.mussel-diagram-port[data-direction='in']").First).ToBeHiddenAsync();

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='products'] circle.mussel-diagram-port[data-port='c3:out']");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 60, y + 40, new() { Steps = 6 });
        await Expect(revealed).ToHaveCountAsync(6);
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
        await Expect(revealed).ToHaveCountAsync(0);

        await ClickAsync("g.mussel-diagram-node[data-id='orders'] .er-header");
        await page.Locator("[data-action='add-column']").ClickAsync();
        var rows = view.Locator("g.mussel-diagram-node[data-id='orders'] g.er-row");
        await Expect(rows).ToHaveCountAsync(4);
        await page.Locator("[data-panel='table'] [data-column='c2'] button[aria-label='列を削除']").ClickAsync();
        await Expect(rows).ToHaveCountAsync(3);
        await Expect(links).ToHaveCountAsync(2);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheLinksOfAMovedTableGoToItsNearestSide(string mode)
    {
        opened = await app.OpenAsync("er", mode);
        var page = opened.Page;
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='items-order'] > path.mussel-diagram-link-hit");
        await Expect(line).ToHaveAttributeAsync("d", "M260,210L310,210L310,90L360,90");

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='order_items'] .er-header");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 600, y + 200, new() { Steps = 12 });
        await Expect(line).ToHaveAttributeAsync("d", new Regex("L580,90$"));
        var drawn = await line.GetAttributeAsync("d") ?? string.Empty;
        await page.Mouse.UpAsync();
        await Expect(page.Locator("[data-panel='table']")).ToBeVisibleAsync();
        await Expect(line).ToHaveAttributeAsync("d", drawn);

        await page.Keyboard.PressAsync("Control+Z");
        await Expect(line).ToHaveAttributeAsync("d", "M260,210L310,210L310,90L360,90");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task LinkLabelsFollowTheRouteWhileDraggingAndGoBackOnEscape(string mode)
    {
        opened = await app.OpenAsync("er", mode);
        var view = opened.View;
        var page = opened.Page;
        var link = view.Locator("g.mussel-diagram-link[data-id='items-order']");
        var target = link.Locator("> g.mussel-diagram-link-label[data-placement='target']");
        await Expect(target).ToHaveAttributeAsync("transform", "translate(348,90)");
        await Expect(target).ToHaveAttributeAsync("data-side", "beside");
        await Expect(target.Locator("text.mussel-diagram-label")).ToHaveAttributeAsync("data-label", "1");
        await Expect(target.Locator("> .mussel-diagram-link-label-body")).ToHaveAttributeAsync("transform", new Regex(@"^translate\(-[0-9.]+,-[0-9.]+\)$"));
        var middle = link.Locator("> g.mussel-diagram-link-label[data-placement='middle'] > .mussel-diagram-link-label-body");
        await Expect(middle.Locator("text.mussel-diagram-label tspan")).ToHaveTextAsync("注文");
        await Expect(middle.Locator("rect.mussel-diagram-link-label-background")).ToHaveAttributeAsync("width", new Regex("^[1-9]"));

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='orders'] .er-header");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x, y + 100, new() { Steps = 8 });
        await Expect(target).Not.ToHaveAttributeAsync("transform", "translate(348,90)");
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
        await Expect(target).ToHaveAttributeAsync("transform", "translate(348,90)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALinkLabelMovesByDraggingAndGoesBackWithUndoAndTheResetButton(string mode)
    {
        opened = await app.OpenAsync("er", mode);
        var view = opened.View;
        var page = opened.Page;
        var name = view.Locator("g.mussel-diagram-link[data-id='items-order'] > g.mussel-diagram-link-label[data-placement='middle']");
        var moved = new Regex("^-?[0-9.]+ -?[0-9.]+$");
        await Expect(name.Locator("text.mussel-diagram-label tspan")).ToHaveTextAsync("注文");
        var (x, y) = await CenterAsync("g.mussel-diagram-link[data-id='items-order'] > g.mussel-diagram-link-label[data-placement='middle'] rect");

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 40, y + 10, new() { Steps = 6 });
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
        await Expect(name).Not.ToHaveAttributeAsync("data-offset", moved);

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 100, y - 50, new() { Steps = 6 });
        await Expect(page.Locator(".mussel-diagram-reason")).ToHaveTextAsync("ここには配置できません");
        await page.Mouse.UpAsync();
        await Expect(name).Not.ToHaveAttributeAsync("data-offset", moved);

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 40, y + 10, new() { Steps = 6 });
        await page.Mouse.UpAsync();
        await Expect(name).ToHaveAttributeAsync("data-offset", moved);
        await Expect(view.Locator("g.mussel-diagram-link[data-id='items-order'][data-selected]")).ToHaveCountAsync(1);

        await page.Keyboard.PressAsync("Control+z");
        await Expect(name).Not.ToHaveAttributeAsync("data-offset", moved);
        await page.Keyboard.PressAsync("Control+y");
        await Expect(name).ToHaveAttributeAsync("data-offset", moved);
        await page.Locator("[data-action='reset-labels']").ClickAsync();
        await Expect(name).Not.ToHaveAttributeAsync("data-offset", moved);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task LinkLabelsAreEditedInPlaceOnlyWhenTheLinkTypeDeclaresSlots(string mode)
    {
        opened = await app.OpenAsync("er", mode);
        var page = opened.Page;
        var editor = page.Locator(".mussel-diagram-text-editor");
        var name = opened.View.Locator("g.mussel-diagram-link[data-id='items-order'] > g.mussel-diagram-link-label[data-placement='middle'] text.mussel-diagram-label");
        var (x, y) = await CenterAsync("g.mussel-diagram-link[data-id='items-order'] > g.mussel-diagram-link-label[data-placement='middle'] text");

        await page.Mouse.DblClickAsync(x, y);
        await Expect(editor).ToHaveValueAsync("注文");
        await editor.FillAsync("受注");
        await page.Keyboard.PressAsync("Enter");
        await Expect(name).ToHaveAttributeAsync("data-label", "受注");
        await Expect(editor).ToHaveCountAsync(0);
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToHaveValueAsync("受注");
        await page.Keyboard.PressAsync("Escape");
        await Expect(editor).ToHaveCountAsync(0);

        await opened.DisposeAsync();
        opened = await app.OpenAsync("workflow", mode);
        var (bx, by) = await CenterAsync("g.mussel-diagram-link[data-id='check-agent'] > g.mussel-diagram-link-label text");
        await opened.Page.Mouse.DblClickAsync(bx, by);
        await Expect(opened.View.Locator("g.mussel-diagram-link[data-id='check-agent'][data-selected]")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("F2");
        await Expect(opened.Page.Locator(".mussel-diagram-text-editor")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheMonitorShowsLiveStatesAndDetails(string mode)
    {
        opened = await app.OpenAsync("monitor", mode);
        var view = opened.View;
        var page = opened.Page;
        var badges = view.Locator(".mussel-diagram-badge-set[data-for='router']");
        await Expect(badges).ToContainTextAsync("Mbps");
        var before = await badges.TextContentAsync();
        await Expect(badges).Not.ToHaveTextAsync(before ?? string.Empty, new() { Timeout = 8000 });

        await page.Locator(".monitor-item[data-device='server-a']").ClickAsync();
        await Expect(page.Locator(".monitor-detail[data-device='server-a']")).ToBeVisibleAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='server-a'][data-selected]")).ToHaveCountAsync(1);

        var router = view.Locator("g.mussel-diagram-node[data-id='router']");
        var transform = await router.GetAttributeAsync("transform");
        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='router'] > .mussel-diagram-shape");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 80, y + 40, new() { Steps = 8 });
        await page.Mouse.UpAsync();
        await Expect(router).ToHaveAttributeAsync("transform", transform ?? string.Empty);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarSwitchesWhatADragDoes(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var box = opened.View.Locator(".mussel-diagram-overlay rect.mussel-diagram-box-selection");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var (x, y) = (view.X + 600, view.Y + 740);
        await Expect(page.Locator("[data-tool='box-select']")).ToHaveAttributeAsync("aria-pressed", "true");

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x - 100, y - 100, new() { Steps = 8 });
        await Expect(box).ToHaveCountAsync(1);
        await page.Mouse.UpAsync();

        await page.Locator("[data-tool='pan']").ClickAsync();
        await Expect(page.Locator("[data-tool='pan']")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas")).ToHaveClassAsync(new Regex("mussel-diagram-pan-tool"));
        var (beforeX, beforeY) = Translation(await viewport.GetAttributeAsync("transform"));
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x - 100, y - 100, new() { Steps = 8 });
        await Expect(box).ToHaveCountAsync(0);
        await page.Mouse.UpAsync();
        var (afterX, afterY) = Translation(await viewport.GetAttributeAsync("transform"));
        Assert.Equal(beforeX - 100, afterX, 1);
        Assert.Equal(beforeY - 100, afterY, 1);

        await page.Locator("[data-tool='none']").ClickAsync();
        await Expect(page.Locator("[data-tool='none']")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas")).Not.ToHaveClassAsync(new Regex("mussel-diagram-pan-tool"));
        var still = await viewport.GetAttributeAsync("transform") ?? string.Empty;
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x - 100, y - 100, new() { Steps = 8 });
        await page.Mouse.UpAsync();
        await Expect(box).ToHaveCountAsync(0);
        await Expect(viewport).ToHaveAttributeAsync("transform", still);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarZoomsWithButtonsAndTheMenu(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var page = opened.Page;
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var label = page.Locator("[data-action='zoom-menu'] button").First;
        await Expect(label).ToHaveTextAsync(new Regex("^[0-9]+%$"));
        var fitted = (await label.TextContentAsync())?.Trim() ?? string.Empty;
        var start = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await page.Locator("[data-action='zoom-in']").ClickAsync();
        await Expect(label).Not.ToHaveTextAsync(fitted);
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", start);

        await label.ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = "200%" }).ClickAsync();
        await Expect(viewport).ToHaveAttributeAsync("transform", new Regex(@"scale\(2\)$"));
        await Expect(label).ToHaveTextAsync("200%");

        await page.Locator("[data-action='zoom-out']").ClickAsync();
        await Expect(label).Not.ToHaveTextAsync("200%");

        await page.Locator("[data-action='zoom-fit']").ClickAsync();
        await Expect(label).ToHaveTextAsync(fitted);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarZoomsToTheSelection(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var label = page.Locator("[data-action='zoom-menu'] button").First;
        await Expect(label).ToHaveTextAsync(new Regex("^[0-9]+%$"));
        var fitted = (await label.TextContentAsync())?.Trim() ?? string.Empty;

        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='rect']")).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Locator("[data-action='zoom-selection']").ClickAsync();
        await Expect(label).Not.ToHaveTextAsync(fitted);

        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        Assert.InRange(x, view.X + (view.Width / 2) - 2, view.X + (view.Width / 2) + 2);
        Assert.InRange(y, view.Y + (view.Height / 2) - 2, view.Y + (view.Height / 2) + 2);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheSingleLineDiagramChecksCapacityAndShowsDeadParts(string mode)
    {
        opened = await app.OpenAsync("electric", mode);
        var view = opened.View;
        var page = opened.Page;
        var transformer = view.Locator("g.mussel-diagram-node[data-id='tr2']");
        await Expect(transformer).ToHaveClassAsync(new Regex("mussel-diagram-warning"));
        await Expect(transformer.Locator(":scope > title")).ToHaveTextAsync(new Regex("負荷合計 60 kVA が容量 50 kVA を超えています"));
        await Expect(view.Locator(".mussel-diagram-badge-set[data-for='tr2'] .mussel-diagram-badge[data-tone='error'] text")).ToHaveTextAsync("点検期限切れ");
        await Expect(view.Locator(".mussel-diagram-badge-set[data-for='vcb'] .mussel-diagram-badge[data-tone='warning'] text")).ToHaveTextAsync(new Regex("^点検 [0-9]+/[0-9]+$"));
        await Expect(page.Locator(".ledger-item[data-device='tr2']")).ToHaveAttributeAsync("data-status", "expired");

        await ClickAsync("g.mussel-diagram-node[data-id='m2'] > .mussel-diagram-shape");
        var capacity = page.Locator("[data-panel='ledger'] input[data-field='capacity']");
        await Expect(capacity).ToHaveValueAsync("30");
        await capacity.FillAsync("10");
        await capacity.PressAsync("Tab");
        await Expect(transformer).Not.ToHaveClassAsync(new Regex("mussel-diagram-warning"));

        await ClickAsync("g.mussel-diagram-node[data-id='mccb-m1'] > .mussel-diagram-shape");
        await page.Locator("[data-panel='ledger'] label:has(input[data-field='closed'])").ClickAsync();
        await Expect(view.Locator(".mussel-diagram-badge-set[data-for='mccb-m1'] .mussel-diagram-badge[data-tone='warning'] text")).ToHaveTextAsync("切");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='m1']")).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-override-opacity: 0.35;"));
        await Expect(view.Locator("g.mussel-diagram-link[data-id='mccb-m1-m1']")).ToHaveAttributeAsync("style", new Regex("override-opacity"));
        await Expect(view.Locator("g.mussel-diagram-node[data-id='m2']")).Not.ToHaveAttributeAsync("style", new Regex("override-opacity"));
    }

    [Fact]
    public async Task AnInspectionDateInAnotherFormatKeepsTheDate()
    {
        opened = await app.OpenAsync("electric", "server");
        var page = opened.Page;
        var transformer = opened.View.Locator("g.mussel-diagram-node[data-id='tr2']");
        var ledger = page.Locator(".ledger-item[data-device='tr2']");
        await Expect(ledger).ToHaveAttributeAsync("data-status", "expired");
        await ClickAsync("g.mussel-diagram-node[data-id='tr2'] > .mussel-diagram-shape");

        var inspection = page.Locator("[data-panel='ledger'] input[data-field='inspection']");
        await inspection.FillAsync("2026/12/1");
        await inspection.PressAsync("Tab");
        var capacity = page.Locator("[data-panel='ledger'] input[data-field='capacity']");
        await capacity.FillAsync("100");
        await capacity.PressAsync("Tab");
        await Expect(transformer).Not.ToHaveClassAsync(new Regex("mussel-diagram-warning"));

        await Expect(opened.View.Locator(".mussel-diagram-badge-set[data-for='tr2'] .mussel-diagram-badge[data-tone='error'] text")).ToHaveTextAsync("点検期限切れ");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheStateColorsInTheListsMatchTheBadges(bool dark)
    {
        opened = await app.OpenAsync("electric", "server");
        var view = opened.View;
        var page = opened.Page;
        if (dark)
        {
            await page.Locator("button[aria-label='ダークモード']").ClickAsync();
            await Expect(page.Locator(".layout")).ToHaveClassAsync(new Regex("mussel-dark"));
        }

        var warning = await view.Locator(".mussel-diagram-badge-set[data-for='vcb'] .mussel-diagram-badge[data-tone='warning'] > .mussel-diagram-badge-frame").EvaluateAsync<string>("frame => getComputedStyle(frame).fill");
        var error = await view.Locator(".mussel-diagram-badge-set[data-for='tr2'] .mussel-diagram-badge[data-tone='error'] > .mussel-diagram-badge-frame").EvaluateAsync<string>("frame => getComputedStyle(frame).fill");
        Assert.Equal(warning, await page.Locator(".ledger-item[data-status='due'] .ledger-next").First.EvaluateAsync<string>("next => getComputedStyle(next).color"));
        Assert.Equal(error, await page.Locator(".ledger-item[data-status='expired'] .ledger-next").First.EvaluateAsync<string>("next => getComputedStyle(next).color"));

        await page.Locator(".page-switch a[href='monitor']").ClickAsync();
        await page.Locator(".monitor-item[data-device='server-a']").ClickAsync();
        await Expect(page.Locator(".monitor-detail[data-device='server-a'] .monitor-state")).ToBeVisibleAsync();
        Assert.Equal(warning, await ColorInStateAsync(".monitor-item[data-device='server-a']", "warning", "::before", "background-color"));
        Assert.Equal(error, await ColorInStateAsync(".monitor-item[data-device='server-a']", "down", "::before", "background-color"));
        Assert.Equal(warning, await ColorInStateAsync(".monitor-detail[data-device='server-a'] .monitor-state", "warning", null, "color"));
        Assert.Equal(error, await ColorInStateAsync(".monitor-detail[data-device='server-a'] .monitor-state", "down", null, "color"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheConnectToolDrawsLinksFromTheBodiesOfElements(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var view = opened.View;
        var tool = page.Locator("[data-tool='connect']");
        var rect = view.Locator("g.mussel-diagram-node[data-id='rect']");
        var ellipse = view.Locator("g.mussel-diagram-node[data-id='ellipse']");
        var links = view.Locator("g.mussel-diagram-link");
        var fromOut = view.Locator("g.mussel-diagram-link > path.mussel-diagram-link-line[d^='M430,190']");
        await Expect(links).ToHaveCountAsync(10);
        var outs = await fromOut.CountAsync();

        await tool.ClickAsync();
        await Expect(tool).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(rect.Locator(".mussel-diagram-shape")).ToHaveCSSAsync("cursor", "crosshair");
        var start = await rect.Locator(".mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The rectangle is not shown.");
        var (hexagonX, hexagonY) = await CenterAsync("g.mussel-diagram-node[data-id='hexagon'] > .mussel-diagram-shape");
        await DragBetweenAsync(start.X + (start.Width / 5), start.Y + (start.Height / 2), hexagonX, hexagonY);

        await Expect(links).ToHaveCountAsync(11);
        await Expect(fromOut).ToHaveCountAsync(outs + 1);
        await Expect(rect).ToHaveAttributeAsync("transform", "translate(330,160)");

        var (ellipseX, ellipseY) = await CenterAsync("g.mussel-diagram-node[data-id='ellipse'] > .mussel-diagram-shape");
        var (diamondX, diamondY) = await CenterAsync("g.mussel-diagram-node[data-id='diamond'] > .mussel-diagram-shape");
        await DragBetweenAsync(ellipseX, ellipseY, diamondX, diamondY);

        await Expect(links).ToHaveCountAsync(12);
        await Expect(ellipse).ToHaveAttributeAsync("transform", "translate(40,600)");

        var card = await view.Locator("g.mussel-diagram-node[data-id='card'] > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The card is not shown.");
        await DragBetweenAsync(card.X - 20, card.Y - 20, card.X + card.Width + 20, card.Y + card.Height + 20);
        await Expect(view.Locator("g.mussel-diagram-node[data-id='card']")).ToHaveAttributeAsync("data-selected", string.Empty);

        await page.Mouse.ClickAsync(hexagonX, hexagonY);
        await Expect(view).ToHaveClassAsync(new Regex("mussel-diagram-linking"));
        await Expect(view.Locator("g.mussel-diagram-node[data-id='hexagon']")).Not.ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(links).ToHaveCountAsync(12);
    }

    [Fact]
    public async Task TheMonitorDrawsItsFloorUnderTheDevicesAndExportsIt()
    {
        opened = await app.OpenAsync("monitor", "server");
        var floor = opened.View.Locator("g.mussel-diagram-background path");

        await Expect(floor).ToHaveAttributeAsync("d", "M490,0V140M490,190V330");
        await Expect(floor).ToHaveCSSAsync("pointer-events", "none");
        Assert.Contains("M490,0V140M490,190V330", Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheMonitorKeepsTheViewInsideItsBounds()
    {
        opened = await app.OpenAsync("monitor", "server");
        const string wheel =
            """
            (view, { x, y, ctrl, times }) => {
                const rect = view.getBoundingClientRect();
                for (let i = 0; i < times; i++) {
                    view.dispatchEvent(new WheelEvent('wheel', { deltaX: x, deltaY: y, ctrlKey: ctrl, clientX: rect.left + 40, clientY: rect.top + 40, bubbles: true, cancelable: true }));
                }
                const shapes = view.querySelectorAll('svg.mussel-diagram-canvas :is(g.mussel-diagram-groups, g.mussel-diagram-nodes) > g > .mussel-diagram-shape');
                let left = Infinity, top = Infinity, right = -Infinity, bottom = -Infinity;
                for (const shape of shapes) {
                    const box = shape.getBoundingClientRect();
                    left = Math.min(left, box.left);
                    top = Math.min(top, box.top);
                    right = Math.max(right, box.right);
                    bottom = Math.max(bottom, box.bottom);
                }
                return {
                    transform: view.querySelector('svg.mussel-diagram-canvas > g.mussel-diagram-viewport').getAttribute('transform'),
                    gesture: view.querySelector('.mussel-diagram-stage').style.transform !== '',
                    dx: ((left + right) / 2) - (rect.left + (rect.width / 2)),
                    dy: ((top + bottom) / 2) - (rect.top + (rect.height / 2)),
                };
            }
            """;

        await opened.View.EvaluateAsync(wheel, new { x = 0, y = -400, ctrl = true, times = 4 });
        var start = await opened.View.EvaluateAsync<JsonElement>(wheel, new { x = 0, y = 0, ctrl = false, times = 0 });
        var far = await opened.View.EvaluateAsync<JsonElement>(wheel, new { x = 3000, y = 3000, ctrl = false, times = 10 });
        var farther = await opened.View.EvaluateAsync<JsonElement>(wheel, new { x = 3000, y = 3000, ctrl = false, times = 5 });
        var away = await opened.View.EvaluateAsync<JsonElement>(wheel, new { x = 0, y = 400, ctrl = true, times = 20 });

        Assert.NotEqual(start.GetProperty("transform").GetString(), far.GetProperty("transform").GetString());
        Assert.Equal(far.GetProperty("transform").GetString(), farther.GetProperty("transform").GetString());
        Assert.True(away.GetProperty("gesture").GetBoolean());
        Assert.InRange(away.GetProperty("dx").GetDouble(), -1.5, 1.5);
        Assert.InRange(away.GetProperty("dy").GetDouble(), -1.5, 1.5);
    }

    [Fact]
    public async Task TheFlowShowsItsPagesButExportsWithoutThem()
    {
        opened = await app.OpenAsync("flow", "server");
        var pages = opened.View.Locator("g.mussel-diagram-pages > path");
        await Expect(pages).ToHaveCountAsync(1);
        await Expect(pages).ToHaveCSSAsync("stroke-dasharray", "6px, 4px");
        await Expect(pages).ToHaveCSSAsync("pointer-events", "none");
        var path = await pages.GetAttributeAsync("d") ?? string.Empty;

        Assert.Contains(",794H", path, StringComparison.Ordinal);
        Assert.DoesNotContain(path, Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg")), StringComparison.Ordinal);

        await opened.View.FocusAsync();
        await opened.Page.Keyboard.PressAsync("Control+Minus");
        await opened.Page.Keyboard.PressAsync("Control+Minus");
        await Expect(pages).ToHaveAttributeAsync("d", new Regex("M1123,"));
    }

    [Fact]
    public async Task TheLargeDiagramDropsTheDetailsWhenZoomedOutButExportsThem()
    {
        opened = await app.OpenAsync("large", "server");
        var stage = opened.View.Locator(".mussel-diagram-stage");
        var label = opened.View.Locator("g.mussel-diagram-node > text.mussel-diagram-label").First;
        await Expect(stage).ToHaveClassAsync(new Regex("mussel-diagram-low-detail"));
        await Expect(label).ToBeHiddenAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node > .mussel-diagram-shape").First).ToBeVisibleAsync();
        var text = await label.TextContentAsync() ?? string.Empty;

        Assert.NotEmpty(text);
        Assert.Contains(text, Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg")), StringComparison.Ordinal);

        await opened.View.FocusAsync();
        await opened.Page.Keyboard.PressAsync("Control+0");
        await Expect(stage).Not.ToHaveClassAsync(new Regex("mussel-diagram-low-detail"));
        await Expect(opened.View.Locator("g.mussel-diagram-node > text.mussel-diagram-label").First).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheLargeDiagramFindsNamesAndShowsEachMatch(string mode)
    {
        opened = await app.OpenAsync("large", mode);
        var page = opened.Page;
        var search = page.Locator("[data-action='search']");
        var count = page.Locator("[data-action='search-count']");
        var selected = opened.View.Locator("[data-selected]");
        const string centered =
            """
            (id) => {
                const shape = document.querySelector(`.mussel-diagram g[data-id='${id}'] > .mussel-diagram-shape`)?.getBoundingClientRect();
                const view = document.querySelector('.mussel-diagram').getBoundingClientRect();
                return !!shape && (Math.hypot((shape.x + (shape.width / 2)) - (view.x + (view.width / 2)), (shape.y + (shape.height / 2)) - (view.y + (view.height / 2))) < 2);
            }
            """;

        await search.FillAsync("ﾌﾟﾘﾝﾀｰ 0");
        await Expect(count).ToHaveTextAsync("0 / 20");
        await search.PressAsync("Enter");
        await Expect(selected).ToHaveAttributeAsync("data-id", "n003");
        await Expect(count).ToHaveTextAsync("1 / 20");
        await page.WaitForFunctionAsync(centered, "n003");
        await search.PressAsync("Enter");
        await Expect(selected).ToHaveAttributeAsync("data-id", "n068");
        await Expect(count).ToHaveTextAsync("2 / 20");
        await page.WaitForFunctionAsync(centered, "n068");
        await search.PressAsync("Shift+Enter");
        await Expect(selected).ToHaveAttributeAsync("data-id", "n003");
        await search.PressAsync("Shift+Enter");
        await Expect(selected).ToHaveAttributeAsync("data-id", "n063");
        await Expect(count).ToHaveTextAsync("20 / 20");
        await search.PressAsync("Enter");
        await Expect(selected).ToHaveAttributeAsync("data-id", "n003");
        await page.Locator("[data-action='search-previous']").ClickAsync();
        await Expect(selected).ToHaveAttributeAsync("data-id", "n063");
        await page.Locator("[data-action='search-next']").ClickAsync();
        await Expect(selected).ToHaveAttributeAsync("data-id", "n003");

        await search.FillAsync("りんたー 00");
        await Expect(count).ToHaveTextAsync("0 / 2");
        await search.PressAsync("Shift+Enter");
        await Expect(selected).ToHaveAttributeAsync("data-id", "n008");
        await Expect(count).ToHaveTextAsync("2 / 2");
        await search.FillAsync("pc 00");
        await Expect(count).ToHaveTextAsync("0 / 2");
        await search.FillAsync(" 経理部 ");
        await Expect(count).ToHaveTextAsync("0 / 2");
        await search.PressAsync("Enter");
        await Expect(selected).ToHaveAttributeAsync("data-id", "section2");
        await page.WaitForFunctionAsync(centered, "section2");
        await search.FillAsync("ない名前");
        await Expect(count).ToHaveTextAsync("0");
        await Expect(page.Locator("[data-action='search-next']")).ToBeDisabledAsync();
        await search.FillAsync(" ");
        await Expect(count).ToHaveTextAsync(string.Empty);
    }

    [Fact]
    public async Task TheLargeDiagramSearchKeepsTheLaterTextWhenTheServerAnswersTheEarlierOne()
    {
        opened = await app.OpenAsync("large", "server");
        var page = opened.Page;
        var search = page.Locator("[data-action='search']");
        const string type =
            """
            (input, texts) => {
                const property = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value');
                const written = [];
                Object.defineProperty(input, 'value', { configurable: true, get() { return property.get.call(this); }, set(value) { written.push(value); property.set.call(this, value); } });
                for (const text of texts.split('|')) {
                    property.set.call(input, text);
                    input.dispatchEvent(new Event('input', { bubbles: true }));
                }
                window.searchWrites = written;
            }
            """;

        await search.EvaluateAsync(type, "りんたー 0|りんたー 00");

        await Expect(page.Locator("[data-action='search-count']")).ToHaveTextAsync("0 / 2");
        await Expect(search).ToHaveValueAsync("りんたー 00");
        Assert.DoesNotContain("りんたー 0", await page.EvaluateAsync<string[]>("() => window.searchWrites"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task DeletingAStepAndReconnectingJoinsTheStepsAroundIt(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var page = opened.Page;
        var links = view.Locator("g.mussel-diagram-link");
        var fetch = view.Locator("g.mussel-diagram-node[data-id='fetch']");
        await Expect(links).ToHaveCountAsync(7);
        string[] known = ["start-fetch", "fetch-check", "check-agent", "check-idle", "agent-reply", "agent-model", "agent-stock"];

        await ClickAsync("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape");
        await page.Keyboard.PressAsync("Control+Delete");

        await Expect(fetch).ToHaveCountAsync(0);
        await Expect(links).ToHaveCountAsync(6);
        var gaps = await view.EvaluateAsync<double[]>(
            """
            (root, known) => {
                const path = [...root.querySelectorAll('g.mussel-diagram-link')].find((g) => !known.includes(g.getAttribute('data-id'))).querySelector('.mussel-diagram-link-hit');
                const matrix = path.getScreenCTM();
                const screen = (point) => ({ x: (matrix.a * point.x) + (matrix.c * point.y) + matrix.e, y: (matrix.b * point.x) + (matrix.d * point.y) + matrix.f });
                const center = (selector) => {
                    const box = root.querySelector(selector).getBoundingClientRect();
                    return { x: box.x + (box.width / 2), y: box.y + (box.height / 2) };
                };
                const gap = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
                return [
                    gap(screen(path.getPointAtLength(0)), center("g.mussel-diagram-node[data-id='start'] circle.mussel-diagram-port[data-port='out']")),
                    gap(screen(path.getPointAtLength(path.getTotalLength())), center("g.mussel-diagram-node[data-id='check'] circle.mussel-diagram-port[data-port='in']"))];
            }
            """,
            known);
        Assert.All(gaps, static x => Assert.InRange(x, 0, 3));

        await page.Keyboard.PressAsync("Control+Z");
        await Expect(fetch).ToHaveCountAsync(1);
        await Expect(links).ToHaveCountAsync(7);
        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape");
        await page.Mouse.ClickAsync(x, y, new() { Button = MouseButton.Right });
        await page.Locator(".mud-popover-open .diagram-menu [data-command='DeleteAndReconnect']").ClickAsync();
        await Expect(fetch).ToHaveCountAsync(0);
        await Expect(links).ToHaveCountAsync(6);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBusbarsOfTheSingleLineDiagramMoveOnlyAcross(string mode)
    {
        opened = await app.OpenAsync("electric", mode);
        var page = opened.Page;
        var bus = opened.View.Locator("g.mussel-diagram-node[data-id='hv-bus']");
        await Expect(bus).ToHaveAttributeAsync("transform", "translate(0,416)");
        var box = await bus.Locator(":scope > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The bus is not shown.");
        var (x, y) = (box.X + (box.Width / 3), box.Y + (box.Height / 2));

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 60, y + 50, new() { Steps = 10 });
        await page.Mouse.UpAsync();

        await Expect(bus).ToHaveAttributeAsync("transform", new Regex(@"^translate\([1-9][0-9.]*,416\)$"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheSingleLineDiagramConnectsOnlyTheSameVoltage(string mode)
    {
        opened = await app.OpenAsync("electric", mode);
        var view = opened.View;
        var page = opened.Page;
        var high = view.Locator("circle.mussel-diagram-port[data-kind='hv'][data-revealed]");
        var low = view.Locator("circle.mussel-diagram-port[data-kind='lv'][data-revealed]");
        await Expect(view.Locator("circle.mussel-diagram-port[data-direction='in']").First).ToBeHiddenAsync();

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='mccb-s'] circle.mussel-diagram-port[data-port='out']");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 40, y + 60, new() { Steps = 6 });
        await Expect(low.First).ToBeAttachedAsync();
        await Expect(high).ToHaveCountAsync(0);
        await page.Keyboard.PressAsync("Escape");
        await page.Mouse.UpAsync();
        await Expect(low).ToHaveCountAsync(0);

        await page.Locator(".ledger-item[data-device='tr2']").ClickAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='tr2'][data-selected]")).ToHaveCountAsync(1);
        await Expect(page.Locator("[data-panel='ledger'] input[data-field='name']")).ToHaveValueAsync("TR2 動力");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheLinesOfTheSingleLineDiagramJumpWhereTheyCross(string mode)
    {
        opened = await app.OpenAsync("electric", mode);
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='mccb-l1-l1'] > path.mussel-diagram-link-line");
        await Expect(line).ToHaveAttributeAsync("d", "M140,680L140,740");
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)");
        var (startX, startY) = await opened.PointAsync(140, 760);
        var (endX, endY) = await opened.PointAsync(380, 760);

        await opened.Page.Mouse.MoveAsync(startX, startY);
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(endX, endY, new() { Steps = 10 });
        await opened.Page.Mouse.UpAsync();

        await Expect(line).ToHaveAttributeAsync("d", "M140,680L140,710L255,710A5,5 0 0 1 265,710L380,710L380,740");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarDeletesUndoesAndPastes(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var nodes = opened.View.Locator("g.mussel-diagram-node");
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var star = opened.View.Locator("g.mussel-diagram-node[data-id='star2']");
        await Expect(nodes).ToHaveCountAsync(13);
        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);

        await page.Locator("[data-action='delete']").ClickAsync();
        await Expect(rect).ToHaveCountAsync(0);
        await page.Locator("[data-action='undo']").ClickAsync();
        await Expect(rect).ToHaveCountAsync(1);
        await page.Locator("[data-action='redo']").ClickAsync();
        await Expect(rect).ToHaveCountAsync(0);
        await Expect(nodes).ToHaveCountAsync(12);

        await ClickAsync("g.mussel-diagram-node[data-id='star1'] > .mussel-diagram-shape");
        await page.Locator("[data-action='copy']").ClickAsync();
        await page.Locator("[data-action='paste']").ClickAsync();
        await Expect(nodes).ToHaveCountAsync(13);

        await ClickAsync("g.mussel-diagram-node[data-id='star2'] > .mussel-diagram-shape");
        await Expect(star).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Locator("[data-action='cut']").ClickAsync();
        await Expect(star).ToHaveCountAsync(0);
        await Expect(nodes).ToHaveCountAsync(12);
        await page.Locator("[data-action='paste']").ClickAsync();
        await Expect(nodes).ToHaveCountAsync(13);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task WhatIsCopiedOnOnePageIsPastedOnAnother(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        await ShiftClickAsync("g.mussel-diagram-node[data-id='diamond'] > .mussel-diagram-shape");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveCountAsync(2);
        await page.Locator("[data-action='copy']").ClickAsync();

        await page.Locator(".page-switch a[href='flow']").ClickAsync();
        await Expect(page.Locator(".page-switch a.active")).ToHaveTextAsync("業務フロー");
        await opened.WaitForDiagramAsync();
        var nodes = opened.View.Locator("g.mussel-diagram-node");
        var links = opened.View.Locator("g.mussel-diagram-link");
        var nodeCount = await nodes.CountAsync();
        var linkCount = await links.CountAsync();
        await page.Locator("[data-action='paste']").ClickAsync();

        await Expect(nodes).ToHaveCountAsync(nodeCount + 2);
        await Expect(links).ToHaveCountAsync(linkCount + 1);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected] > text.mussel-diagram-label[data-label='長方形']")).ToHaveCountAsync(1);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected] > text.mussel-diagram-label[data-label='ひし形']")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarChangesTheOrderOfTheSelection(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var nodes = opened.View.Locator(".mussel-diagram-nodes > g.mussel-diagram-node");
        var count = await nodes.CountAsync();
        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");

        await opened.Page.Locator("[data-action='send-to-back']").ClickAsync();
        await Expect(nodes.Nth(0)).ToHaveAttributeAsync("data-id", "rect");
        await opened.Page.Locator("[data-action='bring-forward']").ClickAsync();
        await Expect(nodes.Nth(1)).ToHaveAttributeAsync("data-id", "rect");
        await opened.Page.Locator("[data-action='bring-to-front']").ClickAsync();
        await Expect(nodes.Nth(count - 1)).ToHaveAttributeAsync("data-id", "rect");
        await opened.Page.Locator("[data-action='send-backward']").ClickAsync();
        await Expect(nodes.Nth(count - 2)).ToHaveAttributeAsync("data-id", "rect");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarGroupsLocksAndAligns(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var groups = opened.View.Locator("g.mussel-diagram-group");
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var hexagon = opened.View.Locator("g.mussel-diagram-node[data-id='hexagon']");
        await Expect(groups).ToHaveCountAsync(4);
        await ClickAsync("g.mussel-diagram-node[data-id='ellipse'] > .mussel-diagram-shape");
        await ShiftClickAsync("g.mussel-diagram-node[data-id='hexagon'] > .mussel-diagram-shape");
        await Expect(hexagon).ToHaveAttributeAsync("data-selected", string.Empty);

        await page.Locator("[data-action='group']").ClickAsync();
        await Expect(groups).ToHaveCountAsync(5);
        await Expect(opened.View.Locator("g.mussel-diagram-group[data-selected]")).ToHaveCountAsync(1);
        await page.Locator("[data-action='ungroup']").ClickAsync();
        await Expect(groups).ToHaveCountAsync(4);

        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        await Expect(rect).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Locator("[data-action='lock']").ClickAsync();
        await Expect(rect).ToHaveClassAsync(new Regex("mussel-diagram-locked"));

        await ClickAsync("g.mussel-diagram-node[data-id='ellipse'] > .mussel-diagram-shape");
        await ShiftClickAsync("g.mussel-diagram-node[data-id='hexagon'] > .mussel-diagram-shape");
        await Expect(hexagon).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Locator("[data-action='align-menu'] button").First.ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = "上揃え", Exact = true }).ClickAsync();
        await Expect(hexagon).ToHaveAttributeAsync("transform", "translate(320,600)");

        await ShiftClickAsync("g.mussel-diagram-node[data-id='card'] > .mussel-diagram-shape");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='card']")).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.Locator("[data-action='align-menu'] button").First.ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = "左右に等間隔", Exact = true }).ClickAsync();
        await Expect(hexagon).ToHaveAttributeAsync("transform", "translate(310,600)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarArrangesInOneStepAndFitsTheView(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var start = view.Locator("g.mussel-diagram-node[data-id='start']");
        var fetch = view.Locator("g.mussel-diagram-node[data-id='fetch']");
        var check = view.Locator("g.mussel-diagram-node[data-id='check']");
        var viewport = view.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var fitted = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await ArrangeAsync("フロー(上から下)");

        await Expect(start).ToHaveAttributeAsync("transform", "translate(280,60)");
        await Expect(fetch).ToHaveAttributeAsync("transform", "translate(280,210)");
        await Expect(check).ToHaveAttributeAsync("transform", "translate(280,370)");
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", fitted);
        await ExpectCenteredAsync();
        fitted = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await opened.Page.Locator("[data-action='undo']").ClickAsync();
        await Expect(start).ToHaveAttributeAsync("transform", "translate(40,120)");
        await Expect(check).ToHaveAttributeAsync("transform", "translate(360,120)");

        await ArrangeAsync("既定");
        await Expect(start).ToHaveAttributeAsync("transform", "translate(40,250)");
        await Expect(fetch).ToHaveAttributeAsync("transform", "translate(220,250)");
        await Expect(check).ToHaveAttributeAsync("transform", "translate(400,250)");
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", fitted);
        fitted = await viewport.GetAttributeAsync("transform") ?? string.Empty;

        await ArrangeAsync("円形");
        await Expect(start).Not.ToHaveAttributeAsync("transform", "translate(40,250)");
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", fitted);
        await ExpectCenteredAsync();
        var centers = new List<(double X, double Y)>();
        foreach (var id in new[] { "start", "fetch", "check", "agent", "model", "stock", "reply", "idle" })
        {
            var (x, y) = Translation(await view.Locator($"g.mussel-diagram-node[data-id='{id}']").GetAttributeAsync("transform"));
            centers.Add((x + (id == "agent" ? 80 : 30), y + 30));
        }

        var middleX = centers.Average(static x => x.X);
        var middleY = centers.Average(static x => x.Y);
        var distances = centers.Select(x => Math.Sqrt(((x.X - middleX) * (x.X - middleX)) + ((x.Y - middleY) * (x.Y - middleY)))).ToList();
        Assert.InRange(distances.Max() - distances.Min(), 0, 1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarDownloadsSvgAndPng(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);

        var svg = await DownloadAsync("SVG", "diagram.svg");
        Assert.Contains("<svg", Encoding.UTF8.GetString(svg), StringComparison.Ordinal);

        var png = await DownloadAsync("PNG", "diagram.png");
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AFailedDownloadShowsAMessage(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await page.RouteAsync("**/js/download*.js", static route => route.AbortAsync());

        await page.Locator("[data-action='export-menu'] button").First.ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = "SVG", Exact = true }).ClickAsync();

        var message = page.GetByText("エクスポートできませんでした。");
        await Expect(message).ToBeVisibleAsync();
        await page.Locator(".diagram-area .mud-alert-close button").ClickAsync();
        await Expect(message).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarShowsWhyAnImageCannotBeMade(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await page.EvaluateAsync("() => { HTMLCanvasElement.prototype.getContext = () => null; }");

        await page.Locator("[data-action='export-menu'] button").First.ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = "PNG", Exact = true }).ClickAsync();

        var message = page.GetByText("画像が大きすぎるため、ブラウザーで描画できません");
        await Expect(message).ToBeVisibleAsync();
        await page.Locator(".diagram-area .mud-alert-close button").ClickAsync();
        await Expect(message).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarTellsThatAnEmptyDiagramHasNothingToExport(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await opened.View.Locator("g.mussel-diagram-node").First.ClickAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.PressAsync("Delete");
        await Expect(opened.View.Locator("g.mussel-diagram-node, g.mussel-diagram-group")).ToHaveCountAsync(0);

        await page.Locator("[data-action='export-menu'] button").First.ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = "SVG", Exact = true }).ClickAsync();

        await Expect(page.GetByText("エクスポートする要素がありません。")).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarTellsOfImagesThatWereNotEmbedded(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await opened.View.Locator("g.mussel-diagram-node").First.EvaluateAsync("node => { const image = document.createElementNS('http://www.w3.org/2000/svg', 'image'); image.setAttribute('href', 'http://127.0.0.1:1/missing.png'); node.append(image); }");

        var png = await DownloadAsync("PNG", "diagram.png");

        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
        await Expect(opened.Page.GetByText("一部の画像を埋め込めませんでした。")).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnExportedImageOpensAgainAsTheDiagram(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var boxes = opened.View.Locator("g.mussel-diagram-node, g.mussel-diagram-group");
        var ids = await IdsOfAsync(boxes);
        var png = await DownloadAsync("PNG", "diagram.png");
        var svg = await DownloadAsync("SVG", "diagram.svg");

        await DeleteAllAsync();
        var chooser = await page.RunAndWaitForFileChooserAsync(() => page.Locator("[data-action='open']").ClickAsync());
        await chooser.SetFilesAsync(new FilePayload { Name = "diagram.png", MimeType = "image/png", Buffer = png });
        await Expect(boxes).ToHaveCountAsync(ids.Count);
        Assert.Equal(ids, await IdsOfAsync(boxes));

        await DeleteAllAsync();
        await page.Locator("[data-action='open-file']").SetInputFilesAsync(new FilePayload { Name = "diagram.svg", MimeType = "image/svg+xml", Buffer = svg });
        await Expect(boxes).ToHaveCountAsync(ids.Count);
        Assert.Equal(ids, await IdsOfAsync(boxes));
        await Expect(page.Locator(".diagram-area .mud-alert")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheSameFileOpensAgain(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var boxes = opened.View.Locator("g.mussel-diagram-node, g.mussel-diagram-group");
        var count = await boxes.CountAsync();
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        try
        {
            await File.WriteAllBytesAsync(path, await DownloadAsync("PNG", "diagram.png"), TestContext.Current.CancellationToken);

            for (var i = 0; i < 2; i++)
            {
                await DeleteAllAsync();
                var chooser = await page.RunAndWaitForFileChooserAsync(() => page.Locator("[data-action='open']").ClickAsync());
                await chooser.SetFilesAsync(path);
                await Expect(boxes).ToHaveCountAsync(count);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnImageExportedWithoutTheDataDoesNotOpen(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var boxes = opened.View.Locator("g.mussel-diagram-node, g.mussel-diagram-group");
        var count = await boxes.CountAsync();
        await page.Locator("[data-action='export-menu'] button").First.ClickAsync();
        var embed = page.GetByRole(AriaRole.Menuitem, new() { Name = "図のデータを埋め込む", Exact = true });
        var on = await embed.Locator("svg").InnerHTMLAsync();

        await embed.ClickAsync();
        await Expect(embed.Locator("svg")).Not.ToHaveJSPropertyAsync("innerHTML", on);
        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Menuitem, new() { Name = "PNG", Exact = true }).ClickAsync());
        var png = await File.ReadAllBytesAsync(await download.PathAsync(), TestContext.Current.CancellationToken);

        Assert.DoesNotContain("mussel-diagram", Encoding.Latin1.GetString(png), StringComparison.Ordinal);
        await page.Locator("[data-action='open-file']").SetInputFilesAsync(new FilePayload { Name = "diagram.png", MimeType = "image/png", Buffer = png });
        await Expect(page.GetByText("図のデータを読み込めませんでした。")).ToBeVisibleAsync();
        await Expect(boxes).ToHaveCountAsync(count);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task OpeningIsOffOnReadOnlyPages(string mode)
    {
        opened = await app.OpenAsync("monitor", mode);

        await Expect(opened.Page.Locator("[data-action='open']")).ToBeDisabledAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarExportsTheChosenElementsWithTheirContentsAndTheLinksBetweenThem(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await ClickAsync("g.mussel-diagram-group[data-id='left'] > text.mussel-diagram-label");
        await ShiftClickAsync("g.mussel-diagram-group[data-id='right'] > text.mussel-diagram-label");

        var svg = XDocument.Parse(Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg", "選択範囲")));

        Assert.Equal(["diamond", "diamond-star1", "left", "rect", "rect-diamond", "right", "star1", "star1-triangle", "star2", "star2-triangle", "triangle"], IdsIn(svg));
        Assert.Equal((170d, 90d, 580d, 320d), ExportClip(svg));
        Assert.Equal("580", svg.Root!.Attribute("width")?.Value);
        Assert.Equal("320", svg.Root.Attribute("height")?.Value);

        await ClickBackgroundAsync();
        await Expect(opened.View.Locator("[data-selected]")).ToHaveCountAsync(0);
        await page.Locator("[data-action='export-menu'] button").First.ClickAsync();
        await Expect(page.GetByRole(AriaRole.Menuitem, new() { Name = "選択範囲", Exact = true })).ToBeDisabledAsync();
        Assert.NotEqual(await MarkAsync("表示範囲"), await MarkAsync("全体"));
        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Menuitem, new() { Name = "SVG", Exact = true }).ClickAsync());
        var all = XDocument.Parse(await File.ReadAllTextAsync(await download.PathAsync(), TestContext.Current.CancellationToken));
        Assert.Contains("card", IdsIn(all));
        Assert.DoesNotContain(all.Descendants(Svg + "clipPath"), static x => x.Attribute("id")?.Value.StartsWith("mussel-diagram-export-clip-", StringComparison.Ordinal) is true);

        Task<string> MarkAsync(string range) => page.GetByRole(AriaRole.Menuitem, new() { Name = range, Exact = true }).Locator("svg").InnerHTMLAsync();
    }

    [Fact]
    public async Task ExportsInOnePageKeepTheirOwnAreas()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        await ClickAsync("g.mussel-diagram-group[data-id='left'] > text.mussel-diagram-label");
        var first = Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg", "選択範囲"));
        await ClickAsync("g.mussel-diagram-group[data-id='right'] > text.mussel-diagram-label");
        var second = Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg", "選択範囲"));

        var hit = await opened.Page.EvaluateAsync<string?>(
            """
            (parts) => {
                document.body.innerHTML = '';
                document.body.style.overflow = 'auto';
                for (const part of parts) {
                    const holder = document.createElement('div');
                    holder.innerHTML = part.slice(part.indexOf('<svg'));
                    document.body.append(holder);
                }
                const shape = document.body.lastElementChild.querySelector("[data-id='diamond'] > :not(title)");
                shape.scrollIntoView({ block: 'center' });
                const box = shape.getBoundingClientRect();
                return document.elementFromPoint(box.x + (box.width / 2), box.y + (box.height / 4))?.closest('[data-id]')?.getAttribute('data-id') ?? null;
            }
            """,
            new[] { first, second });

        Assert.Equal("diamond", hit);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheChosenElementsAreExportedOverTheirPartOfTheBackground(string mode)
    {
        opened = await app.OpenAsync("monitor", mode);
        var router = opened.View.Locator("g.mussel-diagram-node[data-id='router']");
        await ClickAsync("g.mussel-diagram-node[data-id='router']");
        await Expect(router).ToHaveAttributeAsync("data-selected", string.Empty);

        var text = Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg", "選択範囲"));

        var svg = XDocument.Parse(text);
        Assert.Equal(["router"], IdsIn(svg));
        Assert.Contains("M490,0V140M490,190V330", text, StringComparison.Ordinal);
        var (left, top, width, height) = ExportClip(svg);
        Assert.InRange(left, 1, 60);
        Assert.InRange(top, 1, 70);
        Assert.InRange(left + width, 140, 200);
        Assert.InRange(top + height, 150, 200);
        var whole = XDocument.Parse(Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg", "全体")));
        Assert.InRange(Double.Parse(whole.Root!.Attribute("width")!.Value, CultureInfo.InvariantCulture), 1000, 1100);
        Assert.InRange(Double.Parse(whole.Root.Attribute("height")!.Value, CultureInfo.InvariantCulture), 350, 450);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task OnlyTheBadgesOfTheChosenElementsAreExported(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        foreach (var id in new[] { "model", "fetch" })
        {
            var node = opened.View.Locator($"g.mussel-diagram-node[data-id='{id}']");
            await ClickAsync($"g.mussel-diagram-node[data-id='{id}'] > .mussel-diagram-shape");
            await Expect(node).ToHaveAttributeAsync("data-selected", string.Empty);
            await opened.Page.Keyboard.PressAsync("Delete");
            await Expect(node).ToHaveCountAsync(0);
        }

        await Expect(opened.View.Locator(".mussel-diagram-badge-set[data-for='reply']")).ToHaveCountAsync(1);
        await ClickAsync("g.mussel-diagram-node[data-id='agent'] > .mussel-diagram-shape");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='agent']")).ToHaveAttributeAsync("data-selected", string.Empty);

        var svg = XDocument.Parse(Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg", "選択範囲")));

        Assert.Equal(["agent"], IdsIn(svg));
        var badges = svg.Root!.Elements(Svg + "g").Single(static x => x.Attribute("clip-path") is not null).Elements(Svg + "g").Last();
        Assert.Single(badges.Elements());
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarExportsTheVisibleAreaAtTheSizeOnTheScreen(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var viewport = opened.View.Locator("svg.mussel-diagram-canvas > .mussel-diagram-viewport");
        var start = await viewport.GetAttributeAsync("transform");
        await ClickAsync("g.mussel-diagram-node[data-id='ellipse']");
        await opened.Page.Locator("[data-action='zoom-selection']").ClickAsync();
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", start ?? string.Empty);
        var (left, top, width, height, zoom) = await VisibleAreaAsync();
        await Expect(opened.Page.Locator("[data-action='zoom-menu']")).ToContainTextAsync(String.Create(CultureInfo.InvariantCulture, $"{Math.Round(zoom * 100)}%"));

        var svg = XDocument.Parse(Encoding.UTF8.GetString(await DownloadAsync("SVG", "diagram.svg", "表示範囲")));

        Assert.Equal(["ellipse", "ellipse-hexagon"], IdsIn(svg));
        var (clipLeft, clipTop, clipWidth, clipHeight) = ExportClip(svg);
        Assert.Equal(left, clipLeft, 0.01);
        Assert.Equal(top, clipTop, 0.01);
        Assert.Equal(width, clipWidth, 0.01);
        Assert.Equal(height, clipHeight, 0.01);
        Assert.Equal(Math.Ceiling(width).ToString(CultureInfo.InvariantCulture), svg.Root!.Attribute("width")?.Value);
        var png = await DownloadAsync("PNG", "diagram.png");
        Assert.Equal(Math.Round(Math.Ceiling(width) * zoom * 2, MidpointRounding.AwayFromZero), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)));
        Assert.Equal(Math.Round(Math.Ceiling(height) * zoom * 2, MidpointRounding.AwayFromZero), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheEditButtonsAreOffOnAReadOnlyPage(string mode)
    {
        opened = await app.OpenAsync("monitor", mode);
        var page = opened.Page;

        foreach (var action in new[] { "undo", "redo", "cut", "paste", "duplicate", "delete", "bring-to-front", "bring-forward", "send-backward", "send-to-back", "group", "ungroup", "lock", "reset-labels", "reset-routes" })
        {
            await Expect(page.Locator($"[data-action='{action}']")).ToBeDisabledAsync();
        }

        await Expect(page.Locator("[data-action='align-menu'] button").First).ToBeDisabledAsync();
        await Expect(page.Locator("[data-action='arrange-menu']")).ToHaveCountAsync(0);
        await Expect(page.Locator("[data-action='copy']")).ToBeEnabledAsync();
        await Expect(page.Locator("[data-action='export-menu'] button").First).ToBeEnabledAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarWrapsInANarrowWindow(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        await opened.Page.SetViewportSizeAsync(1100, 900);
        var toolbar = opened.Page.Locator(".view-toolbar");
        var items = toolbar.Locator(":scope > *");
        var bar = await toolbar.BoundingBoxAsync() ?? throw new InvalidOperationException("The toolbar is not shown.");
        var count = await items.CountAsync();

        for (var i = 0; i < count; i++)
        {
            var box = await items.Nth(i).BoundingBoxAsync() ?? throw new InvalidOperationException($"The item {i} is not shown.");
            Assert.True((box.X + box.Width) <= (bar.X + bar.Width), $"The item {i} sticks out.");
        }

        string[][] groups =
        [
            ["undo", "redo"],
            ["cut", "copy", "paste", "duplicate", "delete"],
            ["box-select", "pan", "none"],
            ["zoom-out", "zoom-menu", "zoom-in", "zoom-fit", "zoom-selection"],
            ["bring-to-front", "bring-forward", "send-backward", "send-to-back"],
            ["group", "ungroup", "lock", "reset-labels", "reset-routes", "align-menu", "arrange-menu"]
        ];
        foreach (var group in groups)
        {
            var first = await MiddleAsync(group[0]);
            foreach (var name in group[1..])
            {
                Assert.True(Math.Abs(await MiddleAsync(name) - first) <= 4, $"'{name}' is not on the row of '{group[0]}'.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBasicPageShowsEveryElementBesideThePanel(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");

        foreach (var id in new[] { "frame", "group", "left", "right", "pin", "gate", "star1", "star2", "triangle", "rect", "diamond", "ellipse", "hexagon", "card" })
        {
            var element = opened.View.Locator($"g[data-id='{id}']:is(.mussel-diagram-node, .mussel-diagram-group)");
            await Expect(element).ToBeAttachedAsync();
            var box = await element.BoundingBoxAsync() ?? throw new InvalidOperationException($"'{id}' is not shown.");
            Assert.True((box.X >= view.X) && (box.Y >= view.Y) && ((box.X + box.Width) <= (view.X + view.Width)) && ((box.Y + box.Height) <= (view.Y + view.Height)), id);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheGatePinSlidesAlongTheFrameAndComesOffIt(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var gate = opened.View.Locator("g.mussel-diagram-node[data-id='gate']");
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='group']");
        await Expect(gate).ToHaveAttributeAsync("transform", "translate(436,36)");
        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='gate'] > use");

        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 150, y + 10, new() { Steps = 10 });
        await Expect(group).ToHaveAttributeAsync("data-drop-target", string.Empty);
        await page.Mouse.UpAsync();

        await Expect(gate).ToHaveAttributeAsync("transform", "translate(586,36)");

        await page.Mouse.MoveAsync(x + 150, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x - 360, y + 240, new() { Steps = 12 });
        await Expect(group).Not.ToHaveAttributeAsync("data-drop-target", string.Empty);
        await page.Mouse.UpAsync();

        await Expect(gate).Not.ToHaveAttributeAsync("transform", "translate(586,36)");
        var (left, top) = Translation(await gate.GetAttributeAsync("transform"));
        Assert.True((left < 160) && (top > 200), $"The gate is still on the frame at ({left}, {top}).");
        await page.Locator("[data-action='undo']").ClickAsync();
        await Expect(gate).ToHaveAttributeAsync("transform", "translate(586,36)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ResizingTheGroupCarriesTheGatePin(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var gate = opened.View.Locator("g.mussel-diagram-node[data-id='gate']");
        var group = opened.View.Locator("g.mussel-diagram-group[data-id='group']");
        await ClickAsync("g.mussel-diagram-group[data-id='group'] > text.mussel-diagram-label");
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-handle]")).ToHaveCountAsync(8);

        var (x, y) = await CenterAsync(".mussel-diagram-overlay [data-handle='w']");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x - 40, y, new() { Steps = 8 });
        await Expect(gate).ToHaveAttributeAsync("transform", "translate(416,36)");
        await page.Mouse.UpAsync();

        await Expect(group).ToHaveAttributeAsync("transform", "translate(120,60)");
        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-resize-frame")).ToHaveCountAsync(0);
        await Expect(gate).ToHaveAttributeAsync("transform", "translate(416,36)");

        (x, y) = await CenterAsync(".mussel-diagram-overlay [data-handle='n']");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x, y - 10, new() { Steps = 4 });
        await page.Mouse.UpAsync();

        await Expect(group).ToHaveAttributeAsync("transform", "translate(120,50)");
        await Expect(gate).ToHaveAttributeAsync("transform", "translate(416,26)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task APinFromThePaletteNearAFrameIsPlacedOnIt(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var item = await page.Locator(".mussel-diagram-palette-item[data-mussel-type='pin']").BoundingBoxAsync() ?? throw new InvalidOperationException("The item is not shown.");

        await page.Mouse.MoveAsync(item.X + (item.Width / 2), item.Y + (item.Height / 2));
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(view.X + 310, view.Y + 426, new() { Steps = 12 });
        await page.Mouse.UpAsync();

        var placed = opened.View.Locator("g.mussel-diagram-node[data-type='pin'][data-selected]");
        await Expect(placed).ToHaveAttributeAsync("transform", "translate(286,396)");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBasicPageChangesTheLookOfASelectedLink(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='rect-diamond']");
        var line = link.Locator("path.mussel-diagram-link-line");
        await ClickAsync("g.mussel-diagram-link[data-id='rect-diamond'] > path.mussel-diagram-link-hit");

        await ChooseAsync("link-dash", "点線");
        await Expect(link).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-link-dash: 2 3;"));
        await ChooseAsync("link-width", "3");
        await Expect(link).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-link-stroke-width: 3;"));
        await ChooseAsync("link-stroke", "赤");
        await Expect(link).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-link-stroke: #E53935;"));
        await ChooseAsync("link-target-marker", "ひし形");
        var diamond = opened.View.Locator("defs > marker[style='--mussel-diagram-marker-color: #E53935']:has(path[d='M0,5L5,0L10,5L5,10Z'])");
        await Expect(diamond).ToHaveCountAsync(1);
        await Expect(line).ToHaveAttributeAsync("marker-end", $"url(#{await diamond.GetAttributeAsync("id")})");
        await ChooseAsync("link-marker-size", "20");
        await Expect(opened.View.Locator("defs > marker[markerWidth='20'][markerHeight='20'][style='--mussel-diagram-marker-color: #E53935']")).ToHaveCountAsync(1);
        await Expect(line).ToHaveAttributeAsync("d", new Regex("L550,280$"));
        await ChooseAsync("link-source-marker", "円");
        await Expect(line).ToHaveAttributeAsync("marker-start", new Regex("^url\\(#"));
        await ChooseAsync("link-corner-radius", "8");
        await Expect(line).ToHaveAttributeAsync("d", new Regex("Q"));
        await ChooseAsync("link-form", "曲線");
        await Expect(line).ToHaveAttributeAsync("d", new Regex("C"));

        await ClickBackgroundAsync();
        await opened.Page.Keyboard.PressAsync("Control+Z");
        await Expect(line).Not.ToHaveAttributeAsync("d", new Regex("C"));
        await Expect(line).ToHaveAttributeAsync("d", new Regex("Q"));

        var rounded = await line.GetAttributeAsync("d") ?? string.Empty;
        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='diamond'] > .mussel-diagram-shape");
        await opened.Page.Mouse.MoveAsync(x, y);
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(x + 30, y + 20, new() { Steps = 4 });
        await Expect(line).Not.ToHaveAttributeAsync("d", rounded);
        await Expect(line).ToHaveAttributeAsync("d", new Regex("Q"));
        await Expect(link.Locator("path.mussel-diagram-link-hit")).ToHaveAttributeAsync("d", new Regex("Q"));
        await opened.Page.Mouse.UpAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALinkOfGroupsStaysAtTheFrameWhileAnElementOrTheGroupMoves(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='diamond-star1'] > path.mussel-diagram-link-hit");
        await Expect(line).ToHaveAttributeAsync("d", "M470,250L450,250");

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='diamond'] > .mussel-diagram-shape");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 60, y, new() { Steps = 6 });
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='diamond']")).ToHaveAttributeAsync("transform", "translate(560,300)");
        await Expect(line).ToHaveAttributeAsync("d", "M470,250L450,250");
        await page.Mouse.UpAsync();
        await Expect(line).ToHaveAttributeAsync("d", "M470,250L450,250");

        await page.Mouse.MoveAsync(x - 40, y - 228);
        await page.Mouse.DownAsync();
        await page.Keyboard.DownAsync("Alt");
        await page.Mouse.MoveAsync(x - 40, y - 208, new() { Steps = 6 });
        await Expect(line).ToHaveAttributeAsync("d", "M470,260L450,260");
        await page.Mouse.UpAsync();
        await page.Keyboard.UpAsync("Alt");
        await Expect(opened.View.Locator("g.mussel-diagram-group[data-id='right']")).ToHaveAttributeAsync("transform", "translate(470,120)");
        await Expect(line).ToHaveAttributeAsync("d", "M470,260L450,260");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBasicPageLetsALinkJumpOverTheLineItCrosses(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='rect-diamond'] > path.mussel-diagram-link-line");
        await Expect(line).ToHaveAttributeAsync("d", "M380,220L380,260L550,260L550,290");
        await ClickAsync("g.mussel-diagram-link[data-id='rect-diamond'] > path.mussel-diagram-link-hit");

        await ChooseAsync("link-jump", "円弧");
        await Expect(line).ToHaveAttributeAsync("d", "M380,220L380,260L425,260A5,5 0 0 1 435,260L550,260L550,290");
        await ChooseAsync("link-jump", "ギャップ");
        await Expect(line).ToHaveAttributeAsync("d", "M380,220L380,260L425,260M435,260L550,260L550,290");
        await ChooseAsync("link-jump", "なし");
        await Expect(line).ToHaveAttributeAsync("d", "M380,220L380,260L550,260L550,290");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ARoundedLinkShowsTheSelectionButtonsAndOpensTheMenu(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var line = opened.View.Locator("g.mussel-diagram-link[data-id='rect-diamond'] > path.mussel-diagram-link-line");
        var bar = opened.View.Locator(".mussel-diagram-selection-bar");
        await ClickAsync("g.mussel-diagram-link[data-id='rect-diamond'] > path.mussel-diagram-link-hit");
        await ChooseAsync("link-corner-radius", "8");
        await Expect(line).ToHaveAttributeAsync("d", new Regex("Q"));

        await ClickBackgroundAsync();
        await Expect(bar).ToBeHiddenAsync();
        await ClickAsync("g.mussel-diagram-link[data-id='rect-diamond'] > path.mussel-diagram-link-hit");
        await Expect(opened.View.Locator("g.mussel-diagram-link[data-id='rect-diamond'][data-selected]")).ToHaveCountAsync(1);
        await Expect(bar).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Shift+F10");
        await Expect(page.Locator(".mud-popover-open .diagram-menu [data-command='Delete']")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task RenderModeSwitchKeepsThePage()
    {
        var sample = opened = await app.OpenAsync("workflow", "server");
        var active = sample.Page.Locator(".mode-switch a.active");
        await Expect(active).ToHaveTextAsync("Server");

        await sample.Page.Locator(".mode-switch").GetByText("WebAssembly").ClickAsync();
        await Expect(active).ToHaveTextAsync("WebAssembly");
        await Expect(sample.Page.Locator(".page-switch a.active")).ToHaveTextAsync("ワークフロー");
        await sample.WaitForDiagramAsync();
        Assert.EndsWith("/workflow", sample.Page.Url, StringComparison.Ordinal);

        await Expect(sample.View.Locator("g.mussel-diagram-grid pattern")).ToHaveCountAsync(1);
        await sample.Page.Locator("button[aria-label='グリッド']").ClickAsync();
        await Expect(sample.View.Locator("g.mussel-diagram-grid pattern")).ToHaveCountAsync(0);

        await sample.Page.Locator(".page-switch").GetByText("ER 図").ClickAsync();
        await Expect(sample.Page.Locator(".mode-switch a").First).ToHaveAttributeAsync("href", new Regex("redirect=%2Fer$"));
        await Expect(active).ToHaveTextAsync("WebAssembly");
        await sample.Page.Locator(".mode-switch").GetByText("Server").ClickAsync();
        await Expect(active).ToHaveTextAsync("Server");
        Assert.EndsWith("/er", sample.Page.Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnANarrowScreenThePageButtonsTakeTheSecondRowOfTheTopBar()
    {
        var sample = opened = await app.OpenAsync(string.Empty, "server");
        var page = sample.Page;
        var bar = page.Locator(".layout-bar");
        var title = page.Locator(".layout-title");
        var pages = page.Locator(".page-switch");
        var mode = page.Locator(".mode-switch");

        await page.SetViewportSizeAsync(601, 860);
        var wideTitle = await title.BoundingBoxAsync() ?? throw new InvalidOperationException("The title is not shown.");
        var widePages = await pages.BoundingBoxAsync() ?? throw new InvalidOperationException("The pages are not shown.");
        Assert.True(widePages.Y < wideTitle.Y + wideTitle.Height);
        Assert.True(await pages.EvaluateAsync<bool>("(element) => element.scrollWidth > element.clientWidth"));

        foreach (var width in new[] { 600, 412, 404 })
        {
            await page.SetViewportSizeAsync(width, 860);
            Assert.True(await bar.EvaluateAsync<bool>("(element) => element.scrollWidth <= element.clientWidth"));
            var heights = await page.Locator(".layout-bar .page, .layout-bar .mode").EvaluateAllAsync<double[]>("(elements) => elements.map((element) => Math.round(element.getBoundingClientRect().height))");
            Assert.Single(heights.Distinct());
            var narrowTitle = await title.BoundingBoxAsync() ?? throw new InvalidOperationException("The title is not shown.");
            var narrowPages = await pages.BoundingBoxAsync() ?? throw new InvalidOperationException("The pages are not shown.");
            var narrowMode = await mode.BoundingBoxAsync() ?? throw new InvalidOperationException("The switch is not shown.");
            var box = await bar.BoundingBoxAsync() ?? throw new InvalidOperationException("The bar is not shown.");
            Assert.True(narrowMode.Y < narrowTitle.Y + narrowTitle.Height);
            Assert.InRange(narrowMode.X + narrowMode.Width, box.X + box.Width - 17, box.X + box.Width - 15);
            Assert.InRange(narrowPages.Y - (narrowMode.Y + narrowMode.Height), 5, 7);
            Assert.True(narrowPages.Width > box.Width / 2);
        }

        Assert.True(await pages.EvaluateAsync<bool>("(element) => element.scrollWidth > element.clientWidth"));
    }

    [Fact]
    public async Task WhenTheFirstRowOfTheTopBarIsFullTheModeSwitchTakesTheRightOfTheSecondRow()
    {
        var sample = opened = await app.OpenAsync(string.Empty, "server");
        var page = sample.Page;
        var bar = page.Locator(".layout-bar");

        await page.SetViewportSizeAsync(360, 860);
        Assert.True(await bar.EvaluateAsync<bool>("(element) => element.scrollWidth <= element.clientWidth"));
        var title = await page.Locator(".layout-title").BoundingBoxAsync() ?? throw new InvalidOperationException("The title is not shown.");
        var pages = await page.Locator(".page-switch").BoundingBoxAsync() ?? throw new InvalidOperationException("The pages are not shown.");
        var mode = await page.Locator(".mode-switch").BoundingBoxAsync() ?? throw new InvalidOperationException("The switch is not shown.");
        var box = await bar.BoundingBoxAsync() ?? throw new InvalidOperationException("The bar is not shown.");
        Assert.True(mode.Y >= title.Y + title.Height);
        Assert.InRange(mode.X + mode.Width, box.X + box.Width - 17, box.X + box.Width - 15);
        Assert.InRange(pages.Y - (mode.Y + mode.Height), 5, 7);
    }

    [Fact]
    public async Task OnANarrowScreenThePaletteTheDiagramAndThePanelAreStacked()
    {
        var sample = opened = await app.OpenAsync("workflow", "server");
        var page = sample.Page;
        var sidebar = page.Locator(".diagram-sidebar");
        var panel = page.Locator("[data-panel='settings']");
        var name = panel.Locator("input").First;

        await page.SetViewportSizeAsync(901, 800);
        var wideSidebar = await sidebar.BoundingBoxAsync() ?? throw new InvalidOperationException("The palette is not shown.");
        var wideView = await sample.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The diagram is not shown.");
        var widePanel = await panel.BoundingBoxAsync() ?? throw new InvalidOperationException("The panel is not shown.");
        Assert.True(wideView.X >= wideSidebar.X + wideSidebar.Width);
        Assert.True(widePanel.X >= wideView.X + wideView.Width);

        foreach (var width in new[] { 900, 412 })
        {
            await page.SetViewportSizeAsync(width, 800);
            Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
            await Expect(panel).ToBeHiddenAsync();
            var side = await sidebar.BoundingBoxAsync() ?? throw new InvalidOperationException("The palette is not shown.");
            var view = await sample.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The diagram is not shown.");
            Assert.InRange(side.Width, width - 1, width);
            Assert.InRange(view.Width, width - 1, width);
            Assert.True(view.Y >= side.Y + side.Height);
            Assert.True(view.Height > 400);
        }

        var zoom = page.Locator("[data-action='zoom-menu'] button").First;
        var wideZoom = (await zoom.TextContentAsync())?.Trim() ?? string.Empty;
        await page.Locator("[data-action='zoom-fit']").ClickAsync();
        await Expect(zoom).Not.ToHaveTextAsync(wideZoom);
        await ClickAsync("g.mussel-diagram-node[data-id='fetch'] > .mussel-diagram-shape");
        await Expect(name).ToHaveValueAsync("受注取得");
        var shown = await panel.BoundingBoxAsync() ?? throw new InvalidOperationException("The panel is not shown.");
        var canvas = await sample.View.Locator("svg.mussel-diagram-canvas").BoundingBoxAsync() ?? throw new InvalidOperationException("The canvas is not shown.");
        Assert.InRange(shown.Width, 411, 412);
        Assert.True(shown.Y >= canvas.Y + canvas.Height - 1);
        Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollHeight <= document.documentElement.clientHeight"));

        await ClickAsync("g.mussel-diagram-node[data-id='start'] > .mussel-diagram-shape");
        await Expect(name).ToHaveValueAsync("毎朝の受注チェック");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task PagesArePrerendered(string mode)
    {
        var sample = opened = await app.OpenBlankAsync(javaScriptEnabled: false);

        await sample.Page.GotoAsync($"{app.BaseAddress}render-mode/{mode}?redirect=%2F");
        await Expect(sample.Page.Locator(".page-switch a.active")).ToHaveTextAsync("基本");
        await Expect(sample.View.Locator("g.mussel-diagram-node")).ToHaveCountAsync(13);
        await Expect(sample.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(10);
        await Expect(sample.View.Locator("g.mussel-diagram-node[data-id='star1'] > text.mussel-diagram-label[data-label='星 1']")).ToHaveCountAsync(1);
        await Expect(sample.Page.Locator("[data-attached]")).ToHaveCountAsync(0);
        await Expect(sample.Page.Locator(".mode-switch a.active")).ToHaveTextAsync(mode == "wasm" ? "WebAssembly" : "Server");
    }

    [Fact]
    public async Task UnknownAddressShowsTheNotFoundPage()
    {
        var sample = opened = await app.OpenBlankAsync();

        var response = await sample.Page.GotoAsync($"{app.BaseAddress}no-such-page");
        Assert.Equal(404, response?.Status);
        await Expect(sample.Page.Locator("h1")).ToHaveTextAsync("見つかりません");
        await Expect(sample.Page.Locator(".page-switch")).ToHaveCountAsync(0);

        await sample.Page.GetByRole(AriaRole.Link, new() { Name = "ホーム" }).ClickAsync();
        await sample.WaitForDiagramAsync();
    }

    [Fact]
    public async Task TheErrorPageOpens()
    {
        var sample = opened = await app.OpenBlankAsync();

        var response = await sample.Page.GotoAsync($"{app.BaseAddress}error");
        Assert.Equal(200, response?.Status);
        await Expect(sample.Page.Locator("h1")).ToHaveTextAsync("エラー");
    }

    [Fact]
    public async Task RedirectsOutsideTheAppGoHome()
    {
        var sample = opened = await app.OpenBlankAsync();

        var response = await sample.Page.GotoAsync($"{app.BaseAddress}render-mode/server?redirect=%2F%5Cexample.com");
        Assert.Equal(200, response?.Status);
        Assert.Equal(app.BaseAddress, sample.Page.Url);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ReconnectingALinkKeepsItsOwnLook(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='rect-diamond']");
        await ClickAsync("g.mussel-diagram-link[data-id='rect-diamond'] > path.mussel-diagram-link-hit");
        await ChooseAsync("link-form", "曲線");
        await Expect(link.Locator("path.mussel-diagram-link-line")).ToHaveAttributeAsync("d", new Regex("C"));
        await ChooseAsync("link-stroke", "赤");
        await Expect(link).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-link-stroke: #E53935;"));
        var (x, y) = await CenterAsync(".mussel-diagram-overlay [data-end='target'][data-id='rect-diamond']");

        await opened.Page.Mouse.MoveAsync(x, y);
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(x + 60, y + 40, new() { Steps = 5 });

        var preview = opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link");
        await Expect(preview).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-link-stroke: #E53935;"));
        await Expect(preview).ToHaveAttributeAsync("d", new Regex("C"));
        await opened.Page.Mouse.UpAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBasicPageChangesTheLookOfSelectedShapesTogether(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        var diamond = opened.View.Locator("g.mussel-diagram-node[data-id='diamond']");
        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='diamond'] > .mussel-diagram-shape");
        await opened.Page.Keyboard.DownAsync("Shift");
        await opened.Page.Mouse.ClickAsync(x, y);
        await opened.Page.Keyboard.UpAsync("Shift");

        await ChooseAsync("box-fill", "青");
        await ChooseAsync("box-text", "白");
        await ChooseAsync("box-width", "3");
        foreach (var node in new[] { rect, diamond })
        {
            await Expect(node).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-shape-fill: #1E88E5;.*--mussel-diagram-shape-stroke-width: 3;.*--mussel-diagram-text-color: #FFFFFF;"));
        }

        await ChooseAsync("box-fill", "既定");
        await Expect(rect).Not.ToHaveAttributeAsync("style", new Regex("#1E88E5"));
        await Expect(diamond).Not.ToHaveAttributeAsync("style", new Regex("#1E88E5"));

        await ClickBackgroundAsync();
        await opened.Page.Keyboard.PressAsync("Control+Z");
        await Expect(rect).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-shape-fill: #1E88E5;"));
        await Expect(diamond).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-shape-fill: #1E88E5;"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBasicPageMakesTheFillOfSelectedShapesTranslucent(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var rect = opened.View.Locator("g.mussel-diagram-node[data-id='rect']");
        await ClickAsync("g.mussel-diagram-node[data-id='rect'] > .mussel-diagram-shape");
        await Expect(opened.Page.Locator("[data-panel='look'] [data-field='box-fill-opacity']")).ToBeDisabledAsync();

        await ChooseAsync("box-fill", "青");
        await ChooseAsync("box-fill-opacity", "50%");
        await Expect(rect).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-shape-fill: #1E88E580;"));

        await ChooseAsync("box-fill", "赤");
        await Expect(rect).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-shape-fill: #E5393580;"));

        await ChooseAsync("box-fill-opacity", "0%");
        await Expect(rect).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-shape-fill: #E53935;"));
    }

    private static (double X, double Y) Translation(string? transform)
    {
        var match = Regex.Match(transform ?? string.Empty, @"translate\((?<x>[-0-9.e]+),(?<y>[-0-9.e]+)\)");
        return (Double.Parse(match.Groups["x"].Value, CultureInfo.InvariantCulture), Double.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture));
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

    private async Task ArrangeAsync(string name)
    {
        await opened!.Page.Locator("[data-action='arrange-menu'] button").First.ClickAsync().ConfigureAwait(true);
        await opened.Page.GetByRole(AriaRole.Menuitem, new() { Name = name, Exact = true }).ClickAsync().ConfigureAwait(true);
    }

    private async Task ExpectCenteredAsync()
    {
        var offset = await opened!.View.EvaluateAsync<double[]>(
            "view => { const canvas = view.querySelector('svg.mussel-diagram-canvas'); const area = canvas.getBoundingClientRect(); const boxes = [...canvas.querySelectorAll(':scope > .mussel-diagram-viewport > :is(.mussel-diagram-groups, .mussel-diagram-overlay-groups, .mussel-diagram-links, .mussel-diagram-nodes, .mussel-diagram-badges)')].map(x => x.getBoundingClientRect()).filter(x => (x.width > 0) || (x.height > 0)); const left = Math.min(...boxes.map(x => x.left)); const right = Math.max(...boxes.map(x => x.right)); const top = Math.min(...boxes.map(x => x.top)); const bottom = Math.max(...boxes.map(x => x.bottom)); return [((left + right) / 2) - (area.left + (area.width / 2)), ((top + bottom) / 2) - (area.top + (area.height / 2))]; }").ConfigureAwait(true);
        Assert.InRange(offset[0], -2, 2);
        Assert.InRange(offset[1], -2, 2);
    }

    private async Task<float> MiddleAsync(string name)
    {
        var box = await opened!.Page.Locator($".view-toolbar [data-action='{name}'], .view-toolbar [data-tool='{name}']").BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException($"'{name}' is not shown.");
        return box.Y + (box.Height / 2);
    }

    private async Task ShiftClickAsync(string selector)
    {
        var (x, y) = await CenterAsync(selector).ConfigureAwait(true);
        await opened!.Page.Keyboard.DownAsync("Shift").ConfigureAwait(true);
        await opened.Page.Mouse.ClickAsync(x, y).ConfigureAwait(true);
        await opened.Page.Keyboard.UpAsync("Shift").ConfigureAwait(true);
    }

    private async Task DragBetweenAsync(float fromX, float fromY, float toX, float toY)
    {
        var page = opened!.Page;
        await page.Mouse.MoveAsync(fromX, fromY).ConfigureAwait(true);
        await page.Mouse.DownAsync().ConfigureAwait(true);
        await page.Mouse.MoveAsync(toX, toY, new() { Steps = 10 }).ConfigureAwait(true);
        await page.Mouse.UpAsync().ConfigureAwait(true);
    }

    private static async Task<List<string>> IdsOfAsync(ILocator locator) =>
        [.. (await locator.EvaluateAllAsync<string[]>("elements => elements.map(x => x.getAttribute('data-id'))").ConfigureAwait(true)).Order(StringComparer.Ordinal)];

    private static List<string> IdsIn(XDocument svg) =>
        [.. svg.Descendants().Select(static x => x.Attribute("data-id")?.Value).OfType<string>().Distinct().Order(StringComparer.Ordinal)];

    private static (double X, double Y, double Width, double Height) ExportClip(XDocument svg)
    {
        var clip = Assert.Single(svg.Root!.Elements(Svg + "g"), static x => x.Attribute("clip-path") is not null).Attribute("clip-path")!.Value;
        Assert.StartsWith("url(#mussel-diagram-export-clip-", clip, StringComparison.Ordinal);
        var rect = svg.Descendants(Svg + "clipPath").Single(x => String.Equals($"url(#{x.Attribute("id")?.Value})", clip, StringComparison.Ordinal)).Element(Svg + "rect")!;
        return (Number("x"), Number("y"), Number("width"), Number("height"));

        double Number(string name) => Double.Parse(rect.Attribute(name)!.Value, CultureInfo.InvariantCulture);
    }

    private async Task<(double X, double Y, double Width, double Height, double Zoom)> VisibleAreaAsync()
    {
        var values = await opened!.View.EvaluateAsync<string[]>("view => [view.querySelector('svg.mussel-diagram-canvas > .mussel-diagram-viewport').getAttribute('transform'), String(view.clientWidth), String(view.clientHeight)]").ConfigureAwait(true);
        var (x, y) = Translation(values[0]);
        var zoom = Double.Parse(Regex.Match(values[0], @"scale\((?<zoom>[-0-9.e]+)\)").Groups["zoom"].Value, CultureInfo.InvariantCulture);
        return (-x / zoom, -y / zoom, Double.Parse(values[1], CultureInfo.InvariantCulture) / zoom, Double.Parse(values[2], CultureInfo.InvariantCulture) / zoom, zoom);
    }

    private async Task<byte[]> DownloadAsync(string format, string name, string? range = null)
    {
        var page = opened!.Page;
        await page.Locator("[data-action='export-menu'] button").First.ClickAsync().ConfigureAwait(true);
        if (range is not null)
        {
            await page.GetByRole(AriaRole.Menuitem, new() { Name = range, Exact = true }).ClickAsync().ConfigureAwait(true);
        }

        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Menuitem, new() { Name = format, Exact = true }).ClickAsync()).ConfigureAwait(true);
        Assert.Equal(name, download.SuggestedFilename);
        var path = await download.PathAsync().ConfigureAwait(true);
        return await File.ReadAllBytesAsync(path).ConfigureAwait(true);
    }

    private async Task DeleteAllAsync()
    {
        await opened!.View.Locator("g.mussel-diagram-node").First.ClickAsync().ConfigureAwait(true);
        await opened.Page.Keyboard.PressAsync("Control+A").ConfigureAwait(true);
        await opened.Page.Keyboard.PressAsync("Delete").ConfigureAwait(true);
        await Expect(opened.View.Locator("g.mussel-diagram-node, g.mussel-diagram-group")).ToHaveCountAsync(0).ConfigureAwait(true);
    }

    private async Task ClickBackgroundAsync()
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + 40, box.Y + box.Height - 40).ConfigureAwait(true);
    }

    private async Task ChooseAsync(string field, string option)
    {
        await opened!.Page.Locator($"[data-panel='look'] [data-field='{field}']").ClickAsync().ConfigureAwait(true);
        await opened.Page.Locator(".mud-popover-open").GetByRole(AriaRole.Option, new() { Name = option, Exact = true }).ClickAsync().ConfigureAwait(true);
    }

    private Task<string> ColorInStateAsync(string selector, string state, string? pseudo, string property) =>
        opened!.Page.Locator(selector).EvaluateAsync<string>(
            "(element, { state, pseudo, property }) => { const before = element.getAttribute('data-state'); element.setAttribute('data-state', state); const color = getComputedStyle(element, pseudo).getPropertyValue(property); if (before === null) { element.removeAttribute('data-state'); } else { element.setAttribute('data-state', before); } return color; }",
            new { state, pseudo, property });
}
