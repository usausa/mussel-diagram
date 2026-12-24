namespace MusselDiagram;

using System.Collections.Immutable;
using System.Globalization;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class ManualRouteTests
{
    private const string Square = "100,25 200,25 200,225 300,225";

    private const string Steps = "50,50 50,100 200,100 200,150 350,150 350,200";

    private static readonly DiagramWriteOptions Skip = new() { History = DiagramHistoryMode.Skip };

    private static readonly DiagramSchema HandSchema = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "ellipse", Look = new DiagramLook { Shape = DiagramShape.Ellipse } },
            new DiagramNodeType { Name = "named", Slots = [new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.Below }], Ports = [new DiagramPortDefinition { Id = "low", Side = DiagramSide.Bottom }] }
        ],
        GroupTypes = [new DiagramGroupType { Name = "vpc", Collapsible = true }, .. Schema.GroupTypes.Skip(1)],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "data" }, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved }]
    };

    [Theory]
    [InlineData(Square, "b", 50, 30, "100,25 200,25 200,255 350,255")]
    [InlineData(Square, "a", 0, 20, "100,45 200,45 200,225 300,225")]
    [InlineData(Square, "a", -40, 0, "60,25 200,25 200,225 300,225")]
    [InlineData(Square, "b", -90, 0, "100,25 200,25 200,225 210,225")]
    [InlineData(Square, "b", -210, 0, "100,25 200,25 200,225 190,225")]
    [InlineData(Square, "b", -240, 0, "100,25 200,25 200,225 160,225")]
    [InlineData(Steps, "a", 20, 10, "70,60 70,100 200,100 200,150 350,150 350,200")]
    [InlineData(Steps, "a", 0, 40, "50,90 50,100 200,100 200,150 350,150 350,200")]
    [InlineData(Steps, "a", 0, 160, "50,160 50,100 200,100 200,150 350,150 350,200")]
    [InlineData(Steps, "b", 0, 100, "50,50 50,100 200,100 200,150 350,150 350,300")]
    [InlineData("100,25 350,25 350,200", "b", 40, 0, "100,25 390,25 390,200")]
    [InlineData("100,25 350,25 350,200", "b", 0, -165, "100,25 350,25 350,35")]
    public void OnlyTheLineAtTheElementThatMovesFollowsIt(string route, string id, double x, double y, string expected)
    {
        var diagram = Handmade(route);

        diagram.Move([id], new DiagramPoint(x, y));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData(Square, "b", -91, 0, "100,25 214,25 214,200")]
    [InlineData(Square, "b", -105, 0, "100,25 200,25 200,200")]
    [InlineData(Square, "b", -209, 0, "100,25 186,25 186,200")]
    [InlineData(Square, "a", 110, 0, "200,50 200,225 300,225")]
    [InlineData(Steps, "a", 0, 41, "100,86 200,86 200,150 350,150 350,200")]
    [InlineData(Steps, "a", 150, 125, "250,150 350,150 350,200")]
    [InlineData(Steps, "a", 200, 130, "300,150 350,150 350,200")]
    [InlineData(Steps, "a", 200, 160, "250,160 250,100 200,100 200,150 350,150 350,200")]
    [InlineData(Steps, "a", 0, 159, "50,159 50,100 200,100 200,150 350,150 350,200")]
    [InlineData(Steps, "b", 0, -60, "50,50 50,100 200,100 200,150 300,150")]
    [InlineData(Steps, "b", -230, -60, "50,50 50,100 200,100 200,150 170,150")]
    [InlineData(Steps, "b", -198, -60, "50,50 50,100 197,100 197,140")]
    [InlineData("100,25 350,25 350,200", "b", 0, -166, "100,39 300,39")]
    public void ALineThatTheElementReachesIsTakenAway(string route, string id, double x, double y, string expected)
    {
        var diagram = Handmade(route);

        diagram.Move([id], new DiagramPoint(x, y));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("arrow", 200, Square, "130,65 230,65 230,265 330,265")]
    [InlineData("arrow", 0, "100,25 300,25", "130,65 330,65")]
    [InlineData("arrow", 200, "100,25 150,25 150,-300 350,-300 350,200", "130,65 180,65 180,-260 380,-260 380,240")]
    [InlineData("line", 200, "100,25 200,25 331.25,200", "130,65 230,65 361.25,240")]
    public void TheWholeRouteMovesWhenBothElementsMoveTogether(string type, double y, string route, string expected)
    {
        var diagram = Handmade(route, y: y, type: type);

        diagram.Move(["a", "b"], new DiagramPoint(30, 40));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData(100, 50, 30, 41, "130,65 200,65 200,266 330,266")]
    [InlineData(110, 50, 30, 40, "130,65 200,65 200,265 330,265")]
    [InlineData(100, 60, 30, 40, "130,65 200,65 200,270 330,270")]
    public void TheMiddleOfTheRouteStaysWhenTheElementsMoveInDifferentWays(double width, double height, double x, double y, string expected)
    {
        var diagram = Handmade(Square);

        using (diagram.BeginUpdate())
        {
            diagram.Move(["a"], new DiagramPoint(30, 40));
            diagram.Resize("b", new DiagramRect(300 + x, 200 + y, width, height));
        }

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("100,25 300,25", 300, 0, 0, 10, "100,25 300,25")]
    [InlineData("100,25 300,25", 300, 0, 0, 30, "100,35 300,35")]
    [InlineData("100,25 300,25", 300, 0, 0, 40, "100,45 300,45")]
    [InlineData("100,25 300,25", 300, 0, 0, -40, "100,5 300,5")]
    [InlineData("100,25 300,25", 300, 0, -199, 0, "100,25 101,25")]
    [InlineData("100,25 300,25", 300, 0, -401, 0, "0,25 -1,25")]
    [InlineData("100,25 300,25", 300, 0, -500, 0, "0,25 -100,25")]
    [InlineData("50,50 50,200", 0, 200, 60, 0, "65,50 65,200")]
    [InlineData("50,50 50,200", 0, 200, 0, -149, "50,50 50,51")]
    [InlineData("50,50 50,200", 0, 200, 0, -251, "50,0 50,-1")]
    [InlineData("50,50 50,200", 0, 200, 0, -500, "50,0 50,-250")]
    public void ASingleLineStaysStraightWhileBothElementsCanTakeIt(string route, double left, double top, double x, double y, string expected)
    {
        var diagram = Handmade(route, left, top);

        diagram.Move(["b"], new DiagramPoint(x, y));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("100,25 300,25", 300, 0, 0, 41)]
    [InlineData("100,25 300,25", 300, 0, -200, 0)]
    [InlineData("100,25 300,25", 300, 0, -400, 0)]
    [InlineData("50,50 50,200", 0, 200, 91, 0)]
    [InlineData("50,50 50,200", 0, 200, 0, -150)]
    [InlineData("50,50 50,200", 0, 200, 0, -250)]
    public void ASingleLineThatTheElementsCannotShareIsRoutedAgain(string route, double left, double top, double x, double y)
    {
        var diagram = Handmade(route, left, top);

        diagram.Move(["b"], new DiagramPoint(x, y));

        AssertAutomatic(diagram);
    }

    [Theory]
    [InlineData(Square, 0, 0, 100, 100, "100,50 200,50 200,225 300,225")]
    [InlineData(Square, 0, 0, 120, 50, "120,25 200,25 200,225 300,225")]
    [InlineData(Square, 0, 0, 100, 8, "100,4 200,4 200,225 300,225")]
    [InlineData(Square, -50, -50, 150, 100, "100,0 200,0 200,225 300,225")]
    [InlineData("100,45 200,45 200,225 300,225", 0, 0, 100, 20, "100,15 200,15 200,225 300,225")]
    [InlineData("100,5 200,5 200,225 300,225", 0, 0, 100, 20, "100,5 200,5 200,225 300,225")]
    [InlineData(Steps, 0, 0, 50, 50, "25,50 25,100 200,100 200,150 350,150 350,200")]
    [InlineData(Steps, 10, 0, 100, 60, "60,60 60,100 200,100 200,150 350,150 350,200")]
    public void TheLineKeepsItsPlaceOnTheSideOfAnElementThatIsResized(string route, double x, double y, double width, double height, string expected)
    {
        var diagram = Handmade(route);

        diagram.Resize("a", new DiagramRect(x, y, width, height));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData(50, 30, "100,25 200,25 200,255 350,255")]
    [InlineData(-90, 0, "100,25 200,25 200,225 210,225")]
    [InlineData(-91, 0, "100,25 199,25 199,225 209,225")]
    [InlineData(-105, 0, "100,25 185,25 185,225 195,225")]
    [InlineData(-180, 0, "100,25 110,25 110,225 120,225")]
    public void TheLineBeforeAPortGoesAheadOfThePort(double x, double y, string expected)
    {
        var diagram = Ported("out", "in", Square);

        diagram.Move(["b"], new DiagramPoint(x, y));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void ARouteWithoutRoomBetweenTwoPortsIsRoutedAgain()
    {
        var diagram = Ported("out", "in", Square);

        diagram.Move(["b"], new DiagramPoint(-181, 0));

        AssertAutomatic(diagram);
    }

    [Theory]
    [InlineData(DiagramLinkEndSide.Source, "top", Square, "25,0 25,-10 200,-10 200,225 300,225")]
    [InlineData(DiagramLinkEndSide.Source, "bottom", Square, "50,54 50,64 200,64 200,225 300,225")]
    [InlineData(DiagramLinkEndSide.Source, "in", Square, "0,25 -10,25 -10,225 300,225")]
    [InlineData(DiagramLinkEndSide.Source, "bottom", Steps, "50,54 50,100 200,100 200,150 350,150 350,200")]
    [InlineData(DiagramLinkEndSide.Source, "out", Steps, "100,25 110,25 110,100 200,100 200,150 350,150 350,200")]
    [InlineData(DiagramLinkEndSide.Source, "in", Steps, "0,25 -10,25 -10,100 200,100 200,150 350,150 350,200")]
    [InlineData(DiagramLinkEndSide.Target, "top", Square, "100,25 200,25 200,190 325,190 325,200")]
    [InlineData(DiagramLinkEndSide.Target, "in", Steps, "50,50 50,100 200,100 200,150 290,150 290,225 300,225")]
    public void AnEndConnectedToAPortLeavesThePortStraight(DiagramLinkEndSide side, string port, string route, string expected)
    {
        var diagram = Handmade(route, node: "service");

        diagram.Reconnect("l", side, new DiagramLinkEnd(side == DiagramLinkEndSide.Source ? "a" : "b", port));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData(null, 60, "25,0 25,-15 300,-15")]
    [InlineData(null, 70, "25,0 25,-10 300,-10")]
    [InlineData(null, 85, "25,0 25,-10 300,-10")]
    [InlineData("in", 65, "25,0 25,-10 300,-10")]
    public void AnElementGivesWayWhenThePortNeedsRoom(string? port, double y, string expected)
    {
        var diagram = Ported("top", port, "25,0 25,-75 300,-75", -100);

        diagram.Move(["b"], new DiagramPoint(0, y));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData(null, 86)]
    [InlineData("in", 66)]
    public void ARouteIsRoutedAgainWhenTheOtherEndCannotGiveWay(string? port, double y)
    {
        var diagram = Ported("top", port, "25,0 25,-75 300,-75", -100);

        diagram.Move(["b"], new DiagramPoint(0, y));

        AssertAutomatic(diagram);
    }

    [Fact]
    public void ASingleLineBetweenPortsStaysOnlyWhileItIsStraight()
    {
        var diagram = Ported("out", "in", "100,25 300,25", 0);

        diagram.Move(["b"], new DiagramPoint(20, 0));
        Assert.Equal(("100,25 320,25", DiagramRouteState.Manual), Shown(diagram));

        diagram.Move(["b"], new DiagramPoint(0, 1));
        AssertAutomatic(diagram);
    }

    [Theory]
    [InlineData("in", "in")]
    [InlineData("out", "out")]
    [InlineData("in", "out")]
    public void ASingleLineOnlyLeavesPortsThatFaceEachOther(string source, string target)
    {
        var diagram = Ported("out", "in", "100,25 300,25", 0);

        using (diagram.BeginUpdate())
        {
            diagram.Reconnect("l", DiagramLinkEndSide.Source, new DiagramLinkEnd("a", source));
            diagram.Reconnect("l", DiagramLinkEndSide.Target, new DiagramLinkEnd("b", target));
        }

        AssertAutomatic(diagram);
    }

    [Theory]
    [InlineData(Square, "100,25 200,25 200,325 400,325")]
    [InlineData(Steps, "50,50 50,100 200,100 200,150 450,150 450,300")]
    [InlineData("100,45 200,45 200,205 300,205", "100,45 200,45 200,325 400,325")]
    public void ALinkConnectedToAnotherElementEndsInTheMiddleOfItsSide(string route, string expected)
    {
        var diagram = Handmade(route);
        diagram.Add(Node("c", 400, 300));

        diagram.Reconnect("l", DiagramLinkEndSide.Target, new DiagramLinkEnd("c"));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AnEndTakenFromAPortToItsElementStaysWhereItWas()
    {
        var diagram = Ported("top", null, "25,0 25,-50 200,-50 200,225 300,225");

        diagram.Reconnect("l", DiagramLinkEndSide.Source, new DiagramLinkEnd("a"));

        Assert.Equal(("25,0 25,-50 200,-50 200,225 300,225", DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("100,25 200,25 331.25,200", "b", 50, 0, "100,25 200,25 375,200")]
    [InlineData("100,25 200,25 331.25,200", "a", 0, 50, "100,58.33 200,25 331.25,200")]
    [InlineData("100,25 200,25 200,225 300,225", "b", 50, 0, "100,25 200,25 200,225 350,225")]
    [InlineData("100,25 200,25 200,225 300,225", "b", -90, 0, "100,25 200,25 200,225 210,225")]
    [InlineData("100,25 200,25 200,225 300,225", "b", -92, 0, "100,25 200,25 250.75,200")]
    [InlineData("100,25 200,25 200,225 300,225", "b", -150, 0, "100,25 200,25 200,200")]
    [InlineData("100,25 200,25 200,225 300,225", "a", 150, 0, "200,50 200,225 300,225")]
    [InlineData("100,25 200,25 200,225 300,225", "a", 150, 100, "200,150 200,225 300,225")]
    [InlineData("100,25 200,25 200,225 300,225", "a", 220, 100, "252.5,100 200,25 200,225 300,225")]
    [InlineData("100,25 200,25 200,100 200,225 300,225", "b", -150, -130, "100,25 200,25 200,70")]
    public void AStraightLineKeepsTheBendsThatAreOutsideTheElements(string route, string id, double x, double y, string expected)
    {
        var diagram = Handmade(route, type: "line");

        diagram.Move([id], new DiagramPoint(x, y));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("100,25 200,25 331.25,200", "b", -150, -180)]
    [InlineData("100,25 200,25 200,225 300,225", "a", 150, 200)]
    public void AStraightLineWithoutBendsIsRoutedAgain(string route, string id, double x, double y)
    {
        var diagram = Handmade(route, type: "line");

        diagram.Move([id], new DiagramPoint(x, y));

        AssertAutomatic(diagram);
    }

    [Fact]
    public void ALineFromAPortStartsAfterTheBendsThatItsElementCovers()
    {
        var diagram = Ported("out", "in", "100,25 120,25 120,-75 220,-75 220,225 300,225");

        diagram.Move(["a"], new DiagramPoint(170, -100));

        Assert.Equal(("270,-75 280,-75 280,225 300,225", DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("arrow", "600,200 620,200 620,250 450,250 450,300", "600,200 620,200 620,250 460,250 460,300")]
    [InlineData("line", "300,0 300,100 433.33,300", "300,0 300,100 442.22,300")]
    public void BendsInsideAGroupThatHoldsTheOtherEndAreKept(string type, string route, string expected)
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Group("g", 0, 0, 600, 400));
        diagram.Add(Node("n", 400, 300, "g"));
        diagram.Connect(Link("l", "g", "n", type: type) with { Route = Points(route), RouteState = DiagramRouteState.Manual });
        Assert.Equal((route, DiagramRouteState.Manual), Shown(diagram));

        diagram.Move(["n"], new DiagramPoint(10, 0));

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("arrow", "0,0 200,0 200,100 500,100", "100,5 200,5 200,205 300,205")]
    [InlineData("arrow", "100,25 150,25 200,25 200,25 200,120 200,225 300,225", Square)]
    [InlineData("arrow", "100,25 100,25 200,25 200,225 300,225", Square)]
    [InlineData("arrow", "100,25 200,25.005 200,225 300,225", Square)]
    [InlineData("arrow", "100,25 200,25 200,25 300,25", "100,25 200,25 200,205 300,205")]
    [InlineData("arrow", "100,25 200,225 300,225", "95,50 95,225 300,225")]
    [InlineData("arrow", "100,25 300,125 300,225", "100,25 305,25 305,200")]
    [InlineData("arrow", "100,25 200,25 250,225 300,225", "100,25 250,25 250,225 300,225")]
    [InlineData("arrow", "50,50 50,100 350,150 350,200", "50,50 50,150 350,150 350,200")]
    [InlineData("line", "0,0 200,25 0,0", "100,25 200,25 331.25,200")]
    public void ARouteGivenByTheApplicationIsMadeToFit(string type, string route, string expected)
    {
        var diagram = Automatic(type);

        diagram.Replace(LinkOf(diagram) with { Route = Points(route), RouteState = DiagramRouteState.Manual });

        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("arrow", "")]
    [InlineData("arrow", "200,25")]
    [InlineData("arrow", "200,25 200,25")]
    [InlineData("arrow", "100,25 200,25 200,3e12 350,3e12 350,200")]
    [InlineData("line", "100,25 300,225")]
    [InlineData("line", "100,25 200,3e12 331.25,200")]
    [InlineData("curve", "100,25 200,25 200,225 300,225")]
    public void ARouteThatCannotBeUsedIsRoutedAgain(string type, string route)
    {
        var diagram = Automatic(type);

        diagram.Replace(LinkOf(diagram) with { Route = Points(route), RouteState = DiagramRouteState.Manual });

        AssertAutomatic(diagram);
        diagram.Delete(["l"]);
        diagram.Connect(Link("l", "a", "b", type: type) with { Route = Points(route), RouteState = DiagramRouteState.Manual });
        AssertAutomatic(diagram);
    }

    private static Diagram Automatic(string type)
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 200));
        diagram.Connect(Link("l", "a", "b", type: type));
        return diagram;
    }

    [Fact]
    public void AHandmadeRouteGoesBackToTheAutomaticOneWithoutItsMark()
    {
        var diagram = Handmade(Square);

        diagram.Replace(LinkOf(diagram) with { Route = [], RouteState = default });
        AssertAutomatic(diagram);

        diagram.Undo();
        Assert.Equal((Square, DiagramRouteState.Manual), Shown(diagram));

        diagram.Replace(LinkOf(diagram) with { RouteState = DiagramRouteState.Routed });
        AssertAutomatic(diagram);

        diagram.Replace(LinkOf(diagram) with { Route = [] });
        AssertAutomatic(diagram);
    }

    [Fact]
    public void AHandmadeRouteLastsUntilTheFormChanges()
    {
        var diagram = Handmade(Square);

        diagram.Replace(LinkOf(diagram) with { Label = "name", Locked = true });
        Assert.Equal((Square, DiagramRouteState.Manual), Shown(diagram));

        diagram.Replace(LinkOf(diagram) with { Type = "data" });
        Assert.Equal((Square, DiagramRouteState.Manual), Shown(diagram));

        diagram.Replace(LinkOf(diagram) with { Look = new DiagramLinkLook { Form = DiagramLineForm.Straight } });
        AssertAutomatic(diagram);

        diagram.Undo();
        diagram.Replace(LinkOf(diagram) with { Type = "line" });
        AssertAutomatic(diagram);

        diagram.Undo();
        diagram.Replace(LinkOf(diagram) with { Type = "line", Route = Points("100,25 200,25 331.25,200") });
        Assert.Equal(("100,25 200,25 331.25,200", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void NodesInTheWayDoNotChangeAHandmadeRoute()
    {
        var diagram = Handmade(Square);

        diagram.Add(Node("c", 150, 100));
        diagram.Move(["c"], new DiagramPoint(10, 10));
        diagram.Delete(["c"]);

        Assert.Equal((Square, DiagramRouteState.Manual), Shown(diagram));
        Assert.Equal(1, diagram.Snapshot.ManualLinks);
    }

    [Fact]
    public void TheRouterOfTheApplicationIsNotAskedForAHandmadeRoute()
    {
        var router = new CountingRouter();
        var diagram = new Diagram(HandSchema with { Router = router });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 200));

        diagram.Connect(Link("l", "a", "b") with { Route = Points(Square), RouteState = DiagramRouteState.Manual });
        diagram.Move(["a"], new DiagramPoint(0, 10));
        diagram.Add(Node("c", 150, 100));
        Assert.Equal(0, router.Count);

        diagram.Replace(LinkOf(diagram) with { Route = [], RouteState = default });
        Assert.Equal(1, router.Count);
    }

    [Fact]
    public void AnEndStaysOnTheOutlineWhenTheShapeChanges()
    {
        var diagram = Handmade("100,10 200,10 200,225 300,225");

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Type = "ellipse" });
        Assert.Equal(("90,10 200,10 200,225 300,225", DiagramRouteState.Manual), Shown(diagram));

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Type = "server" });
        Assert.Equal(("100,10 200,10 200,225 300,225", DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData(null, "50,73 50,100 200,100 200,225 300,225", "50,50 50,75 200,75 200,225 300,225")]
    [InlineData("low", "50,50 50,100 200,100 200,225 300,225", "50,50 50,75 200,75 200,225 300,225")]
    public void AnEndLeavesPastTheNameWhenThereIsRoom(string? port, string expected, string near)
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0, type: "named") with { Label = "name" });
        diagram.Add(Node("b", 300, 200));
        diagram.Connect(Link("l", "a", "b", port) with { Route = Points("50,50 50,100 200,100 200,225 300,225"), RouteState = DiagramRouteState.Manual });

        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);
        Assert.Equal((expected, DiagramRouteState.Manual), Shown(diagram));

        diagram.Replace(LinkOf(diagram) with { Route = Points("50,50 50,75 200,75 200,225 300,225") });
        Assert.Equal((near, DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void TheLineBeforeAPortGoesPastTheName()
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0, type: "named") with { Label = "name" });
        diagram.Add(Node("b", 300, 200));
        diagram.Connect(Link("l", "a", "b", "low") with { Route = Points("50,50 50,100 200,100 200,225 300,225"), RouteState = DiagramRouteState.Manual });
        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

        diagram.Move(["a"], new DiagramPoint(0, 45));

        Assert.Equal(("50,95 50,128 200,128 200,225 300,225", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AStraightLineLeavesPastTheName()
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0, type: "named") with { Label = "name" });
        diagram.Add(Node("b", 300, 200));
        diagram.Connect(Link("l", "a", "b", type: "line") with { Route = Points("50,50 50,100 300,225"), RouteState = DiagramRouteState.Manual });
        Assert.Equal(("50,50 50,100 300,204.17", DiagramRouteState.Manual), Shown(diagram));

        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

        Assert.Equal(("50,73 50,100 300,204.17", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void MeasuringANameDoesNotMakeADiagramWithAHandmadeRouteModified()
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0, type: "named") with { Label = "name" });
        diagram.Add(Node("b", 300, 200));
        diagram.Connect(Link("l", "a", "b") with { Route = Points("50,50 50,100 200,100 200,225 300,225"), RouteState = DiagramRouteState.Manual });
        diagram.MarkSaved();
        diagram.Move(["b"], new DiagramPoint(0, 40));

        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);
        Assert.Equal(("50,73 50,100 200,100 200,265 300,265", DiagramRouteState.Manual), Shown(diagram));
        diagram.Undo();

        Assert.Equal(("50,73 50,100 200,100 200,225 300,225", DiagramRouteState.Manual), Shown(diagram));
        Assert.False(diagram.IsModified);
    }

    [Fact]
    public void AHandmadeRouteLeavesTheLinksBesideIt()
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("l", "a", "b"));
        diagram.Connect(Link("m", "a", "b"));
        Assert.Equal(("100,20 300,20", "100,30 300,30"), (Shown(diagram).Route, Shown(diagram, "m").Route));

        diagram.Replace(LinkOf(diagram) with { Route = Points("100,10 300,10"), RouteState = DiagramRouteState.Manual });
        Assert.Equal(("100,10 300,10", "100,25 300,25"), (Shown(diagram).Route, Shown(diagram, "m").Route));

        diagram.Replace(LinkOf(diagram) with { Route = [], RouteState = default });
        Assert.Equal(("100,20 300,20", "100,30 300,30"), (Shown(diagram).Route, Shown(diagram, "m").Route));

        diagram.Undo();
        Assert.Equal(("100,10 300,10", "100,25 300,25"), (Shown(diagram).Route, Shown(diagram, "m").Route));

        diagram.Move(["b"], new DiagramPoint(0, 41));
        Assert.Equal(DiagramRouteState.Routed, Shown(diagram).State);
        Assert.NotEqual(Shown(diagram).Route, Shown(diagram, "m").Route);
    }

    [Fact]
    public void AHandmadeRouteIsSavedWithItsMark()
    {
        var diagram = Handmade(Square);
        diagram.Connect(Link("m", "a", "b"));

        var json = diagram.ToJson();

        Assert.Equal(1, json.Split("\"manual\"").Length - 1);
        var loaded = new Diagram(HandSchema);
        Assert.Empty(loaded.LoadJson(json));
        Assert.Equal((Square, DiagramRouteState.Manual), Shown(loaded));
        Assert.Equal((Shown(diagram, "m"), json), (Shown(loaded, "m"), loaded.ToJson()));
        Assert.False(loaded.IsModified);

        loaded.Replace(LinkOf(loaded) with { Route = Points("100,25 210,25 210,225 300,225") });
        Assert.True(loaded.IsModified);

        loaded.Undo();
        Assert.False(loaded.IsModified);
    }

    [Theory]
    [InlineData("100,0 200,0 200,225 300,225", "100,5 200,5 200,225 300,225", DiagramRouteState.Manual)]
    [InlineData("100,25", null, DiagramRouteState.Routed)]
    public void ASavedRouteIsMadeToFit(string route, string? expected, DiagramRouteState state)
    {
        var json = Handmade(Square).ToJson();
        var points = String.Join(',', Points(route).Select(static x => String.Create(CultureInfo.InvariantCulture, $"[{x.X},{x.Y}]")));
        var start = json.IndexOf("\"route\"", StringComparison.Ordinal);
        var end = json.IndexOf("\"manual\"", start, StringComparison.Ordinal);
        var loaded = new Diagram(HandSchema);

        Assert.Empty(loaded.LoadJson($"{json[..start]}\"route\":[{points}],{json[end..]}"));

        Assert.Equal(state, Shown(loaded).State);
        if (expected is null)
        {
            AssertAutomatic(loaded);
        }
        else
        {
            Assert.Equal(expected, Shown(loaded).Route);
        }
    }

    [Fact]
    public void APastedRouteMovesWithItsElements()
    {
        var diagram = Handmade(Square);
        var content = Clipboard.Copy(diagram.Snapshot, diagram.Index, ["a", "b"])!;

        var (pasted, reason) = Clipboard.Paste(diagram.Snapshot, diagram.Index, content, new DiagramPoint(20, 30));

        Assert.Null(reason);
        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            foreach (var element in pasted!.Elements)
            {
                editor.Add(element);
            }
        });
        Assert.Equal(("120,55 220,55 220,255 320,255", DiagramRouteState.Manual), Shown(diagram, pasted!.IdMap["l"]));
        Assert.Equal((Square, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("arrow", "arrow", Square, 150, 100, "100,25 200,25 200,100", "200,150 200,225 300,225")]
    [InlineData("arrow", "data", Square, 150, -10, "100,25 150,25", "200,40 200,225 300,225")]
    [InlineData("arrow", "arrow", Square, 150, 45, "100,25 200,25 200,45", "200,95 200,225 300,225")]
    [InlineData("arrow", "arrow", Steps, 230, 130, "50,50 50,100 200,100 200,150 230,150", "330,150 350,150 350,200")]
    [InlineData("line", "line", "100,25 200,25 200,225 300,225", 150, 100, "100,25 200,25 200,100", "200,150 200,225 300,225")]
    public void ANodeOnAHandmadeRouteDividesIt(string type, string rest, string route, double x, double y, string before, string after)
    {
        var diagram = Handmade(route, type: type);

        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            editor.Add(Node("c", x, y));
            editor.Split("l", new DiagramLinkEnd("c"), Link("r", "c", "b", type: rest));
        });

        Assert.Equal((before, DiagramRouteState.Manual), Shown(diagram));
        Assert.Equal((after, DiagramRouteState.Manual), Shown(diagram, "r"));
        Assert.Equal(("c", "c"), (LinkOf(diagram).Target.ElementId, LinkOf(diagram, "r").Source.ElementId));
        diagram.Undo();
        Assert.Equal((route, DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("arrow", "arrow", false, DiagramRouteState.Routed, DiagramRouteState.Routed)]
    [InlineData("arrow", "line", true, DiagramRouteState.Manual, DiagramRouteState.Routed)]
    public void ThePartsOfADividedLinkAreHandmadeOnlyWithTheForm(string type, string rest, bool handmade, DiagramRouteState first, DiagramRouteState second)
    {
        var diagram = handmade ? Handmade(Square, type: type) : Automatic(type);

        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            editor.Add(Node("c", 150, 100));
            editor.Split("l", new DiagramLinkEnd("c"), Link("r", "c", "b", type: rest));
        });

        Assert.Equal((first, second), (Shown(diagram).State, Shown(diagram, "r").State));
        Assert.Equal(("c", "c"), (LinkOf(diagram).Target.ElementId, LinkOf(diagram, "r").Source.ElementId));
    }

    [Fact]
    public void UndoPutsAHandmadeRouteBackExactly()
    {
        var diagram = Handmade("100,45 200,45 200,205 300,205");
        diagram.ClearHistory();

        diagram.Move(["a"], new DiagramPoint(110, 0));
        diagram.Resize("b", new DiagramRect(300, 200, 100, 10));
        diagram.Move(["a", "b"], new DiagramPoint(7, 3));
        diagram.Replace(LinkOf(diagram) with { Route = [], RouteState = default });
        var last = Shown(diagram);
        diagram.Undo();
        Assert.Equal(("207,53 207,208 307,208", DiagramRouteState.Manual), Shown(diagram));
        diagram.Undo();
        Assert.Equal(("200,50 200,205 300,205", DiagramRouteState.Manual), Shown(diagram));
        diagram.Undo();
        Assert.Equal(("200,50 200,205 300,205", DiagramRouteState.Manual), Shown(diagram));
        diagram.Undo();
        Assert.Equal(("100,45 200,45 200,205 300,205", DiagramRouteState.Manual), Shown(diagram));
        Assert.False(diagram.CanUndo);

        diagram.Redo();
        diagram.Redo();
        diagram.Redo();
        Assert.Equal(("207,53 207,208 307,208", DiagramRouteState.Manual), Shown(diagram));
        diagram.Redo();
        Assert.Equal(last, Shown(diagram));
    }

    [Fact]
    public void AnUndoAfterASkippedChangeStillPutsAHandmadeRouteBack()
    {
        var diagram = Automatic("arrow");
        diagram.ClearHistory();
        diagram.Replace(LinkOf(diagram) with { Route = Points(Square), RouteState = DiagramRouteState.Manual });
        diagram.Replace(LinkOf(diagram) with { Route = Points("100,25 150,25 150,225 300,225") });
        diagram.Move(["b"], new DiagramPoint(0, 30));
        diagram.Replace(LinkOf(diagram) with { Label = "name" }, Skip);

        diagram.Undo();
        Assert.Equal(("100,25 150,25 150,225 300,225", DiagramRouteState.Manual), Shown(diagram));
        diagram.Undo();
        Assert.Equal((Square, DiagramRouteState.Manual), Shown(diagram));
        diagram.Undo();
        AssertAutomatic(diagram);
        Assert.False(diagram.CanUndo);

        diagram.Redo();
        Assert.Equal((Square, DiagramRouteState.Manual), Shown(diagram));
        diagram.Redo();
        diagram.Redo();
        Assert.Equal(("100,25 150,25 150,255 300,255", DiagramRouteState.Manual), Shown(diagram));
        Assert.Equal("name", LinkOf(diagram).Label);
    }

    [Fact]
    public void AnUndoFitsTheRouteToAnElementMovedInASkippedChange()
    {
        var diagram = Handmade(Square);
        diagram.ClearHistory();
        diagram.Move(["b"], new DiagramPoint(0, 30));
        diagram.Move(["a"], new DiagramPoint(0, 100), Skip);

        diagram.Undo();

        Assert.Equal(("100,105 200,105 200,225 300,225", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AStepOfAHandmadeRouteIsDroppedWhenASkippedChangeMadeItAutomatic()
    {
        var diagram = Handmade(Square);
        diagram.ClearHistory();
        diagram.Replace(LinkOf(diagram) with { Route = Points("100,25 150,25 150,225 300,225") });

        diagram.Replace(LinkOf(diagram) with { Route = [], RouteState = default }, Skip);

        Assert.False(diagram.CanUndo);
        AssertAutomatic(diagram);
    }

    [Fact]
    public void AStepWithOtherChangesLeavesARouteThatASkippedChangeMadeAutomatic()
    {
        var diagram = Handmade(Square);
        diagram.ClearHistory();
        diagram.Replace(LinkOf(diagram) with { Route = Points("100,25 150,25 150,225 300,225"), Label = "name" });
        diagram.Replace(LinkOf(diagram) with { Route = [], RouteState = default }, Skip);

        diagram.Undo();

        Assert.Null(LinkOf(diagram).Label);
        AssertAutomatic(diagram);
    }

    [Fact]
    public void FoldingAGroupKeepsTheHandmadeRoute()
    {
        var diagram = Folded("600,25 550,25 550,175 200,175");
        Assert.Equal(("600,25 550,25 550,20 400,20", DiagramRouteState.Manual), Shown(diagram));
        var json = diagram.ToJson();

        var loaded = new Diagram(HandSchema);
        Assert.Empty(loaded.LoadJson(json));
        Assert.Equal(("600,25 550,25 550,20 400,20", DiagramRouteState.Manual), Shown(loaded));
        Assert.Equal(json, loaded.ToJson());

        foreach (var each in new[] { diagram, loaded })
        {
            each.Replace((DiagramGroup)each.Find("g")! with { Collapsed = false });
            Assert.Equal(("600,25 550,25 550,175 200,175", DiagramRouteState.Manual), Shown(each));
        }

        diagram.Undo();
        Assert.Equal(("600,25 550,25 550,20 400,20", DiagramRouteState.Manual), Shown(diagram));
        diagram.Undo();
        Assert.Equal(("600,25 550,25 550,175 200,175", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AHandmadeRouteOfAFoldedGroupFollowsItsElements()
    {
        var diagram = Folded("600,25 550,25 550,175 200,175");

        diagram.Move(["o"], new DiagramPoint(20, 60));
        Assert.Equal("620,85 550,85 550,20 400,20", Shown(diagram).Route);
        diagram.Move(["g"], new DiagramPoint(0, 10));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });

        Assert.Equal(("620,85 550,85 550,185 200,185", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AHandmadeRouteOfAFoldedGroupIsCopiedAsItIsWhenOpen()
    {
        var diagram = Folded("600,25 550,25 550,175 200,175");
        var content = Clipboard.Copy(diagram.Snapshot, diagram.Index, ["g", "o"])!;
        var (pasted, _) = Clipboard.Paste(diagram.Snapshot, diagram.Index, content, new DiagramPoint(0, 1000));
        diagram.Write(null, DiagramChangeOrigin.User, editor =>
        {
            foreach (var element in pasted!.Elements)
            {
                editor.Add(element);
            }
        });
        Assert.Equal("600,1025 550,1025 550,1020 400,1020", Shown(diagram, pasted!.IdMap["l"]).Route);

        diagram.Replace((DiagramGroup)diagram.Find(pasted.IdMap["g"])! with { Collapsed = false });

        Assert.Equal(("600,1025 550,1025 550,1175 200,1175", DiagramRouteState.Manual), Shown(diagram, pasted.IdMap["l"]));
    }

    [Fact]
    public void AHandmadeRouteInsideAFoldedGroupIsHiddenAsItIs()
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Group("g", 0, 0, 600, 400));
        diagram.Add(Node("a", 20, 50, "g"));
        diagram.Add(Node("b", 320, 250, "g"));
        diagram.Connect(Link("l", "a", "b") with { Route = Points("120,75 220,75 220,275 320,275"), RouteState = DiagramRouteState.Manual });

        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        diagram.Move(["g"], new DiagramPoint(100, 0));
        Assert.Equal(("220,75 320,75 320,275 420,275", DiagramRouteState.Manual), Shown(diagram));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });

        Assert.Equal(("220,75 320,75 320,275 420,275", DiagramRouteState.Manual), Shown(diagram));
    }

    [Theory]
    [InlineData("o", "n", "600,15 550,15 550,175 200,175", "600,15 550,15 550,20 400,20", "600,15 550,15 550,20 450,20", "600,15 550,15 550,205 200,205")]
    [InlineData("n", "o", "200,175 550,175 550,15 600,15", "400,20 550,20 550,15 600,15", "450,20 550,20 550,15 600,15", "200,205 550,205 550,15 600,15")]
    public void AHandmadeRouteFollowsTheFoldedGroupAndTheElementInside(string source, string target, string route, string folded, string resized, string moved)
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("n", 100, 150, "g"));
        diagram.Add(Node("o", 600, 0));
        diagram.Connect(Link("l", source, target) with { Route = Points(route), RouteState = DiagramRouteState.Manual });
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        Assert.Equal((folded, DiagramRouteState.Manual), Shown(diagram));

        diagram.Resize("g", new DiagramRect(0, 0, 450, 300));
        Assert.Equal((resized, DiagramRouteState.Manual), Shown(diagram));
        diagram.Move(["n"], new DiagramPoint(0, 30));
        Assert.Equal((resized, DiagramRouteState.Manual), Shown(diagram));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });

        Assert.Equal((moved, DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AHandmadeRouteBetweenTwoFoldedGroupsRunsBetweenThem()
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("n", 100, 150, "g"));
        diagram.Add(Group("h", 600, 100, 400, 300));
        diagram.Add(Node("p", 700, 300, "h"));
        diagram.Connect(Link("l", "n", "p") with { Route = Points("200,175 500,175 500,325 700,325"), RouteState = DiagramRouteState.Manual });

        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        diagram.Replace((DiagramGroup)diagram.Find("h")! with { Collapsed = true });
        Assert.Equal(("400,20 500,20 500,120 600,120", DiagramRouteState.Manual), Shown(diagram));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });
        diagram.Replace((DiagramGroup)diagram.Find("h")! with { Collapsed = false });

        Assert.Equal(("200,175 500,175 500,325 700,325", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AHandmadeRouteHiddenByItsTreeEndsAtTheGroupThatFoldedInTheMeantime()
    {
        const string route = "600,25 550,25 550,175 200,175";
        var diagram = new Diagram(HandSchema with { LinkTypes = [.. HandSchema.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }] });
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("n", 100, 150, "g"));
        diagram.Add(Node("o", 600, 0));
        diagram.Add(Node("r", 600, 200));
        diagram.Connect(Link("t", "r", "o", type: "branch"));
        diagram.Connect(Link("l", "o", "n") with { Route = Points(route), RouteState = DiagramRouteState.Manual });

        diagram.Replace((DiagramNode)diagram.Find("r")! with { Collapsed = true });
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        Assert.Equal((route, DiagramRouteState.Manual), Shown(diagram));
        diagram.Replace((DiagramNode)diagram.Find("r")! with { Collapsed = false });
        Assert.Equal(("600,25 550,25 550,20 400,20", DiagramRouteState.Manual), Shown(diagram));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });

        Assert.Equal((route, DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AHandmadeRouteToAFoldedGroupFollowsItsElementsWhileItIsHidden()
    {
        var diagram = new Diagram(HandSchema with { LinkTypes = [.. HandSchema.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }] });
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("o", 600, 0));
        diagram.Add(Node("r", 600, 200));
        diagram.Connect(Link("t", "r", "o", type: "branch"));
        diagram.Connect(Link("l", "o", "g") with { Route = Points("600,25 550,25 550,175 400,175"), RouteState = DiagramRouteState.Manual });
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        Assert.Equal(("600,25 550,25 550,23.33 400,23.33", DiagramRouteState.Manual), Shown(diagram));

        diagram.Replace((DiagramNode)diagram.Find("r")! with { Collapsed = true });
        diagram.Move(["o"], new DiagramPoint(20, 60));
        diagram.Replace((DiagramNode)diagram.Find("r")! with { Collapsed = false });
        Assert.Equal(("620,85 550,85 550,23.33 400,23.33", DiagramRouteState.Manual), Shown(diagram));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });

        Assert.Equal(("620,85 550,85 550,175 400,175", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AStraightRouteThatItsHiddenElementCannotTakeAnymoreIsRoutedToTheFoldedGroup()
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("n", 100, 50, "g"));
        diagram.Add(Node("o", 600, 20));
        diagram.Connect(Link("l", "o", "n") with { Route = Points("600,60 200,60"), RouteState = DiagramRouteState.Manual });
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        Assert.Equal(("600,35 400,35", DiagramRouteState.Manual), Shown(diagram));

        diagram.Move(["n"], new DiagramPoint(0, 100));

        Assert.Equal(("600,30 400,30", DiagramRouteState.Routed), Shown(diagram));
    }

    [Fact]
    public void AFoldedLinkDoesNotRunThroughItsElement()
    {
        var diagram = Folded("600,25 550,25 550,175 200,175", 430);
        Assert.Equal(("430,20 400,20", DiagramRouteState.Manual), Shown(diagram));

        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });

        Assert.Equal(("530,25 550,25 550,175 200,175", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public void AFoldedLinkWhoseHandmadeRouteCannotBeShownIsSimple()
    {
        var diagram = Folded("600,24.07 380,20 187.1,150", type: "line");
        Assert.Equal(("600,24.44 400,22.22", DiagramRouteState.Manual), Shown(diagram));

        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });

        Assert.Equal(("600,24.07 380,20 187.1,150", DiagramRouteState.Manual), Shown(diagram));
    }

    [Fact]
    public async Task ALayoutRoutesTheLinksOfTheElementsItMoves()
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 200));
        diagram.Add(Node("c", 600, 0));
        diagram.Add(Node("d", 900, 200));
        diagram.Connect(Link("l", "a", "b") with { Route = Points(Square), RouteState = DiagramRouteState.Manual });
        diagram.Connect(Link("m", "c", "d") with { Route = Points("700,25 800,25 800,225 900,225"), RouteState = DiagramRouteState.Manual });
        diagram.Connect(Link("n", "b", "c") with { Route = Points("400,225 500,225 500,25 600,25"), RouteState = DiagramRouteState.Manual });
        diagram.Connect(Link("k", "c", "a") with { Route = Points("600,15 350,15 350,35 100,35"), RouteState = DiagramRouteState.Manual });
        var layout = new FixedLayout([("a", 0, 0), ("b", 300, 200), ("c", 610, 10), ("d", 910, 210)]);

        await diagram.ArrangeAsync(layout, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal((Square, DiagramRouteState.Manual), Shown(diagram));
        Assert.All(["m", "n", "k"], x => Assert.Equal(DiagramRouteState.Routed, Shown(diagram, x).State));
        Assert.Equal(1, diagram.Snapshot.ManualLinks);
        diagram.Undo();
        Assert.Equal(("700,25 800,25 800,225 900,225", DiagramRouteState.Manual), Shown(diagram, "m"));
        Assert.Equal(4, diagram.Snapshot.ManualLinks);

        diagram.Move(["a"], new DiagramPoint(0, 10));
        Assert.Equal(("100,35 200,35 200,225 300,225", DiagramRouteState.Manual), Shown(diagram));
    }

    private static Diagram Folded(string route, double x = 600, string type = "arrow")
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Group("g", 0, 0, 400, 300));
        diagram.Add(Node("n", 100, 150, "g"));
        diagram.Add(Node("o", 600, 0));
        diagram.Connect(Link("l", "o", "n", type: type) with { Route = Points(route), RouteState = DiagramRouteState.Manual });
        Assert.Equal((route, DiagramRouteState.Manual), Shown(diagram));
        diagram.Move(["o"], new DiagramPoint(x - 600, 0));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        return diagram;
    }

    private static Diagram Handmade(string route, double x = 300, double y = 200, string type = "arrow", string node = "server")
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0, type: node));
        diagram.Add(Node("b", x, y, type: node));
        diagram.Connect(Link("l", "a", "b", type: type) with { Route = Points(route), RouteState = DiagramRouteState.Manual });
        Assert.Equal((route, DiagramRouteState.Manual), Shown(diagram));
        return diagram;
    }

    private static Diagram Ported(string? source, string? target, string route, double y = 200)
    {
        var diagram = new Diagram(HandSchema);
        diagram.Add(Node("a", 0, 0, type: "service"));
        diagram.Add(Node("b", 300, y, type: "service"));
        diagram.Connect(Link("l", "a", "b", source, target) with { Route = Points(route), RouteState = DiagramRouteState.Manual });
        Assert.Equal((route, DiagramRouteState.Manual), Shown(diagram));
        return diagram;
    }

    private static void AssertAutomatic(Diagram diagram)
    {
        var plain = new Diagram(diagram.Schema);
        plain.Add(diagram.Find("a")!);
        plain.Add(diagram.Find("b")!);
        plain.Connect(LinkOf(diagram) with { Route = [], RouteState = default });
        Assert.Equal(DiagramRouteState.Routed, Shown(plain).State);
        Assert.Equal(Shown(plain), Shown(diagram));
    }

    private static DiagramLink LinkOf(Diagram diagram, string id = "l") => (DiagramLink)diagram.Find(id)!;

    private static (string Route, DiagramRouteState State) Shown(Diagram diagram, string id = "l")
    {
        var link = LinkOf(diagram, id);
        return (Text(link.Route), link.RouteState);
    }

    private sealed class FixedLayout(ImmutableArray<(string Id, double X, double Y)> places) : IDiagramLayout
    {
        public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new DiagramLayoutResult { Positions = ImmutableDictionary.CreateRange(StringComparer.Ordinal, places.Select(static x => new KeyValuePair<string, DiagramPoint>(x.Id, new DiagramPoint(x.X, x.Y)))) });
    }
}
