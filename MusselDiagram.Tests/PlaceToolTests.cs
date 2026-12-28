namespace MusselDiagram;

using System.Text.Json;

public sealed class PlaceToolTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "server" }, new DiagramNodeType { Name = "queue" }]
    };

    private readonly BunitJSModuleInterop controller;

    public PlaceToolTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        controller = JSInterop.SetupModule(MusselDiagramView.ModulePath).SetupModule("attach", static _ => true);
        controller.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task TheScriptChangesTheToolAndTheViewAnswersWithItsNumber()
    {
        var tools = new List<DiagramTool>();
        var types = new List<string?>();
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, new Diagram(Schema))
            .Add(p => p.ToolChanged, tools.Add)
            .Add(p => p.PlacingTypeChanged, types.Add));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));
        Assert.Empty(palette.FindAll("[data-placing]"));

        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, "queue", null, 1));
        Assert.Equal(("place", "queue", 1), SentTool());
        Assert.Equal("queue", palette.Find("[data-placing]").GetAttribute("data-mussel-type"));

        view.Render(static parameters => parameters.Add(static p => p.GridVisible, true));
        Assert.Equal(("place", "queue", 1), SentTool());

        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, "server", null, 2));
        Assert.Equal("server", palette.Find("[data-placing]").GetAttribute("data-mussel-type"));

        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(false, "server", null, 3));
        Assert.Equal(("select", "server", 3), SentTool());
        Assert.Empty(palette.FindAll("[data-placing]"));
        Assert.Equal([DiagramTool.Place, DiagramTool.Select], tools);
        Assert.Equal(["queue", "server"], types);
    }

    [Fact]
    public async Task AToolThatEndedWhileTheAppHandledItsTypeIsNotToldAgain()
    {
        var gate = new TaskCompletionSource();
        var tools = new List<DiagramTool>();
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, new Diagram(Schema))
            .Add(p => p.ToolChanged, tools.Add)
            .Add(p => p.PlacingTypeChanged, _ => gate.Task));
        Task? picked = null;
        await view.InvokeAsync(() =>
        {
            picked = view.Instance.OnToolChangedAsync(true, "queue", null, 1);
        });

        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(false, "queue", null, 2));
        await view.InvokeAsync(gate.SetResult);
        await picked!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);

        Assert.Equal([DiagramTool.Select], tools);
    }

    [Fact]
    public async Task AnItemPickedWhileTheAppHandledTheTypeIsTheOnlyOneTold()
    {
        var gate = new TaskCompletionSource();
        var items = new List<DiagramPaletteItem?>();
        DiagramPaletteItem[] pair = [new() { Id = "one", Name = "one" }, new() { Id = "two", Name = "two" }];
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, new Diagram(Schema))
            .Add(static p => p.PlacingType, "queue")
            .Add(p => p.PlacingItemChanged, items.Add)
            .Add(p => p.PlacingTypeChanged, _ => gate.Task));
        Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance).Add(p => p.Items, pair));
        Task? picked = null;
        await view.InvokeAsync(() =>
        {
            picked = view.Instance.OnToolChangedAsync(true, null, "one", 1);
        });

        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, null, "two", 2));
        await view.InvokeAsync(gate.SetResult);
        await picked!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);

        Assert.Equal([pair[1]], items);
    }

    [Fact]
    public async Task TheAppChangesTheToolOnlyWithANewValue()
    {
        var view = Render<MusselDiagramView>(static parameters => parameters
            .Add(static p => p.Diagram, new Diagram(Schema))
            .Add(static p => p.Tool, DiagramTool.Connect)
            .Add(static p => p.ToolLocked, true));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        await view.InvokeAsync(() => view.Instance.OnToolChangedAsync(true, "queue", null, 1));
        view.Render(static parameters => parameters.Add(static p => p.PlacingType, "server"));
        Assert.Equal(("place", "server", 1), SentTool());
        Assert.Equal("server", palette.Find("[data-placing]").GetAttribute("data-mussel-type"));

        view.Render(static parameters => parameters.Add(static p => p.Tool, DiagramTool.Pan));
        Assert.Equal(("pan", "server", 1), SentTool());
        Assert.Empty(palette.FindAll("[data-placing]"));
        Assert.True(SentOptions().GetProperty("toolLocked").GetBoolean());
    }

    [Fact]
    public void AViewThatTakesNoDropsShowsNoToolInThePalette()
    {
        var view = Render<MusselDiagramView>(static parameters => parameters
            .Add(static p => p.Diagram, new Diagram(Schema))
            .Add(static p => p.ReadOnly, true)
            .Add(static p => p.Tool, DiagramTool.Place)
            .Add(static p => p.PlacingType, "server"));
        var palette = Render<MusselDiagramPalette>(parameters => parameters.Add(p => p.View, view.Instance));

        Assert.Empty(palette.FindAll("[data-placing]"));
    }

    private JsonElement SentOptions() => Assert.IsType<JsonElement>(controller.Invocations["setOptions"][^1].Arguments[0]);

    private (string? Tool, string? Type, int Number) SentTool()
    {
        var options = SentOptions();
        return (options.GetProperty("tool").GetString(), options.GetProperty("placingType").GetString(), options.GetProperty("toolNumber").GetInt32());
    }
}
