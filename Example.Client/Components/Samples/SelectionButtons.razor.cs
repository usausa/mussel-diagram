namespace Example.Client.Components.Samples;

using Microsoft.AspNetCore.Components;

public sealed partial class SelectionButtons
{
    [Parameter]
    public RenderFragment<DiagramSelectionContext>? ChildContent { get; set; }

    [CascadingParameter]
    private MusselDiagramView? View { get; set; }

    private bool Enabled(string name) => (View is not null) && View.Commands.TryGet(name, out var command) && command.IsEnabled;

    private async Task RunAsync(string name)
    {
        if (View is not { } view)
        {
            return;
        }

        await view.FocusAsync();
        await view.Commands.ExecuteAsync(name);
    }
}
