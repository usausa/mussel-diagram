namespace MusselDiagram.Internal;

internal static class StackLayouter
{
    public static LevelPlacement Arrange(LayoutLevel level, DiagramStackLayout layout, bool[]? resized = null, double[]? least = null)
    {
        var nodes = level.Nodes;
        var count = nodes.Length;
        var placement = new LevelPlacement(count);
        if (count == 0)
        {
            return placement;
        }

        var horizontal = layout.Direction == DiagramStackDirection.Horizontal;
        var spacing = LayoutValues.Positive(layout.Spacing);
        var wrap = (layout.Wrap > 0) && (layout.Wrap < count) ? layout.Wrap : count;
        var order = Order(nodes, horizontal, wrap < count, spacing);
        var sizes = layout.Alignment == DiagramStackAlignment.Stretch ? new DiagramSize[count] : null;
        var cross = 0d;
        for (var start = 0; start < count; start += wrap)
        {
            var end = Math.Min(start + wrap, count);
            var thickness = 0d;
            var chosen = 0d;
            for (var k = start; k < end; k++)
            {
                var across = Across(nodes[order[k]], horizontal);
                thickness = Math.Max(thickness, across);
                if ((resized is not null) && resized[order[k]])
                {
                    chosen = Math.Max(chosen, across);
                }
            }

            if (sizes is not null)
            {
                thickness = chosen > 0 ? chosen : thickness;
                for (var k = start; (least is not null) && (k < end); k++)
                {
                    thickness = Math.Max(thickness, least[order[k]]);
                }
            }

            var along = 0d;
            for (var k = start; k < end; k++)
            {
                var index = order[k];
                var node = nodes[index];
                var offset = layout.Alignment switch
                {
                    DiagramStackAlignment.Center => (thickness - Across(node, horizontal)) / 2,
                    DiagramStackAlignment.End => thickness - Across(node, horizontal),
                    _ => 0
                };
                placement.Positions[index] = horizontal ? new DiagramPoint(along, cross + offset) : new DiagramPoint(cross + offset, along);
                sizes?[index] = horizontal ? new DiagramSize(node.Width, thickness) : new DiagramSize(thickness, node.Height);

                along += Along(node, horizontal) + spacing;
            }

            cross += thickness + spacing;
        }

        placement.Sizes = sizes;
        return placement;
    }

    private static int[] Order(LevelNode[] nodes, bool horizontal, bool wrapped, double spacing)
    {
        var count = nodes.Length;
        var order = new int[count];
        var band = 1d;
        for (var i = 0; i < count; i++)
        {
            order[i] = i;
            band = Math.Max(band, Across(nodes[i], horizontal) + spacing);
        }

        Array.Sort(order, (x, y) =>
        {
            if (wrapped)
            {
                var line = Math.Floor(CrossCenter(nodes[x], horizontal) / band).CompareTo(Math.Floor(CrossCenter(nodes[y], horizontal) / band));
                if (line != 0)
                {
                    return line;
                }
            }

            var compare = AlongCenter(nodes[x], horizontal).CompareTo(AlongCenter(nodes[y], horizontal));
            if (compare != 0)
            {
                return compare;
            }

            compare = CrossCenter(nodes[x], horizontal).CompareTo(CrossCenter(nodes[y], horizontal));
            return compare != 0 ? compare : x.CompareTo(y);
        });
        return order;
    }

    private static double Along(in LevelNode node, bool horizontal) => horizontal ? node.Width : node.Height;

    private static double Across(in LevelNode node, bool horizontal) => horizontal ? node.Height : node.Width;

    private static double AlongCenter(in LevelNode node, bool horizontal) => horizontal ? node.X + (node.Width / 2) : node.Y + (node.Height / 2);

    private static double CrossCenter(in LevelNode node, bool horizontal) => horizontal ? node.Y + (node.Height / 2) : node.X + (node.Width / 2);
}
