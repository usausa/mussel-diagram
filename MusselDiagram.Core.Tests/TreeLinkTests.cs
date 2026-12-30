namespace MusselDiagram;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class TreeLinkTests
{
    private static readonly DiagramSchema TreeSchema = Schema with
    {
        NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "gateway", Size = new DiagramSize(40, 40), Attachable = true }],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "branch", Tree = true }]
    };

    [Fact]
    public void MovingANodeMovesWhatItsTreeLinksReachInOneStep()
    {
        var diagram = new Diagram(TreeSchema);
        diagram.Add(Group("vpc", 600, 0, 300, 200));
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 200, 0));
        diagram.Add(Node("c", 400, 0));
        diagram.Add(Node("d", 0, 300));
        diagram.Add(Node("e", 400, 300));
        diagram.Add(Node("h", 640, 40, "vpc"));
        diagram.Connect(Branch("ab", "a", "b"));
        diagram.Connect(Branch("bc", "b", "c"));
        diagram.Connect(Branch("bvpc", "b", "vpc"));
        diagram.Connect(Link("ad", "a", "d"));
        diagram.Connect(Branch("ec", "e", "c"));
        diagram.ClearHistory();
        DiagramChangedEventArgs? change = null;
        diagram.Changed += (_, e) => change = e;

        diagram.Move(["a"], new DiagramPoint(10, 5));

        Assert.Equal(new DiagramRect(10, 5, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramRect(210, 5, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(410, 5, 100, 50), Bounds(diagram, "c"));
        Assert.Equal(new DiagramRect(610, 5, 300, 200), Bounds(diagram, "vpc"));
        Assert.Equal(new DiagramRect(650, 45, 100, 50), Bounds(diagram, "h"));
        Assert.Equal(new DiagramRect(0, 300, 100, 50), Bounds(diagram, "d"));
        Assert.Equal(new DiagramRect(400, 300, 100, 50), Bounds(diagram, "e"));
        Assert.Equal("vpc", ((DiagramBox)diagram.Find("h")!).ParentId);
        Assert.NotNull(change);
        Assert.Equal(DiagramChangeParts.Position, change.GetChanges("c"));
        Assert.Equal(["a"], diagram.UndoStep());
        Assert.Equal(new DiagramRect(400, 0, 100, 50), Bounds(diagram, "c"));
        Assert.Equal(new DiagramRect(640, 40, 100, 50), Bounds(diagram, "h"));
    }

    [Fact]
    public void TreeLinksAreFollowedForwardAndEachElementMovesOnce()
    {
        var diagram = new Diagram(TreeSchema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 200, 0));
        diagram.Add(Node("c", 400, 0));
        diagram.Add(Node("d", 600, 0));
        diagram.Add(Node("e", 0, 300));
        diagram.Add(Node("f", 200, 300));
        diagram.Connect(Branch("ab", "a", "b"));
        diagram.Connect(Branch("bc", "b", "c"));
        diagram.Connect(Branch("ca", "c", "a"));
        diagram.Connect(Branch("ad", "a", "d"));
        diagram.Connect(Branch("bd", "b", "d"));
        diagram.Connect(Branch("ef", "e", "f"));

        diagram.Move(["b", "a"], new DiagramPoint(0, 10));
        diagram.Move(["f"], new DiagramPoint(0, 100));

        Assert.All(["a", "b", "c", "d"], x => Assert.Equal(10, Bounds(diagram, x).Y));
        Assert.Equal(300, Bounds(diagram, "e").Y);
        Assert.Equal(400, Bounds(diagram, "f").Y);
    }

    [Fact]
    public void NodesOnAFrameNeitherFollowNorCarryAlongTreeLinks()
    {
        var diagram = new Diagram(TreeSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(new DiagramNode { Id = "gw", Type = "gateway", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "vpc", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        diagram.Add(Node("a", 600, 0));
        diagram.Add(Node("m", 600, 300));
        diagram.Connect(Branch("agw", "a", "gw"));
        diagram.Connect(Branch("gwm", "gw", "m"));

        diagram.Move(["a"], new DiagramPoint(10, 0));
        Assert.Equal(new DiagramRect(180, -20, 40, 40), Bounds(diagram, "gw"));

        diagram.Move(["vpc"], new DiagramPoint(0, 50));
        Assert.Equal(new DiagramRect(180, 30, 40, 40), Bounds(diagram, "gw"));
        Assert.Equal(new DiagramRect(600, 300, 100, 50), Bounds(diagram, "m"));

        diagram.Move(["gw"], new DiagramPoint(100, 0));
        Assert.Equal(new DiagramRect(280, 30, 40, 40), Bounds(diagram, "gw"));
        Assert.Equal(new DiagramRect(600, 300, 100, 50), Bounds(diagram, "m"));
        Assert.Equal(new DiagramRect(610, 0, 100, 50), Bounds(diagram, "a"));
    }

    [Fact]
    public void AlignAndDistributeLeaveOutWhatAnotherTargetCarries()
    {
        var diagram = new Diagram(TreeSchema);
        diagram.Add(Node("root", 0, 0));
        diagram.Add(Node("left", 200, 100));
        diagram.Add(Node("right", 260, 200));
        diagram.Add(Node("leaf", 400, 100));
        diagram.Add(Node("x", 600, 0));
        diagram.Add(Node("y", 700, 50));
        diagram.Add(Node("z", 800, 100));
        diagram.Connect(Branch("rl", "root", "left"));
        diagram.Connect(Branch("rr", "root", "right"));
        diagram.Connect(Branch("ll", "left", "leaf"));
        diagram.Connect(Branch("xy", "x", "y"));
        diagram.Connect(Branch("yx", "y", "x"));
        var snapshot = diagram.Snapshot;
        var index = diagram.Index;

        Assert.Empty(Arrangement.Align(snapshot, index, ["root", "left"], AlignEdge.Left));
        Assert.Equal(1, Arrangement.Arrangeable(snapshot, index, ["root", "left"]));
        Assert.Equal([("left", default), ("right", new DiagramPoint(-60, 0))], Arrangement.Align(snapshot, index, ["leaf", "left", "right"], AlignEdge.Left));
        Assert.Empty(Arrangement.Distribute(snapshot, index, ["root", "left", "right"], true));
        Assert.Equal([("x", default), ("z", new DiagramPoint(0, -100))], Arrangement.Align(snapshot, index, ["y", "x", "z"], AlignEdge.Top));
        Assert.Equal([("x", default), ("z", new DiagramPoint(0, -100))], Arrangement.Align(snapshot, index, ["x", "y", "z"], AlignEdge.Top));
    }

    [Fact]
    public void AnElementThatAStillTargetReachesFirstStaysWhenAligningOrDistributing()
    {
        var diagram = new Diagram(TreeSchema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 200, 100));
        diagram.Add(Node("e", 100, 300));
        diagram.Add(Node("p", 0, 500));
        diagram.Add(Node("q", 120, 500));
        diagram.Add(Node("r", 600, 500));
        diagram.Add(Node("f", 60, 800));
        diagram.Connect(Branch("ae", "a", "e"));
        diagram.Connect(Branch("be", "b", "e"));
        diagram.Connect(Branch("pf", "p", "f"));
        diagram.Connect(Branch("qf", "q", "f"));

        diagram.Write(null, DiagramChangeOrigin.User, editor => editor.MoveEach(Arrangement.Align(diagram.Snapshot, diagram.Index, ["a", "b"], AlignEdge.Left)));
        diagram.Write(null, DiagramChangeOrigin.User, editor => editor.MoveEach(Arrangement.Distribute(diagram.Snapshot, diagram.Index, ["r", "q", "p"], true)));

        Assert.Equal(new DiagramRect(0, 100, 100, 50), Bounds(diagram, "b"));
        Assert.Equal(new DiagramRect(100, 300, 100, 50), Bounds(diagram, "e"));
        Assert.Equal(new DiagramRect(300, 500, 100, 50), Bounds(diagram, "q"));
        Assert.Equal(new DiagramRect(60, 800, 100, 50), Bounds(diagram, "f"));

        diagram.Undo();
        diagram.Undo();
        diagram.Write(null, DiagramChangeOrigin.User, editor => editor.MoveEach(Arrangement.Align(diagram.Snapshot, diagram.Index, ["b", "a"], AlignEdge.Left)));

        Assert.Equal(new DiagramRect(-100, 300, 100, 50), Bounds(diagram, "e"));
    }

    [Fact(Timeout = 30_000)]
    public Task AligningManySelectedElementsWithTreeLinksRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                const int count = 50_000;
                var index = new Diagram(TreeSchema).Index;
                var editor = new SnapshotEditor(DiagramSnapshot.Empty, index) { SkipRoutes = true };
                for (var i = 0; i < count; i++)
                {
                    editor.Add(Node($"n{i}", i * 10, 0));
                }

                for (var i = 0; i < count; i += 2)
                {
                    editor.Add(Branch($"b{i}", $"n{i}", $"n{i + 1}"));
                }

                editor.Complete();
                var snapshot = editor.Build(0);
                var selection = Enumerable.Range(0, count).Select(static i => $"n{i}").ToList();

                var moves = Arrangement.Align(snapshot, index, selection, AlignEdge.Left);

                Assert.Equal(count / 2, Arrangement.Arrangeable(snapshot, index, selection));
                Assert.Equal(Enumerable.Range(0, count / 2).Select(static i => ($"n{i * 2}", new DiagramPoint(-i * 20, 0))), moves);
            },
            TestContext.Current.CancellationToken);
    }

    private static DiagramLink Branch(string id, string source, string target) => Link(id, source, target, type: "branch");

    private static DiagramRect Bounds(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds;
}
