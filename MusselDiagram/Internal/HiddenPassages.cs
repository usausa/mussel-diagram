namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal static class HiddenPassages
{
    public static Dictionary<string, List<string>>? Find(DiagramSnapshot snapshot, TreeIndex trees) =>
        (trees.Hidden.Count > 0) && LeadsOut(snapshot, trees) ? Collect(snapshot, trees) : null;

    private static Dictionary<string, List<string>>? Collect(DiagramSnapshot snapshot, TreeIndex trees)
    {
        var next = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var previous = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var id in trees.Hidden)
        {
            if (snapshot.Find(id) is DiagramBox { ParentId: { } parentId })
            {
                Add(parentId, id);
            }
        }

        foreach (var link in snapshot.Links)
        {
            if (PassesHidden(link, trees) && TreeIndex.IsTreeBox(snapshot.Find(link.Source.ElementId)) && TreeIndex.IsTreeBox(snapshot.Find(link.Target.ElementId)))
            {
                Add(link.Source.ElementId, link.Target.ElementId);
            }
        }

        var framed = new List<string>();
        foreach (var group in snapshot.Groups)
        {
            if ((group.Kind == DiagramGroupKind.Overlay) && !trees.IsHidden(group.Id))
            {
                foreach (var id in group.MemberIds.Where(trees.IsHidden))
                {
                    Add(group.Id, id);
                }

                framed.AddRange(FramesOf(group.MemberIds, trees));
            }
        }

        var entered = Reached(next.Where(x => !trees.IsHidden(x.Key)).SelectMany(static x => x.Value), next);
        var passed = Reached(previous.Where(x => !trees.IsHidden(x.Key)).SelectMany(static x => x.Value).Concat(framed).Where(entered.Contains), previous);
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (id, ids) in next)
        {
            if ((!trees.IsHidden(id) || (entered.Contains(id) && passed.Contains(id))) && (ids.FindAll(x => !trees.IsHidden(x) || passed.Contains(x)) is { Count: > 0 } kept))
            {
                result.Add(id, kept);
            }
        }

        return result.Count == 0 ? null : result;

        void Add(string from, string to)
        {
            AddTo(next, from, to);
            AddTo(previous, to, from);
        }

        HashSet<string> Reached(IEnumerable<string> starts, Dictionary<string, List<string>> steps)
        {
            var reached = new HashSet<string>(StringComparer.Ordinal);
            var stack = new Stack<string>(starts);
            while (stack.TryPop(out var id))
            {
                if (trees.IsHidden(id) && reached.Add(id) && steps.TryGetValue(id, out var ids))
                {
                    foreach (var other in ids)
                    {
                        stack.Push(other);
                    }
                }
            }

            return reached;
        }
    }

    public static List<string> FramesOf(ImmutableArray<string> members, TreeIndex trees) =>
        [.. members.Select(x => trees.HolderOf(x) ?? x).Where(trees.IsHidden).Distinct(StringComparer.Ordinal)];

    public static bool Same(DiagramChangedEventArgs change, TreeIndex before, TreeIndex after)
    {
        if ((after.Hidden.Count == 0) ||
            (!change.Added.Any(x => Carries(change.After.Find(x), after)) && !change.Deleted.Any(x => Carries(change.Before.Find(x), before)) && !change.Updated.Any(x => CarriesOtherwise(change.Before.Find(x), change.After.Find(x), before, after))))
        {
            return true;
        }

        var (former, current) = (Find(change.Before, before), Find(change.After, after));
        return (former is null) || (current is null)
            ? ReferenceEquals(former, current)
            : (former.Count == current.Count) && former.All(x => current.TryGetValue(x.Key, out var ids) && x.Value.ToHashSet(StringComparer.Ordinal).SetEquals(ids));
    }

    private static bool Carries(DiagramElement? element, TreeIndex trees) => element is DiagramLink link ? PassesHidden(link, trees) : HasHiddenMember(element, trees);

    private static bool CarriesOtherwise(DiagramElement? from, DiagramElement? to, TreeIndex before, TreeIndex after) => (from, to) switch
    {
        (DiagramLink former, DiagramLink link) => ((former.Source != link.Source) || (former.Target != link.Target) || !String.Equals(former.Type, link.Type, StringComparison.Ordinal)) && (PassesHidden(former, before) || PassesHidden(link, after)),
        (DiagramGroup { Kind: DiagramGroupKind.Overlay } former, DiagramGroup group) => (former.MemberIds != group.MemberIds) && (HasHiddenMember(former, before) || HasHiddenMember(group, after)),
        (DiagramBox former, DiagramBox box) => (TreeIndex.IsTreeBox(former) != TreeIndex.IsTreeBox(box)) || (after.IsHidden(box.Id) && !String.Equals(former.ParentId, box.ParentId, StringComparison.Ordinal)),
        _ => false
    };

    private static bool PassesHidden(DiagramLink link, TreeIndex trees) =>
        (trees.IsHidden(link.Id) || trees.IsHidden(link.Source.ElementId) || trees.IsHidden(link.Target.ElementId)) && trees.IsTreeLink(link);

    private static bool LeadsOut(DiagramSnapshot snapshot, TreeIndex trees)
    {
        if (trees.HasTrees)
        {
            foreach (var link in snapshot.Links)
            {
                if (!trees.IsHidden(link.Target.ElementId) && PassesHidden(link, trees))
                {
                    return true;
                }
            }
        }

        foreach (var group in snapshot.Groups)
        {
            if (!trees.IsHidden(group.Id) && HasHiddenMember(group, trees))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasHiddenMember(DiagramElement? element, TreeIndex trees)
    {
        if (element is DiagramGroup { Kind: DiagramGroupKind.Overlay } group)
        {
            foreach (var id in group.MemberIds)
            {
                if (trees.IsHidden(id))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void AddTo(Dictionary<string, List<string>> steps, string from, string to)
    {
        if (!steps.TryGetValue(from, out var ids))
        {
            ids = [];
            steps.Add(from, ids);
        }

        ids.Add(to);
    }
}
