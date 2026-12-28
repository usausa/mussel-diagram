namespace MusselDiagram.E2ETests;

using static Microsoft.Playwright.Assertions;

[Collection(nameof(ClipboardGroup))]
public sealed class ClipboardE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task ACopyIsWrittenToTheOsAndPastedInAnotherTab(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await opened.Page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await ClearAsync(opened.Page);
        await CopyAsync(opened.Page);
        await opened.Page.WaitForFunctionAsync(
            """
            async () => {
                const [item] = await navigator.clipboard.read();
                if (!item?.types.includes('text/html')) {
                    return false;
                }
                const html = await (await item.getType('text/html')).text();
                const text = await (await item.getType('text/plain')).text();
                return html.includes('data-mussel-diagram') && (text === '星 1');
            }
            """);

        var other = await opened.Page.Context.NewPageAsync();
        await other.GotoAsync(opened.Page.Url);
        await other.BringToFrontAsync();
        var view = other.Locator(".mussel-diagram[data-attached]");
        var nodes = view.Locator("g.mussel-diagram-node");
        await Expect(nodes).ToHaveCountAsync(13);
        await ClickAsync(other, 200, 510);
        await other.Keyboard.PressAsync("Control+V");

        await Expect(nodes).ToHaveCountAsync(14);
        await Expect(view.Locator("g.mussel-diagram-node[data-selected] > text.mussel-diagram-label[data-label='星 1']")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task APasteFromTheToolbarReadsTheOsOrFallsBackToTheView(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var nodes = opened.View.Locator("g.mussel-diagram-node");
        await CopyAsync(opened.Page);
        await opened.Page.Locator("[data-action='paste']").ClickAsync();
        await Expect(nodes).ToHaveCountAsync(14);

        await opened.Page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await opened.Page.Locator("[data-action='copy']").ClickAsync();
        await opened.Page.Locator("[data-action='paste']").ClickAsync();
        await Expect(nodes).ToHaveCountAsync(15);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheMenuCopiesTheSelectionAsAnImage(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await opened.Page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await ClearAsync(opened.Page);
        var star = await opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The star is not shown.");
        await opened.Page.Mouse.ClickAsync(star.X + (star.Width / 2), star.Y + (star.Height / 2), new() { Button = MouseButton.Right });

        await opened.Page.Locator(".mud-popover-open .diagram-menu [data-command='CopyImage']").ClickAsync();

        await opened.Page.WaitForFunctionAsync(
            """
            async () => {
                const [item] = await navigator.clipboard.read();
                if (!item?.types.includes('image/png')) {
                    return false;
                }
                const image = await createImageBitmap(await item.getType('image/png'));
                return (image.width > 20) && (image.width < 200) && (image.height > 20) && (image.height < 200);
            }
            """);
    }

    private static async Task ClearAsync(IPage page) =>
        await page.EvaluateAsync("() => navigator.clipboard.writeText('')").ConfigureAwait(true);

    private static async Task CopyAsync(IPage page)
    {
        await ClickAsync(page, 250, 170).ConfigureAwait(true);
        await Expect(page.Locator("g.mussel-diagram-node[data-id='star1'][data-selected]")).ToHaveCountAsync(1).ConfigureAwait(true);
        await page.Keyboard.PressAsync("Control+C").ConfigureAwait(true);
    }

    private static async Task ClickAsync(IPage page, float x, float y)
    {
        var box = await page.Locator(".mussel-diagram").BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await page.Mouse.ClickAsync(box.X + x, box.Y + y).ConfigureAwait(true);
    }
}
