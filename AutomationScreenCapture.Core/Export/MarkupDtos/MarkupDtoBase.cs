//------------------------------------------------------------------------------
// File: MarkupDtoBase.cs
// Responsibility:
//   Defines export-safe markup DTO types used by Core composition/export services.
// Key classes:
//   MarkupDtoBase and concrete shape/text/bubble DTO variants.
// Workflow fit:
//   Studio maps editor markups to these DTOs before calling Core composite rendering.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media;

namespace AutomationScreenCapture.Core.Export.MarkupDtos;

/// <summary>
/// Base DTO for exported markup style data.
/// </summary>
public abstract class MarkupDtoBase
{
    /// <summary>
    /// Gets the source markup identifier.
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>
    /// Gets the stroke color to use for rendering.
    /// </summary>
    public Color StrokeColor { get; init; } = Colors.Red;

    /// <summary>
    /// Gets the stroke thickness to use for rendering.
    /// </summary>
    public double StrokeThickness { get; init; } = 2.0;
}

/// <summary>
/// Rectangle/rounded-rectangle export DTO.
/// </summary>
public sealed class RectangleMarkupDto : MarkupDtoBase
{
    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }

    public bool IsRounded { get; init; }
}

/// <summary>
/// Ellipse export DTO.
/// </summary>
public sealed class EllipseMarkupDto : MarkupDtoBase
{
    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }
}

/// <summary>
/// Line export DTO.
/// </summary>
public class LineMarkupDto : MarkupDtoBase
{
    public Point StartPx { get; init; }

    public Point EndPx { get; init; }
}

/// <summary>
/// Arrow export DTO.
/// </summary>
public sealed class ArrowMarkupDto : LineMarkupDto
{
}

/// <summary>
/// Text/caption base export DTO.
/// </summary>
public class TextMarkupDto : MarkupDtoBase
{
    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }

    public string Text { get; init; } = string.Empty;

    public Color TextColor { get; init; } = Colors.Black;

    public double FontSizeDip { get; init; } = 18;

    public bool HasBackground { get; init; } = true;

    public Color BackgroundColor { get; init; } = Colors.White;

    public double CornerRadiusDip { get; init; } = 10;
}

/// <summary>
/// Bubble style discriminator for export.
/// </summary>
public enum BubbleStyleDto
{
    Speech,
    Thought,
    Caption
}

/// <summary>
/// Bubble tail side discriminator for export.
/// </summary>
public enum TailSideDto
{
    Left,
    Right
}

/// <summary>
/// Bubble export DTO.
/// </summary>
public sealed class BubbleMarkupDto : TextMarkupDto
{
    public BubbleStyleDto BubbleStyle { get; init; } = BubbleStyleDto.Speech;

    public TailSideDto TailSide { get; init; } = TailSideDto.Left;

    public double TailSizeDip { get; init; } = 16;

    public bool TailEnabled { get; init; } = true;

    public Point TailAnchorPx { get; init; }
}
