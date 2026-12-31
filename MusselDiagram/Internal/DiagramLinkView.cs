namespace MusselDiagram.Internal;

using System.Globalization;
using System.Text;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

internal sealed class DiagramLinkView : ComponentBase
{
    private DiagramLink? renderedLink;

    private RenderContext? renderedContext;

    private ElementLook? renderedLook;

    private string? renderedJumpPath;

    private bool renderedHighlighted;

    private LinkKind? renderedKind;

    [Parameter]
    [EditorRequired]
    public DiagramLink Link { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public RenderContext Context { get; set; } = default!;

    [Parameter]
    public ElementLook? Look { get; set; }

    [Parameter]
    public string? JumpPath { get; set; }

    [Parameter]
    public bool Highlighted { get; set; }

    [Parameter]
    public LinkKind? Kind { get; set; }

    protected override bool ShouldRender() =>
        !ReferenceEquals(Link, renderedLink) || !ReferenceEquals(Context, renderedContext) || !ReferenceEquals(Look, renderedLook) || !String.Equals(JumpPath, renderedJumpPath, StringComparison.Ordinal) || (Highlighted != renderedHighlighted) || !ReferenceEquals(Kind, renderedKind);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        renderedLink = Link;
        renderedContext = Context;
        renderedLook = Look;
        renderedJumpPath = JumpPath;
        renderedHighlighted = Highlighted;
        renderedKind = Kind;
        var link = Link;
        var type = Context.Index.FindLinkType(link.Type);
        var form = LinkRouting.FormOf(type, link.Look);
        var radius = LinkRouting.RadiusOf(type, link.Look);
        var (sourceCut, targetCut) = LinkRouting.Cuts(type, link.Look);

        builder.OpenElement(0, "g");
        var classes = new StringBuilder(type is null ? "mussel-diagram-link mussel-diagram-unregistered" : "mussel-diagram-link");
        DiagramBoxView.AppendLook(classes, Look);
        if (Kind is { Mismatched: true })
        {
            classes.Append(" mussel-diagram-mismatched");
        }

        if ((ScriptTables.PermissionsOf(link, Context.Index) & DiagramPermissions.Move) == 0)
        {
            classes.Append(" mussel-diagram-fixed");
        }

        builder.AddAttribute(1, "class", classes.ToString());
        builder.AddAttribute(2, "data-id", link.Id);
        builder.AddAttribute(3, "data-type", link.Type);
        if (StyleOf(type is null ? null : Context.Index.LookOf(type), Kind?.Kind, link.Look, Look?.Style) is { } style)
        {
            builder.AddAttribute(4, "style", style);
        }

        if (Highlighted)
        {
            builder.AddAttribute(7, "data-highlighted", string.Empty);
        }

        if (Context.Tooltips && (TooltipOf(link, type, Look) is { } tooltip))
        {
            builder.OpenElement(5, "title");
            builder.AddContent(6, tooltip);
            builder.CloseElement();
        }

        builder.OpenElement(10, "path");
        builder.AddAttribute(11, "class", "mussel-diagram-link-hit");
        builder.AddAttribute(12, "d", LinkRouting.ToPath(link.Route, form, 0, 0, radius));
        builder.CloseElement();

        builder.OpenElement(20, "path");
        builder.AddAttribute(21, "class", "mussel-diagram-link-line");
        builder.AddAttribute(22, "d", JumpPath ?? LinkRouting.ToPath(link.Route, form, sourceCut, targetCut, radius));
        var (start, end) = Context.ResolveMarkers(link, Kind);
        if (start is not null)
        {
            builder.AddAttribute(23, "marker-start", $"url(#{start})");
        }

        if (end is not null)
        {
            builder.AddAttribute(24, "marker-end", $"url(#{end})");
        }

        builder.CloseElement();
        foreach (var group in LinkLabelLayout.Arrange(link, type, form))
        {
            AddLabels(builder, group);
        }

        builder.CloseElement();
    }

    internal static string PlacementName(DiagramLinkLabelPlacement placement) => placement switch
    {
        DiagramLinkLabelPlacement.Source => "source",
        DiagramLinkLabelPlacement.Target => "target",
        _ => "middle"
    };

