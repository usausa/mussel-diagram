namespace MusselDiagram.Internal;

internal sealed class SizeCorrections
{
    private readonly Dictionary<string, List<(string? Slot, DiagramSize From, DiagramSize To)>> made = new(StringComparer.Ordinal);

    public bool Add(MeasuredSize measured, DiagramSnapshot snapshot)
    {
        if (snapshot.Find(measured.Id) is not DiagramBox box)
        {
            return false;
        }

        var saved = measured.Slot is { } slot ? box.LabelSizes.GetValueOrDefault(slot) : new DiagramSize(box.Bounds.Width, box.Bounds.Height);
        var correction = (measured.Slot, saved, measured.Size);
        if (!made.TryGetValue(measured.Id, out var list))
        {
            made[measured.Id] = [correction];
            return true;
        }

        if (list.Contains(correction))
        {
            return false;
        }

        list.RemoveAll(x => String.Equals(x.Slot, measured.Slot, StringComparison.Ordinal) && (x.To != measured.Size));
        list.Add(correction);
        return true;
    }

    public void Follow(DiagramChangedEventArgs change)
    {
        if (change.IsFit)
        {
            return;
        }

        if (change.IsReset)
        {
            made.Clear();
            return;
        }

        foreach (var id in change.Updated.Concat(change.Added).Concat(change.Deleted))
        {
            made.Remove(id);
        }
    }

    public void Clear() => made.Clear();
}
