namespace MusselDiagram.E2ETests;

using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using static Microsoft.Playwright.Assertions;

public sealed class OverlayE2ETests(AppFixture app) : IClassFixture<AppFixture>, IAsyncDisposable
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
    public async Task IssuesAreShownAndVisitedWithF8(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        await DeleteAsync("model");
        await DeleteAsync("fetch");

        var agent = view.Locator("g.mussel-diagram-node[data-id='agent']");
        await Expect(agent).ToHaveClassAsync(new Regex("mussel-diagram-error"));
        await Expect(view.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-warning"));
        await Expect(agent.Locator(":scope > title")).ToHaveTextAsync("返信作成\nポート「model」に線を接続してください\n開始から到達できません");
        var badge = view.Locator(".mussel-diagram-badge-set[data-for='agent'] > .mussel-diagram-badge[data-tone='error']");
        await Expect(badge).ToHaveAttributeAsync("transform", "translate(152,0)");

        await view.FocusAsync();
        var first = view.Locator("g.mussel-diagram-node[data-id='agent'][data-selected]");
        for (var attempt = 0; ; attempt++)
        {
            await opened.Page.Keyboard.PressAsync("F8");
            var shown = true;
            try
            {
                await Expect(first).ToHaveCountAsync(1, new() { Timeout = 2000 });
            }
            catch (PlaywrightException) when (attempt < 2)
            {
                shown = false;
            }

            if (shown)
            {
                break;
            }

            await Expect(view.Locator("[data-selected]")).ToHaveCountAsync(0);
        }

        await opened.Page.Keyboard.PressAsync("F8");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='reply'][data-selected]")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Shift+F8");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='agent'][data-selected]")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task BadgesShowStatesReportClicksAndFollowDrags(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var view = opened.View;
        var run = opened.Page.Locator("[data-action='run']");

        await run.ClickAsync();
        await Expect(view.Locator("g.mussel-diagram-node.mussel-diagram-state-running")).ToHaveCountAsync(1);
        await Expect(run).ToBeDisabledAsync();
        await Expect(view.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"), new() { Timeout = 15000 });
        await Expect(run).ToBeEnabledAsync();

        var fetch = view.Locator("g.mussel-diagram-node[data-id='fetch']");
        var badges = view.Locator(".mussel-diagram-badge-set[data-for='fetch']");
        await Expect(fetch).ToHaveClassAsync(new Regex("mussel-diagram-state-done"));
        await Expect(badges.Locator(".mussel-diagram-badge[data-corner='top-left'] text")).ToHaveTextAsync("完了");
        await Expect(view.Locator("g.mussel-diagram-node[data-id='model']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"));
        await Expect(view.Locator("g.mussel-diagram-node[data-id='idle']")).ToHaveAttributeAsync("style", new Regex("--mussel-diagram-override-opacity: 0.45;"));
        await Expect(view.Locator("g.mussel-diagram-link[data-id='fetch-check']")).ToHaveClassAsync(new Regex("mussel-diagram-state-flowed"));
        await Expect(view.Locator("g.mussel-diagram-link[data-id='check-idle']")).Not.ToHaveClassAsync(new Regex("mussel-diagram-state-flowed"));
        var line = view.Locator(".mussel-diagram-badge-set[data-for='fetch-check'][data-link]");
        await Expect(line).ToHaveAttributeAsync("transform", "translate(310,150)");
        await Expect(line.Locator("text")).ToHaveTextAsync("12 件");
        await Expect(line.Locator(".mussel-diagram-badge")).ToHaveAttributeAsync("transform", new Regex(@"^translate\(-[0-9.]+,0\)$"));
        var branch = view.Locator(".mussel-diagram-badge-set[data-for='check-agent'][data-link]");
        var label = view.Locator("g.mussel-diagram-link[data-id='check-agent'] > g.mussel-diagram-link-label");
        await Expect(label.Locator("text.mussel-diagram-label")).ToHaveAttributeAsync("data-label", "true");
        await Expect(branch).ToHaveAttributeAsync("transform", (await label.GetAttributeAsync("transform"))!);
        await Expect(branch.Locator(".mussel-diagram-badge")).ToHaveAttributeAsync("transform", new Regex(@"^translate\([1-9][0-9.]*,0\)$"));

        var runs = badges.Locator(".mussel-diagram-badge[data-clickable]");
        await Expect(runs).ToHaveAttributeAsync("transform", "translate(52,0)");
        await runs.ClickAsync();
        await Expect(runs.Locator("text")).ToHaveTextAsync("2");
        await Expect(view.Locator("[data-selected]")).ToHaveCountAsync(0);

        var box = await fetch.Locator(":scope > .mussel-diagram-shape").BoundingBoxAsync() ?? throw new InvalidOperationException("The node is not shown.");
        await opened.Page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2) + 120, new() { Steps = 8 });
        await Expect(badges).Not.ToHaveAttributeAsync("transform", "translate(200,120)");
        await opened.Page.Mouse.UpAsync();

        var moved = (await fetch.GetAttributeAsync("transform") ?? string.Empty).TrimEnd();
        Assert.NotEqual("translate(200,120)", moved);
        await Expect(badges).ToHaveAttributeAsync("transform", moved);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ExportsSvgPngAndJpeg(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        await opened.Page.Locator("[data-action='run']").ClickAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"), new() { Timeout = 15000 });
        await DeleteAsync("model");
        await Expect(opened.View.Locator(".mussel-diagram-badge-set[data-for='agent'] > .mussel-diagram-badge[data-tone='error']")).ToHaveCountAsync(1);

        var svg = XDocument.Parse(Encoding.UTF8.GetString(await DownloadAsync("SVG")));
        XNamespace ns = "http://www.w3.org/2000/svg";
        var root = svg.Root!;
        var width = Int32.Parse(root.Attribute("width")!.Value, CultureInfo.InvariantCulture);
        var height = Int32.Parse(root.Attribute("height")!.Value, CultureInfo.InvariantCulture);
        Assert.Equal($"0 0 {width} {height}", root.Attribute("viewBox")!.Value);
        Assert.Empty(root.Descendants(ns + "use"));
        Assert.Empty(root.Descendants(ns + "title"));
        Assert.DoesNotContain(root.Descendants(), static x => x.Attribute("class") is not null);
        Assert.Contains(root.Descendants(ns + "tspan"), static x => x.Value == "毎朝の受注チェック");
        Assert.Contains(root.Descendants(ns + "text"), static x => x.Value == "12 件");
        Assert.Contains(root.Descendants(ns + "text"), static x => x.Value == "完了");
        var agent = root.Descendants(ns + "g").Single(static x => x.Attribute("data-id")?.Value == "agent");
        Assert.NotNull(agent.Elements(ns + "rect").First().Attribute("stroke"));
        Assert.Contains(root.Descendants(ns + "g"), static x => x.Attribute("data-id")?.Value == "idle");

        var png = await DownloadAsync("PNG");
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
        Assert.Equal(width * 2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(height * 2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

        var jpeg = await DownloadAsync("JPEG");
        Assert.Equal([0xFF, 0xD8, 0xFF], jpeg[..3]);
    }

    [Fact]
    public async Task ExportedIconsKeepTheUsesThatPointInsideThem()
    {
        opened = await app.OpenAsync("workflow", "server");
        await opened.Page.EvaluateAsync(
            """
            () => {
                const use = document.querySelector("g.mussel-diagram-node[data-id='start'] use");
                const symbol = document.getElementById(use.getAttribute('href').slice(1));
                symbol.insertAdjacentHTML('beforeend', '<g id="probe"><path d="M0 0h4v4H0z"/></g><use href="#probe" x="8"/><use href="#missing"/>');
            }
            """);

        var svg = XDocument.Parse(Encoding.UTF8.GetString(await DownloadAsync("SVG")));

        XNamespace ns = "http://www.w3.org/2000/svg";
        var start = svg.Root!.Descendants(ns + "g").Single(static x => x.Attribute("data-id")?.Value == "start");
        var target = Assert.Single(start.Descendants(ns + "use")).Attribute("href")!.Value[1..];
        Assert.StartsWith("probe-e", target, StringComparison.Ordinal);
        Assert.Contains(start.Descendants(ns + "g"), x => x.Attribute("id")?.Value == target);
    }

    [Fact]
    public async Task ExportedMarkersHaveTheColorOfTheirTypeInsteadOfTheContextStroke()
    {
        opened = await app.OpenAsync("workflow", "server");
        await Expect(opened.View.Locator("g.mussel-diagram-link[data-id='start-fetch']")).ToHaveCountAsync(1);

        var svg = XDocument.Parse(Encoding.UTF8.GetString(await DownloadAsync("SVG")));

        XNamespace ns = "http://www.w3.org/2000/svg";
        var root = svg.Root!;
        Assert.DoesNotContain(root.Descendants().Attributes(), static x => x.Value.Contains("context-", StringComparison.Ordinal));
        var line = root.Descendants(ns + "g").Single(static x => x.Attribute("data-id")?.Value == "start-fetch").Elements(ns + "path").Single();
        var marker = root.Descendants(ns + "marker").Single(x => $"url(#{x.Attribute("id")?.Value})" == line.Attribute("marker-end")?.Value);
        Assert.Matches("^#[0-9A-F]{6}$", line.Attribute("stroke")?.Value);
        Assert.Equal(line.Attribute("stroke")?.Value, marker.Elements().Single().Attribute("fill")?.Value);
    }

    [Fact]
    public async Task TheMarkerOfALinkTakesTheColorOfItsLine()
    {
        opened = await app.OpenAsync("workflow", "server");
        var link = opened.View.Locator("g.mussel-diagram-link[data-id='start-fetch']");
        var middle = await opened.Page.EvaluateAsync<double[]>(
            """
            () => {
                const path = document.querySelector("g.mussel-diagram-link[data-id='start-fetch'] > .mussel-diagram-link-hit");
                const point = path.getPointAtLength(path.getTotalLength() / 2).matrixTransform(path.getScreenCTM());
                return [point.x, point.y];
            }
            """);
        await opened.Page.Mouse.ClickAsync((float)middle[0], (float)middle[1]);
        await Expect(link).ToHaveAttributeAsync("data-selected", string.Empty);
        var (selectedLine, selectedMarker) = await MarkerAndLineAsync("start-fetch");
        await opened.View.FocusAsync();
        await opened.Page.Keyboard.PressAsync("Escape");
        await Expect(link).Not.ToHaveAttributeAsync("data-selected", string.Empty);

        await opened.Page.Locator("[data-action='run']").ClickAsync();
        await Expect(link).ToHaveClassAsync(new Regex("mussel-diagram-state-flowed"), new() { Timeout = 15000 });
        var (flowedLine, flowedMarker) = await MarkerAndLineAsync("start-fetch");

        Assert.Equal(selectedLine, selectedMarker);
        Assert.Equal(flowedLine, flowedMarker);
        Assert.NotEqual(selectedLine, flowedLine);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task ABadgePulledAsideMovesItsElementInsteadOfBeingPressed(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var agent = opened.View.Locator("g.mussel-diagram-node[data-id='agent']");
        var badge = opened.View.Locator(".mussel-diagram-badge-set[data-for='agent'] .mussel-diagram-badge[data-clickable]");
        await opened.Page.Locator("[data-action='run']").ClickAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"), new() { Timeout = 15000 });
        await Expect(badge.Locator("text")).ToHaveTextAsync("1");
        await Expect(agent).ToHaveAttributeAsync("transform", "translate(520,60)");

        var box = await badge.BoundingBoxAsync() ?? throw new InvalidOperationException("The badge is not shown.");
        await opened.Page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(box.X + (box.Width / 2) + 60, box.Y + (box.Height / 2) - 80, new() { Steps = 8 });
        await opened.Page.Mouse.UpAsync();

        await Expect(agent).ToHaveAttributeAsync("data-selected", string.Empty);
        await Expect(agent).Not.ToHaveAttributeAsync("transform", "translate(520,60)");
        await Expect(badge.Locator("text")).ToHaveTextAsync("1");
        await Expect(opened.View.Locator("g.mussel-diagram-node.mussel-diagram-state-running")).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheHandlesFollowTheBadgesWhenOnlyTheirWidthOrTheirClickChanges(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var handles = opened.View.Locator(".mussel-diagram-overlay [data-handle]");
        var top = opened.View.Locator(".mussel-diagram-overlay [data-handle='n']");
        await opened.View.Locator("g.mussel-diagram-node[data-id='agent'] > .mussel-diagram-shape").ClickAsync(new() { Position = new() { X = 120, Y = 30 } });
        await opened.Page.Locator("[data-action='run']").ClickAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"), new() { Timeout = 15000 });
        await Expect(handles).ToHaveCountAsync(7);
        var before = await SamplePage.BoxOfAsync(top);

        await opened.Page.EvaluateAsync(
            """
            () => {
                const proto = CanvasRenderingContext2D.prototype;
                const measure = proto.measureText;
                proto.measureText = function (text) { return { width: measure.call(this, text).width + (text === '1' ? 90 : 0) }; };
                document.fonts.dispatchEvent(new Event('loadingdone'));
            }
            """);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        var after = await SamplePage.BoxOfAsync(top);
        Assert.True(after.X < before.X - 5);

        await opened.View.Locator(".mussel-diagram-badge-set[data-for='agent'] .mussel-diagram-badge[data-clickable]").EvaluateAsync("badge => badge.removeAttribute('data-clickable')");
        await Expect(handles).ToHaveCountAsync(8);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task TheHandlesLeaveThePortsAndThePressedBadgesFree(string mode)
    {
        opened = await app.OpenAsync("workflow", mode);
        var handles = opened.View.Locator(".mussel-diagram-overlay [data-handle]");
        var agent = opened.View.Locator("g.mussel-diagram-node[data-id='agent']");
        await agent.Locator(":scope > .mussel-diagram-shape").ClickAsync(new() { Position = new() { X = 120, Y = 30 } });
        await Expect(handles).ToHaveCountAsync(8);

        await opened.Page.Locator("[data-action='run']").ClickAsync();
        await Expect(opened.View.Locator("g.mussel-diagram-node[data-id='reply']")).ToHaveClassAsync(new Regex("mussel-diagram-state-done"), new() { Timeout = 15000 });
        await Expect(handles).ToHaveCountAsync(7);
        await Expect(opened.View.Locator(".mussel-diagram-overlay [data-handle='ne']")).ToHaveCountAsync(0);

        var port = await agent.Locator("> circle.mussel-diagram-port[data-port='out']").BoundingBoxAsync() ?? throw new InvalidOperationException("The port is not shown.");
        await opened.Page.Mouse.MoveAsync(port.X + (port.Width / 2), port.Y + (port.Height / 2));
        await opened.Page.Mouse.DownAsync();
        await opened.Page.Mouse.MoveAsync(port.X + 60, port.Y + 60, new() { Steps = 5 });
        await Expect(opened.View.Locator(".mussel-diagram-overlay .mussel-diagram-preview-link")).ToHaveCountAsync(1);
        await opened.Page.Keyboard.PressAsync("Escape");
        await opened.Page.Mouse.UpAsync();
    }

    private async Task DeleteAsync(string id)
    {
        var node = opened!.View.Locator($"g.mussel-diagram-node[data-id='{id}']");
        var box = await node.Locator(":scope > .mussel-diagram-shape").BoundingBoxAsync().ConfigureAwait(true) ?? throw new InvalidOperationException("The node is not shown.");
        await opened.Page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2)).ConfigureAwait(true);
        await Expect(node).ToHaveAttributeAsync("data-selected", string.Empty).ConfigureAwait(true);
        await opened.Page.Keyboard.PressAsync("Delete").ConfigureAwait(true);
        await Expect(node).ToHaveCountAsync(0).ConfigureAwait(true);
    }

    private async Task<(string Line, string Marker)> MarkerAndLineAsync(string id)
    {
        var page = opened!.Page;
        var point = await page.EvaluateAsync<double[]>(
            """
            (id) => {
                const line = document.querySelector(`g.mussel-diagram-link[data-id='${id}'] > .mussel-diagram-link-line`);
                const length = line.getTotalLength();
                const end = line.getPointAtLength(length);
                const before = line.getPointAtLength(length - 1);
                const distance = Math.hypot(end.x - before.x, end.y - before.y);
                const inside = new DOMPoint(end.x + (((end.x - before.x) / distance) * 4), end.y + (((end.y - before.y) / distance) * 4)).matrixTransform(line.getScreenCTM());
                return [inside.x, inside.y];
            }
            """,
            id).ConfigureAwait(true);
        var line = await page.EvaluateAsync<string>("(id) => getComputedStyle(document.querySelector(`g.mussel-diagram-link[data-id='${id}'] > .mussel-diagram-link-line`)).stroke", id).ConfigureAwait(true);
        var png = await page.ScreenshotAsync(new() { Clip = new() { X = (float)Math.Floor(point[0]), Y = (float)Math.Floor(point[1]), Width = 1, Height = 1 } }).ConfigureAwait(true);
        var marker = await page.EvaluateAsync<string>(
            """
            async (data) => {
                const bytes = Uint8Array.from(atob(data), (c) => c.charCodeAt(0));
                const bitmap = await createImageBitmap(new Blob([bytes], { type: 'image/png' }));
                const canvas = new OffscreenCanvas(1, 1);
                const context = canvas.getContext('2d');
                context.drawImage(bitmap, 0, 0);
                const [r, g, b] = context.getImageData(0, 0, 1, 1).data;
                return `rgb(${r}, ${g}, ${b})`;
            }
            """,
            Convert.ToBase64String(png)).ConfigureAwait(true);
        return (line, marker);
    }

    private async Task<byte[]> DownloadAsync(string format)
    {
        var page = opened!.Page;
        await page.Locator("[data-action='export-menu'] button").First.ClickAsync().ConfigureAwait(true);
        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Menuitem, new() { Name = format, Exact = true }).ClickAsync()).ConfigureAwait(true);
        var path = await download.PathAsync().ConfigureAwait(true);
        return await File.ReadAllBytesAsync(path).ConfigureAwait(true);
    }
}
