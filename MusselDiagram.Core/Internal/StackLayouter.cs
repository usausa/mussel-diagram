namespace MusselDiagram.Internal;

internal static class StackLayouter
{
    private const double Tolerance = 1e-6;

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
        var order = Order(level, horizontal, wrap, spacing);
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

    private static int[] Order(LayoutLevel level, bool horizontal, int wrap, double spacing)
    {
        var places = level.Places;
        var lines = wrap < places.Length ? Lines(level, horizontal, wrap) ?? Bands(places, horizontal, spacing) : new double[places.Length];
        int[] order = [.. Enumerable.Range(0, places.Length)];
        Array.Sort(order, (x, y) =>
        {
            var compare = lines[x].CompareTo(lines[y]);
            if (compare == 0)
            {
                compare = AlongCenter(places[x], horizontal).CompareTo(AlongCenter(places[y], horizontal));
            }

            if (compare == 0)
            {
                compare = CrossCenter(places[x], horizontal).CompareTo(CrossCenter(places[y], horizontal));
            }

            return compare != 0 ? compare : x.CompareTo(y);
        });
        return order;
    }

    private static double[] Bands(LevelNode[] places, bool horizontal, double spacing)
    {
        var band = Math.Max(1, places.Max(x => Across(x, horizontal) + spacing));
        return [.. places.Select(x => Math.Floor(CrossCenter(x, horizontal) / band))];
    }

    private static double[]? Lines(LayoutLevel level, bool horizontal, int wrap)
    {
        var lines = new List<(double Start, double End, int Count)>();
        foreach (var place in level.Places.Where((_, i) => level.Settled?[i] ?? true).OrderBy(x => Cross(x, horizontal)))
        {
            var start = Cross(place, horizontal);
            var end = start + Across(place, horizontal);
            if ((lines.Count > 0) && (start < lines[^1].End - Tolerance))
            {
                lines[^1] = lines[^1] with { End = Math.Max(lines[^1].End, end), Count = lines[^1].Count + 1 };
            }
            else
            {
                lines.Add((start, end, 1));
            }
        }

        if ((lines.Count == 0) || lines.Exists(x => x.Count > wrap) || ((level.Settled is null) && lines.SkipLast(1).Any(x => x.Count < wrap)))
        {
            return null;
        }

        return [.. level.Places.Select(x => LineOf(CrossCenter(x, horizontal)))];

        double LineOf(double center)
        {
            if (center < lines[0].Start)
            {
                return -1;
            }

            var i = lines.FindIndex(x => center <= x.End);
            return i switch
            {
                < 0 => lines.Count,
                > 0 when center < (lines[i - 1].End + lines[i].Start) / 2 => i - 1,
                _ => i
            };
        }
    }

    private static double Cross(in LevelNode node, bool horizontal) => horizontal ? node.Y : node.X;

    private static double Along(in LevelNode node, bool horizontal) => horizontal ? node.Width : node.Height;

    private static double Across(in LevelNode node, bool horizontal) => horizontal ? node.Height : node.Width;

    private static double AlongCenter(in LevelNode node, bool horizontal) => horizontal ? node.X + (node.Width / 2) : node.Y + (node.Height / 2);

    private static double CrossCenter(in LevelNode node, bool horizontal) => horizontal ? node.Y + (node.Height / 2) : node.X + (node.Width / 2);
}
