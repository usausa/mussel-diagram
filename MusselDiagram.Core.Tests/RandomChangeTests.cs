namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

public sealed class RandomChangeTests
{
    private static readonly DiagramWriteOptions Skip = new() { History = DiagramHistoryMode.Skip };

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    [InlineData(12580)]
    [InlineData(16270)]
    public void EveryChangeLeavesWhatADiagramMadeAnewWouldShow(int first)
    {
        for (var seed = first; seed < first + 15; seed++)
        {
            var changes = new RandomChanges(seed, ends: seed % 3 == 0, kept: seed % 2 == 0);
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
    [InlineData(210)]
    [InlineData(1050)]
    [InlineData(1585)]
    [InlineData(2400)]
    [InlineData(8700)]
    public void TouchingEveryBoxMovesNothing(int first)
    {
        for (var seed = first; seed < first + 15; seed++)
        {
            var changes = new RandomChanges(seed, ends: seed % 3 == 0);
            var diagram = changes.Diagram;
            for (var i = 0; i < 40; i++)
            {
                changes.Apply(1, null);
                var boxes = Boxes(diagram);
                string[] ids = [.. diagram.Snapshot.Nodes.Concat<DiagramBox>(diagram.Snapshot.Groups).Select(static x => x.Id)];
                new Diagram(diagram.Schema, diagram.Snapshot).Write(null, DiagramChangeOrigin.Api, editor =>
                {
                    editor.Move(ids, new DiagramPoint(1, 0));
                    editor.Move(ids, new DiagramPoint(-1, 0));
                    editor.Complete();
                    Assert.Equal(boxes, Boxes(editor.Build(0)));
                });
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

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void HandmadeRoutesStayWholeAndAreTheSameAfterLoading(int first)
    {
        var count = 0;
        for (var seed = first; seed < first + 25; seed++)
        {
            var changes = new RandomChanges(seed, seed % 2 == 0, true, seed % 3 == 0);
            var diagram = changes.Diagram;
            diagram.Changed += (_, e) => Check(e.After, diagram.Index);
            for (var i = 0; i < 80; i++)
            {
                changes.Apply(1, i % 5 == 0 ? Skip : null);
                if (i % 9 == 0)
                {
                    diagram.Undo();
                }

                if (i % 13 == 0)
                {
                    diagram.Redo();
                }

                var json = diagram.ToJson();
                var loaded = new Diagram(diagram.Schema);
                Assert.Empty(loaded.LoadJson(json));
                foreach (var link in diagram.Snapshot.Links.Where(x => x.IsManual && (BoundsOf(diagram, x.Source) == BoundsOf(loaded, x.Source)) && (BoundsOf(diagram, x.Target) == BoundsOf(loaded, x.Target))))
                {
                    count++;
                    var other = (DiagramLink)loaded.Find(link.Id)!;
                    Assert.True(SnapshotContent.SameRoute(link, other), $"Seed {seed}, change {i}, link {link.Id}: {String.Join(' ', link.Route)} | {String.Join(' ', other.Route)}");
                }
            }
        }

        Assert.True(count > 100, $"{count}");

        static DiagramRect BoundsOf(Diagram diagram, DiagramLinkEnd end) => ((DiagramBox)diagram.Find(end.ElementId)!).Bounds;
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(100, true)]
    [InlineData(200, false)]
    [InlineData(300, true)]
    public void AMergeInAnyOrderGivesTheSameDiagram(int first, bool hand)
    {
        var count = 0;
        for (var seed = first; seed < first + 40; seed++)
        {
            var changes = new RandomChanges(seed, seed % 2 == 0, hand);
            changes.Apply(40, null);
            var start = changes.Diagram.Snapshot;
            changes.Apply(25, null);
            var random = new RandomNumbers(seed);
            DiagramElement[] list = [.. changes.Diagram.Snapshot.Elements.Values.OrderBy(static x => x.Id, StringComparer.Ordinal).Select(Moved)];
            var expected = Merge(list);
            Check(expected.Snapshot, expected.Index);
            count += expected.Snapshot.Version > start.Version ? 1 : 0;
            for (var i = 0; i < 6; i++)
            {
                var kinds = random.Shuffle([0, 1, 2, 3]);
                DiagramElement[] order = [.. list.Where(IsNew), .. random.Shuffle(list.Where(x => !IsNew(x)))];
                order = [.. order.OrderBy(x => x switch { DiagramNode => kinds[0], DiagramGroup => kinds[1], DiagramLink => kinds[2], _ => kinds[3] })];
                var actual = Merge(order);
                foreach (var element in expected.Snapshot.Elements.Values)
                {
                    Assert.True(SnapshotContent.Same(element, actual.Find(element.Id)!), $"Seed {seed}, order {i}: {element} | {actual.Find(element.Id)}");
                }

                Assert.True(SnapshotContent.Same(expected.Snapshot, actual.Snapshot), $"Seed {seed}, order {i}");
            }

            Diagram Merge(IEnumerable<DiagramElement> elements)
            {
                var diagram = new Diagram(changes.Diagram.Schema, start);
                diagram.Merge(elements);
                return diagram;
            }

            bool IsNew(DiagramElement element) => !start.Contains(element.Id);

            DiagramElement Moved(DiagramElement element) =>
                (element is DiagramBox box) && (random.Next(3) == 0) ? box with { Bounds = box.Bounds.Offset(new DiagramPoint(random.Next(400) - 200, random.Next(400) - 200)) } : element;
        }

        Assert.True(count > 30, $"{count}");
    }

    private static string[] Boxes(Diagram diagram) => Boxes(diagram.Snapshot);

    private static string[] Boxes(DiagramSnapshot snapshot) =>
        [.. snapshot.Groups.Concat<DiagramBox>(snapshot.Nodes).Select(static x => $"{x.Id} {x.ParentId} {x.Collapsed} {x.Bounds}").Order(StringComparer.Ordinal)];

    private static void Check(DiagramSnapshot snapshot, SchemaIndex index)
    {
        var anew = new DiagramSnapshot(0, snapshot.Elements, snapshot.Nodes, snapshot.Groups, snapshot.Links, snapshot.SharedItems);
        Assert.Equal(Tables(anew, index), Tables(snapshot, index));

        var trees = snapshot.TreesOf(index);
        var lanes = snapshot.LanesOf(index);
        Assert.Empty(lanes.ChangedFrom(anew.LanesOf(index)));
        foreach (var group in snapshot.Groups)
        {
            if (group.Kind == DiagramGroupKind.Overlay)
            {
                var members = group.MemberIds.Select(x => Shown(trees.HolderOf(x) ?? x)).ToArray();
                var (left, top) = (members.Min(static x => x.X) - 20, members.Min(static x => x.Y) - 40);
                var bounds = new DiagramRect(left, top, members.Max(static x => x.Right) + 20 - left, members.Max(static x => x.Bottom) + 20 - top);
                Assert.Equal((Rounded(new DiagramPoint(left, top)), Rounded(new DiagramPoint(bounds.Right, bounds.Bottom))), (Rounded(new DiagramPoint(group.Bounds.X, group.Bounds.Y)), Rounded(new DiagramPoint(group.Bounds.Right, group.Bounds.Bottom))));
                continue;
            }

            foreach (var child in snapshot.GetChildren(group.Id).Where(static x => x is not DiagramNode { Attachment: not null }))
            {
                var bounds = Shown(child.Id);
                Assert.True((bounds.X >= group.Bounds.X) && (bounds.Y >= group.Bounds.Y) && (bounds.Right <= group.Bounds.Right) && (bounds.Bottom <= group.Bounds.Bottom), $"{child.Id} is outside {group.Id}.");
            }
        }

        Assert.Equal(snapshot.Links.Count(static x => x.IsManual), snapshot.ManualLinks);
        Assert.True(trees.HasCollapsed || snapshot.Links.All(static x => x.OpenRoute is null));
        foreach (var link in snapshot.Links)
        {
            var (source, target) = trees.ShownEnds(link);
            if (link.IsManual)
            {
                Assert.Null(lanes.Find(link.Id));
                CheckManual(link);
                Assert.True((source != link.Source) || (target != link.Target) || IsFolded(source) || IsFolded(target) || link.OwnRoute.SequenceEqual(link.Route), $"{link.Id}");
                continue;
            }

            if (trees.IsInClosedBranch(link.Id))
            {
                continue;
            }

            var tree = (trees.ShownEnds(link) == (link.Source, link.Target)) && String.Equals(trees.ParentLinkOf(link.Target.ElementId), link.Id, StringComparison.Ordinal) ? TreeEdits.ArrangementOf(snapshot, index, trees, link.Target.ElementId) : null;
            var type = index.FindLinkType(link.Type);
            var course = new LinkCourse(lanes.Find(link.Id), EndOf(source), EndOf(target), type, LinkRouting.FormOf(type, link.Look), index.Schema.GridSize, tree);
            Assert.Equal((Rounded(course.Start.Position), Rounded(course.End.Position)), (Rounded(link.Route[0]), Rounded(link.Route[^1])));
            if (course.IsLoop || (course.Form != DiagramLineForm.Orthogonal))
            {
                Assert.Equal(course.Simple().Select(Rounded), link.Route.Select(Rounded));
            }
        }

        void CheckManual(DiagramLink link)
        {
            var form = LinkRouting.FormOf(index.FindLinkType(link.Type), link.Look);
            Assert.NotEqual(DiagramLineForm.Curved, form);
            var (start, end) = trees.GroupEndsOf(link);
            var (route, source, target) = (link.OwnRoute, OpenEndOf(start is null ? link.Source : new DiagramLinkEnd(start)), OpenEndOf(end is null ? link.Target : new DiagramLinkEnd(end)));
            Assert.True(route.Length >= 2);
            CheckEnd(source, target, form, route, route[0]);
            CheckEnd(target, source, form, route, route[^1]);
            if (form == DiagramLineForm.Orthogonal)
            {
                var lines = Enumerable.Range(1, route.Length - 1).Where(x => route[x - 1] != route[x]).Select(x => (IsEven: x % 2 == 0, IsLevel: route[x - 1].Y.Equals(route[x].Y), IsUpright: route[x - 1].X.Equals(route[x].X))).ToArray();
                Assert.All(lines, static x => Assert.NotEqual(x.IsLevel, x.IsUpright));
                Assert.True(lines.Select(static x => x.IsLevel == x.IsEven).Distinct().Count() <= 1);
            }
        }

        static void CheckEnd(LinkEndBox box, LinkEndBox other, DiagramLineForm form, ImmutableArray<DiagramPoint> route, DiagramPoint point)
        {
            var bounds = box.Bounds;
            if (box.Port is null)
            {
                Assert.Equal(0, Math.Min(Math.Min(Math.Abs(point.X - bounds.X), Math.Abs(point.Y - bounds.Y)), Math.Min(Math.Abs(bounds.Right - point.X), Math.Abs(bounds.Bottom - point.Y))), 6);
            }
            else
            {
                Assert.Equal(box.Reference, point);
            }

            if (((form == DiagramLineForm.Orthogonal) || (box.Port is null)) && !LinkEnds.Union(bounds, other.Bounds).Equals(bounds))
            {
                var inside = new DiagramRect(bounds.X + 0.001, bounds.Y + 0.001, bounds.Width - 0.002, bounds.Height - 0.002);
                Assert.False(Enumerable.Range(1, route.Length - 1).Any(x => LinkEnds.RunsThrough(inside, route[x - 1], route[x])), $"{form} {bounds} {other.Bounds} {String.Join(' ', route)}");
            }
        }

        bool IsFolded(DiagramLinkEnd end) => index.IsFolded((DiagramBox)snapshot.Find(end.ElementId)!);

        LinkEndBox OpenEndOf(DiagramLinkEnd end) => index.EndOf((DiagramBox)snapshot.Find(end.ElementId)! with { Collapsed = false }, end.PortId);

        DiagramRect Shown(string id) => index.ShownBounds((DiagramBox)snapshot.Find(id)!);

        static DiagramPoint Rounded(DiagramPoint point) => new(Math.Round(point.X, 6), Math.Round(point.Y, 6));

        LinkEndBox EndOf(DiagramLinkEnd end) => index.EndOf((DiagramBox)snapshot.Find(end.ElementId)!, end.PortId);
    }

    private static string[] Tables(DiagramSnapshot snapshot, SchemaIndex index)
    {
        var trees = snapshot.TreesOf(index);
        var lanes = snapshot.LanesOf(index);
        var obstacles = new List<DiagramRect>();
        foreach (var fold in snapshot.Groups.Select(static string? (x) => x.Id).Prepend(null))
        {
            snapshot.ObstaclesFor(index).In(fold).All(string.Empty, string.Empty, obstacles);
        }

        return
        [
            $"collapsed {trees.HasCollapsed}",
            .. snapshot.Elements.Keys.Order(StringComparer.Ordinal).Select(x => $"{x} {trees.ParentLinkOf(x)} {String.Join(',', trees.ChildrenOf(x))} {trees.IsHidden(x)} {trees.HolderOf(x)} {trees.FoldOf(x)} {trees.HiddenCount(x)}"),
            .. snapshot.Links.Select(x => $"{x.Id} {trees.GroupEndsOf(x)}"),
            .. snapshot.Links.Select(x => $"{x.Id} {lanes.Find(x.Id)} {String.Join(',', lanes.SetOf(x.Id))}"),
            .. obstacles.Select(static x => x.ToString()).Order(StringComparer.Ordinal)
        ];
    }
}
