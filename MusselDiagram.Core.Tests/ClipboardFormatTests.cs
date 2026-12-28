namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;

using MusselDiagram.Internal;

public sealed partial class ClipboardFormatTests
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "server", DataType = TestJsonContext.Default.ServerData, GetReferences = static data => data is ServerData { ConfigId: { } id } ? [id] : [] }],
        GroupTypes = [new DiagramGroupType { Name = "vpc" }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        SharedItemTypes = [new DiagramSharedItemType { Name = "config" }]
    };

    [GeneratedRegex("data-mussel-diagram=\"([^\"]*)\"")]
    private static partial Regex Json { get; }

    [Fact]
    public void TheLabelsAreTheVisibleTextOfTheCopy()
    {
        var content = Copy(CreateDiagram(), "vpc", "a", "b");

        var html = ClipboardFormat.ToHtml(content, "<copy>");

        Assert.Equal("Production\r\nWeb <1> & \"2\"\r\ncalls it", ClipboardFormat.ToText(content));
        Assert.EndsWith("data-mussel-copy=\"&lt;copy&gt;\"><div>Production</div><div>Web &lt;1&gt; &amp; &quot;2&quot;</div><div>calls it</div></div>", html, StringComparison.Ordinal);
        Assert.StartsWith("<div data-mussel-diagram=\"{&quot;", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheElementsAreReadAsADiagram()
    {
        var content = Copy(CreateDiagram(), "vpc", "a", "b");

        var read = await ReadAsync(ClipboardFormat.ToHtml(content, "1"), Schema);

        Assert.NotNull(read);
        Assert.Contains(content.Elements, static x => x.Id == "shared");
        Assert.Equal(content.Elements.Select(static x => x.Id).Order(StringComparer.Ordinal), read.Elements.Select(static x => x.Id).Order(StringComparer.Ordinal));
        var node = Assert.IsType<DiagramNode>(read.Elements.Single(static x => x.Id == "a"));
        Assert.Equal(("Web <1> & \"2\"", new ServerData("A", "shared"), "vpc"), (node.Label, node.Data, node.ParentId));
    }

    [Fact]
    public async Task TheElementsAreFixedAndTheTypesRenamed()
    {
        var html = ClipboardFormat.ToHtml(Copy(CreateDiagram(), "a", "b"), "1").Replace("server", "old", StringComparison.Ordinal);

        var read = await ReadAsync(html, Schema with { Renames = new Dictionary<string, string> { ["old"] = "server" }.ToImmutableDictionary() });

        var node = Assert.IsType<DiagramNode>(read!.Elements.Single(static x => x.Id == "a"));
        Assert.Equal(("server", null), (node.Type, node.ParentId));
    }

    [Fact]
    public async Task ElementsThatBreakTheStructureAreReadAndRefusedByThePaste()
    {
        var schema = Schema with { GroupTypes = [new DiagramGroupType { Name = "vpc", Kind = DiagramGroupKind.Overlay }] };

        var read = await ReadAsync(ClipboardFormat.ToHtml(Copy(CreateDiagram(), "vpc"), "1"), schema);

        Assert.NotNull(read);
        var (result, reason) = Clipboard.Paste(DiagramSnapshot.Empty, read.Index, read, default);
        Assert.Null(result);
        Assert.Equal(DiagramReasonKind.Nesting, reason?.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"nodes\":")]
    [InlineData("hello")]
    public async Task WhatIsNotADiagramIsNotRead(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        Assert.Null(await ClipboardFormat.ReadAsync(stream, new Diagram(Schema).Index));
    }

    private static async Task<ClipboardContent?> ReadAsync(string html, DiagramSchema schema)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(System.Net.WebUtility.HtmlDecode(Json.Match(html).Groups[1].Value)));
        return await ClipboardFormat.ReadAsync(stream, new Diagram(schema).Index).ConfigureAwait(true);
    }

    private static ClipboardContent Copy(Diagram diagram, params string[] ids) => Clipboard.Copy(diagram.Snapshot, diagram.Index, ids)!;

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramSharedItem { Id = "shared", Type = "config" });
        diagram.Add(new DiagramGroup { Id = "vpc", Type = "vpc", Bounds = new DiagramRect(0, 0, 500, 400), Label = "Production" });
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(20, 40, 100, 50), ParentId = "vpc", Label = "Web <1> & \"2\"", Data = new ServerData("A", "shared") });
        diagram.Add(new DiagramNode { Id = "b", Type = "server", Bounds = new DiagramRect(220, 40, 100, 50), ParentId = "vpc", Label = " " });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b"), Label = "calls\nit" });
        return diagram;
    }
}
