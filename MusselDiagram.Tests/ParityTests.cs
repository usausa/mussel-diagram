namespace MusselDiagram;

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
        GroupTypes = [new DiagramGroupType { Name = "zone", DisplayName = "Availability zone", Category = "network" }],
        Categories = [new DiagramCategory { Name = "compute", DisplayName = "Compute" }, new DiagramCategory { Name = "network", DisplayName = "Network" }],
        LinkTypes =
        [
            new DiagramLinkType { Name = "ortho", CornerRadius = 7.5 },
            new DiagramLinkType { Name = "line", Form = DiagramLineForm.Straight, TargetMarker = DiagramMarker.None },
            new DiagramLinkType { Name = "curve", Form = DiagramLineForm.Curved, SourceMarker = DiagramMarker.Circle, StubLength = 30, CornerRadius = 6 },
            new DiagramLinkType { Name = "flow", AllowCycles = false, AllowCrossParent = false, AllowSelf = true, AllowDuplicate = true },
            new DiagramLinkType { Name = "wide", SourceMarker = DiagramMarker.Arrow, CornerRadius = 1000 }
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
        var snapshot = diagram.Snapshot;
        var index = diagram.Index;
        var context = new RenderContext(index, "parity", true);

        var ends = snapshot.Nodes.SelectMany(box => index.PortsOf(box).Select(x => new DiagramLinkEnd(box.Id, x.Id)).Append(new DiagramLinkEnd(box.Id))).ToList();
        var routes = new JsonArray();
        foreach (var source in ends)
        {
            foreach (var target in ends)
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
        foreach (var source in ends)
        {
            foreach (var target in ends)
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
        var boxTypes = Schema.NodeTypes.Cast<DiagramBoxType>().Concat(Schema.GroupTypes).ToList();
        foreach (var query in new[] { "server", "SERVER", "ec2", "comp", "net zone", "web serv", "db", " ", "x", "οδοσ", "groß", "strasse", "k", "server\u0085", "\uFEFFserver" })
        {
            searches.Add(new JsonObject
            {
                ["query"] = query,
                ["names"] = new JsonArray([.. boxTypes.Select(static x => JsonValue.Create(x.Name))]),
                ["expected"] = new JsonArray([.. TypeSearch.Search(boxTypes, query, index, null).Select(static x => JsonValue.Create(x.Name))])
            });
        }

        var previews = new JsonArray();
        foreach (var (width, height) in new[] { (34.56, 34.56), (120d, 80d), (140d, 60d), (220d, 60d), (40d, 120d), (800d, 8d), (8d, 800d), (0d, 60d), (-5d, 5d) })
        {
            var box = Svg.PreviewBox(new DiagramSize(width, height));
            previews.Add(new JsonObject { ["width"] = width, ["height"] = height, ["expected"] = String.Join(',', new[] { box.X, box.Y, box.Width, box.Height }.Select(LinkRouting.Format)) });
        }

        var moves = Moves();
        var selects = Selects();
        var data = new JsonObject
        {
            ["table"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Build(snapshot.Version, snapshot, index)).GetRawText()),
            ["schema"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Schema(context, MusselDiagramOptions.Default)).GetRawText()),
            ["routes"] = routes,
            ["rules"] = rules,
            ["numbers"] = numbers,
            ["searches"] = searches,
            ["previews"] = previews,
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
            Assert.Contains(moves["cases"]!.AsArray(), x => x?["expected"]?.AsArray().Count == 6);
            var values = selects["cases"]!.AsArray().SelectMany(static x => x!["expected"]!.AsObject()).Select(static x => $"{x.Key}={x.Value!.GetValue<bool>()}").ToHashSet(StringComparer.Ordinal);
            Assert.Equal(SelectNames.Select(static x => $"{x}=True").Concat(SelectNames.Select(static x => $"{x}=False")).Order(StringComparer.Ordinal), values.Order(StringComparer.Ordinal));
            Assert.Contains(selects["readings"]!.AsArray(), x => x!["swapped"]!.GetValue<bool>());
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static JsonObject Moves()
    {
        var schema = new DiagramSchema
        {
            NodeTypes = [new DiagramNodeType { Name = "topic" }, new DiagramNodeType { Name = "gate", Size = new DiagramSize(40, 40), Attachable = true }],
            GroupTypes = [new DiagramGroupType { Name = "area" }, new DiagramGroupType { Name = "set", Kind = DiagramGroupKind.Overlay }],
            LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }, new DiagramLinkType { Name = "arrow" }]
        };
        var diagram = new Diagram(schema);
        diagram.Add(new DiagramGroup { Id = "area", Type = "area", Bounds = new DiagramRect(600, 0, 400, 300) });
        foreach (var (id, x, y) in new[] { ("a", 0d, 0d), ("b", 200d, 0d), ("c", 400d, 0d), ("d", 0d, 300d), ("e", 0d, 600d), ("f", 200d, 600d), ("g", 400d, 600d) })
        {
            diagram.Add(new DiagramNode { Id = id, Type = "topic", Bounds = new DiagramRect(x, y, 100, 50) });
        }

        diagram.Add(new DiagramNode { Id = "in", Type = "topic", Bounds = new DiagramRect(640, 40, 100, 50), ParentId = "area" });
        diagram.Add(new DiagramNode { Id = "gw", Type = "gate", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "area", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        diagram.Add(new DiagramGroup { Id = "set", Type = "set", Kind = DiagramGroupKind.Overlay, MemberIds = ["e", "f"] });
        foreach (var (id, type, source, target) in new[] { ("ab", "branch", "a", "b"), ("bc", "branch", "b", "c"), ("ca", "branch", "c", "a"), ("barea", "branch", "b", "area"), ("ad", "arrow", "a", "d"), ("egw", "branch", "e", "gw"), ("gwg", "branch", "gw", "g"), ("fg", "branch", "f", "g") })
        {
            diagram.Connect(new DiagramLink { Id = id, Type = type, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) });
        }

        var snapshot = diagram.Snapshot;
        var editor = new SnapshotEditor(snapshot, diagram.Index);
        string[][] rootSets = [["a"], ["c"], ["d"], ["area"], ["gw"], ["set"], ["e", "b"]];
        var cases = new JsonArray();
        foreach (var roots in rootSets)
        {
            cases.Add(new JsonObject
            {
                ["roots"] = new JsonArray([.. roots.Select(static x => JsonValue.Create(x))]),
                ["expected"] = new JsonArray([.. editor.Moving(roots).Order(StringComparer.Ordinal).Select(static x => JsonValue.Create(x))])
            });
        }

        return new JsonObject
        {
            ["table"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Build(snapshot.Version, snapshot, diagram.Index)).GetRawText()),
            ["cases"] = cases
        };
    }

    private static JsonObject Selects()
    {
        var schema = new DiagramSchema
        {
            NodeTypes = [new DiagramNodeType { Name = "topic" }, new DiagramNodeType { Name = "gate", Size = new DiagramSize(40, 40), Attachable = true }],
            GroupTypes = [new DiagramGroupType { Name = "area" }],
            LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }, new DiagramLinkType { Name = "arrow" }]
        };
        var diagram = new Diagram(schema);
        diagram.Add(new DiagramGroup { Id = "area", Type = "area", Bounds = new DiagramRect(600, 0, 400, 300) });
        diagram.Add(new DiagramGroup { Id = "inner", Type = "area", Bounds = new DiagramRect(820, 140, 160, 140), ParentId = "area" });
        foreach (var (id, x, y, parent) in new[] { ("a", 0d, 0d, null), ("b", 200d, 0d, null), ("c", 400d, 30d, null), ("d", 0d, 300d, null), ("e", 0d, 600d, null), ("lock", 200d, 600d, null), ("in1", 640d, 40d, "area"), ("in2", 800d, 40d, "area"), ("in3", 640d, 180d, "area"), ("deep", 850d, 180d, "inner"), ("out", 1100d, 100d, "area"), ("far", 1400d, 500d, null) })
        {
            diagram.Add(new DiagramNode { Id = id, Type = "topic", Bounds = new DiagramRect(x, y, 100, 50), ParentId = parent, Locked = id == "lock" });
        }

        diagram.Add(new DiagramNode { Id = "ghost", Type = "topic", Bounds = new DiagramRect(-1000, 300, 100, 50), Permissions = DiagramPermissions.None });
        diagram.Add(new DiagramNode { Id = "gw", Type = "gate", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "area", Attachment = new DiagramAttachment(DiagramSide.Top, 0.5) });
        foreach (var (id, type, source, target) in new[] { ("ab", "branch", "a", "b"), ("ac", "branch", "a", "c"), ("bin2", "branch", "b", "in2"), ("ad", "arrow", "a", "d"), ("de", "arrow", "d", "e"), ("cfar", "arrow", "c", "far"), ("dghost", "branch", "d", "ghost") })
        {
            diagram.Connect(new DiagramLink { Id = id, Type = type, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) });
        }

        var snapshot = diagram.Snapshot;
        var index = diagram.Index;
        var selections = snapshot.Groups.Concat<DiagramElement>(snapshot.Nodes).Concat(snapshot.Links).Select(static x => new[] { x.Id }).ToList();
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
            ["table"] = JsonNode.Parse(ScriptJson.ToElement(ScriptTables.Build(snapshot.Version, snapshot, index)).GetRawText()),
            ["cases"] = cases,
            ["readings"] = readings
        };
    }

    private static void AddSelect(JsonArray cases, DiagramSnapshot snapshot, SchemaIndex index, string[] selection, DiagramPoint center)
    {
        var (previous, next) = KeySelection.Siblings(snapshot, index, selection);
        cases.Add(new JsonObject
        {
            ["selection"] = new JsonArray([.. selection.Select(static x => JsonValue.Create(x))]),
            ["center"] = new JsonObject { ["x"] = center.X, ["y"] = center.Y },
            ["expected"] = new JsonObject
            {
                ["parent"] = KeySelection.CanSelectParent(snapshot, index, selection),
                ["child"] = KeySelection.CanSelectFirstChild(snapshot, index, selection),
                ["previous"] = previous,
                ["next"] = next,
                ["left"] = KeySelection.HasNeighbor(snapshot, index, selection, center, DiagramSide.Left),
                ["right"] = KeySelection.HasNeighbor(snapshot, index, selection, center, DiagramSide.Right),
                ["up"] = KeySelection.HasNeighbor(snapshot, index, selection, center, DiagramSide.Top),
                ["down"] = KeySelection.HasNeighbor(snapshot, index, selection, center, DiagramSide.Bottom)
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
        var (start, end) = LinkRouting.Anchors(from.Bounds, index.FindPort(from, source.PortId), to.Bounds, index.FindPort(to, target.PortId), tree);
        var (sourceCut, targetCut) = LinkRouting.Cuts(type);
        var route = LinkRouting.Simple(start, end, type, type.Form, grid);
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

    private static async Task<(int? ExitCode, string Log)> RunNodeAsync(string file)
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
