namespace MusselDiagram;

using System.Collections.Immutable;

using MusselDiagram.Internal;

public abstract record DiagramElement
{
    public string Id { get; init; } = DiagramIds.Create();

    public required string Type { get; init; }

    public object? Data { get; init; }
}

public abstract record DiagramBox : DiagramElement
{
    public DiagramRect Bounds { get; init; }

    public string? ParentId { get; init; }

    public string? Label { get; init; }

    public ImmutableDictionary<string, string> Texts { get; init; } = [];

    public ImmutableDictionary<string, DiagramSize> LabelSizes { get; init; } = [];

    public string? Icon { get; init; }

    public DiagramBoxLook? Look { get; init; }

    public bool Locked { get; init; }

    public DiagramPermissions? Permissions { get; init; }

    public bool Collapsed { get; init; }
}

public sealed record DiagramNode : DiagramBox
{
    public DiagramAttachment? Attachment { get; init; }
}

public sealed record DiagramGroup : DiagramBox
{
    public DiagramGroupKind Kind { get; init; }

    public ImmutableArray<string> MemberIds { get; init; } = [];
}

public readonly record struct DiagramLinkEnd(string ElementId, string? PortId = null);

public readonly record struct DiagramLinkLabelPosition(double Along, DiagramPoint Offset);

public readonly record struct DiagramAttachment(DiagramSide Side, double Ratio);

public sealed record DiagramLink : DiagramElement
{
    public required DiagramLinkEnd Source { get; init; }

    public required DiagramLinkEnd Target { get; init; }

    public ImmutableArray<DiagramPoint> Route { get; init; } = [];

    public DiagramRouteState RouteState { get; init; }

    public string? RouteError { get; init; }

    internal ImmutableArray<DiagramPoint> HandRoute { get; init; }

    internal OpenRoute? OpenRoute { get; init; }

    internal ImmutableArray<DiagramPoint> OwnRoute => HandRoute.IsDefault ? Route : HandRoute;

    internal bool IsManual => RouteState == DiagramRouteState.Manual;

    public string? Label { get; init; }

    public ImmutableDictionary<string, string> Texts { get; init; } = [];

    public ImmutableDictionary<string, DiagramLinkLabelPosition> LabelPositions { get; init; } = [];

    public DiagramLinkLook? Look { get; init; }

    public bool Locked { get; init; }

    public DiagramPermissions? Permissions { get; init; }
}

public sealed record DiagramBoxLook
{
    public string? Fill { get; init; }

    public string? Stroke { get; init; }

    public double? StrokeWidth { get; init; }

    public DiagramDash? Dash { get; init; }

    public string? TextColor { get; init; }
}

public sealed record DiagramLinkLook
{
    public string? Stroke { get; init; }

    public double? StrokeWidth { get; init; }

    public DiagramDash? Dash { get; init; }

    public DiagramMarker? SourceMarker { get; init; }

    public DiagramMarker? TargetMarker { get; init; }

    public double? MarkerSize { get; init; }

    public DiagramLineForm? Form { get; init; }

    public double? CornerRadius { get; init; }

    public DiagramLineJump? Jump { get; init; }
}

public sealed record DiagramSharedItem : DiagramElement
{
    public string? Label { get; init; }
}
