namespace MusselDiagram;

using System.Globalization;

using MusselDiagram.Internal;

using static MusselDiagram.TestDiagrams;

public sealed class LineJumpTests
{
    private static readonly DiagramSchema JumpSchema = Schema with
    {
        GroupTypes = [new DiagramGroupType { Name = "vpc", Collapsible = true }],
        LinkTypes =
        [
            new DiagramLinkType { Name = "plain", TargetMarker = DiagramMarker.None },
            new DiagramLinkType { Name = "arc", TargetMarker = DiagramMarker.None, Jump = DiagramLineJump.Arc },
            new DiagramLinkType { Name = "gap", TargetMarker = DiagramMarker.None, Jump = DiagramLineJump.Gap },
            new DiagramLinkType { Name = "round", TargetMarker = DiagramMarker.None, Jump = DiagramLineJump.Arc, CornerRadius = 10 },
            new DiagramLinkType { Name = "marked", SourceMarker = DiagramMarker.Diamond, Jump = DiagramLineJump.Arc },
            new DiagramLinkType { Name = "both", Jump = DiagramLineJump.Arc, CornerRadius = 10 }
        ],
        DefaultLinkType = "plain"
    };

    [Theory]
    [InlineData("0,0 200,0", "100,-50 100,50", "arc", "M0,0L95,0A5,5 0 0 1 105,0L200,0")]
    [InlineData("0,0 200,0", "100,50 100,-50", "arc", "M0,0L95,0A5,5 0 0 1 105,0L200,0")]
    [InlineData("200,0 0,0", "100,-50 100,50", "arc", "M200,0L105,0A5,5 0 0 0 95,0L0,0")]
    [InlineData("0,0 200,150", "100,0 100,150", "arc", "M0,0L96,72A5,5 0 0 1 104,78L200,150")]
    [InlineData("200,150 0,0", "100,0 100,150", "arc", "M200,150L104,78A5,5 0 0 0 96,72L0,0")]
    [InlineData("0,150 200,0", "100,0 100,150", "arc", "M0,150L96,78A5,5 0 0 1 104,72L200,0")]
    [InlineData("0,100 150,100", "0,0 150,200", "arc", "M0,100L70,100A5,5 0 0 1 80,100L150,100")]
    [InlineData("0,0 200,0", "100,-50 100,50", "gap", "M0,0L95,0M105,0L200,0")]
    [InlineData("200,0 0,0", "100,-50 100,50", "gap", "M200,0L105,0M95,0L0,0")]
    [InlineData("0,0 200,150", "100,0 100,150", "gap", "M0,0L96,72M104,78L200,150")]
    public void TheMoreHorizontalLineJumpsWhateverTheOtherOneIs(string route, string other, string type, string expected)
    {
        foreach (var otherType in new[] { "plain", "arc", "gap" })
        {
            var diagram = new Diagram(JumpSchema);
            Draw(diagram, "under", other, otherType);
            Draw(diagram, "over", route, type);
            Draw(diagram, "above", other, otherType);

            Assert.Equal(expected, PathOf(diagram, "over"));
            Assert.Equal(PlainPath(other), PathOf(diagram, "under"));
            Assert.Equal(PlainPath(other), PathOf(diagram, "above"));
        }
    }

