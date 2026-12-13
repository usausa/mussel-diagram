namespace MusselDiagram;

using System.Text.Json;

using MusselDiagram.Internal;

public sealed class KeyboardCommandTests : BunitContext
{
    private static readonly string[] Horizontal =
    [
        DiagramCommands.MoveLeft, DiagramCommands.MoveRight, DiagramCommands.MoveLeftLarge, DiagramCommands.MoveRightLarge, DiagramCommands.MoveLeftByPixel, DiagramCommands.MoveRightByPixel
    ];

    private static readonly string[] Vertical =
    [
        DiagramCommands.MoveUp, DiagramCommands.MoveDown, DiagramCommands.MoveUpLarge, DiagramCommands.MoveDownLarge, DiagramCommands.MoveUpByPixel, DiagramCommands.MoveDownByPixel
    ];

    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "server" },
            new DiagramNodeType { Name = "rail", MoveAxis = DiagramMoveAxis.Horizontal },
            new DiagramNodeType { Name = "pole", MoveAxis = DiagramMoveAxis.Vertical },
            new DiagramNodeType { Name = "gateway", Size = new DiagramSize(40, 40), Attachable = true }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc" },
            new DiagramGroupType { Name = "lane", Arrangement = new DiagramStackLayout() }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }]
    };

    private static readonly string[] Selects =
    [
        DiagramCommands.SelectNext, DiagramCommands.SelectPrevious, DiagramCommands.SelectLeft, DiagramCommands.SelectRight, DiagramCommands.SelectUp, DiagramCommands.SelectDown,
        DiagramCommands.SelectParent, DiagramCommands.SelectFirstChild, DiagramCommands.SelectPreviousSibling, DiagramCommands.SelectNextSibling
    ];

    private static readonly DiagramSchema TreeSchema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "topic" }],
        GroupTypes = [new DiagramGroupType { Name = "box" }],
        LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }]
    };

    private readonly BunitJSModuleInterop module;

    public KeyboardCommandTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public async Task ArrowKeysMoveTheSelectionInTheScript()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;

        Assert.Equal(["ArrowLeft"], commands[DiagramCommands.MoveLeft].Keys);
        Assert.Equal(["Shift+ArrowDown"], commands[DiagramCommands.MoveDownLarge].Keys);
        Assert.Equal(["Alt+ArrowUp"], commands[DiagramCommands.MoveUpByPixel].Keys);
        Assert.Equal("Move right by 1 px", commands[DiagramCommands.MoveRightByPixel].DisplayName);
        Assert.All([.. Horizontal, .. Vertical], x => Assert.False(commands[x].IsEnabled));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.MoveLeftLarge));

        Assert.All([.. Horizontal, .. Vertical], x => Assert.True(commands[x].IsEnabled));
        Assert.Equal([DiagramCommands.MoveLeftLarge], controller.Invocations["keyCommand"].Select(static x => x.Arguments[0]));
        var sent = (JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!;
        var left = sent.EnumerateArray().Single(static x => x.GetProperty("name").GetString() == DiagramCommands.MoveLeft);
        Assert.True(left.GetProperty("local").GetBoolean());
        Assert.True(left.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task ArrowKeysFollowTheRulesOfDragging()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal((false, false), await DirectionsAsync(cut, "locked"));
        Assert.Equal((false, false), await DirectionsAsync(cut, "ab"));
        Assert.Equal((false, false), await DirectionsAsync(cut, "stacked"));
        Assert.Equal((true, true), await DirectionsAsync(cut, "a", "locked"));
        Assert.Equal((true, false), await DirectionsAsync(cut, "rail"));
        Assert.Equal((false, true), await DirectionsAsync(cut, "pole"));
        Assert.Equal((false, false), await DirectionsAsync(cut, "rail", "pole"));
        Assert.Equal((true, true), await DirectionsAsync(cut, "vpc", "rail"));
        Assert.Equal((true, false), await DirectionsAsync(cut, "top"));
        Assert.Equal((false, true), await DirectionsAsync(cut, "side"));
        Assert.Equal((true, true), await DirectionsAsync(cut, "top", "a"));
        Assert.Equal((false, false), await DirectionsAsync(cut, "top", "side"));
        Assert.Equal((true, true), await DirectionsAsync(cut, "lane"));

        cut.Render(parameters => parameters.Add(static p => p.ReadOnly, true));
        Assert.Equal((false, false), await DirectionsAsync(cut, "a"));
        cut.Render(parameters => parameters.Add(static p => p.ReadOnly, false).Add(static p => p.MoveEnabled, false));
        Assert.Equal((false, false), await DirectionsAsync(cut, "a"));
    }

    [Fact]
    public async Task AnAppCheckSendsTheMoveThroughTheView()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]).AsTask());

        commands.SetCanExecute(DiagramCommands.MoveRight, static c => !c.SelectedIds.Contains("b"));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.MoveRight));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.MoveRight));

        Assert.False(commands[DiagramCommands.MoveRight].IsEnabled);
        Assert.Equal([DiagramCommands.MoveRight], controller.Invocations["keyCommand"].Select(static x => x.Arguments[0]));
        var sent = (JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!;
        Assert.False(sent.EnumerateArray().Single(static x => x.GetProperty("name").GetString() == DiagramCommands.MoveRight).GetProperty("local").GetBoolean());
    }

    [Fact]
    public async Task TheScriptHearsWhetherTheAppDecidesTextEditingEvenWithoutKeys()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]).AsTask());

        var sent = (JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!;
        var edit = sent.EnumerateArray().Single(static x => x.GetProperty("name").GetString() == DiagramCommands.EditText);
        Assert.False(edit.GetProperty("appCanExecute").GetBoolean());
        Assert.True(edit.GetProperty("enabled").GetBoolean());
        Assert.Equal(["F2", "Enter"], edit.GetProperty("keys").EnumerateArray().Select(static x => x.GetString()));

        commands.SetKeys(DiagramCommands.EditText, []);
        commands.SetCanExecute(DiagramCommands.EditText, static c => !c.SelectedIds.Contains("b"));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b"]).AsTask());

        sent = (JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!;
        edit = sent.EnumerateArray().Single(static x => x.GetProperty("name").GetString() == DiagramCommands.EditText);
        Assert.True(edit.GetProperty("appCanExecute").GetBoolean());
        Assert.False(edit.GetProperty("enabled").GetBoolean());
        Assert.Empty(edit.GetProperty("keys").EnumerateArray());
        Assert.Equal("-1", cut.Find(".mussel-diagram").GetAttribute("tabindex"));
    }

    [Fact]
    public void TheScriptKnowsWhichGroupsArrangeTheirChildren()
    {
        var diagram = CreateDiagram();

        var schema = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(diagram.Index, "keys", true), MusselDiagramOptions.Default));

        var types = schema.GetProperty("types").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);
        Assert.True(types["lane"].GetProperty("arranged").GetBoolean());
        Assert.False(types["vpc"].TryGetProperty("arranged", out var arranged) && arranged.GetBoolean());
    }

    [Fact(Timeout = 30_000)]
    public Task KeyMovesOfAWholeDeepChainOfGroupsAreFoundQuickly()
    {
        return Task.Run(
            static () =>
            {
                const int depth = 50_000;
                var diagram = new Diagram(Schema);
                diagram.LoadJson(JsonSerializer.Serialize(new
                {
                    format = "mussel-diagram",
                    version = 1,
                    groups = Enumerable.Range(0, depth).Select(static i => new { id = $"g{i}", type = "vpc", kind = "tree", x = 0, y = 0, width = 400, height = 300, parent = i == 0 ? null : $"g{i - 1}" })
                }));
                var all = Enumerable.Range(0, depth).Select(static i => $"g{depth - 1 - i}").ToList();

                Assert.Equal((true, true), KeyMoves.Directions(diagram.Snapshot, diagram.Index, all));
            },
            Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SelectCommandsHaveKeysAndRunInTheScript()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateTree()));
        var commands = cut.Instance.Commands;

        Assert.Equal(["Tab"], commands[DiagramCommands.SelectNext].Keys);
        Assert.Equal(["Shift+Tab"], commands[DiagramCommands.SelectPrevious].Keys);
        Assert.Equal(["Ctrl+ArrowLeft"], commands[DiagramCommands.SelectLeft].Keys);
        Assert.Equal(["Ctrl+ArrowDown"], commands[DiagramCommands.SelectDown].Keys);
        Assert.Equal(["Ctrl+Shift+ArrowUp"], commands[DiagramCommands.SelectParent].Keys);
        Assert.Equal(["Ctrl+Shift+ArrowDown"], commands[DiagramCommands.SelectFirstChild].Keys);
        Assert.Equal(["Ctrl+Shift+ArrowLeft"], commands[DiagramCommands.SelectPreviousSibling].Keys);
        Assert.Equal(["Ctrl+Shift+ArrowRight"], commands[DiagramCommands.SelectNextSibling].Keys);
        Assert.Equal("Select neighbor on the left", commands[DiagramCommands.SelectLeft].DisplayName);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["kid1"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.SelectNext));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.SelectParent));

        Assert.Equal([DiagramCommands.SelectNext, DiagramCommands.SelectParent], controller.Invocations["selectCommand"].Select(static x => x.Arguments[0]));
        var sent = (JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!;
        Assert.All(Selects, name => Assert.True(sent.EnumerateArray().Single(x => x.GetProperty("name").GetString() == name).GetProperty("local").GetBoolean()));
    }

    [Fact]
    public async Task PlainArrowsCanBeGivenToTheNeighborCommands()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateTree()));
        var commands = cut.Instance.Commands;

        commands.SetKeys(DiagramCommands.SelectLeft, ["ArrowLeft", .. commands[DiagramCommands.SelectLeft].Keys]);
        commands.SetCanExecute(DiagramCommands.SelectRight, static c => !c.SelectedIds.Contains("kid1"));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["kid2"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.SelectRight));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["kid1"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.SelectRight));

        Assert.Equal(["ArrowLeft", "Ctrl+ArrowLeft"], commands[DiagramCommands.SelectLeft].Keys);
        Assert.Empty(commands[DiagramCommands.MoveLeft].Keys);
        Assert.Equal(["Shift+ArrowLeft"], commands[DiagramCommands.MoveLeftLarge].Keys);
        Assert.False(commands[DiagramCommands.SelectRight].IsEnabled);
        Assert.Equal([DiagramCommands.SelectRight], controller.Invocations["selectCommand"].Select(static x => x.Arguments[0]));
        var sent = ((JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!).EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);
        Assert.Equal(["ArrowLeft", "Ctrl+ArrowLeft"], sent[DiagramCommands.SelectLeft].GetProperty("keys").EnumerateArray().Select(static x => x.GetString()));
        Assert.False(sent.ContainsKey(DiagramCommands.MoveLeft));
        Assert.True(sent[DiagramCommands.SelectLeft].GetProperty("local").GetBoolean());
        Assert.False(sent[DiagramCommands.SelectRight].GetProperty("local").GetBoolean());
        Assert.False(sent[DiagramCommands.SelectRight].GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task TheScriptHearsWhetherACheckedSelectCommandStillDoesItsOwnWork()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateTree()));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() =>
        {
            commands.SetCanExecute(DiagramCommands.SelectNext, static _ => true);
            commands.SetCanExecute(DiagramCommands.SelectPrevious, static _ => true);
            commands.SetExecute(DiagramCommands.SelectPrevious, static _ => Task.CompletedTask);
        });
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["kid1"]).AsTask());

        var sent = Sent(controller);
        Assert.False(sent[DiagramCommands.SelectNext].GetProperty("local").GetBoolean());
        Assert.True(sent[DiagramCommands.SelectNext].GetProperty("appCanExecute").GetBoolean());
        Assert.True(sent[DiagramCommands.SelectNext].GetProperty("builtin").GetBoolean());
        Assert.False(sent[DiagramCommands.SelectPrevious].GetProperty("builtin").GetBoolean());
        Assert.True(sent[DiagramCommands.SelectLeft].GetProperty("builtin").GetBoolean());
        Assert.False(sent[DiagramCommands.Undo].GetProperty("builtin").GetBoolean());
    }

    [Fact]
    public async Task CommandsChangedAfterTheRenderReachTheScriptAtOnce()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateTree()));
        var commands = cut.Instance.Commands;
        await cut.WaitForAssertionAsync(() => Assert.True(Sent(controller)[DiagramCommands.SelectRight].GetProperty("local").GetBoolean()));

        await cut.InvokeAsync(() => commands.SetKeys(DiagramCommands.SelectLeft, ["ArrowLeft"]));
        await cut.WaitForAssertionAsync(() => Assert.Equal(["ArrowLeft"], Sent(controller)[DiagramCommands.SelectLeft].GetProperty("keys").EnumerateArray().Select(static x => x.GetString())));
        await cut.InvokeAsync(() => commands.SetCanExecute(DiagramCommands.SelectRight, static _ => true));
        await cut.WaitForAssertionAsync(() => Assert.False(Sent(controller)[DiagramCommands.SelectRight].GetProperty("local").GetBoolean()));
        await cut.InvokeAsync(() => commands.SetExecute(DiagramCommands.SelectUp, static _ => Task.CompletedTask));
        await cut.WaitForAssertionAsync(() => Assert.False(Sent(controller)[DiagramCommands.SelectUp].GetProperty("local").GetBoolean()));
        await cut.InvokeAsync(() => commands.Remove(DiagramCommands.SelectDown));
        await cut.WaitForAssertionAsync(() => Assert.False(Sent(controller).ContainsKey(DiagramCommands.SelectDown)));
        await cut.InvokeAsync(() => commands.Add(new DiagramCommand { Name = "Custom", Keys = ["Ctrl+Q"], Execute = static _ => Task.CompletedTask }));
        await cut.WaitForAssertionAsync(() => Assert.Equal(["Ctrl+Q"], Sent(controller)["Custom"].GetProperty("keys").EnumerateArray().Select(static x => x.GetString())));
    }

    [Fact]
    public async Task SelectCommandsFollowTheTreeTheGroupsAndThePositions()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateTree()));

        Assert.Equal("next previous left right down child next-sibling", await EnabledAsync(cut, "root"));
        Assert.Equal("next previous left right up parent previous-sibling", await EnabledAsync(cut, "kid2"));
        Assert.Equal("next previous right up parent next-sibling", await EnabledAsync(cut, "kid1"));
        Assert.Equal("next previous left right up down parent next-sibling", await EnabledAsync(cut, "in1"));
        Assert.Equal("next previous left child previous-sibling", await EnabledAsync(cut, "box"));
        Assert.Equal("next previous right up down", await EnabledAsync(cut, "branch1"));
        Assert.Equal("next previous left right up parent previous-sibling", await EnabledAsync(cut, "branch1", "kid2"));

        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 400, 0, 200, 200));
        Assert.Equal("right up down", await EnabledAsync(cut));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -1400, 0, 200, 200));
        Assert.Equal("left up down", await EnabledAsync(cut));

        cut.Render(parameters => parameters.Add(static p => p.SelectionEnabled, false));
        Assert.Equal(string.Empty, await EnabledAsync(cut, "kid2"));
    }

    [Fact]
    public async Task MovingTheViewWithNothingSelectedSendsTheNeighborsAgain()
    {
        var controller = module.SetupModule("attach", static _ => true);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateTree()));

        Assert.False(SentEnabled(controller, DiagramCommands.SelectLeft));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -1400, 0, 200, 200));
        await cut.WaitForAssertionAsync(() => Assert.True(SentEnabled(controller, DiagramCommands.SelectLeft)));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 400, 0, 200, 200));
        await cut.WaitForAssertionAsync(() => Assert.False(SentEnabled(controller, DiagramCommands.SelectLeft)));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -440, 0, 200, 200));
        await cut.WaitForAssertionAsync(() => Assert.True(SentEnabled(controller, DiagramCommands.SelectRight)));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -480, 0, 200, 200));
        await cut.WaitForAssertionAsync(() => Assert.False(SentEnabled(controller, DiagramCommands.SelectRight)));
    }

    private static Dictionary<string, JsonElement> Sent(BunitJSModuleInterop controller) =>
        ((JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!).EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);

    private static bool SentEnabled(BunitJSModuleInterop controller, string name)
    {
        var sent = (JsonElement)controller.Invocations["setCommands"][^1].Arguments[0]!;
        return sent.EnumerateArray().Single(x => x.GetProperty("name").GetString() == name).GetProperty("enabled").GetBoolean();
    }

    private static async Task<string> EnabledAsync(IRenderedComponent<MusselDiagramView> cut, params string[] ids)
    {
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(ids).AsTask()).ConfigureAwait(true);
        var commands = cut.Instance.Commands;
        var names = new[] { "next", "previous", "left", "right", "up", "down", "parent", "child", "previous-sibling", "next-sibling" };
        return String.Join(' ', Selects.Select((x, i) => commands[x].IsEnabled ? names[i] : null).OfType<string>());
    }

    private static Diagram CreateTree()
    {
        var diagram = new Diagram(TreeSchema);
        diagram.Add(new DiagramNode { Id = "root", Type = "topic", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "kid1", Type = "topic", Bounds = new DiagramRect(-100, 150, 100, 50) });
        diagram.Add(new DiagramNode { Id = "kid2", Type = "topic", Bounds = new DiagramRect(100, 150, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "box", Type = "box", Bounds = new DiagramRect(400, 0, 300, 300) });
        diagram.Add(new DiagramNode { Id = "in1", Type = "topic", Bounds = new DiagramRect(420, 40, 100, 50), ParentId = "box" });
        diagram.Add(new DiagramNode { Id = "in2", Type = "topic", Bounds = new DiagramRect(560, 40, 100, 50), ParentId = "box" });
        diagram.Connect(new DiagramLink { Id = "branch1", Type = "branch", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd("kid1") });
        diagram.Connect(new DiagramLink { Id = "branch2", Type = "branch", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd("kid2") });
        diagram.ClearHistory();
        return diagram;
    }

    private static async Task<(bool Horizontal, bool Vertical)> DirectionsAsync(IRenderedComponent<MusselDiagramView> cut, params string[] ids)
    {
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(ids).AsTask()).ConfigureAwait(true);
        var commands = cut.Instance.Commands;
        var horizontal = Horizontal.Select(x => commands[x].IsEnabled).Distinct().Single();
        var vertical = Vertical.Select(x => commands[x].IsEnabled).Distinct().Single();
        return (horizontal, vertical);
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 600, 400) });
        diagram.Add(new DiagramGroup { Id = "lane", Type = "lane", Bounds = new DiagramRect(700, 0, 200, 400) });
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(40, 40, 100, 50), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "b", Type = "server", Bounds = new DiagramRect(240, 40, 100, 50), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "locked", Type = "server", Bounds = new DiagramRect(40, 200, 100, 50), ParentId = "vpc", Locked = true });
        diagram.Add(new DiagramGroup { Id = "subnet", Type = "vpc", Bounds = new DiagramRect(220, 140, 200, 120), ParentId = "vpc" });
        diagram.Add(new DiagramNode { Id = "rail", Type = "rail", Bounds = new DiagramRect(240, 200, 100, 20), ParentId = "subnet" });
        diagram.Add(new DiagramNode { Id = "pole", Type = "pole", Bounds = new DiagramRect(400, 200, 20, 100) });
        diagram.Add(new DiagramNode { Id = "top", Type = "gateway", Bounds = new DiagramRect(280, -20, 40, 40), ParentId = "vpc", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        diagram.Add(new DiagramNode { Id = "side", Type = "gateway", Bounds = new DiagramRect(-20, 180, 40, 40), ParentId = "vpc", Attachment = new DiagramAttachment(DiagramSide.Left, 0.5) });
        diagram.Add(new DiagramNode { Id = "stacked", Type = "server", Bounds = new DiagramRect(720, 20, 100, 50), ParentId = "lane" });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        diagram.ClearHistory();
        return diagram;
    }
}
