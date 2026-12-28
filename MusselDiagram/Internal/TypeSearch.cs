namespace MusselDiagram.Internal;

internal static class TypeSearch
{
    public static List<PaletteEntry> Search(IReadOnlyList<PaletteEntry> entries, string query, SchemaIndex index, Func<string, string>? normalizer)
    {
        var text = Normalize(query.Trim(), normalizer);
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [.. entries];
        }

        var ranked = new List<(PaletteEntry Entry, int Order, int Rank)>();
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var label = Normalize(entry.Label, normalizer);
            var haystack = String.Join('\u0001', [label, Normalize(CategoryLabel(entry.Category, index) ?? string.Empty, normalizer), .. entry.SearchWords.Select(x => Normalize(x, normalizer))]);
            if (words.All(x => haystack.Contains(x, StringComparison.Ordinal)))
            {
                var rank = String.Equals(label, text, StringComparison.Ordinal) ? 0 : label.StartsWith(text, StringComparison.Ordinal) ? 1 : 2;
                ranked.Add((entry, i, rank));
            }
        }

        return [.. ranked.OrderBy(static x => x.Rank).ThenBy(static x => x.Order).Select(static x => x.Entry)];
    }

    public static List<string> OrderCategories(IEnumerable<string?> categories, SchemaIndex index)
    {
        var order = index.Schema.Categories.Select(static x => x.Name).ToList();
        return [.. categories.OfType<string>().Distinct(StringComparer.Ordinal).OrderBy(x => order.IndexOf(x) is var i and >= 0 ? i : Int32.MaxValue)];
    }

    public static IEnumerable<DiagramBoxType> InPaletteOrder(IReadOnlyList<DiagramBoxType> types, SchemaIndex index) =>
        types.Where(static x => x.Category is null)
            .Concat(OrderCategories(types.Select(static x => x.Category), index).SelectMany(category => types.Where(x => String.Equals(x.Category, category, StringComparison.Ordinal))));

    public static string? CategoryLabel(string? name, SchemaIndex index) =>
        name is { } category ? index.Schema.Categories.FirstOrDefault(x => String.Equals(x.Name, category, StringComparison.Ordinal))?.DisplayName ?? category : null;

    public static List<DiagramBoxType> PaletteTypes(DiagramSnapshot snapshot, SchemaIndex index)
    {
        var rule = index.Schema.Rules.InPalette;
        var result = new List<DiagramBoxType>();
        foreach (var type in index.Schema.NodeTypes.Cast<DiagramBoxType>().Concat(index.Schema.GroupTypes.Where(static x => x.Kind == DiagramGroupKind.Tree)))
        {
            if (!type.InPalette)
            {
                continue;
            }

            if ((type.MaxCount is { } max) && (snapshot.Groups.Cast<DiagramBox>().Concat(snapshot.Nodes).Count(x => ReferenceEquals(index.FindBoxType(x), type)) >= max))
            {
                continue;
            }

            if ((rule is not null) && !rule(new DiagramPaletteContext { Snapshot = snapshot, Type = type.Name }))
            {
                continue;
            }

            result.Add(type);
        }

        return result;
    }

    private static string Normalize(string value, Func<string, string>? normalizer) =>
        (normalizer is null ? value : normalizer(value)).ToUpperInvariant();
}
