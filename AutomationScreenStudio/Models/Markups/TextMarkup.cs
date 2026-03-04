//------------------------------------------------------------------------------
// File: TextMarkup.cs
// Responsibility:
//   Text box markup model with text style and optional background settings.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media;

namespace AutomationScreenStudio.Models.Markups;

/// <summary>
/// Text markup model (image pixel coordinate space).
/// </summary>
public class TextMarkup : MarkupBase
{
    private double x;
    private double y;
    private double width;
    private double height;
    private string text = string.Empty;
    private Color textColor = Colors.Black;
    private double fontSizeDip = 18;
    private bool hasBackground = true;
    private Color backgroundColor = Colors.White;
    private double cornerRadiusDip = 10;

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

    public string Text
    {
        get => text;
        set => SetProperty(ref text, value);
    }

    public Color TextColor
    {
        get => textColor;
        set => SetProperty(ref textColor, value);
    }

    public double FontSizeDip
    {
        get => fontSizeDip;
        set => SetProperty(ref fontSizeDip, value);
    }

    public bool HasBackground
    {
        get => hasBackground;
        set => SetProperty(ref hasBackground, value);
    }

    public Color BackgroundColor
    {
        get => backgroundColor;
        set => SetProperty(ref backgroundColor, value);
    }

    public double CornerRadiusDip
    {
        get => cornerRadiusDip;
        set => SetProperty(ref cornerRadiusDip, value);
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
        new TextMarkupSnapshot(
            X, Y, Width, Height,
            Text,
            TextColor,
            FontSizeDip,
            HasBackground,
            BackgroundColor,
            CornerRadiusDip,
            StrokeColor,
            StrokeThickness);

    public override void ApplySnapshot(object snapshot)
    {
        if (snapshot is not TextMarkupSnapshot s)
        {
            throw new ArgumentException("Invalid text snapshot.", nameof(snapshot));
        }

        X = s.X;
        Y = s.Y;
        Width = s.Width;
        Height = s.Height;
        Text = s.Text;
        TextColor = s.TextColor;
        FontSizeDip = s.FontSizeDip;
        HasBackground = s.HasBackground;
        BackgroundColor = s.BackgroundColor;
        CornerRadiusDip = s.CornerRadiusDip;
        StrokeColor = s.StrokeColor;
        StrokeThickness = s.StrokeThickness;
    }
}

/// <summary>
/// Undo/redo snapshot payload for <see cref="TextMarkup"/>.
/// </summary>
public readonly record struct TextMarkupSnapshot(
    double X,
    double Y,
    double Width,
    double Height,
    string Text,
    Color TextColor,
    double FontSizeDip,
    bool HasBackground,
    Color BackgroundColor,
    double CornerRadiusDip,
    Color StrokeColor,
    double StrokeThickness);
