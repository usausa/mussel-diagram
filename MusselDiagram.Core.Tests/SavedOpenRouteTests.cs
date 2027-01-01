namespace MusselDiagram;

using System.Text;
using System.Text.Json.Nodes;

using MusselDiagram.Internal;

using static MusselDiagram.QueueContext;
using static MusselDiagram.TestDiagrams;

public sealed class SavedOpenRouteTests
{
    private static readonly DiagramSchema Folding = Schema with
    {
        GridSize = 10,
        GroupTypes = [new DiagramGroupType { Name = "vpc", Collapsible = true }],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Form = DiagramLineForm.Straight, Tree = true }, new DiagramLinkType { Name = "slow", Form = DiagramLineForm.Straight, Router = new WaitingRouter() }]
    };

    [Fact]
    public void TheRouteToComeBackToIsSaved()
    {
        var diagram = Crossing();
        var open = diagram.ToJson();
        Fold(diagram, true);

        var json = diagram.ToJson();

        Assert.Contains("\"openRoute\":[[100,25],[350,25],[350,225],[600,225]],\"openBeside\":[\"line\"]", json, StringComparison.Ordinal);
        Assert.DoesNotContain("openUnseen", json, StringComparison.Ordinal);
        var loaded = Load(json);
        Assert.Equal(Text(LinkOf(diagram, "ab").Route), Text(LinkOf(loaded, "ab").Route));
        Assert.Equal(json, loaded.ToJson());
        Fold(loaded, false);
        Assert.Equal(open, loaded.ToJson());
    }

    [Fact]
    public void OnlyALineThatIsNewOnTheLoadedRouteMovesIt()
    {
        var diagram = Crossing();
        var route = Text(LinkOf(diagram, "ab").Route);
        Fold(diagram, true);
        var loaded = Load(diagram.ToJson());
        Fold(loaded, false);
        Assert.Equal(route, Text(LinkOf(loaded, "ab").Route));

        loaded = Load(diagram.ToJson());
        loaded.Add(Node("left", 304, -300));
        loaded.Add(Node("right", 304, 300));
        loaded.Connect(Link("new", "left", "right", type: "line"));
        Fold(loaded, false);

        Assert.NotEqual(route, Text(LinkOf(loaded, "ab").Route));
    }

    [Theory]
    [InlineData(DiagramRouteState.Provisional)]
    [InlineData(DiagramRouteState.Failed)]
    public void TheRouteToComeBackToIsWrittenWhenTheLineHasNoRouteToWrite(DiagramRouteState state)
    {
        var diagram = Branch("h", "arrow", (0, -100), (600, 100));
        var route = LinkOf(diagram, "h").Route;
        Fold(diagram, "root", true);
        Assert.Equal(route, LinkOf(diagram, "h").OpenRoute!.Route);
        SetRoute(diagram, "h", route, state);

        var json = diagram.ToJson();

        Assert.Contains("\"openRoute\":[[100,-75],[350,-75],[350,125],[600,125]]", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"route\":[[100,-75]", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("moved")]
    [InlineData("added")]
    [InlineData("joined")]
    public void ARouteThatFitsNoLongerIsNotSaved(string change)
    {
        var diagram = Crossing();
        Fold(diagram, true);
        switch (change)
        {
            case "moved":
                diagram.Move(["near"], new DiagramPoint(0, -10));
                break;
            case "added":
                diagram.Add(Node("other", 420, 230));
                break;
            default:
                diagram.Connect(Link("ba", "b", "a"));
                break;
        }

        var json = diagram.ToJson();

        Assert.DoesNotContain("openRoute", json, StringComparison.Ordinal);
        Assert.Contains("\"openBeside\":[\"line\"]", json, StringComparison.Ordinal);
        var loaded = Load(json);
        Assert.Equal(json, loaded.ToJson());
        Assert.Equal("line", Assert.Single(LinkOf(loaded, "ab").OpenRoute!.Beside));
        Fold(loaded, false);
        Fold(diagram, false);
        Assert.Equal(Text(LinkOf(diagram, "ab").Route), Text(LinkOf(loaded, "ab").Route));
        Assert.Null(LinkOf(loaded, "ab").OpenRoute);
    }

    [Fact]
    public void TheRouteOfALineLeftAloneByItsParallelLineIsNotSaved()
    {
        var diagram = Crossing();
        diagram.Connect(Link("ba", "b", "a"));
        Fold(diagram, true);
        Assert.Contains("\"openRoute\":", diagram.ToJson(), StringComparison.Ordinal);
        diagram.Delete(["ba"]);

        var json = diagram.ToJson();

        Assert.DoesNotContain("openRoute", json, StringComparison.Ordinal);
        var loaded = Load(json);
        Fold(loaded, false);
        Fold(diagram, false);
        Assert.Equal(Text(LinkOf(diagram, "ab").Route), Text(LinkOf(loaded, "ab").Route));
    }

    [Fact]
    public void RoutesOfParallelLinesAreSavedOnlyTogether()
    {
        var diagram = Crossing();
        diagram.Connect(Link("ba", "b", "a"));
        Fold(diagram, true);

        var loaded = Load(Changed(diagram.ToJson(), "ba", static x => x["openRoute"] = new JsonArray(new JsonArray(0, 0))));

        Assert.NotEmpty(LinkOf(loaded, "ab").OpenRoute!.Route);
        Assert.DoesNotContain("openRoute", loaded.ToJson(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a", false)]
    [InlineData("a", true)]
    [InlineData("g", false)]
    [InlineData("g", true)]
    public void WhatIsClosedDecidesTheRouteOfALineBesideAHiddenNode(string source, bool isSaved)
    {
        string[] boxes = ["g", "other"];
        var route = Text(LinkOf(BesideNear(source), "ab").Route);
        var shown = boxes.ToDictionary(static x => x, x =>
        {
            var diagram = BesideNear(source);
            Fold(diagram, x, true);
            return Text(LinkOf(diagram, "ab").Route);
        });
        Assert.NotEqual(route, shown["other"]);

        foreach (var (first, opened) in boxes.SelectMany(_ => boxes, static (x, y) => (x, y)))
        {
            var (second, closed) = (Other(first), Other(opened));
            var diagram = BesideNear(source);
            Fold(diagram, first, true);
            diagram = Reload(diagram, isSaved);
            Fold(diagram, second, true);
            diagram = Reload(diagram, isSaved);

            Fold(diagram, opened, false);
            Assert.Equal(shown[closed], Text(LinkOf(diagram, "ab").Route));
            Assert.Equal(route, Text(LinkOf(diagram, "ab").OpenRoute!.Route));

            diagram = Reload(diagram, isSaved);
            Fold(diagram, closed, false);
            Assert.Equal(route, Text(LinkOf(diagram, "ab").Route));
            Assert.Null(LinkOf(diagram, "ab").OpenRoute);
        }

        static string Other(string box) => box == "g" ? "other" : "g";
    }

    [Fact]
    public void ALineOfTwoGroupsClosedTogetherWaitsForTheNodesBesideIt()
    {
        var diagram = BesideNear("a");
        diagram.Add(Group("outer", -100, -500, 900, 900));
        diagram.SetParent(["g", "b", "near", "other"], "outer");
        var route = Text(LinkOf(diagram, "ab").Route);
        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            editor.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
            editor.Replace((DiagramGroup)diagram.Find("outer")! with { Collapsed = true });
        });

        Fold(diagram, "outer", false);
        Fold(diagram, "other", true);

        Fold(diagram, "g", false);

        Assert.NotEqual(route, Text(LinkOf(diagram, "ab").Route));
        Fold(diagram, "other", false);
        Assert.Equal(route, Text(LinkOf(diagram, "ab").Route));
    }

    [Theory]
    [InlineData("root", "other", "root")]
    [InlineData("root", "other", "other")]
    [InlineData("other", "root", "root")]
    [InlineData("other", "root", "other")]
    public void SavingChangesNoRouteOfALineOfABranchBesideAHiddenNode(string first, string second, string opened)
    {
        var diagram = Branch("h", "arrow", (0, -100), (600, 100));
        diagram.Add(Node("near", 130, -100));
        diagram.Add(Node("other", 420, -400));
        diagram.Connect(Link("othernear", "other", "near", type: "branch"));
        var route = Text(LinkOf(diagram, "h").Route);
        var loaded = Load(diagram.ToJson());

        foreach (var (box, folded) in new[] { (first, true), (second, true), (opened, false) })
        {
            Fold(diagram, box, folded);
            Fold(loaded, box, folded);
            loaded = Load(loaded.ToJson());
            Assert.Equal(Text(LinkOf(diagram, "h").Route), Text(LinkOf(loaded, "h").Route));
            Assert.Equal(route, Text(LinkOf(loaded, "h").OpenRoute!.Route));
        }

        foreach (var open in new[] { diagram, loaded })
        {
            Fold(open, opened == first ? second : first, false);
            Assert.Equal(route, Text(LinkOf(open, "h").Route));
            Assert.Null(LinkOf(open, "h").OpenRoute);
        }
    }

    [Theory]
    [InlineData("other")]
    [InlineData("g")]
    public void ALineDrawnThroughAHiddenNodeGoesAroundItWhenItShows(string first)
    {
        var diagram = Through();
        Assert.Equal("100,25 600,25", Text(LinkOf(diagram, "ab").Route));
        Fold(diagram, true);

        var json = diagram.ToJson();

        Assert.Contains("\"openRoute\":[[100,25],[600,25]],\"openUnseen\":[\"near\"]", json, StringComparison.Ordinal);
        var loaded = Load(json);
        Assert.Equal(json, loaded.ToJson());
        foreach (var box in first == "g" ? new[] { "g", "other" } : ["other", "g"])
        {
            Fold(diagram, box, false);
            Fold(loaded, box, false);
            loaded = Load(loaded.ToJson());
            Assert.Equal(Text(LinkOf(diagram, "ab").Route), Text(LinkOf(loaded, "ab").Route));
            Assert.Equal(LinkOf(diagram, "ab").OpenRoute is null, LinkOf(loaded, "ab").OpenRoute is null);
        }

        Assert.False(OrthogonalRouter.Crosses(LinkOf(loaded, "ab").Route, ((DiagramNode)loaded.Find("near")!).Bounds));
    }

    [Fact]
    public void ALineDrawnThroughAHiddenNodeStillWaitsForAnother()
    {
        var diagram = Through();
        diagram.Add(Node("far", 450, 30));
        diagram.Add(Node("third", 450, 500));
        diagram.Connect(Link("thirdfar", "third", "far", type: "branch"));
        var route = Text(LinkOf(diagram, "ab").Route);
        Fold(diagram, true);
        Fold(diagram, "third", true);
        var loaded = Load(diagram.ToJson());

        Fold(diagram, false);
        Fold(loaded, false);

        Assert.Equal(route, Text(LinkOf(loaded, "ab").OpenRoute!.Route));
        Assert.Equal(Text(LinkOf(diagram, "ab").Route), Text(LinkOf(loaded, "ab").Route));
        Fold(loaded, "third", false);
        Assert.Equal(route, Text(LinkOf(loaded, "ab").Route));
    }

    [Fact]
    public void ALineDrawnThroughAHiddenNodeStillComesBackBesideANodeItWasCloseTo()
    {
        var diagram = Through();
        diagram.Add(Node("close", 495, 30));
        SetRoute(diagram, "ab", Points("100,25 450,25 450,-60 470,-60 470,25 600,25"));
        Fold(diagram, true);
        var loaded = Load(diagram.ToJson());

        Fold(diagram, false);
        Fold(loaded, false);

        Assert.Equal("100,25 450,25 450,-60 470,-60 470,25 600,25", Text(LinkOf(diagram, "ab").Route));
        Assert.Equal(Text(LinkOf(diagram, "ab").Route), Text(LinkOf(loaded, "ab").Route));
    }

    [Fact]
    public void ParallelLinesComeBackTogetherBesideAHiddenNodeThatOnlyOneIsNear()
    {
        var diagram = Through(50);
        diagram.Connect(Link("ba", "b", "a"));
        var routes = (Text(LinkOf(diagram, "ab").Route), Text(LinkOf(diagram, "ba").Route));
        Fold(diagram, true);
        var json = diagram.ToJson();
        Assert.Equal(json.IndexOf("openUnseen", StringComparison.Ordinal), json.LastIndexOf("openUnseen", StringComparison.Ordinal));
        Assert.Contains("openUnseen", json, StringComparison.Ordinal);
        var loaded = Load(json);

        Fold(diagram, false);
        Fold(loaded, false);

        Assert.Equal(routes, (Text(LinkOf(diagram, "ab").Route), Text(LinkOf(diagram, "ba").Route)));
        Assert.Equal(routes, (Text(LinkOf(loaded, "ab").Route), Text(LinkOf(loaded, "ba").Route)));
        Assert.Equal((null, null), (LinkOf(loaded, "ab").OpenRoute, LinkOf(loaded, "ba").OpenRoute));
    }

    [Fact]
    public void ARouteThatFitsNoLongerHasNoHiddenNodesSaved()
    {
        var diagram = Through();
        Fold(diagram, true);
        diagram.Move(["near"], new DiagramPoint(0, 5));

        Assert.DoesNotContain("openUnseen", diagram.ToJson(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[null,\"nothing\",\"g\",\"ab\"]")]
    public void UnreadableHiddenNodesAreLeftOut(string nodes)
    {
        var diagram = Crossing();
        var route = Text(LinkOf(diagram, "ab").Route);
        Fold(diagram, true);
        var json = diagram.ToJson();

        var loaded = Load(json.Replace("\"openBeside\":", $"\"openUnseen\":{nodes},\"openBeside\":", StringComparison.Ordinal));

        Assert.Equal(json, loaded.ToJson());
        Fold(loaded, false);
        Assert.Equal(route, Text(LinkOf(loaded, "ab").Route));
    }

    [Fact]
    public void ALineThatIsGoneIsNotSaved()
    {
        var diagram = Crossing();
        Fold(diagram, true);
        diagram.Delete(["line"]);

        var json = diagram.ToJson();

        Assert.Contains("openRoute", json, StringComparison.Ordinal);
        Assert.DoesNotContain("openBeside", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"openRoute\":[[100,25],[350,25],[350,225,1],[600,225]]", "line", 0)]
    [InlineData("\"openRoute\":[[100,25],[3e12,25],[3e12,225],[600,225]]", "line", 0)]
    [InlineData("\"openRoute\":[[100,25],[1e999,25],[600,225]]", "line", 0)]
    [InlineData("\"openRoute\":[[100,25],null,[600,225]]", "line", 0)]
    [InlineData("\"openRoute\":[[100,25]]", "line", 0)]
    [InlineData("\"openRoute\":null", "line", 0)]
    [InlineData("\"openRoute\":[[0,0],[1,1]]", "line", 2)]
    [InlineData("\"openRoute\":[]", "line", 3)]
    [InlineData("\"openRoute\":[[100,25]],\"openBeside\":[null,\"nothing\",\"b\"]", "", 0)]
    public void AnUnreadableRouteToComeBackToIsLeftOut(string saved, string beside, int points)
    {
        var diagram = Crossing();
        Fold(diagram, true);
        var json = Written(diagram.ToJson(), beside.Length == 0 ? $"{saved},\"x\":0" : $"{saved},\"openBeside\":[\"{beside}\"]");

        var loaded = Load(json);

        Assert.Equal(Text(LinkOf(diagram, "ab").Route), Text(LinkOf(loaded, "ab").Route));
        Assert.Equal(beside, String.Join(',', LinkOf(loaded, "ab").OpenRoute?.Beside ?? []));
        Assert.Equal(points, LinkOf(loaded, "ab").OpenRoute?.Route.Length ?? 0);
        Fold(loaded, false);
        Assert.Equal(DiagramRouteState.Routed, LinkOf(loaded, "ab").RouteState);
        Assert.Equal((new DiagramPoint(100, 25), new DiagramPoint(600, 225)), (LinkOf(loaded, "ab").Route[0], LinkOf(loaded, "ab").Route[^1]));
        Assert.DoesNotContain("\"open", loaded.ToJson(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[3e12,25],[3e12,225]")]
    [InlineData("null")]
    public void ARouteToComeBackToWithoutAUsableRouteIsLeftOut(string points)
    {
        var diagram = Crossing();
        Fold(diagram, true);
        var json = Written(diagram.ToJson(), "\"openRoute\":[]");
        json = json.Replace(json[json.IndexOf("\"route\":[[50,", StringComparison.Ordinal)..json.IndexOf(",\"openRoute", StringComparison.Ordinal)], $"\"route\":[{points}]", StringComparison.Ordinal);

        var loaded = Load(json);

        Assert.Null(LinkOf(loaded, "ab").OpenRoute);
        Fold(loaded, false);
        Assert.Equal(DiagramRouteState.Routed, LinkOf(loaded, "ab").RouteState);
    }

    [Fact]
    public void AnOpenDiagramHasNoRouteToComeBackTo()
    {
        var diagram = Crossing();
        var json = diagram.ToJson();

        var loaded = Load(json.Replace("\"route\":[[100,25]", "\"openRoute\":[[100,25],[200,25],[200,225],[600,225]],\"openBeside\":[\"line\"],\"route\":[[100,25]", StringComparison.Ordinal));

        Assert.All(loaded.Snapshot.Links, static x => Assert.Null(x.OpenRoute));
        Assert.Equal(json, loaded.ToJson());
    }

    [Fact]
    public void AHandmadeRouteHasNoneToComeBackTo()
    {
        var diagram = Crossing();
        diagram.Replace(LinkOf(diagram, "ab") with { Route = Points("100,25 200,25 200,225 600,225"), RouteState = DiagramRouteState.Manual });
        Fold(diagram, true);
        var json = diagram.ToJson();
        Assert.DoesNotContain("\"open", json, StringComparison.Ordinal);

        var loaded = Load(json.Replace("\"manual\":true", "\"manual\":true,\"openRoute\":[[100,25],[350,25],[350,225],[600,225]]", StringComparison.Ordinal));

        Assert.Null(LinkOf(loaded, "ab").OpenRoute);
        Assert.Equal(json, loaded.ToJson());
        Fold(loaded, false);
        Assert.Equal("100,25 200,25 200,225 600,225", Text(LinkOf(loaded, "ab").Route));
    }

    [Fact]
    public async Task ACopyHasNoRouteToComeBackTo()
    {
        var diagram = Crossing();
        Fold(diagram, true);
        Assert.NotNull(LinkOf(diagram, "ab").OpenRoute);

        var content = Clipboard.CopyAll(diagram.Snapshot, diagram.Index)!;
        var items = DiagramJson.PaletteItemsToJson([new DiagramPaletteItem { Id = "item", Name = "Item", Elements = [.. diagram.Snapshot.Groups, .. diagram.Snapshot.Nodes, .. diagram.Snapshot.Links] }], diagram.Schema);

        Assert.DoesNotContain("openRoute", ClipboardFormat.ToHtml(content, "1"), StringComparison.Ordinal);
        Assert.DoesNotContain("openRoute", items, StringComparison.Ordinal);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(diagram.ToJson()));
        var read = (await ClipboardFormat.ReadAsync(stream, diagram.Index).ConfigureAwait(true))!;
        var other = new Diagram(Folding);
        var (result, _) = Clipboard.Paste(other.Snapshot, other.Index, read, default);
        Assert.All(result!.Elements.OfType<DiagramLink>(), static x => Assert.Null(x.OpenRoute));
    }

    [Fact]
    public void AHiddenLineWithoutARouteToComeBackToAvoidsALineDrawnThere()
    {
        var diagram = Branch("h", "arrow", (0, -100), (600, 100));
        diagram.Add(Node("other", -800, 800));
        diagram.Add(Node("under", -800, 1000));
        diagram.Connect(Link("otherunder", "other", "under", type: "branch"));
        Assert.Equal("100,-75 350,-75 350,125 600,125", Text(LinkOf(diagram, "h").Route));
        Fold(diagram, "root", true);
        Fold(diagram, "other", true);
        diagram.Add(Node("up", 300, -400));
        diagram.Add(Node("down", 300, 400));
        diagram.Connect(Link("line", "up", "down", type: "line"));

        var loaded = Load(WithoutOpenRoutes(diagram.ToJson()));
        Fold(loaded, "root", false);

        Assert.DoesNotContain("350,", Text(LinkOf(loaded, "h").Route), StringComparison.Ordinal);
        Assert.Null(LinkOf(loaded, "h").OpenRoute);
        Assert.Equal("350,-350 350,400", Text(LinkOf(loaded, "line").Route));
    }

    [Fact]
    public void AHiddenLineWithoutARouteToComeBackToGoesAroundANodePutThere()
    {
        var diagram = Branch("h", "arrow", (0, -100), (600, 100));
        Fold(diagram, "root", true);
        diagram.Add(Node("way", 300, 0));

        var loaded = Load(WithoutOpenRoutes(diagram.ToJson()));
        Fold(loaded, "root", false);

        Assert.False(OrthogonalRouter.Crosses(LinkOf(loaded, "h").Route, ((DiagramNode)loaded.Find("way")!).Bounds));
    }

    [Fact]
    public void AHiddenLineWithAProvisionalRouteIsDrawnWhenItShows()
    {
        var diagram = Branch("h", "arrow", (0, -100), (600, 100));
        Fold(diagram, "root", true);
        var loaded = Load(WithoutOpenRoutes(diagram.ToJson()));
        SetRoute(loaded, "h", LinkOf(loaded, "h").Route, DiagramRouteState.Provisional);

        Fold(loaded, "root", false);

        Assert.Equal(DiagramRouteState.Routed, LinkOf(loaded, "h").RouteState);
    }

    [Fact]
    public void AShownLineStaysOnALineItLayOnWhenItsNodeMovedAway()
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Node("c", 200, -50));
        diagram.Add(Node("d", 450, 50));
        diagram.Add(Node("other", 2000, 0));
        diagram.Add(Node("way", 325, -20));
        diagram.Connect(Link("otherway", "other", "way", type: "branch"));
        diagram.Connect(Link("s", "c", "d"));
        Fold(diagram, "other", true);
        Assert.Equal("300,-25 380,-25 380,75 450,75", Text(LinkOf(diagram, "s").Route));
        diagram.Add(Node("up", 330, -600));
        diagram.Add(Node("down", 330, 600));
        diagram.Connect(Link("line", "up", "down", type: "line"));
        diagram.Move(["other"], new DiagramPoint(0, 2000));
        Assert.NotNull(LinkOf(diagram, "s").OpenRoute);

        Fold(diagram, "other", false);

        Assert.Equal("300,-25 380,-25 380,75 450,75", Text(LinkOf(diagram, "s").Route));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("stale", true)]
    [InlineData("known", false)]
    [InlineData("failed", false)]
    [InlineData("grouped", false)]
    [InlineData("parallel", false)]
    [InlineData("hidden", false)]
    [InlineData("waiting", false)]
    public void AShownLineGivesWayToALineThatShowsOnIt(string state, bool moves)
    {
        var x = state is "parallel" or "grouped" ? 385 : 380;
        var diagram = Branch("h", "line", (x - 50, -600), (x - 50, 600));
        Fold(diagram, "root", true);
        diagram.Add(Node("c", 200, -50));
        diagram.Add(Node("d", 450, 50));
        diagram.Connect(Link("s", "c", "d"));
        switch (state)
        {
            case "stale":
                diagram.Add(Node("near", x + 5, 300));
                break;
            case "parallel":
                diagram.Connect(Link("t", "c", "d"));
                break;
            case "hidden":
                diagram.Add(Node("other", 2000, 0));
                diagram.Connect(Link("otherc", "other", "c", type: "branch"));
                diagram.Connect(Link("otherd", "other", "d", type: "branch"));
                Fold(diagram, "other", true);
                break;
            case "waiting":
                diagram.Add(Node("other", 2000, 0));
                diagram.Add(Node("way", 325, -20));
                diagram.Connect(Link("otherway", "other", "way", type: "branch"));
                Fold(diagram, "other", true);
                Assert.NotNull(LinkOf(diagram, "s").OpenRoute);
                break;
            case "grouped":
                SetRoute(diagram, "s", Points("300,-25 385,-25 385,75 450,75"));
                diagram.Add(Group("g", x - 70, -640, 140, 1300));
                diagram.SetParent(["a", "b"], "g");
                Fold(diagram, true);
                break;
            default:
                break;
        }

        var route = Text(LinkOf(diagram, "s").Route);
        Assert.Contains($" {x},", route, StringComparison.Ordinal);
        var loaded = state switch
        {
            "stale" => diagram,
            "known" => Load(Changed(WithoutOpenRoutes(diagram.ToJson()), "h", static x => x["openBeside"] = new JsonArray("s"))),
            "waiting" => Load(Changed(diagram.ToJson(), "h", static x => x.Remove("openRoute"))),
            _ => Load(WithoutOpenRoutes(diagram.ToJson()))
        };
        if (state == "failed")
        {
            SetRoute(loaded, "s", LinkOf(loaded, "s").Route, DiagramRouteState.Failed);
        }

        Fold(loaded, "root", false);

        Assert.Equal($"{x},-550 {x},600", Text(LinkOf(loaded, "h").Route));
        Assert.Equal(moves, Text(LinkOf(loaded, "s").Route) != route);
    }

    [Fact]
    public void AShownLineGivesWayToALineThatComesBackFromABand()
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Group("g", 200, -640, 250, 110));
        diagram.Add(Node("a", 330, -600, "g"));
        diagram.Add(Node("b", 370, 600));
        diagram.Connect(Link("h", "a", "b"));
        var route = Text(LinkOf(diagram, "h").Route);
        Fold(diagram, true);
        Assert.NotEqual(route.Split(' ')[^1], Text(LinkOf(diagram, "h").Route).Split(' ')[^1]);
        diagram.Add(Node("c", 200, -50));
        diagram.Add(Node("d", 500, 50));
        diagram.Connect(Link("s", "c", "d"));
        SetRoute(diagram, "s", Points("300,-25 400,-25 400,75 500,75"));

        var loaded = Load(WithoutOpenRoutes(diagram.ToJson()));
        Fold(loaded, false);

        Assert.Equal("400,-550 400,600", route);
        Assert.Equal(route, Text(LinkOf(loaded, "h").Route));
        Assert.DoesNotContain(" 400,", Text(LinkOf(loaded, "s").Route), StringComparison.Ordinal);
    }

    [Fact]
    public void AShownLineGivesWayToALineThatShowsWhenTheNodeOverItIsDeleted()
    {
        var diagram = Branch("h", "line", (330, -600), (330, 600));
        Fold(diagram, "root", true);
        diagram.Add(Node("c", 200, -50));
        diagram.Add(Node("d", 450, 50));
        diagram.Connect(Link("s", "c", "d"));
        SetRoute(diagram, "s", Points("300,-25 380,-25 380,75 450,75"));

        var loaded = Load(WithoutOpenRoutes(diagram.ToJson()));
        loaded.Delete(["root"]);

        Assert.Equal("380,-550 380,600", Text(LinkOf(loaded, "h").Route));
        Assert.DoesNotContain(" 380,", Text(LinkOf(loaded, "s").Route), StringComparison.Ordinal);
    }

    [Fact]
    public void AShownLineGivesWayToALineTakenFromABandToAnotherNode()
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Group("g", 200, -640, 250, 110));
        diagram.Add(Node("a", 330, -600, "g"));
        diagram.Add(Node("b", 330, 600));
        diagram.Add(Node("e", 330, -900));
        diagram.Add(Node("c", 200, -50));
        diagram.Add(Node("d", 450, 50));
        diagram.Connect(Link("h", "a", "b", type: "line"));
        Fold(diagram, true);
        diagram.Connect(Link("s", "c", "d"));
        SetRoute(diagram, "s", Points("300,-25 380,-25 380,75 450,75"));

        diagram.Reconnect("h", DiagramLinkEndSide.Source, new DiagramLinkEnd("e"));

        Assert.Equal("380,-850 380,600", Text(LinkOf(diagram, "h").Route));
        Assert.DoesNotContain(" 380,", Text(LinkOf(diagram, "s").Route), StringComparison.Ordinal);
    }

    [Fact]
    public void ALineThatComesBackGivesWayToALineWhoseRouteNoLongerFits()
    {
        var diagram = new Diagram(Folding with { LinkTypes = [new DiagramLinkType { Name = "arrow", StubLength = 20, ObstacleMargin = 10 }, new DiagramLinkType { Name = "branch", Tree = true }] });
        diagram.Add(Node("root", 420, 680));
        diagram.Add(Node("child", 560, 360));
        diagram.Add(Node("left", 420, 480));
        diagram.Add(Node("right", 560, 480));
        diagram.Add(Node("p", 710, 480));
        diagram.Add(Node("q", 280, 360));
        diagram.Connect(Link("t", "root", "child", type: "branch"));
        diagram.Connect(Link("z", "p", "q"));
        Fold(diagram, "root", true);
        diagram.Add(Node("new", 400, 330));

        Fold(diagram, "root", false);

        Assert.Contains(" 550,505 550,385 ", Text(LinkOf(diagram, "z").Route), StringComparison.Ordinal);
        Assert.DoesNotContain(" 550,", Text(LinkOf(diagram, "t").Route), StringComparison.Ordinal);
    }

    [Fact]
    public void NoRouterIsAskedAgainForALineThatShowsOnAnother()
    {
        var router = new MiddleRouter();
        var schema = Folding with { LinkTypes = [.. Folding.LinkTypes, new DiagramLinkType { Name = "middle", Router = router }] };
        var diagram = Branch("h", "middle", (0, -100), (600, 100), schema);
        Fold(diagram, "root", true);
        diagram.Add(Node("c", 0, 140));
        diagram.Add(Node("d", 600, -140));
        diagram.Connect(Link("s", "c", "d", type: "middle"));
        var loaded = Load(WithoutOpenRoutes(diagram.ToJson()), schema);
        var count = router.Count;

        Fold(loaded, "root", false);

        Assert.Equal(count, router.Count);
        Assert.Equal("100,-75 350,-75 350,125 600,125", Text(LinkOf(loaded, "h").Route));
        Assert.Equal("100,165 350,165 350,-115 600,-115", Text(LinkOf(loaded, "s").Route));
    }

    [Fact]
    public void AShownLineStaysOnALineThatWaitsForItsRouter() => RunWith(static _ =>
    {
        var diagram = Branch("h", "slow", (335, -600), (335, 600));
        Fold(diagram, "root", true);
        diagram.Add(Node("c", 200, -50));
        diagram.Add(Node("d", 450, 50));
        diagram.Connect(Link("s", "c", "d"));
        SetRoute(diagram, "s", Points("300,-25 385,-25 385,75 450,75"));

        Fold(diagram, "root", false);

        Assert.Equal((DiagramRouteState.Provisional, "385,-550 385,600"), (LinkOf(diagram, "h").RouteState, Text(LinkOf(diagram, "h").Route)));
        Assert.Equal("300,-25 385,-25 385,75 450,75", Text(LinkOf(diagram, "s").Route));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AShownLineStaysOnALineThatSharesItsEnd(bool atTarget)
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Node("root", -400, -1000));
        diagram.Add(Node("a", 0, -100));
        diagram.Add(Node("b", 600, 100));
        diagram.Add(Node("c", 0, 20));
        diagram.Connect(Link("roota", "root", "a", type: "branch"));
        diagram.Connect(atTarget ? Link("h", "a", "b") : Link("h", "b", "a"));
        Fold(diagram, "root", true);
        diagram.Connect(atTarget ? Link("s", "c", "b") : Link("s", "b", "c"));
        SetRoute(diagram, "s", atTarget ? Points("100,45 353,45 353,125 600,125") : Points("600,125 353,125 353,45 100,45"));

        var loaded = Load(WithoutOpenRoutes(diagram.ToJson()));
        var before = LinkOf(loaded, "s");
        Fold(loaded, "root", false);

        Assert.Equal(atTarget ? "100,-75 350,-75 350,125 600,125" : "600,125 350,125 350,-75 100,-75", Text(LinkOf(loaded, "h").Route));
        Assert.Same(before, LinkOf(loaded, "s"));
    }

    private static string Written(string json, string open)
    {
        var start = json.IndexOf(",\"openRoute\"", StringComparison.Ordinal);
        var end = json.IndexOf("]}", start, StringComparison.Ordinal);
        return String.Concat(json.AsSpan(0, start + 1), open, json.AsSpan(end + 1));
    }

    private static Diagram Through(double y = 0)
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("b", 600, 0));
        diagram.Add(Node("other", 300, 500));
        diagram.Add(Node("near", 300, y));
        diagram.Connect(Link("othernear", "other", "near", type: "branch"));
        Fold(diagram, "other", true);
        diagram.Connect(Link("ab", "a", "b"));
        return diagram;
    }

    private static Diagram BesideNear(string source)
    {
        var diagram = Crossing();
        diagram.Delete(["line", "ab"]);
        diagram.Connect(Link("ab", source, "b"));
        diagram.Move(["near"], new DiagramPoint(source == "g" ? -270 : -290, -160));
        diagram.Add(Node("other", 420, -400));
        diagram.Connect(Link("othernear", "other", "near", type: "branch"));
        return diagram;
    }

    private static Diagram Reload(Diagram diagram, bool isSaved) => isSaved ? Load(diagram.ToJson()) : diagram;

    private static Diagram Crossing()
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("b", 600, 200));
        diagram.Add(Node("near", 420, 160));
        diagram.Add(Node("up", 300, -400));
        diagram.Add(Node("down", 300, 400));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("line", "up", "down", type: "line"));
        Assert.Equal("100,25 350,25 350,225 600,225", Text(LinkOf(diagram, "ab").Route));
        return diagram;
    }

    private static Diagram Branch(string id, string type, (double X, double Y) from, (double X, double Y) to, DiagramSchema? schema = null)
    {
        var diagram = new Diagram(schema ?? Folding);
        diagram.Add(Node("root", -400, -1000));
        diagram.Add(Node("a", from.X, from.Y));
        diagram.Add(Node("b", to.X, to.Y));
        diagram.Connect(Link("roota", "root", "a", type: "branch"));
        diagram.Connect(Link("rootb", "root", "b", type: "branch"));
        diagram.Connect(Link(id, "a", "b", type: type));
        return diagram;
    }

    private static string Changed(string json, string id, Action<JsonObject> change)
    {
        var document = JsonNode.Parse(json)!;
        change(document["links"]!.AsArray().Select(static x => x!.AsObject()).Single(x => (string?)x["id"] == id));
        return document.ToJsonString();
    }

    private static Diagram Load(string json, DiagramSchema? schema = null)
    {
        var diagram = new Diagram(schema ?? Folding);
        Assert.Empty(diagram.LoadJson(json));
        return diagram;
    }

    private static DiagramLink LinkOf(Diagram diagram, string id) => (DiagramLink)diagram.Find(id)!;

    private static void Fold(Diagram diagram, bool folded) => Fold(diagram, "g", folded);

    private static void Fold(Diagram diagram, string id, bool folded) => diagram.Replace((DiagramBox)diagram.Find(id)! with { Collapsed = folded });

    private sealed class MiddleRouter : IDiagramRouter
    {
        public int Count { get; private set; }

        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            Count++;
            var (start, end) = (request.Source.Position, request.Target.Position);
            return Task.FromResult(new DiagramRouteResult { Points = [start, start with { X = 350 }, end with { X = 350 }, end] });
        }
    }

    private sealed class WaitingRouter : IDiagramRouter
    {
        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken) =>
            new TaskCompletionSource<DiagramRouteResult>().Task.WaitAsync(cancellationToken);
    }
}
