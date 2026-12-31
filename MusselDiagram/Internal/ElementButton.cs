namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct ElementButton(DiagramElementButton Button, DiagramPoint Position, double Reach, bool Enabled)
{
    public const double Size = 20;

    public const double IconInset = 3;

    private const double Gap = 8;

    private const double Space = 4;

    private static readonly DiagramSide[] Sides = Enum.GetValues<DiagramSide>();

    public static ImmutableArray<ElementButton> Of(SchemaIndex index, DiagramNode node, DiagramNodeType type, DiagramSide? collapse)
    {
        if (type.Buttons.IsEmpty)
        {
            return [];
        }

        var places = ImmutableArray.CreateBuilder<ElementButton>();
        foreach (var side in Sides)
        {
            DiagramElementButton[] shown = [.. type.Buttons.Where(x => (x.Side == side) && (x.IsVisible?.Invoke(node) ?? true))];
            if (shown.Length == 0)
            {
                continue;
            }

            var half = ((shown.Length * (Size + Space)) - Space) / 2;
            var gap = side == collapse ? (CollapseButton.Radius * 2) + Space : Gap;
            foreach (var label in index.LabelsOf(node))
            {
                if ((label.Side == side) && (label.From < half) && (label.To > -half))
                {
                    gap = Math.Max(gap, label.Far + Space);
                }
            }

            for (var i = 0; i < shown.Length; i++)
            {
                places.Add(new ElementButton(shown[i], PositionOf(node.Bounds, side, gap, (i * (Size + Space)) - half), gap + Size, IsEnabled(shown[i], node)));
            }
        }

        return places.ToImmutable();
    }

    public static bool IsEnabled(DiagramElementButton button, DiagramNode node) => button.IsEnabled?.Invoke(node) ?? true;

    private static DiagramPoint PositionOf(DiagramRect bounds, DiagramSide side, double gap, double along) => side switch
    {
        DiagramSide.Left => new(-gap - Size, (bounds.Height / 2) + along),
        DiagramSide.Right => new(bounds.Width + gap, (bounds.Height / 2) + along),
        DiagramSide.Top => new((bounds.Width / 2) + along, -gap - Size),
        _ => new((bounds.Width / 2) + along, bounds.Height + gap)
    };
}
