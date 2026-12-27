namespace MusselDiagram;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class HistoryTests
{
    private static readonly DiagramWriteOptions Skip = new() { History = DiagramHistoryMode.Skip };

    private static readonly DiagramWriteOptions Merge = new() { History = DiagramHistoryMode.Merge };

    [Fact]
    public void UndoAndRedoMakeNewVersions()
    {
        var diagram = new Diagram(Schema);
        Assert.False(diagram.CanUndo);
        diagram.Add(Node("a", 0, 0));
        diagram.Move(["a"], new DiagramPoint(10, 0));
        var events = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => events.Add(e);

        diagram.Undo();

        Assert.Equal(0, X(diagram, "a"));
        Assert.Equal(3, diagram.Snapshot.Version);
        Assert.Equal(DiagramChangeOrigin.Undo, events[^1].Origin);
        Assert.Equal(DiagramChangeParts.Position, events[^1].GetChanges("a"));
        Assert.True(diagram.CanRedo);

        diagram.Redo();

        Assert.Equal(10, X(diagram, "a"));
        Assert.Equal(4, diagram.Snapshot.Version);
        Assert.Equal(DiagramChangeOrigin.Redo, events[^1].Origin);

        diagram.Undo();
        diagram.Undo();

        Assert.Empty(diagram.Snapshot.Nodes);
        Assert.Equal(["a"], events[^1].Deleted);
        Assert.False(diagram.CanUndo);
        diagram.Undo();
        Assert.Equal(6, diagram.Snapshot.Version);
    }

    [Fact]
    public void SkippedOrderChangesStayAfterUndo()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 200, 0));
        diagram.Add(Node("c", 400, 0));
        diagram.ClearHistory();
        diagram.Move(["c"], new DiagramPoint(10, 0));
        diagram.BringToFront(["a"], Skip);

        diagram.Undo();

        Assert.Equal(["b", "c", "a"], diagram.Snapshot.Nodes.Select(static x => x.Id));
        Assert.Equal(400, X(diagram, "c"));
    }

    [Fact]
    public void RecordingClearsRedoButSkipDoesNot()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 200, 0));
        diagram.Undo();

        diagram.Add(Node("c", 400, 0), Skip);

        Assert.True(diagram.CanRedo);
        diagram.Redo();
        Assert.Equal(["a", "b", "c"], diagram.Snapshot.Nodes.Select(x => x.Id));

        diagram.Undo();
        diagram.Add(Node("d", 600, 0));
        Assert.False(diagram.CanRedo);
    }

    [Fact]
    public void ABoxPutIntoAGroupWithoutHistoryStaysWhenTheGroupIsUndone()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("o", 0, 0, 600, 400));
        diagram.Add(Group("g", 20, 40, 300, 200, "o"));
        diagram.Add(Node("n", 40, 80, "g"), Skip);
        var events = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => events.Add(e);

        diagram.Undo();

        Assert.Equal("o", ((DiagramNode)diagram.Find("n")!).ParentId);
        Assert.Equal(["g"], events[^1].Deleted);
        Assert.Equal(["n"], events[^1].Updated);

        diagram.Undo();

        Assert.Null(((DiagramNode)diagram.Find("n")!).ParentId);
        Assert.Equal(40, X(diagram, "n"));
        Assert.Empty(diagram.Snapshot.Groups);
    }

    [Fact]
    public void SkipChangesReachEveryStep()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Move(["a"], new DiagramPoint(10, 0));

        diagram.Replace(((DiagramNode)diagram.Find("a")!) with { Label = "Web" }, Skip);
        diagram.Undo();

        Assert.Equal(0, X(diagram, "a"));
        Assert.Equal("Web", ((DiagramNode)diagram.Find("a")!).Label);

        diagram.Undo();
        Assert.Empty(diagram.Snapshot.Nodes);
        diagram.Redo();
        Assert.Equal("Web", ((DiagramNode)diagram.Find("a")!).Label);
        Assert.Equal(0, X(diagram, "a"));
    }

    [Fact]
    public void SkipLooksReachEveryStep()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Move(["a"], new DiagramPoint(10, 0));

        var box = new DiagramBoxLook { Fill = "#ffcdd2" };
        var line = new DiagramLinkLook { Stroke = "#e53935" };
        diagram.Replace(((DiagramNode)diagram.Find("a")!) with { Look = box }, Skip);
        diagram.Replace(((DiagramLink)diagram.Find("ab")!) with { Look = line }, Skip);
        diagram.Undo();

        Assert.Equal(0, X(diagram, "a"));
        Assert.Equal(box, ((DiagramNode)diagram.Find("a")!).Look);
        Assert.Equal(line, ((DiagramLink)diagram.Find("ab")!).Look);

        diagram.Redo();
        Assert.Equal(10, X(diagram, "a"));
        Assert.Equal(box, ((DiagramNode)diagram.Find("a")!).Look);
        Assert.Equal(line, ((DiagramLink)diagram.Find("ab")!).Look);
    }

    [Fact]
    public void UndoAndRedoChangeTheTextsOfLinks()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 300, 0));
        diagram.Connect(Link("ab", "a", "b"));
        var line = new DiagramLinkLook { Stroke = "#e53935" };
        diagram.Replace(((DiagramLink)diagram.Find("ab")!) with { Label = "HTTPS", Texts = ImmutableDictionary<string, string>.Empty.Add("port", "443"), LabelPositions = ImmutableDictionary<string, DiagramLinkLabelPosition>.Empty.Add("label", new(0.3, default)) });
        diagram.Replace(((DiagramLink)diagram.Find("ab")!) with { Look = line }, Skip);

        diagram.Undo();
        var link = (DiagramLink)diagram.Find("ab")!;
        Assert.Null(link.Label);
        Assert.Empty(link.Texts);
        Assert.Empty(link.LabelPositions);
        Assert.Equal(line, link.Look);

        diagram.Redo();
        link = (DiagramLink)diagram.Find("ab")!;
        Assert.Equal("HTTPS", link.Label);
        Assert.Equal("443", link.Texts["port"]);
        Assert.Equal(0.3, link.LabelPositions["label"].Along);
        Assert.Equal(line, link.Look);
    }

    [Fact]
    public void StepsThatSkipChangesEmptyAreDropped()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 200, 0));
        diagram.Move(["b"], new DiagramPoint(0, 50));
        diagram.Move(["a"], new DiagramPoint(0, 50));

        diagram.Delete(["a"], Skip);
        diagram.Undo();
        diagram.Undo();

        Assert.Empty(diagram.Snapshot.Nodes);
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public void MergeJoinsThePreviousStep()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Move(["a"], new DiagramPoint(10, 0), Merge);

        diagram.Undo();

        Assert.Empty(diagram.Snapshot.Nodes);
        Assert.False(diagram.CanUndo);

        diagram.Redo();
        diagram.Add(Node("b", 0, 0));
        diagram.Undo();
        diagram.Add(Node("c", 0, 0), Merge);
        diagram.Undo();
        Assert.Equal(["a"], diagram.Snapshot.Nodes.Select(x => x.Id));
    }

    [Fact]
    public void UndoLimitDropsTheOldestSteps()
    {
        var diagram = new Diagram(Schema) { UndoLimit = 2 };
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 0, 0));
        diagram.Add(Node("c", 0, 0));

        diagram.Undo();
        diagram.Undo();

        Assert.Equal(["a"], diagram.Snapshot.Nodes.Select(x => x.Id));
        Assert.False(diagram.CanUndo);

        diagram.Redo();
        diagram.UndoLimit = 0;
        Assert.False(diagram.CanUndo);
        diagram.ClearHistory();
        Assert.False(diagram.CanRedo);
    }

    [Fact]
    public void ANegativeUndoLimitIsZero()
    {
        var diagram = new Diagram(Schema) { UndoLimit = -5 };
        diagram.Add(Node("a", 0, 0));

        Assert.Equal(0, diagram.UndoLimit);
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public void RedoKeepsTheUndoLimit()
    {
        var diagram = new Diagram(Schema);
        foreach (var id in new[] { "a", "b", "c", "d" })
        {
            diagram.Add(Node(id, 0, 0));
        }

        while (diagram.CanUndo)
        {
            diagram.Undo();
        }

        diagram.UndoLimit = 2;
        while (diagram.CanRedo)
        {
            diagram.Redo();
        }

        diagram.Undo();
        diagram.Undo();

        Assert.False(diagram.CanUndo);
        Assert.Equal(["a", "b"], diagram.Snapshot.Nodes.Select(x => x.Id));
    }

    [Fact]
    public void AChildTakenOutOfAGroupDeletedWithoutHistoryStaysAfterAnUndo()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 300, 200));
        diagram.Add(Node("a", 20, 40, "g"));
        diagram.Add(Node("b", 400, 0));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.ClearHistory();
        diagram.Move(["b"], new DiagramPoint(0, 50));
        using (diagram.BeginUpdate(Skip))
        {
            diagram.SetParent(["a"], null);
            diagram.Delete(["g"]);
        }

        diagram.Undo();

        Assert.Null(Assert.IsType<DiagramNode>(diagram.Find("a")).ParentId);
        Assert.NotNull(diagram.Find("ab"));
        Assert.Null(diagram.Find("g"));
        Assert.Equal(new DiagramRect(400, 0, 100, 50), ((DiagramBox)diagram.Find("b")!).Bounds);
    }

    [Fact]
    public void ABoxTakenOutOfAGroupEarlierStaysWhenTheGroupIsDeletedWithoutHistory()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 300, 200));
        diagram.Add(Node("a", 20, 40, "g"));
        diagram.Add(Node("b", 400, 0));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.SetParent(["a"], null);
            diagram.Move(["b"], new DiagramPoint(0, 50));
        }

        diagram.Delete(["g"], Skip);
        diagram.Undo();

        Assert.Null(Assert.IsType<DiagramNode>(diagram.Find("a")).ParentId);
        Assert.NotNull(diagram.Find("ab"));
        Assert.Null(diagram.Find("g"));
        Assert.Equal(new DiagramRect(400, 0, 100, 50), ((DiagramBox)diagram.Find("b")!).Bounds);
    }

    [Fact]
    public void ABoxPutIntoAGroupStaysWhenTheGroupIsDeletedBeforeTheRedo()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 300, 200));
        diagram.Add(Node("a", 20, 40));
        diagram.Add(Node("b", 400, 0));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.SetParent(["a"], "g");
            diagram.Move(["b"], new DiagramPoint(0, 50));
        }

        diagram.Undo();
        diagram.Delete(["g"], Skip);
        diagram.Redo();

        Assert.Null(Assert.IsType<DiagramNode>(diagram.Find("a")).ParentId);
        Assert.Equal(new DiagramRect(400, 50, 100, 50), ((DiagramBox)diagram.Find("b")!).Bounds);
    }

    [Fact]
    public void BoxesGoBackToTheirFormerGroupsWhenTheirNewGroupIsUndoneAfterASkippedChange()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 300, 200));
        diagram.Add(Node("a", 20, 40, "g"));
        diagram.Add(Node("b", 400, 0));
        diagram.Add(Node("x", 400, 300));
        diagram.Add(Overlay("s", "b"));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.Add(Group("h", 500, 0, 300, 200));
            diagram.Add(Node("c", 540, 60, "h"));
            diagram.SetParent(["a", "b"], "h");
            diagram.Replace((DiagramGroup)diagram.Find("s")! with { MemberIds = ["c"] });
        }

        diagram.Move(["x"], new DiagramPoint(0, 50), Skip);
        diagram.Undo();

        Assert.Equal("g", ((DiagramNode)diagram.Find("a")!).ParentId);
        Assert.Null(((DiagramNode)diagram.Find("b")!).ParentId);
        Assert.Equal(["b"], ((DiagramGroup)diagram.Find("s")!).MemberIds);
        Assert.Null(diagram.Find("h"));
        Assert.Equal(350, ((DiagramNode)diagram.Find("x")!).Bounds.Y);
    }

    [Fact]
    public void ABoxTheUserMovedIntoAnotherGroupStaysThereWhenItsFormerGroupIsDeletedWithoutHistory()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 300, 200));
        diagram.Add(Group("h", 400, 0, 300, 200));
        diagram.Add(Node("a", 20, 40, "g"));
        diagram.Add(Node("b", 0, 300));
        diagram.ClearHistory();
        diagram.Move(["b"], new DiagramPoint(0, 50));
        diagram.SetParent(["a"], "h");
        diagram.Delete(["g"], Skip);

        diagram.Undo();

        Assert.Equal("h", Assert.IsType<DiagramNode>(diagram.Find("a")).ParentId);
        Assert.Null(diagram.Find("g"));
    }

    [Fact]
    public void AGroupTheUserMovedIntoAnotherGroupKeepsItsChildrenWhenItsFormerGroupIsDeletedWithoutHistory()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 600, 400));
        diagram.Add(Group("h", 700, 0, 600, 400));
        diagram.Add(Group("k", 20, 20, 300, 200, "g"));
        diagram.Add(Node("n", 40, 60, "k"));
        diagram.Add(Node("b", 0, 500));
        diagram.ClearHistory();
        diagram.Move(["b"], new DiagramPoint(0, 50));
        diagram.SetParent(["k"], "h");
        diagram.Delete(["g"], Skip);

        diagram.Undo();

        Assert.Equal("h", Assert.IsType<DiagramGroup>(diagram.Find("k")).ParentId);
        Assert.Equal("k", Assert.IsType<DiagramNode>(diagram.Find("n")).ParentId);
        Assert.Null(diagram.Find("g"));
    }

    [Fact]
    public void AGroupStaysWhereItIsWhenItsFormerParentIsNowInsideIt()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 600, 400));
        diagram.Add(Group("a", 20, 20, 400, 300, "g"));
        diagram.Add(Group("p", 40, 40, 200, 150, "a"));
        diagram.Add(Node("c", 600, 50));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.SetParent(["p"], null);
            diagram.SetParent(["c"], "p");
        }

        using (diagram.BeginUpdate(Skip))
        {
            diagram.SetParent(["a"], "p");
            diagram.Delete(["g"]);
        }

        diagram.Undo();

        Assert.Equal("p", Assert.IsType<DiagramGroup>(diagram.Find("a")).ParentId);
        Assert.Null(Assert.IsType<DiagramGroup>(diagram.Find("p")).ParentId);
        Assert.Null(Assert.IsType<DiagramNode>(diagram.Find("c")).ParentId);
    }

    [Fact]
    public void AnUndoAfterASkippedBatchThatMovesAnAncestorAwayKeepsTheNewParents()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("r", 0, 0, 900, 700));
        diagram.Add(Group("q", 20, 20, 800, 600, "r"));
        diagram.Add(Group("p", 40, 40, 600, 400, "q"));
        diagram.Add(Group("b", 1000, 0, 200, 150));
        diagram.ClearHistory();
        diagram.Move(["b"], new DiagramPoint(10, 0));
        using (diagram.BeginUpdate(Skip))
        {
            diagram.SetParent(["b"], "p");
            diagram.SetParent(["q"], null);
            diagram.SetParent(["r"], "p");
        }

        diagram.Undo();

        Assert.Equal("p", Assert.IsType<DiagramGroup>(diagram.Find("r")).ParentId);
        Assert.Null(Assert.IsType<DiagramGroup>(diagram.Find("q")).ParentId);
    }

    [Fact]
    public void ASetParentAfterAnAncestorMovedAwayInTheSameWriteSeesTheNewAncestors()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("r", 0, 0, 900, 700));
        diagram.Add(Group("q", 20, 20, 800, 600, "r"));
        diagram.Add(Group("p", 40, 40, 600, 400, "q"));
        diagram.Add(Group("b", 1000, 0, 200, 150));

        diagram.Write(null, DiagramChangeOrigin.User, static editor =>
        {
            editor.SetParent(["b"], "p");
            editor.SetParent(["q"], null);
            editor.SetParent(["r"], "p");
        });

        Assert.Equal("p", Assert.IsType<DiagramGroup>(diagram.Find("r")).ParentId);
    }

    [Fact]
    public void AReorderThatChangesNothingWithoutHistoryKeepsTheStepOfTheUser()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 200, 0));
        diagram.Add(Node("c", 400, 0));
        diagram.ClearHistory();
        diagram.BringToFront(["a"]);
        using (diagram.BeginUpdate(Skip))
        {
            diagram.Replace((DiagramNode)diagram.Find("c")! with { Label = "C" });
            diagram.BringToFront(["a"]);
        }

        diagram.Undo();

        Assert.Equal(["a", "b", "c"], diagram.Snapshot.Nodes.Select(static x => x.Id));
        Assert.Equal("C", ((DiagramNode)diagram.Find("c")!).Label);
    }

    [Fact]
    public void BeginUpdateMakesOneChange()
    {
        var diagram = new Diagram(Schema);
        var events = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => events.Add(e);
        var tag = new object();

        using (diagram.BeginUpdate(new DiagramWriteOptions { Tag = tag }))
        {
            diagram.Add(Node("a", 0, 0));
            using (diagram.BeginUpdate())
            {
                diagram.Add(Node("b", 200, 0));
                diagram.Connect(Link("ab", "a", "b"));
            }

            diagram.Move(["a"], new DiagramPoint(0, 10));
            Assert.Empty(events);
            Assert.True(diagram.Snapshot.Contains("ab"));
            Assert.False(diagram.CanUndo);
            Assert.Throws<DiagramException>(() => diagram.Add(Node("a", 0, 0)));
        }

        var change = Assert.Single(events);
        Assert.Equal(["a", "b", "ab"], change.Added);
        Assert.Same(tag, change.Tag);
        Assert.Equal(1, diagram.Snapshot.Version);
        Assert.Equal(10, ((DiagramBox)diagram.Find("a")!).Bounds.Y);

        diagram.Undo();
        Assert.Empty(diagram.Snapshot.Nodes);
        Assert.Empty(diagram.Snapshot.Links);
    }

    [Fact]
    public void SkippedLinkTypesAndFormsStayAfterAnUndo()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 200));
        diagram.Connect(Link("type", "a", "b"));
        diagram.Connect(Link("form", "a", "b"));
        diagram.ClearHistory();
        diagram.Move(["b"], new DiagramPoint(0, 100));
        diagram.Replace((DiagramLink)diagram.Find("type")! with { Type = "line" }, Skip);
        diagram.Replace((DiagramLink)diagram.Find("form")! with { Look = new DiagramLinkLook { Form = DiagramLineForm.Straight } }, Skip);

        diagram.Undo();

        Assert.Equal("line", diagram.Find("type")!.Type);
        Assert.Equal(225, ((DiagramNode)diagram.Find("b")!).Bounds.Center.Y);
        Assert.All(diagram.Snapshot.Links, static x => Assert.Equal((2, DiagramRouteState.Routed), (x.Route.Length, x.RouteState)));
    }

    [Fact]
    public void ALinkGetsItsFormerFormBackAfterASkippedChange()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 200));
        diagram.Connect(Link("ab", "a", "b", type: "line"));
        diagram.ClearHistory();
        var straight = ((DiagramLink)diagram.Find("ab")!).Route;
        diagram.Replace((DiagramLink)diagram.Find("ab")! with { Type = "arrow" });
        diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "Web" }, Skip);

        diagram.Undo();

        Assert.Equal(straight, ((DiagramLink)diagram.Find("ab")!).Route);
        Assert.Equal("Web", ((DiagramNode)diagram.Find("a")!).Label);
    }

    [Fact]
    public void OnlyTheTextsAndMembersOfTheStepGoBackAfterASkippedChange()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0) with { Texts = Node("x", 0, 0).Texts.Add("ip", "10.0.0.1").Add("os", "Linux").Add("zone", "1a") });
        diagram.Add(Node("b", 200, 0));
        diagram.Add(Node("c", 400, 0));
        diagram.Add(Node("d", 600, 0));
        diagram.Add(Overlay("s", "a", "b"));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.Replace((DiagramNode)diagram.Find("a")! with { Texts = ((DiagramNode)diagram.Find("a")!).Texts.SetItem("ip", "10.0.0.2").SetItem("zone", "1c").Remove("os") });
            diagram.Replace((DiagramGroup)diagram.Find("s")! with { MemberIds = ["b", "c"] });
        }

        using (diagram.BeginUpdate(Skip))
        {
            diagram.Replace((DiagramNode)diagram.Find("a")! with { Texts = ((DiagramNode)diagram.Find("a")!).Texts.Add("status", "Up").SetItem("zone", "1d") });
            diagram.Replace((DiagramGroup)diagram.Find("s")! with { MemberIds = ["b", "c", "d"] });
        }

        diagram.Undo();

        Assert.Equal([("ip", "10.0.0.1"), ("os", "Linux"), ("status", "Up"), ("zone", "1d")], ((DiagramNode)diagram.Find("a")!).Texts.OrderBy(static x => x.Key, StringComparer.Ordinal).Select(static x => (x.Key, x.Value)));
        Assert.Equal(["b", "d", "a"], ((DiagramGroup)diagram.Find("s")!).MemberIds);
    }

    [Fact]
    public void MembersComeBackOnceAndOnlyWhenTheyStillExist()
    {
        var diagram = new Diagram(Schema);
        foreach (var id in new[] { "a", "b", "c", "d" })
        {
            diagram.Add(Node(id, 0, 0));
        }

        diagram.Add(Overlay("s", "a", "b", "c", "d"));
        diagram.ClearHistory();
        diagram.SetMembers("s", ["a"]);
        using (diagram.BeginUpdate(Skip))
        {
            diagram.SetMembers("s", ["a", "b"]);
            diagram.Delete(["c"]);
        }

        diagram.Undo();

        Assert.Equal(["a", "b", "d"], ((DiagramGroup)diagram.Find("s")!).MemberIds);
    }

    [Fact]
    public void TheOtherValuesGoBackWhenTheFormerParentOrEndCannot()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 300, 200));
        diagram.Add(Group("q", 400, 0, 600, 400));
        diagram.Add(Group("p", 420, 40, 300, 200, "q"));
        diagram.Add(Node("a", 20, 40, "g"));
        diagram.Add(Node("f", -50, 75, "g") with { Attachment = new DiagramAttachment(DiagramSide.Left, 0.5) });
        diagram.Add(Node("b", 0, 500));
        diagram.Add(Node("c", 300, 500));
        diagram.Connect(Link("l", "a", "c"));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.SetParent(["a", "f", "p"], null);
            diagram.Reconnect("l", DiagramLinkEndSide.Target, new DiagramLinkEnd("b"));
            diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "new" });
            diagram.Replace((DiagramNode)diagram.Find("f")! with { Label = "new" });
            diagram.Replace((DiagramGroup)diagram.Find("p")! with { Label = "new" });
            diagram.Replace((DiagramLink)diagram.Find("l")! with { Label = "new" });
        }

        using (diagram.BeginUpdate(Skip))
        {
            diagram.SetParent(["q"], "p");
            diagram.Delete(["g", "c"]);
        }

        diagram.Undo();

        Assert.Equal([("q", "p", null), ("p", null, null)], diagram.Snapshot.Groups.Select(static x => (x.Id, x.ParentId, x.Label)).OrderByDescending(static x => x.Id, StringComparer.Ordinal));
        Assert.Equal([("a", null, null), ("f", null, null), ("b", null, null)], diagram.Snapshot.Nodes.Select(static x => (x.Id, x.ParentId, x.Label)));
        Assert.Null(((DiagramNode)diagram.Find("f")!).Attachment);
        Assert.Equal((new DiagramLinkEnd("b"), null), (((DiagramLink)diagram.Find("l")!).Target, ((DiagramLink)diagram.Find("l")!).Label));
    }

    [Fact]
    public void BoxesComeBackOutsideWhenTheirGroupWasDeletedWithoutHistory()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("g", 0, 0, 300, 200));
        diagram.Add(Node("a", 20, 40, "g"));
        diagram.Add(Node("f", -50, 75, "g") with { Attachment = new DiagramAttachment(DiagramSide.Left, 0.5) });
        diagram.ClearHistory();
        diagram.Delete(["a", "f"]);
        diagram.Delete(["g"], Skip);

        diagram.Undo();

        Assert.Equal([("a", null, null), ("f", null, null)], diagram.Snapshot.Nodes.Select(static x => (x.Id, x.ParentId, x.Attachment)));
    }

    [Fact]
    public void DeletedLinksAndOverlaysThatCannotComeBackAreNoStep()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.Add(Overlay("s", "b"));
        diagram.ClearHistory();
        diagram.Delete(["ab"]);
        diagram.Delete(["s"]);

        diagram.Delete(["b"], Skip);

        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public void AGroupThatIsNowInsideAnotherOneStaysBehindItWhenTheFormerOrderComesBack()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Group("a", 0, 0, 200, 150));
        diagram.Add(Group("b", 300, 0, 600, 400));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.BringToFront(["a"]);
            diagram.Replace((DiagramGroup)diagram.Find("a")! with { Label = "new" });
        }

        diagram.SetParent(["a"], "b", Skip);
        diagram.Undo();

        Assert.Equal([("b", null, null), ("a", "b", null)], diagram.Snapshot.Groups.Select(static x => (x.Id, x.ParentId, x.Label)));
    }

    [Fact]
    public void AStepThatOnlyChangedARouteIsKeptWhileTheLinkStillHasIt()
    {
        ImmutableArray<DiagramPoint> way = [new(100, 25), new(120, 25), new(120, -100), new(780, -100), new(780, 25), new(800, 25)];
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 800, 0));
        diagram.Add(Node("c", 400, 400));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.ClearHistory();
        diagram.Replace((DiagramLink)diagram.Find("ab")! with { Route = way });

        diagram.Replace((DiagramNode)diagram.Find("c")! with { Label = "new" }, Skip);
        diagram.Undo();
        Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(800, 25)], ((DiagramLink)diagram.Find("ab")!).Route);
        diagram.Redo();
        Assert.Equal(way, ((DiagramLink)diagram.Find("ab")!).Route);

        diagram.Move(["c"], new DiagramPoint(0, -400), Skip);
        diagram.Undo();
        var link = (DiagramLink)diagram.Find("ab")!;
        Assert.Equal((DiagramRouteState.Routed, false), (link.RouteState, OrthogonalRouter.Crosses(link.Route, new DiagramRect(400, 0, 100, 50))));
        Assert.DoesNotContain(new DiagramPoint(120, -100), link.Route);

        diagram.Redo();
        diagram.Move(["b"], new DiagramPoint(0, 50), Skip);
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public void AStepWithOtherChangesIsDroppedWhenOnlyTheRouteOfALinkIsLeftOfIt()
    {
        ImmutableArray<DiagramPoint> way = [new(100, 25), new(120, 25), new(120, -100), new(780, -100), new(780, 25), new(800, 25)];
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 800, 0));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "new" });
            diagram.Replace((DiagramLink)diagram.Find("ab")! with { Route = way });
        }

        diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "newer" }, Skip);

        Assert.False(diagram.CanUndo);
        Assert.Equal(way, ((DiagramLink)diagram.Find("ab")!).Route);
    }

    [Fact]
    public void AFormerRouteIsLeftOutWhenTheLinkHasAnotherFormNow()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0, type: "service"));
        diagram.Add(Node("b", 400, 200, type: "service"));
        diagram.Add(Node("c", 0, 0, type: "service"));
        diagram.Connect(Link("form", "a", "b", "out", "in"));
        diagram.Connect(Link("type", "c", "b", "out", "in", "line"));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.Move(["b"], new DiagramPoint(0, 100));
            diagram.Replace((DiagramLink)diagram.Find("type")! with { Type = "arrow" });
        }

        diagram.Replace((DiagramLink)diagram.Find("form")! with { Look = new DiagramLinkLook { Form = DiagramLineForm.Straight } }, Skip);
        diagram.Undo();

        Assert.All(diagram.Snapshot.Links, static x => Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(400, 225)], x.Route));

        diagram.Redo();
        diagram.Move(["b"], new DiagramPoint(0, 50), Skip);
        diagram.Undo();

        Assert.All(diagram.Snapshot.Links, static x => Assert.Equal([new DiagramPoint(100, 25), new DiagramPoint(400, 375)], x.Route));
    }

    [Fact]
    public void ALinkIsNotTouchedWhenItsEndStaysWhereASkippedChangePutIt()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 200));
        diagram.Connect(Link("ab", "a", "b"));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.Move(["b"], new DiagramPoint(0, 100));
            diagram.Replace((DiagramNode)diagram.Find("a")! with { Label = "new" });
        }

        diagram.Move(["b"], new DiagramPoint(0, 50), Skip);
        var changed = new List<DiagramChangedEventArgs>();
        diagram.Changed += (_, e) => changed.Add(e);

        diagram.Undo();

        Assert.Equal(["a"], Assert.Single(changed).Updated);
        Assert.Equal(350, ((DiagramNode)diagram.Find("b")!).Bounds.Y);
    }

    [Fact]
    public void ADeletedElementGoesBackBehindTheElementThatWasBeforeIt()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 200, 0));
        diagram.Add(Node("c", 400, 0));
        diagram.Add(Node("d", 600, 0));
        diagram.ClearHistory();
        diagram.Delete(["b", "d"]);
        diagram.Add(Node("e", 0, 200), Skip);

        diagram.Undo();

        Assert.Equal(["a", "b", "c", "d", "e"], diagram.Snapshot.Nodes.Select(static x => x.Id));
        diagram.Redo();
        Assert.Equal(["a", "c", "e"], diagram.Snapshot.Nodes.Select(static x => x.Id));
    }

    [Fact]
    public void AChangeThatLeavesNothingDifferentIsNotRecorded()
    {
        var schema = Schema with { GroupTypes = [.. Schema.GroupTypes, new DiagramGroupType { Name = "stack", Sizing = DiagramSizing.Content, Arrangement = new DiagramStackLayout() }] };
        var diagram = new Diagram(schema);
        diagram.Add(Group("g", 0, 0, 200, 200) with { Type = "stack" });
        diagram.Add(Node("a", 20, 40, "g"));
        diagram.Add(Node("b", 20, 120, "g"));
        diagram.ClearHistory();
        diagram.Add(Node("c", 600, 0));
        diagram.Undo();
        var changes = 0;
        diagram.Changed += (_, _) => changes++;

        diagram.Move(["a"], new DiagramPoint(3, 0));

        Assert.Equal((1, 20, false, true), (changes, X(diagram, "a"), diagram.CanUndo, diagram.CanRedo));
        diagram.Add(Node("d", 600, 0));
        diagram.Delete(["d"], Merge);
        Assert.False(diagram.CanUndo);
    }

    [Fact]
    public void AnIdThatAnotherKindOfElementTakesOverIsUndone()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("a", 0, 0));
        diagram.Add(Node("b", 400, 0));
        diagram.Add(Node("x", 200, 0));
        diagram.ClearHistory();
        using (diagram.BeginUpdate())
        {
            diagram.Delete(["x"]);
            diagram.Connect(Link("x", "a", "b"));
        }

        diagram.Undo();

        Assert.IsType<DiagramNode>(diagram.Find("x"));
        Assert.Equal((3, 0), (diagram.Snapshot.Nodes.Length, diagram.Snapshot.Links.Length));
        diagram.Redo();
        Assert.IsType<DiagramLink>(diagram.Find("x"));
        Assert.Equal((2, 1), (diagram.Snapshot.Nodes.Length, diagram.Snapshot.Links.Length));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void EveryStepOfALongHistoryComesBackExactly(int seed, bool hand)
    {
        var changes = new RandomChanges(seed, hand: hand);
        var diagram = changes.Diagram;
        changes.Apply(40, null);
        diagram.ClearHistory();
        diagram.UndoLimit = 1000;
        var states = new List<DiagramSnapshot> { diagram.Snapshot };
        for (var i = 0; i < 100; i++)
        {
            changes.Apply(1, null);
            if (!SnapshotContent.Same(states[^1], diagram.Snapshot))
            {
                states.Add(diagram.Snapshot);
            }
        }

        for (var i = states.Count - 2; i >= 0; i--)
        {
            diagram.Undo();
            AssertSame(states[i], diagram.Snapshot);
        }

        Assert.False(diagram.CanUndo);
        foreach (var state in states.Skip(1))
        {
            diagram.Redo();
            AssertSame(state, diagram.Snapshot);
        }

        Assert.False(diagram.CanRedo);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void UndoAfterSkippedChangesKeepsADiagramThatCanBeLoaded(int seed)
    {
        var changes = new RandomChanges(seed);
        var diagram = changes.Diagram;
        for (var i = 0; i < 200; i++)
        {
            changes.Apply(1, i % 3 == 0 ? Skip : null);
            if (i % 4 == 0)
            {
                diagram.Undo();
            }

            if (i % 7 == 0)
            {
                diagram.Redo();
            }

            var loaded = new Diagram(diagram.Schema);
            Assert.Empty(loaded.LoadJson(diagram.ToJson()));
            Assert.Equal(diagram.Snapshot.Elements.Keys.Order(StringComparer.Ordinal), loaded.Snapshot.Elements.Keys.Order(StringComparer.Ordinal));
            Assert.Equal(diagram.Snapshot.Groups.Select(static x => x.ParentId), diagram.Snapshot.Groups.Select(x => ((DiagramGroup)loaded.Find(x.Id)!).ParentId));
            Assert.Equal(diagram.Snapshot.Nodes.Select(static x => x.ParentId), diagram.Snapshot.Nodes.Select(x => ((DiagramNode)loaded.Find(x.Id)!).ParentId));
            Assert.True(loaded.Snapshot.TreesOf(diagram.Index).SameHidden(diagram.Snapshot.TreesOf(diagram.Index)));
        }
    }

    private static void AssertSame(DiagramSnapshot expected, DiagramSnapshot actual)
    {
        Assert.Equal(expected.Nodes.Select(static x => x.Id), actual.Nodes.Select(static x => x.Id));
        Assert.Equal(expected.Groups.Select(static x => x.Id), actual.Groups.Select(static x => x.Id));
        Assert.Equal(expected.Links.Select(static x => x.Id), actual.Links.Select(static x => x.Id));
        Assert.True(SnapshotContent.Same(expected, actual));
    }

    private static DiagramGroup Overlay(string id, params string[] members) =>
        new() { Id = id, Type = "scaling", Kind = DiagramGroupKind.Overlay, MemberIds = [.. members] };

    private static double X(Diagram diagram, string id) => ((DiagramBox)diagram.Find(id)!).Bounds.X;
}
