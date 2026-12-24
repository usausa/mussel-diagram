namespace MusselDiagram;

internal sealed class CountingRouter : IDiagramRouter
{
    public int Count { get; private set; }

    public ValueTask<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
    {
        Count++;
        return ValueTask.FromResult(new DiagramRouteResult { Points = [request.Source.Position, request.Target.Position] });
    }
}
