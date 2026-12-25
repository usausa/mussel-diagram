namespace MusselDiagram;

internal sealed class CountingRouter : IDiagramRouter
{
    public int Count { get; private set; }

    public Task<DiagramRouteResult> RouteAsync(DiagramRouteRequest request, CancellationToken cancellationToken)
    {
        Count++;
        return Task.FromResult(new DiagramRouteResult { Points = [request.Source.Position, request.Target.Position] });
    }
}
