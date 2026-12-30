namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class LinkLaneTests
{
    private static readonly DiagramWriteOptions Skip = new() { History = DiagramHistoryMode.Skip };

    private static readonly DiagramSchema Sized = Schema with
    {
        NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "sized", GetPorts = PortsOf }],
        GroupTypes =
        [
            new DiagramGroupType { Name = "vpc", Collapsible = true, GetPorts = PortsOf },
            new DiagramGroupType { Name = "stack", Sizing = DiagramSizing.Content, Collapsible = true, Arrangement = new DiagramStackLayout { Direction = DiagramStackDirection.Vertical, Alignment = DiagramStackAlignment.Stretch } }
        ],
        LinkTypes =
        [
            .. Schema.LinkTypes,
            new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved },
            new DiagramLinkType { Name = "big", Slots = [new DiagramLinkLabelSlot { Name = "label", Format = new DiagramTextFormat { FontSize = 30 } }, new DiagramLinkLabelSlot { Name = "note" }] }
        ]
    };

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void EveryChangeLeavesTheLanesOfADiagramMadeAnew(int first)
    {
        for (var seed = first; seed < first + 15; seed++)
        {
            var changes = new Changes(seed);
            changes.Diagram.Changed += (_, _) => Check(changes.Diagram);
            for (var i = 0; i < 80; i++)
            {
                changes.Apply(i % 5 == 0 ? Skip : null);
                if (i % 4 == 0)
                {
                    changes.Diagram.Undo();
                }

                if (i % 7 == 0)
                {
                    changes.Diagram.Redo();
                }
            }
        }
    }

    [Fact]
    public void ThePlacesFollowThePortsOfAGroupThatGrows()
    {
        var diagram = Boxes();
        diagram.Connect(Link("1", "group", "b", "p"));
        diagram.Connect(Link("2", "group", "b", "q"));
        var routes = Check(diagram);

        diagram.Move(["inner"], new DiagramPoint(200, 0));

        Assert.NotEqual(routes, Check(diagram));

        diagram.Undo();

        Assert.Equal(routes, Check(diagram));
    }

    [Fact]
    public void ThePlacesFollowThePortsOfAnElementThatIsStretched()
    {
        var diagram = Boxes();
        diagram.Connect(Link("1", "first", "b", "p"));
        diagram.Connect(Link("2", "first", "b", "q"));
        var routes = Check(diagram);

        diagram.Resize("second", new DiagramRect(0, 0, 300, 50));

        Assert.Equal(300, ((DiagramNode)diagram.Find("first")!).Bounds.Width);
        Assert.NotEqual(routes, Check(diagram));

        diagram.Undo();

        Assert.Equal(routes, Check(diagram));
    }

    [Fact]
    public void ThePlacesFollowThePortsOfAGroupThatOpens()
    {
        var diagram = Boxes();
        diagram.Connect(Link("1", "group", "b", "p"));
        diagram.Connect(Link("2", "group", "b", "q"));
        diagram.Replace((DiagramGroup)diagram.Find("group")! with { Collapsed = true });
        var routes = Check(diagram);

        diagram.Add(Node("added", 20, 380, "group"));

        Assert.False(((DiagramGroup)diagram.Find("group")!).Collapsed);
        Assert.NotEqual(routes, Check(diagram));

        diagram.Undo();

        Assert.Equal(routes, Check(diagram));
    }

    [Fact]
    public void ALinkToItsOwnElementLeavesACornerTakenTogetherWithANewLink()
    {
        var diagram = Boxes();
        diagram.Connect(Link("1", "b", "b"));
        diagram.Connect(Link("2", "group", "b"));
        diagram.Connect(Link("3", "first", "b"));
        diagram.Connect(Link("4", "second", "b"));

        diagram.Write(null, DiagramChangeOrigin.Api, static editor =>
        {
            editor.Add(Node("wall", 610, -60));
            editor.Add(Link("5", "wall", "group"));
        });

        Check(diagram);
        Assert.Equal(new DiagramPoint(600, 37.5), ((DiagramLink)diagram.Find("1")!).Route[0]);
    }

    [Fact]
    public void TheMiddleLineIsSearchedAgainAmongOtherNodes()
    {
        var diagram = Boxes();
        diagram.Add(Node("c", 800, 0));
        diagram.Connect(Link("1", "b", "c"));
        diagram.Connect(Link("2", "b", "c"));
        var routes = Check(diagram);
        var editor = new SnapshotEditor(diagram.Snapshot, diagram.Index);

        editor.Add(Node("wall", 0, 0) with { Bounds = new DiagramRect(690, 0, 20, 50) });
        editor.Complete();

        Assert.NotEqual(routes, Routes(editor.Build(1)));

        editor.Delete(["wall"]);
        editor.Complete();

        Assert.Equal(routes, Routes(editor.Build(2)));
    }

    [Fact]
    public void LinksWithTheSameKeyBetweenOtherElementsStayApart()
    {
        var targets = Enumerable.Range(0, Int32.MaxValue).Select(static x => $"t{x}");
        var found = new Dictionary<ushort, string>();
        var (first, second) = targets.Select(x => (Id: x, Same: found.TryAdd(new LanePair("a", x).Key, x) ? null : found[new LanePair("a", x).Key])).First(static x => x.Same is not null);
        var diagram = Boxes();
        diagram.Add(Node(first, 0, 1000));
        diagram.Add(Node(second!, 500, 1000));
        foreach (var id in new[] { "group", "inner", "first", "second" })
        {
            diagram.Connect(Link($"to {id}", "b", id));
        }

        diagram.Connect(Link("1", "a", first));
        diagram.Connect(Link("2", "a", second!));
        diagram.Connect(Link("3", first, "a"));

        Assert.Equal([["1", "3"], [], ["1", "3"]], Sets());

        diagram.Connect(Link("4", second!, "a"));

        Assert.Equal([["1", "3"], ["2", "4"], ["1", "3"], ["2", "4"]], Sets());

        diagram.Delete(["4"]);

        Assert.Equal([["1", "3"], [], ["1", "3"]], Sets());

        string[][] Sets()
        {
            Check(diagram);
            var lanes = diagram.Snapshot.LanesOf(diagram.Index);
            return [.. diagram.Snapshot.Links.Skip(4).Select(x => lanes.SetOf(x.Id).ToArray())];
        }
    }

    [Fact]
    public void TheMiddleLineOfASetIsSearchedOnce()
    {
        var diagram = Boxes();
        var obstacles = diagram.Snapshot.ObstaclesFor(diagram.Index);
        var lane = new LinkLane(0, new LaneSet([default, default], 0, 0), false);
        var shift = new LaneShift(lane, diagram.Index.EndOf((DiagramNode)diagram.Find("a")!, null), diagram.Index.EndOf((DiagramNode)diagram.Find("b")!, null), null, DiagramLineForm.Orthogonal, 10, null);
        var route = new LaneRoute(shift.From, shift.To, 20, 10, 5, 10, "a", "b", false);
        var routes = new LaneRoutes();

        var points = Find(route, obstacles);

        Assert.True(points == Find(route, obstacles));
        Assert.False(points == Find(route with { Spread = 10 }, obstacles));
        Assert.False(points == Find(route, new ObstacleIndex([], diagram.Index)));

        ImmutableArray<DiagramPoint> Find(LaneRoute wanted, ObstacleIndex among) => routes.Find(wanted, default, shift, among, null).Points;
    }

    private static ImmutableArray<DiagramPortDefinition> PortsOf(DiagramBox box) =>
    [
        new() { Id = "p", Side = box.Bounds.Width > 250 ? DiagramSide.Right : DiagramSide.Bottom },
        new() { Id = "q", Side = box.Collapsed ? DiagramSide.Bottom : DiagramSide.Right }
    ];

    private static Diagram Boxes()
    {
        var diagram = new Diagram(Sized);
        diagram.Add(Node("a", 0, 0, type: "sized"));
        diagram.Add(Node("b", 500, 0));
        diagram.Add(Group("group", 0, 300, 200, 200));
        diagram.Add(Node("inner", 20, 340, "group"));
        diagram.Add(Group("stack", 500, 300, 200, 200) with { Type = "stack" });
        diagram.Add(Node("first", 520, 340, "stack", "sized"));
        diagram.Add(Node("second", 520, 440, "stack"));
        return diagram;
    }

    private static string[] Check(Diagram diagram)
    {
        var (snapshot, index) = (diagram.Snapshot, diagram.Index);
        var lanes = snapshot.LanesOf(index);
        var anew = new DiagramSnapshot(0, snapshot.Elements, snapshot.Nodes, snapshot.Groups, snapshot.Links, snapshot.SharedItems).LanesOf(index);
        Assert.Empty(lanes.ChangedFrom(anew));
        Assert.Equal(snapshot.Links.Select(x => String.Join(',', anew.SetOf(x.Id))), snapshot.Links.Select(x => String.Join(',', lanes.SetOf(x.Id))));
        foreach (var link in snapshot.Links)
        {
            var (source, target) = snapshot.TreesOf(index).ShownEnds(link);
            var (start, end) = (EndOf(source), EndOf(target));
            var type = index.FindLinkType(link.Type);
            var course = new LinkCourse(lanes.Find(link.Id), start, end, type, LinkRouting.FormOf(type, link.Look), index.Schema.GridSize);
            Assert.Equal(Rounded(course.Start.Position, course.End.Position), Rounded(link.Route[0], link.Route[^1]));
            if (lanes.Find(link.Id) is LinkLane { Set: var set })
            {
                var side = Math.Max(Math.Max(start.Bounds.Width, start.Bounds.Height), Math.Max(end.Bounds.Width, end.Bounds.Height));
                Assert.InRange(course.Spread, 0, set.SpreadWithin(side) + 0.001);
                Assert.True((lanes.MaxSpread >= set.MaxSpread) && (lanes.HasPort || !set.HasPort));
            }
        }

        return Routes(snapshot);

        LinkEndBox EndOf(DiagramLinkEnd end) => index.EndOf((DiagramBox)snapshot.Find(end.ElementId)!, end.PortId);
    }

    private static double[] Rounded(DiagramPoint start, DiagramPoint end) => [.. new[] { start.X, start.Y, end.X, end.Y }.Select(static x => Math.Round(x, 6))];

    private static string[] Routes(DiagramSnapshot snapshot) => [.. snapshot.Links.Select(static x => String.Join(' ', x.Route))];

    private sealed class Changes
    {
        private uint state;

        private int created;

        public Changes(int seed)
        {
            state = (uint)seed + 1;
            for (var i = 0; i < 14; i++)
            {
                Connect(null);
            }
        }

        public Diagram Diagram { get; } = Boxes();

        public void Apply(DiagramWriteOptions? options)
        {
            if (Next(5) == 0)
            {
                using (Diagram.BeginUpdate(options))
                {
                    Change(null);
                    Change(null);
                }
            }
            else
            {
                Change(options);
            }
        }

        private int Next(int count)
        {
            state = (state * 1664525) + 1013904223;
            return (int)(state >> 16) % count;
        }

        private T Pick<T>(ImmutableArray<T> items) => items[Next(items.Length)];

        private DiagramLinkEnd End()
        {
            var id = Pick(["a", "b", "b", "group", "inner", "stack", "first", "second"]);
            return new DiagramLinkEnd(id, id is "a" or "group" or "first" ? Pick([null, "p", "q"]) : null);
        }

        private void Connect(DiagramWriteOptions? options)
        {
            var (source, target) = (End(), End());
            if ((Diagram.Snapshot.Links.Length > 0) && (Next(2) == 0))
            {
                var other = Pick(Diagram.Snapshot.Links);
                (source, target) = Next(2) == 0 ? (other.Source, other.Target) : (other.Target, other.Source);
            }

            Diagram.Connect(new DiagramLink { Id = $"{created++}", Type = Pick(["arrow", "line", "curve", "big"]), Label = Pick([null, null, "label"]), Source = source, Target = target }, options);
        }

        private void Change(DiagramWriteOptions? options)
        {
            var link = Pick(Diagram.Snapshot.Links);
            switch (Next(14))
            {
                case 0:
                case 1:
                    Connect(options);
                    break;
                case 2:
                case 3:
                    if (Diagram.Snapshot.Links.Length > 12)
                    {
                        Diagram.Delete([link.Id], options);
                    }

                    break;
                case 4:
                    Diagram.Replace(link with { Label = Pick([null, "label", "long label"]) }, options);
                    break;
                case 5:
                    Diagram.Replace(link with { Type = Pick(["arrow", "line", "curve", "big"]) }, options);
                    break;
                case 6:
                    Diagram.Replace(link with { Texts = link.Texts.SetItem("note", Pick([string.Empty, "note", "long note"])) }, options);
                    break;
                case 7:
                    Diagram.Replace(link with { LabelPositions = link.LabelPositions.IsEmpty ? link.LabelPositions.Add("label", new DiagramLinkLabelPosition(0.5, new DiagramPoint(0, 20))) : [] }, options);
                    break;
                case 8:
                    Diagram.Replace(Next(2) == 0 ? link with { Target = End() } : link with { Source = link.Target, Target = link.Source }, options);
                    break;
                case 9:
                    Diagram.BringToFront([link.Id], options);
                    break;
                case 10:
                    Diagram.SendBackward([link.Id, Pick(Diagram.Snapshot.Links).Id], options);
                    break;
                case 11:
                    Diagram.Move([Pick(["a", "b", "group", "inner", "stack"])], new DiagramPoint((Next(21) - 10) * 20, (Next(21) - 10) * 20), options);
                    break;
                case 12:
                    var box = (DiagramBox)Diagram.Find(Pick(["a", "b", "second"]))!;
                    Diagram.Resize(box.Id, box.Bounds with { Width = Pick([100, 300]) }, options);
                    break;
                default:
                    var group = (DiagramGroup)Diagram.Find(Pick(["group", "stack"]))!;
                    Diagram.Replace(group with { Collapsed = !group.Collapsed }, options);
                    break;
            }
        }
    }
}
