namespace MusselDiagram;

using static MusselDiagram.TestDiagrams;

public sealed class SelfLinkTests
{
    private static readonly DiagramSchema SelfSchema = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "ellipse", Look = new DiagramLook { Shape = DiagramShape.Ellipse } },
            new DiagramNodeType { Name = "gate", Ports = [Port("right", DiagramSide.Right, 0.5), Port("top", DiagramSide.Top, 0.8), Port("low", DiagramSide.Right, 0.9)] },
            new DiagramNodeType { Name = "above", Slots = [new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.Above, Width = 120 }] }
        ],
        GroupTypes = [new DiagramGroupType { Name = "vpc", Collapsible = true }],
        LinkTypes =
        [
            new DiagramLinkType { Name = "arrow", AllowSelf = true },
            new DiagramLinkType { Name = "line", Form = DiagramLineForm.Straight, AllowSelf = true },
            new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved, AllowSelf = true },
            new DiagramLinkType { Name = "short", StubLength = 5, AllowSelf = true }
        ]
    };

    [Theory]
    [InlineData("arrow", "62.5,0 62.5,-20 120,-20 120,12.5 100,12.5")]
    [InlineData("line", "62.5,0 62.5,-20 120,-20 120,12.5 100,12.5")]
    [InlineData("curve", "62.5,0 62.5,-52.29 166.88,12.5 100,12.5")]
    [InlineData("short", "62.5,0 62.5,-5 105,-5 105,12.5 100,12.5")]
    public void ALinkToItsOwnElementGoesAroundTheCorner(string type, string expected)
    {
        var diagram = Box();

        diagram.Connect(Link("1", "a", "a", type: type));

        Assert.Equal([expected], Routes(diagram));
        Assert.Equal(DiagramRouteState.Routed, ((DiagramLink)diagram.Find("1")!).RouteState);
    }

    [Fact]
    public void EachLinkToItsOwnElementTakesTheNextCorner()
    {
        var diagram = Box();

        for (var i = 1; i <= 6; i++)
        {
            diagram.Connect(Link($"{i}", "a", "a"));
        }

        string[] expected =
        [
            "62.5,0 62.5,-20 120,-20 120,12.5 100,12.5",
            "100,37.5 120,37.5 120,70 62.5,70 62.5,50",
            "37.5,50 37.5,70 -20,70 -20,37.5 0,37.5",
            "0,12.5 -20,12.5 -20,-20 37.5,-20 37.5,0",
            "56.25,0 56.25,-30 130,-30 130,18.75 100,18.75",
            "100,31.25 130,31.25 130,80 56.25,80 56.25,50"
        ];
        Assert.Equal(expected, Routes(diagram));

        diagram.Delete(["1"]);

        Assert.Equal(expected[..^1], Routes(diagram));

        diagram.Undo();

        Assert.Equal(expected, Routes(diagram));
    }

    [Fact]
    public void TheNextLapLeavesRoomForTheLabels()
    {
        var diagram = Box();

        for (var i = 1; i <= 5; i++)
        {
            diagram.Connect(Link($"{i}", "a", "a") with { Label = "名前" });
        }

        Assert.Equal("56.25,0 56.25,-40.4 140.4,-40.4 140.4,18.75 100,18.75", Routes(diagram)[^1]);
    }

    [Fact]
    public void TheHighestLabelDecidesTheRoomOfTheNextLap()
    {
        var diagram = Box();

        for (var i = 1; i <= 5; i++)
        {
            diagram.Connect(Link($"{i}", "a", "a") with { Label = i == 2 ? "名前" : null });
        }

        Assert.Equal("56.25,0 56.25,-40.4 140.4,-40.4 140.4,18.75 100,18.75", Routes(diagram)[^1]);
    }

    [Fact]
    public void ACornerWithAnotherNodeIsLeftOut()
    {
        var diagram = Box();
        diagram.Connect(Link("1", "a", "a"));
        diagram.Connect(Link("2", "a", "a"));
        var free = Routes(diagram);

        diagram.Add(Node("b", 110, -60));

        Assert.Equal([free[1], "37.5,50 37.5,70 -20,70 -20,37.5 0,37.5"], Routes(diagram));

        diagram.Move(["b"], new DiagramPoint(0, 100));

        Assert.Equal([free[0], "37.5,50 37.5,70 -20,70 -20,37.5 0,37.5"], Routes(diagram));

        diagram.Undo();
        diagram.Undo();

        Assert.Equal(free, Routes(diagram));
    }

    [Fact]
    public void AllCornersAreUsedInTurnWhenNoneIsFree()
    {
        var diagram = Box();
        diagram.Add(Node("top", 0, -60));
        diagram.Add(Node("bottom", 0, 60));

        diagram.Connect(Link("1", "a", "a"));
        diagram.Connect(Link("2", "a", "a"));

        Assert.Equal(["62.5,0 62.5,-20 120,-20 120,12.5 100,12.5", "100,37.5 120,37.5 120,70 62.5,70 62.5,50"], Routes(diagram));
    }

    [Theory]
    [InlineData("right", null, "100,25 120,25 120,-20 62.5,-20 62.5,0")]
    [InlineData(null, "right", "62.5,0 62.5,-20 120,-20 120,25 100,25")]
    [InlineData("low", null, "100,45 120,45 120,70 62.5,70 62.5,50")]
    [InlineData(null, "low", "62.5,50 62.5,70 120,70 120,45 100,45")]
    [InlineData("top", null, "80,0 80,-20 120,-20 120,12.5 100,12.5")]
    [InlineData(null, "top", "100,12.5 120,12.5 120,-20 80,-20 80,0")]
    public void ALinkWithOnePortGoesAroundTheNearerCorner(string? source, string? target, string expected)
    {
        var diagram = Box("gate");

        diagram.Connect(Link("1", "a", "a", source, target));

        Assert.Equal([expected], Routes(diagram));
    }

    [Fact]
    public void LinksWithTheSamePortGoAroundBothCornersBesideIt()
    {
        var diagram = Box("gate");

        for (var i = 1; i <= 3; i++)
        {
            diagram.Connect(Link($"{i}", "a", "a", "right"));
        }

        Assert.Equal(
            ["100,25 120,25 120,-20 62.5,-20 62.5,0", "100,25 120,25 120,70 62.5,70 62.5,50", "100,25 130,25 130,-30 56.25,-30 56.25,0"],
            Routes(diagram));
    }

    [Fact]
    public void LinksBetweenTwoPortsOfOneElementRunInParallel()
    {
        var diagram = Box("gate");
        diagram.Connect(Link("1", "a", "a", "top", "right"));
        var single = Routes(diagram)[0];

        diagram.Connect(Link("2", "a", "a", "right", "top"));

        Assert.Equal("80,0 80,-20 120,-20 120,25 100,25", single);
        Assert.Equal(["80,0 80,-10 75,-10 75,-30 130,-30 130,30 110,30 110,25 100,25", "100,25 110,25 110,20 120,20 120,-20 85,-20 85,-10 80,-10 80,0"], Routes(diagram));
    }

    [Fact]
    public void TheLineStaysOutsideTheName()
    {
        var diagram = Box("above");
        diagram.Connect(Link("1", "a", "a"));

        diagram.Fit([new("a", "label", new DiagramSize(80, 15))]);

        Assert.Equal(["62.5,-23 62.5,-43 120,-43 120,12.5 100,12.5"], Routes(diagram));
    }

    [Fact]
    public void TheLineOfAnEllipseStartsOnItsOutline()
    {
        var diagram = Box("ellipse");

        diagram.Connect(Link("1", "a", "a"));

        Assert.Equal(["62.5,0.79 62.5,-20 120,-20 120,12.5 93.3,12.5"], Routes(diagram));
    }

    [Fact]
    public void TheLineOfAFoldedGroupGoesAroundItsHeader()
    {
        var diagram = new Diagram(SelfSchema);
        diagram.Add(Group("group", 0, 0, 200, 300));
        diagram.Connect(Link("1", "group", "group"));
        Assert.Equal(["150,0 150,-20 220,-20 220,100 200,100"], Routes(diagram));

        diagram.Replace((DiagramGroup)diagram.Find("group")! with { Collapsed = true });

        Assert.Equal(["110,0 110,-20 220,-20 220,10 200,10"], Routes(diagram));
    }

    [Fact]
    public void TheRouterOfTheApplicationIsNotAsked()
    {
        var router = new CountingRouter();
        var diagram = new Diagram(SelfSchema with { Router = router });
        diagram.Add(Node("a", 0, 0));

        diagram.Connect(Link("1", "a", "a"));
        diagram.Move(["a"], new DiagramPoint(10, 0));

        Assert.Equal(["72.5,0 72.5,-20 130,-20 130,12.5 110,12.5"], Routes(diagram));
        Assert.Equal(0, router.Count);
    }

    [Fact]
    public void ASavedRouteIsReplacedByTheLoop()
    {
        const string text =
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [{ "id": "a", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 }],
              "links": [
                { "id": "1", "type": "arrow", "source": { "element": "a" }, "target": { "element": "a" }, "route": [[50, 0], [50, 0]] },
                { "id": "2", "type": "arrow", "source": { "element": "a" }, "target": { "element": "a" }, "route": [[100, 37.5], [140, 37.5], [140, 90], [62.5, 90], [62.5, 50]] }
              ]
            }
            """;
        var diagram = new Diagram(SelfSchema);

        diagram.LoadJson(text);

        Assert.Equal(["62.5,0 62.5,-20 120,-20 120,12.5 100,12.5", "100,37.5 140,37.5 140,90 62.5,90 62.5,50"], Routes(diagram));
    }

    private static DiagramPortDefinition Port(string id, DiagramSide side, double ratio) => new() { Id = id, Side = side, Ratio = ratio };

    private static Diagram Box(string type = "server")
    {
        var diagram = new Diagram(SelfSchema);
        diagram.Add(Node("a", 0, 0, type: type) with { Label = "a" });
        return diagram;
    }

    private static string[] Routes(Diagram diagram) => [.. diagram.Snapshot.Links.Select(static x => Text(x.Route))];
}
