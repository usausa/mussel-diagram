namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using MusselDiagram.Internal;

public sealed class TypeChangeTests : BunitContext
{
    private static readonly JsonTypeInfo TaskType = JsonSerializerOptions.Default.GetTypeInfo<TaskData>();

    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "plain", ConnectsAsWhole = true, Size = new DiagramSize(100, 50) },
            new DiagramNodeType { Name = "round", ConnectsAsWhole = true, Size = new DiagramSize(60, 60), DefaultData = JsonSerializer.SerializeToElement("round data") },
            new DiagramNodeType
            {
                Name = "task",
                Size = new DiagramSize(120, 60),
                DataType = TaskType,
                DefaultData = new TaskData("new"),
                Ports = [In("in"), Out("out", 0.5)]
            },
            new DiagramNodeType
            {
                Name = "branch",
                Size = new DiagramSize(80, 80),
                DataType = TaskType,
                CreateContent = static _ => new DiagramContent { Label = "made", Data = new TaskData("made") },
                Ports = [In("in"), Out("yes", 0.2) with { MaxLinks = 1 }, Out("no", 0.8) with { MaxLinks = 1 }]
            },
            new DiagramNodeType { Name = "end", Size = new DiagramSize(40, 40), Ports = [In("in")] },
            new DiagramNodeType { Name = "pin", ConnectsAsWhole = true, Attachable = true },
            new DiagramNodeType { Name = "inner", ConnectsAsWhole = true, TopLevel = false },
            new DiagramNodeType { Name = "single", ConnectsAsWhole = true, MaxCount = 1 },
            new DiagramNodeType { Name = "fixed", ConnectsAsWhole = true, Undeletable = true },
            new DiagramNodeType { Name = "hidden", ConnectsAsWhole = true, InPalette = false },
            new DiagramNodeType { Name = "switch", Size = new DiagramSize(80, 80), InPalette = false, Ports = [In("in"), Out("yes", 0.8), Out("late", 0.9)] }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "area" },
            new DiagramGroupType { Name = "wide", MinSize = new DiagramSize(500, 100) },
            new DiagramGroupType { Name = "rounds", AllowedChildren = ["round"] },
            new DiagramGroupType { Name = "pair", MaxChildren = 1 },
            new DiagramGroupType { Name = "team", Kind = DiagramGroupKind.Overlay, AllowedMembers = ["plain", "round"] }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        DefaultLinkType = "arrow"
    };

    public TypeChangeTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task ANodeKeepsItsIdCenterTextAndLinksAndTakesTheSizeOfItsNewType()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 0, 600, 400) });
        diagram.Add(Node("a", "plain", 100) with { ParentId = "g", Label = "Name", Texts = ImmutableDictionary<string, string>.Empty.Add("note", "Note"), Icon = "own", Look = new DiagramBoxLook { Fill = "red" }, Data = JsonSerializer.SerializeToElement("old") });
        diagram.Add(Node("b", "plain", 300) with { ParentId = "g" });
        Link(diagram, "ab", "a", null, "b", null);
        var before = diagram.ToJson();
        var cut = RenderView(diagram);

        await ChangeAsync(cut, "round", "a");

        var changed = (DiagramNode)diagram.Snapshot.Find("a")!;
        Assert.Equal(("round", "g", "Name", "Note", "red"), (changed.Type, changed.ParentId, changed.Label, changed.Texts["note"], changed.Look?.Fill));
        Assert.Equal(new DiagramRect(120, 95, 60, 60), changed.Bounds);
        Assert.Null(changed.Icon);
        Assert.Equal("old", ((JsonElement)changed.Data!).GetString());
        Assert.NotNull(diagram.Snapshot.Find("ab"));
        Assert.Equal(["a"], cut.Instance.SelectedIds);

        diagram.Undo();

        Assert.Equal(before, diagram.ToJson());
    }

    [Fact]
    public async Task DataStaysOnlyWithTheSameDataType()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Task("a", "task", 0));
        diagram.Add(Node("b", "plain", 200) with { Data = JsonSerializer.SerializeToElement("text") });
        var cut = RenderView(diagram);

        await ChangeAsync(cut, "branch", "a");
        await ChangeAsync(cut, "branch", "b");

        Assert.Equal("mine", Assert.IsType<TaskData>(diagram.Snapshot.Find("a")!.Data).Value);
        Assert.Equal("made", Assert.IsType<TaskData>(diagram.Snapshot.Find("b")!.Data).Value);
        Assert.Null(((DiagramNode)diagram.Snapshot.Find("b")!).Label);

        await ChangeAsync(cut, "round", "a");

        Assert.Equal("round data", ((JsonElement)diagram.Snapshot.Find("a")!.Data!).GetString());
    }

    [Fact]
    public async Task LinksMoveToThePortsThatTakeThem()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Task("from", "task", 0));
        diagram.Add(Task("a", "task", 200));
        diagram.Add(Node("x", "end", 400));
        diagram.Add(Node("y", "end", 500));
        Link(diagram, "in", "from", "out", "a", "in");
        Link(diagram, "ax", "a", "out", "x", "in");
        Link(diagram, "ay", "a", "out", "y", "in");
        var cut = RenderView(diagram);

        await ChangeAsync(cut, "branch", "a");

        Assert.Equal(new DiagramLinkEnd("a", "in"), LinkOf(diagram, "in").Target);
        Assert.Equal(new DiagramLinkEnd("a", "yes"), LinkOf(diagram, "ax").Source);
        Assert.Equal(new DiagramLinkEnd("a", "no"), LinkOf(diagram, "ay").Source);
        Assert.All(diagram.Snapshot.Links, static x => Assert.True(x.Route.Length >= 2));

        await ChangeAsync(cut, "plain", "a");

        Assert.Equal((new DiagramLinkEnd("a"), new DiagramLinkEnd("a"), new DiagramLinkEnd("a")), (LinkOf(diagram, "in").Target, LinkOf(diagram, "ax").Source, LinkOf(diagram, "ay").Source));
        Assert.Equal(3, diagram.Snapshot.Links.Length);
    }

    [Fact]
    public async Task AFullPortKeepsItsFirstLinkAndGivesTheRestToTheNextPort()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", "switch", 0));
        diagram.Add(Node("x", "end", 400));
        diagram.Add(Node("y", "end", 500));
        Link(diagram, "ax", "a", "yes", "x", "in");
        Link(diagram, "ay", "a", "yes", "y", "in");

        await ChangeAsync(RenderView(diagram), "branch", "a");

        Assert.Equal(("yes", "no"), (LinkOf(diagram, "ax").Source.PortId, LinkOf(diagram, "ay").Source.PortId));
    }

    [Fact]
    public async Task ALinkWithoutItsPortTakesTheNearestPortBeforeTheFirstOne()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", "switch", 0));
        diagram.Add(Node("x", "end", 400));
        Link(diagram, "ax", "a", "late", "x", "in");

        await ChangeAsync(RenderView(diagram), "branch", "a");

        Assert.Equal("no", LinkOf(diagram, "ax").Source.PortId);
    }

    [Fact]
    public async Task AnElementOfAnUnregisteredTypeKeepsItsLinks()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", "gone", 0));
        diagram.Add(Node("x", "end", 400));
        Link(diagram, "ax", "a", "old", "x", "in");

        await ChangeAsync(RenderView(diagram), "task", "a");

        Assert.Equal("task", diagram.Snapshot.Find("a")!.Type);
        Assert.Equal("out", LinkOf(diagram, "ax").Source.PortId);
    }

    [Fact]
    public void ARuleThatWasBrokenBeforeDoesNotStopTheChange()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "rounds", Bounds = new DiagramRect(0, 0, 600, 400) });
        diagram.Add(Node("a", "plain", 100) with { ParentId = "g" });
        diagram.Add(Task("m", "task", 900));
        diagram.Add(Node("n", "plain", 1100));
        diagram.Add(new DiagramGroup { Id = "t", Type = "team", Kind = DiagramGroupKind.Overlay, MemberIds = ["m", "n"] });

        Assert.Contains("branch", Offered(diagram, "a"));
        Assert.Contains("branch", Offered(diagram, "m"));
        Assert.Equal(["round"], Offered(diagram, "n"));
    }

    [Fact]
    public async Task ALinkThatLosesItsPortTakesTheNearestOne()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Task("a", "branch", 0));
        diagram.Add(Node("x", "end", 400));
        Link(diagram, "ax", "a", "no", "x", "in");
        var cut = RenderView(diagram);

        await ChangeAsync(cut, "task", "a");
        await ChangeAsync(cut, "branch", "a");

        Assert.Equal("yes", LinkOf(diagram, "ax").Source.PortId);

        diagram.Undo();
        diagram.Undo();

        Assert.Equal("no", LinkOf(diagram, "ax").Source.PortId);
    }

    [Fact]
    public void OnlyTypesThatKeepEveryLinkAreOffered()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Task("a", "task", 0));
        diagram.Add(Task("alone", "task", 0));
        diagram.Add(Node("x", "end", 400));
        diagram.Add(Node("y", "end", 500));
        diagram.Add(Node("z", "end", 600));
        Link(diagram, "ax", "a", "out", "x", "in");
        Link(diagram, "ay", "a", "out", "y", "in");

        Assert.Equal(["plain", "round", "branch", "pin", "single", "fixed"], Offered(diagram, "a"));
        Assert.Equal(["plain", "round", "branch", "end", "pin", "single", "fixed"], Offered(diagram, "alone"));

        Link(diagram, "az", "a", "out", "z", "in");

        Assert.Equal(["plain", "round", "pin", "single", "fixed"], Offered(diagram, "a"));
        Assert.Equal(["plain", "round", "task", "branch", "pin", "single", "fixed"], Offered(diagram, "x"));
    }

    [Fact]
    public void TypesFollowTheRulesOfThePlace()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 0, 600, 400) });
        diagram.Add(Node("a", "round", 100) with { ParentId = "g" });
        diagram.Add(Node("p", "pin", 300) with { ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        diagram.Add(Node("one", "single", 700));
        diagram.Add(Node("m", "plain", 900));
        diagram.Add(Node("n", "plain", 1100));
        diagram.Add(new DiagramGroup { Id = "t", Type = "team", Kind = DiagramGroupKind.Overlay, MemberIds = ["m", "n"] });

        Assert.Equal(["plain", "task", "branch", "end", "pin", "inner", "fixed"], Offered(diagram, "a"));
        Assert.Empty(Offered(diagram, "p"));
        Assert.Equal(["round"], Offered(diagram, "m"));
        Assert.Equal(["wide"], Offered(diagram, "g"));

        diagram.Delete(["p"]);

        Assert.Equal(["wide", "rounds", "pair"], Offered(diagram, "g"));
        Assert.Empty(Offered(diagram, "t"));
    }

    [Fact]
    public async Task AGroupKeepsItsFrameAndItsChildren()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 0, 300, 200), Label = "Area" });
        diagram.Add(Node("a", "round", 100) with { ParentId = "g" });
        var cut = RenderView(diagram);

        await ChangeAsync(cut, "rounds", "g");

        Assert.Equal(new DiagramRect(0, 0, 300, 200), ((DiagramGroup)diagram.Snapshot.Find("g")!).Bounds);

        await ChangeAsync(cut, "wide", "g");

        Assert.Equal(new DiagramRect(0, 0, 500, 200), ((DiagramGroup)diagram.Snapshot.Find("g")!).Bounds);
        Assert.Equal("g", ((DiagramNode)diagram.Snapshot.Find("a")!).ParentId);
    }

    [Fact]
    public void TheRulesOfTheAppSeeTheNewType()
    {
        var nested = new List<(string?, string)>();
        var schema = Schema with
        {
            Rules = new DiagramAppRules
            {
                CanConnect = static c => ((DiagramBox)c.Snapshot.Find(c.Source.ElementId)!).Type == "round" ? DiagramRuleResult.Reject("round") : DiagramRuleResult.Allow,
                CanNest = c =>
                {
                    nested.Add((c.ElementId, c.Type));
                    return c.Type == "pin" ? DiagramRuleResult.Reject("pin") : DiagramRuleResult.Allow;
                }
            }
        };
        var diagram = new Diagram(schema);
        diagram.Add(Node("a", "plain", 0));
        diagram.Add(Node("b", "plain", 200));
        Link(diagram, "ab", "a", null, "b", null);

        Assert.Equal(["task", "branch", "single", "fixed"], Offered(diagram, "a"));
        Assert.Equal(["round", "task", "branch", "end", "single", "fixed"], Offered(diagram, "b"));
        Assert.Contains(("b", "round"), nested);
    }

    [Fact]
    public void ALinkThatBrokeARuleBeforeDoesNotStopTheChange()
    {
        var schema = Schema with { Rules = new DiagramAppRules { CanConnect = static _ => DiagramRuleResult.Reject("never") } };
        var diagram = new Diagram(schema);
        diagram.Add(Node("a", "plain", 0));
        diagram.Add(Node("b", "plain", 200));
        Link(diagram, "ab", "a", null, "b", null);

        Assert.Contains("round", Offered(diagram, "a"));
    }

    [Fact]
    public async Task TheCommandNeedsOneElementThatCanBeDeleted()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", "plain", 0));
        diagram.Add(Node("b", "plain", 200));
        diagram.Add(Node("locked", "plain", 400) with { Locked = true });
        diagram.Add(Node("kept", "plain", 600) with { Permissions = DiagramPermissions.All & ~DiagramPermissions.Delete });
        diagram.Add(Node("fixed", "fixed", 800));
        Link(diagram, "ab", "a", null, "b", null);
        var cut = RenderView(diagram);

        Assert.True(await EnabledAsync(cut, "a"));
        Assert.False(await EnabledAsync(cut));
        Assert.False(await EnabledAsync(cut, "a", "b"));
        Assert.False(await EnabledAsync(cut, "ab"));
        Assert.False(await EnabledAsync(cut, "locked"));
        Assert.False(await EnabledAsync(cut, "kept"));
        Assert.False(await EnabledAsync(cut, "fixed"));

        diagram.Add(new DiagramGroup { Id = "t", Type = "team", Kind = DiagramGroupKind.Overlay, MemberIds = ["a", "b"] });
        Assert.False(await EnabledAsync(cut, "t"));

        var lone = new Diagram(new DiagramSchema { NodeTypes = [new DiagramNodeType { Name = "plain" }] });
        lone.Add(Node("a", "plain", 0));
        Assert.False(await EnabledAsync(RenderView(lone), "a"));

        cut.Render(static parameters => parameters.Add(static p => p.DropEnabled, false));
        Assert.False(await EnabledAsync(cut, "a"));

        cut.Render(static parameters => parameters.Add(static p => p.DropEnabled, true).Add(static p => p.ReadOnly, true));
        Assert.False(await EnabledAsync(cut, "a"));
    }

    [Fact]
    public async Task ATypeThatDoesNotFitChangesNothing()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", "plain", 0));
        diagram.Add(Node("b", "plain", 200));
        diagram.Add(Node("one", "single", 400));
        diagram.Add(Node("edge", "plain", 1e12 - 100));
        Link(diagram, "ab", "a", null, "b", null);
        var cut = RenderView(diagram);
        var version = diagram.Snapshot.Version;

        await ChangeAsync(cut, "task", "edge");
        foreach (var type in new[] { "plain", "end", "inner", "area", "team", "missing", "single" })
        {
            await ChangeAsync(cut, type, "a");
        }

        Assert.Equal(version, diagram.Snapshot.Version);

        await ChangeAsync(cut, "hidden", "a");

        Assert.Equal("hidden", diagram.Snapshot.Find("a")!.Type);
    }

    [Fact]
    public async Task TheListShowsTheTypesAndTheChoiceIsCheckedAgain()
    {
        var module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
        var controller = module.SetupModule("attach", static _ => true);
        var rejected = new List<DiagramReasonKind>();
        var diagram = new Diagram(Schema);
        diagram.Add(Task("a", "task", 0));
        diagram.Add(Node("x", "end", 400));
        Link(diagram, "ax", "a", "out", "x", "in");
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.CommitRejected, e => rejected.Add(e.Reason.Kind)));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.ChangeType));

        var call = Assert.Single(controller.Invocations["pickType"]);
        Assert.Equal("a", call.Arguments[0]);
        Assert.Equal(["plain", "round", "branch", "pin", "single", "fixed"], Assert.IsType<string[]>(call.Arguments[1]));

        var version = diagram.Snapshot.Version;
        diagram.Move(["a"], new DiagramPoint(10, 0));
        var moved = await cut.InvokeAsync(() => cut.Instance.CommitTypeAsync("a", "branch", version, 0));

        Assert.True(moved.Accepted);
        Assert.Equal("branch", diagram.Snapshot.Find("a")!.Type);

        var refused = await cut.InvokeAsync(() => cut.Instance.CommitTypeAsync("a", "end", diagram.Snapshot.Version, 0));
        cut.Render(static parameters => parameters.Add(static p => p.DropEnabled, false));
        var stopped = await cut.InvokeAsync(() => cut.Instance.CommitTypeAsync("a", "plain", diagram.Snapshot.Version, 1));
        cut.Render(static parameters => parameters.Add(static p => p.DropEnabled, true));
        diagram.Delete(["a"]);
        var gone = await cut.InvokeAsync(() => cut.Instance.CommitTypeAsync("a", "plain", diagram.Snapshot.Version, 2));

        Assert.False(refused.Accepted);
        Assert.False(stopped.Accepted);
        Assert.False(gone.Accepted);
        Assert.Equal([DiagramReasonKind.Direction, DiagramReasonKind.Permission, DiagramReasonKind.Changed], rejected);
    }

    private static DiagramPortDefinition In(string id) => new() { Id = id, Direction = DiagramPortDirection.In, Side = DiagramSide.Left };

    private static DiagramPortDefinition Out(string id, double ratio) => new() { Id = id, Direction = DiagramPortDirection.Out, Side = DiagramSide.Right, Ratio = ratio };

    private static DiagramNode Node(string id, string type, double x) => new() { Id = id, Type = type, Bounds = new DiagramRect(x, 100, 100, 50) };

    private static DiagramNode Task(string id, string type, double x) => Node(id, type, x) with { Data = new TaskData("mine") };

    private static DiagramLink LinkOf(Diagram diagram, string id) => (DiagramLink)diagram.Snapshot.Find(id)!;

    private static void Link(Diagram diagram, string id, string source, string? sourcePort, string target, string? targetPort) =>
        diagram.Connect(new DiagramLink { Id = id, Type = "arrow", Source = new DiagramLinkEnd(source, sourcePort), Target = new DiagramLinkEnd(target, targetPort) });

    private static string[] Offered(Diagram diagram, string id) =>
        [.. TypeChanges.Candidates(diagram.Snapshot, diagram.Index, (DiagramBox)diagram.Snapshot.Find(id)!).Select(static x => x.Name)];

    private static async Task ChangeAsync(IRenderedComponent<MusselDiagramView> cut, string type, string id)
    {
        await cut.InvokeAsync(() => cut.Instance.SelectAsync([id])).ConfigureAwait(true);
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.ChangeType, type)).ConfigureAwait(true);
    }

    private static async Task<bool> EnabledAsync(IRenderedComponent<MusselDiagramView> cut, params string[] ids)
    {
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(ids)).ConfigureAwait(true);
        return cut.Instance.Commands[DiagramCommands.ChangeType].IsEnabled;
    }

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram) => Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

    private sealed record TaskData(string Value);
}
