namespace MusselDiagram.Internal;

using Microsoft.AspNetCore.Components.Rendering;

internal static class Svg
{
    public static void AddDarkIcon(RenderTreeBuilder builder, int sequence, string cssClass, string iconId, double x, double y, double width, double height)
    {
        builder.OpenRegion(sequence);
        builder.OpenElement(0, "use");
        builder.AddAttribute(1, "class", cssClass);
        builder.AddAttribute(2, "href", $"#{iconId}-dark");
        if (x != 0)
        {
            builder.AddAttribute(3, "x", Number(x));
        }

        if (y != 0)
        {
            builder.AddAttribute(4, "y", Number(y));
        }

        builder.AddAttribute(5, "width", Number(width));
        builder.AddAttribute(6, "height", Number(height));
        builder.CloseElement();
        builder.CloseRegion();
    }

    public static string Number(double value) => LinkRouting.Format(value);

    public static string Translate(double x, double y) => $"translate({Number(x)},{Number(y)})";

    public static DiagramRect PreviewBox(DiagramSize size)
    {
        double width = 18;
        double height = 12;
        if ((size.Width > 0) && (size.Height > 0) && Double.IsFinite(size.Width) && Double.IsFinite(size.Height))
        {
            if ((size.Width * 12) >= (size.Height * 18))
            {
                height = Math.Max(18 * size.Height / size.Width, 2);
            }
            else
            {
                width = Math.Max(12 * size.Width / size.Height, 2);
            }
        }

        return new DiagramRect(12 - (width / 2), 12 - (height / 2), width, height);
    }

    public static string Outline(IEnumerable<DiagramRect> boxes)
    {
        var all = boxes.ToList();
        var left = all.Min(static x => x.X);
        var top = all.Min(static x => x.Y);
        var width = all.Max(static x => x.Right) - left;
        var height = all.Max(static x => x.Bottom) - top;
        var scale = 20 / Math.Max(1, Math.Max(width, height));
        var x = 12 - (width * scale / 2);
        var y = 12 - (height * scale / 2);
        return String.Concat(all.Select(box => $"M{Number(x + ((box.X - left) * scale))},{Number(y + ((box.Y - top) * scale))}h{Number(Math.Max(1, box.Width * scale))}v{Number(Math.Max(1, box.Height * scale))}h{Number(-Math.Max(1, box.Width * scale))}z"));
    }

    public static double PreviewRadius(double radius, DiagramSize size)
    {
        var box = PreviewBox(size);
        return LookValues.LimitRadius(radius * box.Width / size.Width, box.Width, box.Height);
    }

    public static string? Dash(DiagramDash dash) => dash switch
    {
        DiagramDash.Dashed => "6 4",
        DiagramDash.Dotted => "2 3",
        _ => null
    };

    public static string? ShapeStyle(string? fill, string? stroke)
    {
        var style = string.Empty;
        if (fill is not null)
        {
            style += $"--mussel-diagram-shape-fill: {fill};";
        }

        if (stroke is not null)
        {
            style += $"--mussel-diagram-shape-stroke: {stroke};";
        }

        return style.Length == 0 ? null : style;
    }
}
