namespace MusselDiagram.Internal;

internal sealed record LinkKind(DiagramPortKind? Kind, bool Mismatched)
{
    public static readonly LinkKind Unknown = new(null, true);
}
