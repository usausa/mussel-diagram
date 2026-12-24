namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.InteropServices;

internal abstract record LinkTrack;

internal readonly record struct LaneEnds(PortPlacement? From, PortPlacement? To)
{
    public bool HasPort => (From is not null) || (To is not null);

    public bool IsHalf => (From is null) != (To is null);
}

internal sealed record LaneSet(ImmutableArray<LaneEnds> Ends, double Width, double Height)
{
    public ImmutableArray<string> Ids { get; init; } = [];

    public bool HasPort { get; } = Ends.Any(static x => x.HasPort);

    public double MaxSpread => Math.Max(LaneShift.Spacing, Math.Max(Width, Height) * 3) * (Ends.Length - 1) / 2;

    public double SpreadWithin(double side) => HasPort ? Math.Max(MaxSpread, side) : MaxSpread;

    public bool Equals(LaneSet? other) =>
        ReferenceEquals(this, other) || ((other is not null) && Width.Equals(other.Width) && Height.Equals(other.Height) && Ends.SequenceEqual(other.Ends));

    public override int GetHashCode() => HashCode.Combine(Ends.Length, Width, Height);
}

internal sealed record LinkLane(int Index, LaneSet Set, bool Reversed) : LinkTrack
{
    public LaneEnds Ends => Set.Ends[Index];

    public bool IsShared => Ends.HasPort && (Set.Ends.Count(x => x == Ends) > 1);
}

internal sealed class LinkLanes
{
    private static readonly ImmutableDictionary<string, LinkTrack> NoTracks = ImmutableDictionary.Create<string, LinkTrack>(StringComparer.Ordinal, ReferenceEqualityComparer.Instance);

    private readonly ushort[] keys;

    private readonly ImmutableDictionary<string, LinkTrack> tracks;

    private LinkLanes(SchemaIndex schema, ushort[] keys, LaneBuilder builder)
    {
        Schema = schema;
        this.keys = keys;
        tracks = builder.Tracks.ToImmutable();
        HasPort = builder.HasPort;
        MaxSpread = builder.MaxSpread;
    }

    private LinkLanes(LinkLanes former, ushort key)
    {
        Schema = former.Schema;
        keys = [.. former.keys, key];
        tracks = former.tracks;
        HasPort = former.HasPort;
        MaxSpread = former.MaxSpread;
    }

    public SchemaIndex Schema { get; }

    public bool HasPort { get; }

    public double MaxSpread { get; }

    public static LinkLanes Create(ReadOnlySpan<DiagramLink> links, LinkScene scene)
    {
        var keys = new ushort[links.Length];
        var found = new HashSet<ushort>(links.Length);
        var shared = new HashSet<ushort>();
        for (var i = 0; i < keys.Length; i++)
        {
            keys[i] = scene.KeyOf(links[i]);
            if ((keys[i] == LanePair.LoopKey) || ((keys[i] != LanePair.NoKey) && !found.Add(keys[i])))
            {
                shared.Add(keys[i]);
            }
        }

        var groups = new Dictionary<LanePair, List<DiagramLink>>();
        for (var i = 0; (i < keys.Length) && (shared.Count > 0); i++)
        {
            if (shared.Contains(keys[i]) && (scene.PairOf(links[i]) is { } pair))
            {
                (CollectionsMarshal.GetValueRefOrAddDefault(groups, pair, out _) ??= []).Add(links[i]);
            }
        }

        var builder = new LaneBuilder(scene, NoTracks.ToBuilder());
        foreach (var (pair, group) in groups)
        {
            builder.Lay(pair, group);
        }

        return new LinkLanes(scene.Schema, keys, builder);
    }

    public LinkLanes With(HashSet<string> edited, bool boxesChanged, ReadOnlySpan<DiagramLink> former, ReadOnlySpan<DiagramLink> links, LinkScene scene)
    {
        var movesLoops = boxesChanged && !tracks.IsEmpty && keys.Contains(LanePair.LoopKey);
        if ((edited.Count == 0) && !movesLoops)
        {
            return this;
        }

        if (edited.Count > links.Length / 4)
        {
            return Create(links, scene);
        }

        if (!movesLoops && (edited.Count == 1) && (links.Length == former.Length + 1) && edited.Contains(links[^1].Id))
        {
            var key = scene.KeyOf(links[^1]);
            if ((key == LanePair.NoKey) || ((key != LanePair.LoopKey) && !keys.Contains(key)))
            {
                return new LinkLanes(this, key);
            }
        }

        var touched = new HashSet<ushort>();
        var builder = new LaneBuilder(scene, tracks.ToBuilder()) { HasPort = HasPort, MaxSpread = MaxSpread };
        var next = edited.Count == 0 ? keys : KeysOf(edited, former, links, builder, touched);
        if (movesLoops)
        {
            touched.Add(LanePair.LoopKey);
        }

        foreach (var key in touched)
        {
            var members = LinksOf(key, next, links);
            if ((members.Count == 1) && (key != LanePair.LoopKey))
            {
                builder.Tracks.Remove(members[0].Id);
                continue;
            }

            foreach (var group in members.GroupBy(scene.PairOf))
            {
                builder.Lay(group.Key.GetValueOrDefault(), [.. group]);
            }
        }

        return new LinkLanes(Schema, next, builder);
    }

    public LinkTrack? Find(string id) => tracks.IsEmpty ? null : tracks.GetValueOrDefault(id);

    public ImmutableArray<string> SetOf(string id) => Find(id) is LinkLane lane ? lane.Set.Ids : [];

    public IEnumerable<string> ChangedFrom(LinkLanes former) =>
        ReferenceEquals(tracks, former.tracks) ? [] : tracks.Keys.Union(former.tracks.Keys, StringComparer.Ordinal).Where(x => Find(x) != former.Find(x));

    private static List<DiagramLink> LinksOf(ushort key, ushort[] keys, ReadOnlySpan<DiagramLink> links)
    {
        var result = new List<DiagramLink>();
        for (var i = key == LanePair.NoKey ? -1 : Array.IndexOf(keys, key); i >= 0; i = Array.IndexOf(keys, key, i + 1))
        {
            result.Add(links[i]);
        }

        return result;
    }

    private ushort[] KeysOf(HashSet<string> edited, ReadOnlySpan<DiagramLink> former, ReadOnlySpan<DiagramLink> links, LaneBuilder builder, HashSet<ushort> touched)
    {
        var result = new ushort[links.Length];
        var j = 0;
        for (var i = 0; i < result.Length; i++)
        {
            var link = links[i];
            if ((j < former.Length) && ReferenceEquals(former[j], link))
            {
                result[i] = keys[j++];
            }
            else if (edited.Contains(link.Id))
            {
                result[i] = builder.Scene.KeyOf(link);
                touched.Add(result[i]);
                if ((j < former.Length) && String.Equals(former[j].Id, link.Id, StringComparison.Ordinal))
                {
                    Leave(link.Id, keys[j++]);
                }
            }
            else
            {
                while (!String.Equals(former[j].Id, link.Id, StringComparison.Ordinal))
                {
                    Leave(former[j].Id, keys[j++]);
                }

                result[i] = keys[j++];
            }
        }

        for (; j < former.Length; j++)
        {
            Leave(former[j].Id, keys[j]);
        }

        return result;

        void Leave(string id, ushort key)
        {
            builder.Tracks.Remove(id);
            touched.Add(key);
        }
    }
}
