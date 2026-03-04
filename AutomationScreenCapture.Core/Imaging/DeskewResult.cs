using System.Windows.Media.Imaging;

namespace AutomationScreenCapture.Core.Imaging;

/// <summary>
/// Represents the result of deskew analysis and any correction that was applied.
/// </summary>
public sealed class DeskewResult
{
    /// <summary>
    /// Gets the resulting image. When no correction is applied, this may be the original source image.
    /// </summary>
    public BitmapSource Image { get; init; } = null!;

    /// <summary>
    /// Gets the estimated skew angle in degrees, if available.
    /// </summary>
    public double? EstimatedAngleDegrees { get; init; }

    /// <summary>
    /// Gets the angle that was actually applied to the image, if any.
    /// </summary>
    public double? AppliedAngleDegrees { get; init; }

    /// <summary>
    /// Gets a value indicating whether a correction was actually applied.
    /// </summary>
    public bool Applied { get; init; }

    /// <summary>
    /// Gets the best correction angle identified by analysis, even when the correction is not applied.
    /// Positive values rotate clockwise, negative values rotate counterclockwise.
    /// </summary>
    public double BestAngleDegrees { get; init; }

    /// <summary>
    /// Gets the confidence score for the estimated skew.
    /// </summary>
    public double Confidence { get; init; }

    /// <summary>
    /// Gets the confidence threshold used to decide whether correction should be applied.
    /// </summary>
    public double ThresholdUsed { get; init; }

    /// <summary>
    /// Gets criterion A metric: improvement over the 0-degree baseline.
    /// </summary>
    public double ImprovementRatio { get; init; }

    /// <summary>
    /// Gets criterion B metric: peak sharpness over the median candidate score.
    /// </summary>
    public double PeakRatio { get; init; }

    /// <summary>
    /// Gets an optional reason describing why deskew was not applied.
    /// </summary>
    public string? Reason { get; init; }

    /// <summary>
    /// Gets optional diagnostic notes about deskew scoring.
    /// </summary>
    public string? DebugNotes { get; init; }
}
