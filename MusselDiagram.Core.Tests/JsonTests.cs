namespace MusselDiagram;

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class JsonTests
{
    private static readonly DiagramSchema JsonSchema = Schema with
    {
        NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "typed", DataType = TestJsonContext.Default.ServerData }],
        SharedItemTypes = [new DiagramSharedItemType { Name = "config", DataType = TestJsonContext.Default.ServerData }]
    };

    [Fact]
    public void SaveWritesTheDocumentedFields()
    {
        using var document = JsonDocument.Parse(CreateDiagram().ToJson());
        var root = document.RootElement;

        Assert.Equal("mussel-diagram", root.GetProperty("format").GetString());
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        var vpc = root.GetProperty("groups")[0];
        Assert.Equal("tree", vpc.GetProperty("kind").GetString());
        Assert.Equal(0, vpc.GetProperty("x").GetDouble());
        Assert.Equal(["select", "move"], vpc.GetProperty("permissions").EnumerateArray().Select(static x => x.GetString()));
        Assert.Equal(["cidr", "note"], vpc.GetProperty("texts").EnumerateObject().Select(static x => x.Name));
        Assert.False(vpc.TryGetProperty("parent", out _));
        Assert.False(vpc.TryGetProperty("locked", out _));
        var asg = root.GetProperty("groups")[1];
        Assert.Equal("overlay", asg.GetProperty("kind").GetString());
        Assert.False(asg.TryGetProperty("x", out _));
        Assert.Equal(["web"], asg.GetProperty("members").EnumerateArray().Select(static x => x.GetString()));
        var web = root.GetProperty("nodes")[0];
        Assert.True(web.GetProperty("locked").GetBoolean());
        Assert.Equal("vpc", web.GetProperty("parent").GetString());
        Assert.Equal("cfg", web.GetProperty("data").GetProperty("ConfigId").GetString());
        var link = root.GetProperty("links")[0];
        Assert.Equal("in", link.GetProperty("target").GetProperty("port").GetString());
        Assert.False(link.GetProperty("source").TryGetProperty("port", out _));
        Assert.Equal(2, link.GetProperty("route")[0].GetArrayLength());
        Assert.Equal("HTTPS", link.GetProperty("label").GetString());
        Assert.Equal(["port"], link.GetProperty("texts").EnumerateObject().Select(static x => x.Name));
        var position = link.GetProperty("labelPositions").GetProperty("label");
        Assert.Equal(0.25, position.GetProperty("along").GetDouble());
        Assert.Equal(4, position.GetProperty("x").GetDouble());
        Assert.Equal(-12, position.GetProperty("y").GetDouble());
        Assert.Equal("Config", root.GetProperty("sharedItems")[0].GetProperty("label").GetString());
    }

    [Fact]
    public void LoadReadsWhatSaveWrote()
    {
        var diagram = CreateDiagram();
        var json = diagram.ToJson();
        var loaded = new Diagram(JsonSchema);

        var issues = loaded.LoadJson(json);

        Assert.Empty(issues);
        Assert.True(SnapshotContent.Same(diagram.Snapshot, loaded.Snapshot));
        Assert.IsType<ServerData>(loaded.Find("web")!.Data);
        Assert.Equal(json, loaded.ToJson());
    }

    [Fact]
    public void LoadFixesBrokenStructures()
    {
        var diagram = new Diagram(JsonSchema);

        var issues = diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "groups": [
                { "id": "g1", "type": "vpc", "kind": "tree", "x": 0, "y": 0, "width": 400, "height": 300, "parent": "g2" },
                { "id": "g2", "type": "vpc", "kind": "tree", "x": 0, "y": 0, "width": 400, "height": 300, "parent": "g1" },
                { "id": "kind", "type": "scaling", "kind": "tree", "x": 500, "y": 0, "width": 100, "height": 100 },
                { "id": "asg", "type": "scaling", "kind": "overlay", "members": ["n1", "missing", "l1"] },
                { "id": "empty", "type": "scaling", "kind": "overlay", "members": ["missing"] }
              ],
              "nodes": [
                { "id": "n1", "type": "server", "x": 40, "y": 80, "width": 100, "height": 50, "parent": "nowhere" },
                { "id": "n1", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 },
                { "id": "n2", "type": "server", "x": 300, "y": 0, "width": 0, "height": 50 },
                { "id": "n3", "type": "typed", "x": 600, "y": 0, "width": 100, "height": 50, "data": { "Name": 5 } }
              ],
              "links": [
                { "id": "l1", "type": "arrow", "source": { "element": "n1" }, "target": { "element": "n2" } },
                { "id": "l2", "type": "arrow", "source": { "element": "n1" }, "target": { "element": "gone" } },
                { "id": "l3", "type": "arrow", "source": { "element": "n1" } }
              ],
              "extra": true
            }
            """);

        Assert.Equal(
            [
                (DiagramIssueKind.KindMismatch, "kind"),
                (DiagramIssueKind.DuplicateId, "n1"),
                (DiagramIssueKind.InvalidSize, "n2"),
                (DiagramIssueKind.UnreadableData, "n3"),
                (DiagramIssueKind.MissingEnd, "l3"),
                (DiagramIssueKind.InvalidParent, "n1"),
                (DiagramIssueKind.InvalidParent, "g1"),
                (DiagramIssueKind.InvalidMember, "asg"),
                (DiagramIssueKind.InvalidMember, "asg"),
                (DiagramIssueKind.InvalidMember, "empty"),
                (DiagramIssueKind.MissingEnd, "l2")
            ],
            issues.Select(static x => (x.Kind, x.ElementIds[0])));
        var snapshot = diagram.Snapshot;
        Assert.Equal(["g1", "g2", "kind", "asg"], snapshot.Groups.Select(static x => x.Id));
        Assert.Null(snapshot.GetParent("g1"));
        Assert.Equal("g1", snapshot.GetParent("g2")!.Id);
        Assert.Null(snapshot.GetParent("n1"));
        Assert.Equal(new DiagramRect(300, 0, 120, 60), ((DiagramBox)snapshot.Find("n2")!).Bounds);
        Assert.IsType<JsonElement>(snapshot.Find("n3")!.Data);
        Assert.Equal(["l1"], snapshot.Links.Select(static x => x.Id));
        Assert.Equal(["n1"], ((DiagramGroup)snapshot.Find("asg")!).MemberIds);
        Assert.Contains(diagram.Validate(), static x => (x.Kind == DiagramIssueKind.UnregisteredType) && (x.ElementIds[0] == "kind"));
    }

    [Theory]
    [InlineData("stack", true)]
    [InlineData("TREE", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AnUnknownGroupKindIsReadAsATreeGroupWithAnIssue(string? kind, bool reported)
    {
        var json = JsonNode.Parse(CreateDiagram().ToJson())!;
        json["groups"]![0]!["kind"] = kind;
        json["nodes"]![0]!["kind"] = kind;
        var loaded = new Diagram(JsonSchema);

        var issues = loaded.LoadJson(json.ToJsonString());

        Assert.Equal(DiagramGroupKind.Tree, ((DiagramGroup)loaded.Find("vpc")!).Kind);
        Assert.Equal(reported ? [(DiagramIssueKind.KindMismatch, "vpc")] : [], issues.Select(static x => (x.Kind, x.ElementIds[0])));
    }

    [Fact]
    public void UnknownPermissionsAreLeftOutWithOneIssuePerElement()
    {
        var json = JsonNode.Parse(CreateDiagram().ToJson())!;
        json["nodes"]![0]!["permissions"] = new JsonArray("select", "fly", null, "MOVE", "swim");
        json["links"]![0]!["permissions"] = new JsonArray("dive");
        json["groups"]![0]!["permissions"] = new JsonArray("select");
        var loaded = new Diagram(JsonSchema);

        var issues = loaded.LoadJson(json.ToJsonString());

        Assert.Equal(DiagramPermissions.Select | DiagramPermissions.Move, ((DiagramBox)loaded.Find(json["nodes"]![0]!["id"]!.GetValue<string>())!).Permissions);
        Assert.Equal(DiagramPermissions.None, ((DiagramLink)loaded.Find("l1")!).Permissions);
        Assert.All(issues, static x => Assert.Equal((DiagramIssueSeverity.Warning, DiagramIssueKind.InvalidPermissions), (x.Severity, x.Kind)));
        Assert.Equal(["fly, swim", "dive"], issues.Select(static x => x.Arguments[0]));
        Assert.Equal("l1", issues[1].ElementIds[0]);
    }

    [Fact]
    public void AnEmptyIconStaysEmptyAndIsNotARejectedUrl()
    {
        var diagram = CreateDiagram();
        var (empty, plain) = (diagram.Snapshot.Nodes[0], diagram.Snapshot.Nodes[1]);
        diagram.Replace(empty with { Icon = string.Empty });
        var loaded = new Diagram(JsonSchema);

        loaded.LoadJson(diagram.ToJson());

        Assert.Equal(string.Empty, ((DiagramNode)loaded.Find(empty.Id)!).Icon);
        Assert.Null(((DiagramNode)loaded.Find(plain.Id)!).Icon);
        Assert.DoesNotContain(loaded.Validate(), x => (x.Kind == DiagramIssueKind.RejectedUrl) && x.ElementIds.Contains(empty.Id));
    }

    [Fact]
    public void AKeptSnapshotIsWrittenWithTheTypesOfTheDiagram()
    {
        var diagram = CreateDiagram();
        var kept = diagram.Snapshot;
        var json = diagram.ToJson();
        diagram.Delete(["l1"]);

        Assert.Equal(json, diagram.ToJson(kept));
        Assert.NotEqual(json, diagram.ToJson());
    }

    [Fact]
    public void ALabelPositionOutsideTheRangeIsLeftOut()
    {
        var json = JsonNode.Parse(CreateDiagram().ToJson())!;
        json["links"]![0]!["labelPositions"] = new JsonObject
        {
            ["far"] = new JsonObject { ["along"] = 0.5, ["x"] = 3e12 },
            ["near"] = new JsonObject { ["along"] = 0.5, ["y"] = -8 }
        };
        var loaded = new Diagram(JsonSchema);

        var issues = loaded.LoadJson(json.ToJsonString());

        var link = (DiagramLink)loaded.Find("l1")!;
        Assert.Equal(["near"], link.LabelPositions.Keys);
        Assert.Equal(new DiagramLinkLabelPosition(0.5, new DiagramPoint(0, -8)), link.LabelPositions["near"]);
        var issue = Assert.Single(issues);
        Assert.Equal(DiagramIssueKind.InvalidLook, issue.Kind);
        Assert.Equal(["l1"], issue.ElementIds);
    }

    [Fact]
    public void NullsInTheListsOfElementsAreSkipped()
    {
        var diagram = new Diagram(JsonSchema);

        var issues = diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "groups": [null, { "id": "g1", "type": "vpc", "kind": "tree", "x": 0, "y": 0, "width": 400, "height": 300 }],
              "nodes": [null, { "id": "n1", "type": "server", "x": 40, "y": 80, "width": 100, "height": 50 }, null],
              "links": [null],
              "sharedItems": [null]
            }
            """);

        Assert.Empty(issues);
        Assert.Equal(["g1"], diagram.Snapshot.Groups.Select(static x => x.Id));
        Assert.Equal(["n1"], diagram.Snapshot.Nodes.Select(static x => x.Id));
        Assert.Empty(diagram.Snapshot.Links);
        Assert.Empty(diagram.Snapshot.SharedItems);
    }

    [Fact]
    public void DataThatTheTypeOfTheAppRefusesStaysJson()
    {
        var diagram = new Diagram(JsonSchema with { NodeTypes = [.. JsonSchema.NodeTypes, new DiagramNodeType { Name = "port", DataType = TestJsonContext.Default.PortData }] });

        var issues = diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [
                { "id": "bad", "type": "port", "x": 0, "y": 0, "width": 100, "height": 50, "data": { "Port": -1 } },
                { "id": "good", "type": "port", "x": 200, "y": 0, "width": 100, "height": 50, "data": { "Port": 80 } }
              ]
            }
            """);

        var issue = Assert.Single(issues);
        Assert.Equal((DiagramIssueKind.UnreadableData, "bad"), (issue.Kind, issue.ElementIds[0]));
        Assert.IsType<JsonElement>(diagram.Find("bad")!.Data);
        Assert.Equal(new PortData(80), diagram.Find("good")!.Data);
    }

    [Fact]
    public void OverlayGroupsThatShareMembersEachKeepThemOnce()
    {
        var diagram = new Diagram(JsonSchema);

        var issues = diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "groups": [
                { "id": "a", "type": "scaling", "kind": "overlay", "members": ["n1", "n2", "n1"] },
                { "id": "b", "type": "scaling", "kind": "overlay", "members": ["n2", "n1"] }
              ],
              "nodes": [
                { "id": "n1", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 },
                { "id": "n2", "type": "server", "x": 200, "y": 0, "width": 100, "height": 50 }
              ],
              "links": []
            }
            """);

        Assert.Empty(issues);
        Assert.Equal(["n1", "n2"], ((DiagramGroup)diagram.Snapshot.Find("a")!).MemberIds);
        Assert.Equal(["n2", "n1"], ((DiagramGroup)diagram.Snapshot.Find("b")!).MemberIds);
    }

    [Theory]
    [InlineData(Double.NaN, 0, 0)]
    [InlineData(3e12, 0, 0)]
    [InlineData(0.5, Double.PositiveInfinity, 0)]
    [InlineData(0.5, 0, -3e12)]
    public void ALabelPositionTheJsonCannotKeepIsRefused(double along, double x, double y)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("ab", "a", "b"));
        var positions = ImmutableDictionary<string, DiagramLinkLabelPosition>.Empty.Add("label", new DiagramLinkLabelPosition(along, new DiagramPoint(x, y)));
        var link = (DiagramLink)diagram.Find("ab")!;

        Assert.Throws<DiagramException>(() => diagram.Replace(link with { LabelPositions = positions }));
        Assert.Throws<DiagramException>(() => diagram.Connect(Link("ba", "b", "a") with { LabelPositions = positions }));

        Assert.Empty(new Diagram(Schema).LoadJson(diagram.ToJson()));
    }

    [Theory]
    [InlineData(Double.NaN, 20)]
    [InlineData(40, 3e12)]
    [InlineData(40, 0)]
    public void ALabelSizeTheJsonCannotKeepIsRefused(double width, double height)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        var sizes = ImmutableDictionary<string, DiagramSize>.Empty.Add("label", new DiagramSize(width, height));
        var node = (DiagramNode)diagram.Find("a")!;

        Assert.Throws<DiagramException>(() => diagram.Replace(node with { LabelSizes = sizes }));
        Assert.Throws<DiagramException>(() => diagram.Add(Node("b", 300, 0) with { LabelSizes = sizes }));

        Assert.Empty(new Diagram(Schema).LoadJson(diagram.ToJson()));
    }

    [Fact]
    public void BoxesOutsideTheLimitsMoveInside()
    {
        var diagram = new Diagram(JsonSchema);

        var issues = diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "groups": [
                { "id": "g", "type": "vpc", "kind": "tree", "x": 0, "y": 0, "width": 400, "height": 300 }
              ],
              "nodes": [
                { "id": "wide", "type": "server", "x": 1.7e308, "y": 0, "width": 1e308, "height": 50, "parent": "g" },
                { "id": "tall", "type": "server", "x": 0, "y": 1.7e308, "width": 100, "height": 1e308 },
                { "id": "far", "type": "server", "x": -5e12, "y": 2e12, "width": 100, "height": 50 }
              ],
              "links": [
                { "id": "l", "type": "arrow", "source": { "element": "wide" }, "target": { "element": "tall" } }
              ]
            }
            """);

        Assert.Equal([(DiagramIssueKind.InvalidSize, "wide"), (DiagramIssueKind.InvalidSize, "tall"), (DiagramIssueKind.InvalidSize, "far")], issues.Select(static x => (x.Kind, x.ElementIds[0])));
        Assert.Equal(new DiagramRect(1e12 - 120, 0, 120, 60), ((DiagramBox)diagram.Find("wide")!).Bounds);
        Assert.Equal(new DiagramRect(0, 1e12 - 60, 120, 60), ((DiagramBox)diagram.Find("tall")!).Bounds);
        Assert.Equal(new DiagramRect(-1e12, 1e12 - 50, 100, 50), ((DiagramBox)diagram.Find("far")!).Bounds);
        Assert.NotNull(diagram.ToJson());
    }

    [Fact]
    public void ABoxMovedInsideCanBeWrittenAgain()
    {
        var diagram = new Diagram(JsonSchema);
        diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [
                { "id": "thin", "type": "server", "x": 5e12, "y": 5e12, "width": 0.1, "height": 0.1 }
              ]
            }
            """);

        diagram.Replace((DiagramNode)diagram.Find("thin")! with { Label = "thin" });

        Assert.Equal("thin", ((DiagramNode)diagram.Find("thin")!).Label);
    }

    [Fact]
    public void LoadRejectsWhatIsNotADiagram()
    {
        var diagram = new Diagram(JsonSchema);
        diagram.Add(Node("a", 0, 0));
        var before = diagram.Snapshot;

        Assert.Throws<DiagramException>(() => diagram.LoadJson("not json"));
        Assert.Throws<DiagramException>(() => diagram.LoadJson("null"));
        Assert.Throws<DiagramException>(() => diagram.LoadJson("""{ "format": "other", "version": 1 }"""));
        Assert.Throws<DiagramException>(() => diagram.LoadJson("""{ "format": "mussel-diagram", "version": 2 }"""));
        Assert.Throws<DiagramException>(() => diagram.LoadJson("""{ "format": "mussel-diagram" }"""));
        Assert.Same(before, diagram.Snapshot);
    }

    [Fact]
    public void RoutesAreKeptOnlyWhenTheEndsStillMatch()
    {
        var diagram = new Diagram(JsonSchema);

        diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [
                { "id": "a", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 },
                { "id": "b", "type": "server", "x": 300, "y": 0, "width": 100, "height": 50 },
                { "id": "c", "type": "server", "x": 600, "y": 0, "width": 100, "height": 50 },
                { "id": "d", "type": "server", "x": 900, "y": 0, "width": 100, "height": 50 }
              ],
              "links": [
                { "id": "keep", "type": "arrow", "source": { "element": "a" }, "target": { "element": "b" }, "route": [[100, 25], [200, 100], [300, 25]] },
                { "id": "fix", "type": "arrow", "source": { "element": "b" }, "target": { "element": "c" }, "route": [[0, 0], [600, 25]] },
                { "id": "none", "type": "arrow", "source": { "element": "c" }, "target": { "element": "d" } }
              ]
            }
            """);

        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(200, 100), new DiagramPoint(300, 25)], Route("keep"));
        Assert.Equal([new DiagramPoint(400, 25), new DiagramPoint(600, 25)], Route("fix"));
        Assert.Equal([new DiagramPoint(700, 25), new DiagramPoint(900, 25)], Route("none"));
        Assert.All(diagram.Snapshot.Links, static x => Assert.Equal(DiagramRouteState.Routed, x.RouteState));

        ImmutableArray<DiagramPoint> Route(string id) => ((DiagramLink)diagram.Find(id)!).Route;
    }

    [Fact]
    public void ARouteWithPointsOutsideTheRangeIsRoutedAgainWhenRead()
    {
        var diagram = new Diagram(JsonSchema);

        diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [
                { "id": "a", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 },
                { "id": "b", "type": "server", "x": 300, "y": 0, "width": 100, "height": 50 }
              ],
              "links": [
                { "id": "far", "type": "arrow", "source": { "element": "a" }, "target": { "element": "b" }, "route": [[100, 25], [1e308, 25], [300, 25]] }
              ]
            }
            """);

        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(300, 25)], ((DiagramLink)diagram.Find("far")!).Route);
        Assert.DoesNotContain("Infinity", diagram.GetLinkGeometry("far")!.Path, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadClearsTheHistoryAndTheModifiedFlag()
    {
        var diagram = new Diagram(Schema);
        Assert.False(diagram.IsModified);
        diagram.Add(Node("a", 0, 0));
        Assert.True(diagram.IsModified);
        var json = diagram.ToJson();
        DiagramChangedEventArgs? change = null;
        diagram.Changed += (_, e) => change = e;

        diagram.LoadJson(json);

        Assert.True(change!.IsReset);
        Assert.Equal(DiagramChangeOrigin.Load, change.Origin);
        Assert.Empty(change.Added);
        Assert.Equal(2, diagram.Snapshot.Version);
        Assert.False(diagram.CanUndo);
        Assert.False(diagram.IsModified);

        diagram.Move(["a"], new DiagramPoint(10, 0));
        Assert.True(diagram.IsModified);
        diagram.Move(["a"], new DiagramPoint(-10, 0));
        Assert.False(diagram.IsModified);
        diagram.Undo();
        Assert.True(diagram.IsModified);
        diagram.Undo();
        Assert.False(diagram.IsModified);
        diagram.Add(Node("b", 0, 0), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
        Assert.True(diagram.IsModified);
        diagram.MarkSaved();
        Assert.False(diagram.IsModified);
    }

    [Fact]
    public void StreamsWorkWithAndWithoutADiagram()
    {
        var source = CreateDiagram();
        using var stream = new MemoryStream();

        DiagramJson.Write(stream, source.Snapshot, JsonSchema);
        stream.Position = 0;
        var result = DiagramJson.Read(stream, JsonSchema);
        Assert.Empty(result.Issues);
        Assert.True(SnapshotContent.Same(source.Snapshot, result.Snapshot));

        stream.SetLength(0);
        source.Save(stream);
        stream.Position = 0;
        var target = new Diagram(JsonSchema);
        Assert.Empty(target.Load(stream));
        Assert.True(SnapshotContent.Same(source.Snapshot, target.Snapshot));
    }

    [Fact]
    public async Task ReadingAsynchronouslyDecidesWhenItIsCalled()
    {
        var router = new LateRouter();
        var stream = new LateStream(JsonWithoutRoutes());
        await using (stream.ConfigureAwait(true))
        {
            var result = await InContext(_ => DiagramJson.ReadAsync(stream, JsonSchema with { Router = router }, TestContext.Current.CancellationToken));

            Assert.NotEmpty(result.Snapshot.Links);
            Assert.All(result.Snapshot.Links, static x => Assert.Equal(DiagramRouteState.Provisional, x.RouteState));
            Assert.Equal(0, router.Calls);
        }
    }

    [Fact]
    public async Task StreamsWorkAsynchronously()
    {
        var source = CreateDiagram();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var stream = new MemoryStream();

        await DiagramJson.WriteAsync(stream, source.Snapshot, JsonSchema, cancellationToken);
        stream.Position = 0;
        var result = await DiagramJson.ReadAsync(stream, JsonSchema, cancellationToken);
        Assert.True(SnapshotContent.Same(source.Snapshot, result.Snapshot));

        stream.SetLength(0);
        await source.SaveAsync(stream, cancellationToken);
        stream.Position = 0;
        var target = new Diagram(JsonSchema);
        Assert.Empty(await target.LoadAsync(stream, cancellationToken: cancellationToken));
        Assert.True(SnapshotContent.Same(source.Snapshot, target.Snapshot));
    }

    [Fact]
    public async Task LoadingFromAStreamThatAnswersLaterWritesOnTheContextOfTheCaller()
    {
        var json = Encoding.UTF8.GetBytes(CreateDiagram().ToJson());
        var target = new Diagram(JsonSchema);
        var contexts = new List<SynchronizationContext?>();
        target.Changed += (_, _) => contexts.Add(SynchronizationContext.Current);

        var (context, load) = InContext(context =>
        {
            var started = LoadLateAsync(target, json);
            context.RunUntil(started);
            return (context, started);
        });

        Assert.Empty(await load.ConfigureAwait(true));
        Assert.Same(context, Assert.Single(contexts));
    }

    [Fact]
    public void ReadingWithoutADiagramWaitsForTheRouterOfTheApp()
    {
        using var stream = new MemoryStream(JsonWithoutRoutes());
        var result = DiagramJson.Read(stream, JsonSchema with { Router = new LateRouter() });

        Assert.NotEmpty(result.Snapshot.Links);
        Assert.All(result.Snapshot.Links, static x => Assert.Equal((DiagramRouteState.Routed, 3), (x.RouteState, x.Route.Length)));
    }

    [Fact]
    public void ReadingWhereRoutesCanComeLaterLeavesTheRouterOfTheAppToTheDiagram()
    {
        var router = new LateRouter();
        var json = JsonWithoutRoutes();

        var result = InContext(_ =>
        {
            using var stream = new MemoryStream(json);
            return DiagramJson.Read(stream, JsonSchema with { Router = router });
        });

        Assert.NotEmpty(result.Snapshot.Links);
        Assert.All(result.Snapshot.Links, static x => Assert.Equal(DiagramRouteState.Provisional, x.RouteState));
        Assert.Equal(0, router.Calls);
    }

    [Fact]
    public void ReadingWhereRoutesCanComeLaterRoutesWithinTheBudgetOfLoading()
    {
        using var stream = new MemoryStream(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [
                { "id": "a", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 },
                { "id": "b", "type": "server", "x": 400, "y": 0, "width": 100, "height": 50 },
                { "id": "x", "type": "server", "x": 200, "y": -50, "width": 50, "height": 150 }
              ],
              "links": [
                { "id": "ab", "type": "arrow", "source": { "element": "a" }, "target": { "element": "b" } }
              ]
            }
            """u8.ToArray());

        var result = DiagramJson.Read(stream, JsonSchema, defer: true, TimeSpan.Zero);
        stream.Position = 0;
        var routed = DiagramJson.Read(stream, JsonSchema, defer: true, TimeSpan.FromMinutes(1));

        Assert.Equal(DiagramRouteState.Provisional, Assert.Single(result.Snapshot.Links).RouteState);
        Assert.Equal(DiagramRouteState.Routed, Assert.Single(routed.Snapshot.Links).RouteState);
    }

    [Theory]
    [InlineData("2000000000000", true)]
    [InlineData("2000001000000", false)]
    public void ASavedRouteIsKeptUpToTheEdgeOfTheRouteRange(string x, bool kept)
    {
        var diagram = new Diagram(JsonSchema);

        diagram.LoadJson(
            $$"""
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [
                { "id": "a", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 },
                { "id": "b", "type": "server", "x": 300, "y": 0, "width": 100, "height": 50 }
              ],
              "links": [
                { "id": "far", "type": "arrow", "source": { "element": "a" }, "target": { "element": "b" }, "route": [[100, 25], [{{x}}, 25], [300, 25]] }
              ]
            }
            """);

        Assert.Equal(kept, ((DiagramLink)diagram.Find("far")!).Route.Length == 3);
    }

    private static async Task<ImmutableArray<DiagramIssue>> LoadLateAsync(Diagram target, byte[] json)
    {
        var stream = new LateStream(json);
        await using (stream.ConfigureAwait(true))
        {
            return await target.LoadAsync(stream, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
        }
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(JsonSchema);
        diagram.Add(Group("vpc", 0, 0, 600, 400) with
        {
            Label = "VPC",
            Texts = ImmutableDictionary<string, string>.Empty.Add("note", "n").Add("cidr", "10.0.0.0/16"),
            Icon = "aws:vpc",
            Permissions = DiagramPermissions.Select | DiagramPermissions.Move
        });
        diagram.Add(Node("web", 40, 80, "vpc", type: "typed") with { Data = new ServerData("web", "cfg"), Locked = true });
        diagram.Add(Node("db", 300, 80, "vpc", type: "service"));
        diagram.Add(new DiagramGroup { Id = "asg", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["web"] });
        diagram.Connect(Link("l1", "web", "db", targetPort: "in") with { Label = "HTTPS", Texts = ImmutableDictionary<string, string>.Empty.Add("port", "443"), LabelPositions = ImmutableDictionary<string, DiagramLinkLabelPosition>.Empty.Add("label", new(0.25, new(4, -12))) });
        diagram.Add(new DiagramSharedItem { Id = "cfg", Type = "config", Label = "Config", Data = new ServerData("cfg") });
        return diagram;
    }

    private sealed class LateRouter : IDiagramRouter
    {
        public int Calls { get; private set; }

        public async Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            var start = request.Source.Position;
            var end = request.Target.Position;
            return new DiagramRouteResult { Points = [start, new DiagramPoint(end.X, start.Y), end] };
        }
    }

    private static TResult InContext<TResult>(Func<QueueContext, TResult> run)
    {
        var previous = SynchronizationContext.Current;
        var context = new QueueContext();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            return run(context);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static byte[] JsonWithoutRoutes()
    {
        var node = JsonNode.Parse(CreateDiagram().ToJson())!;
        foreach (var link in node["links"]!.AsArray())
        {
            link!.AsObject().Remove("route");
        }

        return Encoding.UTF8.GetBytes(node.ToJsonString());
    }

    private sealed class LateStream(byte[] data) : Stream
    {
        private readonly MemoryStream inner = new(data);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            return inner.Read(buffer.Span);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
