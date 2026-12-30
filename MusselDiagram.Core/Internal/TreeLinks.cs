namespace MusselDiagram.Internal;

internal sealed class TreeLinks
{
    private readonly Func<string, DiagramElement?> find;

    private readonly Dictionary<string, List<string>> parents = new(StringComparer.Ordinal);

    private readonly HashSet<string> sources = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> heads = new(StringComparer.Ordinal);

    private readonly Dictionary<string, Membership> memberships = new(StringComparer.Ordinal);

    private readonly HashSet<string> reached = new(StringComparer.Ordinal);

    private readonly Stack<string> open = new();

    private readonly bool hasGroups;

    private bool hasSecondParents;

    public TreeLinks(IEnumerable<DiagramLink> candidates, Func<string, DiagramElement?> find)
    {
        this.find = find;
        hasGroups = candidates.Any(x => (find(x.Source.ElementId) is DiagramGroup) || (find(x.Target.ElementId) is DiagramGroup));
    }

    public bool Accept(string source, string target)
    {
        var known = parents.GetValueOrDefault(target);
        if (known?.Contains(source, StringComparer.Ordinal) == true)
        {
            return true;
        }

        var isFirst = known is null;
        if (Reaches(source, target, isFirst) || (hasGroups && (isFirst ? Overlaps(source, target) : IsUnderFrameOf(source, target))))
        {
            return false;
        }

        if (isFirst)
        {
            Join(source, target);
            parents[target] = [source];
        }
        else
        {
            known!.Add(source);
            hasSecondParents = true;
        }

        sources.Add(source);
        return true;
    }

    private bool Reaches(string source, string target, bool isFirst)
    {
        if (!hasGroups && !hasSecondParents && isFirst)
        {
            return String.Equals(HeadOf(source), HeadOf(target), StringComparison.Ordinal);
        }

        if (!sources.Contains(target) && (find(target) is not DiagramGroup))
        {
            return false;
        }

        reached.Clear();
        Open(source);
        while (open.Count > 0)
        {
            var current = open.Pop();
            if (String.Equals(current, target, StringComparison.Ordinal))
            {
                open.Clear();
                return true;
            }

            OpenParents(current);
            if (hasGroups && (find(current) is DiagramBox { ParentId: { } frame }))
            {
                Open(frame);
            }
        }

        return false;
    }

    private bool IsUnderFrameOf(string source, string target)
    {
        var frames = new HashSet<string>(FramesOf(target), StringComparer.Ordinal);
        if (frames.Count == 0)
        {
            return false;
        }

        reached.Clear();
        Open(source);
        while (open.Count > 0)
        {
            var current = open.Pop();
            if (frames.Contains(current))
            {
                open.Clear();
                return true;
            }

            OpenParents(current);
        }

        return false;
    }

    private void OpenParents(string id)
    {
        foreach (var parent in parents.GetValueOrDefault(id, []))
        {
            Open(parent);
        }
    }

    private void Open(string id)
    {
        if (reached.Add(id))
        {
            open.Push(id);
        }
    }

    private bool Overlaps(string source, string target)
    {
        var (x, y) = (MembershipOf(HeadOf(source)), MembershipOf(HeadOf(target)));
        return x.Groups.Overlaps(y.Frames) || y.Groups.Overlaps(x.Frames);
    }

    private void Join(string source, string target)
    {
        var (root, branch) = (HeadOf(source), HeadOf(target));
        heads[branch] = root;
        if (!hasGroups)
        {
            return;
        }

        var (x, y) = (MembershipOf(root), MembershipOf(branch));
        if (x.Groups.Count + x.Frames.Count < y.Groups.Count + y.Frames.Count)
        {
            (x, y) = (y, x);
        }

        x.Groups.UnionWith(y.Groups);
        x.Frames.UnionWith(y.Frames);
        memberships.Remove(branch);
        memberships[root] = x;
    }

    private string HeadOf(string id)
    {
        var head = id;
        while (heads.TryGetValue(head, out var next))
        {
            head = next;
        }

        while (heads.TryGetValue(id, out var next) && !String.Equals(next, head, StringComparison.Ordinal))
        {
            heads[id] = head;
            id = next;
        }

        return head;
    }

    private Membership MembershipOf(string head)
    {
        if (!memberships.TryGetValue(head, out var membership))
        {
            membership = new Membership(new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(FramesOf(head), StringComparer.Ordinal));
            if (find(head) is DiagramGroup)
            {
                membership.Groups.Add(head);
            }

            memberships[head] = membership;
        }

        return membership;
    }

    private IEnumerable<string> FramesOf(string id)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { id };
        for (var frame = (find(id) as DiagramBox)?.ParentId; (frame is not null) && seen.Add(frame); frame = (find(frame) as DiagramBox)?.ParentId)
        {
            yield return frame;
        }
    }

    private sealed record Membership(HashSet<string> Groups, HashSet<string> Frames);
}
