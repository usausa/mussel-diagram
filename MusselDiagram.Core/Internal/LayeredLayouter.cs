namespace MusselDiagram.Internal;

internal static class LayeredLayouter
{
    private const double EdgeSpacing = 10;

    private const int MaxRounds = 12;

    private const double FractionScale = 0.98;

    public static async ValueTask<LevelPlacement> ArrangeAsync(LayoutLevel level, LayoutAxes axes, double spacing, double layerSpacing, LayoutBudget budget, CancellationToken cancellationToken)
    {
        var nodes = level.Nodes;
        var placement = new LevelPlacement(nodes.Length);
        var offset = 0d;
        foreach (var component in LayoutValues.Components(level, axes))
        {
            var layout = new Component(level, component, axes, spacing, layerSpacing);
            await layout.RunAsync(budget, cancellationToken).ConfigureAwait(true);
            var minimum = Double.PositiveInfinity;
            var maximum = Double.NegativeInfinity;
            for (var i = 0; i < component.Length; i++)
            {
                var half = axes.Along(nodes[component[i]]) / 2;
                minimum = Math.Min(minimum, layout.Along[i] - half);
                maximum = Math.Max(maximum, layout.Along[i] + half);
            }

            for (var i = 0; i < component.Length; i++)
            {
                var node = nodes[component[i]];
                placement.Positions[component[i]] = axes.ToPoint(layout.Along[i] - (axes.Along(node) / 2) - minimum + offset, layout.Across[i], node);
            }

            offset += maximum - minimum + spacing;
        }

        return placement;
    }

    private readonly record struct Segment(int Upper, int Lower, double UpperFraction, double LowerFraction);

    private sealed class Component
    {
        private readonly LayoutAxes axes;

        private readonly double spacing;

        private readonly double layerSpacing;

        private readonly int real;

        private readonly List<(int Source, int Target, double SourceFraction, double TargetFraction, double Label)> edges = [];

        private readonly List<double> sizes = [];

        private readonly List<double> thicknesses = [];

        private readonly List<int> layerOf = [];

        private readonly List<double> starts = [];

        private readonly List<Segment> segments = [];

        private readonly List<List<int>> ups = [];

        private readonly List<List<int>> downs = [];

        private List<int>[] layers = [];

        private int[] positions = [];

        private double[] extras = [];

        public Component(LayoutLevel level, int[] members, LayoutAxes axes, double spacing, double layerSpacing)
        {
            this.axes = axes;
            this.spacing = spacing;
            this.layerSpacing = layerSpacing;
            real = members.Length;
            var local = new Dictionary<int, int>(real);
            for (var i = 0; i < real; i++)
            {
                local[members[i]] = i;
                var node = level.Nodes[members[i]];
                AddNode(axes.Along(node), axes.Across(node), 0, axes.Center(level.Places[members[i]]));
            }

            foreach (var edge in level.Edges)
            {
                if ((edge.Source == edge.Target) || !local.TryGetValue(edge.Source, out var source) || !local.TryGetValue(edge.Target, out var target))
                {
                    continue;
                }

                edges.Add((source, target, Fraction(edge.SourcePort, sizes[source]), Fraction(edge.TargetPort, sizes[target]), axes.Vertical ? edge.LabelSize.Height : edge.LabelSize.Width));
            }

            Along = new double[real];
            Across = new double[real];
        }

        public double[] Along { get; }

        public double[] Across { get; }

        public async ValueTask RunAsync(LayoutBudget budget, CancellationToken cancellationToken)
        {
            var reversed = RemoveCycles();
            var ranks = await NetworkSimplex.RankAsync(real, Simplify(reversed), budget, cancellationToken).ConfigureAwait(true);
            for (var i = 0; i < real; i++)
            {
                layerOf[i] = ranks[i];
            }

            var count = real == 0 ? 0 : ranks.Max() + 1;
            extras = new double[Math.Max(count, 1)];
            for (var i = 0; i < edges.Count; i++)
            {
                AddEdge(i, reversed[i]);
            }

            BuildLayers(count);
            await OrderAsync(budget, cancellationToken).ConfigureAwait(true);
            var coordinates = Coordinates();
            await budget.PauseAsync(cancellationToken).ConfigureAwait(true);
            var depth = new double[count];
            for (var i = 0; i < real; i++)
            {
                depth[layerOf[i]] = Math.Max(depth[layerOf[i]], thicknesses[i]);
            }

            var top = new double[count];
            for (var layer = 1; layer < count; layer++)
            {
                top[layer] = top[layer - 1] + depth[layer - 1] + layerSpacing + extras[layer - 1];
            }

            for (var i = 0; i < real; i++)
            {
                Along[i] = coordinates[i];
                Across[i] = top[layerOf[i]] + ((depth[layerOf[i]] - thicknesses[i]) / 2);
            }
        }