    private static void AddLabels(RenderTreeBuilder builder, LinkLabelGroup group)
    {
        var placement = PlacementName(group.Placement);
        var beside = group.Side == DiagramLinkLabelSide.Beside;
        var moved = group.Moved is { } at ? $":{Svg.Number(at.Along)}:{Svg.Number(at.Offset.X)}:{Svg.Number(at.Offset.Y)}" : null;
        builder.OpenElement(30, "g");
        builder.SetKey($"{placement}:{(beside ? "beside" : "on")}:{Svg.Number(group.Distance)}{moved}");
        builder.AddAttribute(31, "class", "mussel-diagram-link-label");
        builder.AddAttribute(32, "data-placement", placement);
        if (group.Moved is { } position)
        {
            builder.AddAttribute(33, "data-along", Svg.Number(position.Along));
            builder.AddAttribute(34, "data-offset", $"{Svg.Number(position.Offset.X)} {Svg.Number(position.Offset.Y)}");
        }
        else if (group.Placement != DiagramLinkLabelPlacement.Middle)
        {
            builder.AddAttribute(35, "data-distance", Svg.Number(group.Distance));
        }

        if (beside)
        {
            builder.AddAttribute(36, "data-side", "beside");
        }

        builder.AddAttribute(37, "data-tangent", $"{Svg.Number(group.Tangent.X)} {Svg.Number(group.Tangent.Y)}");
        builder.AddAttribute(38, "transform", Svg.Translate(group.Point.X, group.Point.Y));
        builder.OpenElement(39, "g");
        builder.AddAttribute(40, "class", "mussel-diagram-link-label-body");
        builder.OpenElement(41, "rect");
        builder.AddAttribute(42, "class", "mussel-diagram-link-label-background");
        builder.CloseElement();
        var stack = group.Labels.Length > 1 ? placement : null;
        foreach (var label in group.Labels)
        {
            builder.OpenElement(43, "text");
            builder.AddAttribute(44, "class", "mussel-diagram-label");
            builder.AddAttribute(45, "data-slot", label.Slot);
            if (label.IsDefault)
            {
                builder.AddAttribute(46, "data-default", string.Empty);
            }

            builder.AddAttribute(47, "data-stack", stack);
            builder.AddAttribute(48, "x", "0");
            builder.AddAttribute(49, "text-anchor", label.Format?.Alignment switch
            {
                DiagramTextAlignment.Start => "start",
                DiagramTextAlignment.End => "end",
                _ => "middle"
            });
            builder.AddAttribute(50, "data-label", label.Text);
            if (label.Width is { } width)
            {
                builder.AddAttribute(51, "data-width", Svg.Number(width));
            }

            builder.AddAttribute(52, "data-lines", label.MaxLines.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(53, "data-valign", "middle");
            if (DiagramBoxView.TextStyleOf(label.Format, false) is { } textStyle)
            {
                builder.AddAttribute(54, "style", textStyle);
            }

            builder.AddAttribute(55, "data-keep", label.KeepWithNext);
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }

    internal static string? StyleOf(ResolvedLook? look, DiagramPortKind? kind, DiagramLinkLook? own, DiagramRenderOverride? style)
    {
        var builder = new StringBuilder();
        if (look?.Stroke is not null)
        {
            builder.Append("--mussel-diagram-link-stroke: ").Append(look.Stroke).Append(';');
        }

        if (look?.StrokeWidth is { } width)
        {
            builder.Append("--mussel-diagram-link-stroke-width: ").Append(Svg.Number(width)).Append(';');
        }

        if (kind?.Stroke is not null)
        {
            builder.Append("--mussel-diagram-link-stroke: ").Append(kind.Stroke).Append(';');
        }

        if (kind?.StrokeWidth is { } kindWidth)
        {
            builder.Append("--mussel-diagram-link-stroke-width: ").Append(Svg.Number(kindWidth)).Append(';');
        }

        if ((look is not null) && (Svg.Dash(look.Dash) is { } dash))
        {
            builder.Append("--mussel-diagram-link-dash: ").Append(dash).Append(';');
        }

        if (own?.Stroke is not null)
        {
            builder.Append("--mussel-diagram-link-stroke: ").Append(own.Stroke).Append(';');
        }

        if (own?.StrokeWidth is { } ownWidth)
        {
            builder.Append("--mussel-diagram-link-stroke-width: ").Append(Svg.Number(ownWidth)).Append(';');
        }

        if (own?.Dash is { } ownDash)
        {
            builder.Append("--mussel-diagram-link-dash: ").Append(Svg.Dash(ownDash) ?? "none").Append(';');
        }

        DiagramBoxView.AppendOverride(builder, style);
        return builder.Length == 0 ? null : builder.ToString();
    }

    private static string? TooltipOf(DiagramLink link, DiagramLinkType? type, ElementLook? look)
    {
        var own = type?.GetTooltip?.Invoke(link);
        if (look?.IssueText is not { } issues)
        {
            return String.IsNullOrEmpty(own) ? null : own;
        }

        return String.IsNullOrEmpty(own) ? issues : $"{own}\n{issues}";
    }
}
