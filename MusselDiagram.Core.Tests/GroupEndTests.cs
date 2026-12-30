namespace MusselDiagram;

using System.Collections.Immutable;

using static MusselDiagram.TestDiagrams;

public sealed class GroupEndTests
{
    private static readonly DiagramSchema Apart = Schema with
    {
        NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "gateway", Attachable = true, Size = new DiagramSize(20, 20) }],
        GroupTypes = [.. Schema.GroupTypes.Select(static x => x with { Collapsible = x.Kind == DiagramGroupKind.Tree })],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "apart", EndsAtGroup = true }]
    };

    [Theory]
    [InlineData("a", "b", "outer", "other")]
    [InlineData("b", "a", "other", "outer")]
    [InlineData("a", "c", "s1", "s2")]
    [InlineData("a", "s2", "s1", "s2")]
    [InlineData("a", "free", "outer", "free")]
    [InlineData("a", "outer", "s1", "outer")]
    [InlineData("a", "s1", "a", "s1")]
    [InlineData("s1", "b", "outer", "other")]
    [InlineData("free", "free2", "free", "free2")]
    public void AnEndIsDrawnAtTheOutermostGroupWithoutTheOtherEnd(string source, string target, string drawnSource, string drawnTarget)
    {
        var diagram = Nested();

        diagram.Connect(Link("ab", source, target, type: "apart"));

        var link = LinkOf(diagram);
        Assert.Equal((source, target), (link.Source.ElementId, link.Target.ElementId));
        var plain = Nested();
        plain.Connect(Link("ab", drawnSource, drawnTarget));
        Assert.Equal(Text(LinkOf(plain).Route), Text(link.Route));
    }

    [Fact]
    public void ALinkOfAnotherTypeEndsAtItsElements()
    {
        var diagram = Nested();

        diagram.Connect(Link("ab", "a", "b"));
        var plain = LinkOf(diagram).Route;
        diagram.Replace(LinkOf(diagram) with { Type = "apart" });

        Assert.Equal((140d, 640d), (plain[0].X, plain[^1].X));
        Assert.Equal("340,100 600,100", Text(LinkOf(diagram).Route));
        diagram.Undo();
        Assert.Equal(plain, LinkOf(diagram).Route);
    }

    [Theory]
    [InlineData("s1", "340,100")]
    [InlineData("outer", "350,50")]
    public void AnElementOnTheFrameOfItsGroupKeepsItsOwnEnd(string parent, string first)
    {
        var diagram = Nested();
        diagram.Add(new DiagramNode { Id = "g", Type = "gateway", ParentId = parent, Attachment = new DiagramAttachment(DiagramSide.Right, 0.25), Bounds = new DiagramRect(0, 0, 20, 20) });
        diagram.Connect(Link("ab", "g", "b", type: "apart"));

        Assert.Equal(first, Text([LinkOf(diagram).Route[0]]));
    }

    [Fact]
    public void TheEndsFollowTheirGroupsAndNotTheElementsInside()
    {
        var diagram = Nested();
        diagram.Connect(Link("ab", "a", "b", type: "apart"));
        var route = LinkOf(diagram).Route;

        diagram.Move(["b"], new DiagramPoint(0, 20));
        Assert.Equal(route, LinkOf(diagram).Route);

        diagram.Move(["other"], new DiagramPoint(50, 0));
        Assert.Equal("340,100 650,100", Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void AnElementMovedToAnotherGroupMovesTheEndInTheSameStep()
    {
        var diagram = Nested();
        diagram.Connect(Link("ab", "a", "b", type: "apart"));

        diagram.SetParent(["b"], null);
        Assert.Equal("340,100 640,100", Text(LinkOf(diagram).Route));
        diagram.SetParent(["b"], "s2");
        Assert.Equal((160d, 180d), (LinkOf(diagram).Route[0].X, LinkOf(diagram).Route[^1].X));

        diagram.Undo();
        Assert.Equal("340,100 640,100", Text(LinkOf(diagram).Route));
        diagram.Undo();
        Assert.Equal("340,100 600,100", Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void AFoldedGroupTakesTheEndAtItsHeaderAndGivesItBack()
    {
        var diagram = Nested();
        diagram.Connect(Link("ab", "a", "b", type: "apart"));
        var route = LinkOf(diagram).Route;

        Fold(diagram, "s1", true);
        Assert.Equal(route, LinkOf(diagram).Route);
        Fold(diagram, "outer", true);
        Assert.Equal(20, LinkOf(diagram).Route[0].Y);
        Fold(diagram, "outer", false);

        Assert.Equal(route, LinkOf(diagram).Route);
    }

    [Fact]
    public void LinksBetweenTheSameGroupsRunInParallel()
    {
        var diagram = Nested();

        diagram.Connect(Link("ab", "a", "b", type: "apart"));
        diagram.Connect(Link("cb", "c", "b", type: "apart"));

        Assert.Equal(["340,95 600,95", "340,105 600,105"], diagram.Snapshot.Links.Select(static x => Text(x.Route)));
    }

    [Fact]
    public void AHandmadeRouteIsMadeForTheGroups()
    {
        var diagram = Nested();
        diagram.Connect(Link("ab", "a", "b", type: "apart"));
        diagram.Replace(LinkOf(diagram) with { Route = Points("340,50 400,50 400,150 600,150"), RouteState = DiagramRouteState.Manual });
        Assert.Equal("340,50 400,50 400,150 600,150", Text(LinkOf(diagram).Route));

        diagram.Move(["b"], new DiagramPoint(0, 20));
        Assert.Equal("340,50 400,50 400,150 600,150", Text(LinkOf(diagram).Route));
        diagram.Move(["other"], new DiagramPoint(0, 20));
        Assert.Equal("340,50 400,50 400,170 600,170", Text(LinkOf(diagram).Route));

        var loaded = new Diagram(Apart);
        Assert.Empty(loaded.LoadJson(diagram.ToJson()));
        Assert.Equal((Text(LinkOf(diagram).Route), DiagramRouteState.Manual), (Text(LinkOf(loaded).Route), LinkOf(loaded).RouteState));

        Fold(diagram, "outer", true);
        Assert.NotEqual("340,50 400,50 400,170 600,170", Text(LinkOf(diagram).Route));
        Fold(diagram, "outer", false);
        Assert.Equal(("340,50 400,50 400,170 600,170", DiagramRouteState.Manual), (Text(LinkOf(diagram).Route), LinkOf(diagram).RouteState));
    }

    [Fact]
    public void AHandmadeRouteWhoseGroupChangesInTheSameChangeFitsTheNewOne()
    {
        var diagram = Nested();
        diagram.Connect(Link("ab", "a", "b", type: "apart"));

        diagram.Write(null, DiagramChangeOrigin.Api, editor =>
        {
            editor.Replace(LinkOf(diagram) with { Route = Points("340,50 400,50 400,150 600,150"), RouteState = DiagramRouteState.Manual });
            editor.SetParent(["b"], null);
        });

        Assert.Equal("340,50 400,50 400,100 640,100", Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void GroupsThatDoNotFoldTakeTheEndsToo()
    {
        var diagram = new Diagram(Schema with { LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "apart", EndsAtGroup = true }] });
        diagram.Add(Group("g", 0, 0, 340, 200));
        diagram.Add(Node("a", 40, 80, "g"));
        diagram.Add(Node("b", 600, 75));

        diagram.Connect(Link("ab", "a", "b", type: "apart"));

        Assert.Equal("340,100 600,100", Text(LinkOf(diagram).Route));
    }

    [Fact]
    public void TheShownEndsTellTwoDiagramsApart()
    {
        var diagram = Nested();
        var none = Trees(diagram);
        diagram.Connect(Link("ab", "a", "b", type: "apart"));
        var outer = Trees(diagram);
        diagram.SetParent(["a"], "s2");
        var same = Trees(diagram);
        diagram.SetParent(["a"], null);
        var other = Trees(diagram);

        Assert.True(outer.SameShown(same));
        Assert.False(outer.SameShown(none));
        Assert.False(none.SameShown(outer));
        Assert.False(outer.SameShown(other));

        static Internal.TreeIndex Trees(Diagram diagram) => diagram.Snapshot.TreesOf(diagram.Index);
    }

    [Fact]
    public void ASavedDiagramShowsTheSameEnds()
    {
        var diagram = Nested();
        diagram.Connect(Link("ab", "a", "b", type: "apart"));
        diagram.Connect(Link("ac", "a", "c", type: "apart"));

        var loaded = new Diagram(Apart);
        Assert.Empty(loaded.LoadJson(diagram.ToJson()));

        Assert.Equal(diagram.Snapshot.Links.Select(static x => Text(x.Route)), loaded.Snapshot.Links.Select(static x => Text(x.Route)));
    }

    private static Diagram Nested()
    {
        var diagram = new Diagram(Apart);
        diagram.Add(Group("outer", 0, 0, 340, 200));
        diagram.Add(Group("s1", 20, 40, 140, 120, "outer"));
        diagram.Add(Group("s2", 180, 40, 140, 120, "outer"));
        diagram.Add(Group("other", 600, 0, 300, 200));
        diagram.Add(Node("a", 40, 80, "s1"));
        diagram.Add(Node("c", 200, 80, "s2"));
        diagram.Add(Node("b", 640, 75, "other"));
        diagram.Add(Node("free", 600, 300));
        diagram.Add(Node("free2", 900, 300));
        return diagram;
    }

    private static DiagramLink LinkOf(Diagram diagram) => (DiagramLink)diagram.Find("ab")!;

    private static void Fold(Diagram diagram, string id, bool folded) => diagram.Replace((DiagramGroup)diagram.Find(id)! with { Collapsed = folded });
}
