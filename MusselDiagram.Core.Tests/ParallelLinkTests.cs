namespace MusselDiagram;

using System.Collections.Immutable;

using static MusselDiagram.TestDiagrams;

public sealed class ParallelLinkTests
{
    private static readonly ImmutableArray<DiagramPortDefinition> HubPorts =
        [.. Enum.GetValues<DiagramSide>().SelectMany(static x => new[] { Port($"{x}0", x) with { Ratio = 0.5 }, Port($"{x}1", x) with { Ratio = 0.2 }, Port($"{x}2", x) with { Ratio = 0.8 } })];

    private static readonly DiagramSchema Parallel = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "ellipse", Look = new DiagramLook { Shape = DiagramShape.Ellipse } },
            new DiagramNodeType { Name = "diamond", Look = new DiagramLook { Shape = DiagramShape.Diamond } },
            new DiagramNodeType { Name = "round", Look = new DiagramLook { CornerRadius = 10 } },
            new DiagramNodeType { Name = "gate", Ports = [Port("one", DiagramSide.Left), Port("two", DiagramSide.Left), Port("first", DiagramSide.Right), Port("second", DiagramSide.Right)] },
            new DiagramNodeType { Name = "hub", Ports = HubPorts }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc", Collapsible = true },
            new DiagramGroupType { Name = "zone", Ports = HubPorts },
            new DiagramGroupType { Name = "table", Collapsible = true, Padding = new DiagramThickness(10, 10, 10, 10), Ports = [Port("row", DiagramSide.Left) with { Row = 2 }] }
        ],
        LinkTypes =
        [
            .. Schema.LinkTypes,
            new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved },
            new DiagramLinkType
            {
                Name = "named",
                Slots =
                [
                    new DiagramLinkLabelSlot { Name = "label", Format = new DiagramTextFormat { FontSize = 20 } },
                    new DiagramLinkLabelSlot { Name = "note", DefaultText = "note" },
                    new DiagramLinkLabelSlot { Name = "from", Placement = DiagramLinkLabelPlacement.Source, DefaultText = "beside the source" }
                ]
            }
        ]
    };

    [Theory]
    [InlineData("arrow", 300, 0, "100,20 300,20", "300,30 100,30")]
    [InlineData("arrow", 0, 200, "55,50 55,200", "45,200 45,50")]
    [InlineData("arrow", 300, 200, "55,50 55,125 355,125 355,200", "345,200 345,135 45,135 45,50")]
    [InlineData("arrow", 300, 100, "100,20 205,20 205,120 300,120", "300,130 195,130 195,30 100,30")]
    [InlineData("line", 300, 0, "100,20 300,20", "300,30 100,30")]
    [InlineData("line", 300, 400, "75,50 337.5,400", "325,400 62.5,50")]
    [InlineData("curve", 300, 0, "100,20 200,20 200,20 300,20", "300,30 200,30 200,30 100,30")]
    [InlineData("curve", 0, 200, "55,50 55,125 55,125 55,200", "45,200 45,125 45,125 45,50")]
    public void LinksBetweenTheSameElementsRunInParallel(string type, double x, double y, string first, string second)
    {
        var diagram = Pair(x, y);

        diagram.Connect(Link("1", "a", "b", type: type));
        diagram.Connect(Link("2", "b", "a", type: type));

        Assert.Equal([first, second], Routes(diagram));
    }

    [Fact]
    public void AnOddLinkStaysInTheMiddleWhateverTheForm()
    {
        var diagram = Pair(300, 0);

        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("2", "a", "b", type: "line"));
        diagram.Connect(Link("3", "b", "a"));

        Assert.Equal(["100,15 300,15", "100,25 300,25", "300,35 100,35"], Routes(diagram));
    }

    [Fact]
    public void ASideTooShortForTheLinksNarrowsTheSpaceBetweenThem()
    {
        var diagram = Pair(300, 0);

        for (var i = 0; i < 6; i++)
        {
            diagram.Connect(Link($"{i}", "a", "b"));
        }

        Assert.Equal(["100,5 300,5", "100,13 300,13", "100,21 300,21", "100,29 300,29", "100,37 300,37", "100,45 300,45"], Routes(diagram));
    }

    [Theory]
    [InlineData(DiagramLineForm.Orthogonal)]
    [InlineData(DiagramLineForm.Straight)]
    [InlineData(DiagramLineForm.Curved)]
    public void LinksWithoutAnyRoomAreLaidLikeASingleLink(DiagramLineForm form)
    {
        var diagram = new Diagram(Parallel with { LinkTypes = [new DiagramLinkType { Name = "flat", Form = form, StubLength = 0 }] });
        diagram.Add(Node("a", 0, 0) with { Bounds = new DiagramRect(0, 0, 10, 10) });
        diagram.Add(Node("b", 0, 0) with { Bounds = new DiagramRect(10, 0, 10, 10) });
        diagram.Connect(Link("1", "a", "b", type: "flat"));
        var single = Routes(diagram)[0];

        diagram.Connect(Link("2", "a", "b", type: "flat"));

        Assert.Equal([single, single], Routes(diagram));
    }

    [Theory]
    [InlineData(100, 0, "100,20", "100,30")]
    [InlineData(0, 50, "55,50", "45,50")]
    public void LinksOfTouchingElementsMayHaveNoLength(double x, double y, string first, string second)
    {
        var diagram = new Diagram(Parallel with { LinkTypes = [new DiagramLinkType { Name = "arrow", StubLength = 0 }] });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", x, y));

        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("2", "a", "b"));

        Assert.Equal([first, second], Routes(diagram));
    }

    [Theory]
    [InlineData("ellipse", 3, "95.83,15 300,15")]
    [InlineData("diamond", 3, "80,15 300,15")]
    [InlineData("round", 3, "100,15 300,15")]
    [InlineData("round", 5, "98.66,5 300,5")]
    public void ShiftedEndsStayOnTheOutline(string type, int count, string first)
    {
        var diagram = new Diagram(Parallel);
        diagram.Add(Node("a", 0, 0, type: type));
        diagram.Add(Node("b", 300, 0));

        for (var i = 0; i < count; i++)
        {
            diagram.Connect(Link($"{i}", "a", "b"));
        }

        Assert.Equal(first, Routes(diagram)[0]);
    }

    [Theory]
    [InlineData(300, 0, "arrow", "名前", "100,14.8 300,14.8", "100,35.2 300,35.2")]
    [InlineData(0, 200, "arrow", "名前", "65,50 65,200", "35,50 35,200")]
    [InlineData(0, 200, "arrow", "\u2E80\u2E80", "65,50 65,200", "35,50 35,200")]
    [InlineData(0, 200, "arrow", "plain text", "89,50 89,200", "11,50 11,200")]
    [InlineData(0, 200, "line", "名前", "65,50 65,200", "35,50 35,200")]
    [InlineData(300, 0, "named", null, "100,14.8 300,14.8", "100,35.2 300,35.2")]
    [InlineData(300, 0, "named", "20", "100,5 300,5", "100,45 300,45")]
    public void TheSpaceIsWideEnoughForTheLabelsInTheMiddle(double x, double y, string type, string? label, string first, string second)
    {
        var diagram = Pair(x, y);

        diagram.Connect(Link("1", "a", "b", type: type) with { Label = label });
        diagram.Connect(Link("2", "a", "b", type: type) with { Label = label });

        Assert.Equal([first, second], Routes(diagram));
    }

    [Theory]
    [InlineData(null, "100,7.6 300,7.6", "100,42.4 300,42.4")]
    [InlineData(0, "100,7.6 300,7.6", "100,42.4 300,42.4")]
    [InlineData(1, "100,14.8 300,14.8", "100,35.2 300,35.2")]
    [InlineData(3, "100,7.6 300,7.6", "100,42.4 300,42.4")]
    public void ALabelThatWrapsTakesTheHeightOfItsLines(int? maxLines, string first, string second)
    {
        var diagram = new Diagram(Parallel with { LinkTypes = [new DiagramLinkType { Name = "arrow", Slots = [new DiagramLinkLabelSlot { Name = "label", Width = 30, MaxLines = maxLines }] }] });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));

        diagram.Connect(Link("1", "a", "b") with { Label = "名前名前" });
        diagram.Connect(Link("2", "a", "b") with { Label = "名前名前" });

        Assert.Equal([first, second], Routes(diagram));
    }

    [Theory]
    [InlineData(0, 200, "名前", "62,50 62,200", "38,50 38,200")]
    [InlineData(300, 0, "名\n名", "100,11.2 300,11.2", "100,38.8 300,38.8")]
    public void TheSpaceFollowsALabelThatChanges(double x, double y, string label, string first, string second)
    {
        var diagram = Pair(x, y);
        diagram.Connect(Link("1", "a", "b") with { Label = "名" });
        diagram.Connect(Link("2", "a", "b") with { Label = "名" });

        diagram.Replace((DiagramLink)diagram.Find("2")! with { Label = label });

        Assert.Equal([first, second], Routes(diagram));
    }

    [Fact]
    public void ALabelMovedByHandTakesNoSpace()
    {
        var diagram = Pair(300, 0);
        diagram.Connect(Link("1", "a", "b") with { Label = "name" });
        diagram.Connect(Link("2", "a", "b") with { Label = "name" });
        Assert.Equal(["100,14.8 300,14.8", "100,35.2 300,35.2"], Routes(diagram));

        foreach (var id in new[] { "1", "2" })
        {
            var link = (DiagramLink)diagram.Find(id)!;
            diagram.Replace(link with { LabelPositions = link.LabelPositions.SetItem("label", default) });
        }

        Assert.Equal(["100,20 300,20", "100,30 300,30"], Routes(diagram));
    }

    [Theory]
    [InlineData("arrow", 0, "100,25 120,25 120,20 280,20 280,25 300,25", "100,25 120,25 120,30 280,30 280,25 300,25")]
    [InlineData("arrow", 200, "100,25 120,25 120,20 205,20 205,220 280,220 280,225 300,225", "100,25 120,25 120,30 195,30 195,230 280,230 280,225 300,225")]
    [InlineData("line", 0, "100,25 200,20 300,25", "100,25 200,30 300,25")]
    [InlineData("curve", 0, "100,25 200,18.33 200,18.33 300,25", "100,25 200,31.67 200,31.67 300,25")]
    public void LinksBetweenTheSamePortsPartAfterThePorts(string type, double y, string first, string second)
    {
        var diagram = Pair(300, y, "service");

        diagram.Connect(Link("1", "a", "b", "out", "in", type));
        diagram.Connect(Link("2", "a", "b", "out", "in", type));

        Assert.Equal([first, second], Routes(diagram));
    }

    [Fact]
    public void LinksBetweenTheSamePortsPartWithinAThirdOfAShortDistance()
    {
        var diagram = Pair(130, 0, "service");

        diagram.Connect(Link("1", "a", "b", "out", "in"));
        diagram.Connect(Link("2", "a", "b", "out", "in"));

        Assert.Equal(["100,25 110,25 110,20 120,20 120,25 130,25", "100,25 110,25 110,30 120,30 120,25 130,25"], Routes(diagram));
    }

    [Theory]
    [InlineData("arrow", "100,25 120,25 120,20 300,20", "100,25 120,25 120,30 300,30")]
    [InlineData("line", "100,25 300,21", "100,25 300,29")]
    [InlineData("curve", "100,25 199.89,25 199.85,21 300,21", "100,25 199.89,25 199.85,29 300,29")]
    public void LinksFromTheSamePortSpreadWhereTheyReachTheElement(string type, string first, string second)
    {
        var diagram = Pair(300, 0, "service");

        diagram.Connect(Link("1", "a", "b", "out", type: type));
        diagram.Connect(Link("2", "a", "b", "out", type: type));

        Assert.Equal([first, second], Routes(diagram));
    }

    [Fact]
    public void LinksAtTheirOwnPortsKeepTheirEnds()
    {
        var diagram = Pair(300, 200, "gate");

        diagram.Connect(Link("low", "a", "b", "second", "two"));
        diagram.Connect(Link("high", "a", "b", "first", "one"));

        Assert.Equal(["100,33.33 195,33.33 195,233.33 300,233.33", "100,16.67 205,16.67 205,216.67 300,216.67"], Routes(diagram));

        diagram.Move(["b"], new DiagramPoint(0, -200));

        Assert.Equal(["100,33.33 300,33.33", "100,16.67 300,16.67"], Routes(diagram));
    }

    [Theory]
    [InlineData(DiagramSide.Top, 300, -100, "20,0 20,-80 300,-80", "80,0 80,-70 300,-70")]
    [InlineData(DiagramSide.Top, -300, -100, "20,0 20,-70 -200,-70", "80,0 80,-80 -200,-80")]
    [InlineData(DiagramSide.Right, 200, 200, "100,10 255,10 255,200", "100,40 245,40 245,200")]
    [InlineData(DiagramSide.Right, 200, -200, "100,10 245,10 245,-150", "100,40 255,40 255,-150")]
    [InlineData(DiagramSide.Bottom, 300, 100, "20,50 20,130 300,130", "80,50 80,120 300,120")]
    [InlineData(DiagramSide.Bottom, -300, 100, "20,50 20,120 -200,120", "80,50 80,130 -200,130")]
    [InlineData(DiagramSide.Left, -200, 200, "0,10 -155,10 -155,200", "0,40 -145,40 -145,200")]
    [InlineData(DiagramSide.Left, -200, -200, "0,10 -145,10 -145,-150", "0,40 -155,40 -155,-150")]
    public void LinksFromTheirOwnPortsNeverCross(DiagramSide side, double x, double y, string first, string second)
    {
        var diagram = Pair(x, y, "hub");

        diagram.Connect(Link("2", "a", "b", $"{side}2"));
        diagram.Connect(Link("1", "a", "b", $"{side}1"));

        Assert.Equal([second, first], Routes(diagram));
    }

    [Theory]
    [InlineData("0,0,100,50", "300,0,100,50", ">Left2 Right1>Left0", "100,35 205,35 205,40 300,40 / 100,10 195,10 195,25 300,25")]
    [InlineData("0,0,100,50", "300,0,100,50", "Right1>Left2 Right0>", "100,10 205,10 205,40 300,40 / 100,25 180,25 180,45 300,45")]
    [InlineData("0,0,100,50", "300,0,100,50", ">Left0 Right1>Left2", "100,5 220,5 220,25 300,25 / 100,10 195,10 195,40 300,40")]
    [InlineData("0,0,100,30", "200,0,100,50", "Right0>Right0 >Left0 >", "100,15 180,15 180,-20 320,-20 320,25 300,25 / 100,25 200,25 / 100,5 200,5")]
    [InlineData("0,0,100,50", "150,-90,160,130", "> Right0> Left0>Left0 >", "100,5 150,5 / 100,25 115,25 115,15 150,15 / 0,25 -30.83,25 -30.83,-25 150,-25 / 100,35 150,35")]
    [InlineData("0,0,100,50", "-90,40,40,40", "Left0>Left0 Left0>", "0,25 -110,25 -110,60 -90,60 / 0,25 -30,25 -30,55 -50,55")]
    [InlineData("0,0,100,50", "80,90,100,50", "Right0>Top1 >", "100,25 115,25 115,55 100,55 100,90 / 95,50 95,90")]
    [InlineData("0,0,100,50", "80,150,100,50", "Right1>Top1 >", "100,10 120,10 120,75 100,75 100,150 / 95,50 95,150")]
    [InlineData("0,0,100,50", "100,150,100,50", "Right1>Top1 Right1>Top1", "100,10 110,10 110,5 130,5 130,125 125,125 125,137.5 120,137.5 120,150 / 100,10 110,10 110,15 120,15 120,115 115,115 115,137.5 120,137.5 120,150")]
    [InlineData("0,0,100,50", "110,150,100,50", "Right1>Top1 Right1>Top1", "100,10 112.5,10 112.5,5 135,5 135,130 130,130 130,150 / 100,10 112.5,10 112.5,15 125,15 125,130 130,130 130,150")]
    [InlineData("0,0,100,50", "-170,90,100,50", "> > >", "60,50 60,80 -110,80 -110,90 / 50,50 50,70 -120,70 -120,90 / 40,50 40,60 -130,60 -130,90")]
    public void LinksWithAndWithoutPortsShareTheSides(string a, string b, string ends, string expected)
    {
        var diagram = new Diagram(Parallel);
        diagram.Add(Node("a", 0, 0, type: "hub") with { Bounds = Rect(a) });
        diagram.Add(Node("b", 0, 0, type: "hub") with { Bounds = Rect(b) });

        Connect(diagram, ends);

        Assert.Equal(expected, String.Join(" / ", Routes(diagram)));
    }

    [Fact]
    public void ThePlacesFollowThePortsThatChange()
    {
        var diagram = new Diagram(Parallel with { NodeTypes = [.. Parallel.NodeTypes, new DiagramNodeType { Name = "list", DataType = TestJsonContext.Default.SwitchData, GetPorts = static x => [.. ((SwitchData)x.Data!).Outputs.Select(static y => Port(y, DiagramSide.Right))] }] });
        diagram.Add(Node("a", 0, 0, type: "list") with { Data = new SwitchData(["yes", "no"]) });
        diagram.Add(Node("b", 300, 200));
        diagram.Connect(Link("1", "a", "b", "yes"));
        diagram.Connect(Link("2", "a", "b", "no"));
        var routes = Routes(diagram);

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Data = new SwitchData(["no", "yes"]) });

        Assert.Equal([routes[1], routes[0]], Routes(diagram));
    }

    [Theory]
    [InlineData("out", "in", null, null, "100,25 300,25", "100,15 300,15")]
    [InlineData("out", "in", "out", null, "100,25 300,25", "100,25 190,25 190,35 300,35")]
    [InlineData("out", "in", null, "in", "100,25 300,25", "100,15 210,15 210,25 300,25")]
    [InlineData("out", null, null, "in", "100,25 190,25 190,35 300,35", "100,15 210,15 210,25 300,25")]
    public void AnEndWithoutAPortKeepsClearOfThePortsOfTheOtherLinks(string? firstFrom, string? firstTo, string? secondFrom, string? secondTo, string first, string second)
    {
        var diagram = Pair(300, 0, "service");

        diagram.Connect(Link("1", "a", "b", firstFrom, firstTo));
        diagram.Connect(Link("2", "a", "b", secondFrom, secondTo));

        Assert.Equal([first, second], Routes(diagram));
    }

    [Fact]
    public void LinksOfTheWholeElementsRunOnBothSidesOfTheLinksAtPorts()
    {
        var diagram = Pair(300, 0, "service");

        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("2", "a", "b", "out", "in"));
        diagram.Connect(Link("3", "a", "b"));

        Assert.Equal(["100,15 300,15", "100,25 300,25", "100,35 300,35"], Routes(diagram));
    }

    [Theory]
    [InlineData(0, "100,25 110,25 110,20 130,20 130,230 110,230 110,225 100,225", "100,25 110,25 110,30 120,30 120,220 110,220 110,225 100,225")]
    [InlineData(10, "100,25 115,25 115,20 140,20 140,230 120,230 120,225 110,225", "100,25 115,25 115,30 130,30 130,220 120,220 120,225 110,225")]
    [InlineData(40, "100,25 120,25 120,20 170,20 170,230 150,230 150,225 140,225", "100,25 120,25 120,30 160,30 160,220 150,220 150,225 140,225")]
    public void LinksThatTurnBackLeaveRoomAtThePorts(double x, string first, string second)
    {
        var diagram = Pair(x, 200, "service");

        diagram.Connect(Link("1", "a", "b", "out", "out"));
        diagram.Connect(Link("2", "a", "b", "out", "out"));

        Assert.Equal([first, second], Routes(diagram));
    }

    [Fact]
    public void ParallelLinksGoAroundANodeTogether()
    {
        var diagram = Pair(300, 0);
        diagram.Add(Node("wall", 150, -40) with { Bounds = new DiagramRect(180, -40, 40, 110) });

        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("2", "b", "a"));

        Assert.Equal(["100,20 165,20 165,85 235,85 235,20 300,20", "300,30 245,30 245,95 155,95 155,30 100,30"], Routes(diagram));

        diagram.Move(["wall"], new DiagramPoint(0, 300));

        Assert.Equal(["100,20 300,20", "300,30 100,30"], Routes(diagram));
    }

    [Theory]
    [InlineData("server", "0,0,100,50", "0,300,100,50", null, "> >", "plain text", 45, 170, "0 1")]
    [InlineData("hub", "0,0,400,50", "0,300,400,50", null, "> Bottom1>Top1", null, 195, 170, "0")]
    [InlineData("hub", "0,0,400,50", "0,300,400,50", null, "> Bottom2>Top2", null, 195, 170, "0")]
    [InlineData("hub", "0,0,1000,50", "450,900,100,50", "740,280,30,20", "Bottom2>Top1 >Top2", null, 520, 300, "1")]
    [InlineData("hub", "0,0,400,50", "0,900,400,50", "150,440,100,60", "> Bottom1>Top2", null, 60, 120, "0")]
    [InlineData("zone", "0,0,400,50", "0,900,400,50", "150,440,100,60", "> Bottom1>Top2", null, 60, 120, "0")]
    public void ANodeInTheWayOfTheMiddleLineMovesTheLinksBesideIt(string type, string a, string b, string? wall, string ends, string? label, double x, double y, string moved)
    {
        var diagram = Made(-10000);
        var free = Routes(diagram);

        diagram.Move(["small"], new DiagramPoint(10000, 0));

        Assert.Equal(Routes(Made(0)), Routes(diagram));
        Assert.Equal(moved, String.Join(' ', free.Zip(Routes(diagram)).Index().Where(static each => each.Item.First != each.Item.Second).Select(static each => each.Index)));

        diagram.Move(["small"], new DiagramPoint(10000, 0));

        Assert.Equal(free, Routes(diagram));

        Diagram Made(double offset)
        {
            var made = new Diagram(Parallel);
            made.Add(Box("a", a));
            made.Add(Box("b", b));
            if (wall is not null)
            {
                made.Add(Node("wall", 0, 0) with { Bounds = Rect(wall) });
            }

            made.Add(Node("small", 0, 0) with { Bounds = new DiagramRect(x + offset, y, 10, 10) });
            Connect(made, ends, label);
            return made;
        }

        DiagramBox Box(string id, string bounds) =>
            type == "zone" ? Group(id, 0, 0, 0, 0) with { Type = type, Bounds = Rect(bounds) } : Node(id, 0, 0, type: type) with { Bounds = Rect(bounds) };
    }

    [Fact]
    public void AStraightLinkAtItsPortsNeedsOnlyItsOwnRoom()
    {
        var diagram = Pair(300, 0, "hub");
        diagram.Add(Node("wall", 150, -52));

        diagram.Connect(Link("1", "a", "b", "Right1", "Left1"));
        diagram.Connect(Link("2", "a", "b", "Right2"));
        diagram.Connect(Link("3", "a", "b", "Right2"));

        Assert.Equal("100,10 300,10", Routes(diagram)[0]);
    }

    [Fact]
    public void TheOtherLinksMoveWhenALinkComesOrGoes()
    {
        var diagram = Pair(300, 0);
        diagram.Add(Node("c", 300, 200));
        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("2", "a", "c"));
        Assert.Equal("100,25 300,25", Text(RouteOf(diagram, "1")));
        diagram.ClearHistory();
        var changes = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => changes.Add(e);

        diagram.Connect(Link("3", "b", "a"));

        Assert.Equal(["3"], changes[0].Added);
        Assert.Equal(["1"], changes[0].Updated);
        Assert.Equal(DiagramChangeParts.Route, changes[0].GetChanges("1"));
        Assert.Equal(["100,20 300,20", "300,30 100,30"], [Text(RouteOf(diagram, "1")), Text(RouteOf(diagram, "3"))]);

        diagram.Replace((DiagramLink)diagram.Find("2")! with { Target = new DiagramLinkEnd("b") });

        Assert.Equal(["100,15 300,15", "100,25 300,25", "300,35 100,35"], Routes(diagram));

        diagram.Delete(["1"]);

        Assert.Equal(["100,20 300,20", "300,30 100,30"], Routes(diagram));

        diagram.Undo();
        diagram.Undo();
        diagram.Undo();

        Assert.Equal("100,25 300,25", Text(RouteOf(diagram, "1")));
        diagram.Redo();
        Assert.Equal("100,20 300,20", Text(RouteOf(diagram, "1")));
    }

    [Fact]
    public void TheOrderOfTheLinksDecidesTheirPlaces()
    {
        var diagram = Pair(300, 0);
        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("2", "a", "b"));

        diagram.BringToFront(["1"]);

        Assert.Equal(["2", "1"], diagram.Snapshot.Links.Select(static x => x.Id));
        Assert.Equal(["100,20 300,20", "100,30 300,30"], Routes(diagram));
    }

    [Fact]
    public void TheOrderThatComesBackDecidesTheirPlaces()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("2", "a", "b"));
        diagram.BringToFront(["1"]);
        diagram.Move(["a", "b"], new DiagramPoint(0, 10), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

        diagram.Undo();

        Assert.Equal(["1", "2"], diagram.Snapshot.Links.Select(static x => x.Id));
        Assert.Equal(["100,30 300,30", "100,40 300,40"], Routes(diagram));
    }

    [Fact]
    public void LinksOfAFoldedGroupRunInParallelAtItsHeader()
    {
        var diagram = new Diagram(Parallel);
        diagram.Add(Group("group", 300, 0, 200, 300));
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("in", 320, 60, "group"));
        diagram.Add(Node("deep", 320, 200, "group"));
        diagram.Connect(Link("1", "a", "in"));
        diagram.Connect(Link("2", "deep", "a"));
        diagram.Connect(Link("hidden", "in", "deep"));
        var open = Routes(diagram);

        diagram.Replace((DiagramGroup)diagram.Find("group")! with { Collapsed = true });

        Assert.Equal(["100,15 300,15", "300,25 100,25"], Routes(diagram)[..2]);

        diagram.Replace((DiagramGroup)diagram.Find("group")! with { Collapsed = false });

        Assert.Equal(open, Routes(diagram));
    }

    [Fact]
    public void AnEndKeepsClearOfThePortsOfAGroupThatOpens()
    {
        var diagram = new Diagram(Parallel);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Group("group", 300, 0, 200, 100) with { Type = "table", Collapsed = true });
        diagram.Connect(Link("1", "a", "group", null, "row"));
        diagram.Connect(Link("2", "a", "group"));
        var folded = Routes(diagram);

        diagram.Add(Node("in", 320, 40, "group"));

        Assert.Equal((false, new DiagramRect(300, 0, 200, 100)), (((DiagramGroup)diagram.Find("group")!).Collapsed, ((DiagramGroup)diagram.Find("group")!).Bounds));
        Assert.Equal(["100,30 195,30 195,50 300,50", "100,20 300,20"], Routes(diagram));
        Assert.NotEqual(folded[1], Routes(diagram)[1]);
    }

    [Fact]
    public void TheRouterOfTheApplicationLaysTheMiddleLine()
    {
        var router = new BentRouter();
        var diagram = new Diagram(Parallel with { Router = router });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("1", "a", "b"));
        router.Requests.Clear();

        diagram.Connect(Link("2", "b", "a"));

        Assert.Equal([(new DiagramPoint(100, 25), new DiagramPoint(300, 25)), (new DiagramPoint(100, 25), new DiagramPoint(300, 25))], router.Requests);
        Assert.Equal(["100,20 205,20 205,95 245,95 245,20 300,20", "300,30 255,30 255,105 195,105 195,30 100,30"], Routes(diagram));

        router.IsSquare = false;
        diagram.Move(["b"], new DiagramPoint(0, 10));

        Assert.All(diagram.Snapshot.Links, static x => Assert.Equal((DiagramRouteState.Routed, 3), (x.RouteState, x.Route.Length)));
        var (first, second) = (RouteOf(diagram, "1"), RouteOf(diagram, "2"));
        Assert.Equal((new DiagramPoint(100, 25), new DiagramPoint(100, 35)), (first[0], second[^1]));
        Assert.Equal(10 * Math.Sqrt((100 * 100) + (70 * 70)) / 100, second[1].Y - first[1].Y, 0.001);
    }

    [Theory]
    [InlineData(true, 300, 0, "Right1", "Left1", "100,10 120,10 120,5 205,5 205,95 245,95 245,5 280,5 280,10 300,10", "100,10 120,10 120,15 195,15 195,105 255,105 255,15 280,15 280,10 300,10")]
    [InlineData(false, 300, 0, "Right1", "Left1", "100,10 200,93.27 300,10", "100,10 200,106.73 300,10")]
    [InlineData(true, 0, 300, "Bottom1", "Top1", "20,50 205,45 205,95 255,95 255,305 20,300", "20,50 195,55 195,105 245,105 245,295 20,300")]
    public void TheRouteOfTheApplicationPartsAfterThePorts(bool isSquare, double x, double y, string source, string target, string first, string second)
    {
        var diagram = new Diagram(Parallel with { Router = new BentRouter { IsSquare = isSquare } });
        diagram.Add(Node("a", 0, 0, type: "hub"));
        diagram.Add(Node("b", x, y, type: "hub"));

        diagram.Connect(Link("1", "a", "b", source, target));
        diagram.Connect(Link("2", "a", "b", source, target));

        Assert.Equal([first, second], Routes(diagram));
    }

    [Theory]
    [InlineData(false, "a.Right1 b.Left1", "100,10 200,10 200,110 300,110", "a.Right1 b.Left1", "100,10 200,10 200,110 300,110")]
    [InlineData(false, "a.Right1 b.Left1", "100,10 200,10 200,110 300,110", "b.Left1 a.Right1", "300,110 200,110 200,10 100,10")]
    [InlineData(false, "a.Right1 b.Left1", "100,10 200,10 200,110 300,110", "a.Right2 b.Left2", "100,40 200,40 200,140 300,140")]
    [InlineData(false, "a.Top1 b.Top1", "20,0 20,-30 320,-30 320,100", "a.Top2 b.Top2", "80,0 80,-30 380,-30 380,100")]
    [InlineData(true, "a.Right1 b.Left1", "100,10 210,10 210,110 300,110", "a.Right2 b.Left2", "100,40 190,40 190,140 300,140")]
    [InlineData(true, "a.Top1 b.Top1", "20,0 20,-50 320,-50 320,100", "a.Top2 b.Top2", "80,0 80,-30 380,-30 380,100")]
    [InlineData(true, "a.Right1 b.Left1", "100,10 150,10 150,-50 250,-50 250,110 300,110", "a.Right2 b.Left2", "100,40 150,40 150,200 240,200 240,140 300,140")]
    [InlineData(true, "a.Top1 b.Top1", "20,0 20,-30 -20,-30 -20,-80 320,-80 320,100", "a.Top2 b.Top2", "80,0 80,-30 130,-30 130,-60 380,-60 380,100")]
    [InlineData(true, "a.Right1 b.Left1", "100,10 120,10 120,0 220,0 220,90 280,90 280,110 300,110", "a.Right1 b.Left1", "100,10 120,10 120,20 180,20 180,120 280,120 280,110 300,110")]
    public void SavedRoutesBetweenPortsAreLaidAgainWhereTheyShareALine(bool isKept, string firstEnds, string first, string secondEnds, string second)
    {
        var diagram = Pair(300, 100, "hub");
        diagram.Connect(Between("1", firstEnds));
        diagram.Connect(Between("2", secondEnds));
        var laid = Routes(diagram);
        diagram.Replace((DiagramLink)diagram.Find("1")! with { Route = Points(first) });
        diagram.Replace((DiagramLink)diagram.Find("2")! with { Route = Points(second) });
        var loaded = new Diagram(Parallel);

        loaded.LoadJson(diagram.ToJson());

        Assert.Equal(isKept ? [first, second] : laid, Routes(loaded));

        static DiagramLink Between(string id, string ends)
        {
            var parts = ends.Split(' ', '.');
            return Link(id, parts[0], parts[2], parts[1], parts[3]);
        }
    }

    [Theory]
    [InlineData("line")]
    [InlineData("curve")]
    public void SavedRoutesWithoutBendsBetweenTheSamePortsAreLaidAgain(string type)
    {
        var alone = Pair(300, 100, "hub");
        alone.Connect(Link("1", "a", "b", "Right1", "Left1", type));
        var route = RouteOf(alone, "1");
        var diagram = Pair(300, 100, "hub");
        diagram.Connect(Link("1", "a", "b", "Right1", "Left1", type));
        diagram.Connect(Link("2", "b", "a", "Left1", "Right1", type));
        var laid = Routes(diagram);
        diagram.Replace((DiagramLink)diagram.Find("1")! with { Route = route });
        diagram.Replace((DiagramLink)diagram.Find("2")! with { Route = [.. route.Reverse()] });
        var loaded = new Diagram(Parallel);

        loaded.LoadJson(diagram.ToJson());

        Assert.Equal(laid, Routes(loaded));
    }

    [Fact]
    public void TheRouterIsNotAskedForSavedRoutes()
    {
        var router = new CountingRouter();
        var schema = Parallel with { Router = router };
        var diagram = new Diagram(schema);
        diagram.Add(Node("a", 0, 0, type: "service"));
        diagram.Add(Node("b", 300, 0, type: "service"));
        diagram.Add(Node("c", 300, 200));
        diagram.Connect(Link("1", "a", "b", "out", "in"));
        diagram.Connect(Link("2", "a", "b", "out", "in"));
        diagram.Connect(Link("3", "a", "c"));
        var loaded = new Diagram(schema);
        var count = router.Count;

        loaded.LoadJson(diagram.ToJson());

        Assert.Equal(count, router.Count);
        Assert.Equal(Routes(diagram), Routes(loaded));
    }

    [Fact]
    public void TheRouterIsAskedOnceForEachLinkThatMoves()
    {
        var router = new CountingRouter();
        var diagram = new Diagram(Parallel with { Router = router });
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Add(Node("c", 300, 200));
        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("2", "a", "c"));
        var count = router.Count;

        diagram.Replace((DiagramLink)diagram.Find("2")! with { Target = new DiagramLinkEnd("b") });

        Assert.Equal(count + 2, router.Count);
    }

    [Fact]
    public void SavedRoutesAreKeptOrShifted()
    {
        const string text =
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "nodes": [
                { "id": "a", "type": "server", "x": 0, "y": 0, "width": 100, "height": 50 },
                { "id": "b", "type": "server", "x": 300, "y": 0, "width": 100, "height": 50 }
              ],
              "links": [
                { "id": "1", "type": "arrow", "source": { "element": "a" }, "target": { "element": "b" }, "route": [[100, 25], [150, 25], [150, 90], [250, 90], [250, 25], [300, 25]] },
                { "id": "2", "type": "arrow", "source": { "element": "b" }, "target": { "element": "a" }, "route": [[300, 25], [250, 25], [250, 90], [150, 90], [150, 25], [100, 25]] },
                { "id": "3", "type": "arrow", "source": { "element": "b" }, "target": { "element": "a" }, "route": [[0, 0], [100, 25]] }
              ]
            }
            """;
        var diagram = new Diagram(Parallel);

        diagram.LoadJson(text);

        string[] expected = ["100,15 160,15 160,80 240,80 240,15 300,15", "300,25 250,25 250,90 150,90 150,25 100,25", "300,35 100,35"];
        Assert.Equal(expected, Routes(diagram));

        var loaded = new Diagram(Parallel);
        loaded.LoadJson(diagram.ToJson());

        Assert.Equal(expected, Routes(loaded));
    }

    [Theory]
    [InlineData("curve", null, "bottom", null, "top")]
    [InlineData("curve", "out", "in", "out", "in")]
    [InlineData("line", "out", "in", "out", "in")]
    [InlineData("arrow", "out", "in", "out", "in")]
    [InlineData("arrow", null, null, null, null)]
    public void ALinkGetsItsRouteBackWhenTheLinkBesideItIsUndoneAfterASkippedChange(string type, string? sourcePort, string? targetPort, string? otherSource, string? otherTarget)
    {
        var diagram = Pair(300, 100, "service");
        diagram.Connect(Link("1", "a", "b", sourcePort, targetPort, type));
        var single = Routes(diagram);
        diagram.Connect(Link("2", "a", "b", otherSource, otherTarget, type));
        var both = Routes(diagram);
        Assert.NotEqual(single[0], both[0]);
        diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "new" }, new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

        diagram.Undo();
        Assert.Equal(single, Routes(diagram));

        diagram.Redo();
        Assert.Equal(both, Routes(diagram));
    }

    [Theory]
    [InlineData("curve")]
    [InlineData("line")]
    [InlineData("arrow")]
    public void LinksBetweenTheSamePortsPartAgainWhenAnUndoFollowsASkippedLinkBesideThem(string type)
    {
        var diagram = Pair(300, 100, "service");
        diagram.Connect(Link("1", "a", "b", "out", "in", type));
        diagram.Connect(Link("2", "a", "b", "out", "in", type));
        diagram.Move(["b"], new DiagramPoint(0, 40));
        diagram.Connect(Link("3", "a", "b", "out", "in", type), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

        diagram.Undo();

        var anew = Pair(300, 100, "service");
        Assert.All(["1", "2", "3"], x => anew.Connect(Link(x, "a", "b", "out", "in", type)));
        Assert.Equal(Routes(anew), Routes(diagram));
    }

    [Theory]
    [InlineData("arrow")]
    [InlineData("line")]
    [InlineData("curve")]
    public void LinksOfTwoElementsNeverRunOnTheSameLine(string type)
    {
        var failures = new List<string>();
        foreach (var (x, y) in Places())
        {
            foreach (var count in new[] { 2, 3, 5 })
            {
                var routes = Connected(x, y, type, [.. Enumerable.Repeat((default(string), default(string)), count)]).Snapshot.Links.Select(static x => Line(x.Route, x.Type)).ToArray();
                failures.AddRange(routes.SelectMany((route, i) => routes.Take(i).Where(other => Shared(other, route) > 10).Select(other => $"{x},{y} {count}: {Text(other)} / {Text(route)}")));
            }
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData("first", null, null, null)]
    [InlineData("first", null, null, null, "second", null)]
    [InlineData("first", "one", null, null, "second", "two")]
    [InlineData(null, "first", null, "one", null, null)]
    [InlineData("one", null, null, "first", null, null)]
    [InlineData("first", null, "first", null, null, null, null, null)]
    public void AnEndWithoutAPortNeverMeetsAnotherEnd(params string?[] ports)
    {
        var failures = new List<string>();
        foreach (var (x, y) in Places())
        {
            var links = Connected(x, y, "arrow", [.. ports.Chunk(2).Select(static x => (x[0], x[1]))]).Snapshot.Links;
            (DiagramLinkEnd End, DiagramPoint Point)[] ends = [.. links.Select(static x => (x.Source, x.Route[0])), .. links.Select(static x => (x.Target, x.Route[^1]))];
            failures.AddRange(ends
                .SelectMany((end, i) => ends.Take(i).Select(other => (end, other)))
                .Where(static x => (x.end.End.ElementId == x.other.End.ElementId) && ((x.end.End.PortId is null) || (x.end.End.PortId != x.other.End.PortId)) && (Math.Abs(x.end.Point.X - x.other.Point.X) + Math.Abs(x.end.Point.Y - x.other.Point.Y) < 4))
                .Select(pair => $"{x},{y}: {pair}"));
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData("first", "one", null, null)]
    [InlineData("first", "one", null, null, "second", "two", null, null)]
    [InlineData("one", null, null, "first", null, null)]
    public void AnEndOfACurveKeepsAwayFromThePortsOfTheOtherLinks(params string?[] ports)
    {
        var failures = new List<string>();
        foreach (var (x, y) in Places())
        {
            var links = Connected(x, y, "curve", [.. ports.Chunk(2).Select(static x => (x[0], x[1]))]).Snapshot.Links;
            (DiagramLinkEnd End, DiagramPoint Point)[] ends = [.. links.Select(static x => (x.Source, x.Route[0])), .. links.Select(static x => (x.Target, x.Route[^1]))];
            failures.AddRange(ends
                .Where(static x => x.End.PortId is null)
                .SelectMany(end => ends.Where(static x => x.End.PortId is not null).Select(port => (end, port)))
                .Where(static x => (x.end.End.ElementId == x.port.End.ElementId) && (Math.Abs(x.end.Point.X - x.port.Point.X) + Math.Abs(x.end.Point.Y - x.port.Point.Y) < 4))
                .Select(pair => $"{x},{y}: {pair}"));
        }

        Assert.Empty(failures);
    }

    private static IEnumerable<(double X, double Y)> Places()
    {
        double[] steps = [-300, -180, -120, -70, -30, 0, 20, 50, 80, 140, 200, 310];
        return steps.SelectMany(x => steps.Where(y => (Math.Abs(x) >= 140) || (Math.Abs(y) >= 80)).Select(y => (x, y)));
    }

    private static Diagram Connected(double x, double y, string type, (string? Source, string? Target)[] ends)
    {
        var diagram = Pair(x, y, "gate");
        using (diagram.BeginUpdate())
        {
            for (var i = 0; i < ends.Length; i++)
            {
                var (source, target) = ends[i];
                diagram.Connect(i % 2 == 0 ? Link($"{i}", "a", "b", source, target, type) : Link($"{i}", "b", "a", target, source, type));
            }
        }

        return diagram;
    }

    private static void Connect(Diagram diagram, string ends, string? label = null)
    {
        using var update = diagram.BeginUpdate();
        foreach (var (i, ports) in ends.Split(' ').Index())
        {
            var parts = ports.Split('>');
            diagram.Connect(Link($"{i}", "a", "b", parts[0].Length > 0 ? parts[0] : null, parts[1].Length > 0 ? parts[1] : null) with { Label = label });
        }
    }

    private static ImmutableArray<DiagramPoint> Line(ImmutableArray<DiagramPoint> route, string type)
    {
        return type == "curve" ? [.. Enumerable.Range(0, 25).Select(i => At(i / 24d))] : route;

        DiagramPoint At(double t) => Between(Between(Between(route[0], route[1], t), Between(route[1], route[2], t), t), Between(Between(route[1], route[2], t), Between(route[2], route[3], t), t), t);

        static DiagramPoint Between(DiagramPoint a, DiagramPoint b, double t) => new(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
    }

    private static double Shared(ImmutableArray<DiagramPoint> a, ImmutableArray<DiagramPoint> b)
    {
        var shared = 0d;
        for (var i = 1; i < a.Length; i++)
        {
            var (origin, dx, dy) = (a[i - 1], a[i].X - a[i - 1].X, a[i].Y - a[i - 1].Y);
            var length = Math.Sqrt((dx * dx) + (dy * dy));
            for (var j = 1; (length > 0) && (j < b.Length); j++)
            {
                var (from, to) = (Place(b[j - 1]), Place(b[j]));
                if ((Math.Abs(from.Aside) < 1) && (Math.Abs(to.Aside) < 1))
                {
                    shared += Math.Max(Math.Min(Math.Max(from.Along, to.Along), length) - Math.Max(Math.Min(from.Along, to.Along), 0), 0);
                }
            }

            (double Along, double Aside) Place(DiagramPoint point) =>
                ((((point.X - origin.X) * dx) + ((point.Y - origin.Y) * dy)) / length, (((point.X - origin.X) * dy) - ((point.Y - origin.Y) * dx)) / length);
        }

        return shared;
    }

    private static DiagramPortDefinition Port(string id, DiagramSide side) => new() { Id = id, Side = side };

    private static Diagram Pair(double x, double y, string type = "server")
    {
        var diagram = new Diagram(Parallel);
        diagram.Add(Node("a", 0, 0, type: type));
        diagram.Add(Node("b", x, y, type: type));
        return diagram;
    }

    private static ImmutableArray<DiagramPoint> RouteOf(Diagram diagram, string id) => ((DiagramLink)diagram.Find(id)!).Route;

    private static string[] Routes(Diagram diagram) => [.. diagram.Snapshot.Links.Select(static x => Text(x.Route))];

    private sealed class BentRouter : IDiagramRouter
    {
        public List<(DiagramPoint From, DiagramPoint To)> Requests { get; } = [];

        public bool IsSquare { get; set; } = true;

        public ValueTask<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
        {
            var (start, end) = (request.Source.Position, request.Target.Position);
            Requests.Add((start, end));
            return ValueTask.FromResult(new DiagramRouteResult
            {
                Points = IsSquare ? [start, start with { X = 200 }, new(200, 100), new(250, 100), end with { X = 250 }, end] : [start, new(200, 100), end]
            });
        }
    }
}
