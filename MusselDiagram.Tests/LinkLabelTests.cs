namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

public sealed class LinkLabelTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "table" },
            new DiagramNodeType { Name = "step", Ports = [new DiagramPortDefinition { Id = "out", Side = DiagramSide.Right }, new DiagramPortDefinition { Id = "in", Side = DiagramSide.Top }] }
        ],
        LinkTypes =
        [
            new DiagramLinkType { Name = "plain", Form = DiagramLineForm.Straight },
            new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved },
            new DiagramLinkType
            {
                Name = "relation",
                Form = DiagramLineForm.Straight,
                Slots =
                [
                    new DiagramLinkLabelSlot { Name = "name" },
                    new DiagramLinkLabelSlot { Name = "from", Placement = DiagramLinkLabelPlacement.Source, DefaultText = "1" },
                    new DiagramLinkLabelSlot { Name = "to", Placement = DiagramLinkLabelPlacement.Target, Distance = 20, Format = new DiagramTextFormat { FontWeight = "bold", Alignment = DiagramTextAlignment.End } },
                    new DiagramLinkLabelSlot { Name = "note", Width = 80, MaxLines = 2, KeepWithNext = ["AWS"] },
                    new DiagramLinkLabelSlot { Name = "kind", Side = DiagramLinkLabelSide.Beside }
                ]
            }
        ]
    };

    public LinkLabelTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public void ALinkTypeWithoutSlotsDrawsTheLabelAtTheMiddleOfTheRoute()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        var group = cut.Find("g.mussel-diagram-link[data-id='plain'] > g.mussel-diagram-link-label");
        Assert.Equal("middle", group.GetAttribute("data-placement"));
        Assert.False(group.HasAttribute("data-distance"));
        Assert.Equal("1 0", group.GetAttribute("data-tangent"));
        Assert.Equal("translate(200,25)", group.GetAttribute("transform"));
        var text = group.QuerySelector(":scope > g.mussel-diagram-link-label-body > text.mussel-diagram-label")!;
        Assert.Equal("label", text.GetAttribute("data-slot"));
        Assert.Equal("HTTPS", text.GetAttribute("data-label"));
        Assert.Equal("middle", text.GetAttribute("text-anchor"));
        Assert.Equal("middle", text.GetAttribute("data-valign"));
        Assert.Equal("0", text.GetAttribute("x"));
        Assert.False(text.HasAttribute("data-width"));
        Assert.False(text.HasAttribute("data-stack"));
    }

    [Fact]
    public void SlotsDrawTheirTextsAtTheirPlacementsAndStackTheSamePlacement()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));

        var groups = cut.FindAll("g.mussel-diagram-link[data-id='relation'] > g.mussel-diagram-link-label");
        Assert.Equal(["middle", "source", "target", "middle"], groups.Select(static x => x.GetAttribute("data-placement")));
        string?[] sides = [null, null, null, "beside"];
        Assert.Equal(sides, groups.Select(static x => x.GetAttribute("data-side")));
        Assert.All(groups, static x => Assert.NotNull(x.QuerySelector(":scope > g.mussel-diagram-link-label-body > rect.mussel-diagram-link-label-background")));
        Assert.Equal("FK", groups[3].QuerySelector("text.mussel-diagram-label")!.GetAttribute("data-label"));
        var middle = groups[0].QuerySelectorAll("text.mussel-diagram-label");
        Assert.Equal(["name", "note"], middle.Select(static x => x.GetAttribute("data-slot")));
        Assert.All(middle, static x => Assert.Equal("middle", x.GetAttribute("data-stack")));
        Assert.Equal("80", middle[1].GetAttribute("data-width"));
        Assert.Equal("2", middle[1].GetAttribute("data-lines"));
        Assert.Equal("AWS", middle[1].GetAttribute("data-keep"));

        Assert.Equal("12", groups[1].GetAttribute("data-distance"));
        Assert.Equal("translate(112,125)", groups[1].GetAttribute("transform"));
        var from = groups[1].QuerySelector("text.mussel-diagram-label")!;
        Assert.Equal("1", from.GetAttribute("data-label"));
        Assert.True(from.HasAttribute("data-default"));

        Assert.Equal("20", groups[2].GetAttribute("data-distance"));
        Assert.Equal("translate(280,125)", groups[2].GetAttribute("transform"));
        var to = groups[2].QuerySelector("text.mussel-diagram-label")!;
        Assert.Equal("N", to.GetAttribute("data-label"));
        Assert.Equal("end", to.GetAttribute("text-anchor"));
        Assert.Contains("font-weight: bold;", to.GetAttribute("style"), StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkWithoutTextDrawsNoLabel()
    {
        var diagram = CreateDiagram();
        diagram.Replace((DiagramLink)diagram.Find("plain")! with { Label = null });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        Assert.Empty(cut.FindAll("g.mussel-diagram-link[data-id='plain'] > g.mussel-diagram-link-label"));
    }

    [Fact]
    public async Task ChangingTheTextOfALinkDrawsItAgain()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        await cut.InvokeAsync(() => diagram.Replace((DiagramLink)diagram.Find("relation")! with { Texts = ImmutableDictionary<string, string>.Empty.Add("from", "0..1") }));

        var groups = cut.FindAll("g.mussel-diagram-link[data-id='relation'] > g.mussel-diagram-link-label");
        Assert.Equal(["middle", "source"], groups.Select(static x => x.GetAttribute("data-placement")));
        Assert.Equal("0..1", groups[1].QuerySelector("text.mussel-diagram-label")!.GetAttribute("data-label"));
        Assert.False(groups[1].QuerySelector("text.mussel-diagram-label")!.HasAttribute("data-default"));
    }

    [Fact]
    public void BadgesOfALinkSitAtThePointOfItsMiddleLabelAlsoOnACurve()
    {
        var overlays = new Dictionary<string, DiagramOverlay> { ["curve"] = new() { Badges = [new DiagramBadge { Text = "3" }] } };
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.Overlays, overlays));

        var label = cut.Find("g.mussel-diagram-link[data-id='curve'] > g.mussel-diagram-link-label");
        var badges = cut.Find(".mussel-diagram-badges > g.mussel-diagram-badge-set[data-for='curve']");
        Assert.Equal(label.GetAttribute("transform"), badges.GetAttribute("transform"));
        var route = ((DiagramLink)diagram.Find("curve")!).Route;
        var (onControls, _) = LinkLabelLayout.PointAlong(route, DiagramLinkLabelPlacement.Middle, 0);
        Assert.NotEqual(Svg.Translate(onControls.X, onControls.Y), badges.GetAttribute("transform"));
    }

    [Fact]
    public void AMovedLabelLiesAtItsPlaceAlongTheRouteAndItsOffset()
    {
        var diagram = CreateDiagram();
        var positions = ImmutableDictionary<string, DiagramLinkLabelPosition>.Empty.Add("to", new(30, new(5, -20))).Add("name", new(0.25, new(0, 10)));
        diagram.Replace((DiagramLink)diagram.Find("relation")! with { LabelPositions = positions });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var to = cut.Find("g.mussel-diagram-link[data-id='relation'] > g.mussel-diagram-link-label[data-offset='5 -20']");
        Assert.Equal("target", to.GetAttribute("data-placement"));
        Assert.Equal("30", to.GetAttribute("data-along"));
        Assert.False(to.HasAttribute("data-distance"));
        Assert.Equal("translate(270,125)", to.GetAttribute("transform"));
        var name = cut.Find("g.mussel-diagram-link[data-id='relation'] > g.mussel-diagram-link-label[data-offset='0 10']");
        Assert.Equal("translate(150,125)", name.GetAttribute("transform"));
        Assert.Equal(["name"], name.QuerySelectorAll("text").Select(static x => x.GetAttribute("data-slot")));
        var middle = cut.Find("g.mussel-diagram-link[data-id='relation'] > g.mussel-diagram-link-label[data-placement='middle']:not([data-offset]):not([data-side])");
        Assert.Equal(["note"], middle.QuerySelectorAll("text").Select(static x => x.GetAttribute("data-slot")));
    }

    [Fact]
    public async Task MovingALabelKeepsItsPlaceOnTheLinkAndUndoPutsItBack()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var position = new DiagramLinkLabelPosition(0.75, new DiagramPoint(0, -30));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitLabelMoveAsync("relation", ["name", "note"], position, cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        var link = (DiagramLink)diagram.Find("relation")!;
        Assert.Equal(position, link.LabelPositions["name"]);
        Assert.Equal(position, link.LabelPositions["note"]);
        var moved = cut.Find("g.mussel-diagram-link[data-id='relation'] > g.mussel-diagram-link-label[data-offset='0 -30']");
        Assert.Equal(["name", "note"], moved.QuerySelectorAll("text").Select(static x => x.GetAttribute("data-slot")));
        await cut.InvokeAsync(diagram.Undo);
        Assert.Empty(((DiagramLink)diagram.Find("relation")!).LabelPositions);
    }

    [Fact]
    public async Task ALabelOfALockedLinkOrOfASlotTheTypeLacksDoesNotMove()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));

        var unknown = await cut.InvokeAsync(() => cut.Instance.CommitLabelMoveAsync("relation", ["missing"], new DiagramLinkLabelPosition(0.5, default), cut.Instance.ScriptVersion, 0));
        await cut.InvokeAsync(() => diagram.Replace((DiagramLink)diagram.Find("relation")! with { Locked = true }));
        var locked = await cut.InvokeAsync(() => cut.Instance.CommitLabelMoveAsync("relation", ["name"], new DiagramLinkLabelPosition(0.5, default), cut.Instance.ScriptVersion, 1));

        Assert.False(unknown.Accepted);
        Assert.False(locked.Accepted);
        Assert.Empty(((DiagramLink)diagram.Find("relation")!).LabelPositions);
        Assert.Contains("mussel-diagram-fixed", cut.Find("g.mussel-diagram-link[data-id='relation']").ClassList);
        Assert.DoesNotContain("mussel-diagram-fixed", cut.Find("g.mussel-diagram-link[data-id='plain']").ClassList);
    }

    [Fact]
    public async Task ALabelIsNotPlacedOverANode()
    {
        var diagram = CreateDiagram();
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.CommitRejected, rejected.Add));

        var over = await cut.InvokeAsync(() => cut.Instance.CommitLabelMoveAsync("relation", ["name"], new DiagramLinkLabelPosition(0.5, new DiagramPoint(150, 0)), cut.Instance.ScriptVersion, 0));
        var beside = await cut.InvokeAsync(() => cut.Instance.CommitLabelMoveAsync("relation", ["name"], new DiagramLinkLabelPosition(0.5, new DiagramPoint(0, 40)), cut.Instance.ScriptVersion, 1));

        Assert.False(over.Accepted);
        Assert.True(beside.Accepted);
        var reason = Assert.Single(rejected);
        Assert.Equal(DiagramOperation.LabelMove, reason.Operation);
        Assert.Equal(DiagramReasonKind.Nesting, reason.Reason.Kind);
    }

    [Fact]
    public async Task ResetLabelsPutsTheMovedLabelsOfTheSelectedLinksBack()
    {
        var diagram = CreateDiagram();
        diagram.Replace((DiagramLink)diagram.Find("relation")! with { LabelPositions = ImmutableDictionary<string, DiagramLinkLabelPosition>.Empty.Add("name", new(0.25, default)) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;
        Assert.Empty(commands[DiagramCommands.ResetLabels].Keys);
        Assert.Equal("Reset label positions", commands[DiagramCommands.ResetLabels].DisplayName);
        Assert.False(commands[DiagramCommands.ResetLabels].IsEnabled);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["relation", "plain"]).AsTask());
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ResetLabels));

        Assert.Empty(((DiagramLink)diagram.Find("relation")!).LabelPositions);
        await cut.InvokeAsync(diagram.Undo);
        Assert.Equal(0.25, ((DiagramLink)diagram.Find("relation")!).LabelPositions["name"].Along);
    }

    [Fact]
    public async Task TextsOfALinkWhoseTypeDeclaresSlotsAreEditedInPlace()
    {
        var diagram = CreateDiagram();
        var committing = new List<DiagramTextCommittingEventArgs>();
        var committed = new List<DiagramTextCommittedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.TextCommitting, committing.Add)
            .Add(p => p.TextCommitted, committed.Add));

        var name = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("relation", "name", "has", cut.Instance.ScriptVersion, 0));
        var to = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("relation", "to", string.Empty, cut.Instance.ScriptVersion, 0));
        var plain = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("plain", "label", "TLS", cut.Instance.ScriptVersion, 0));

        Assert.True(name.Accepted);
        Assert.True(to.Accepted);
        Assert.False(plain.Accepted);
        var link = (DiagramLink)diagram.Find("relation")!;
        Assert.Equal("has", link.Label);
        Assert.False(link.Texts.ContainsKey("to"));
        Assert.Equal(("owns", "has"), (committing[0].OldText, committing[0].NewText));
        Assert.Equal(["relation", "relation"], committed.Select(static x => x.ElementId));
        Assert.Equal("HTTPS", ((DiagramLink)diagram.Find("plain")!).Label);
    }

    [Fact]
    public async Task EditTextWorksOnALinkOnlyWhenItsTypeDeclaresSlots()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["relation"]).AsTask());
        Assert.True(commands[DiagramCommands.EditText].IsEnabled);
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["plain"]).AsTask());
        Assert.False(commands[DiagramCommands.EditText].IsEnabled);
    }

    [Fact]
    public void TheScriptGetsTheSlotsOfLinkTypesThatDeclareThem()
    {
        var diagram = CreateDiagram();
        var schema = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(diagram.Index, "links", true), MusselDiagramOptions.Default));
        var table = ScriptJson.ToElement(ScriptTables.Build(diagram.Snapshot.Version, diagram.Snapshot, diagram.Index));

        var types = schema.GetProperty("linkTypes").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);
        var slots = types["relation"].GetProperty("slots");
        Assert.Equal(["name", "from", "to", "note", "kind"], slots.EnumerateArray().Select(static x => x.GetProperty("name").GetString()));
        Assert.Equal("target", slots[2].GetProperty("placement").GetString());
        Assert.Equal(20, slots[2].GetProperty("distance").GetDouble());
        Assert.False(types["plain"].TryGetProperty("slots", out _));
        var links = table.GetProperty("links").EnumerateArray().ToDictionary(static x => x.GetProperty("id").GetString()!, static x => x.GetProperty("editable").GetBoolean());
        Assert.True(links["relation"]);
        Assert.False(links["plain"]);
    }

    [Fact]
    public void APointIsMeasuredAlongTheRouteFromTheEndOfItsPlacement()
    {
        ImmutableArray<DiagramPoint> route = [new(0, 0), new(100, 0), new(100, 0), new(100, 50)];

        Assert.Equal((new DiagramPoint(75, 0), new DiagramPoint(1, 0)), LinkLabelLayout.PointAlong(route, DiagramLinkLabelPlacement.Middle, 0));
        Assert.Equal((new DiagramPoint(12, 0), new DiagramPoint(1, 0)), LinkLabelLayout.PointAlong(route, DiagramLinkLabelPlacement.Source, 12));
        Assert.Equal((new DiagramPoint(100, 38), new DiagramPoint(0, 1)), LinkLabelLayout.PointAlong(route, DiagramLinkLabelPlacement.Target, 12));
        Assert.Equal((new DiagramPoint(100, 50), new DiagramPoint(0, 1)), LinkLabelLayout.PointAlong(route, DiagramLinkLabelPlacement.Source, 1000));
        Assert.Equal((new DiagramPoint(0, 0), new DiagramPoint(1, 0)), LinkLabelLayout.PointAlong(route, DiagramLinkLabelPlacement.Target, 1000));
        Assert.Equal((new DiagramPoint(5, 5), default), LinkLabelLayout.PointAlong([new(5, 5), new(5, 5)], DiagramLinkLabelPlacement.Middle, 0));
        Assert.Equal(default, LinkLabelLayout.PointAlong([], DiagramLinkLabelPlacement.Middle, 0));
    }

    [Fact]
    public void ACurveIsMeasuredOnTheCurveAndOtherFormsOnTheirPoints()
    {
        ImmutableArray<DiagramPoint> route = [new(0, 0), new(50, 0), new(50, 100), new(100, 100)];

        var curve = LinkLabelLayout.Polyline(route, DiagramLineForm.Curved);
        Assert.Equal(LinkLabelLayout.CurveSteps + 1, curve.Length);
        Assert.Equal(route[0], curve[0]);
        Assert.Equal(route[3], curve[^1]);
        var (middle, _) = LinkLabelLayout.PointAlong(curve, DiagramLinkLabelPlacement.Middle, 0);
        Assert.Equal(50, middle.X, 6);
        Assert.Equal(50, middle.Y, 6);
        Assert.Equal(route, LinkLabelLayout.Polyline(route, DiagramLineForm.Orthogonal));
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "table", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "table", Bounds = new DiagramRect(300, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "c", Type = "table", Bounds = new DiagramRect(0, 100, 100, 50) });
        diagram.Add(new DiagramNode { Id = "d", Type = "table", Bounds = new DiagramRect(300, 100, 100, 50) });
        diagram.Add(new DiagramNode { Id = "e", Type = "step", Bounds = new DiagramRect(0, 300, 100, 50) });
        diagram.Add(new DiagramNode { Id = "f", Type = "step", Bounds = new DiagramRect(300, 450, 100, 50) });
        diagram.Connect(new DiagramLink { Id = "curve", Type = "curve", Source = new DiagramLinkEnd("e", "out"), Target = new DiagramLinkEnd("f", "in"), Label = "async" });
        diagram.Connect(new DiagramLink { Id = "plain", Type = "plain", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b"), Label = "HTTPS" });
        diagram.Connect(new DiagramLink
        {
            Id = "relation",
            Type = "relation",
            Source = new DiagramLinkEnd("c"),
            Target = new DiagramLinkEnd("d"),
            Label = "owns",
            Texts = ImmutableDictionary<string, string>.Empty.Add("to", "N").Add("note", "AWS Lambda functions").Add("kind", "FK")
        });
        return diagram;
    }
}
