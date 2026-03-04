//------------------------------------------------------------------------------
// File: MarkupVisual.cs
// Responsibility:
//   Draws one markup model into a retained DrawingVisual and tracks bounds.
// Key class:
//   MarkupVisual
// Workflow fit:
//   Used by MarkupRenderer for per-markup incremental redraw.
//------------------------------------------------------------------------------

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using AutomationScreenStudio.Models.Markups;

namespace AutomationScreenStudio.Rendering;

/// <summary>
/// Retained visual wrapper for a single markup model.
/// </summary>
public sealed class MarkupVisual
{
    public MarkupVisual(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public DrawingVisual Visual { get; } = new();

    public Rect BoundsDip { get; private set; }

    /// <summary>
    /// Redraws the visual from the current model state.
    /// </summary>
    public void Redraw(IMarkup model, Func<Point, Point> pxToDip)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(pxToDip);

        using var dc = Visual.RenderOpen();

        var strokeBrush = new SolidColorBrush(model.StrokeColor);
        strokeBrush.Freeze();

        var pen = new Pen(strokeBrush, Math.Max(1, model.StrokeThickness))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };

        if (pen.CanFreeze)
        {
            pen.Freeze();
        }

        switch (model)
        {
            case RectangleMarkup rectangle:
            {
                var topLeft = pxToDip(new Point(rectangle.X, rectangle.Y));
                var bottomRight = pxToDip(new Point(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height));
                var rect = NormalizeRect(topLeft, bottomRight);
                dc.DrawRectangle(null, pen, rect);
                BoundsDip = rect;
                break;
            }

            case RoundedRectangleMarkup rounded:
            {
                var topLeft = pxToDip(new Point(rounded.X, rounded.Y));
                var bottomRight = pxToDip(new Point(rounded.X + rounded.Width, rounded.Y + rounded.Height));
                var rect = NormalizeRect(topLeft, bottomRight);
                var radius = PxToDipScalar(rounded.CornerRadiusPx, pxToDip);
                dc.DrawRoundedRectangle(null, pen, rect, radius, radius);
                BoundsDip = rect;
                break;
            }

            case EllipseMarkup ellipse:
            {
                var topLeft = pxToDip(new Point(ellipse.X, ellipse.Y));
                var bottomRight = pxToDip(new Point(ellipse.X + ellipse.Width, ellipse.Y + ellipse.Height));
                var rect = NormalizeRect(topLeft, bottomRight);
                var center = new Point(rect.Left + (rect.Width / 2.0), rect.Top + (rect.Height / 2.0));
                dc.DrawEllipse(null, pen, center, rect.Width / 2.0, rect.Height / 2.0);
                BoundsDip = rect;
                break;
            }

            case LineMarkup line:
            {
                var start = pxToDip(line.StartPx);
                var end = pxToDip(line.EndPx);
                dc.DrawLine(pen, start, end);
                BoundsDip = NormalizeRect(start, end);
                BoundsDip.Inflate(Math.Max(2, model.StrokeThickness), Math.Max(2, model.StrokeThickness));
                break;
            }

            case ArrowMarkup arrow:
            {
                var start = pxToDip(arrow.StartPx);
                var end = pxToDip(arrow.EndPx);
                dc.DrawLine(pen, start, end);

                var direction = end - start;
                if (direction.Length > double.Epsilon)
                {
                    direction.Normalize();
                    var headLength = Math.Max(10, model.StrokeThickness * 4);
                    var headWidth = Math.Max(8, model.StrokeThickness * 3);
                    var backPoint = end - (direction * headLength);
                    var normal = new Vector(-direction.Y, direction.X);
                    var wingOffset = normal * (headWidth / 2.0);

                    var wing1 = backPoint + wingOffset;
                    var wing2 = backPoint - wingOffset;

                    var geometry = new StreamGeometry();
                    using (var gc = geometry.Open())
                    {
                        gc.BeginFigure(end, true, true);
                        gc.LineTo(wing1, true, false);
                        gc.LineTo(wing2, true, false);
                    }

                    if (geometry.CanFreeze)
                    {
                        geometry.Freeze();
                    }

                    dc.DrawGeometry(strokeBrush, pen, geometry);
                    BoundsDip = NormalizeRect(start, end);
                    BoundsDip.Union(new Rect(wing1, wing2));
                    BoundsDip.Inflate(Math.Max(2, model.StrokeThickness), Math.Max(2, model.StrokeThickness));
                }
                else
                {
                    BoundsDip = new Rect(end, new Size(0, 0));
                    BoundsDip.Inflate(Math.Max(2, model.StrokeThickness), Math.Max(2, model.StrokeThickness));
                }

                break;
            }

            case BubbleMarkup bubble:
            {
                DrawBubbleMarkup(dc, bubble, pxToDip, strokeBrush, pen);
                break;
            }

            case TextMarkup textMarkup:
            {
                DrawTextMarkup(dc, textMarkup, pxToDip, strokeBrush, pen);
                break;
            }

            default:
                BoundsDip = Rect.Empty;
                break;
        }
    }

    private static Rect NormalizeRect(Point p1, Point p2)
    {
        var left = Math.Min(p1.X, p2.X);
        var top = Math.Min(p1.Y, p2.Y);
        return new Rect(left, top, Math.Abs(p2.X - p1.X), Math.Abs(p2.Y - p1.Y));
    }

    private static Rect NormalizeRect(Rect rect)
    {
        var x = Math.Min(rect.Left, rect.Right);
        var y = Math.Min(rect.Top, rect.Bottom);
        var width = Math.Abs(rect.Width);
        var height = Math.Abs(rect.Height);
        return new Rect(x, y, width, height);
    }

    private static double PxToDipScalar(double px, Func<Point, Point> pxToDip)
    {
        var p0 = pxToDip(new Point(0, 0));
        var p1 = pxToDip(new Point(Math.Abs(px), 0));
        return Math.Abs(p1.X - p0.X);
    }

    private void DrawTextMarkup(
        DrawingContext dc,
        TextMarkup textMarkup,
        Func<Point, Point> pxToDip,
        Brush strokeBrush,
        Pen pen)
    {
        var bounds = GetTextFrameDip(textMarkup, pxToDip);
        var backgroundBrush = new SolidColorBrush(textMarkup.BackgroundColor);
        backgroundBrush.Freeze();

        if (textMarkup.HasBackground)
        {
            dc.DrawRoundedRectangle(backgroundBrush, pen, bounds, textMarkup.CornerRadiusDip, textMarkup.CornerRadiusDip);
        }
        else
        {
            dc.DrawRoundedRectangle(null, pen, bounds, textMarkup.CornerRadiusDip, textMarkup.CornerRadiusDip);
        }

        DrawTextContent(dc, textMarkup, bounds);
        BoundsDip = bounds;
    }

    private void DrawBubbleMarkup(
        DrawingContext dc,
        BubbleMarkup bubble,
        Func<Point, Point> pxToDip,
        Brush strokeBrush,
        Pen pen)
    {
        var bodyBounds = GetTextFrameDip(bubble, pxToDip);
        var backgroundBrush = new SolidColorBrush(bubble.BackgroundColor);
        backgroundBrush.Freeze();

        Geometry finalGeometry = new RectangleGeometry(bodyBounds, bubble.CornerRadiusDip, bubble.CornerRadiusDip);

        if (bubble.TailEnabled && bubble.BubbleStyle != BubbleStyle.Caption)
        {
            switch (bubble.BubbleStyle)
            {
                case BubbleStyle.Speech:
                    finalGeometry = UnionGeometry(finalGeometry, CreateTriangleTail(bodyBounds, bubble, pxToDip));
                    break;

                case BubbleStyle.Thought:
                    foreach (var circle in CreateThoughtTail(bodyBounds, bubble, pxToDip))
                    {
                        finalGeometry = UnionGeometry(finalGeometry, circle);
                    }

                    break;
            }
        }

        dc.DrawGeometry(backgroundBrush, null, finalGeometry);
        dc.DrawGeometry(null, pen, finalGeometry);
        DrawTextContent(dc, bubble, bodyBounds);
        var fullBounds = finalGeometry.Bounds;
        fullBounds.Inflate(Math.Max(2, bubble.StrokeThickness), Math.Max(2, bubble.StrokeThickness));
        BoundsDip = fullBounds;
    }

    private static Geometry UnionGeometry(Geometry left, Geometry right)
    {
        var combined = new CombinedGeometry(GeometryCombineMode.Union, left, right);
        if (combined.CanFreeze)
        {
            combined.Freeze();
        }

        return combined;
    }

    private static IEnumerable<EllipseGeometry> CreateThoughtTail(Rect bodyBounds, BubbleMarkup bubble, Func<Point, Point> pxToDip)
    {
        var bodyCenter = new Point(bodyBounds.Left + (bodyBounds.Width / 2.0), bodyBounds.Top + (bodyBounds.Height / 2.0));
        var tailTip = pxToDip(bubble.TailAnchorPx);
        var direction = tailTip - bodyCenter;
        if (direction.Length <= double.Epsilon)
        {
            direction = bubble.TailSide == TailSide.Left ? new Vector(-1, 1) : new Vector(1, 1);
        }

        direction.Normalize();
        var basePoint = GetBottomEdgeAttachPoint(bodyBounds, bubble, tailTip);
        var distances = new[] { 10.0, 22.0, 36.0 };
        var radii = new[]
        {
            Math.Max(4.0, bubble.TailSizeDip * 0.35),
            Math.Max(3.0, bubble.TailSizeDip * 0.22),
            Math.Max(2.0, bubble.TailSizeDip * 0.14)
        };

        for (var i = 0; i < distances.Length; i++)
        {
            var center = basePoint + (direction * distances[i]);
            var ellipse = new EllipseGeometry(center, radii[i], radii[i]);
            if (ellipse.CanFreeze)
            {
                ellipse.Freeze();
            }

            yield return ellipse;
        }
    }

    private static StreamGeometry CreateTriangleTail(Rect bodyBounds, BubbleMarkup bubble, Func<Point, Point> pxToDip)
    {
        var tip = pxToDip(bubble.TailAnchorPx);
        var attachPoint = GetBottomEdgeAttachPoint(bodyBounds, bubble, tip);
        var direction = tip - attachPoint;

        if (direction.Length <= double.Epsilon)
        {
            direction = bubble.TailSide == TailSide.Left ? new Vector(-1, 1) : new Vector(1, 1);
        }

        direction.Normalize();
        var normal = new Vector(-direction.Y, direction.X);
        var tailWidth = 22.0;
        var inset = Math.Max(4.0, bubble.CornerRadiusDip);
        var availableHalfWidth = Math.Max(1.0, (bodyBounds.Width / 2.0) - inset);
        var halfBase = Math.Min(tailWidth / 2.0, availableHalfWidth);

        var p1 = attachPoint + (normal * halfBase);
        var p2 = attachPoint - (normal * halfBase);

        var geometry = new StreamGeometry();
        using (var gc = geometry.Open())
        {
            gc.BeginFigure(p1, true, true);
            gc.LineTo(tip, true, true);
            gc.LineTo(p2, true, true);
        }

        if (geometry.CanFreeze)
        {
            geometry.Freeze();
        }

        return geometry;
    }

    private static Point GetBottomEdgeAttachPoint(Rect rect, BubbleMarkup bubble, Point tip)
    {
        var inset = Math.Max(4.0, bubble.CornerRadiusDip);
        var minX = rect.Left + inset;
        var maxX = rect.Right - inset;
        if (minX > maxX)
        {
            return new Point(rect.Left + (rect.Width / 2.0), rect.Bottom);
        }

        var attachX = Math.Clamp(tip.X, minX, maxX);
        return new Point(attachX, rect.Bottom);
    }

    private static Rect GetTextFrameDip(TextMarkup markup, Func<Point, Point> pxToDip)
    {
        var left = Math.Min(markup.X, markup.X + markup.Width);
        var top = Math.Min(markup.Y, markup.Y + markup.Height);
        var right = Math.Max(markup.X, markup.X + markup.Width);
        var bottom = Math.Max(markup.Y, markup.Y + markup.Height);
        var topLeft = pxToDip(new Point(left, top));
        var bottomRight = pxToDip(new Point(right, bottom));
        return NormalizeRect(topLeft, bottomRight);
    }

    private static void DrawTextContent(DrawingContext dc, TextMarkup textMarkup, Rect bounds)
    {
        var normalizedBounds = NormalizeRect(bounds);
        var padding = 8.0;
        var innerWidth = Math.Max(0, normalizedBounds.Width - (padding * 2));
        var innerHeight = Math.Max(0, normalizedBounds.Height - (padding * 2));
        var textBounds = new Rect(
            normalizedBounds.Left + padding,
            normalizedBounds.Top + padding,
            innerWidth,
            innerHeight);

        if (textBounds.Width < 1 || textBounds.Height < 1)
        {
            return;
        }

        var textBrush = new SolidColorBrush(textMarkup.TextColor);
        textBrush.Freeze();

        var formattedText = new FormattedText(
            textMarkup.Text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            textMarkup.FontSizeDip,
            textBrush,
            1.0)
        {
            MaxTextWidth = Math.Max(1, textBounds.Width),
            MaxTextHeight = Math.Max(1, textBounds.Height),
            Trimming = TextTrimming.None,
            TextAlignment = TextAlignment.Left
        };

        dc.PushClip(new RectangleGeometry(textBounds));
        dc.DrawText(formattedText, textBounds.TopLeft);
        dc.Pop();
    }
}
