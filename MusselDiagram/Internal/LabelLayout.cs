namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed record LabelBox(string Slot, string Text, bool IsDefault, double X, double Y, string Anchor, string VerticalAlign, double Width, int MaxLines, DiagramTextFormat? Format, string? Stack = null, string? KeepWithNext = null, string? Size = null);

internal static class LabelLayout
{
    public const double Padding = OutsideLabels.HorizontalGap;

    public const double HeaderIconSize = 24;

    private static readonly DiagramLabelSlot NodeSlot = new() { Name = "label", Placement = DiagramLabelPlacement.Center };

    private static readonly DiagramLabelSlot GroupSlot = new() { Name = "label", Placement = DiagramLabelPlacement.Header, MaxLines = 1 };

    public static ImmutableArray<DiagramLabelSlot> SlotsOf(DiagramBox box, DiagramBoxType? type) =>
        (type is null) || type.Slots.IsEmpty ? [box is DiagramGroup ? GroupSlot : NodeSlot] : type.Slots;

    public static ImmutableArray<DiagramLabelSlot> SlotsOf(DiagramBoxType type, bool isGroup) =>
        type.Slots.IsEmpty ? [isGroup ? GroupSlot : NodeSlot] : type.Slots;

    public static ImmutableArray<DiagramLabelSlot> ShownSlotsOf(DiagramBox box, DiagramBoxType? type)
    {
        var slots = SlotsOf(box, type);
        return box.Collapsed && (SchemaIndex.AsCollapsible(type) is not null)
            ? [slots[0], .. slots.Skip(1).Where(static x => InHeader(x) || OutsideLabels.Contains(x))]
            : slots;
    }

    public static ImmutableArray<LabelBox> Arrange(DiagramBox box, DiagramBoxType? type, bool hasHeaderIcon, bool editable)
    {
        var slots = ShownSlotsOf(box, type);
        var content = (box is DiagramNode) && (type?.Sizing == DiagramSizing.Content);
        var collapsible = SchemaIndex.AsCollapsible(type);
        var folded = box.Collapsed && (collapsible is not null);
        var height = folded ? SchemaIndex.BandHeight(collapsible!, box.Bounds.Height) : box.Bounds.Height;
        var builder = ImmutableArray.CreateBuilder<LabelBox>(slots.Length);
        var placements = new List<DiagramLabelPlacement>(slots.Length);
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var text = i == 0 ? box.Label : box.Texts.GetValueOrDefault(slot.Name);
            var isDefault = false;
            if (String.IsNullOrEmpty(text) && !String.IsNullOrEmpty(slot.DefaultText))
            {
                text = slot.DefaultText;
                isDefault = true;
            }

            if (String.IsNullOrEmpty(text) && !(editable && slot.Editable))
            {
                continue;
            }

            var end = (collapsible is not null) && (folded || InHeader(slot)) ? CollapseButton.HeaderSpace : Padding;
            builder.Add(Place(text ?? string.Empty, isDefault, slot, box.Bounds.Width, height, end, hasHeaderIcon, (type as DiagramGroupType)?.Header, content) with { Size = SizeOf(box, slot) });
            placements.Add(slot.Placement);
        }

        for (var i = 0; i < builder.Count; i++)
        {
            var placement = placements[i];
            if (placements.Count(x => x == placement) > 1)
            {
                builder[i] = builder[i] with { Stack = placement.ToString() };
            }
        }

