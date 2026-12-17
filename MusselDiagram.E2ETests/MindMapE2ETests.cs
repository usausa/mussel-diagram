namespace MusselDiagram.E2ETests;

using System.Text.RegularExpressions;

using static Microsoft.Playwright.Assertions;

public sealed class MindMapE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task TabAddsAChildThatGrowsWithItsText(string mode)
    {
        const string text = "はじめて使う人が迷わないように、最初の画面で次にすることを示す";
        opened = await app.OpenAsync("mindmap", mode);
        var view = opened.View;
        var page = opened.Page;
        var nodes = view.Locator("g.mussel-diagram-node");
        var count = await nodes.CountAsync();

        await ClickAsync("g.mussel-diagram-node[data-id='users'] > .mussel-diagram-shape");
        await page.Keyboard.PressAsync("Tab");
        var editor = view.Locator("textarea.mussel-diagram-text-editor");
        await Expect(editor).ToBeVisibleAsync();
        await Expect(nodes).ToHaveCountAsync(count + 1);

        await editor.FillAsync(text);
        await editor.PressAsync("Enter");
        await Expect(editor).ToBeHiddenAsync();
        var added = view.Locator("g.mussel-diagram-node[data-selected]");
        await Expect(added.Locator("> text.mussel-diagram-label")).ToHaveAttributeAsync("data-label", text);
        await Expect(added.Locator("> .mussel-diagram-shape")).ToHaveCSSAsync("stroke", "rgb(115, 191, 105)");
        await Expect(added).ToHaveAttributeAsync("data-fit", new Regex(@"^(1[5-9][0-9]|20[0-9]|21[0-2])(\.[0-9]+)? (3[3-9]|[4-9][0-9]|[1-9][0-9]{2})(\.[0-9]+)?$"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheCollapseButtonOpensAndClosesABranch(string mode)
    {
        opened = await app.OpenAsync("mindmap", mode);
        var view = opened.View;
        var page = opened.Page;
        var risks = view.Locator("g.mussel-diagram-node[data-id='risks'] > .mussel-diagram-collapse");
        await Expect(risks).ToHaveAttributeAsync("data-collapsed", string.Empty);
        await Expect(risks.Locator("> text")).ToHaveTextAsync("2");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='risks-1']")).ToHaveCountAsync(0);

        await ClickAsync("g.mussel-diagram-node[data-id='risks'] > .mussel-diagram-collapse > circle");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='risks-1']")).ToHaveCountAsync(1);
        await Expect(risks).Not.ToHaveAttributeAsync("data-collapsed", string.Empty);

        var goal = view.Locator("g.mussel-diagram-node[data-id='goal'] > .mussel-diagram-collapse");
        await ClickAsync("g.mussel-diagram-node[data-id='goal'] > .mussel-diagram-shape");
        await Expect(goal).ToBeVisibleAsync();
        await Expect(goal).ToHaveAttributeAsync("data-side", "right");
        await ClickAsync("g.mussel-diagram-node[data-id='goal'] > .mussel-diagram-collapse > circle");
        await Expect(goal.Locator("> text")).ToHaveTextAsync("2");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='goal-1']")).ToHaveCountAsync(0);

        await page.Keyboard.PressAsync("Control+Z");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='goal-1']")).ToHaveCountAsync(1);
        await Expect(goal).Not.ToHaveAttributeAsync("data-collapsed", string.Empty);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task DroppingATopicOnAnotherMovesItThereAndTakesItsColor(string mode)
    {
        opened = await app.OpenAsync("mindmap", mode);
        var view = opened.View;
        var page = opened.Page;
        var users = view.Locator("g.mussel-diagram-node[data-id='users']");
        var moved = view.Locator("g.mussel-diagram-node[data-id='features-3'] > .mussel-diagram-shape");
        await Expect(moved).ToHaveCSSAsync("stroke", "rgb(255, 152, 48)");

        var (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='features-3'] > .mussel-diagram-shape");
        var (toX, toY) = await CenterAsync("g.mussel-diagram-node[data-id='users'] > .mussel-diagram-shape");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(toX, toY, new() { Steps = 12 });
        await Expect(users).ToHaveAttributeAsync("data-drop-target", string.Empty);
        await Expect(view.Locator("path.mussel-diagram-tree-preview")).ToHaveCountAsync(1);
        await page.Mouse.UpAsync();

        await Expect(moved).ToHaveCSSAsync("stroke", "rgb(115, 191, 105)");
        await Expect(users).Not.ToHaveAttributeAsync("data-drop-target", string.Empty);
        await Expect(view.Locator("path.mussel-diagram-tree-preview")).ToHaveCountAsync(0);
        var parent = await users.Locator("> .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The parent is not shown.");
        var child = await moved.BoundingBoxAsync() ?? throw new InvalidOperationException("The child is not shown.");
        Assert.True(child.X > parent.X + parent.Width);

        await page.Keyboard.PressAsync("Control+Z");
        await Expect(moved).ToHaveCSSAsync("stroke", "rgb(255, 152, 48)");
        var placed = await view.Locator("g.mussel-diagram-node[data-id='features-3']").GetAttributeAsync("transform");

        (x, y) = await CenterAsync("g.mussel-diagram-node[data-id='features-3'] > .mussel-diagram-shape");
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync();
        await page.Mouse.MoveAsync(x + 24, y + 6, new() { Steps = 6 });
        await Expect(view.Locator("g.mussel-diagram-node[data-id='features-3']")).Not.ToHaveAttributeAsync("transform", placed!);
        await page.Mouse.UpAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='features-3']")).ToHaveAttributeAsync("transform", placed!);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheDecisionTreeFollowsTheEditedProbabilities(string mode)
    {
        opened = await app.OpenAsync("decision", mode);
        var view = opened.View;
        var page = opened.Page;
        var launch = view.Locator(".mussel-diagram-badge-set[data-for='launch'] .mussel-diagram-badge text");
        var market = view.Locator(".mussel-diagram-badge-set[data-for='market'] .mussel-diagram-badge text");
        await Expect(launch).ToHaveTextAsync("期待値 358 万円");
        await Expect(market).ToHaveTextAsync("期待値 658 万円");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='market']")).ToHaveAttributeAsync("data-fit", "32 32");
        await Expect(view.Locator("g.mussel-diagram-link[data-id='launch-market']")).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-override-stroke-width: 3;"));
        await Expect(view.Locator("g.mussel-diagram-link[data-id='launch-stay']")).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-override-opacity: 0.35;"));
        await Expect(view.Locator("g.mussel-diagram-node.mussel-diagram-warning")).ToHaveCountAsync(0);

        var label = await view.Locator("g.mussel-diagram-link[data-id='market-expand'] text.mussel-diagram-label[data-slot='value']").BoundingBoxAsync() ?? throw new InvalidOperationException("The label is not shown.");
        await page.Mouse.DblClickAsync(label.X + (label.Width / 2), label.Y + (label.Height / 2));
        var editor = view.Locator("textarea.mussel-diagram-text-editor");
        await Expect(editor).ToHaveValueAsync("60%");
        await editor.FillAsync("50%");
        await editor.PressAsync("Enter");

        await Expect(view.Locator("g.mussel-diagram-node[data-id='market']")).ToHaveClassAsync(new Regex("mussel-diagram-warning"));
        await Expect(market).ToHaveTextAsync("期待値 555 万円");
        await Expect(launch).ToHaveTextAsync("期待値 255 万円");
    }

    private async Task<(float X, float Y)> CenterAsync(string selector)
    {
        var box = await opened!.View.Locator(selector).First.BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The element is not shown.");
        return (box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    private async Task ClickAsync(string selector)
    {
        var (x, y) = await CenterAsync(selector).ConfigureAwait(true);
        await opened!.Page.Mouse.ClickAsync(x, y).ConfigureAwait(true);
    }
}
