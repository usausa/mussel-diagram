namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct ElementChange(string Id, DiagramElement? From, DiagramElement? To);

internal readonly record struct ElementPlace(string Id, int Index, string? Previous);

internal readonly record struct OpenRouteChange(string Id, OpenRoute? To);

internal sealed record HistoryStep(ImmutableArray<ElementChange> Elements, ImmutableArray<OpenRouteChange> OpenRoutes, ImmutableArray<ElementPlace> Places, ImmutableArray<string> Targets, int Skips, int Answers)
{
    public static HistoryStep? Create(DiagramSnapshot from, DiagramSnapshot to, ChangeSet changes, int skips, int answers)
    {
        var elements = ImmutableArray.CreateBuilder<ElementChange>();
        var places = ImmutableArray.CreateBuilder<ElementPlace>();
        var moved = new HashSet<string>(StringComparer.Ordinal);
        var returning = new HashSet<Type>();
        var reordered = new HashSet<Type>();
        foreach (var id in changes.Ids)
        {
            var now = from.Find(id);
            var former = to.Find(id);
            if (now?.GetType() != former?.GetType())
            {
                elements.Add(new ElementChange(id, now, former));
                moved.Add(id);
                if (former is not null)
                {
                    returning.Add(former.GetType());
                }

                continue;
            }

            if ((now is null) || (former is null))
            {
                continue;
            }

            if (!SnapshotContent.Same(now, former))
            {
                elements.Add(new ElementChange(id, now, former));
            }

            if ((changes.Updated.GetValueOrDefault(id) & DiagramChangeParts.Order) != 0)
            {
                reordered.Add(former.GetType());
            }
        }

        var openRoutes = ImmutableArray.CreateBuilder<OpenRouteChange>(changes.OpenRoutes.Count);
        foreach (var id in changes.OpenRoutes)
        {
            if ((from.Find(id) is DiagramLink now) && (to.Find(id) is DiagramLink former) && SnapshotContent.Same(now, former))
            {
                openRoutes.Add(new OpenRouteChange(id, former.OpenRoute));
            }
        }

        Collect(from.Nodes, to.Nodes);
        Collect(from.Groups, to.Groups);
        Collect(from.Links, to.Links);
        Collect(from.SharedItems, to.SharedItems);
        return (elements.Count == 0) && (places.Count == 0) ? null : new HistoryStep(elements.ToImmutable(), openRoutes.DrainToImmutable(), places.ToImmutable(), [.. changes.Targets], skips, answers);

        void Collect<T>(ImmutableArray<T> now, ImmutableArray<T> former)
            where T : DiagramElement
        {
            if (reordered.Contains(typeof(T)))
            {
                ElementOrder.AddMoved(now, former, moved);
            }
            else if (!returning.Contains(typeof(T)))
            {
                return;
            }

            string? previous = null;
            for (var i = 0; i < former.Length; i++)
            {
                var id = former[i].Id;
                if (moved.Contains(id))
                {
                    places.Add(new ElementPlace(id, i, previous));
                }
                else
                {
                    previous = id;
                }
            }
        }
    }

    public HistoryStep Rename(ElementRenames renames) => this with
    {
        Elements = [.. Elements.Select(x => new ElementChange(x.Id, x.From is { } from ? renames.Rename(from) : null, x.To is { } to ? renames.Rename(to) : null))]
    };

    public HashSet<string> Reshaped() => Elements
        .Where(static x => (x.From is not DiagramBox from) || (x.To is not DiagramBox to) || !SnapshotContent.SameShape(from, to))
        .Select(static x => x.Id)
        .ToHashSet(StringComparer.Ordinal);

    public bool HasEffect(DiagramSnapshot current)
    {
        Dictionary<string, DiagramElement>? returning = null;
        foreach (var (id, from, to) in Elements)
        {
            var mine = current.Find(id);
            if (to is null)
            {
                if (mine is not null)
                {
                    return true;
                }
            }
            else if (from is null)
            {
                if ((mine is null) && CanReturn(to))
                {
                    return true;
                }
            }
            else if ((mine is not null) && (!ReferenceEquals(ElementMerge.Merge(mine, from, to, Find), mine) || ElementMerge.TakesManualRoute(mine, from, to)))
            {
                return true;
            }
        }

        return
            BringsRoutesBack() ||
            (ElementOrder.Restore(current.Nodes, Places, current.Find) is not null) ||
            (ElementOrder.Restore(current.Groups, Places, current.Find) is not null) ||
            (ElementOrder.Restore(current.Links, Places, current.Find) is not null) ||
            (ElementOrder.Restore(current.SharedItems, Places, current.Find) is not null);

        bool BringsRoutesBack() =>
            Elements.All(static x => (x is { From: DiagramLink from, To: DiagramLink to }) && SnapshotContent.Same(from, to, true)) &&
            Elements.Any(x => (current.Find(x.Id) is DiagramLink mine) && SnapshotContent.SameRoute(mine, (DiagramLink)x.From!));

        bool CanReturn(DiagramElement element) => element switch
        {
            DiagramLink link => (Find(link.Source.ElementId) is DiagramBox) && (Find(link.Target.ElementId) is DiagramBox),
            DiagramGroup { Kind: DiagramGroupKind.Overlay } overlay => overlay.MemberIds.Any(x => Find(x) is not null),
            _ => true
        };

        DiagramElement? Find(string id) => current.Find(id) ?? (returning ??= Returning()).GetValueOrDefault(id);

        Dictionary<string, DiagramElement> Returning()
        {
            var result = new Dictionary<string, DiagramElement>(StringComparer.Ordinal);
            foreach (var (id, from, to) in Elements)
            {
                if ((from is null) && (to is not null))
                {
                    result.Add(id, to);
                }
            }

            return result;
        }
    }
}
