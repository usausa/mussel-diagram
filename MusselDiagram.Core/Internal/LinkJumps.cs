namespace MusselDiagram.Internal;

using System.Collections.Immutable;
using System.Runtime.InteropServices;

internal readonly record struct LinkJump(int Segment, double Start, double End);

internal sealed class LinkJumps(SchemaIndex index)
{
    public const double Width = 10;

    public const double Reach = Width / 2;

    public const double Tolerance = 0.01;

    private const double Parallel = 1e-9;

    private const double CellSize = 160;

    private const int ColumnStep = 65_537;

    private const int MaxCells = 256;

    private readonly Lock gate = new();

    private readonly Dictionary<string, Line> lines = new(StringComparer.Ordinal);

    private readonly Dictionary<int, Cell> cells = [];

    private readonly Cell large = new();

    private readonly List<Piece> near = [];

    private readonly List<double> places = [];

    private readonly List<LinkJump> found = [];

    private Line[] row = [];

    private DiagramSnapshot? followed;

    private TreeIndex? trees;

    private long round;

    public string? PathOf(DiagramSnapshot snapshot, string id)
    {
        lock (gate)
        {
            if (!ReferenceEquals(snapshot, followed))
            {
                Follow(snapshot);
                followed = snapshot;
            }

            var line = lines[id];
            if (line.IsStale)
            {
                Draw(line);
            }

            return line.Path;
        }
    }

    public static string ToPath(ImmutableArray<DiagramPoint> route, double sourceCut, double targetCut, double radius, DiagramLineJump form, ImmutableArray<LinkJump> jumps)
    {
        var plain = LinkRouting.ToPath(route, DiagramLineForm.Orthogonal, sourceCut, targetCut, radius).AsSpan();
        var writer = new PathWriter(stackalloc char[PathWriter.StartLength]);
        var (segment, end, written) = (-1, 0, 0);
        foreach (var jump in jumps)
        {
            for (; segment < jump.Segment; segment++)
            {
                end += plain[(end + 1)..].IndexOf('L') + 1;
            }

            writer.Append(plain[written..end]);
            written = end;
            Append(ref writer, route[segment], route[segment + 1], form, jump);
        }

        writer.Append(plain[written..]);
        return writer.Finish();
    }

    private static void Append(ref PathWriter writer, DiagramPoint start, DiagramPoint end, DiagramLineJump form, LinkJump jump)
    {
        var length = LinkRouting.Distance(start, end);
        var (x, y) = ((end.X - start.X) / length, (end.Y - start.Y) / length);
        var up = x > 0 ? Reach : -Reach;
        var arc = x > 0 ? "A5,5 0 0 1" : "A5,5 0 0 0";
        writer.Append('L', PointAt(jump.Start, 0));
        if (form == DiagramLineJump.Gap)
        {
            writer.Append('M', PointAt(jump.End, 0));
            return;
        }

        if ((jump.End - jump.Start) > (Width + Tolerance))
        {
            writer.Append(arc);
            writer.Append(' ', PointAt(jump.Start + Reach, up));
            writer.Append('L', PointAt(jump.End - Reach, up));
        }

        writer.Append(arc);
        writer.Append(' ', PointAt(jump.End, 0));

        DiagramPoint PointAt(double along, double beside) => new(start.X + (x * along) + (y * beside), start.Y + (y * along) - (x * beside));
    }

    private void Follow(DiagramSnapshot snapshot)
    {
        var links = snapshot.Links;
        var current = snapshot.TreesOf(index);
        var folds = !ReferenceEquals(current, trees) && ((current.Hidden.Count > 0) || (trees is { Hidden.Count: > 0 }));
        trees = current;
        var changes = new List<(Line Line, ImmutableArray<Piece> Pieces)>();
        Arrange(links, changes);
        for (var i = 0; i < links.Length; i++)
        {
            var line = row[i];
            if (!ReferenceEquals(line.Link, links[i]) || folds)
            {
                Change(line, links[i], current.IsInClosedBranch(links[i].Id), current.FoldOf(links[i].Id), changes);
            }
        }

        if ((changes.Count * 2) > row.Length)
        {
            Rebuild(changes);
            return;
        }

        foreach (var (line, pieces) in changes)
        {
            foreach (var piece in line.Pieces)
            {
                Mark(piece);
                Detach(piece);
            }

            line.Pieces = pieces;
            foreach (var piece in pieces)
            {
                Insert(piece);
                Mark(piece);
            }
        }
    }

