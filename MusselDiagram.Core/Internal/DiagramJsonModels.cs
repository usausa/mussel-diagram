namespace MusselDiagram.Internal;

using System.Text.Json;
using System.Text.Json.Serialization;

internal sealed record DiagramJsonDocument
{
    public string? Format { get; init; }

    public int Version { get; init; }

    public IReadOnlyList<DiagramJsonBox?>? Groups { get; init; }

    public IReadOnlyList<DiagramJsonBox?>? Nodes { get; init; }

    public IReadOnlyList<DiagramJsonLink?>? Links { get; init; }

    public IReadOnlyList<DiagramJsonSharedItem?>? SharedItems { get; init; }
}

internal sealed record DiagramJsonBox
{
    public string? Id { get; init; }

    public string? Type { get; init; }

    public string? Kind { get; init; }

    public double? X { get; init; }

    public double? Y { get; init; }

    public double? Width { get; init; }

    public double? Height { get; init; }

    public string? Parent { get; init; }

    public string? Label { get; init; }

    public IReadOnlyDictionary<string, string?>? Texts { get; init; }

    public IReadOnlyDictionary<string, DiagramJsonSize?>? LabelSizes { get; init; }

    public string? Icon { get; init; }

    public DiagramJsonBoxLook? Look { get; init; }

    public JsonElement? Data { get; init; }

    public bool Locked { get; init; }

    public IReadOnlyList<string?>? Permissions { get; init; }

    public bool Collapsed { get; init; }

    public IReadOnlyList<string>? Members { get; init; }

    public DiagramJsonAttachment? Attachment { get; init; }
}

internal sealed record DiagramJsonSize
{
    public double Width { get; init; }

    public double Height { get; init; }
}

internal sealed record DiagramJsonAttachment
{
    public string? Side { get; init; }

    public double Ratio { get; init; }
}

internal sealed record DiagramJsonBoxLook
{
    public string? Fill { get; init; }

    public string? Stroke { get; init; }

    public double? StrokeWidth { get; init; }

    public string? Dash { get; init; }

    public string? TextColor { get; init; }
}

internal sealed record DiagramJsonLink
{
    public string? Id { get; init; }

    public string? Type { get; init; }

    public DiagramJsonEnd? Source { get; init; }

    public DiagramJsonEnd? Target { get; init; }

    public IReadOnlyList<IReadOnlyList<double>>? Route { get; init; }

    public IReadOnlyList<IReadOnlyList<double>>? OpenRoute { get; init; }

    public IReadOnlyList<string?>? OpenBeside { get; init; }

    public IReadOnlyList<string?>? OpenUnseen { get; init; }

    public bool Manual { get; init; }

    public string? Label { get; init; }

    public IReadOnlyDictionary<string, string?>? Texts { get; init; }

    public IReadOnlyDictionary<string, DiagramJsonLabelPosition?>? LabelPositions { get; init; }

    public DiagramJsonLinkLook? Look { get; init; }

    public JsonElement? Data { get; init; }

    public bool Locked { get; init; }

    public IReadOnlyList<string?>? Permissions { get; init; }
}

internal sealed record DiagramJsonLabelPosition
{
    public double Along { get; init; }

    public double X { get; init; }

    public double Y { get; init; }
}

internal sealed record DiagramJsonLinkLook
{
    public string? Stroke { get; init; }

    public double? StrokeWidth { get; init; }

    public string? Dash { get; init; }

    public string? SourceMarker { get; init; }

    public string? TargetMarker { get; init; }

    public double? MarkerSize { get; init; }

    public string? Form { get; init; }

    public double? CornerRadius { get; init; }

    public string? Jump { get; init; }
}

internal sealed record DiagramJsonEnd
{
    public string? Element { get; init; }

    public string? Port { get; init; }
}

internal sealed record DiagramJsonSharedItem
{
    public string? Id { get; init; }

    public string? Type { get; init; }

    public string? Label { get; init; }

    public JsonElement? Data { get; init; }
}

internal sealed record PaletteJsonDocument
{
    public string? Format { get; init; }

    public int Version { get; init; }

    public IReadOnlyList<PaletteJsonItem?>? Items { get; init; }
}

internal sealed record PaletteJsonItem
{
    public string? Id { get; init; }

    public string? Name { get; init; }

    public string? Category { get; init; }

    public string? Description { get; init; }

    public DiagramJsonDocument? Elements { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(DiagramJsonDocument))]
[JsonSerializable(typeof(PaletteJsonDocument))]
internal sealed partial class DiagramJsonContext : JsonSerializerContext;
