namespace MusselDiagram.Internal;

internal sealed partial class SnapshotEditor
{
    private bool keepsPorts;

    private DiagramSnapshot? trial;

    public bool SwitchPorts { get; init; }

    private void SwitchNearestPorts()
    {
        if (!SwitchPorts || keepsPorts || (rerouted.Count == 0))
        {
            return;
        }

        foreach (var link in links.AsSpan())
        {
            if (((link.Source.PortId is not null) || (link.Target.PortId is not null)) && !link.IsManual && Approaches(link) &&
                ((providedRoutes is null) || !providedRoutes.ContainsKey(link.Id)))
            {
                SwitchNearestPorts(link);
            }
        }

        trial = null;
    }

    private void SwitchNearestPorts(DiagramLink link)
    {
        var (from, to) = ((DiagramBox)elements[link.Source.ElementId], (DiagramBox)elements[link.Target.ElementId]);
        if (!NearestPorts.Switches(index, from, to, link) || ((ElementPermissions.Of(link, index) & DiagramPermissions.Connect) == 0) ||
            (NearestPorts.Find(index, from, to, link, Allows) is not { } ends))
        {
            return;
        }

        var switched = link with { Source = ends.Source, Target = ends.Target, OpenRoute = null };
        Put(switched);
        Changes.MarkUpdated(link.Id, DiagramChangeParts.Ends | DiagramChangeParts.Route);
        if (ShownEnds(switched) != ShownEnds(link))
        {
            staleLinks.Add(link.Id);
        }

        trial = null;

        bool Allows(DiagramLinkEnd start, DiagramLinkEnd end)
        {
            trial ??= new DiagramSnapshot(source.Version, elements.ToImmutable(), nodes.ToImmutable(), groups.ToImmutable(), links.ToImmutable(), sharedItems.ToImmutable(), manualLinks: manualLinks);
            return DiagramRules.CheckConnection(trial, index, start, end, link.Type, x => !String.Equals(x.Id, link.Id, StringComparison.Ordinal), link.Id, true) is null;
        }
    }

    private bool Approaches(DiagramLink link)
    {
        var (from, to) = (link.Source.ElementId, link.Target.ElementId);
        return (rerouted.Contains(from) || rerouted.Contains(to)) && !String.Equals(from, to, StringComparison.Ordinal) &&
            (source.Find(link.Id) is DiagramLink former) && (former.Source == link.Source) && (former.Target == link.Target) &&
            (source.Find(from) is DiagramBox start) && (source.Find(to) is DiagramBox end) &&
            NearestPorts.Approaches((start.Bounds, end.Bounds), (((DiagramBox)elements[from]).Bounds, ((DiagramBox)elements[to]).Bounds));
    }
}
