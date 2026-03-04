//------------------------------------------------------------------------------
// File: SelectionAdorner.cs
// Responsibility:
//   Renders selection bounds/handles and performs handle hit-testing.
// Key class:
//   SelectionAdorner
// Workflow fit:
//   EditorControl uses this overlay to drive move/resize/tail-handle interactions.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using AutomationScreenStudio.Models.Markups;

namespace AutomationScreenStudio.Adorners;

/// <summary>
/// Adorner that draws selection visuals and exposes handle hit-testing for markup editing.
/// </summary>
public sealed class SelectionAdorner : Adorner
{
    /// <summary>
    /// Handle identifiers used to map pointer interaction to edit operations.
    /// </summary>
    public enum HandleType
    {
        None,
        Move,
        Bubble_Tail,
        Rect_NW,
        Rect_N,
        Rect_NE,
        Rect_E,
        Rect_SE,
        Rect_S,
        Rect_SW,
        Rect_W,
        Line_Start,
        Line_End
    }

    private readonly Func<Point, Point> pxToDip;
    private readonly Pen borderPen;
    private readonly Brush handleFill;
    private readonly Pen handlePen;

    /// <summary>
    /// Creates a selection adorner with model-to-view coordinate conversion.
    /// </summary>
    public SelectionAdorner(UIElement adornedElement, Func<Point, Point> pxToDip)
        : base(adornedElement)
    {
        this.pxToDip = pxToDip ?? throw new ArgumentNullException(nameof(pxToDip));
        IsHitTestVisible = false;

        borderPen = new Pen(Brushes.DeepSkyBlue, 1) { DashStyle = DashStyles.Dash };
        handleFill = Brushes.White;
        handlePen = new Pen(Brushes.Black, 1);

        if (borderPen.CanFreeze)
        {
            borderPen.Freeze();
        }

        if (handlePen.CanFreeze)
        {
            handlePen.Freeze();
        }
    }

    /// <summary>
    /// Gets the currently selected markup rendered by this adorner.
    /// </summary>
    public MarkupBase? SelectedMarkup { get; private set; }

    /// <summary>
    /// Sets the selected markup and invalidates adorner visuals.
    /// </summary>
    public void SetSelected(MarkupBase? markup)
    {
        SelectedMarkup = markup;
        InvalidateVisual();
    }

    /// <summary>
    /// Requests an adorner redraw.
    /// </summary>
    public void Refresh() => InvalidateVisual();

    /// <summary>
    /// Resolves which selection handle (if any) is hit at a DIP-space point.
    /// </summary>
    public HandleType HitTestHandle(Point adornerPointDip)
    {
        if (SelectedMarkup is null)
        {
            return HandleType.None;
        }

        foreach (var (handle, rect) in GetHandleRects())
        {
            if (rect.Contains(adornerPointDip))
            {
                return handle;
            }
        }

        if (SelectedMarkup is BubbleMarkup bubble &&
            bubble.TailEnabled &&
            bubble.BubbleStyle != BubbleStyle.Caption &&
            GetBubbleTailHandleRect(bubble).Contains(adornerPointDip))
        {
            return HandleType.Bubble_Tail;
        }

        return GetSelectionBoundsDip().Contains(adornerPointDip) ? HandleType.Move : HandleType.None;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        if (SelectedMarkup is null)
        {
            return;
        }

        var bounds = GetSelectionBoundsDip();
        if (bounds.IsEmpty)
        {
            return;
        }

        drawingContext.DrawRectangle(null, borderPen, bounds);

        foreach (var (_, rect) in GetHandleRects())
        {
            drawingContext.DrawRectangle(handleFill, handlePen, rect);
        }

        if (SelectedMarkup is BubbleMarkup bubble &&
            bubble.TailEnabled &&
            bubble.BubbleStyle != BubbleStyle.Caption)
        {
            var tailHandleRect = GetBubbleTailHandleRect(bubble);
            drawingContext.DrawEllipse(handleFill, handlePen, GetRectCenter(tailHandleRect), tailHandleRect.Width / 2.0, tailHandleRect.Height / 2.0);
        }
    }

    private IEnumerable<(HandleType Handle, Rect Rect)> GetHandleRects()
    {
        if (SelectedMarkup is RectangleMarkup rectangle)
        {
            var bounds = GetRectangleBoundsDip(rectangle);
            foreach (var item in GetRectangleHandleRects(bounds))
            {
                yield return item;
            }

            yield break;
        }

        if (SelectedMarkup is RoundedRectangleMarkup roundedRectangle)
        {
            var bounds = GetBoundsDip(roundedRectangle.X, roundedRectangle.Y, roundedRectangle.Width, roundedRectangle.Height);
            foreach (var item in GetRectangleHandleRects(bounds))
            {
                yield return item;
            }

            yield break;
        }

        if (SelectedMarkup is EllipseMarkup ellipse)
        {
            var bounds = GetBoundsDip(ellipse.X, ellipse.Y, ellipse.Width, ellipse.Height);
            foreach (var item in GetRectangleHandleRects(bounds))
            {
                yield return item;
            }

            yield break;
        }

        if (SelectedMarkup is TextMarkup textMarkup)
        {
            var bounds = GetTextBoundsDip(textMarkup);
            foreach (var item in GetRectangleHandleRects(bounds))
            {
                yield return item;
            }

            yield break;
        }

        if (SelectedMarkup is LineMarkup line)
        {
            const double handleSize = 8;
            var half = handleSize / 2.0;
            var start = pxToDip(line.StartPx);
            var end = pxToDip(line.EndPx);
            yield return (HandleType.Line_Start, new Rect(start.X - half, start.Y - half, handleSize, handleSize));
            yield return (HandleType.Line_End, new Rect(end.X - half, end.Y - half, handleSize, handleSize));
            yield break;
        }

        if (SelectedMarkup is ArrowMarkup arrow)
        {
            const double handleSize = 8;
            var half = handleSize / 2.0;
            var start = pxToDip(arrow.StartPx);
            var end = pxToDip(arrow.EndPx);
            yield return (HandleType.Line_Start, new Rect(start.X - half, start.Y - half, handleSize, handleSize));
            yield return (HandleType.Line_End, new Rect(end.X - half, end.Y - half, handleSize, handleSize));
        }
    }

