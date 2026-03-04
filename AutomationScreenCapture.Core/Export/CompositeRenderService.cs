//------------------------------------------------------------------------------
// File: CompositeRenderService.cs
// Responsibility:
//   Composes a base image and exported markup DTOs into a single bitmap.
// Key class:
//   CompositeRenderService
// Workflow fit:
//   Used by Studio export pipeline to generate final flattened output.
//------------------------------------------------------------------------------

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AutomationScreenCapture.Core.Export.MarkupDtos;

namespace AutomationScreenCapture.Core.Export;

/// <summary>
/// Renders an export-ready composite image from a base bitmap and markup DTO model data.
/// </summary>
public sealed class CompositeRenderService
{
    /// <summary>
    /// Produces a composed bitmap containing the base image and markup overlays in collection order.
    /// </summary>
    public BitmapSource RenderComposite(
        BitmapSource baseImage,
        IReadOnlyList<MarkupDtoBase> markups,
        CompositeRenderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(baseImage);
        ArgumentNullException.ThrowIfNull(markups);

        var width = Math.Max(1, baseImage.PixelWidth);
        var height = Math.Max(1, baseImage.PixelHeight);
        var dpiX = options?.DpiX is > 0 ? options.DpiX.Value : GetDpi(baseImage.DpiX);
        var dpiY = options?.DpiY is > 0 ? options.DpiY.Value : GetDpi(baseImage.DpiY);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(baseImage, new Rect(0, 0, width, height));

            foreach (var markup in markups)
            {
                DrawMarkup(dc, markup);
            }
        }

