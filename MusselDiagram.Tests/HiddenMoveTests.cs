namespace MusselDiagram;

using System.Text.Json;
using System.Text.Json.Nodes;

using MusselDiagram.Internal;

public sealed class HiddenMoveTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "box", Attachable = true, ConnectsAsWhole = true, Ports = [new DiagramPortDefinition { Id = "in", Side = DiagramSide.Left, MaxLinks = 2 }, new DiagramPortDefinition { Id = "out", Side = DiagramSide.Right }] },
            new DiagramNodeType { Name = "central", ConnectsAsWhole = true, TreeArrangement = new DiagramMindMapLayout() }
        ],
        GroupTypes = [new DiagramGroupType { Name = "area", Collapsible = true, ConnectsAsWhole = true }, new DiagramGroupType { Name = "marks", Kind = DiagramGroupKind.Overlay }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "branch", Tree = true }],
        DefaultLinkType = "arrow"
    };

    private static readonly DiagramSchema PlainSchema = Schema with { LinkTypes = [new DiagramLinkType { Name = "arrow" }] };

    private readonly BunitJSModuleInterop controller;

    public HiddenMoveTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        controller = JSInterop.SetupModule(MusselDiagramView.ModulePath).SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
    }

    [Theory]
    [InlineData("m", """{"n":["m"],"m":["k"]}""")]
    [InlineData("nm", """{"n":["m"]}""")]
    [InlineData("m mk", """{"n":["m"],"m":["k"]}""")]
    [InlineData("m k", """{"n":["m"],"m":["k"],"k":["e"]}""")]
    [InlineData("k e", null)]
    [InlineData("n", null)]
    [InlineData("s", null)]
    [InlineData("", null)]
    public void WhatFollowsThroughHiddenElementsIsSent(string hidden, string? expected)
    {
        var diagram = CreateDiagram();
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, hidden.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

        AssertCarried(expected);
    }

    [Fact]
    public void AHiddenGroupPassesOnWhatItsDescendantsCarry()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 200, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "h", Type = "area", Bounds = new DiagramRect(20, 240, 300, 200), ParentId = "g" });
        diagram.Add(Node("c", 40, 300, "h"));
        diagram.Add(Node("alone", 40, 380, "h"));
        diagram.Add(Node("t", 600, 300));
        diagram.Add(new DiagramGroup { Id = "o", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = ["alone", "s"] });
        diagram.Connect(Link("sg", "branch", "s", "g"));
        diagram.Connect(Link("ct", "branch", "c", "t"));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, ["g"]));

        AssertCarried("""{"s":["g"],"g":["h"],"h":["c","alone"],"c":["t"],"o":["alone"]}""");
    }

    [Theory]
    [InlineData("connect", true)]
    [InlineData("reconnect", true)]
    [InlineData("reconnect the target", true)]
    [InlineData("parent", true)]
    [InlineData("members", true)]
    [InlineData("overlay", true)]
    [InlineData("overlay around others", false)]
    [InlineData("frame", true)]
    [InlineData("frame of a hidden element", true)]
    [InlineData("frame of another", false)]
    [InlineData("type", true)]
    [InlineData("dead end", false)]
    [InlineData("move", false)]
    [InlineData("label", false)]
    [InlineData("arrow", false)]
    public async Task TheTableIsSentAgainOnlyWhenOthersFollow(string change, bool isSent)
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(1000, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "o", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = ["s"] });
        diagram.Add(Node("z", 800, 200));
        diagram.Connect(Link("unseen", "branch", "s", "z"));
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, ["m", "z"]));
        var sent = controller.Invocations["setTable"].Count;

        await cut.InvokeAsync(() =>
        {
            switch (change)
            {
                case "connect":
                    diagram.Connect(Link("ms", "branch", "m", "s"));
                    break;
                case "reconnect":
                    diagram.Reconnect("nm", DiagramLinkEndSide.Source, new DiagramLinkEnd("s"));
                    break;
                case "reconnect the target":
                    diagram.Reconnect("nm", DiagramLinkEndSide.Target, new DiagramLinkEnd("z"));
                    break;
                case "parent":
                    diagram.SetParent(["m"], "g");
                    break;
                case "members":
                    diagram.Replace((DiagramGroup)diagram.Find("o")! with { MemberIds = ["s", "m"] });
                    break;
                case "overlay":
                    diagram.Add(new DiagramGroup { Id = "p", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = ["m", "s"] });
                    break;
                case "frame" or "frame of a hidden element" or "frame of another":
                    diagram.Replace((DiagramNode)diagram.Find(change switch { "frame" => "n", "frame of another" => "s", _ => "m" })! with { ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
                    break;
                case "type":
                    diagram.Replace((DiagramLink)diagram.Find("nm")! with { Type = "arrow" });
                    break;
                case "dead end":
                    diagram.Reconnect("unseen", DiagramLinkEndSide.Source, new DiagramLinkEnd("k"));
                    break;
                case "overlay around others":
                    diagram.Add(new DiagramGroup { Id = "p", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = ["k", "s"] });
                    break;
                case "move":
                    diagram.Move(["n"], new DiagramPoint(0, 100));
                    break;
                case "label":
                    diagram.Replace((DiagramNode)diagram.Find("m")! with { Label = "m" });
                    break;
                default:
                    diagram.Connect(Link("se", "arrow", "s", "e"));
                    break;
            }
        });

        Assert.Equal(isSent ? 1 : 0, controller.Invocations["setTable"].Count - sent);
    }

    [Fact]
    public async Task WhatIsAddedToTheContentOfACollapsedGroupCarriesIt()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 200, 400, 300) });
        diagram.Add(Node("c", 40, 300, "g"));
        diagram.Connect(Link("cs", "branch", "c", "s"));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        AssertCarried("""{"g":["c"],"c":["s"]}""");

        await cut.InvokeAsync(() => diagram.Add(new DiagramGroup { Id = "o", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = ["c", "n"] }));

        AssertCarried("""{"g":["c"],"c":["s"],"o":["c"]}""");

        await cut.InvokeAsync(() => diagram.Connect(Link("ec", "branch", "e", "c")));

        AssertCarried("""{"g":["c"],"c":["s"],"o":["c"],"e":["c"]}""");

        await cut.InvokeAsync(() => diagram.Replace((DiagramLink)diagram.Find("ec")! with { Type = "arrow" }));

        AssertCarried("""{"g":["c"],"c":["s"],"o":["c"]}""");

        await cut.InvokeAsync(() => diagram.Replace((DiagramLink)diagram.Find("ec")! with { Type = "branch" }));

        AssertCarried("""{"g":["c"],"c":["s"],"o":["c"],"e":["c"]}""");

        await cut.InvokeAsync(() => diagram.Delete(["ec"]));

        AssertCarried("""{"g":["c"],"c":["s"],"o":["c"]}""");
    }

    [Theory]
    [InlineData("parent", true)]
    [InlineData("overlay", true)]
    [InlineData("undo", true)]
    [InlineData("delete", true)]
    [InlineData("members", true)]
    [InlineData("move", false)]
    [InlineData("parent of another", false)]
    public async Task TheFramesAroundHiddenElementsAreSentAgainWithoutTreeLinks(string change, bool isSent)
    {
        var diagram = new Diagram(PlainSchema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "h", Type = "area", Bounds = new DiagramRect(500, 0, 400, 300) });
        diagram.Add(Node("a", 20, 50, "g"));
        diagram.Add(Node("b", 20, 150, "g"));
        diagram.Add(Node("c", 20, 400));
        diagram.Add(new DiagramGroup { Id = "o", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = ["a", "b"] });
        if (change == "undo")
        {
            diagram.Delete(["o"]);
        }

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, ["a"]));
        var sent = controller.Invocations["setTable"].Count;

        await cut.InvokeAsync(() =>
        {
            switch (change)
            {
                case "parent":
                    diagram.SetParent(["a"], "h");
                    break;
                case "overlay":
                    diagram.Add(new DiagramGroup { Id = "p", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = ["a", "c"] });
                    break;
                case "undo":
                    diagram.Undo();
                    break;
                case "delete":
                    diagram.Delete(["o"]);
                    break;
                case "members":
                    diagram.Replace((DiagramGroup)diagram.Find("o")! with { MemberIds = ["b", "c"] });
                    break;
                case "move":
                    diagram.Move(["a"], new DiagramPoint(10, 10));
                    break;
                default:
                    diagram.SetParent(["c"], "h");
                    break;
            }
        });

        Assert.Equal(isSent ? 1 : 0, controller.Invocations["setTable"].Count - sent);
        if (isSent)
        {
            AssertCarried(change switch { "parent" => """{"h":["a"],"o":["a"]}""", "overlay" => """{"g":["a"],"o":["a"],"p":["a"]}""", "delete" or "members" => null, _ => """{"g":["a"],"o":["a"]}""" });
        }
    }

    [Theory]
    [InlineData("m", "n")]
    [InlineData("m k", "n")]
    [InlineData("k", "m")]
    [InlineData("nm", "")]
    [InlineData("n", "")]
    [InlineData("s", "")]
    [InlineData("", "")]
    public void AnElementWithAHiddenBranchStaysOffTheFrames(string hidden, string expected)
    {
        var diagram = CreateDiagram();
        diagram.Add(Node("central", 0, 200) with { Type = "central" });
        diagram.Connect(Link("centralm", "arrow", "central", "m"));
        diagram.Connect(Link("centrals", "branch", "central", "s"));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, hidden.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

        Assert.Equal(expected, String.Join(' ', SentTable().GetProperty("boxes").EnumerateArray().Where(static x => x.TryGetProperty("hiddenBranch", out _)).Select(static x => x.GetProperty("id").GetString())));
    }

    [Theory]
    [InlineData("collapse", false, true)]
    [InlineData("expand", true, false)]
    [InlineData("hide", false, true)]
    [InlineData("show", true, false)]
    [InlineData("connect", false, true)]
    [InlineData("disconnect", true, false)]
    [InlineData("delete", true, false)]
    [InlineData("undo", false, true)]
    [InlineData("reconnect", true, false)]
    [InlineData("type", true, false)]
    [InlineData("type of a shown link", false, true)]
    [InlineData("frame", true, false)]
    public async Task AHiddenBranchIsSentWhenItChanges(string change, bool before, bool after)
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(1000, 0, 400, 300) });
        string[] hidden = ["m", "k", "e"];
        switch (change)
        {
            case "collapse" or "hide":
                hidden = [];
                break;
            case "expand":
                hidden = [];
                diagram.Replace((DiagramNode)diagram.Find("n")! with { Collapsed = true });
                break;
            case "connect" or "undo":
                diagram.Delete(["nm"]);
                break;
            case "type of a shown link":
                diagram.Replace((DiagramLink)diagram.Find("nm")! with { Type = "arrow" });
                break;
        }

        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, hidden));
        Assert.Equal(before, HasHiddenBranch("n"));

        switch (change)
        {
            case "hide":
                cut.Render(static parameters => parameters.Add(static p => p.HiddenIds, ["m", "k", "e"]));
                break;
            case "show":
                cut.Render(static parameters => parameters.Add(static p => p.HiddenIds, null));
                break;
            default:
                await cut.InvokeAsync(() => Change(diagram, change));
                break;
        }

        Assert.Equal(after, HasHiddenBranch("n"));
    }

    [Fact]
    public async Task ABranchNobodySeesCostsNothingToFollow()
    {
        var diagram = CreateDiagram();
        for (var i = 0; i < 300; i++)
        {
            diagram.Add(Node($"x{i}", i * 150, 500));
            if (i > 0)
            {
                diagram.Connect(Link($"xl{i}", "branch", $"x{i - 1}", $"x{i}"));
            }
        }

        diagram.Replace((DiagramNode)diagram.Find("x5")! with { Collapsed = true });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => diagram.Connect(Link("se", "branch", "s", "e")));
        var (snapshot, trees) = (diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index));
        Assert.InRange(trees.Hidden.Count, 500, 600);

        Assert.Null(HiddenPassages.Find(snapshot, trees));
        var from = GC.GetAllocatedBytesForCurrentThread();
        _ = HiddenPassages.Find(snapshot, trees);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - from);
        diagram.Replace((DiagramNode)diagram.Find("x3")! with { Label = "x" });
        (snapshot, trees) = (diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index));
        string[] ids = ["x3"];
        var listed = ids.ToHashSet(StringComparer.Ordinal);
        from = GC.GetAllocatedBytesForCurrentThread();
        _ = ScriptTables.Changes(1, snapshot, ids, listed, [], [], trees);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - from, 1, 8_000);
    }

    [Fact]
    public void HiddenLinksAreCountedWithAndWithoutPorts()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Add(Node("c", 600, 0));
        diagram.Connect(Link("whole", "arrow", "a", "b"));
        diagram.Connect(new DiagramLink { Id = "ports", Type = "arrow", Source = new DiagramLinkEnd("a", "out"), Target = new DiagramLinkEnd("b", "in") });
        diagram.Connect(Link("ac", "arrow", "a", "c"));
        diagram.Connect(Link("self", "arrow", "a", "a"));
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, ["b", "self"]));

        var boxes = SentTable().GetProperty("boxes").EnumerateArray().ToDictionary(static x => x.GetProperty("id").GetString()!, StringComparer.Ordinal);
        Assert.Equal("""{"":2,"out":1}""", boxes["a"].GetProperty("hiddenLinks").GetRawText());
        Assert.False(boxes["c"].TryGetProperty("hiddenLinks", out _));
    }

    [Fact]
    public async Task TheScriptMovesWhatTheChangeMoves()
    {
        var random = new RandomNumbers();
        var views = new JsonArray();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < 60; i++)
        {
            views.Add(new JsonObject { ["steps"] = await WalkAsync(random, counts).ConfigureAwait(true) });
        }

        var data = new JsonObject { ["table"] = JsonNode.Parse("""{ "version": 1, "boxes": [], "links": [] }"""), ["schema"] = JsonNode.Parse("""{ "types": [], "linkTypes": [] }"""), ["routes"] = new JsonArray(), ["rules"] = new JsonArray(), ["numbers"] = new JsonArray(), ["views"] = views };
        var file = Path.Combine(Path.GetTempPath(), $"mussel-diagram-moves-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, data.ToJsonString(), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
        try
        {
            var (exitCode, log) = await ParityTests.RunNodeAsync(file).ConfigureAwait(true);
            if (exitCode is null)
            {
                Assert.Skip("node was not found, so the parity tests are skipped.");
                return;
            }

            Assert.True(exitCode == 0, log);
            Assert.All(["through", "linked", "free", "framed", "held", "movers", "changes", "tables"], x => Assert.InRange(counts.GetValueOrDefault(x), 50, Int32.MaxValue));
        }
        finally
        {
            File.Delete(file);
        }
    }

    private async Task<JsonArray> WalkAsync(RandomNumbers random, Dictionary<string, int> counts)
    {
        var diagram = RandomDiagram(random);
        var hidden = RandomIds(random, diagram);
        string? root = null;
        var (tables, changes) = (controller.Invocations["setTable"].Count, controller.Invocations["applyChanges"].Count);
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HiddenIds, hidden));
        var steps = new JsonArray { Step("start", [new JsonObject { ["table"] = JsonNode.Parse(((JsonElement)JSInterop.Invocations["attach"][^1].Arguments[3]!).GetRawText()) }]) };
        for (var i = 0; i < 12; i++)
        {
            var name = await ChangeAsync().ConfigureAwait(true);
            var sent = new JsonArray();
            foreach (var invocation in controller.Invocations["setTable"].Skip(tables).Concat(controller.Invocations["applyChanges"].Skip(changes)))
            {
                var isTable = invocation.Identifier == "setTable";
                sent.Add(new JsonObject { [isTable ? "table" : "changes"] = JsonNode.Parse(((JsonElement)invocation.Arguments[0]!).GetRawText()) });
                Count(isTable ? "tables" : "changes");
            }

            (tables, changes) = (controller.Invocations["setTable"].Count, controller.Invocations["applyChanges"].Count);
            steps.Add(Step(name, sent));
        }

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask()).ConfigureAwait(true);
        return steps;

        async Task<string> ChangeAsync()
        {
            var boxes = diagram.Snapshot.Nodes.Concat<DiagramBox>(diagram.Snapshot.Groups).Where(static x => x is not DiagramGroup { Kind: DiagramGroupKind.Overlay }).ToArray();
            var (box, other) = (random.Pick(boxes), random.Pick(boxes));
            var kind = random.Next(13);
            if (kind == 0)
            {
                hidden = RandomIds(random, diagram);
                cut.Render(parameters => parameters.Add(static p => p.HiddenIds, hidden));
                return $"hide {String.Join(' ', hidden)}";
            }

            if (kind == 1)
            {
                root = random.Next(2) == 0 ? null : random.Pick(["g0", "g1", "g2"]);
                cut.Render(parameters => parameters.Add(static p => p.RootId, root));
                return $"root {root}";
            }

            try
            {
                await cut.InvokeAsync(() => Change(kind, box, other)).ConfigureAwait(true);
            }
            catch (DiagramException)
            {
                return "refused";
            }

            return $"{kind} {box.Id} {other.Id}";
        }

        void Change(int kind, DiagramBox box, DiagramBox other)
        {
            var links = diagram.Snapshot.Links;
            var link = links[random.Next(links.Length)];
            switch (kind)
            {
                case 2:
                    diagram.Move([box.Id], new DiagramPoint(30, 40));
                    break;
                case 3:
                    diagram.Connect(Link($"new{diagram.Snapshot.Version}", random.Pick(["branch", "branch", "arrow"]), box.Id, other.Id));
                    break;
                case 4:
                    diagram.Delete([link.Id]);
                    break;
                case 5:
                    diagram.Reconnect(link.Id, DiagramLinkEndSide.Source, new DiagramLinkEnd(box.Id));
                    break;
                case 6:
                    diagram.Reconnect(link.Id, DiagramLinkEndSide.Target, new DiagramLinkEnd(box.Id));
                    break;
                case 7:
                    diagram.SetParent([box.Id], other is DiagramGroup ? other.Id : null);
                    break;
                case 8:
                    diagram.Replace(box switch { DiagramGroup group => group with { Collapsed = !group.Collapsed }, _ => box with { Collapsed = !box.Collapsed } });
                    break;
                case 9:
                    diagram.Replace((DiagramGroup)diagram.Find("o")! with { MemberIds = [box.Id, other.Id] });
                    break;
                case 10:
                    diagram.Add(new DiagramGroup { Id = $"o{diagram.Snapshot.Version}", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = String.Equals(box.Id, other.Id, StringComparison.Ordinal) ? [box.Id] : [box.Id, other.Id] });
                    break;
                case 11:
                    diagram.Replace(link with { Type = link.Type == "branch" ? "arrow" : "branch" });
                    break;
                default:
                    diagram.Replace(diagram.Find("n0") is DiagramNode { Attachment: null } node ? node with { ParentId = "g0", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) } : (DiagramNode)diagram.Find("n0")! with { Attachment = null });
                    break;
            }
        }

        JsonObject Step(string name, JsonArray sent)
        {
            var (snapshot, index) = (diagram.Snapshot, diagram.Index);
            var rootGroup = root is null ? null : (DiagramGroup)snapshot.Find(root)!;
            var trees = snapshot.TreesOf(index).Without(Visibility.LeftOut(snapshot, hidden, rootGroup), rootGroup, snapshot);
            var shown = cut.FindAll("[data-id]").Select(static x => x.GetAttribute("data-id")!).ToHashSet(StringComparer.Ordinal);
            string[] boxes = [.. shown.Where(x => snapshot.Find(x) is DiagramBox).Order(StringComparer.Ordinal)];
            var isSingle = snapshot.Links.Where(trees.IsTreeLink).GroupBy(static x => x.Target.ElementId, StringComparer.Ordinal).All(static x => x.Select(static link => link.Source.ElementId).Distinct(StringComparer.Ordinal).Count() == 1);
            var cases = new JsonArray();
            foreach (var id in boxes)
            {
                Add([id]);
                var second = random.Pick(boxes);
                if (!String.Equals(id, second, StringComparison.Ordinal))
                {
                    Add([id, second]);
                }
            }

            return new JsonObject { ["name"] = name, ["sent"] = sent, ["cases"] = cases };

            void Add(string[] roots)
            {
                var all = new SnapshotEditor(snapshot, index).Moving(roots);
                string[] moving = [.. all.Where(shown.Contains).Order(StringComparer.Ordinal)];
                string[] frames = [.. snapshot.Groups.Where(x => (x.Kind == DiagramGroupKind.Overlay) && shown.Contains(x.Id) && x.MemberIds.All(member => all.Contains(trees.HolderOf(member) ?? member))).Select(static x => x.Id)];
                bool? isAlone = (roots.Length == 1) && (snapshot.Find(roots[0]) is DiagramNode { Type: "box" }) ? all.Count(x => snapshot.Find(x) is DiagramBox and not DiagramGroup { Kind: DiagramGroupKind.Overlay }) == 1 : null;
                bool? isLinked = (roots.Length == 1) && (snapshot.Find(roots[0]) is DiagramNode) ? snapshot.GetLinks(roots[0]).Length > 0 : null;
                var movers = isSingle && (random.Next(4) == 0) ? boxes.Select(x => TreeEdits.Movers(snapshot, index, roots, x)).FirstOrDefault(static x => x is not null) : null;
                Count(all.Any(x => !shown.Contains(x)) && (moving.Length > 1) ? "through" : "plain");
                Count(snapshot.Groups.Any(x => (x.Kind == DiagramGroupKind.Overlay) && shown.Contains(x.Id) && (HiddenPassages.FramesOf(x.MemberIds, trees).Count > 0) && frames.Contains(x.Id, StringComparer.Ordinal)) ? "framed" : "unframed");
                Count(isLinked switch { true => "linked", false => "free", _ => "several" });
                Count((isAlone == false) && (moving.Length == 1) ? "held" : "loose");
                Count(movers is null ? "still" : "movers");
                cases.Add(new JsonObject
                {
                    ["roots"] = Names(roots),
                    ["expected"] = new JsonObject { ["moving"] = Names(moving), ["frames"] = Names(frames), ["linked"] = isLinked, ["attachable"] = isAlone, ["movers"] = movers is null ? null : Names(movers) }
                });
            }
        }

        void Count(string name) => counts[name] = counts.GetValueOrDefault(name) + 1;
    }

    private static JsonArray Names(IEnumerable<string> ids) => [.. ids.Select(static x => JsonValue.Create(x))];

    private static string[] RandomIds(RandomNumbers random, Diagram diagram)
    {
        string[] all = [.. diagram.Snapshot.Elements.Keys.Order(StringComparer.Ordinal)];
        return [.. Enumerable.Range(0, random.Next(5)).Select(_ => random.Pick(all)).Distinct(StringComparer.Ordinal)];
    }

    private static Diagram RandomDiagram(RandomNumbers random)
    {
        var diagram = new Diagram(Schema);
        for (var i = 0; i < 3; i++)
        {
            diagram.Add(new DiagramGroup { Id = $"g{i}", Type = "area", Bounds = new DiagramRect(i * 500, 600, 400, 300), ParentId = (i > 0) && (random.Next(2) == 0) ? $"g{random.Next(i)}" : null });
        }

        for (var i = 0; i < 9; i++)
        {
            diagram.Add(Node($"n{i}", i * 150, (i % 3) * 100, random.Next(2) == 0 ? $"g{random.Next(3)}" : null) with { Type = i < 3 ? "central" : "box" });
        }

        diagram.Add(new DiagramGroup { Id = "o", Type = "marks", Kind = DiagramGroupKind.Overlay, MemberIds = [$"n{random.Next(9)}", $"g{random.Next(3)}"] });
        string[] boxes = [.. diagram.Snapshot.Nodes.Select(static x => x.Id), "g0", "g1", "g2"];
        for (var i = 0; i < 14; i++)
        {
            var (source, target) = (random.Pick(boxes), random.Pick(boxes));
            if ((source != target) && ((random.Next(8) == 0) || !diagram.Snapshot.Links.Any(x => x.Target.ElementId == target)))
            {
                diagram.Connect(Link($"l{i}", random.Next(6) == 0 ? "arrow" : "branch", source, target));
            }
        }

        return diagram;
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        foreach (var (id, x) in new[] { ("n", 0), ("m", 200), ("k", 400), ("e", 600), ("s", 800) })
        {
            diagram.Add(Node(id, x, 0));
        }

        diagram.Connect(Link("nm", "branch", "n", "m"));
        diagram.Connect(Link("mk", "branch", "m", "k"));
        diagram.Connect(Link("ke", "branch", "k", "e"));
        return diagram;
    }

    private static DiagramNode Node(string id, double x, double y, string? parentId = null) => new() { Id = id, Type = "box", Bounds = new DiagramRect(x, y, 100, 50), ParentId = parentId };

    private static DiagramLink Link(string id, string type, string source, string target) => new() { Id = id, Type = type, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) };

    private static void Change(Diagram diagram, string change)
    {
        switch (change)
        {
            case "collapse" or "expand":
                diagram.Replace((DiagramNode)diagram.Find("n")! with { Collapsed = change == "collapse" });
                break;
            case "connect":
                diagram.Connect(Link("nm2", "branch", "n", "m"));
                break;
            case "disconnect":
                diagram.Delete(["nm"]);
                break;
            case "delete":
                diagram.Delete(["m"]);
                break;
            case "undo":
                diagram.Undo();
                break;
            case "reconnect":
                diagram.Reconnect("nm", DiagramLinkEndSide.Source, new DiagramLinkEnd("s"));
                break;
            case "type" or "type of a shown link":
                diagram.Replace((DiagramLink)diagram.Find("nm")! with { Type = change == "type" ? "arrow" : "branch" });
                break;
            default:
                diagram.Replace((DiagramNode)diagram.Find("m")! with { ParentId = "g", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
                break;
        }
    }

    private bool HasHiddenBranch(string id)
    {
        var tables = JSInterop.Invocations["attach"].Select(static x => (JsonElement)x.Arguments[3]!);
        var sent = controller.Invocations["setTable"].Concat(controller.Invocations["applyChanges"]).Select(static x => (JsonElement)x.Arguments[0]!);
        var box = tables.Concat(sent).OrderBy(static x => x.GetProperty("version").GetInt64()).SelectMany(static x => x.GetProperty("boxes").EnumerateArray()).Last(x => x.GetProperty("id").GetString() == id);
        return box.TryGetProperty("hiddenBranch", out var value) && value.GetBoolean();
    }

    private void AssertCarried(string? expected)
    {
        var table = SentTable();
        Assert.Equal(expected is not null, table.TryGetProperty("carried", out var carried));
        if (expected is not null)
        {
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(carried.GetRawText())), carried.GetRawText());
        }
    }

    private JsonElement SentTable()
    {
        var sent = controller.Invocations["setTable"];
        return (JsonElement)(sent.Count > 0 ? sent[^1].Arguments[0]! : JSInterop.Invocations["attach"][^1].Arguments[3]!);
    }
}
