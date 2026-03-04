//------------------------------------------------------------------------------
// File: EllipseMarkup.cs
// Responsibility:
//   Ellipse markup model stored in image pixel coordinates.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media;

namespace AutomationScreenStudio.Models.Markups;

/// <summary>
/// Ellipse markup model (image pixel coordinate space).
/// </summary>
public sealed class EllipseMarkup : MarkupBase
{
    private double x;
    private double y;
    private double width;
    private double height;

    public double X
    {
        get => x;
        set => SetProperty(ref x, value);
    }

    public double Y
    {
        get => y;
        set => SetProperty(ref y, value);
    }

    public double Width
    {
        get => width;
        set => SetProperty(ref width, value);
    }

    public double Height
    {
        get => height;
        set => SetProperty(ref height, value);
    }

    public override Rect GetBoundsPx()
    {
        var left = Math.Min(X, X + Width);
        var top = Math.Min(Y, Y + Height);
        return new Rect(left, top, Math.Abs(Width), Math.Abs(Height));
    }

    public override bool HitTestPx(Point pPx, double tolerancePx)
    {
        var bounds = GetBoundsPx();
        bounds.Inflate(tolerancePx, tolerancePx);
        return bounds.Contains(pPx);
    }

    public override void MoveByPx(double dxPx, double dyPx)
    {
        X += dxPx;
        Y += dyPx;
    }

    public override object CreateSnapshot() =>
        new EllipseMarkupSnapshot(X, Y, Width, Height, StrokeColor, StrokeThickness);

    public override void ApplySnapshot(object snapshot)
    {
        if (snapshot is not EllipseMarkupSnapshot s)
        {
            throw new ArgumentException("Invalid ellipse snapshot.", nameof(snapshot));
        }

        X = s.X;
        Y = s.Y;
        Width = s.Width;
        Height = s.Height;
        StrokeColor = s.StrokeColor;
        StrokeThickness = s.StrokeThickness;
    }
}

/// <summary>
/// Undo/redo snapshot payload for <see cref="EllipseMarkup"/>.
/// </summary>
public readonly record struct EllipseMarkupSnapshot(
    double X,
    double Y,
    double Width,
    double Height,
    Color StrokeColor,
    double StrokeThickness);
