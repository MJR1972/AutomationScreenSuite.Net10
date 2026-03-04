using System.Windows.Media;

namespace AutomationScreenCapture.Core.Imaging;

/// <summary>
/// Configures deskew analysis and correction.
/// </summary>
public sealed class DeskewOptions
{
    /// <summary>
    /// Gets the maximum clockwise or counterclockwise correction angle to consider.
    /// Values greater than 45 degrees should be clamped by the implementation.
    /// </summary>
    public double MaxCorrectionDegrees { get; init; } = 45.0;

    /// <summary>
    /// Gets the angle search step used while estimating skew.
    /// </summary>
    public double AngleSearchStepDegrees { get; init; } = 0.5;

    /// <summary>
    /// Gets a value indicating whether the output should expand to fit the rotated image bounds.
    /// </summary>
    public bool ExpandToFit { get; init; } = true;

    /// <summary>
    /// Gets the background color to use for exposed pixels when deskew rotates the image.
    /// </summary>
    public Color? Background { get; init; }

    /// <summary>
    /// Gets the minimum confidence required before the implementation should apply a deskew correction.
    /// </summary>
    public double ConfidenceThreshold { get; init; } = 0.15;
}
