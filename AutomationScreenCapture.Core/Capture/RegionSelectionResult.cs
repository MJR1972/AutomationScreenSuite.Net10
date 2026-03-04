using System.Windows;

namespace AutomationScreenCapture.Core.Capture;

/// <summary>
/// Represents the region selected from the Windows virtual desktop before pixels are captured.
/// </summary>
public sealed class RegionSelectionResult
{
    /// <summary>
    /// Gets a value indicating whether region selection was canceled.
    /// </summary>
    public bool IsCanceled { get; init; }

    /// <summary>
    /// Gets the selected region in virtual desktop pixel coordinates.
    /// The rectangle may include negative X or Y values for monitors positioned left or above the primary display.
    /// </summary>
    public Int32Rect RegionVirtualPixels { get; init; }
}
