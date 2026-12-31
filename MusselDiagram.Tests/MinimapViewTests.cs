namespace MusselDiagram;

using System.Text.Json;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed class MinimapViewTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes =
        [
            new DiagramNodeType { Name = "plain", Look = new DiagramLook { Fill = "#dddddd" } },
            new DiagramNodeType { Name = "disk", Look = new DiagramLook { Icon = "disk", Shape = DiagramShape.Ellipse } }
        ],
        GroupTypes = [new DiagramGroupType { Name = "area", Look = new DiagramLook { Icon = "disk" } }]
    };

    [Fact]
    public async Task MinimapsAttachToTheirViewAndAgainToAnotherOne()
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Hold = "attach", Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var first = RenderView();
        var second = RenderView();
        var cut = Render<MusselDiagramMinimap>(parameters => parameters.Add(p => p.View, first.Instance));
        await first.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await first.WaitForAssertionAsync(() => Assert.Single(Attached(runtime)));
        var root = cut.Find(".mussel-diagram-minimap").GetAttribute("blazor:elementReference");

        cut.Render(parameters => parameters.Add(p => p.View, second.Instance));

        await first.WaitForAssertionAsync(() => Assert.Equal(2, Attached(runtime).Count));
        Assert.Equal([(root, first.Instance.Root.Id), (root, second.Instance.Root.Id)], Attached(runtime));
        Assert.Equal(["dispose"], instance.Calls);
        Assert.True(instance.Released);
    }

    [Fact]
    public async Task MinimapsDrawNothingWhileTheViewIsNullAndAttachWhenItComes()
    {
        var runtime = new LateRuntime { Module = { Hold = "attach", Returned = new LateModule() } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var cut = Render<MusselDiagramMinimap>(static parameters => parameters.Add(static p => p.View, null));
        var view = RenderView();
        await view.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        var empty = cut.Markup.Trim();
        var early = Attached(runtime).Count;

        cut.Render(parameters => parameters.Add(p => p.View, view.Instance));

        await view.WaitForAssertionAsync(() => Assert.Single(Attached(runtime)));
        Assert.Empty(empty);
        Assert.Equal(0, early);
        Assert.Single(cut.FindAll(".mussel-diagram-minimap > canvas[aria-hidden='true']"));
    }

    [Fact]
    public async Task MinimapsReleaseTheScriptThatAttachesAfterTheyAreGone()
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Hold = "attachMinimap", Returned = instance } };
        Services.AddSingleton<IJSRuntime>(runtime);
        var view = RenderView();
        var cut = Render<MusselDiagramMinimap>(parameters => parameters.Add(p => p.View, view.Instance));
        await view.InvokeAsync(() => runtime.Import.SetResult(runtime.Module));
        await view.WaitForAssertionAsync(() => Assert.Single(Attached(runtime)));

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        await view.InvokeAsync(runtime.Module.Resume.SetResult);

        await view.WaitForAssertionAsync(() => Assert.True(instance.Released));
        Assert.Contains("dispose", instance.Calls);
        Assert.True(runtime.Module.Released);
    }

    [Fact]
    public void MinimapsKeepTheirClassWithTheAttributesOfTheApp()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var view = RenderView();

        var cut = Render<MusselDiagramMinimap>(parameters => parameters
            .Add(p => p.View, view.Instance)
            .AddUnmatched("class", "map")
            .AddUnmatched("style", "width: 240px")
            .AddUnmatched("aria-label", "Map"));

        var root = cut.Find("div");
        Assert.Equal("mussel-diagram-minimap map", root.GetAttribute("class"));
        Assert.Equal("width: 240px", root.GetAttribute("style"));
        Assert.Equal("Map", root.GetAttribute("aria-label"));
    }

    [Fact]
    public void TheScriptGetsTheColorsThatAnElementHasItselfAndTheLookOfTheTypes()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "plain", Type = "plain", Bounds = new DiagramRect(0, 0, 100, 60) });
        diagram.Add(new DiagramNode { Id = "colored", Type = "plain", Bounds = new DiagramRect(0, 100, 100, 60), Look = new DiagramBoxLook { Fill = "#ff0000", Stroke = "var(--line)" } });
        diagram.Add(new DiagramGroup { Id = "framed", Type = "area", Bounds = new DiagramRect(200, 0, 200, 200), Look = new DiagramBoxLook { Stroke = "none" } });

        var boxes = ScriptJson.ToElement(ScriptTables.Build(0, diagram.Snapshot, diagram.Snapshot.TreesOf(diagram.Index))).GetProperty("boxes");
        var types = ScriptJson.ToElement(ScriptTables.Schema(new RenderContext(diagram.Index, "map", true), MusselDiagramOptions.Default)).GetProperty("types");

        Assert.Equal([("framed", "--mussel-diagram-shape-stroke: none;"), ("plain", null), ("colored", "--mussel-diagram-shape-fill: #ff0000;--mussel-diagram-shape-stroke: var(--line);")], Read(boxes, "id", "style", static x => x.GetString()));
        Assert.Equal([("plain", null), ("disk", true), ("area", null)], Read(types, "name", "pictured", static x => (bool?)x.GetBoolean()));
        Assert.Equal([("plain", "--mussel-diagram-shape-fill: #dddddd;"), ("disk", null), ("area", null)], Read(types, "name", "style", static x => x.GetString()));
        Assert.Equal([("plain", null), ("disk", "ellipse"), ("area", null)], Read(types, "name", "outline", static x => x.GetString()));
    }

    private static List<(string? Element, string? View)> Attached(LateRuntime runtime) =>
        [.. runtime.Module.Calls.Zip(runtime.Module.Arguments).Where(static x => x.First == "attachMinimap").Select(static x => ((string?)((ElementReference)x.Second![0]!).Id, (string?)((ElementReference)x.Second[1]!).Id))];

    private static IEnumerable<(string? Name, T? Value)> Read<T>(JsonElement list, string name, string property, Func<JsonElement, T?> read) =>
        list.EnumerateArray().Select(x => (x.GetProperty(name).GetString(), x.TryGetProperty(property, out var value) && (value.ValueKind != JsonValueKind.Null) ? read(value) : default));

    private IRenderedComponent<MusselDiagramView> RenderView() =>
        Render<MusselDiagramView>(static parameters => parameters.Add(static p => p.Diagram, new Diagram(Schema)));
}
