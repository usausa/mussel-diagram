namespace MusselDiagram;

using Microsoft.AspNetCore.Components;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private static readonly object Yes = true;

    private static readonly object No = false;

    private IReadOnlyCollection<string>? hiddenIdsParameter;

    private string[] hiddenIds = [];

    private VisibleTrees? visibleTrees;

    private IReadOnlyCollection<string>? highlightedIdsParameter;

    private string[] highlightedIds = [];

    private HighlightedElements? highlighted;

    [Parameter]
    public IReadOnlyCollection<string>? HiddenIds { get; set; }

    [Parameter]
    public IReadOnlyCollection<string>? HighlightedIds { get; set; }

    private TreeIndex Trees => TreesOf(Snapshot);

    private HashSet<string>? Highlighted
    {
        get
        {
            if (pick is not null)
            {
                return PickableOf(pick);
            }

            if (highlightedIds.Length == 0)
            {
                return null;
            }

            var trees = Trees;
            if ((highlighted is null) || !ReferenceEquals(highlighted.Trees, trees) || !ReferenceEquals(highlighted.HighlightedIds, highlightedIds))
            {
                highlighted = new HighlightedElements(trees, highlightedIds, Visibility.Highlighted(trees, highlightedIds));
            }

            return highlighted.Ids;
        }
    }

    private TreeIndex TreesOf(DiagramSnapshot snapshot)
    {
        var origin = snapshot.TreesOf(Diagram.Index);
        if ((hiddenIds.Length == 0) && (CurrentRootId is null))
        {
            return origin;
        }

        if ((visibleTrees is { } cached) && ReferenceEquals(cached.Origin, origin) && ReferenceEquals(cached.Snapshot, snapshot) && ReferenceEquals(cached.HiddenIds, hiddenIds) && String.Equals(cached.RootId, CurrentRootId, StringComparison.Ordinal))
        {
            return cached.Trees;
        }

        var root = RootGroupOf(snapshot, CurrentRootId);
        var trees = origin.Without(Visibility.LeftOut(snapshot, hiddenIds, root), root, snapshot);
        visibleTrees = new VisibleTrees(snapshot, origin, hiddenIds, CurrentRootId, trees);
        return trees;
    }

    private void RefreshHidden()
    {
        if (ReferenceEquals(HiddenIds, hiddenIdsParameter))
        {
            return;
        }

        var former = Trees;
        hiddenIdsParameter = HiddenIds;
        hiddenIds = [.. HiddenIds ?? []];
        var trees = Trees;
        if (ReferenceEquals(trees, former) || trees.SameShown(former))
        {
            return;
        }

        tableChanged = true;
        DeselectHidden(Snapshot, trees);
        commands?.Refresh();
    }

    private void RefreshHighlighted()
    {
        if (!ReferenceEquals(HighlightedIds, highlightedIdsParameter))
        {
            highlightedIdsParameter = HighlightedIds;
            highlightedIds = [.. HighlightedIds ?? []];
        }
    }

    private bool IsHighlighted(string id) => Highlighted is { } ids && ids.Contains(id);

    private void DeselectHidden(DiagramSnapshot snapshot, TreeIndex trees)
    {
        if (SelectedIds.Any(x => !snapshot.Contains(x) || trees.IsHidden(x)))
        {
            SelectedIds = [.. SelectedIds.Where(x => snapshot.Contains(x) && !trees.IsHidden(x))];
            _ = NotifyAsync(RaiseSelectionChangedAsync);
        }
    }

    private PasteParent Placed(PasteParent parent) => parent with { IsHidden = Trees.IsHidden, OuterId = RootGroup?.Id };

    private sealed record VisibleTrees(DiagramSnapshot Snapshot, TreeIndex Origin, string[] HiddenIds, string? RootId, TreeIndex Trees);

    private sealed record HighlightedElements(TreeIndex Trees, string[] HighlightedIds, HashSet<string> Ids);
}
