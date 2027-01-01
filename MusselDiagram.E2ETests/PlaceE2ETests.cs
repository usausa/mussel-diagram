namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class PlaceE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
{
    private SamplePage? opened;

    public static TheoryData<string> Modes => ["server", "wasm"];

    private ILocator Nodes => opened!.View.Locator("g.mussel-diagram-node");

    private ILocator Star => opened!.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='star']");

    private ILocator Placing => opened!.Page.Locator(".mussel-diagram-palette-item[data-placing]");

    public async ValueTask DisposeAsync()
    {
        if (opened is not null)
        {
            await opened.DisposeAsync().ConfigureAwait(true);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task APressedItemIsPlacedWhereTheViewIsPressed(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await Expect(Nodes).ToHaveCountAsync(13);

        await Star.ClickAsync();
        await Expect(Placing).ToHaveCountAsync(1);
        await Expect(opened.View).ToHaveClassAsync(new Regex("mussel-diagram-placing"));
        await ClickAsync(200, 510);

        await Expect(Nodes).ToHaveCountAsync(14);
        await Expect(Placing).ToHaveCountAsync(0);
        var placed = await opened.View.Locator("g.mussel-diagram-node[data-selected]:has(> text.mussel-diagram-label[data-label='星 3'])").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        Assert.InRange(placed.X + (placed.Width / 2) - view.X, 190, 210);
        await ClickAsync(260, 540);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveCountAsync(0);
        await Expect(Nodes).ToHaveCountAsync(14);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ADragPlacesTheItemWithTheDraggedSize(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var groups = opened.View.Locator("g.mussel-diagram-group");
        var preview = opened.View.Locator("g.mussel-diagram-drop-preview");
        await Expect(groups).ToHaveCountAsync(4);

        await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='group']").ClickAsync();
        await DragAsync((330, 580), (110, 470));
        await AssertSizeAsync(preview.Locator("> :first-child"), 110, 470, 220, 110);
        await Expect(groups).ToHaveCountAsync(4);
        await opened.Page.Mouse.UpAsync();

        await Expect(groups).ToHaveCountAsync(5);
        await Expect(preview).ToHaveCountAsync(0);
        await Expect(Placing).ToHaveCountAsync(0);
        await AssertSizeAsync(opened.View.Locator("g.mussel-diagram-group[data-selected] > .mussel-diagram-shape"), 110, 470, 220, 110);
        await opened.Page.Keyboard.PressAsync("Control+z");
        await Expect(groups).ToHaveCountAsync(4);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task EscapeEndsOnlyTheDragOfThePlaceTool(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await Expect(Nodes).ToHaveCountAsync(13);

        await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='rectangle']").ClickAsync();
        await DragAsync((110, 470), (330, 580));
        await opened.Page.Keyboard.PressAsync("Escape");
        await opened.Page.Mouse.UpAsync();
        await Expect(Placing).ToHaveCountAsync(1);
        await Expect(Nodes).ToHaveCountAsync(13);

        await ClickAsync(220, 520);
        await Expect(Nodes).ToHaveCountAsync(14);
        await AssertSizeAsync(opened.View.Locator("g.mussel-diagram-node[data-selected] > .mussel-diagram-shape"), 150, 490, 140, 60);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ADragPlacesAnItemThatKeepsItsSizeWhereItIsReleased(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var selected = opened.View.Locator("g.mussel-diagram-node[data-selected] > .mussel-diagram-shape");
        await Expect(Nodes).ToHaveCountAsync(13);

        await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-item]").ClickAsync();
        await DragAsync((60, 470), (220, 530));
        await opened.Page.Mouse.UpAsync();
        await Expect(Nodes).ToHaveCountAsync(15);
        await AssertSizeAsync(opened.View.Locator("g.mussel-diagram-node:has(> text.mussel-diagram-label[data-label='手順 1']) > .mussel-diagram-shape"), 90, 500, 100, 60);

        await opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-type='pin']").ClickAsync();
        await DragAsync((21, 300), (100, 380));
        await opened.Page.Mouse.UpAsync();
        await Expect(Nodes).ToHaveCountAsync(16);
        await AssertSizeAsync(selected, 76, 356, 48, 48);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task CtrlKeepsPlacingAndEscapeEndsIt(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await Expect(Nodes).ToHaveCountAsync(13);

        await Star.ClickAsync();
        await opened.Page.Keyboard.DownAsync("Control");
        await ClickAsync(200, 510);
        await Expect(Nodes).ToHaveCountAsync(14);
        await opened.Page.Keyboard.UpAsync("Control");
        await Expect(Placing).ToHaveCountAsync(2);

        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(Placing).ToHaveCountAsync(0);
        await ClickAsync(260, 540);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-selected]")).ToHaveCountAsync(0);
        await Expect(Nodes).ToHaveCountAsync(14);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task PressingTheItemAgainEndsPlacing(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);

        await Star.ClickAsync();
        await Expect(Placing).ToHaveCountAsync(1);
        await Star.ClickAsync();
        await Expect(Placing).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheToolbarFollowsTheToolWhilePlacing(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var select = opened.Page.Locator("[data-tool='box-select']");
        await Expect(select).ToHaveAttributeAsync("aria-pressed", "true");

        await Star.ClickAsync();
        await Expect(select).ToHaveAttributeAsync("aria-pressed", "false");
        await ClickAsync(200, 510);

        await Expect(Nodes).ToHaveCountAsync(14);
        await Expect(select).ToHaveAttributeAsync("aria-pressed", "true");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ALockedToolKeepsPlacing(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var toolLock = opened.Page.Locator("[data-action='lock-tool']");
        await toolLock.ClickAsync();
        await Expect(toolLock).ToHaveAttributeAsync("aria-pressed", "true");

        await Star.ClickAsync();
        await Expect(opened.Page.Locator("[data-tool='box-select']")).ToHaveAttributeAsync("aria-pressed", "false");
        await ClickAsync(200, 510);
        await Expect(Nodes).ToHaveCountAsync(14);
        await ClickAsync(320, 510);
        await Expect(Nodes).ToHaveCountAsync(15);

        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(Placing).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ARegisteredSelectionIsPlacedFromThePalette(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var register = opened.Page.Locator("[data-action='register-item']");
        var items = opened.Page.Locator(".mussel-diagram-palette-item[data-mussel-item]");
        await Expect(items).ToHaveCountAsync(1);
        await Expect(register).ToBeDisabledAsync();
        var star = await opened.View.Locator("g.mussel-diagram-node[data-id='star1'] > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The star is not shown.");
        await opened.Page.Mouse.ClickAsync(star.X + (star.Width / 2), star.Y + (star.Height / 2));

        await register.ClickAsync();
        await Expect(items).ToHaveCountAsync(2);
        await items.Nth(1).ClickAsync();
        await ClickAsync(200, 510);

        await Expect(Nodes).ToHaveCountAsync(14);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-type='star'][data-selected]:not([data-id='star1'])")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task DroppedImagesAndTextBecomeNodesAndOtherFilesAreRefused(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var picture = opened.View.Locator("g.mussel-diagram-node[data-type='picture']");
        var cards = opened.View.Locator("g.mussel-diagram-node[data-type='card']");
        await Expect(cards).ToHaveCountAsync(1);

        await DropAsync("image");
        await Expect(picture).ToHaveCountAsync(1);
        await Expect(picture.Locator("image")).ToHaveAttributeAsync("href", new Regex("^data:image/png;base64,"));
        await Expect(picture.Locator("text.mussel-diagram-label[data-label='photo.png']")).ToHaveCountAsync(1);

        await DropAsync("url");
        await Expect(cards).ToHaveCountAsync(2);

        await DropAsync("file");
        await Expect(opened.Page.Locator(".mud-alert")).ToContainTextAsync("画像以外のファイルは配置できません。");
        await Expect(Nodes).ToHaveCountAsync(15);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task RestingOnAnItemShowsALargePreviewBesideThePalette(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var preview = opened.Page.Locator(".mussel-diagram-palette-preview");

        await Star.HoverAsync();
        await Expect(preview.Locator("g.mussel-diagram-node")).ToBeVisibleAsync();
        var palette = await opened.Page.Locator(".mussel-diagram-palette").BoundingBoxAsync() ?? throw new InvalidOperationException("The palette is not shown.");
        var box = await preview.BoundingBoxAsync() ?? throw new InvalidOperationException("The preview is not shown.");
        Assert.True(box.X >= palette.X + palette.Width);

        await opened.Page.Mouse.MoveAsync(box.X + 400, box.Y + 200);
        await Expect(preview).ToBeHiddenAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ThePreviewStaysBelowTheItemWhenThePaletteHasNoRoomBeside(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await opened.Page.SetViewportSizeAsync(700, 900);
        var preview = opened.Page.Locator(".mussel-diagram-palette-preview");
        await Star.ScrollIntoViewIfNeededAsync();
        await Task.Delay(200, TestContext.Current.CancellationToken);

        await Star.HoverAsync();
        await Expect(preview.Locator("g.mussel-diagram-node")).ToBeVisibleAsync();
        var item = await Star.BoundingBoxAsync() ?? throw new InvalidOperationException("The item is not shown.");
        var box = await preview.BoundingBoxAsync() ?? throw new InvalidOperationException("The preview is not shown.");
        Assert.True(box.Y >= item.Y + item.Height);
        var hides = await preview.EvaluateAsync<int>("preview => new Promise(resolve => { let hides = 0; new MutationObserver(() => { hides += preview.checkVisibility() ? 0 : 1; }).observe(preview, { attributes: true }); setTimeout(() => resolve(hides), 1200); })");
        Assert.Equal(0, hides);
        await Expect(preview).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AltTurnsTheSnapOfThePlaceToolOffAndOnWithoutAMove(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var preview = opened.View.Locator("g.mussel-diagram-drop-preview");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        await Star.ClickAsync();
        await opened.Page.Mouse.MoveAsync(view.X + 124, view.Y + 524, new() { Steps = 5 });
        await Expect(preview).ToHaveCountAsync(1);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var snapped = await preview.InnerHTMLAsync();

        await opened.Page.Keyboard.DownAsync("Alt");
        await Expect(preview).Not.ToHaveJSPropertyAsync("innerHTML", snapped);
        await opened.Page.Keyboard.UpAsync("Alt");
        await Expect(preview).ToHaveJSPropertyAsync("innerHTML", snapped);
        await opened.Page.Keyboard.PressAsync("Escape");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AltTurnsTheSnapOfADraggedItemOffAndOnWithoutAMove(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var preview = opened.View.Locator("g.mussel-diagram-drop-preview");
        var item = await Star.BoundingBoxAsync() ?? throw new InvalidOperationException("The item is not shown.");
        var view = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        await opened.Page.Mouse.MoveAsync(item.X + 20, item.Y + (item.Height / 2));
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(view.X + 124, view.Y + 524, new() { Steps = 5 });
        await Expect(preview).ToHaveCountAsync(1);
        var snapped = await preview.InnerHTMLAsync();

        await opened.Page.Keyboard.DownAsync("Alt");
        await Expect(preview).Not.ToHaveJSPropertyAsync("innerHTML", snapped);
        await opened.Page.Keyboard.UpAsync("Alt");
        await Expect(preview).ToHaveJSPropertyAsync("innerHTML", snapped);
        await opened.Page.Keyboard.PressAsync("Escape");
        await opened.Page.Mouse.UpAsync();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheDraggedIconShowsAboveAModalDialog(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        await opened.Page.EvaluateAsync(
            """
            () => {
                const dialog = document.createElement('dialog');
                dialog.style.cssText = 'width: 1200px; height: 800px; max-width: none; max-height: none; padding: 0;';
                document.body.append(dialog);
                dialog.append(document.querySelector('.diagram-page'));
                dialog.showModal();
                document.querySelector(".mussel-diagram-palette-item[data-mussel-type='star']").style.color = 'rgb(10, 20, 30)';
            }
            """);
        var box = await Star.BoundingBoxAsync() ?? throw new InvalidOperationException("The item is not shown.");
        var x = box.X + 60;
        var y = box.Y + (box.Height / 2) + 40;

        await opened.Page.Mouse.MoveAsync(box.X + 20, box.Y + (box.Height / 2));
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(x, y, new() { Steps = 5 });

        var ghost = opened.Page.Locator(".mussel-diagram-drag-ghost");
        await Expect(ghost).ToHaveCSSAsync("color", "rgb(10, 20, 30)");
        var clip = new PageScreenshotOptions { Clip = new() { X = x - 20, Y = y - 20, Width = 40, Height = 40 } };
        var shown = await opened.Page.ScreenshotAsync(clip);
        await ghost.EvaluateAsync("ghost => { ghost.style.visibility = 'hidden'; }");
        var hidden = await opened.Page.ScreenshotAsync(clip);
        await opened.Page.Mouse.UpAsync();
        Assert.NotEqual(hidden, shown);
    }

    private async Task DropAsync(string kind) =>
        await opened!.View.EvaluateAsync(
            """
            async (view, kind) => {
                const data = new DataTransfer();
                if (kind === 'image') {
                    const canvas = document.createElement('canvas');
                    canvas.width = 40;
                    canvas.height = 20;
                    const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
                    data.items.add(new File([blob], 'photo.png', { type: 'image/png' }));
                } else if (kind === 'url') {
                    data.setData('text/uri-list', 'https://example.com/page');
                } else {
                    data.items.add(new File(['text'], 'note.txt', { type: 'text/plain' }));
                }
                const box = view.getBoundingClientRect();
                const init = { bubbles: true, cancelable: true, dataTransfer: data, clientX: box.x + 200, clientY: box.y + 510 };
                const target = document.elementFromPoint(init.clientX, init.clientY);
                for (const name of ['dragenter', 'dragover', 'drop']) {
                    target.dispatchEvent(new DragEvent(name, init));
                }
            }
            """,
            kind).ConfigureAwait(true);

    private async Task DragAsync((float X, float Y) from, (float X, float Y) to)
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await opened.Page.Mouse.MoveAsync(box.X + from.X, box.Y + from.Y).ConfigureAwait(true);
        await opened.Page.Mouse.DownAsync().ConfigureAwait(true);
        await opened.Page.Mouse.MoveAsync(box.X + to.X, box.Y + to.Y, new() { Steps = 5 }).ConfigureAwait(true);
    }

    private async Task AssertSizeAsync(ILocator shape, double x, double y, double width, double height)
    {
        await Expect(shape).ToHaveCountAsync(1).ConfigureAwait(true);
        var view = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        var box = await shape.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The shape is not shown.");
        Assert.InRange(box.X - view.X, x - 8, x + 8);
        Assert.InRange(box.Y - view.Y, y - 8, y + 8);
        Assert.InRange(box.Width, width - 12, width + 12);
        Assert.InRange(box.Height, height - 12, height + 12);
    }

    private async Task ClickAsync(float x, float y)
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + x, box.Y + y).ConfigureAwait(true);
    }
}
