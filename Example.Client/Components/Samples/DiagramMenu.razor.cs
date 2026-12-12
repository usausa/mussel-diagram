namespace Example.Client.Components.Samples;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

using MudBlazor;

public sealed partial class DiagramMenu
{
    private MudMenu? menu;

    private Request? request;

    private bool open;

    private bool ran;

    [Parameter]
    public MusselDiagramView? View { get; set; }

    [Parameter]
    public RenderFragment<IReadOnlyList<string>>? ChildContent { get; set; }

    [Parameter]
    public IReadOnlyList<string> Leading { get; set; } = [];

    [Inject]
    private IJSRuntime Runtime { get; set; } = default!;

    public async Task OpenAsync(DiagramContextMenuEventArgs e)
    {
        if (menu is null)
        {
            return;
        }

        request = new Request(e.SelectedIds, e.Position);
        ran = false;
        var x = e.Anchor.Left + (e.Anchor.Width / 2);
        var y = e.Anchor.Top + (e.Anchor.Height / 2);
        await menu.OpenMenuAsync(new MouseEventArgs { ClientX = x, ClientY = y, PageX = x, PageY = y });
        try
        {
            await using var module = await Runtime.InvokeAsync<IJSObjectReference>("import", "./js/menu.js");
            await module.InvokeVoidAsync("focusMenu", ".mud-popover-open .diagram-menu [role=menuitem]");
        }
        catch (JSDisconnectedException)
        {
        }
    }

    private async Task OnOpenChangedAsync(bool value)
    {
        open = value;
        if (!value && !ran && (View is not null))
        {
            await View.FocusAsync();
        }
    }

    private sealed record Request(IReadOnlyList<string> SelectedIds, DiagramPoint Position);
}
