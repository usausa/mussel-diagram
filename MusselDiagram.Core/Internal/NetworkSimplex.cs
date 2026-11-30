namespace MusselDiagram.Internal;

internal static class NetworkSimplex
{
    private const int PauseInterval = 64;

    public static async ValueTask<int[]> RankAsync(int count, (int Source, int Target, int Weight)[] edges, LayoutBudget budget, CancellationToken cancellationToken)
    {
        var solver = new Solver(count, edges);
        if ((count <= 1) || (edges.Length == 0))
        {
            return solver.Ranks;
        }

        solver.FeasibleTree();
        solver.Label();
        var limit = Math.Max(1000, count * 20);
        for (var i = 0; i < limit; i++)
        {
            var leaving = solver.LeaveEdge();
            var entering = leaving < 0 ? -1 : solver.EnterEdge(leaving);
            if (entering < 0)
            {
                break;
            }

            solver.Exchange(leaving, entering);
            if ((i % PauseInterval) == PauseInterval - 1)
            {
                await budget.PauseAsync(cancellationToken).ConfigureAwait(true);
            }
        }

        solver.Normalize();
        return solver.Ranks;
    }

    private sealed class Solver
    {
        private readonly int count;

        private readonly (int Source, int Target, int Weight)[] edges;

        private readonly List<int>[] incident;

        private readonly bool[] treeEdges;

        private readonly int[] cuts;

        private readonly int[] low;

        private readonly int[] lim;

        private readonly int[] parentEdges;

        private readonly List<int> postorder = [];

        public Solver(int count, (int Source, int Target, int Weight)[] edges)
        {
            this.count = count;
            this.edges = edges;
            incident = new List<int>[count];
            for (var i = 0; i < count; i++)
            {
                incident[i] = [];
            }

            for (var i = 0; i < edges.Length; i++)
            {
                incident[edges[i].Source].Add(i);
                incident[edges[i].Target].Add(i);
            }

            treeEdges = new bool[edges.Length];
            cuts = new int[edges.Length];
            low = new int[count];
            lim = new int[count];
            parentEdges = new int[count];
            Ranks = LongestPath();
        }

        public int[] Ranks { get; }

        public void FeasibleTree()
        {
            var inTree = new bool[count];
            inTree[0] = true;
            while (Tighten(inTree) < count)
            {
                var best = -1;
                var bestSlack = Int32.MaxValue;
                for (var i = 0; i < edges.Length; i++)
                {
                    if (inTree[edges[i].Source] == inTree[edges[i].Target])
                    {
                        continue;
                    }

                    var slack = Slack(i);
                    if (slack < bestSlack)
                    {
                        best = i;
                        bestSlack = slack;
                    }
                }

                var delta = inTree[edges[best].Source] ? bestSlack : -bestSlack;
                for (var v = 0; v < count; v++)
                {
                    if (inTree[v])
                    {
                        Ranks[v] += delta;
                    }
                }
            }
        }

        public void Label()
        {
            AssignLowLim();
            AssignCutValues();
        }

        public int LeaveEdge()
        {
            for (var i = 0; i < edges.Length; i++)
            {
                if (treeEdges[i] && (cuts[i] < 0))
                {
                    return i;
                }
            }

            return -1;
        }

        public int EnterEdge(int leaving)
        {
            var source = edges[leaving].Source;
            var target = edges[leaving].Target;
            var tail = source;
            var flip = false;
            if (lim[source] > lim[target])
            {
                tail = target;
                flip = true;
            }

            var best = -1;
            var bestSlack = Int32.MaxValue;
            for (var i = 0; i < edges.Length; i++)
            {
                if ((flip != IsDescendant(edges[i].Source, tail)) || (flip == IsDescendant(edges[i].Target, tail)))
                {
                    continue;
                }

                var slack = Slack(i);
                if (slack < bestSlack)
                {
                    best = i;
                    bestSlack = slack;
                }
            }

            return best;
        }

