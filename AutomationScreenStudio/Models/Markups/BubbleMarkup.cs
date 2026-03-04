//------------------------------------------------------------------------------
// File: BubbleMarkup.cs
// Responsibility:
//   Bubble/caption markup model with text bounds plus tail metadata.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media;

namespace AutomationScreenStudio.Models.Markups;

/// <summary>
/// Bubble visual style discriminator.
/// </summary>
public enum BubbleStyle
{
    Speech,
    Thought,
    Caption
}

/// <summary>
/// Bubble tail side discriminator.
/// </summary>
public enum TailSide
{
    Left,
    Right
}

/// <summary>
/// Bubble markup model extending <see cref="TextMarkup"/> with tail behavior/state.
/// </summary>
public sealed class BubbleMarkup : TextMarkup
{
    private BubbleStyle bubbleStyle = BubbleStyle.Speech;
    private TailSide tailSide = TailSide.Left;
    private double tailSizeDip = 16;
    private bool tailEnabled = true;
    private Point tailAnchorPx;
    private bool tailAnchorIsCustom;

    public BubbleMarkup()
    {
        ResetTailAnchorToDefault();
    }

    public BubbleStyle BubbleStyle
    {
        get => bubbleStyle;
        set => SetProperty(ref bubbleStyle, value);
    }

    public TailSide TailSide
    {
        get => tailSide;
        set => SetProperty(ref tailSide, value);
    }

    public double TailSizeDip
    {
        get => tailSizeDip;
        set => SetProperty(ref tailSizeDip, value);
    }

    public bool TailEnabled
    {
        get => tailEnabled;
        set => SetProperty(ref tailEnabled, value);
    }

    public Point TailAnchorPx
    {
        get => tailAnchorPx;
        set => SetProperty(ref tailAnchorPx, value);
    }

    public bool TailAnchorIsCustom
    {
        get => tailAnchorIsCustom;
        set => SetProperty(ref tailAnchorIsCustom, value);
    }

    public override Rect GetBoundsPx()
    {
        var bounds = base.GetBoundsPx();
        if (!TailEnabled || BubbleStyle == BubbleStyle.Caption)
        {
            return bounds;
        }

        var tailInflate = Math.Max(12, TailSizeDip);
        var union = bounds;
        union.Union(new Rect(TailAnchorPx, new Size(0, 0)));
        union.Inflate(tailInflate, tailInflate);
        return union;
    }

    public override void MoveByPx(double dxPx, double dyPx)
    {
        base.MoveByPx(dxPx, dyPx);
        TailAnchorPx = new Point(TailAnchorPx.X + dxPx, TailAnchorPx.Y + dyPx);
    }

    public Point GetBodyCenterPx()
    {
        var left = Math.Min(X, X + Width);
        var top = Math.Min(Y, Y + Height);
        return new Point(left + (Math.Abs(Width) / 2.0), top + (Math.Abs(Height) / 2.0));
    }

    public Point GetDefaultTailAnchorPx()
    {
        var bounds = base.GetBoundsPx();
        var x = TailSide == TailSide.Left ? bounds.Left + 25.0 : bounds.Right - 25.0;
        var y = bounds.Bottom + 30.0;
        return new Point(x, y);
    }

    public void ResetTailAnchorToDefault()
    {
        TailAnchorPx = GetDefaultTailAnchorPx();
        TailAnchorIsCustom = false;
    }

    public override object CreateSnapshot() =>
        new BubbleMarkupSnapshot(
            X, Y, Width, Height,
            Text,
            TextColor,
            FontSizeDip,
            HasBackground,
            BackgroundColor,
            CornerRadiusDip,
            StrokeColor,
            StrokeThickness,
            BubbleStyle,
            TailSide,
            TailSizeDip,
            TailEnabled,
            TailAnchorPx,
            TailAnchorIsCustom);

    public override void ApplySnapshot(object snapshot)
    {
        if (snapshot is not BubbleMarkupSnapshot s)
        {
            throw new ArgumentException("Invalid bubble snapshot.", nameof(snapshot));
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
        BubbleStyle = s.BubbleStyle;
        TailSide = s.TailSide;
        TailSizeDip = s.TailSizeDip;
        TailEnabled = s.TailEnabled;
        TailAnchorPx = s.TailAnchorPx;
        TailAnchorIsCustom = s.TailAnchorIsCustom;
    }
}

/// <summary>
/// Undo/redo snapshot payload for <see cref="BubbleMarkup"/>.
/// </summary>
public readonly record struct BubbleMarkupSnapshot(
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
    double StrokeThickness,
    BubbleStyle BubbleStyle,
    TailSide TailSide,
    double TailSizeDip,
    bool TailEnabled,
    Point TailAnchorPx,
    bool TailAnchorIsCustom);
