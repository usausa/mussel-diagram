namespace MusselDiagram.Internal;

internal sealed record RestoredStep(DiagramSnapshot After, ChangeSet Changes);

internal sealed class DiagramHistory(ContentSizes contents)
{
    private readonly List<HistoryStep> undo = [];

    private readonly List<HistoryStep> redo = [];

    private int skips;

    private int answers;

    private bool recorded;

    public int Limit { get; set => field = Trim(value); } = 100;

    public bool CanUndo => undo.Count > 0;

    public bool CanRedo => redo.Count > 0;

    public void Clear()
    {
        undo.Clear();
        redo.Clear();
        recorded = false;
    }

    public void Rename(ElementRenames renames)
    {
        RenameSteps(undo);
        RenameSteps(redo);

        void RenameSteps(List<HistoryStep> steps)
        {
            for (var i = 0; i < steps.Count; i++)
            {
                steps[i] = steps[i].Rename(renames);
            }
        }
    }

    public void Add(DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes, DiagramHistoryMode mode, SchemaIndex index)
    {
        switch (mode)
        {
            case DiagramHistoryMode.Skip:
                Skip(after);
                break;
            case DiagramHistoryMode.Merge when (undo.Count > 0) && (redo.Count == 0):
                Merge(before, after, changes, index);
                break;
            default:
                if (Push(undo, before, after, changes))
                {
                    redo.Clear();
                    Trim(Limit);
                    recorded = true;
                }

                break;
        }
    }

    public HashSet<string> Reshaped() => recorded && (undo.Count > 0) ? undo[^1].Reshaped() : [];

    public void AddFit(DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes, DiagramHistoryMode mode, SchemaIndex index)
    {
        if (mode == DiagramHistoryMode.Merge)
        {
            Merge(before, after, changes, index);
            return;
        }

        var last = recorded && (undo.Count > 0) ? undo[^1] : null;
        Skip(after);
        recorded = (last is not null) && (undo.Count > 0) && ReferenceEquals(undo[^1], last);
    }

    public void AddAnswers() => answers++;

    public RestoredStep? Undo(DiagramSnapshot current, SchemaIndex index) => Restore(undo, redo, current, index);

    public RestoredStep? Redo(DiagramSnapshot current, SchemaIndex index)
    {
        var restored = Restore(redo, undo, current, index);
        Trim(Limit);
        return restored;
    }

    private void Skip(DiagramSnapshot current)
    {
        skips++;
        recorded = false;
        DropWithoutEffect(undo, current);
        DropWithoutEffect(redo, current);
    }

    private void Merge(DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes, SchemaIndex index)
    {
        var last = undo[^1];
        undo.RemoveAt(undo.Count - 1);
        var editor = Apply(last, before, index);
        editor.Changes.Merge(changes);
        recorded = Push(undo, editor.Build(before.Version), after, editor.Changes);
    }

    private RestoredStep? Restore(List<HistoryStep> from, List<HistoryStep> to, DiagramSnapshot current, SchemaIndex index)
    {
        recorded = false;
        while (from.Count > 0)
        {
            var step = from[^1];
            from.RemoveAt(from.Count - 1);
            var editor = Apply(step, current, index);
            var after = editor.Build(current.Version + 1);
            var changes = ChangeSet.Between(current, after, editor.Changes);
            if (Push(to, current, after, changes))
            {
                DropWithoutEffect(from, after);
                return new RestoredStep(after, changes);
            }
        }

        return null;
    }

    private SnapshotEditor Apply(HistoryStep step, DiagramSnapshot current, SchemaIndex index)
    {
        var editor = new SnapshotEditor(current, index) { Contents = contents, SkipKindCheck = true, KeepMissingPorts = true, SkipAppRouter = true, DeferRoutes = true };
        if (step.Skips == skips)
        {
            editor.Restore(step, step.Answers != answers);
        }
        else
        {
            editor.Merge(step);
        }

        return editor;
    }

    private bool Push(List<HistoryStep> steps, DiagramSnapshot before, DiagramSnapshot after, ChangeSet changes)
    {
        if (HistoryStep.Create(after, before, changes, skips, answers) is not { } step)
        {
            return false;
        }

        steps.Add(step);
        return true;
    }

    private void DropWithoutEffect(List<HistoryStep> steps, DiagramSnapshot current)
    {
        while ((steps.Count > 0) && (steps[^1].Skips != skips) && !steps[^1].HasEffect(current))
        {
            steps.RemoveAt(steps.Count - 1);
        }
    }

    private int Trim(int limit)
    {
        var count = Math.Max(limit, 0);
        if (undo.Count > count)
        {
            undo.RemoveRange(0, undo.Count - count);
        }

        return count;
    }
}
