namespace AutomationScreenCapture.Core.Capture;

/// <summary>
/// Provides region capture against the Windows virtual desktop.
/// </summary>
public interface IScreenCaptureService
{
    /// <summary>
    /// Prompts the user to select a region on the virtual desktop and returns the captured image.
    /// </summary>
    /// <param name="options">Optional capture options. If omitted, default selection behavior is used.</param>
    /// <param name="ct">A token that cancels the capture request.</param>
    /// <returns>
    /// A result containing the selected region in virtual desktop coordinates, which may include negative monitor offsets.
    /// </returns>
    Task<CaptureResult> CaptureRegionAsync(CaptureOptions? options = null, CancellationToken ct = default);
}
