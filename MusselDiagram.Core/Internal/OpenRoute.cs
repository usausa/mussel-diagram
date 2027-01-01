namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed record OpenRoute(ImmutableArray<DiagramPoint> Route, LinkTrack? Track, long Around, ImmutableArray<DiagramRect> Near, ImmutableArray<string> Beside, ImmutableArray<string> Hidden, ImmutableArray<string> Unseen);