        private double Fraction(DiagramPoint port, double size) => size > 0 ? Math.Clamp(axes.PortAlong(port) / size, 0, 1) : 0.5;

        private void AddNode(double size, double thickness, int layer, double start)
        {
            sizes.Add(size);
            thicknesses.Add(thickness);
            layerOf.Add(layer);
            starts.Add(start);
            ups.Add([]);
            downs.Add([]);
        }

        private bool[] RemoveCycles()
        {
            var removed = new bool[real];
            var outDegree = new int[real];
            var inDegree = new int[real];
            foreach (var (source, target, _, _, _) in edges)
            {
                outDegree[source]++;
                inDegree[target]++;
            }

            var head = new List<int>(real);
            var tail = new List<int>(real);
            var remaining = real;
            while (remaining > 0)
            {
                var changed = true;
                while (changed)
                {
                    changed = false;
                    for (var v = 0; v < real; v++)
                    {
                        if (!removed[v] && (outDegree[v] == 0))
                        {
                            Remove(v);
                            tail.Add(v);
                            changed = true;
                        }
                        else if (!removed[v] && (inDegree[v] == 0))
                        {
                            Remove(v);
                            head.Add(v);
                            changed = true;
                        }
                    }
                }

                if (remaining == 0)
                {
                    break;
                }

                var best = -1;
                for (var v = 0; v < real; v++)
                {
                    if (!removed[v] && ((best < 0) || (outDegree[v] - inDegree[v] > outDegree[best] - inDegree[best]) ||
                        ((outDegree[v] - inDegree[v] == outDegree[best] - inDegree[best]) && (starts[v] < starts[best]))))
                    {
                        best = v;
                    }
                }

                Remove(best);
                head.Add(best);
            }

            var order = new int[real];
            for (var i = 0; i < head.Count; i++)
            {
                order[head[i]] = i;
            }

            for (var i = 0; i < tail.Count; i++)
            {
                order[tail[i]] = real - 1 - i;
            }

            var reversed = new bool[edges.Count];
            for (var i = 0; i < edges.Count; i++)
            {
                reversed[i] = order[edges[i].Source] > order[edges[i].Target];
            }

            return reversed;

            void Remove(int v)
            {
                removed[v] = true;
                remaining--;
                foreach (var (source, target, _, _, _) in edges)
                {
                    if ((source == v) && !removed[target])
                    {
                        inDegree[target]--;
                    }
                    else if ((target == v) && !removed[source])
                    {
                        outDegree[source]--;
                    }
                }
            }
        }

        private (int Source, int Target, int Weight)[] Simplify(bool[] reversed)
        {
            var weights = new Dictionary<(int, int), int>();
            for (var i = 0; i < edges.Count; i++)
            {
                var key = reversed[i] ? (edges[i].Target, edges[i].Source) : (edges[i].Source, edges[i].Target);
                weights[key] = weights.GetValueOrDefault(key) + 1;
            }

            return [.. weights.OrderBy(static x => x.Key.Item1).ThenBy(static x => x.Key.Item2).Select(static x => (x.Key.Item1, x.Key.Item2, x.Value))];
        }

        private void AddEdge(int index, bool reversed)
        {
            var (source, target, sourceFraction, targetFraction, label) = edges[index];
            var upper = reversed ? target : source;
            var lower = reversed ? source : target;
            var upperFraction = reversed ? targetFraction : sourceFraction;
            var lowerFraction = reversed ? sourceFraction : targetFraction;
            var first = layerOf[upper];
            var last = layerOf[lower];
            var previous = upper;
            var previousFraction = upperFraction;
            for (var layer = first + 1; layer < last; layer++)
            {
                var dummy = sizes.Count;
                AddNode(0, 0, layer, starts[upper] + ((starts[lower] - starts[upper]) * (layer - first) / (last - first)));
                AddSegment(previous, dummy, previousFraction, 0.5);
                previous = dummy;
                previousFraction = 0.5;
            }

            AddSegment(previous, lower, previousFraction, lowerFraction);
            if (label > 0)
            {
                var gap = first + ((last - first - 1) / 2);
                extras[gap] = Math.Max(extras[gap], label);
            }
        }

