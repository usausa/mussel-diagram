namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

public sealed class SizeCorrectionTests
{
    private static readonly DiagramSchema Schema = new() { NodeTypes = [new DiagramNodeType { Name = "icon" }] };

    private readonly SizeCorrections corrections = new();

    [Fact]
    public void TheSameCorrectionIsMadeOnceForEachSlot()
    {
        Assert.True(Add("label", 10, 60));
        Assert.True(Add("note", 10, 30));

        Assert.False(Add("label", 10, 60));
        Assert.False(Add("note", 10, 30));
    }

    [Fact]
    public void CorrectionsToTheSameSizeAreRememberedUntilAnotherSizeIsMeasured()
    {
        Assert.True(Add("label", 10, 60));
        Assert.True(Add("label", 64, 60));

        Assert.False(Add("label", 10, 60));
        Assert.False(Add("label", 64, 60));
        Assert.True(Add("label", 60, 70));
        Assert.True(Add("label", 10, 60));
    }

    [Fact]
    public void ElementsThatAreGoneAreNotCorrected()
    {
        var diagram = new Diagram(Schema);

        Assert.False(corrections.Add(new MeasuredSize("a", "label", new DiagramSize(60, 15)), diagram.Snapshot));
    }

    private bool Add(string slot, double saved, double measured)
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "icon", Bounds = new DiagramRect(0, 0, 48, 48), LabelSizes = ImmutableDictionary<string, DiagramSize>.Empty.Add(slot, new DiagramSize(saved, 15)) });
        return corrections.Add(new MeasuredSize("a", slot, new DiagramSize(measured, 15)), diagram.Snapshot);
    }
}
