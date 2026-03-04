using System.Windows;
using System.Windows.Media.Imaging;

namespace AutomationScreenCapture.Core.Capture;

/// <summary>
/// Represents the outcome of a region capture request.
/// </summary>
public sealed class CaptureResult
{
    /// <summary>
    /// Gets a value indicating whether the operation was canceled before a valid region was captured.
    /// </summary>
    public bool IsCanceled { get; init; }

    /// <summary>
    /// Gets the selected capture region in virtual desktop pixel coordinates.
    /// The rectangle may use negative coordinates on multi-monitor layouts.
    /// </summary>
    public Int32Rect SelectedRegionVirtualPixels { get; init; }

    /// <summary>
    /// Gets the captured image for the selected region, or <see langword="null"/> when capture was canceled or failed.
    /// </summary>
    public BitmapSource? Image { get; init; }

    /// <summary>
    /// Gets a machine-readable capture error classification.
    /// </summary>
    public CaptureError Error { get; init; } = CaptureError.None;

    /// <summary>
    /// Gets an optional diagnostic message that may be surfaced by callers when capture fails.
    /// </summary>
    public string? ErrorMessage { get; init; }
}
