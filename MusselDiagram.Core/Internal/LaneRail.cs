namespace MusselDiagram.Internal;

internal readonly record struct LaneRail(double Low, double High, List<(int Index, double Place)> Places)
{
    public double Narrow(double spacing, int steps)
    {
        var narrow = Math.Min(spacing, (High - Low) / steps);
        foreach (var (index, place) in Places)
        {
            if ((place > Low) && (place < High))
            {
                narrow = Math.Min(narrow, Math.Min(index > 0 ? (High - place) / index : narrow, index < steps ? (place - Low) / (steps - index) : narrow));
            }
        }

        return narrow;
    }

    public double Settle(int index, double wanted, double spacing)
    {
        if (Places.Count == 0)
        {
            return wanted;
        }

        var least = Double.NegativeInfinity;
        var most = Double.PositiveInfinity;
        foreach (var (other, place) in Places)
        {
            if (other > index)
            {
                least = Math.Max(least, place + (spacing * (other - index)));
            }
            else if (other < index)
            {
                most = Math.Min(most, place - (spacing * (index - other)));
            }
        }

        return Math.Clamp(least > most ? (least + most) / 2 : Math.Clamp(wanted, least, most), Low, High);
    }
}
