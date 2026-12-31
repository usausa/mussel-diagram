namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed class LaneBuilder(LinkScene scene, ImmutableDictionary<string, LinkTrack>.Builder tracks)
{
    private const double LabelGap = 2;

    private static readonly DiagramSide[] Sides = Enum.GetValues<DiagramSide>();

    public LinkScene Scene { get; } = scene;

    public ImmutableDictionary<string, LinkTrack>.Builder Tracks { get; } = tracks;

    public bool HasPort { get; set; }

    public double MaxSpread { get; set; }

    public void Lay(LanePair pair, List<DiagramLink> links)
    {
        if (pair.IsLoop)
        {
            LayLoops(pair.First, links);
        }
        else if (links.Count > 1)
        {
            LaySet(links);
        }
        else if (links.Count == 1)
        {
            Tracks.Remove(links[0].Id);
        }
    }

    private void LaySet(List<DiagramLink> links)
    {
        var origin = Scene.Trees.ShownEnds(links[0]).Source;
        var all = links.ConvertAll(MemberOf);
        var whole = all.FindAll(static x => !x.Ends.HasPort);
        var before = (whole.Count + 1) / 2;
        (string Id, bool Reversed, LaneEnds Ends, DiagramSize Label)[] members =
        [
            .. whole.Take(before),
            .. all.Where(static x => x.Ends.HasPort).OrderBy(static x => Around(x.Ends.From)).ThenByDescending(static x => Around(x.Ends.To)),
            .. whole.Skip(before)
        ];
        var width = 0d;
        var height = 0d;
        for (var i = 1; i < members.Length; i++)
        {
            width = Math.Max(width, (members[i - 1].Label.Width + members[i].Label.Width) / 2);
            height = Math.Max(height, (members[i - 1].Label.Height + members[i].Label.Height) / 2);
        }

        var gap = height > 0 ? LabelGap : 0;
        var set = new LaneSet([.. members.Select(static x => x.Ends)], width + gap, height + gap) { Ids = [.. members.Select(static x => x.Id)] };
        HasPort |= set.HasPort;
        MaxSpread = Math.Max(MaxSpread, set.MaxSpread);
        for (var i = 0; i < members.Length; i++)
        {
            Tracks[members[i].Id] = new LinkLane(i, set, members[i].Reversed);
        }

        (string Id, bool Reversed, LaneEnds Ends, DiagramSize Label) MemberOf(DiagramLink link)
        {
            var (source, target) = Scene.Trees.ShownEnds(link);
            var reversed = String.Equals(source.ElementId, target.ElementId, StringComparison.Ordinal) ? source != origin : !String.Equals(source.ElementId, origin.ElementId, StringComparison.Ordinal);
            var (from, to) = reversed ? (target, source) : (source, target);
            return (link.Id, reversed, new LaneEnds(Scene.PortOf(from), Scene.PortOf(to)), LinkLabels.MiddleSizeOf(link, Scene.Schema.FindLinkType(link.Type)));
        }
    }

    private static (int Side, double Along) Around(PortPlacement? port)
    {
        if (port is null)
        {
            return (-1, 0);
        }

        var along = port.Along ?? port.Ratio;
        return ((int)port.Side, port.Side is DiagramSide.Bottom or DiagramSide.Left ? -along : along);
    }

    private void LayLoops(string id, List<DiagramLink> links)
    {
        if ((links.Count == 0) || (Scene.Find(id) is not DiagramBox box))
        {
            return;
        }

        var counts = new int[Sides.Length];
        var step = links.Max(x => LinkLabels.MiddleSizeOf(x, Scene.Schema.FindLinkType(x.Type)).Height);
        step = Math.Max(step > 0 ? step + LabelGap : 0, LaneShift.Spacing);
        var obstacles = Scene.Obstacles(Scene.Trees.FoldOf(id));
        foreach (var link in links)
        {
            var (source, target) = (Scene.Schema.EndOf(box, link.Source.PortId), Scene.Schema.EndOf(box, link.Target.PortId));
            var type = Scene.Schema.FindLinkType(link.Type);
            var loop = Sides
                .Where(x => ((source.Port ?? target.Port) is not { } port) || (port.Side == x) || (port.Side == LinkRouting.Turn(x, 1)))
                .Select(x => new LinkLoop(x, counts[(int)x], step))
                .OrderByDescending(x => x.IsFree(source, target, type, obstacles, id))
                .ThenBy(static x => x.Lap)
                .ThenBy(x => x.DistanceTo(source, target))
                .First();
            counts[(int)loop.Side]++;
            if (Tracks.GetValueOrDefault(link.Id) != loop)
            {
                Tracks[link.Id] = loop;
            }
        }
    }
}
