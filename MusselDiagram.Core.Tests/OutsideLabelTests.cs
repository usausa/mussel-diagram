namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class OutsideLabelTests
{
    private static readonly DiagramSchema Named = Schema with
    {
        NodeTypes =
        [
            .. Schema.NodeTypes,
            NamedType("below", DiagramLabelPlacement.Below),
            NamedType("above", DiagramLabelPlacement.Above),
            NamedType("before", DiagramLabelPlacement.Before),
            NamedType("after", DiagramLabelPlacement.After),
            NamedType("inside", DiagramLabelPlacement.Bottom),
            NamedType("ellipse", DiagramLabelPlacement.Below) with { Look = new DiagramLook { Shape = DiagramShape.Ellipse } },
            NamedType("port", DiagramLabelPlacement.Below) with { Ports = [new DiagramPortDefinition { Id = "out", Side = DiagramSide.Bottom }, new DiagramPortDefinition { Id = "far", Side = DiagramSide.Bottom, Offset = 40 }] },
            NamedType("stacked", DiagramLabelPlacement.Below) with
            {
                Slots =
                [
                    new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.Below, Width = 120 },
                    new DiagramLabelSlot { Name = "detail", Placement = DiagramLabelPlacement.Below, Width = 80, Format = new DiagramTextFormat { Alignment = DiagramTextAlignment.End } },
                    new DiagramLabelSlot { Name = "note", Placement = DiagramLabelPlacement.Below, DefaultText = "note" }
                ]
            }
        ],
        GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content, Slots = [new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.Below, Width = 120 }] }],
        LinkTypes = [.. Schema.LinkTypes, new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved }]
    };

    [Theory]
    [InlineData("below", 0, 200, 24, 71)]
    [InlineData("above", 0, -200, 24, -23)]
    [InlineData("before", -200, 0, -52, 24)]
    [InlineData("after", 200, 0, 100, 24)]
    [InlineData("below", 0, -200, 24, 0)]
    [InlineData("below", 200, 0, 48, 24)]
    [InlineData("inside", 0, 200, 24, 48)]
    [InlineData("ellipse", 0, 200, 24, 71)]
    public void ALinkThatLeavesWhereTheNameIsStartsOutsideTheName(string type, double x, double y, double startX, double startY)
    {
        Assert.All(
            [Link("ab", "a", "b"), Link("ab", "b", "a")],
            link =>
            {
                var diagram = Pair(type, x, y, link);

                diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

                var route = Route(diagram, "ab");
                Assert.Equal((new DiagramPoint(startX, startY), 2), (route[link.Source.ElementId == "a" ? 0 : 1], route.Length));
            });
    }

    [Theory]
    [InlineData(40, 14, 71)]
    [InlineData(40, 30, 48)]
    [InlineData(10, 8, 71)]
    [InlineData(10, 10, 48)]
    public void ALinkBesideTheNameStartsAtTheElement(double width, double offset, double y)
    {
        var diagram = new Diagram(Named with { GridSize = 0 });
        diagram.Add(Box("a", "below", 0, 0) with { Bounds = new DiagramRect(0, 0, 100, 48), Label = "name" });
        diagram.Add(Box("b", "server", 50 + offset - 10, 200) with { Bounds = new DiagramRect(50 + offset - 10, 200, 20, 20) });
        diagram.Connect(Link("ab", "a", "b"));

        diagram.Fit([new("a", "label", new DiagramSize(width, 15))]);

        Assert.Equal([new DiagramPoint(50 + offset, y), new DiagramPoint(50 + offset, 200)], Route(diagram, "ab"));
    }

    [Theory]
    [InlineData("after", -14, 48)]
    [InlineData("after", -13, 100)]
    [InlineData("after", 13, 100)]
    [InlineData("after", 14, 48)]
    [InlineData("before", 13, -52)]
    [InlineData("before", 14, 0)]
    public void ALinkAboveOrBelowANameAtTheSideStartsAtTheElement(string type, double offset, double x)
    {
        var diagram = new Diagram(Named with { GridSize = 0 });
        diagram.Add(Box("a", type, 0, 0) with { Bounds = new DiagramRect(0, 0, 48, 100), Label = "name" });
        diagram.Add(Box("b", "server", 0, 0) with { Bounds = new DiagramRect(x < 24 ? -220 : 200, 40 + offset, 20, 20) });
        diagram.Connect(Link("ab", "a", "b"));

        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

        Assert.Equal([new DiagramPoint(x, 50 + offset), new DiagramPoint(x < 24 ? -200 : 200, 50 + offset)], Route(diagram, "ab"));
    }

    [Fact]
    public void StraightAndCurvedLinksStopBeforeTheName()
    {
        var (straight, straightPast) = Routes("line");
        var (curve, curvePast) = Routes("curve");

        Assert.Equal((new DiagramPoint(36, 48), new DiagramPoint(112, 200)), (straight[0], straight[^1]));
        Assert.Equal([(47.5, 71), (112, 200)], straightPast.Select(Rounded));
        Assert.Equal(new DiagramPoint(36, 48), curve[0]);
        Assert.Equal([new DiagramPoint(36, 71), curve[^1]], [curvePast[0], curvePast[^1]]);
        Assert.Equal(36, curvePast[1].X);

        static (ImmutableArray<DiagramPoint> Before, ImmutableArray<DiagramPoint> Past) Routes(string type)
        {
            var diagram = Pair("below", 100, 200, Link("ab", "a", "b", type: type));
            var before = Route(diagram, "ab");
            diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);
            return (before, Route(diagram, "ab"));
        }
    }

    [Fact]
    public void AStraightBranchPassesTheNamesFromTheOutlinesOfItsPaths()
    {
        var diagram = new Diagram(Named with
        {
            NodeTypes =
            [
                NamedType("upper", DiagramLabelPlacement.Below) with { Look = new DiagramLook { Shape = DiagramShape.Path, Path = "M0,0H1V0.5H0Z" } },
                NamedType("lower", DiagramLabelPlacement.Above) with { Look = new DiagramLook { Shape = DiagramShape.Path, Path = "M0,0.5H1V1H0Z" } }
            ]
        });
        diagram.Add(Box("a", "upper", 0, 0));
        diagram.Add(Box("b", "lower", 100, 200));

        Assert.Equal(((24, 24), (124, 224)), Branch());

        diagram.Fit([new("a", "label", new DiagramSize(40, 15)), new("b", "label", new DiagramSize(40, 15))]);

        Assert.Equal(((47.5, 71), (100.5, 177)), Branch());

        ((double X, double Y) Start, (double X, double Y) End) Branch()
        {
            var (start, end) = LinkEnds.Anchors(diagram.Index.EndOf(Find(diagram, "a"), null), diagram.Index.EndOf(Find(diagram, "b"), null), DiagramLineForm.Straight, 0, new DiagramTreeLayout());
            return (Rounded(start.Position), Rounded(end.Position));
        }
    }

    [Fact]
    public void ALinkTurnsOutsideTheName()
    {
        var diagram = Pair("below", 300, 100);

        diagram.Fit([new("a", "label", new DiagramSize(40, 60))]);

        Assert.Equal(new DiagramPoint(48, 24), Route(diagram, "ab")[0]);

        diagram.Replace(Find(diagram, "b") with { Bounds = new DiagramRect(90, 300, 48, 48) });

        var route = Route(diagram, "ab");
        Assert.Equal((new DiagramPoint(24, 116), 24), (route[0], route[1].X));
        Assert.True(route[1].Y >= 136);

        diagram.Replace(Find(diagram, "b") with { Bounds = new DiagramRect(90, 54, 20, 100) });

        route = Route(diagram, "ab");
        Assert.Equal((new DiagramPoint(24, 116), new DiagramPoint(90, 104)), (route[0], route[^1]));
        Assert.False(OrthogonalRouter.Crosses(route, new DiagramRect(0, 48, 48, 68)));
    }

    [Fact]
    public void ALinkAtAPortReachesThePortThroughTheName()
    {
        var diagram = new Diagram(Named);
        diagram.Add(Box("a", "port", 0, 0));
        diagram.Add(Box("b", "server", 200, 200));
        diagram.Connect(Link("near", "a", "b", "out"));
        diagram.Connect(Link("far", "a", "b", "far"));
        var far = Route(diagram, "far");

        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

        var near = Route(diagram, "near");
        Assert.Equal((new DiagramPoint(16, 48), 16), (near[0], near[1].X));
        Assert.True(near[1].Y >= 91);
        Assert.Equal(far, Route(diagram, "far"));
        Assert.Equal(new DiagramPoint(32, 88), far[0]);
    }

    [Theory]
    [InlineData("arrow", 33, 71)]
    [InlineData("arrow", 32, 48)]
    [InlineData("arrow", 10, 48)]
    [InlineData("line", 34, 71)]
    [InlineData("line", 32, 48)]
    public void ANameThatLeavesNoRoomForTheLinkIsIgnored(string type, double gap, double start)
    {
        var diagram = Pair("below", 0, 48 + gap, Link("ab", "a", "b", type: type));

        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

        Assert.Equal([(24, start), (24, 48 + gap)], Route(diagram, "ab").Select(Rounded));
    }

    [Fact]
    public void NamesOnOneSideCountTogetherWhereTheirAlignmentPutsThem()
    {
        var diagram = Pair("stacked", 0, 300);
        diagram.Fit([new("a", "label", new DiagramSize(60, 15)), new("a", "detail", new DiagramSize(20, 12)), new("a", "note", new DiagramSize(30, 14))]);

        Assert.Equal([new LabelExtent(DiagramSide.Bottom, -34, 34, 37)], diagram.Index.LabelsOf(Find(diagram, "a")));

        diagram.Replace(Find(diagram, "a") with { Texts = ImmutableDictionary<string, string>.Empty.Add("detail", "detail") });

        Assert.Equal([new LabelExtent(DiagramSide.Bottom, -34, 44, 49)], diagram.Index.LabelsOf(Find(diagram, "a")));
        Assert.Equal(new DiagramPoint(24, 97), Route(diagram, "ab")[0]);

        diagram.Replace(Find(diagram, "a") with { Label = null, Texts = [] });

        Assert.Equal([new LabelExtent(DiagramSide.Bottom, -19, 19, 22)], diagram.Index.LabelsOf(Find(diagram, "a")));
        Assert.Equal(new DiagramPoint(24, 70), Route(diagram, "ab")[0]);
    }

    [Fact]
    public void ASizeIsKeptOnlyForANameOutside()
    {
        var diagram = new Diagram(Named);
        diagram.Add(Box("a", "below", 0, 0));
        diagram.Add(Box("in", "inside", 200, 0));
        diagram.Add(Box("new", "unknown", 400, 0));
        var size = new DiagramSize(40, 15);

        diagram.Fit([new("a", "label", size), new("a", "other", size), new("in", "label", size), new("new", "label", size), new("missing", "label", size)]);

        Assert.Equal([new("label", size)], Find(diagram, "a").LabelSizes);
        Assert.Empty(Find(diagram, "in").LabelSizes);
        Assert.Empty(Find(diagram, "new").LabelSizes);

        diagram.Fit([new("a", "label", default)]);

        Assert.Empty(Find(diagram, "a").LabelSizes);
    }

    [Fact]
    public void OnlyLinksWhoseEndsMoveAreRoutedAgain()
    {
        var diagram = Pair("below", 0, 200);
        diagram.Add(Box("c", "server", 300, 0));
        diagram.Connect(Link("ac", "a", "c"));
        DiagramChangedEventArgs? change = null;
        diagram.Changed += (_, e) => change = e;

        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

        Assert.Equal(["a", "ab"], change!.Updated.Order(StringComparer.Ordinal));
        Assert.Equal((DiagramChangeParts.Label, DiagramChangeParts.Route), (change.GetChanges("a"), change.GetChanges("ab")));

        diagram.Fit([new("a", "label", new DiagramSize(44, 15))]);

        Assert.Equal(["a"], change.Updated);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlySizesMeasuredForTheLastStepGoBackWithIt(bool together)
    {
        var diagram = Pair("below", 0, 200);
        diagram.Add(Box("c", "below", 300, 0));
        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);
        diagram.ClearHistory();
        diagram.MarkSaved();
        var before = diagram.Snapshot;

        diagram.Replace(Find(diagram, "a") with { Label = "longer" });
        MeasuredSize[] sizes = [new("c", "label", new DiagramSize(50, 15)), new("a", "label", new DiagramSize(80, 30))];
        foreach (var message in together ? [sizes] : sizes.Select(static x => new[] { x }))
        {
            diagram.Fit(message);
        }

        Assert.True(diagram.IsModified);
        Assert.Equal(["a"], diagram.UndoStep());
        Assert.True(SnapshotContent.Same(before.Find("a")!, diagram.Find("a")!));
        Assert.Equal(Route(before, "ab"), Route(diagram, "ab"));
        Assert.Equal(new DiagramSize(50, 15), Find(diagram, "c").LabelSizes["label"]);
        Assert.False(diagram.IsModified);
        Assert.False(diagram.CanUndo);

        diagram.Redo();

        Assert.Equal(new DiagramSize(80, 30), Find(diagram, "a").LabelSizes["label"]);
        Assert.Equal(new DiagramPoint(24, 86), Route(diagram, "ab")[0]);
        Assert.Equal(new DiagramSize(50, 15), Find(diagram, "c").LabelSizes["label"]);
    }

    [Fact]
    public void MeasuringANameDoesNotMakeTheDiagramModified()
    {
        var diagram = Pair("below", 0, 200);
        diagram.Add(Box("c", "below", 300, 0));
        diagram.ClearHistory();
        diagram.MarkSaved();

        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

        Assert.False(diagram.IsModified);

        diagram.Move(["a", "b"], new DiagramPoint(0, 10));
        diagram.Fit([new("b", "label", new DiagramSize(40, 15)), new("a", "label", new DiagramSize(60, 20))]);
        Assert.True(diagram.IsModified);
        diagram.Undo();

        Assert.Equal(new DiagramPoint(24, 76), Route(diagram, "ab")[0]);
        Assert.False(diagram.IsModified);

        diagram.Move(["c"], new DiagramPoint(0, 10));
        Assert.True(diagram.IsModified);

        diagram.Replace(Find(diagram, "a") with { Label = "longer" });
        diagram.MarkSaved();
        diagram.Fit([new("a", "label", new DiagramSize(80, 15))]);
        Assert.False(diagram.IsModified);
    }

    [Fact]
    public void AnUndoSelectsOnlyWhatTheStepWasMeantFor()
    {
        var diagram = new Diagram(Named);
        diagram.Add(Group("g", 0, 0, 10, 10) with { Type = "fit", Label = "name" });
        diagram.Add(Node("a", 0, 0, "g"));
        diagram.Add(Node("n", 200, 0, "g"));

        diagram.Move(["n"], new DiagramPoint(100, 0));
        diagram.Fit([new("g", "label", new DiagramSize(40, 15))]);

        Assert.Equal(["n"], diagram.UndoStep());
    }

    [Fact]
    public void SizesOfNamesAreSavedAndUnusableOnesAreLeftOut()
    {
        var diagram = Pair("below", 0, 200);
        diagram.Fit([new("a", "label", new DiagramSize(40, 15))]);

        var json = diagram.ToJson();
        var loaded = new Diagram(Named);
        Assert.Empty(loaded.LoadJson(json));

        Assert.Contains("\"labelSizes\":{\"label\":{\"width\":40,\"height\":15}}", json.ReplaceLineEndings(string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(new DiagramSize(40, 15), Find(loaded, "a").LabelSizes["label"]);
        Assert.Equal(Route(diagram, "ab"), Route(loaded, "ab"));

        Assert.Empty(loaded.LoadJson("""{ "format": "mussel-diagram", "version": 1, "nodes": [{ "id": "a", "type": "below", "x": 0, "y": 0, "labelSizes": { "label": { "width": 0, "height": 15 }, "x": null, "y": { "width": 3e12, "height": 1 }, "z": { "width": 1, "height": 2 } } }] }"""));
        Assert.Equal([new("z", new DiagramSize(1, 2))], Find(loaded, "a").LabelSizes);
    }

    private static DiagramNodeType NamedType(string name, DiagramLabelPlacement placement) =>
        new() { Name = name, Size = new DiagramSize(48, 48), Slots = [new DiagramLabelSlot { Name = "label", Placement = placement, Width = 120 }] };

    private static DiagramNode Box(string id, string type, double x, double y) =>
        new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, 48, 48), Label = id };

    private static Diagram Pair(string type, double x, double y, DiagramLink? link = null)
    {
        var diagram = new Diagram(Named);
        diagram.Add(Box("a", type, 0, 0));
        diagram.Add(Box("b", "server", x, y));
        diagram.Connect(link ?? Link("ab", "a", "b"));
        return diagram;
    }

    private static DiagramNode Find(Diagram diagram, string id) => (DiagramNode)diagram.Find(id)!;

    private static ImmutableArray<DiagramPoint> Route(Diagram diagram, string id) => Route(diagram.Snapshot, id);

    private static ImmutableArray<DiagramPoint> Route(DiagramSnapshot snapshot, string id) => ((DiagramLink)snapshot.Find(id)!).Route;

    private static (double X, double Y) Rounded(DiagramPoint point) => (Math.Round(point.X, 5), Math.Round(point.Y, 5));
}
