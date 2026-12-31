namespace MusselDiagram;

using System.Collections.Immutable;

public sealed record DiagramTexts
{
    public static DiagramTexts English { get; } = new()
    {
        Reasons = new Dictionary<DiagramReasonKind, string>
        {
            [DiagramReasonKind.NoConnectionPoint] = "This element has no connection points.",
            [DiagramReasonKind.Direction] = "Connect an output to an input.",
            [DiagramReasonKind.PortKind] = "The port kinds don't match.",
            [DiagramReasonKind.Permission] = "This element can't be changed.",
            [DiagramReasonKind.Limit] = "This port can't take any more links.",
            [DiagramReasonKind.SelfOrDuplicate] = "Self-links and duplicate links aren't allowed.",
            [DiagramReasonKind.PeerType] = "Elements of that type can't connect to this port.",
            [DiagramReasonKind.CrossParent] = "Elements in different groups can't be connected.",
            [DiagramReasonKind.Cycle] = "Connecting would create a cycle.",
            [DiagramReasonKind.Count] = "This type has reached its maximum number of elements.",
            [DiagramReasonKind.Nesting] = "The element can't be placed here.",
            [DiagramReasonKind.Changed] = "The diagram has changed. Try again.",
            [DiagramReasonKind.Canceled] = "The change was canceled.",
            [DiagramReasonKind.TooLarge] = "The image is too large for the browser to draw.",
            [DiagramReasonKind.Clipboard] = "The image couldn't be copied."
        },
        Issues = new Dictionary<DiagramIssueKind, string>
        {
            [DiagramIssueKind.ConnectionRule] = "The link breaks a connection rule: {0}",
            [DiagramIssueKind.NestingRule] = "The element breaks a nesting rule: {0}",
            [DiagramIssueKind.MaxCount] = "Elements of the type '{0}' exceed the limit of {1}.",
            [DiagramIssueKind.RequiredType] = "Add an element of the type '{0}'.",
            [DiagramIssueKind.RequiredPort] = "Connect a link to the port '{0}'.",
            [DiagramIssueKind.MissingPort] = "The port '{0}' doesn't exist.",
            [DiagramIssueKind.MissingSharedItem] = "The shared item '{0}' doesn't exist.",
            [DiagramIssueKind.UnregisteredType] = "The type '{0}' isn't registered.",
            [DiagramIssueKind.DuplicateId] = "The ID '{0}' is duplicated.",
            [DiagramIssueKind.MissingEnd] = "An element at an end of the link doesn't exist.",
            [DiagramIssueKind.InvalidParent] = "The parent '{0}' doesn't exist, isn't a tree group, or creates a cycle.",
            [DiagramIssueKind.InvalidMember] = "The member '{0}' doesn't exist or isn't a node or tree group.",
            [DiagramIssueKind.NoMembers] = "The overlay group has no members.",
            [DiagramIssueKind.KindMismatch] = "The group kind doesn't match the type '{0}'.",
            [DiagramIssueKind.InvalidSize] = "The position or size is out of range.",
            [DiagramIssueKind.UnreadableData] = "The data can't be read as data of the type '{0}'.",
            [DiagramIssueKind.RemovedSvgContent] = "Removed from the icon '{0}': {1}",
            [DiagramIssueKind.RejectedUrl] = "URLs not allowed in '{0}' were ignored: {1}",
            [DiagramIssueKind.UnreadableIcon] = "The icon '{0}' can't be read as SVG.",
            [DiagramIssueKind.ImageNotEmbedded] = "The image '{0}' couldn't be embedded.",
            [DiagramIssueKind.InvalidLook] = "Removed style values that can't be used.",
            [DiagramIssueKind.InvalidPermissions] = "Unknown permissions were ignored: {0}"
        },
        Commands = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Undo"] = "Undo",
            ["Redo"] = "Redo",
            ["Delete"] = "Delete",
            ["DeleteAndReconnect"] = "Delete and reconnect",
            ["Cut"] = "Cut",
            ["Copy"] = "Copy",
            ["CopyImage"] = "Copy as image",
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
            ["ResetRoutes"] = "Reset routes",
            ["ToggleCollapse"] = "Collapse or expand",
            ["ExpandAll"] = "Expand all",
            ["CollapseAll"] = "Collapse all",
            ["EnterGroup"] = "Enter group",
            ["ExitGroup"] = "Exit group",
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
            ["SelectNextSibling"] = "Select next sibling",
            ["InvertSelection"] = "Invert selection",
            ["SelectNodes"] = "Select nodes and groups",
            ["SelectLinks"] = "Select links",
            ["SelectUpstream"] = "Select upstream",
            ["SelectDownstream"] = "Select downstream",
            ["SelectConnected"] = "Select connected",
            ["ConnectSelected"] = "Connect selected",
            ["ChangeType"] = "Change type"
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
