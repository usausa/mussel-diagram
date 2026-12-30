namespace MusselDiagram;

using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;

using MusselDiagram.Internal;

public sealed class CommandTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "server",
                DisplayName = "Server",
                Category = "compute",
                CreateContent = static c => new DiagramContent { Label = c.Value ?? "New server" }
            },
            new DiagramNodeType { Name = "note", DisplayName = "Note", Slots = [new DiagramLabelSlot { Name = "title" }, new DiagramLabelSlot { Name = "body", Editable = false }] },
            new DiagramNodeType { Name = "database", DisplayName = "Database", Category = "data", SearchWords = ["rds"] }
        ],
        GroupTypes = [new DiagramGroupType { Name = "vpc", DisplayName = "VPC", Category = "network" }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }],
        Categories = [new DiagramCategory { Name = "network", DisplayName = "Network" }, new DiagramCategory { Name = "data", DisplayName = "Data", Collapsed = true }],
        DefaultLinkType = "arrow",
        DefaultGroupType = "vpc"
    };

    public CommandTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task ABranchMovedFromTheToolbarKeepsTheSelection()
    {
        var diagram = new Diagram(new DiagramSchema
        {
            NodeTypes = [new DiagramNodeType { Name = "central", TreeArrangement = new DiagramMindMapLayout() }, new DiagramNodeType { Name = "box" }],
            LinkTypes = [new DiagramLinkType { Name = "branch", Tree = true }],
            DefaultLinkType = "branch"
        });
        diagram.Add(new DiagramNode { Id = "r", Type = "central", Bounds = new DiagramRect(0, 0, 100, 50) });
        foreach (var (id, y) in new[] { ("a", -100), ("b", 100), ("c", 300) })
        {
            diagram.Add(new DiagramNode { Id = id, Type = "box", Bounds = new DiagramRect(300, y, 100, 50) });
            diagram.Connect(new DiagramLink { Id = "r" + id, Type = "branch", Source = new DiagramLinkEnd("r"), Target = new DiagramLinkEnd(id) });
        }

        var changes = new List<string>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.SelectionChanged, ids => changes.Add(String.Join(',', ids))));
        await cut.InvokeAsync(() => cut.Instance.OnSelectionChangedAsync(["a"]));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["c"]));

        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.MoveBranchUp));
        var moved = cut.Instance.SelectedIds;
        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.Delete));

        Assert.Equal(["c"], moved);
        Assert.Equal(["a", "c", string.Empty], changes);
        Assert.Equal(["r", "a", "b"], diagram.Snapshot.Nodes.Select(static x => x.Id));
    }

    [Fact]
    public async Task OperationsLeaveTheSelectionAsItIsWhenSelectionIsDisabled()
    {
        var diagram = new Diagram(new DiagramSchema { NodeTypes = [new DiagramNodeType { Name = "box" }], GroupTypes = [new DiagramGroupType { Name = "group" }], DefaultGroupType = "group" });
        diagram.Add(new DiagramNode { Id = "a", Type = "box", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "box", Bounds = new DiagramRect(200, 0, 100, 50) });
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.SelectionEnabled, false));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.CommitDuplicateAsync(["a"], new DiagramPoint(0, 200), false, null, cut.Instance.ScriptVersion, 0));
        await cut.InvokeAsync(() => cut.Instance.PlaceAsync([new DiagramNode { Type = "box", Bounds = new DiagramRect(400, 0, 100, 50) }]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Undo));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Redo));
        var selected = cut.Instance.SelectedIds;
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a", "b"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Group));

        Assert.Empty(selected);
        Assert.Equal(["a", "b"], cut.Instance.SelectedIds);
        Assert.Equal((4, 1), (diagram.Snapshot.Nodes.Length, diagram.Snapshot.Groups.Length));
    }

    [Fact]
    public void KeysBelongToTheLastCommandThatTookThem()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;

        commands.Add(new DiagramCommand { Name = "Mine", Keys = ["ctrl+z"], Execute = static _ => Task.CompletedTask });

        Assert.Equal(["Ctrl+Z"], commands["Mine"].Keys);
        Assert.Empty(commands[DiagramCommands.Undo].Keys);
        commands.SetKeys(DiagramCommands.Undo, ["Alt+Shift+u"]);
        Assert.Equal(["Alt+Shift+U"], commands[DiagramCommands.Undo].Keys);
        Assert.True(commands.Remove("Mine"));
        Assert.False(commands.TryGet("Mine", out _));
        Assert.Equal("Bring to front", commands[DiagramCommands.BringToFront].DisplayName);
    }

    [Fact]
    public void ControlMetaAndCmdAreCtrlAndOtherModifiersNeverMatch()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;

        commands.Add(new DiagramCommand { Name = "Mine", Keys = ["control+s", "Cmd+Shift+y", "meta+k", "Hyper+b"], Execute = static _ => Task.CompletedTask });

        Assert.Equal(["Ctrl+S", "Ctrl+Shift+Y", "Ctrl+K", "Hyper+B"], commands["Mine"].Keys);
    }

    [Fact]
    public void PlusMinusEqualsAndUnderscoreAreNamedAsTheScriptNamesThem()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;

        commands.Add(new DiagramCommand { Name = "Mine", Keys = ["Ctrl+-", "Ctrl++", "Ctrl+=", "+", "Alt + -", "=", "Ctrl+_", "_"], Execute = static _ => Task.CompletedTask });

        Assert.Equal(["Ctrl+Minus", "Ctrl+Plus", "Plus", "Alt+Minus", "=", "_"], commands["Mine"].Keys);
        Assert.Empty(commands[DiagramCommands.ZoomIn].Keys);
        Assert.Empty(commands[DiagramCommands.ZoomOut].Keys);
    }

    [Fact]
    public void ALetterWhoseCapitalIsLongerStaysAsItIs()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;

        commands.Add(new DiagramCommand { Name = "Mine", Keys = ["ctrl+ä", "ctrl+ß"], Execute = static _ => Task.CompletedTask });

        Assert.Equal(["Ctrl+Ä", "Ctrl+ß"], commands["Mine"].Keys);
    }

    [Fact]
    public void NamedKeysTakeTheNamesOfTheBrowser()
    {
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var commands = cut.Instance.Commands;

        commands.Add(new DiagramCommand { Name = "Mine", Keys = ["alt+enter", "shift+arrowup", "f5", "ctrl+pagedown", "alt+space", "ctrl+plus"], Execute = static _ => Task.CompletedTask });

        Assert.Equal(["Alt+Enter", "Shift+ArrowUp", "F5", "Ctrl+PageDown", "Alt+Space", "Ctrl+Plus"], commands["Mine"].Keys);
    }

    [Fact]
    public async Task ChecksAndActionsCanBeChanged()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram).Add(static p => p.OsClipboardEnabled, false));
        var commands = cut.Instance.Commands;
        var copied = 0;
        var changes = 0;
        commands.Changed += (_, _) => changes++;
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        Assert.True(commands[DiagramCommands.Delete].IsEnabled);
        Assert.True(changes > 0);

        commands.SetCanExecute(DiagramCommands.Delete, static c => !c.SelectedIds.Contains("a"));
        commands.SetExecute(DiagramCommands.Copy, _ =>
        {
            copied++;
            return Task.CompletedTask;
        });
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Delete));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Copy));

        Assert.False(commands[DiagramCommands.Delete].IsEnabled);
        Assert.True(diagram.Snapshot.Contains("a"));
        Assert.Equal(1, copied);
        Assert.False(commands[DiagramCommands.Paste].IsEnabled);
    }

    [Fact]
    public async Task ArrangeOrderAndLockCommandsWriteOneChangeEach()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a", "b"]));
        var version = diagram.Snapshot.Version;

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.AlignTop));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.BringToFront));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.ToggleLock));

        Assert.Equal(version + 3, diagram.Snapshot.Version);
        Assert.Equal(0, ((DiagramBox)diagram.Find("b")!).Bounds.Y);
        Assert.Equal(["n", "a", "b"], diagram.Snapshot.Nodes.Select(static x => x.Id));
        Assert.True(((DiagramBox)diagram.Find("a")!).Locked);
        Assert.True(((DiagramBox)diagram.Find("b")!).Locked);
        Assert.True(commands[DiagramCommands.ToggleLock].IsChecked);
        Assert.False(commands[DiagramCommands.AlignLeft].IsEnabled);
    }

    [Fact]
    public async Task DeletingAndPastingRaiseTheirEvents()
    {
        var diagram = CreateDiagram();
        var deleting = new List<DiagramDeletingEventArgs>();
        var pasted = new List<DiagramPastedEventArgs>();
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Deleting, e =>
            {
                deleting.Add(e);
                e.Cancel = deleting.Count == 1;
                e.Reason = "Keep it";
            })
            .Add(p => p.Pasted, pasted.Add)
            .Add(p => p.CommitRejected, rejected.Add));
        var commands = cut.Instance.Commands;
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Delete));
        Assert.True(diagram.Snapshot.Contains("a"));
        Assert.Equal(["a", "ab"], deleting[0].ElementIds.Order(StringComparer.Ordinal));
        Assert.Equal(DiagramReasonKind.App, rejected[0].Reason.Kind);

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Cut));
        Assert.False(diagram.Snapshot.Contains("a"));
        Assert.True(deleting[1].IsCut);

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Paste));
        var copy = Assert.IsType<DiagramNode>(diagram.Find(pasted[0].IdMap["a"]));
        Assert.Equal(new DiagramRect(20, 20, 100, 50), copy.Bounds);
        Assert.Equal([copy.Id], cut.Instance.SelectedIds);
    }

    [Fact]
    public async Task DeletingAndReconnectingJoinsWhatCameInToWhatWentOutAsOneChange()
    {
        var diagram = new Diagram(StepSchema);
        foreach (var id in new[] { "a", "b", "c", "d", "e" })
        {
            diagram.Add(new DiagramNode { Id = id, Type = "step", Bounds = new DiagramRect(id[0] * 10, 0, 100, 50) });
        }

        diagram.Connect(Step("ab", "a", "b") with { Label = "go", Texts = ImmutableDictionary<string, string>.Empty.Add("note", "first"), Data = JsonElement.Parse("7") });
        diagram.Connect(Step("bc", "b", "c"));
        diagram.Connect(Step("be", "b", "e"));
        diagram.Connect(Step("cd", "c", "d"));
        diagram.ClearHistory();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;
        Assert.Equal(["Ctrl+Delete"], commands[DiagramCommands.DeleteAndReconnect].Keys);
        Assert.Equal("Delete and reconnect", commands[DiagramCommands.DeleteAndReconnect].DisplayName);
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b", "c"]));

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.DeleteAndReconnect));

        Assert.False(diagram.Snapshot.Contains("b"));
        Assert.False(diagram.Snapshot.Contains("c"));
        var joined = diagram.Snapshot.Links.OrderBy(static x => x.Target.ElementId, StringComparer.Ordinal).ToList();
        Assert.Equal([new DiagramLinkEnd("d", "in"), new DiagramLinkEnd("e", "in")], joined.Select(static x => x.Target));
        Assert.All(joined, static x =>
        {
            Assert.Equal(new DiagramLinkEnd("a", "out"), x.Source);
            Assert.Equal(("arrow", "go", "first", 7), (x.Type, x.Label, x.Texts["note"], ((JsonElement)x.Data!).GetInt32()));
        });

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Undo));

        Assert.Equal(["ab", "bc", "be", "cd"], diagram.Snapshot.Links.Select(static x => x.Id).Order(StringComparer.Ordinal));
        Assert.True(diagram.Snapshot.Contains("c"));
    }

    [Fact]
    public async Task DeletingAndReconnectingSkipsWhatTheRulesRefuseAndTheLinksBeingDeleted()
    {
        var diagram = new Diagram(StepSchema);
        foreach (var (id, type) in new[] { ("a", "step"), ("f", "step"), ("c", "step"), ("s", "sink") })
        {
            diagram.Add(new DiagramNode { Id = id, Type = type, Bounds = new DiagramRect(id[0] * 10, 0, 100, 50) });
        }

        diagram.Connect(Step("ac", "a", "c"));
        diagram.Connect(Step("fc", "f", "c"));
        diagram.Connect(Step("cs", "c", "s"));
        diagram.ClearHistory();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var commands = cut.Instance.Commands;

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["c"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.DeleteAndReconnect));
        var joined = Assert.Single(diagram.Snapshot.Links);
        Assert.Equal((new DiagramLinkEnd("a", "out"), new DiagramLinkEnd("s", "in")), (joined.Source, joined.Target));

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Undo));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["c", "ac"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.DeleteAndReconnect));
        joined = Assert.Single(diagram.Snapshot.Links);
        Assert.Equal((new DiagramLinkEnd("f", "out"), new DiagramLinkEnd("s", "in")), (joined.Source, joined.Target));

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Undo));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["c", "cs"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.DeleteAndReconnect));
        Assert.Empty(diagram.Snapshot.Links);

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Undo));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["c"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Delete));
        Assert.Empty(diagram.Snapshot.Links);

        cut.Render(static parameters => parameters.Add(static p => p.ConnectEnabled, false));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Undo));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["c"]));
        Assert.True(commands[DiagramCommands.Delete].IsEnabled);
        Assert.False(commands[DiagramCommands.DeleteAndReconnect].IsEnabled);
    }

    [Fact]
    public async Task DeletingAndReconnectingMakesOneLinkForTwoWaysToTheSameEnd()
    {
        var diagram = new Diagram(StepSchema);
        foreach (var id in new[] { "a", "b", "c", "d", "e" })
        {
            diagram.Add(new DiagramNode { Id = id, Type = "step", Bounds = new DiagramRect(id[0] * 10, 0, 100, 50) });
        }

        foreach (var (source, target) in new[] { ("a", "b"), ("b", "c"), ("b", "d"), ("c", "e"), ("d", "e") })
        {
            diagram.Connect(Step(source + target, source, target) with { Type = "loose" });
        }

        diagram.ClearHistory();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b", "c", "d"]));

        await cut.InvokeAsync(() => cut.Instance.Commands.ExecuteAsync(DiagramCommands.DeleteAndReconnect));

        var joined = Assert.Single(diagram.Snapshot.Links);
        Assert.Equal((new DiagramLinkEnd("a", "out"), new DiagramLinkEnd("e", "in"), "loose"), (joined.Source, joined.Target, joined.Type));
    }

    [Fact]
    public async Task DuplicatingCopiesTheSelectionNextToItAndKeepsTheCopy()
    {
        var diagram = CreateDiagram();
        var pasting = new List<DiagramPastingEventArgs>();
        var pasted = new List<DiagramPastedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Pasting, pasting.Add)
            .Add(p => p.Pasted, pasted.Add));
        var commands = cut.Instance.Commands;
        Assert.Equal(["Ctrl+D"], commands[DiagramCommands.Duplicate].Keys);
        Assert.False(commands[DiagramCommands.Duplicate].IsEnabled);

        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["b"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Copy));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Duplicate));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Duplicate));

        var first = Assert.IsType<DiagramNode>(diagram.Find(pasted[0].IdMap["a"]));
        var second = Assert.IsType<DiagramNode>(diagram.Find(pasted[1].IdMap[first.Id]));
        Assert.Equal(new DiagramRect(20, 20, 100, 50), first.Bounds);
        Assert.Equal(new DiagramRect(40, 40, 100, 50), second.Bounds);
        Assert.Equal([second.Id], cut.Instance.SelectedIds);
        Assert.All(pasting, static x => Assert.True(x.IsDuplicate));
        Assert.All(pasted, static x => Assert.True(x.IsDuplicate));

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Paste));
        Assert.Equal(new DiagramRect(420, 60, 100, 50), ((DiagramBox)diagram.Find(pasted[2].IdMap["b"])!).Bounds);
        Assert.False(pasted[2].IsDuplicate);
    }

    [Fact]
    public async Task PastingAtAPointCentersTheCopyThereInTheGroupUnderIt()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(600, 0, 400, 300) });
        var pasted = new List<DiagramPastedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Pasted, pasted.Add));
        var commands = cut.Instance.Commands;
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Copy));

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Paste, new DiagramPoint(300, 325)));
        await cut.InvokeAsync(() => cut.Instance.ExecuteFromScriptAsync(DiagramCommands.Paste, cut.Instance.ScriptVersion, null, new DiagramPoint(800, 150)));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Paste));

        var top = (DiagramBox)diagram.Find(pasted[0].IdMap["a"])!;
        var inGroup = (DiagramBox)diagram.Find(pasted[1].IdMap["a"])!;
        Assert.Equal(new DiagramRect(250, 300, 100, 50), top.Bounds);
        Assert.Null(top.ParentId);
        Assert.Equal(new DiagramRect(750, 130, 100, 50), inGroup.Bounds);
        Assert.Equal("g", inGroup.ParentId);
        Assert.Equal(new DiagramRect(20, 20, 100, 50), ((DiagramBox)diagram.Find(pasted[2].IdMap["a"])!).Bounds);
    }

    [Fact]
    public async Task PastingInPlaceKeepsTheCopiedPositionAndTheSteps()
    {
        var diagram = CreateDiagram();
        var pasted = new List<DiagramPastedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Pasted, pasted.Add));
        var commands = cut.Instance.Commands;
        Assert.Equal(["Ctrl+Shift+V"], commands[DiagramCommands.PasteInPlace].Keys);
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Copy));

        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.PasteInPlace));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Paste));

        Assert.Equal(new DiagramRect(0, 0, 100, 50), ((DiagramBox)diagram.Find(pasted[0].IdMap["a"])!).Bounds);
        Assert.Equal(new DiagramRect(20, 20, 100, 50), ((DiagramBox)diagram.Find(pasted[1].IdMap["a"])!).Bounds);
        Assert.False(pasted[0].IsDuplicate);
    }

    [Fact]
    public async Task ViewsWithOneClipboardPasteWhatEitherCopiedAndCountTheirOwnSteps()
    {
        var clipboard = new DiagramClipboard();
        var source = CreateDiagram();
        var target = new Diagram(Schema with { });
        var alone = CreateDiagram();
        var copied = new List<DiagramPastedEventArgs>();
        var pasted = new List<DiagramPastedEventArgs>();
        var copying = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, source)
            .Add(p => p.Clipboard, clipboard)
            .Add(p => p.Pasted, copied.Add));
        var pasting = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, target)
            .Add(static p => p.OsClipboardEnabled, false)
            .Add(p => p.Clipboard, clipboard)
            .Add(p => p.Pasted, pasted.Add));
        var separate = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, alone).Add(static p => p.OsClipboardEnabled, false));
        Assert.False(pasting.Instance.Commands[DiagramCommands.Paste].IsEnabled);

        await copying.InvokeAsync(() => copying.Instance.SelectAsync(["a"]));
        await copying.InvokeAsync(() => copying.Instance.Commands.ExecuteAsync(DiagramCommands.Copy));

        await pasting.WaitForAssertionAsync(() => Assert.True(pasting.Instance.Commands[DiagramCommands.PasteInPlace].IsEnabled));
        await separate.InvokeAsync(() => separate.Instance.Commands.ExecuteAsync(DiagramCommands.Paste));
        Assert.False(separate.Instance.Commands[DiagramCommands.Paste].IsEnabled);
        Assert.Equal(3, alone.Snapshot.Nodes.Length);
        await pasting.InvokeAsync(() => pasting.Instance.Commands.ExecuteAsync(DiagramCommands.Paste));
        await copying.InvokeAsync(() => copying.Instance.Commands.ExecuteAsync(DiagramCommands.Paste));
        await pasting.InvokeAsync(() => pasting.Instance.Commands.ExecuteAsync(DiagramCommands.Paste));
        await copying.InvokeAsync(() => copying.Instance.SelectAsync(["b"]));
        await copying.InvokeAsync(() => copying.Instance.Commands.ExecuteAsync(DiagramCommands.Copy));
        await pasting.InvokeAsync(() => pasting.Instance.Commands.ExecuteAsync(DiagramCommands.Paste));

        Assert.Equal(new DiagramRect(20, 20, 100, 50), ((DiagramBox)target.Find(pasted[0].IdMap["a"])!).Bounds);
        Assert.Equal(new DiagramRect(20, 20, 100, 50), ((DiagramBox)source.Find(copied[0].IdMap["a"])!).Bounds);
        Assert.Equal(new DiagramRect(40, 40, 100, 50), ((DiagramBox)target.Find(pasted[1].IdMap["a"])!).Bounds);
        Assert.Equal(new DiagramRect(420, 60, 100, 50), ((DiagramBox)target.Find(pasted[2].IdMap["b"])!).Bounds);
        Assert.Equal([pasted[2].IdMap["b"]], pasting.Instance.SelectedIds);
    }

    [Fact]
    public async Task AViewListensOnlyToTheClipboardItUses()
    {
        var first = new DiagramClipboard();
        var second = new DiagramClipboard();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()).Add(static p => p.OsClipboardEnabled, false).Add(p => p.Clipboard, first));
        var commands = cut.Instance.Commands;
        Assert.NotNull(Listeners(first));

        cut.Render(parameters => parameters.Add(p => p.Clipboard, second));
        await cut.InvokeAsync(() => cut.Instance.SelectAsync(["a"]));
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Copy));

        Assert.Null(Listeners(first));
        Assert.NotNull(Listeners(second));
        Assert.Null(first.Content);
        Assert.NotNull(second.Content);
        Assert.True(commands[DiagramCommands.Paste].IsEnabled);

        cut.Render(static parameters => parameters.Add(static p => p.Clipboard, null));
        Assert.Null(Listeners(second));
        Assert.False(commands[DiagramCommands.Paste].IsEnabled);
        await cut.InvokeAsync(() => commands.ExecuteAsync(DiagramCommands.Copy));
        Assert.True(commands[DiagramCommands.Paste].IsEnabled);

        cut.Render(parameters => parameters.Add(p => p.Clipboard, first));
        Assert.False(commands[DiagramCommands.Paste].IsEnabled);
        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        Assert.Null(Listeners(first));
    }

    [Fact]
    public async Task PlacingElementsPastesThemCenteredAtThePointInTheGroupUnderIt()
    {
        var diagram = CreateDiagram();
        diagram.Add(new DiagramGroup { Id = "g", Type = "vpc", Bounds = new DiagramRect(600, 0, 400, 300) });
        diagram.ClearHistory();
        var pasting = new List<DiagramPastingEventArgs>();
        var pasted = new List<DiagramPastedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Pasting, pasting.Add)
            .Add(p => p.Pasted, pasted.Add));
        DiagramElement[] template =
        [
            new DiagramLink { Id = "yo", Type = "arrow", Source = new DiagramLinkEnd("y"), Target = new DiagramLinkEnd("o") },
            new DiagramGroup { Id = "o", Type = "ring", Kind = DiagramGroupKind.Overlay, MemberIds = ["x", "y"] },
            new DiagramNode { Id = "x", Type = "server", Bounds = new DiagramRect(20, 40, 100, 50), ParentId = "t" },
            new DiagramLink { Id = "xy", Type = "arrow", Source = new DiagramLinkEnd("x"), Target = new DiagramLinkEnd("y") },
            new DiagramNode { Id = "y", Type = "server", Bounds = new DiagramRect(300, 0, 100, 50), ParentId = "elsewhere" },
            new DiagramGroup { Id = "u", Type = "vpc", Bounds = new DiagramRect(130, 40, 50, 60), ParentId = "t" },
            new DiagramGroup { Id = "t", Type = "vpc", Bounds = new DiagramRect(0, 0, 200, 120), ParentId = "g" }
        ];

        Assert.True(await cut.InvokeAsync(() => cut.Instance.PlaceAsync(template, new DiagramPoint(803, 148))));

        var map = pasted[0].IdMap;
        var group = Assert.IsType<DiagramGroup>(diagram.Find(map["t"]));
        var x = Assert.IsType<DiagramNode>(diagram.Find(map["x"]));
        var y = Assert.IsType<DiagramNode>(diagram.Find(map["y"]));
        var link = Assert.IsType<DiagramLink>(diagram.Find(map["xy"]));
        var overlay = Assert.IsType<DiagramGroup>(diagram.Find(map["o"]));
        var toOverlay = Assert.IsType<DiagramLink>(diagram.Find(map["yo"]));
        var inner = Assert.IsType<DiagramGroup>(diagram.Find(map["u"]));
        Assert.Empty(map.Values.Intersect(["t", "u", "x", "y", "xy", "o", "yo"]));
        Assert.Equal((new DiagramRect(600, 90, 200, 120), "g"), (group.Bounds, group.ParentId));
        Assert.Equal((new DiagramRect(730, 130, 50, 60), group.Id), (inner.Bounds, inner.ParentId));
        Assert.Equal((new DiagramRect(620, 130, 100, 50), group.Id), (x.Bounds, x.ParentId));
        Assert.Equal((new DiagramRect(900, 90, 100, 50), "g"), (y.Bounds, y.ParentId));
        Assert.Equal((x.Id, y.Id), (link.Source.ElementId, link.Target.ElementId));
        Assert.Equal([x.Id, y.Id], overlay.MemberIds);
        Assert.Equal((y.Id, overlay.Id), (toOverlay.Source.ElementId, toOverlay.Target.ElementId));
        Assert.Equal([group.Id, y.Id, overlay.Id], cut.Instance.SelectedIds);
        Assert.False(pasting[0].IsDuplicate);
        Assert.False(pasted[0].IsDuplicate);

        diagram.Undo();
        Assert.Equal(["g"], diagram.Snapshot.Groups.Select(static x => x.Id));
        Assert.Equal(["a", "b", "n"], diagram.Snapshot.Nodes.Select(static x => x.Id));
        Assert.Equal(["ab"], diagram.Snapshot.Links.Select(static x => x.Id));
    }

    [Fact]
    public async Task PlacingWithoutAPointUsesTheMiddleOfTheView()
    {
        var diagram = CreateDiagram();
        var pasting = new List<DiagramPastingEventArgs>();
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Pasting, e =>
            {
                pasting.Add(e);
                e.Cancel = pasting.Count == 2;
            })
            .Add(p => p.CommitRejected, rejected.Add));
        await cut.InvokeAsync(() => cut.Instance.OnViewportChanged(1, -1000, 0, 200, 200));
        DiagramElement[] template =
        [
            new DiagramNode { Id = "s", Type = "server", Bounds = new DiagramRect(0, 0, 100, 50), ParentId = "r" },
            new DiagramGroup { Id = "r", Type = "vpc", Bounds = new DiagramRect(0, 0, 100, 100) }
        ];

        Assert.True(await cut.InvokeAsync(() => cut.Instance.PlaceAsync(template)));
        var placed = Assert.IsType<DiagramGroup>(diagram.Find(Assert.Single(cut.Instance.SelectedIds)));
        Assert.Equal(new DiagramRect(1030, 30, 140, 140), placed.Bounds);
        Assert.Null(placed.ParentId);
        Assert.Equal(new DiagramRect(1050, 70, 100, 50), Assert.Single(diagram.Snapshot.Nodes, x => x.ParentId == placed.Id).Bounds);

        Assert.False(await cut.InvokeAsync(() => cut.Instance.PlaceAsync(template)));
        Assert.Equal(DiagramOperation.Paste, Assert.Single(rejected).Operation);
        Assert.False(await cut.InvokeAsync(() => cut.Instance.PlaceAsync([])));
        Assert.Equal(4, diagram.Snapshot.Nodes.Length);

        cut.Render(static parameters => parameters.Add(static p => p.ReadOnly, true));
        Assert.False(await cut.InvokeAsync(() => cut.Instance.PlaceAsync(template)));
        Assert.Equal(4, diagram.Snapshot.Nodes.Length);
        Assert.Equal(2, pasting.Count);
        await Assert.ThrowsAsync<DiagramException>(() => cut.Instance.PlaceAsync([.. template, new DiagramLink { Id = "l", Type = "arrow", Source = new DiagramLinkEnd("s"), Target = new DiagramLinkEnd("a") }]));
    }

    [Fact]
    public async Task TextCommitsWriteTheSlot()
    {
        var diagram = CreateDiagram();
        var committed = new List<DiagramTextCommittedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.TextCommitted, committed.Add));
        var version = diagram.Snapshot.Version;
        var start = cut.Instance.ScriptVersion;

        var label = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("n", "title", "Hello", start, 0));
        var same = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("n", "title", "Hello", cut.Instance.ScriptVersion, 0));
        var fixedSlot = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("n", "body", "No", cut.Instance.ScriptVersion, 0));

        Assert.True(label.Accepted);
        Assert.True(same.Accepted);
        Assert.Equal(version + 1, diagram.Snapshot.Version);
        Assert.Equal("Hello", ((DiagramBox)diagram.Find("n")!).Label);
        Assert.Equal((null, "Hello"), (committed[0].OldText, committed[0].NewText));
        Assert.Single(committed);
        Assert.False(fixedSlot.Accepted);
    }

    [Fact]
    public async Task TextCommitsLookOnlyAtTheirOwnSlot()
    {
        var diagram = CreateDiagram();
        var cut = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var start = cut.Instance.ScriptVersion;
        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("n")! with { Texts = ((DiagramNode)diagram.Find("n")!).Texts.SetItem("body", "Changed") }));

        var other = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("n", "title", "Hello", start, 0));
        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("n")! with { Label = "Moved on" }));
        var same = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("n", "title", "Again", start, other.Rejections));

        Assert.True(other.Accepted);
        Assert.False(same.Accepted);
        Assert.Equal("Moved on", ((DiagramBox)diagram.Find("n")!).Label);
    }

    [Fact]
    public async Task ATextWhoseSlotIsGoneIsRejectedAsChanged()
    {
        var diagram = CreateDiagram();
        var rejected = new List<DiagramCommitRejectedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.CommitRejected, rejected.Add));
        var start = cut.Instance.ScriptVersion;
        await cut.InvokeAsync(() => diagram.Replace((DiagramNode)diagram.Find("n")! with { Type = "server" }));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitTextAsync("n", "title", "Hello", start, 0));

        Assert.False(result.Accepted);
        Assert.Equal(DiagramReasonKind.Changed, Assert.Single(rejected).Reason.Kind);
    }

    [Fact]
    public async Task DropsUseTheContentFunctionAndSplitLinks()
    {
        var diagram = CreateDiagram();
        var dropped = new List<DiagramDroppedEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(p => p.Dropped, dropped.Add));

        var result = await cut.InvokeAsync(() => cut.Instance.CommitDropAsync("server", new DiagramRect(180, 0, 100, 50), null, "From list", "ab", cut.Instance.ScriptVersion, 0));

        Assert.True(result.Accepted);
        var node = (DiagramNode)diagram.Find(result.ElementId!)!;
        Assert.Equal("From list", node.Label);
        Assert.Equal("ab", dropped[0].SplitLinkId);
        Assert.Equal(new DiagramLinkEnd(node.Id), ((DiagramLink)diagram.Find("ab")!).Target);
        Assert.Contains(diagram.Snapshot.Links, x => (x.Source == new DiagramLinkEnd(node.Id)) && (x.Target == new DiagramLinkEnd("b")));
        diagram.Undo();
        Assert.False(diagram.Snapshot.Contains(node.Id));
        Assert.Equal(new DiagramLinkEnd("b"), ((DiagramLink)diagram.Find("ab")!).Target);
    }

    [Fact]
    public async Task ClicksAreReported()
    {
        var clicked = new List<DiagramElementPointerEventArgs>();
        var background = new List<DiagramPointerEventArgs>();
        var cut = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(p => p.ElementClicked, clicked.Add)
            .Add(p => p.BackgroundDoubleClicked, background.Add));

        await cut.InvokeAsync(() => cut.Instance.OnClickedAsync("a", new DiagramPoint(10, 20), true, false, false, false, false));
        await cut.InvokeAsync(() => cut.Instance.OnClickedAsync(null, new DiagramPoint(5, 6), false, false, false, false, true));

        Assert.Equal(("a", new DiagramPoint(10, 20), true), (clicked[0].ElementId, clicked[0].Position, clicked[0].ShiftKey));
        Assert.Equal(new DiagramPoint(5, 6), background[0].Position);
    }

    [Fact]
    public void ThePaletteListsTypesByCategoryAndSearches()
    {
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        Assert.Equal(["Note", "Network", "VPC", "Data", "compute", "Server"], palette.FindAll(".mussel-diagram-palette-item, .mussel-diagram-palette-header").Select(static x => x.TextContent.Trim()));
        palette.Find(".mussel-diagram-palette-header[aria-expanded='false']").Click();
        Assert.Contains(palette.FindAll(".mussel-diagram-palette-item"), static x => x.GetAttribute("data-mussel-type") == "database");

        palette.Find("input").Input("rds");
        Assert.Equal(["Data", "Database"], palette.FindAll(".mussel-diagram-palette-item, .mussel-diagram-palette-header").Select(static x => x.TextContent.Trim()));
        palette.Find("input").Input("nothing");
        Assert.Equal("No matches", palette.Find(".mussel-diagram-palette-empty").TextContent);
    }

    [Fact]
    public void ThePaletteHonorsTheNormalizerAndTheReadOnlyView()
    {
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(static p => p.ReadOnly, true)
            .Add(static p => p.SearchNormalizer, static x => x.Replace("ｓ", "s", StringComparison.Ordinal)));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        palette.Find("input").Input("ｓerver");

        var item = palette.Find(".mussel-diagram-palette-item");
        Assert.Equal("server", item.GetAttribute("data-mussel-type"));
        Assert.True(item.HasAttribute("data-disabled"));
    }

    [Fact]
    public void DescriptionsGoToTheTitleAndTheScriptButNotToTheSearch()
    {
        var diagram = new Diagram(new DiagramSchema
        {
            NodeTypes =
            [
                new DiagramNodeType { Name = "server", DisplayName = "Server", Description = "Runs the app" },
                new DiagramNodeType { Name = "blank", Description = " " },
                new DiagramNodeType { Name = "plain" }
            ]
        });
        var view = Render<MusselDiagramView>(parameters => parameters.Add(p => p.Diagram, diagram));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));
        var schema = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(diagram.Index, "descriptions", true), MusselDiagramOptions.Default));
        var types = schema.GetProperty("types").EnumerateArray().ToDictionary(static x => x.GetProperty("name").GetString()!);

        Assert.Equal(["Server\nRuns the app", "blank", "plain"], palette.FindAll(".mussel-diagram-palette-item").Select(static x => x.GetAttribute("title")));
        Assert.Equal("Runs the app", types["server"].GetProperty("description").GetString());
        Assert.False(types["blank"].TryGetProperty("description", out _));
        Assert.False(types["plain"].TryGetProperty("description", out _));

        palette.Find("input").Input("app");
        Assert.Empty(palette.FindAll(".mussel-diagram-palette-item"));
    }

    [Fact]
    public async Task RecentTypesLeadTheCategoriesAndHideWhileSearching()
    {
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        await view.InvokeAsync(() => view.Instance.CommitDropAsync("database", new DiagramRect(180, 0, 100, 50), null, null, null, view.Instance.ScriptVersion, 0));
        await view.InvokeAsync(() => view.Instance.CommitPlaceAsync("server", new DiagramRect(600, 0, 100, 50), null, new DiagramLinkEnd("a"), "arrow", view.Instance.ScriptVersion, 0));

        Assert.Equal(["Note", "Recently used", "Server", "Database", "Network", "VPC", "Data", "compute", "Server"], PaletteRows(palette));
        Assert.Equal("true", palette.Find(".mussel-diagram-palette-header").GetAttribute("aria-expanded"));

        await palette.Find(".mussel-diagram-palette-header").ClickAsync(new());
        Assert.Equal(["Note", "Recently used", "Network", "VPC", "Data", "compute", "Server"], PaletteRows(palette));
        Assert.Equal("false", palette.Find(".mussel-diagram-palette-header").GetAttribute("aria-expanded"));

        await palette.Find("input").InputAsync(new() { Value = "rds" });
        Assert.Equal(["Data", "Database"], PaletteRows(palette));
    }

    [Fact]
    public async Task RecentTypesAreBoundCountedAndSentToTheScript()
    {
        var controller = JSInterop.SetupModule(MusselDiagramView.ModulePath).SetupModule("attach", static _ => true);
        var changes = new List<IReadOnlyList<string>>();
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, CreateDiagram())
            .Add(static p => p.RecentTypes, ["vpc", string.Empty, "vpc", "missing", "server", "note"])
            .Add(static p => p.RecentTypeCount, 3)
            .Add(static p => p.Dropping, static e => e.Cancel = e.Type == "note")
            .Add(p => p.RecentTypesChanged, changes.Add));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        Assert.Equal(["Note", "Recently used", "VPC", "Server", "Network"], PaletteRows(palette).Take(5));

        view.Render(static parameters => parameters.Add(static p => p.RecentTypeCount, 3));
        var rejected = await view.InvokeAsync(() => view.Instance.CommitDropAsync("note", new DiagramRect(180, 300, 100, 50), null, null, null, view.Instance.ScriptVersion, 0));
        var placed = await view.InvokeAsync(() => view.Instance.CommitPlaceAsync("database", new DiagramRect(600, 0, 100, 50), null, new DiagramLinkEnd("a"), "arrow", view.Instance.ScriptVersion, rejected.Rejections));
        var repeated = await view.InvokeAsync(() => view.Instance.CommitDropAsync("database", new DiagramRect(600, 200, 100, 50), null, null, null, view.Instance.ScriptVersion, placed.Rejections));

        Assert.False(rejected.Accepted);
        Assert.Equal(["database", "vpc", "missing"], Assert.Single(changes));
        Assert.Equal(["Note", "Recently used", "Database", "VPC", "Network"], PaletteRows(palette).Take(5));

        await view.InvokeAsync(() => view.Instance.CommitDropAsync("vpc", new DiagramRect(900, 600, 200, 150), null, null, null, view.Instance.ScriptVersion, repeated.Rejections));

        Assert.Collection(changes, static x => Assert.Equal(["database", "vpc", "missing"], x), static x => Assert.Equal(["vpc", "database", "missing"], x));
        Assert.Equal(["Note", "Recently used", "VPC", "Database", "Network"], PaletteRows(palette).Take(5));
        await view.WaitForAssertionAsync(() => Assert.Equal(["[\"vpc\",\"missing\",\"server\"]", "[\"database\",\"vpc\",\"missing\"]", "[\"vpc\",\"database\",\"missing\"]"], controller.Invocations["setRecentTypes"].Select(static x => ((JsonElement)x.Arguments[0]!).GetRawText())));

        view.Render(static parameters => parameters.Add(static p => p.RecentTypeCount, 0));
        await view.InvokeAsync(() => view.Instance.CommitDropAsync("server", new DiagramRect(600, 400, 100, 50), null, null, null, view.Instance.ScriptVersion, repeated.Rejections));

        Assert.Equal(2, changes.Count);
        Assert.DoesNotContain("Recently used", PaletteRows(palette));
        await view.WaitForAssertionAsync(() => Assert.Equal("[]", ((JsonElement)controller.Invocations["setRecentTypes"][^1].Arguments[0]!).GetRawText()));

        view.Render(static parameters => parameters.Add(static p => p.RecentTypeCount, 3));

        Assert.Equal(["Note", "Recently used", "VPC", "Database", "Network"], PaletteRows(palette).Take(5));
    }

    [Fact]
    public async Task RecentTypesAreShownByTheirNewNames()
    {
        var controller = JSInterop.SetupModule(MusselDiagramView.ModulePath).SetupModule("attach", static _ => true);
        var changes = new List<IReadOnlyList<string>>();
        var diagram = new Diagram(Schema with { Renames = ImmutableDictionary<string, string>.Empty.Add("host", "server").Add("net", "vpc") });
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(static p => p.RecentTypes, ["host", "net", "server", "store"])
            .Add(p => p.RecentTypesChanged, changes.Add));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        Assert.Equal(["Note", "Recently used", "Server", "VPC", "Network"], PaletteRows(palette).Take(5));
        await view.WaitForAssertionAsync(() => Assert.Equal("[\"server\",\"vpc\",\"store\"]", ((JsonElement)controller.Invocations["setRecentTypes"][^1].Arguments[0]!).GetRawText()));

        await view.InvokeAsync(() => diagram.Schema = Schema with { Renames = ImmutableDictionary<string, string>.Empty.Add("store", "database") });

        await palette.WaitForAssertionAsync(() => Assert.Equal(["Note", "Recently used", "Server", "VPC", "Database", "Network"], PaletteRows(palette).Take(6)));
        await view.WaitForAssertionAsync(() => Assert.Equal("[\"server\",\"vpc\",\"database\"]", ((JsonElement)controller.Invocations["setRecentTypes"][^1].Arguments[0]!).GetRawText()));
        Assert.Empty(changes);

        await view.InvokeAsync(() => view.Instance.CommitDropAsync("note", new DiagramRect(180, 300, 100, 50), null, null, null, view.Instance.ScriptVersion, 0));

        Assert.Equal(["note", "server", "vpc", "database"], Assert.Single(changes));

        await view.InvokeAsync(() => diagram.Schema = Schema with
        {
            GroupTypes = [new DiagramGroupType { Name = "subnet", DisplayName = "Subnet", Category = "network" }],
            DefaultGroupType = "subnet",
            Renames = ImmutableDictionary<string, string>.Empty.Add("vpc", "subnet")
        });

        await view.WaitForAssertionAsync(() => Assert.Equal("[\"note\",\"server\",\"subnet\",\"database\"]", ((JsonElement)controller.Invocations["setRecentTypes"][^1].Arguments[0]!).GetRawText()));
        Assert.Single(changes);
    }

    [Fact]
    public async Task RecentTypesFollowTheCategoryFilterAndSkipPalettesWithoutCategories()
    {
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, CreateDiagram()));
        var tab = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(static p => p.Categories, ["data", "network"]));
        var plainView = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, new Diagram(new DiagramSchema { NodeTypes = [new DiagramNodeType { Name = "plain" }] })));
        var plain = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, plainView.Instance));

        await view.InvokeAsync(() => view.Instance.CommitDropAsync("database", new DiagramRect(180, 0, 100, 50), null, null, null, view.Instance.ScriptVersion, 0));
        await view.InvokeAsync(() => view.Instance.CommitDropAsync("server", new DiagramRect(600, 0, 100, 50), null, null, null, view.Instance.ScriptVersion, 0));
        await plainView.InvokeAsync(() => plainView.Instance.CommitDropAsync("plain", new DiagramRect(0, 0, 80, 40), null, null, null, plainView.Instance.ScriptVersion, 0));

        Assert.Equal(["Recently used", "Database", "Network", "VPC", "Data"], PaletteRows(tab));
        Assert.Equal(["plain"], plainView.Instance.Recent);
        Assert.Equal(["plain"], PaletteRows(plain));
    }

    private static readonly DiagramSchema StepSchema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = "step",
                Ports =
                [
                    new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left },
                    new DiagramPortDefinition { Id = "out", Direction = DiagramPortDirection.Out, Side = DiagramSide.Right }
                ]
            },
            new DiagramNodeType { Name = "sink", Ports = [new DiagramPortDefinition { Id = "in", Direction = DiagramPortDirection.In, Side = DiagramSide.Left, MaxLinks = 1 }] }
        ],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }, new DiagramLinkType { Name = "loose", AllowDuplicate = true }],
        DefaultLinkType = "arrow"
    };

    private static List<string> PaletteRows(IRenderedComponent<MusselDiagramPalette> palette) =>
        [.. palette.FindAll(".mussel-diagram-palette-item, .mussel-diagram-palette-header").Select(static x => x.TextContent.Trim())];

    private static DiagramLink Step(string id, string source, string target) =>
        new() { Id = id, Type = "arrow", Source = new DiagramLinkEnd(source, "out"), Target = new DiagramLinkEnd(target, "in") };

    private static Delegate? Listeners(DiagramClipboard clipboard) =>
        (Delegate?)typeof(DiagramClipboard).GetField(nameof(DiagramClipboard.Changed), BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(clipboard);

    private static Diagram CreateDiagram()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(0, 0, 100, 50) });
        diagram.Add(new DiagramNode { Id = "b", Type = "server", Bounds = new DiagramRect(400, 40, 100, 50) });
        diagram.Add(new DiagramNode { Id = "n", Type = "note", Bounds = new DiagramRect(0, 300, 100, 50) });
        diagram.Connect(new DiagramLink { Id = "ab", Type = "arrow", Source = new DiagramLinkEnd("a"), Target = new DiagramLinkEnd("b") });
        diagram.ClearHistory();
        return diagram;
    }
}
