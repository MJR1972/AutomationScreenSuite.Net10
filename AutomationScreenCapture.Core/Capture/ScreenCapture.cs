//------------------------------------------------------------------------------
// File: ScreenCapture.cs
// Responsibility:
//   Public factory entry point for constructing screen capture services.
//------------------------------------------------------------------------------

namespace AutomationScreenCapture.Core.Capture;

/// <summary>
/// Provides factory helpers for creating capture services without exposing overlay implementation types.
/// </summary>
public static class ScreenCapture
{
    /// <summary>
    /// Creates a screen capture service using the provided region selector implementation.
    /// </summary>
    public static IScreenCaptureService Create(IRegionSelector regionSelector) => new ScreenCaptureService(regionSelector);
}
