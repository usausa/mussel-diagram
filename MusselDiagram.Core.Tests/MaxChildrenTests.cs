namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed class MaxChildrenTests
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "person", Attachable = true }],
        GroupTypes =
        [
            new DiagramGroupType { Name = "room" },
            new DiagramGroupType { Name = "seat", MaxChildren = 1 },
            new DiagramGroupType { Name = "table", MaxChildren = 3 }
        ]
    };

    [Fact]
    public void ElementsOverTheLimitOfAGroupBreakANestingRule()
    {
        var diagram = CreateDiagram();
        diagram.Add(Person("c", "seat"));
        diagram.Add(Person("d", "seat"));
        diagram.Add(Person("e", "room"));

        var issues = diagram.Validate();

        Assert.Equal([DiagramIssueKind.NestingRule, DiagramIssueKind.NestingRule], issues.Select(static x => x.Kind));
        Assert.Equal(["c", "d"], issues.Select(static x => x.ElementIds[0]));
    }

    [Fact]
    public void OnlyTheDirectElementsOfAGroupCount()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "inner", Type = "room", Bounds = new DiagramRect(620, 40, 200, 200), ParentId = "empty" });
        diagram.Add(Person("c", "inner"));
        diagram.Add(Person("d", "inner"));

        Assert.Empty(diagram.Validate());
    }

    [Fact]
    public void ElementsOnTheFrameCount()
    {
        var diagram = CreateDiagram();
        diagram.Add(Person("gate", "seat") with { Attachment = new DiagramAttachment(DiagramSide.Left, 0.5) });

        Assert.Equal(["gate"], Assert.Single(diagram.Validate()).ElementIds);
    }

    [Fact]
    public void PastesIntoAFullGroupAreRejected()
    {
        var diagram = CreateDiagram();
        var one = Clipboard.Copy(diagram.Snapshot, diagram.Index, ["a"])!;
        var two = Clipboard.Copy(diagram.Snapshot, diagram.Index, ["a", "b"])!;

        Assert.Equal(DiagramReasonKind.Nesting, Paste(one, new PasteParent(false, null, null)));
        Assert.Equal(DiagramReasonKind.Nesting, Paste(one, new PasteParent(true, "seat", null)));
        Assert.Equal(DiagramReasonKind.Nesting, Paste(one, new PasteParent(true, null, new DiagramPoint(200, 100))));
        Assert.Equal(DiagramReasonKind.Nesting, Paste(two, new PasteParent(true, "empty", null)));
        Assert.Null(Paste(one, new PasteParent(true, "empty", null)));
        Assert.Null(Paste(two, new PasteParent(true, "table", null)));
        Assert.Null(Paste(two, new PasteParent(true, null, null)));

        DiagramReasonKind? Paste(ClipboardContent content, PasteParent parent) =>
            Clipboard.Paste(diagram.Snapshot, diagram.Index, content, default, null, parent).Reason?.Kind;
    }

    [Fact]
    public void ACopiedGroupBringsItsElements()
    {
        var diagram = CreateDiagram();
        var content = Clipboard.Copy(diagram.Snapshot, diagram.Index, ["seat"])!;

        Assert.Null(Clipboard.Paste(diagram.Snapshot, diagram.Index, content, new DiagramPoint(0, 600)).Reason);
    }

    [Fact]
    public void GroupingTakesOnlyAsManyElementsAsTheGroupHolds()
    {
        var diagram = CreateDiagram();
        diagram.Add(Person("c", null));
        diagram.Add(Person("d", null));

        Assert.Equal(DiagramReasonKind.Nesting, Grouping.Group(diagram.Snapshot, diagram.Index, ["c", "d"], "seat").Reason?.Kind);
        Assert.Null(Grouping.Group(diagram.Snapshot, diagram.Index, ["c"], "seat").Reason);
        Assert.Null(Grouping.Group(diagram.Snapshot, diagram.Index, ["c", "d"], "table").Reason);
    }

    [Fact]
    public void GroupingInAFullGroupIsAllowed()
    {
        var diagram = CreateDiagram();

        Assert.Null(Grouping.Group(diagram.Snapshot, diagram.Index, ["a"], "room").Reason);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void UngroupingInsideAGroupKeepsItsLimit(int count, bool allowed)
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "inner", Type = "room", Bounds = new DiagramRect(20, 340, 200, 200), ParentId = "table" });
        for (var i = 0; i < count; i++)
        {
            diagram.Add(Person($"n{i}", "inner"));
        }

        Assert.Equal(allowed ? null : DiagramReasonKind.Nesting, Grouping.Ungroup(diagram.Snapshot, diagram.Index, ["inner"]).Reason?.Kind);
    }

    [Fact]
    public void UngroupingSeveralGroupsCountsTheirElementsTogether()
    {
        var diagram = CreateDiagram();
        foreach (var id in new[] { "first", "second" })
        {
            diagram.Add(new DiagramGroup { Id = id, Type = "room", Bounds = new DiagramRect(20, 340, 200, 200), ParentId = "table" });
            diagram.Add(Person($"{id}0", id));
            diagram.Add(Person($"{id}1", id));
        }

        Assert.Null(Grouping.Ungroup(diagram.Snapshot, diagram.Index, ["first"]).Reason);
        Assert.Equal(DiagramReasonKind.Nesting, Grouping.Ungroup(diagram.Snapshot, diagram.Index, ["first", "second"]).Reason?.Kind);
    }

    [Fact]
    public void UngroupingAGroupElsewhereMakesNoRoom()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "inner", Type = "room", Bounds = new DiagramRect(20, 340, 200, 200), ParentId = "table" });
        for (var i = 0; i < 4; i++)
        {
            diagram.Add(Person($"n{i}", "inner"));
        }

        Assert.Equal(DiagramReasonKind.Nesting, Grouping.Ungroup(diagram.Snapshot, diagram.Index, ["inner", "room"]).Reason?.Kind);
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramGroup { Id = "room", Type = "room", Bounds = new DiagramRect(0, 0, 500, 300) });
        diagram.Add(new DiagramGroup { Id = "seat", Type = "seat", Bounds = new DiagramRect(100, 40, 200, 200), ParentId = "room" });
        diagram.Add(new DiagramGroup { Id = "empty", Type = "seat", Bounds = new DiagramRect(600, 0, 300, 300) });
        diagram.Add(new DiagramGroup { Id = "table", Type = "table", Bounds = new DiagramRect(0, 320, 500, 300) });
        diagram.Add(Person("a", "seat"));
        diagram.Add(Person("b", null));
        return diagram;
    }

    private static DiagramNode Person(string id, string? parentId) =>
        new() { Id = id, Type = "person", Bounds = new DiagramRect(120, 60, 80, 40), ParentId = parentId };
}
