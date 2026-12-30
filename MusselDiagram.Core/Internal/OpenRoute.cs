namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal sealed record OpenRoute(ImmutableArray<DiagramPoint> Route, LinkTrack? Track, ImmutableArray<DiagramRect> Around);