    [Fact]
    public void ALineWithoutJumpsKeepsItsShape()
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "vertical", "100,-50 100,50");
        Draw(diagram, "horizontal", "0,0 200,0", "plain");
        Draw(diagram, "other", "150,-50 150,50");

        Assert.Equal("M0,0L200,0", PathOf(diagram, "horizontal"));
        Assert.Null(diagram.JumpPathOf(diagram.Snapshot, LinkOf(diagram, "horizontal")));
        Assert.Null(diagram.JumpPathOf(diagram.Snapshot, LinkOf(diagram, "vertical")));
    }

    [Fact]
    public void ALinkJumpsByItsOwnLookWhenNoTypeDoes()
    {
        var diagram = new Diagram(JumpSchema with { LinkTypes = [JumpSchema.LinkTypes[0]] });
        Draw(diagram, "vertical", "100,-50 100,50", "plain");
        Draw(diagram, "horizontal", "0,0 200,0", "plain");
        var plain = LinkOf(diagram, "horizontal");
        Assert.Equal("M0,0L200,0", PathOf(diagram, "horizontal"));

        diagram.Replace(plain with { Look = plain.Look! with { Jump = DiagramLineJump.Arc } });
        Assert.Equal("M0,0L95,0A5,5 0 0 1 105,0L200,0", PathOf(diagram, "horizontal"));
        diagram.Replace(plain);
        Assert.Equal("M0,0L200,0", PathOf(diagram, "horizontal"));
    }

    [Fact]
    public void ALineLeaningAHairJumpsOverAVerticalLineInFront()
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "leaning", "100,0 101,30000");
        Draw(diagram, "vertical", "100.5,0 100.5,30000");

        Assert.Equal("M100,0L100.5,14995A5,5 0 0 1 100.5,15005L101,30000", PathOf(diagram, "leaning"));
        Assert.Equal("M100.5,0L100.5,30000", PathOf(diagram, "vertical"));
    }

    [Fact]
    public void TheLineInFrontJumpsWhenBothAreEquallySteep()
    {
        const string down = "M0,0L46.46,46.46A5,5 0 0 1 53.54,53.54L100,100";
        const string up = "M0,100L46.46,53.54A5,5 0 0 1 53.54,46.46L100,0";
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "down", "0,0 100,100");
        Draw(diagram, "up", "0,100 100,0");
        Draw(diagram, "far", "0,300 100,300");
        Draw(diagram, "farther", "0,400 100,400");
        Draw(diagram, "farthest", "0,500 100,500");

        Assert.Equal(("M0,0L100,100", up), (PathOf(diagram, "down"), PathOf(diagram, "up")));
        diagram.BringToFront(["down"]);
        Assert.Equal((down, "M0,100L100,0"), (PathOf(diagram, "down"), PathOf(diagram, "up")));
        diagram.SendToBack(["down"]);
        Assert.Equal(("M0,0L100,100", up), (PathOf(diagram, "down"), PathOf(diagram, "up")));
        diagram.Replace(LinkOf(diagram, "up") with { Type = "plain" });
        Assert.Equal(("M0,0L100,100", "M0,100L100,0"), (PathOf(diagram, "down"), PathOf(diagram, "up")));
        diagram.BringToFront(["down"]);
        Assert.Equal((down, "M0,100L100,0"), (PathOf(diagram, "down"), PathOf(diagram, "up")));
        diagram.Delete(["up"]);
        Assert.Equal("M0,0L100,100", PathOf(diagram, "down"));
    }

    [Theory]
    [InlineData("0,0 200,0", "arc", "5,-50 5,50", "plain", true)]
    [InlineData("0,0 200,0", "arc", "4.9,-50 4.9,50", "plain", false)]
    [InlineData("0,0 200,0", "arc", "195,-50 195,50", "plain", true)]
    [InlineData("0,0 200,0", "arc", "195.1,-50 195.1,50", "plain", false)]
    [InlineData("0,0 200,0", "arc", "100,-5 100,50", "plain", true)]
    [InlineData("0,0 200,0", "arc", "100,-4.9 100,50", "plain", false)]
    [InlineData("0,0 200,0", "arc", "100,-50 100,5", "plain", true)]
    [InlineData("0,0 200,0", "arc", "100,-50 100,4.9", "plain", false)]
    [InlineData("0,0 200,0 200,100", "arc", "195,-50 195,50", "plain", true)]
    [InlineData("0,0 200,0 200,100", "arc", "195.1,-50 195.1,50", "plain", false)]
    [InlineData("0,-100 0,0 200,0", "arc", "5,-50 5,50", "plain", true)]
    [InlineData("0,-100 0,0 200,0", "arc", "4.9,-50 4.9,50", "plain", false)]
    [InlineData("0,0 200,0", "arc", "100,-50 100,5 300,5", "plain", true)]
    [InlineData("0,0 200,0", "arc", "100,-50 100,4.9 300,4.9", "plain", false)]
    [InlineData("0,0 200,0", "arc", "300,-5 100,-5 100,50", "plain", true)]
    [InlineData("0,0 200,0", "arc", "300,-4.9 100,-4.9 100,50", "plain", false)]
    [InlineData("0,0 200,0", "marked", "15,-50 15,50", "plain", true)]
    [InlineData("0,0 200,0", "marked", "14.9,-50 14.9,50", "plain", false)]
    [InlineData("0,0 200,0", "marked", "185,-50 185,50", "plain", true)]
    [InlineData("0,0 200,0", "marked", "185.1,-50 185.1,50", "plain", false)]
    [InlineData("0,0 200,0", "arc", "100,-15 100,50", "marked", true)]
    [InlineData("0,0 200,0", "arc", "100,-14.9 100,50", "marked", false)]
    [InlineData("0,0 200,0", "arc", "100,-50 100,15", "marked", true)]
    [InlineData("0,0 200,0", "arc", "100,-50 100,14.9", "marked", false)]
    [InlineData("0,0 200,0 200,100", "round", "185,-50 185,50", "plain", true)]
    [InlineData("0,0 200,0 200,100", "round", "185.1,-50 185.1,50", "plain", false)]
    [InlineData("0,-100 0,0 200,0", "round", "15,-50 15,50", "plain", true)]
    [InlineData("0,-100 0,0 200,0", "round", "14.9,-50 14.9,50", "plain", false)]
    [InlineData("0,0 200,0", "arc", "100,-50 100,15 300,15", "round", true)]
    [InlineData("0,0 200,0", "arc", "100,-50 100,14.9 300,14.9", "round", false)]
    [InlineData("0,0 200,0 200,12", "round", "189,-50 189,50", "plain", true)]
    [InlineData("0,0 200,0 200,12", "round", "189.1,-50 189.1,50", "plain", false)]
    [InlineData("0,0 200,0 200,22", "both", "189,-50 189,50", "plain", true)]
    [InlineData("0,0 200,0 200,22", "both", "189.1,-50 189.1,50", "plain", false)]
    public void ACrossingTooCloseToAnEndOrABendIsNotJumped(string route, string type, string other, string otherType, bool expected)
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "over", route, type);
        Draw(diagram, "under", other, otherType);

        Assert.Equal(expected, diagram.JumpPathOf(diagram.Snapshot, LinkOf(diagram, "over")) is not null);
        Assert.Equal(expected, PathOf(diagram, "over").Contains('A', StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("0,0 300,0", "arc", "100 109", "M0,0L95,0A5,5 0 0 1 100,-5L109,-5A5,5 0 0 1 114,0L300,0")]
    [InlineData("0,0 300,0", "arc", "109 100", "M0,0L95,0A5,5 0 0 1 100,-5L109,-5A5,5 0 0 1 114,0L300,0")]
    [InlineData("0,0 300,0", "arc", "100 110", "M0,0L95,0A5,5 0 0 1 105,0L105,0A5,5 0 0 1 115,0L300,0")]
    [InlineData("0,0 300,0", "arc", "100 100", "M0,0L95,0A5,5 0 0 1 105,0L300,0")]
    [InlineData("0,0 300,0", "arc", "116 100 108", "M0,0L95,0A5,5 0 0 1 100,-5L116,-5A5,5 0 0 1 121,0L300,0")]
    [InlineData("0,0 300,0", "arc", "100 109 200", "M0,0L95,0A5,5 0 0 1 100,-5L109,-5A5,5 0 0 1 114,0L195,0A5,5 0 0 1 205,0L300,0")]
    [InlineData("300,0 0,0", "arc", "100 109", "M300,0L114,0A5,5 0 0 0 109,-5L100,-5A5,5 0 0 0 95,0L0,0")]
    [InlineData("0,0 300,0", "gap", "100 109", "M0,0L95,0M114,0L300,0")]
    [InlineData("0,0 300,0", "gap", "100 110", "M0,0L95,0M105,0L105,0M115,0L300,0")]
    [InlineData("0,0 100,0 100,10 300,10", "arc", "50 60 200", "M0,0L45,0A5,5 0 0 1 55,0L55,0A5,5 0 0 1 65,0L100,0L100,10L195,10A5,5 0 0 1 205,10L300,10")]
    public void CrossingsCloserThanTheWidthShareOneJump(string route, string type, string places, string expected)
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "over", route, type);
        foreach (var (i, place) in places.Split(' ').Index())
        {
            Draw(diagram, $"under{i}", $"{place},-50 {place},50", "plain");
        }

        Assert.Equal(expected, PathOf(diagram, "over"));
    }

    [Fact]
    public void AMergedJumpOfASlopedLineIsABridgeBesideIt()
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "over", "0,0 400,300");
        Draw(diagram, "back", "400,400 0,100");
        Draw(diagram, "first", "100,-50 100,350", "plain");
        Draw(diagram, "second", "104,-50 104,350", "plain");

        Assert.Equal("M0,0L96,72A5,5 0 0 1 103,71L107,74A5,5 0 0 1 108,81L400,300", PathOf(diagram, "over"));
        Assert.Equal("M400,400L108,181A5,5 0 0 0 107,174L103,171A5,5 0 0 0 96,172L0,100", PathOf(diagram, "back"));
    }

    [Fact]
    public void CurvedLinesNeitherJumpNorAreJumped()
    {
        var curved = new DiagramLinkLook { Form = DiagramLineForm.Curved };
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "over", "0,0 200,0");
        Draw(diagram, "curve", "100,-50 100,50");
        Draw(diagram, "vertical", "150,-50 150,50");
        Draw(diagram, "wave", "0,20 200,20");
        Assert.Contains("A", PathOf(diagram, "wave"), StringComparison.Ordinal);

        diagram.Replace(LinkOf(diagram, "curve") with { Look = curved });
        diagram.Replace(LinkOf(diagram, "wave") with { Look = curved });

        Assert.Equal("M0,0L145,0A5,5 0 0 1 155,0L200,0", PathOf(diagram, "over"));
        Assert.StartsWith("M100,-50C", PathOf(diagram, "curve"), StringComparison.Ordinal);
        Assert.StartsWith("M0,20C", PathOf(diagram, "wave"), StringComparison.Ordinal);
        Assert.Null(diagram.JumpPathOf(diagram.Snapshot, LinkOf(diagram, "wave")));
    }

    [Fact]
    public void ALineDoesNotJumpOverItselfOrAParallelLine()
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "knot", "0,0 200,0 200,100 100,100 100,-50");
        Draw(diagram, "first", "0,300 200,300");
        Draw(diagram, "second", "50,300 150,300");
        Draw(diagram, "third", "0,400 200,440");
        Draw(diagram, "fourth", "0,410 200,450");

        foreach (var link in diagram.Snapshot.Links)
        {
            Assert.Null(diagram.JumpPathOf(diagram.Snapshot, link));
        }
    }

    [Fact]
    public void TheLookOfTheLinkComesBeforeTheType()
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "under", "100,-50 100,50", "plain");
        Draw(diagram, "arc", "0,0 200,0");
        Draw(diagram, "plain", "0,20 200,20", "plain");

        diagram.Replace(LinkOf(diagram, "arc") with { Look = new DiagramLinkLook { Jump = DiagramLineJump.Gap } });
        diagram.Replace(LinkOf(diagram, "plain") with { Look = new DiagramLinkLook { Jump = DiagramLineJump.Arc } });
        Assert.Equal("M0,0L95,0M105,0L200,0", PathOf(diagram, "arc"));
        Assert.Equal("M0,20L95,20A5,5 0 0 1 105,20L200,20", PathOf(diagram, "plain"));
        diagram.Replace(LinkOf(diagram, "arc") with { Look = new DiagramLinkLook { Jump = DiagramLineJump.None } });
        diagram.Replace(LinkOf(diagram, "plain") with { Look = null });
        Assert.Equal("M0,0L200,0", PathOf(diagram, "arc"));
        Assert.Equal("M0,20L200,20", PathOf(diagram, "plain"));
        diagram.Replace(LinkOf(diagram, "arc") with { Look = null });
        Assert.Equal("M0,0L95,0A5,5 0 0 1 105,0L200,0", PathOf(diagram, "arc"));
    }

    [Fact]
    public void OnlyThePathOfTheGeometryHasTheJumps()
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "over", "0,0 200,0 200,100");
        var before = diagram.GetLinkGeometry("over")!;

        Draw(diagram, "under", "100,-50 100,50");

        var after = diagram.GetLinkGeometry("over")!;
        Assert.Equal("M0,0L200,0L200,100", before.Path);
        Assert.Equal("M0,0L95,0A5,5 0 0 1 105,0L200,0L200,100", after.Path);
        Assert.Equal(before with { Path = after.Path }, after);
    }

    [Fact]
    public void AnotherSchemaDrawsTheJumpsAgain()
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "over", "0,0 200,0");
        Draw(diagram, "under", "100,-50 100,50");
        Assert.Equal("M0,0L95,0A5,5 0 0 1 105,0L200,0", PathOf(diagram, "over"));

        diagram.Schema = JumpSchema with { LinkTypes = [.. JumpSchema.LinkTypes.Select(static x => x.Name == "arc" ? x with { Jump = DiagramLineJump.Gap } : x)] };
        Assert.Equal("M0,0L95,0M105,0L200,0", PathOf(diagram, "over"));

        diagram.Replace(LinkOf(diagram, "over") with { Look = null });
        diagram.Schema = JumpSchema with { LinkTypes = [.. JumpSchema.LinkTypes.Select(static x => x.Name == "arc" ? x with { Form = DiagramLineForm.Curved } : x)] };
        Assert.Null(diagram.JumpPathOf(diagram.Snapshot, LinkOf(diagram, "over")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(500000000000)]
    public void OnlyTheLinesWhoseCrossingsChangeAreDrawnAgain(double far)
    {
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "over", $"{0 - far},0 {400 + far},0");
        Draw(diagram, "other", "0,100 400,100");
        Draw(diagram, "under", $"100,{0 - far - 50} 100,50", "plain");
        Draw(diagram, "below", "200,50 200,150", "plain");
        Draw(diagram, "aside", "300,200 300,300", "plain");
        string Over(string jumps) => $"M{0 - far},0{jumps}L{400 + far},0";
        string? Held(string id) => diagram.JumpPathOf(diagram.Snapshot, LinkOf(diagram, id));
        var (over, other) = (Held("over"), Held("other"));
        Assert.Equal((Over("L95,0A5,5 0 0 1 105,0"), "M0,100L195,100A5,5 0 0 1 205,100L400,100"), (over, other));

        diagram.Move(["under-source", "under-target"], new DiagramPoint(50, 0));
        Assert.Equal(Over("L145,0A5,5 0 0 1 155,0"), Held("over"));
        Assert.Same(other, Held("other"));
        over = Held("over");
        diagram.Move(["below-source", "below-target"], new DiagramPoint(20, 0));
        Assert.Same(over, Held("over"));
        Assert.Equal("M0,100L215,100A5,5 0 0 1 225,100L400,100", Held("other"));
        other = Held("other");
        diagram.Move(["aside-source", "aside-target"], new DiagramPoint(0, -140));
        Assert.Same(over, Held("over"));
        Assert.Equal("M0,100L215,100A5,5 0 0 1 225,100L295,100A5,5 0 0 1 305,100L400,100", Held("other"));
        diagram.Undo();
        Assert.Equal(other, Held("other"));
        diagram.Delete(["under"]);
        Assert.Null(Held("over"));
        diagram.Undo();
        Assert.Equal(over, Held("over"));
        diagram.Move(["over-source", "over-target"], new DiagramPoint(0, 100));
        Assert.Equal(Over("L215,100A5,5 0 0 1 225,100").Replace(",0", ",100", StringComparison.Ordinal), Held("over"));
        Assert.Equal(other, Held("other"));
        diagram.Delete(["over", "other", "under", "below", "aside"]);
        diagram.Undo();
        Assert.Equal(other, Held("other"));
    }

    [Fact]
    public void AVeryLongLineIsJumpedWhereItIsNow()
    {
        const double far = 500000000000;
        var diagram = new Diagram(JumpSchema);
        Draw(diagram, "over", "0,0 400,0");
        Draw(diagram, "long", $"100,{0 - far} 100,{far}", "plain");
        foreach (var i in Enumerable.Range(1, 8))
        {
            Draw(diagram, $"far{i}", $"0,{i * 100} 80,{i * 100}");
        }

        Assert.Equal("M0,0L95,0A5,5 0 0 1 105,0L400,0", PathOf(diagram, "over"));
        diagram.Move(["long-source", "long-target"], new DiagramPoint(100, 0));
        Assert.Equal("M0,0L195,0A5,5 0 0 1 205,0L400,0", PathOf(diagram, "over"));
        diagram.Move(["long-source", "long-target", .. Enumerable.Range(1, 8).SelectMany(static x => new[] { $"far{x}-source", $"far{x}-target" })], new DiagramPoint(100, 0));
        Assert.Equal("M0,0L295,0A5,5 0 0 1 305,0L400,0", PathOf(diagram, "over"));
        diagram.Delete(["long"]);
        Assert.Equal("M0,0L400,0", PathOf(diagram, "over"));
    }

    [Fact]
    public void LinesInsideAFoldedGroupJumpOnlyOverEachOther()
    {
        var diagram = new Diagram(JumpSchema);
        diagram.Add(Group("g", 0, -100, 400, 200));
        Draw(diagram, "over", "-50,0 450,0");
        Draw(diagram, "under", "100,-50 100,50", "plain");
        Draw(diagram, "inside", "80,20 220,20");
        Draw(diagram, "half", "200,-50 200,300", "plain");
        diagram.SetParent(["under-source", "under-target", "inside-source", "inside-target", "half-source"], "g");
        Assert.Equal("M-50,0L95,0A5,5 0 0 1 105,0L195,0A5,5 0 0 1 205,0L450,0", PathOf(diagram, "over"));
        Assert.NotNull(diagram.JumpPathOf(diagram.Snapshot, LinkOf(diagram, "inside")));

        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = true });

        Assert.Equal("200,-70 200,300", Text(LinkOf(diagram, "half").Route));
        Assert.Equal("M-50,0L195,0A5,5 0 0 1 205,0L450,0", PathOf(diagram, "over"));
        Assert.Equal("M80,20L95,20A5,5 0 0 1 105,20L220,20", PathOf(diagram, "inside"));
        diagram.Replace((DiagramGroup)diagram.Find("g")! with { Collapsed = false });
        Assert.Equal("M-50,0L95,0A5,5 0 0 1 105,0L195,0A5,5 0 0 1 205,0L450,0", PathOf(diagram, "over"));
        Assert.NotNull(diagram.JumpPathOf(diagram.Snapshot, LinkOf(diagram, "inside")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    public void JumpsStayWholeWhileTheDiagramChanges(int first)
    {
        var count = 0;
        for (var seed = first; seed < first + 25; seed++)
        {
            var changes = new RandomChanges(seed, seed % 2 == 0, true);
            var diagram = changes.Diagram;
            var (radius, form) = ((seed % 3) * 6, seed % 4 == 0 ? DiagramLineForm.Straight : DiagramLineForm.Curved);
            diagram.Schema = diagram.Schema with
            {
                LinkTypes =
                [
                    .. diagram.Schema.LinkTypes.Select(x => x.Name switch
                    {
                        "arrow" => x with { Jump = DiagramLineJump.Arc, CornerRadius = radius },
                        "line" => x with { Jump = DiagramLineJump.Gap, SourceMarker = DiagramMarker.Circle },
                        _ => x with { Jump = DiagramLineJump.Arc, Form = form }
                    })
                ]
            };
            changes.Apply(60, null);
            for (var i = 0; i < 60; i++)
            {
                changes.Apply(1, null);
                if (i % 7 == 0)
                {
                    diagram.Undo();
                }

                if (i % 11 == 0)
                {
                    diagram.Redo();
                }

                if (i % 5 == 3)
                {
                    continue;
                }

                count += AssertJumps(diagram, i, $"seed {seed}");
            }
        }

        Assert.True(count > 100, $"{count}");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(2000)]
    [InlineData(3000)]
    public void EveryCrossingOfManyLinesIsFound(int first)
    {
        string[] types = ["plain", "arc", "gap", "round", "marked", "both"];
        var count = 0;
        for (var seed = first; seed < first + 5; seed++)
        {
            var state = (uint)seed + 1;
            var diagram = new Diagram(JumpSchema);
            for (var i = 0; i < 20; i++)
            {
                diagram.Add(Node($"n{i}", 0, 0) with { Bounds = new DiagramRect(Next(50) * 10, Next(50) * 10, 20, 20) });
            }

            for (var i = 0; i < 90; i++)
            {
                var links = diagram.Snapshot.Links;
                var (node, other) = (Next(20), Next(19));
                switch (links.Length < 25 ? 0 : Next(8))
                {
                    case 0:
                    case 1:
                        diagram.Connect(Link($"l{i}", $"n{node}", $"n{(node + other + 1) % 20}", type: types[Next(types.Length)]) with { Look = Next(3) == 0 ? null : new DiagramLinkLook { Form = DiagramLineForm.Straight } });
                        break;
                    case 2:
                        diagram.Delete([links[Next(links.Length)].Id]);
                        break;
                    case 3:
                        diagram.BringToFront([links[Next(links.Length)].Id]);
                        break;
                    case 4:
                        diagram.Replace(links[Next(links.Length)] with { Type = types[Next(types.Length)] });
                        break;
                    case 5:
                        diagram.Undo();
                        break;
                    default:
                        diagram.Move([$"n{node}"], new DiagramPoint((Next(9) - 4) * 10, (Next(9) - 4) * 10));
                        break;
                }

                count += AssertJumps(diagram, i, $"seed {seed}");
            }

            int Next(int limit)
            {
                state = (state * 1664525) + 1013904223;
                return (int)(state >> 16) % limit;
            }
        }

        Assert.True(count > 2000, $"{count}");
    }

    private static void Draw(Diagram diagram, string id, string route, string type = "arc")
    {
        var points = Points(route);
        diagram.Add(EndOf($"{id}-source", points[0], points[1]));
        diagram.Add(EndOf($"{id}-target", points[^1], points[^2]));
        diagram.Connect(Link(id, $"{id}-source", $"{id}-target", type: type) with
        {
            Look = points.Length > 2 ? null : new DiagramLinkLook { Form = DiagramLineForm.Straight },
            Route = points.Length > 2 ? points : [],
            RouteState = points.Length > 2 ? DiagramRouteState.Manual : default
        });
        Assert.Equal(route, Text(LinkOf(diagram, id).Route));
    }

    private static DiagramNode EndOf(string id, DiagramPoint end, DiagramPoint next)
    {
        var (dx, dy) = (end.X - next.X, end.Y - next.Y);
        var step = 10 / Math.Max(Math.Abs(dx), Math.Abs(dy));
        return Node(id, 0, 0) with { Bounds = new DiagramRect(end.X + (dx * step) - 10, end.Y + (dy * step) - 10, 20, 20) };
    }

    private static int AssertJumps(Diagram diagram, int round, string message)
    {
        var count = 0;
        var links = diagram.Snapshot.Links;
        var expected = Expected(diagram);
        for (var i = 0; i < links.Length; i++)
        {
            if ((i + round) % 3 != 0)
            {
                var path = diagram.JumpPathOf(diagram.Snapshot, links[i]);
                Assert.True(IsSame(path, expected[i]), $"Round {round} of {message}, link {links[i].Id}: {path} | {expected[i]}");
                count += path is null ? 0 : 1;
            }
        }

        return count;

        static bool IsSame(string? path, string? expected) =>
            (path is null) || (expected is null)
                ? path == expected
                : (FormOf(path) == FormOf(expected)) && NumbersOf(path).Zip(NumbersOf(expected)).All(static x => Math.Abs(x.First - x.Second) < 0.015);

        static string FormOf(string path) => String.Concat(path.Where(static x => Char.IsLetter(x) || (x is ',' or ' ')));

        static IEnumerable<double> NumbersOf(string path) =>
            path.Split(['M', 'L', 'Q', 'A', ',', ' '], StringSplitOptions.RemoveEmptyEntries).Select(static x => Double.Parse(x, CultureInfo.InvariantCulture));
    }

    private static string?[] Expected(Diagram diagram)
    {
        var links = diagram.Snapshot.Links;
        var lines = links.Select(x => LinesOf(diagram, x).ToArray()).ToArray();
        var folds = links.Select(x => diagram.Snapshot.TreesOf(diagram.Index).FoldOf(x.Id)).ToArray();
        var result = new string?[links.Length];
        foreach (var (index, link) in links.Index())
        {
            var (type, look) = (diagram.Index.FindLinkType(link.Type), link.Look);
            var jumps = new List<LinkJump>();
            foreach (var line in LinkRouting.JumpOf(type, look) == DiagramLineJump.None ? [] : lines[index])
            {
                foreach (var place in lines.Index().Where(x => (x.Index != index) && (folds[x.Index] == folds[index])).SelectMany(x => x.Item.Select(y => line.PlaceOver(y, x.Index < index))).OfType<double>().Order())
                {
                    if ((jumps.Count > 0) && (jumps[^1].Segment == line.Segment) && (place + 5 - jumps[^1].End < 9.99))
                    {
                        jumps[^1] = jumps[^1] with { End = place + 5 };
                    }
                    else
                    {
                        jumps.Add(new LinkJump(line.Segment, place - 5, place + 5));
                    }
                }
            }

            var (sourceCut, targetCut) = LinkRouting.Cuts(type);
            result[index] = jumps.Count == 0 ? null : LinkJumps.ToPath(link.Route, sourceCut, targetCut, LinkRouting.RadiusOf(type, look), LinkRouting.JumpOf(type, look), [.. jumps]);
        }

        return result;
    }

    private static IEnumerable<StraightPart> LinesOf(Diagram diagram, DiagramLink link)
    {
        var type = diagram.Index.FindLinkType(link.Type)!;
        if ((LinkRouting.FormOf(type, link.Look) == DiagramLineForm.Curved) || diagram.Snapshot.TreesOf(diagram.Index).IsInClosedBranch(link.Id))
        {
            yield break;
        }

        var lengths = link.Route.Zip(link.Route.Skip(1), Distance).ToArray();
        var before = type.SourceMarker == DiagramMarker.None ? 0d : 10;
        var tip = type.TargetMarker == DiagramMarker.None ? 0d : 10;
        var rooms = lengths.Select((x, i) => Math.Max(x - (i == 0 ? before : 0) - (i == lengths.Length - 1 ? tip : 0), 0)).ToArray();
        for (var i = 0; i < lengths.Length; i++)
        {
            var after = i == lengths.Length - 1 ? tip : Math.Min(type.CornerRadius, Math.Min(rooms[i], rooms[i + 1]) / 2);
            yield return new StraightPart(i, link.Route[i], link.Route[i + 1], before + 4.99, lengths[i] - after - 4.99);
            before = after;
        }
    }

    private static double Distance(DiagramPoint a, DiagramPoint b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static DiagramLink LinkOf(Diagram diagram, string id) => (DiagramLink)diagram.Find(id)!;

    private static string PathOf(Diagram diagram, string id) => diagram.GetLinkGeometry(id)!.Path;

    private static string PlainPath(string route) => $"M{route.Replace(" ", "L", StringComparison.Ordinal)}";

    private sealed record StraightPart(int Segment, DiagramPoint Start, DiagramPoint End, double First, double Last)
    {
        public double? PlaceOver(StraightPart other, bool isInFront)
        {
            var (length, otherLength) = (Distance(Start, End), Distance(other.Start, other.End));
            var lean = (Math.Abs((End.Y - Start.Y) * (other.End.X - other.Start.X)) - Math.Abs((other.End.Y - other.Start.Y) * (End.X - Start.X))) / (length * otherLength);
            var cross = (((End.X - Start.X) * (other.End.Y - other.Start.Y)) - ((End.Y - Start.Y) * (other.End.X - other.Start.X))) / (length * otherLength);
            if ((Math.Abs(cross) <= 1e-9) || (lean > 1e-9) || ((Math.Abs(lean) <= 1e-9) && !isInFront))
            {
                return null;
            }

            var (x, y) = (other.Start.X - Start.X, other.Start.Y - Start.Y);
            var place = ((x * (other.End.Y - other.Start.Y)) - (y * (other.End.X - other.Start.X))) / otherLength / cross;
            var under = ((x * (End.Y - Start.Y)) - (y * (End.X - Start.X))) / length / cross;
            return (place >= First) && (place <= Last) && (under >= other.First) && (under <= other.Last) ? place : null;
        }
    }
}
