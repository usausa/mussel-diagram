namespace MusselDiagram.Internal;

internal static class Attachments
{
    public static DiagramPoint PointOf(DiagramRect frame, DiagramAttachment attachment) => attachment.Side switch
    {
        DiagramSide.Top => new DiagramPoint(frame.X + (frame.Width * attachment.Ratio), frame.Y),
        DiagramSide.Right => new DiagramPoint(frame.Right, frame.Y + (frame.Height * attachment.Ratio)),
        DiagramSide.Bottom => new DiagramPoint(frame.X + (frame.Width * attachment.Ratio), frame.Bottom),
        _ => new DiagramPoint(frame.X, frame.Y + (frame.Height * attachment.Ratio))
    };

    public static DiagramRect BoundsOf(DiagramRect frame, DiagramAttachment attachment, DiagramRect bounds)
    {
        var point = PointOf(frame, attachment);
        return new DiagramRect(point.X - (bounds.Width / 2), point.Y - (bounds.Height / 2), bounds.Width, bounds.Height);
    }

    public static DiagramAttachment Nearest(DiagramRect frame, DiagramPoint point)
    {
        var ratioX = frame.Width > 0 ? Math.Clamp((point.X - frame.X) / frame.Width, 0, 1) : 0.5;
        var ratioY = frame.Height > 0 ? Math.Clamp((point.Y - frame.Y) / frame.Height, 0, 1) : 0.5;
        var x = frame.X + (frame.Width * ratioX);
        var y = frame.Y + (frame.Height * ratioY);
        var best = new DiagramAttachment(DiagramSide.Top, ratioX);
        var distance = Square(point, x, frame.Y);
        Try(DiagramSide.Right, ratioY, Square(point, frame.Right, y));
        Try(DiagramSide.Bottom, ratioX, Square(point, x, frame.Bottom));
        Try(DiagramSide.Left, ratioY, Square(point, frame.X, y));
        return best;

        void Try(DiagramSide side, double ratio, double square)
        {
            if (square < distance)
            {
                best = new DiagramAttachment(side, ratio);
                distance = square;
            }
        }
    }

    public static bool IsValid(DiagramAttachment attachment) =>
        Enum.IsDefined(attachment.Side) && Double.IsFinite(attachment.Ratio) && (attachment.Ratio >= 0) && (attachment.Ratio <= 1);

    private static double Square(DiagramPoint point, double x, double y) => ((point.X - x) * (point.X - x)) + ((point.Y - y) * (point.Y - y));
}
