namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class HighlightedIdsTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "box", ConnectsAsWhole = true }],
        GroupTypes = [new DiagramGroupType { Name = "area", Collapsible = true, ConnectsAsWhole = true }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }]
    };

    public HighlightedIdsTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Theory]
    [InlineData("a", "a")]
    [InlineData("a,ab", "a,ab")]
    [InlineData("g", "g")]
    [InlineData("g,c,cd", "c,cd,g")]
    [InlineData("missing", "")]
    public void OnlyTheElementsAreMarked(string highlighted, string expected)
    {
        var cut = RenderView(CreateDiagram(), highlighted.Split(','));

        Assert.NotNull(cut.Find("svg.mussel-diagram-canvas").GetAttribute("data-highlighting"));
        Assert.Equal(expected.Split(',', StringSplitOptions.RemoveEmptyEntries), Marked(cut));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NothingIsMarkedWithoutIds(bool isEmpty)
    {
        var cut = RenderView(CreateDiagram(), isEmpty ? [] : null);

        Assert.Null(cut.Find("svg.mussel-diagram-canvas").GetAttribute("data-highlighting"));
        Assert.Empty(Marked(cut));
    }

    [Fact]
    public async Task AFoldedGroupIsMarkedForWhatItHolds()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, ["x"]);
        Assert.Equal(["x"], Marked(cut));

        await cut.InvokeAsync(() => diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true }));
        Assert.Equal(["g"], Marked(cut));

        await cut.InvokeAsync(diagram.Undo);
        Assert.Equal(["x"], Marked(cut));
    }

    [Fact]
    public async Task AnElementThatComesLaterIsMarked()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram, ["later", "h"]);

        await cut.InvokeAsync(() => diagram.Add(new DiagramNode { Id = "later", Type = "box", Bounds = new DiagramRect(1050, 100, 100, 50), ParentId = "h" }));

        Assert.Equal(["h", "later"], Marked(cut));
    }

    [Fact]
    public void OnlyTheElementsThatChangeAreDrawnAgain()
    {
        var badges = new Dictionary<string, DiagramOverlay> { ["a"] = new() { Badges = [new DiagramBadge { Kind = "count", Text = "1" }] }, ["b"] = new() { Badges = [new DiagramBadge { Kind = "count", Text = "2" }] } };
        DiagramBadgeKind[] kinds = [new() { Name = "count" }];
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.Overlays, badges).Add(static p => p.BadgeKinds, kinds));
        Assert.Equal(0, Again(() => Highlight(cut, "missing")));
        Assert.Equal(3, Again(() => Highlight(cut, "a", "ab")));
        Assert.Equal(["a", "ab"], Marked(cut));
        Assert.NotNull(cut.Find(".mussel-diagram-badge-set[data-for='a']").GetAttribute("data-highlighted"));
        Assert.Null(cut.Find(".mussel-diagram-badge-set[data-for='b']").GetAttribute("data-highlighted"));

        Assert.Equal(0, Again(() => Highlight(cut, "ab", "a")));
        Assert.Equal(3, Again(() => Highlight(cut, "a", "b")));
        Assert.Equal(4, Again(() => Highlight(cut)));

        int Again(Action change)
        {
            var before = Drawings();
            change();
            return Drawings() - before;
        }

        int Drawings() =>
            cut.FindComponents<DiagramBoxView>().Sum(static x => x.RenderCount) + cut.FindComponents<DiagramLinkView>().Sum(static x => x.RenderCount) + cut.FindComponents<DiagramBadgesView>().Sum(static x => x.RenderCount);
    }

    private static void Highlight(IRenderedComponent<MusselDiagramView> cut, params string[] ids) =>
        cut.Render(x => x.Add(static p => p.HighlightedIds, ids));

    private static IEnumerable<string> Marked(IRenderedComponent<MusselDiagramView> cut) =>
        cut.FindAll("[data-id][data-highlighted]").Select(static x => x.GetAttribute("data-id")!).Order(StringComparer.Ordinal);

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        using (diagram.BeginUpdate())
        {
            diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(400, 0, 400, 300) });
            diagram.Add(new DiagramGroup { Id = "i", Type = "area", Bounds = new DiagramRect(420, 150, 200, 120), ParentId = "g" });
            diagram.Add(new DiagramGroup { Id = "h", Type = "area", Bounds = new DiagramRect(1000, 0, 300, 300) });
            foreach (var (id, x, y, parent) in new[] { ("a", 0d, 0d, null), ("b", 200d, 0d, null), ("c", 450d, 50d, "g"), ("d", 600d, 50d, "g"), ("x", 450d, 200d, "i"), ("f", 1050d, 50d, "h") })
            {
                diagram.Add(new DiagramNode { Id = id, Type = "box", Bounds = new DiagramRect(x, y, 100, 50), ParentId = parent });
            }

            foreach (var (from, to) in new[] { ("a", "b"), ("b", "c"), ("c", "d"), ("d", "f") })
            {
                diagram.Connect(new DiagramLink { Id = from + to, Type = "arrow", Source = new DiagramLinkEnd(from), Target = new DiagramLinkEnd(to) });
            }
        }

        diagram.ClearHistory();
        return diagram;
    }

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram diagram, IReadOnlyCollection<string>? highlighted) =>
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.HighlightedIds, highlighted));
}
