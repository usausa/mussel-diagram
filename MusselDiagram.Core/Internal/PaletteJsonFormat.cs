namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

internal static class PaletteJsonFormat
{
    private const string FormatName = "mussel-diagram-palette";

    private const int CurrentVersion = 1;

    private static JsonTypeInfo<PaletteJsonDocument> DocumentInfo => DiagramJsonContext.Default.PaletteJsonDocument;

    public static void Write(Stream stream, IEnumerable<DiagramPaletteItem> items, SchemaIndex index) =>
        JsonSerializer.Serialize(stream, ToDocument(items, index), DocumentInfo);

    public static Task WriteAsync(Stream stream, IEnumerable<DiagramPaletteItem> items, SchemaIndex index, CancellationToken cancellationToken) =>
        JsonSerializer.SerializeAsync(stream, ToDocument(items, index), DocumentInfo, cancellationToken);

    public static string ToJson(IEnumerable<DiagramPaletteItem> items, SchemaIndex index) =>
        JsonSerializer.Serialize(ToDocument(items, index), DocumentInfo);

    public static DiagramPaletteLoadResult Read(Stream stream, SchemaIndex index)
    {
        try
        {
            return Read(JsonSerializer.Deserialize(stream, DocumentInfo), index);
        }
        catch (JsonException ex)
        {
            throw NotJson(ex);
        }
    }

    public static async Task<DiagramPaletteLoadResult> ReadAsync(Stream stream, SchemaIndex index, CancellationToken cancellationToken)
    {
        try
        {
            return Read(await JsonSerializer.DeserializeAsync(stream, DocumentInfo, cancellationToken).ConfigureAwait(false), index);
        }
        catch (JsonException ex)
        {
            throw NotJson(ex);
        }
    }

    public static DiagramPaletteLoadResult Read(string json, SchemaIndex index)
    {
        try
        {
            return Read(JsonSerializer.Deserialize(json, DocumentInfo), index);
        }
        catch (JsonException ex)
        {
            throw NotJson(ex);
        }
    }

    private static DiagramException NotJson(JsonException exception) => new("The text is not the JSON of palette items.", exception);

    private static PaletteJsonDocument ToDocument(IEnumerable<DiagramPaletteItem> items, SchemaIndex index) => new()
    {
        Format = FormatName,
        Version = CurrentVersion,
        Items =
        [
            .. items.Select(x => new PaletteJsonItem
            {
                Id = x.Id,
                Name = x.Name,
                Category = x.Category,
                Description = x.Description,
                Elements = DiagramJsonFormat.ToElements(x.Elements, index)
            })
        ]
    };

    private static DiagramPaletteLoadResult Read(PaletteJsonDocument? document, SchemaIndex index)
    {
        if ((document is null) || !String.Equals(document.Format, FormatName, StringComparison.Ordinal))
        {
            throw new DiagramException("The JSON is not a list of palette items.");
        }

        if (document.Version > CurrentVersion)
        {
            throw new DiagramException($"The version {document.Version} of the palette items is newer than {CurrentVersion}.");
        }

        if (document.Version < 1)
        {
            throw new DiagramException($"The version {document.Version} of the palette items is not supported.");
        }

        var items = ImmutableArray.CreateBuilder<DiagramPaletteItem>();
        var issues = ImmutableArray.CreateBuilder<DiagramIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var json in document.Items ?? [])
        {
            if (json is null)
            {
                continue;
            }

            var id = String.IsNullOrEmpty(json.Id) ? DiagramIds.Create() : json.Id;
            if (!seen.Add(id))
            {
                issues.Add(MusselDiagramOptions.Default.Localize(DiagramValidator.Issue(DiagramIssueSeverity.Error, DiagramIssueKind.DuplicateId, [id], [id])));
                continue;
            }

            var (snapshot, found) = DiagramJsonFormat.Read(json.Elements ?? new DiagramJsonDocument(), index, 0, skipAppRouter: true);
            issues.AddRange(found);
            items.Add(new DiagramPaletteItem
            {
                Id = id,
                Name = json.Name ?? string.Empty,
                Category = json.Category,
                Description = json.Description,
                Elements = [.. snapshot.Groups, .. snapshot.Nodes, .. snapshot.Links, .. snapshot.SharedItems]
            });
        }

        return new DiagramPaletteLoadResult(items.ToImmutable(), issues.ToImmutable());
    }
}
