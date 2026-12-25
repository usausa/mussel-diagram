namespace MusselDiagram;

using System.Reflection;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

public sealed class AsyncMethodTests : BunitContext
{
    private static readonly DiagramSchema Schema = new()
    {
        NodeTypes = [new DiagramNodeType { Name = "server", DisplayName = "Server" }],
        LinkTypes = [new DiagramLinkType { Name = "arrow" }]
    };

    private readonly BunitJSModuleInterop module;

    public AsyncMethodTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        module = JSInterop.SetupModule(MusselDiagramView.ModulePath);
    }

    [Fact]
    public void PublicMethodsReturnTask()
    {
        var names = typeof(MusselDiagramView).Assembly.GetExportedTypes()
            .Concat(typeof(Diagram).Assembly.GetExportedTypes())
            .SelectMany(static x => x.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(static x => (x.Name != nameof(IAsyncDisposable.DisposeAsync)) && x.ReturnType.Name.StartsWith(nameof(ValueTask), StringComparison.Ordinal))
            .Select(static x => $"{x.DeclaringType!.Name}.{x.Name}");

        Assert.Empty(names);
    }

    [Fact]
    public async Task AFailureOfTheAppReachesTheEventHandler()
    {
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(0, 0, 100, 50) });
        var view = Render<MusselDiagramView>(parameters => parameters
            .Add(static p => p.Diagram, diagram)
            .Add(static p => p.SelectionChanged, static _ => throw new InvalidOperationException("Broken")));
        var handler = EventCallback.Factory.Create(this, () => view.Instance.SelectAsync(["a"]));

        await Assert.ThrowsAsync<InvalidOperationException>(() => view.InvokeAsync(handler.InvokeAsync));
    }

    [Fact]
    public async Task AFailureOfTheBrowserReachesTheEventHandler()
    {
        var controller = module.SetupModule("attach", static _ => true);
        controller.SetupVoid("fit", static _ => true).SetException(new JSException("Broken"));
        var diagram = new Diagram(Schema);
        diagram.Add(new DiagramNode { Id = "a", Type = "server", Bounds = new DiagramRect(0, 0, 100, 50) });
        var view = Render<MusselDiagramView>(parameters => parameters.Add(static p => p.Diagram, diagram));
        var handler = EventCallback.Factory.Create(this, view.Instance.ZoomToFitAsync);

        await Assert.ThrowsAsync<JSException>(() => view.InvokeAsync(handler.InvokeAsync));
    }
}
