namespace MusselDiagram;

using static MusselDiagram.TestDiagrams;

public sealed class OpenRouteTests
{
    private static readonly DiagramSchema Folding = Schema with { GroupTypes = [.. Schema.GroupTypes.Select(static x => x with { Collapsible = x.Kind == DiagramGroupKind.Tree })] };

    private static readonly DiagramSchema Branching = Folding with { LinkTypes = [.. Folding.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true, Form = DiagramLineForm.Straight }] };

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

        var routes = Pair();
        Assert.Contains("330,75 -30,75", routes[0], StringComparison.Ordinal);
        Fold(diagram, "g", true);
        diagram.Delete(["pq"]);
        diagram.Add(Node("up", 100, -400));
        diagram.Add(Node("down", 100, 400));
        diagram.Connect(Link("line", "up", "down", type: "line"));

        Fold(diagram, "g", false);

        Assert.Equal(routes, Pair());

        string[] Pair() => [Text(LinkOf(diagram).Route), Text(((DiagramLink)diagram.Find("2")!).Route)];
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void ALineThatAlreadyLayOnTheRouteLeavesIt(int count, bool inside)
    {
        var diagram = Overlapping(count);
        if (inside)
        {
            diagram.SetParent(["up", "down"], "g");
        }

        var routes = Routes(diagram);
        Assert.Equal(350, ((DiagramLink)diagram.Find("line")!).Route[0].X);

        Fold(diagram, "g", true);
        Assert.NotEqual(routes[0], Routes(diagram)[0]);
        Fold(diagram, "g", false);

        Assert.Equal(routes, Routes(diagram));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void OnlyALineThatIsNewOnTheRouteMovesIt(int count)
    {
        var diagram = Overlapping(count);
        var routes = Routes(diagram);
        Fold(diagram, "g", true);
        diagram.Add(Node("left", 304, -300));
        diagram.Add(Node("right", 304, 300));
        diagram.Connect(Link("new", "left", "right", type: "line"));

        Fold(diagram, "g", false);

        Assert.NotEqual(routes[0], Routes(diagram)[0]);
        Assert.Equal(routes[count], Routes(diagram)[count]);
    }

    [Theory]
    [InlineData("g far g far")]
    [InlineData("g far far g")]
    [InlineData("far g g far")]
    [InlineData("far g far g")]
    public void LinesOnEachOtherComeBackInAnyOrder(string order)
    {
        var diagram = Together();
        var routes = Routes(diagram);
        Assert.Equal(["100,125 350,125 350,325 600,325", "100,25 350,25 350,225 600,225"], routes);
        foreach (var id in order.Split(' '))
        {
            Fold(diagram, id, !((DiagramGroup)diagram.Find(id)!).Collapsed);
        }

        Assert.Equal(routes, Routes(diagram));
    }

    [Theory]
    [InlineData("g", "far", true)]
    [InlineData("g", "far", false)]
    [InlineData("far", "g", false)]
    public void LinesOnEachOtherFoldInOneStep(string first, string second, bool together)
    {
        var diagram = Together();
        var routes = Routes(diagram);
        using (diagram.BeginUpdate())
        {
            Fold(diagram, "g", true);
            Fold(diagram, "far", true);
        }

        using (together ? diagram.BeginUpdate() : null)
        {
            Fold(diagram, first, false);
            Fold(diagram, second, false);
        }

        Assert.Equal(routes, Routes(diagram));
    }

    [Fact]
    public void ALineThatWasHiddenIsNewWhenItShows()
    {
        var diagram = Crossing(false);
        diagram.Add(Group("inner", 280, -440, 140, 900));
        diagram.Add(Node("up", 300, -400, "inner"));
        diagram.Add(Node("down", 300, 400, "inner"));
        diagram.Connect(Link("line", "up", "down", type: "line"));
        Fold(diagram, "inner", true);
        diagram.Connect(Link("ab", "a", "b"));
        Assert.Equal("100,25 350,25 350,225 600,225", Text(LinkOf(diagram).Route));
        Fold(diagram, "g", true);
        Fold(diagram, "inner", false);

        Fold(diagram, "g", false);

        Assert.Equal("100,25 360,25 360,225 600,225", Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void ALineThatSharedTheEndIsNewWhenItNoLongerDoes()
    {
        var diagram = Crossing(false);
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("cd", "a", "d"));
        Assert.Equal(["100,25 350,25 350,225 600,225", "100,25 350,25 350,325 600,325"], Routes(diagram));
        Fold(diagram, "g", true);
        diagram.Reconnect("cd", DiagramLinkEndSide.Source, new DiagramLinkEnd("c"));
        Assert.Equal("100,125 350,125 350,325 600,325", Routes(diagram)[1]);

        Fold(diagram, "g", false);

        Assert.Equal("100,25 360,25 360,225 600,225", Text(LinkOf(diagram).Route));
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

    [Fact]
    public void ALineOfAClosedBranchIsNewWhenItShows()
    {
        var diagram = new Diagram(Branching);
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("b", 600, 200));
        diagram.Add(Node("up", 300, -400));
        diagram.Add(Node("down", 300, 400));
        diagram.Connect(Link("line", "up", "down", type: "branch"));
        diagram.Replace((DiagramNode)diagram.Find("up")! with { Collapsed = true });
        diagram.Connect(Link("ab", "a", "b"));
        Assert.Equal("100,25 350,25 350,225 600,225", Text(LinkOf(diagram).Route));
        Fold(diagram, "g", true);
        diagram.Replace((DiagramNode)diagram.Find("up")! with { Collapsed = false });

        Fold(diagram, "g", false);

        Assert.Equal("100,25 360,25 360,225 600,225", Text(LinkOf(diagram).Route));
    }

    [Theory]
    [InlineData("g root root g")]
    [InlineData("g root g root")]
    [InlineData("g root root root root g")]
    public void LinesComeBackWhenABranchClosesAndOpensToo(string order)
    {
        var diagram = Branched();
        var routes = Routes(diagram);
        Assert.Equal(["900,325 700,325", "100,25 350,25 350,225 600,225", "100,125 340,125 340,325 600,325"], routes);

        foreach (var id in order.Split(' '))
        {
            Toggle(diagram, id);
        }

        Assert.Equal(routes, Routes(diagram));
        Assert.All(diagram.Snapshot.Links, static x => Assert.Null(x.OpenRoute));
    }

    [Theory]
    [InlineData("reconnected", "g * root root g", "100,125 340,125 340,425 600,425")]
    [InlineData("reconnected", "g root * root g", "100,125 340,125 340,425 600,425")]
    [InlineData("reconnected", "g root * g root", "100,125 340,125 340,425 600,425")]
    [InlineData("manual", "g * root root g", "100,125 200,125 200,325 600,325")]
    [InlineData("manual", "g root * root g", "100,125 200,125 200,325 600,325")]
    [InlineData("manual", "g root * g root", "100,125 200,125 200,325 600,325")]
    [InlineData("automatic", "g * root root g", "100,125 350,125 350,325 600,325")]
    [InlineData("automatic", "g root * root g", "100,125 350,125 350,325 600,325")]
    [InlineData("automatic", "g root * g root", "100,125 340,125 340,325 600,325")]
    [InlineData("blocked", "g * root root g", "100,125 570,125 570,325 600,325")]
    [InlineData("blocked", "g root * root g", "100,125 570,125 570,325 600,325")]
    [InlineData("blocked", "g root * g root", "100,125 570,125 570,325 600,325")]
    public void ALineOfABranchThatChangedWhileFoldedIsDrawnAnew(string change, string order, string expected)
    {
        var diagram = Branched();
        diagram.Add(Node("e", 600, 400));
        foreach (var id in order.Split(' '))
        {
            if (id != "*")
            {
                Toggle(diagram, id);
                continue;
            }

            switch (change)
            {
                case "reconnected":
                    diagram.Reconnect("cd", DiagramLinkEndSide.Target, new DiagramLinkEnd("e"));
                    break;
                case "blocked":
                    diagram.Move(["e"], new DiagramPoint(-300, -180));
                    break;
                default:
                    diagram.Replace((DiagramLink)diagram.Find("cd")! with { Route = [new DiagramPoint(100, 125), new DiagramPoint(200, 125), new DiagramPoint(200, 325), new DiagramPoint(600, 325)], RouteState = DiagramRouteState.Manual });
                    if (change == "automatic")
                    {
                        diagram.Replace((DiagramLink)diagram.Find("cd")! with { RouteState = DiagramRouteState.Routed });
                    }

                    break;
            }
        }

        Assert.Equal(expected, Text(((DiagramLink)diagram.Find("cd")!).Route));
    }

    [Theory]
    [InlineData(480, "g root root g")]
    [InlineData(480, "g root g root")]
    [InlineData(480, "inner g root root g inner")]
    [InlineData(480, "g inner root root inner g")]
    [InlineData(485, "g root root g")]
    [InlineData(485, "g root g root")]
    [InlineData(485, "inner g root root g inner")]
    [InlineData(485, "g inner root root inner g")]
    public void ASetInANarrowPlaceComesBackWhenABranchClosesAndOpensToo(double near, string order)
    {
        var diagram = Narrow(near);
        diagram.Add(Node("root", 900, 30));
        diagram.Connect(Link("line", "root", "b", type: "branch"));
        var routes = Routes(diagram);

        foreach (var id in order.Split(' '))
        {
            Toggle(diagram, id);
        }

        Assert.Equal(routes, Routes(diagram));
    }

    [Theory]
    [InlineData(4, "104,125 354,125 354,325 604,325")]
    [InlineData(-4, "96,125 346,125 346,325 596,325")]
    public void ASetComesBackWhenOnlyOneOfItsLinesLayOnAnother(double x, string expected)
    {
        var diagram = new Diagram(Folding with { GridSize = 0 });
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("b", 600, 200));
        diagram.Add(Group("far", -20, 60, 740, 310));
        diagram.Add(Node("c", x, 100, "far"));
        diagram.Add(Node("d", 600 + x, 300, "far"));
        diagram.Connect(Link("cd", "c", "d"));
        Fold(diagram, "far", true);
        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b"));
            diagram.Connect(Link("ab1", "a", "b"));
        }

        Fold(diagram, "far", false);
        diagram.SetParent(["d"], null);
        var routes = Routes(diagram);
        Assert.Equal([expected, "100,20 355,20 355,220 600,220", "100,30 345,30 345,230 600,230"], routes);

        Fold(diagram, "far", true);
        Fold(diagram, "g", true);
        Fold(diagram, "far", false);
        Fold(diagram, "g", false);

        Assert.Equal(routes, Routes(diagram));
    }

    [Theory]
    [InlineData(1, 2, 0)]
    [InlineData(1, 4, 0)]
    [InlineData(1, 4, 10)]
    [InlineData(2, 2, 0)]
    [InlineData(2, 2, 10)]
    [InlineData(2, 3, 0)]
    [InlineData(2, 3, 10)]
    [InlineData(3, 2, 10)]
    public void LinesAmongTheLinesOfASetComeBackInAnyOrder(int inner, int count, double x) =>
        ComesBackInAnyOrder(Rect(x, 100), Rect(600 + x, 300), Enumerable.Repeat("arrow", inner), Enumerable.Repeat("arrow", count));

    [Fact]
    public void ALineOnTheFirstPartOfAnotherComesBackInAnyOrder() =>
        ComesBackInAnyOrder(Rect(130, -125), Rect(240, 125), ["arrow"], ["arrow"]);

    [Fact]
    public void ALineOnALineWithAStraightOneBesideItComesBackInAnyOrder() =>
        ComesBackInAnyOrder(Rect(4, 100), Rect(604, 300), ["arrow"], ["arrow", "line"]);

    [Fact]
    public void ALineThatOnlyRanIntoTheEndOfAnotherIsNewWhenItLiesOnIt()
    {
        var diagram = new Diagram(Folding with { GridSize = 0 });
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("b", 600, 200));
        diagram.Add(Group("far", 180, -220, 540, 610));
        diagram.Add(Node("c", 200, 200, "far", "service"));
        diagram.Add(Node("d", 600, -100, "far", "service"));
        diagram.Connect(Link("cd", "c", "d", "out", "in"));
        Fold(diagram, "far", true);
        diagram.Connect(Link("ab", "a", "b"));
        Fold(diagram, "far", false);
        Assert.Equal(["300,225 450,225 450,-75 600,-75", "100,25 350,25 350,225 600,225"], Routes(diagram));

        Fold(diagram, "g", true);
        diagram.Move(["d"], new DiagramPoint(-200, 0));
        Fold(diagram, "g", false);

        Assert.Equal(["300,225 350,225 350,-75 400,-75", "100,25 360,25 360,225 600,225"], Routes(diagram));
    }

    [Fact]
    public void ALineBetweenTheLinesOfASetThatRunDifferentWaysDoesNotMoveThem()
    {
        var diagram = new Diagram(Folding with { GridSize = 0 });
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g", "service"));
        diagram.Add(Node("b", 600, 200, type: "service"));
        diagram.Add(Node("left", 100, 275));
        diagram.Add(Node("right", 400, 275));
        diagram.Add(Node("above", 295, -400));
        diagram.Add(Node("below", 295, 600));
        diagram.Connect(Link("former", "above", "below", type: "line"));
        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b", "out", "in"));
            diagram.Connect(Link("ab1", "a", "b", "top", "top"));
        }

        diagram.Delete(["former"]);
        Fold(diagram, "g", true);
        diagram.Connect(Link("line", "left", "right", type: "line"));
        Fold(diagram, "g", false);

        Assert.Equal(["100,25 355,25 355,225 600,225", "25,0 25,-30 625,-30 625,200", "200,300 400,300"], Routes(diagram));
    }

    [Theory]
    [InlineData(480, "g g")]
    [InlineData(480, "g inner g inner")]
    [InlineData(480, "inner g g inner")]
    [InlineData(485, "g g")]
    [InlineData(485, "g inner g inner")]
    [InlineData(485, "inner g g inner")]
    public void ASetInANarrowPlaceComesBack(double near, string order)
    {
        var diagram = Narrow(near);
        string[] routes = ["235,380 235,355 465,355 465,245 535,245 535,80", "245,380 245,365 475,365 475,255 545,255 545,80"];
        Assert.Equal(routes, Routes(diagram));

        foreach (var id in order.Split(' '))
        {
            Fold(diagram, id, !((DiagramGroup)diagram.Find(id)!).Collapsed);
        }

        Assert.Equal(routes, Routes(diagram));
    }

    [Theory]
    [InlineData(480)]
    [InlineData(485)]
    public void ASetInANarrowPlaceComesBackAfterLoading(double near)
    {
        var diagram = Narrow(near);
        var routes = Routes(diagram);
        Fold(diagram, "g", true);
        var loaded = new Diagram(Branching);
        Assert.Empty(loaded.LoadJson(diagram.ToJson()));

        Fold(loaded, "g", false);

        Assert.Equal(routes, Routes(loaded));
    }

    [Theory]
    [InlineData(480)]
    [InlineData(485)]
    public void ASetInANarrowPlaceStaysWhenTheGroupAroundItFolds(double near)
    {
        var diagram = Narrow(near);
        diagram.Add(Group("outer", -20, -20, 700, 600));
        diagram.SetParent(["g", "b", "near"], "outer");
        var routes = Routes(diagram);

        Fold(diagram, "outer", true);
        Fold(diagram, "outer", false);

        Assert.Equal(routes, Routes(diagram));
    }

    [Fact]
    public void ASetInANarrowPlaceThatGaveWayComesBackWhenAnotherGroupOpens()
    {
        var diagram = Narrow(480);
        diagram.Add(Group("other", 900, 0, 140, 110));
        diagram.Add(Node("inside", 920, 40, "other"));
        diagram.Add(Node("c", 420, -400));
        diagram.Add(Node("d", 420, 700));
        var routes = Routes(diagram);
        Fold(diagram, "other", true);
        Fold(diagram, "g", true);
        diagram.Connect(Link("cd", "c", "d", type: "line"));
        Fold(diagram, "g", false);
        Assert.NotEqual(routes, Routes(diagram)[..2]);
        diagram.Delete(["cd"]);

        Fold(diagram, "other", false);

        Assert.Equal(routes, Routes(diagram));
    }

    [Theory]
    [InlineData(480, 343, "465,245")]
    [InlineData(480, 345, "465,95")]
    [InlineData(485, 343, "465,245")]
    [InlineData(485, 345, "465,95")]
    public void ASetInANarrowPlaceIsDrawnAnewWhenANodeShowsBesideIt(double near, double at, string expected)
    {
        var diagram = Narrow(near, x => Hide(x, at, 280));
        Fold(diagram, "g", true);
        Fold(diagram, "inner", false);

        Fold(diagram, "g", false);

        Assert.Contains(expected, Routes(diagram)[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("line", "235,380 235,355 465,355 465,95 535,95 535,80\n245,380 245,365 475,365 475,105 545,105 545,80")]
    [InlineData("source", "235,360 235,352.5 455,352.5 455,105 535,105 535,80\n245,360 245,357.5 465,357.5 465,115 545,115 545,80")]
    [InlineData("target", "235,380 235,355 465,355 465,-45 490,-45\n245,380 245,365 475,365 475,-35 490,-35")]
    [InlineData("near", "235,380 235,355 465,355 465,95 535,95 535,80\n245,380 245,365 475,365 475,105 545,105 545,80")]
    public void AChangeAroundASetInANarrowPlaceDrawsItAnew(string change, string expected)
    {
        var diagram = Narrow(480);
        Fold(diagram, "g", true);
        switch (change)
        {
            case "line":
                diagram.Add(Node("c", 420, -400));
                diagram.Add(Node("d", 420, 700));
                diagram.Connect(Link("cd", "c", "d", type: "line"));
                break;
            case "source":
                diagram.Resize("a", new DiagramRect(190, 360, 100, 90));
                break;
            case "target":
                diagram.Resize("b", new DiagramRect(490, -160, 100, 240));
                break;
            default:
                diagram.Move(["near"], new DiagramPoint(1, 0));
                break;
        }

        Fold(diagram, "g", false);

        Assert.Equal(expected, String.Join("\n", Routes(diagram)[..2]));
    }

    [Theory]
    [InlineData(560, "235,380 235,355 465,355 465,95 535,95 535,80\n245,380 245,365 475,365 475,105 545,105 545,80")]
    [InlineData(567, "235,380 235,355 465,355 465,245 535,245 535,80\n245,380 245,365 475,365 475,255 545,255 545,80")]
    public void ASetInANarrowPlaceIsDrawnAnewWhenANodeShowsBesideTheOtherLink(double at, string expected)
    {
        var diagram = Narrow(485, x => Hide(x, at, 100));
        Fold(diagram, "g", true);
        Fold(diagram, "inner", false);

        Fold(diagram, "g", false);

        Assert.Equal(expected, String.Join("\n", Routes(diagram)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(40)]
    public void ASetInANarrowPlaceRemembersOnlyTheNodesBesideIt(int count)
    {
        var diagram = Narrow(480);
        for (var i = 0; i < count; i++)
        {
            diagram.Add(Node($"far{i}", 300, 1000 + (i * 100)));
        }

        Fold(diagram, "g", true);

        Assert.All(diagram.Snapshot.Links, static x => Assert.Equal(["190,300", "190,380", "480,260", "490,30"], x.OpenRoute!.Near.Select(static y => $"{y.X},{y.Y}").Order(StringComparer.Ordinal)));
    }

    [Theory]
    [InlineData("100,25 120,25 120,10 -60,10 -60,225 600,225")]
    [InlineData("100,25 350,25 350,240 720,240 720,180 580,180 580,225 600,225")]
    public void ALineThatRunsThroughItsOwnElementComesBack(string route)
    {
        var diagram = Crossing(false);
        diagram.Connect(Link("ab", "a", "b"));
        SetRoute(diagram, "ab", Points(route));

        Fold(diagram, "g", true);
        Fold(diagram, "g", false);

        Assert.Equal(route, Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void ALineWithRoomAroundItRemembersNoNodes()
    {
        var diagram = Crossing(false);
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Add(Node("near", 180, 35));
        SetRoute(diagram, "ab", Points("100,25 350,25 350,225 600,225"));

        Fold(diagram, "g", true);

        Assert.Empty(LinkOf(diagram).OpenRoute!.Near);
    }

    [Theory]
    [InlineData("g g")]
    [InlineData("g inner g inner")]
    [InlineData("inner g g inner")]
    public void ASetInANarrowPlaceOfAFoldedGroupComesBack(string order)
    {
        var diagram = Narrow(480, outer: "outer");
        var routes = Routes(diagram);
        Assert.Contains("465,245", routes[0], StringComparison.Ordinal);

        foreach (var id in order.Split(' '))
        {
            Fold(diagram, id, !((DiagramGroup)diagram.Find(id)!).Collapsed);
        }

        Assert.Equal(routes, Routes(diagram));
    }

    [Fact]
    public void ASetInANarrowPlaceGivesWayToALineDrawnInTheSameChange()
    {
        var diagram = Narrow(480, static x =>
        {
            x.Add(Node("c", 220, 170, "inner"));
            x.Add(Node("d", 740, 310));
            x.Connect(Link("cd", "c", "d"));
        });
        Fold(diagram, "g", true);
        Fold(diagram, "inner", true);

        Fold(diagram, "g", false);

        Assert.Equal("190,90 190,290 470,290 470,335 740,335\n235,380 235,355 465,355 465,95 535,95 535,80\n245,380 245,365 475,365 475,105 545,105 545,80", String.Join("\n", Routes(diagram)));
    }

    [Fact]
    public void ASetInANarrowPlaceThatRunsIntoAnEndElementThatGrewIsDrawnAnew()
    {
        var diagram = Narrow(480, port: "top");
        Assert.Equal("235,380 235,355 465,355 465,5 520,5 520,22.5 515,22.5 515,30\n245,380 245,365 475,365 475,15 510,15 510,22.5 515,22.5 515,30", String.Join("\n", Routes(diagram)));
        Fold(diagram, "g", true);
        diagram.Resize("b", new DiagramRect(465, 30, 200, 50));

        Fold(diagram, "g", false);

        Assert.Equal("235,380 235,355 445,355 445,5 520,5 520,22.5 515,22.5 515,30\n245,380 245,365 455,365 455,15 510,15 510,22.5 515,22.5 515,30", String.Join("\n", Routes(diagram)));
    }

    [Theory]
    [InlineData("c", "150,-50 150,22 300,22 300,-50", "cd")]
    [InlineData("c", "150,-50 150,19 300,19 300,-50", "")]
    [InlineData("a", "150,-50 150,22 300,22 300,-50", "")]
    [InlineData("c", "200,25 150,25 150,300 25,300 25,150 -50,150", "")]
    [InlineData("c", "200,25 150,25 150,300 353,300 353,150 500,150", "cd")]
    public void OnlyALineThatRunsAlongTheFoldedOneIsRemembered(string source, string route, string expected)
    {
        var diagram = Beside(source, route);

        Fold(diagram, "g", true);

        Assert.Equal(expected, String.Join(',', LinkOf(diagram).OpenRoute!.Beside.Distinct()));
    }

    [Theory]
    [InlineData("150,-50 150,12 300,12 300,-50", "150,-50 150,22 300,22 300,-50", "cd1")]
    [InlineData("150,-50 150,16 300,16 300,-50", "150,-50 150,26 300,26 300,-50", "cd,cd1")]
    [InlineData("150,-50 150,7 300,7 300,-50", "150,-50 150,17 300,17 300,-50", "")]
    public void TheLinksOfASetThatRunAlongTheFoldedOneAreRemembered(string first, string second, string expected)
    {
        var diagram = Beside("c", first);
        diagram.Connect(Link("cd1", "c", "d"));
        SetRoute(diagram, "cd", Points(first));
        SetRoute(diagram, "cd1", Points(second));

        Fold(diagram, "g", true);

        Assert.Equal(expected, String.Join(',', LinkOf(diagram).OpenRoute!.Beside.Distinct().Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void ALineDeletedInTheSameChangeIsNotRemembered()
    {
        var diagram = Beside("c", "150,-50 150,22 300,22 300,-50");

        diagram.Write(null, DiagramChangeOrigin.Api, editor =>
        {
            editor.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
            editor.Delete(["cd"]);
        });

        Assert.Empty(LinkOf(diagram).OpenRoute!.Beside);
    }

    private static void ComesBackInAnyOrder(DiagramRect c, DiagramRect d, IEnumerable<string> inner, IEnumerable<string> outer)
    {
        foreach (var order in new[] { "g far g far", "g far far g", "far g g far", "far g far g" })
        {
            var diagram = new Diagram(Folding with { GridSize = 0 });
            diagram.Add(Group("g", -20, -40, 140, 110));
            diagram.Add(Node("a", 0, 0, "g"));
            diagram.Add(Node("b", 600, 200));
            diagram.Add(Group("far", -20, -220, 740, 610));
            diagram.Add(Node("c", c.X, c.Y, "far"));
            diagram.Add(Node("d", d.X, d.Y, "far"));
            ConnectAll(diagram, "c", "d", inner);
            Fold(diagram, "far", true);
            ConnectAll(diagram, "a", "b", outer);
            Fold(diagram, "far", false);
            diagram.SetParent(["d"], null);
            var routes = Routes(diagram);

            foreach (var id in order.Split(' '))
            {
                Fold(diagram, id, !((DiagramGroup)diagram.Find(id)!).Collapsed);
            }

            Assert.True(routes.SequenceEqual(Routes(diagram)), $"{order}: {String.Join(" | ", routes)} => {String.Join(" | ", Routes(diagram))}");
        }
    }

    private static DiagramRect Rect(double x, double y) => new(x, y, 100, 50);

    private static void ConnectAll(Diagram diagram, string from, string to, IEnumerable<string> types)
    {
        using (diagram.BeginUpdate())
        {
            foreach (var (i, type) in types.Index())
            {
                diagram.Connect(Link($"{from}{to}{i}", from, to, type: type));
            }
        }
    }

    private static Diagram Branched()
    {
        var diagram = new Diagram(Branching);
        diagram.Add(Group("g", -20, -40, 140, 210));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("c", 0, 100, "g"));
        diagram.Add(Node("b", 600, 200));
        diagram.Add(Node("d", 600, 300));
        diagram.Add(Node("root", 900, 300));
        diagram.Connect(Link("line", "root", "d", type: "branch"));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("cd", "c", "d"));
        return diagram;
    }

    private static Diagram Together()
    {
        var diagram = Crossing(false);
        diagram.Add(Group("far", -20, 60, 740, 310));
        diagram.SetParent(["c", "d"], "far");
        diagram.Connect(Link("cd", "c", "d"));
        Fold(diagram, "far", true);
        diagram.Connect(Link("ab", "a", "b"));
        Fold(diagram, "far", false);
        diagram.SetParent(["d"], null);

        return diagram;
    }

    private static Diagram Narrow(double near, Action<Diagram>? first = null, string? outer = null, string? port = null)
    {
        var diagram = new Diagram(Branching);
        if (outer is not null)
        {
            diagram.Add(Group(outer, -20, -20, 700, 600));
        }

        diagram.Add(Group("g", 0, 0, 400, 500, outer));
        diagram.Add(Group("inner", 20, 50, 340, 210, "g"));
        diagram.Add(Node("above", 190, 300, "g"));
        diagram.Add(Node("a", 190, 380, "g"));
        diagram.Add(Node("b", 490, 30, outer, "service"));
        diagram.Add(Node("near", near, near - 220, outer));
        first?.Invoke(diagram);
        diagram.Add(Node("wall", 330, 180, "g"));
        if (outer is not null)
        {
            Fold(diagram, outer, true);
        }

        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b", targetPort: port));
            diagram.Connect(Link("ab1", "a", "b", targetPort: port));
        }

        diagram.Delete(["wall"]);
        return diagram;
    }

    private static Diagram Beside(string source, string route)
    {
        var diagram = Crossing(false);
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("cd", source, "d"));
        SetRoute(diagram, "cd", Points(route));
        Assert.Equal("100,25 350,25 350,225 600,225", Text(LinkOf(diagram).Route));
        return diagram;
    }

    private static void Hide(Diagram diagram, double x, double y)
    {
        diagram.Add(Node("hidden", x, y, "inner"));
        Fold(diagram, "inner", true);
    }

    private static Diagram Overlapping(int count)
    {
        var diagram = Crossing(false);
        diagram.Add(Node("up", 300, -400));
        diagram.Add(Node("down", 300, 400));
        using (diagram.BeginUpdate())
        {
            for (var i = 0; i < count; i++)
            {
                diagram.Connect(Link(i == 0 ? "ab" : $"ab{i}", "a", "b"));
            }
        }

        diagram.Connect(Link("line", "up", "down", type: "line"));
        return diagram;
    }

    private sealed class FailingRouter : IDiagramRouter
    {
        public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new DiagramRouteResult { Error = "No route." });
    }

    private static DiagramLink LinkOf(Diagram diagram) => (DiagramLink)diagram.Find("ab")!;

    private static string[] Routes(Diagram diagram) => [.. diagram.Snapshot.Links.Select(static x => Text(x.Route))];

    private static void Toggle(Diagram diagram, string id)
    {
        var box = (DiagramBox)diagram.Find(id)!;
        diagram.Replace(box with { Collapsed = !box.Collapsed });
    }

    private static void Fold(Diagram diagram, string id, bool folded) => diagram.Replace((DiagramGroup)diagram.Find(id)! with { Collapsed = folded });

    private static bool Touches((DiagramLinkEnd Source, DiagramLinkEnd Target) ends, string id) => (ends.Source.ElementId == id) || (ends.Target.ElementId == id);
}
