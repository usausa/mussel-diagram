namespace MusselDiagram.Internal;

internal sealed partial class SnapshotEditor
{
    private Dictionary<string, (DiagramRect Source, DiagramRect Target)>? manualPlaces;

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
            return Track(RouteOf(link));
        }

        (manualPlaces ??= new Dictionary<string, (DiagramRect Source, DiagramRect Target)>(StringComparer.Ordinal))[link.Id] = (((DiagramBox)elements[link.Source.ElementId]).Bounds, ((DiagramBox)elements[link.Target.ElementId]).Bounds);
        staleLinks.Add(link.Id);
        return link with { Route = link.OwnRoute, RouteError = null, HandRoute = default };
    }

    private DiagramLink Redraw(DiagramLink before, DiagramLink link, bool refits)
    {
        if (!link.IsManual)
        {
            return Track(RouteOf(link with { HandRoute = default }));
        }

        if (!before.IsManual || !link.Route.SequenceEqual(before.Route))
        {
            return Begin(link with { HandRoute = default });
        }

        if (FormOf(before) != FormOf(link))
        {
            return Track(RouteOf(Automatic(link)));
        }

        if (refits)
        {
            staleLinks.Add(link.Id);
        }

        return link;
    }

    private static DiagramLink Automatic(DiagramLink link) =>
        link with { Route = [], RouteState = default, RouteError = null, HandRoute = default };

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
        return before.HoldersOf(former) != after.HoldersOf(link);

        bool IsTouched(DiagramLinkEnd at) => rerouted.Contains(at.ElementId) || formerLabels.ContainsKey(at.ElementId);
    }

    private DiagramLink? Fitted(DiagramLink link)
    {
        var form = FormOf(link);
        var (from, to) = (OpenEndOf(link.Source), OpenEndOf(link.Target));
        var (fromPlace, toPlace) = ManualPlacesOf(link);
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
        if (!IsFoldedEnd(link.Source, start) && !IsFoldedEnd(link.Target, end))
        {
            return link with { Route = route, HandRoute = default };
        }

        var shown = ManualRoute.Fit(route, new ManualEnd(EndOf(start), PlaceIn(link.Source, start)), new ManualEnd(EndOf(end), PlaceIn(link.Target, end)), form);
        return link with { Route = shown.IsDefault ? CourseOf(link).Simple() : shown, HandRoute = route };

        bool IsFoldedEnd(DiagramLinkEnd own, DiagramLinkEnd at) => (own != at) || index.IsFolded((DiagramBox)elements[own.ElementId]);

        DiagramRect? PlaceIn(DiagramLinkEnd own, DiagramLinkEnd at) => own == at ? ((DiagramBox)elements[own.ElementId]).Bounds : null;
    }

    private LinkEndBox OpenEndOf(DiagramLinkEnd end)
    {
        var box = (DiagramBox)elements[end.ElementId];
        return index.EndOf(index.IsFolded(box) ? box with { Collapsed = false } : box, end.PortId);
    }

    private (DiagramRect? Source, DiagramRect? Target) ManualPlacesOf(DiagramLink link)
    {
        if ((manualPlaces is not null) && manualPlaces.TryGetValue(link.Id, out var place))
        {
            return place;
        }

        return source.Find(link.Id) is DiagramLink former ? (FormerPlace(former.Source, link.Source), FormerPlace(former.Target, link.Target)) : (null, null);

        DiagramRect? FormerPlace(DiagramLinkEnd before, DiagramLinkEnd now) =>
            String.Equals(before.ElementId, now.ElementId, StringComparison.Ordinal) ? (source.Find(now.ElementId) as DiagramBox)?.Bounds : null;
    }
}
