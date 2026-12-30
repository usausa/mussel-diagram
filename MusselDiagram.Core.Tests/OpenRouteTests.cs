namespace MusselDiagram;

using static MusselDiagram.TestDiagrams;

public sealed class OpenRouteTests
{
    private static readonly DiagramSchema Folding = Schema with { GroupTypes = [.. Schema.GroupTypes.Select(static x => x with { Collapsible = x.Kind == DiagramGroupKind.Tree })] };

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void FoldingAndOpeningAGroupLeavesTheLinksOfItsElementsAsTheyWere(int first)
    {
        var count = 0;
        for (var seed = first; seed < first + 25; seed++)
        {
            var changes = new RandomChanges(seed, seed % 2 == 0, seed % 3 == 0, seed % 5 == 0);
            var diagram = changes.Diagram;
            for (var i = 0; i < 12; i++)
            {
                changes.Apply(4, null);
                foreach (var group in diagram.Snapshot.Groups.Where(x => diagram.Index.IsFolded(x with { Collapsed = true }) && !x.Collapsed && !diagram.Snapshot.TreesOf(diagram.Index).IsHidden(x.Id)).ToArray())
                {
                    var before = diagram.Snapshot;
                    diagram.Replace(group with { Collapsed = true });
                    var folded = diagram.Snapshot;
                    diagram.Replace((DiagramGroup)diagram.Find(group.Id)! with { Collapsed = false });
                    foreach (var link in before.Links.Where(static x => x.RouteState == DiagramRouteState.Routed))
                    {
                        var trees = folded.TreesOf(diagram.Index);
                        count += (trees.ShownEnds(link) != before.TreesOf(diagram.Index).ShownEnds(link)) || Touches(trees.ShownEnds(link), group.Id) ? 1 : 0;
                        Assert.True(Text(((DiagramLink)diagram.Find(link.Id)!).Route) == Text(link.Route), $"{seed} {i} {group.Id} {link.Id} {Text(link.Route)} | {Text(((DiagramLink)folded.Find(link.Id)!).Route)} | {Text(((DiagramLink)diagram.Find(link.Id)!).Route)}");
                    }
                }
            }
        }

        Assert.True(count > 40, $"{count}");
    }

    [Fact]
    public void ALineDrawnLaterStaysOutOfTheWayOfTheOpenedOne()
    {
        var diagram = Crossing();
        var routes = Routes(diagram);
        Assert.Equal(["100,25 350,25 350,225 600,225", "100,125 340,125 340,325 600,325"], routes);

        Fold(diagram, "g", true);
        Assert.NotEqual(routes[0], Routes(diagram)[0]);
        Fold(diagram, "g", false);

        Assert.Equal(routes, Routes(diagram));
    }

    [Fact]
    public void TheGroupsAroundCanFoldAndOpenInAnyOrder()
    {
        var diagram = Crossing();
        diagram.Add(Group("outer", -60, -100, 300, 200));
        diagram.SetParent(["g"], "outer");
        var routes = Routes(diagram);

        foreach (var (id, folded) in new[] { ("g", true), ("outer", true), ("g", false), ("outer", false), ("outer", true), ("g", true), ("outer", false), ("g", false) })
        {
            Fold(diagram, id, folded);
        }

        Assert.Equal(routes, Routes(diagram));
    }

    [Fact]
    public void UndoAndRedoGoThroughTheSameRoutes()
    {
        var diagram = Crossing();
        var steps = new List<string[]> { Routes(diagram) };
        foreach (var folded in new[] { true, false, true })
        {
            Fold(diagram, "g", folded);
            steps.Add(Routes(diagram));
        }

        for (var i = 2; i >= 0; i--)
        {
            diagram.Undo();
            Assert.Equal(steps[i], Routes(diagram));
        }

        for (var i = 1; i <= 3; i++)
        {
            diagram.Redo();
            Assert.Equal(steps[i], Routes(diagram));
        }

        Fold(diagram, "g", false);
        Assert.Equal(steps[0], Routes(diagram));
    }

