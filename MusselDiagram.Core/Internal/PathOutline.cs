namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

internal readonly record struct OutlineEdge(DiagramPoint From, DiagramPoint To);

internal sealed partial class PathOutline
{
    private const int CurveSteps = 16;

    private readonly List<OutlineEdge> edges = [];

    private DiagramPoint start;

    private DiagramPoint position;

    private DiagramPoint control;

    private char former;

    private PathOutline()
    {
    }

    public static ImmutableArray<OutlineEdge> Read(string path)
    {
        var outline = new PathOutline();
        outline.Draw(path);
        outline.Close();
        return [.. outline.edges.Where(static x => IsFinite(x.From) && IsFinite(x.To)).Select(static x => new OutlineEdge(Rounded(x.From), Rounded(x.To)))];
    }

    private static bool IsFinite(DiagramPoint point) => Double.IsFinite(point.X) && Double.IsFinite(point.Y);

    private static DiagramPoint Rounded(DiagramPoint point) => new(Math.Round(point.X, 5), Math.Round(point.Y, 5));

    private static int ParameterCount(char command) => command switch
    {
        'H' or 'V' => 1,
        'M' or 'L' or 'T' => 2,
        'S' or 'Q' => 4,
        'C' => 6,
        'A' => 7,
        _ => 0
    };

    private void Draw(string path)
    {
        var index = 0;
        var command = 'Z';
        while (true)
        {
            if (CommandPattern().Match(path, index) is { Success: true } next)
            {
                command = next.Groups[1].ValueSpan[0];
                index = next.Index + next.Length;
            }
            else if (command is 'Z' or 'z')
            {
                return;
            }

            var upper = Char.ToUpperInvariant(command);
            if ((former == default) && (upper != 'M'))
            {
                return;
            }

            var values = new double[ParameterCount(upper)];
            for (var i = 0; i < values.Length; i++)
            {
                var value = ((upper == 'A') && (i is 3 or 4) ? FlagPattern() : NumberPattern()).Match(path, index);
                if (!value.Success)
                {
                    return;
                }

                values[i] = Double.Parse(value.Groups[1].ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture);
                index = value.Index + value.Length;
            }

            Draw(upper, values, command == upper ? default : position);
            command = command switch
            {
                'M' => 'L',
                'm' => 'l',
                _ => command
            };
        }
    }

    private void Draw(char command, double[] values, DiagramPoint origin)
    {
        switch (command)
        {
            case 'M':
                Close();
                start = position = At(0);
                break;
            case 'L':
                LineTo(At(0));
                break;
            case 'H':
                LineTo(position with { X = origin.X + values[0] });
                break;
            case 'V':
                LineTo(position with { Y = origin.Y + values[0] });
                break;
            case 'C':
                CurveTo(At(0), At(2), At(4));
                break;
            case 'S':
                CurveTo(former is 'C' or 'S' ? Mirrored() : position, At(0), At(2));
                break;
            case 'Q':
                CurveTo(At(0), At(2));
                break;
            case 'T':
                CurveTo(former is 'Q' or 'T' ? Mirrored() : position, At(0));
                break;
            case 'A':
                ArcTo(Math.Abs(values[0]), Math.Abs(values[1]), values[2] * Math.PI / 180, values[3] > 0, values[4] > 0, At(5));
                break;
            default:
                Close();
                break;
        }

        former = command;

        DiagramPoint At(int index) => new(origin.X + values[index], origin.Y + values[index + 1]);
    }

    private DiagramPoint Mirrored() => new((2 * position.X) - control.X, (2 * position.Y) - control.Y);

    private void Close() => LineTo(start);

    private void LineTo(DiagramPoint to)
    {
        if (to != position)
        {
            edges.Add(new OutlineEdge(position, to));
            position = to;
        }
    }

    private void CurveTo(DiagramPoint middle, DiagramPoint to)
    {
        CurveTo(Toward(position), Toward(to), to);
        control = middle;

        DiagramPoint Toward(DiagramPoint end) => new(end.X + ((middle.X - end.X) * 2 / 3), end.Y + ((middle.Y - end.Y) * 2 / 3));
    }

    private void CurveTo(DiagramPoint first, DiagramPoint second, DiagramPoint to)
    {
        var from = position;
        for (var i = 1; i <= CurveSteps; i++)
        {
            var t = i / (double)CurveSteps;
            var s = 1 - t;
            LineTo(new DiagramPoint(
                (s * s * s * from.X) + (3 * s * s * t * first.X) + (3 * s * t * t * second.X) + (t * t * t * to.X),
                (s * s * s * from.Y) + (3 * s * s * t * first.Y) + (3 * s * t * t * second.Y) + (t * t * t * to.Y)));
        }

        control = second;
    }

    private void ArcTo(double radiusX, double radiusY, double rotation, bool large, bool sweep, DiagramPoint to)
    {
        var middle = new DiagramPoint((position.X + to.X) / 2, (position.Y + to.Y) / 2);
        var (sin, cos) = Math.SinCos(rotation);
        var halfX = (position.X - to.X) / 2;
        var halfY = (position.Y - to.Y) / 2;
        var x = ((cos * halfX) + (sin * halfY)) / radiusX;
        var y = ((cos * halfY) - (sin * halfX)) / radiusY;
        var length = Math.Sqrt((x * x) + (y * y));
        var scale = Math.Max(length, 1);
        var offset = length < 1 ? Math.Sqrt(1 - (length * length)) / length * (large == sweep ? -1 : 1) : 0;
        var centerX = offset * y;
        var centerY = -offset * x;
        var from = Math.Atan2(y - centerY, x - centerX);
        var turn = Math.Atan2(-y - centerY, -x - centerX) - from;
        turn += sweep && (turn < 0) ? 2 * Math.PI : !sweep && (turn > 0) ? -2 * Math.PI : 0;
        var steps = (int)Math.Round(Math.Abs(turn) / (Math.PI / 2) * CurveSteps);
        for (var i = 1; i < steps; i++)
        {
            var (dy, dx) = Math.SinCos(from + (turn * i / steps));
            var px = radiusX * scale * (centerX + dx);
            var py = radiusY * scale * (centerY + dy);
            LineTo(new DiagramPoint(middle.X + (cos * px) - (sin * py), middle.Y + (sin * px) + (cos * py)));
        }

        LineTo(to);
    }

    [GeneratedRegex(@"\G[ \t\n\f\r,]*([MmLlHhVvCcSsQqTtAaZz])")]
    private static partial Regex CommandPattern();

    [GeneratedRegex(@"\G[ \t\n\f\r,]*([-+]?(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][-+]?[0-9]+)?)")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"\G[ \t\n\f\r,]*([01])")]
    private static partial Regex FlagPattern();
}
