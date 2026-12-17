namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

public interface IDiagramLayout
{
    ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken);
}

public interface IDiagramTreeLayout : IDiagramLayout
{
    internal DiagramPoint[] Place(LevelNode[] nodes, LevelNode[] places, int[] parents);
}

public sealed record DiagramLayoutRequest
{
    public ImmutableArray<DiagramLayoutNode> Nodes { get; init; } = [];

    public ImmutableArray<DiagramLayoutLink> Links { get; init; } = [];

    public double GridSize { get; init; }
}

public sealed record DiagramLayoutNode
{
    public required string Id { get; init; }

    public string? Type { get; init; }

    public required DiagramRect Bounds { get; init; }

    public bool IsGroup { get; init; }

    public ImmutableArray<DiagramLayoutPort> Ports { get; init; } = [];

    public ImmutableArray<DiagramLayoutNode> Children { get; init; } = [];

    public DiagramThickness Padding { get; init; }

    public DiagramSize? MinSize { get; init; }

    public IDiagramLayout? Layout { get; init; }
}

public sealed record DiagramLayoutPort
{
    public required string Id { get; init; }

    public required DiagramPoint Position { get; init; }

    public DiagramSide Side { get; init; }
}

public sealed record DiagramLayoutLink
{
    public required string Id { get; init; }

    public string? Type { get; init; }

    public required string Source { get; init; }

    public string? SourcePort { get; init; }

    public required string Target { get; init; }

    public string? TargetPort { get; init; }

    public DiagramSize LabelSize { get; init; }
}

public sealed record DiagramLayoutResult
{
    public ImmutableDictionary<string, DiagramPoint> Positions { get; init; } = [];

    public ImmutableDictionary<string, DiagramSize> Sizes { get; init; } = [];

    public ImmutableDictionary<string, ImmutableArray<DiagramPoint>> Routes { get; init; } = [];

    public string? Error { get; init; }
}

public readonly record struct DiagramArrangeResult(DiagramArrangeOutcome Outcome, string? Error = null);

public sealed record DiagramLayeredLayout : IDiagramLayout, ILevelLayout
{
    public DiagramLayoutDirection Direction { get; init; }

    public double Spacing { get; init; } = 30;

    public double LayerSpacing { get; init; } = 60;

    public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
        LayoutDriver.ArrangeAsync(request, this, cancellationToken);

    ValueTask<LevelPlacement> ILevelLayout.ArrangeLevelAsync(LayoutLevel level, LayoutBudget budget, CancellationToken cancellationToken) =>
        LayeredLayouter.ArrangeAsync(level, new LayoutAxes(Direction), LayoutValues.Positive(Spacing), LayoutValues.Positive(LayerSpacing), budget, cancellationToken);
}

public sealed record DiagramTreeLayout : IDiagramTreeLayout, ILevelLayout
{
    public DiagramLayoutDirection Direction { get; init; }

    public double Spacing { get; init; } = 20;

    public double LevelSpacing { get; init; } = 60;

    public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
        LayoutDriver.ArrangeAsync(request, this, cancellationToken);

    ValueTask<LevelPlacement> ILevelLayout.ArrangeLevelAsync(LayoutLevel level, LayoutBudget budget, CancellationToken cancellationToken) =>
        ValueTask.FromResult(TreeLayouter.Arrange(level, new LayoutAxes(Direction), LayoutValues.Positive(Spacing), LayoutValues.Positive(LevelSpacing)));

    DiagramPoint[] IDiagramTreeLayout.Place(LevelNode[] nodes, LevelNode[] places, int[] parents) =>
        TreeLayouter.Place(nodes, places, parents, new LayoutAxes(Direction), LayoutValues.Positive(Spacing), LayoutValues.Positive(LevelSpacing));
}

public sealed record DiagramMindMapLayout : IDiagramTreeLayout, ILevelLayout
{
    public double Spacing { get; init; } = 20;

    public double LevelSpacing { get; init; } = 60;

    public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
        LayoutDriver.ArrangeAsync(request, this, cancellationToken);

    ValueTask<LevelPlacement> ILevelLayout.ArrangeLevelAsync(LayoutLevel level, LayoutBudget budget, CancellationToken cancellationToken) =>
        ValueTask.FromResult(MindMapLayouter.Arrange(level, LayoutValues.Positive(Spacing), LayoutValues.Positive(LevelSpacing)));

    DiagramPoint[] IDiagramTreeLayout.Place(LevelNode[] nodes, LevelNode[] places, int[] parents) =>
        MindMapLayouter.Place(nodes, places, parents, LayoutValues.Positive(Spacing), LayoutValues.Positive(LevelSpacing));
}

public sealed record DiagramForceLayout : IDiagramLayout, ILevelLayout
{
    public int Iterations { get; init; } = 300;

    public double Spacing { get; init; } = 80;

    public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
        LayoutDriver.ArrangeAsync(request, this, cancellationToken);

    ValueTask<LevelPlacement> ILevelLayout.ArrangeLevelAsync(LayoutLevel level, LayoutBudget budget, CancellationToken cancellationToken) =>
        ForceLayouter.ArrangeAsync(level, Math.Max(Iterations, 0), LayoutValues.Positive(Spacing), budget, cancellationToken);
}

public sealed record DiagramStackLayout : IDiagramLayout, ILevelLayout
{
    public DiagramStackDirection Direction { get; init; }

    public int Wrap { get; init; }

    public double Spacing { get; init; } = 20;

    public DiagramStackAlignment Alignment { get; init; }

    public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
        LayoutDriver.ArrangeAsync(request, this, cancellationToken);

    ValueTask<LevelPlacement> ILevelLayout.ArrangeLevelAsync(LayoutLevel level, LayoutBudget budget, CancellationToken cancellationToken) =>
        ValueTask.FromResult(StackLayouter.Arrange(level, this));
}
