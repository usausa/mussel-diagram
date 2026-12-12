namespace MusselDiagram.Internal;

using System.Globalization;

internal readonly record struct CollapseButton(DiagramSide Side, int Count, bool Collapsed)
{
    public const double Radius = 8;

    public static CollapseButton? Of(DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees, DiagramBox box)
    {
        if (!trees.HasChildren(box.Id) || (SideOf(snapshot, index, trees, box) is not { } side))
        {
            return null;
        }

        return new CollapseButton(side, box.Collapsed ? trees.HiddenCount(box.Id) : 0, box.Collapsed);
    }

    public string CountText => Count > 99 ? "99+" : Count.ToString(CultureInfo.InvariantCulture);

    public DiagramPoint CenterIn(double width, double height) => Side switch
    {
        DiagramSide.Left => new DiagramPoint(-Radius, height / 2),
        DiagramSide.Right => new DiagramPoint(width + Radius, height / 2),
        DiagramSide.Top => new DiagramPoint(width / 2, -Radius),
        _ => new DiagramPoint(width / 2, height + Radius)
    };

    private static DiagramSide? SideOf(DiagramSnapshot snapshot, SchemaIndex index, TreeIndex trees, DiagramBox box)
    {
        switch (TreeEdits.ArrangementOf(snapshot, index, trees, box.Id))
        {
            case DiagramTreeLayout tree:
                return tree.Direction switch
                {
                    DiagramLayoutDirection.Right => DiagramSide.Right,
                    DiagramLayoutDirection.Left => DiagramSide.Left,
                    DiagramLayoutDirection.Up => DiagramSide.Top,
                    _ => DiagramSide.Bottom
                };
            case DiagramMindMapLayout when snapshot.Find(trees.RootOf(box.Id)) is DiagramBox root:
                var middle = root.Bounds.Center.X;
                if (!ReferenceEquals(root, box))
                {
                    return box.Bounds.Center.X < middle ? DiagramSide.Left : DiagramSide.Right;
                }

                var left = false;
                var right = false;
                foreach (var child in trees.ChildrenOf(box.Id))
                {
                    if (snapshot.Find(child) is DiagramBox branch)
                    {
                        left |= branch.Bounds.Center.X < middle;
                        right |= branch.Bounds.Center.X >= middle;
                    }
                }

                if (left && right)
                {
                    return box.Collapsed ? DiagramSide.Right : null;
                }

                return left ? DiagramSide.Left : DiagramSide.Right;
            default:
                var x = 0d;
                var y = 0d;
                var count = 0;
                foreach (var child in trees.ChildrenOf(box.Id))
                {
                    if (snapshot.Find(child) is DiagramBox other)
                    {
                        x += other.Bounds.Center.X;
                        y += other.Bounds.Center.Y;
                        count++;
                    }
                }

                if (count == 0)
                {
                    return null;
                }

                var center = box.Bounds.Center;
                var dx = (x / count) - center.X;
                var dy = (y / count) - center.Y;
                return Math.Abs(dx) >= Math.Abs(dy) ? (dx < 0 ? DiagramSide.Left : DiagramSide.Right) : (dy < 0 ? DiagramSide.Top : DiagramSide.Bottom);
        }
    }
}
