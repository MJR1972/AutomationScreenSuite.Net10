namespace AutomationScreenCapture.Core.Capture;

/// <summary>
/// Boundary for the UI region-selection flow used by the capture service.
/// </summary>
public interface IRegionSelector
{
    /// <summary>
    /// Shows a region-selection experience and returns the chosen virtual desktop rectangle.
    /// </summary>
    Task<RegionSelectionResult> SelectRegionAsync(CaptureOptions options, CancellationToken ct);
}
