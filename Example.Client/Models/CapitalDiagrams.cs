namespace Example.Client.Models;

public static class CapitalDiagrams
{
    public const string Investment = "investment";

    public const string Trade = "trade";

    public const string Dispatch = "dispatch";

    private const string GroupCompany = "group-company";

    private const string Partner = "partner";

    public static DiagramSchema Schema { get; } = new()
    {
        NodeTypes =
        [
            Company(GroupCompany, "グループ会社", "var(--example-blue-fill)", "var(--example-blue-stroke)"),
            Company(Partner, "社外", "var(--example-node-fill)", "var(--example-node-stroke)")
        ],
        LinkTypes =
        [
            Relation(Investment, "出資", "出資比率") with { Look = new DiagramLook { Stroke = "var(--example-blue-stroke)", StrokeWidth = 2 } },
            Relation(Trade, "取引", "内容") with { Look = new DiagramLook { Stroke = "var(--example-flow-line)", Dash = DiagramDash.Dashed } },
            Relation(Dispatch, "役員派遣", "人数") with { Look = new DiagramLook { Stroke = "var(--example-orange-stroke)", Dash = DiagramDash.Dotted } }
        ],
        DefaultLinkType = Investment
    };

    public static IReadOnlyList<(string Type, string Name)> Relations { get; } = [.. Schema.LinkTypes.Select(static x => (x.Name, x.DisplayName!))];

    public static Diagram Create()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(Node("holdings", GroupCompany, 420, 40, "A ホールディングス"));
        diagram.Add(Node("bank", Partner, 40, 40, "B 銀行"));
        diagram.Add(Node("maker", GroupCompany, 120, 280, "A 製作所"));
        diagram.Add(Node("sales", GroupCompany, 420, 280, "A 販売"));
        diagram.Add(Node("joint", GroupCompany, 760, 280, "AC エナジー"));
        diagram.Add(Node("overseas", Partner, 800, 40, "C 商事"));
        diagram.Add(Node("supplier", Partner, 120, 480, "D 部品"));
        diagram.Connect(Link("bank-holdings", Investment, "bank", "holdings", "4%"));
        diagram.Connect(Link("holdings-bank", Investment, "holdings", "bank", "1%"));
        diagram.Connect(Link("bank-loan", Trade, "bank", "holdings", "融資"));
        diagram.Connect(Link("holdings-maker", Investment, "holdings", "maker", "100%"));
        diagram.Connect(Link("holdings-sales", Investment, "holdings", "sales", "80%"));
        diagram.Connect(Link("holdings-sales-board", Dispatch, "holdings", "sales", "2 名"));
        diagram.Connect(Link("holdings-joint", Investment, "holdings", "joint", "50%"));
        diagram.Connect(Link("overseas-joint", Investment, "overseas", "joint", "50%"));
        diagram.Connect(Link("overseas-joint-board", Dispatch, "overseas", "joint", "1 名"));
        diagram.Connect(Link("maker-sales", Trade, "maker", "sales", "製品供給"));
        diagram.Connect(Link("sales-joint", Trade, "sales", "joint", "販売委託"));
        diagram.Connect(Link("supplier-maker", Trade, "supplier", "maker", "部品供給"));
        diagram.Connect(Link("maker-supplier", Investment, "maker", "supplier", "15%"));
        diagram.ClearHistory();
        return diagram;
    }

    private static DiagramNodeType Company(string name, string displayName, string fill, string stroke) => new()
    {
        Name = name,
        DisplayName = displayName,
        Size = new DiagramSize(150, 50),
        Look = new DiagramLook { Fill = fill, Stroke = stroke },
        Slots = [new DiagramLabelSlot { Name = "name", Width = 134, MaxLines = 2 }],
        CreateContent = static _ => new DiagramContent { Label = "新しい会社" }
    };

    private static DiagramLinkType Relation(string name, string displayName, string slot) => new()
    {
        Name = name,
        DisplayName = displayName,
        Form = DiagramLineForm.Straight,
        Slots = [new DiagramLinkLabelSlot { Name = "value", DefaultText = slot }]
    };

    private static DiagramNode Node(string id, string type, double x, double y, string label) =>
        new() { Id = id, Type = type, Bounds = new DiagramRect(x, y, 150, 50), Label = label };

    private static DiagramLink Link(string id, string type, string source, string target, string label) =>
        new() { Id = id, Type = type, Source = new DiagramLinkEnd(source), Target = new DiagramLinkEnd(target), Label = label };
}