    [Fact]
    public void AnElementMovedAndPutBackLeavesTheRoute()
    {
        var diagram = Crossing();
        diagram.Add(Node("near", 420, 50));
        var routes = Routes(diagram);

        Fold(diagram, "g", true);
        diagram.Move(["near", "b"], new DiagramPoint(0, 40));
        diagram.Move(["near", "b"], new DiagramPoint(0, -40));
        diagram.Replace(LinkOf(diagram) with { Label = "ab" });
        Fold(diagram, "g", false);

        Assert.Equal(routes[0], Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void ALineDrawnInThePlaceOfTheFoldedOneKeepsItsPlace()
    {
        var diagram = Crossing();
        var second = (DiagramLink)diagram.Find("cd")!;
        Fold(diagram, "g", true);
        diagram.Delete(["cd"]);
        diagram.Connect(second with { Route = [] });
        Assert.Equal("100,125 350,125 350,325 600,325", Routes(diagram)[1]);

        Fold(diagram, "g", false);

        Assert.Equal(["100,25 360,25 360,225 600,225", "100,125 350,125 350,325 600,325"], Routes(diagram));
    }

    [Theory]
    [InlineData("nothing", "100,25 360,25 360,225 600,225")]
    [InlineData("end", "100,25 350,25 350,245 600,245")]
    [InlineData("inside", "100,45 350,45 350,225 600,225")]
    [InlineData("added", "100,25 350,25 350,225 600,225")]
    [InlineData("removed", "100,25 350,25 350,225 600,225")]
    [InlineData("form", "100,41.67 600,208.33")]
    [InlineData("reconnected", "100,25 350,25 350,225 600,225")]
    public void AChangeAroundTheRouteDrawsItAnew(string change, string expected)
    {
        var diagram = Crossing(false);
        diagram.Add(Node("near", 420, 50));
        diagram.Connect(Link("cd", "c", "d"));
        diagram.Connect(Link("ab", "a", "b"));
        Assert.Equal("100,25 360,25 360,225 600,225", Text(LinkOf(diagram).Route));
        Fold(diagram, "g", true);
        diagram.Delete(["cd"]);
        switch (change)
        {
            case "end":
                diagram.Move(["b"], new DiagramPoint(0, 20));
                break;
            case "inside":
                diagram.Move(["a"], new DiagramPoint(0, 20));
                break;
            case "added":
                diagram.Add(Node("other", 420, 110));
                break;
            case "removed":
                diagram.Delete(["near"]);
                break;
            case "form":
                diagram.Replace(LinkOf(diagram) with { Look = new DiagramLinkLook { Form = DiagramLineForm.Straight } });
                break;
            case "reconnected":
                diagram.Reconnect("ab", DiagramLinkEndSide.Target, new DiagramLinkEnd("d"));
                diagram.Reconnect("ab", DiagramLinkEndSide.Target, new DiagramLinkEnd("b"));
                break;
        }

        Fold(diagram, "g", false);

        Assert.Equal(expected, Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void ALinkToTheFoldedGroupItselfGetsItsRouteBack()
    {
        var diagram = Crossing(false);
        diagram.Move(["c"], new DiagramPoint(20, 0));
        diagram.Connect(Link("cd", "c", "d"));
        diagram.Connect(Link("ab", "g", "b"));
        var route = Text(LinkOf(diagram).Route);
        Fold(diagram, "g", true);
        diagram.Delete(["cd"]);

        Fold(diagram, "g", false);

        Assert.Equal("120,15 370,15 370,225 600,225", route);
        Assert.Equal(route, Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void AMergeKeepsTheRouteToComeBackTo()
    {
        var diagram = Crossing(false);
        diagram.Connect(Link("cd", "c", "d"));
        diagram.Connect(Link("ab", "a", "b"));
        Fold(diagram, "g", true);

        diagram.Merge([LinkOf(diagram) with { Label = "ab", OpenRoute = null }]);
        diagram.Delete(["cd"]);
        Fold(diagram, "g", false);

        Assert.Equal("100,25 360,25 360,225 600,225", Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void APastedLinkDoesNotHaveTheRouteOfTheCopiedOne()
    {
        var diagram = Crossing();
        Fold(diagram, "g", true);

        var (result, _) = Internal.Clipboard.Paste(diagram.Snapshot, diagram.Index, Internal.Clipboard.Copy(diagram.Snapshot, diagram.Index, ["g", "b"])!, new DiagramPoint(20, 20));

        Assert.Null(Assert.Single(result!.Elements.OfType<DiagramLink>()).OpenRoute);
    }

    [Fact]
    public void OnlyARouteThatWasMadeForTheOpenGroupIsKept()
    {
        var failing = new Diagram(Folding with { Router = new FailingRouter() });
        failing.Add(Group("g", -20, -40, 140, 110));
        failing.Add(Node("a", 0, 0, "g"));
        failing.Add(Node("b", 600, 200));
        failing.Connect(Link("ab", "a", "b"));
        Assert.Equal(DiagramRouteState.Failed, LinkOf(failing).RouteState);
        Fold(failing, "g", true);
        Assert.Null(LinkOf(failing).OpenRoute);

        var folded = Crossing(false);
        Fold(folded, "g", true);
        folded.Connect(Link("ab", "a", "b"));
        folded.Replace((DiagramGroup)folded.Find("g")! with { Label = "g", Bounds = new DiagramRect(-20, -40, 150, 110) });

        Assert.Null(LinkOf(folded).OpenRoute);
    }

    [Fact]
    public void ARouteThatRunsIntoAnEndElementThatGrewIsDrawnAnew()
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Group("g", 180, -40, 140, 110));
        diagram.Add(Node("a", 200, 0, "g", "service"));
        diagram.Add(Node("b", 0, 0, type: "service"));
        diagram.Connect(Link("ab", "a", "b", "out", "in"));
        Assert.Equal("300,25 320,25 320,60 -20,60 -20,25 0,25", Text(LinkOf(diagram).Route));
        Fold(diagram, "g", true);
        diagram.Resize("b", new DiagramRect(0, -50, 100, 150));

        Fold(diagram, "g", false);

        Assert.Equal("300,25 320,25 320,110 -20,110 -20,25 0,25", Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void ALinkWhoseSetChangedIsDrawnAnew()
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g", "service"));
        diagram.Add(Node("b", 600, 200, type: "service"));
        diagram.Connect(Link("ab", "a", "b", "out", "in"));
        diagram.Connect(Link("2", "a", "b", "out", "in", "line"));
        Assert.NotEqual("100,25 350,25 350,225 600,225", Text(LinkOf(diagram).Route));
        Fold(diagram, "g", true);
        diagram.Delete(["2"]);

        Fold(diagram, "g", false);

        Assert.Equal("100,25 350,25 350,225 600,225", Text(LinkOf(diagram).Route));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ASetComesBackTogether(bool covered, bool turned)
    {
        var diagram = Crossing(false);
        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Connect((turned ? Link("2", "b", "a") : Link("2", "a", "b")) with { Look = new DiagramLinkLook { StrokeWidth = 2 } });
        }

        var routes = Routes(diagram);
        Fold(diagram, "g", true);
        if (covered)
        {
            diagram.Connect(Link("cd", "c", "d"));
            Assert.Equal(350, ((DiagramLink)diagram.Find("cd")!).Route[1].X);
        }

        Fold(diagram, "g", false);

        var (first, second) = (LinkOf(diagram).Route, ((DiagramLink)diagram.Find("2")!).Route);
        Assert.Equal((10d, 10d), (Math.Abs(first[0].Y - second[turned ? ^1 : 0].Y), Math.Abs(first[1].X - second[1].X)));
        Assert.Equal(covered, routes[0] != Text(first));
        Assert.Equal(!covered, (Math.Min(first[1].X, second[1].X) < 355) && (Math.Max(first[1].X, second[1].X) > 345));
    }

    [Fact]
    public void ASetIsDrawnAnewWhenOneOfItsLinksIs()
    {
        var diagram = Crossing(false);
        diagram.Connect(Link("cd", "c", "d"));
        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Connect(Link("2", "a", "b") with { Look = new DiagramLinkLook { StrokeWidth = 2 } });
        }

        Fold(diagram, "g", true);
        diagram.Delete(["cd"]);
        diagram.Add(Node("near", 420, -40.5));

        Fold(diagram, "g", false);

        Assert.Equal((10d, 10d), (Math.Abs(LinkOf(diagram).Route[1].X - ((DiagramLink)diagram.Find("2")!).Route[1].X), Math.Abs(LinkOf(diagram).Route[0].Y - ((DiagramLink)diagram.Find("2")!).Route[0].Y)));
        Assert.Equal(350, (LinkOf(diagram).Route[1].X + ((DiagramLink)diagram.Find("2")!).Route[1].X) / 2);
    }

    [Theory]
    [InlineData(292, "100,20 365,20 365,220 600,220")]
    [InlineData(286, "100,20 355,20 355,220 600,220")]
    public void ASetGivesWayToALineBesideIt(double x, string expected)
    {
        var diagram = Crossing(false);
        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Connect(Link("2", "a", "b") with { Look = new DiagramLinkLook { StrokeWidth = 2 } });
        }

        diagram.Add(Node("up", x, -400));
        diagram.Add(Node("down", x, 400));
        Fold(diagram, "g", true);
        diagram.Connect(Link("line", "up", "down", type: "line"));

        Fold(diagram, "g", false);

        Assert.Equal(expected, Text(LinkOf(diagram).Route));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASetThatGoesAroundKeepsItsPlaceBesideALineAcross(bool turned)
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Group("g", 180, -40, 140, 110));
        diagram.Add(Node("a", 200, 0, "g", "service"));
        diagram.Add(Node("b", 0, 0, type: "service"));
        diagram.Add(Node("p", -400, 55));
        diagram.Add(Node("q", 700, 55));
        diagram.Connect(Link("pq", "p", "q", type: "line"));
        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b", "out", "in"));
            diagram.Connect(turned ? Link("2", "b", "a", "in", "out") : Link("2", "a", "b", "out", "in") with { Look = new DiagramLinkLook { StrokeWidth = 2 } });
        }

        var routes = Routes();
        Assert.Contains("330,75 -30,75", routes[0], StringComparison.Ordinal);
        Fold(diagram, "g", true);
        diagram.Delete(["pq"]);
        diagram.Add(Node("up", 100, -400));
        diagram.Add(Node("down", 100, 400));
        diagram.Connect(Link("line", "up", "down", type: "line"));

        Fold(diagram, "g", false);

        Assert.Equal(routes, Routes());

        string[] Routes() => [Text(LinkOf(diagram).Route), Text(((DiagramLink)diagram.Find("2")!).Route)];
    }

    [Fact]
    public void TheRouteIsNotSaved()
    {
        var diagram = Crossing();
        var plain = Crossing();
        Fold(plain, "g", true);
        plain.Replace(LinkOf(plain) with { OpenRoute = null });
        Fold(diagram, "g", true);

        Assert.NotNull(LinkOf(diagram).OpenRoute);
        Assert.Equal(plain.ToJson(), diagram.ToJson());
        var loaded = new Diagram(Folding);
        Assert.Empty(loaded.LoadJson(diagram.ToJson()));
        Assert.Null(LinkOf(loaded).OpenRoute);
        Fold(loaded, "g", false);
        Assert.Equal(new DiagramPoint(100, 25), LinkOf(loaded).Route[0]);
    }

    [Fact]
    public void LinksToTheFoldedGroupItselfComeBackToo()
    {
        var diagram = Crossing();
        diagram.Connect(Link("gd", "g", "d"));
        var routes = Routes(diagram);

        Fold(diagram, "g", true);
        Assert.NotEqual(routes[2], Routes(diagram)[2]);
        Fold(diagram, "g", false);

        Assert.Equal(routes, Routes(diagram));
    }

    private static Diagram Crossing(bool connected = true)
    {
        var diagram = new Diagram(Folding);
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("b", 600, 200));
        diagram.Add(Node("c", 0, 100));
        diagram.Add(Node("d", 600, 300));
        if (connected)
        {
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Connect(Link("cd", "c", "d"));
        }

        return diagram;
    }

    private sealed class FailingRouter : IDiagramRouter
    {
        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new DiagramRouteResult { Error = "No route." });
    }

    private static DiagramLink LinkOf(Diagram diagram) => (DiagramLink)diagram.Find("ab")!;

    private static string[] Routes(Diagram diagram) => [.. diagram.Snapshot.Links.Select(static x => Text(x.Route))];

    private static void Fold(Diagram diagram, string id, bool folded) => diagram.Replace((DiagramGroup)diagram.Find(id)! with { Collapsed = folded });

    private static bool Touches((DiagramLinkEnd Source, DiagramLinkEnd Target) ends, string id) => (ends.Source.ElementId == id) || (ends.Target.ElementId == id);
}
