namespace MusselDiagram.Internal;

internal static class ForceLayouter
{
    private const double Theta = 0.8;

    private const int MaxDepth = 24;

    private const int PauseInterval = 8;

    private const double GoldenAngle = 2.399963229728653;

    public static async ValueTask<LevelPlacement> ArrangeAsync(LayoutLevel level, int iterations, double spacing, LayoutBudget budget, CancellationToken cancellationToken)
    {
        var nodes = level.Nodes;
        var placement = new LevelPlacement(nodes.Length);
        var offset = 0d;
        foreach (var component in LayoutValues.Components(level, new LayoutAxes(DiagramLayoutDirection.Down)))
        {
            var simulation = new Simulation(level, component, spacing);
            await simulation.RunAsync(iterations, budget, cancellationToken).ConfigureAwait(true);
            var left = Double.PositiveInfinity;
            var top = Double.PositiveInfinity;
            var right = Double.NegativeInfinity;
            for (var i = 0; i < component.Length; i++)
            {
                var node = nodes[component[i]];
                left = Math.Min(left, simulation.X[i] - (node.Width / 2));
                top = Math.Min(top, simulation.Y[i] - (node.Height / 2));
                right = Math.Max(right, simulation.X[i] + (node.Width / 2));
            }

            for (var i = 0; i < component.Length; i++)
            {
                var node = nodes[component[i]];
                placement.Positions[component[i]] = new DiagramPoint(simulation.X[i] - (node.Width / 2) - left + offset, simulation.Y[i] - (node.Height / 2) - top);
            }

            offset += right - left + spacing;
        }

        return placement;
    }

    private sealed class Simulation
    {
        private readonly int count;

        private readonly double ideal;

        private readonly double[] radius;

        private readonly double[] moveX;

        private readonly double[] moveY;

        private readonly List<(int Source, int Target)> edges = [];

        private readonly QuadTree tree;

        public Simulation(LayoutLevel level, int[] members, double spacing)
        {
            count = members.Length;
            ideal = Math.Max(spacing, 1);
            X = new double[count];
            Y = new double[count];
            radius = new double[count];
            moveX = new double[count];
            moveY = new double[count];
            tree = new QuadTree(count);
            var local = new Dictionary<int, int>(count);
            var seen = new Dictionary<(long, long), int>();
            for (var i = 0; i < count; i++)
            {
                var node = level.Nodes[members[i]];
                local[members[i]] = i;
                X[i] = node.X + (node.Width / 2);
                Y[i] = node.Y + (node.Height / 2);
                radius[i] = Math.Max(node.Width, node.Height) / 2;
                var key = ((long)Math.Round(X[i]), (long)Math.Round(Y[i]));
                var copies = seen.GetValueOrDefault(key);
                seen[key] = copies + 1;
                if (copies > 0)
                {
                    var distance = ideal * Math.Sqrt(copies);
                    X[i] += Math.Cos(copies * GoldenAngle) * distance;
                    Y[i] += Math.Sin(copies * GoldenAngle) * distance;
                }
            }

            var pairs = new HashSet<(int, int)>();
            foreach (var edge in level.Edges)
            {
                if ((edge.Source != edge.Target) && local.TryGetValue(edge.Source, out var source) && local.TryGetValue(edge.Target, out var target) &&
                    pairs.Add(source < target ? (source, target) : (target, source)))
                {
                    edges.Add((source, target));
                }
            }
        }

        public double[] X { get; }

        public double[] Y { get; }

        public async ValueTask RunAsync(int iterations, LayoutBudget budget, CancellationToken cancellationToken)
        {
            if (count < 2)
            {
                return;
            }

            var left = X.Min();
            var right = X.Max();
            var top = Y.Min();
            var bottom = Y.Max();
            var initial = Math.Max(Math.Max(right - left, bottom - top), ideal * Math.Sqrt(count)) / 10;
            for (var iteration = 0; iteration < iterations; iteration++)
            {
                Array.Clear(moveX);
                Array.Clear(moveY);
                tree.Build(X, Y, radius);
                for (var i = 0; i < count; i++)
                {
                    Repel(i);
                }

                foreach (var (source, target) in edges)
                {
                    var dx = X[target] - X[source];
                    var dy = Y[target] - Y[source];
                    var distance = Math.Sqrt((dx * dx) + (dy * dy));
                    var gap = distance - radius[source] - radius[target];
                    if ((gap <= 0) || (distance <= 0))
                    {
                        continue;
                    }

                    var force = gap * gap / ideal / distance;
                    moveX[source] += dx * force;
                    moveY[source] += dy * force;
                    moveX[target] -= dx * force;
                    moveY[target] -= dy * force;
                }

                var temperature = initial * (1 - ((double)iteration / iterations));
                for (var i = 0; i < count; i++)
                {
                    var length = Math.Sqrt((moveX[i] * moveX[i]) + (moveY[i] * moveY[i]));
                    if (length <= 0)
                    {
                        continue;
                    }

                    var step = Math.Min(length, temperature) / length;
                    X[i] += moveX[i] * step;
                    Y[i] += moveY[i] * step;
                }

                if ((iteration % PauseInterval) == PauseInterval - 1)
                {
                    await budget.PauseAsync(cancellationToken).ConfigureAwait(true);
                }
            }
        }

