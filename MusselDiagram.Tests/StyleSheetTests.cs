namespace MusselDiagram;

using System.Globalization;
using System.Text.RegularExpressions;

public sealed partial class StyleSheetTests
{
    private const string ForcedMedia = "@media (forced-colors: active) {";

    [Fact]
    public void EveryThemeVariableIsDeclaredWithoutSpecificity()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));

        var selectors = Rule().Matches(css)
            .Where(static x => Declaration().IsMatch(x.Groups["body"].Value))
            .SelectMany(static x => TopLevelComma().Split(x.Groups["selector"].Value))
            .Select(static x => x.Trim())
            .ToList();

        Assert.NotEmpty(selectors);
        Assert.All(selectors, static x => Assert.Matches(WhereOnly(), x));
    }

    [Fact]
    public void TheStatesOfReconnectingWaitingAndEditingSlotsStayInsideTheDiagram()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));

        var selectors = Rule().Matches(css)
            .SelectMany(static x => TopLevelComma().Split(x.Groups["selector"].Value))
            .Select(static x => x.Trim())
            .Where(static x => x.Contains("[data-reconnecting]", StringComparison.Ordinal) || x.Contains("[data-pending]", StringComparison.Ordinal) || x.Contains("[data-slot][data-editing]", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(4, selectors.Count);
        Assert.All(selectors, static x => Assert.StartsWith(":where(.mussel-diagram) ", x, StringComparison.Ordinal));
    }

    [Fact]
    public void TheDiagramAndTheSearchesShowTheFocusOfTheKeyboardInTheSelectionColor()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        var rules = Rule().Matches(css[..css.IndexOf(ForcedMedia, StringComparison.Ordinal)]).ToList();
        string Body(string selector) => rules.Single(x => x.Groups["selector"].Value.Trim() == selector).Groups["body"].Value;

        var ring = rules.Single(static x => TopLevelComma().Split(x.Groups["selector"].Value).Select(static s => s.Trim()).SequenceEqual([".mussel-diagram:focus-visible", ".mussel-diagram[data-focus-ring]"])).Groups["body"].Value;
        Assert.Contains("outline: 2px solid var(--mussel-diagram-selection-color);", ring, StringComparison.Ordinal);
        Assert.Contains("outline-offset: -2px;", ring, StringComparison.Ordinal);
        Assert.Contains("border-color: var(--mussel-diagram-selection-color);", Body(".mussel-diagram-picker-search:focus-visible"), StringComparison.Ordinal);
        Assert.Contains("border-color: var(--mussel-diagram-selection-color);", Body(".mussel-diagram-palette-search:focus-visible"), StringComparison.Ordinal);
        Assert.Contains("--mussel-diagram-selection-color: #1a73e8;", Body(":where(.mussel-diagram-palette)"), StringComparison.Ordinal);
        Assert.Contains("--mussel-diagram-selection-color: #6ea8fe;", rules.Single(static x => x.Groups["selector"].Value.Contains(":where(.mussel-diagram-palette.mussel-dark)", StringComparison.Ordinal)).Groups["body"].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePickerDescriptionKeepsUpToThreeLinesBelowTheListAndHidesWhenEmpty()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        var rules = Rule().Matches(css[..css.IndexOf(ForcedMedia, StringComparison.Ordinal)]).ToList();
        string Body(string selector) => rules.Single(x => x.Groups["selector"].Value.Trim() == selector).Groups["body"].Value;

        Assert.Contains("flex: none;", Body(".mussel-diagram-picker-description"), StringComparison.Ordinal);
        Assert.Contains("-webkit-line-clamp: 3;", Body(".mussel-diagram-picker-description"), StringComparison.Ordinal);
        Assert.Contains("display: none;", Body(".mussel-diagram-picker-description:empty"), StringComparison.Ordinal);
    }

    [Fact]
    public void TheConnectToolShowsACrosshairOverElementsThatCanConnect()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        const string crosshair = ":where(.mussel-diagram-connect-tool .mussel-diagram-node, .mussel-diagram-connect-tool .mussel-diagram-group > .mussel-diagram-shape, .mussel-diagram-connect-tool .mussel-diagram-group-hit, .mussel-diagram-connect-tool .mussel-diagram-group > .mussel-diagram-label, .mussel-diagram-connect-tool .mussel-diagram-group > .mussel-diagram-icon)";
        const string unconnectable = ":where(.mussel-diagram-connect-tool .mussel-diagram-unconnectable, .mussel-diagram-connect-tool .mussel-diagram-group.mussel-diagram-unconnectable > *)";

        Assert.Contains("cursor: crosshair;", BodyOf(css, crosshair), StringComparison.Ordinal);
        Assert.Contains("cursor: default;", BodyOf(css, unconnectable), StringComparison.Ordinal);
        Assert.True(css.IndexOf(crosshair, StringComparison.Ordinal) > css.IndexOf(":where(.mussel-diagram-no-move .mussel-diagram-node", StringComparison.Ordinal));
        Assert.True(css.IndexOf(unconnectable, StringComparison.Ordinal) > css.IndexOf(crosshair, StringComparison.Ordinal));
    }

    [Fact]
    public void ThePickerAndTheEditorLieOverTheCoverOfThePlaceTool()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));

        var rules = Rule().Matches(css);
        var raised = rules.Single(static x => x.Groups["selector"].Value.Contains(".mussel-diagram-placing > .mussel-diagram-picker", StringComparison.Ordinal));

        Assert.Contains(".mussel-diagram-placing > .mussel-diagram-text-editor", raised.Groups["selector"].Value, StringComparison.Ordinal);
        Assert.True(LayerOf(raised) > LayerOf(rules.First(static x => x.Groups["selector"].Value.Trim() == ".mussel-diagram-cursor")));

        static int LayerOf(Match rule) => Int32.Parse(Layer().Match(rule.Groups["body"].Value).Groups[1].Value, CultureInfo.InvariantCulture);
    }

    [Fact]
    public void PortsOfEveryDirectionShowACrosshairUnlessNothingCanConnect()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        const string ports = ":where(.mussel-diagram-port, .mussel-diagram-handle.mussel-diagram-end-handle, .mussel-diagram-arrow)";
        const string others = ":where(.mussel-diagram-unconnectable > .mussel-diagram-port, .mussel-diagram-no-connect .mussel-diagram-port)";

        Assert.Contains("cursor: crosshair;", BodyOf(css, ports), StringComparison.Ordinal);
        Assert.Contains("cursor: inherit;", BodyOf(css, others), StringComparison.Ordinal);
        Assert.True(css.IndexOf(others, StringComparison.Ordinal) > css.IndexOf(ports, StringComparison.Ordinal));
        Assert.DoesNotContain("data-direction", css, StringComparison.Ordinal);
    }

    [Fact]
    public void WaitingForASecondPressShowsACrosshairExceptWhereItIsRefused()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        const string canvas = ":where(.mussel-diagram-linking .mussel-diagram-canvas)";
        const string labels = ":where(.mussel-diagram-linking .mussel-diagram-link-label)";
        const string refused = ":where(.mussel-diagram-linking [data-not-allowed], .mussel-diagram-linking [data-not-allowed] > *)";

        Assert.Contains("cursor: crosshair;", BodyOf(css, canvas), StringComparison.Ordinal);
        Assert.Contains("cursor: crosshair;", BodyOf(css, labels), StringComparison.Ordinal);
        Assert.Contains("cursor: not-allowed;", BodyOf(css, refused), StringComparison.Ordinal);
        Assert.True(css.IndexOf(canvas, StringComparison.Ordinal) > css.IndexOf(":where(.mussel-diagram-pan-drag) {", StringComparison.Ordinal));
        Assert.True(css.IndexOf(labels, StringComparison.Ordinal) > css.IndexOf(":where(.mussel-diagram-no-move .mussel-diagram-node", StringComparison.Ordinal));
        Assert.True(css.IndexOf(refused, StringComparison.Ordinal) > css.IndexOf(":where(.mussel-diagram-connect-tool .mussel-diagram-unconnectable", StringComparison.Ordinal));
        Assert.True(css.IndexOf(refused, StringComparison.Ordinal) > css.IndexOf(":where(.mussel-diagram-port, .mussel-diagram-handle", StringComparison.Ordinal));
    }

    [Fact]
    public void TheStartOfAWaitingLinkIsFramedInTheColorOfTheCandidatesButThicker()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        const string both = ".mussel-diagram-candidate, .mussel-diagram-connect-start";

        Assert.Contains("stroke: var(--mussel-diagram-candidate-color);", BodyOf(css, both), StringComparison.Ordinal);
        Assert.Contains("stroke-width: 1.5;", BodyOf(css, both), StringComparison.Ordinal);
        Assert.Contains("stroke-width: 3;", BodyOf(css, ".mussel-diagram-connect-start"), StringComparison.Ordinal);
        Assert.True(css.IndexOf("\n.mussel-diagram-connect-start {", StringComparison.Ordinal) > css.IndexOf("\n.mussel-diagram-candidate,", StringComparison.Ordinal));
    }

    [Fact]
    public void FewerDetailsHideTheTextPortsBadgesAndCollapseButtonsOfTheStageOnly()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        const string selector = ".mussel-diagram-stage.mussel-diagram-low-detail :is(.mussel-diagram-label, .mussel-diagram-link-label, .mussel-diagram-port, .mussel-diagram-badges, .mussel-diagram-collapse, .mussel-diagram-button)";

        Assert.Contains("display: none;", BodyOf(css, selector), StringComparison.Ordinal);
        Assert.True(css.IndexOf(selector, StringComparison.Ordinal) > css.IndexOf(".mussel-diagram-port[data-hidden][data-revealed] {", StringComparison.Ordinal));
        Assert.True(css.IndexOf(selector, StringComparison.Ordinal) > css.IndexOf(":hover > .mussel-diagram-port[data-hover] {", StringComparison.Ordinal));
        Assert.True(css.IndexOf(selector, StringComparison.Ordinal) > css.IndexOf(":hover > .mussel-diagram-collapse {", StringComparison.Ordinal));
    }

    [Fact]
    public void HoverPortsShowWhileSelectedRevealedOrHoveredByAPointerThatHovers()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        const string shown = "[data-selected] > .mussel-diagram-port[data-hover], .mussel-diagram-port[data-hover][data-revealed]";

        Assert.Contains("display: none;", BodyOf(css, ".mussel-diagram-port[data-hover]"), StringComparison.Ordinal);
        Assert.Contains("display: inline;", BodyOf(css, shown), StringComparison.Ordinal);
        Assert.Matches(HoverMedia(), css);
        Assert.True(css.IndexOf("[data-selected] > .mussel-diagram-port[data-hover],", StringComparison.Ordinal) > css.IndexOf(".mussel-diagram-port[data-hover] {", StringComparison.Ordinal));
        Assert.True(css.IndexOf(":hover > .mussel-diagram-port[data-hover] {", StringComparison.Ordinal) > css.IndexOf(".mussel-diagram-port[data-hover] {", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryThemeColorTurnsIntoASystemColorInForcedColors()
    {
        var css = File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css"));
        var forced = ForcedBlock(css);
        var plain = css[..css.IndexOf(ForcedMedia, StringComparison.Ordinal)];
        string[] selectors = [":where(.mussel-diagram)", ":where(.mussel-diagram-palette)", ":where(.mussel-diagram-minimap)"];
        string[] notColors = ["--mussel-diagram-link-width", "--mussel-diagram-pending-opacity", "--mussel-diagram-dimmed-opacity", "--mussel-diagram-font"];

        foreach (var selector in selectors)
        {
            var system = Declarations(BodyOf(forced, selector));
            var colors = Declarations(BodyOf(plain, selector)).Keys.Except(notColors).ToList();

            Assert.NotEmpty(colors);
            Assert.All(colors, x => Assert.Matches(SystemColor(), system.GetValueOrDefault(x, string.Empty)));
        }
    }

    [Fact]
    public void ForcedColorsReplaceTheColorsOfElementsButKeepNone()
    {
        var forced = ForcedBlock(File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css")));
        var element = Declarations(BodyOf(forced, ":where(.mussel-diagram-shape, .mussel-diagram-link-line, .mussel-diagram-marker > *, .mussel-diagram-picker-shape, .mussel-diagram-palette-shape, .mussel-diagram-collapse, .mussel-diagram-port)"));
        var queries = Query().Matches(forced).ToDictionary(static x => Spaces().Replace(x.Groups["selector"].Value, " ").Trim(), static x => (Condition: x.Groups["condition"].Value.Trim(), Body: x.Groups["body"].Value));
        var (fillCondition, fillBody) = queries[".mussel-diagram-shape"];
        var (strokeCondition, strokeBody) = queries[":not(.mussel-diagram-error, .mussel-diagram-warning, .mussel-diagram-unregistered, [data-candidate], [data-drop-target], [data-not-allowed]) > .mussel-diagram-shape"];
        string[] colors = ["--mussel-diagram-shape-fill", "--mussel-diagram-shape-stroke", "--mussel-diagram-override-fill", "--mussel-diagram-override-stroke", "--mussel-diagram-link-stroke", "--mussel-diagram-marker-color", "--mussel-diagram-port-kind-stroke"];

        Assert.All(colors, x => Assert.Equal("initial !important", element.GetValueOrDefault(x)));
        Assert.Equal("CanvasText !important", Declarations(BodyOf(forced, ":where(.mussel-diagram-node, .mussel-diagram-group, .mussel-diagram-link)")).GetValueOrDefault("--mussel-diagram-text-color"));
        Assert.Contains("fill: CanvasText !important;", BodyOf(forced, ":where(.mussel-diagram-label)"), StringComparison.Ordinal);
        Assert.Equal("(style(--mussel-diagram-shape-fill: none) or style(--mussel-diagram-shape-fill: transparent)) and (not style(--mussel-diagram-override-fill))", fillCondition);
        Assert.Contains("fill: none;", fillBody, StringComparison.Ordinal);
        Assert.Equal("(style(--mussel-diagram-shape-stroke: none) or style(--mussel-diagram-shape-stroke: transparent)) and (not style(--mussel-diagram-override-stroke))", strokeCondition);
        Assert.Contains("stroke: none;", strokeBody, StringComparison.Ordinal);
    }

    [Fact]
    public void ForcedColorsTellIssuesAndChoicesApartWithoutColors()
    {
        var forced = ForcedBlock(File.ReadAllText(Path.Combine(TestPaths.Root, "MusselDiagram", "wwwroot", "MusselDiagram.css")));
        var error = BodyOf(forced, ".mussel-diagram-error > .mussel-diagram-shape, .mussel-diagram-mismatched > .mussel-diagram-link-line, .mussel-diagram-error > .mussel-diagram-link-line");
        var warning = BodyOf(forced, ".mussel-diagram-warning > .mussel-diagram-shape, .mussel-diagram-warning > .mussel-diagram-link-line");
        var chosen = BodyOf(forced, ".mussel-diagram-picker-item[aria-selected=\"true\"], .mussel-diagram-palette-item[data-armed], .mussel-diagram-palette-item:hover");

        Assert.Contains("stroke-width: var(--mussel-diagram-override-stroke-width, 3);", error, StringComparison.Ordinal);
        Assert.Contains("stroke-dasharray: var(--mussel-diagram-override-dash, none);", error, StringComparison.Ordinal);
        Assert.Contains("stroke-width: var(--mussel-diagram-override-stroke-width, 3);", warning, StringComparison.Ordinal);
        Assert.Contains("stroke-dasharray: var(--mussel-diagram-override-dash, 6 4);", warning, StringComparison.Ordinal);
        Assert.Contains("stroke-dasharray: 4 3;", BodyOf(forced, "[data-not-allowed] > .mussel-diagram-shape"), StringComparison.Ordinal);
        Assert.Contains("forced-color-adjust: none;", chosen, StringComparison.Ordinal);
        Assert.Contains("background-color: Highlight;", chosen, StringComparison.Ordinal);
        Assert.Contains("color: HighlightText;", chosen, StringComparison.Ordinal);
    }

    private static string ForcedBlock(string css)
    {
        var head = css.IndexOf(ForcedMedia, StringComparison.Ordinal);
        if (head < 0)
        {
            throw new InvalidOperationException("The style sheet has no block for forced colors.");
        }

        var start = head + ForcedMedia.Length;
        var depth = 1;
        for (var i = start; i < css.Length; i++)
        {
            depth += css[i] switch
            {
                '{' => 1,
                '}' => -1,
                _ => 0
            };
            if (depth == 0)
            {
                return css[start..i];
            }
        }

        throw new InvalidOperationException("The block for forced colors is not closed.");
    }

    private static string BodyOf(string css, string selector) =>
        Rule().Matches(css).Single(x => Spaces().Replace(x.Groups["selector"].Value, " ").Trim() == selector).Groups["body"].Value;

    private static Dictionary<string, string> Declarations(string body) =>
        Variable().Matches(body).ToDictionary(static x => x.Groups["name"].Value, static x => x.Groups["value"].Value.Trim());

    [GeneratedRegex(@"(?<selector>[^{}]+)\{(?<body>[^{}]*)\}")]
    private static partial Regex Rule();

    [GeneratedRegex(@"(?:^|;)\s*--mussel-[a-z0-9-]+\s*:")]
    private static partial Regex Declaration();

    [GeneratedRegex(@",(?![^(]*\))")]
    private static partial Regex TopLevelComma();

    [GeneratedRegex(@"^(?::where\([^()]*\)\s*)+$")]
    private static partial Regex WhereOnly();

    [GeneratedRegex(@"(?<name>--[a-z0-9-]+)\s*:\s*(?<value>[^;]+);")]
    private static partial Regex Variable();

    [GeneratedRegex(@"z-index:\s*(\d+)")]
    private static partial Regex Layer();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex("^(?:Canvas|CanvasText|GrayText|Highlight|none) !important$")]
    private static partial Regex SystemColor();

    [GeneratedRegex(@"@container\s+(?<condition>[^{]+)\{\s*(?<selector>[^{}]+)\{(?<body>[^{}]*)\}\s*\}")]
    private static partial Regex Query();

    [GeneratedRegex(@"@media \(hover: hover\) \{\s*:hover > \.mussel-diagram-port\[data-hover\] \{\s*display: inline;\s*\}\s*\}")]
    private static partial Regex HoverMedia();
}
