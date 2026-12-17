namespace MusselDiagram;

using System.Text.Json;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class AttachmentTests
{
    private static readonly DiagramSchema AttachSchema = Schema with
    {
        NodeTypes = [.. Schema.NodeTypes, new DiagramNodeType { Name = "gateway", Size = new DiagramSize(40, 40), Attachable = true }],
        GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "fit", Sizing = DiagramSizing.Content, Padding = new DiagramThickness(10, 30, 10, 10), Size = new DiagramSize(200, 100) }]
    };

    [Fact]
    public void AnAttachedNodeIsCenteredOnItsPointOfTheFrame()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));

        diagram.Add(Gateway("top", DiagramSide.Top, 0.25));
        diagram.Add(Gateway("right", DiagramSide.Right, 0.5));
        diagram.Add(Gateway("bottom", DiagramSide.Bottom, 1));
        diagram.Add(Gateway("left", DiagramSide.Left, 0));

        Assert.Equal(new DiagramRect(80, -20, 40, 40), Bounds(diagram, "top"));
        Assert.Equal(new DiagramRect(380, 80, 40, 40), Bounds(diagram, "right"));
        Assert.Equal(new DiagramRect(380, 180, 40, 40), Bounds(diagram, "bottom"));
        Assert.Equal(new DiagramRect(-20, -20, 40, 40), Bounds(diagram, "left"));
        Assert.Equal(new DiagramRect(0, 0, 400, 200), Bounds(diagram, "vpc"));
    }

    [Fact]
    public void AttachedNodesFollowTheFrame()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(Node("a", 40, 80, "vpc"));
        diagram.Add(Gateway("gw", DiagramSide.Right, 0.25));
        Assert.Equal(new DiagramRect(380, 30, 40, 40), Bounds(diagram, "gw"));
        DiagramChangedEventArgs? change = null;
        diagram.Changed += (_, e) => change = e;

        diagram.Resize("vpc", new DiagramRect(0, 0, 800, 400));
        Assert.Equal(new DiagramRect(780, 80, 40, 40), Bounds(diagram, "gw"));
        Assert.Equal(DiagramChangeParts.Position, change!.GetChanges("gw"));

        diagram.Move(["vpc"], new DiagramPoint(10, 20));
        Assert.Equal(new DiagramRect(790, 100, 40, 40), Bounds(diagram, "gw"));
        Assert.Equal(new DiagramAttachment(DiagramSide.Right, 0.25), AttachmentOf(diagram, "gw"));

        diagram.Move(["a"], new DiagramPoint(760, 0));
        Assert.Equal(new DiagramRect(10, 20, 920, 400), Bounds(diagram, "vpc"));
        Assert.Equal(new DiagramRect(910, 100, 40, 40), Bounds(diagram, "gw"));

        diagram.Undo();
        diagram.Undo();
        diagram.Undo();
        Assert.Equal(new DiagramRect(380, 30, 40, 40), Bounds(diagram, "gw"));
    }

    [Fact]
    public void AttachedNodesAreLeftOutOfTheSizeOfTheGroup()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(new DiagramGroup { Id = "fit", Type = "fit", Bounds = new DiagramRect(0, 0, 50, 50) });
        diagram.Add(Gateway("gw", DiagramSide.Bottom, 0.5, "fit"));
        Assert.Equal(new DiagramRect(0, 0, 200, 100), Bounds(diagram, "fit"));
        Assert.Equal(new DiagramRect(80, 80, 40, 40), Bounds(diagram, "gw"));

        diagram.Add(Node("a", 100, 100, "fit"));
        Assert.Equal(new DiagramRect(90, 70, 120, 90), Bounds(diagram, "fit"));
        Assert.Equal(new DiagramRect(130, 140, 40, 40), Bounds(diagram, "gw"));

        diagram.Add(Group("vpc", 400, 0, 400, 200));
        diagram.Add(Gateway("edge", DiagramSide.Top, 0.5));
        Assert.Equal(new DiagramRect(400, 0, 400, 200), Bounds(diagram, "vpc"));
    }

    [Fact]
    public void MovingAnAttachedNodeTakesTheNearestPointOfTheFrame()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(Gateway("gw", DiagramSide.Top, 0.25));

        diagram.Move(["gw"], new DiagramPoint(100, 30));
        Assert.Equal(new DiagramAttachment(DiagramSide.Top, 0.5), AttachmentOf(diagram, "gw"));
        Assert.Equal(new DiagramRect(180, -20, 40, 40), Bounds(diagram, "gw"));

        diagram.Move(["gw"], new DiagramPoint(190, 60));
        Assert.Equal(new DiagramAttachment(DiagramSide.Right, 0.3), AttachmentOf(diagram, "gw"));
        Assert.Equal(new DiagramRect(380, 40, 40, 40), Bounds(diagram, "gw"));
    }

    [Fact]
    public void SetParentKeepsTheSideAndTheRatioOrDetaches()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("a", 0, 0, 400, 200));
        diagram.Add(Group("b", 500, 0, 200, 100));
        diagram.Add(Gateway("gw", DiagramSide.Bottom, 0.25, "a"));

        diagram.SetParent(["gw"], "b");
        Assert.Equal(new DiagramAttachment(DiagramSide.Bottom, 0.25), AttachmentOf(diagram, "gw"));
        Assert.Equal(new DiagramRect(530, 80, 40, 40), Bounds(diagram, "gw"));
        Assert.Equal(new DiagramRect(500, 0, 200, 100), Bounds(diagram, "b"));

        diagram.SetParent(["gw"], null);
        var node = (DiagramNode)diagram.Find("gw")!;
        Assert.Null(node.ParentId);
        Assert.Null(node.Attachment);
        Assert.Equal(new DiagramRect(530, 80, 40, 40), node.Bounds);
    }

    [Fact]
    public void GroupingAndUngroupingTakeNodesOffTheFrameWhereTheyAre()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 600, 400));
        diagram.Add(Group("inner", 100, 100, 200, 100, "vpc"));
        diagram.Add(Gateway("gw", DiagramSide.Top, 0.5, "inner"));
        diagram.Add(Node("a", 400, 200, "vpc"));
        diagram.Add(Gateway("edge", DiagramSide.Right, 0.5));

        diagram.Write(null, DiagramChangeOrigin.User, Grouping.Ungroup(diagram.Snapshot, diagram.Index, ["inner"]).Edit!);
        var grouped = Grouping.Group(diagram.Snapshot, diagram.Index, ["a", "edge"], "vpc");
        diagram.Write(null, DiagramChangeOrigin.User, grouped.Edit!);

        var gw = (DiagramNode)diagram.Find("gw")!;
        Assert.Equal(("vpc", null, new DiagramRect(180, 80, 40, 40)), (gw.ParentId, gw.Attachment, gw.Bounds));
        var edge = (DiagramNode)diagram.Find("edge")!;
        Assert.Equal((grouped.Selection[0], null, new DiagramRect(580, 180, 40, 40)), (edge.ParentId, edge.Attachment, edge.Bounds));
    }

    [Theory]
    [InlineData(DiagramSide.Top, -0.1)]
    [InlineData(DiagramSide.Left, 1.1)]
    [InlineData(DiagramSide.Bottom, Double.NaN)]
    [InlineData((DiagramSide)9, 0.5)]
    public void AnAttachmentOffTheFrameIsRefused(DiagramSide side, double ratio)
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(Gateway("gw", DiagramSide.Top, 0.5));
        var before = diagram.Snapshot;

        Assert.Throws<DiagramException>(() => diagram.Add(Gateway("other", side, ratio)));
        Assert.Throws<DiagramException>(() => diagram.Replace((DiagramNode)diagram.Find("gw")! with { Attachment = new DiagramAttachment(side, ratio) }));
        Assert.Same(before, diagram.Snapshot);
    }

    [Fact]
    public void TheValidatorReportsAttachmentsThatTheRulesRefuse()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(Gateway("gw", DiagramSide.Top, 0.5));
        diagram.Add(Node("plain", 0, 0, "vpc") with { Attachment = new DiagramAttachment(DiagramSide.Left, 0.5) });
        diagram.Add(Gateway("free", DiagramSide.Top, 0.5, null));
        diagram.Add(new DiagramNode { Id = "unknown", Type = "missing", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = "vpc", Attachment = new DiagramAttachment(DiagramSide.Bottom, 0.5) });

        var issues = diagram.Validate().Where(static x => x.Kind == DiagramIssueKind.NestingRule).Select(static x => x.ElementIds[0]).Order(StringComparer.Ordinal);

        Assert.Equal(["free", "plain"], issues);
        Assert.Null(DiagramRules.CheckAttachment(diagram.Snapshot, diagram.Index, "gateway", "vpc"));
        Assert.Equal(DiagramReasonKind.Nesting, DiagramRules.CheckAttachment(diagram.Snapshot, diagram.Index, "server", "vpc")!.Kind);
        Assert.Equal(DiagramReasonKind.Nesting, DiagramRules.CheckAttachment(diagram.Snapshot, diagram.Index, "gateway", "gw")!.Kind);
    }

    [Fact]
    public void JsonKeepsTheAttachment()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(Gateway("gw", DiagramSide.Left, 0.75));
        var json = diagram.ToJson();
        using (var document = JsonDocument.Parse(json))
        {
            var attachment = document.RootElement.GetProperty("nodes")[0].GetProperty("attachment");
            Assert.Equal(("left", 0.75), (attachment.GetProperty("side").GetString(), attachment.GetProperty("ratio").GetDouble()));
        }

        var loaded = new Diagram(AttachSchema);

        Assert.Empty(loaded.LoadJson(json));
        Assert.True(SnapshotContent.Same(diagram.Snapshot, loaded.Snapshot));
        Assert.Equal(new DiagramAttachment(DiagramSide.Left, 0.75), AttachmentOf(loaded, "gw"));
    }

    [Fact]
    public void LoadDropsAttachmentsItCannotPlace()
    {
        var diagram = new Diagram(AttachSchema);

        var issues = diagram.LoadJson(
            """
            {
              "format": "mussel-diagram",
              "version": 1,
              "groups": [
                { "id": "vpc", "type": "vpc", "kind": "tree", "x": 0, "y": 0, "width": 400, "height": 200 }
              ],
              "nodes": [
                { "id": "side", "type": "gateway", "x": 100, "y": 100, "width": 40, "height": 40, "parent": "vpc", "attachment": { "side": "middle", "ratio": 0.5 } },
                { "id": "ratio", "type": "gateway", "x": 100, "y": 100, "width": 40, "height": 40, "parent": "vpc", "attachment": { "side": "top", "ratio": 2 } },
                { "id": "lost", "type": "gateway", "x": 100, "y": 100, "width": 40, "height": 40, "parent": "gone", "attachment": { "side": "top", "ratio": 0.5 } },
                { "id": "kept", "type": "gateway", "x": 100, "y": 100, "width": 40, "height": 40, "parent": "vpc", "attachment": { "side": "bottom", "ratio": 0.5 } }
              ]
            }
            """);

        Assert.Equal([(DiagramIssueKind.InvalidSize, "side"), (DiagramIssueKind.InvalidSize, "ratio"), (DiagramIssueKind.InvalidParent, "lost")], issues.Select(static x => (x.Kind, x.ElementIds[0])));
        Assert.Null(AttachmentOf(diagram, "side"));
        Assert.Null(AttachmentOf(diagram, "ratio"));
        Assert.Null(AttachmentOf(diagram, "lost"));
        Assert.Null(((DiagramBox)diagram.Find("lost")!).ParentId);
        Assert.Equal(new DiagramRect(180, 180, 40, 40), Bounds(diagram, "kept"));
    }

    [Fact]
    public void ASkippedMoveAlongTheFrameStaysThroughUndoAndRedo()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(Node("a", 40, 80, "vpc"));
        diagram.Add(Gateway("gw", DiagramSide.Top, 0.25));
        diagram.Move(["a"], new DiagramPoint(10, 0));

        diagram.Move(["gw"], new DiagramPoint(290, 60), new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
        Assert.Equal(new DiagramAttachment(DiagramSide.Right, 0.3), AttachmentOf(diagram, "gw"));

        diagram.Undo();
        Assert.Equal(new DiagramRect(40, 80, 100, 50), Bounds(diagram, "a"));
        Assert.Equal(new DiagramAttachment(DiagramSide.Right, 0.3), AttachmentOf(diagram, "gw"));
        Assert.Equal(new DiagramRect(380, 40, 40, 40), Bounds(diagram, "gw"));
        diagram.Redo();
        Assert.Equal(new DiagramAttachment(DiagramSide.Right, 0.3), AttachmentOf(diagram, "gw"));
        Assert.Equal(new DiagramRect(380, 40, 40, 40), Bounds(diagram, "gw"));
    }

    [Fact]
    public void AnOverlayGroupFollowsItsAttachedMember()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(Node("gw", 600, 600, type: "gateway") with { Bounds = new DiagramRect(600, 600, 40, 40) });
        diagram.Add(new DiagramGroup { Id = "scaling", Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = ["gw"] });

        diagram.Replace(Gateway("gw", DiagramSide.Top, 0.5));
        Assert.Equal(new DiagramRect(160, -60, 80, 100), Bounds(diagram, "scaling"));

        diagram.Resize("vpc", new DiagramRect(0, 0, 600, 200));
        Assert.Equal(new DiagramRect(260, -60, 80, 100), Bounds(diagram, "scaling"));
    }

    [Fact]
    public void PastingTheNodeAloneDropsTheAttachmentAndPastingTheGroupKeepsIt()
    {
        var diagram = new Diagram(AttachSchema);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(Gateway("gw", DiagramSide.Top, 0.5));

        var (alone, _) = Clipboard.Paste(diagram.Snapshot, diagram.Index, Clipboard.Copy(diagram.Snapshot, diagram.Index, ["gw"])!, new DiagramPoint(20, 20));
        var (whole, _) = Clipboard.Paste(diagram.Snapshot, diagram.Index, Clipboard.Copy(diagram.Snapshot, diagram.Index, ["vpc"])!, new DiagramPoint(20, 20));

        var copy = Assert.IsType<DiagramNode>(Assert.Single(alone!.Elements));
        Assert.Null(copy.Attachment);
        var node = whole!.Elements.OfType<DiagramNode>().Single();
        Assert.Equal(whole.IdMap["vpc"], node.ParentId);
        Assert.Equal(new DiagramAttachment(DiagramSide.Top, 0.5), node.Attachment);
    }

    private static DiagramNode Gateway(string id, DiagramSide side, double ratio, string? parentId = "vpc") =>
        new() { Id = id, Type = "gateway", Bounds = new DiagramRect(0, 0, 40, 40), ParentId = parentId, Attachment = new DiagramAttachment(side, ratio) };

    private static DiagramRect Bounds(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds;

    private static DiagramAttachment? AttachmentOf(Diagram diagram, string id) => ((DiagramNode)diagram.Find(id)!).Attachment;
}
