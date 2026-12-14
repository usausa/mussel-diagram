namespace MusselDiagram;

using System.Collections.Immutable;

public enum DiagramExportBackground
{
    Transparent,
    Theme
}

public enum DiagramImageFormat
{
    Png,
    Jpeg
}

public sealed record DiagramSvgExportOptions
{
    internal const double DefaultMargin = 10;

    public double Margin { get; init; } = DefaultMargin;

    public DiagramExportBackground Background { get; init; }

    public bool IncludeOverlays { get; init; }

    public bool EmbedFonts { get; init; }

    public bool EmbedDiagram { get; init; }

    public ImmutableArray<string> ElementIds { get; init; } = [];

    public DiagramRect? Bounds { get; init; }
}

public sealed record DiagramImageExportOptions
{
    internal const double DefaultMargin = 10;

    internal const double DefaultScale = 1;

    internal const double DefaultQuality = 0.92;

    public double Margin { get; init; } = DefaultMargin;

    public DiagramExportBackground Background { get; init; }

    public bool IncludeOverlays { get; init; }

    public DiagramImageFormat Format { get; init; }

    public double Scale { get; init; } = DefaultScale;

    public double Quality { get; init; } = DefaultQuality;

    public bool EmbedDiagram { get; init; }

    public ImmutableArray<string> ElementIds { get; init; } = [];

    public DiagramRect? Bounds { get; init; }
}

public sealed class DiagramExportResult
{
    internal DiagramExportResult(Stream? content, DiagramReason? error, ImmutableArray<DiagramIssue> issues)
    {
        Content = content;
        Error = error;
        Issues = issues;
    }

    public Stream? Content { get; }

    public DiagramReason? Error { get; }

    public ImmutableArray<DiagramIssue> Issues { get; }
}
