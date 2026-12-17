namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class RandomChangeTests
{
    private static readonly DiagramWriteOptions Skip = new() { History = DiagramHistoryMode.Skip };

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void EveryChangeLeavesWhatADiagramMadeAnewWouldShow(int first)
    {
        for (var seed = first; seed < first + 15; seed++)
        {
            var changes = new RandomChanges(seed);
            var diagram = changes.Diagram;
            diagram.Changed += (_, e) => Check(e.After, diagram.Index);
            for (var i = 0; i < 60; i++)
            {
                changes.Apply(1, i % 5 == 0 ? Skip : null);
                if (i % 4 == 0)
                {
                    diagram.Undo();
                }

                if (i % 7 == 0)
                {
                    diagram.Redo();
                }
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void AnUndoAfterAnUnrelatedSkippedChangePutsEveryBoxBack(int first)
    {
        for (var seed = first; seed < first + 15; seed++)
        {
            var changes = new RandomChanges(seed, false);
            var diagram = changes.Diagram;
            var item = new DiagramSharedItem { Id = "item", Type = "status" };
            diagram.Add(item);
            var boxes = Boxes(diagram);
            for (var i = 0; i < 60; i++)
            {
                changes.Apply(1, null);
                var after = Boxes(diagram);
                if (after.SequenceEqual(boxes, StringComparer.Ordinal))
                {
                    continue;
                }

                diagram.Replace(item with { Label = $"{i}" }, Skip);
                diagram.Undo();
                Assert.Equal(boxes, Boxes(diagram));
                diagram.Redo();
                Assert.Equal(after, Boxes(diagram));
                boxes = after;
            }
        }
    }

    private static string[] Boxes(Diagram diagram) =>
        [.. diagram.Snapshot.Groups.Concat<DiagramBox>(diagram.Snapshot.Nodes).Select(static x => $"{x.Id} {x.ParentId} {x.Collapsed} {x.Bounds}").Order(StringComparer.Ordinal)];

    private static void Check(DiagramSnapshot snapshot, SchemaIndex index)
    {
        var anew = new DiagramSnapshot(0, snapshot.Elements, snapshot.Nodes, snapshot.Groups, snapshot.Links, snapshot.SharedItems);
        Assert.Equal(Tables(anew, index), Tables(snapshot, index));

        var trees = snapshot.TreesOf(index);
        foreach (var group in snapshot.Groups)
        {
            if (group.Kind == DiagramGroupKind.Overlay)
            {
                var members = group.MemberIds.Select(x => Shown(trees.HolderOf(x) ?? x)).ToArray();
                var (left, top) = (members.Min(static x => x.X) - 20, members.Min(static x => x.Y) - 40);
                Assert.Equal(new DiagramRect(left, top, members.Max(static x => x.Right) + 20 - left, members.Max(static x => x.Bottom) + 20 - top), group.Bounds);
                continue;
            }

            foreach (var child in snapshot.GetChildren(group.Id).Where(static x => x is not DiagramNode { Attachment: not null }))
            {
                var bounds = Shown(child.Id);
                Assert.True((bounds.X >= group.Bounds.X) && (bounds.Y >= group.Bounds.Y) && (bounds.Right <= group.Bounds.Right) && (bounds.Bottom <= group.Bounds.Bottom), $"{child.Id} is outside {group.Id}.");
            }
        }

        foreach (var link in snapshot.Links)
        {
            var (source, target) = trees.ShownEnds(link);
            var tree = (trees.HoldersOf(link) == (null, null)) && String.Equals(trees.ParentLinkOf(link.Target.ElementId), link.Id, StringComparison.Ordinal) ? TreeEdits.ArrangementOf(snapshot, index, trees, link.Target.ElementId) : null;
            var (start, end) = LinkEnds.Anchors(EndOf(source), EndOf(target), LinkRouting.FormOf(index.FindLinkType(link.Type), link.Look), index.Schema.GridSize, tree);
            Assert.Equal((start.Position, end.Position), (link.Route[0], link.Route[^1]));
        }

        DiagramRect Shown(string id) => index.ShownBounds((DiagramBox)snapshot.Find(id)!);

        LinkEndBox EndOf(DiagramLinkEnd end) => index.EndOf((DiagramBox)snapshot.Find(end.ElementId)!, end.PortId);
    }

    private static string[] Tables(DiagramSnapshot snapshot, SchemaIndex index)
    {
        var trees = snapshot.TreesOf(index);
        var obstacles = new List<DiagramRect>();
        snapshot.ObstaclesFor(index).All(string.Empty, string.Empty, obstacles);
        return
        [
            $"collapsed {trees.HasCollapsed}",
            .. snapshot.Elements.Keys.Order(StringComparer.Ordinal).Select(x => $"{x} {trees.ParentLinkOf(x)} {String.Join(',', trees.ChildrenOf(x))} {trees.IsHidden(x)} {trees.HolderOf(x)} {trees.HiddenCount(x)}"),
            .. obstacles.Select(static x => x.ToString()).Order(StringComparer.Ordinal)
        ];
    }
}