        private void AddSegment(int upper, int lower, double upperFraction, double lowerFraction)
        {
            downs[upper].Add(segments.Count);
            ups[lower].Add(segments.Count);
            segments.Add(new Segment(upper, lower, upperFraction, lowerFraction));
        }

        private void BuildLayers(int count)
        {
            layers = new List<int>[count];
            for (var layer = 0; layer < count; layer++)
            {
                layers[layer] = [];
            }

            for (var v = 0; v < sizes.Count; v++)
            {
                layers[layerOf[v]].Add(v);
            }

            foreach (var layer in layers)
            {
                layer.Sort((x, y) =>
                {
                    var compare = starts[x].CompareTo(starts[y]);
                    return compare != 0 ? compare : x.CompareTo(y);
                });
            }

            positions = new int[sizes.Count];
            Index();
        }

        private void Index()
        {
            foreach (var layer in layers)
            {
                for (var k = 0; k < layer.Count; k++)
                {
                    positions[layer[k]] = k;
                }
            }
        }

        private async ValueTask OrderAsync(LayoutBudget budget, CancellationToken cancellationToken)
        {
            if (layers.Length < 2)
            {
                return;
            }

            var best = Snapshot();
            var bestCrossings = Crossings();
            var stale = 0;
            for (var round = 0; (round < MaxRounds) && (bestCrossings > 0) && (stale < 2); round++)
            {
                for (var layer = 1; layer < layers.Length; layer++)
                {
                    Reorder(layer, true);
                }

                for (var layer = layers.Length - 2; layer >= 0; layer--)
                {
                    Reorder(layer, false);
                }

                var crossings = Crossings();
                if (crossings < bestCrossings)
                {
                    best = Snapshot();
                    bestCrossings = crossings;
                    stale = 0;
                }
                else
                {
                    stale++;
                }

                await budget.PauseAsync(cancellationToken).ConfigureAwait(true);
            }

            for (var layer = 0; layer < layers.Length; layer++)
            {
                layers[layer] = best[layer];
            }

            Index();
        }

        private List<int>[] Snapshot() => [.. layers.Select(static x => new List<int>(x))];

        private void Reorder(int layer, bool upward)
        {
            var nodes = layers[layer];
            var keys = new double[nodes.Count];
            var movable = new List<int>(nodes.Count);
            for (var k = 0; k < nodes.Count; k++)
            {
                var list = upward ? ups[nodes[k]] : downs[nodes[k]];
                if (list.Count == 0)
                {
                    keys[k] = Double.NaN;
                    continue;
                }

                var sum = 0d;
                foreach (var index in list)
                {
                    var segment = segments[index];
                    sum += upward ? positions[segment.Upper] + (segment.UpperFraction * FractionScale) : positions[segment.Lower] + (segment.LowerFraction * FractionScale);
                }

                keys[k] = sum / list.Count;
                movable.Add(k);
            }

            movable.Sort((x, y) =>
            {
                var compare = keys[x].CompareTo(keys[y]);
                return compare != 0 ? compare : x.CompareTo(y);
            });
            var ordered = new int[nodes.Count];
            var next = 0;
            for (var k = 0; k < nodes.Count; k++)
            {
                ordered[k] = Double.IsNaN(keys[k]) ? nodes[k] : nodes[movable[next++]];
            }

            for (var k = 0; k < ordered.Length; k++)
            {
                nodes[k] = ordered[k];
                positions[ordered[k]] = k;
            }
        }

        private long Crossings()
        {
            var total = 0L;
            for (var layer = 0; layer < layers.Length - 1; layer++)
            {
                var pairs = new List<(double Upper, double Lower)>();
                foreach (var v in layers[layer])
                {
                    foreach (var index in downs[v])
                    {
                        var segment = segments[index];
                        pairs.Add((positions[segment.Upper] + (segment.UpperFraction * FractionScale), positions[segment.Lower] + (segment.LowerFraction * FractionScale)));
                    }
                }

                pairs.Sort((x, y) =>
                {
                    var compare = x.Upper.CompareTo(y.Upper);
                    return compare != 0 ? compare : x.Lower.CompareTo(y.Lower);
                });
                total += Inversions([.. pairs.Select(static x => x.Lower)]);
            }

            return total;
        }

