namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct LinkSegment(string Id, double At, double From, double To)
{
    public bool Overlaps(LinkSegment line, double gap) => (Math.Abs(At - line.At) < gap) && (Math.Min(To, line.To) - Math.Max(From, line.From) > 1);
}

internal sealed class LinkSegments(SchemaIndex schema)
{
    private const double BandSize = 160;

    private static readonly List<LinkSegment> NoSegments = [];

    private readonly Dictionary<(bool IsLevel, int Band), List<LinkSegment>> bands = [];

    public SchemaIndex Schema { get; } = schema;

    public void Add(DiagramLink link)
    {
        for (var i = 1; i < link.Route.Length; i++)
        {
            if (!TryRead(link, i, out var isLevel, out var segment))
            {
                continue;
            }

            var key = (isLevel, BandOf(segment.At));
            if (!bands.TryGetValue(key, out var band))
            {
                band = [];
                bands.Add(key, band);
            }

            band.Add(segment);
        }
    }

    public void Remove(DiagramLink link)
    {
        for (var i = 1; i < link.Route.Length; i++)
        {
            if (TryRead(link, i, out var isLevel, out var segment) && bands.TryGetValue((isLevel, BandOf(segment.At)), out var band))
            {
                var at = band.IndexOf(segment);
                if (at >= 0)
                {
                    band[at] = band[^1];
                    band.RemoveAt(band.Count - 1);
                }
            }
        }
    }

    public bool Overlaps(bool isLevel, LinkSegment line, double gap, Func<string, bool> counts)
    {
        var last = BandOf(line.At + gap);
        for (var i = BandOf(line.At - gap); i <= last; i++)
        {
            foreach (var other in BandAt(isLevel, i))
            {
                if (other.Overlaps(line, gap) && counts(other.Id))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public bool Touches(DiagramLink link, ImmutableArray<DiagramPoint> route, double reach)
    {
        for (var i = 1; i < link.Route.Length; i++)
        {
            if (!TryRead(link, i, out var isLevel, out var segment))
            {
                continue;
            }

            for (var j = 0; j < route.Length - 1; j++)
            {
                var (level, line) = LinkSpacing.LineOf(route, j);
                if ((level == isLevel) && segment.Overlaps(line with { From = line.From - reach, To = line.To + reach }, LinkSpacing.Gap + reach))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public int Crossings(bool isLevel, LinkSegment line, Func<string, bool> counts)
    {
        var count = 0;
        var (first, last) = (BandOf(line.From), BandOf(line.To));
        if (last - (long)first > bands.Count)
        {
            foreach (var ((level, _), band) in bands)
            {
                count += level == isLevel ? 0 : CrossingsIn(band, line, counts);
            }

            return count;
        }

        for (var i = first; i <= last; i++)
        {
            count += CrossingsIn(BandAt(!isLevel, i), line, counts);
        }

        return count;
    }

    private static int CrossingsIn(List<LinkSegment> band, LinkSegment line, Func<string, bool> counts)
    {
        var count = 0;
        foreach (var other in band)
        {
            if ((other.At > line.From) && (other.At < line.To) && (other.From < line.At) && (other.To > line.At) && counts(other.Id))
            {
                count++;
            }
        }

        return count;
    }

    private List<LinkSegment> BandAt(bool isLevel, int band) => bands.GetValueOrDefault((isLevel, band), NoSegments);

    private bool TryRead(DiagramLink link, int index, out bool isLevel, out LinkSegment segment)
    {
        var (a, b) = (link.Route[index - 1], link.Route[index]);
        isLevel = a.Y.Equals(b.Y);
        segment = isLevel ? new LinkSegment(link.Id, a.Y, Math.Min(a.X, b.X), Math.Max(a.X, b.X)) : new LinkSegment(link.Id, a.X, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y));
        return (isLevel != a.X.Equals(b.X)) && ((link.Route.Length != 4) || (LinkRouting.FormOf(Schema.FindLinkType(link.Type), link.Look) != DiagramLineForm.Curved));
    }

    private static int BandOf(double value) => (int)Math.Floor(Math.Clamp(value / BandSize, -1e9, 1e9));
}
