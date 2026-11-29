namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed record LinkLabel(string Slot, string Text, bool IsDefault, double? Width, int MaxLines, DiagramTextFormat? Format, string? KeepWithNext);

internal sealed record LinkLabelGroup(DiagramLinkLabelPlacement Placement, double Distance, DiagramLinkLabelSide Side, DiagramLinkLabelPosition? Moved, DiagramPoint Point, DiagramPoint Tangent, ImmutableArray<LinkLabel> Labels);

internal static class LinkLabelLayout
{
    public const int CurveSteps = 24;

    private static readonly DiagramLinkLabelSlot DefaultSlot = new() { Name = "label" };

    public static ImmutableArray<DiagramLinkLabelSlot> SlotsOf(DiagramLinkType? type) =>
        (type is null) || type.Slots.IsEmpty ? [DefaultSlot] : type.Slots;

    public static ImmutableArray<LinkLabelGroup> Arrange(DiagramLink link, DiagramLinkType? type, DiagramLineForm form)
    {
        var slots = SlotsOf(type);
        var groups = new List<(DiagramLinkLabelPlacement Placement, double Distance, DiagramLinkLabelSide Side, DiagramLinkLabelPosition? Moved, ImmutableArray<LinkLabel>.Builder Labels)>();
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var text = i == 0 ? link.Label : link.Texts.GetValueOrDefault(slot.Name);
            var isDefault = false;
            if (String.IsNullOrEmpty(text))
            {
                if (String.IsNullOrEmpty(slot.DefaultText))
                {
                    continue;
                }

                text = slot.DefaultText;
                isDefault = true;
            }

            DiagramLinkLabelPosition? moved = link.LabelPositions.TryGetValue(slot.Name, out var position) ? position : null;
            var distance = slot.Placement == DiagramLinkLabelPlacement.Middle ? 0 : Math.Max(slot.Distance, 0);
            var index = groups.FindIndex(x => (x.Placement == slot.Placement) && x.Distance.Equals(distance) && (x.Side == slot.Side) && (x.Moved == moved));
            if (index < 0)
            {
                groups.Add((slot.Placement, distance, slot.Side, moved, ImmutableArray.CreateBuilder<LinkLabel>()));
                index = groups.Count - 1;
            }

            var keep = slot.KeepWithNext.IsDefaultOrEmpty ? null : String.Join(' ', slot.KeepWithNext);
            groups[index].Labels.Add(new LinkLabel(slot.Name, text, isDefault, slot.Width is { } width ? Math.Max(width, 1) : null, slot.MaxLines ?? 0, slot.Format, keep));
        }

        if (groups.Count == 0)
        {
            return [];
        }

        var points = Polyline(link.Route, form);
        var builder = ImmutableArray.CreateBuilder<LinkLabelGroup>(groups.Count);
        foreach (var (placement, distance, side, moved, labels) in groups)
        {
            var (point, tangent) = moved is { } at ? PointAlong(points, placement, Math.Max(at.Along, 0), Math.Clamp(at.Along, 0, 1)) : PointAlong(points, placement, distance);
            builder.Add(new LinkLabelGroup(placement, distance, side, moved, point, tangent, labels.ToImmutable()));
        }

        return builder.MoveToImmutable();
    }

    public static ImmutableArray<DiagramPoint> Polyline(ImmutableArray<DiagramPoint> route, DiagramLineForm form)
    {
        if (route.IsDefaultOrEmpty)
        {
            return [];
        }

        if ((form != DiagramLineForm.Curved) || (route.Length != 4))
        {
            return route;
        }

        var builder = ImmutableArray.CreateBuilder<DiagramPoint>(CurveSteps + 1);
        for (var i = 0; i <= CurveSteps; i++)
        {
            var t = (double)i / CurveSteps;
            var u = 1 - t;
            var a = u * u * u;
            var b = 3 * u * u * t;
            var c = 3 * u * t * t;
            var d = t * t * t;
            builder.Add(new DiagramPoint(
                (a * route[0].X) + (b * route[1].X) + (c * route[2].X) + (d * route[3].X),
                (a * route[0].Y) + (b * route[1].Y) + (c * route[2].Y) + (d * route[3].Y)));
        }

        return builder.MoveToImmutable();
    }

    public static (DiagramPoint Point, DiagramPoint Tangent) PointAlong(ImmutableArray<DiagramPoint> points, DiagramLinkLabelPlacement placement, double distance, double ratio = 0.5)
    {
        if (points.IsDefaultOrEmpty)
        {
            return (default, default);
        }

        var total = 0d;
        for (var i = 1; i < points.Length; i++)
        {
            total += Length(points[i - 1], points[i]);
        }

        var at = placement switch
        {
            DiagramLinkLabelPlacement.Source => Math.Min(distance, total),
            DiagramLinkLabelPlacement.Target => Math.Max(total - distance, 0),
            _ => total * ratio
        };
        var last = -1;
        for (var i = 1; i < points.Length; i++)
        {
            var length = Length(points[i - 1], points[i]);
            if (length <= 0)
            {
                continue;
            }

            if (at <= length)
            {
                return At(points[i - 1], points[i], at / length);
            }

            at -= length;
            last = i;
        }

        return last < 0 ? (points[0], default) : At(points[last - 1], points[last], 1);
    }

    private static (DiagramPoint Point, DiagramPoint Tangent) At(DiagramPoint from, DiagramPoint to, double t)
    {
        var length = Length(from, to);
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        return (new DiagramPoint(from.X + (dx * t), from.Y + (dy * t)), new DiagramPoint(dx / length, dy / length));
    }

    private static double Length(DiagramPoint a, DiagramPoint b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
