namespace MusselDiagram.Internal;

internal static class MindMapLayouter
{
    public static LevelPlacement Arrange(LayoutLevel level, double spacing, double levelSpacing)
    {
        var nodes = level.Nodes;
        var places = level.Places;
        var count = nodes.Length;
        var placement = new LevelPlacement(count);
        var parents = new int[count];
        Array.Fill(parents, -1);
        foreach (var edge in level.Edges)
        {
            if ((edge.Source != edge.Target) && (parents[edge.Target] < 0) && !IsAncestor(parents, edge.Target, edge.Source))
            {
                parents[edge.Target] = edge.Source;
            }
        }

        var children = ChildrenOf(parents);
        var roots = new List<int>();
        for (var i = 0; i < count; i++)
        {
            if (parents[i] < 0)
            {
                roots.Add(i);
            }
        }

        roots.Sort((x, y) => Compare(places, x, y));
        var top = 0d;
        foreach (var root in roots)
        {
            var members = Place(nodes, places, children, root, new DiagramPoint(-nodes[root].Width / 2, 0), spacing, levelSpacing, placement.Positions);
            var upper = Double.PositiveInfinity;
            var lower = Double.NegativeInfinity;
            foreach (var i in members)
            {
                upper = Math.Min(upper, placement.Positions[i].Y);
                lower = Math.Max(lower, placement.Positions[i].Y + nodes[i].Height);
            }

            foreach (var i in members)
            {
                placement.Positions[i] = new DiagramPoint(placement.Positions[i].X, placement.Positions[i].Y + top - upper);
            }

            top += lower - upper + spacing;
        }

        return placement;
    }

    public static DiagramPoint[] Place(LevelNode[] nodes, LevelNode[] places, int[] parents, double spacing, double levelSpacing)
    {
        var positions = new DiagramPoint[nodes.Length];
        Place(nodes, places, ChildrenOf(parents), 0, new DiagramPoint(nodes[0].X, nodes[0].Y), spacing, levelSpacing, positions);
        return positions;
    }

    private static List<int> Place(LevelNode[] nodes, LevelNode[] places, List<int>[] children, int root, DiagramPoint origin, double spacing, double levelSpacing, DiagramPoint[] positions)
    {
        var order = new List<int> { root };
        for (var i = 0; i < order.Count; i++)
        {
            order.AddRange(children[order[i]]);
        }

        var bands = new double[nodes.Length];
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var node = order[i];
            bands[node] = Math.Max(nodes[node].Height, Band(children[node]));
        }

        var sides = new int[nodes.Length];
        var center = places[root].X + (places[root].Width / 2);
        var right = 0d;
        var left = 0d;
        var open = new List<int>();
        foreach (var child in children[root])
        {
            var offset = places[child].X + (places[child].Width / 2) - center;
            if (Math.Abs(offset) <= places[child].Width / 2)
            {
                open.Add(child);
            }
            else if (offset > 0)
            {
                sides[child] = 1;
                right += bands[child] + spacing;
            }
            else
            {
                sides[child] = -1;
                left += bands[child] + spacing;
            }
        }

        open.Sort((x, y) => Compare(places, x, y));
        foreach (var child in open)
        {
            if (left < right)
            {
                sides[child] = -1;
                left += bands[child] + spacing;
            }
            else
            {
                sides[child] = 1;
                right += bands[child] + spacing;
            }
        }

        positions[root] = origin;
        foreach (var node in order)
        {
            if (node == root)
            {
                Stack(node, 1);
                Stack(node, -1);
            }
            else
            {
                foreach (var child in children[node])
                {
                    sides[child] = sides[node];
                }

                Stack(node, sides[node]);
            }
        }

        return order;

        double Band(List<int> list)
        {
            if (list.Count == 0)
            {
                return 0;
            }

            var sum = spacing * (list.Count - 1);
            foreach (var child in list)
            {
                sum += bands[child];
            }

            return sum;
        }

        void Stack(int parent, int side)
        {
            var list = children[parent].FindAll(x => sides[x] == side);
            if (list.Count == 0)
            {
                return;
            }

            list.Sort((x, y) => Compare(places, x, y));
            var position = positions[parent];
            var top = position.Y + (nodes[parent].Height / 2) - (Band(list) / 2);
            foreach (var child in list)
            {
                var column = side > 0 ? position.X + nodes[parent].Width + levelSpacing : position.X - levelSpacing - nodes[child].Width;
                positions[child] = new DiagramPoint(column, top + (bands[child] / 2) - (nodes[child].Height / 2));
                top += bands[child] + spacing;
            }
        }
    }

    private static List<int>[] ChildrenOf(int[] parents)
    {
        var children = new List<int>[parents.Length];
        for (var i = 0; i < parents.Length; i++)
        {
            children[i] = [];
        }

        for (var i = 0; i < parents.Length; i++)
        {
            if (parents[i] >= 0)
            {
                children[parents[i]].Add(i);
            }
        }

        return children;
    }

    private static bool IsAncestor(int[] parents, int ancestor, int node)
    {
        for (var current = node; current >= 0; current = parents[current])
        {
            if (current == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    private static int Compare(LevelNode[] places, int x, int y)
    {
        var compare = (places[x].Y + (places[x].Height / 2)).CompareTo(places[y].Y + (places[y].Height / 2));
        return compare != 0 ? compare : x.CompareTo(y);
    }
}
