namespace MusselDiagram;

using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

using MusselDiagram.Internal;

public sealed class ParityTests
{
    private static readonly double[] Grids = [0, 10, 15];

    private static readonly string[] SelectNames = ["parent", "child", "previous", "next", "left", "right", "up", "down"];

    private static readonly IDiagramTreeLayout[] Flows =
    [
        new DiagramTreeLayout { Direction = DiagramLayoutDirection.Right },
        new DiagramTreeLayout { Direction = DiagramLayoutDirection.Left },
        new DiagramTreeLayout { Direction = DiagramLayoutDirection.Up },
        new DiagramTreeLayout(),
        new DiagramMindMapLayout()
    ];

    private static readonly (DiagramLinkLabelPlacement Placement, double Distance)[] LabelPlaces =
    [
        (DiagramLinkLabelPlacement.Source, 12),
        (DiagramLinkLabelPlacement.Middle, 0),
        (DiagramLinkLabelPlacement.Target, 30),
        (DiagramLinkLabelPlacement.Source, 5000)
    ];

    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "box", DisplayName = "Web server", Category = "compute", SearchWords = ["ec2", "instance"] },
            new DiagramNodeType { Name = "locked", DisplayName = "Server" },
            new DiagramNodeType { Name = "street", DisplayName = "ΟΔΟΣ" },
            new DiagramNodeType { Name = "size", DisplayName = "GROẞ" },
            new DiagramNodeType { Name = "road", DisplayName = "Straße" },
            new DiagramNodeType { Name = "temperature", DisplayName = "\u212A" },
            new DiagramNodeType
            {
                Name = "svc",
                Ports =
                [
                    new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left, Kind = "http", MaxLinks = 1 },
                    new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right, Kind = "http" },
                    new DiagramPortDefinition { Id = "sql", Direction = DiagramPortDirection.Out, Side = DiagramSide.Bottom, Kind = "sql", Accepts = ["db"] },
                    new DiagramPortDefinition { Id = "top", Side = DiagramSide.Top, Ratio = 0.25, Offset = 4, Rejects = ["box"] }
                ]
            },
            new DiagramNodeType { Name = "db", Ports = [new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Kind = "sql", Side = DiagramSide.Left }], ConnectsAsWhole = true },
            new DiagramNodeType
            {
                Name = "table",
                RowHeaderHeight = 30,
                RowHeight = 24,
                Ports =
                [
                    new DiagramPortDefinition { Id = "id", Side = DiagramSide.Left, Row = 0 },
                    new DiagramPortDefinition { Id = "owner", Side = DiagramSide.Right, Row = 2, Offset = 3 }
                ]
            }
        ],
        GroupTypes =
        [
            new DiagramGroupType { Name = "zone", DisplayName = "Availability zone", Category = "network" },
            new DiagramGroupType { Name = "shelf", Collapsible = true, ConnectsAsWhole = true, Ports = [new DiagramPortDefinition { Id = "in", Side = DiagramSide.Left, Ratio = 0.75 }, new DiagramPortDefinition { Id = "out", Side = DiagramSide.Right, Row = 9 }] }
        ],
        Categories = [new DiagramCategory { Name = "compute", DisplayName = "Compute" }, new DiagramCategory { Name = "network", DisplayName = "Network" }],
        LinkTypes =
        [
            new DiagramLinkType { Name = "ortho", CornerRadius = 7.5 },
            new DiagramLinkType { Name = "line", Form = DiagramLineForm.Straight, TargetMarker = DiagramMarker.None },
            new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved, SourceMarker = DiagramMarker.Circle, StubLength = 30, CornerRadius = 6 },
            new DiagramLinkType { Name = "flow", AllowCycles = false, AllowCrossParent = false, AllowSelf = true, AllowDuplicate = true },
            new DiagramLinkType { Name = "wide", SourceMarker = DiagramMarker.Arrow, CornerRadius = 1000 },
            new DiagramLinkType { Name = "apart", EndsAtGroup = true }
        ],
        DefaultLinkType = "ortho"
    };

    [Fact]
    public async Task ScriptAndCoreAgree()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "zone", Type = "zone", Bounds = new DiagramRect(600, 600, 500, 300) });
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "box", Bounds = new DiagramRect(300.125, 100.375, 100, 50) });
        diagram.Add(new DiagramNode { Id = "s1", Type = "svc", Bounds = new DiagramRect(0, 300, 120, 61) });
        diagram.Add(new DiagramNode { Id = "s2", Type = "svc", Bounds = new DiagramRect(400.5, 500.25, 120, 60) });
        diagram.Add(new DiagramNode { Id = "d", Type = "db", Bounds = new DiagramRect(-300, 200, 80, 80) });
        diagram.Add(new DiagramNode { Id = "z", Type = "box", Bounds = new DiagramRect(640, 660, 100, 50), ParentId = "zone" });
        diagram.Add(new DiagramNode { Id = "l", Type = "locked", Bounds = new DiagramRect(-200, -300, 100, 50), Locked = true });
        diagram.Add(new DiagramNode { Id = "u", Type = "unknown", Bounds = new DiagramRect(200, -300, 100, 50) });
        diagram.Add(new DiagramNode { Id = "t", Type = "table", Bounds = new DiagramRect(-500.5, 400.25, 160, 130) });
        diagram.Connect(new DiagramLink { Id = "taken", Type = "ortho", Source = new DiagramLinkEnd("s2", "out"), Target = new DiagramLinkEnd("s1", "in") });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "flow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        diagram.Connect(new DiagramLink { Id = "dup", Type = "ortho", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        var shelf = new DiagramGroup { Id = "f", Type = "shelf", Bounds = new DiagramRect(800.5, -400, 300, 250) };
        diagram.Add(shelf);
        diagram.Add(new DiagramNode { Id = "h", Type = "svc", Bounds = new DiagramRect(850, -300, 120, 60), ParentId = "f" });
        diagram.Connect(new DiagramLink { Id = "hb", Type = "ortho", Source = new DiagramLinkEnd("h", "out"), Target = new DiagramLinkEnd("b") });
        diagram.Connect(new DiagramLink { Id = "fa", Type = "ortho", Source = new DiagramLinkEnd("f", "out"), Target = new DiagramLinkEnd("a") });
        diagram.Replace(shelf with { Collapsed = true });
        var snapshot = diagram.Snapshot;
        var index = diagram.Index;
        var context = new RenderContext(index, "parity", true);

        var places = ShownBoxes(diagram).Where(static x => x is DiagramNode or { Collapsed: true }).SelectMany(box => index.PortsOf(box).Select(x => new DiagramLinkEnd(box.Id, x.Id)).Append(new DiagramLinkEnd(box.Id))).ToList();
        var routes = new JsonArray();
        foreach (var source in places)
        {
            foreach (var target in places)
            {
                if (String.Equals(source.ElementId, target.ElementId, StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var type in Schema.LinkTypes)
                {
                    routes.Add(Route(snapshot, index, source, target, type, Grids[routes.Count % Grids.Length]));
                }

                var whole = (source.PortId is null) && (target.PortId is null);
                var chosen = routes.Count % Flows.Length;
                for (var i = 0; i < Flows.Length; i++)
                {
                    if (whole || (i == chosen))
                    {
                        routes.Add(Route(snapshot, index, source, target, Schema.LinkTypes[routes.Count % Schema.LinkTypes.Length], Grids[routes.Count % Grids.Length], Flows[i]));
                    }
                }
            }
        }

        var rules = new JsonArray();
        foreach (var source in places)
        {
            foreach (var target in places)
            {
                foreach (var linkType in new[] { "ortho", "flow" })
                {
                    var reason = DiagramRules.CheckConnection(snapshot, index, source, target, linkType, static _ => true, null, true);
                    rules.Add(new JsonObject
                    {
                        ["source"] = End(source),
                        ["target"] = End(target),
                        ["linkType"] = linkType,
                        ["expected"] = reason is null ? null : JsonNamingPolicy.CamelCase.ConvertName(reason.Kind.ToString())
                    });
                }
            }
        }

        var numbers = new JsonArray();
        foreach (var value in new[] { 0.125, 0.135, 2.675, 1.005, -0.125, -1.005, 12.345, 0.0001, 100.995, -0.004, 300.125, 0.5, -2.5 })
        {
            numbers.Add(new JsonObject { ["value"] = value, ["expected"] = LinkRouting.Format(value) });
        }

        var searches = new JsonArray();
        var entries = Schema.NodeTypes.Cast<DiagramBoxType>().Concat(Schema.GroupTypes).Select(static x => new PaletteEntry(x, null)).ToList();
        foreach (var query in new[] { "server", "SERVER", "ec2", "comp", "net zone", "web serv", "db", " ", "x", "οδοσ", "groß", "strasse", "k", "server\u0085", "\uFEFFserver" })
        {
            searches.Add(new JsonObject
            {
                ["query"] = query,
                ["names"] = new JsonArray([.. entries.Select(static x => JsonValue.Create(x.Type!.Name))]),
                ["expected"] = new JsonArray([.. TypeSearch.Search(entries, query, index, null).Select(static x => JsonValue.Create(x.Type!.Name))])
            });
        }

        var previews = new JsonArray();
        foreach (var (width, height) in new[] { (34.56, 34.56), (120d, 80d), (140d, 60d), (220d, 60d), (40d, 120d), (800d, 8d), (8d, 800d), (0d, 60d), (-5d, 5d) })
        {
            var size = new DiagramSize(width, height);
            var box = Svg.PreviewBox(size);
            previews.Add(new JsonObject { ["width"] = width, ["height"] = height, ["expected"] = String.Join(',', new[] { box.X, box.Y, box.Width, box.Height, Svg.PreviewRadius(3, size), Svg.PreviewRadius(100, size) }.Select(LinkRouting.Format)) });
        }

        var (ends, lanes, handmade) = Ends();
        var drawn = Drawn();
        var moves = Moves();
        var selects = Selects();
        var data = new JsonObject
        {
            ["table"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Build(snapshot.Version, snapshot, snapshot.TreesOf(index))).GetRawText()),
            ["schema"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Schema(context, MusselDiagramOptions.Default)).GetRawText()),
            ["routes"] = routes,
            ["rules"] = rules,
            ["numbers"] = numbers,
            ["searches"] = searches,
            ["previews"] = previews,
            ["ends"] = ends,
            ["lanes"] = lanes,
            ["handmade"] = handmade,
            ["drawn"] = drawn,
            ["moves"] = moves,
            ["selects"] = selects
        };
        var file = Path.Combine(Path.GetTempPath(), $"mussel-diagram-parity-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, data.ToJsonString(), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
        try
        {
            var (exitCode, log) = await RunNodeAsync(file).ConfigureAwait(true);
            if (exitCode is null)
            {
                Assert.Skip("node was not found, so the parity tests are skipped.");
                return;
            }

            Assert.True(exitCode == 0, log);
            Assert.True(routes.Count > 500);
            Assert.Contains(rules, x => x?["expected"] is null);
            Assert.Contains(rules, x => (string?)x?["expected"] == "limit");
            Assert.Contains(rules, x => (string?)x?["expected"] == "cycle");
            Assert.Contains(searches, x => x?["expected"]?.AsArray().Count == 2);
            Assert.InRange(ends.Count(static x => x!["depth"]!.GetValue<bool>()), 100, ends.Count);
            Assert.InRange(ends.Count(static x => x!["figure"]!.GetValue<bool>()), 300, ends.Count);
            Assert.InRange(ends.Count(static x => x!["rounded"]!.GetValue<bool>()), 50, ends.Count);
            Assert.InRange(ends.Count(static x => x!["straight"]!.GetValue<bool>()), 100, ends.Count);
            Assert.InRange(ends.Count(static x => x!["hidden"]!.GetValue<bool>()), 100, ends.Count);
            Assert.InRange(ends.Count(static x => x!["back"]!.GetValue<bool>()), 50, ends.Count);
            foreach (var form in new[] { "orthogonal", "straight", "curved" })
            {
                Assert.InRange(ends.Count(x => (string?)x!["named"] == form), 100, ends.Count);
            }

            Assert.True(drawn["links"]!.AsArray().Count > 100);
            var courses = lanes.GroupBy(static x => (string)x!["course"]!, StringComparer.Ordinal).ToDictionary(static x => x.Key, static x => x.Count(), StringComparer.Ordinal);
            foreach (var form in new[] { "orthogonal", "straight", "curved" })
            {
                foreach (var kind in new[] { "whole", "half", "ports", "shared half", "shared ports", "loop", "loop from port", "loop to port" })
                {
                    Assert.InRange(courses.GetValueOrDefault($"{form} {kind}"), 30, lanes.Count);
                }
            }

            var changes = handmade.GroupBy(static x => $"{x!["form"]} {x["change"]} {((string?)x["expected"] == "none" ? "lost" : "kept")}", StringComparer.Ordinal).ToDictionary(static x => x.Key, static x => x.Count(), StringComparer.Ordinal);
            foreach (var form in new[] { "orthogonal", "straight" })
            {
                foreach (var kind in new[] { "made kept", "made lost", "together kept", "source kept", "source lost", "target kept", "target lost", "resized kept", "reconnected kept", "reconnected lost" })
                {
                    Assert.InRange(changes.GetValueOrDefault($"{form} {kind}"), 10, handmade.Count);
                }
            }

            Assert.Equal([1, 2, 3, 5, 6], moves["cases"]!.AsArray().Select(static x => x!["expected"]!.AsArray().Count).Distinct().Order());
            var values = selects["cases"]!.AsArray().SelectMany(static x => x!["expected"]!.AsObject()).Select(static x => $"{x.Key}={x.Value!.GetValue<bool>()}").ToHashSet(StringComparer.Ordinal);
            Assert.Equal(SelectNames.Select(static x => $"{x}=True").Concat(SelectNames.Select(static x => $"{x}=False")).Order(StringComparer.Ordinal), values.Order(StringComparer.Ordinal));
            Assert.Contains(selects["readings"]!.AsArray(), x => x!["swapped"]!.GetValue<bool>());
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task TheSizesTheScriptOffersAreTaken()
    {
        string[] handles = ["n", "e", "s", "w", "ne", "nw", "se", "sw"];
        DiagramSize?[] limits = [null, new DiagramSize(60, 40), new DiagramSize(150, 90), new DiagramSize(220, 160), new DiagramSize(120, Double.PositiveInfinity)];
        var random = new RandomNumbers();
        var cases = new JsonArray();
        var diagrams = new List<(Diagram Diagram, DiagramBox Box)>();
        for (var i = 0; i < 3000; i++)
        {
            var least = random.Pick<DiagramSize?>([null, new DiagramSize(40, 30), new DiagramSize(130, 100)]);
            var most = random.Pick(limits);
            var isGroup = random.Next(3) > 0;
            var diagram = new Diagram(new DiagramSchema
            {
                NodeTypes = [new DiagramNodeType { Name = "box", MinSize = least, MaxSize = most }, new DiagramNodeType { Name = "child" }],
                GroupTypes = [new DiagramGroupType { Name = "area", MinSize = least, MaxSize = most, Padding = new DiagramThickness(10, 20, 5, 15) }]
            });
            var bounds = new DiagramRect(random.Next(50), random.Next(50), 20 + random.Next(200), 20 + random.Next(150));
            diagram.Add(isGroup ? new DiagramGroup { Id = "a", Type = "area", Bounds = bounds } : new DiagramNode { Id = "a", Type = "box", Bounds = bounds });
            for (var j = random.Next(3); isGroup && (j > 0); j--)
            {
                diagram.Add(new DiagramNode { Id = $"c{j}", Type = "child", ParentId = "a", Bounds = new DiagramRect(bounds.X + 10 + random.Next(80), bounds.Y + 20 + random.Next(60), 30, 20) });
            }

            var box = (DiagramBox)diagram.Snapshot.Find("a")!;
            diagrams.Add((diagram, box));
            var type = ScriptTables.Schema(new RenderContext(diagram.Index, "sizes", true), MusselDiagramOptions.Default).Types.Single(x => String.Equals(x.Name, box.Type, StringComparison.Ordinal));
            var children = diagram.Snapshot.GetChildren("a");
            cases.Add(new JsonObject
            {
                ["box"] = new JsonObject { ["x"] = box.Bounds.X, ["y"] = box.Bounds.Y, ["w"] = box.Bounds.Width, ["h"] = box.Bounds.Height },
                ["handle"] = random.Pick(handles),
                ["dx"] = random.Next(500) - 250,
                ["dy"] = random.Next(500) - 250,
                ["shift"] = random.Next(2) == 0,
                ["limits"] = new JsonObject
                {
                    ["minW"] = type.MinW ?? 10,
                    ["minH"] = type.MinH ?? 10,
                    ["maxW"] = type.MaxW,
                    ["maxH"] = type.MaxH,
                    ["inner"] = children.IsEmpty
                        ? null
                        : new JsonObject { ["left"] = children.Min(static x => x.Bounds.X) - 10, ["top"] = children.Min(static x => x.Bounds.Y) - 20, ["right"] = children.Max(static x => x.Bounds.Right) + 5, ["bottom"] = children.Max(static x => x.Bounds.Bottom) + 15 }
                }
            });
        }

        var data = new JsonObject { ["table"] = JsonNode.Parse("""{ "version": 1, "boxes": [], "links": [] }"""), ["schema"] = JsonNode.Parse("""{ "types": [], "linkTypes": [] }"""), ["routes"] = new JsonArray(), ["rules"] = new JsonArray(), ["numbers"] = new JsonArray(), ["sizes"] = cases };
        var file = Path.Combine(Path.GetTempPath(), $"mussel-diagram-parity-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, data.ToJsonString(), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
        try
        {
            var (exitCode, log) = await RunNodeAsync(file).ConfigureAwait(true);
            if (exitCode is null)
            {
                Assert.Skip("node was not found, so the parity tests are skipped.");
                return;
            }

            Assert.True(exitCode == 0, log);
            var sizes = JsonNode.Parse(log)!["sizes"]!.AsArray();
            Assert.Equal(cases.Count, sizes.Count);
            var (stopped, held) = (0, 0);
            for (var i = 0; i < sizes.Count; i++)
            {
                var (diagram, box) = diagrams[i];
                double[] at = [.. sizes[i]!.AsArray().Select(static x => x!.GetValue<double>())];
                var after = new DiagramRect(at[0], at[1], at[2], at[3]);
                Assert.True(SizeLimits.Allows(diagram.Snapshot, diagram.Index, box, box.Bounds, after), $"{cases[i]!.ToJsonString()} {after}");
                var most = diagram.Index.FindBoxType(box)!.MaxSize;
                var changed = Math.Abs(after.Width - box.Bounds.Width) > 1;
                stopped += changed && (most is { } limit) && (Math.Abs(after.Width - limit.Width) < 0.01) ? 1 : 0;
                held += changed && (most is { } passed) && (after.Width > passed.Width + 1) ? 1 : 0;
            }

            Assert.InRange(stopped, 100, sizes.Count);
            Assert.InRange(held, 50, sizes.Count);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void TheScriptKnowsTheTypesWhoseLinksEndAtGroups()
    {
        var schema = new DiagramSchema { LinkTypes = [new DiagramLinkType { Name = "line" }, new DiagramLinkType { Name = "apart", EndsAtGroup = true }] };

        var tables = ScriptTables.Schema(new RenderContext(SchemaIndex.For(schema), "ends", true), MusselDiagramOptions.Default);

        Assert.Equal([null, true], tables.LinkTypes.Select(static x => x.EndsAtGroup));
    }

    [Fact]
    public void OnlyTheLinksThatCanSwitchTheirPortsAreMarked()
    {
        DiagramPortDefinition[] ports = [new() { Id = "left", Side = DiagramSide.Left, SwitchGroup = "side" }, new() { Id = "right", Side = DiagramSide.Right, SwitchGroup = "side" }, new() { Id = "top", Side = DiagramSide.Top }];
        var diagram = new Diagram(new DiagramSchema { NodeTypes = [new DiagramNodeType { Name = "box", ConnectsAsWhole = true, Ports = [.. ports] }], LinkTypes = [new DiagramLinkType { Name = "line", AllowDuplicate = true }] });
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "box", Bounds = new DiagramRect(300, 0, 100, 50) });
        foreach (var (id, source, target) in new[] { ("source", "right", null), ("target", null, "left"), ("fixed", "top", "top"), ("whole", null, null), ("manual", "right", "left"), ("locked", "right", "left"), ("unknown", "right", "left") })
        {
            diagram.Connect(new DiagramLink { Id = id, Type = "line", Source = new DiagramLinkEnd("a", source), Target = new DiagramLinkEnd("b", target), Locked = id == "locked" });
        }

        var manual = (DiagramLink)diagram.Find("manual")!;
        diagram.Replace(manual with { Route = [manual.Route[0], new DiagramPoint(200, 25), new DiagramPoint(200, 90), new DiagramPoint(250, 90), new DiagramPoint(250, 25), manual.Route[^1]], RouteState = DiagramRouteState.Manual });
        diagram.Merge([(DiagramLink)diagram.Find("unknown")! with { Type = "gone" }]);
        Assert.Equal(DiagramRouteState.Manual, ((DiagramLink)diagram.Find("manual")!).RouteState);

        var table = ScriptTables.Build(1, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index));

        Assert.Equal(["source", "target"], table.Links.Where(static x => x.Switches == true).Select(static x => x.Id));
    }

    [Fact]
    public async Task TheScriptSwitchesToThePortsTheChangeTakes()
    {
        DiagramSide[] sides = [DiagramSide.Left, DiagramSide.Right, DiagramSide.Top, DiagramSide.Bottom];
        string?[] groups = [null, "side", "side", "side", "other"];
        var random = new RandomNumbers();
        var types = Enumerable.Range(0, 12).Select(TypeOf).ToArray();
        var diagramSchema = new DiagramSchema { NodeTypes = [.. types], LinkTypes = [new DiagramLinkType { Name = "one" }, new DiagramLinkType { Name = "many", AllowDuplicate = true }] };
        var cases = new JsonArray();
        var kinds = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < 1500; i++)
        {
            var diagram = new Diagram(diagramSchema);
            foreach (var id in new[] { "a", "b", "c" })
            {
                diagram.Add(new DiagramNode { Id = id, Type = random.Pick(types).Name, Bounds = new DiagramRect(random.Next(40) * 10, random.Next(40) * 10, 100, 60), Locked = random.Next(20) == 0 });
            }

            for (var j = 0; j < 4; j++)
            {
                diagram.Connect(new DiagramLink { Id = $"other{j}", Type = "one", Source = EndOf(random.Pick(["a", "b"])), Target = EndOf(random.Pick(["b", "c"])) });
            }

            diagram.Connect(new DiagramLink { Id = "ab", Type = random.Pick(["one", "many"]), Source = EndOf("a"), Target = EndOf(random.Next(20) == 0 ? "a" : "b"), Locked = random.Next(20) == 0 });
            var before = diagram.Snapshot;
            var table = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Build(before.Version, before, before.TreesOf(diagram.Index))).GetRawText());
            var moved = random.Pick<string[]>([["a"], ["b"], ["a", "b"]]);
            var offset = new DiagramPoint((random.Next(80) - 40) * 10, (random.Next(80) - 40) * 10);
            var others = before.Links.Where(static x => x.Id != "ab").ToArray();
            diagram.Delete(others.Select(static x => x.Id));
            foreach (var other in others)
            {
                diagram.Connect(other with { Locked = true });
            }

            diagram.Move(moved, offset);
            var (from, to) = ((DiagramLink)before.Find("ab")!, (DiagramLink)diagram.Find("ab")!);
            var kind = (from.Source, from.Target) == (to.Source, to.Target) ? "same" : "switched";
            kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
            cases.Add(new JsonObject
            {
                ["table"] = table,
                ["moved"] = new JsonObject(moved.Select(x => KeyValuePair.Create(x, (JsonNode?)new JsonObject { ["x"] = ((DiagramBox)diagram.Find(x)!).Bounds.X, ["y"] = ((DiagramBox)diagram.Find(x)!).Bounds.Y }))),
                ["expected"] = $"{to.Source.PortId ?? "null"} {to.Target.PortId ?? "null"}"
            });
        }

        var schema = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(SchemaIndex.For(diagramSchema), "switches", true), MusselDiagramOptions.Default)).GetRawText());
        var data = new JsonObject { ["table"] = JsonNode.Parse("""{ "version": 1, "boxes": [], "links": [] }"""), ["schema"] = JsonNode.Parse("""{ "types": [], "linkTypes": [] }"""), ["routes"] = new JsonArray(), ["rules"] = new JsonArray(), ["numbers"] = new JsonArray(), ["switches"] = new JsonObject { ["schema"] = schema, ["cases"] = cases } };
        var file = Path.Combine(Path.GetTempPath(), $"mussel-diagram-parity-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, data.ToJsonString(), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
        try
        {
            var (exitCode, log) = await RunNodeAsync(file).ConfigureAwait(true);
            if (exitCode is null)
            {
                Assert.Skip("node was not found, so the parity tests are skipped.");
                return;
            }

            Assert.True(exitCode == 0, log);
            Assert.InRange(kinds["switched"], 200, cases.Count - 200);
        }
        finally
        {
            File.Delete(file);
        }

        DiagramLinkEnd EndOf(string id) => new(id, random.Pick([null, "p0", "p1", "p2", "p3", "p4"]));

        DiagramNodeType TypeOf(int number) => new()
        {
            Name = $"type{number}",
            ConnectsAsWhole = true,
            Permissions = number == 11 ? DiagramPermissions.Move : DiagramPermissions.All,
            Ports = [.. Enumerable.Range(0, 5).Select(PortOf)]
        };

        DiagramPortDefinition PortOf(int number) => new()
        {
            Id = $"p{number}",
            Side = random.Pick(sides),
            Ratio = random.Pick<double?>([null, 0.25, 0.8]),
            SwitchGroup = random.Pick(groups),
            MaxLinks = random.Next(3) == 0 ? 1 : null,
            Direction = random.Pick([DiagramPortDirection.Both, DiagramPortDirection.Both, DiagramPortDirection.In, DiagramPortDirection.Out]),
            Kind = random.Pick([null, null, "a", "b"])
        };
    }

    private static (JsonArray Ends, JsonArray Lanes, JsonArray Handmade) Ends()
    {
        string?[] portIds = [null, null, null, null, "in", "out", "sql", "top", "far"];
        DiagramLook[] looks =
        [
            new(),
            new() { CornerRadius = 12.5 },
            new() { CornerRadius = 1000 },
            new() { Shape = DiagramShape.Ellipse },
            new() { Shape = DiagramShape.Diamond },
            new() { Shape = DiagramShape.Path },
            new() { Shape = DiagramShape.Path, Path = "M0.25,0L0.75,0L1,0.5L0.75,1L0.25,1L0,0.5Z" },
            new() { Shape = DiagramShape.Path, Path = "M0,0L1,1H0Z" },
            new() { Shape = DiagramShape.Path, Path = "M0.1,0.2H0.8L0.3,0.55L1.2,0.9H0.2Z" },
            new() { Shape = DiagramShape.Path, Path = "M0,0.15A0.5,0.15 0 0 1 1,0.15V0.8C0.7,0.6 0.4,1.1 0,0.85ZM0,0.15a0.5,0.15 0 0 0 1,0" }
        ];
        double[] sizes = [6, 40, 50, 64.5, 120, 300];
        DiagramLabelSlot[] slots =
        [
            new() { Name = "below", Placement = DiagramLabelPlacement.Below, Width = 90 },
            new() { Name = "under", Placement = DiagramLabelPlacement.Below, Width = 40, Format = new DiagramTextFormat { Alignment = DiagramTextAlignment.Start } },
            new() { Name = "above", Placement = DiagramLabelPlacement.Above },
            new() { Name = "before", Placement = DiagramLabelPlacement.Before, Width = 70, Format = new DiagramTextFormat { Alignment = DiagramTextAlignment.Start } },
            new() { Name = "after", Placement = DiagramLabelPlacement.After, Width = 60 }
        ];
        slots = [.. slots.Select(static x => x with { DefaultText = "name" })];
        var service = Schema.NodeTypes.Single(static x => x.Name == "svc");
        service = service with { Slots = [.. slots], Ports = [.. service.Ports, new DiagramPortDefinition { Id = "far", Side = DiagramSide.Bottom, Offset = 30 }] };
        DiagramNodeType[] types = [.. looks.Select((x, i) => service with { Name = $"type{i}", Look = x })];
        DiagramGroupType[] groupTypes = [.. types.Select(static x => new DiagramGroupType { Name = x.Name, Look = x.Look, Slots = x.Slots, Ports = x.Ports, Collapsible = true, Padding = new DiagramThickness(0, 30, 0, 0) })];
        var index = SchemaIndex.For(new DiagramSchema { NodeTypes = [.. types], GroupTypes = [.. groupTypes] });
        var edges = ScriptTables.Schema(new RenderContext(index, "ends", true), MusselDiagramOptions.Default).Types.Where(static x => !x.Group).ToDictionary(static x => x.Name, static x => x.Edges, StringComparer.Ordinal);
        var ends = new JsonArray();
        var random = new RandomNumbers();
        for (var i = 0; i < 4000; i++)
        {
            var source = NextBox("source");
            var target = NextBox("target");
            target.Box = Placed(i, source.Box, target.Box);
            var type = Schema.LinkTypes[random.Next(2) * random.Next(3)];
            var grid = random.Pick(Grids);
            var tree = random.Next(4) == 0 ? random.Pick(Flows) : null;
            var (start, end) = LinkEnds.Anchors(EndOf(source), EndOf(target), type.Form, grid, tree);
            var bare = LinkEnds.Anchors(EndOf(source) with { Labels = [] }, EndOf(target) with { Labels = [] }, type.Form, grid, tree);
            var square = LinkEnds.Anchors(EndOf(source) with { Labels = [], Radius = 0 }, EndOf(target) with { Labels = [], Radius = 0 }, type.Form, grid, tree);
            var course = new LinkCourse(null, EndOf(source), EndOf(target), type, type.Form, grid, tree);
            var route = course.Simple();
            ends.Add(new JsonObject
            {
                ["source"] = BoxOf(source.Box),
                ["target"] = BoxOf(target.Box),
                ["link"] = new JsonObject { ["sourcePort"] = source.Port, ["sourceBand"] = source.Band, ["targetPort"] = target.Port, ["targetBand"] = target.Band, ["form"] = ScriptTables.FormName(type.Form), ["stub"] = type.StubLength, ["grid"] = grid, ["flow"] = ScriptTables.FlowName(tree) },
                ["expected"] = LinkRouting.ToPath(route, type.Form, 0, 0, 0),
                ["depth"] = (bare.Start.Depth > 0) || (bare.End.Depth > 0),
                ["figure"] = ((EndOf(source) is { Shape: DiagramShape.Path } first) && Reaches(first, bare.Start)) || ((EndOf(target) is { Shape: DiagramShape.Path } second) && Reaches(second, bare.End)),
                ["rounded"] = bare != square,
                ["named"] = bare != (start, end) ? ScriptTables.FormName(type.Form) : null,
                ["hidden"] = (source.Band ?? target.Band) is not null,
                ["back"] = course.TurnsBack,
                ["straight"] = (type.Form == DiagramLineForm.Orthogonal) && (route.Length == 2)
            });
        }

        string?[] laneIds = [null, null, "in", "out", "sql", "top", "far"];
        double[] stubs = [0, 5, 20, 30];
        var lanes = new JsonArray();
        for (var i = 0; i < 6000; i++)
        {
            var source = NextBox("source").Box;
            var target = Placed(i, source, NextBox("target").Box);
            var type = Schema.LinkTypes[random.Next(3)] with { StubLength = random.Pick(stubs) };
            var grid = random.Pick(Grids);
            var tree = random.Next(8) == 0 ? random.Pick(Flows) : null;
            var isLoop = random.Next(4) == 0;
            if (isLoop)
            {
                target = source;
            }

            LinkTrack track = isLoop ? new LinkLoop((DiagramSide)random.Next(4), random.Next(5), random.Pick(sizes) / 4) : NextLane(source, target);
            var (sourcePort, targetPort) = track switch
            {
                LinkLane { Reversed: true } lane => (lane.Ends.To, lane.Ends.From),
                LinkLane lane => (lane.Ends.From, lane.Ends.To),
                LinkLoop loop => NextLoopEnds(source, loop),
                _ => default
            };
            var course = new LinkCourse(track, index.EndOf(source, sourcePort?.Id), index.EndOf(target, targetPort?.Id), type, type.Form, grid, tree);
            var link = new JsonObject
            {
                ["sourcePort"] = sourcePort?.Id,
                ["targetPort"] = targetPort?.Id,
                ["form"] = ScriptTables.FormName(type.Form),
                ["stub"] = type.StubLength,
                ["grid"] = grid,
                ["flow"] = ScriptTables.FlowName(tree),
                ["lane"] = track is LinkLane parallel ? JsonSerializer.SerializeToNode(ScriptTables.Lane(parallel), ScriptJsonContext.Default.ScriptLane) : null,
                ["loop"] = track is LinkLoop around ? JsonSerializer.SerializeToNode(ScriptTables.Loop(around), ScriptJsonContext.Default.ScriptLoop) : null
            };
            lanes.Add(new JsonObject
            {
                ["source"] = BoxOf(source),
                ["target"] = BoxOf(target),
                ["link"] = link,
                ["expected"] = LinkRouting.ToPath(course.Simple(), type.Form, 0, 0, 0),
                ["course"] = $"{ScriptTables.FormName(type.Form)} {CourseName(track, sourcePort, targetPort)}"
            });
        }

        string[] changes = ["together", "source", "target", "resized", "reconnected"];
        var handmade = new JsonArray();
        for (var i = 0; i < 4000; i++)
        {
            var source = NextBox("source");
            var target = NextBox("target");
            target.Box = Placed(i, source.Box, target.Box);
            var form = random.Next(3) == 0 ? DiagramLineForm.Straight : DiagramLineForm.Orthogonal;
            var route = Fitted("made", NextRoute(source.Box.Bounds.Center, target.Box.Bounds.Center), source, target, source.Box.Bounds, target.Box.Bounds, form);
            if (route.IsDefault)
            {
                continue;
            }

            var (start, end) = (source.Box.Bounds, target.Box.Bounds);
            var (x, y) = (random.Next(800) - 400, random.Next(800) - 400);
            var change = random.Pick(changes);
            if (change is "together" or "source")
            {
                source.Box = source.Box with { Bounds = start with { X = start.X + x, Y = start.Y + y } };
            }

            if (change != "source")
            {
                target.Box = target.Box with { Bounds = change == "resized" ? new DiagramRect(end.X, end.Y, random.Pick(sizes), random.Pick(sizes)) : end with { X = end.X + x, Y = end.Y + y } };
            }

            Fitted(change, route, source, target, start, change == "reconnected" ? null : end, form);
        }

        return (ends, lanes, handmade);

        ImmutableArray<DiagramPoint> Fitted(string change, ImmutableArray<DiagramPoint> route, (DiagramBox Box, string? Port, string? Band) source, (DiagramBox Box, string? Port, string? Band) target, DiagramRect formerSource, DiagramRect? formerTarget, DiagramLineForm form)
        {
            var fitted = ManualRoute.Fit(route, new ManualEnd(EndOf(source), formerSource), new ManualEnd(EndOf(target), formerTarget), form);
            handmade.Add(new JsonObject
            {
                ["source"] = BoxOf(source.Box),
                ["target"] = BoxOf(target.Box),
                ["sourcePort"] = source.Band is null ? source.Port : null,
                ["targetPort"] = target.Band is null ? target.Port : null,
                ["formerSource"] = RectOf(formerSource),
                ["formerTarget"] = RectOf(formerTarget),
                ["route"] = new JsonArray([.. route.Select(static x => new JsonObject { ["x"] = x.X, ["y"] = x.Y })]),
                ["form"] = ScriptTables.FormName(form),
                ["change"] = change,
                ["expected"] = fitted.IsDefault ? "none" : LinkRouting.ToPath(fitted, form, 0, 0, 0)
            });
            return fitted;
        }

        static JsonObject? RectOf(DiagramRect? bounds) =>
            bounds is { } rect ? new JsonObject { ["x"] = rect.X, ["y"] = rect.Y, ["w"] = rect.Width, ["h"] = rect.Height } : null;

        ImmutableArray<DiagramPoint> NextRoute(DiagramPoint from, DiagramPoint to)
        {
            var points = new List<DiagramPoint> { from };
            var isHorizontal = random.Next(2) == 0;
            for (var i = random.Next(6); i > 0; i--)
            {
                var (x, y) = (random.Next(80) * 10, random.Next(80) * 10);
                points.Add(random.Next(5) switch
                {
                    0 => new DiagramPoint(x, y),
                    1 => points[^1],
                    _ => isHorizontal ? points[^1] with { X = x } : points[^1] with { Y = y }
                });
                isHorizontal = !isHorizontal;
            }

            return [.. points, to];
        }

        static DiagramBox Placed(int i, DiagramBox source, DiagramBox target)
        {
            var (center, bounds) = (source.Bounds.Center, target.Bounds);
            return (i % 16) switch
            {
                0 => target with { Bounds = new DiagramRect(center.X - (bounds.Width / 2), center.Y - (bounds.Height / 2), bounds.Width, bounds.Height) },
                4 => target with { Bounds = source.Bounds with { X = source.Bounds.Right + (bounds.Width / 2) } },
                8 => target with { Bounds = bounds with { X = source.Bounds.Right } },
                _ => target
            };
        }

        LinkLane NextLane(DiagramBox source, DiagramBox target)
        {
            var isReversed = random.Next(2) == 0;
            var (from, to) = isReversed ? (target, source) : (source, target);
            LaneEnds[] pairs = [.. Enumerable.Range(0, 3).Select(_ => new LaneEnds(index.FindPort(from, random.Pick(laneIds)), index.FindPort(to, random.Pick(laneIds))))];
            ImmutableArray<LaneEnds> members = [.. Enumerable.Range(0, 2 + random.Next(4)).Select(_ => random.Pick(pairs))];
            return new LinkLane(random.Next(members.Length), new LaneSet(members, random.Next(2) * random.Next(60), random.Next(2) * random.Next(30)), isReversed);
        }

        (PortPlacement? Source, PortPlacement? Target) NextLoopEnds(DiagramBox box, LinkLoop loop)
        {
            var port = random.Next(2) == 0 ? index.PortsOf(box).FirstOrDefault(x => (x.Side == loop.Side) || (x.Side == LinkRouting.Turn(loop.Side, 1))) : null;
            return random.Next(2) == 0 ? (port, null) : (null, port);
        }

        static string CourseName(LinkTrack track, PortPlacement? source, PortPlacement? target) => track switch
        {
            LinkLoop => (source ?? target) is null ? "loop" : $"loop {(source is null ? "to" : "from")} port",
            LinkLane { Ends.HasPort: false } => "whole",
            LinkLane lane => $"{(lane.IsShared ? "shared " : string.Empty)}{(lane.Ends.IsHalf ? "half" : "ports")}",
            _ => string.Empty
        };

        (DiagramBox Box, string? Port, string? Band) NextBox(string id)
        {
            var type = random.Pick(types).Name;
            var bounds = new DiagramRect(random.Next(1200) / 2d, random.Next(1200) / 2d, random.Pick(sizes), random.Pick(sizes));
            var names = NextNames();
            var port = random.Pick(portIds);
            var folding = random.Next(8);
            return folding < 5
                ? (new DiagramNode { Id = id, Type = type, Bounds = bounds, LabelSizes = names }, port, null)
                : (new DiagramGroup { Id = id, Type = type, Bounds = bounds, LabelSizes = names, Collapsed = folding > 5 }, port, folding == 7 ? id : null);
        }

        ImmutableDictionary<string, DiagramSize> NextNames()
        {
            var chosen = random.Next(2) * random.Next(1 << slots.Length);
            return slots.Where((_, i) => (chosen & (1 << i)) != 0).ToImmutableDictionary(static x => x.Name, _ => new DiagramSize(10 + random.Next(70), 10 + random.Next(30)), StringComparer.Ordinal);
        }

        LinkEndBox EndOf((DiagramBox Box, string? Port, string? Band) box) => index.EndOf(box.Box, box.Band is null ? box.Port : null);

        JsonNode BoxOf(DiagramBox box)
        {
            var diagram = new Diagram(index.Schema);
            diagram.Add(box);
            var table = ScriptJson.ToElement(ScriptTables.Build(0, diagram.Snapshot, diagram.Snapshot.TreesOf(index)));
            var node = JsonNode.Parse(table.GetProperty("boxes")[0].GetRawText())!;
            if ((string?)node["outline"] == "path")
            {
                node["edges"] = edges[box.Type] is { } list ? new JsonArray([.. list.Select(static x => JsonValue.Create(x))]) : null;
            }

            return node;
        }

        static bool Reaches(LinkEndBox box, LinkAnchor anchor) =>
            (box.Port is null) && (anchor.Position.X > box.Bounds.X + 1) && (anchor.Position.X < box.Bounds.Right - 1) && (anchor.Position.Y > box.Bounds.Y + 1) && (anchor.Position.Y < box.Bounds.Bottom - 1);
    }

    private static JsonObject Drawn()
    {
        string[] types = ["ortho", "line", "curve", "apart"];
        string[] ids = ["a", "b", "s1", "s2", "shelf", "inside", "tray", "kept"];
        var random = new RandomNumbers();
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "box", Bounds = new DiagramRect(300.125, 100.375, 100, 50) });
        diagram.Add(new DiagramNode { Id = "s1", Type = "svc", Bounds = new DiagramRect(0, 300, 120, 61) });
        diagram.Add(new DiagramNode { Id = "s2", Type = "svc", Bounds = new DiagramRect(400.5, 500.25, 120, 60) });
        diagram.Add(new DiagramGroup { Id = "shelf", Type = "shelf", Bounds = new DiagramRect(800, 0, 300, 250) });
        diagram.Add(new DiagramNode { Id = "inside", Type = "svc", Bounds = new DiagramRect(850, 100, 120, 60), ParentId = "shelf" });
        diagram.Add(new DiagramGroup { Id = "tray", Type = "shelf", Bounds = new DiagramRect(800, 500, 300, 250) });
        diagram.Add(new DiagramNode { Id = "kept", Type = "svc", Bounds = new DiagramRect(850, 600, 120, 60), ParentId = "tray" });
        for (var i = 0; i < 160; i++)
        {
            diagram.Connect(new DiagramLink { Id = $"link{i}", Type = random.Pick(types), Source = NextEnd(), Target = NextEnd() });
        }

        diagram.Replace((DiagramGroup)diagram.Snapshot.Find("shelf")! with { Collapsed = true });
        var (snapshot, index) = (diagram.Snapshot, diagram.Index);
        var (trees, lanes) = (snapshot.TreesOf(index), snapshot.LanesOf(index));
        var links = new JsonArray();
        foreach (var link in snapshot.Links.Where(x => !trees.IsHidden(x.Id)))
        {
            var (source, target) = trees.ShownEnds(link);
            var type = index.FindLinkType(link.Type)!;
            links.Add(new JsonObject
            {
                ["id"] = link.Id,
                ["expected"] = LinkRouting.ToPath(new LinkCourse(lanes.Find(link.Id), EndOf(source), EndOf(target), type, type.Form, 0).Simple(), type.Form, 0, 0, 0)
            });
        }

        return new JsonObject { ["table"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Build(0, snapshot, snapshot.TreesOf(index))).GetRawText()), ["links"] = links };

        DiagramLinkEnd NextEnd()
        {
            var id = random.Pick(ids);
            var ports = diagram.Index.PortsOf((DiagramBox)diagram.Snapshot.Find(id)!);
            return new DiagramLinkEnd(id, ports.IsEmpty || (random.Next(2) == 0) ? null : ports[random.Next(ports.Length)].Id);
        }

        LinkEndBox EndOf(DiagramLinkEnd end) => index.EndOf((DiagramBox)snapshot.Find(end.ElementId)!, end.PortId);
    }

    private static JsonObject Moves()
    {
        var schema = new DiagramSchema
        {
            NodeTypes = [new DiagramNodeType { Name = "topic" }, new DiagramNodeType { Name = "gate", Size = new DiagramSize(40, 40), Attachable = true }],
            GroupTypes = [new DiagramGroupType { Name = "area" }, new DiagramGroupType { Name = "shelf", Collapsible = true }, new DiagramGroupType { Name = "set", Kind = DiagramGroupKind.Overlay }],
            LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }, new DiagramLinkType { Name = "arrow" }]
        };
        var diagram = new Diagram(schema);
        diagram.Add(new DiagramGroup { Id = "area", Type = "area", Bounds = new DiagramRect(600, 0, 400, 300) });
        foreach (var (id, x, y) in new[] { ("a", 0d, 0d), ("b", 200d, 0d), ("c", 400d, 0d), ("d", 0d, 300d), ("e", 0d, 600d), ("f", 200d, 600d), ("g", 400d, 600d), ("k", 1200d, 1000d), ("l", 1400d, 1000d), ("m", 1600d, 1000d), ("n", 1200d, 1200d) })
        {
            diagram.Add(new DiagramNode { Id = id, Type = "topic", Bounds = new DiagramRect(x, y, 100, 50) });
        }

        diagram.Add(new DiagramNode { Id = "in", Type = "topic", Bounds = new DiagramRect(640, 40, 100, 50), ParentId = "area" });
        diagram.Add(new DiagramNode { Id = "gw", Type = "gate", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "area", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        diagram.Add(new DiagramGroup { Id = "set", Type = "set", Kind = DiagramGroupKind.Overlay, MemberIds = ["e", "f"] });
        var shelf = new DiagramGroup { Id = "shelf", Type = "shelf", Bounds = new DiagramRect(600, 900, 500, 300) };
        diagram.Add(shelf);
        diagram.Add(new DiagramGroup { Id = "box", Type = "shelf", Bounds = new DiagramRect(620, 1040, 300, 140), ParentId = "shelf" });
        diagram.Add(new DiagramNode { Id = "h1", Type = "topic", Bounds = new DiagramRect(640, 960, 100, 50), ParentId = "shelf" });
        diagram.Add(new DiagramNode { Id = "h2", Type = "topic", Bounds = new DiagramRect(640, 1100, 100, 50), ParentId = "box" });
        diagram.Add(new DiagramGroup { Id = "pair", Type = "set", Kind = DiagramGroupKind.Overlay, MemberIds = ["h2", "n"] });
        foreach (var (id, type, source, target) in new[] { ("ab", "branch", "a", "b"), ("bc", "branch", "b", "c"), ("ca", "branch", "c", "a"), ("barea", "branch", "b", "area"), ("ad", "arrow", "a", "d"), ("egw", "branch", "e", "gw"), ("gwg", "branch", "gw", "g"), ("fg", "branch", "f", "g"), ("kh1", "branch", "k", "h1"), ("h1l", "branch", "h1", "l"), ("lm", "branch", "l", "m"), ("h2n", "arrow", "h2", "n") })
        {
            diagram.Connect(new DiagramLink { Id = id, Type = type, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) });
        }

        diagram.Replace(shelf with { Collapsed = true });
        var snapshot = diagram.Snapshot;
        var editor = new SnapshotEditor(snapshot, diagram.Index);
        var shown = ShownBoxes(diagram).Select(static x => x.Id).ToHashSet(StringComparer.Ordinal);
        string[][] rootSets = [["a"], ["c"], ["d"], ["area"], ["gw"], ["set"], ["e", "b"], ["shelf"], ["k"], ["l"], ["pair"], ["shelf", "k", "pair"]];
        var cases = new JsonArray();
        foreach (var roots in rootSets)
        {
            cases.Add(new JsonObject
            {
                ["roots"] = new JsonArray([.. roots.Select(static x => JsonValue.Create(x))]),
                ["expected"] = new JsonArray([.. editor.Moving(roots).Where(shown.Contains).Order(StringComparer.Ordinal).Select(static x => JsonValue.Create(x))])
            });
        }

        return new JsonObject
        {
            ["table"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Build(snapshot.Version, snapshot, snapshot.TreesOf(diagram.Index))).GetRawText()),
            ["cases"] = cases
        };
    }

    private static JsonObject Selects()
    {
        var schema = new DiagramSchema
        {
            NodeTypes = [new DiagramNodeType { Name = "topic" }, new DiagramNodeType { Name = "gate", Size = new DiagramSize(40, 40), Attachable = true }],
            GroupTypes = [new DiagramGroupType { Name = "area" }, new DiagramGroupType { Name = "shelf", Collapsible = true }],
            LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }, new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "apart", EndsAtGroup = true }]
        };
        var diagram = new Diagram(schema);
        diagram.Add(new DiagramGroup { Id = "area", Type = "area", Bounds = new DiagramRect(600, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "inner", Type = "area", Bounds = new DiagramRect(820, 140, 160, 140), ParentId = "area" });
        var shelf = new DiagramGroup { Id = "shelf", Type = "shelf", Bounds = new DiagramRect(1700, 400, 500, 900) };
        diagram.Add(shelf);
        diagram.Add(new DiagramGroup { Id = "box", Type = "shelf", Bounds = new DiagramRect(1720, 1000, 300, 200), ParentId = "shelf" });
        diagram.Add(new DiagramGroup { Id = "wide", Type = "area", Bounds = new DiagramRect(3400, 3000, 1000, 400) });
        foreach (var (id, x, y, parent) in new[] { ("w1", 4280d, 3100d, "wide"), ("w2", 4300d, 3600d, null), ("a", 0d, 0d, null), ("b", 200d, 0d, null), ("c", 400d, 30d, null), ("d", 0d, 300d, null), ("e", 0d, 600d, null), ("lock", 200d, 600d, null), ("in1", 640d, 40d, "area"), ("in2", 800d, 40d, "area"), ("in3", 640d, 180d, "area"), ("deep", 850d, 180d, "inner"), ("out", 1100d, 100d, "area"), ("far", 1400d, 500d, null), ("h1", 1720d, 500d, "shelf"), ("h2", 1740d, 1100d, "box"), ("below", 1900d, 900d, null), ("beside", 2400d, 430d, null), ("child", 2400d, 1300d, "area"), ("ring1", 3000d, 2000d, null), ("ring2", 3200d, 2000d, null) })
        {
            diagram.Add(new DiagramNode { Id = id, Type = "topic", Bounds = new DiagramRect(x, y, 100, 50), ParentId = parent, Locked = id == "lock" });
        }

        diagram.Add(new DiagramNode { Id = "ghost", Type = "topic", Bounds = new DiagramRect(-1000, 300, 100, 50), Permissions = DiagramPermissions.None });
        diagram.Add(new DiagramNode { Id = "gw", Type = "gate", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "area", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        foreach (var (id, type, source, target) in new[] { ("ab", "branch", "a", "b"), ("ac", "branch", "a", "c"), ("bin2", "branch", "b", "in2"), ("ad", "arrow", "a", "d"), ("de", "arrow", "d", "e"), ("cfar", "arrow", "c", "far"), ("dghost", "branch", "d", "ghost"), ("farh2", "arrow", "far", "h2"), ("h1beside", "branch", "h1", "beside"), ("h2child", "branch", "h2", "child"), ("h1h2", "branch", "h1", "h2"), ("shelfbelow", "branch", "shelf", "below"), ("ring", "branch", "ring1", "ring2"), ("ringback", "branch", "ring2", "ring1"), ("w1w2", "apart", "w1", "w2") })
        {
            diagram.Connect(new DiagramLink { Id = id, Type = type, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) });
        }

        diagram.Replace(shelf with { Collapsed = true });
        var snapshot = diagram.Snapshot;
        var index = diagram.Index;
        var trees = snapshot.TreesOf(index);
        var selections = ShownBoxes(diagram).Concat<DiagramElement>(snapshot.Links.Where(x => !trees.IsHidden(x.Id))).Select(static x => new[] { x.Id }).ToList();
        selections.AddRange([["ab", "c"], ["d", "a"], ["ghost"], ["missing"]]);
        var cases = new JsonArray();
        foreach (var selection in selections)
        {
            AddSelect(cases, snapshot, index, selection, default);
        }

        foreach (var center in new[] { new DiagramPoint(-100, -100), new DiagramPoint(50, 25), new DiagramPoint(700, 400), new DiagramPoint(2000, 1000), new DiagramPoint(1450, 525) })
        {
            AddSelect(cases, snapshot, index, [], center);
        }

        var readings = new JsonArray();
        var seed = 12345u;
        for (var set = 0; set < 60; set++)
        {
            var items = new List<(string Id, DiagramPoint Center)>();
            for (var i = 0; i < 8; i++)
            {
                seed = (seed * 1103515245u) + 12345u;
                var x = (seed >> 8) % 400;
                seed = (seed * 1103515245u) + 12345u;
                var y = (seed >> 8) % 300;
                items.Add(($"n{i}", new DiagramPoint(x, y)));
            }

            var order = KeySelection.ReadingOrder(items);
            readings.Add(new JsonObject
            {
                ["items"] = new JsonArray([.. items.Select(static x => new JsonObject { ["id"] = x.Id, ["x"] = x.Center.X, ["y"] = x.Center.Y })]),
                ["expected"] = new JsonArray([.. order.Select(static x => JsonValue.Create(x))]),
                ["swapped"] = Swapped(order, items)
            });
        }

        return new JsonObject
        {
            ["table"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Build(snapshot.Version, snapshot, snapshot.TreesOf(index))).GetRawText()),
            ["cases"] = cases,
            ["readings"] = readings
        };
    }

    private static IEnumerable<DiagramBox> ShownBoxes(Diagram diagram)
    {
        var trees = diagram.Snapshot.TreesOf(diagram.Index);
        return diagram.Snapshot.Groups.Cast<DiagramBox>().Concat(diagram.Snapshot.Nodes).Where(x => !trees.IsHidden(x.Id));
    }

    private static void AddSelect(JsonArray cases, DiagramSnapshot snapshot, SchemaIndex index, string[] selection, DiagramPoint center)
    {
        var (previous, next) = KeySelection.Siblings(snapshot, snapshot.TreesOf(index), selection);
        cases.Add(new JsonObject
        {
            ["selection"] = new JsonArray([.. selection.Select(static x => JsonValue.Create(x))]),
            ["center"] = new JsonObject { ["x"] = center.X, ["y"] = center.Y },
            ["expected"] = new JsonObject
            {
                ["parent"] = KeySelection.CanSelectParent(snapshot, snapshot.TreesOf(index), selection),
                ["child"] = KeySelection.CanSelectFirstChild(snapshot, snapshot.TreesOf(index), selection),
                ["previous"] = previous,
                ["next"] = next,
                ["left"] = KeySelection.HasNeighbor(snapshot, snapshot.TreesOf(index), selection, center, DiagramSide.Left),
                ["right"] = KeySelection.HasNeighbor(snapshot, snapshot.TreesOf(index), selection, center, DiagramSide.Right),
                ["up"] = KeySelection.HasNeighbor(snapshot, snapshot.TreesOf(index), selection, center, DiagramSide.Top),
                ["down"] = KeySelection.HasNeighbor(snapshot, snapshot.TreesOf(index), selection, center, DiagramSide.Bottom)
            }
        });
    }

    private static bool Swapped(List<string> order, IEnumerable<(string Id, DiagramPoint Center)> items)
    {
        var centers = items.ToDictionary(static x => x.Id, static x => x.Center, StringComparer.Ordinal);
        for (var i = 1; i < order.Count; i++)
        {
            var before = centers[order[i - 1]];
            var current = centers[order[i]];
            if ((Math.Abs(current.Y - before.Y) < 100) && (current.X < before.X))
            {
                return true;
            }
        }

        return false;
    }

    private static JsonObject Route(DiagramSnapshot snapshot, SchemaIndex index, DiagramLinkEnd source, DiagramLinkEnd target, DiagramLinkType type, double grid, IDiagramTreeLayout? tree = null)
    {
        var from = (DiagramBox)snapshot.Find(source.ElementId)!;
        var to = (DiagramBox)snapshot.Find(target.ElementId)!;
        var (sourceCut, targetCut) = LinkRouting.Cuts(type);
        var route = new LinkCourse(null, index.EndOf(from, source.PortId), index.EndOf(to, target.PortId), type, type.Form, grid, tree).Simple();
        var line = LinkLabelLayout.Polyline(route, type.Form);
        var labels = new JsonArray();
        foreach (var (placement, distance) in LabelPlaces)
        {
            var (point, tangent) = LinkLabelLayout.PointAlong(line, placement, distance);
            labels.Add(new JsonObject
            {
                ["placement"] = DiagramLinkView.PlacementName(placement),
                ["distance"] = distance,
                ["expected"] = String.Join(',', new[] { point.X, point.Y, tangent.X, tangent.Y }.Select(LinkRouting.Format))
            });
        }

        return new JsonObject
        {
            ["link"] = new JsonObject
            {
                ["source"] = source.ElementId,
                ["sourcePort"] = source.PortId,
                ["target"] = target.ElementId,
                ["targetPort"] = target.PortId,
                ["form"] = ScriptTables.FormName(type.Form),
                ["radius"] = LinkRouting.RadiusOf(type, null),
                ["stub"] = type.StubLength,
                ["sourceCut"] = sourceCut,
                ["targetCut"] = targetCut,
                ["grid"] = grid,
                ["flow"] = ScriptTables.FlowName(tree)
            },
            ["expected"] = LinkRouting.ToPath(route, type.Form, sourceCut, targetCut, LinkRouting.RadiusOf(type, null)),
            ["labels"] = labels
        };
    }

    private static JsonObject End(DiagramLinkEnd end) => new() { ["element"] = end.ElementId, ["port"] = end.PortId };

    internal static async Task<(int? ExitCode, string Log)> RunNodeAsync(string file)
    {
        var startInfo = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = TestPaths.Root
        };
        startInfo.ArgumentList.Add(Path.Combine("MusselDiagram.Tests", "js", "parity.mjs"));
        startInfo.ArgumentList.Add(file);
        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Win32Exception)
        {
            return (null, string.Empty);
        }

        if (process is null)
        {
            return (null, string.Empty);
        }

        using (process)
        {
            var token = Xunit.TestContext.Current.CancellationToken;
            var output = process.StandardOutput.ReadToEndAsync(token);
            var errors = process.StandardError.ReadToEndAsync(token);
            await process.WaitForExitAsync(token).ConfigureAwait(true);
            return (process.ExitCode, await output.ConfigureAwait(true) + await errors.ConfigureAwait(true));
        }
    }
}
