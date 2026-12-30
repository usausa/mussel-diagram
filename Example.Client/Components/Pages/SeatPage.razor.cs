namespace Example.Client.Components.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

public sealed partial class SeatPage : IDisposable
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;

    private const string Assigned = "この社員には座席が割り当てられています";

    private readonly Diagram diagram = SeatDiagrams.Create();

    private MusselDiagramView? view;

    private DiagramMenu? menu;

    private DiagramBackgroundDragMode dragMode;

    private DiagramTool tool;

    private double zoom = 1;

    private string query = string.Empty;

    private int current = -1;

    private Dictionary<string, DiagramOverlay> overlays = [];

    [CascadingParameter]
    private GridMode Grid { get; set; }

    [CascadingParameter]
    private DiagramClipboard? Clipboard { get; set; }

    private IEnumerable<Employee> Found => SeatDiagrams.Employees.Where(x => Contains(x.Name, query.Trim()));

    public void Dispose() => diagram.Changed -= OnDiagramChanged;

    protected override void OnInitialized()
    {
        overlays = SeatDiagrams.Overlays(diagram.Snapshot);
        diagram.Changed += OnDiagramChanged;
    }

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && (view is not null))
        {
            StateHasChanged();
            return view.ZoomToFitAsync();
        }

        return Task.CompletedTask;
    }

    private static bool Contains(string value, string text) =>
        (text.Length == 0) || (CultureInfo.InvariantCulture.CompareInfo.IndexOf(value, text, Loose) >= 0);

    private string? SeatOf(Employee employee) =>
        SeatDiagrams.PersonOf(diagram.Snapshot, employee.Id) is { ParentId: { } seat } ? (diagram.Find(seat) as DiagramGroup)?.Label : null;

    private void OnDiagramChanged(object? sender, DiagramChangedEventArgs e)
    {
        overlays = SeatDiagrams.Overlays(diagram.Snapshot);
        _ = InvokeAsync(StateHasChanged);
    }

    private void Search() => current = -1;

    private Task OnSearchKey(KeyboardEventArgs e)
    {
        if (e.Key != "Enter")
        {
            return Task.CompletedTask;
        }

        var seated = Found.Where(x => SeatOf(x) is not null).ToList();
        if (seated.Count == 0)
        {
            return Task.CompletedTask;
        }

        current = current < 0 ? (e.ShiftKey ? seated.Count - 1 : 0) : (current + (e.ShiftKey ? -1 : 1) + seated.Count) % seated.Count;
        return FocusAsync(seated[current]);
    }

    private async Task FocusAsync(Employee employee)
    {
        if ((view is null) || (SeatDiagrams.PersonOf(diagram.Snapshot, employee.Id) is not { } person))
        {
            return;
        }

        await view.SelectAsync([person.Id]);
        await view.CenterOnAsync(person.Id);
    }

    private void OnDropping(DiagramDroppingEventArgs e)
    {
        if ((e.Value is null) || (SeatDiagrams.PersonOf(diagram.Snapshot, e.Value) is not null))
        {
            e.Cancel = true;
            e.Reason = Assigned;
        }
    }

    private void OnPasting(DiagramPastingEventArgs e)
    {
        if (e.Elements.OfType<DiagramNode>().Any(x => (SeatDiagrams.EmployeeOf(x) is { } employee) && (SeatDiagrams.PersonOf(diagram.Snapshot, employee.Id) is not null)))
        {
            e.Cancel = true;
            e.Reason = Assigned;
        }
    }

    private void OnViewportChanged(DiagramViewport viewport) => zoom = viewport.Zoom;

    private Task OnContextMenu(DiagramContextMenuEventArgs e) => menu?.OpenAsync(e) ?? Task.CompletedTask;
}
