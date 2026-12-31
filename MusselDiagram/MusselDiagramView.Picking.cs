namespace MusselDiagram;

using MusselDiagram.Internal;

public sealed partial class MusselDiagramView
{
    private ElementPick? pick;

    private int pickNumber;

    public async Task<string?> PickAsync(Func<DiagramElement, bool> condition, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsDisposed)
        {
            return null;
        }

        var current = new ElementPick(++pickNumber, condition);
        pick?.Completion.TrySetResult(null);
        pick = current;
        StateHasChanged();
        var registration = cancellationToken.Register(() => current.Completion.TrySetCanceled(cancellationToken));
        await using (registration.ConfigureAwait(true))
        {
            try
            {
                return await current.Completion.Task.ConfigureAwait(true);
            }
            finally
            {
                if (ReferenceEquals(pick, current))
                {
                    pick = null;
                    StateHasChanged();
                }
            }
        }
    }

    internal void OnPicked(string? id, int number)
    {
        if ((pick is not { } current) || (current.Number != number))
        {
            return;
        }

        if (id is null)
        {
            EndPick(null);
            return;
        }

        var ids = PickableOf(current);
        for (var element = Snapshot.Find(id); element is not null; element = (element is DiagramBox { ParentId: { } parent }) ? Snapshot.Find(parent) : null)
        {
            if (ids.Contains(element.Id))
            {
                EndPick(element.Id);
                return;
            }
        }
    }

    private void EndPick(string? id)
    {
        if (pick is not { } current)
        {
            return;
        }

        pick = null;
        current.Completion.TrySetResult(id);
        if (!IsDisposed)
        {
            StateHasChanged();
        }
    }

    private HashSet<string> PickableOf(ElementPick current)
    {
        var trees = Trees;
        if ((current.Pickable is not { } pickable) || !ReferenceEquals(current.Snapshot, Snapshot) || !ReferenceEquals(current.Trees, trees))
        {
            pickable = [.. Snapshot.Elements.Values.Where(x => !trees.IsHidden(x.Id) && current.Condition(x)).Select(static x => x.Id)];
            current.Snapshot = Snapshot;
            current.Trees = trees;
            current.Pickable = pickable;
        }

        return pickable;
    }

    private sealed class ElementPick(int number, Func<DiagramElement, bool> condition)
    {
        public int Number { get; } = number;

        public Func<DiagramElement, bool> Condition { get; } = condition;

        public TaskCompletionSource<string?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public DiagramSnapshot? Snapshot { get; set; }

        public TreeIndex? Trees { get; set; }

        public HashSet<string>? Pickable { get; set; }
    }
}
