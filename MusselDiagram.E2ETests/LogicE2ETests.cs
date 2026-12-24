namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class LogicE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private static readonly string[] Terminals = ["a", "b", "c", "s", "c-out"];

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
    public async Task PressingAnInputSwitchesTheSignals(string mode)
    {
        await OpenAsync(mode);
        var wire = opened!.View.Locator("g.mussel-diagram-link[data-id='b-in']");
        await ExpectValuesAsync("10101");
        await Expect(wire).Not.ToHaveAttributeAsync("style", new Regex("override-stroke"));

        await ClickAsync(58, 160);
        await ExpectValuesAsync("11111");
        await Expect(wire).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-override-stroke: var\\(--example-green-stroke\\);"));
        await ClickAsync(58, 60);
        await ExpectValuesAsync("01101");
        await ClickAsync(58, 260);
        await ExpectValuesAsync("01010");
        await ClickAsync(58, 160);
        await ExpectValuesAsync("00000");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task MovingAnInputKeepsItsValue(string mode)
    {
        await OpenAsync(mode);

        await DragAsync(58, 60, 58, 20, null);

        await Expect(opened!.View.Locator("g.mussel-diagram-node[data-id='a']")).ToHaveAttributeAsync("transform", "translate(40,2)");
        await ExpectValuesAsync("10101");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnInputWithoutAWireReadsAsZero(string mode)
    {
        await OpenAsync(mode);

        await ClickAsync(130, 60);
        await Expect(opened!.View.Locator("g.mussel-diagram-link[data-id='a-in'][data-selected]")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Delete");
        await ExpectValuesAsync("10110");

        await opened.Page.Locator("[data-action='undo']").ClickAsync();
        await ExpectValuesAsync("10101");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AWirePulledFromAJunctionCarriesItsSignal(string mode)
    {
        await OpenAsync(mode);
        var mouse = opened!.Page.Mouse;
        var nodes = opened.View.Locator("g.mussel-diagram-node");
        var item = await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='output']").BoundingBoxAsync() ?? throw new InvalidOperationException("The output is not in the palette.");
        var (dropX, dropY) = await opened.PointAsync(720, 400);
        await mouse.MoveAsync(item.X + (item.Width / 2), item.Y + (item.Height / 2));
        await mouse.DownAsync();
        await mouse.MoveAsync(dropX, dropY, new() { Steps = 10 });
        await mouse.UpAsync();
        await Expect(nodes).ToHaveCountAsync(15);
        await Expect(nodes.Last).ToHaveAttributeAsync("transform", "translate(702,382)");

        var (junctionX, junctionY) = await opened.PointAsync(410, 260);
        await mouse.MoveAsync(junctionX, junctionY);
        await DragAsync(410, 264, 702, 400, null);

        await Expect(opened.View.Locator("g.mussel-diagram-link")).ToHaveCountAsync(17);
        var value = opened.View.Locator($".mussel-diagram-badge-set[data-for='{await nodes.Last.GetAttributeAsync("data-id")}'] text");
        await Expect(value).ToHaveTextAsync("1");
        await ClickAsync(58, 260);
        await Expect(value).ToHaveTextAsync("0");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task WiresJumpOverTheWiresTheyCross(string mode)
    {
        await OpenAsync(mode);
        await ExpectLineAsync("b-half", "M120,156L120,80L175,80A5,5 0 0 1 185,80L220,80");
        await ExpectLineAsync("half-carry", "M340,74L340,240L405,240A5,5 0 0 1 415,240L460,240");
        await ExpectLineAsync("a-carry", "M180,64L180,340L460,340");
        await ExpectLineAsync("c-in", "M76,260L115,260A5,5 0 0 1 125,260L175,260A5,5 0 0 1 185,260L406,260");

        await DragAsync(58, 260, 58, 280, () => ExpectLineAsync("c-in", "M76,280L240,280L240,260L406,260"));

        await ExpectLineAsync("c-in", "M76,280L115,280A5,5 0 0 1 125,280L175,280A5,5 0 0 1 185,280L240,280L240,260L406,260");
        await Expect(opened!.View.Locator("g.mussel-diagram-link[data-id='c-in'] > .mussel-diagram-link-hit")).ToHaveAttributeAsync("d", "M76,280L240,280L240,260L406,260");
    }

    private async Task OpenAsync(string mode)
    {
        opened = await app.OpenAsync("logic", mode).ConfigureAwait(true);
        await Expect(opened.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport")).Not.ToHaveAttributeAsync("transform", "translate(0,0) scale(1)").ConfigureAwait(true);
    }

    private async Task ExpectValuesAsync(string values)
    {
        foreach (var (id, value) in Terminals.Zip(values))
        {
            await Expect(opened!.View.Locator($".mussel-diagram-badge-set[data-for='{id}'] text")).ToHaveTextAsync(value.ToString()).ConfigureAwait(true);
        }
    }

    private Task ExpectLineAsync(string id, string route) =>
        Expect(opened!.View.Locator($"g.mussel-diagram-link[data-id='{id}'] > .mussel-diagram-link-line")).ToHaveAttributeAsync("d", route);

    private async Task ClickAsync(double x, double y)
    {
        var (pageX, pageY) = await opened!.PointAsync(x, y).ConfigureAwait(true);
        await opened.Page.Mouse.ClickAsync(pageX, pageY).ConfigureAwait(true);
    }

    private async Task DragAsync(double x, double y, double toX, double toY, Func<Task>? beforeRelease)
    {
        var mouse = opened!.Page.Mouse;
        var (startX, startY) = await opened.PointAsync(x, y).ConfigureAwait(true);
        var (endX, endY) = await opened.PointAsync(toX, toY).ConfigureAwait(true);
        await mouse.MoveAsync(startX, startY).ConfigureAwait(true);
        await mouse.DownAsync().ConfigureAwait(true);
        await mouse.MoveAsync(endX, endY, new() { Steps = 10 }).ConfigureAwait(true);
        if (beforeRelease is not null)
        {
            await beforeRelease().ConfigureAwait(true);
        }

        await mouse.UpAsync().ConfigureAwait(true);
    }
}
