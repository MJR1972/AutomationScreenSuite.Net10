//------------------------------------------------------------------------------
// File: OverlayRegionSelector.cs
// Responsibility:
//   Bridges Core's IRegionSelector contract to the WPF overlay window implementation.
// Key class:
//   OverlayRegionSelector
// Workflow fit:
//   ScreenCaptureService -> IRegionSelector -> RegionSelectionWindow -> RegionSelectionResult.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Threading;
using AutomationScreenCapture.Core.Capture;
using AutomationScreenCapture.Overlay.Views;

namespace AutomationScreenCapture.Overlay;

/// <summary>
/// WPF-based region selector that shows the overlay selection window and returns virtual desktop coordinates.
/// </summary>
public sealed class OverlayRegionSelector : IRegionSelector
{
    /// <summary>
    /// Displays region selection UI on the WPF dispatcher (or current STA thread) and returns a selection result.
    /// </summary>
    public Task<RegionSelectionResult> SelectRegionAsync(CaptureOptions options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (Application.Current?.Dispatcher is { } dispatcher)
        {
            return dispatcher.InvokeAsync(
                () => ShowSelectionAsync(options, ct),
                DispatcherPriority.Normal,
                ct).Task.Unwrap();
        }

        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            return ShowSelectionAsync(options, ct);
        }

        throw new NotSupportedException("Region selection requires an STA thread or WPF dispatcher.");
    }

    private static Task<RegionSelectionResult> ShowSelectionAsync(CaptureOptions options, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return Task.FromResult(new RegionSelectionResult
            {
                IsCanceled = true,
                RegionVirtualPixels = Int32Rect.Empty
            });
        }

        IRegionSelectionHost host = new RegionSelectionWindow(options);
        return host.ShowSelectionAsync(ct);
    }
}
