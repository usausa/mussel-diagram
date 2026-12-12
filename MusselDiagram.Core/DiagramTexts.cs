namespace MusselDiagram;

using System.Collections.Immutable;

public sealed record DiagramTexts
{
    public static DiagramTexts English { get; } = new()
    {
        Reasons = new Dictionary<DiagramReasonKind, string>
        {
            [DiagramReasonKind.NoConnectionPoint] = "There is no connection point here.",
            [DiagramReasonKind.Direction] = "The directions of the ends do not match.",
            [DiagramReasonKind.PortKind] = "The kinds of the ports differ.",
            [DiagramReasonKind.Permission] = "This element cannot be changed.",
            [DiagramReasonKind.Limit] = "The port cannot take more links.",
            [DiagramReasonKind.SelfOrDuplicate] = "The link would connect an element to itself or repeat a link.",
            [DiagramReasonKind.PeerType] = "The port does not accept this type.",
            [DiagramReasonKind.CrossParent] = "The ends are in different groups.",
            [DiagramReasonKind.Cycle] = "The link would make a cycle.",
            [DiagramReasonKind.Count] = "The diagram has the maximum number of this type.",
            [DiagramReasonKind.Nesting] = "The element cannot be placed here.",
            [DiagramReasonKind.Changed] = "The diagram has changed. Try again.",
            [DiagramReasonKind.Canceled] = "The change was canceled.",
            [DiagramReasonKind.TooLarge] = "The image is larger than the browser can draw."
        },
        Issues = new Dictionary<DiagramIssueKind, string>
        {
            [DiagramIssueKind.ConnectionRule] = "The link breaks a connection rule: {0}",
            [DiagramIssueKind.NestingRule] = "The element breaks a nesting rule: {0}",
            [DiagramIssueKind.MaxCount] = "There are more elements of the type '{0}' than {1}.",
            [DiagramIssueKind.RequiredType] = "The diagram needs an element of the type '{0}'.",
            [DiagramIssueKind.RequiredPort] = "The port '{0}' needs a link.",
            [DiagramIssueKind.MissingPort] = "The port '{0}' does not exist.",
            [DiagramIssueKind.MissingSharedItem] = "The shared item '{0}' does not exist.",
            [DiagramIssueKind.UnregisteredType] = "The type '{0}' is not registered.",
            [DiagramIssueKind.DuplicateId] = "The ID '{0}' is used more than once.",
            [DiagramIssueKind.MissingEnd] = "An end of the link does not exist.",
            [DiagramIssueKind.InvalidParent] = "The parent '{0}' does not exist, is not a tree group or makes a cycle.",
            [DiagramIssueKind.InvalidMember] = "The member '{0}' does not exist or is not a node or a tree group.",
            [DiagramIssueKind.NoMembers] = "The overlay group has no members.",
            [DiagramIssueKind.KindMismatch] = "The kind of the group differs from the kind of the type '{0}'.",
            [DiagramIssueKind.InvalidSize] = "The position or size is out of range.",
            [DiagramIssueKind.UnreadableData] = "The data cannot be read as the data type of '{0}'.",
            [DiagramIssueKind.RemovedSvgContent] = "Removed from the icon '{0}': {1}",
            [DiagramIssueKind.RejectedUrl] = "The URLs that '{0}' refers to were not used: {1}",
            [DiagramIssueKind.UnreadableIcon] = "The icon '{0}' is not a readable SVG.",
            [DiagramIssueKind.ImageNotEmbedded] = "The image '{0}' could not be embedded.",
            [DiagramIssueKind.InvalidLook] = "The look has values that cannot be used, so they were left out."
        },
        Commands = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Undo"] = "Undo",
            ["Redo"] = "Redo",
            ["Delete"] = "Delete",
            ["DeleteAndReconnect"] = "Delete and reconnect",
            ["Cut"] = "Cut",
            ["Copy"] = "Copy",
            ["Paste"] = "Paste",
            ["PasteInPlace"] = "Paste in place",
            ["Duplicate"] = "Duplicate",
            ["SelectAll"] = "Select all",
            ["ClearSelection"] = "Clear selection",
            ["EditText"] = "Edit text",
            ["QuickAdd"] = "Quick add",
            ["Group"] = "Group",
            ["Ungroup"] = "Ungroup",
            ["CreateOverlayGroup"] = "Create overlay group",
            ["AddMembers"] = "Add to group",
            ["RemoveMembers"] = "Remove from group",
            ["BringToFront"] = "Bring to front",
            ["SendToBack"] = "Send to back",
            ["BringForward"] = "Bring forward",
            ["SendBackward"] = "Send backward",
            ["AlignLeft"] = "Align left",
            ["AlignCenter"] = "Align center",
            ["AlignRight"] = "Align right",
            ["AlignTop"] = "Align top",
            ["AlignMiddle"] = "Align middle",
            ["AlignBottom"] = "Align bottom",
            ["DistributeHorizontally"] = "Distribute horizontally",
            ["DistributeVertically"] = "Distribute vertically",
            ["ToggleLock"] = "Lock or unlock",
            ["ResetLabels"] = "Reset label positions",
            ["ToggleCollapse"] = "Collapse or expand",
            ["ExpandAll"] = "Expand all",
            ["CollapseAll"] = "Collapse all",
            ["ZoomIn"] = "Zoom in",
            ["ZoomOut"] = "Zoom out",
            ["ResetZoom"] = "Zoom to 100%",
            ["ZoomToFit"] = "Fit to view",
            ["ZoomToSelection"] = "Zoom to selection",
            ["NextIssue"] = "Next issue",
            ["PreviousIssue"] = "Previous issue",
            ["MoveLeft"] = "Move left",
            ["MoveRight"] = "Move right",
            ["MoveUp"] = "Move up",
            ["MoveDown"] = "Move down",
            ["MoveLeftLarge"] = "Move left by a large step",
            ["MoveRightLarge"] = "Move right by a large step",
            ["MoveUpLarge"] = "Move up by a large step",
            ["MoveDownLarge"] = "Move down by a large step",
            ["MoveLeftByPixel"] = "Move left by 1 px",
            ["MoveRightByPixel"] = "Move right by 1 px",
            ["MoveUpByPixel"] = "Move up by 1 px",
            ["MoveDownByPixel"] = "Move down by 1 px",
            ["MoveBranchUp"] = "Move branch up",
            ["MoveBranchDown"] = "Move branch down",
            ["MoveBranchLeft"] = "Move branch left",
            ["MoveBranchRight"] = "Move branch right",
            ["SelectNext"] = "Select next",
            ["SelectPrevious"] = "Select previous",
            ["SelectLeft"] = "Select neighbor on the left",
            ["SelectRight"] = "Select neighbor on the right",
            ["SelectUp"] = "Select neighbor above",
            ["SelectDown"] = "Select neighbor below",
            ["SelectParent"] = "Select parent",
            ["SelectFirstChild"] = "Select first child",
            ["SelectPreviousSibling"] = "Select previous sibling",
            ["SelectNextSibling"] = "Select next sibling"
        },
        SearchPlaceholder = "Search",
        NoMatches = "No matches",
        RecentTypes = "Recently used"
    };

    public IReadOnlyDictionary<DiagramReasonKind, string> Reasons { get; init; } = ImmutableDictionary<DiagramReasonKind, string>.Empty;

    public IReadOnlyDictionary<DiagramIssueKind, string> Issues { get; init; } = ImmutableDictionary<DiagramIssueKind, string>.Empty;

    public IReadOnlyDictionary<string, string> Commands { get; init; } = ImmutableDictionary<string, string>.Empty;

    public string? SearchPlaceholder { get; init; }

    public string? NoMatches { get; init; }

    public string? RecentTypes { get; init; }
}
