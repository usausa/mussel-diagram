namespace MusselDiagram;

using static MusselDiagram.TestDiagrams;

public sealed class CrowdedFoldTests
{
    private static readonly DiagramSchema Crowding = Schema with
    {
        GridSize = 10,
        NodeTypes = [.. Schema.NodeTypes.Select(static x => x with { Look = new DiagramLook { Shape = DiagramShape.Rectangle } })],
        GroupTypes = [new DiagramGroupType { Name = "vpc", Collapsible = true }],
        LinkTypes =
        [
            new DiagramLinkType { Name = "arrow", AllowDuplicate = true, StubLength = 20, ObstacleMargin = 10 },
            new DiagramLinkType { Name = "line", Form = DiagramLineForm.Straight },
            new DiagramLinkType { Name = "branch", Tree = true }
        ]
    };

    [Theory]
    [InlineData("root root")]
    [InlineData("g0 g0")]
    [InlineData("g1 g1")]
    [InlineData("g2 g2")]
    [InlineData("g1 g0 g0 g1")]
    [InlineData("g1 g0 g1 g0")]
    [InlineData("root g0 g0 root")]
    [InlineData("root g0 root g0")]
    [InlineData("root g1 g0 g2 g1 root g2 g0")]
    public void LinesComeBackInAnyOrder(string order)
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var diagram = Crowded(seed);
            var routes = Routes(diagram);

            foreach (var id in order.Split(' '))
            {
                Toggle(diagram, id);
            }

