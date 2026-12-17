namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal static class ElementOrder
{
    public static void AddMoved<T>(ImmutableArray<T> now, ImmutableArray<T> former, HashSet<string> moved)
        where T : DiagramElement
    {
        var nowAt = Positions(now);
        var formerAt = Positions(former);
        var i = 0;
        var j = 0;
        while ((i < now.Length) && (j < former.Length))
        {
            var x = now[i].Id;
            var y = former[j].Id;
            if (moved.Contains(x))
            {
                i++;
            }
            else if (moved.Contains(y))
            {
                j++;
            }
            else if (String.Equals(x, y, StringComparison.Ordinal))
            {
                i++;
                j++;
            }
            else
            {
                moved.Add(formerAt[x] - j >= nowAt[y] - i ? x : y);
            }
        }
    }

    public static List<T>? Restore<T>(IReadOnlyList<T> items, ImmutableArray<ElementPlace> places, Func<string, DiagramElement?> find)
        where T : DiagramElement
    {
        var moving = new Dictionary<string, T>(StringComparer.Ordinal);
        var waiting = new Dictionary<string, List<T>>(StringComparer.Ordinal);
        foreach (var place in places)
        {
            if (find(place.Id) is not T item)
            {
                continue;
            }

            moving.Add(place.Id, item);
            var previous = place.Previous ?? string.Empty;
            if (!waiting.TryGetValue(previous, out var following))
            {
                following = [];
                waiting[previous] = following;
            }

            following.Add(item);
        }

        if (moving.Count == 0)
        {
            return null;
        }

        var result = new List<T>(items.Count);
        if (waiting.Remove(string.Empty, out var first))
        {
            result.AddRange(first);
        }

        foreach (var item in items)
        {
            if (moving.ContainsKey(item.Id))
            {
                continue;
            }

            result.Add(item);
            if (waiting.Remove(item.Id, out var following))
            {
                result.AddRange(following);
            }
        }

        foreach (var place in places)
        {
            if ((place.Previous is { } previous) && waiting.ContainsKey(previous) && moving.TryGetValue(place.Id, out var item))
            {
                result.Insert(Math.Min(place.Index, result.Count), item);
            }
        }

        return result.Select(static x => x.Id).SequenceEqual(items.Select(static x => x.Id), StringComparer.Ordinal) ? null : result;
    }

    private static Dictionary<string, int> Positions<T>(ImmutableArray<T> items)
        where T : DiagramElement
    {
        var positions = new Dictionary<string, int>(items.Length, StringComparer.Ordinal);
        for (var i = 0; i < items.Length; i++)
        {
            positions[items[i].Id] = i;
        }

        return positions;
    }
}
