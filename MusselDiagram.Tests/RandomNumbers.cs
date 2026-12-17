namespace MusselDiagram;

internal sealed class RandomNumbers
{
    private uint state = 2463534242;

    public int Next(int count)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (int)(state % (uint)count);
    }

    public T Pick<T>(T[] items) => items[Next(items.Length)];
}