    private Rect GetSelectionBoundsDip() =>
        SelectedMarkup switch
        {
            RectangleMarkup rectangle => GetRectangleBoundsDip(rectangle),
            RoundedRectangleMarkup roundedRectangle => GetBoundsDip(roundedRectangle.X, roundedRectangle.Y, roundedRectangle.Width, roundedRectangle.Height),
            EllipseMarkup ellipse => GetBoundsDip(ellipse.X, ellipse.Y, ellipse.Width, ellipse.Height),
            BubbleMarkup bubble => GetTextBoundsDip(bubble),
            TextMarkup textMarkup => GetTextBoundsDip(textMarkup),
            LineMarkup line => GetLineBoundsDip(line),
            ArrowMarkup arrow => GetArrowBoundsDip(arrow),
            _ => Rect.Empty
        };

    private Rect GetRectangleBoundsDip(RectangleMarkup rectangle)
    {
        var p1 = pxToDip(new Point(rectangle.X, rectangle.Y));
        var p2 = pxToDip(new Point(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height));
        return NormalizeRect(p1, p2);
    }

    private Rect GetTextBoundsDip(TextMarkup markup)
    {
        var boundsPx = markup.GetBoundsPx();
        var p1 = pxToDip(new Point(boundsPx.Left, boundsPx.Top));
        var p2 = pxToDip(new Point(boundsPx.Right, boundsPx.Bottom));
        return NormalizeRect(p1, p2);
    }

    private Rect GetBoundsDip(double x, double y, double width, double height)
    {
        var p1 = pxToDip(new Point(x, y));
        var p2 = pxToDip(new Point(x + width, y + height));
        return NormalizeRect(p1, p2);
    }

    private Rect GetBubbleTailHandleRect(BubbleMarkup bubble)
    {
        const double diameter = 12;
        var half = diameter / 2.0;
        var center = pxToDip(bubble.TailAnchorPx);
        return new Rect(center.X - half, center.Y - half, diameter, diameter);
    }

    private Rect GetLineBoundsDip(LineMarkup line)
    {
        var p1 = pxToDip(line.StartPx);
        var p2 = pxToDip(line.EndPx);
        var bounds = NormalizeRect(p1, p2);
        bounds.Inflate(4, 4);
        return bounds;
    }

    private Rect GetArrowBoundsDip(ArrowMarkup arrow)
    {
        var p1 = pxToDip(arrow.StartPx);
        var p2 = pxToDip(arrow.EndPx);
        var bounds = NormalizeRect(p1, p2);
        bounds.Inflate(Math.Max(6, arrow.StrokeThickness * 4), Math.Max(6, arrow.StrokeThickness * 4));
        return bounds;
    }

    private static IEnumerable<(HandleType Handle, Rect Rect)> GetRectangleHandleRects(Rect bounds)
    {
        const double handleSize = 8;
        var half = handleSize / 2.0;
        var centerX = bounds.Left + (bounds.Width / 2.0);
        var centerY = bounds.Top + (bounds.Height / 2.0);

        yield return (HandleType.Rect_NW, new Rect(bounds.Left - half, bounds.Top - half, handleSize, handleSize));
        yield return (HandleType.Rect_N, new Rect(centerX - half, bounds.Top - half, handleSize, handleSize));
        yield return (HandleType.Rect_NE, new Rect(bounds.Right - half, bounds.Top - half, handleSize, handleSize));
        yield return (HandleType.Rect_E, new Rect(bounds.Right - half, centerY - half, handleSize, handleSize));
        yield return (HandleType.Rect_SE, new Rect(bounds.Right - half, bounds.Bottom - half, handleSize, handleSize));
        yield return (HandleType.Rect_S, new Rect(centerX - half, bounds.Bottom - half, handleSize, handleSize));
        yield return (HandleType.Rect_SW, new Rect(bounds.Left - half, bounds.Bottom - half, handleSize, handleSize));
        yield return (HandleType.Rect_W, new Rect(bounds.Left - half, centerY - half, handleSize, handleSize));
    }

    private static Rect NormalizeRect(Point p1, Point p2)
    {
        var left = Math.Min(p1.X, p2.X);
        var top = Math.Min(p1.Y, p2.Y);
        return new Rect(left, top, Math.Abs(p2.X - p1.X), Math.Abs(p2.Y - p1.Y));
    }

    private static Point GetRectCenter(Rect rect) =>
        new(rect.Left + (rect.Width / 2.0), rect.Top + (rect.Height / 2.0));
}
