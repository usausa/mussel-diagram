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

        diagram.Connect(Link("ab", "a", "b"));
        diagram.Connect(Link("ba", "b", "a"));
        diagram.Connect(Link("cd", "c", "d"));
        diagram.Connect(Link("dc", "d", "c"));

        Assert.Equal([new DiagramPoint(100, along), new DiagramPoint(300, along)], Route(diagram, "ab"));
        Assert.Equal([new DiagramPoint(300, along), new DiagramPoint(100, along)], Route(diagram, "ba"));
        Assert.Equal([new DiagramPoint(along, 100), new DiagramPoint(along, 300)], Route(diagram, "cd"));
        Assert.Equal([new DiagramPoint(along, 300), new DiagramPoint(along, 100)], Route(diagram, "dc"));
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

        diagram.Connect(Link("ar", "a", "right"));
        diagram.Connect(Link("ra", "right", "a"));
        diagram.Connect(Link("ab", "a", "below"));
        diagram.Connect(Link("ba", "below", "a"));

        Assert.All(["ar", "ra"], x => Assert.Equal((new DiagramPoint(100, 30), new DiagramPoint(100, 30)), Ends(diagram, x)));
        Assert.All(["ab", "ba"], x => Assert.Equal((new DiagramPoint(30, 50), new DiagramPoint(30, 50)), Ends(diagram, x)));
    }

    [Fact]
    public void AnEndGoesWhereThePortOfTheOtherEndPoints()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("s", 0, 0, type: "service"));
        diagram.Add(Node("b", 300, -17));
        diagram.Add(Node("c", 300, -25));

        diagram.Connect(Link("facing", "s", "b", "out"));
        diagram.Connect(Link("away", "s", "b", "top"));
        diagram.Connect(Link("past", "c", "s", null, "out"));

        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(300, 25)], Route(diagram, "facing"));
        Assert.Equal((new DiagramPoint(25, 0), new DiagramPoint(300, 8)), Ends(diagram, "away"));
        Assert.Equal((new DiagramPoint(300, 0), new DiagramPoint(100, 25)), Ends(diagram, "past"));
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
        var obstacles = diagram.Snapshot.ObstaclesFor(diagram.Index);
        Assert.True(LinkRouting.Avoids(route, start, end, null, obstacles, "a", "b"));
        Assert.False(LinkRouting.Avoids([link.Route[0], link.Route[^1]], start, end, null, obstacles, "a", "b"));
    }

    [Theory]
    [InlineData("server", 100, 41.66667)]
    [InlineData("ellipse", 91.60251, 38.8675)]
    [InlineData("diamond", 80, 35)]
    [InlineData("path", 87.5, 37.5)]
    public void StraightAndCurvedLinksPointAtTheCenterOfTheOtherEnd(string type, double x, double y)
    {
        var diagram = new Diagram(Shapes);
        diagram.Add(Node("a", 0, 0, type: type));
        diagram.Add(Node("b", 300, 100));

        diagram.Connect(Link("line", "a", "b", type: "line"));
        diagram.Connect(Link("curve", "a", "b", type: "curve"));

        Assert.Equal([(x, y), (300, 108.33333)], Route(diagram, "line").Select(Rounded));
        var curve = Route(diagram, "curve").Select(Rounded).ToArray();
        Assert.Equal([(x, y), (300, 108.33333)], [curve[0], curve[^1]]);
        Assert.Equal((true, y, true, 108.33333), (curve[1].X > x, curve[1].Y, curve[2].X < 300, curve[2].Y));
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
                { "id": "b", "type": "server", "x": 300, "y": 15, "width": 100, "height": 50 }
              ],
              "links": [
                { "id": "old", "type": "arrow", "source": { "element": "a" }, "target": { "element": "b" }, "route": [[100, 25], [200, 25], [200, 40], [300, 40]] },
                { "id": "new", "type": "arrow", "source": { "element": "a" }, "target": { "element": "b" }, "route": [[100, 30], [200, 30], [200, 90], [250, 90], [250, 30], [300, 30]] }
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

    private static DiagramNodeType Figure(string name, string? path) => new() { Name = name, Look = new DiagramLook { Shape = DiagramShape.Path, Path = path } };

    private static DiagramNode Box(string id, double x, double y, double width, double height) =>
        new() { Id = id, Type = "server", Bounds = new DiagramRect(x, y, width, height) };

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;

    private static (DiagramPoint Start, DiagramPoint End) Ends(Diagram diagram, string id) => (Route(diagram, id)[0], Route(diagram, id)[^1]);

    private static LinkEndBox End(Diagram diagram, string id) => diagram.Index.EndOf((DiagramBox)diagram.Find(id)!, null);

    private static (double X, double Y) Rounded(DiagramPoint point) => (Math.Round(point.X, 5), Math.Round(point.Y, 5));
}