        public void Exchange(int leaving, int entering)
        {
            treeEdges[leaving] = false;
            treeEdges[entering] = true;
            Label();
            for (var i = postorder.Count - 2; i >= 0; i--)
            {
                var v = postorder[i];
                var (source, target, _) = edges[parentEdges[v]];
                Ranks[v] = source == v ? Ranks[target] - 1 : Ranks[source] + 1;
            }
        }

        public void Normalize()
        {
            var minimum = Ranks.Min();
            for (var i = 0; i < count; i++)
            {
                Ranks[i] -= minimum;
            }
        }

        private int[] LongestPath()
        {
            var ranks = new int[count];
            var outgoing = new int[count];
            foreach (var (source, _, _) in edges)
            {
                outgoing[source]++;
            }

            var queue = new Queue<int>();
            for (var v = 0; v < count; v++)
            {
                if (outgoing[v] == 0)
                {
                    queue.Enqueue(v);
                }
            }

            while (queue.Count > 0)
            {
                var v = queue.Dequeue();
                var rank = Int32.MaxValue;
                foreach (var i in incident[v])
                {
                    if (edges[i].Source == v)
                    {
                        rank = Math.Min(rank, ranks[edges[i].Target] - 1);
                    }
                }

                ranks[v] = rank == Int32.MaxValue ? 0 : rank;
                foreach (var i in incident[v])
                {
                    if ((edges[i].Target == v) && (--outgoing[edges[i].Source] == 0))
                    {
                        queue.Enqueue(edges[i].Source);
                    }
                }
            }

            return ranks;
        }

        private int Slack(int edge) => Ranks[edges[edge].Target] - Ranks[edges[edge].Source] - 1;

        private int Other(int edge, int node) => edges[edge].Source == node ? edges[edge].Target : edges[edge].Source;

        private bool IsDescendant(int node, int root) => (low[root] <= lim[node]) && (lim[node] <= lim[root]);

        private int Tighten(bool[] inTree)
        {
            var stack = new Stack<int>();
            var size = 0;
            for (var v = 0; v < count; v++)
            {
                if (inTree[v])
                {
                    stack.Push(v);
                    size++;
                }
            }

            while (stack.Count > 0)
            {
                var v = stack.Pop();
                foreach (var i in incident[v])
                {
                    var w = Other(i, v);
                    if (!inTree[w] && (Slack(i) == 0))
                    {
                        inTree[w] = true;
                        treeEdges[i] = true;
                        size++;
                        stack.Push(w);
                    }
                }
            }

            return size;
        }

        private void AssignLowLim()
        {
            var visited = new bool[count];
            var cursors = new int[count];
            var stack = new Stack<int>();
            var next = 1;
            postorder.Clear();
            visited[0] = true;
            parentEdges[0] = -1;
            low[0] = next;
            stack.Push(0);
            while (stack.Count > 0)
            {
                var v = stack.Peek();
                var list = incident[v];
                var advanced = false;
                while (cursors[v] < list.Count)
                {
                    var i = list[cursors[v]++];
                    if (!treeEdges[i])
                    {
                        continue;
                    }

                    var w = Other(i, v);
                    if (visited[w])
                    {
                        continue;
                    }

                    visited[w] = true;
                    parentEdges[w] = i;
                    low[w] = next;
                    stack.Push(w);
                    advanced = true;
                    break;
                }

                if (!advanced)
                {
                    lim[v] = next++;
                    postorder.Add(v);
                    stack.Pop();
                }
            }
        }

        private void AssignCutValues()
        {
            for (var k = 0; k < postorder.Count - 1; k++)
            {
                var child = postorder[k];
                var parentEdge = parentEdges[child];
                var childIsTail = edges[parentEdge].Source == child;
                var cut = edges[parentEdge].Weight;
                foreach (var i in incident[child])
                {
                    if (i == parentEdge)
                    {
                        continue;
                    }

                    var isOut = edges[i].Source == child;
                    var pointsToHead = isOut == childIsTail;
                    cut += pointsToHead ? edges[i].Weight : -edges[i].Weight;
                    if (treeEdges[i])
                    {
                        cut += pointsToHead ? -cuts[i] : cuts[i];
                    }
                }

                cuts[parentEdge] = cut;
            }
        }
    }
}
