namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed record FoldedLink(DiagramLink Link, DiagramLink Before, (DiagramLinkEnd Source, DiagramLinkEnd Target) Ends, string? Fold, long Around, ImmutableArray<string> Hidden, ImmutableArray<string> Unseen)
{
    public HashSet<string> Beside { get; } = new(StringComparer.Ordinal);
}

internal sealed class FoldedLines
{
    private readonly Line[] lines;

    private readonly double left = Double.PositiveInfinity;

    private readonly double top = Double.PositiveInfinity;

    private readonly double right = Double.NegativeInfinity;

    private readonly double bottom = Double.NegativeInfinity;

    public FoldedLines(List<FoldedLink> links, LinkLanes lanes)
    {
        lines = new Line[links.Sum(static x => x.Before.Route.Length - 1)];
        var count = 0;
        foreach (var link in links)
        {
            var route = link.Before.Route;
            var isAlone = lanes.SetOf(link.Before.Id).IsEmpty;
            for (var i = 0; i < route.Length - 1; i++)
            {
                var (isLevel, segment) = LinkSpacing.LineOf(route, i);
                lines[count++] = new Line(KindOf(isLevel, isAlone && (i > 0) && (i < route.Length - 2)), segment, link);
            }

            foreach (var point in route)
            {
                (left, top, right, bottom) = (Math.Min(left, point.X), Math.Min(top, point.Y), Math.Max(right, point.X), Math.Max(bottom, point.Y));
            }
        }

        Array.Sort(lines, static (x, y) => x.Kind == y.Kind ? x.Segment.At.CompareTo(y.Segment.At) : x.Kind - y.Kind);
    }

    public bool IsNear(ImmutableArray<DiagramPoint> route, double reach)
    {
        for (var i = 1; i < route.Length; i++)
        {
            var (a, b) = (route[i - 1], route[i]);
            if ((Math.Max(a.X, b.X) > left - reach) && (Math.Min(a.X, b.X) < right + reach) && (Math.Max(a.Y, b.Y) > top - reach) && (Math.Min(a.Y, b.Y) < bottom + reach))
            {
                return true;
            }
        }

        return false;
    }

    public void FindUnder(ReadOnlySpan<ImmutableArray<DiagramPoint>> routes, List<FoldedLink> found)
    {
        for (var i = 1; i < LinkSpacing.LengthOf(routes) - 2; i++)
        {
            if (LinkSpacing.TryMiddle(routes, i, out var isLevel, out var middle, out var spread))
            {
                Find(KindOf(isLevel, false), middle, LinkSpacing.Gap + spread, found);
                if (routes.Length > 1)
                {
                    Find(KindOf(isLevel, true), middle, LinkSpacing.Gap + spread, found);
                }
            }
        }
    }

    private void Find(int kind, LinkSegment middle, double gap, List<FoldedLink> found)
    {
        var (first, last) = (0, lines.Length);
        while (first < last)
        {
            var at = (first + last) / 2;
            var line = lines[at];
            (first, last) = (line.Kind < kind) || ((line.Kind == kind) && (line.Segment.At <= middle.At - gap)) ? (at + 1, last) : (first, at);
        }

        for (var i = first; (i < lines.Length) && (lines[i].Kind == kind) && (lines[i].Segment.At < middle.At + gap); i++)
        {
            if (lines[i].Segment.Overlaps(middle, gap))
            {
                found.Add(lines[i].Link);
            }
        }
    }

    private static int KindOf(bool isLevel, bool isInner) => (isLevel ? 1 : 0) + (isInner ? 2 : 0);

    private readonly record struct Line(int Kind, LinkSegment Segment, FoldedLink Link);
}
