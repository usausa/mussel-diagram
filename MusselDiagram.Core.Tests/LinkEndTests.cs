namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class LinkEndTests
{
    private static readonly DiagramSchema Shapes = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "round", Look = new DiagramLook { CornerRadius = 10 } },
            new DiagramNodeType { Name = "ellipse", Look = new DiagramLook { Shape = DiagramShape.Ellipse } },
            new DiagramNodeType { Name = "diamond", Look = new DiagramLook { Shape = DiagramShape.Diamond } },
            Figure("path", "M0.5,0L1,1L0,1Z"),
            Figure("hexagon", "M0.25,0L0.75,0L1,0.5L0.75,1L0.25,1L0,0.5Z")
        ],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved }]
    };

    [Theory]
    [InlineData(10, 0, 25)]
    [InlineData(10, 10, 30)]
    [InlineData(10, 15, 30)]
    [InlineData(0, 15, 32.5)]
    [InlineData(10, 35, 40)]
    [InlineData(10, 37, 43.5)]
    [InlineData(10, 40, 45)]
    [InlineData(10, -15, 20)]
    public void AnOrthogonalLinkIsStraightWhereTheFacingSidesOverlap(double grid, double offset, double along)
    {
        var diagram = new Diagram(Schema with { GridSize = grid });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, offset));
        diagram.Add(Box("c", 0, 0, 50, 100));
        diagram.Add(Box("d", offset, 300, 50, 100));

        Assert.Equal([new DiagramPoint(100, along), new DiagramPoint(300, along)], Alone(diagram, Link("ab", "a", "b")));
        Assert.Equal([new DiagramPoint(300, along), new DiagramPoint(100, along)], Alone(diagram, Link("ba", "b", "a")));
        Assert.Equal([new DiagramPoint(along, 100), new DiagramPoint(along, 300)], Alone(diagram, Link("cd", "c", "d")));
        Assert.Equal([new DiagramPoint(along, 300), new DiagramPoint(along, 100)], Alone(diagram, Link("dc", "d", "c")));
    }

    [Fact]
    public void EndsLeaveTheMiddleOfTheSidesThatOverlapLessThanAMarker()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 41));

        diagram.Connect(Link("ab", "a", "b"));

        Assert.Equal((new DiagramPoint(100, 25), new DiagramPoint(300, 66)), Ends(diagram, "ab"));
    }

    [Fact]
    public void ASmallElementBesideAWideOneIsJoinedAtItsMiddle()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("wide", 0, 0, 1000, 100));
        diagram.Add(Box("small", 903, 200, 48, 48));
        diagram.Add(Box("dot", 40, 200, 6, 6));

        diagram.Connect(Link("down", "wide", "small"));
        diagram.Connect(Link("up", "dot", "wide"));

        Assert.Equal([new DiagramPoint(927, 100), new DiagramPoint(927, 200)], Route(diagram, "down"));
        Assert.Equal([new DiagramPoint(43, 200), new DiagramPoint(43, 100)], Route(diagram, "up"));
    }

    [Fact]
    public void ElementsThatTouchAreJoinedWhereTheyMeet()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("right", 100, 15));
        diagram.Add(Node("below", -35, 50));

        Assert.All([Link("ar", "a", "right"), Link("ra", "right", "a")], x => Assert.Equal([new DiagramPoint(100, 30), new DiagramPoint(100, 30)], Alone(diagram, x)));
        Assert.All([Link("ab", "a", "below"), Link("ba", "below", "a")], x => Assert.Equal([new DiagramPoint(30, 50), new DiagramPoint(30, 50)], Alone(diagram, x)));
    }

    [Fact]
    public void AnEndGoesWhereThePortOfTheOtherEndPoints()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("s", 0, 0, type: "service"));
        diagram.Add(Node("b", 300, -17));
        diagram.Add(Node("c", 300, -25));

        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(300, 25)], Alone(diagram, Link("facing", "s", "b", "out")));
        var away = Alone(diagram, Link("away", "s", "b", "top"));
        Assert.Equal((new DiagramPoint(25, 0), new DiagramPoint(300, 8)), (away[0], away[^1]));
        var past = Alone(diagram, Link("past", "c", "s", null, "out"));
        Assert.Equal((new DiagramPoint(300, 0), new DiagramPoint(100, 25)), (past[0], past[^1]));
    }

    [Fact]
    public void ALinkBetweenAGroupAndWhatIsInItLeavesTheMiddleOfTheSides()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("group", 0, 0, 600, 400));
        diagram.Add(Node("in", 40, 80, "group"));

        diagram.Connect(Link("link", "group", "in"));

        Assert.Equal((new DiagramPoint(0, 200), new DiagramPoint(140, 105)), Ends(diagram, "link"));
    }

    [Theory]
    [InlineData("ellipse", 98.98979)]
    [InlineData("diamond", 90)]
    [InlineData("path", 80)]
    public void AnOrthogonalLinkStopsAtTheOutlineAndTurnsOutsideTheBounds(string type, double x)
    {
        var diagram = new Diagram(Shapes);
        diagram.Add(Node("a", 0, 0, type: type));
        diagram.Add(Node("b", 400, 15));
        diagram.Connect(Link("ab", "a", "b"));

        Assert.Equal([(x, 30), (400, 30)], Route(diagram, "ab").Select(Rounded));

        diagram.Add(Box("wall", 200, -50, 40, 200));
        var route = Route(diagram, "ab");
        Assert.True(route.Length > 2);
        Assert.Equal((x, 30), Rounded(route[0]));
        Assert.Equal((true, 30), (route[1].X >= 120, route[1].Y));

        var link = (DiagramLink)diagram.Find("ab")!;
        var (start, end) = LinkEnds.Anchors(End(diagram, "a"), End(diagram, "b"), DiagramLineForm.Orthogonal, 10);
        var obstacles = diagram.Snapshot.ObstaclesFor(diagram.Index).In(null);
        Assert.True(LinkRouting.Avoids(route, start, end, null, obstacles, "a", "b"));
        Assert.False(LinkRouting.Avoids([link.Route[0], link.Route[^1]], start, end, null, obstacles, "a", "b"));
    }

    [Theory]
    [InlineData("server", 100, 41.66667)]
    [InlineData("round", 99.8675, 41.6225)]
    [InlineData("ellipse", 91.60251, 38.8675)]
    [InlineData("diamond", 80, 35)]
    [InlineData("path", 87.5, 37.5)]
    public void StraightAndCurvedLinksPointAtTheCenterOfTheOtherEnd(string type, double x, double y)
    {
        var diagram = new Diagram(Shapes);
        diagram.Add(Node("a", 0, 0, type: type));
        diagram.Add(Node("b", 300, 100));

        Assert.Equal([(x, y), (300, 108.33333)], Alone(diagram, Link("line", "a", "b", type: "line")).Select(Rounded));
        var curve = Alone(diagram, Link("curve", "a", "b", type: "curve")).Select(Rounded).ToArray();
        Assert.Equal([(x, y), (300, 108.33333)], [curve[0], curve[^1]]);
        Assert.Equal((true, y, true, 108.33333), (curve[1].X > x, curve[1].Y, curve[2].X < 300, curve[2].Y));
    }

    [Theory]
    [InlineData(10, 0, 25, 100)]
    [InlineData(10, 30, 40, 100)]
    [InlineData(10, 38, 44, 99.16515)]
    [InlineData(10, 40, 45, 98.66025)]
    [InlineData(10, -40, 5, 98.66025)]
    [InlineData(100, 40, 45, 90)]
    [InlineData(100, -40, 5, 90)]
    [InlineData(0, 40, 45, 100)]
    [InlineData(-10, 40, 45, 100)]
    [InlineData(Double.NaN, 40, 45, 100)]
    [InlineData(Double.PositiveInfinity, 40, 45, 100)]
    public void AnOrthogonalLinkGoesInToTheRoundedCorners(double radius, double offset, double along, double depth)
    {
        var diagram = new Diagram(Schema with { GridSize = 0, NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "round", Look = new DiagramLook { CornerRadius = radius } }] });
        diagram.Add(Node("a", 0, 0, type: "round"));
        diagram.Add(Node("right", 300, offset));
        diagram.Add(Node("left", -300, offset));
        diagram.Add(Box("b", 1000, 0, 50, 100) with { Type = "round" });
        diagram.Add(Box("bottom", 1000 + offset, 300, 50, 100));
        diagram.Add(Box("top", 1000 + offset, -300, 50, 100));

        diagram.Connect(Link("ar", "a", "right"));
        diagram.Connect(Link("al", "a", "left"));
        diagram.Connect(Link("bb", "b", "bottom"));
        diagram.Connect(Link("bt", "b", "top"));

        Assert.Equal([(depth, along), (300, along)], Route(diagram, "ar").Select(Rounded));
        Assert.Equal([(Math.Round(100 - depth, 5), along), (-200, along)], Route(diagram, "al").Select(Rounded));
        Assert.Equal([(1000 + along, depth), (1000 + along, 300)], Route(diagram, "bb").Select(Rounded));
        Assert.Equal([(1000 + along, Math.Round(100 - depth, 5)), (1000 + along, -200)], Route(diagram, "bt").Select(Rounded));
    }

    [Theory]
    [InlineData(10, 2, 1, 96, 48)]
    [InlineData(10, -2, 1, 4, 48)]
    [InlineData(10, 2, -1, 96, 2)]
    [InlineData(10, -2, -1, 4, 2)]
    [InlineData(100, 2, 1, 90, 45)]
    [InlineData(100, 1, 0, 100, 25)]
    [InlineData(10, 4, 1, 100, 37.5)]
    [InlineData(10, 1, 2, 62.5, 50)]
    [InlineData(0, 2, 1, 100, 50)]
    [InlineData(Double.NaN, 2, 1, 100, 50)]
    public void AStraightLinkStopsAtTheRoundedCorner(double radius, double dx, double dy, double x, double y)
    {
        var diagram = new Diagram(Schema with { NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "round", Look = new DiagramLook { CornerRadius = radius } }] });
        diagram.Add(Node("a", 0, 0, type: "round"));
        diagram.Add(Node("b", 200 * dx, 200 * dy));

        diagram.Connect(Link("ab", "a", "b", type: "line"));

        Assert.Equal((x, y), Rounded(Route(diagram, "ab")[0]));
    }

    [Theory]
    [InlineData(54.05, 54.21, 124.31499999999998, 124.68299999999999)]
    [InlineData(101.41, 66.65, 233.243, 153.29500000000002)]
    public void AStraightLinkThroughTheCornerOfAPlainRectangleStopsThere(double width, double height, double x, double y)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Box("a", 0, 0, width, height));
        diagram.Add(Box("b", x, y, width, height));

        diagram.Connect(Link("ab", "a", "b", type: "line"));

        Assert.Equal([(width, height), Rounded(new DiagramPoint(x, y))], Route(diagram, "ab").Select(Rounded));
    }

    [Theory]
    [InlineData(DiagramShape.Ellipse, null)]
    [InlineData(DiagramShape.Diamond, null)]
    [InlineData(DiagramShape.Path, "M0.5,0L1,1H0Z")]
    [InlineData(DiagramShape.Path, null)]
    public void OtherShapesHaveNoCornerRadius(DiagramShape shape, string? path)
    {
        var look = new DiagramLook { Shape = shape, Path = path };
        var diagram = new Diagram(Schema with { NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "plain", Look = look }, new DiagramNodeType { Name = "round", Look = look with { CornerRadius = 20 } }] });
        diagram.Add(Node("a", 0, 0, type: "plain"));
        diagram.Add(Node("b", 400, 40));
        diagram.Add(Node("c", 400, 140));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("line", "a", "c", type: "line"));
        var (route, line) = (Route(diagram, "ab"), Route(diagram, "line"));

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Type = "round" });

        Assert.Equal(route.AsEnumerable(), Route(diagram, "ab"));
        Assert.Equal(line.AsEnumerable(), Route(diagram, "line"));
        Assert.Equal(0, End(diagram, "a").Radius);
    }

    [Fact]
    public void ALinkFromTheMiddleOfASideStartsAtTheOutlineOfAPath()
    {
        var schema = Shapes with { NodeTypes = [.. Shapes.NodeTypes, Figure("root", "M0.5,0L1,1L0,1Z") with { TreeArrangement = new DiagramTreeLayout { Direction = DiagramLayoutDirection.Right } }], LinkTypes = [.. Shapes.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }] };
        var diagram = new Diagram(schema);
        diagram.Add(Node("a", 0, 0, type: "path"));
        diagram.Add(Node("b", 400, 100, type: "path"));
        diagram.Add(Node("c", -60, 400, type: "path"));
        diagram.Add(Node("root", 0, 1000, type: "root"));
        diagram.Add(Node("child", 300, 1300, type: "path"));

        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("ca", "c", "a"));
        diagram.Connect(Link("branch", "root", "child", type: "branch"));

        Assert.Equal((new DiagramPoint(75, 25), new DiagramPoint(425, 125)), Ends(diagram, "ab"));
        Assert.Equal([new DiagramPoint(20, 430), new DiagramPoint(20, 50)], Route(diagram, "ca"));
        var root = ((DiagramBox)diagram.Find("root")!).Bounds;
        var child = ((DiagramBox)diagram.Find("child")!).Bounds;
        Assert.Equal((root.Center with { X = root.X + 75 }, child.Center with { X = child.X + 25 }), Ends(diagram, "branch"));
    }

    [Theory]
    [InlineData("M0.5,0L1,1H0Z", 10, 60)]
    [InlineData("M0.5,0L1,1H0Z", 40, 90)]
    [InlineData("M0,0L1,1H0Z", 10, 20)]
    [InlineData("M0,0L1,1H0Z", 25, 50)]
    [InlineData("M0,0L1,1H0Z", 40, 80)]
    [InlineData("M0,0H1L0.6,0.5L1,1H0Z", 25, 60)]
    [InlineData("M0,0H1L0.3,0.5L1,1H0Z", 25, 100)]
    [InlineData("M0,0H1L0.3,0.5L1,1H0Z", 15, 58)]
    [InlineData("M0.3,0H0V1H0.3", 25, 100)]
    [InlineData("M0.4,0A0.5,0.5 0 0 1 0.4,1Z", 25, 90)]
    [InlineData("M0,0H1V1H0ZM0.7,0V1", 25, 100)]
    [InlineData("M0.2,0.2H0.8V0.8H0.2Z", 25, 80)]
    [InlineData("M0,0.4H1V1H0Z", 10, 100)]
    [InlineData("M-0.5,0H1.5V1H-0.5Z", 25, 100)]
    [InlineData("L1,1", 25, 100)]
    [InlineData(null, 25, 100)]
    public void ALinkGoesInToThePathButNotPastTheDiagonals(string? path, double along, double x)
    {
        var diagram = new Diagram(Schema with { NodeTypes = [.. Schema.NodeTypes, Figure("path", path)] });
        diagram.Add(Node("a", 0, 0, type: "path"));
        diagram.Add(Box("b", 300, along - 10, 100, 20));

        diagram.Connect(Link("ab", "a", "b"));

        Assert.Equal([(x, along), (300, along)], Route(diagram, "ab").Select(Rounded));
    }

    [Theory]
    [InlineData(-300, 0, 10, 25)]
    [InlineData(300, 0, 70, 25)]
    [InlineData(0, -300, 50, 10)]
    [InlineData(0, 300, 50, 30)]
    public void EverySideOfAPathHasItsOwnDepth(double x, double y, double startX, double startY)
    {
        var diagram = new Diagram(Schema with { NodeTypes = [.. Schema.NodeTypes, Figure("path", "M0.1,0.2H0.7V0.6H0.1Z")] });
        diagram.Add(Node("a", 0, 0, type: "path"));
        diagram.Add(Node("b", x, y));

        diagram.Connect(Link("ab", "a", "b"));

        Assert.Equal((startX, startY), Rounded(Route(diagram, "ab")[0]));
    }

    [Theory]
    [InlineData("M0,0H1L0.6,0.5L1,1H0Z", 60)]
    [InlineData("M0,0H1L0.3,0.5L1,1H0Z", 100)]
    [InlineData("M-0.5,0H1.5V1H-0.5Z", 100)]
    [InlineData("M0.2,0.2H0.8V0.8H0.2ZM0.3,0.3H0.7V0.7H0.3Z", 80)]
    [InlineData("M0.3,0.3H0.7V0.7H0.3ZM0.2,0.2H0.8V0.8H0.2Z", 80)]
    [InlineData("M0,0L1,1H0Z", 50)]
    [InlineData(null, 100)]
    public void AStraightLinkStopsAtTheFarthestOutlineFromTheCenter(string? path, double x)
    {
        var diagram = new Diagram(Schema with { NodeTypes = [.. Schema.NodeTypes, Figure("path", path)] });
        diagram.Add(Node("a", 0, 0, type: "path"));
        diagram.Add(Node("b", 300, 0));

        diagram.Connect(Link("ab", "a", "b", type: "line"));

        Assert.Equal((x, 25), Rounded(Route(diagram, "ab")[0]));
    }

    [Fact]
    public void AStraightLinkPointsAtThePortOfTheOtherEnd()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("s", 300, 100, type: "service"));
        diagram.Add(Group("group", -50, -75, 200, 200));

        diagram.Connect(Link("port", "a", "s", null, "in", "line"));
        diagram.Connect(Link("same", "group", "a", type: "line"));

        Assert.Equal([new DiagramPoint(100, 45), new DiagramPoint(300, 125)], Route(diagram, "port"));
        Assert.Equal([new DiagramPoint(150, 25), new DiagramPoint(100, 25)], Route(diagram, "same"));
    }

    [Fact]
    public void SavedRoutesThatEndElsewhereAreRoutedAgainOnLoad()
    {
        var diagram = new Diagram(Schema);

        var issues = diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [
                { "id": "a", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 },
                { "id": "b", "type": "server", "x": 300, "y": 15, "width": 100, "height": 50 },
                { "id": "c", "type": "server", "x": 0, "y": 200, "width": 100, "height": 50 },
                { "id": "d", "type": "server", "x": 300, "y": 215, "width": 100, "height": 50 }
              ],
              "links": [
                { "id": "old", "type": "arrow", "source": { "element": "a" }, "target": { "element": "b" }, "route": [[100, 25], [200, 25], [200, 40], [300, 40]] },
                { "id": "new", "type": "arrow", "source": { "element": "c" }, "target": { "element": "d" }, "route": [[100, 230], [200, 230], [200, 290], [250, 290], [250, 230], [300, 230]] }
              ]
            }
            """);

        Assert.Empty(issues);
        Assert.Equal([new DiagramPoint(100, 30), new DiagramPoint(300, 30)], Route(diagram, "old"));
        Assert.Equal(6, Route(diagram, "new").Length);
    }

    [Fact]
    public void ATypeWithAnotherShapeMovesTheEnds()
    {
        var diagram = new Diagram(Shapes);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 15));
        diagram.Connect(Link("ab", "a", "b"));

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Type = "diamond" });

        Assert.Equal([new DiagramPoint(90, 30), new DiagramPoint(400, 30)], Route(diagram, "ab"));

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Type = "path" });
        Assert.Equal([new DiagramPoint(80, 30), new DiagramPoint(400, 30)], Route(diagram, "ab"));

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Type = "hexagon" });
        Assert.Equal([new DiagramPoint(95, 30), new DiagramPoint(400, 30)], Route(diagram, "ab"));
    }

    [Fact]
    public void ATypeWithAnotherCornerRadiusMovesTheEnds()
    {
        var diagram = new Diagram(Schema with { NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "round", Look = new DiagramLook { CornerRadius = 25 } }] });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 40));
        diagram.Connect(Link("ab", "a", "b"));
        Assert.Equal([new DiagramPoint(100, 45), new DiagramPoint(400, 45)], Route(diagram, "ab"));

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Type = "round" });

        Assert.Equal([new DiagramPoint(90, 45), new DiagramPoint(400, 45)], Route(diagram, "ab"));
    }

    [Fact]
    public void AGroupAndAPresetGiveTheirPathToTheEnds()
    {
        var diagram = new Diagram(Schema with
        {
            NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "preset", Look = new DiagramLook { Preset = "cut" } }],
            GroupTypes = [new DiagramGroupType { Name = "frame", Collapsible = true, Padding = new DiagramThickness(0, 40, 0, 0), Look = new DiagramLook { Shape = DiagramShape.Path, Path = "M0,0H0.5L1,0.5L0.5,1H0Z" } }],
            Presets = [new DiagramPreset { Name = "cut", Look = new DiagramLook { Shape = DiagramShape.Path, Path = "M0.2,0H1V1H0.2Z" } }]
        });
        var frame = new DiagramGroup { Id = "frame", Type = "frame", Bounds = new DiagramRect(0, 0, 400, 200) };
        diagram.Add(frame);
        diagram.Add(Box("b", 600, 0, 100, 20) with { Type = "preset" });
        diagram.Connect(Link("link", "frame", "b"));

        Assert.Equal([(220, 10), (620, 10)], Route(diagram, "link").Select(Rounded));

        diagram.Replace(frame with { Collapsed = true });
        Assert.Equal([(400, 10), (620, 10)], Route(diagram, "link").Select(Rounded));
    }

    [Fact]
    public void AGroupAndAPresetGiveTheirCornersToTheEnds()
    {
        var diagram = new Diagram(Schema with
        {
            NodeTypes =
            [
                .. Schema.NodeTypes,
                new DiagramNodeType { Name = "preset", Look = new DiagramLook { Preset = "soft" } },
                new DiagramNodeType { Name = "own", Look = new DiagramLook { Preset = "soft", CornerRadius = 5 } }
            ],
            GroupTypes =
            [
                new DiagramGroupType { Name = "frame", Collapsible = true, Padding = new DiagramThickness(0, 40, 0, 0), Look = new DiagramLook { CornerRadius = 100 } },
                new DiagramGroupType { Name = "oval", Collapsible = true, Padding = new DiagramThickness(0, 40, 0, 0), Look = new DiagramLook { Shape = DiagramShape.Ellipse, CornerRadius = 100 } }
            ],
            Presets = [new DiagramPreset { Name = "soft", Look = new DiagramLook { CornerRadius = 20 } }]
        });
        var frame = new DiagramGroup { Id = "frame", Type = "frame", Bounds = new DiagramRect(0, 0, 400, 200) };
        diagram.Add(frame);
        diagram.Add(frame with { Id = "oval", Type = "oval", Bounds = frame.Bounds with { Y = 1000 }, Collapsed = true });
        diagram.Add(Box("b", 600, 0, 100, 20) with { Type = "preset" });
        diagram.Add(Box("c", 600, 1000, 100, 20) with { Type = "own" });
        diagram.Connect(Link("link", "frame", "b"));
        diagram.Connect(Link("folded", "oval", "c"));

        Assert.Equal((20, 5), (End(diagram, "b").Radius, End(diagram, "c").Radius));
        Assert.Equal([(343.58899, 10), (600, 10)], Route(diagram, "link").Select(Rounded));
        Assert.Equal([(400, 1010), (600, 1010)], Route(diagram, "folded").Select(Rounded));

        diagram.Replace(frame with { Collapsed = true });
        Assert.Equal([(397.32051, 10), (600, 10)], Route(diagram, "link").Select(Rounded));
    }

    private static DiagramNodeType Figure(string name, string? path) => new() { Name = name, Look = new DiagramLook { Shape = DiagramShape.Path, Path = path } };

    private static DiagramNode Box(string id, double x, double y, double width, double height) =>
        new() { Id = id, Type = "server", Bounds = new DiagramRect(x, y, width, height) };

    private static ImmutableArray<DiagramPoint> Alone(Diagram diagram, DiagramLink link)
    {
        diagram.Connect(link);
        var route = Route(diagram, link.Id);
        diagram.Delete([link.Id]);
        return route;
    }

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;

    private static (DiagramPoint Start, DiagramPoint End) Ends(Diagram diagram, string id) => (Route(diagram, id)[0], Route(diagram, id)[^1]);

    private static LinkEndBox End(Diagram diagram, string id) => diagram.Index.EndOf((DiagramBox)diagram.Find(id)!, null);

    private static (double X, double Y) Rounded(DiagramPoint point) => (Math.Round(point.X, 5), Math.Round(point.Y, 5));
}
