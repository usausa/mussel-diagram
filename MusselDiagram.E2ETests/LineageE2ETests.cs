namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class LineageE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private static readonly string[] CycleIds = ["customers", "shape-customers", "dim_customer", "rank-customers", "customer_rank", "write-back-rank"];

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
    public async Task TheElementsInTheCycleAreMarked(string mode)
    {
        await OpenAsync(mode);
        var view = opened!.View;

        await Expect(view.Locator(".mussel-diagram-badge-set .mussel-diagram-badge[data-tone='warning']")).ToHaveCountAsync(CycleIds.Length);
        foreach (var id in CycleIds)
        {
            await Expect(view.Locator($".mussel-diagram-badge-set[data-for='{id}'] .mussel-diagram-badge[data-tone='warning'] text")).ToHaveTextAsync("循環");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AJobInTheCycleShowsItsWholeUpstreamAndDownstream(string mode)
    {
        await OpenAsync(mode);
        var panel = opened!.Page.Locator("[data-panel='lineage']");

        await ClickAsync(Header("write-back-rank"));

        await Expect(Node("write-back-rank")).ToHaveClassAsync(State("lineage-selected"));
        await Expect(Node("customer_rank")).ToHaveClassAsync(State("lineage-both"));
        await Expect(Node("orders")).ToHaveClassAsync(State("lineage-up"));
        await Expect(Node("sales-dashboard")).ToHaveClassAsync(State("lineage-down"));
        await Expect(panel.Locator(".lineage-kind")).ToHaveTextAsync("ジョブ");
        await Expect(panel.Locator("[data-list='before'] .lineage-item")).ToHaveTextAsync("customer_rank");
        await Expect(panel.Locator("[data-list='after'] .lineage-item")).ToHaveTextAsync("customers");
        await Expect(panel.Locator("[data-list='upstream'] .lineage-item")).ToHaveCountAsync(9);
        await Expect(panel.Locator("[data-list='downstream'] .lineage-item")).ToHaveCountAsync(8);
        await Expect(opened.View.Locator(".mussel-diagram-badge-set[data-link]")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ATableFadesTheElementsOutOfItsLineage(string mode)
    {
        await OpenAsync(mode);
        var panel = opened!.Page.Locator("[data-panel='lineage']");

        await ClickAsync(Header("orders"));

        await Expect(Node("orders")).ToHaveClassAsync(State("lineage-selected"));
        await Expect(Node("load-sales")).ToHaveClassAsync(State("lineage-down"));
        await Expect(Node("order_items")).ToHaveCSSAsync("opacity", "0.25");
        await Expect(Link("order_items.price-to-load-sales.amount")).ToHaveCSSAsync("opacity", "0.25");
        await Expect(Group("ec-db")).ToHaveCSSAsync("opacity", "1");
        await Expect(panel.Locator("[data-list='before'] .lineage-empty")).ToHaveTextAsync("なし");
        await Expect(panel.Locator("[data-list='after'] .lineage-item")).ToHaveTextAsync("売上の取り込み");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AColumnShowsOnlyTheColumnsItPassesThrough(string mode)
    {
        await OpenAsync(mode);
        var view = opened!.View;
        var panel = opened.Page.Locator("[data-panel='lineage']");

        await ClickAsync(Row("daily_sales", 1));

        await Expect(Node("daily_sales")).ToHaveClassAsync(State("selected-1"));
        await Expect(Node("daily-sales")).ToHaveClassAsync(State("up-1"));
        await Expect(Node("dim_customer")).ToHaveClassAsync(State("up-1"));
        await Expect(Node("shape-customers")).ToHaveClassAsync(State("up-1"));
        await Expect(Node("customers")).ToHaveClassAsync(State("up-2"));
        await Expect(Node("sales-dashboard")).ToHaveClassAsync(State("down-1"));
        await Expect(Node("fact_sales")).ToHaveCSSAsync("opacity", "0.25");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='customers'] .lineage-row[data-row='2'] > .lineage-band")).ToHaveCSSAsync("fill-opacity", "0.25");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='customers'] .lineage-row[data-row='1'] > .lineage-band")).ToHaveCSSAsync("fill-opacity", "1");
        await Expect(view.Locator(".mussel-diagram-badge-set[data-link]")).ToHaveCountAsync(2);
        await Expect(view.Locator(".mussel-diagram-badge-set[data-for='dim_customer.region-to-daily-sales.region'] text")).ToHaveTextAsync("そのまま");
        await Expect(view.Locator(".mussel-diagram-badge-set[data-for='customers.prefecture-to-shape-customers.region'] text")).ToHaveTextAsync("変換");
        await Expect(panel.Locator(".lineage-focus")).ToHaveTextAsync("daily_sales.region");
        await Expect(panel.Locator("[data-list='before'] .lineage-item")).ToHaveTextAsync("dim_customer.region");
        await Expect(panel.Locator("[data-list='after'] .lineage-item")).ToHaveTextAsync("売上の画面.地方別の売上");
        await Expect(panel.Locator("[data-list='upstream'] .lineage-item")).ToHaveCountAsync(4);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ATableFocusMovesFromThePanel(string mode)
    {
        await OpenAsync(mode);
        var panel = opened!.Page.Locator("[data-panel='lineage']");
        await ClickAsync(Header("fact_sales"));
        await Expect(panel.Locator("[data-list='before'] .lineage-item")).ToHaveTextAsync("売上の取り込み");
        await Expect(panel.Locator("[data-list='after'] .lineage-item")).ToHaveCountAsync(2);

        await panel.Locator("[data-list='upstream'] .lineage-item[data-element='orders']").ClickAsync();

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='orders'][data-selected]")).ToHaveCountAsync(1);
        await Expect(Node("orders")).ToHaveClassAsync(State("lineage-selected"));
        await Expect(panel.Locator(".lineage-focus")).ToHaveTextAsync("orders");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AColumnFocusMovesFromThePanel(string mode)
    {
        await OpenAsync(mode);
        var panel = opened!.Page.Locator("[data-panel='lineage']");
        await ClickAsync(Row("daily_sales", 1));
        await Expect(panel.Locator("[data-list='upstream'] .lineage-item")).ToHaveCountAsync(4);

        await panel.Locator("[data-list='upstream'] .lineage-item[data-element='customers'][data-row='prefecture']").ClickAsync();

        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='customers'][data-selected]")).ToHaveCountAsync(1);
        await Expect(Node("customers")).ToHaveClassAsync(State("selected-2"));
        await Expect(panel.Locator(".lineage-focus")).ToHaveTextAsync("customers.prefecture");
        await Expect(panel.Locator("[data-list='upstream'] .lineage-empty")).ToHaveTextAsync("なし");
        await Expect(panel.Locator("[data-list='downstream'] .lineage-item")).ToHaveCountAsync(7);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheBackgroundClearsTheLineage(string mode)
    {
        await OpenAsync(mode);
        var view = opened!.View;
        var panel = opened.Page.Locator("[data-panel='lineage']");
        await ClickAsync(Row("daily_sales", 1));
        await Expect(Node("fact_sales")).ToHaveCSSAsync("opacity", "0.25");

        await ClickBackgroundAsync();

        await Expect(view.Locator("g[class*='mussel-diagram-state-lineage-']")).ToHaveCountAsync(0);
        await Expect(Node("fact_sales")).ToHaveCSSAsync("opacity", "1");
        await Expect(panel.Locator(".lineage-focus")).ToHaveCountAsync(0);
        await Expect(view.Locator(".mussel-diagram-badge-set .mussel-diagram-badge[data-tone='warning']")).ToHaveCountAsync(CycleIds.Length);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task PlainArrowsGoToTheNeighborsAndTheListsFollow(string mode)
    {
        await OpenAsync(mode);
        var page = opened!.Page;
        var panel = page.Locator("[data-panel='lineage']");
        var place = await Node("fact_sales").GetAttributeAsync("transform");
        await page.EvaluateAsync("() => { window.lastKey = null; window.addEventListener('keydown', (e) => { window.lastKey = e.defaultPrevented; }); }");
        await ClickAsync(Header("orders"));
        await Expect(panel.Locator(".lineage-focus")).ToHaveTextAsync("orders");

        await page.Keyboard.PressAsync("ArrowRight");
        await ExpectSelectedAsync("load-sales");
        Assert.True(await page.EvaluateAsync<bool>("() => window.lastKey"));
        await Expect(Node("load-sales")).ToHaveClassAsync(State("lineage-selected"));
        await Expect(panel.Locator(".lineage-focus")).ToHaveTextAsync("売上の取り込み");
        await page.Keyboard.PressAsync("ArrowRight");
        await ExpectSelectedAsync("fact_sales");
        await Expect(panel.Locator(".lineage-focus")).ToHaveTextAsync("fact_sales");
        await Expect(panel.Locator("[data-list='before'] .lineage-item")).ToHaveTextAsync("売上の取り込み");
        await page.Keyboard.PressAsync("ArrowLeft");
        await ExpectSelectedAsync("load-sales");
        await page.Keyboard.PressAsync("ArrowDown");
        await ExpectSelectedAsync("shape-customers");
        await Expect(panel.Locator(".lineage-focus")).ToHaveTextAsync("会員の整形");
        await page.Keyboard.PressAsync("ArrowUp");
        await ExpectSelectedAsync("load-sales");
        await page.Keyboard.PressAsync("Control+ArrowRight");
        await ExpectSelectedAsync("fact_sales");
        await Expect(Node("fact_sales")).ToHaveAttributeAsync("transform", place!);
        await Expect(opened.Sink).ToBeFocusedAsync();

        await ClickBackgroundAsync();
        await Expect(panel.Locator(".lineage-focus")).ToHaveCountAsync(0);
        await page.Keyboard.PressAsync("ArrowLeft");
        await ExpectSelectedAsync("dwh");
        await page.Keyboard.PressAsync("ArrowLeft");
        await ExpectSelectedAsync("load-sales");
        await Expect(panel.Locator(".lineage-focus")).ToHaveTextAsync("売上の取り込み");
    }

    private static Regex State(string name) => new($"(^| )mussel-diagram-state-{Regex.Escape(name)}( |$)");

    private static string Header(string id) => $"g.mussel-diagram-node[data-id='{id}'] > .lineage-header";

    private static string Row(string id, int row) => String.Create(CultureInfo.InvariantCulture, $"g.mussel-diagram-node[data-id='{id}'] .lineage-row[data-row='{row}'] > .lineage-column");

    private ILocator Node(string id) => opened!.View.Locator($"g.mussel-diagram-node[data-id='{id}']");

    private ILocator Link(string id) => opened!.View.Locator($"g.mussel-diagram-link[data-id='{id}']");

    private ILocator Group(string id) => opened!.View.Locator($"g.mussel-diagram-group[data-id='{id}']");

    private async Task ExpectSelectedAsync(string id)
    {
        await Expect(opened!.View.Locator($"g[data-id='{id}'][data-selected]")).ToHaveCountAsync(1).ConfigureAwait(true);
        await Expect(opened.View.Locator("g[data-selected]")).ToHaveCountAsync(1).ConfigureAwait(true);
    }

    private async Task OpenAsync(string mode)
    {
        opened = await app.OpenAsync("lineage", mode).ConfigureAwait(true);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)").ConfigureAwait(true);
    }

    private async Task ClickAsync(string selector)
    {
        var box = await opened!.View.Locator(selector).First.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException($"'{selector}' is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2)).ConfigureAwait(true);
    }

    private async Task ClickBackgroundAsync()
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + box.Width - 40, box.Y + 60).ConfigureAwait(true);
    }
}
