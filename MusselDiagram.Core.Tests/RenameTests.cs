namespace MusselDiagram;

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class RenameTests
{
    private static readonly DiagramSchema Old = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "old-node", DataType = TestJsonContext.Default.ServerData },
            new DiagramNodeType { Name = "kept" }
        ],
        GroupTypes = [new DiagramGroupType { Name = "old-group" }],
        LinkTypes = [new DiagramLinkType { Name = "old-link" }],
        SharedItemTypes = [new DiagramSharedItemType { Name = "old-item", DataType = TestJsonContext.Default.ServerData }],
        IconSets = [new DiagramIconSet { Prefix = "old", Icons = [new DiagramIcon { Id = "bolt" }] }]
    };

    private static readonly DiagramSchema New = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "new-node", DataType = TestJsonContext.Default.ServerData },
            new DiagramNodeType { Name = "kept" }
        ],
        GroupTypes = [new DiagramGroupType { Name = "new-group" }],
        LinkTypes = [new DiagramLinkType { Name = "new-link" }],
        SharedItemTypes = [new DiagramSharedItemType { Name = "new-item", DataType = TestJsonContext.Default.ServerData }],
        IconSets = [new DiagramIconSet { Prefix = "new", Icons = [new DiagramIcon { Id = "bolt" }] }],
        Renames = Names(("old-node", "middle"), ("middle", "new-node"), ("old-group", "new-group"), ("old-link", "new-link"), ("old-item", "new-item"), ("old:bolt", "new:bolt"), ("kept", "new-node"), ("gone", "missing"), ("a", "b"), ("b", "a"))
    };

    [Fact]
    public void LoadingRenamesTheTypesAndTheIcons()
    {
        var diagram = new Diagram(New);

        var issues = diagram.LoadJson(CreateDiagram().ToJson());

        Assert.Empty(issues);
        Assert.Equal(Renamed, TypesOf(diagram.Snapshot));
        Assert.Equal("new:bolt", ((DiagramNode)diagram.Find("a")!).Icon);
        Assert.Equal(new ServerData("A"), diagram.Find("a")!.Data);
        Assert.Equal(new ServerData("S"), diagram.Find("item")!.Data);
        Assert.False(diagram.IsModified);
    }

    [Theory]
    [InlineData("old-node", "new-node")]
    [InlineData("middle", "new-node")]
    [InlineData("kept", "kept")]
    [InlineData("gone", "gone")]
    [InlineData("other", "other")]
    [InlineData("a", "a")]
    public void ANameIsFollowedToTheLastOneOnlyWhenItIsNotRegisteredAndTheLastOneIs(string name, string expected) =>
        Assert.Equal(expected, SchemaIndex.For(New).NodeTypeNameOf(name));

    [Theory]
    [InlineData("old-node", "new-node")]
    [InlineData("old-group", "new-group")]
    [InlineData("new-group", "new-group")]
    [InlineData("kept", "kept")]
    [InlineData("old-link", "old-link")]
    [InlineData("taken", "taken")]
    public void ANameOfABoxIsLookedUpInBothNodesAndGroups(string name, string expected)
    {
        var index = SchemaIndex.For(New with { GroupTypes = [.. New.GroupTypes, new DiagramGroupType { Name = "taken" }], Renames = New.Renames.Add("taken", "new-node") });

        Assert.Equal(expected, index.BoxTypeNameOf(name));
    }

    [Fact]
    public void ACycleIsNotFollowedEvenToARegisteredName()
    {
        var index = SchemaIndex.For(New with { NodeTypes = [new DiagramNodeType { Name = "b" }], Renames = Names(("x", "a"), ("a", "b"), ("b", "a")) });

        Assert.Equal(("x", "a", "b"), (index.NodeTypeNameOf("x"), index.NodeTypeNameOf("a"), index.NodeTypeNameOf("b")));
    }

    [Fact]
    public void PastingRenamesUnregisteredElementsOfTheSameSchema()
    {
        var diagram = new Diagram(New);
        diagram.Add(new DiagramNode { Id = "a", Type = "old-node", Icon = "old:bolt", Bounds = new DiagramRect(0, 0, 100, 50), Data = JsonSerializer.SerializeToElement(new ServerData("A"), TestJsonContext.Default.ServerData) });
        Assert.Equal("old-node", diagram.Find("a")!.Type);

        var (result, _) = Clipboard.Paste(diagram.Snapshot, diagram.Index, Clipboard.Copy(diagram.Snapshot, diagram.Index, ["a"])!, default);

        var pasted = Assert.IsType<DiagramNode>(Assert.Single(result!.Elements));
        Assert.Equal(("new-node", "new:bolt", new ServerData("A")), (pasted.Type, pasted.Icon, pasted.Data));
    }

    [Fact]
    public void PastingRenamesElementsOfAnotherSchema()
    {
        var source = CreateDiagram();
        var target = new Diagram(New);

        var (result, _) = Clipboard.Paste(target.Snapshot, target.Index, Clipboard.Copy(source.Snapshot, source.Index, ["g"])!, default);

        Assert.Equal(["new-group", "new-node", "kept", "new-link"], result!.Elements.Select(static x => x.Type));
    }

    [Fact]
    public void PlacedElementsAreRenamed()
    {
        var content = Clipboard.FromElements(
            [
                new DiagramGroup { Id = "g", Type = "old-group", Bounds = new DiagramRect(0, 0, 300, 200) },
                new DiagramNode { Id = "a", Type = "old-node", ParentId = "g", Bounds = new DiagramRect(20, 40, 100, 50) }
            ],
            SchemaIndex.For(New));

        Assert.Equal(["new-group", "new-node"], content!.Elements.Select(static x => x.Type));
    }

    [Fact]
    public void ReplacingTheSchemaRenamesTheElementsAndTheHistoryWithoutAStep()
    {
        var diagram = CreateDiagram();
        diagram.LoadJson(diagram.ToJson());
        diagram.Move(["a"], new DiagramPoint(10, 0));
        diagram.Delete(["ab"]);
        diagram.Undo();
        diagram.Undo();
        diagram.Redo();
        diagram.MarkSaved();
        var version = diagram.Snapshot.Version;
        var changes = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => changes.Add(e);

        diagram.Schema = New;

        Assert.Equal(Renamed, TypesOf(diagram.Snapshot));
        Assert.Equal(Renamed, TypesOf(diagram.Snapshot, true));
        Assert.Equal(version + 1, diagram.Snapshot.Version);
        Assert.False(diagram.IsModified);
        var change = Assert.Single(changes);
        Assert.Equal(DiagramChangeOrigin.Api, change.Origin);
        Assert.Equal(["a", "ab", "g", "item"], change.Updated.Order(StringComparer.Ordinal));
        Assert.Equal((version, version + 1), (change.Before.Version, change.After.Version));
        Assert.Same(diagram.Snapshot, change.After);

        diagram.Undo();
        Assert.Equal(Renamed, TypesOf(diagram.Snapshot));
        Assert.Equal(20, ((DiagramNode)diagram.Find("a")!).Bounds.X);
        Assert.False(diagram.CanUndo);
        diagram.Redo();
        Assert.False(diagram.IsModified);
        diagram.Redo();
        Assert.Null(diagram.Find("ab"));
        diagram.Undo();
        Assert.Equal(Renamed, TypesOf(diagram.Snapshot));
    }

    [Fact]
    public void ReplacingTheSchemaWithoutOldNamesChangesNothing()
    {
        var diagram = CreateDiagram();
        diagram.Schema = New;
        var snapshot = diagram.Snapshot;
        var changes = 0;
        diagram.Changed += (_, _) => changes++;

        diagram.Schema = New with { GridSize = 20 };

        Assert.Same(snapshot, diagram.Snapshot);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void ReplacingTheSchemaInsideAnUpdateKeepsTheUpdateAsOneStep()
    {
        var diagram = CreateDiagram();
        diagram.ClearHistory();
        var changes = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => changes.Add(e);

        using (diagram.BeginUpdate())
        {
            diagram.Move(["a"], new DiagramPoint(10, 0));
            diagram.Schema = New;
            Assert.Equal(Renamed, TypesOf(diagram.Snapshot));
            Assert.Equal(30, ((DiagramNode)diagram.Find("a")!).Bounds.X);
        }

        Assert.Equal(2, changes.Count);
        Assert.Equal(20, ((DiagramNode)changes[0].After.Find("a")!).Bounds.X);
        Assert.Same(changes[0].After, changes[1].Before);
        Assert.Same(changes[1].Before.Find("g"), changes[1].After.Find("g"));
        Assert.True(changes[1].After.Version > changes[1].Before.Version);
        Assert.Equal(["a"], changes[1].Updated.Where(x => changes[1].GetChanges(x) != DiagramChangeParts.Route));
        diagram.Undo();
        Assert.Equal(Renamed, TypesOf(diagram.Snapshot));
        Assert.Equal(20, ((DiagramNode)diagram.Find("a")!).Bounds.X);
    }

    [Fact]
    public void ReplacingTheSchemaFirstInAnUpdateKeepsTheSnapshotOfTheChange()
    {
        var diagram = CreateDiagram();
        var version = diagram.Snapshot.Version;
        var changes = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => changes.Add(e);

        using (diagram.BeginUpdate())
        {
            diagram.Schema = New;
        }

        Assert.Same(diagram.Snapshot, Assert.Single(changes).After);
        Assert.Equal(version + 1, diagram.Snapshot.Version);
    }

    [Fact]
    public void AnUpdateThatDeletedTheOldNamesStillGrowsTheVersion()
    {
        var diagram = CreateDiagram();
        var changes = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => changes.Add(e);

        using (diagram.BeginUpdate())
        {
            diagram.Delete(["g", "a", "ab", "item"]);
            diagram.Schema = New;
        }

        Assert.Equal(2, changes.Count);
        Assert.Same(changes[0].After, changes[1].Before);
        Assert.Equal(changes[1].Before.Version + 1, changes[1].After.Version);
        Assert.Same(diagram.Snapshot, changes[1].After);
        Assert.Null(diagram.Find("a"));
    }

    [Fact]
    public void AStepToRedoAndTheChangesOutsideTheHistoryAreRenamedToo()
    {
        var diagram = CreateDiagram();
        diagram.Replace((DiagramNode)diagram.Find("a")! with { Icon = "first" });
        diagram.Replace((DiagramNode)diagram.Find("a")! with { Icon = "old:bolt" });
        diagram.Add(new DiagramNode { Id = "c", Type = "old-node", Bounds = new DiagramRect(0, 400, 100, 50) });
        diagram.Undo();
        diagram.Schema = New;

        diagram.Redo();
        Assert.Equal("new-node", diagram.Find("c")!.Type);

        diagram.Undo();
        diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "A" }, new DiagramWriteOptions { History = DiagramHistoryMode.Skip });
        diagram.Undo();
        Assert.Equal(("A", "first"), (((DiagramNode)diagram.Find("a")!).Label, ((DiagramNode)diagram.Find("a")!).Icon));
    }

    [Fact]
    public void DataThatHasTheTypeOfTheNewNameStays()
    {
        var diagram = CreateDiagram();
        var data = diagram.Find("a")!.Data;

        diagram.Schema = New;

        Assert.Same(data, diagram.Find("a")!.Data);
    }

    [Fact]
    public void DataIsReadOnceForAllVersionsOfAnElement()
    {
        var diagram = new Diagram(new DiagramSchema());
        diagram.Add(new DiagramNode { Id = "a", Type = "old-node", Data = JsonElement.Parse("""{"Outputs":["x"]}"""), Bounds = new DiagramRect(0, 0, 10, 10) });
        diagram.MarkSaved();
        diagram.Move(["a"], new DiagramPoint(10, 0));
        diagram.Move(["a"], new DiagramPoint(-10, 0));

        diagram.Schema = WithData(TestJsonContext.Default.SwitchData);

        Assert.Equal(["x"], Assert.IsType<SwitchData>(diagram.Find("a")!.Data).Outputs);
        Assert.False(diagram.IsModified);
    }

    [Fact]
    public void DataThatTheTypeOfTheNewNameCannotReadBecomesJson()
    {
        var diagram = new Diagram(Old with { NodeTypes = [new DiagramNodeType { Name = "old-node", DataType = TestJsonContext.Default.SwitchData }] });
        diagram.Add(new DiagramNode { Id = "a", Type = "old-node", Data = new SwitchData(["x"]), Bounds = new DiagramRect(0, 0, 10, 10) });

        diagram.Schema = WithData(TestJsonContext.Default.OutputCount);

        Assert.Equal("x", Assert.IsType<JsonElement>(diagram.Find("a")!.Data).GetProperty("Outputs")[0].GetString());
    }

    [Fact]
    public void ElementsTheAppWritesKeepTheirNames()
    {
        var diagram = new Diagram(New);

        diagram.Add(new DiagramNode { Id = "a", Type = "old-node", Icon = "old:bolt", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "A" });

        Assert.Equal(("old-node", "old:bolt"), (diagram.Find("a")!.Type, ((DiagramNode)diagram.Find("a")!).Icon));
    }

    [Fact]
    public void TheIconOfALookIsFoundByItsNewName()
    {
        var type = new DiagramNodeType { Name = "n", Look = new DiagramLook { Icon = "old:bolt" } };
        var preset = new DiagramNodeType { Name = "p", Look = new DiagramLook { Preset = "bolt" } };
        var index = SchemaIndex.For(New with { NodeTypes = [type, preset], Presets = [new DiagramPreset { Name = "bolt", Look = new DiagramLook { Icon = "old:bolt" } }] });

        Assert.Equal(("new:bolt", "new:bolt"), (index.LookOf(type).Icon, index.LookOf(preset).Icon));
    }

    private static readonly string[] Renamed = ["a=new-node", "ab=new-link", "b=kept", "g=new-group", "item=new-item"];

    private static string[] TypesOf(DiagramSnapshot snapshot, bool listed = false) =>
        [.. (listed ? snapshot.Groups.Cast<DiagramElement>().Concat(snapshot.Nodes).Concat(snapshot.Links).Concat(snapshot.SharedItems) : snapshot.Elements.Values).Select(static x => $"{x.Id}={x.Type}").Order(StringComparer.Ordinal)];

    private static DiagramSchema WithData(JsonTypeInfo dataType) => New with { NodeTypes = [new DiagramNodeType { Name = "new-node", DataType = dataType }] };

    private static ImmutableDictionary<string, string> Names(params (string Old, string New)[] names) =>
        names.ToImmutableDictionary(static x => x.Old, static x => x.New, StringComparer.Ordinal);

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Old);
        diagram.Add(new DiagramGroup { Id = "g", Type = "old-group", Bounds = new DiagramRect(0, 0, 500, 300) });
        diagram.Add(new DiagramNode { Id = "a", Type = "old-node", ParentId = "g", Icon = "old:bolt", Data = new ServerData("A"), Bounds = new DiagramRect(20, 40, 100, 50) });
        diagram.Add(Node("b", 300, 40, "g", "kept"));
        diagram.Connect(Link("ab", "a", "b", type: "old-link"));
        diagram.Add(new DiagramSharedItem { Id = "item", Type = "old-item", Data = new ServerData("S") });
        diagram.MarkSaved();
        return diagram;
    }
}
