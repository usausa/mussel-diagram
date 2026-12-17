namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal static class LayoutDriver
{
    private static readonly TimeSpan Slice = TimeSpan.FromMilliseconds(16);

    public static async ValueTask<DiagramLayoutResult> ArrangeAsync(DiagramLayoutRequest request, IDiagramLayout layout, CancellationToken cancellationToken)
    {
        var run = new Run(request, new LayoutBudget(Slice));
        if (!request.Nodes.IsDefaultOrEmpty)
        {
            await run.ArrangeAsync(request.Nodes, layout, cancellationToken).ConfigureAwait(true);
        }

        return run.Error is { } error ? new DiagramLayoutResult { Error = error } : run.ToResult();
    }

    private sealed class Run
    {
        private readonly DiagramLayoutRequest request;

        private readonly LayoutBudget budget;

        private readonly Dictionary<string, string?> parents = new(StringComparer.Ordinal);

        private readonly Dictionary<string, DiagramSize> sizes = new(StringComparer.Ordinal);

        private readonly ImmutableDictionary<string, DiagramPoint>.Builder positions = ImmutableDictionary.CreateBuilder<string, DiagramPoint>(StringComparer.Ordinal);

        private readonly ImmutableDictionary<string, DiagramSize>.Builder resized = ImmutableDictionary.CreateBuilder<string, DiagramSize>(StringComparer.Ordinal);

        public Run(DiagramLayoutRequest request, LayoutBudget budget)
        {
            this.request = request;
            this.budget = budget;
            Register(request.Nodes);
        }

        public string? Error { get; private set; }

        public DiagramLayoutResult ToResult() => new() { Positions = positions.ToImmutable(), Sizes = resized.ToImmutable() };

        public async ValueTask ArrangeAsync(ImmutableArray<DiagramLayoutNode> nodes, IDiagramLayout layout, CancellationToken cancellationToken)
        {
            var stack = new Stack<Level>();
            stack.Push(new Level(nodes, null, layout));
            while (stack.Count > 0)
            {
                var level = stack.Peek();
                if (level.Next < level.Children.Length)
                {
                    var child = level.Children[level.Next++];
                    if (!child.Children.IsDefaultOrEmpty)
                    {
                        stack.Push(new Level(child.Children, child, child.Layout ?? level.Layout));
                    }

                    continue;
                }

                stack.Pop();
                var content = await ArrangeLevelAsync(level.Children, level.Parent, level.Layout, cancellationToken).ConfigureAwait(true);
                if (Error is not null)
                {
                    return;
                }

                if (level.Parent is { } parent)
                {
                    var size = new DiagramSize(Math.Max(content.Width, parent.MinSize?.Width ?? 0), Math.Max(content.Height, parent.MinSize?.Height ?? 0));
                    sizes[parent.Id] = size;
                    resized[parent.Id] = size;
                }
            }
        }

        private async ValueTask<DiagramSize> ArrangeLevelAsync(ImmutableArray<DiagramLayoutNode> children, DiagramLayoutNode? parent, IDiagramLayout layout, CancellationToken cancellationToken)
        {
            var (level, links) = CreateLevel(children, parent?.Id);
            LevelPlacement placement;
            if (layout is ILevelLayout builtIn)
            {
                placement = await builtIn.ArrangeLevelAsync(level, budget, cancellationToken).ConfigureAwait(true);
            }
            else
            {
                placement = await ArrangeExternalAsync(layout, children, level, links, cancellationToken).ConfigureAwait(true);
                if (Error is not null)
                {
                    return default;
                }
            }

            await budget.PauseAsync(cancellationToken).ConfigureAwait(true);
            return Place(children, parent, placement);
        }

        private void Register(ImmutableArray<DiagramLayoutNode> nodes)
        {
            var stack = new Stack<(DiagramLayoutNode Node, string? Parent)>();
            Push(nodes, null);
            while (stack.Count > 0)
            {
                var (node, parent) = stack.Pop();
                if (!parents.TryAdd(node.Id, parent))
                {
                    continue;
                }

                sizes[node.Id] = new DiagramSize(node.Bounds.Width, node.Bounds.Height);
                Push(node.Children, node.Id);
            }

            void Push(ImmutableArray<DiagramLayoutNode> children, string? parent)
            {
                if (children.IsDefaultOrEmpty)
                {
                    return;
                }

                for (var i = children.Length - 1; i >= 0; i--)
                {
                    stack.Push((children[i], parent));
                }
            }
        }

        private (LayoutLevel Level, List<DiagramLayoutLink> Links) CreateLevel(ImmutableArray<DiagramLayoutNode> children, string? parentId)
        {
            var index = new Dictionary<string, int>(children.Length, StringComparer.Ordinal);
            var nodes = new LevelNode[children.Length];
            var places = new LevelNode[children.Length];
            for (var i = 0; i < children.Length; i++)
            {
                var child = children[i];
                index[child.Id] = i;
                var size = sizes[child.Id];
                nodes[i] = new LevelNode(child.Bounds.X, child.Bounds.Y, size.Width, size.Height);
                places[i] = nodes[i] with { Width = child.Bounds.Width, Height = child.Bounds.Height };
            }

            var edges = new List<LevelEdge>();
            var links = new List<DiagramLayoutLink>();
            if (!request.Links.IsDefaultOrEmpty)
            {
                foreach (var link in request.Links)
                {
                    var source = Lift(link.Source, parentId, index, out var sourceLifted);
                    var target = Lift(link.Target, parentId, index, out var targetLifted);
                    if ((source < 0) || (target < 0) || (source == target))
                    {
                        continue;
                    }

                    var sourcePort = sourceLifted ? null : link.SourcePort;
                    var targetPort = targetLifted ? null : link.TargetPort;
                    edges.Add(new LevelEdge(source, target, PortOf(children[source], sourcePort, nodes[source]), PortOf(children[target], targetPort, nodes[target]), link.LabelSize));
                    links.Add(link with { Source = children[source].Id, SourcePort = sourcePort, Target = children[target].Id, TargetPort = targetPort });
                }
            }

            return (new LayoutLevel(nodes, [.. edges], request.GridSize) { Places = places }, links);
        }

        private int Lift(string id, string? parentId, Dictionary<string, int> index, out bool lifted)
        {
            lifted = false;
            var current = id;
            while (parents.TryGetValue(current, out var parent))
            {
                if (String.Equals(parent, parentId, StringComparison.Ordinal))
                {
                    return index.GetValueOrDefault(current, -1);
                }

                if (parent is null)
                {
                    return -1;
                }

                current = parent;
                lifted = true;
            }

            return -1;
        }

        private static DiagramPoint PortOf(DiagramLayoutNode node, string? portId, in LevelNode level)
        {
            if ((portId is not null) && !node.Ports.IsDefaultOrEmpty)
            {
                foreach (var port in node.Ports)
                {
                    if (String.Equals(port.Id, portId, StringComparison.Ordinal))
                    {
                        return port.Position;
                    }
                }
            }

            return new DiagramPoint(level.Width / 2, level.Height / 2);
        }

        private async ValueTask<LevelPlacement> ArrangeExternalAsync(IDiagramLayout layout, ImmutableArray<DiagramLayoutNode> children, LayoutLevel level, List<DiagramLayoutLink> links, CancellationToken cancellationToken)
        {
            var nodes = ImmutableArray.CreateBuilder<DiagramLayoutNode>(children.Length);
            for (var i = 0; i < children.Length; i++)
            {
                var child = children[i];
                nodes.Add(child with { Bounds = child.Bounds with { Width = level.Nodes[i].Width, Height = level.Nodes[i].Height }, Children = [] });
            }

            var result = await layout.ArrangeAsync(new DiagramLayoutRequest { Nodes = nodes.MoveToImmutable(), Links = [.. links], GridSize = level.GridSize }, cancellationToken).ConfigureAwait(true);
            var placement = new LevelPlacement(children.Length);
            if (result.Error is { } error)
            {
                Error = error;
                return placement;
            }

            DiagramSize[]? stretched = null;
            for (var i = 0; i < children.Length; i++)
            {
                var id = children[i].Id;
                var node = level.Nodes[i];
                placement.Positions[i] = result.Positions.TryGetValue(id, out var position) ? position : new DiagramPoint(node.X, node.Y);
                if (result.Sizes.TryGetValue(id, out var size))
                {
                    stretched ??= [.. level.Nodes.Select(static x => new DiagramSize(x.Width, x.Height))];
                    stretched[i] = size;
                }
            }

            placement.Sizes = stretched;
            return placement;
        }

        private DiagramSize Place(ImmutableArray<DiagramLayoutNode> children, DiagramLayoutNode? parent, LevelPlacement placement)
        {
            var padding = parent?.Padding ?? default;
            var left = Double.PositiveInfinity;
            var top = Double.PositiveInfinity;
            for (var i = 0; i < children.Length; i++)
            {
                left = Math.Min(left, placement.Positions[i].X);
                top = Math.Min(top, placement.Positions[i].Y);
            }

            var right = 0d;
            var bottom = 0d;
            for (var i = 0; i < children.Length; i++)
            {
                var child = children[i];
                var position = new DiagramPoint(placement.Positions[i].X - left + padding.Left, placement.Positions[i].Y - top + padding.Top);
                positions[child.Id] = position;
                var size = sizes[child.Id];
                if ((placement.Sizes is { } stretched) && (stretched[i] != size))
                {
                    size = stretched[i];
                    sizes[child.Id] = size;
                    resized[child.Id] = size;
                }

                right = Math.Max(right, position.X + size.Width);
                bottom = Math.Max(bottom, position.Y + size.Height);
            }

            return new DiagramSize(right + padding.Right, bottom + padding.Bottom);
        }

        private sealed record Level(ImmutableArray<DiagramLayoutNode> Children, DiagramLayoutNode? Parent, IDiagramLayout Layout)
        {
            public int Next { get; set; }
        }
    }
}
