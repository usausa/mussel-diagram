namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class KeyboardE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task ArrowKeysStepAlongTheGridAndCommitOnceAfterTheLastPress(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var star = Node("star1");
        await WatchAsync(false);
        await ClickAsync(250, 170);
        await Expect(star).ToHaveAttributeAsync("data-selected", string.Empty);

        await page.Keyboard.PressAsync("ArrowRight");
        await Expect(star).ToHaveAttributeAsync("transform", "translate(236,146)");
        await page.Keyboard.PressAsync("Shift+ArrowDown");
        await Expect(star).ToHaveAttributeAsync("transform", "translate(236,196)");
        await page.Keyboard.PressAsync("Alt+ArrowLeft");
        await Expect(star).ToHaveAttributeAsync("transform", "translate(235,196)");
        Assert.True(await PreventedAsync());
        Assert.Equal("[]", await CommitsAsync());

        await page.WaitForFunctionAsync("() => window.commits.length > 0");
        await page.WaitForTimeoutAsync(600);
        Assert.Equal("""[[["star1"],9,50,null,0]]""", await CommitsAsync());
        await Expect(star).ToHaveAttributeAsync("transform", "translate(235,196)");
        await page.Keyboard.PressAsync("Control+Z");
        await Expect(star).ToHaveAttributeAsync("transform", "translate(226,146)");
    }

    [Fact]
    public async Task GuidesShowOnlyWhenAKeyMoveLinesUpExactlyAndNotWithAlt()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var star = Node("star1");
        var guides = opened.View.Locator(".mussel-diagram-overlay line.mussel-diagram-guide");
        await WatchAsync(false);
        await ClickAsync(250, 170);

        await page.Keyboard.PressAsync("ArrowRight");
        await Expect(star).ToHaveAttributeAsync("transform", "translate(236,146)");
        Assert.Equal(0, await guides.CountAsync());
        await page.Keyboard.PressAsync("ArrowLeft");
        await Expect(star).ToHaveAttributeAsync("transform", "translate(226,146)");
        await Expect(guides.First).ToBeAttachedAsync();
        await page.Keyboard.PressAsync("Alt+ArrowRight");
        await page.Keyboard.PressAsync("Alt+ArrowLeft");
        await Expect(star).ToHaveAttributeAsync("transform", "translate(226,146)");
        Assert.Equal(0, await guides.CountAsync());

        await page.WaitForTimeoutAsync(700);
        Assert.Equal("[]", await CommitsAsync());
    }

    [Fact]
    public async Task AKeyMoveTheAppRefusesGoesBackAndTellsWhy()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var pin = Node("pin");
        await WatchAsync(false);
        await ClickAsync(70, 180);
        await Expect(pin).ToHaveAttributeAsync("data-selected", string.Empty);

        await opened.Page.Keyboard.PressAsync("ArrowDown");
        await Expect(pin).ToHaveAttributeAsync("transform", "translate(46,166)");

        await Expect(opened.View.Locator(".mussel-diagram-reason")).ToHaveTextAsync("ピンは移動できません");
        await Expect(pin).ToHaveAttributeAsync("transform", "translate(46,156)");
        Assert.Equal("""[[["pin"],0,10,null,0]]""", await CommitsAsync());
    }

    [Fact]
    public async Task ANodeOnAFrameSlidesAlongItsSideAndStopsAtTheCorner()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var gate = Node("gate");
        await WatchAsync(false);
        await ClickAsync(460, 60);
        await Expect(gate).ToHaveAttributeAsync("data-selected", string.Empty);
        await page.EvaluateAsync("() => { window.keyMoveWait = 60000; }");

        await page.Keyboard.PressAsync("ArrowDown");
        Assert.True(await PreventedAsync());
        await page.Keyboard.PressAsync("ArrowLeft");
        await Expect(gate).ToHaveAttributeAsync("transform", "translate(426,36)");
        for (var i = 0; i < 6; i++)
        {
            await page.Keyboard.PressAsync("Shift+ArrowLeft");
        }

        await page.EvaluateAsync("() => { window.keyMoveWait = 1500; }");
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await Expect(gate).ToHaveAttributeAsync("transform", "translate(136,36)");
        await page.WaitForFunctionAsync("() => window.commits.length > 0");
        Assert.Equal("""[[["gate"],-300,0,"top",0]]""", await CommitsAsync());
        await page.WaitForTimeoutAsync(300);
        await Expect(gate).ToHaveAttributeAsync("transform", "translate(136,36)");
    }

    [Fact]
    public async Task TreeChildrenFollowAKeyMove()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        await WatchAsync(false);
        await ClickAsync(490, 474);
        await Expect(Node("root")).ToHaveAttributeAsync("data-selected", string.Empty);

        await opened.Page.Keyboard.PressAsync("ArrowRight");
        await Expect(Node("root")).ToHaveAttributeAsync("transform", "translate(460,458)");
        await Expect(Node("child1")).ToHaveAttributeAsync("transform", "translate(410,540)");
        await Expect(Node("child2")).ToHaveAttributeAsync("transform", "translate(510,540)");

        await opened.Page.WaitForFunctionAsync("() => window.commits.length > 0");
        Assert.Equal("""[[["root"],10,0,null,0]]""", await CommitsAsync());
        await opened.Page.WaitForTimeoutAsync(300);
        await Expect(Node("child2")).ToHaveAttributeAsync("transform", "translate(510,540)");
    }

    [Fact]
    public async Task KeysTheDiagramDoesNotUseReachTheAppWithoutScrollingThePage()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var rect = Node("rect");
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='pin-star1']");
        await WatchAsync(false);
        await MakeThePageTallAsync();

        await ClickAsync(800, 50);
        await Expect(opened.Sink).ToBeFocusedAsync();
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
        await ExpectNoScrollAsync("PageDown", "PageUp", "Home", "End", "Control+Home", "Control+End", "ArrowDown", "ArrowRight");
        await page.Keyboard.PressAsync("Alt+ArrowLeft");
        Assert.False(await PreventedAsync());
        await page.Keyboard.PressAsync("Alt+ArrowUp");
        Assert.False(await PreventedAsync());

        await ClickAsync(200, 180);
        await Expect(link).ToHaveAttributeAsync("data-selected", string.Empty);
        await ExpectNoScrollAsync("ArrowUp", "ArrowRight");

        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", false);
        await ExpectNoScrollAsync("PageDown", "PageUp", "Home", "End", "Control+Home", "Control+End");
        await page.Keyboard.PressAsync("Control+L");
        await Expect(rect).ToHaveClassAsync(new Regex("mussel-diagram-locked"));
        await Expect(opened.View.Locator(".mussel-diagram-handle[data-id='rect']")).ToHaveCountAsync(0);
        await ExpectNoScrollAsync("ArrowDown", "ArrowRight");
        await page.Keyboard.PressAsync("Alt+ArrowLeft");
        Assert.True(await PreventedAsync());
        await page.Keyboard.PressAsync("Alt+Shift+ArrowLeft");
        Assert.False(await PreventedAsync());
        await Expect(rect).ToHaveAttributeAsync("transform", "translate(330,160)");
        await page.WaitForTimeoutAsync(500);
        Assert.Equal("[]", await CommitsAsync());
    }

    [Fact]
    public async Task ABusMovesOnlySideways()
    {
        opened = await app.OpenAsync("electric", "server");
        var page = opened.Page;
        var bus = Node("lv-bus1");
        await WatchAsync(false);
        var box = await bus.BoundingBoxAsync() ?? throw new InvalidOperationException("The bus is not shown.");
        await page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await Expect(bus).ToHaveAttributeAsync("data-selected", string.Empty);
        var start = await bus.GetAttributeAsync("transform") ?? string.Empty;

        await page.Keyboard.PressAsync("ArrowDown");
        Assert.True(await PreventedAsync());
        await Expect(bus).ToHaveAttributeAsync("transform", start);
        await page.Keyboard.PressAsync("ArrowRight");
        Assert.True(await PreventedAsync());
        await Expect(bus).Not.ToHaveAttributeAsync("transform", start);
    }

    [Fact]
    public async Task ALaneThatItsPoolArrangesDoesNotMoveByKeys()
    {
        opened = await app.OpenAsync("flow", "server");
        var page = opened.Page;
        var lane = opened.View.Locator("g.mussel-diagram-group[data-id='approver']");
        await WatchAsync(false);
        var box = await lane.BoundingBoxAsync() ?? throw new InvalidOperationException("The lane is not shown.");
        await page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + 12);
        await Expect(lane).ToHaveAttributeAsync("data-selected", string.Empty);
        var start = await lane.GetAttributeAsync("transform") ?? string.Empty;

        await page.Keyboard.PressAsync("ArrowRight");
        Assert.True(await PreventedAsync());
        await Expect(lane).ToHaveAttributeAsync("transform", start);
    }

    [Fact]
    public async Task AStayingNodeStopsAtTheInsideEdgeOfItsParent()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const type of Array.isArray(item.types) ? item.types : []) { if (type.name === 'star') { type.stay = true; } } }");
        var page = opened.Page;
        var star = Node("star1");
        await WatchAsync(false);
        await ClickAsync(250, 170);

        await opened.Sink.EvaluateAsync(
            """
            (sink) => {
                for (const key of ['ArrowLeft', 'ArrowLeft', 'ArrowUp']) {
                    sink.dispatchEvent(new KeyboardEvent('keydown', { key, shiftKey: true, bubbles: true, cancelable: true }));
                }
            }
            """);
        await Expect(star).ToHaveAttributeAsync("transform", "translate(200,140)");

        await page.WaitForFunctionAsync("() => window.commits.length > 0");
        Assert.Equal("""[[["star1"],-26,-6,null,0]]""", await CommitsAsync());
    }

    [Fact]
    public async Task ArrowKeysWaitForTheAnswerInWaitMode()
    {
        opened = await app.OpenAsync("?wait=true", "server");
        var page = opened.Page;
        var star = Node("star1");
        await WatchAsync(true);
        await ClickAsync(250, 170);

        await page.Keyboard.PressAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await page.Keyboard.PressAsync("ArrowRight");
        Assert.True(await PreventedAsync());
        await Expect(star).ToHaveAttributeAsync("transform", new Regex(@"^translate\(236,146\) ?$"));

        await page.EvaluateAsync("() => window.holds.shift()()");
        await Expect(star).Not.ToHaveAttributeAsync("data-pending", string.Empty);
        await page.Keyboard.PressAsync("ArrowRight");
        await Expect(star).ToHaveAttributeAsync("transform", new Regex(@"^translate\(246,146\) ?$"));
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await page.EvaluateAsync("() => window.holds.shift()()");
        await Expect(star).Not.ToHaveAttributeAsync("data-pending", string.Empty);
        Assert.Equal("""[[["star1"],10,0,null,0],[["star1"],10,0,null,0]]""", await CommitsAsync());
    }

    [Fact]
    public async Task AKeyMoveWhileTheLastOneAwaitsItsAnswerIsKept()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var star = Node("star1");
        await WatchAsync(true);
        await ClickAsync(250, 170);

        await page.Keyboard.PressAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await page.Keyboard.PressAsync("ArrowRight");
        await Expect(star).ToHaveAttributeAsync("transform", new Regex(@"^translate\(246,146\) ?$"));
        await page.WaitForTimeoutAsync(600);
        await page.EvaluateAsync("() => window.holds.shift()()");
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await page.EvaluateAsync("() => window.holds.shift()()");

        await page.WaitForTimeoutAsync(500);
        await Expect(star).ToHaveAttributeAsync("transform", "translate(246,146)");
        Assert.Equal(0, await opened.View.Locator(".mussel-diagram-reason").CountAsync());
        Assert.Equal("""[[["star1"],10,0,null,0],[["star1"],10,0,null,0]]""", await CommitsAsync());
    }

    [Fact]
    public async Task AnotherKeyCommitsTheKeyMoveFirst()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var star = Node("star1");
        await WatchAsync(false);
        await ClickAsync(250, 170);

        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("Control+Z");

        await Expect(star).ToHaveAttributeAsync("transform", "translate(226,146)");
        await page.WaitForTimeoutAsync(600);
        await Expect(star).ToHaveAttributeAsync("transform", "translate(226,146)");
        Assert.Equal("""[[["star1"],10,0,null,0]]""", await CommitsAsync());
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TabGoesThroughTheElementsInReadingOrderWhileSomethingIsSelected(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await WatchAsync(false);
        await ClickAsync(250, 170);
        await ExpectSelectedAsync("star1");

        await page.Keyboard.PressAsync("Tab");
        await ExpectSelectedAsync("rect");
        Assert.True(await PreventedAsync());
        await page.Keyboard.PressAsync("Tab");
        await ExpectSelectedAsync("star2");
        await page.Keyboard.PressAsync("Tab");
        await ExpectSelectedAsync("diamond-star1");
        await page.Keyboard.PressAsync("Shift+Tab");
        await ExpectSelectedAsync("star2");
        Assert.True(await PreventedAsync());
        await Expect(opened.Sink).ToBeFocusedAsync();
    }

    [Fact]
    public async Task CommandArrowsOnAMacGoToTheNeighborAndStopTheBackKeyAtTheEdge()
    {
        opened = await OpenOnAMacAsync();
        await ClickAsync(250, 170);
        await ExpectSelectedAsync("star1");

        Assert.True(await PressAndSeeWhetherStoppedAsync("Meta+ArrowLeft"));
        await ExpectSelectedAsync("pin");
        Assert.True(await PressAndSeeWhetherStoppedAsync("Meta+ArrowLeft"));
        await ExpectSelectedAsync("pin");
        Assert.False(await PressAndSeeWhetherStoppedAsync("Control+ArrowLeft"));
        await ExpectSelectedAsync("pin");
        await Expect(Node("pin")).ToHaveAttributeAsync("transform", "translate(46,156)");
    }

    [Fact]
    public async Task OnAMacOptionAndCommandWithUpAndDownAreStoppedWhenTheDiagramDoesNotUseThem()
    {
        opened = await OpenOnAMacAsync();
        await ClickAsync(800, 50);
        await Expect(opened.Sink).ToBeFocusedAsync();

        Assert.True(await PressAndSeeWhetherStoppedAsync("Alt+ArrowUp"));
        Assert.True(await PressAndSeeWhetherStoppedAsync("Alt+ArrowDown"));
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        Assert.True(await PressAndSeeWhetherStoppedAsync("Meta+ArrowUp"));
        await ExpectSelectedAsync("gate");
        Assert.True(await PressAndSeeWhetherStoppedAsync("Meta+ArrowUp"));
        await ExpectSelectedAsync("gate");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheBackKeyIsStoppedWhileEditingOnlyOnWindows(bool mac)
    {
        opened = mac ? await OpenOnAMacAsync() : await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(380, 190);
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeFocusedAsync();

        Assert.Equal(!mac, await PressAndSeeWhetherStoppedAsync(mac ? "Meta+ArrowLeft" : "Alt+ArrowLeft"));
        Assert.Equal(!mac, await PressAndSeeWhetherStoppedAsync(mac ? "Meta+ArrowRight" : "Alt+ArrowRight"));
        await Expect(editor).ToBeFocusedAsync();
        await Expect(editor).ToHaveValueAsync("長方形");
        await ExpectSelectedAsync("rect");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheBackKeyIsStoppedOnTheSelectionButtonsAndInInputsOfTheView(bool mac)
    {
        opened = mac ? await OpenOnAMacAsync() : await app.OpenAsync(string.Empty, "server");
        var bar = opened.View.Locator(".mussel-diagram-selection-bar");
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await Expect(bar).ToBeVisibleAsync();
        await bar.EvaluateAsync("(bar) => { const button = document.createElement('button'); bar.append(button); button.focus(); }");

        Assert.True(await PressAndSeeWhetherStoppedAsync(mac ? "Meta+ArrowLeft" : "Alt+ArrowLeft"));
        Assert.True(await PressAndSeeWhetherStoppedAsync(mac ? "Meta+ArrowRight" : "Alt+ArrowRight"));
        await opened.View.EvaluateAsync("(view) => { const input = document.createElement('input'); view.append(input); input.focus(); }");
        Assert.Equal(!mac, await PressAndSeeWhetherStoppedAsync(mac ? "Meta+ArrowLeft" : "Alt+ArrowLeft"));
        Assert.Equal(!mac, await PressAndSeeWhetherStoppedAsync(mac ? "Meta+ArrowRight" : "Alt+ArrowRight"));
        await ExpectSelectedAsync("rect");
    }

    [Fact]
    public async Task KeysInAnInputOfTheViewAreLeftToTheInput()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var input = opened.View.Locator("input.probe");
        await WatchAsync(false);
        await opened.View.EvaluateAsync("(view) => { const input = document.createElement('input'); input.className = 'probe'; input.value = 'abc'; view.append(input); input.focus(); }");
        await Expect(input).ToBeFocusedAsync();

        foreach (var key in new[] { "Home", "ArrowLeft", "ArrowDown", "PageDown", "Control+Home", "End", "Space" })
        {
            await page.Keyboard.PressAsync(key);
            Assert.False(await PreventedAsync(), key);
        }

        await Expect(input).ToHaveValueAsync("abc ");
    }

    [Fact]
    public async Task OnAMacTheBackKeyIsLeftOnlyToInputsThatTakeText()
    {
        opened = await OpenOnAMacAsync();
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        string[] texts = ["<input>", "<input type='search'>", "<input type='url'>", "<input type='tel'>", "<input type='email'>", "<input type='password'>", "<input type='number'>", "<textarea></textarea>", "<div contenteditable='true'></div>"];
        string[] others = ["<input type='checkbox'>", "<input type='radio'>", "<input type='range'>", "<input type='date'>", "<input type='time'>", "<input type='datetime-local'>", "<input type='color'>", "<input type='button' value='b'>"];
        await opened.View.EvaluateAsync("(view, markup) => { const holder = document.createElement('div'); holder.className = 'probe'; holder.innerHTML = markup; view.append(holder); }", String.Concat(texts.Concat(others)));

        for (var i = 0; i < texts.Length + others.Length; i++)
        {
            await opened.View.EvaluateAsync("(view, i) => view.querySelector('.probe').children[i].focus()", i);
            Assert.Equal(i >= texts.Length, await PressAndSeeWhetherStoppedAsync("Meta+ArrowLeft"));
        }

        await ExpectSelectedAsync("rect");
    }

    [Fact]
    public async Task TabOnTheLastElementLetsTheFocusLeaveWithNothingSelected()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        await WatchAsync(false);
        await ClickAsync(640, 630);
        await ExpectSelectedAsync("card");

        await page.Keyboard.PressAsync("Tab");
        Assert.False(await PreventedAsync());
        await Expect(Selected()).ToHaveCountAsync(0);
        Assert.False(await FocusInViewAsync());

        await ClickAsync(70, 180);
        await ExpectSelectedAsync("pin");
        await page.Keyboard.PressAsync("Control+Shift+ArrowUp");
        await ExpectSelectedAsync("frame");
        await page.Keyboard.PressAsync("Shift+Tab");
        Assert.False(await PreventedAsync());
        await Expect(Selected()).ToHaveCountAsync(0);
        Assert.False(await FocusInViewAsync());

        await ClickAsync(800, 50);
        await Expect(opened.Sink).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Tab");
        Assert.False(await PreventedAsync());
        Assert.False(await FocusInViewAsync());
        await page.Keyboard.PressAsync("Shift+Tab");
        await Expect(opened.Sink).ToBeFocusedAsync();
        await Expect(Selected()).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?wait=true")]
    public async Task TabWhileEditingCommitsTheTextAndThenSelectsTheNextElement(string path)
    {
        opened = await app.OpenAsync(path, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(380, 190);
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Box");
        await page.Keyboard.PressAsync("Tab");

        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='rect'] > text.mussel-diagram-label[data-label='Box']")).ToHaveCountAsync(1);
        await ExpectSelectedAsync("star2");
        await Expect(opened.Sink).ToBeFocusedAsync();
    }

    [Fact]
    public async Task TabWhileEditingSelectsTheNextElementOnlyAfterTheAnswer()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(380, 190);
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.holds = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    return name === 'CommitTextAsync' ? new Promise((resolve) => window.holds.push(resolve)).then(() => invoke.call(this, name, ...args)) : invoke.call(this, name, ...args);
                };
            }
            """);
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Box");
        await page.Keyboard.PressAsync("Tab");

        await page.WaitForFunctionAsync("() => window.holds.length > 0");
        await page.WaitForTimeoutAsync(200);
        await ExpectSelectedAsync("rect");
        await page.EvaluateAsync("() => window.holds.forEach((resolve) => resolve())");
        await ExpectSelectedAsync("star2");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='rect'] > text.mussel-diagram-label[data-label='Box']")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task TabWhileEditingSelectsNothingNewWhenTheTextIsRejected()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(380, 190);
        await opened.RejectCallsAsync("CommitTextAsync");
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Box");
        await page.Keyboard.PressAsync("Tab");

        await page.WaitForFunctionAsync("() => window.rejected.length > 0");
        await page.WaitForTimeoutAsync(300);
        await ExpectSelectedAsync("rect");
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='rect'] > text.mussel-diagram-label[data-label='長方形']")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task TabWhileEditingTheLastElementCommitsTheTextAndLetsTheFocusLeave()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(640, 630);
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Last");
        await page.Keyboard.PressAsync("Tab");

        await Expect(editor).ToHaveCountAsync(0);
        await Expect(Selected()).ToHaveCountAsync(0);
        Assert.False(await FocusInViewAsync());
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='card'] text[data-slot='title']")).ToHaveTextAsync("Last");
    }

    [Fact]
    public async Task TabOnTheLastElementLetsTheFocusLeaveWhenTheAppChecksTheCommand()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const command of Array.isArray(item) ? item : []) { if (command && ((command.name === 'SelectNext') || (command.name === 'SelectPrevious'))) { command.local = false; command.appCanExecute = true; } } }");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await WatchAsync(false);
        await page.EvaluateAsync(
            """
            () => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.calling = 0;
                proto.invokeMethodAsync = function (...args) {
                    window.calling++;
                    const result = invoke.apply(this, args);
                    const done = () => setTimeout(() => window.calling--);
                    result.then(done, done);
                    return result;
                };
            }
            """);
        await ClickAsync(640, 630);
        await ExpectSelectedAsync("card");
        await page.WaitForFunctionAsync("() => window.calling === 0");

        await page.Keyboard.PressAsync("Shift+Tab");
        Assert.True(await PreventedAsync());
        await Expect(Node("card")).Not.ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(Selected()).ToHaveCountAsync(1);
        await page.WaitForFunctionAsync("() => window.calling === 0");
        await page.Keyboard.PressAsync("Tab");
        await ExpectSelectedAsync("card");
        await page.WaitForFunctionAsync("() => window.calling === 0");
        await page.Keyboard.PressAsync("Tab");
        Assert.False(await PreventedAsync());
        await Expect(Selected()).ToHaveCountAsync(0);
        Assert.False(await FocusInViewAsync());

        await ClickAsync(640, 630);
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Last");
        await page.WaitForFunctionAsync("() => window.calling === 0");
        await page.Keyboard.PressAsync("Tab");

        await Expect(editor).ToHaveCountAsync(0);
        await Expect(Selected()).ToHaveCountAsync(0);
        Assert.False(await FocusInViewAsync());
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='card'] text[data-slot='title']")).ToHaveTextAsync("Last");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task CtrlArrowsGoToALinkedElementFirstAndThenByPosition(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await WatchAsync(false);
        await ClickAsync(250, 170);

        await page.Keyboard.PressAsync("Control+ArrowRight");
        await ExpectSelectedAsync("triangle");
        Assert.True(await PreventedAsync());
        await page.Keyboard.PressAsync("Control+ArrowLeft");
        await ExpectSelectedAsync("star1");
        await page.Keyboard.PressAsync("Control+ArrowDown");
        await ExpectSelectedAsync("star2");

        await ClickAsync(380, 190);
        await page.Keyboard.PressAsync("Control+ArrowUp");
        await ExpectSelectedAsync("gate");
        await page.Keyboard.PressAsync("Control+ArrowUp");
        Assert.False(await PreventedAsync());
        await ExpectSelectedAsync("gate");

        await ClickAsync(800, 50);
        await Expect(Selected()).ToHaveCountAsync(0);
        await page.Keyboard.PressAsync("Control+ArrowLeft");
        Assert.True(await PreventedAsync());
        await ExpectSelectedAsync("star2");
    }

    [Fact]
    public async Task CtrlShiftArrowsGoAlongTreeLinksAndThenGroups()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        await WatchAsync(false);
        await ClickAsync(540, 556);
        await ExpectSelectedAsync("child2");

        await page.Keyboard.PressAsync("Control+Shift+ArrowUp");
        await ExpectSelectedAsync("root");
        await page.Keyboard.PressAsync("Control+Shift+ArrowUp");
        Assert.False(await PreventedAsync());
        await page.Keyboard.PressAsync("Control+Shift+ArrowDown");
        await ExpectSelectedAsync("child1");
        await page.Keyboard.PressAsync("Control+Shift+ArrowRight");
        await ExpectSelectedAsync("child2");
        await page.Keyboard.PressAsync("Control+Shift+ArrowRight");
        Assert.False(await PreventedAsync());
        await ExpectSelectedAsync("child2");

        await ClickAsync(250, 170);
        await page.Keyboard.PressAsync("Control+Shift+ArrowUp");
        await ExpectSelectedAsync("left");
        await page.Keyboard.PressAsync("Control+Shift+ArrowUp");
        await ExpectSelectedAsync("group");
        await page.Keyboard.PressAsync("Control+Shift+ArrowDown");
        await ExpectSelectedAsync("gate");
        await page.Keyboard.PressAsync("Control+Shift+ArrowRight");
        await ExpectSelectedAsync("left");

        await ClickAsync(200, 180);
        await ExpectSelectedAsync("pin-star1");
        await page.Keyboard.PressAsync("Control+Shift+ArrowUp");
        Assert.False(await PreventedAsync());
        await ExpectSelectedAsync("pin-star1");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task KeysBringTheSelectedElementIntoViewWithAMargin(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        await ClickAsync(600, 230);
        await ExpectSelectedAsync("triangle");
        await WheelAsync(400, 0, false, 1);
        var start = await ViewAsync();
        Assert.True((226 * start.Zoom) + start.X < 0);

        await page.Keyboard.PressAsync("Control+ArrowLeft");
        await ExpectSelectedAsync("star1");
        var shown = await ViewAsync();
        Assert.Equal(40, (226 * shown.Zoom) + shown.X, 3);
        Assert.Equal(start.Y, shown.Y);
        await page.Keyboard.PressAsync("Control+ArrowRight");
        await ExpectSelectedAsync("triangle");
        Assert.Equal(shown, await ViewAsync());
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnElementSelectedByKeysBeforeItIsDrawnIsMarkedOnceItIsDrawn(string mode)
    {
        opened = await OpenWithTheControllerAsync("large", mode);
        var page = opened.Page;
        await opened.View.FocusAsync();
        await page.Keyboard.PressAsync("Control+0");
        await page.WaitForFunctionAsync("() => { const c = window.diagramController; return c.canvas.querySelectorAll('g.mussel-diagram-node').length < c.table.boxes.size / 2; }");
        var ids = await page.EvaluateAsync<string[]>(
            """
            () => {
                const c = window.diagramController;
                const drawn = (id) => Boolean(c.canvas.querySelector(`[data-id="${CSS.escape(id)}"]`));
                for (const box of c.table.boxes.values()) {
                    const order = box.selectable && !drawn(box.id) ? c.table.tabOrder(box.id) : [];
                    const at = order.indexOf(box.id);
                    if ((at > 0) && !drawn(order[at - 1])) {
                        return [order[at - 1], box.id];
                    }
                }
                return [];
            }
            """);
        Assert.Equal(2, ids.Length);
        await page.EvaluateAsync("(id) => window.diagramController.setSelection([id])", ids[0]);
        await ExpectSelectedAsync(ids[0]);
        await opened.Sink.FocusAsync();

        await page.Keyboard.PressAsync("Tab");

        await ExpectSelectedAsync(ids[1]);
    }

    [Fact]
    public async Task TabWhileEditingBringsTheNextElementIntoViewAfterTheAnswer()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        await WheelAsync(200, 0, false, 1);
        var start = await ViewAsync();
        await ClickAsync((float)((380 * start.Zoom) + start.X), 190);
        await ExpectSelectedAsync("rect");
        await page.Keyboard.PressAsync("F2");
        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("Box");
        await page.Keyboard.PressAsync("Tab");

        await ExpectSelectedAsync("star2");
        var shown = await ViewAsync();
        Assert.Equal(40, (226 * shown.Zoom) + shown.X, 3);
        Assert.Equal(start.Y, shown.Y);
    }

    [Fact]
    public async Task AnElementLargerThanTheViewIsCenteredEvenWhileZooming()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        await ClickAsync(70, 180);
        await ExpectSelectedAsync("pin");

        await opened.View.EvaluateAsync(
            """
            (view) => {
                const rect = view.getBoundingClientRect();
                for (let i = 0; i < 6; i++) {
                    view.dispatchEvent(new WheelEvent('wheel', { deltaY: -400, ctrlKey: true, clientX: rect.left + 400, clientY: rect.top + 300, bubbles: true, cancelable: true }));
                }
                document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp', code: 'ArrowUp', ctrlKey: true, shiftKey: true, bubbles: true, cancelable: true }));
            }
            """);
        await ExpectSelectedAsync("frame");
        await page.WaitForTimeoutAsync(400);
        var view = await ViewAsync();
        Assert.True(760 * view.Zoom > view.Width);
        Assert.True(420 * view.Zoom > view.Height);
        Assert.Equal(view.Width / 2, (400 * view.Zoom) + view.X, 3);
        Assert.Equal(view.Height / 2, (230 * view.Zoom) + view.Y, 3);
    }

    [Fact]
    public async Task ArrowMovesKeepTheMovedElementInsideTheMargin()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var star = Node("star1");
        await ClickAsync(250, 170);
        await ExpectSelectedAsync("star1");
        await WheelAsync(160, 0, false, 1);
        var start = await ViewAsync();
        var left = (226 * start.Zoom) + start.X;
        Assert.InRange(left, 60, 70);

        for (var i = 1; i <= 4; i++)
        {
            await page.Keyboard.PressAsync("ArrowLeft");
            await Expect(star).ToHaveAttributeAsync("transform", $"translate({226 - (i * 10)},146)");
            var view = await ViewAsync();
            Assert.Equal(Math.Max(left - (i * 10), 40), ((226 - (i * 10)) * view.Zoom) + view.X, 3);
            Assert.Equal(start.Y, view.Y);
        }
    }

    [Fact]
    public async Task TheSinkKeepsItsTextSelectableInsideTheUnselectableView()
    {
        opened = await app.OpenAsync(string.Empty, "server");

        Assert.Equal("text", await opened.Sink.EvaluateAsync<string>("element => getComputedStyle(element).userSelect"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TypingStartsEditingTheSelectedElementWithWhatWasTyped(string mode)
    {
        opened = await app.OpenAsync(string.Empty, mode);
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await Expect(opened.Sink).ToBeFocusedAsync();
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", false);

        await page.Keyboard.TypeAsync("Box 2");
        await Expect(editor).ToHaveValueAsync("Box 2");
        await Expect(editor).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");

        await Expect(editor).ToHaveCountAsync(0);
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='Box 2']")).ToHaveCountAsync(1);
        await Expect(opened.Sink).ToBeFocusedAsync();
        await Expect(opened.Sink).ToHaveValueAsync(string.Empty);

        await ClickAsync(640, 630);
        await ExpectSelectedAsync("card");
        await page.Keyboard.TypeAsync("T");
        await Expect(editor).ToHaveValueAsync("T");
        await Expect(editor).ToHaveAttributeAsync("aria-label", "title");
        await page.Keyboard.PressAsync("Escape");
        await Expect(editor).ToHaveCountAsync(0);
        await Expect(Node("card").Locator("> text.mussel-diagram-label[data-label='T']")).ToHaveCountAsync(0);
        await Expect(opened.Sink).ToBeFocusedAsync();
    }

    [Fact]
    public async Task TypingOnALinkEditsItsFirstLabel()
    {
        opened = await app.OpenAsync("er", "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='items-order']");
        var name = link.Locator("> g.mussel-diagram-link-label[data-placement='middle'] text.mussel-diagram-label");
        var box = await name.BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not shown.");
        await page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await Expect(link).ToHaveAttributeAsync("data-selected", string.Empty);

        await page.Keyboard.TypeAsync("has");
        await Expect(editor).ToHaveValueAsync("has");
        await Expect(editor).ToHaveAttributeAsync("aria-label", "name");
        await page.Keyboard.PressAsync("Enter");

        await Expect(editor).ToHaveCountAsync(0);
        await Expect(name).ToHaveAttributeAsync("data-label", "has");
    }

    [Fact]
    public async Task TypingDoesNotStartWhereF2CannotEdit()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(800, 50);
        await Expect(opened.Sink).ToBeFocusedAsync();
        await Expect(opened.View).ToHaveCSSAsync("outline-style", "none");
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
        await page.EvaluateAsync("() => { window.focusMoves = 0; document.addEventListener('focusin', () => window.focusMoves++); }");
        await page.Keyboard.TypeAsync("ab");
        await Expect(opened.Sink).ToHaveValueAsync(string.Empty);
        await Expect(opened.View).ToHaveCSSAsync("outline-style", "solid");

        await page.Keyboard.PressAsync("Control+A");
        await Expect(Selected()).Not.ToHaveCountAsync(0);
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
        await page.Keyboard.TypeAsync("ab");
        await Expect(opened.Sink).ToHaveValueAsync(string.Empty);

        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await page.Keyboard.PressAsync("Space");
        await page.Keyboard.PressAsync("Shift+Space");
        await page.Keyboard.PressAsync("Shift+Enter");
        await Expect(opened.Sink).ToHaveValueAsync(string.Empty);
        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.View).ToHaveCSSAsync("outline-style", "solid");
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.focusMoves"));
    }

    [Fact]
    public async Task SpaceDoesNotStartTypingEvenWithoutPanning()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { if (item && (item.panEnabled === true)) { item.panEnabled = false; } }");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");

        await page.Keyboard.PressAsync("Space");
        await Expect(opened.Sink).ToHaveValueAsync(string.Empty);
        await Expect(editor).ToHaveCountAsync(0);
        await page.Keyboard.TypeAsync("a b");
        await Expect(editor).ToHaveValueAsync("a b");
    }

    [Fact]
    public async Task SpaceWithoutPanningReachesTheAppWithoutScrollingThePage()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { if (item && (item.panEnabled === true)) { item.panEnabled = false; } }");
        await WatchAsync(false);
        await MakeThePageTallAsync();
        await ClickAsync(800, 50);
        await Expect(opened.Sink).ToBeFocusedAsync();
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);

        await ExpectNoScrollAsync("Space", "Shift+Space");
    }

    [Fact]
    public async Task TypingDoesNotStartInAReadOnlyView()
    {
        opened = await app.OpenAsync("lineage", "server");
        var page = opened.Page;
        await opened.View.ClickAsync(new() { Position = new() { X = 5, Y = 5 } });
        await page.Keyboard.PressAsync("Control+ArrowRight");
        await Expect(Selected()).ToHaveCountAsync(1);

        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
        await page.Keyboard.TypeAsync("ab");
        await Expect(opened.Sink).ToHaveValueAsync(string.Empty);
        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task ACompositionStartsEditingWithItsFirstCharacterAtTheLabel()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var session = await page.Context.NewCDPSessionAsync(page);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");

        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "は", ["selectionStart"] = 1, ["selectionEnd"] = 1 });
        await Expect(editor).ToHaveValueAsync("は");
        var label = await Node("rect").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        var box = await editor.BoundingBoxAsync() ?? throw new InvalidOperationException("The editor is not shown.");
        Assert.InRange(box.X + (box.Width / 2), label.X, label.X + label.Width);
        Assert.InRange(box.Y + (box.Height / 2), label.Y, label.Y + label.Height);
        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "はこ", ["selectionStart"] = 2, ["selectionEnd"] = 2 });
        await session.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = "箱" });
        await Expect(editor).ToHaveValueAsync("箱");
        await page.WaitForTimeoutAsync(100);
        await page.Keyboard.PressAsync("Enter");

        await Expect(editor).ToHaveCountAsync(0);
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='箱']")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task ACompositionCommitsTheKeyMoveFirst()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var session = await page.Context.NewCDPSessionAsync(page);
        await WatchAsync(false);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await page.Keyboard.PressAsync("ArrowRight");

        await opened.Sink.EvaluateAsync(
            """
            (sink) => {
                const event = new KeyboardEvent('keydown', { key: 'Process', bubbles: true, cancelable: true });
                Object.defineProperty(event, 'keyCode', { get: () => 229 });
                sink.dispatchEvent(event);
            }
            """);

        Assert.Equal("""[[["rect"],10,0,null,0]]""", await CommitsAsync());
        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "は", ["selectionStart"] = 1, ["selectionEnd"] = 1 });
        await Expect(editor).ToHaveValueAsync("は");
        await session.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = "箱" });
        await page.WaitForTimeoutAsync(100);
        await page.Keyboard.PressAsync("Enter");
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='箱']")).ToHaveCountAsync(1);
        Assert.Equal("""[[["rect"],10,0,null,0]]""", await CommitsAsync());
    }

    [Fact]
    public async Task ACompositionThatStartsTheWaitOfAKeyMoveIsTypedAfterTheAnswer()
    {
        opened = await app.OpenAsync("?wait=true", "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var session = await page.Context.NewCDPSessionAsync(page);
        await WatchAsync(true);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");

        await PressTheImeKeyAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", false);
        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "は", ["selectionStart"] = 1, ["selectionEnd"] = 1 });
        await Expect(opened.Sink).ToHaveValueAsync("は");
        Assert.False(await opened.Sink.EvaluateAsync<bool>(
            """
            (sink) => {
                const event = new KeyboardEvent('keydown', { key: ' ', code: 'Space', isComposing: true, bubbles: true, cancelable: true });
                sink.dispatchEvent(event);
                return event.defaultPrevented || sink.closest('.mussel-diagram').classList.contains('mussel-diagram-space');
            }
            """));
        await session.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = "箱" });
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
        await Expect(editor).ToHaveCountAsync(0);

        await page.EvaluateAsync("() => window.holds.shift()()");
        await Expect(editor).ToHaveValueAsync("箱");
        await page.WaitForTimeoutAsync(100);
        await page.Keyboard.PressAsync("Enter");
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='箱']")).ToHaveCountAsync(1);
        Assert.Equal("""[[["rect"],10,0,null,0]]""", await CommitsAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACompositionThatStartsTheWaitOfAKeyMoveGoesOnInTheEditorWhenTheAnswerComesFirst(bool updated)
    {
        opened = await app.OpenAsync("?wait=true", "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var session = await page.Context.NewCDPSessionAsync(page);
        await WatchAsync(true);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");

        await PressTheImeKeyAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "は", ["selectionStart"] = 1, ["selectionEnd"] = 1 });
        await Expect(opened.Sink).ToHaveValueAsync("は");
        await page.EvaluateAsync("() => window.holds.shift()()");
        await Expect(Node("rect")).Not.ToHaveAttributeAsync("data-pending", string.Empty);
        if (updated)
        {
            await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "はこ", ["selectionStart"] = 2, ["selectionEnd"] = 2 });
            await Expect(editor).ToHaveValueAsync("はこ");
        }

        await session.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = "箱" });
        await Expect(editor).ToHaveValueAsync("箱");
        await page.WaitForTimeoutAsync(100);
        await page.Keyboard.PressAsync("Enter");
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='箱']")).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task ACompositionThatStartsTheWaitOfAKeyMoveAndEndsAfterTheAnswerWithoutAnInputIsTyped()
    {
        opened = await app.OpenAsync("?wait=true", "server");
        var page = opened.Page;
        await WatchAsync(true);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");

        await PressTheImeKeyAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await opened.Sink.EvaluateAsync(
            """
            (sink) => {
                sink.dispatchEvent(new CompositionEvent('compositionstart', { data: '', bubbles: true }));
                sink.value = 'は';
                sink.dispatchEvent(new InputEvent('input', { inputType: 'insertCompositionText', data: 'は', isComposing: true, bubbles: true }));
            }
            """);
        await page.EvaluateAsync("() => window.holds.shift()()");
        await Expect(Node("rect")).Not.ToHaveAttributeAsync("data-pending", string.Empty);
        await page.WaitForTimeoutAsync(300);
        await Expect(opened.View.Locator("textarea.mussel-diagram-text-editor")).ToHaveCountAsync(0);

        Assert.Equal(
            "箱",
            await opened.Sink.EvaluateAsync<string?>(
                """
                (sink) => {
                    sink.dispatchEvent(new CompositionEvent('compositionend', { data: '箱', bubbles: true }));
                    return sink.classList.contains('mussel-diagram-text-editor') ? sink.value : null;
                }
                """));
        await page.WaitForTimeoutAsync(100);
        await page.Keyboard.PressAsync("Enter");
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='箱']")).ToHaveCountAsync(1);
        Assert.Equal("""[[["rect"],10,0,null,0]]""", await CommitsAsync());
    }

    [Fact]
    public async Task AnImeKeyThatStartsNoCompositionLeavesTheInputReadOnlyInTheNextWait()
    {
        opened = await app.OpenAsync("?wait=true", "server");
        var page = opened.Page;
        await WatchAsync(true);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await page.WaitForTimeoutAsync(300);

        await PressTheImeKeyAsync();
        await page.Keyboard.PressAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
        await page.EvaluateAsync("() => window.holds.shift()()");
        await Expect(Node("rect")).Not.ToHaveAttributeAsync("data-pending", string.Empty);

        await page.Keyboard.PressAsync("ArrowRight");
        await PressTheImeKeyAsync();
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", false);
        await page.EvaluateAsync("() => window.holds.shift()()");
        await Expect(Node("rect")).Not.ToHaveAttributeAsync("data-pending", string.Empty);

        await page.Keyboard.PressAsync("ArrowRight");
        await page.WaitForFunctionAsync("() => window.holds.length === 1");
        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
        await page.EvaluateAsync("() => window.holds.shift()()");
        await Expect(Node("rect")).Not.ToHaveAttributeAsync("data-pending", string.Empty);
    }

    [Fact]
    public async Task ADeadKeyCommitsTheKeyMoveBeforeTheEditorOpens()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var session = await page.Context.NewCDPSessionAsync(page);
        await WatchAsync(false);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await page.Keyboard.PressAsync("ArrowRight");

        await opened.Sink.EvaluateAsync(
            """
            (sink) => {
                window.commitsAtOpen = null;
                new MutationObserver((records, observer) => {
                    if (sink.classList.contains('mussel-diagram-text-editor')) {
                        window.commitsAtOpen = JSON.stringify(window.commits);
                        observer.disconnect();
                    }
                }).observe(sink, { attributes: true, attributeFilter: ['class'] });
                const event = new KeyboardEvent('keydown', { key: 'Dead', code: 'Quote', bubbles: true, cancelable: true });
                Object.defineProperty(event, 'keyCode', { get: () => 222 });
                sink.dispatchEvent(event);
            }
            """);
        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "´", ["selectionStart"] = 1, ["selectionEnd"] = 1 });

        await Expect(editor).ToHaveValueAsync("´");
        Assert.Equal("""[[["rect"],10,0,null,0]]""", await page.EvaluateAsync<string>("() => window.commitsAtOpen"));
        await session.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = "é" });
        await page.WaitForTimeoutAsync(100);
        await page.Keyboard.PressAsync("Enter");
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='é']")).ToHaveCountAsync(1);
        Assert.Equal("""[[["rect"],10,0,null,0]]""", await CommitsAsync());
    }

    [Theory]
    [InlineData("type")]
    [InlineData("f2")]
    [InlineData("edit")]
    [InlineData("ime")]
    public async Task EditingAnElementOutsideTheViewBringsItInWithoutScrollingTheView(string path)
    {
        opened = await OpenWithTheControllerAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var rect = Node("rect");
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await WheelAsync(-1200, -900, false, 1);
        var frame = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        var outside = await rect.BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not drawn.");
        Assert.True((outside.X > frame.X + frame.Width) || (outside.Y > frame.Y + frame.Height));
        var start = await ViewAsync();

        switch (path)
        {
            case "type":
                await page.Keyboard.TypeAsync("a");
                break;
            case "f2":
                await page.Keyboard.PressAsync("F2");
                break;
            case "edit":
                await page.EvaluateAsync("() => { const c = window.diagramController; c.editText('rect', c.editableSlots('rect')[0].name); }");
                break;
            default:
                await opened.Sink.EvaluateAsync(
                    """
                    (sink) => {
                        const event = new KeyboardEvent('keydown', { key: 'Process', bubbles: true, cancelable: true });
                        Object.defineProperty(event, 'keyCode', { get: () => 229 });
                        sink.dispatchEvent(event);
                    }
                    """);
                Assert.NotEqual(start, await ViewAsync());
                var session = await page.Context.NewCDPSessionAsync(page);
                await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "は", ["selectionStart"] = 1, ["selectionEnd"] = 1 });
                break;
        }

        await Expect(editor).ToBeVisibleAsync();
        await page.WaitForTimeoutAsync(100);
        var scrolled = await opened.View.EvaluateAsync<double[]>("(view) => [view.scrollLeft, view.scrollTop]");
        Assert.Equal([0, 0], scrolled);
        var shown = await page.EvaluateAsync<double[]>("() => { const c = window.diagramController; const b = c.table.boxes.get('rect'); const v = c.view; return [(b.x * v.zoom) + v.x, (b.y * v.zoom) + v.y, ((b.x + b.w) * v.zoom) + v.x, ((b.y + b.h) * v.zoom) + v.y, c.size.width, c.size.height]; }");
        Assert.InRange(shown[0], 39.5, shown[4] - 39.5);
        Assert.InRange(shown[1], 39.5, shown[5] - 39.5);
        Assert.InRange(shown[2], 39.5, shown[4] - 39.5);
        Assert.InRange(shown[3], 39.5, shown[5] - 39.5);
        var box = await editor.BoundingBoxAsync() ?? throw new InvalidOperationException("The editor is not shown.");
        Assert.InRange(box.X + (box.Width / 2) - frame.X, shown[0], shown[2]);
        Assert.InRange(box.Y + (box.Height / 2) - frame.Y, shown[1], shown[3]);
    }

    [Fact]
    public async Task KeysInTheInputAtAnElementOutsideTheViewDoNotScrollTheView()
    {
        opened = await OpenWithTheControllerAsync(string.Empty, "server");
        var page = opened.Page;
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await WheelAsync(-1200, -900, false, 1);
        await page.EvaluateAsync("() => { const c = window.diagramController; c.setSelection([]); c.setSelection(['rect']); }");
        await ExpectSelectedAsync("rect");
        await Expect(opened.Sink).ToBeFocusedAsync();

        await page.Keyboard.PressAsync("End");
        await page.Keyboard.PressAsync("Home");
        await page.WaitForTimeoutAsync(100);

        var scrolled = await opened.View.EvaluateAsync<double[]>("(view) => [view.scrollLeft, view.scrollTop]");
        Assert.Equal([0, 0], scrolled);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task AnElementOutsideTheViewSelectedAgainRightAfterClearingKeepsItsMark(string mode)
    {
        opened = await OpenWithTheControllerAsync(string.Empty, mode);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await WheelAsync(-1200, -900, false, 1);
        await Expect(Node("star1")).ToHaveCountAsync(0);

        await opened.Page.EvaluateAsync("() => { const c = window.diagramController; c.setSelection([]); c.setSelection(['rect']); }");
        await opened.Page.WaitForTimeoutAsync(300);

        await ExpectSelectedAsync("rect");
    }

    [Fact]
    public async Task EditingTheTitleOfAGroupLargerThanTheViewBringsInOnlyTheText()
    {
        opened = await OpenWithTheControllerAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var frame = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        await page.EvaluateAsync("() => { const c = window.diagramController; c.view = { zoom: 2, x: 100, y: 100 }; c.applyView(); c.notifyViewport(); c.setSelection(['frame']); }");
        await ExpectSelectedAsync("frame");
        await opened.Sink.FocusAsync();
        var start = await ViewAsync();

        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        Assert.Equal(start, await ViewAsync());
        await page.Keyboard.PressAsync("Escape");
        await Expect(editor).ToHaveCountAsync(0);

        await page.EvaluateAsync("() => { const c = window.diagramController; c.view = { zoom: 2, x: -600, y: -300 }; c.applyView(); c.notifyViewport(); }");
        var hidden = await ViewAsync();
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        Assert.NotEqual(hidden, await ViewAsync());
        var title = await opened.View.Locator("g.mussel-diagram-group[data-id='frame'] > text.mussel-diagram-label").BoundingBoxAsync() ?? throw new InvalidOperationException("The title is not drawn.");
        Assert.InRange(title.X - frame.X, 39.5, frame.Width - 39.5 - title.Width);
        Assert.InRange(title.Y - frame.Y, 39.5, frame.Height - 39.5 - title.Height);
        var box = await editor.BoundingBoxAsync() ?? throw new InvalidOperationException("The editor is not shown.");
        Assert.InRange(box.X - frame.X, 39.5, frame.Width - 39.5);
        Assert.InRange(box.Y - frame.Y, 39.5, frame.Height - 39.5 - box.Height);
        var scrolled = await opened.View.EvaluateAsync<double[]>("(view) => [view.scrollLeft, view.scrollTop]");
        Assert.Equal([0, 0], scrolled);
    }

    [Fact]
    public async Task EditingTheTitleOfAGroupLargerThanTheViewRightAfterAPinchBringsInTheText()
    {
        opened = await OpenWithTheControllerAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var frame = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        await page.EvaluateAsync("() => { const c = window.diagramController; c.view = { zoom: 2, x: -600, y: -300 }; c.applyView(); c.notifyViewport(); c.setSelection(['frame']); }");
        await ExpectSelectedAsync("frame");
        await opened.Sink.FocusAsync();

        await opened.View.EvaluateAsync(
            """
            (view) => {
                const c = window.diagramController;
                const rect = view.getBoundingClientRect();
                view.dispatchEvent(new WheelEvent('wheel', { deltaY: -400, ctrlKey: true, clientX: rect.left + 400, clientY: rect.top + 300, bubbles: true, cancelable: true }));
                c.editText('frame', c.editableSlots('frame')[0].name);
            }
            """);

        await Expect(editor).ToBeVisibleAsync();
        var view = await ViewAsync();
        Assert.True(view.Zoom > 3);
        var title = await opened.View.Locator("g.mussel-diagram-group[data-id='frame'] > text.mussel-diagram-label").BoundingBoxAsync() ?? throw new InvalidOperationException("The title is not drawn.");
        Assert.InRange(title.X - frame.X, 39.5, frame.Width - 39.5 - title.Width);
        Assert.InRange(title.Y - frame.Y, 39.5, frame.Height - 39.5 - title.Height);
        var box = await editor.BoundingBoxAsync() ?? throw new InvalidOperationException("The editor is not shown.");
        Assert.InRange(box.X - frame.X, 39.5, frame.Width - 39.5);
        Assert.InRange(box.Y - frame.Y, 39.5, frame.Height - 39.5 - box.Height);
    }

    [Fact]
    public async Task EditingAnElementWithItsLabelOutsideBringsInTheLabelToo()
    {
        const string nodeOnScreen = "() => { const c = window.diagramController; const b = c.table.boxes.get('triangle'); const v = c.view; return [(b.y * v.zoom) + v.y, ((b.y + b.h) * v.zoom) + v.y]; }";
        opened = await OpenWithTheControllerAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var label = Node("triangle").Locator("> text.mussel-diagram-label");
        var frame = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        await page.EvaluateAsync("() => { const c = window.diagramController; c.view = { zoom: 2, x: -800, y: c.size.height - 41 - (254 * 2) }; c.applyView(); c.notifyViewport(); c.setSelection(['triangle']); }");
        await ExpectSelectedAsync("triangle");
        await opened.Sink.FocusAsync();
        var node = await page.EvaluateAsync<double[]>(nodeOnScreen);
        Assert.InRange(node[0], 39.5, node[1]);
        Assert.InRange(node[1], node[0], frame.Height - 39.5);
        var cut = await label.BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not drawn.");
        Assert.True(cut.Y + cut.Height > frame.Y + frame.Height);
        var start = await ViewAsync();

        await page.Keyboard.PressAsync("F2");

        await Expect(editor).ToBeVisibleAsync();
        Assert.NotEqual(start, await ViewAsync());
        var shown = await label.BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not drawn.");
        Assert.InRange(shown.X - frame.X, 39.5, frame.Width - 39.5 - shown.Width);
        Assert.InRange(shown.Y - frame.Y, 39.5, frame.Height - 39.5 - shown.Height);
        node = await page.EvaluateAsync<double[]>(nodeOnScreen);
        Assert.InRange(node[0], 39.5, node[1]);
        Assert.InRange(node[1], node[0], frame.Height - 39.5);
        var box = await editor.BoundingBoxAsync() ?? throw new InvalidOperationException("The editor is not shown.");
        Assert.InRange(box.Y - frame.Y, 0, frame.Height - box.Height);
        await page.Keyboard.PressAsync("Escape");
        await Expect(editor).ToHaveCountAsync(0);
        var moved = await ViewAsync();
        await page.Keyboard.PressAsync("F2");
        await Expect(editor).ToBeVisibleAsync();
        Assert.Equal(moved, await ViewAsync());
        var scrolled = await opened.View.EvaluateAsync<double[]>("(view) => [view.scrollLeft, view.scrollTop]");
        Assert.Equal([0, 0], scrolled);
    }

    [Theory]
    [InlineData("type")]
    [InlineData("f2")]
    [InlineData("double-click")]
    public async Task EditingAnElementInsideTheViewKeepsTheView(string path)
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        var start = await ViewAsync();

        switch (path)
        {
            case "type":
                await page.Keyboard.TypeAsync("a");
                break;
            case "f2":
                await page.Keyboard.PressAsync("F2");
                break;
            default:
                var frame = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
                await page.Mouse.DblClickAsync(frame.X + 380, frame.Y + 190);
                break;
        }

        await Expect(editor).ToBeVisibleAsync();
        Assert.Equal(start, await ViewAsync());
    }

    [Fact]
    public async Task KeysTypedWhileAWaitCommitAwaitsItsAnswerGoInAfterTheAnswer()
    {
        opened = await app.OpenAsync("?wait=true", "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var session = await page.Context.NewCDPSessionAsync(page);
        await HoldAsync("CommitTextAsync");
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");

        await page.Keyboard.TypeAsync("Box");
        await page.Keyboard.PressAsync("Enter");
        await Expect(editor).ToHaveAttributeAsync("data-pending", string.Empty);
        await page.Keyboard.TypeAsync("Cap");
        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "は", ["selectionStart"] = 1, ["selectionEnd"] = 1 });
        await Expect(editor).ToHaveValueAsync("Box");
        await page.EvaluateAsync("() => window.held.shift()()");

        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='Box']")).ToHaveCountAsync(1);
        await Expect(editor).ToHaveValueAsync("Cap");
        await Expect(editor).Not.ToHaveAttributeAsync("data-pending", string.Empty);
        await page.Keyboard.PressAsync("Enter");
        await page.EvaluateAsync("() => window.held.shift()()");
        await Expect(editor).ToHaveCountAsync(0);
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='Cap']")).ToHaveCountAsync(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TypingWaitsForTheSelectionWhenTheAppDecidesWhetherTextCanBeEdited(bool allowed)
    {
        opened = await OpenWithScriptArgumentsChangedAsync($$"""(item) => { for (const command of Array.isArray(item) ? item : []) { if (command && (command.name === 'EditText')) { command.appCanExecute = true; command.enabled = command.enabled && {{(allowed ? "true" : "false")}}; } } }""");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await HoldAsync("OnSelectionChangedAsync");
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");

        await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
        await page.Keyboard.TypeAsync("Box");
        await Expect(editor).ToHaveCountAsync(0);
        await page.EvaluateAsync("() => window.held.splice(0).forEach((release) => release())");

        if (allowed)
        {
            await Expect(editor).ToHaveValueAsync("Box");
        }
        else
        {
            await page.WaitForTimeoutAsync(300);
            await Expect(editor).ToHaveCountAsync(0);
            await Expect(opened.Sink).ToHaveJSPropertyAsync("readOnly", true);
            await Expect(opened.Sink).ToHaveValueAsync(string.Empty);
        }
    }

    [Fact]
    public async Task ACompositionWhileTheMouseIsDownLeavesNothingBehind()
    {
        opened = await app.OpenAsync(string.Empty, "server");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        var session = await page.Context.NewCDPSessionAsync(page);
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        var box = await opened.View.BoundingBoxAsync() ?? throw new InvalidOperationException("The view is not shown.");
        await page.Mouse.MoveAsync(box.X + 380, box.Y + 190);
        await page.Mouse.DownAsync();

        await session.SendAsync("Input.imeSetComposition", new Dictionary<string, object> { ["text"] = "は", ["selectionStart"] = 1, ["selectionEnd"] = 1 });
        await session.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = "葉" });
        await page.Mouse.UpAsync();
        await Expect(editor).ToHaveCountAsync(0);
        await Expect(opened.Sink).ToHaveValueAsync(string.Empty);

        await page.Keyboard.TypeAsync("x");
        await Expect(editor).ToHaveValueAsync("x");
    }

    [Fact]
    public async Task KeptKeysAreDroppedWhenAnotherElementIsSelectedBeforeTheAnswer()
    {
        opened = await OpenWithScriptArgumentsChangedAsync("(item) => { for (const command of Array.isArray(item) ? item : []) { if (command && (command.name === 'EditText')) { command.appCanExecute = true; } } }");
        var page = opened.Page;
        var editor = opened.View.Locator("textarea.mussel-diagram-text-editor");
        await HoldAsync("OnSelectionChangedAsync");
        await ClickAsync(380, 190);
        await ExpectSelectedAsync("rect");
        await page.Keyboard.TypeAsync("Box");
        await ClickAsync(250, 170);
        await ExpectSelectedAsync("star1");
        await page.EvaluateAsync("() => window.held.splice(0).forEach((release) => release())");

        await page.WaitForTimeoutAsync(300);
        await Expect(editor).ToHaveCountAsync(0);
        await page.Keyboard.TypeAsync("S");
        await Expect(editor).ToHaveValueAsync("S");
        await Expect(Node("rect").Locator("> text.mussel-diagram-label[data-label='長方形']")).ToHaveCountAsync(1);
    }

    private ILocator Node(string id) => opened!.View.Locator($"g.mussel-diagram-node[data-id='{id}']");

    private async Task<ViewState> ViewAsync()
    {
        var values = await opened!.View.EvaluateAsync<double[]>(
            """
            (view) => {
                const matrix = view.querySelector('svg.mussel-diagram-canvas > g.mussel-diagram-viewport').transform.baseVal.consolidate().matrix;
                return [matrix.e, matrix.f, matrix.a, view.clientWidth, view.clientHeight];
            }
            """).ConfigureAwait(true);
        return new ViewState(values[0], values[1], values[2], values[3], values[4]);
    }

    private async Task WheelAsync(double x, double y, bool ctrl, int times)
    {
        var viewport = opened!.View.Locator("svg.mussel-diagram-canvas > g.mussel-diagram-viewport");
        var before = await viewport.GetAttributeAsync("transform").ConfigureAwait(true);
        await opened.View.EvaluateAsync(
            """
            (view, { x, y, ctrl, times }) => {
                const rect = view.getBoundingClientRect();
                for (let i = 0; i < times; i++) {
                    view.dispatchEvent(new WheelEvent('wheel', { deltaX: x, deltaY: y, ctrlKey: ctrl, clientX: rect.left + 400, clientY: rect.top + 300, bubbles: true, cancelable: true }));
                }
            }
            """,
            new { x, y, ctrl, times }).ConfigureAwait(true);
        await Expect(viewport).Not.ToHaveAttributeAsync("transform", before ?? string.Empty).ConfigureAwait(true);
    }

    private ILocator Selected() => opened!.View.Locator(".mussel-diagram-node[data-selected], .mussel-diagram-group[data-selected], .mussel-diagram-link[data-selected]");

    private async Task ExpectSelectedAsync(string id)
    {
        await Expect(opened!.View.Locator($"[data-id='{id}'][data-selected]")).ToHaveCountAsync(1).ConfigureAwait(true);
        await Expect(Selected()).ToHaveCountAsync(1).ConfigureAwait(true);
    }

    private Task<bool> FocusInViewAsync() => opened!.Page.EvaluateAsync<bool>("() => document.querySelector('.mussel-diagram').contains(document.activeElement)");

    private async Task WatchAsync(bool hold) =>
        await opened!.Page.EvaluateAsync(
            """
            hold => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.commits = [];
                window.holds = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    if (name !== 'CommitMoveAsync') {
                        return invoke.call(this, name, ...args);
                    }
                    window.commits.push([args[0], args[1], args[2], args[10], args[11]]);
                    return hold ? new Promise((resolve) => window.holds.push(resolve)).then(() => invoke.call(this, name, ...args)) : invoke.call(this, name, ...args);
                };
                const wait = window.setTimeout;
                window.keyMoveWait = 1500;
                window.setTimeout = (handler, delay, ...rest) => wait(handler, delay === 400 ? window.keyMoveWait : delay, ...rest);
                window.lastKey = null;
                window.addEventListener('keydown', (e) => { window.lastKey = { key: e.key, prevented: e.defaultPrevented }; });
            }
            """,
            hold).ConfigureAwait(true);

    private async Task HoldAsync(string method) =>
        await opened!.Page.EvaluateAsync(
            """
            method => {
                const proto = DotNet.DotNetObject.prototype;
                const invoke = proto.invokeMethodAsync;
                window.held = [];
                proto.invokeMethodAsync = function (name, ...args) {
                    const call = () => invoke.call(this, name, ...args);
                    return name === method ? new Promise((resolve) => window.held.push(() => resolve(call()))) : call();
                };
            }
            """,
            method).ConfigureAwait(true);

    private Task<string> CommitsAsync() => opened!.Page.EvaluateAsync<string>("() => JSON.stringify(window.commits)");

    private Task<bool> PreventedAsync() => opened!.Page.EvaluateAsync<bool>("() => window.lastKey.prevented");

    private async Task PressTheImeKeyAsync(string? after = null) =>
        await opened!.Sink.EvaluateAsync(
            """
            (sink, after) => {
                if (after) {
                    sink.dispatchEvent(new KeyboardEvent('keydown', { key: after, bubbles: true, cancelable: true }));
                }
                const event = new KeyboardEvent('keydown', { key: 'Process', bubbles: true, cancelable: true });
                Object.defineProperty(event, 'keyCode', { get: () => 229 });
                sink.dispatchEvent(event);
            }
            """,
            after).ConfigureAwait(true);

    private async Task MakeThePageTallAsync() =>
        await opened!.Page.EvaluateAsync("() => { const spacer = document.createElement('div'); spacer.style.height = '3000px'; document.body.append(spacer); }").ConfigureAwait(true);

    private async Task ExpectNoScrollAsync(params string[] keys)
    {
        var page = opened!.Page;
        foreach (var key in keys)
        {
            await page.EvaluateAsync("() => { window.lastKey = null; window.scrollTo(0, 1500); }").ConfigureAwait(true);
            await page.WaitForFunctionAsync("() => window.scrollY === 1500").ConfigureAwait(true);
            await page.Keyboard.PressAsync(key).ConfigureAwait(true);
            await page.WaitForTimeoutAsync(200).ConfigureAwait(true);
            Assert.Equal((key, 1500), (key, await page.EvaluateAsync<int>("() => Math.round(window.scrollY)").ConfigureAwait(true)));
            Assert.True(await PreventedAsync().ConfigureAwait(true), key);
        }

        await page.EvaluateAsync("() => window.scrollTo(0, 0)").ConfigureAwait(true);
        await page.WaitForFunctionAsync("() => window.scrollY === 0").ConfigureAwait(true);
    }

    private async Task ClickAsync(float x, float y)
    {
        var box = await opened!.View.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The view is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + x, box.Y + y).ConfigureAwait(true);
    }

    private async Task<bool> PressAndSeeWhetherStoppedAsync(string key)
    {
        var page = opened!.Page;
        await page.EvaluateAsync(
            """
            () => {
                window.seenKey = null;
                if (!window.watchingKeys) {
                    window.watchingKeys = true;
                    window.addEventListener('keydown', (e) => {
                        if (e.key.startsWith('Arrow')) {
                            setTimeout(() => { window.seenKey = e.defaultPrevented; });
                        }
                    }, true);
                }
            }
            """).ConfigureAwait(true);
        await page.Keyboard.PressAsync(key).ConfigureAwait(true);
        await page.WaitForFunctionAsync("() => window.seenKey !== null").ConfigureAwait(true);
        return await page.EvaluateAsync<bool>("() => window.seenKey").ConfigureAwait(true);
    }

    private async Task<SamplePage> OpenWithTheControllerAsync(string path, string mode)
    {
        var page = await app.OpenBlankAsync().ConfigureAwait(true);
        await page.Page.AddInitScriptAsync(
            """
            (() => {
                const set = WeakMap.prototype.set;
                WeakMap.prototype.set = function (key, value) {
                    if ((key instanceof Element) && key.classList.contains('mussel-diagram') && value && (typeof value.setTable === 'function')) {
                        window.diagramController = value;
                    }
                    return set.call(this, key, value);
                };
            })();
            """).ConfigureAwait(true);
        await page.Page.GotoAsync($"{app.BaseAddress}render-mode/{mode}?redirect={Uri.EscapeDataString($"/{path}")}").ConfigureAwait(true);
        await page.WaitForDiagramAsync().ConfigureAwait(true);
        return page;
    }

    private async Task<SamplePage> OpenOnAMacAsync()
    {
        var page = await app.OpenBlankAsync().ConfigureAwait(true);
        await page.Page.AddInitScriptAsync("Object.defineProperty(Navigator.prototype, 'platform', { get: () => 'MacIntel' });").ConfigureAwait(true);
        await page.Page.GotoAsync($"{app.BaseAddress}render-mode/server?redirect=%2F").ConfigureAwait(true);
        await page.WaitForDiagramAsync().ConfigureAwait(true);
        return page;
    }

    private async Task<SamplePage> OpenWithScriptArgumentsChangedAsync(string change)
    {
        var page = await app.OpenBlankAsync().ConfigureAwait(true);
        await page.Page.AddInitScriptAsync(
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
            """).ConfigureAwait(true);
        await page.Page.GotoAsync($"{app.BaseAddress}render-mode/server?redirect=%2F").ConfigureAwait(true);
        await page.WaitForDiagramAsync().ConfigureAwait(true);
        return page;
    }

    private readonly record struct ViewState(double X, double Y, double Zoom, double Width, double Height);
}
