namespace Example.Client.Models;

public sealed class KeepLayout : IDiagramLayout
{
    public Task<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new DiagramLayoutResult());
}