            AssertSame(routes, diagram, $"{seed} {order}");
        }
    }

    [Theory]
    [InlineData("root | root")]
    [InlineData("g0 | g0")]
    [InlineData("g1 g0 | g0 g1")]
    [InlineData("g1 g0 | g1 | g0")]
    [InlineData("root g0 | g0 root")]
    [InlineData("root g0 | root | g0")]
    [InlineData("root g1 g0 | g2 g1 root | g2 g0")]
    public void LinesComeBackAfterLoading(string order)
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var diagram = Crowded(seed);
            var routes = Routes(diagram);

            foreach (var id in order.Split(' '))
            {
                if (id == "|")
                {
                    diagram = Load(diagram.ToJson());
                    Assert.Equal(diagram.ToJson(), Load(diagram.ToJson()).ToJson());
                }
                else
                {
                    Toggle(diagram, id);
                }
            }

            AssertSame(routes, diagram, $"{seed} {order}");
        }
    }

    [Theory]
    [InlineData("root | root")]
    [InlineData("g | g")]
    [InlineData("root g | root | g")]
    [InlineData("g root | root g")]
    public void LinesDrawnAroundMovedNodesComeBackAfterLoading(string order)
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var diagram = Rearranged(seed);
            var routes = Routes(diagram);

            foreach (var id in order.Split(' '))
            {
                if (id == "|")
                {
                    diagram = Load(diagram.ToJson());
                }
                else
                {
                    Toggle(diagram, id);
                }
            }

            AssertSame(routes, diagram, $"{seed} {order}");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LinesOfAnArrangedTreeKeepTheirShapeAfterLoading(bool remembers)
    {
        var moved = new List<string>();
        for (var seed = 20; seed < 200; seed++)
        {
            var diagram = Arranged(seed);
            Toggle(diagram, $"n{1 + (seed % 3)}");
            var loaded = Load(remembers ? diagram.ToJson() : WithoutOpenRoutes(diagram.ToJson()), diagram.Schema);

            Toggle(loaded, $"n{1 + (seed % 3)}");

            Toggle(diagram, $"n{1 + (seed % 3)}");
            moved.AddRange(Routes(diagram).Except(Routes(loaded)).Select(x => $"{seed} {x}"));
        }

        Assert.True(moved.Count == 0, String.Join(' ', moved.Select(static x => x.Split(' ')[0]).Distinct()));
    }

    [Theory]
    [InlineData("root root")]
    [InlineData("g g")]
    [InlineData("root g root g")]
    [InlineData("root g g root")]
    [InlineData("g root root g")]
    [InlineData("g root g root")]
    public void LinesDrawnAroundMovedNodesComeBackInAnyOrder(string order)
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var diagram = Rearranged(seed);
            var routes = Routes(diagram);

            foreach (var id in order.Split(' '))
            {
                Toggle(diagram, id);
            }

            AssertSame(routes, diagram, $"{seed} {order}");
        }
    }

    [Theory]
    [InlineData("root root")]
    [InlineData("root undo redo root")]
    [InlineData("g0 undo redo g0")]
    [InlineData("g2 root undo redo g2 root")]
    public void LinesOnEachOtherComeBackAfterUndoAndRedo(string order)
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var diagram = OnEachOther(seed);
            var routes = Routes(diagram);

            foreach (var id in order.Split(' '))
            {
                Step(diagram, id);
            }

            AssertSame(routes, diagram, $"{seed} {order}");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void LinesComeBackAfterUndoAndRedo(int first)
    {
        string[] boxes = ["root", "g0", "g1", "g2"];
        for (var seed = first; seed < first + 30; seed++)
        {
            var diagram = Crowded(seed);
            var routes = Routes(diagram);
            var numbers = new RandomNumbers(seed);
            var steps = new List<string>();
            for (var i = 0; i < 12; i++)
            {
                var id = numbers.Next(10) switch
                {
                    < 6 => boxes[numbers.Next(4)],
                    < 8 => "undo",
                    _ => "redo"
                };
                steps.Add(id);
                Step(diagram, id);
            }

            OpenAll(diagram);

            AssertSame(routes, diagram, $"{seed} {String.Join(' ', steps)}");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    public void UndoAndRedoBringBackTheRoutesToComeBackTo(int first)
    {
        string[] boxes = ["root", "g0", "g1", "g2"];
        var count = 0;
        for (var seed = first; seed < first + 20; seed++)
        {
            var diagram = Crowded(seed);
            diagram.RouteLimit = TimeSpan.FromMinutes(1);
            var numbers = new RandomNumbers(seed);
            var states = new List<DiagramSnapshot> { diagram.Snapshot };
            for (var i = 0; i < 10; i++)
            {
                var node = diagram.Snapshot.Nodes[numbers.Next(diagram.Snapshot.Nodes.Length)].Id;
                switch (numbers.Next(6))
                {
                    case 0:
                        diagram.Move([node], new DiagramPoint((1 + numbers.Next(3)) * 10, 0));
                        break;
                    case 1:
                        var at = numbers.Next(4);
                        using (diagram.BeginUpdate())
                        {
                            Toggle(diagram, boxes[at]);
                            Toggle(diagram, boxes[(at + 1) % 4]);
                        }

                        break;
                    default:
                        Toggle(diagram, boxes[numbers.Next(4)]);
                        break;
                }

                if (diagram.Snapshot.Version != states[^1].Version)
                {
                    states.Add(diagram.Snapshot);
                }
            }

            for (var i = states.Count - 2; i >= 0; i--)
            {
                diagram.Undo();
                AssertRemembers(states[i], $"{seed} undo {i}");
            }

            for (var i = 1; i < states.Count; i++)
            {
                diagram.Redo();
                AssertRemembers(states[i], $"{seed} redo {i}");
            }

            void AssertRemembers(DiagramSnapshot state, string name)
            {
                count += state.Links.Count(static x => x.OpenRoute is not null);
                Assert.True(Routes(state).SequenceEqual(Routes(diagram)), name);
                Assert.True(state.Links.Zip(diagram.Snapshot.Links).All(static x => ReferenceEquals(x.First.OpenRoute, x.Second.OpenRoute)), name);
            }
        }

        Assert.True(count > 400, $"{count}");
    }

    [Fact]
    public void AFoldMergedIntoTheLastStepIsUndoneWithIt()
    {
        var diagram = Hidden();
        diagram.Move(["d"], new DiagramPoint(0, 40));
        var routes = Routes(diagram);
        diagram.Replace((DiagramNode)diagram.Find("root")! with { Collapsed = true }, new DiagramWriteOptions { History = DiagramHistoryMode.Merge });
        var open = LinkOf(diagram, "ab").OpenRoute;
        Assert.NotNull(open);

        diagram.Undo();
        Assert.Null(LinkOf(diagram, "ab").OpenRoute);
        diagram.Redo();

        Assert.Same(open, LinkOf(diagram, "ab").OpenRoute);
        Toggle(diagram, "root");
        Assert.Equal(routes, Routes(diagram));
    }

    [Theory]
    [InlineData("line", "")]
    [InlineData("curve", "")]
    [InlineData("line line", "")]
    [InlineData("arrow", "ab0")]
    [InlineData("line arrow", "ab0 ab1")]
    [InlineData("arrow line", "ab0 ab1")]
    [InlineData("routed", "ab0")]
    public void ALineThatOnlyFollowsItsEndsIsNotRemembered(string types, string expected)
    {
        var diagram = Ends(600, 200);
        ConnectEach(diagram, types);

        Toggle(diagram, "root");

        Assert.Equal(expected, String.Join(' ', Remembering(diagram).Where(static x => x.StartsWith("ab", StringComparison.Ordinal))));
    }

    [Theory]
    [InlineData(300, 0, "line", "ab0")]
    [InlineData(300, 0, "line line", "ab0 ab1")]
    [InlineData(0, 300, "line", "ab0")]
    [InlineData(0, 300, "curve", "")]
    [InlineData(20, 30, "curve", "ab0")]
    public void ALineThatCanLieOnAnotherIsRemembered(double x, double y, string types, string expected)
    {
        var diagram = Ends(x, y);
        ConnectEach(diagram, types);

        Toggle(diagram, "root");

        Assert.Equal(expected, String.Join(' ', Remembering(diagram).Where(static x => x.StartsWith("ab", StringComparison.Ordinal))));
    }

    [Fact]
    public void StraightLinesThatBendBesideEachOtherAreRemembered()
    {
        var diagram = Ends(300, 0);
        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b", "out", "in", "line"));
            diagram.Connect(Link("ab1", "a", "b", "out", "in", "line"));
        }

        Assert.True(LinkOf(diagram, "ab").Route.Length > 2);

        Toggle(diagram, "root");

        Assert.NotNull(LinkOf(diagram, "ab").OpenRoute);
        Assert.NotNull(LinkOf(diagram, "ab1").OpenRoute);
    }

    [Theory]
    [InlineData("root", "line", "arrow")]
    [InlineData("root", "arrow", "line")]
    [InlineData("root", "arrow", "wide")]
    [InlineData("root", "arrow", "routed")]
    [InlineData("root", "look", "arrow")]
    [InlineData("g", "line", "arrow")]
    [InlineData("g", "arrow", "line")]
    [InlineData("g", "arrow", "wide")]
    [InlineData("g", "arrow", "routed")]
    [InlineData("g", "look", "arrow")]
    public void ALineThatChangedItsTypeOrFormInTheFoldIsDrawnAnew(string closed, string before, string after)
    {
        var (diagram, open) = (Ends(75, 300), Ends(75, 300));
        foreach (var target in new[] { diagram, open })
        {
            var link = Link("ab", "a", "b", "out", "top", before == "look" ? "arrow" : before);
            target.Connect(before == "look" ? link with { Look = new DiagramLinkLook { Form = DiagramLineForm.Straight } } : link);
        }

        var first = Text(LinkOf(open, "ab").Route);
        open.Replace(LinkOf(open, "ab") with { Type = after, Look = null });
        Assert.NotEqual(after == "routed" ? string.Empty : first, Text(LinkOf(open, "ab").Route));
        diagram.Merge([(DiagramBox)diagram.Find(closed)! with { Collapsed = true }, LinkOf(diagram, "ab") with { Type = after, Look = null }]);
        Toggle(diagram, closed);

        Assert.Equal(Routes(open), Routes(diagram));
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("moved and put back")]
    [InlineData("covered")]
    [InlineData("end")]
    [InlineData("partner")]
    [InlineData("carried")]
    public void AHiddenSetShowsAsIfItHadNotBeenHidden(string change)
    {
        var (diagram, open) = (Hidden(), Hidden());
        Toggle(diagram, "root");
        Change(diagram);
        Change(open);

        Toggle(diagram, "root");

        Assert.Equal(Routes(open), Routes(diagram));
        Assert.All(diagram.Snapshot.Links, static x => Assert.Null(x.OpenRoute));

        void Change(Diagram target)
        {
            switch (change)
            {
                case "moved and put back":
                    target.Move(["b"], new DiagramPoint(0, 40));
                    target.Move(["b"], new DiagramPoint(0, -40));
                    break;
                case "covered":
                    target.Add(Node("wall", 150, 80));
                    break;
                case "end":
                    target.Move(["b"], new DiagramPoint(0, 40));
                    break;
                case "partner":
                    target.Delete(["ab1"]);
                    break;
                case "carried":
                    target.Move(["root"], new DiagramPoint(0, 300));
                    break;
            }
        }
    }

    [Fact]
    public void AHiddenSetGivesWayToALineDrawnInItsPlace()
    {
        var diagram = Hidden();
        var routes = Routes(diagram);
        Toggle(diagram, "root");
        diagram.Connect(Link("cd", "c", "d"));
        var drawn = Text(LinkOf(diagram, "cd").Route);

        Toggle(diagram, "root");

        Assert.Equal(drawn, Text(LinkOf(diagram, "cd").Route));
        Assert.NotEqual(routes[2..], Routes(diagram)[2..4]);
        Assert.All(diagram.Snapshot.Links, static x => Assert.Null(x.OpenRoute));
    }

    [Fact]
    public void ALineDrawnWhereANodeWasHiddenGoesAroundIt()
    {
        var diagram = Hidden();
        diagram.Add(Node("e", 80, 200));
        diagram.Add(Node("f", 700, 200));
        Toggle(diagram, "root");
        diagram.Connect(Link("ef", "e", "f"));
        Assert.True(IsAcross("ef", "b"));

        Toggle(diagram, "root");

        Assert.False(IsAcross("ef", "b"));

        bool IsAcross(string link, string node) => Internal.OrthogonalRouter.Crosses(LinkOf(diagram, link).Route, ((DiagramNode)diagram.Find(node)!).Bounds);
    }

    [Fact]
    public void ARouterIsAskedAgainWhenANodeShowsInTheWayOfItsLine()
    {
        var router = new CountingRouter();
        var diagram = new Diagram(Crowding with { Router = router });
        diagram.Add(Node("root", -300, 0));
        diagram.Add(Node("b", 300, 200));
        diagram.Add(Node("e", 80, 200));
        diagram.Add(Node("f", 700, 200));
        diagram.Connect(Link("tb", "root", "b", type: "branch"));
        Toggle(diagram, "root");
        diagram.Connect(Link("ef", "e", "f", type: "line"));
        var count = router.Count;

        Toggle(diagram, "root");

        Assert.Equal(count + 1, router.Count);
    }

    [Theory]
    [InlineData("root")]
    [InlineData("g")]
    public void ALineThatLeavesRoomForANodeThatShowsIsNotDrawnAnew(string closed)
    {
        var diagram = Around(closed);

        Toggle(diagram, closed);

        Assert.Equal("100,25 120,25 120,150 580,150 580,25 600,25", Text(LinkOf(diagram, "ef").Route));
    }

    [Fact]
    public void ALineNearANodeIsDrawnAnewWhenABranchHidesTheNodeOfAFoldedGroup()
    {
        var diagram = Around("g");

        Toggle(diagram, "root");

        Assert.Equal("100,25 600,25", Text(LinkOf(diagram, "ef").Route));
    }

    [Fact]
    public void AHiddenLineRemembersTheLinesOnItWhenItsFoldIsRedone()
    {
        var diagram = new Diagram(Crowding);
        diagram.Add(Node("root", -300, 0));
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 200));
        diagram.Add(Node("c", 0, 100));
        diagram.Add(Node("d", 600, 300));
        diagram.Connect(Link("ta", "root", "a", type: "branch"));
        diagram.Connect(Link("tb", "root", "b", type: "branch"));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("cd", "c", "d"));
        SetRoute(diagram, "cd", Points("100,125 200,125 200,190 560,190 560,325 600,325"));
        var routes = Routes(diagram);

        Toggle(diagram, "root");
        Assert.NotEqual(routes[3], Routes(diagram)[3]);
        diagram.Undo();
        diagram.Redo();
        Toggle(diagram, "root");

        Assert.Equal(routes, Routes(diagram));
    }

    [Fact]
    public void ALineLoadedWithoutARouteToComeBackToRemembersNothing()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var diagram = Crowded(seed);
            Toggle(diagram, "root");
            var loaded = Load(WithoutOpenRoutes(diagram.ToJson()));
            var hidden = loaded.Snapshot.TreesOf(loaded.Index);

            Toggle(loaded, "g2");

            Assert.All(loaded.Snapshot.Links.Where(x => hidden.IsInClosedBranch(x.Id)), static x => Assert.Null(x.OpenRoute));
        }
    }

    [Fact]
    public void AHiddenLineIsReportedOnlyWhenItsRouteChanges()
    {
        var diagram = Hidden();
        var updated = new List<string>();
        diagram.Changed += (_, e) => updated.AddRange(e.Updated);

        Toggle(diagram, "root");
        Toggle(diagram, "root");

        Assert.Equal(["root", "root"], updated);
    }

    [Fact]
    public void AHiddenLineIsSavedWithTheRouteToComeBackTo()
    {
        var diagram = Hidden();
        var routes = Routes(diagram);
        Toggle(diagram, "root");
        Assert.Equal(routes, Routes(diagram));
        Assert.Contains("\"openRoute\":[]", diagram.ToJson(), StringComparison.Ordinal);

        var loaded = Load(diagram.ToJson());

        Assert.Equal(LinkOf(diagram, "ab").OpenRoute!.Route, LinkOf(loaded, "ab").OpenRoute!.Route);
        Assert.Equal(diagram.ToJson(), loaded.ToJson());
        Toggle(loaded, "root");
        Assert.Equal(routes, Routes(loaded));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("g2")]
    public void AnUndoneFoldLeavesNothingToComeBackTo(string? closed)
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var diagram = Crowded(seed);
            if (closed is not null)
            {
                Toggle(diagram, closed);
            }

            var before = Remembering(diagram);
            foreach (var id in (string[])["root", "g1"])
            {
                Toggle(diagram, id);
                diagram.Undo();
                Assert.Equal(before, Remembering(diagram));
            }
        }
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("undone")]
    [InlineData("inside")]
    [InlineData("empty")]
    [InlineData("branch")]
    public void ALineThatGaveWayComesBackWhenSomethingElseOpens(string state)
    {
        var diagram = new Diagram(Crowding);
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("b", 600, 200));
        diagram.Add(Node("c", 0, 100));
        diagram.Add(Node("d", 600, 300));
        foreach (var (i, id) in ((string[])["left", "right"]).Index())
        {
            diagram.Add(Group(id, i * 300, 1000, 140, 110));
            diagram.Add(Node($"{id}0", (i * 300) + 20, 1040, id));
        }

        diagram.Add(Node("stem", 0, 1300));
        diagram.Add(Node("leaf", 200, 1300));
        diagram.Connect(Link("branch", "stem", "leaf", type: "branch"));
        diagram.Connect(Link("ab", "a", "b"));
        var other = state == "branch" ? "stem" : "left";
        if (state == "empty")
        {
            diagram.Delete(["left0"]);
        }

        if (state == "inside")
        {
            diagram.Add(Group("outer", -100, -100, 1000, 1400));
            diagram.SetParent(["g", "b", "c", "d", "left", "right"], "outer");
            Toggle(diagram, "outer");
        }

        var route = Text(LinkOf(diagram, "ab").Route);
        Toggle(diagram, other);
        Toggle(diagram, "g");
        diagram.Connect(Link("cd", "c", "d"));
        Toggle(diagram, "g");
        var moved = Text(LinkOf(diagram, "ab").Route);
        Assert.NotEqual(route, moved);

        diagram.Delete(["cd"]);
        Toggle(diagram, "right");
        if (state is "undone" or "empty")
        {
            diagram.Undo();
        }

        Assert.Equal(moved, Text(LinkOf(diagram, "ab").Route));

        Toggle(diagram, other);
        Assert.Equal(route, Text(LinkOf(diagram, "ab").Route));
        Assert.Null(LinkOf(diagram, "ab").OpenRoute);
    }

    private static Diagram Load(string json, DiagramSchema? schema = null)
    {
        var diagram = new Diagram(schema ?? Crowding) { RouteLimit = TimeSpan.FromMinutes(1) };
        Assert.Empty(diagram.LoadJson(json));
        return diagram;
    }

    private static Diagram Arranged(int seed)
    {
        var numbers = new RandomNumbers(seed + 1);
        var schema = Crowding with { NodeTypes = [new DiagramNodeType { Name = "server", TreeArrangement = new DiagramMindMapLayout() }] };
        var diagram = new Diagram(schema);
        var count = 20 + numbers.Next(20);
        using (diagram.BeginUpdate())
        {
            for (var i = 0; i < count; i++)
            {
                diagram.Add(Node($"n{i}", i * 200, i * 70));
            }

            for (var i = 1; i < count; i++)
            {
                diagram.Connect(Link($"b{i}", $"n{(i - 1) / 3}", $"n{i}", type: "branch"));
            }
        }

        for (var i = 0; i < 12; i++)
        {
            var (source, target) = (numbers.Next(count), numbers.Next(count));
            if (source != target)
            {
                diagram.Connect(Link($"l{i}", $"n{source}", $"n{target}"));
            }
        }

        return diagram;
    }

    private static Diagram Around(string closed)
    {
        var diagram = new Diagram(Crowding);
        diagram.Add(Node("root", 250, 400));
        diagram.Add(Group("g", 230, 60, 140, 100));
        diagram.Add(Node("n", 250, 90, "g"));
        diagram.Add(Node("e", 0, 0));
        diagram.Add(Node("f", 600, 0));
        diagram.Connect(Link("tn", "root", "n", type: "branch"));
        Toggle(diagram, closed);
        diagram.Connect(Link("ef", "e", "f"));
        SetRoute(diagram, "ef", Points("100,25 120,25 120,150 580,150 580,25 600,25"));
        return diagram;
    }

    private static Diagram Hidden()
    {
        var diagram = new Diagram(Crowding);
        diagram.Add(Node("root", -300, 0));
        diagram.Add(Node("a", 0, 0, type: "service"));
        diagram.Add(Node("b", 300, 200, type: "service"));
        diagram.Add(Node("c", 80, -150));
        diagram.Add(Node("d", 180, 350));
        diagram.Connect(Link("ta", "root", "a", type: "branch"));
        diagram.Connect(Link("tb", "root", "b", type: "branch"));
        using (diagram.BeginUpdate())
        {
            diagram.Connect(Link("ab", "a", "b", "bottom", "top"));
            diagram.Connect(Link("ab1", "a", "b", "bottom", "top"));
        }

        return diagram;
    }

    private static Diagram Ends(double x, double y)
    {
        var schema = Crowding with
        {
            LinkTypes =
            [
                .. Crowding.LinkTypes,
                new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved },
                new DiagramLinkType { Name = "wide", StubLength = 60 },
                new DiagramLinkType { Name = "routed", Form = DiagramLineForm.Straight, Router = new CountingRouter() }
            ]
        };
        var diagram = new Diagram(schema);
        diagram.Add(Node("root", -300, 500));
        diagram.Add(Group("g", -20, -40, 140, 110));
        diagram.Add(Node("a", 0, 0, "g", "service"));
        diagram.Add(Node("b", x, y, type: "service"));
        diagram.Connect(Link("ta", "root", "a", type: "branch"));
        diagram.Connect(Link("tb", "root", "b", type: "branch"));
        return diagram;
    }

    private static void ConnectEach(Diagram diagram, string types)
    {
        using (diagram.BeginUpdate())
        {
            foreach (var (i, type) in types.Split(' ').Index())
            {
                diagram.Connect(Link($"ab{i}", "a", "b", type: type));
            }
        }
    }

    private static void Step(Diagram diagram, string step)
    {
        switch (step)
        {
            case "undo":
                diagram.Undo();
                break;
            case "redo":
                diagram.Redo();
                break;
            default:
                Toggle(diagram, step);
                break;
        }
    }

    private static void OpenAll(Diagram diagram)
    {
        foreach (var box in diagram.Snapshot.Nodes.Concat<DiagramBox>(diagram.Snapshot.Groups).Where(static x => x.Collapsed).ToArray())
        {
            Toggle(diagram, box.Id);
        }
    }

    private static void AssertSame(string[] routes, Diagram diagram, string name)
    {
        Assert.True(routes.SequenceEqual(Routes(diagram)), $"{name}: {String.Join(" | ", routes.Zip(Routes(diagram)).Where(static x => x.First != x.Second))}");
        Assert.All(diagram.Snapshot.Links, static x => Assert.Null(x.OpenRoute));
    }

    private static Diagram Crowded(int seed)
    {
        var numbers = new RandomNumbers(seed + 1);
        var diagram = new Diagram(Crowding);
        var (width, height) = (120 + (numbers.Next(5) * 10), 70 + (numbers.Next(4) * 10));
        diagram.Add(Group("g0", -40, -60, (width * 2) + 60, (height * 4) + 80));
        diagram.Add(Group("g1", -20, -40, (width * 2) + 20, (height * 2) + 40, "g0"));
        diagram.Add(Group("g2", (width * 4) - 40, -60, (width * 2) + 60, (height * 4) + 80));
        for (var i = 0; i < 24; i++)
        {
            var (column, row) = (i / 4, i % 4);
            if (numbers.Next(6) == 0)
            {
                continue;
            }

            var group = column switch
            {
                < 2 => row < 2 ? "g1" : "g0",
                > 3 => "g2",
                _ => null
            };
            diagram.Add(Node($"n{i}", (column * width) + (numbers.Next(2) * numbers.Next(2) * 10), row * height, group, numbers.Next(4) == 0 ? "service" : "server"));
        }

        string[] ids = [.. diagram.Snapshot.Nodes.Select(static x => x.Id)];
        diagram.Add(Node("root", width * 2, height * 6));
        for (var i = 0; i < 3; i++)
        {
            var target = ids[numbers.Next(ids.Length)];
            if (diagram.Snapshot.Links.All(x => x.Target.ElementId != target))
            {
                diagram.Connect(Link($"t{i}", "root", target, type: "branch"));
            }
        }

        for (var i = 0; i < 9; i++)
        {
            var (source, target, count) = (ids[numbers.Next(ids.Length)], ids[numbers.Next(ids.Length)], 1 + numbers.Next(2));
            if (source == target)
            {
                continue;
            }

            ConnectTogether(diagram, $"l{i}", source, target, numbers.Next(9) == 0 ? "line" : "arrow", count);
        }

        diagram.ClearHistory();
        return diagram;
    }

    private static Diagram Rearranged(int seed)
    {
        var numbers = new RandomNumbers(seed + 1);
        var diagram = new Diagram(Crowding);
        var (width, height) = (130 + (numbers.Next(6) * 10), 80 + (numbers.Next(6) * 10));
        diagram.Add(Group("g", -50, -50, (width * 4) + 100, (height * 4) + 100));
        diagram.Add(Node("root", -400, 0));
        for (var i = 0; i < 16; i++)
        {
            var (row, column) = Math.DivRem(i, 4);
            diagram.Add(Node($"n{i}", column * width, row * height, "g"));
        }

        for (var i = 0; i < 3; i++)
        {
            diagram.Connect(Link($"t{i}", "root", $"n{numbers.Next(16)}", type: "branch"));
        }

        for (var i = 0; i < 6; i++)
        {
            var (source, target, count) = (numbers.Next(16), numbers.Next(16), 1 + (numbers.Next(3) / 2));
            if (source != target)
            {
                ConnectTogether(diagram, $"l{i}", $"n{source}", $"n{target}", "arrow", count);
                diagram.Move([$"n{numbers.Next(16)}"], new DiagramPoint((numbers.Next(5) - 2) * 10, (numbers.Next(3) - 1) * 10));
            }
        }

        diagram.ClearHistory();
        return diagram;
    }

    private static Diagram OnEachOther(int seed)
    {
        var diagram = Crowded(seed);
        var links = diagram.Snapshot.Links.Where(static x => x.Type == "arrow").ToArray();
        diagram.Delete([.. links.Select(static x => x.Id)]);
        foreach (var link in links.DistinctBy(static x => x.Source.ElementId.CompareTo(x.Target.ElementId, StringComparison.Ordinal) < 0 ? (x.Source, x.Target) : (x.Target, x.Source)))
        {
            var alone = new Diagram(Crowding);
            Assert.Empty(alone.LoadJson(diagram.ToJson()));
            alone.Delete([.. alone.Snapshot.Links.Where(static x => x.Type == "arrow").Select(static x => x.Id)]);
            alone.Connect(Link(link.Id, link.Source.ElementId, link.Target.ElementId));
            diagram.Connect(Link(link.Id, link.Source.ElementId, link.Target.ElementId));
            SetRoute(diagram, link.Id, LinkOf(alone, link.Id).Route);
        }

        diagram.ClearHistory();
        return diagram;
    }

    private static void ConnectTogether(Diagram diagram, string id, string source, string target, string type, int count)
    {
        using (diagram.BeginUpdate())
        {
            for (var i = 0; i < count; i++)
            {
                diagram.Connect(Link($"{id}{i}", source, target, type: type));
            }
        }
    }

    private static string[] Remembering(Diagram diagram) => [.. diagram.Snapshot.Links.Where(static x => x.OpenRoute is not null).Select(static x => x.Id)];

    private static DiagramLink LinkOf(Diagram diagram, string id) => (DiagramLink)diagram.Find(id)!;

    private static string[] Routes(Diagram diagram) => Routes(diagram.Snapshot);

    private static string[] Routes(DiagramSnapshot snapshot) => [.. snapshot.Links.Select(static x => $"{x.Id} {Text(x.Route)}")];

    private static void Toggle(Diagram diagram, string id)
    {
        var box = (DiagramBox)diagram.Find(id)!;
        diagram.Replace(box with { Collapsed = !box.Collapsed });
    }
}