        var render = new RenderTargetBitmap(width, height, dpiX, dpiY, PixelFormats.Pbgra32);
        render.Render(visual);
        render.Freeze();
        return render;
    }

    private static void DrawMarkup(DrawingContext dc, MarkupDtoBase markup)
    {
        var strokeBrush = new SolidColorBrush(markup.StrokeColor);
        strokeBrush.Freeze();
        var pen = new Pen(strokeBrush, Math.Max(1, markup.StrokeThickness))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };

        if (pen.CanFreeze)
        {
            pen.Freeze();
        }

        switch (markup)
        {
            case RectangleMarkupDto rectangle:
                DrawRectangle(dc, rectangle, pen);
                break;
            case EllipseMarkupDto ellipse:
                DrawEllipse(dc, ellipse, pen);
                break;
            case ArrowMarkupDto arrow:
                DrawArrow(dc, arrow, pen, strokeBrush);
                break;
            case LineMarkupDto line:
                dc.DrawLine(pen, line.StartPx, line.EndPx);
                break;
            case BubbleMarkupDto bubble:
                DrawBubble(dc, bubble, pen);
                break;
            case TextMarkupDto text:
                DrawTextMarkup(dc, text, pen);
                break;
        }
    }

    private static void DrawRectangle(DrawingContext dc, RectangleMarkupDto rectangle, Pen pen)
    {
        var rect = NormalizeRect(new Rect(rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height));
        if (rectangle.IsRounded)
        {
            dc.DrawRoundedRectangle(null, pen, rect, 10, 10);
        }
        else
        {
            dc.DrawRectangle(null, pen, rect);
        }
    }

    private static void DrawEllipse(DrawingContext dc, EllipseMarkupDto ellipse, Pen pen)
    {
        var rect = NormalizeRect(new Rect(ellipse.X, ellipse.Y, ellipse.Width, ellipse.Height));
        var center = new Point(rect.Left + (rect.Width / 2.0), rect.Top + (rect.Height / 2.0));
        dc.DrawEllipse(null, pen, center, rect.Width / 2.0, rect.Height / 2.0);
    }

    private static void DrawArrow(DrawingContext dc, ArrowMarkupDto arrow, Pen pen, Brush strokeBrush)
    {
        dc.DrawLine(pen, arrow.StartPx, arrow.EndPx);
        var direction = arrow.EndPx - arrow.StartPx;
        if (direction.Length <= double.Epsilon)
        {
            return;
        }

        direction.Normalize();
        var headLength = Math.Max(10, arrow.StrokeThickness * 4);
        var headWidth = Math.Max(8, arrow.StrokeThickness * 3);
        var backPoint = arrow.EndPx - (direction * headLength);
        var normal = new Vector(-direction.Y, direction.X);
        var wingOffset = normal * (headWidth / 2.0);
        var wing1 = backPoint + wingOffset;
        var wing2 = backPoint - wingOffset;

        var geometry = new StreamGeometry();
        using (var gc = geometry.Open())
        {
            gc.BeginFigure(arrow.EndPx, true, true);
            gc.LineTo(wing1, true, false);
            gc.LineTo(wing2, true, false);
        }

        if (geometry.CanFreeze)
        {
            geometry.Freeze();
        }

        dc.DrawGeometry(strokeBrush, pen, geometry);
    }

    private static void DrawTextMarkup(DrawingContext dc, TextMarkupDto textMarkup, Pen pen)
    {
        var bounds = NormalizeRect(new Rect(textMarkup.X, textMarkup.Y, textMarkup.Width, textMarkup.Height));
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
    }

    private static void DrawBubble(DrawingContext dc, BubbleMarkupDto bubble, Pen pen)
    {
        var bodyBounds = NormalizeRect(new Rect(bubble.X, bubble.Y, bubble.Width, bubble.Height));
        var backgroundBrush = new SolidColorBrush(bubble.BackgroundColor);
        backgroundBrush.Freeze();

        Geometry finalGeometry = new RectangleGeometry(bodyBounds, bubble.CornerRadiusDip, bubble.CornerRadiusDip);

        if (bubble.TailEnabled && bubble.BubbleStyle != BubbleStyleDto.Caption)
        {
            switch (bubble.BubbleStyle)
            {
                case BubbleStyleDto.Speech:
                    finalGeometry = UnionGeometry(finalGeometry, CreateTriangleTail(bodyBounds, bubble));
                    break;
                case BubbleStyleDto.Thought:
                    foreach (var circle in CreateThoughtTail(bodyBounds, bubble))
                    {
                        finalGeometry = UnionGeometry(finalGeometry, circle);
                    }

                    break;
            }
        }

        dc.DrawGeometry(backgroundBrush, null, finalGeometry);
        dc.DrawGeometry(null, pen, finalGeometry);
        DrawTextContent(dc, bubble, bodyBounds);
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

    private static IEnumerable<EllipseGeometry> CreateThoughtTail(Rect bodyBounds, BubbleMarkupDto bubble)
    {
        var bodyCenter = new Point(bodyBounds.Left + (bodyBounds.Width / 2.0), bodyBounds.Top + (bodyBounds.Height / 2.0));
        var tailTip = bubble.TailAnchorPx;
        var direction = tailTip - bodyCenter;
        if (direction.Length <= double.Epsilon)
        {
            direction = bubble.TailSide == TailSideDto.Left ? new Vector(-1, 1) : new Vector(1, 1);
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

    private static StreamGeometry CreateTriangleTail(Rect bodyBounds, BubbleMarkupDto bubble)
    {
        var tip = bubble.TailAnchorPx;
        var attachPoint = GetBottomEdgeAttachPoint(bodyBounds, bubble, tip);
        var direction = tip - attachPoint;
        if (direction.Length <= double.Epsilon)
        {
            direction = bubble.TailSide == TailSideDto.Left ? new Vector(-1, 1) : new Vector(1, 1);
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

    private static Point GetBottomEdgeAttachPoint(Rect rect, BubbleMarkupDto bubble, Point tip)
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

    private static void DrawTextContent(DrawingContext dc, TextMarkupDto textMarkup, Rect bounds)
    {
        var padding = 8.0;
        var innerWidth = Math.Max(0, bounds.Width - (padding * 2));
        var innerHeight = Math.Max(0, bounds.Height - (padding * 2));
        var textBounds = new Rect(bounds.Left + padding, bounds.Top + padding, innerWidth, innerHeight);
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

    private static Rect NormalizeRect(Rect rect)
    {
        var x = Math.Min(rect.Left, rect.Right);
        var y = Math.Min(rect.Top, rect.Bottom);
        var width = Math.Abs(rect.Width);
        var height = Math.Abs(rect.Height);
        return new Rect(x, y, width, height);
    }

    private static double GetDpi(double dpi) => dpi > 0 ? dpi : 96.0;
}
