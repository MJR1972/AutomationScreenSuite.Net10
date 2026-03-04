namespace AutomationScreenCapture.Core.Capture;

/// <summary>
/// Represents a selection window that can show a region selection workflow and return the chosen region.
/// </summary>
public interface IRegionSelectionHost
{
    /// <summary>
    /// Shows the selection UI and returns the region selected by the user.
    /// </summary>
    Task<RegionSelectionResult> ShowSelectionAsync(CancellationToken ct);
}
