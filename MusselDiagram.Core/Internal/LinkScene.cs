namespace MusselDiagram.Internal;

internal readonly record struct LanePair(string First, string Second, string? FirstPort = null, string? SecondPort = null)
{
    public const ushort NoKey = 0;

    public const ushort LoopKey = 1;

    public bool IsLoop => (FirstPort is null) && String.Equals(First, Second, StringComparison.Ordinal);

    public ushort Key => IsLoop ? LoopKey : (ushort)(HashCode.Combine(First, Second, FirstPort, SecondPort) | 2);
}

internal sealed record LinkScene(SchemaIndex Schema, TreeIndex Trees, Func<string, DiagramElement?> Find, Func<string?, ObstacleIndex> Obstacles)
{
    public ushort KeyOf(DiagramLink link) => PairOf(link)?.Key ?? LanePair.NoKey;

    public LanePair? PairOf(DiagramLink link)
    {
        if (link.IsManual || Trees.IsInClosedBranch(link.Id))
        {
            return null;
        }

        var (source, target) = Trees.ShownEnds(link);
        var order = String.CompareOrdinal(source.ElementId, target.ElementId);
        if (order != 0)
        {
            return order < 0 ? new LanePair(source.ElementId, target.ElementId) : new LanePair(target.ElementId, source.ElementId);
        }

        if ((PortOf(source) is not { Id: var from }) || (PortOf(target) is not { Id: var to }))
        {
            return new LanePair(source.ElementId, source.ElementId);
        }

        return String.CompareOrdinal(from, to) <= 0 ? new LanePair(source.ElementId, source.ElementId, from, to) : new LanePair(source.ElementId, source.ElementId, to, from);
    }

    public PortPlacement? PortOf(DiagramLinkEnd end) => Find(end.ElementId) is DiagramBox box ? Schema.FindPort(box, end.PortId) : null;
}
