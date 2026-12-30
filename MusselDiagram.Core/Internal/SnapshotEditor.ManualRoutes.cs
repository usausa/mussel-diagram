namespace MusselDiagram.Internal;

internal sealed partial class SnapshotEditor
{
    private Dictionary<string, (ManualPlace Source, ManualPlace Target)>? manualPlaces;

    private int manualLinks;

    private bool laidOut;

    public void Split(string linkId, DiagramLinkEnd end, DiagramLink rest)
    {
        if ((elements.GetValueOrDefault(linkId) is not DiagramLink { IsManual: true } link) || (elements.GetValueOrDefault(end.ElementId) is not DiagramBox box))
        {
            Reconnect(linkId, DiagramLinkEndSide.Target, end);
            Add(rest);
            return;
        }

        var (before, after) = ManualRoute.Split(link.OwnRoute, box.Bounds.Center);
        Replace(link with { Target = end, Route = before });
        Add(FormOf(rest) == FormOf(link) ? rest with { Route = after, RouteState = DiagramRouteState.Manual } : rest);
    }

    private DiagramLink Begin(DiagramLink link)
    {
        if (!link.IsManual)
        {
            return WithRoute(link with { OpenRoute = null });
        }

        var (start, end) = OpenEnds(link, elements.GetValueOrDefault);
        (manualPlaces ??= new Dictionary<string, (ManualPlace Source, ManualPlace Target)>(StringComparer.Ordinal))[link.Id] = (ManualPlaceOf(start), ManualPlaceOf(end));
        staleLinks.Add(link.Id);
        return link with { Route = link.OwnRoute, RouteError = null, HandRoute = default, OpenRoute = null };

        ManualPlace ManualPlaceOf(DiagramLinkEnd at) => new(at.ElementId, ((DiagramBox)elements[at.ElementId]).Bounds);
    }

    private DiagramLink Redraw(DiagramLink before, DiagramLink link, bool refits)
    {
        if (!link.IsManual)
        {
            return WithRoute(link with { HandRoute = default, OpenRoute = null });
        }

        if (!before.IsManual || !link.Route.SequenceEqual(before.Route))
        {
            return Begin(link with { HandRoute = default });
        }

        if (FormOf(before) != FormOf(link))
        {
            return WithRoute(Automatic(link));
        }

        if (refits)
        {
            staleLinks.Add(link.Id);
        }

        return link;
    }

    private static DiagramLink Automatic(DiagramLink link) =>
        link with { Route = [], RouteState = default, RouteError = null, HandRoute = default, OpenRoute = null };

    private void FitManualLinks()
    {
        if ((manualLinks == 0) || ((rerouted.Count == 0) && (staleLinks.Count == 0) && (formerLabels.Count == 0) && !treesEdited))
        {
            return;
        }

        foreach (var link in links.AsSpan())
        {
            if (!link.IsManual || !NeedsFit(link))
            {
                continue;
            }

            var fitted = Fitted(link) ?? Automatic(link);
            if (SnapshotContent.SameRoute(fitted, link))
            {
                continue;
            }

            if (!fitted.IsManual)
            {
                staleLinks.Add(link.Id);
            }

            Put(fitted);
            Changes.MarkUpdated(link.Id, DiagramChangeParts.Route);
        }

        manualPlaces = null;
    }

    private bool NeedsFit(DiagramLink link)
    {
        var (start, end) = ShownEnds(link);
        if (staleLinks.Contains(link.Id) || IsTouched(link.Source) || IsTouched(link.Target) || IsTouched(start) || IsTouched(end))
        {
            return true;
        }

        if (!treesEdited || (source.Find(link.Id) is not DiagramLink former))
        {
            return false;
        }

        var (before, after) = (source.TreesOf(index), Trees());
        return !SameEnds(former, before, link, after);

        bool IsTouched(DiagramLinkEnd at) => rerouted.Contains(at.ElementId) || formerLabels.ContainsKey(at.ElementId);
    }

    private DiagramLink? Fitted(DiagramLink link)
    {
        var form = FormOf(link);
        var (own, other) = OpenEnds(link, elements.GetValueOrDefault);
        var (from, to) = (OpenEndOf(own), OpenEndOf(other));
        var (fromPlace, toPlace) = ManualPlacesOf(link, own, other);
        if (laidOut && ((fromPlace != from.Bounds) || (toPlace != to.Bounds)))
        {
            return null;
        }

        var route = ManualRoute.Fit(link.OwnRoute, new ManualEnd(from, fromPlace), new ManualEnd(to, toPlace), form);
        if (route.IsDefault)
        {
            return null;
        }

        var (start, end) = ShownEnds(link);
        if (!IsFoldedEnd(own, start) && !IsFoldedEnd(other, end))
        {
            return link with { Route = route, HandRoute = default };
        }

        var shown = ManualRoute.Fit(route, new ManualEnd(EndOf(start), PlaceIn(own, start)), new ManualEnd(EndOf(end), PlaceIn(other, end)), form);
        return link with { Route = shown.IsDefault ? CourseOf(link).Simple() : shown, HandRoute = route };

        bool IsFoldedEnd(DiagramLinkEnd open, DiagramLinkEnd at) => (open != at) || index.IsFolded((DiagramBox)elements[open.ElementId]);

        DiagramRect? PlaceIn(DiagramLinkEnd open, DiagramLinkEnd at) => open == at ? ((DiagramBox)elements[open.ElementId]).Bounds : null;
    }

    private (DiagramLinkEnd Source, DiagramLinkEnd Target) OpenEnds(DiagramLink link, Func<string, DiagramElement?> lookup)
    {
        var (start, end) = EndsAtGroup(link) ? GroupEnds.Of(link, lookup) : default;
        return (start is null ? link.Source : new DiagramLinkEnd(start), end is null ? link.Target : new DiagramLinkEnd(end));
    }

    private LinkEndBox OpenEndOf(DiagramLinkEnd end)
    {
        var box = (DiagramBox)elements[end.ElementId];
        return index.EndOf(index.IsFolded(box) ? box with { Collapsed = false } : box, end.PortId);
    }

    private (DiagramRect? Source, DiagramRect? Target) ManualPlacesOf(DiagramLink link, DiagramLinkEnd start, DiagramLinkEnd end)
    {
        if ((manualPlaces is not null) && manualPlaces.TryGetValue(link.Id, out var place))
        {
            return (place.Source.In(start), place.Target.In(end));
        }

        if (source.Find(link.Id) is not DiagramLink former)
        {
            return (null, null);
        }

        var (from, to) = OpenEnds(former, source.Find);
        return (FormerPlace(from, start), FormerPlace(to, end));

        DiagramRect? FormerPlace(DiagramLinkEnd before, DiagramLinkEnd now) =>
            String.Equals(before.ElementId, now.ElementId, StringComparison.Ordinal) ? (source.Find(now.ElementId) as DiagramBox)?.Bounds : null;
    }

    private readonly record struct ManualPlace(string Id, DiagramRect Bounds)
    {
        public DiagramRect? In(DiagramLinkEnd end) => String.Equals(Id, end.ElementId, StringComparison.Ordinal) ? Bounds : null;
    }
}
