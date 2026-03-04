//------------------------------------------------------------------------------
// File: RectangleMarkup.cs
// Responsibility:
//   Rectangle markup model stored in image pixel coordinates.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media;

namespace AutomationScreenStudio.Models.Markups;

/// <summary>
/// Rectangle markup model (image pixel coordinate space).
/// </summary>
public sealed class RectangleMarkup : MarkupBase
{
    private double x;
    private double y;
    private double width;
    private double height;
    private bool isRounded;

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

    public bool IsRounded
    {
        get => isRounded;
        set => SetProperty(ref isRounded, value);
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
        new RectangleMarkupSnapshot(X, Y, Width, Height, IsRounded, StrokeColor, StrokeThickness);

    public override void ApplySnapshot(object snapshot)
    {
        if (snapshot is not RectangleMarkupSnapshot s)
        {
            throw new ArgumentException("Invalid rectangle snapshot.", nameof(snapshot));
        }

        X = s.X;
        Y = s.Y;
        Width = s.Width;
        Height = s.Height;
        IsRounded = s.IsRounded;
        StrokeColor = s.StrokeColor;
        StrokeThickness = s.StrokeThickness;
    }
}

/// <summary>
/// Undo/redo snapshot payload for <see cref="RectangleMarkup"/>.
/// </summary>
public readonly record struct RectangleMarkupSnapshot(
    double X,
    double Y,
    double Width,
    double Height,
    bool IsRounded,
    Color StrokeColor,
    double StrokeThickness);
