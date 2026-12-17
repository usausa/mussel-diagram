namespace MusselDiagram.Internal;

internal static class TreeLayouter
{
    public static LevelPlacement Arrange(LayoutLevel level, LayoutAxes axes, double spacing, double levelSpacing)
    {
        var nodes = level.Nodes;
        var count = nodes.Length;
        var placement = new LevelPlacement(count);
        if (count == 0)
        {
            return placement;
        }

        var walker = new Walker(count + 1, spacing);
        for (var i = 0; i < count; i++)
        {
            walker.Size[i] = axes.Along(nodes[i]);
        }

        Build(level, axes, walker);
        walker.Run();

        var depths = walker.Depths();
        var thickness = new double[count];
        var deepest = 0;
        for (var i = 0; i < count; i++)
        {
            deepest = Math.Max(deepest, depths[i]);
            thickness[depths[i]] = Math.Max(thickness[depths[i]], axes.Across(nodes[i]));
        }

        var starts = new double[deepest + 1];
        for (var d = 1; d <= deepest; d++)
        {
            starts[d] = starts[d - 1] + thickness[d - 1] + levelSpacing;
        }

        for (var i = 0; i < count; i++)
        {
            placement.Positions[i] = axes.ToPoint(walker.X[i] - (walker.Size[i] / 2), starts[depths[i]], nodes[i]);
        }

        return placement;
    }

    public static DiagramPoint[] Place(LevelNode[] nodes, LevelNode[] places, int[] parents, LayoutAxes axes, double spacing, double levelSpacing)
    {
        var edges = new LevelEdge[nodes.Length - 1];
        for (var i = 1; i < nodes.Length; i++)
        {
            edges[i - 1] = new LevelEdge(parents[i], i, default, default, default);
        }

        var positions = Arrange(new LayoutLevel(nodes, edges, 0) { Places = places }, axes, spacing, levelSpacing).Positions;
        var offsetX = nodes[0].X - positions[0].X;
        var offsetY = nodes[0].Y - positions[0].Y;
        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = new DiagramPoint(positions[i].X + offsetX, positions[i].Y + offsetY);
        }

