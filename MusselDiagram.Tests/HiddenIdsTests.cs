namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text.Json;

public sealed class HiddenIdsTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        GridSize = 10,
        NodeTypes =
        [
            new DiagramNodeType { Name = "box", ConnectsAsWhole = true, Attachable = true },
            new DiagramNodeType { Name = "central", ConnectsAsWhole = true, TreeArrangement = new DiagramMindMapLayout() }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "area", Collapsible = true, ConnectsAsWhole = true },
            new DiagramGroupType { Name = "ring", Kind = DiagramGroupKind.Overlay }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "branch", Tree = true }],
        DefaultLinkType = "arrow"
    };

    private readonly BunitJSModuleInterop controller;

    public HiddenIdsTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        controller = JSInterop.SetupModule(MusselDiagramView.ModulePath).SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
    }

    [Theory]
    [InlineData("a", "a,ab")]
    [InlineData("ab", "ab")]
    [InlineData("g", "c,g,bc,cd,d,e,ef")]
    [InlineData("h", "f,h,ef")]
    [InlineData("a,b", "a,ab,b,bc,ring")]
    [InlineData("ring", "ring")]
    [InlineData("missing", "")]
    [InlineData("", "")]
    public void TheElementsTheirChildrenAndTheirLinksAreNotDrawn(string hidden, string expected)
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, hidden);

        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal), All(diagram).Except(Drawn(cut)).Order(StringComparer.Ordinal));
        Assert.Equal(Drawn(cut), TableIds());
        Assert.Equal(0, diagram.Snapshot.Version - CreateDiagram().Snapshot.Version);
    }

    [Fact]
    public async Task ChangingTheIdsSendsTheTableOnlyWhenWhatIsShownChanges()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "a");
        var sent = controller.Invocations["setTable"].Count;

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["a", "ab", "missing"]));
        Assert.Equal(sent, controller.Invocations["setTable"].Count);

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["b"]));
        Assert.Equal(sent + 1, controller.Invocations["setTable"].Count);
        Assert.False((bool)controller.Invocations["setTable"][^1].Arguments[1]!);
        Assert.Contains("a", Drawn(cut));

        cut.Render(static x => x.Add(static p => p.HiddenIds, null));
        Assert.Equal(sent + 2, controller.Invocations["setTable"].Count);
        Assert.Equal(All(diagram).Order(StringComparer.Ordinal), Drawn(cut).Order(StringComparer.Ordinal));

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["later"]));
        Assert.Equal(sent + 2, controller.Invocations["setTable"].Count);
        await cut.InvokeAsync(() => diagram.Add(new DiagramNode { Id = "later", Type = "box", Bounds = new DiagramRect(0, 900, 100, 50) }));
        Assert.DoesNotContain("later", Drawn(cut));
        Assert.DoesNotContain("later", TableIds());
    }

    [Fact]
    public async Task AHiddenElementLeavesTheSelectionAndCannotBeSelected()
    {
        var diagram = CreateDiagram();
        var selections = new List<string>();
        var cut = RenderView(diagram, null, x => x.Add(static p => p.SelectionChanged, ids => selections.Add(String.Join(',', ids))));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a", "b", "ab"]));

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["a"]));

        Assert.Equal(["a,b,ab", "b"], selections);
        Assert.Equal(["b"], await SelectAsync(cut, "a", "ab", "b"));
        var changes = 0;
        cut.Instance.Commands.Changed += (_, _) => changes++;
        var sending = controller.SetupVoid("setTable", static _ => true);
        cut.Render(static x => x.Add(static p => p.HiddenIds, ["a", "c"]));
        Assert.Equal(1, changes);
        cut.Render(static x => x.Add(static p => p.HiddenIds, ["a"]));
        await cut.InvokeAsync(sending.SetVoidResult);
        Assert.DoesNotContain("a", await RunAsync(cut, DiagramCommands.SelectNodes));
        Assert.DoesNotContain("ab", await RunAsync(cut, DiagramCommands.SelectLinks));
        Assert.Equal(["g", "h", "ring", "c", "d", "f", "e", "bc", "cd", "ef"], await RunAsync(cut, DiagramCommands.InvertSelection, "b"));
    }

    [Fact]
    public async Task LinkedElementsAreReachedOnlyThroughShownLinks()
    {
        var cut = RenderView(CreateDiagram(), "b");

        await SelectAsync(cut, "a");
        Assert.False(cut.Instance.Commands[DiagramCommands.SelectDownstream].IsEnabled);
        await SelectAsync(cut, "c");
        Assert.Equal(["c", "cd", "d"], await RunAsync(cut, DiagramCommands.SelectConnected));
    }

    [Fact]
    public async Task UndoAndRedoKeepTheIdsHidden()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "g");

        await cut.InvokeAsync(() => diagram.Delete(["g"]));
        Assert.Equal(["a", "ab", "b", "f", "h", "ring"], Drawn(cut).Order(StringComparer.Ordinal));
        await cut.InvokeAsync(diagram.Undo);

        Assert.Equal(["a", "ab", "b", "f", "h", "ring"], Drawn(cut).Order(StringComparer.Ordinal));
        Assert.Equal(Drawn(cut), TableIds());
    }

    [Fact]
    public async Task ALinkFromAFoldedGroupIsHiddenByItsOwnEnd()
    {
        var diagram = CreateDiagram();
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        var cut = RenderView(diagram, "c");

        Assert.DoesNotContain("bc", Drawn(cut));
        Assert.Contains("ef", Drawn(cut));

        await cut.InvokeAsync(() => diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false }));
        Assert.DoesNotContain("bc", Drawn(cut));
        Assert.DoesNotContain("c", Drawn(cut));
        Assert.Contains("d", Drawn(cut));
    }

    [Fact]
    public void AnOverlayWithAHiddenMemberKeepsItsFrame()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, "a");
        var ring = Table()["ring"];

        Assert.Equal(["b"], ring.GetProperty("members").EnumerateArray().Select(static x => x.GetString()));
        Assert.Equal("""["a"]""", ring.GetProperty("hiddenFrames").GetRawText());
        Assert.Equal(((DiagramGroup)diagram.Find("ring")!).Bounds.Width, ring.GetProperty("w").GetDouble());

        cut.Render(static x => x.Add(static p => p.HiddenIds, null));
        Assert.False(Table()["ring"].TryGetProperty("hiddenFrames", out _));
    }

    [Fact]
    public void AnOverlayIsFramedByTheFoldedGroupOfAHiddenMember()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "around", Type = "ring", Kind = DiagramGroupKind.Overlay, Bounds = new DiagramRect(0, 0, 100, 50), MemberIds = ["b", "d"] });
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        var cut = RenderView(diagram, null);
        Assert.False(Table()["around"].TryGetProperty("hiddenFrames", out _));

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["d"]));
        Assert.False(Table()["around"].TryGetProperty("hiddenFrames", out _));
        Assert.Equal("""["g"]""", Table()["around"].GetProperty("bands").GetRawText());

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["g"]));
        Assert.Equal("""["g"]""", Table()["around"].GetProperty("hiddenFrames").GetRawText());
        Assert.False(Table()["around"].TryGetProperty("bands", out _));
    }

    [Fact]
    public void AnOverlayIsNotMovedByABandThatIsHidden()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "around", Type = "ring", Kind = DiagramGroupKind.Overlay, Bounds = new DiagramRect(0, 0, 100, 50), MemberIds = ["b", "c"] });
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        var cut = RenderView(diagram, null);
        Assert.Equal(["g"], Table()["around"].GetProperty("bands").EnumerateArray().Select(static x => x.GetString()));

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["g"]));

        Assert.False(Table()["around"].TryGetProperty("bands", out _));
    }

    [Fact]
    public async Task ABranchStaysWhenItsParentIsHidden()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramNode { Id = "root", Type = "central", Bounds = new DiagramRect(0, 1000, 100, 50) });
        diagram.Add(new DiagramNode { Id = "topic", Type = "box", Bounds = new DiagramRect(200, 1000, 100, 50) });
        diagram.Connect(new DiagramLink { Id = "root-topic", Type = "branch", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd("topic") });
        var cut = RenderView(diagram, "root");

        Assert.Contains("topic", Drawn(cut));
        Assert.Equal("mindmap", Table()["topic"].GetProperty("treeFlow").GetString());
        await SelectAsync(cut, "topic");
        Assert.False(cut.Instance.Commands[DiagramCommands.SelectParent].IsEnabled);

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["topic"]));
        Assert.Empty(cut.FindAll("[data-id='root'] .mussel-diagram-collapse"));
        cut.Render(static x => x.Add(static p => p.HiddenIds, null));
        Assert.Single(cut.FindAll("[data-id='root'] .mussel-diagram-collapse"));
    }

    [Fact]
    public async Task AHiddenTreeLinkIsNotFollowedToTheFamily()
    {
        var diagram = CreateDiagram();
        foreach (var (id, x, y) in new[] { ("root", 0, 1000), ("first", 200, 1000), ("second", 200, 1100), ("alone", 200, 1200) })
        {
            diagram.Add(new DiagramNode { Id = id, Type = "box", Bounds = new DiagramRect(x, y, 100, 50) });
            if (x > 0)
            {
                diagram.Connect(new DiagramLink { Id = $"root-{id}", Type = "branch", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd(id) });
            }
        }

        var cut = RenderView(diagram, null);
        Assert.Equal((true, false, true, true), await FamilyAsync("second"));
        Assert.Equal((true, false, true, false), await FamilyAsync("alone"));

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["root-alone"]));
        Assert.Equal((true, false, true, false), await FamilyAsync("second"));
        Assert.False((await FamilyAsync("alone")).Parent);

        cut.Render(static x => x.Add(static p => p.HiddenIds, ["root-first", "root-second", "root-alone"]));
        Assert.False((await FamilyAsync("root")).Child);

        async Task<(bool Parent, bool Child, bool Previous, bool Next)> FamilyAsync(string id)
        {
            await SelectAsync(cut, id).ConfigureAwait(true);
            var commands = cut.Instance.Commands;
            return (commands[DiagramCommands.SelectParent].IsEnabled, commands[DiagramCommands.SelectFirstChild].IsEnabled, commands[DiagramCommands.SelectPreviousSibling].IsEnabled, commands[DiagramCommands.SelectNextSibling].IsEnabled);
        }
    }

    [Fact]
    public async Task AHiddenGroupTakesNoElements()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, null);
        await SelectAsync(cut, "c");
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Copy));
        cut.Render(static x => x.Add(static p => p.HiddenIds, ["g"]));

        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Paste));
        Assert.Null(((DiagramBox)diagram.Find(Assert.Single(cut.Instance.SelectedIds))!).ParentId);

        Assert.True(await cut.InvokeAsync(() => cut.Instance.PlaceAsync([new DiagramNode { Id = "new", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) }], new DiagramPoint(500, 200))));
        Assert.Null(((DiagramBox)diagram.Find(Assert.Single(cut.Instance.SelectedIds))!).ParentId);

        var result = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("box", new DiagramRect(500, 200, 100, 50), "g", null, null, cut.Instance.ScriptVersion, 0));
        Assert.False(result.Accepted);

        cut.Render(static x => x.Add(static p => p.HiddenIds, null));
        Assert.True(await cut.InvokeAsync(() => cut.Instance.PlaceAsync([new DiagramNode { Id = "new", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) }], new DiagramPoint(500, 200))));
        Assert.Equal("g", ((DiagramBox)diagram.Find(Assert.Single(cut.Instance.SelectedIds))!).ParentId);
    }

    [Fact]
    public async Task ShowingEverythingFitsOnlyWhatIsShown()
    {
        var cut = RenderView(CreateDiagram(), "g,h");

        await cut.InvokeAsync(cut.Instance.ZoomToFitAsync);

        var bounds = (JsonElement)controller.Invocations["fit"][^1].Arguments[0]!;
        Assert.True(bounds.GetProperty("x").GetDouble() + bounds.GetProperty("width").GetDouble() < 400);
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        using (diagram.BeginUpdate())
        {
            diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(400, 0, 400, 300) });
            diagram.Add(new DiagramGroup { Id = "h", Type = "area", Bounds = new DiagramRect(1000, 0, 300, 300) });
            Add("a", 0, 0, null);
            Add("b", 200, 0, null);
            Add("c", 450, 50, "g");
            Add("d", 600, 50, "g");
            Add("f", 1050, 50, "h");
            diagram.Add(new DiagramNode { Id = "e", Type = "box", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });
            diagram.Add(new DiagramGroup { Id = "ring", Type = "ring", Kind = DiagramGroupKind.Overlay, Bounds = new DiagramRect(0, 0, 100, 50), MemberIds = ["a", "b"] });
            Link("a", "b");
            Link("b", "c");
            Link("c", "d");
            Link("e", "f");
        }

        diagram.ClearHistory();
        return diagram;

        void Add(string id, double x, double y, string? parent) => diagram.Add(new DiagramNode { Id = id, Type = "box", Bounds = new DiagramRect(x, y, 100, 50), ParentId = parent });

        void Link(string from, string to) => diagram.Connect(new DiagramLink { Id = from + to, Type = "arrow", Source = new DiagramLinkEnd(from), Target = new DiagramLinkEnd(to) });
    }

    private static ImmutableArray<string> All(Diagram diagram) =>
        [.. diagram.Snapshot.Groups.Concat<DiagramElement>(diagram.Snapshot.Nodes).Concat(diagram.Snapshot.Links).Select(static x => x.Id)];

    private static List<string> Drawn(IRenderedComponent<MusselDiagramView> cut) =>
        [.. cut.FindAll("g.mussel-diagram-group, g.mussel-diagram-node, g.mussel-diagram-link").Select(static x => x.GetAttribute("data-id")!).Order(StringComparer.Ordinal)];

    private static async Task<IReadOnlyList<string>> SelectAsync(IRenderedComponent<MusselDiagramView> cut, params string[] ids)
    {
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(ids)).ConfigureAwait(true);
        return cut.Instance.SelectedIds;
    }

    private static async Task<IReadOnlyList<string>> RunAsync(IRenderedComponent<MusselDiagramView> cut, string command, params string[] selection)
    {
        if (selection.Length > 0)
        {
            await SelectAsync(cut, selection).ConfigureAwait(true);
        }

        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(command)).ConfigureAwait(true);
        return cut.Instance.SelectedIds;
    }

    private Dictionary<string, JsonElement> Table()
    {
        var sent = controller.Invocations["setTable"];
        var table = (JsonElement)(sent.Count > 0 ? sent[^1].Arguments[0]! : JSInterop.Invocations["attach"][^1].Arguments[3]!);
        return table.GetProperty("boxes").EnumerateArray().Concat(table.GetProperty("links").EnumerateArray()).ToDictionary(static x => x.GetProperty("id").GetString()!, StringComparer.Ordinal);
    }

    private List<string> TableIds() => [.. Table().Keys.Order(StringComparer.Ordinal)];

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram, string? hidden, Action<ComponentParameterCollectionBuilder<MusselDiagramView>>? more = null) =>
        Render<MusselDiagramView>(parameters =>
        {
            parameters.Add(static p => p.Diagram, diagram);
            parameters.Add(static p => p.HiddenIds, hidden?.Split(',', StringSplitOptions.RemoveEmptyEntries));
            more?.Invoke(parameters);
        });
}
