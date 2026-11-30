namespace Example.Client.Models;

using System.Collections.Immutable;

public sealed class CircleLayout : IDiagramLayout
{
    private const double Spacing = 40;

    public ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken)
    {
        var nodes = request.Nodes;
        if (nodes.IsDefault || (nodes.Length < 2))
        {
            return ValueTask.FromResult(new DiagramLayoutResult());
        }

        var centerX = nodes.Average(static x => x.Bounds.Center.X);
        var centerY = nodes.Average(static x => x.Bounds.Center.Y);
        var ordered = nodes.OrderBy(x => AngleOf(x, centerX, centerY)).ToList();
        var start = AngleOf(ordered[0], centerX, centerY);
        var largest = nodes.Max(static x => Math.Sqrt((x.Bounds.Width * x.Bounds.Width) + (x.Bounds.Height * x.Bounds.Height)));
        var radius = (largest + Spacing) / (2 * Math.Sin(Math.PI / nodes.Length));
        var positions = ImmutableDictionary.CreateBuilder<string, DiagramPoint>(StringComparer.Ordinal);
        for (var i = 0; i < ordered.Count; i++)
        {
            var angle = start + (2 * Math.PI * i / ordered.Count);
            var bounds = ordered[i].Bounds;
            positions[ordered[i].Id] = new DiagramPoint(radius + (radius * Math.Cos(angle)) - (bounds.Width / 2), radius + (radius * Math.Sin(angle)) - (bounds.Height / 2));
        }

        return ValueTask.FromResult(new DiagramLayoutResult { Positions = positions.ToImmutable() });
    }

    private static double AngleOf(DiagramLayoutNode node, double centerX, double centerY) =>
        Math.Atan2(node.Bounds.Center.Y - centerY, node.Bounds.Center.X - centerX);
}