        return positions;
    }

    private static void Build(LayoutLevel level, LayoutAxes axes, Walker walker)
    {
        var places = level.Places;
        var count = places.Length;
        var root = count;
        var ranks = new int[count];
        var sorted = new int[count];
        for (var i = 0; i < count; i++)
        {
            sorted[i] = i;
        }

        Array.Sort(sorted, (x, y) =>
        {
            var compare = axes.Center(places[x]).CompareTo(axes.Center(places[y]));
            return compare != 0 ? compare : x.CompareTo(y);
        });
        for (var i = 0; i < count; i++)
        {
            ranks[sorted[i]] = i;
        }

        var targets = new List<int>[count];
        var incoming = new int[count];
        for (var i = 0; i < count; i++)
        {
            targets[i] = [];
        }

        foreach (var edge in level.Edges)
        {
            if ((edge.Source == edge.Target) || targets[edge.Source].Contains(edge.Target))
            {
                continue;
            }

            targets[edge.Source].Add(edge.Target);
            incoming[edge.Target]++;
        }

        var visited = new bool[count];
        var queue = new Queue<int>();
        foreach (var index in sorted)
        {
            if (incoming[index] == 0)
            {
                Attach(index);
            }
        }

        foreach (var index in sorted)
        {
            if (!visited[index])
            {
                Attach(index);
            }
        }

        walker.Children[root].Sort((x, y) => ranks[x].CompareTo(ranks[y]));
        walker.Number();

        void Attach(int start)
        {
            visited[start] = true;
            walker.Link(root, start);
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                var kids = targets[current].Where(x => !visited[x]).OrderBy(x => ranks[x]).ToList();
                foreach (var kid in kids)
                {
                    visited[kid] = true;
                    walker.Link(current, kid);
                    queue.Enqueue(kid);
                }
            }
        }
    }

    private sealed class Walker
    {
        private readonly int root;

        private readonly double spacing;

        private readonly int[] parent;

        private readonly int[] number;

        private readonly double[] prelim;

        private readonly double[] mod;

        private readonly double[] shift;

        private readonly double[] change;

        private readonly int[] thread;

        private readonly int[] ancestor;

        public Walker(int count, double spacing)
        {
            root = count - 1;
            this.spacing = spacing;
            Size = new double[count];
            X = new double[count];
            Children = new List<int>[count];
            parent = new int[count];
            number = new int[count];
            prelim = new double[count];
            mod = new double[count];
            shift = new double[count];
            change = new double[count];
            thread = new int[count];
            ancestor = new int[count];
            for (var i = 0; i < count; i++)
            {
                Children[i] = [];
                parent[i] = -1;
                thread[i] = -1;
                ancestor[i] = i;
            }
        }

        public double[] Size { get; }

        public double[] X { get; }

        public List<int>[] Children { get; }

        public void Link(int from, int to)
        {
            parent[to] = from;
            Children[from].Add(to);
        }

        public void Number()
        {
            foreach (var list in Children)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    number[list[i]] = i + 1;
                }
            }
        }

        public void Run()
        {
            FirstWalk(root);
            SecondWalk(root, -prelim[root]);
        }

        public int[] Depths()
        {
            var depths = new int[Size.Length];
            var queue = new Queue<int>();
            depths[root] = -1;
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var child in Children[current])
                {
                    depths[child] = depths[current] + 1;
                    queue.Enqueue(child);
                }
            }

            return depths;
        }

        private double Distance(int left, int right) => ((Size[left] + Size[right]) / 2) + spacing;

        private int LeftSibling(int v)
        {
            var p = parent[v];
            return (p >= 0) && (number[v] > 1) ? Children[p][number[v] - 2] : -1;
        }

        private int NextLeft(int v) => Children[v].Count > 0 ? Children[v][0] : thread[v];

        private int NextRight(int v) => Children[v].Count > 0 ? Children[v][^1] : thread[v];

        private void FirstWalk(int start)
        {
            var next = new int[Size.Length];
            var defaults = new int[Size.Length];
            var stack = new Stack<int>();
            stack.Push(start);
            while (stack.Count > 0)
            {
                var v = stack.Peek();
                var kids = Children[v];
                if (next[v] < kids.Count)
                {
                    if (next[v] == 0)
                    {
                        defaults[v] = kids[0];
                    }

                    stack.Push(kids[next[v]++]);
                    continue;
                }

                stack.Pop();
                Finish(v);
                if (stack.Count > 0)
                {
                    var p = stack.Peek();
                    defaults[p] = Apportion(v, defaults[p]);
                }
            }
        }

        private void Finish(int v)
        {
            var kids = Children[v];
            var left = LeftSibling(v);
            if (kids.Count == 0)
            {
                prelim[v] = left >= 0 ? prelim[left] + Distance(left, v) : 0;
                return;
            }

            ExecuteShifts(v);
            var midpoint = (prelim[kids[0]] + prelim[kids[^1]]) / 2;
            if (left >= 0)
            {
                prelim[v] = prelim[left] + Distance(left, v);
                mod[v] = prelim[v] - midpoint;
            }
            else
            {
                prelim[v] = midpoint;
            }
        }

        private int Apportion(int v, int defaultAncestor)
        {
            var w = LeftSibling(v);
            if (w < 0)
            {
                return defaultAncestor;
            }

            var vip = v;
            var vop = v;
            var vim = w;
            var vom = Children[parent[v]][0];
            var sip = mod[vip];
            var sop = mod[vop];
            var sim = mod[vim];
            var som = mod[vom];
            while ((NextRight(vim) >= 0) && (NextLeft(vip) >= 0))
            {
                vim = NextRight(vim);
                vip = NextLeft(vip);
                vom = NextLeft(vom);
                vop = NextRight(vop);
                ancestor[vop] = v;
                var gap = (prelim[vim] + sim) - (prelim[vip] + sip) + Distance(vim, vip);
                if (gap > 0)
                {
                    MoveSubtree(parent[ancestor[vim]] == parent[v] ? ancestor[vim] : defaultAncestor, v, gap);
                    sip += gap;
                    sop += gap;
                }

                sim += mod[vim];
                sip += mod[vip];
                som += mod[vom];
                sop += mod[vop];
            }

            if ((NextRight(vim) >= 0) && (NextRight(vop) < 0))
            {
                thread[vop] = NextRight(vim);
                mod[vop] += sim - sop;
            }

            if ((NextLeft(vip) >= 0) && (NextLeft(vom) < 0))
            {
                thread[vom] = NextLeft(vip);
                mod[vom] += sip - som;
                defaultAncestor = v;
            }

            return defaultAncestor;
        }

        private void MoveSubtree(int left, int right, double gap)
        {
            var subtrees = number[right] - number[left];
            change[right] -= gap / subtrees;
            shift[right] += gap;
            change[left] += gap / subtrees;
            prelim[right] += gap;
            mod[right] += gap;
        }

        private void ExecuteShifts(int v)
        {
            var total = 0d;
            var changes = 0d;
            var kids = Children[v];
            for (var i = kids.Count - 1; i >= 0; i--)
            {
                var w = kids[i];
                prelim[w] += total;
                mod[w] += total;
                changes += change[w];
                total += shift[w] + changes;
            }
        }

        private void SecondWalk(int start, double offset)
        {
            var stack = new Stack<(int Node, double Offset)>();
            stack.Push((start, offset));
            while (stack.Count > 0)
            {
                var (v, at) = stack.Pop();
                X[v] = prelim[v] + at;
                foreach (var w in Children[v])
                {
                    stack.Push((w, at + mod[v]));
                }
            }
        }
    }
}
