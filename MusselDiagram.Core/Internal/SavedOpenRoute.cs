namespace MusselDiagram.Internal;

using System.Collections.Immutable;

internal readonly record struct SavedOpenRoute(ImmutableArray<DiagramPoint> Route, ImmutableArray<string> Beside, ImmutableArray<string> Unseen);
