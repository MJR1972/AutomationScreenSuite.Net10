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

    /// <summary>
    /// Gets a value indicating whether the best detected angle should be applied even when confidence is below
    /// <see cref="ConfidenceThreshold"/>. Intended for diagnostics and harness validation.
    /// </summary>
    public bool ForceApply { get; init; }

    /// <summary>
    /// Gets the minimum relative score improvement over the 0-degree baseline required by criterion A.
    /// </summary>
    public double MinImprovementRatio { get; init; } = 0.08;

    /// <summary>
    /// Gets the minimum relative score improvement over the median score required by criterion B.
    /// </summary>
    public double MinPeakRatio { get; init; } = 0.10;

    /// <summary>
    /// Gets the minimum absolute angle magnitude required before a correction is considered meaningful.
    /// </summary>
    public double MinAngleDegrees { get; init; } = 0.3;
}
