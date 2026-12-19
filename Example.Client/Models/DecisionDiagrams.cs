namespace Example.Client.Models;

using System.Collections.Immutable;
using System.Text.RegularExpressions;

public static partial class DecisionDiagrams
{
    public const string Decision = "decision";

    public const string Chance = "chance";

    public const string Outcome = "outcome";

    public const string Branch = "branch";

    public const string DecisionValue = "decision-value";

    public const string ChanceValue = "chance-value";

    private const string ValueSlot = "value";

    private const double Faded = 0.35;

    public static IReadOnlyList<DiagramBadgeKind> BadgeKinds { get; } =
    [
        new() { Name = DecisionValue, Corner = DiagramCorner.TopRight },
        new() { Name = ChanceValue, Corner = DiagramCorner.BottomLeft }
    ];

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            new DiagramNodeType
            {
                Name = Decision,
                DisplayName = "決定",
                Size = new DiagramSize(120, 40),
                MinSize = new DiagramSize(40, 36),
                Sizing = DiagramSizing.Content,
                TreeArrangement = new DiagramTreeLayout { Direction = DiagramLayoutDirection.Right, Spacing = 40, LevelSpacing = 180 },
                Look = new DiagramLook { Fill = "var(--example-blue-fill)", Stroke = "var(--example-blue-stroke)" },
                Slots = [new DiagramLabelSlot { Name = "label", Width = 160, DefaultText = "決定" }]
            },
            new DiagramNodeType
            {
                Name = Chance,
                DisplayName = "確率",
                Size = new DiagramSize(32, 32),
                MinSize = new DiagramSize(32, 32),
                Sizing = DiagramSizing.Content,
                Look = new DiagramLook { Shape = DiagramShape.Ellipse, Fill = "var(--example-green-fill)", Stroke = "var(--example-green-stroke)" },
                Slots = [new DiagramLabelSlot { Name = "label", Placement = DiagramLabelPlacement.Above, Width = 160 }]
            },
            new DiagramNodeType
            {
                Name = Outcome,
                DisplayName = "結果",
                Size = new DiagramSize(24, 28),
                MinSize = new DiagramSize(24, 28),
                Sizing = DiagramSizing.Content,
                Look = new DiagramLook { Shape = DiagramShape.Path, Path = "M1,0L0,0.5L1,1Z", Fill = "var(--example-orange-fill)", Stroke = "var(--example-orange-stroke)" },
                Slots = [new DiagramLabelSlot { Name = ValueSlot, Placement = DiagramLabelPlacement.After, Width = 160, DefaultText = "値" }]
            }
        ],
        LinkTypes =
        [
            new DiagramLinkType
            {
                Name = Branch,
                DisplayName = "枝",
                Form = DiagramLineForm.Orthogonal,
                TargetMarker = DiagramMarker.None,
                Tree = true,
                AllowCycles = false,
                Slots =
                [
                    new DiagramLinkLabelSlot { Name = "name", Placement = DiagramLinkLabelPlacement.Target, Distance = 46, Side = DiagramLinkLabelSide.Beside, DefaultText = "名前" },
                    new DiagramLinkLabelSlot { Name = ValueSlot, Placement = DiagramLinkLabelPlacement.Target, Distance = 46, Side = DiagramLinkLabelSide.Beside, DefaultText = "確率・費用" }
                ]
            }
        ],
        DefaultLinkType = Branch,
        Rules = new DiagramAppRules { Check = Issues }
    };

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        using (diagram.BeginUpdate())
        {
            diagram.Add(Node("launch", Decision, "新製品を発売するか", 0));
            diagram.Add(Node("market", Chance, "市場反応", 0));
            diagram.Add(Node("expand", Decision, "増産するか", 0));
            diagram.Add(Node("demand", Chance, "需要", 0));
            diagram.Add(Node("lasting", Outcome, "1,500 万円", 0));
            diagram.Add(Node("falling", Outcome, "600 万円", 1));
            diagram.Add(Node("steady", Outcome, "900 万円", 1));
            diagram.Add(Node("poor", Outcome, "100 万円", 1));
            diagram.Add(Node("stay", Outcome, "0 万円", 1));
            diagram.Connect(Link("launch", "market", "発売する", "費用 300"));
            diagram.Connect(Link("launch", "stay", "発売しない", "費用 0"));
            diagram.Connect(Link("market", "expand", "好評", "60%"));
            diagram.Connect(Link("market", "poor", "不評", "40%"));
            diagram.Connect(Link("expand", "demand", "増産する", "費用 200"));
            diagram.Connect(Link("expand", "steady", "増産しない", "費用 0"));
            diagram.Connect(Link("demand", "lasting", "継続", "70%"));
            diagram.Connect(Link("demand", "falling", "減少", "30%"));
            diagram.Replace(((DiagramNode)diagram.Find("demand")!) with { Collapsed = true });
        }

        diagram.ClearHistory();
        return diagram;
    }

    public static Dictionary<string, DiagramOverlay> Overlays(DiagramSnapshot snapshot)
    {
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        var chosen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var node in snapshot.Nodes)
        {
            Evaluate(snapshot, node.Id, values, chosen, new HashSet<string>(StringComparer.Ordinal));
        }

        var overlays = new Dictionary<string, DiagramOverlay>(StringComparer.Ordinal);
        foreach (var (id, value) in values)
        {
            if (snapshot.Find(id) is DiagramNode { Type: Decision or Chance } node)
            {
                overlays[id] = new DiagramOverlay { Badges = [new DiagramBadge { Kind = node.Type == Decision ? DecisionValue : ChanceValue, Text = $"期待値 {Format(value)}" }] };
            }
        }

        foreach (var (decision, linkId) in chosen)
        {
            foreach (var link in BranchesOf(snapshot, decision))
            {
                if (String.Equals(link.Id, linkId, StringComparison.Ordinal))
                {
                    overlays[link.Id] = Styled(overlays.GetValueOrDefault(link.Id), new DiagramRenderOverride { StrokeWidth = 3 });
                }
                else
                {
                    Fade(snapshot, link, overlays);
                }
            }
        }

        return overlays;
    }

    private static IEnumerable<DiagramIssue> Issues(DiagramSnapshot snapshot)
    {
        foreach (var node in snapshot.Nodes)
        {
            if (node is not { Type: Chance })
            {
                continue;
            }

            var branches = BranchesOf(snapshot, node.Id);
            var sum = branches.Sum(static x => Amount(TextOf(x)) ?? 0);
            if ((branches.Count > 0) && (Math.Abs(sum - 1) > 0.0001))
            {
                yield return new DiagramIssue(DiagramIssueSeverity.Warning, DiagramIssueKind.App, $"確率の合計が {(sum * 100).ToString("0.#", CultureInfo.InvariantCulture)}% です。100% にしてください") { ElementIds = [node.Id] };
            }
        }
    }

    private static double Evaluate(DiagramSnapshot snapshot, string id, Dictionary<string, double> values, Dictionary<string, string> chosen, HashSet<string> path)
    {
        if (values.TryGetValue(id, out var known))
        {
            return known;
        }

        if ((snapshot.Find(id) is not DiagramNode node) || !path.Add(id))
        {
            return 0;
        }

        var branches = BranchesOf(snapshot, id);
        double value;
        switch (node.Type)
        {
            case Chance:
                value = branches.Sum(x => (Amount(TextOf(x)) ?? 0) * Evaluate(snapshot, x.Target.ElementId, values, chosen, path));
                break;
            case Decision when branches.Count > 0:
                var best = branches.MaxBy(x => Evaluate(snapshot, x.Target.ElementId, values, chosen, path) - (Amount(TextOf(x)) ?? 0))!;
                value = values[best.Target.ElementId] - (Amount(TextOf(best)) ?? 0);
                chosen[id] = best.Id;
                break;
            case Outcome:
                value = Amount(node.Label) ?? 0;
                break;
            default:
                value = 0;
                break;
        }

        path.Remove(id);
        values[id] = value;
        return value;
    }

    private static void Fade(DiagramSnapshot snapshot, DiagramLink link, Dictionary<string, DiagramOverlay> overlays)
    {
        var faded = new DiagramRenderOverride { Opacity = Faded };
        overlays[link.Id] = Styled(overlays.GetValueOrDefault(link.Id), faded);
        var reached = new HashSet<string>(StringComparer.Ordinal) { link.Target.ElementId };
        var queue = new Queue<string>([link.Target.ElementId]);
        while (queue.TryDequeue(out var current))
        {
            overlays[current] = Styled(overlays.GetValueOrDefault(current), faded);
            foreach (var branch in BranchesOf(snapshot, current))
            {
                overlays[branch.Id] = Styled(overlays.GetValueOrDefault(branch.Id), faded);
                if (reached.Add(branch.Target.ElementId))
                {
                    queue.Enqueue(branch.Target.ElementId);
                }
            }
        }
    }

    private static DiagramOverlay Styled(DiagramOverlay? overlay, DiagramRenderOverride style) =>
        (overlay ?? new DiagramOverlay()) with { Style = style };

    private static List<DiagramLink> BranchesOf(DiagramSnapshot snapshot, string id) =>
        [.. snapshot.GetLinks(id, DiagramLinkDirection.Out).Where(static x => x is { Type: Branch })];

    private static string? TextOf(DiagramLink link) => link.Texts.GetValueOrDefault(ValueSlot);

    private static double? Amount(string? text)
    {
        if (String.IsNullOrEmpty(text) || (NumberPattern().Match(text) is not { Success: true } match))
        {
            return null;
        }

        var value = Double.Parse(match.Groups["digits"].Value.Replace(",", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture);
        if (match.Groups["minus"].Success)
        {
            value = -value;
        }

        return match.Groups["percent"].Success ? value / 100 : value;
    }

    private static string Format(double value) => $"{value.ToString("#,0.#", CultureInfo.InvariantCulture)} 万円";

    private static DiagramNode Node(string id, string type, string label, double y) =>
        new() { Id = id, Type = type, Label = label, Bounds = new DiagramRect(0, y, 40, 36) };

    private static DiagramLink Link(string source, string target, string name, string value) =>
        new() { Id = String.Create(CultureInfo.InvariantCulture, $"{source}-{target}"), Type = Branch, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target), Label = name, Texts = ImmutableDictionary<string, string>.Empty.Add(ValueSlot, value) };

    [GeneratedRegex(@"(?<minus>-)?(?<digits>\d[\d,]*(?:\.\d+)?)\s*(?<percent>%)?")]
    private static partial Regex NumberPattern();
}