        private void Repel(int i)
        {
            var stack = tree.Stack;
            stack.Clear();
            stack.Push(0);
            while (stack.Count > 0)
            {
                var cell = stack.Pop();
                var mass = tree.Count[cell];
                if ((mass == 0) || (tree.Item[cell] == i))
                {
                    continue;
                }

                var dx = X[i] - (tree.MassX[cell] / mass);
                var dy = Y[i] - (tree.MassY[cell] / mass);
                var distance = Math.Sqrt((dx * dx) + (dy * dy));
                var leaf = tree.First[cell] < 0;
                var inside = (Math.Abs(X[i] - tree.CenterX[cell]) <= tree.Half[cell]) && (Math.Abs(Y[i] - tree.CenterY[cell]) <= tree.Half[cell]);
                if (!leaf && (inside || ((tree.Half[cell] * 2) >= Theta * distance)))
                {
                    for (var child = 0; child < 4; child++)
                    {
                        stack.Push(tree.First[cell] + child);
                    }

                    continue;
                }

                if (distance <= 1e-9)
                {
                    dx = Math.Cos(i * GoldenAngle);
                    dy = Math.Sin(i * GoldenAngle);
                    distance = 1;
                }

                var gap = Math.Max(distance - radius[i] - (tree.Radius[cell] / mass), 1);
                var force = mass * ideal * ideal / gap / distance;
                moveX[i] += dx * force;
                moveY[i] += dy * force;
            }
        }
    }

    private sealed class QuadTree(int capacity)
    {
        private int used;

        public Stack<int> Stack { get; } = new();

        public double[] CenterX { get; private set; } = new double[(capacity * 4) + 1];

        public double[] CenterY { get; private set; } = new double[(capacity * 4) + 1];

        public double[] Half { get; private set; } = new double[(capacity * 4) + 1];

        public double[] MassX { get; private set; } = new double[(capacity * 4) + 1];

        public double[] MassY { get; private set; } = new double[(capacity * 4) + 1];

        public double[] Radius { get; private set; } = new double[(capacity * 4) + 1];

        public int[] Count { get; private set; } = new int[(capacity * 4) + 1];

        public int[] First { get; private set; } = new int[(capacity * 4) + 1];

        public int[] Item { get; private set; } = new int[(capacity * 4) + 1];

        public void Build(double[] xs, double[] ys, double[] radii)
        {
            var left = xs.Min();
            var right = xs.Max();
            var top = ys.Min();
            var bottom = ys.Max();
            used = 0;
            New((left + right) / 2, (top + bottom) / 2, (Math.Max(right - left, bottom - top) / 2) + 1);
            for (var i = 0; i < xs.Length; i++)
            {
                Insert(i, xs[i], ys[i], radii[i]);
            }
        }

        private int New(double x, double y, double half)
        {
            if (used == Count.Length)
            {
                Grow();
            }

            var cell = used++;
            CenterX[cell] = x;
            CenterY[cell] = y;
            Half[cell] = half;
            MassX[cell] = 0;
            MassY[cell] = 0;
            Radius[cell] = 0;
            Count[cell] = 0;
            First[cell] = -1;
            Item[cell] = -1;
            return cell;
        }

        private void Insert(int item, double x, double y, double radius)
        {
            var cell = 0;
            for (var depth = 0; ; depth++)
            {
                Add(cell, x, y, radius);
                if (First[cell] < 0)
                {
                    if (Count[cell] == 1)
                    {
                        Item[cell] = item;
                        return;
                    }

                    if (depth >= MaxDepth)
                    {
                        Item[cell] = -1;
                        return;
                    }

                    var existing = Item[cell];
                    Item[cell] = -1;
                    Split(cell);
                    if (existing >= 0)
                    {
                        var target = ChildOf(cell, MassX[cell] - x, MassY[cell] - y);
                        Add(target, MassX[cell] - x, MassY[cell] - y, Radius[cell] - radius);
                        Item[target] = existing;
                    }
                }

                cell = ChildOf(cell, x, y);
            }
        }

        private void Add(int cell, double x, double y, double radius)
        {
            MassX[cell] += x;
            MassY[cell] += y;
            Radius[cell] += radius;
            Count[cell]++;
        }

        private void Split(int cell)
        {
            var half = Half[cell] / 2;
            var first = New(CenterX[cell] - half, CenterY[cell] - half, half);
            New(CenterX[cell] + half, CenterY[cell] - half, half);
            New(CenterX[cell] - half, CenterY[cell] + half, half);
            New(CenterX[cell] + half, CenterY[cell] + half, half);
            First[cell] = first;
        }

        private int ChildOf(int cell, double x, double y) =>
            First[cell] + (x >= CenterX[cell] ? 1 : 0) + (y >= CenterY[cell] ? 2 : 0);

        private void Grow()
        {
            var size = Count.Length * 2;
            CenterX = Resize(CenterX, size);
            CenterY = Resize(CenterY, size);
            Half = Resize(Half, size);
            MassX = Resize(MassX, size);
            MassY = Resize(MassY, size);
            Radius = Resize(Radius, size);
            Count = Resize(Count, size);
            First = Resize(First, size);
            Item = Resize(Item, size);

            static T[] Resize<T>(T[] array, int length)
            {
                var resized = new T[length];
                Array.Copy(array, resized, array.Length);
                return resized;
            }
        }
    }
}
