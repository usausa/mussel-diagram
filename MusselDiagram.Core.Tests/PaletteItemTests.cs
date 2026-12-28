namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class PaletteItemTests
{
    private static readonly DiagramSchema Typed = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "server", DataType = TestJsonContext.Default.ServerData }],
        GroupTypes = [new DiagramGroupType { Name = "vpc" }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        SharedItemTypes = [new DiagramSharedItemType { Name = "config" }]
    };

    [Fact]
    public async Task ItemsAreWrittenAndReadInEveryForm()
    {
        var item = CreateItem();
        var empty = new DiagramPaletteItem { Id = "empty", Name = "Empty" };
        DiagramPaletteItem[] items = [item, empty];
        var json = DiagramJson.PaletteItemsToJson(items, Typed);
        using var written = new MemoryStream();
        await DiagramJson.WritePaletteItemsAsync(written, items, Typed, TestContext.Current.CancellationToken);
        Assert.Equal(json, Encoding.UTF8.GetString(written.ToArray()));

        written.Position = 0;
        foreach (var result in new[] { DiagramJson.ReadPaletteItems(json, Typed), ThroughStream(items), await DiagramJson.ReadPaletteItemsAsync(written, Typed, TestContext.Current.CancellationToken) })
        {
            Assert.Empty(result.Issues);
            Assert.Equal(["pair", "empty"], result.Items.Select(static x => x.Id));
            var read = result.Items[0];
            Assert.Equal(("Pair", "Network", "Two servers"), (read.Name, read.Category, read.Description));
            Assert.Equal(["vpc", "a", "b", "link", "config"], read.Elements.Select(static x => x.Id));
            Assert.Equal(new ServerData("A", "config"), read.Elements[1].Data);
            Assert.Equal(new DiagramRect(20, 40, 100, 50), ((DiagramNode)read.Elements[1]).Bounds);
            Assert.Equal(((DiagramLink)item.Elements[3]).Route, ((DiagramLink)read.Elements[3]).Route);
            Assert.Empty(result.Items[1].Elements);
        }
    }

    [Fact]
    public void ReadingFixesTheElementsAndRenamesTheTypes()
    {
        var json = """
            {"format":"mussel-diagram-palette","version":1,"items":[
              {"id":"one","elements":{"nodes":[{"id":"a","type":"old","x":0,"y":0,"width":10,"height":10,"parent":"gone"},{"id":"a","type":"old"}],"links":[{"id":"l","type":"arrow","source":{"element":"a"},"target":{"element":"none"}}]}},
              null,
              {"id":"one","name":"Again"},
              {"name":"No ID"}]}
            """;

        var result = DiagramJson.ReadPaletteItems(json, Typed with { Renames = new Dictionary<string, string> { ["old"] = "server" }.ToImmutableDictionary() });

        Assert.Equal([DiagramIssueKind.DuplicateId, DiagramIssueKind.InvalidParent, DiagramIssueKind.MissingEnd, DiagramIssueKind.DuplicateId], result.Issues.Select(static x => x.Kind));
        Assert.All(result.Issues, static x => Assert.False(String.IsNullOrEmpty(x.Message)));
        Assert.Equal(["one"], result.Issues[^1].ElementIds);
        Assert.Equal([string.Empty, "No ID"], result.Items.Select(static x => x.Name));
        Assert.NotEqual(string.Empty, result.Items[1].Id);
        Assert.Equal("server", Assert.Single(result.Items[0].Elements).Type);
    }

    [Fact]
    public void ReadingAsksTheRouterOfTheAppForNothing()
    {
        var router = new CountingRouter();
        var json = DiagramJson.PaletteItemsToJson([CreateItem()], Typed).Replace("\"route\"", "\"ignored\"", StringComparison.Ordinal);

        var result = DiagramJson.ReadPaletteItems(json, Typed with { Router = router });

        Assert.Contains(result.Items[0].Elements, static x => x is DiagramLink);
        Assert.Equal(0, router.Count);
    }

    [Theory]
    [InlineData("no")]
    [InlineData("null")]
    [InlineData("""{"format":"mussel-diagram","version":1}""")]
    [InlineData("""{"format":"mussel-diagram-palette","version":2}""")]
    [InlineData("""{"format":"mussel-diagram-palette"}""")]
    public async Task OtherTextIsRefused(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Assert.Throws<DiagramException>(() => DiagramJson.ReadPaletteItems(json, Typed));
        Assert.Throws<DiagramException>(() => DiagramJson.ReadPaletteItems(stream, Typed));
        stream.Position = 0;
        await Assert.ThrowsAsync<DiagramException>(() => DiagramJson.ReadPaletteItemsAsync(stream, Typed, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ElementsTakenOutOfTheirGroupLoseItAndTheirPlaceOnItsFrame()
    {
        var diagram = new Diagram(new DiagramSchema
        {
            NodeTypes = [new DiagramNodeType { Name = "server", Attachable = true }],
            GroupTypes = [new DiagramGroupType { Name = "vpc" }]
        });
        diagram.Add(Group("vpc", 0, 0, 400, 300));
        diagram.Add(Group("inner", 20, 100, 200, 150, "vpc"));
        diagram.Add(Node("a", 40, 140, "inner"));
        diagram.Add(Node("gate", 350, 100, "vpc") with { Attachment = new DiagramAttachment(DiagramSide.Right, 0.5) });

        var elements = Clipboard.Detached(Clipboard.Copy(diagram.Snapshot, diagram.Index, ["inner", "gate"])!);

        Assert.Equal([("inner", null), ("a", "inner"), ("gate", null)], elements.OfType<DiagramBox>().Select(static x => (x.Id, x.ParentId)));
        Assert.Null(Assert.IsType<DiagramNode>(elements[^1]).Attachment);
    }

    private static DiagramPaletteLoadResult ThroughStream(IEnumerable<DiagramPaletteItem> items)
    {
        using var stream = new MemoryStream();
        DiagramJson.WritePaletteItems(stream, items, Typed);
        stream.Position = 0;
        return DiagramJson.ReadPaletteItems(stream, Typed);
    }

    private static DiagramPaletteItem CreateItem()
    {
        var diagram = new Diagram(Typed);
        diagram.Add(Group("vpc", 0, 0, 400, 200));
        diagram.Add(new DiagramSharedItem { Id = "config", Type = "config" });
        diagram.Add(Node("a", 20, 40, "vpc") with { Data = new ServerData("A", "config") });
        diagram.Add(Node("b", 220, 40, "vpc"));
        diagram.Connect(Link("link", "a", "b"));
        return new DiagramPaletteItem { Id = "pair", Name = "Pair", Category = "Network", Description = "Two servers", Elements = [.. diagram.Snapshot.Groups, .. diagram.Snapshot.Nodes, .. diagram.Snapshot.Links, .. diagram.Snapshot.SharedItems] };
    }
}