        return builder.ToImmutable();
    }

    private static bool InHeader(DiagramLabelSlot slot) =>
        slot.Placement is DiagramLabelPlacement.Header or DiagramLabelPlacement.TopLeft or DiagramLabelPlacement.Top or DiagramLabelPlacement.TopRight;

    private static string? SizeOf(DiagramBox box, DiagramLabelSlot slot)
    {
        if (!OutsideLabels.Contains(slot))
        {
            return null;
        }

        return box.LabelSizes.TryGetValue(slot.Name, out var size) ? $"{Svg.Number(size.Width)} {Svg.Number(size.Height)}" : string.Empty;
    }

    private static LabelBox Place(string text, bool isDefault, DiagramLabelSlot slot, double width, double height, double end, bool hasHeaderIcon, DiagramGroupHeader? header, bool content)
    {
        var (x, y, anchor, align) = slot.Placement switch
        {
            DiagramLabelPlacement.TopLeft => (Padding, Padding, "start", "top"),
            DiagramLabelPlacement.Top => (width / 2, Padding, "middle", "top"),
            DiagramLabelPlacement.TopRight => (width - end, Padding, "end", "top"),
            DiagramLabelPlacement.Left => (Padding, height / 2, "start", "middle"),
            DiagramLabelPlacement.Right => (width - end, height / 2, "end", "middle"),
            DiagramLabelPlacement.BottomLeft => (Padding, height - Padding, "start", "bottom"),
            DiagramLabelPlacement.Bottom => (width / 2, height - Padding, "middle", "bottom"),
            DiagramLabelPlacement.BottomRight => (width - end, height - Padding, "end", "bottom"),
            DiagramLabelPlacement.Above => (width / 2, -OutsideLabels.VerticalGap, "middle", "bottom"),
            DiagramLabelPlacement.Below => (width / 2, height + OutsideLabels.VerticalGap, "middle", "top"),
            DiagramLabelPlacement.Before => (-Padding, height / 2, "end", "middle"),
            DiagramLabelPlacement.After => (width + Padding, height / 2, "start", "middle"),
            DiagramLabelPlacement.Header => HeaderPosition(header, hasHeaderIcon, width, end),
            _ => (width / 2, height / 2, "middle", "middle")
        };
        var inside = !OutsideLabels.Contains(slot);
        var available = inside ? InnerWidth(anchor, x, width, end) : width;
        var slotWidth = slot.Width is not { } declared ? available : inside && (end > Padding) ? Math.Min(declared, available) : declared;
        if (slot.Format?.Alignment is { } alignment)
        {
            var left = anchor switch
            {
                "start" => x,
                "end" => x - slotWidth,
                _ => x - (slotWidth / 2)
            };
            (x, anchor) = alignment switch
            {
                DiagramTextAlignment.Start => (left, "start"),
                DiagramTextAlignment.End => (left + slotWidth, "end"),
                _ => (left + (slotWidth / 2), "middle")
            };
        }

        var wrap = content && inside && (slot.Width is null) ? 0 : Math.Max(slotWidth, 1);
        return new LabelBox(slot.Name, text, isDefault, x, y, anchor, align, wrap, slot.MaxLines ?? 0, slot.Format, KeepWithNext: slot.KeepWithNext.IsDefaultOrEmpty ? null : String.Join(' ', slot.KeepWithNext));
    }

    private static (double X, double Y, string Anchor, string Align) HeaderPosition(DiagramGroupHeader? header, bool hasIcon, double width, double end)
    {
        var form = header?.Form ?? DiagramHeaderForm.TopLeft;
        var iconSize = header?.IconSize ?? HeaderIconSize;
        var top = header?.NameTop ?? (form == DiagramHeaderForm.TopCenter ? (hasIcon ? iconSize / 2 : 0) + Padding : Padding);
        var alignment = header?.NameAlignment ?? (form == DiagramHeaderForm.TopCenter ? DiagramTextAlignment.Center : DiagramTextAlignment.Start);
        return alignment switch
        {
            DiagramTextAlignment.Center => (width / 2, top, "middle", "top"),
            DiagramTextAlignment.End => (width - end, top, "end", "top"),
            _ => (header?.NameLeft ?? ((form == DiagramHeaderForm.TopLeft) && hasIcon ? iconSize + Padding : Padding), top, "start", "top")
        };
    }

    private static double InnerWidth(string anchor, double x, double width, double end) => anchor switch
    {
        "middle" => width - (end * 2),
        "end" => x - Padding,
        _ => width - x - end
    };
}
