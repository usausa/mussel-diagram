namespace MusselDiagram;

using System.Text.Json;
using System.Text.Json.Serialization;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class DeepTreeTests
{
    private const int Depth = 50_000;

    private const int Leaves = 10_000;

    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    [Fact(Timeout = 30_000)]
    public Task DeepChainsLoadMoveAndDeleteQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(Leaves));

                diagram.Move(["g0"], new DiagramPoint(10, 0));
                diagram.SetParent(Enumerable.Range(0, Leaves).Select(static i => $"n{i}"), $"g{Depth - 1}");
                diagram.Delete(["g0"]);

                Assert.Empty(diagram.Snapshot.Groups);
                Assert.Empty(diagram.Snapshot.Nodes);
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task CommandsOnADeepChainRunQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(0));
                var snapshot = diagram.Snapshot;
                var all = Enumerable.Range(0, Depth).Select(static i => $"g{Depth - 1 - i}").ToList();

                var deletable = Deletion.Deletable(snapshot, diagram.Index, all, true);
                var arrangeable = Arrangement.Arrangeable(snapshot, diagram.Index, all);
                var (pasted, reason) = Clipboard.Paste(snapshot, diagram.Index, Clipboard.Copy(snapshot, diagram.Index, all)!, new DiagramPoint(20, 20));

                Assert.Equal(Depth, deletable.Count);
                Assert.Equal(1, arrangeable);
                Assert.Null(reason);
                Assert.Equal(Depth, pasted!.Elements.Length);
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task PastingAtAPointInsideADeepChainRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(1));
                var snapshot = diagram.Snapshot;
                var inner = ((DiagramBox)snapshot.Find($"g{Depth - 1}")!).Bounds;
                var point = new DiagramPoint(inner.X + (inner.Width / 2), inner.Y + (inner.Height / 2));

                var (pasted, reason) = Clipboard.Paste(snapshot, diagram.Index, Clipboard.Copy(snapshot, diagram.Index, ["n0"])!, new DiagramPoint(20, 20), parent: PasteParent.Under(point));

                Assert.Null(reason);
                Assert.Equal($"g{Depth - 1}", ((DiagramBox)Assert.Single(pasted!.Elements)).ParentId);
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task ReplacingEveryGroupOfADeepChainRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(0));
                var groups = diagram.Snapshot.Groups.ToList();

                diagram.Write(null, DiagramChangeOrigin.User, editor =>
                {
                    foreach (var group in groups)
                    {
                        editor.Replace(group with { Locked = true });
                    }
                });

                Assert.All(diagram.Snapshot.Groups, static x => Assert.True(x.Locked));
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task ASkippedWriteAfterARecordedOneOnADeepChainRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(0));
                var before = ((DiagramBox)diagram.Snapshot.Find("g1")!).Bounds.X;

                diagram.Move(["g1"], new DiagramPoint(10, 0));
                diagram.Move(["g0"], new DiagramPoint(10, 0), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

                Assert.Equal(before + 20, ((DiagramBox)diagram.Snapshot.Find("g1")!).Bounds.X);
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task UngroupingADeepChainRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(0));

                var result = Grouping.Ungroup(diagram.Snapshot, diagram.Index, diagram.Snapshot.Groups.Select(static x => x.Id));
                Assert.Null(result.Reason);
                diagram.Write(null, DiagramChangeOrigin.User, result.Edit!);

                Assert.Empty(diagram.Snapshot.Groups);
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task UngroupingEveryOtherGroupOfADeepChainRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(0));
                var odd = Enumerable.Range(0, Depth / 2).Select(static i => $"g{(i * 2) + 1}").ToList();

                var result = Grouping.Ungroup(diagram.Snapshot, diagram.Index, odd);
                Assert.Null(result.Reason);
                diagram.Write(null, DiagramChangeOrigin.User, result.Edit!);

                Assert.Equal(Depth / 2, diagram.Snapshot.Groups.Length);
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task MovingManyNodesIntoADeepGroupWithoutHistoryRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(Leaves));
                diagram.Move(["g0"], new DiagramPoint(10, 0));

                diagram.SetParent(Enumerable.Range(0, Leaves).Select(static i => $"n{i}"), $"g{Depth - 1}", new DiagramWriteOptions { History = DiagramHistoryMode.Skip });

                Assert.All(diagram.Snapshot.Nodes, static x => Assert.Equal($"g{Depth - 1}", x.ParentId));
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task MovingManyGroupsIntoADeepGroupWithoutHistoryRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(0, Leaves));
                diagram.Move(["g0"], new DiagramPoint(10, 0));

                diagram.SetParent(Enumerable.Range(0, Leaves).Select(static i => $"t{i}"), $"g{Depth - 1}", new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
                Assert.All(diagram.Snapshot.Groups.Where(static x => x.Id.StartsWith('t', StringComparison.Ordinal)), static x => Assert.Equal($"g{Depth - 1}", x.ParentId));
                diagram.Undo();

                Assert.All(diagram.Snapshot.Groups.Where(static x => x.Id.StartsWith('t', StringComparison.Ordinal)), static x => Assert.Equal($"g{Depth - 1}", x.ParentId));
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task ASkippedDeleteOfTheGroupThatHeldGroupsMovedBelowTheirOwnChainRunsQuickly()
    {
        return Task.Run(
            static () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(0, Leaves));
                var tops = Enumerable.Range(0, Leaves).Select(static i => $"t{i}").ToList();
                diagram.SetParent(tops, "g0", new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
                diagram.Write(null, DiagramChangeOrigin.User, editor =>
                {
                    editor.SetParent(["g2"], null);
                    editor.SetParent(["g1", .. tops], $"g{Depth - 1}");
                });

                diagram.Delete(["g0"], new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
                diagram.Undo();

                Assert.Equal("g1", diagram.Snapshot.GetParent("g2")!.Id);
                Assert.All(tops, x => Assert.Equal($"g{Depth - 1}", diagram.Snapshot.GetParent(x)!.Id));
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task ArrangingADeepChainOfGroupsRunsQuickly()
    {
        return Task.Run(
            static async () =>
            {
                var diagram = new Diagram(Schema);
                diagram.LoadJson(Chain(0));

                var result = await diagram.ArrangeAsync(cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

                Assert.Equal(DiagramArrangeOutcome.Arranged, result.Outcome);
                var outer = ((DiagramBox)diagram.Snapshot.Find("g0")!).Bounds;
                var inner = ((DiagramBox)diagram.Snapshot.Find($"g{Depth - 1}")!).Bounds;
                Assert.True((inner.X > outer.X) && (inner.Right < outer.Right) && (inner.Y > outer.Y) && (inner.Bottom < outer.Bottom));
            },
            TestContext.Current.CancellationToken);
    }

    [Fact(Timeout = 30_000)]
    public Task ArrangingADeepChainOfTreeLinksRunsQuickly()
    {
        return Task.Run(
            static async () =>
            {
                var request = new DiagramLayoutRequest
                {
                    Nodes = [.. Enumerable.Range(0, Depth).Select(static i => new DiagramLayoutNode { Id = $"n{i}", Bounds = new DiagramRect(0, 0, 100, 50) })],
                    Links = [.. Enumerable.Range(1, Depth - 1).Select(static i => new DiagramLayoutLink { Id = $"l{i}", Source = $"n{i - 1}", Target = $"n{i}" })]
                };

                var result = await new DiagramTreeLayout().ArrangeAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

                Assert.Null(result.Error);
                Assert.Equal(result.Positions["n0"].X, result.Positions[$"n{Depth - 1}"].X);
                Assert.Equal((Depth - 1) * 110d, result.Positions[$"n{Depth - 1}"].Y - result.Positions["n0"].Y);
            },
            TestContext.Current.CancellationToken);
    }

    private static string Chain(int leaves, int tops = 0) =>
        JsonSerializer.Serialize(
            new
            {
                format = "mussel-diagram",
                version = 1,
                groups = Enumerable.Range(0, Depth).Select(static i => new { id = $"g{i}", type = "vpc", kind = "tree", x = 0, y = 0, width = 400, height = 300, parent = i == 0 ? null : $"g{i - 1}" })
                    .Concat(Enumerable.Range(0, tops).Select(static i => new { id = $"t{i}", type = "vpc", kind = "tree", x = 0, y = 0, width = 400, height = 300, parent = (string?)null })),
                nodes = Enumerable.Range(0, leaves).Select(static i => new { id = $"n{i}", type = "server", x = 0, y = 0, width = 100, height = 50 })
            },
            Options);
}