        private static long Inversions(double[] values) => SortCounting(values, new double[values.Length], 0, values.Length);

        private static long SortCounting(double[] values, double[] buffer, int start, int end)
        {
            if (end - start < 2)
            {
                return 0;
            }

            var middle = (start + end) / 2;
            var count = SortCounting(values, buffer, start, middle) + SortCounting(values, buffer, middle, end);
            int left = start, right = middle, k = start;
            while ((left < middle) && (right < end))
            {
                if (values[right] < values[left])
                {
                    count += middle - left;
                    buffer[k++] = values[right++];
                }
                else
                {
                    buffer[k++] = values[left++];
                }
            }

            while (left < middle)
            {
                buffer[k++] = values[left++];
            }

            while (right < end)
            {
                buffer[k++] = values[right++];
            }

            Array.Copy(buffer, start, values, start, end - start);
            return count;
        }

        private double[] Coordinates()
        {
            var total = sizes.Count;
            var predecessors = new List<int>[total];
            var successors = new List<int>[total];
            for (var v = 0; v < total; v++)
            {
                predecessors[v] = [.. ups[v].Select(x => segments[x].Upper).Distinct()];
                successors[v] = [.. downs[v].Select(x => segments[x].Lower).Distinct()];
            }

            var conflicts = Conflicts(predecessors);
            var results = new double[4][];
            var slot = 0;
            foreach (var down in (ReadOnlySpan<bool>)[false, true])
            {
                foreach (var right in (ReadOnlySpan<bool>)[false, true])
                {
                    var order = down ? layers.AsEnumerable().Reverse() : layers;
                    var layering = order.Select(x => right ? Enumerable.Reverse(x).ToList() : [.. x]).ToList();
                    var roots = Align(layering, conflicts, down ? successors : predecessors);
                    var xs = Compact(layering, roots);
                    if (right)
                    {
                        for (var v = 0; v < total; v++)
                        {
                            xs[v] = -xs[v];
                        }
                    }

                    results[slot++] = xs;
                }
            }

            var smallest = 0;
            var smallestWidth = Double.PositiveInfinity;
            for (var k = 0; k < 4; k++)
            {
                var width = Width(results[k]);
                if (width < smallestWidth)
                {
                    smallestWidth = width;
                    smallest = k;
                }
            }

            var alignMinimum = results[smallest].Min();
            var alignMaximum = results[smallest].Max();
            for (var k = 0; k < 4; k++)
            {
                if (k == smallest)
                {
                    continue;
                }

                var delta = (k % 2) == 0 ? alignMinimum - results[k].Min() : alignMaximum - results[k].Max();
                for (var v = 0; v < total; v++)
                {
                    results[k][v] += delta;
                }
            }

            var balanced = new double[total];
            var values = new double[4];
            for (var v = 0; v < total; v++)
            {
                for (var k = 0; k < 4; k++)
                {
                    values[k] = results[k][v];
                }

                Array.Sort(values);
                balanced[v] = (values[1] + values[2]) / 2;
            }

            return balanced;
        }

        private double Width(double[] xs)
        {
            var minimum = Double.PositiveInfinity;
            var maximum = Double.NegativeInfinity;
            for (var v = 0; v < xs.Length; v++)
            {
                minimum = Math.Min(minimum, xs[v] - (sizes[v] / 2));
                maximum = Math.Max(maximum, xs[v] + (sizes[v] / 2));
            }

            return maximum - minimum;
        }

        private HashSet<(int First, int Second)> Conflicts(List<int>[] predecessors)
        {
            var conflicts = new HashSet<(int First, int Second)>();
            for (var layer = 1; layer < layers.Length; layer++)
            {
                var previousLength = layers[layer - 1].Count;
                var nodes = layers[layer];
                var k0 = 0;
                var scan = 0;
                for (var i = 0; i < nodes.Count; i++)
                {
                    var v = nodes[i];
                    var inner = v >= real ? predecessors[v].FirstOrDefault(x => x >= real, -1) : -1;
                    var k1 = inner >= 0 ? positions[inner] : previousLength;
                    if ((inner < 0) && (i != nodes.Count - 1))
                    {
                        continue;
                    }

                    for (var s = scan; s <= i; s++)
                    {
                        var current = nodes[s];
                        foreach (var u in predecessors[current])
                        {
                            var position = positions[u];
                            if (((position < k0) || (k1 < position)) && !((u >= real) && (current >= real)))
                            {
                                conflicts.Add(u < current ? (u, current) : (current, u));
                            }
                        }
                    }

                    scan = i + 1;
                    k0 = k1;
                }
            }

            return conflicts;
        }

