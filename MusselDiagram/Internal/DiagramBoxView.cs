namespace MusselDiagram.Internal;

using System.Globalization;
using System.Text;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

internal sealed class DiagramBoxView : ComponentBase
{
    private DiagramBox? renderedBox;

    private RenderContext? renderedContext;

    private int renderedTemplates = -1;

    private ElementLook? renderedLook;

    private CollapseButton? renderedCollapse;

    private bool renderedHighlighted;

    [Parameter]
    [EditorRequired]
    public DiagramBox Box { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public RenderContext Context { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public DiagramTemplateSet Templates { get; set; } = default!;

    [Parameter]
    public ElementLook? Look { get; set; }

    [Parameter]
    public CollapseButton? Collapse { get; set; }

    [Parameter]
    public bool Highlighted { get; set; }

    [Parameter]
    public bool Buttons { get; set; }

    protected override bool ShouldRender() =>
        !ReferenceEquals(Box, renderedBox) || !ReferenceEquals(Context, renderedContext) || (Templates.Version != renderedTemplates) || !ReferenceEquals(Look, renderedLook) || (Collapse != renderedCollapse) || (Highlighted != renderedHighlighted);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        renderedBox = Box;
        renderedContext = Context;
        renderedTemplates = Templates.Version;
        renderedLook = Look;
        renderedCollapse = Collapse;
        renderedHighlighted = Highlighted;
        var box = Box;
        var type = Context.Index.FindBoxType(box);
        var look = type is null ? null : Context.Index.LookOf(type);
        var bounds = Context.Index.ShownBounds(box);
        var width = bounds.Width;
        var height = bounds.Height;
        var isGroup = box is DiagramGroup;
        var template = (box is DiagramNode) && (type is not null) ? Templates.Find(box.Type) : null;

        builder.OpenElement(0, "g");
        builder.AddAttribute(1, "class", ClassOf(box, type, Look, Context.Index));
        builder.AddAttribute(2, "data-id", box.Id);
        builder.AddAttribute(3, "data-type", box.Type);
        builder.AddAttribute(4, "transform", Svg.Translate(bounds.X, bounds.Y));
        if (StyleOf(look, box.Look, Look?.Style) is { } style)
        {
            builder.AddAttribute(5, "style", style);
        }

        if (template is not null)
        {
            builder.AddAttribute(6, "data-template", string.Empty);
        }
        else if ((box is DiagramNode) && (type?.Sizing == DiagramSizing.Content))
        {
            builder.AddAttribute(113, "data-fit", $"{Svg.Number(width)} {Svg.Number(height)}");
        }

        if (Highlighted)
        {
            builder.AddAttribute(117, "data-highlighted", string.Empty);
        }

        if (Context.Tooltips && (TooltipOf(box, type, Look) is { } tooltip))
        {
            builder.OpenElement(7, "title");
            builder.AddContent(8, tooltip);
            builder.CloseElement();
        }

        if (template is not null)
        {
            builder.OpenComponent<DiagramTemplateView>(9);
            builder.AddComponentParameter(70, nameof(DiagramTemplateView.Node), box);
            builder.AddComponentParameter(71, nameof(DiagramTemplateView.Template), template);
            builder.AddComponentParameter(72, nameof(DiagramTemplateView.Version), Templates.Version);
            builder.CloseComponent();
            AddPorts(builder, box, width, height);
            AddCollapse(builder);
            AddButtons(builder, type);
            builder.CloseElement();
            return;
        }

        AddShape(builder, Context.Index.ShapeOf(box), look?.Path, Context.Index.RadiusOf(box), width, height);
        if ((Collapse is { Side: null, Collapsed: false } button) && (type is DiagramGroupType { FillHitTest: false }))
        {
            builder.OpenElement(19, "rect");
            builder.AddAttribute(114, "class", "mussel-diagram-group-hit");
            builder.AddAttribute(115, "width", Svg.Number(width));
            builder.AddAttribute(116, "height", Svg.Number(button.Center.Y * 2));
            builder.CloseElement();
        }

        var header = (type as DiagramGroupType)?.Header;
        var form = header?.Form ?? DiagramHeaderForm.TopLeft;
        var icon = isGroup && (form == DiagramHeaderForm.NameOnly) ? null : box.Icon ?? look?.Icon;
        var iconId = icon is null ? null : Context.FindIconId(icon);
        var iconUrl = (icon is not null) && (iconId is null) && IconUrls.IsAllowed(icon) ? icon : null;
        var iconSize = isGroup ? header?.IconSize ?? LabelLayout.HeaderIconSize : 0;
        var (iconX, iconY) = isGroup && (form == DiagramHeaderForm.TopCenter) ? ((width - iconSize) / 2, -iconSize / 2) : (0, 0);
        var dark = (iconId is not null) && Context.HasDarkIcon(icon!);
        if (iconId is not null)
        {
            builder.OpenElement(20, "use");
            builder.AddAttribute(21, "class", dark ? "mussel-diagram-icon mussel-diagram-icon-light" : "mussel-diagram-icon");
            builder.AddAttribute(22, "href", $"#{iconId}");
            if (iconX != 0)
            {
                builder.AddAttribute(23, "x", Svg.Number(iconX));
            }

            if (iconY != 0)
            {
                builder.AddAttribute(24, "y", Svg.Number(iconY));
            }

            builder.AddAttribute(25, "width", Svg.Number(isGroup ? iconSize : width));
            builder.AddAttribute(26, "height", Svg.Number(isGroup ? iconSize : height));
            builder.CloseElement();
            if (dark)
            {
                Svg.AddDarkIcon(builder, 35, "mussel-diagram-icon mussel-diagram-icon-dark", iconId, iconX, iconY, isGroup ? iconSize : width, isGroup ? iconSize : height);
            }
        }
        else if (iconUrl is not null)
        {
            builder.OpenElement(27, "image");
            builder.AddAttribute(28, "class", "mussel-diagram-icon");
            builder.AddAttribute(29, "href", iconUrl);
            if (iconX != 0)
            {
                builder.AddAttribute(30, "x", Svg.Number(iconX));
            }

            if (iconY != 0)
            {
                builder.AddAttribute(31, "y", Svg.Number(iconY));
            }

            builder.AddAttribute(32, "width", Svg.Number(isGroup ? iconSize : width));
            builder.AddAttribute(33, "height", Svg.Number(isGroup ? iconSize : height));
            builder.AddAttribute(34, "preserveAspectRatio", "xMidYMid meet");
            builder.CloseElement();
        }

        var shown = type is null ? box with { Label = String.IsNullOrEmpty(box.Label) ? box.Type : box.Label } : box;
        var editable = (type is not null) && ((ScriptTables.PermissionsOf(box, Context.Index) & DiagramPermissions.EditText) != 0);
        foreach (var label in LabelLayout.Arrange(shown, type, isGroup && ((iconId is not null) || (iconUrl is not null)), editable))
        {
            builder.OpenElement(40, "text");
            builder.AddAttribute(41, "class", "mussel-diagram-label");
            builder.AddAttribute(42, "data-slot", label.Slot);
            if (label.IsDefault)
            {
                builder.AddAttribute(43, "data-default", string.Empty);
            }

            builder.AddAttribute(44, "data-stack", label.Stack);

            builder.AddAttribute(45, "x", Svg.Number(label.X));
            builder.AddAttribute(46, "y", Svg.Number(label.Y));
            builder.AddAttribute(47, "text-anchor", label.Anchor);
            builder.AddAttribute(48, "data-label", label.Text);
            builder.AddAttribute(49, "data-width", Svg.Number(label.Width));
            builder.AddAttribute(50, "data-lines", label.MaxLines.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(51, "data-valign", label.VerticalAlign);
            if (TextStyleOf(label.Format, box.Look?.TextColor is not null) is { } textStyle)
            {
                builder.AddAttribute(52, "style", textStyle);
            }

            builder.AddAttribute(53, "data-keep", label.KeepWithNext);
            builder.AddAttribute(54, "data-size", label.Size);

            builder.CloseElement();
        }

        AddPorts(builder, box, width, height);
        AddCollapse(builder);
        AddButtons(builder, type);
        builder.CloseElement();
    }

    private void AddCollapse(RenderTreeBuilder builder)
    {
        if (Collapse is not { } button)
        {
            return;
        }

        builder.OpenElement(100, "g");
        builder.AddAttribute(101, "class", "mussel-diagram-collapse");
        builder.AddAttribute(102, "data-side", SideName(button.Side));
        if (button.Collapsed)
        {
            builder.AddAttribute(103, "data-collapsed", string.Empty);
        }

        builder.AddAttribute(104, "transform", Svg.Translate(button.Center.X, button.Center.Y));
        builder.OpenElement(105, "circle");
        builder.AddAttribute(106, "r", Svg.Number(CollapseButton.Radius));
        builder.CloseElement();
        if (button.Collapsed)
        {
            builder.OpenElement(107, "text");
            builder.AddAttribute(108, "text-anchor", "middle");
            builder.AddAttribute(109, "dy", "0.35em");
            builder.AddContent(110, button.CountText);
            builder.CloseElement();
        }
        else
        {
            builder.OpenElement(111, "path");
            builder.AddAttribute(112, "d", "M-4 0H4");
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private void AddButtons(RenderTreeBuilder builder, DiagramBoxType? type)
    {
        if (!Buttons || (Box is not DiagramNode node) || (type is not DiagramNodeType nodeType))
        {
            return;
        }

        foreach (var place in ElementButton.Of(Context.Index, node, nodeType, Collapse?.Side))
        {
            var button = place.Button;
            builder.OpenElement(120, "g");
            builder.AddAttribute(121, "class", "mussel-diagram-button");
            builder.AddAttribute(122, "data-button", button.Name);
            builder.AddAttribute(123, "data-side", SideName(button.Side));
            builder.AddAttribute(124, "data-reach", Svg.Number(place.Reach));
            if (!place.Enabled)
            {
                builder.AddAttribute(125, "data-disabled", string.Empty);
            }

            builder.AddAttribute(126, "transform", Svg.Translate(place.Position.X, place.Position.Y));
            if (Context.Tooltips && !String.IsNullOrEmpty(button.DisplayName))
            {
                builder.OpenElement(127, "title");
                builder.AddContent(128, button.DisplayName);
                builder.CloseElement();
            }

            builder.OpenElement(130, "rect");
            builder.AddAttribute(131, "width", Svg.Number(ElementButton.Size));
            builder.AddAttribute(132, "height", Svg.Number(ElementButton.Size));
            builder.CloseElement();

            var icon = Context.Index.IconNameOf(button.Icon);
            if (Context.FindIconId(icon) is { } iconId)
            {
                var dark = Context.HasDarkIcon(icon);
                var size = ElementButton.Size - (ElementButton.IconInset * 2);
                builder.OpenElement(140, "use");
                builder.AddAttribute(141, "class", dark ? "mussel-diagram-button-icon mussel-diagram-icon-light" : "mussel-diagram-button-icon");
                builder.AddAttribute(142, "href", $"#{iconId}");
                builder.AddAttribute(143, "x", Svg.Number(ElementButton.IconInset));
                builder.AddAttribute(144, "y", Svg.Number(ElementButton.IconInset));
                builder.AddAttribute(145, "width", Svg.Number(size));
                builder.AddAttribute(146, "height", Svg.Number(size));
                builder.CloseElement();
                if (dark)
                {
                    Svg.AddDarkIcon(builder, 150, "mussel-diagram-button-icon mussel-diagram-icon-dark", iconId, ElementButton.IconInset, ElementButton.IconInset, size, size);
                }
            }

            builder.CloseElement();
        }
    }

    private static string? SideName(DiagramSide? side) => side switch
    {
        DiagramSide.Left => "left",
        DiagramSide.Right => "right",
        DiagramSide.Top => "top",
        DiagramSide.Bottom => "bottom",
        _ => null
    };

    private void AddPorts(RenderTreeBuilder builder, DiagramBox box, double width, double height)
    {
        var local = new DiagramRect(0, 0, width, height);
        foreach (var port in Context.Index.PortsOf(box))
        {
            var position = port.PositionIn(local);
            builder.OpenElement(80, "circle");
            builder.AddAttribute(81, "class", "mussel-diagram-port");
            builder.AddAttribute(82, "data-port", port.Id);
            builder.AddAttribute(83, "data-direction", port.Definition.Direction switch
            {
                DiagramPortDirection.In => "in",
                DiagramPortDirection.Out => "out",
                _ => "both"
            });
            builder.AddAttribute(84, "data-kind", port.Definition.Kind);
            builder.AddAttribute(85, "cx", Svg.Number(position.X));
            builder.AddAttribute(86, "cy", Svg.Number(position.Y));
            builder.AddAttribute(87, "r", "4");
            if (port.Definition.Visibility == DiagramPortVisibility.WhileConnecting)
            {
                builder.AddAttribute(88, "data-hidden", string.Empty);
            }
            else if (port.Definition.Visibility == DiagramPortVisibility.Hover)
            {
                builder.AddAttribute(89, "data-hover", string.Empty);
            }

            if (Context.Index.PortKindOf(port) is { Stroke: { } stroke })
            {
                builder.AddAttribute(118, "style", $"--mussel-diagram-port-kind-stroke: {stroke};");
            }

            if (Context.Tooltips && !String.IsNullOrEmpty(port.Definition.Label))
            {
                builder.OpenElement(90, "title");
                builder.AddContent(91, port.Definition.Label);
                builder.CloseElement();
            }

            builder.CloseElement();
        }
    }

    private static void AddShape(RenderTreeBuilder builder, DiagramShape shape, string? path, double radius, double width, double height)
    {
        switch (shape)
        {
            case DiagramShape.Ellipse:
                builder.OpenElement(10, "ellipse");
                builder.AddAttribute(11, "class", "mussel-diagram-shape");
                builder.AddAttribute(12, "cx", Svg.Number(width / 2));
                builder.AddAttribute(13, "cy", Svg.Number(height / 2));
                builder.AddAttribute(14, "rx", Svg.Number(width / 2));
                builder.AddAttribute(15, "ry", Svg.Number(height / 2));
                builder.CloseElement();
                break;
            case DiagramShape.Diamond:
                builder.OpenElement(10, "polygon");
                builder.AddAttribute(11, "class", "mussel-diagram-shape");
                builder.AddAttribute(16, "points", $"{Svg.Number(width / 2)},0 {Svg.Number(width)},{Svg.Number(height / 2)} {Svg.Number(width / 2)},{Svg.Number(height)} 0,{Svg.Number(height / 2)}");
                builder.CloseElement();
                break;
            case DiagramShape.Path when path is not null:
                builder.OpenElement(10, "path");
                builder.AddAttribute(11, "class", "mussel-diagram-shape mussel-diagram-shape-path");
                builder.AddAttribute(17, "d", path);
                builder.AddAttribute(18, "transform", $"scale({Svg.Number(width)},{Svg.Number(height)})");
                builder.CloseElement();
                break;
            default:
                builder.OpenElement(10, "rect");
                builder.AddAttribute(11, "class", "mussel-diagram-shape");
                builder.AddAttribute(12, "width", Svg.Number(width));
                builder.AddAttribute(13, "height", Svg.Number(height));
                if (radius > 0)
                {
                    builder.AddAttribute(14, "rx", Svg.Number(LookValues.LimitRadius(radius, width, height)));
                }

                builder.CloseElement();
                break;
        }
    }

    private static string ClassOf(DiagramBox box, DiagramBoxType? type, ElementLook? look, SchemaIndex index)
    {
        var permissions = ScriptTables.PermissionsOf(box, index);
        var builder = new StringBuilder(box is DiagramGroup ? "mussel-diagram-group" : "mussel-diagram-node");
        if (type is null)
        {
            builder.Append(" mussel-diagram-unregistered");
        }

        if (box.Locked)
        {
            builder.Append(" mussel-diagram-locked");
        }

        if ((type is DiagramGroupType { FillHitTest: true }) || index.IsFolded(box))
        {
            builder.Append(" mussel-diagram-fill-hit");
        }

        if ((permissions & DiagramPermissions.Move) == 0)
        {
            builder.Append(" mussel-diagram-fixed");
        }

        if ((permissions & DiagramPermissions.Connect) == 0)
        {
            builder.Append(" mussel-diagram-unconnectable");
        }

        AppendLook(builder, look);
        return builder.ToString();
    }

    private static string? StyleOf(ResolvedLook? look, DiagramBoxLook? own, DiagramRenderOverride? style)
    {
        var builder = new StringBuilder();
        if (look is not null)
        {
            Append(builder, "--mussel-diagram-shape-fill", look.Fill);
            Append(builder, "--mussel-diagram-shape-stroke", look.Stroke);
            Append(builder, "--mussel-diagram-shape-stroke-width", look.StrokeWidth is { } strokeWidth ? Svg.Number(strokeWidth) : null);
            Append(builder, "--mussel-diagram-shape-dash", Svg.Dash(look.Dash));
        }

        if (own is not null)
        {
            Append(builder, "--mussel-diagram-shape-fill", own.Fill);
            Append(builder, "--mussel-diagram-shape-stroke", own.Stroke);
            Append(builder, "--mussel-diagram-shape-stroke-width", own.StrokeWidth is { } ownWidth ? Svg.Number(ownWidth) : null);
            Append(builder, "--mussel-diagram-shape-dash", own.Dash is { } dash ? Svg.Dash(dash) ?? "none" : null);
            Append(builder, "--mussel-diagram-text-color", own.TextColor);
        }

        AppendOverride(builder, style);
        return builder.Length == 0 ? null : builder.ToString();
    }

    private static string? TooltipOf(DiagramBox box, DiagramBoxType? type, ElementLook? look)
    {
        var own = type?.GetTooltip?.Invoke(box);
        if (look?.IssueText is not { } issues)
        {
            return String.IsNullOrEmpty(own) ? null : own;
        }

        var head = String.IsNullOrEmpty(own) ? box.Label : own;
        return String.IsNullOrEmpty(head) ? issues : $"{head}\n{issues}";
    }

    internal static void AppendLook(StringBuilder builder, ElementLook? look)
    {
        if (look is null)
        {
            return;
        }

        foreach (var state in look.States)
        {
            builder.Append(" mussel-diagram-state-").Append(state);
        }

        if (look.Severity is { } severity)
        {
            builder.Append(severity == DiagramIssueSeverity.Error ? " mussel-diagram-error" : " mussel-diagram-warning");
        }
    }

    internal static void AppendOverride(StringBuilder builder, DiagramRenderOverride? style)
    {
        if (style is null)
        {
            return;
        }

        Append(builder, "--mussel-diagram-override-fill", ColorOf(style.Fill));
        Append(builder, "--mussel-diagram-override-stroke", ColorOf(style.Stroke));
        Append(builder, "--mussel-diagram-override-stroke-width", style.StrokeWidth is { } strokeWidth ? Svg.Number(strokeWidth) : null);
        Append(builder, "--mussel-diagram-override-dash", style.Dash is { } dash ? Svg.Dash(dash) ?? "none" : null);
        Append(builder, "--mussel-diagram-override-opacity", style.Opacity is { } opacity ? Svg.Number(opacity) : null);
    }

    internal static string? TextStyleOf(DiagramTextFormat? format, bool ownColor)
    {
        if (format is null)
        {
            return null;
        }

        var builder = new StringBuilder();
        Append(builder, "font-family", format.FontFamily);
        Append(builder, "font-size", format.FontSize is { } size ? $"{Svg.Number(size)}px" : null);
        Append(builder, "font-weight", format.FontWeight);
        Append(builder, "fill", ownColor ? null : format.Color);
        return builder.Length == 0 ? null : builder.ToString();
    }

    private static string? ColorOf(string? value) => (value is not null) && LookValues.IsColor(value) ? value : null;

    private static void Append(StringBuilder builder, string name, string? value)
    {
        if (value is null)
        {
            return;
        }

        builder.Append(name).Append(": ").Append(value).Append(';');
    }
}
