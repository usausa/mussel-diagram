namespace MusselDiagram.Internal;

using System.Buffers;
using System.Globalization;

internal ref struct PathWriter
{
    public const int StartLength = 256;

    public const int NumberLength = 24;

    private const int PointLength = (NumberLength * 2) + 2;

    private Span<char> buffer;

    private char[]? rented;

    private int length;

    public PathWriter(Span<char> buffer)
    {
        this.buffer = buffer;
    }

    public static int Write(Span<char> buffer, double value)
    {
        if (!(Math.Abs(value) < 99_999))
        {
            return WriteLarge(buffer, value);
        }

        var rest = (int)Math.Floor((value * 100) + 0.5);
        var length = 0;
        if (rest < 0)
        {
            buffer[length++] = '-';
            rest = -rest;
        }

        if (rest >= 1_000)
        {
            if (rest >= 10_000)
            {
                if (rest >= 100_000)
                {
                    if (rest >= 1_000_000)
                    {
                        buffer[length++] = (char)('0' + (rest / 1_000_000));
                        rest %= 1_000_000;
                    }

                    buffer[length++] = (char)('0' + (rest / 100_000));
                    rest %= 100_000;
                }

                buffer[length++] = (char)('0' + (rest / 10_000));
                rest %= 10_000;
            }

            buffer[length++] = (char)('0' + (rest / 1_000));
            rest %= 1_000;
        }

        buffer[length++] = (char)('0' + (rest / 100));
        return WriteFraction(buffer, length, rest % 100);
    }

    private static int WriteLarge(Span<char> buffer, double value)
    {
        int written;
        if (!(Math.Abs(value) < 1e15))
        {
            (Math.Floor((value * 100) + 0.5) / 100).TryFormat(buffer, out written, default, CultureInfo.InvariantCulture);
            return written;
        }

        var scaled = (long)Math.Floor((value * 100) + 0.5);
        (scaled / 100).TryFormat(buffer, out written, default, CultureInfo.InvariantCulture);
        return WriteFraction(buffer, written, (int)Math.Abs(scaled % 100));
    }

    private static int WriteFraction(Span<char> buffer, int length, int hundredths)
    {
        if (hundredths != 0)
        {
            buffer[length++] = '.';
            buffer[length++] = (char)('0' + (hundredths / 10));
            if ((hundredths % 10) != 0)
            {
                buffer[length++] = (char)('0' + (hundredths % 10));
            }
        }

        return length;
    }

    public void Append(char command, DiagramPoint point)
    {
        Reserve(PointLength);
        buffer[length++] = command;
        length += Write(buffer[length..], point.X);
        buffer[length++] = ',';
        length += Write(buffer[length..], point.Y);
    }

    public void Append(ReadOnlySpan<char> text)
    {
        Reserve(text.Length);
        text.CopyTo(buffer[length..]);
        length += text.Length;
    }

    public readonly string Finish()
    {
        var text = new string(buffer[..length]);
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }

        return text;
    }

    private void Reserve(int count)
    {
        if (buffer.Length - length >= count)
        {
            return;
        }

        var next = ArrayPool<char>.Shared.Rent(Math.Max(buffer.Length * 2, length + count));
        buffer[..length].CopyTo(next);
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }

        buffer = next;
        rented = next;
    }
}
