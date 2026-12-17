namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class ContentSizeTests
{
    private static readonly DiagramWriteOptions Skip = new() { History = DiagramHistoryMode.Skip };

    private static readonly string?[] Labels = ["web", "a", "storage for all of the servers", "load balancer", "two\nlines", "three\nshort\nlines", null];

    private static readonly string[] GroupTypes = ["column", "row", "stack", "fit", "plain"];

    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "server", MinSize = new DiagramSize(30, 20) },
            new DiagramNodeType { Name = "note", MinSize = new DiagramSize(40, 36), Sizing = DiagramSizing.Content },
            new DiagramNodeType { Name = "card", MinSize = new DiagramSize(60, 20), Sizing = DiagramSizing.Content, Attachable = true }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "column", Arrangement = new DiagramStackLayout { Direction = DiagramStackDirection.Vertical, Alignment = DiagramStackAlignment.Stretch } },
            new DiagramGroupType { Name = "row", Sizing = DiagramSizing.Content, Collapsible = true, Arrangement = new DiagramStackLayout { Wrap = 2, Alignment = DiagramStackAlignment.Stretch } },
            new DiagramGroupType { Name = "stack", Arrangement = new DiagramStackLayout() },
            new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content, Collapsible = true },
            new DiagramGroupType { Name = "plain" }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }]
    };

    [Fact]
    public void ALineIsAsWideAsItsLongestTextAtOnce()
    {
        var diagram = Create("column", "web", "storage for all of the servers", "a");
        diagram.ClearHistory();
        var changes = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => changes.Add(e);

        diagram.Fit([new("n0", null, new DiagramSize(37, 31)), new("n1", null, new DiagramSize(226, 31)), new("n2", null, new DiagramSize(23, 31))]);
        Assert.Equal([new(226, 36), new(226, 36), new(226, 36)], Sizes(diagram));
        Assert.Single(changes);

        var snapshot = diagram.Snapshot;
        diagram.Fit([new("n0", null, new DiagramSize(37, 31)), new("n2", null, new DiagramSize(23, 31))]);
        Assert.Same(snapshot, diagram.Snapshot);
        Assert.Single(changes);
    }

    [Theory]
    [InlineData("column", 100, 36)]
    [InlineData("row", 40, 50)]
    public void AShortTextDoesNotShrinkTheNodeBesideIt(string type, double width, double height)
    {
        var diagram = Create(type, "a", null);
        diagram.Replace((DiagramNode)diagram.Find("n1")! with { Type = "server" });

        diagram.Fit([new("n0", null, new DiagramSize(23, 31))]);

        Assert.Equal([new(width, height), new(100, 50)], Sizes(diagram));
    }

    [Fact]
    public void ALineFollowsTheTextsThatAreLeft()
    {
        var diagram = Create("column", "web", "storage for all of the servers", "load balancer");
        new MeasuringView(diagram).Update();
        Assert.Equal([new(226, 36), new(226, 36), new(226, 36)], Sizes(diagram));

        diagram.Delete(["n1"]);

        Assert.Equal([new(107, 36), new(107, 36)], Sizes(diagram));
    }

    [Theory]
    [InlineData("column", "load balancer", 107, 36)]
    [InlineData("row", "two\nlines", 40, 46)]
    public void ANodeThatLeavesItsLineTakesTheSizeOfItsText(string type, string label, double width, double height)
    {
        var diagram = Create(type, "web", label);
        new MeasuringView(diagram).Update();
        Assert.Equal(new DiagramSize(width, height), Sizes(diagram)[0]);
        var center = ((DiagramNode)diagram.Find("n0")!).Bounds.Center;

        diagram.SetParent(["n0"], null);
        Assert.Equal(new DiagramSize(40, 36), Sizes(diagram)[0]);
        Assert.Equal(center, ((DiagramNode)diagram.Find("n0")!).Bounds.Center);
        diagram.Undo();
        Assert.Equal(new DiagramSize(width, height), Sizes(diagram)[0]);

        diagram.Replace((DiagramNode)diagram.Find("n0")! with { Type = "card" });
        new MeasuringView(diagram).Update();
        diagram.Replace((DiagramNode)diagram.Find("n0")! with { Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });
        Assert.Equal(new DiagramSize(60, 31), Sizes(diagram)[0]);
        diagram.Undo();

        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Type = "stack" });
        Assert.Equal(new DiagramSize(60, 31), Sizes(diagram)[0]);
    }

    [Fact]
    public void OnlyWhatIsDifferentIsReported()
    {
        var diagram = Create("column", "web", "load balancer");
        new MeasuringView(diagram).Update();
        DiagramChangedEventArgs? change = null;
        diagram.Changed += (_, e) => change = e;

        diagram.Move(["n0"], new DiagramPoint(0, 300));
        Assert.Equal((DiagramChangeParts.Position, DiagramChangeParts.Position), (change!.GetChanges("n0"), change.GetChanges("n1")));

        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Type = "stack" });
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Type = "plain" });
        Assert.Equal(["g"], change.Updated);
    }

    [Fact]
    public void AResizedNodeDoesNotCutTheTextBesideIt()
    {
        var diagram = Create("column", "load balancer", null);
        diagram.Replace((DiagramNode)diagram.Find("n1")! with { Type = "server" });
        new MeasuringView(diagram).Update();
        Assert.Equal([new(107, 36), new(107, 50)], Sizes(diagram));

        diagram.Resize("n1", new DiagramRect(0, 0, 300, 50));
        Assert.Equal([new(300, 36), new(300, 50)], Sizes(diagram));

        diagram.Resize("n1", new DiagramRect(0, 0, 50, 50));
        Assert.Equal([new(107, 36), new(107, 50)], Sizes(diagram));
    }

    [Fact]
    public void TheSizeOfAnotherTextIsNotUsed()
    {
        var diagram = Create("column", "a", "storage for all of the servers");
        var view = new MeasuringView(diagram);
        view.Update();

        diagram.Replace((DiagramNode)diagram.Find("n0")! with { Label = "load balancer" });
        diagram.Delete(["n1"]);
        Assert.Equal([new(226, 36)], Sizes(diagram));
        view.Update();
        Assert.Equal([new(107, 36)], Sizes(diagram));

        diagram.Add(Node("n1", 0, 200, "g") with { Bounds = new DiagramRect(0, 200, 150, 50) });
        diagram.Replace((DiagramNode)diagram.Find("n0")! with { Texts = ImmutableDictionary<string, string>.Empty.Add("note", "a line below the name") });
        diagram.SetParent(["n0"], null);
        Assert.Equal([new(150, 36), new(150, 50)], Sizes(diagram));
    }

    [Fact]
    public void ASizeIsForgottenWithItsNode()
    {
        var diagram = Create("column", "load balancer");
        var view = new MeasuringView(diagram);
        view.Update();

        diagram.Delete(["n0"]);
        AddAgain();
        Assert.Equal([new(100, 50)], Sizes(diagram));

        view.Update();
        Assert.Equal([new(107, 36)], Sizes(diagram));
        diagram.Undo();
        Assert.Empty(diagram.Snapshot.Nodes);
        AddAgain();
        Assert.Equal([new(100, 50)], Sizes(diagram));

        void AddAgain()
        {
            diagram.Add(Node("n0", 0, 0, "g", "note") with { Label = "load balancer" });
            diagram.Move(["n0"], new DiagramPoint(0, 10));
        }
    }

    [Fact]
    public void ANodeThatWasJustAddedKeepsTheSizeOfItsText()
    {
        var diagram = Create("column", "load balancer");
        new MeasuringView(diagram).Update();

        diagram.Add(Node("n1", 0, 200, "g") with { Bounds = new DiagramRect(0, 200, 150, 50) });
        Assert.Equal([new(150, 36), new(150, 50)], Sizes(diagram));
        diagram.Delete(["n1"]);

        Assert.Equal([new(107, 36)], Sizes(diagram));
    }

    [Fact]
    public void ASizeMeasuredForAnotherSchemaOrAnotherDiagramIsNotUsed()
    {
        var diagram = Create("column", "a", "storage for all of the servers");
        new MeasuringView(diagram).Update();
        var json = diagram.ToJson();

        diagram.Schema = Schema with { DefaultLinkType = "arrow" };
        diagram.Delete(["n1"]);
        Assert.Equal([new(226, 36)], Sizes(diagram));

        new MeasuringView(diagram).Update();
        Assert.Equal([new(40, 36)], Sizes(diagram));
        diagram.LoadJson(json);
        diagram.Delete(["n1"]);
        Assert.Equal([new(226, 36)], Sizes(diagram));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void AViewThatOpensFindsEverySizeRight(int first)
    {
        for (var seed = first; seed < first + 25; seed++)
        {
            var changes = new Changes(seed);
            for (var i = 0; i < 80; i++)
            {
                changes.Apply();
                var seen = new MeasuringView(changes.Diagram);
                changes.View.Update();
                var snapshot = changes.Diagram.Snapshot;
                seen.Update();
                Assert.True(ReferenceEquals(snapshot, changes.Diagram.Snapshot), $"seed {seed} step {i}: {changes.Last}");
            }
        }
    }

    private static Diagram Create(string groupType, params string?[] labels)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 600, 400) with { Type = groupType });
        for (var i = 0; i < labels.Length; i++)
        {
            diagram.Add(Node($"n{i}", 20 + (i * 150), 40 + (i * 80), "g", "note") with { Label = labels[i] });
        }

        return diagram;
    }

    private static DiagramSize[] Sizes(Diagram diagram) =>
        [.. diagram.Snapshot.Nodes.OrderBy(static x => x.Id, StringComparer.Ordinal).Select(static x => new DiagramSize(x.Bounds.Width, x.Bounds.Height))];

    private static DiagramSize Measure(DiagramNode node)
    {
        var lines = (node.Label ?? string.Empty).Split('\n');
        var minimum = Schema.NodeTypes.Single(x => String.Equals(x.Name, node.Type, StringComparison.Ordinal)).MinSize!.Value;
        return new DiagramSize(Math.Max(minimum.Width, (lines.Max(static x => x.Length) * 7) + 16), Math.Max(minimum.Height, (lines.Length * 15) + 16));
    }

    private sealed class MeasuringView(Diagram diagram)
    {
        private readonly Dictionary<string, DiagramNode> measured = new(StringComparer.Ordinal);

        public void Update()
        {
            for (var round = 0; ; round++)
            {
                var sizes = new List<MeasuredSize>();
                foreach (var node in diagram.Snapshot.Nodes)
                {
                    if (String.Equals(node.Type, "server", StringComparison.Ordinal) || (measured.TryGetValue(node.Id, out var former) && SnapshotContent.SameShape(former, node)))
                    {
                        continue;
                    }

                    measured[node.Id] = node;
                    var size = Measure(node);
                    if (size != new DiagramSize(node.Bounds.Width, node.Bounds.Height))
                    {
                        sizes.Add(new MeasuredSize(node.Id, null, size));
                    }
                }

                if (sizes.Count == 0)
                {
                    return;
                }

                Assert.True(round < 5, "The sizes do not settle.");
                diagram.Fit(sizes);
            }
        }
    }

    private sealed class Changes
    {
        private uint state;

        private int created;

        public Changes(int seed)
        {
            state = (uint)seed + 1;
            Diagram = new Diagram(Schema);
            View = new MeasuringView(Diagram);
        }

        public Diagram Diagram { get; }

        public MeasuringView View { get; }

        public string Last { get; private set; } = string.Empty;

        public void Apply()
        {
            var options = Next(5) == 0 ? Skip : null;
            try
            {
                switch (Next(14))
                {
                    case 0:
                    case 1:
                        Last = "undo";
                        Diagram.Undo();
                        break;
                    case 2:
                        Last = "redo";
                        Diagram.Redo();
                        break;
                    case 3:
                        Last = "scope";
                        using (Diagram.BeginUpdate(options))
                        {
                            Change(null);
                            Change(null);
                        }

                        break;
                    default:
                        Last = string.Empty;
                        Change(options);
                        break;
                }
            }
            catch (DiagramException e)
            {
                Last += e.Message;
            }
        }

        private int Next(int count)
        {
            state = (state * 1664525) + 1013904223;
            return (int)(state >> 16) % count;
        }

        private T Pick<T>(IReadOnlyList<T> items) => items.Count > 0 ? items[Next(items.Count)] : throw new DiagramException("There is nothing to pick.");

        private void Change(DiagramWriteOptions? options)
        {
            var snapshot = Diagram.Snapshot;
            DiagramBox[] boxes = [.. snapshot.Nodes, .. snapshot.Groups];
            var id = $"e{created}";
            var kind = created < 8 ? Next(4) : Next(18);
            Last += $" {kind}";
            switch (kind)
            {
                case 0:
                case 1:
                case 2:
                    created++;
                    Diagram.Add(Node(id, Next(80) * 10, Next(80) * 10, (Next(4) == 0) || snapshot.Groups.IsEmpty ? null : Pick(snapshot.Groups).Id, Pick(["server", "note", "note", "card"])) with { Label = Pick(Labels) }, options);
                    break;
                case 3:
                    created++;
                    Diagram.Add(Group(id, Next(80) * 10, Next(80) * 10, 300, 200, (Next(3) > 0) || snapshot.Groups.IsEmpty ? null : Pick(snapshot.Groups).Id) with { Type = Pick(GroupTypes) }, options);
                    break;
                case 4:
                    Diagram.Delete([Pick(boxes).Id], options);
                    break;
                case 5:
                case 6:
                    Diagram.Move([Pick(boxes).Id, Pick(boxes).Id], new DiagramPoint((Next(21) - 10) * 10, (Next(21) - 10) * 10), options);
                    break;
                case 7:
                case 8:
                    Diagram.SetParent([Pick(boxes).Id, Pick(snapshot.Nodes).Id], Next(4) == 0 ? null : Pick(snapshot.Groups).Id, options);
                    break;
                case 9:
                    var resized = Pick(boxes);
                    Diagram.Resize(resized.Id, resized.Bounds with { Width = 30 + (Next(30) * 10), Height = 20 + (Next(20) * 10) }, options);
                    break;
                case 10:
                case 11:
                    Diagram.Replace(Pick(snapshot.Nodes) with { Label = Pick(Labels) }, options);
                    break;
                case 12:
                    Diagram.Replace(Pick(snapshot.Nodes) with { Type = Pick(["server", "note", "card"]), Attachment = null }, options);
                    break;
                case 13:
                    Diagram.Replace(Pick(snapshot.Groups) with { Type = Pick(GroupTypes) }, options);
                    break;
                case 14:
                case 15:
                    var group = Pick(snapshot.Groups);
                    Diagram.Replace(group with { Collapsed = !group.Collapsed }, options);
                    break;
                case 16:
                    Diagram.Replace(Pick(snapshot.Nodes) with { Type = "card", ParentId = Pick(snapshot.Groups).Id, Attachment = new DiagramAttachment(DiagramSide.Right, Next(11) / 10d) }, options);
                    break;
                default:
                    created++;
                    Diagram.Connect(Link(id, Pick(boxes).Id, Pick(boxes).Id), options);
                    break;
            }
        }
    }
}
