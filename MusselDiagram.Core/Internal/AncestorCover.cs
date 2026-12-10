namespace MusselDiagram.Internal;

internal sealed class AncestorCover(DiagramSnapshot snapshot, HashSet<string> ids)
{
    private readonly Dictionary<string, bool> covered = new(StringComparer.Ordinal);

    private readonly List<string> chain = [];

    public bool Covers(string? id)
    {
        chain.Clear();
        var found = false;
        for (var current = id; current is not null; current = snapshot.GetParent(current)?.Id)
        {
            if (covered.TryGetValue(current, out found))
            {
                break;
            }

            chain.Add(current);
            if (ids.Contains(current))
            {
                found = true;
                break;
            }
        }

        foreach (var visited in chain)
        {
            covered[visited] = found;
        }

        return found;
    }
}
