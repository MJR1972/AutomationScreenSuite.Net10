//------------------------------------------------------------------------------
// File: RoundedRectangleMarkup.cs
// Responsibility:
//   Rounded rectangle markup model with corner radius in image pixel units.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media;

namespace AutomationScreenStudio.Models.Markups;

/// <summary>
/// Rounded rectangle markup model (image pixel coordinate space).
/// </summary>
public sealed class RoundedRectangleMarkup : MarkupBase
{
    private double x;
    private double y;
    private double width;
    private double height;
    private double cornerRadiusPx = 20;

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

    public double CornerRadiusPx
    {
        get => cornerRadiusPx;
        set => SetProperty(ref cornerRadiusPx, value);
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
        new RoundedRectangleMarkupSnapshot(X, Y, Width, Height, CornerRadiusPx, StrokeColor, StrokeThickness);

    public override void ApplySnapshot(object snapshot)
    {
        if (snapshot is not RoundedRectangleMarkupSnapshot s)
        {
            throw new ArgumentException("Invalid rounded rectangle snapshot.", nameof(snapshot));
        }

        X = s.X;
        Y = s.Y;
        Width = s.Width;
        Height = s.Height;
        CornerRadiusPx = s.CornerRadiusPx;
        StrokeColor = s.StrokeColor;
        StrokeThickness = s.StrokeThickness;
    }
}

/// <summary>
/// Undo/redo snapshot payload for <see cref="RoundedRectangleMarkup"/>.
/// </summary>
public readonly record struct RoundedRectangleMarkupSnapshot(
    double X,
    double Y,
    double Width,
    double Height,
    double CornerRadiusPx,
    Color StrokeColor,
    double StrokeThickness);
