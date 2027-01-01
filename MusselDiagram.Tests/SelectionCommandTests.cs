namespace MusselDiagram;

public sealed class SelectionCommandTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "box", ConnectsAsWhole = true },
            new DiagramNodeType
            {
                Name = "either",
                ConnectsAsWhole = true,
                Ports = [new DiagramPortDefinition { Id = "side", Side = DiagramSide.Right }]
            },
            new DiagramNodeType { Name = "still", Permissions = DiagramPermissions.All & ~DiagramPermissions.Select },
            new DiagramNodeType
            {
                Name = "step",
                Ports =
                [
                    new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left, MaxLinks = 1 },
                    new DiagramPortDefinition { Id = "far", Direction = DiagramPortDirection.Out, Side = DiagramSide.Left, Ratio = 0.8, LinkType = "dashed" },
                    new DiagramPortDefinition { Id = "near", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right }
                ]
            },
            new DiagramNodeType { Name = "table", Ports = [.. Enumerable.Range(0, 60).Select(static x => new DiagramPortDefinition { Id = $"{x}", Side = x % 2 == 0 ? DiagramSide.Left : DiagramSide.Right, Ratio = (x + 1) / 62d, MaxLinks = 1 })] }
        ],
        GroupTypes = [new DiagramGroupType { Name = "area", Collapsible = true, ConnectsAsWhole = true }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "dashed" }, new DiagramLinkType { Name = "branch", Tree = true }, new DiagramLinkType { Name = "apart", EndsAtGroup = true }],
        DefaultLinkType = "arrow"
    };

    public SelectionCommandTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task TheKindCommandsReplaceTheSelectionWithWhatCanBeSelected()
    {
        var diagram = Chain();
        diagram.Add(new DiagramNode { Id = "s", Type = "still", Bounds = new DiagramRect(0, 300, 100, 50) });
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(0, 500, 300, 200) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal(["g", "a", "b", "c", "d"], await RunAsync(cut, DiagramCommands.SelectNodes, "ab"));
        Assert.Equal(["ab", "bc", "dc"], await RunAsync(cut, DiagramCommands.SelectLinks, "a"));
        Assert.Equal(["g", "b", "d", "ab", "dc"], await RunAsync(cut, DiagramCommands.InvertSelection, "bc", "a", "c"));
        Assert.Equal(["g", "a", "b", "c", "d", "ab", "bc", "dc"], await RunAsync(cut, DiagramCommands.InvertSelection));
    }

    [Theory]
    [InlineData(DiagramCommands.SelectDownstream, "a", "a,ab,b,bc,c")]
    [InlineData(DiagramCommands.SelectDownstream, "b", "b,bc,c")]
    [InlineData(DiagramCommands.SelectDownstream, "ab", "ab,b,bc,c")]
    [InlineData(DiagramCommands.SelectDownstream, "d,a", "d,a,dc,c,ab,b,bc")]
    [InlineData(DiagramCommands.SelectUpstream, "c", "c,bc,b,dc,d,ab,a")]
    [InlineData(DiagramCommands.SelectUpstream, "bc", "bc,b,ab,a")]
    [InlineData(DiagramCommands.SelectConnected, "a", "a,ab,b,bc,c,dc,d")]
    [InlineData(DiagramCommands.SelectConnected, "ab", "ab,a,b,bc,c,dc,d")]
    public async Task TheReachCommandsAddEverythingReachedAndTheLinksBetween(string command, string selection, string expected)
    {
        var diagram = Chain();
        diagram.Add(new DiagramNode { Id = "alone", Type = "box", Bounds = new DiagramRect(0, 300, 100, 50) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal(expected.Split(','), await RunAsync(cut, command, selection.Split(',')));
        Assert.Equal(expected.Split(','), await RunAsync(cut, command, expected.Split(',')));
    }

    [Fact]
    public async Task TheReachCommandsEndOnALoopAndGoThroughWhatCannotBeSelected()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Box("a", 0));
        diagram.Add(new DiagramNode { Id = "s", Type = "still", Bounds = new DiagramRect(200, 0, 100, 50) });
        diagram.Add(Box("c", 400));
        Link(diagram, "as", "a", "s");
        Link(diagram, "sc", "s", "c");
        Link(diagram, "ca", "c", "a");
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal(["a", "as", "sc", "c", "ca"], await RunAsync(cut, DiagramCommands.SelectDownstream, "a"));
    }

    [Fact]
    public async Task TheReachCommandsTakeAFoldedGroupAsItsBand()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Box("a", 0));
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(200, 0, 300, 200) });
        diagram.Add(Box("x", 250) with { ParentId = "g" });
        diagram.Add(Box("y", 380) with { ParentId = "g" });
        diagram.Add(Box("c", 700));
        diagram.Add(Box("d", 900));
        Link(diagram, "ax", "a", "x");
        Link(diagram, "xy", "x", "y");
        Link(diagram, "yc", "y", "c");
        Link(diagram, "cd", "c", "d");
        diagram.Replace(diagram.Snapshot.Groups[0] with { Collapsed = true });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal(["a", "ax", "g", "yc", "c", "cd", "d"], await RunAsync(cut, DiagramCommands.SelectDownstream, "a"));
        Assert.Equal(["g", "yc", "c", "cd", "d"], await RunAsync(cut, DiagramCommands.SelectDownstream, "g"));
        Assert.Equal(["g", "ax", "a"], await RunAsync(cut, DiagramCommands.SelectUpstream, "g"));
    }

    [Fact]
    public async Task TheReachCommandsFollowTheElementsOfALinkDrawnToTheirGroups()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Box("a", 0));
        diagram.Add(new DiagramGroup { Id = "g", Type = "area", Bounds = new DiagramRect(200, 0, 300, 200) });
        diagram.Add(Box("x", 250) with { ParentId = "g" });
        diagram.Add(Box("y", 380) with { ParentId = "g" });
        diagram.Connect(new DiagramLink { Id = "ax", Type = "apart", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("x") });
        Link(diagram, "xy", "x", "y");
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal(["a", "ax", "x", "xy", "y"], await RunAsync(cut, DiagramCommands.SelectDownstream, "a"));
        Assert.Equal(["y", "xy", "x", "ax", "a"], await RunAsync(cut, DiagramCommands.SelectUpstream, "y"));
        Assert.Equal(["g"], await RunAsync(cut, DiagramCommands.SelectUpstream, "g"));
    }

    [Fact]
    public async Task TheSelectionCommandsAreEnabledWhenTheyHaveSomethingToDo()
    {
        var diagram = Chain();
        diagram.Add(new DiagramNode { Id = "alone", Type = "box", Bounds = new DiagramRect(0, 300, 100, 50) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Equal((true, true, true), Kinds());
        Assert.Equal((false, false, false), Reaches());
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        Assert.Equal((false, true, true), Reaches());
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["c"]));
        Assert.Equal((true, false, true), Reaches());
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["ab"]));
        Assert.Equal((true, true, true), Reaches());
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["alone"]));
        Assert.Equal((false, false, false), Reaches());
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        cut.Render(static p => p.Add(static x => x.SelectionEnabled, false));
        Assert.Equal((false, false, false), Kinds());
        Assert.Equal((false, false, false), Reaches());

        var empty = Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)));
        Assert.Equal((false, false), (empty.Instance.Commands[DiagramCommands.SelectNodes].IsEnabled, empty.Instance.Commands[DiagramCommands.SelectLinks].IsEnabled));

        (bool Invert, bool Nodes, bool Links) Kinds() => (Enabled(DiagramCommands.InvertSelection), Enabled(DiagramCommands.SelectNodes), Enabled(DiagramCommands.SelectLinks));

        (bool Up, bool Down, bool Both) Reaches() => (Enabled(DiagramCommands.SelectUpstream), Enabled(DiagramCommands.SelectDownstream), Enabled(DiagramCommands.SelectConnected));

        bool Enabled(string name) => cut.Instance.Commands[name].IsEnabled;
    }

    [Fact]
    public async Task ConnectSelectedJoinsTheFirstOfTheTwoToTheSecond()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Box("a", 0));
        diagram.Add(Box("b", 300));
        var connecting = new List<DiagramConnectingEventArgs>();
        var connected = new List<DiagramConnectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Connecting, connecting.Add)
            .Add(p => p.Connected, connected.Add));

        Assert.Equal(["b", "a"], await RunAsync(cut, DiagramCommands.ConnectSelected, "b", "a"));

        var link = Assert.Single(diagram.Snapshot.Links);
        Assert.Equal((new DiagramLinkEnd("b"), new DiagramLinkEnd("a"), "arrow"), (link.Source, link.Target, link.Type));
        Assert.Equal((link.Source, link.Target, null), (Assert.Single(connecting).Source, connecting[0].Target, connecting[0].PlacedElement));
        Assert.Equal(link.Id, Assert.Single(connected).LinkId);
        Assert.False(cut.Instance.Commands[DiagramCommands.ConnectSelected].IsEnabled);
        diagram.Undo();
        Assert.Empty(diagram.Snapshot.Links);
    }

    [Fact]
    public async Task TheReachCommandsStopAtACollapsedBranch()
    {
        var diagram = Chain();
        diagram.Add(Box("root", 0));
        diagram.Add(Box("leaf", 200));
        diagram.Connect(new DiagramLink { Id = "hidden", Type = "branch", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd("leaf") });
        diagram.Connect(new DiagramLink { Id = "on", Type = "arrow", Source = new DiagramLinkEnd("leaf"), Target = new DiagramLinkEnd("a") });
        diagram.Replace(Box("root", 0) with { Collapsed = true });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["root"]));
        Assert.False(cut.Instance.Commands[DiagramCommands.SelectDownstream].IsEnabled);

        diagram.Connect(new DiagramLink { Id = "shown", Type = "arrow", Source = new DiagramLinkEnd("root"), Target = new DiagramLinkEnd("d") });

        Assert.Equal(["root", "shown", "d", "dc", "c"], await RunAsync(cut, DiagramCommands.SelectDownstream, "root"));
    }

    [Fact]
    public async Task ConnectSelectedPrefersTheWholeElementAndFollowsTheLinkTypeOfTheView()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Box("a", 0) with { Type = "either" });
        diagram.Add(Box("b", 200) with { Type = "either" });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a", "b"]));
        Assert.True(cut.Instance.Commands[DiagramCommands.ConnectSelected].IsEnabled);

        cut.Render(static parameters => parameters.Add(static p => p.LinkType, "dashed"));
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.ConnectSelected));

        var link = Assert.Single(diagram.Snapshot.Links);
        Assert.Equal((new DiagramLinkEnd("a"), new DiagramLinkEnd("b"), "dashed"), (link.Source, link.Target, link.Type));
    }

    [Fact]
    public async Task ConnectSelectedTakesTheNearestPortsTheRulesAllow()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "step", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "step", Bounds = new DiagramRect(300, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "c", Type = "step", Bounds = new DiagramRect(-300, 0, 100, 50) });
        diagram.Add(Box("w", -600));
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await RunAsync(cut, DiagramCommands.ConnectSelected, "a", "b");
        await RunAsync(cut, DiagramCommands.ConnectSelected, "a", "c");
        await RunAsync(cut, DiagramCommands.ConnectSelected, "a", "w");

        Assert.Equal(
            [(new DiagramLinkEnd("a", "near"), new DiagramLinkEnd("b", "in"), "arrow"), (new DiagramLinkEnd("a", "far"), new DiagramLinkEnd("c", "in"), "dashed"), (new DiagramLinkEnd("a", "far"), new DiagramLinkEnd("w"), "dashed")],
            diagram.Snapshot.Links.Select(static x => (x.Source, x.Target, x.Type)));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["c", "b"]));
        Assert.False(cut.Instance.Commands[DiagramCommands.ConnectSelected].IsEnabled);
    }

    [Fact]
    public async Task ConnectSelectedFindsAPairOfManyPortsWithoutLookingAtThemAll()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "table", Bounds = new DiagramRect(0, 0, 100, 620) });
        diagram.Add(new DiagramNode { Id = "b", Type = "table", Bounds = new DiagramRect(300, 300, 100, 620) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a", "b"]));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b"]));

        var allocated = await cut.InvokeAsync(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = cut.Instance.SelectAsync(["b", "a"]);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });

        Assert.InRange(allocated, 1, 100_000);
        for (var i = 0; i < 3; i++)
        {
            await RunAsync(cut, DiagramCommands.ConnectSelected, "a", "b");
        }

        Assert.Equal([("29", "0"), ("31", "2"), ("33", "4")], diagram.Snapshot.Links.Select(static x => (x.Source.PortId, x.Target.PortId)));
    }

    [Theory]
    [InlineData("a,b", true)]
    [InlineData("a", false)]
    [InlineData("a,b,c", false)]
    [InlineData("a,cd", false)]
    [InlineData("c,d", false)]
    [InlineData("a,locked", false)]
    public async Task ConnectSelectedNeedsTwoElementsTheRulesLetJoin(string selection, bool enabled)
    {
        var diagram = new Diagram(Schema);
        foreach (var (id, x) in new[] { ("a", 0), ("b", 200), ("c", 400), ("d", 600) })
        {
            diagram.Add(Box(id, x));
        }

        diagram.Add(Box("locked", 800) with { Locked = true });
        Link(diagram, "cd", "c", "d");
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(selection.Split(',')));
        var command = cut.Instance.Commands[DiagramCommands.ConnectSelected];

        Assert.Equal(enabled, command.IsEnabled);
        cut.Render(static p => p.Add(static x => x.ConnectEnabled, false));
        Assert.False(command.IsEnabled);
        cut.Render(static p => p.Add(static x => x.ConnectEnabled, true).Add(static x => x.ReadOnly, true));
        Assert.False(command.IsEnabled);
    }

    [Fact]
    public async Task ConnectSelectedCanBeCanceledAndIsCheckedAgainAfterTheApp()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Box("a", 0));
        diagram.Add(Box("b", 300));
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.CommitRejected, rejected.Add)
            .Add(p => p.Connecting, args =>
            {
                if (rejected.Count > 0)
                {
                    diagram.Delete(["b"]);
                }
                else
                {
                    args.Cancel = true;
                }
            }));

        await RunAsync(cut, DiagramCommands.ConnectSelected, "a", "b");
        await RunAsync(cut, DiagramCommands.ConnectSelected, "b", "a");

        Assert.Empty(diagram.Snapshot.Links);
        Assert.Equal([(DiagramOperation.Connect, DiagramReasonKind.Canceled), (DiagramOperation.Connect, DiagramReasonKind.NoConnectionPoint)], rejected.Select(static x => (x.Operation, x.Reason.Kind)));
    }

    private static Diagram Chain()
    {
        var diagram = new Diagram(Schema);
        foreach (var (id, x) in new[] { ("a", 0), ("b", 200), ("c", 400), ("d", 600) })
        {
            diagram.Add(Box(id, x));
        }

        Link(diagram, "ab", "a", "b");
        Link(diagram, "bc", "b", "c");
        Link(diagram, "dc", "d", "c");
        return diagram;
    }

    private static DiagramNode Box(string id, double x) => new() { Id = id, Type = "box", Bounds = new DiagramRect(x, 50, 100, 50) };

    private static void Link(Diagram diagram, string id, string source, string target) =>
        diagram.Connect(new DiagramLink { Id = id, Type = "arrow", Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) });

    private static async Task<IReadOnlyList<string>> RunAsync(IRenderedComponent<MusselDiagramView> cut, string command, params string[] selection)
    {
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(selection)).ConfigureAwait(true);
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(command)).ConfigureAwait(true);
        return cut.Instance.SelectedIds;
    }
}