        private static int[] Align(List<List<int>> layering, HashSet<(int First, int Second)> conflicts, List<int>[] neighbors)
        {
            var total = neighbors.Length;
            var roots = new int[total];
            var aligns = new int[total];
            var order = new int[total];
            foreach (var layer in layering)
            {
                for (var k = 0; k < layer.Count; k++)
                {
                    roots[layer[k]] = layer[k];
                    aligns[layer[k]] = layer[k];
                    order[layer[k]] = k;
                }
            }

            foreach (var layer in layering)
            {
                var previous = -1;
                foreach (var v in layer)
                {
                    var ws = neighbors[v];
                    if (ws.Count == 0)
                    {
                        continue;
                    }

                    var sorted = ws.OrderBy(x => order[x]).ToList();
                    var middle = (sorted.Count - 1) / 2.0;
                    for (var i = (int)Math.Floor(middle); i <= (int)Math.Ceiling(middle); i++)
                    {
                        var w = sorted[i];
                        if ((aligns[v] == v) && (previous < order[w]) && !conflicts.Contains(v < w ? (v, w) : (w, v)))
                        {
                            aligns[w] = v;
                            aligns[v] = roots[v] = roots[w];
                            previous = order[w];
                        }
                    }
                }
            }

            return roots;
        }

        private double[] Compact(List<List<int>> layering, int[] roots)
        {
            var total = roots.Length;
            var weights = new Dictionary<(int, int), double>();
            var incoming = new Dictionary<int, List<int>>();
            var outgoing = new Dictionary<int, List<int>>();
            var blocks = new HashSet<int>();
            foreach (var layer in layering)
            {
                for (var k = 0; k < layer.Count; k++)
                {
                    blocks.Add(roots[layer[k]]);
                    if (k == 0)
                    {
                        continue;
                    }

                    var u = roots[layer[k - 1]];
                    var v = roots[layer[k]];
                    var separation = Separation(layer[k], layer[k - 1]);
                    if (weights.TryGetValue((u, v), out var existing))
                    {
                        weights[(u, v)] = Math.Max(existing, separation);
                        continue;
                    }

                    weights[(u, v)] = separation;
                    Edges(outgoing, u).Add(v);
                    Edges(incoming, v).Add(u);
                }
            }

            var sorted = new List<int>(blocks.Count);
            var pending = new Dictionary<int, int>();
            var ready = new Queue<int>();
            foreach (var block in blocks.Order())
            {
                pending[block] = incoming.TryGetValue(block, out var list) ? list.Count : 0;
                if (pending[block] == 0)
                {
                    ready.Enqueue(block);
                }
            }

            while (ready.Count > 0)
            {
                var block = ready.Dequeue();
                sorted.Add(block);
                if (!outgoing.TryGetValue(block, out var list))
                {
                    continue;
                }

                foreach (var next in list)
                {
                    if (--pending[next] == 0)
                    {
                        ready.Enqueue(next);
                    }
                }
            }

            var xs = new double[total];
            foreach (var block in sorted)
            {
                var value = 0d;
                if (incoming.TryGetValue(block, out var list))
                {
                    foreach (var previous in list)
                    {
                        value = Math.Max(value, xs[previous] + weights[(previous, block)]);
                    }
                }

                xs[block] = value;
            }

            for (var i = sorted.Count - 1; i >= 0; i--)
            {
                var block = sorted[i];
                if (!outgoing.TryGetValue(block, out var list))
                {
                    continue;
                }

                var minimum = Double.PositiveInfinity;
                foreach (var next in list)
                {
                    minimum = Math.Min(minimum, xs[next] - weights[(block, next)]);
                }

                xs[block] = Math.Max(xs[block], minimum);
            }

            for (var v = 0; v < total; v++)
            {
                xs[v] = xs[roots[v]];
            }

            return xs;

            static List<int> Edges(Dictionary<int, List<int>> map, int key)
            {
                if (!map.TryGetValue(key, out var list))
                {
                    list = [];
                    map[key] = list;
                }

                return list;
            }
        }

        private double Separation(int v, int w) =>
            (sizes[v] / 2) + ((v >= real ? EdgeSpacing : spacing) / 2) + ((w >= real ? EdgeSpacing : spacing) / 2) + (sizes[w] / 2);
    }
}