    private void Arrange(ImmutableArray<DiagramLink> links, List<(Line Line, ImmutableArray<Piece> Pieces)> changes)
    {
        if (IsArranged(links))
        {
            return;
        }

        round++;
        var next = new Line[links.Length];
        var last = -1;
        var isReordered = false;
        for (var i = 0; i < next.Length; i++)
        {
            if (lines.TryGetValue(links[i].Id, out var line))
            {
                isReordered |= line.Order < last;
                last = Math.Max(last, line.Order);
            }
            else
            {
                line = new Line();
                lines.Add(links[i].Id, line);
            }

            line.Order = i;
            line.Round = round;
            next[i] = line;
        }

        foreach (var line in row)
        {
            if (line.Round != round)
            {
                lines.Remove(line.Link!.Id);
                changes.Add((line, []));
            }
        }

        row = next;
        if (isReordered)
        {
            foreach (var line in row)
            {
                line.IsStale |= line.HasTie;
            }
        }
    }

    private bool IsArranged(ImmutableArray<DiagramLink> links)
    {
        if (row.Length != links.Length)
        {
            return false;
        }

        for (var i = 0; i < row.Length; i++)
        {
            if (!ReferenceEquals(row[i].Link, links[i]) && !String.Equals(row[i].Link!.Id, links[i].Id, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private void Change(Line line, DiagramLink link, bool isHidden, string? fold, List<(Line Line, ImmutableArray<Piece> Pieces)> changes)
    {
        line.Link = link;
        var type = index.FindLinkType(link.Type);
        var jump = LinkRouting.JumpOf(type, link.Look);
        if (jump != line.Jump)
        {
            line.Jump = jump;
            line.IsChanged = true;
            line.IsStale = true;
        }

        var isDrawn = !isHidden && (link.Route.Length >= 2) && (LinkRouting.FormOf(type, link.Look) != DiagramLineForm.Curved);
        var (sourceCut, targetCut) = LinkRouting.Cuts(type, link.Look);
        var shape = isDrawn ? new LineShape(link.Route, sourceCut, targetCut, LinkRouting.RadiusOf(type, link.Look), fold) : LineShape.None;
        if (shape == line.Shape)
        {
            return;
        }

        line.Shape = shape;
        line.IsChanged = true;
        line.IsStale = true;
        changes.Add((line, PiecesOf(line)));
    }

    private void Rebuild(List<(Line Line, ImmutableArray<Piece> Pieces)> changes)
    {
        foreach (var (line, pieces) in changes)
        {
            line.Pieces = pieces;
        }

        cells.Clear();
        large.Clear();
        foreach (var line in row)
        {
            line.IsStale = true;
            foreach (var piece in line.Pieces)
            {
                Insert(piece);
            }
        }
    }

    private void Insert(Piece piece)
    {
        piece.Cells = CellsOf(piece);
        foreach (var cell in piece.Cells)
        {
            cell.Add(piece);
        }
    }

    private ImmutableArray<Cell> CellsOf(Piece piece)
    {
        var (left, right) = piece.Ends;
        var (firstColumn, lastColumn) = (CellOf(left.X), CellOf(right.X));
        var (firstRow, lastRow) = (CellOf(Math.Min(left.Y, right.Y)), CellOf(Math.Max(left.Y, right.Y)));
        if (((long)lastColumn - firstColumn + lastRow - firstRow) >= MaxCells)
        {
            return [large];
        }

        var result = ImmutableArray.CreateBuilder<Cell>(lastColumn - firstColumn + lastRow - firstRow + 1);
        for (var column = firstColumn; column <= lastColumn; column++)
        {
            var (top, bottom) = (firstRow, lastRow);
            if ((firstColumn != lastColumn) && (firstRow != lastRow))
            {
                var (start, end) = (HeightAt(column * CellSize), HeightAt((column + 1) * CellSize));
                top = Math.Max(top, CellOf(Math.Min(start, end) - Tolerance));
                bottom = Math.Min(bottom, CellOf(Math.Max(start, end) + Tolerance));
            }

            for (var line = top; line <= bottom; line++)
            {
                result.Add(CellAt(column, line));
            }
        }

        return result.DrainToImmutable();

        double HeightAt(double at) => left.Y + ((right.Y - left.Y) * ((Math.Clamp(at, left.X, right.X) - left.X) / (right.X - left.X)));
    }

    private static int CellOf(double value) => (int)Math.Floor(Math.Clamp(value / CellSize, -1e9, 1e9));

    private Cell CellAt(int column, int line)
    {
        var key = (column * ColumnStep) + line;
        if (!cells.TryGetValue(key, out var cell))
        {
            cell = new Cell();
            cells.Add(key, cell);
        }

        return cell;
    }

    private static void Detach(Piece piece)
    {
        foreach (var cell in piece.Cells)
        {
            cell.Remove(piece);
        }
    }

    private void Mark(Piece piece)
    {
        if (piece.IsLevel)
        {
            return;
        }

        Collect(piece, true);
        foreach (var other in near)
        {
            if ((other.Line.Jump != DiagramLineJump.None) && !other.Line.IsStale && !Double.IsNaN(other.PlaceOver(piece, out _)))
            {
                other.Line.IsStale = true;
            }
        }
    }

    private void Collect(Piece piece, bool over)
    {
        near.Clear();
        if (ReferenceEquals(piece.Cells[0], large))
        {
            foreach (var line in row)
            {
                Take(line.Pieces.AsSpan());
            }

            return;
        }

        Take(CollectionsMarshal.AsSpan(over ? large.Over : large.Under));
        foreach (var cell in piece.Cells)
        {
            Take(CollectionsMarshal.AsSpan(over ? cell.Over : cell.Under));
        }

        void Take(ReadOnlySpan<Piece> pieces)
        {
            foreach (var other in pieces)
            {
                if (other.Meets(piece) && !ReferenceEquals(other.Line, piece.Line) && String.Equals(other.Fold, piece.Fold, StringComparison.Ordinal))
                {
                    near.Add(other);
                }
            }
        }
    }

    private void Draw(Line line)
    {
        line.IsStale = false;
        line.HasTie = false;
        found.Clear();
        if (line.Jump != DiagramLineJump.None)
        {
            foreach (var piece in line.Pieces)
            {
                FindJumps(piece);
            }
        }

        if (!line.IsChanged && CollectionsMarshal.AsSpan(found).SequenceEqual(line.Jumps.AsSpan()))
        {
            return;
        }

        var (route, sourceCut, targetCut, radius, _) = line.Shape;
        line.IsChanged = false;
        line.Jumps = [.. found];
        line.Path = found.Count == 0 ? null : ToPath(route, sourceCut, targetCut, radius, line.Jump, line.Jumps);
    }

    private void FindJumps(Piece piece)
    {
        if (piece.IsUpright)
        {
            return;
        }

        Collect(piece, false);
        places.Clear();
        foreach (var other in near)
        {
            var place = piece.PlaceOver(other, out var isTie);
            piece.Line.HasTie |= isTie;
            if (!Double.IsNaN(place) && (!isTie || (piece.Line.Order > other.Line.Order)))
            {
                places.Add(place);
            }
        }

        places.Sort();
        for (var i = 0; i < places.Count;)
        {
            var start = places[i];
            var end = start;
            for (i++; (i < places.Count) && (places[i] - end < Width - Tolerance); i++)
            {
                end = places[i];
            }

            found.Add(new LinkJump(piece.Segment, start - Reach, end + Reach));
        }
    }

    private static ImmutableArray<Piece> PiecesOf(Line line)
    {
        var (route, sourceCut, targetCut, radius, fold) = line.Shape;
        if (route.Length < 2)
        {
            return [];
        }

        DiagramPoint[] drawn = [.. route];
        drawn[0] = LinkRouting.Cut(route[0], route[1], sourceCut);
        drawn[^1] = LinkRouting.Cut(route[^1], route[^2], targetCut);
        var pieces = ImmutableArray.CreateBuilder<Piece>(route.Length - 1);
        var start = sourceCut;
        for (var i = 0; i < route.Length - 1; i++)
        {
            var end = i == route.Length - 2 ? targetCut : LinkRouting.Bend(drawn[i], drawn[i + 1], drawn[i + 2], radius);
            var length = LinkRouting.Distance(route[i], route[i + 1]);
            if (length - start - end >= Width - Tolerance)
            {
                pieces.Add(new Piece(line, i, route[i], route[i + 1], length, start + Reach - Tolerance, length - end - Reach + Tolerance) { Fold = fold });
            }

            start = end;
        }

        return pieces.ToImmutable();
    }

    private readonly record struct LineShape(ImmutableArray<DiagramPoint> Route, double SourceCut, double TargetCut, double Radius, string? Fold)
    {
        public static LineShape None { get; } = new([], 0, 0, 0, null);

        public bool Equals(LineShape other) =>
            SourceCut.Equals(other.SourceCut) && TargetCut.Equals(other.TargetCut) && Radius.Equals(other.Radius) && String.Equals(Fold, other.Fold, StringComparison.Ordinal) && ((Route == other.Route) || Route.AsSpan().SequenceEqual(other.Route.AsSpan()));

        public override int GetHashCode() => HashCode.Combine(Route.Length, SourceCut, TargetCut, Radius);
    }

    private sealed class Line
    {
        public DiagramLink? Link { get; set; }

        public int Order { get; set; }

        public long Round { get; set; }

        public LineShape Shape { get; set; } = LineShape.None;

        public DiagramLineJump Jump { get; set; }

        public ImmutableArray<Piece> Pieces { get; set; } = [];

        public ImmutableArray<LinkJump> Jumps { get; set; } = [];

        public string? Path { get; set; }

        public bool IsStale { get; set; }

        public bool IsChanged { get; set; }

        public bool HasTie { get; set; }
    }

    private sealed class Cell
    {
        public List<Piece> Over { get; } = [];

        public List<Piece> Under { get; } = [];

        public void Add(Piece piece)
        {
            if (!piece.IsUpright)
            {
                Over.Add(piece);
            }

            if (!piece.IsLevel)
            {
                Under.Add(piece);
            }
        }

        public void Remove(Piece piece)
        {
            if (!piece.IsUpright)
            {
                Over.Remove(piece);
            }

            if (!piece.IsLevel)
            {
                Under.Remove(piece);
            }
        }

        public void Clear()
        {
            Over.Clear();
            Under.Clear();
        }
    }

    private sealed class Piece
    {
        private readonly DiagramPoint from;

        private readonly DiagramPoint to;

        private readonly double x;

        private readonly double y;

        private readonly double first;

        private readonly double last;

        private readonly double left;

        private readonly double top;

        private readonly double right;

        private readonly double bottom;

        public Piece(Line line, int segment, DiagramPoint from, DiagramPoint to, double length, double first, double last)
        {
            Line = line;
            Segment = segment;
            this.from = from;
            this.to = to;
            this.first = first;
            this.last = last;
            x = (to.X - from.X) / length;
            y = (to.Y - from.Y) / length;
            (left, right) = from.X <= to.X ? (from.X, to.X) : (to.X, from.X);
            (top, bottom) = from.Y <= to.Y ? (from.Y, to.Y) : (to.Y, from.Y);
        }

        public Line Line { get; }

        public int Segment { get; }

        public string? Fold { get; init; }

        public bool IsLevel => y == 0;

        public bool IsUpright => x == 0;

        public (DiagramPoint Left, DiagramPoint Right) Ends => from.X <= to.X ? (from, to) : (to, from);

        public ImmutableArray<Cell> Cells { get; set; } = [];

        public bool Meets(Piece other) => (left <= other.right) && (other.left <= right) && (top <= other.bottom) && (other.top <= bottom);

        public double PlaceOver(Piece other, out bool isTie)
        {
            isTie = false;
            var turn = (x * other.y) - (y * other.x);
            if (Math.Abs(turn) <= Parallel)
            {
                return Double.NaN;
            }

            var (dx, dy) = (other.from.X - from.X, other.from.Y - from.Y);
            var place = ((dx * other.y) - (dy * other.x)) / turn;
            var under = ((dx * y) - (dy * x)) / turn;
            if ((place < first) || (place > last) || (under < other.first) || (under > other.last))
            {
                return Double.NaN;
            }

            var slope = Math.Abs(y * other.x) - Math.Abs(other.y * x);
            isTie = Math.Abs(slope) <= Parallel;
            return isTie || (slope < 0) ? place : Double.NaN;
        }
    }
}
