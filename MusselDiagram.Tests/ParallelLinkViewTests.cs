namespace MusselDiagram;

using System.Text.Json;

using MusselDiagram.Internal;

public sealed class ParallelLinkViewTests
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "server" },
            new DiagramNodeType { Name = "gate", ConnectsAsWhole = true, Ports = [new DiagramPortDefinition { Id = "in", Side = DiagramSide.Left }, new DiagramPortDefinition { Id = "out", Side = DiagramSide.Right }] }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow", AllowSelf = true, AllowDuplicate = true }]
    };

    [Fact]
    public void TheScriptGetsThePlaceOfEachParallelLink()
    {
        var diagram = CreateDiagram();
        diagram.Connect(Link("1", "a", "b"));
        Assert.False(InScript(diagram, "1").TryGetProperty("lane", out _));

        diagram.Connect(Link("2", "b", "a") with { Label = "name" });
        diagram.Connect(new DiagramLink { Id = "3", Type = "arrow", Source = new DiagramLinkEnd("a", "out"), Target = new DiagramLinkEnd("b") });
        diagram.Connect(Link("alone", "a", "c"));

        Assert.Equal("""{"index":0,"reversed":false,"ends":[[null,null],["out",null],[null,null]],"width":18.4,"height":11.2}""", InScript(diagram, "1").GetProperty("lane").GetRawText());
        Assert.Equal("""{"index":2,"reversed":true,"ends":[[null,null],["out",null],[null,null]],"width":18.4,"height":11.2}""", InScript(diagram, "2").GetProperty("lane").GetRawText());
        Assert.Equal(1, InScript(diagram, "3").GetProperty("lane").GetProperty("index").GetInt32());
        Assert.False(InScript(diagram, "alone").TryGetProperty("lane", out _));
        Assert.False(InScript(diagram, "1").TryGetProperty("loop", out _));
    }

    [Fact]
    public void TheScriptGetsTheCornerOfALinkToItsOwnElement()
    {
        var diagram = CreateDiagram();
        diagram.Connect(Link("1", "c", "c"));
        diagram.Connect(Link("2", "c", "c"));

        Assert.Equal("""{"side":"top","lap":0,"step":10}""", InScript(diagram, "1").GetProperty("loop").GetRawText());
        Assert.Equal("""{"side":"right","lap":0,"step":10}""", InScript(diagram, "2").GetProperty("loop").GetRawText());
        Assert.False(InScript(diagram, "1").TryGetProperty("lane", out _));
    }

    [Fact]
    public void TheOtherLinksAreSentAgainWhenTheirPlacesChange()
    {
        var diagram = CreateDiagram();
        diagram.Connect(Link("1", "a", "b"));
        diagram.Connect(Link("loop", "c", "c"));
        diagram.Connect(Link("alone", "a", "c"));
        var queue = new ScriptChangeQueue();
        diagram.Changed += (_, e) => queue.Add(e, e.Before.TreesOf(diagram.Index), e.After.TreesOf(diagram.Index));

        diagram.Connect(Link("2", "a", "b"));
        Assert.Equal([("2", true), ("1", true)], Sent());

        diagram.Move(["a"], new DiagramPoint(0, 10));
        Assert.Empty(Sent());

        diagram.Delete(["2"]);
        Assert.Equal([("1", false)], Sent());

        diagram.Add(new DiagramNode { Id = "d", Type = "server", Bounds = new DiagramRect(110, 240, 100, 50) });
        Assert.Equal([("loop", false)], Sent());

        IEnumerable<(string Id, bool HasLane)> Sent() => queue.Take(1, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index), null).Links.Select(static x => (x.Id, x.Lane is not null));
    }

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "gate", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "server", Bounds = new DiagramRect(300, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "c", Type = "server", Bounds = new DiagramRect(0, 300, 100, 50) });
        return diagram;
    }

    private static DiagramLink Link(string id, string source, string target) =>
        new() { Id = id, Type = "arrow", Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target) };

    private static JsonElement InScript(Diagram diagram, string id) =>
        ScriptJson.ToElement(ScriptTables.Build(0, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index))).GetProperty("links").EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);
}
