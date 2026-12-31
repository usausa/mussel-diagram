namespace MusselDiagram;

using System.Text.Json;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed class MusselDiagramViewTests : BunitContext
{
    private const string EmptyExport = "{\"missing\":[],\"empty\":true}";

    private const string DrawnExport = """{"empty":false,"tooLarge":false,"missing":[]}""";

    private const string TooLargeExport = """{"empty":false,"tooLarge":true,"missing":[]}""";

    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "service",
                Look = new DiagramLook { Shape = DiagramShape.Ellipse, Fill = "#ffeecc", Icon = "test:gear" },
                Slots = [new DiagramLabelSlot { Name = "name", Placement = DiagramLabelPlacement.Below, MaxLines = 2, KeepWithNext = ["AWS", "Amazon"] }],
                Ports = [new DiagramPortDefinition { Id = "in", Side = DiagramSide.Left, Label = "Input" }, new DiagramPortDefinition { Id = "out", Side = DiagramSide.Right }]
            }
        ],
        GroupTypes = [new DiagramGroupType { Name = "vpc", Look = new DiagramLook { Dash = DiagramDash.Dashed } }],
        LinkTypes = [new DiagramLinkType { Name = "flow", SourceMarker = DiagramMarker.Circle }, new DiagramLinkType { Name = "line", Form = DiagramLineForm.Straight }],
        IconSets = [new DiagramIconSet { Prefix = "test", Icons = [new DiagramIcon { Id = "gear", Body = "<circle cx=\"12\" cy=\"12\" r=\"8\" />" }] }]
    };

    private static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private readonly BunitJSModuleInterop module;

    public MusselDiagramViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public void ViewDrawsTheLayersAndAttachesTheScript()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .AddUnmatched("class", "app-view"));

        Assert.Contains("app-view", cut.Find(".mussel-diagram").ClassList);
        Assert.Equal("4", cut.Find(".mussel-diagram").GetAttribute("data-version"));
        Assert.Single(cut.FindAll(".mussel-diagram-stage > svg.mussel-diagram-overlay"));
        Assert.Single(cut.FindAll(".mussel-diagram-groups > g.mussel-diagram-group[data-id='vpc']"));
        Assert.Equal(2, cut.FindAll(".mussel-diagram-nodes > g.mussel-diagram-node").Count);
        Assert.Single(cut.FindAll(".mussel-diagram-links > g.mussel-diagram-link[data-id='ab']"));
        module.VerifyInvoke("attach");
    }

    [Fact]
    public void AnEmptyIconOfAnElementHidesTheIconOfItsType()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        Assert.Single(cut.FindAll("g.mussel-diagram-node[data-id='a'] .mussel-diagram-icon"));

        diagram.Replace(((DiagramNode)diagram.Find("a")!) with { Icon = string.Empty });

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("g.mussel-diagram-node[data-id='a'] .mussel-diagram-icon")));
    }

    [Fact]
    public void BoxesCarryTheirShapeIconLabelAndPorts()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        var node = cut.Find("g.mussel-diagram-node[data-id='a']");
        Assert.Equal("service", node.GetAttribute("data-type"));
        Assert.Equal("translate(40,60)", node.GetAttribute("transform"));
        Assert.Contains("--mussel-diagram-shape-fill: #ffeecc;", node.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Equal("40", node.QuerySelector("ellipse")!.GetAttribute("rx"));
        var symbolId = cut.Find("defs > symbol").GetAttribute("id");
        Assert.Equal($"#{symbolId}", node.QuerySelector("use.mussel-diagram-icon")!.GetAttribute("href"));
        var label = node.QuerySelector("text.mussel-diagram-label")!;
        Assert.Equal("Web server", label.GetAttribute("data-label"));
        Assert.Equal("2", label.GetAttribute("data-lines"));
        Assert.Equal("AWS Amazon", label.GetAttribute("data-keep"));
        Assert.Equal("top", label.GetAttribute("data-valign"));
        Assert.Equal("44", label.GetAttribute("y"));
        Assert.Empty(label.ChildNodes);
        Assert.Equal(["in", "out"], node.QuerySelectorAll("circle.mussel-diagram-port").Select(static x => x.GetAttribute("data-port")));
        Assert.Equal(["Input", null], node.QuerySelectorAll("circle.mussel-diagram-port").Select(static x => x.QuerySelector("title")?.TextContent));

        var group = cut.Find("g.mussel-diagram-group[data-id='vpc']");
        Assert.Contains("--mussel-diagram-shape-dash: 6 4;", group.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Equal("Production", group.QuerySelector("text")!.GetAttribute("data-label"));
    }

    [Fact]
    public void LinksAndUnregisteredTypesAreDrawn()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        var line = cut.Find("g.mussel-diagram-link[data-id='ab'] > path.mussel-diagram-link-line");
        Assert.Equal("M130,80L290,80", line.GetAttribute("d"));
        Assert.Equal("M120,80L300,80", cut.Find("g.mussel-diagram-link[data-id='ab'] > path.mussel-diagram-link-hit").GetAttribute("d"));
        Assert.StartsWith("url(#mussel-diagram-", line.GetAttribute("marker-start"), StringComparison.Ordinal);
        Assert.StartsWith("url(#mussel-diagram-", line.GetAttribute("marker-end"), StringComparison.Ordinal);

        var unknown = cut.Find("g.mussel-diagram-node[data-id='b']");
        Assert.Contains("mussel-diagram-unregistered", unknown.ClassList);
        Assert.Equal("legacy", unknown.QuerySelector("text")!.GetAttribute("data-label"));
    }

    [Fact]
    public async Task OnlyChangedElementsAreDrawnAgain()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var boxes = cut.FindComponents<DiagramBoxView>().ToDictionary(static x => x.Instance.Box.Id);
        var links = cut.FindComponents<DiagramLinkView>().ToDictionary(static x => x.Instance.Link.Id);
        var (a, b, vpc, ab) = (boxes["a"].RenderCount, boxes["b"].RenderCount, boxes["vpc"].RenderCount, links["ab"].RenderCount);

        await cut.InvokeAsync(() => diagram.Move(["a"], new DiagramPoint(10, 0)));

        Assert.Equal(a + 1, boxes["a"].RenderCount);
        Assert.Equal(b, boxes["b"].RenderCount);
        Assert.Equal(vpc, boxes["vpc"].RenderCount);
        Assert.Equal(ab + 1, links["ab"].RenderCount);
        Assert.Equal("translate(50,60)", cut.Find("g.mussel-diagram-node[data-id='a']").GetAttribute("transform"));
        Assert.Equal("5", cut.Find(".mussel-diagram").GetAttribute("data-version"));
    }

    [Fact]
    public async Task AHiddenViewKeepsTheElementsItDrew()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 200, 200));
        var drawn = Drawn();

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(2, -5000, 0, 0, 0));

        Assert.NotEmpty(drawn);
        Assert.Equal(drawn, Drawn());

        string?[] Drawn() => [.. cut.FindAll("g[data-id]").Select(static x => x.GetAttribute("data-id"))];
    }

    [Fact]
    public async Task AViewAttachedWhileHiddenKeepsTheElementsUntilItIsShown()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var drawn = cut.FindAll("g[data-id]").Count;

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -5000, 0, 1280, 0));

        Assert.Equal(drawn, cut.FindAll("g[data-id]").Count);

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -5000, 0, 1280, 200));

        Assert.Empty(cut.FindAll("g[data-id]"));
    }

    [Fact]
    public async Task ElementsFarOutsideTheViewAreNotDrawn()
    {
        DiagramViewport? reported = null;
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ViewportChanged, viewport => reported = viewport));

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -1000, 0, 200, 200));

        Assert.Empty(cut.FindAll("g.mussel-diagram-node"));
        Assert.Empty(cut.FindAll("g.mussel-diagram-group"));
        Assert.Empty(cut.FindAll("g.mussel-diagram-link"));
        Assert.Equal(new DiagramRect(1000, 0, 200, 200), reported?.VisibleBounds);
        Assert.Equal(new DiagramPoint(1100, 100), cut.Instance.Center);

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(2, 0, 0, 200, 200));

        Assert.Equal(["a"], cut.FindAll("g.mussel-diagram-node").Select(static x => x.GetAttribute("data-id")));
        Assert.Single(cut.FindAll("g.mussel-diagram-group"));
        Assert.Single(cut.FindAll("g.mussel-diagram-link"));
        Assert.Equal(2, cut.Instance.Zoom);
    }

    [Fact]
    public async Task PansInsideTheDrawnAreaDoNotDrawAgain()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 200, 200));
        var renders = cut.RenderCount;

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -50, -50, 200, 200));

        Assert.Equal(renders, cut.RenderCount);
        Assert.Equal(new DiagramPoint(150, 150), cut.Instance.Center);

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -500, 0, 200, 200));

        Assert.True(cut.RenderCount > renders);
    }

    [Fact]
    public async Task AMoveOfTheViewDrawsWhatItLeavesAndPassesUntilItEnds()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "between", Type = "service", Bounds = new DiagramRect(900, 60, 80, 40) });
        diagram.Add(new DiagramNode { Id = "there", Type = "service", Bounds = new DiagramRect(1700, 60, 80, 40) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 600, 200));

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -1600, 0, 600, 200, new DiagramRect(0, 0, 600, 200)));

        Assert.Equal(["a", "b", "between", "there"], NodesOf(cut));
        Assert.Equal(new DiagramPoint(1900, 100), cut.Instance.Center);

        await cut.InvokeAsync(cut.Instance.OnGlideEnded);
        var renders = cut.RenderCount;

        Assert.Equal(["there"], NodesOf(cut));

        await cut.InvokeAsync(cut.Instance.OnGlideEnded);

        Assert.Equal(renders, cut.RenderCount);
    }

    [Fact]
    public async Task ALongMoveOfTheViewDrawsOnlyItsTwoEnds()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "between", Type = "service", Bounds = new DiagramRect(3000, 60, 80, 40) });
        diagram.Add(new DiagramNode { Id = "there", Type = "service", Bounds = new DiagramRect(6000, 60, 80, 40) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -5900, 0, 600, 200, new DiagramRect(0, 0, 600, 200)));

        Assert.Equal(["a", "b", "there"], NodesOf(cut));

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -5900, 0, 600, 200));

        Assert.Equal(["there"], NodesOf(cut));
    }

    [Fact]
    public async Task AMoveInsideTheDrawnAreaDoesNotDrawAgain()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 200, 200));
        var renders = cut.RenderCount;

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -50, -50, 200, 200, new DiagramRect(0, 0, 200, 200)));
        await cut.InvokeAsync(cut.Instance.OnGlideEnded);

        Assert.Equal(renders, cut.RenderCount);

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 200, 200, new DiagramRect(400, 0, 200, 200)));

        Assert.NotEqual(renders, cut.RenderCount);
    }

    [Theory]
    [InlineData(null, 200)]
    [InlineData(0, 0)]
    [InlineData(-10, 0)]
    [InlineData(350, 350)]
    public async Task TheScriptLearnsTheDurationOfTheMoves(int? milliseconds, double expected)
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters =>
        {
            parameters.Add(static p => p.Diagram, CreateDiagram());
            if (milliseconds is { } value)
            {
                parameters.Add(static p => p.ViewportAnimationDuration, TimeSpan.FromMilliseconds(value));
            }
        });

        cut.Render(static parameters => parameters.Add(static p => p.ReadOnly, true));

        await cut.WaitForAssertionAsync(() => Assert.NotEmpty(controller.Invocations["setOptions"]));
        Assert.Equal(expected, ((JsonElement)controller.Invocations["setOptions"][^1].Arguments[0]!).GetProperty("animationDuration").GetDouble());
    }

    [Fact]
    public async Task AnAppThatDrawsOnViewportChangesDrawsTheViewOnce()
    {
        var plain = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var host = Render<ViewportHost>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var view = host.FindComponent<MusselDiagramView>();
        var (alone, hosted) = (plain.RenderCount, view.RenderCount);

        await plain.InvokeAsync(() => plain.Instance.OnViewportChanged(2, 0, 0, 200, 200));
        await host.InvokeAsync(() => view.Instance.OnViewportChanged(2, 0, 0, 200, 200));

        Assert.Equal(plain.RenderCount - alone, view.RenderCount - hosted);
        Assert.Equal(2, host.Instance.Zoom);
    }

    [Fact]
    public async Task LoadingSendsTheWholeTableAgain()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var diagram = CreateDiagram();
        var other = new Diagram(Schema);
        other.Add(new DiagramNode { Id = "c", Type = "service", Bounds = new DiagramRect(0, 0, 80, 40) });
        var json = other.ToJson();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => cut.Instance.OnSelectionChangedAsync(["a", "b"]));

        await cut.InvokeAsync(() => diagram.LoadJson(json));

        Assert.Equal(["c"], cut.FindAll("g.mussel-diagram-node").Select(static x => x.GetAttribute("data-id")));
        Assert.Empty(cut.Instance.SelectedIds);
        controller.VerifyInvoke("setTable");
        Assert.Empty(controller.Invocations["applyChanges"]);
    }

    [Fact]
    public async Task AnotherDiagramTellsTheScriptToDropWhatItShowsAhead()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var diagram = CreateDiagram();
        var other = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => diagram.LoadJson(other.ToJson()));
        await cut.WaitForAssertionAsync(() => Assert.NotEmpty(controller.Invocations["setTable"]));
        var loaded = controller.Invocations["setTable"].Count;

        cut.Render(parameters => parameters.Add(static p => p.Diagram, other));

        await cut.WaitForAssertionAsync(() => Assert.True(controller.Invocations["setTable"].Count > loaded));
        Assert.Equal((false, true), ((bool)controller.Invocations["setTable"][loaded - 1].Arguments[1]!, (bool)controller.Invocations["setTable"][^1].Arguments[1]!));
    }

    [Fact]
    public async Task APaletteBeforeTheViewFollowsAnotherDiagram()
    {
        var other = new Diagram(new DiagramSchema { NodeTypes = [new DiagramNodeType { Name = "printer" }] });
        var host = Render<PaletteFirstHost>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await host.WaitForAssertionAsync(() => Assert.Contains("service", host.FindAll(".mussel-diagram-palette-item").Select(static x => x.GetAttribute("data-mussel-type"))));

        host.Render(parameters => parameters.Add(static p => p.Diagram, other));

        Assert.Equal(["printer"], host.FindAll(".mussel-diagram-palette-item").Select(static x => x.GetAttribute("data-mussel-type")));
    }

    [Fact]
    public async Task ChangesThatWaitForTheScriptAreSentInOneCall()
    {
        var runtime = new LateRuntime { Module = { Hold = "attach" } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));

        await cut.InvokeAsync(() =>
        {
            diagram.Move(["b"], new DiagramPoint(10, 0));
            diagram.Add(new DiagramNode { Id = "c", Type = "service", Bounds = new DiagramRect(300, 200, 80, 40) });
            diagram.Delete(["c"]);
            diagram.Add(new DiagramNode { Id = "c", Type = "service", Bounds = new DiagramRect(320, 200, 80, 40) });
            diagram.Add(new DiagramNode { Id = "d", Type = "service", Bounds = new DiagramRect(300, 300, 80, 40) });
        });

        await cut.InvokeAsync(runtime.Module.Resume.SetResult);
        cut.Render();

        var sent = Assert.Single(runtime.Module.Calls.Select(static (name, index) => (name, index)), static x => x.name == "applyChanges");
        var changes = (JsonElement)runtime.Module.Arguments[sent.index]![0]!;
        Assert.Equal(cut.Instance.ScriptVersion, changes.GetProperty("version").GetInt64());
        Assert.Equal(["b", "c", "d"], changes.GetProperty("boxes").EnumerateArray().Select(static x => x.GetProperty("id").GetString()));
        Assert.Equal(320, changes.GetProperty("boxes")[1].GetProperty("x").GetDouble());
        Assert.Equal(["c"], changes.GetProperty("removed").EnumerateArray().Select(static x => x.GetString()));
    }

    [Fact]
    public async Task ChangesWhileTheScriptIsAttachedAreSentAfterIt()
    {
        var runtime = new LateRuntime { Module = { Hold = "attach" } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var diagram = CreateDiagram();
        var other = new Diagram(Schema);
        other.Add(new DiagramNode { Id = "c", Type = "service", Bounds = new DiagramRect(0, 0, 80, 40) });
        var json = other.ToJson();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));

        await cut.InvokeAsync(() => diagram.LoadJson(json));
        cut.Render(static parameters => parameters.Add(static p => p.ReadOnly, true));
        await cut.InvokeAsync(runtime.Module.Resume.SetResult);

        var after = runtime.Module.Calls.SkipWhile(static x => x != "ready").ToList();
        Assert.Contains("setOptions", after);
        Assert.Contains("setTable", after);
    }

    [Fact]
    public async Task ChangesOfTheOrderSendTheWholeTableAgain()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var tables = controller.Invocations["setTable"].Count;

        await cut.InvokeAsync(() => diagram.Move(["b"], new DiagramPoint(10, 0)));
        await cut.InvokeAsync(() => diagram.Add(new DiagramNode { Id = "c", Type = "service", Bounds = new DiagramRect(300, 200, 80, 40) }));
        var appended = controller.Invocations["setTable"].Count;
        await cut.InvokeAsync(() => diagram.SendToBack(["c"]));
        var reordered = controller.Invocations["setTable"].Count;
        await cut.InvokeAsync(() => diagram.Delete(["a"]));
        await cut.InvokeAsync(diagram.Undo);
        var restored = controller.Invocations["setTable"].Count;

        Assert.Equal(tables, appended);
        Assert.Equal(appended + 1, reordered);
        Assert.Equal(reordered + 1, restored);
    }

    [Fact]
    public async Task AnExportKeepsEveryElementUntilTheOtherExportEnds()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var svg = controller.Setup<string>("exportDiagram", static x => FormatOf(x) == "svg");
        var png = controller.Setup<string>("exportDiagram", static x => FormatOf(x) == "png");
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -1000, 0, 200, 200));
        Task<DiagramExportResult>[] exports = [];

        await cut.InvokeAsync(() =>
        {
            exports = [cut.Instance.ExportSvgAsync(), cut.Instance.ExportImageAsync()];
        });
        await cut.InvokeAsync(() => svg.SetResult(EmptyExport));
        await exports[0].WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.Equal(2, cut.FindAll("g.mussel-diagram-node").Count);

        await cut.InvokeAsync(() => png.SetResult(EmptyExport));
        await exports[1].WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.Empty(cut.FindAll("g.mussel-diagram-node"));
    }

    [Fact]
    public async Task ImagesThatCouldNotBeEmbeddedComeWithAMessage()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetResult("""{"missing":[{"url":"https://example.com/a.png","ids":["a"]}],"empty":true}""");
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Task<DiagramExportResult>? export = null;

        await cut.InvokeAsync(() =>
        {
            export = cut.Instance.ExportSvgAsync();
        });
        var result = await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        var issue = Assert.Single(result.Issues);
        Assert.Equal("The image 'https://example.com/a.png' couldn't be embedded.", issue.Message);
    }

    [Theory]
    [InlineData(false, "vpc", "a,vpc,zone")]
    [InlineData(true, "vpc,b", "a,ab,b,vpc,zone")]
    [InlineData(false, "ab", "ab")]
    [InlineData(true, "team", "b,bc,c,team")]
    [InlineData(false, "zone", "a,vpc,zone")]
    [InlineData(true, "b,c", "b,bc,c,team")]
    [InlineData(false, "b", "b")]
    [InlineData(true, "a,a,missing", "a")]
    [InlineData(false, "missing", "")]
    public async Task ChosenElementsAreSentWithTheirContentsAndTheLinksBetweenThem(bool image, string chosen, string expected)
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetResult(EmptyExport);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateExportDiagram()));

        await ExportAsync(cut, image, chosen.Split(','), null);

        var options = ExportOptionsOf(controller);
        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries), options.GetProperty("ids").EnumerateArray().Select(static x => x.GetString()).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutChosenElementsOrBoundsTheWholeDiagramIsExported(bool image)
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetResult(EmptyExport);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateExportDiagram()));

        await ExportAsync(cut, image, [], null);
        await ExportAsync(cut, image, null, null);

        foreach (var invocation in controller.Invocations["exportDiagram"])
        {
            var options = Assert.IsType<JsonElement>(invocation.Arguments[0]);
            Assert.False(options.TryGetProperty("ids", out _));
            Assert.False(options.TryGetProperty("bounds", out _));
        }
    }

    [Theory]
    [InlineData(false, 10, -20, 300, 200, true)]
    [InlineData(true, 10, -20, 300, 200, true)]
    [InlineData(false, 10, -20, 0, 200, false)]
    [InlineData(true, 10, -20, 300, -1, false)]
    [InlineData(false, Double.NaN, -20, 300, 200, false)]
    [InlineData(true, 10, Double.NegativeInfinity, 300, 200, false)]
    [InlineData(false, 10, -20, Double.PositiveInfinity, 200, false)]
    public async Task BoundsAreSentOnlyWhenTheyAreFiniteWithAnArea(bool image, double x, double y, double width, double height, bool sent)
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetResult(EmptyExport);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateExportDiagram()));

        await ExportAsync(cut, image, null, new DiagramRect(x, y, width, height));

        var options = ExportOptionsOf(controller);
        Assert.Equal(sent, options.TryGetProperty("bounds", out var bounds));
        if (sent)
        {
            Assert.Equal([x, y, width, height], [bounds.GetProperty("x").GetDouble(), bounds.GetProperty("y").GetDouble(), bounds.GetProperty("width").GetDouble(), bounds.GetProperty("height").GetDouble()]);
        }
    }

    [Theory]
    [InlineData(Double.NaN, Double.NaN, Double.NaN, 1, 0.92, 10)]
    [InlineData(Double.PositiveInfinity, Double.NegativeInfinity, Double.PositiveInfinity, 1, 0.92, 10)]
    [InlineData(0, -0.1, Double.NegativeInfinity, 1, 0.92, 10)]
    [InlineData(-2, 1.5, -5, 1, 0.92, -5)]
    [InlineData(0.5, 0, 0, 0.5, 0, 0)]
    [InlineData(4, 1, 20, 4, 1, 20)]
    public async Task AScaleAQualityOrAMarginOutOfItsRangeCountsAsItsDefault(double scale, double quality, double margin, double sentScale, double sentQuality, double sentMargin)
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetResult(EmptyExport);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateExportDiagram()));
        Task<DiagramExportResult>? export = null;

        await cut.InvokeAsync(() =>
        {
            export = cut.Instance.ExportImageAsync(new DiagramImageExportOptions { Scale = scale, Quality = quality, Margin = margin });
        });
        await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);

        var options = ExportOptionsOf(controller);
        Assert.Equal([sentScale, sentQuality, sentMargin], [options.GetProperty("scale").GetDouble(), options.GetProperty("quality").GetDouble(), options.GetProperty("margin").GetDouble()]);
    }

    [Theory]
    [InlineData(Double.NaN, 10)]
    [InlineData(Double.PositiveInfinity, 10)]
    [InlineData(-5, -5)]
    [InlineData(20, 20)]
    public async Task AMarginOfAnSvgThatIsNotFiniteCountsAsItsDefault(double margin, double sent)
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetResult(EmptyExport);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateExportDiagram()));
        Task<DiagramExportResult>? export = null;

        await cut.InvokeAsync(() =>
        {
            export = cut.Instance.ExportSvgAsync(new DiagramSvgExportOptions { Margin = margin });
        });
        await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(sent, ExportOptionsOf(controller).GetProperty("margin").GetDouble());
    }

    [Theory]
    [InlineData(DiagramImageFormat.Png, false, true, true)]
    [InlineData(DiagramImageFormat.Png, false, false, false)]
    [InlineData(DiagramImageFormat.Png, true, true, true)]
    [InlineData(DiagramImageFormat.Png, true, false, false)]
    [InlineData(DiagramImageFormat.Jpeg, false, true, false)]
    public async Task TheDiagramIsEmbeddedWhenChosenExceptInJpeg(DiagramImageFormat format, bool svg, bool embed, bool embedded)
    {
        var image = svg ? """<svg xmlns="http://www.w3.org/2000/svg"><g/></svg>"""u8.ToArray() : format == DiagramImageFormat.Png ? TinyPng : [0xFF, 0xD8, 0xFF, 0xD9];
        var diagram = CreateExportDiagram();

        var content = await ExportContentAsync(diagram, image, svg ? new DiagramSvgExportOptions { EmbedDiagram = embed } : new DiagramImageExportOptions { Format = format, EmbedDiagram = embed });

        if (embedded)
        {
            Assert.NotEqual(image, content);
            using var stream = new MemoryStream(content);
            Assert.True(SnapshotContent.Same(diagram.Snapshot, (await DiagramJson.ReadAsync(stream, diagram.Schema, Xunit.TestContext.Current.CancellationToken)).Snapshot));
        }
        else
        {
            Assert.Equal(image, content);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheEmbeddedDiagramHasWhatIsWritten(bool svg)
    {
        var image = svg ? """<svg xmlns="http://www.w3.org/2000/svg"><g/></svg>"""u8.ToArray() : TinyPng;
        var diagram = CreateExportDiagram();

        var content = await ExportContentAsync(diagram, image, svg ? new DiagramSvgExportOptions { EmbedDiagram = true, ElementIds = ["vpc", "b"] } : new DiagramImageExportOptions { EmbedDiagram = true, ElementIds = ["vpc", "b"] });

        using var stream = new MemoryStream(content);
        var snapshot = (await DiagramJson.ReadAsync(stream, diagram.Schema, Xunit.TestContext.Current.CancellationToken)).Snapshot;
        Assert.Equal(["vpc", "zone"], snapshot.Groups.Select(static x => x.Id));
        Assert.Equal(["a", "b"], snapshot.Nodes.Select(static x => x.Id));
        Assert.Equal(["ab"], snapshot.Links.Select(static x => x.Id));
    }

    [Theory]
    [InlineData("c", null, null, "vpc,team(b),zone(vpc),a,b,ab")]
    [InlineData("vpc", null, null, "team(b,c),b,c,bc")]
    [InlineData(null, "vpc", null, "a")]
    [InlineData("a", null, "vpc,b", "vpc,zone(vpc),b")]
    public async Task TheEmbeddedDiagramHasOnlyWhatTheViewShows(string? hidden, string? root, string? ids, string expected)
    {
        var diagram = CreateExportDiagram();

        var content = await ExportContentAsync(diagram, TinyPng, new DiagramImageExportOptions { EmbedDiagram = true, ElementIds = [.. ids?.Split(',') ?? []] }, hidden?.Split(','), root);

        using var stream = new MemoryStream(content);
        var snapshot = (await DiagramJson.ReadAsync(stream, diagram.Schema, Xunit.TestContext.Current.CancellationToken)).Snapshot;
        Assert.Equal(expected, String.Join(',', snapshot.Groups.Select(static x => x.MemberIds.IsEmpty ? x.Id : $"{x.Id}({String.Join(',', x.MemberIds)})").Concat(snapshot.Nodes.Select(static x => x.Id)).Concat(snapshot.Links.Select(static x => x.Id))));
        Assert.All(snapshot.Nodes, x => Assert.Equal(snapshot.Contains("vpc") && (x.Id == "a") ? "vpc" : null, x.ParentId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnExportWaitsForTheRoutesStillBeingComputed(bool whileMeasuring)
    {
        var controller = module.SetupModule("attach", static _ => true);
        var fitted = controller.SetupVoid("whenFitted");
        controller.Setup<string>("exportDiagram", static _ => true).SetResult(EmptyExport);
        var router = new HeldRouter();
        var diagram = new Diagram(Schema with { Router = router });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        if (!whileMeasuring)
        {
            await cut.InvokeAsync(AddLink);
        }

        Task<DiagramExportResult>? export = null;

        await cut.InvokeAsync(() =>
        {
            export = cut.Instance.ExportSvgAsync();
        });
        if (whileMeasuring)
        {
            await cut.WaitForAssertionAsync(() => controller.VerifyInvoke("whenFitted"));
            await cut.InvokeAsync(AddLink);
        }

        await cut.InvokeAsync(fitted.SetVoidResult);
        await Task.Delay(300, Xunit.TestContext.Current.CancellationToken);
        var early = controller.Invocations["exportDiagram"].Count;
        await cut.InvokeAsync(router.Answer);
        await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.Equal(0, early);
        Assert.Single(controller.Invocations["exportDiagram"]);
        Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("ab")!).RouteState);

        void AddLink()
        {
            diagram.Add(new DiagramNode { Id = "a", Type = "service", Bounds = new DiagramRect(0, 0, 80, 40) });
            diagram.Add(new DiagramNode { Id = "b", Type = "service", Bounds = new DiagramRect(300, 0, 80, 40) });
            diagram.Connect(new DiagramLink { Id = "ab", Type = "flow", Source = new DiagramLinkEnd("a", "out"), Target = new DiagramLinkEnd("b", "in") });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALinkThatChangesTogetherWithItsRouteIsSentToTheScript(bool locked)
    {
        var controller = module.SetupModule("attach", static _ => true);
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await cut.InvokeAsync(() =>
        {
            using (diagram.BeginUpdate())
            {
                diagram.Move(["b"], new DiagramPoint(0, 100));
                var link = (DiagramLink)diagram.Find("ab")!;
                diagram.Replace(locked ? link with { Locked = true } : link with { Type = "line" });
            }
        });

        var changes = (JsonElement)Assert.Single(controller.Invocations["applyChanges"]).Arguments[0]!;
        var sent = Assert.Single(changes.GetProperty("links").EnumerateArray());
        Assert.Equal((locked ? "orthogonal" : "straight", !locked), (sent.GetProperty("form").GetString(), sent.GetProperty("connectable").GetBoolean()));
    }

    [Fact]
    public async Task RoutesFromTheRouterAloneAreNotSentToTheScript()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var router = new HeldRouter();
        var diagram = new Diagram(Schema with { Router = router });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() =>
        {
            diagram.Add(new DiagramNode { Id = "a", Type = "service", Bounds = new DiagramRect(0, 0, 80, 40) });
            diagram.Add(new DiagramNode { Id = "b", Type = "service", Bounds = new DiagramRect(300, 0, 80, 40) });
            diagram.Connect(new DiagramLink { Id = "ab", Type = "flow", Source = new DiagramLinkEnd("a", "out"), Target = new DiagramLinkEnd("b", "in") });
        });
        await cut.WaitForAssertionAsync(() => Assert.NotEmpty(controller.Invocations["applyChanges"]));
        var sent = controller.Invocations["applyChanges"].Count;
        var version = diagram.Snapshot.Version;

        await cut.InvokeAsync(router.Answer);
        await cut.WaitForAssertionAsync(() => Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("ab")!).RouteState));
        await cut.InvokeAsync(static () => { });

        Assert.True(diagram.Snapshot.Version > version);
        Assert.Equal(sent, controller.Invocations["applyChanges"].Count);
    }

    [Fact]
    public async Task CallsAfterTheCircuitIsGoneDoNotThrow()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetException(new JSDisconnectedException("gone"));
        controller.SetupVoid("setView", static _ => true).SetException(new JSDisconnectedException("gone"));
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Task<DiagramExportResult>? export = null;

        await cut.InvokeAsync(() =>
        {
            export = cut.Instance.ExportSvgAsync();
        });
        await cut.InvokeAsync(() => cut.Instance.SetViewportAsync(1, new DiagramPoint(0, 0)));
        var result = await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.Null(result.Content);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task AnExportEndsQuietlyWhenTheViewIsGoneWhileTheScriptExports()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var exporting = controller.Setup<string>("exportDiagram", static _ => true);
        controller.Setup<IJSStreamReference>("takeExport", static _ => true).SetException(new ObjectDisposedException("controller"));
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Task<DiagramExportResult>? export = null;

        await cut.InvokeAsync(() =>
        {
            export = cut.Instance.ExportImageAsync();
        });
        await cut.WaitForAssertionAsync(() => controller.VerifyInvoke("exportDiagram"));
        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        await cut.InvokeAsync(() => exporting.SetResult(DrawnExport));
        var result = await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.Null(result.Content);
        Assert.Empty(controller.Invocations["takeExport"]);
    }

    [Fact]
    public async Task CancellingAnExportWhileItsImageIsBuiltDropsTheImage()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var export = controller.Setup<string>("exportDiagram", static _ => true);
        controller.SetupVoid("dropExport", static _ => true);
        var cut = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        using var cancellation = new CancellationTokenSource();
        Task<DiagramExportResult>? pending = null;
        await cut.InvokeAsync(() =>
        {
            pending = cut.Instance.ExportImageAsync(null, cancellation.Token);
        });
        await cut.WaitForAssertionAsync(() => controller.VerifyInvoke("exportDiagram"));

        await cut.InvokeAsync(export.SetCanceled);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken));
        var sent = Assert.Single(controller.Invocations["exportDiagram"]);
        Assert.Equal(cancellation.Token, sent.CancellationToken);
        Assert.Equal(((JsonElement)sent.Arguments[0]!).GetProperty("number").GetInt32(), Assert.Single(controller.Invocations["dropExport"]).Arguments[0]);
        Assert.Empty(controller.Invocations["takeExport"]);
    }

    [Fact]
    public async Task CancellingAnExportWhileItsImageIsTakenReleasesTheImage()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetResult(DrawnExport);
        var take = controller.Setup<IJSStreamReference>("takeExport", static _ => true);
        var cut = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        using var cancellation = new CancellationTokenSource();
        Task<DiagramExportResult>? pending = null;
        await cut.InvokeAsync(() =>
        {
            pending = cut.Instance.ExportSvgAsync(null, cancellation.Token);
        });
        await cut.WaitForAssertionAsync(() => controller.VerifyInvoke("takeExport"));

        var reference = new StreamReference([1, 2, 3]);
        await using (reference)
        {
            await cut.InvokeAsync(cancellation.CancelAsync);
            await cut.InvokeAsync(() => take.SetResult(reference));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken));
            Assert.True(reference.IsDisposed);
        }

        Assert.False(Assert.Single(controller.Invocations["takeExport"]).CancellationToken is { CanBeCanceled: true });
        Assert.Empty(controller.Invocations["dropExport"]);
    }

    [Fact]
    public async Task AConnectionLostWhileTheImageIsTakenEndsTheExportWithoutContent()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.Setup<string>("exportDiagram", static _ => true).SetResult(DrawnExport);
        controller.Setup<IJSStreamReference>("takeExport", static _ => true).SetException(new JSDisconnectedException("gone"));
        var cut = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Task<DiagramExportResult>? pending = null;

        await cut.InvokeAsync(() =>
        {
            pending = cut.Instance.ExportSvgAsync();
        });
        var result = await pending!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);

        Assert.Equal((null, null), (result.Content, result.Error));
        controller.VerifyInvoke("takeExport");
    }

    [Fact]
    public async Task EveryExportIsTakenByItsOwnNumberOrDropped()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var answers = new Queue<string>([DrawnExport, TooLargeExport, DrawnExport]);
        var cut = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var numbers = new List<int>();
        var reference = new StreamReference([1, 2, 3]);
        await using (reference)
        {
            while (answers.TryDequeue(out var answer))
            {
                controller.Setup<string>("exportDiagram", static _ => true).SetResult(answer);
                controller.Setup<IJSStreamReference>("takeExport", static _ => true).SetResult(reference);
                Task<DiagramExportResult>? pending = null;
                await cut.InvokeAsync(() =>
                {
                    pending = cut.Instance.ExportSvgAsync();
                });
                var result = await pending!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
                Assert.Equal(answer != TooLargeExport, result.Content is not null);
                numbers.Add(((JsonElement)controller.Invocations["exportDiagram"][^1].Arguments[0]!).GetProperty("number").GetInt32());
            }
        }

        Assert.Equal(3, numbers.Distinct().Count());
        Assert.Equal([numbers[0], numbers[2]], controller.Invocations["takeExport"].Select(static x => (int)x.Arguments[0]!));
        Assert.Equal([numbers[1]], controller.Invocations["dropExport"].Select(static x => (int)x.Arguments[0]!));
    }

    [Fact]
    public async Task AnImageThatTheBrowserCannotDropIsLeft()
    {
        foreach (var error in new Exception[] { new JSException("failed"), new JSDisconnectedException("gone"), new OperationCanceledException(), new ObjectDisposedException("view") })
        {
            var controller = module.SetupModule("attach", static _ => true);
            controller.SetupVoid("dropExport", static _ => true).SetException(error);
            var target = await JSInterop.JSRuntime.InvokeAsync<IJSObjectReference>("import", MusselDiagramView.ModulePath);

            await ScriptCalls.DropExportAsync(await target.InvokeAsync<IJSObjectReference>("attach"), 1);

            controller.VerifyInvoke("dropExport");
        }
    }

    [Fact]
    public async Task SelectingSendsTheScriptTheSelectionAsItStandsAfterTheHandlers()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.SelectionChanged, ids => ids is ["a"] ? release.Task : Task.CompletedTask));
        await cut.WaitForAssertionAsync(() => Assert.NotEmpty(controller.Invocations["ready"]));

        var selecting = cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(() => new DiagramScriptBridge(cut.Instance).OnSelectionChangedAsync(["b"], 1));
        release.SetResult();
        await selecting.ConfigureAwait(true);

        Assert.Equal(["b"], cut.Instance.SelectedIds);
        Assert.Equal(["b"], (IEnumerable<string>)controller.Invocations["select"][^1].Arguments[0]!);
    }

    [Fact]
    public async Task CSharpSelectsWithTheNumberOfTheLastMessageFromTheScript()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.WaitForAssertionAsync(() => Assert.NotEmpty(controller.Invocations["ready"]));
        var bridge = new DiagramScriptBridge(cut.Instance);

        await cut.InvokeAsync(() => bridge.OnSelectionChangedAsync(["a"], 4));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b"]));
        var afterSelection = controller.Invocations["select"][^1].Arguments[1];
        await cut.InvokeAsync(() => bridge.ExecuteCommandAsync(DiagramCommands.Copy, cut.Instance.ScriptVersion, null, 7, null, null));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));

        Assert.Equal(4, afterSelection);
        Assert.Equal(7, controller.Invocations["select"][^1].Arguments[1]);
    }

    [Fact]
    public async Task ACommandFromTheScriptActsOnTheSelectionItBrought()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.SelectionChanged, ids => ids is ["b"] ? release.Task : Task.CompletedTask));
        var bridge = new DiagramScriptBridge(cut.Instance);

        var deleting = cut.InvokeAsync(() => bridge.ExecuteCommandAsync(DiagramCommands.Delete, cut.Instance.ScriptVersion, ["b"], 1, null, null));
        await cut.InvokeAsync(() => bridge.OnSelectionChangedAsync(["vpc"], 2));
        release.SetResult();
        await deleting.ConfigureAwait(true);

        Assert.False(diagram.Snapshot.Contains("b"));
        Assert.True(diagram.Snapshot.Contains("vpc"));
    }

    [Fact]
    public async Task DisposingWhileTheScriptIsAttachingReleasesWhatAttachReturns()
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Hold = "attach", Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await cut.WaitForAssertionAsync(() => Assert.Equal(["attach"], runtime.Module.Calls));

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        await cut.InvokeAsync(runtime.Module.Resume.SetResult);

        await cut.WaitForAssertionAsync(() => Assert.True(instance.Released));
        Assert.False(Renderer.UnhandledException.IsCompleted);
        Assert.Equal(["dispose"], instance.Calls);
        Assert.True(runtime.Module.Released);
    }

    [Fact]
    public async Task DisposingWhileTheCommandsAreSentStopsTheRest()
    {
        var runtime = new LateRuntime { Module = { Hold = "setCommands" } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var diagram = new Diagram(Schema with { Rules = new DiagramAppRules { InPalette = static _ => true } });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await cut.WaitForAssertionAsync(() => Assert.Contains("setCommands", runtime.Module.Calls));

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        await cut.InvokeAsync(runtime.Module.Resume.SetResult);

        Assert.False(Renderer.UnhandledException.IsCompleted);
    }

    [Fact]
    public async Task DisposingWhileTheOptionsAreSentEndsQuietly()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var setOptions = controller.SetupVoid("setOptions", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        cut.Render(static p => p.Add(static x => x.TooltipEnabled, false));
        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        await cut.InvokeAsync(setOptions.SetVoidResult);
        var ended = await Task.WhenAny(Renderer.UnhandledException, Task.Delay(500, Xunit.TestContext.Current.CancellationToken)).ConfigureAwait(true);

        Assert.NotSame(Renderer.UnhandledException, ended);
    }

    [Fact]
    public async Task DisposingTellsTheScriptAndReleasesIt()
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await cut.WaitForAssertionAsync(() => Assert.Contains("ready", instance.Calls));

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());

        Assert.Equal(["attach"], runtime.Module.Calls);
        Assert.Contains("dispose", instance.Calls);
        Assert.True(instance.Released);
        Assert.True(runtime.Module.Released);
    }

    [Fact]
    public async Task AFailedDisposeStillReleasesTheScript()
    {
        var instance = new LateModule { Fail = "dispose" };
        var runtime = new LateRuntime { Module = { Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await cut.WaitForAssertionAsync(() => Assert.Contains("ready", instance.Calls));

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());

        Assert.Contains("dispose", instance.Calls);
        Assert.True(instance.Released);
        Assert.True(runtime.Module.Released);
    }

    [Fact]
    public async Task TheScriptThatArrivesAfterTheViewIsGoneIsReleased()
    {
        var runtime = new LateRuntime();
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));

        await cut.WaitForAssertionAsync(() => Assert.True(runtime.Module.Released));
        Assert.DoesNotContain("attach", runtime.Module.Calls);
    }

    [Fact]
    public async Task CallsBeforeTheScriptIsAttachedAreAppliedInOrder()
    {
        var runtime = new LateRuntime();
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(cut.Instance.ZoomToFitAsync);
        await cut.InvokeAsync(() => cut.Instance.CenterOnAsync("b"));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));

        await cut.WaitForAssertionAsync(() => Assert.Contains("ready", runtime.Module.Calls));
        Assert.Equal(["select", "fit", "centerOn", "ready"], runtime.Module.Calls.Where(static x => x is "select" or "fit" or "centerOn" or "ready"));
    }

    [Fact]
    public async Task AFailedCallBeforeTheScriptIsAttachedDoesNotStopTheRest()
    {
        var runtime = new LateRuntime { Module = { Fail = "fit" } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        await cut.InvokeAsync(cut.Instance.ZoomToFitAsync);
        await cut.InvokeAsync(() => cut.Instance.CenterOnAsync("b"));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));

        await cut.WaitForAssertionAsync(() => Assert.Contains("ready", runtime.Module.Calls));
        Assert.Equal(["fit", "centerOn", "ready"], runtime.Module.Calls.Where(static x => x is "fit" or "centerOn" or "ready"));
        Assert.False(Renderer.UnhandledException.IsCompleted);
    }

    [Fact]
    public async Task CallsWhileTheScriptIsAttachingKeepTheirOrder()
    {
        var runtime = new LateRuntime { Module = { Hold = "select" } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(cut.Instance.ZoomToFitAsync);
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await cut.WaitForAssertionAsync(() => Assert.Contains("select", runtime.Module.Calls));
        await cut.InvokeAsync(() => cut.Instance.CenterOnAsync("b"));
        await cut.InvokeAsync(runtime.Module.Resume.SetResult);

        await cut.WaitForAssertionAsync(() => Assert.Contains("ready", runtime.Module.Calls));
        Assert.Equal(["select", "fit", "centerOn", "ready"], runtime.Module.Calls.Where(static x => x is "select" or "fit" or "centerOn" or "ready"));
    }

    [Theory]
    [InlineData("editText")]
    [InlineData("centerOn")]
    [InlineData("fitSelection")]
    public async Task ACallRightAfterAnAddWaitsUntilTheScriptHasTheElement(string call)
    {
        var runtime = new LateRuntime();
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<AddingHost>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.Call, call));
        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await cut.WaitForAssertionAsync(() => Assert.Contains("ready", runtime.Module.Calls));
        var start = runtime.Module.Calls.Count;

        await cut.Find("button").ClickAsync(new());

        await cut.WaitForAssertionAsync(() => Assert.Contains(call, runtime.Module.Calls.Skip(start)));
        Assert.Equal(["applyChanges", call], runtime.Module.Calls.Skip(start).Where(x => (x is "applyChanges" or "setTable") || (x == call)));
    }

    [Fact]
    public async Task PalettesAttachAgainToAViewMadeAgain()
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Hold = "attach", Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var first = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var second = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var cut = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, first.Instance));
        await first.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await first.WaitForAssertionAsync(() => Assert.Single(runtime.Module.Calls, static x => x == "attachSource"));

        cut.Render(parameters => parameters.Add(p => p.View, second.Instance));

        await first.WaitForAssertionAsync(() => Assert.Equal(2, runtime.Module.Calls.Count(static x => x == "attachSource")));
        Assert.Contains("dispose", instance.Calls);
        Assert.Equal(second.Instance.Root.Id, ((ElementReference)runtime.Module.Arguments[^1]![1]!).Id);
    }

    [Fact]
    public async Task PalettesDrawNothingWhileTheViewIsNullAndAttachWhenItComes()
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Hold = "attach", Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramPalette>(static parameters => parameters.Add(static p => p.View, null));
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await view.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        var empty = cut.Markup.Trim();
        var attachedEarly = runtime.Module.Calls.Contains("attachSource");

        cut.Render(parameters => parameters.Add(p => p.View, view.Instance));
        await view.WaitForAssertionAsync(() => Assert.Single(runtime.Module.Calls, static x => x == "attachSource"));
        var first = ((ElementReference)runtime.Module.Arguments[^1]![0]!).Id;
        var target = ((ElementReference)runtime.Module.Arguments[^1]![1]!).Id;
        cut.Render(static parameters => parameters.Add(static p => p.View, null));
        await view.WaitForAssertionAsync(() => Assert.Contains("dispose", instance.Calls));
        var emptyAgain = cut.Markup.Trim();
        cut.Render(parameters => parameters.Add(p => p.View, view.Instance));
        await view.WaitForAssertionAsync(() => Assert.Equal(2, runtime.Module.Calls.Count(static x => x == "attachSource")));

        Assert.Empty(empty);
        Assert.False(attachedEarly);
        Assert.Equal(view.Instance.Root.Id, target);
        Assert.Empty(emptyAgain);
        Assert.NotEqual(first, ((ElementReference)runtime.Module.Arguments[^1]![0]!).Id);
        Assert.Equal(cut.Find(".mussel-diagram-palette").GetAttribute("blazor:elementReference"), ((ElementReference)runtime.Module.Arguments[^1]![0]!).Id);
    }

    [Fact]
    public async Task PalettesAttachToTheirNewRootWhenTheViewComesBackWhileAttaching()
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Hold = "attachSource", Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var cut = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));
        await view.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await view.WaitForAssertionAsync(() => Assert.Single(runtime.Module.Calls, static x => x == "attachSource"));
        var first = ((ElementReference)runtime.Module.Arguments[^1]![0]!).Id;

        cut.Render(static parameters => parameters.Add(static p => p.View, null));
        cut.Render(parameters => parameters.Add(p => p.View, view.Instance));
        await view.InvokeAsync(runtime.Module.Resume.SetResult);

        await view.WaitForAssertionAsync(() => Assert.Equal(2, runtime.Module.Calls.Count(static x => x == "attachSource")));
        var last = ((ElementReference)runtime.Module.Arguments[^1]![0]!).Id;
        Assert.NotEqual(first, last);
        Assert.Equal(cut.Find(".mussel-diagram-palette").GetAttribute("blazor:elementReference"), last);
    }

    [Fact]
    public async Task DragSourcesAttachWithoutAView()
    {
        var runtime = new LateRuntime();
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramDragSource>(static parameters => parameters.Add(static p => p.Type, "service").Add(static p => p.Value, "v").AddChildContent("drag me"));

        await cut.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));

        await cut.WaitForAssertionAsync(() => Assert.Single(runtime.Module.Calls, static x => x == "attachSource"));
        var arguments = runtime.Module.Arguments[^1]!;
        Assert.Single(arguments);
        Assert.Equal(cut.Find(".mussel-diagram-drag-source").GetAttribute("blazor:elementReference"), ((ElementReference)arguments[0]!).Id);
        Assert.Equal("service", cut.Find(".mussel-diagram-drag-source").GetAttribute("data-mussel-type"));
        Assert.Equal("v", cut.Find(".mussel-diagram-drag-source").GetAttribute("data-mussel-value"));
    }

    [Fact]
    public void AnotherDiagramDrawsTheElementsAgainFromTheStart()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(p => p.Diagram, diagram));
        var boxes = cut.FindComponents<DiagramBoxView>().Select(static x => x.Instance).ToList();
        var links = cut.FindComponents<DiagramLinkView>().Select(static x => x.Instance).ToList();

        cut.Render(parameters => parameters.Add(p => p.Diagram, diagram));
        var kept = cut.FindComponents<DiagramBoxView>().All(x => boxes.Contains(x.Instance));
        cut.Render(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        Assert.True(kept);
        Assert.NotEmpty(cut.FindComponents<DiagramBoxView>());
        Assert.DoesNotContain(cut.FindComponents<DiagramBoxView>(), x => boxes.Contains(x.Instance));
        Assert.DoesNotContain(cut.FindComponents<DiagramLinkView>(), x => links.Contains(x.Instance));
    }

    [Fact]
    public async Task SourcesReleaseTheScriptThatArrivesAfterTheyAreGone()
    {
        var runtime = new LateRuntime();
        Services.AddSingleton<IJSRuntime>(runtime);
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));
        var source = Render<MusselDiagramDragSource>(static parameters => parameters.Add(static p => p.Type, "service"));

        await palette.InvokeAsync(() => palette.Instance.DisposeAsync().AsTask());
        await source.InvokeAsync(() => source.Instance.DisposeAsync().AsTask());
        await view.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));

        await view.WaitForAssertionAsync(() => Assert.True(runtime.Module.Released));
        Assert.DoesNotContain("attachSource", runtime.Module.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourcesStillReleaseTheScriptWhenTheirDisposeFails(bool palette)
    {
        var instance = new LateModule { Fail = "dispose" };
        var runtime = new LateRuntime { Module = { Hold = "attach", Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var dispose = palette ? RenderPalette() : RenderSource();
        await view.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await view.WaitForAssertionAsync(() => Assert.Contains("attachSource", runtime.Module.Calls));

        await dispose();

        Assert.Contains("dispose", instance.Calls);
        Assert.True(instance.Released);
        Assert.True(runtime.Module.Released);

        Func<Task> RenderPalette()
        {
            var cut = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));
            return () => cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        }

        Func<Task> RenderSource()
        {
            var cut = Render<MusselDiagramDragSource>(static parameters => parameters.Add(static p => p.Type, "service"));
            return () => cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourcesReleaseTheScriptThatAttachesAfterTheyAreGone(bool palette)
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Hold = "attachSource", Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var dispose = palette ? RenderPalette() : RenderSource();
        await view.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await view.WaitForAssertionAsync(() => Assert.Contains("attachSource", runtime.Module.Calls));

        await dispose();
        await view.InvokeAsync(runtime.Module.Resume.SetResult);

        await view.WaitForAssertionAsync(() => Assert.True(instance.Released));
        Assert.False(Renderer.UnhandledException.IsCompleted);
        Assert.Contains("dispose", instance.Calls);
        Assert.True(runtime.Module.Released);

        Func<Task> RenderPalette()
        {
            var cut = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));
            return () => cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        }

        Func<Task> RenderSource()
        {
            var cut = Render<MusselDiagramDragSource>(static parameters => parameters.Add(static p => p.Type, "service"));
            return () => cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        }
    }

    [Fact]
    public async Task AnExceptionInAHandlerCalledFromTheScriptReachesTheRenderer()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.SelectionChanged, static _ => throw new InvalidOperationException("app")));
        var bridge = new DiagramScriptBridge(cut.Instance);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => cut.InvokeAsync(() => bridge.OnSelectionChangedAsync(["a"], 1)));
        var ended = await Task.WhenAny(Renderer.UnhandledException, Task.Delay(500, Xunit.TestContext.Current.CancellationToken)).ConfigureAwait(true);

        Assert.Same(Renderer.UnhandledException, ended);
        Assert.Same(thrown, await Renderer.UnhandledException.ConfigureAwait(true));
    }

    [Fact]
    public async Task CanceledHandlersAndLostConnectionsDoNotReachTheRenderer()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(static p => p.SelectionChanged, static _ => throw new OperationCanceledException())
            .Add(static p => p.Moving, static _ => throw new JSDisconnectedException("gone")));

        var bridge = new DiagramScriptBridge(cut.Instance);
        await Assert.ThrowsAsync<OperationCanceledException>(() => cut.InvokeAsync(() => bridge.OnSelectionChangedAsync(["a"], 1)));
        await Assert.ThrowsAsync<JSDisconnectedException>(() => cut.InvokeAsync(() => bridge.CommitMoveAsync(["a"], 10, 0, false, null, null, cut.Instance.ScriptVersion, 0, null, 1, null, 0, null)));
        var ended = await Task.WhenAny(Renderer.UnhandledException, Task.Delay(500, Xunit.TestContext.Current.CancellationToken)).ConfigureAwait(true);

        Assert.NotSame(Renderer.UnhandledException, ended);
    }

    [Fact]
    public async Task AFailureAfterTheViewIsGoneDoesNotReachTheRenderer()
    {
        var pending = new TaskCompletionSource();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(p => p.SelectionChanged, async _ =>
        {
            await pending.Task.ConfigureAwait(true);
            throw new InvalidOperationException("late");
        }));
        var bridge = new DiagramScriptBridge(cut.Instance);

        var changed = cut.InvokeAsync(() => bridge.OnSelectionChangedAsync(["a"], 1));
        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        pending.SetResult();

        await Assert.ThrowsAsync<InvalidOperationException>(() => changed);
        var ended = await Task.WhenAny(Renderer.UnhandledException, Task.Delay(500, Xunit.TestContext.Current.CancellationToken)).ConfigureAwait(true);

        Assert.NotSame(Renderer.UnhandledException, ended);
    }

    [Fact]
    public async Task ASearchFromTheScriptAfterTheViewIsGoneIsCanceled()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var bridge = new DiagramScriptBridge(cut.Instance);
        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cut.InvokeAsync(() => bridge.SearchTypesAsync("a")));
    }

    [Fact]
    public async Task AnExceptionInTheSearchNormalizerReachesTheRenderer()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.SearchNormalizer, static _ => throw new InvalidOperationException("app")));
        var bridge = new DiagramScriptBridge(cut.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => cut.InvokeAsync(() => bridge.SearchTypesAsync("a")));
        var ended = await Task.WhenAny(Renderer.UnhandledException, Task.Delay(500, Xunit.TestContext.Current.CancellationToken)).ConfigureAwait(true);

        Assert.Same(Renderer.UnhandledException, ended);
        Assert.IsType<InvalidOperationException>(await Renderer.UnhandledException.ConfigureAwait(true));
    }

    [Fact]
    public async Task ASearchFromTheScriptRanksEveryTypeInThePaletteOrder()
    {
        var schema = new DiagramSchema
        {
            NodeTypes =
            [
                new DiagramNodeType { Name = "server", DisplayName = "Web server", Category = "b" },
                new DiagramNodeType { Name = "printer", DisplayName = "Server room printer", InPalette = false },
                new DiagramNodeType { Name = "plain", DisplayName = "Server" }
            ],
            GroupTypes = [new DiagramGroupType { Name = "servers", DisplayName = "Servers", Category = "a" }],
            Categories = [new DiagramCategory { Name = "a" }, new DiagramCategory { Name = "b" }]
        };
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, new Diagram(schema)).Add(static p => p.SearchNormalizer, static x => x.Replace("ｓ", "s", StringComparison.Ordinal)));
        var bridge = new DiagramScriptBridge(cut.Instance);

        var names = await cut.InvokeAsync(() => bridge.SearchTypesAsync("ｓerver"));

        Assert.Equal(["plain", "printer", "servers", "server"], names.EnumerateArray().Select(static x => x.GetString()));
    }

    [Fact]
    public async Task ExportingFromADisposedViewSaysSo()
    {
        module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => cut.InvokeAsync(() => cut.Instance.ExportSvgAsync()));

        Assert.Equal("The view is disposed.", error.Message);
    }

    [Fact]
    public void TheBackgroundIsDrawnAboveTheGridAndUnderThePagesAndGroups()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        Assert.Empty(cut.FindAll("g.mussel-diagram-background"));

        cut.Render(static parameters => parameters.Add(static p => p.PageSize, new DiagramSize(100, 50)).Add(static p => p.Background, "<rect class=\"probe-floor\" width=\"10\" height=\"10\"></rect>"));

        Assert.Single(cut.FindAll("g.mussel-diagram-grid + g.mussel-diagram-background > rect.probe-floor"));
        Assert.Single(cut.FindAll("g.mussel-diagram-background + g.mussel-diagram-pages + g.mussel-diagram-groups"));
    }

    [Fact]
    public async Task AFarElementKeepsTheMarkupOfThePagesSmall()
    {
        var diagram = new Diagram(Schema);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.PageSize, new DiagramSize(800, 600)));

        await cut.InvokeAsync(() => diagram.Add(new DiagramNode { Id = "far", Type = "service", Bounds = new DiagramRect(1e8, 0, 80, 40) }));

        Assert.InRange(cut.Find("g.mussel-diagram-pages").OuterHtml.Length, 0, 1_000);
    }

    [Fact]
    public async Task AnExceptionInTheViewportHandlerReachesTheRenderer()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.ViewportChanged, static _ => throw new InvalidOperationException("app")));
        var bridge = new DiagramScriptBridge(cut.Instance);

        await cut.InvokeAsync(() => bridge.OnViewportChanged(1, 0, 0, 200, 200));
        var ended = await Task.WhenAny(Renderer.UnhandledException, Task.Delay(500, Xunit.TestContext.Current.CancellationToken)).ConfigureAwait(true);

        Assert.Same(Renderer.UnhandledException, ended);
        Assert.IsType<InvalidOperationException>(await Renderer.UnhandledException.ConfigureAwait(true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnExceptionFromTheContentOfANewBoxReachesTheRenderer(bool place)
    {
        var schema = new DiagramSchema { NodeTypes = [new DiagramNodeType { Name = "broken", CreateContent = static _ => throw new InvalidOperationException("app") }] };
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, new Diagram(schema)));
        var bridge = new DiagramScriptBridge(cut.Instance);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => cut.InvokeAsync(() => place
            ? bridge.CommitPlaceAsync("broken", 0, 0, 80, 40, null, "a", null, "flow", default, 0, [], 1)
            : bridge.CommitDropAsync("broken", 0, 0, 80, 40, null, null, null, default, 0, [], 1, null, 0)));
        var ended = await Task.WhenAny(Renderer.UnhandledException, Task.Delay(500, Xunit.TestContext.Current.CancellationToken)).ConfigureAwait(true);

        Assert.Same(Renderer.UnhandledException, ended);
        Assert.Same(thrown, await Renderer.UnhandledException.ConfigureAwait(true));
    }

    private static string? FormatOf(JSRuntimeInvocation invocation) =>
        invocation.Arguments is [JsonElement options, ..] ? options.GetProperty("format").GetString() : null;

    private static JsonElement ExportOptionsOf(BunitJSModuleInterop controller) =>
        Assert.IsType<JsonElement>(Assert.Single(controller.Invocations["exportDiagram"]).Arguments[0]);

    private static async Task ExportAsync(IRenderedComponent<MusselDiagramView> cut, bool image, string[]? ids, DiagramRect? bounds)
    {
        Task<DiagramExportResult>? export = null;
        await cut.InvokeAsync(() =>
        {
            export = image
                ? cut.Instance.ExportImageAsync(new DiagramImageExportOptions { ElementIds = ids is null ? default : [.. ids], Bounds = bounds })
                : cut.Instance.ExportSvgAsync(new DiagramSvgExportOptions { ElementIds = ids is null ? default : [.. ids], Bounds = bounds });
        }).ConfigureAwait(true);
        await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
    }

    [Theory]
    [InlineData(nameof(MusselDiagramView.MinZoom), Double.NaN)]
    [InlineData(nameof(MusselDiagramView.MaxZoom), Double.PositiveInfinity)]
    [InlineData(nameof(MusselDiagramView.DetailZoom), Double.NaN)]
    [InlineData(nameof(MusselDiagramView.GridMajorLineWidth), Double.NaN)]
    [InlineData(nameof(MusselDiagramView.SnapTolerance), Double.NegativeInfinity)]
    [InlineData(nameof(MusselDiagramView.ConnectionRadius), Double.NaN)]
    [InlineData(nameof(MusselDiagramView.LinkHitWidth), Double.PositiveInfinity)]
    [InlineData(nameof(MusselDiagramView.QuickAddSpacing), Double.NaN)]
    public void ANumberThatIsNotFiniteCountsAsItsDefault(string name, double value)
    {
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)).TryAdd(name, value));

        var options = module.Invocations["attach"].Select(static x => ((JsonElement)x.Arguments[2]!).GetRawText()).ToList();
        Assert.Equal(2, options.Count);
        Assert.Equal(options[0], options[1]);
    }

    private static Diagram CreateExportDiagram()
    {
        var diagram = new Diagram(Schema with { GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "team", Kind = DiagramGroupKind.Overlay }] });
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 600, 400) });
        diagram.Add(new DiagramNode { Id = "a", Type = "service", Bounds = new DiagramRect(40, 60, 80, 40), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "b", Type = "service", Bounds = new DiagramRect(700, 60, 80, 40) });
        diagram.Add(new DiagramNode { Id = "c", Type = "service", Bounds = new DiagramRect(900, 60, 80, 40) });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "flow", Source = new DiagramLinkEnd("a", "out"), Target = new DiagramLinkEnd("b", "in") });
        diagram.Connect(new DiagramLink { Id = "bc", Type = "flow", Source = new DiagramLinkEnd("b", "out"), Target = new DiagramLinkEnd("c", "in") });
        diagram.Add(new DiagramGroup { Id = "team", Type = "team", Kind = DiagramGroupKind.Overlay, MemberIds = ["b", "c"] });
        diagram.Add(new DiagramGroup { Id = "zone", Type = "team", Kind = DiagramGroupKind.Overlay, MemberIds = ["vpc"] });
        return diagram;
    }

    private static string?[] NodesOf(IRenderedComponent<MusselDiagramView> cut) => [.. cut.FindAll("g.mussel-diagram-node").Select(static x => x.GetAttribute("data-id"))];

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 600, 400), Label = "Production" });
        diagram.Add(new DiagramNode { Id = "a", Type = "service", Bounds = new DiagramRect(40, 60, 80, 40), ParentId = "vpc", Label = "Web server" });
        diagram.Add(new DiagramNode { Id = "b", Type = "legacy", Bounds = new DiagramRect(300, 60, 80, 40) });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "flow", Source = new DiagramLinkEnd("a", "out"), Target = new DiagramLinkEnd("b") });
        return diagram;
    }

    private async Task<byte[]> ExportContentAsync(Diagram diagram, byte[] image, object options, string[]? hidden = null, string? root = null)
    {
        var reference = new StreamReference(image);
        await using (reference.ConfigureAwait(true))
        {
            var controller = module.SetupModule("attach", static _ => true);
            controller.Setup<string>("exportDiagram", static _ => true).SetResult(DrawnExport);
            controller.Setup<IJSStreamReference>("takeExport", static _ => true).SetResult(reference);
            var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(p => p.HiddenIds, hidden).Add(p => p.RootId, root));
            Task<DiagramExportResult>? export = null;
            await cut.InvokeAsync(() =>
            {
                export = options is DiagramSvgExportOptions svg ? cut.Instance.ExportSvgAsync(svg) : cut.Instance.ExportImageAsync((DiagramImageExportOptions)options);
            }).ConfigureAwait(true);
            var result = await export!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
            var content = Assert.IsAssignableFrom<Stream>(result.Content);
            await using (content.ConfigureAwait(true))
            {
                using var buffer = new MemoryStream();
                await content.CopyToAsync(buffer, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
                return buffer.ToArray();
            }
        }
    }

    private sealed class StreamReference(byte[] data) : IJSStreamReference
    {
        public bool IsDisposed { get; private set; }

        public long Length => data.Length;

        public ValueTask<Stream> OpenReadStreamAsync(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<Stream>(new MemoryStream(data));

        public ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class HeldRouter : IDiagramRouter
    {
        private readonly List<(TaskCompletionSource<DiagramRouteResult> Completion, DiagramRouteRequest Request)> held = [];

        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<DiagramRouteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            held.Add((completion, request));
            return completion.Task;
        }

        public void Answer()
        {
            foreach (var (completion, request) in held)
            {
                completion.TrySetResult(new DiagramRouteResult { Points = [request.Source.Position, request.Target.Position] });
            }
        }
    }

    public sealed class ViewportHost : ComponentBase
    {
        [Parameter]
        public Diagram Diagram { get; set; } = default!;

        public double Zoom { get; private set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MusselDiagramView>(0);
            builder.AddComponentParameter(1, nameof(MusselDiagramView.Diagram), Diagram);
            builder.AddComponentParameter(2, nameof(MusselDiagramView.ViewportChanged), EventCallback.Factory.Create<DiagramViewport>(this, OnViewportChanged));
            builder.CloseComponent();
        }

        private void OnViewportChanged(DiagramViewport viewport) => Zoom = viewport.Zoom;
    }

    public sealed class AddingHost : ComponentBase
    {
        private MusselDiagramView view = default!;

        [Parameter]
        public Diagram Diagram { get; set; } = default!;

        [Parameter]
        public string Call { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "button");
            builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, AddAndCallAsync));
            builder.CloseElement();
            builder.OpenComponent<MusselDiagramView>(2);
            builder.AddComponentParameter(3, nameof(MusselDiagramView.Diagram), Diagram);
            builder.AddComponentReferenceCapture(4, x => view = (MusselDiagramView)x);
            builder.CloseComponent();
        }

        private async Task AddAndCallAsync()
        {
            Diagram.Add(new DiagramNode { Id = "added", Type = "service", Bounds = new DiagramRect(400, 300, 80, 40) });
            await view.SelectAsync(["added"]).ConfigureAwait(true);
            await (Call switch
            {
                "editText" => view.Commands.ExecuteAsync(DiagramCommands.EditText),
                "centerOn" => view.CenterOnAsync("added"),
                _ => view.ZoomToSelectionAsync()
            }).ConfigureAwait(true);
        }
    }

    public sealed class PaletteFirstHost : ComponentBase
    {
        private MusselDiagramView? view;

        [Parameter]
        public Diagram Diagram { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (view is not null)
            {
                builder.OpenComponent<MusselDiagramPalette>(0);
                builder.AddComponentParameter(1, nameof(MusselDiagramPalette.View), view);
                builder.CloseComponent();
            }

            builder.OpenComponent<MusselDiagramView>(2);
            builder.AddComponentParameter(3, nameof(MusselDiagramView.Diagram), Diagram);
            builder.AddComponentReferenceCapture(4, x => view = (MusselDiagramView)x);
            builder.CloseComponent();
        }

        protected override void OnAfterRender(bool firstRender)
        {
            if (firstRender)
            {
                StateHasChanged();
            }
        }
    }
}
