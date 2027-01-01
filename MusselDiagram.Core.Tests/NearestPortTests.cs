namespace MusselDiagram;

using System.Collections.Immutable;

using static MusselDiagram.TestDiagrams;

public sealed class NearestPortTests
{
    private static readonly DiagramSchema Table = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            new DiagramNodeType { Name = "table", Ports = [Port("left", DiagramSide.Left, "side"), Port("right", DiagramSide.Right, "side"), Port("top", DiagramSide.Top, null)] },
            new DiagramNodeType { Name = "corner", Ports = [Port("right", DiagramSide.Right, "side"), Port("bottom", DiagramSide.Bottom, "side")] },
            new DiagramNodeType { Name = "single", Ports = [Port("left", DiagramSide.Left, "side") with { MaxLinks = 1 }, Port("right", DiagramSide.Right, "side")] },
            new DiagramNodeType { Name = "flow", Ports = [Port("left", DiagramSide.Left, "side") with { Direction = DiagramPortDirection.In }, Port("right", DiagramSide.Right, "side") with { Direction = DiagramPortDirection.Out }, Port("bottom", DiagramSide.Bottom, "side") with { Direction = DiagramPortDirection.In }] },
            new DiagramNodeType { Name = "moves", Permissions = DiagramPermissions.Move, Ports = [Port("left", DiagramSide.Left, "side"), Port("right", DiagramSide.Right, "side")] },
            new DiagramNodeType { Name = "fits", Sizing = DiagramSizing.Content, Ports = [Port("left", DiagramSide.Left, "side"), Port("right", DiagramSide.Right, "side")] }
        ],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "still", Permissions = DiagramPermissions.All & ~DiagramPermissions.Connect }]
    };

    [Theory]
    [InlineData("table", "table", 0, "right left", "right left")]
    [InlineData("table", "table", -900, "right left", "left right")]
    [InlineData("table", "table", -480, "right left", "left left")]
    [InlineData("table", "table", -900, "top left", "top right")]
    [InlineData("table", "table", -900, "right top", "left top")]
    [InlineData("table", "server", -900, "right", "left")]
    [InlineData("server", "table", -900, " left", " right")]
    [InlineData("table", "moves", -900, "right left", "right left")]
    [InlineData("flow", "flow", -900, "right left", "right bottom")]
    public void AMovedElementTakesTheLinkToTheNearestPorts(string source, string target, double x, string before, string after)
    {
        var diagram = Pair(source, target, before);

        diagram.Move(["b"], new DiagramPoint(x, 0));

        Assert.Equal(after.Trim(), Ports(diagram));
    }

    [Fact]
    public void AMoveUpOrDownSwitchesToo()
    {
        var diagram = Pair("flow", "flow", "right left");

        diagram.Move(["b"], new DiagramPoint(-480, -200));

        Assert.Equal("right bottom", Ports(diagram));
        diagram.Move(["b"], new DiagramPoint(0, 1000));
        Assert.Equal("right left", Ports(diagram));
    }

    [Fact]
    public void AResizedSourceSwitchesToo()
    {
        var diagram = Pair("table", "table", "left left");

        diagram.Resize("a", new DiagramRect(0, 0, 100, 60));

        Assert.Equal("right left", Ports(diagram));
    }

    [Fact]
    public void ALinkToItselfAndALinkOfAnUnknownTypeKeepTheirPorts()
    {
        var diagram = Pair("table", "table", "right left", Table with { LinkTypes = [.. Table.LinkTypes, new DiagramLinkType { Name = "loop", AllowSelf = true }, new DiagramLinkType { Name = "old" }] });
        diagram.Connect(Link("aa", "a", "a", "left", "right", "loop"));
        diagram.Replace(LinkOf(diagram) with { Type = "old" });
        diagram.Schema = Table with { LinkTypes = [.. Table.LinkTypes, new DiagramLinkType { Name = "loop", AllowSelf = true }] };

        diagram.Resize("a", new DiagramRect(0, 0, 200, 50));
        diagram.Move(["b"], new DiagramPoint(-900, 0));

        Assert.Equal(["right left", "left right"], diagram.Snapshot.Links.Select(static x => $"{x.Source.PortId} {x.Target.PortId}"));
    }

    [Fact]
    public async Task ARouteOfALayoutKeepsThePortsItWasMadeFor()
    {
        var diagram = Pair("table", "table", "right left");

        await diagram.ArrangeAsync(new FixedLayout(new DiagramPoint(-400, 0), Points("100,25 120,25 120,-20 -420,-20 -420,25 -400,25")), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(("right left", 6), (Ports(diagram), LinkOf(diagram).Route.Length));

        await diagram.ArrangeAsync(new FixedLayout(new DiagramPoint(-500, 0), []), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("left right", Ports(diagram));
    }

    [Fact]
    public void TheSwitchIsOneStepWithTheMove()
    {
        var diagram = Pair("table", "table", "right left");
        var changes = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => changes.Add(e);
        var route = Text(LinkOf(diagram).Route);

        diagram.Move(["b"], new DiagramPoint(-900, 0));

        Assert.Equal(DiagramChangeParts.Ends | DiagramChangeParts.Route, Assert.Single(changes).GetChanges("ab"));
        Assert.Equal("left right", Ports(diagram));
        Assert.Equal(new DiagramPoint(0, 25), LinkOf(diagram).Route[0]);

        diagram.Undo();
        Assert.Equal(("right left", route), (Ports(diagram), Text(LinkOf(diagram).Route)));
        diagram.Redo();
        Assert.Equal("left right", Ports(diagram));
    }

    [Fact]
    public void ThePortsAreSaved()
    {
        var diagram = Pair("table", "table", "right left");
        diagram.Move(["b"], new DiagramPoint(-900, 0));

        var loaded = new Diagram(Table);
        Assert.Empty(loaded.LoadJson(diagram.ToJson()));

        Assert.Equal("left right", Ports(loaded));
        Assert.Equal(Text(LinkOf(diagram).Route), Text(LinkOf(loaded).Route));
    }

    [Fact]
    public void ElementsMovedTogetherKeepTheirPorts()
    {
        var diagram = Pair("table", "table", "left right");

        diagram.Move(["a", "b"], new DiagramPoint(-900, 40));
        diagram.Replace((DiagramNode)diagram.Find("b")! with { Label = "b" });

        Assert.Equal("left right", Ports(diagram));
    }

    [Fact]
    public void ANewEndStaysWhereItWasPut()
    {
        var diagram = Pair("table", "table", "left right");
        Assert.Equal("left right", Ports(diagram));

        diagram.Reconnect("ab", DiagramLinkEndSide.Source, new DiagramLinkEnd("a", "right"));
        Assert.Equal("right right", Ports(diagram));

        diagram.Replace(LinkOf(diagram) with { Source = new DiagramLinkEnd("a", "left") });
        Assert.Equal("left right", Ports(diagram));

        diagram.Resize("b", new DiagramRect(500, 0, 200, 50));
        Assert.Equal("right left", Ports(diagram));
    }

    [Fact]
    public void AnEndPutInTheSameChangeStays()
    {
        var diagram = Pair("table", "table", "left left");

        diagram.Write(null, DiagramChangeOrigin.Api, static editor =>
        {
            editor.Reconnect("ab", DiagramLinkEndSide.Target, new DiagramLinkEnd("b", "right"));
            editor.Move(["b"], new DiagramPoint(20, 0));
        });

        Assert.Equal("left right", Ports(diagram));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ALinkThatCannotBeReconnectedKeepsItsPorts(int kind)
    {
        var diagram = Pair("table", "table", "right left");
        diagram.Replace(kind switch
        {
            0 => LinkOf(diagram) with { Locked = true },
            1 => LinkOf(diagram) with { Type = "still" },
            2 => (DiagramNode)diagram.Find("a")! with { Locked = true },
            _ => LinkOf(diagram) with { RouteState = DiagramRouteState.Manual, Route = Points("100,25 300,25 300,60 500,60") }
        });

        diagram.Move(["b"], new DiagramPoint(-900, 0));

        Assert.Equal("right left", Ports(diagram));
    }

    [Fact]
    public void AFullPortIsPassedOver()
    {
        var diagram = Pair("table", "single", "right right");
        diagram.Add(Node("c", 500, 300));
        diagram.Connect(Link("cb", "c", "b", targetPort: "left"));

        diagram.Move(["b"], new DiagramPoint(100, 0));
        Assert.Equal("right right", Ports(diagram));

        diagram.Delete(["cb"]);
        diagram.Move(["b"], new DiagramPoint(-100, 0));
        Assert.Equal("right left", Ports(diagram));
    }

    [Fact]
    public void LinksOfOneChangeCountEachOther()
    {
        var diagram = new Diagram(Table);
        diagram.Add(Node("a", 0, 0, type: "table"));
        diagram.Add(Node("c", 0, 200, type: "table"));
        diagram.Add(Node("b", -900, 0, type: "single"));
        diagram.Connect(Link("ab", "a", "b", "left", "right"));
        diagram.Connect(Link("cb", "c", "b", "left", "right"));

        diagram.Move(["b"], new DiagramPoint(1800, 0));

        Assert.Equal(["right left", "right right"], diagram.Snapshot.Links.Select(static x => $"{x.Source.PortId} {x.Target.PortId}"));
        Assert.Empty(diagram.Validate());
    }

    [Fact]
    public void TheRuleOfTheAppDecides()
    {
        var asked = new List<DiagramConnectionContext>();
        var diagram = Pair("table", "table", "right left", Table with { Rules = new DiagramAppRules { CanConnect = Ask } });

        diagram.Move(["b"], new DiagramPoint(-900, 0));

        Assert.Equal("left left", Ports(diagram));
        Assert.Equal(["left right", "left left"], asked.Select(static x => $"{x.Source.PortId} {x.Target.PortId}"));
        Assert.All(asked, static x => Assert.Equal(("ab", -400d), (x.Reconnecting, ((DiagramNode)x.Snapshot.Find("b")!).Bounds.X)));

        DiagramRuleResult Ask(DiagramConnectionContext context)
        {
            asked.Add(context);
            return context.Target.PortId == "right" ? DiagramRuleResult.Reject("No.") : DiagramRuleResult.Allow;
        }
    }

    [Fact]
    public void AMergeAndAMeasuredSizeKeepThePorts()
    {
        var diagram = Pair("table", "fits", "right left");
        var other = new Diagram(Table);
        Assert.Empty(other.LoadJson(diagram.ToJson()));
        DiagramElement[] moved = [.. diagram.Snapshot.Elements.Values.Select(static x => x is DiagramNode { Id: "b" } node ? node with { Bounds = new DiagramRect(-400, 0, 100, 50) } : x)];

        other.Merge(moved);
        Assert.Equal("right left", Ports(other));

        diagram.Delete(["ab"]);
        diagram.Connect(Link("ba", "a", "b", "right", "right"));
        diagram.Fit([new Internal.MeasuredSize("b", null, new DiagramSize(20, 50))]);
        Assert.Equal("right", ((DiagramLink)diagram.Find("ba")!).Target.PortId);
    }

    [Fact]
    public void TheEndsInsideAMovedGroupSwitchToo()
    {
        var diagram = new Diagram(Table);
        diagram.Add(Group("g", 480, -60, 160, 140));
        diagram.Add(Node("a", 0, 0, type: "table"));
        diagram.Add(Node("b", 500, 0, "g", "table"));
        diagram.Add(Node("c", 500, 0, "g", "table"));
        diagram.Connect(Link("ab", "a", "b", "right", "left"));
        diagram.Connect(Link("bc", "b", "c", "left", "right"));

        diagram.Move(["g"], new DiagramPoint(-900, 0));

        Assert.Equal(["left right", "left right"], diagram.Snapshot.Links.Select(static x => $"{x.Source.PortId} {x.Target.PortId}"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALinkDrawnToAGroupFollowsThePortOfTheOtherEnd(bool ends)
    {
        var diagram = Grouped(ends, "table");
        Assert.Equal("right left", Ports(diagram));
        Assert.Equal(new DiagramPoint(400, 525), LinkOf(diagram).Route[^1]);

        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.Move(["a"], new DiagramPoint(750, 0));
        });

        Assert.Equal((!ends, "left right"), (((DiagramGroup)diagram.Find("g")!).Collapsed, Ports(diagram)));
        Assert.Equal(new DiagramPoint(500, 525), LinkOf(diagram).Route[^1]);
        diagram.Undo();
        Assert.Equal(new DiagramPoint(400, 525), LinkOf(diagram).Route[^1]);
    }

    [Theory]
    [InlineData(true, 400)]
    [InlineData(false, 270)]
    public void ALinkDrawnToAGroupStaysWhenOnlyThePortInsideSwitches(bool ends, double middle)
    {
        var diagram = Grouped(ends, "server", "corner", 1000);
        diagram.Delete(["ab"]);
        diagram.Add(Node("p", -400, middle - 25));
        diagram.Add(Node("q", 1200, middle - 25));
        diagram.Connect(Link("other", "p", "q", type: "line"));
        diagram.Connect(Link("ab", "a", "b", "right"));
        var route = LinkOf(diagram).Route;
        Assert.Equal((4, true), (route.Length, Math.Abs(middle - route[1].Y) >= 5));
        diagram.Delete(["other"]);

        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.KeptFold = "g";
            editor.Move(["a"], new DiagramPoint(810, 0));
        });

        Assert.Equal("bottom", Ports(diagram));
        Assert.Equal(route, LinkOf(diagram).Route);
    }

    private static Diagram Grouped(bool ends, string target, string source = "table", double left = 400)
    {
        var diagram = new Diagram(Table with
        {
            GroupTypes = [.. Table.GroupTypes.Select(static x => x with { Collapsible = x.Kind == DiagramGroupKind.Tree })],
            LinkTypes = [.. Table.LinkTypes.Select(x => x with { EndsAtGroup = ends })]
        });
        diagram.Add(Group("g", 0, 0, 1000, 300));
        diagram.Add(Node("a", 50, 100, "g", source));
        diagram.Add(Node("b", left, 500, null, target));
        diagram.Connect(Link("ab", "a", "b", "right", target == "table" ? "left" : null));
        if (!ends)
        {
            diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });
        }

        return diagram;
    }

    private static DiagramPortDefinition Port(string id, DiagramSide side, string? group) => new() { Id = id, Side = side, SwitchGroup = group };

    private static Diagram Pair(string source, string target, string ports, DiagramSchema? schema = null)
    {
        var diagram = new Diagram(schema ?? Table);
        diagram.Add(Node("a", 0, 0, type: source));
        diagram.Add(Node("b", 500, 0, type: target));
        ImmutableArray<string> names = [.. ports.Split(' ')];
        diagram.Connect(Link("ab", "a", "b", names[0].Length == 0 ? null : names[0], names.Length > 1 ? names[1] : null));
        return diagram;
    }

    private sealed class FixedLayout(DiagramPoint place, ImmutableArray<DiagramPoint> route) : IDiagramLayout
    {
        public Task<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new DiagramLayoutResult
            {
                Positions = ImmutableDictionary.CreateRange(StringComparer.Ordinal, [new KeyValuePair<string, DiagramPoint>("a", default), new KeyValuePair<string, DiagramPoint>("b", place)]),
                Routes = route.IsEmpty ? [] : ImmutableDictionary.CreateRange(StringComparer.Ordinal, [new KeyValuePair<string, ImmutableArray<DiagramPoint>>("ab", route)])
            });
    }

    private static DiagramLink LinkOf(Diagram diagram) => (DiagramLink)diagram.Find("ab")!;

    private static string Ports(Diagram diagram) => $"{LinkOf(diagram).Source.PortId} {LinkOf(diagram).Target.PortId}".Trim();
}
