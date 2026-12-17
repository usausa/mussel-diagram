namespace MusselDiagram.Internal;

internal sealed class ContentSizes
{
    private readonly Dictionary<string, (DiagramNode Node, DiagramSize Size)> sizes = new(StringComparer.Ordinal);

    public DiagramSize? Find(DiagramNode node) =>
        sizes.TryGetValue(node.Id, out var measured) && SnapshotContent.SameText(measured.Node, node) ? measured.Size : null;

    public void Set(DiagramNode node, DiagramSize size) => sizes[node.Id] = (node, size);

    public void Remove(IEnumerable<string> ids)
    {
        foreach (var id in ids)
        {
            sizes.Remove(id);
        }
    }

    public void Clear() => sizes.Clear();
}
