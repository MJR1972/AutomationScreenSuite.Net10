//------------------------------------------------------------------------------
// File: ScreenCaptureService.cs
// Responsibility:
//   Orchestrates end-to-end region capture: region selection, pixel capture, and
//   optional clipboard copy.
// Key class:
//   ScreenCaptureService (internal implementation of IScreenCaptureService)
// Workflow fit:
//   Public service used by Studio and other clients through IScreenCaptureService.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media.Imaging;

namespace AutomationScreenCapture.Core.Capture;

internal sealed class ScreenCaptureService : IScreenCaptureService
{
    private readonly IRegionSelector regionSelector;

    internal ScreenCaptureService(IRegionSelector regionSelector)
    {
        this.regionSelector = regionSelector ?? throw new ArgumentNullException(nameof(regionSelector));
    }

    /// <inheritdoc />
    public async Task<CaptureResult> CaptureRegionAsync(CaptureOptions? options = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        options ??= new CaptureOptions();
        var selection = await regionSelector.SelectRegionAsync(options, ct).ConfigureAwait(false);

        if (selection.IsCanceled)
        {
            return new CaptureResult
            {
                IsCanceled = true,
                SelectedRegionVirtualPixels = selection.RegionVirtualPixels,
                Image = null,
                Error = CaptureError.UserCanceled
            };
        }

        ct.ThrowIfCancellationRequested();

        BitmapSource image;

        try
        {
            image = VirtualDesktopCapture.CaptureRegion(selection.RegionVirtualPixels, options.IncludeCursor);
        }
        catch (Exception ex)
        {
            return new CaptureResult
            {
                IsCanceled = false,
                SelectedRegionVirtualPixels = selection.RegionVirtualPixels,
                Image = null,
                Error = CaptureError.Unknown,
                ErrorMessage = ex.Message
            };
        }

        ct.ThrowIfCancellationRequested();

        if (options.CopyToClipboard)
        {
            TryCopyToClipboard(image);
        }

        return new CaptureResult
        {
            IsCanceled = false,
            SelectedRegionVirtualPixels = selection.RegionVirtualPixels,
            Image = image,
            Error = CaptureError.None
        };
    }

    private static void TryCopyToClipboard(BitmapSource image)
    {
        try
        {
            if (Application.Current?.Dispatcher is { } dispatcher)
            {
                dispatcher.Invoke(() => Clipboard.SetImage(image));
                return;
            }

            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                Clipboard.SetImage(image);
            }
        }
        catch
        {
            // Ignore clipboard contention and keep the capture result successful.
        }
    }
}
