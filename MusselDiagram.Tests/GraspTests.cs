namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class GraspTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "server" }],
        GroupTypes = [new DiagramGroupType { Name = "vpc" }, new DiagramGroupType { Name = "scaling", Kind = DiagramGroupKind.Overlay }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "branch", Tree = true }]
    };

    public GraspTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task ElementsBeingMovedStayDrawnWithTheirLinksAndWhatMovesWithThem()
    {
        var cut = RenderView();
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -5000, 0, 200, 200));

        await cut.InvokeAsync(() => cut.Instance.OnGraspChanged(["g", "root"], []));
        var moving = Drawn(cut);
        await cut.InvokeAsync(() => cut.Instance.OnGraspChanged([], []));

        Assert.Equal("all child g n n-far root root-child", moving);
        Assert.Empty(Drawn(cut));
    }

    [Theory]
    [InlineData("g", "g")]
    [InlineData("n", "n n-far")]
    [InlineData("n-far", "n-far")]
    public async Task WhatIsHeldStaysDrawnWithoutWhatIsInsideIt(string id, string expected)
    {
        var cut = RenderView();
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -5000, 0, 200, 200));

        await cut.InvokeAsync(() => cut.Instance.OnGraspChanged([], [id]));

        Assert.Equal(expected, Drawn(cut));
    }

    [Fact]
    public async Task ElementsHeldInSightAreNotDrawnAgain()
    {
        var cut = RenderView();
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, 0, 0, 2000, 1000));
        var renders = cut.RenderCount;

        await cut.InvokeAsync(() => cut.Instance.OnGraspChanged(["g", "root"], ["far"]));
        await cut.InvokeAsync(() => cut.Instance.OnGraspChanged([], []));

        Assert.Equal(renders, cut.RenderCount);
    }

    [Fact]
    public async Task HeldElementsThatTheAppDeletesAreLeftOut()
    {
        var diagram = CreateDiagram();
        var cut = RenderView(diagram);
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -5000, 0, 200, 200));
        await cut.InvokeAsync(() => cut.Instance.OnGraspChanged(["root", "n"], ["far"]));

        await cut.InvokeAsync(() => diagram.Delete(["n", "far"]));

        Assert.Equal("all child root root-child", Drawn(cut));
    }

    [Fact]
    public async Task TheGraspIsNotReadAfterTheViewIsDisposed()
    {
        var cut = RenderView();
        var bridge = new DiagramScriptBridge(cut.Instance);
        await cut.InvokeAsync(() => bridge.OnViewportChanged(1, -5000, 0, 200, 200));
        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());

        await cut.InvokeAsync(() => bridge.OnGraspChanged(["n"], []));

        Assert.Empty(Drawn(cut));
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(0, 0, 400, 300) });
        diagram.Add(new DiagramNode { Id = "n", Type = "server", Bounds = new DiagramRect(100, 100, 100, 50), ParentId = "g" });
        diagram.Add(new DiagramNode { Id = "root", Type = "server", Bounds = new DiagramRect(0, 400, 100, 50) });
        diagram.Add(new DiagramNode { Id = "child", Type = "server", Bounds = new DiagramRect(200, 400, 100, 50) });
        diagram.Add(new DiagramNode { Id = "far", Type = "server", Bounds = new DiagramRect(600, 100, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "all", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["n", "child"] });
        diagram.Add(new DiagramGroup { Id = "some", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["n", "far"] });
        diagram.Connect(new DiagramLink { Id = "root-child", Type = "branch", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd("child") });
        diagram.Connect(new DiagramLink { Id = "n-far", Type = "arrow", Source = new DiagramLinkEnd("n"), Target = new DiagramLinkEnd("far") });
        return diagram;
    }

    private static string Drawn(IRenderedComponent<MusselDiagramView> cut) =>
        String.Join(' ', cut.FindAll("g.mussel-diagram-node, g.mussel-diagram-group, g.mussel-diagram-link").Select(static x => x.GetAttribute("data-id")).Order(StringComparer.Ordinal));

    private IRenderedComponent<MusselDiagramView> RenderView(Diagram? diagram = null) =>
        Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram ?? CreateDiagram()));
}
