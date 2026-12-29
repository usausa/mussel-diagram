namespace MusselDiagram;

internal sealed class RandomNumbers(int seed)
{
    private uint state = 2463534242 + (uint)seed;

    public int Next(int count)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (int)(state % (uint)count);
    }

    public T[] Shuffle<T>(IEnumerable<T> items) => [.. items.OrderBy(_ => Next(Int32.MaxValue))];
}
