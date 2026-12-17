namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct MeasuredSize(string Id, string? Slot, DiagramSize Size);

internal readonly record struct LabelExtent(DiagramSide Side, double From, double To, double Far)
{
    public DiagramRect In(DiagramRect bounds) => Side switch
    {
        DiagramSide.Top => new(bounds.Center.X + From, bounds.Y - Far, To - From, Far),
        DiagramSide.Right => new(bounds.Right, bounds.Center.Y + From, Far, To - From),
        DiagramSide.Bottom => new(bounds.Center.X + From, bounds.Bottom, To - From, Far),
        _ => new(bounds.X - Far, bounds.Center.Y + From, Far, To - From)
    };
}

internal static class OutsideLabels
{
    public const double VerticalGap = 4;

    public const double HorizontalGap = 6;

    private static readonly DiagramSide[] Sides = Enum.GetValues<DiagramSide>();

    public static bool Contains(DiagramLabelSlot slot) => SideOf(slot) is not null;

    public static bool IsSize(DiagramSize size) =>
        (size.Width > 0) && (size.Height > 0) && (size.Width <= SnapshotEditor.Limit) && (size.Height <= SnapshotEditor.Limit);

    public static ImmutableArray<LabelExtent> Of(DiagramBox box, DiagramBoxType type)
    {
        if (box.LabelSizes.IsEmpty)
        {
            return [];
        }

        var extents = ImmutableArray.CreateBuilder<LabelExtent>();
        foreach (var side in Sides)
        {
            if (Measure(box, type, side) is { } extent)
            {
                extents.Add(extent);
            }
        }

        return extents.ToImmutable();
    }

    private static LabelExtent? Measure(DiagramBox box, DiagramBoxType type, DiagramSide side)
    {
        var from = Double.PositiveInfinity;
        var to = Double.NegativeInfinity;
        var far = 0d;
        var height = 0d;
        for (var i = 0; i < type.Slots.Length; i++)
        {
            var slot = type.Slots[i];
            if ((SideOf(slot) != side) || !box.LabelSizes.TryGetValue(slot.Name, out var size) || !IsSize(size) || !HasText(box, slot, i == 0))
            {
                continue;
            }

            height += size.Height;
            var width = slot.Width ?? box.Bounds.Width;
            var alignment = slot.Format?.Alignment ?? side switch
            {
                DiagramSide.Left => DiagramTextAlignment.End,
                DiagramSide.Right => DiagramTextAlignment.Start,
                _ => DiagramTextAlignment.Center
            };
            var left = alignment switch
            {
                DiagramTextAlignment.Start => 0,
                DiagramTextAlignment.End => width - size.Width,
                _ => (width - size.Width) / 2
            };
            if (LinkRouting.IsHorizontal(side))
            {
                far = Math.Max(far, side == DiagramSide.Right ? left + size.Width : width - left);
            }
            else
            {
                from = Math.Min(from, left - (width / 2));
                to = Math.Max(to, left + size.Width - (width / 2));
            }
        }

        if (height <= 0)
        {
            return null;
        }

        return LinkRouting.IsHorizontal(side)
            ? new LabelExtent(side, -(height / 2) - HorizontalGap, (height / 2) + HorizontalGap, far + (HorizontalGap * 2))
            : new LabelExtent(side, from - VerticalGap, to + VerticalGap, height + (VerticalGap * 2));
    }

    private static bool HasText(DiagramBox box, DiagramLabelSlot slot, bool first) =>
        !String.IsNullOrEmpty(first ? box.Label : box.Texts.GetValueOrDefault(slot.Name)) || !String.IsNullOrEmpty(slot.DefaultText);

    private static DiagramSide? SideOf(DiagramLabelSlot slot) => slot.Placement switch
    {
        DiagramLabelPlacement.Above => DiagramSide.Top,
        DiagramLabelPlacement.Below => DiagramSide.Bottom,
        DiagramLabelPlacement.Before => DiagramSide.Left,
        DiagramLabelPlacement.After => DiagramSide.Right,
        _ => null
    };
}
