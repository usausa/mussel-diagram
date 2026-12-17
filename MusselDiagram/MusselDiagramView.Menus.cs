namespace MusselDiagram;

using Microsoft.AspNetCore.Components;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private readonly List<DiagramSelectionTemplate> selectionTemplates = [];

    private DiagramSelectionBar? selectionBar;

    [Parameter]
    public EventCallback<DiagramContextMenuEventArgs> ContextMenuRequested { get; set; }

    private DiagramSelectionTemplate? SelectionTemplate => selectionTemplates.Count > 0 ? selectionTemplates[^1] : null;

    private RenderFragment SelectionBar => builder =>
    {
        if (SelectionTemplate is not { } template)
        {
            return;
        }

        builder.OpenComponent<DiagramSelectionBar>(0);
        builder.AddComponentParameter(1, nameof(DiagramSelectionBar.View), this);
        builder.AddComponentParameter(2, nameof(DiagramSelectionBar.Template), template);
        builder.AddComponentReferenceCapture(3, bar => selectionBar = (DiagramSelectionBar)bar);
        builder.CloseComponent();
    };

    internal void SetSelectionTemplate(DiagramSelectionTemplate template)
    {
        if (selectionTemplates.Contains(template))
        {
            if (ReferenceEquals(SelectionTemplate, template))
            {
                selectionBar?.Refresh();
            }

            return;
        }

        selectionTemplates.Add(template);
        if (!IsDisposed)
        {
            StateHasChanged();
        }
    }

    internal void RemoveSelectionTemplate(DiagramSelectionTemplate template)
    {
        var current = ReferenceEquals(SelectionTemplate, template);
        if (!selectionTemplates.Remove(template))
        {
            return;
        }

        if (selectionTemplates.Count == 0)
        {
            selectionBar = null;
        }

        if (current && !IsDisposed)
        {
            StateHasChanged();
        }
    }

    internal async Task OnContextMenuAsync(string? id, IEnumerable<string>? selection, DiagramPoint position, DiagramAnchor anchor, DiagramInput input)
    {
        if (selection is not null)
        {
            scriptSelection = [.. selection];
        }

        if (scriptSelection is not null)
        {
            await SetSelectionAsync([.. scriptSelection.Where(IsSelectable)]).ConfigureAwait(true);
        }

        Commands.Refresh();
        var elementId = (id is not null) && IsSelectable(id) ? id : null;
        await ContextMenuRequested.InvokeAsync(new DiagramContextMenuEventArgs(elementId, SelectedIds, position, anchor, input, Snapshot.Version)).ConfigureAwait(true);
    }

    internal DiagramSelectionContext CreateSelectionContext()
    {
        var snapshot = Snapshot;
        var elements = new List<DiagramElement>(SelectedIds.Count);
        var left = Double.PositiveInfinity;
        var top = Double.PositiveInfinity;
        var right = Double.NegativeInfinity;
        var bottom = Double.NegativeInfinity;
        foreach (var id in SelectedIds)
        {
            switch (snapshot.Find(id))
            {
                case DiagramBox box:
                    elements.Add(box);
                    Include(Diagram.Index.ShownBounds(box));
                    break;
                case DiagramLink link:
                    elements.Add(link);
                    if (!link.Route.IsDefaultOrEmpty)
                    {
                        Include(RouteBounds(link));
                    }

                    break;
            }
        }

        return new DiagramSelectionContext(SelectedIds, elements, left <= right ? new DiagramRect(left, top, right - left, bottom - top) : default);

        void Include(DiagramRect rect)
        {
            left = Math.Min(left, rect.X);
            top = Math.Min(top, rect.Y);
            right = Math.Max(right, rect.Right);
            bottom = Math.Max(bottom, rect.Bottom);
        }
    }
}
