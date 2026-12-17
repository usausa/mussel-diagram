namespace MusselDiagram.Internal;

using System.Diagnostics;

internal interface ILevelLayout
{
    ValueTask<LevelPlacement> ArrangeLevelAsync(LayoutLevel level, LayoutBudget budget, CancellationToken cancellationToken);
}

internal readonly record struct LevelNode(double X, double Y, double Width, double Height)
{
    public static LevelNode Of(DiagramRect bounds) => new(bounds.X, bounds.Y, bounds.Width, bounds.Height);
}

internal readonly record struct LevelEdge(int Source, int Target, DiagramPoint SourcePort, DiagramPoint TargetPort, DiagramSize LabelSize);

internal sealed class LayoutLevel(LevelNode[] nodes, LevelEdge[] edges, double gridSize)
{
    public LevelNode[] Nodes { get; } = nodes;

    public LevelNode[] Places { get; init; } = nodes;

    public bool[]? Settled { get; init; }

    public LevelEdge[] Edges { get; } = edges;

    public double GridSize { get; } = gridSize;
}

internal sealed class LevelPlacement(int count)
{
    public DiagramPoint[] Positions { get; } = new DiagramPoint[count];

    public DiagramSize[]? Sizes { get; set; }
}

internal sealed class LayoutBudget(TimeSpan slice)
{
    private long started = Stopwatch.GetTimestamp();

    public ValueTask PauseAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return !Diagram.CanDefer || (Stopwatch.GetElapsedTime(started) < slice) ? ValueTask.CompletedTask : YieldAsync(cancellationToken);
    }

    private async ValueTask YieldAsync(CancellationToken cancellationToken)
    {
        if (SynchronizationContext.Current is null)
        {
            await Task.Delay(1, cancellationToken).ConfigureAwait(true);
        }
        else
        {
            await Task.Yield();
        }

        cancellationToken.ThrowIfCancellationRequested();
        started = Stopwatch.GetTimestamp();
    }
}

internal readonly record struct LayoutAxes(DiagramLayoutDirection Direction)
{
    public bool Vertical => Direction is DiagramLayoutDirection.Down or DiagramLayoutDirection.Up;

    public double Along(in LevelNode node) => Vertical ? node.Width : node.Height;

    public double Across(in LevelNode node) => Vertical ? node.Height : node.Width;

    public double Center(in LevelNode node) => Vertical ? node.X + (node.Width / 2) : node.Y + (node.Height / 2);

    public double PortAlong(DiagramPoint port) => Vertical ? port.X : port.Y;

    public DiagramPoint ToPoint(double along, double across, in LevelNode node) => Direction switch
    {
        DiagramLayoutDirection.Down => new DiagramPoint(along, across),
        DiagramLayoutDirection.Up => new DiagramPoint(along, -across - node.Height),
        DiagramLayoutDirection.Right => new DiagramPoint(across, along),
        _ => new DiagramPoint(-across - node.Width, along)
    };
}

internal static class LayoutValues
{
    public static double Positive(double value) => Double.IsFinite(value) && (value > 0) ? value : 0;

    public static List<int[]> Components(LayoutLevel level, LayoutAxes axes)
    {
        var count = level.Nodes.Length;
        var roots = new int[count];
        for (var i = 0; i < count; i++)
        {
            roots[i] = i;
        }

        foreach (var edge in level.Edges)
        {
            var source = Find(edge.Source);
            var target = Find(edge.Target);
            if (source != target)
            {
                roots[Math.Max(source, target)] = Math.Min(source, target);
            }
        }

        var groups = new Dictionary<int, List<int>>();
        for (var i = 0; i < count; i++)
        {
            var root = Find(i);
            if (!groups.TryGetValue(root, out var members))
            {
                members = [];
                groups[root] = members;
            }

            members.Add(i);
        }

        var components = groups.Values.Select(static x => x.ToArray()).ToList();
        var places = level.Places;
        components.Sort((x, y) =>
        {
            var compare = x.Min(i => axes.Center(places[i])).CompareTo(y.Min(i => axes.Center(places[i])));
            return compare != 0 ? compare : x[0].CompareTo(y[0]);
        });
        return components;

        int Find(int index)
        {
            while (roots[index] != index)
            {
                roots[index] = roots[roots[index]];
                index = roots[index];
            }

            return index;
        }
    }
}
