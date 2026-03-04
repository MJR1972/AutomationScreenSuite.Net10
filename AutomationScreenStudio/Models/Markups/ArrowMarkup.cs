//------------------------------------------------------------------------------
// File: ArrowMarkup.cs
// Responsibility:
//   Arrow markup model (line geometry with arrowhead rendering handled by renderer).
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media;

namespace AutomationScreenStudio.Models.Markups;

/// <summary>
/// Arrow markup model (image pixel coordinate space).
/// </summary>
public sealed class ArrowMarkup : MarkupBase
{
    private Point startPx;
    private Point endPx;

    public Point StartPx
    {
        get => startPx;
        set => SetProperty(ref startPx, value);
    }

    public Point EndPx
    {
        get => endPx;
        set => SetProperty(ref endPx, value);
    }

    public override Rect GetBoundsPx()
    {
        var left = Math.Min(StartPx.X, EndPx.X);
        var top = Math.Min(StartPx.Y, EndPx.Y);
        var width = Math.Abs(EndPx.X - StartPx.X);
        var height = Math.Abs(EndPx.Y - StartPx.Y);
        var bounds = new Rect(left, top, width, height);
        var inflate = Math.Max(6, StrokeThickness * 4);
        bounds.Inflate(inflate, inflate);
        return bounds;
    }

    public override bool HitTestPx(Point pPx, double tolerancePx)
    {
        var dx = EndPx.X - StartPx.X;
        var dy = EndPx.Y - StartPx.Y;
        var lengthSquared = (dx * dx) + (dy * dy);

        if (lengthSquared <= double.Epsilon)
        {
            return (pPx - StartPx).Length <= tolerancePx;
        }

        var projection = (((pPx.X - StartPx.X) * dx) + ((pPx.Y - StartPx.Y) * dy)) / lengthSquared;
        projection = Math.Clamp(projection, 0, 1);

        var closest = new Point(StartPx.X + (projection * dx), StartPx.Y + (projection * dy));
        return (pPx - closest).Length <= tolerancePx;
    }

    public override void MoveByPx(double dxPx, double dyPx)
    {
        StartPx = new Point(StartPx.X + dxPx, StartPx.Y + dyPx);
        EndPx = new Point(EndPx.X + dxPx, EndPx.Y + dyPx);
    }

    public override object CreateSnapshot() =>
        new ArrowMarkupSnapshot(StartPx, EndPx, StrokeColor, StrokeThickness);

    public override void ApplySnapshot(object snapshot)
    {
        if (snapshot is not ArrowMarkupSnapshot s)
        {
            throw new ArgumentException("Invalid arrow snapshot.", nameof(snapshot));
        }

        StartPx = s.StartPx;
        EndPx = s.EndPx;
        StrokeColor = s.StrokeColor;
        StrokeThickness = s.StrokeThickness;
    }
}

/// <summary>
/// Undo/redo snapshot payload for <see cref="ArrowMarkup"/>.
/// </summary>
public readonly record struct ArrowMarkupSnapshot(
    Point StartPx,
    Point EndPx,
    Color StrokeColor,
    double StrokeThickness);
