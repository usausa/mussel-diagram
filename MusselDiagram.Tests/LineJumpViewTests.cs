namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class LineJumpViewTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "dot" }],
        LinkTypes = [new DiagramLinkType { Name = "flow", Jump = DiagramLineJump.Arc }]
    };

    public LineJumpViewTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public void OnlyTheVisibleLineHasTheJumps()
    {
        var cut = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        Assert.Equal("M20,100L145,100A5,5 0 0 1 155,100L270,100", PathOf(cut, "across", "line"));
        Assert.Equal("M20,100L280,100", PathOf(cut, "across", "hit"));
        Assert.Equal("M150,20L150,170", PathOf(cut, "down", "line"));
        Assert.Equal("M150,20L150,180", PathOf(cut, "down", "hit"));
    }

    [Fact]
    public async Task OnlyLinesWithOtherJumpsAreDrawnAgain()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var links = cut.FindComponents<DiagramLinkView>().ToDictionary(static x => x.Instance.Link.Id);
        var before = links.ToDictionary(static x => x.Key, static x => x.Value.RenderCount);

        await cut.InvokeAsync(() => diagram.Move(["c", "d"], new DiagramPoint(40, 0)));

        Assert.Equal((1, 1, 0, 0), (Drawn("across"), Drawn("down"), Drawn("far"), Drawn("under")));
        Assert.Equal("M20,100L185,100A5,5 0 0 1 195,100L270,100", PathOf(cut, "across", "line"));
        Assert.Equal("M20,400L145,400A5,5 0 0 1 155,400L270,400", PathOf(cut, "far", "line"));

        await cut.InvokeAsync(() => diagram.Delete(["down"]));

        Assert.Equal((2, 0, 0), (Drawn("across"), Drawn("far"), Drawn("under")));
        Assert.Equal("M20,100L270,100", PathOf(cut, "across", "line"));

        int Drawn(string id) => links[id].RenderCount - before[id];
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        AddLink(diagram, "across", ("a", 0, 90), ("b", 280, 90));
        AddLink(diagram, "down", ("c", 140, 0), ("d", 140, 180));
        AddLink(diagram, "far", ("e", 0, 390), ("f", 280, 390));
        AddLink(diagram, "under", ("g", 140, 300), ("h", 140, 480));
        return diagram;
    }

    private static void AddLink(Diagram diagram, string id, (string Id, double X, double Y) source, (string Id, double X, double Y) target)
    {
        foreach (var (end, x, y) in new[] { source, target })
        {
            diagram.Add(new DiagramNode { Id = end, Type = "dot", Bounds = new DiagramRect(x, y, 20, 20) });
        }

        diagram.Connect(new DiagramLink { Id = id, Type = "flow", Source = new DiagramLinkEnd(source.Id), Target = new DiagramLinkEnd(target.Id) });
    }

    private static string? PathOf(IRenderedComponent<MusselDiagramView> cut, string id, string part) =>
        cut.Find($"g.mussel-diagram-link[data-id='{id}'] > path.mussel-diagram-link-{part}").GetAttribute("d");
}
