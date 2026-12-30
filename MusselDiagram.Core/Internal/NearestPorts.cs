namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal static class NearestPorts
{
    private const double Tolerance = 1e-6;

    public static bool Switches(SchemaIndex index, DiagramBox source, DiagramBox target, DiagramLink link) =>
        (GroupOf(index, source, link.Source) is not null) || (GroupOf(index, target, link.Target) is not null);

    public static bool Approaches((DiagramRect Source, DiagramRect Target) before, (DiagramRect Source, DiagramRect Target) after) =>
        !Near(after.Target.X - after.Source.X, before.Target.X - before.Source.X) || !Near(after.Target.Y - after.Source.Y, before.Target.Y - before.Source.Y) ||
        !SameSize(before.Source, after.Source) || !SameSize(before.Target, after.Target);

    public static (DiagramLinkEnd Source, DiagramLinkEnd Target)? Find(SchemaIndex index, DiagramBox source, DiagramBox target, DiagramLink link, Func<DiagramLinkEnd, DiagramLinkEnd, bool> allows)
    {
        var (from, to) = (EndsOf(index, source, link.Source), EndsOf(index, target, link.Target));
        var current = Distance(index.EndOf(source, link.Source.PortId).Reference, index.EndOf(target, link.Target.PortId).Reference);
        var refused = new HashSet<(DiagramLinkEnd Source, DiagramLinkEnd Target)>();
        while (true)
        {
            var (nearest, best) = (current, default((DiagramLinkEnd Source, DiagramLinkEnd Target)?));
            foreach (var (start, startAt) in from)
            {
                foreach (var (end, endAt) in to)
                {
                    var distance = Distance(startAt, endAt);
                    if ((distance < nearest - Tolerance) && !refused.Contains((start, end)))
                    {
                        (nearest, best) = (distance, (start, end));
                    }
                }
            }

            if ((best is not { } ends) || allows(ends.Source, ends.Target))
            {
                return best;
            }

            refused.Add(ends);
        }
    }

    private static string? GroupOf(SchemaIndex index, DiagramBox box, DiagramLinkEnd end) => index.FindPort(box, end.PortId)?.Definition.SwitchGroup;

    private static ImmutableArray<(DiagramLinkEnd End, DiagramPoint At)> EndsOf(SchemaIndex index, DiagramBox box, DiagramLinkEnd end)
    {
        if (GroupOf(index, box, end) is not { } group)
        {
            return [(end, index.EndOf(box, end.PortId).Reference)];
        }

        var bounds = index.ShownBounds(box);
        return [.. index.PortsOf(box).Where(x => String.Equals(x.Definition.SwitchGroup, group, StringComparison.Ordinal)).Select(x => (new DiagramLinkEnd(box.Id, x.Id), x.PositionIn(bounds)))];
    }

    private static double Distance(DiagramPoint from, DiagramPoint to)
    {
        var (x, y) = (to.X - from.X, to.Y - from.Y);
        return Math.Sqrt((x * x) + (y * y));
    }

    private static bool SameSize(DiagramRect before, DiagramRect after) => Near(before.Width, after.Width) && Near(before.Height, after.Height);

    private static bool Near(double x, double y) => Math.Abs(x - y) <= Tolerance;
}
