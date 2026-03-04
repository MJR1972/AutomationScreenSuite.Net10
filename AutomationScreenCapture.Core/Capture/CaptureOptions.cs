namespace AutomationScreenCapture.Core.Capture;

/// <summary>
/// Defines options for selecting and capturing a region from the Windows virtual desktop.
/// </summary>
public sealed class CaptureOptions
{
    /// <summary>
    /// Gets a value indicating whether the mouse cursor should be composited into the captured image.
    /// </summary>
    public bool IncludeCursor { get; init; } = false;

    /// <summary>
    /// Gets the overlay dim opacity applied outside the selected region. Higher values dim more strongly.
    /// </summary>
    public byte DimOpacity { get; init; } = 120;

    /// <summary>
    /// Gets a value indicating whether the resulting bitmap should also be copied to the clipboard.
    /// </summary>
    public bool CopyToClipboard { get; init; } = false;

    /// <summary>
    /// Gets a value indicating whether a click without a drag should cancel capture instead of producing a 1x1 selection.
    /// </summary>
    public bool TreatClickAsCancel { get; init; } = true;
}
