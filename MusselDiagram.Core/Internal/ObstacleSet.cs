namespace MusselDiagram.Internal;

internal sealed class ObstacleSet
{
    private static readonly ObstacleIndex None = new([]);

    private readonly ObstacleIndex shown;

    private readonly Dictionary<string, ObstacleIndex>? folds;

    public ObstacleSet(IReadOnlyList<DiagramNode> nodes, TreeIndex trees)
    {
        Schema = trees.Schema;
        shown = new ObstacleIndex(trees.Hidden.Count == 0 ? nodes : [.. nodes.Where(x => !trees.IsHidden(x.Id))]);
        if (trees.HasHolders)
        {
            folds = nodes.GroupBy(x => trees.FoldOf(x.Id)).Where(static x => x.Key is not null).ToDictionary(static x => x.Key!, static x => new ObstacleIndex([.. x]), StringComparer.Ordinal);
        }
    }

    public SchemaIndex Schema { get; }

    public ObstacleIndex In(string? fold) => fold is null ? shown : folds?.GetValueOrDefault(fold) ?? None;
}
