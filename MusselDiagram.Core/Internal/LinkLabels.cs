namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal static class LinkLabels
{
    private const double DefaultFontSize = 12;

    private const double LineHeight = 1.2;

    private const double NarrowWidth = 0.6;

    private const double Padding = 2;

    private const double MaxSize = 1e6;

    private const char FirstWide = '\u2E80';

    private static readonly DiagramLinkLabelSlot DefaultSlot = new() { Name = "label" };

    public static ImmutableArray<DiagramLinkLabelSlot> SlotsOf(DiagramLinkType? type) =>
        (type is null) || type.Slots.IsEmpty ? [DefaultSlot] : type.Slots;

    public static DiagramSize MiddleSizeOf(DiagramLink link, DiagramLinkType? type)
    {
        var width = 0d;
        var height = 0d;
        var slots = SlotsOf(type);
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var text = i == 0 ? link.Label : link.Texts.GetValueOrDefault(slot.Name);
            if (String.IsNullOrEmpty(text))
            {
                text = slot.DefaultText;
            }

            if (String.IsNullOrEmpty(text) || (slot.Placement != DiagramLinkLabelPlacement.Middle) || link.LabelPositions.ContainsKey(slot.Name))
            {
                continue;
            }

            var size = Measure(text, slot);
            width = Math.Max(width, size.Width);
            height += size.Height;
        }

        return height > 0 ? new DiagramSize(Math.Min(width + (Padding * 2), MaxSize), Math.Min(height + (Padding * 2), MaxSize)) : default;
    }

    public static DiagramSize Measure(string text, DiagramLinkLabelSlot slot)
    {
        var font = (slot.Format?.FontSize is { } value) && LookValues.IsWidth(value) ? value : DefaultFontSize;
        var limit = slot.Width is { } max ? Math.Max(max, 1) : Double.PositiveInfinity;
        var width = 0d;
        var lines = 0d;
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            var length = LengthOf(line, font);
            width = Math.Max(width, Math.Min(length, limit));
            lines += Math.Max(Math.Ceiling(length / limit), 1);
        }

        return new DiagramSize(width, (slot.MaxLines is { } count) && (count > 0) ? Math.Min(lines, count) * font * LineHeight : lines * font * LineHeight);
    }

    private static double LengthOf(ReadOnlySpan<char> text, double font)
    {
        var narrow = 0;
        var wide = 0;
        foreach (var letter in text)
        {
            if (letter < FirstWide)
            {
                narrow++;
            }
            else if (!Char.IsLowSurrogate(letter))
            {
                wide++;
            }
        }

        return (narrow * font * NarrowWidth) + (wide * font);
    }
}
