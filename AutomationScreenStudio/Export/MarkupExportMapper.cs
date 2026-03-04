//------------------------------------------------------------------------------
// File: MarkupExportMapper.cs
// Responsibility:
//   Maps Studio markup models to Core export DTOs.
//------------------------------------------------------------------------------

using AutomationScreenCapture.Core.Export.MarkupDtos;
using AutomationScreenStudio.Models.Markups;

namespace AutomationScreenStudio.Export;

/// <summary>
/// Converts editor markups into Core DTOs used by composite rendering/export.
/// </summary>
public static class MarkupExportMapper
{
    /// <summary>
    /// Maps all supplied markups to export DTOs in collection order.
    /// </summary>
    public static IReadOnlyList<MarkupDtoBase> MapAll(IEnumerable<MarkupBase> markups)
    {
        ArgumentNullException.ThrowIfNull(markups);

        var list = new List<MarkupDtoBase>();
        foreach (var markup in markups)
        {
            if (Map(markup) is { } dto)
            {
                list.Add(dto);
            }
        }

        return list;
    }

    private static MarkupDtoBase? Map(MarkupBase markup)
    {
        ArgumentNullException.ThrowIfNull(markup);

        return markup switch
        {
            RectangleMarkup rectangle => new RectangleMarkupDto
            {
                Id = rectangle.Id,
                StrokeColor = rectangle.StrokeColor,
                StrokeThickness = rectangle.StrokeThickness,
                X = rectangle.X,
                Y = rectangle.Y,
                Width = rectangle.Width,
                Height = rectangle.Height,
                IsRounded = rectangle.IsRounded
            },
            RoundedRectangleMarkup roundedRectangle => new RectangleMarkupDto
            {
                Id = roundedRectangle.Id,
                StrokeColor = roundedRectangle.StrokeColor,
                StrokeThickness = roundedRectangle.StrokeThickness,
                X = roundedRectangle.X,
                Y = roundedRectangle.Y,
                Width = roundedRectangle.Width,
                Height = roundedRectangle.Height,
                IsRounded = true
            },
            EllipseMarkup ellipse => new EllipseMarkupDto
            {
                Id = ellipse.Id,
                StrokeColor = ellipse.StrokeColor,
                StrokeThickness = ellipse.StrokeThickness,
                X = ellipse.X,
                Y = ellipse.Y,
                Width = ellipse.Width,
                Height = ellipse.Height
            },
            LineMarkup line => new LineMarkupDto
            {
                Id = line.Id,
                StrokeColor = line.StrokeColor,
                StrokeThickness = line.StrokeThickness,
                StartPx = line.StartPx,
                EndPx = line.EndPx
            },
            ArrowMarkup arrow => new ArrowMarkupDto
            {
                Id = arrow.Id,
                StrokeColor = arrow.StrokeColor,
                StrokeThickness = arrow.StrokeThickness,
                StartPx = arrow.StartPx,
                EndPx = arrow.EndPx
            },
            BubbleMarkup bubble => new BubbleMarkupDto
            {
                Id = bubble.Id,
                StrokeColor = bubble.StrokeColor,
                StrokeThickness = bubble.StrokeThickness,
                X = bubble.X,
                Y = bubble.Y,
                Width = bubble.Width,
                Height = bubble.Height,
                Text = bubble.Text,
                TextColor = bubble.TextColor,
                FontSizeDip = bubble.FontSizeDip,
                HasBackground = bubble.HasBackground,
                BackgroundColor = bubble.BackgroundColor,
                CornerRadiusDip = bubble.CornerRadiusDip,
                BubbleStyle = MapBubbleStyle(bubble.BubbleStyle),
                TailSide = bubble.TailSide == TailSide.Left ? TailSideDto.Left : TailSideDto.Right,
                TailSizeDip = bubble.TailSizeDip,
                TailEnabled = bubble.TailEnabled,
                TailAnchorPx = bubble.TailAnchorPx
            },
            TextMarkup text => new TextMarkupDto
            {
                Id = text.Id,
                StrokeColor = text.StrokeColor,
                StrokeThickness = text.StrokeThickness,
                X = text.X,
                Y = text.Y,
                Width = text.Width,
                Height = text.Height,
                Text = text.Text,
                TextColor = text.TextColor,
                FontSizeDip = text.FontSizeDip,
                HasBackground = text.HasBackground,
                BackgroundColor = text.BackgroundColor,
                CornerRadiusDip = text.CornerRadiusDip
            },
            _ => null
        };
    }

    private static BubbleStyleDto MapBubbleStyle(BubbleStyle style) =>
        style switch
        {
            BubbleStyle.Speech => BubbleStyleDto.Speech,
            BubbleStyle.Thought => BubbleStyleDto.Thought,
            BubbleStyle.Caption => BubbleStyleDto.Caption,
            _ => BubbleStyleDto.Speech
        };
}
