namespace MusselDiagram.Internal;

internal sealed record ResolvedLook
{
    public DiagramShape Shape { get; private init; }

    public double CornerRadius { get; private init; }

    public string? Path { get; private init; }

    public string? Icon { get; init; }

    public string? Fill { get; private init; }

    public string? Stroke { get; private init; }

    public double? StrokeWidth { get; private init; }

    public DiagramDash Dash { get; private init; }

    public static ResolvedLook Of(DiagramLook look, DiagramLook? preset) => new()
    {
        Shape = look.Shape ?? preset?.Shape ?? DiagramShape.Rectangle,
        CornerRadius = look.CornerRadius ?? preset?.CornerRadius ?? 0,
        Path = look.Path ?? preset?.Path,
        Icon = (look.Icon ?? preset?.Icon) is { Length: > 0 } icon ? icon : null,
        Fill = look.Fill ?? preset?.Fill,
        Stroke = look.Stroke ?? preset?.Stroke,
        StrokeWidth = look.StrokeWidth ?? preset?.StrokeWidth,
        Dash = look.Dash ?? preset?.Dash ?? DiagramDash.Solid
    };
}
