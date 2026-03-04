//------------------------------------------------------------------------------
// File: RegionSelectionWindow.xaml.cs
// Responsibility:
//   Implements full-virtual-desktop region selection UX and returns pixel-accurate
//   virtual screen coordinates for capture.
// Key class:
//   RegionSelectionWindow
// Workflow fit:
//   Overlay selector host shown during capture initiation before pixel capture occurs.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AutomationScreenCapture.Core.Capture;
using AutomationScreenCapture.Core.Interop;

namespace AutomationScreenCapture.Overlay.Views;

/// <summary>
/// Borderless overlay window used to collect a screen region selection across all monitors.
/// </summary>
public partial class RegionSelectionWindow : Window, IRegionSelectionHost
{
    private readonly CaptureOptions options;
    private TaskCompletionSource<RegionSelectionResult>? completionSource;
    private CancellationTokenRegistration cancellationRegistration;
    private bool isSelecting;
    private Point startScreenPx;
    private Point currentScreenPx;
    private Rect currentSelectionPx = Rect.Empty;
    private int virtualLeftPixels;
    private int virtualTopPixels;
    private int virtualWidthPixels;
    private int virtualHeightPixels;
    private double dpiScaleX = 1.0;
    private double dpiScaleY = 1.0;

    /// <summary>
    /// Creates a new selection overlay configured by the supplied capture options.
    /// </summary>
    public RegionSelectionWindow(CaptureOptions options)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));

        InitializeComponent();

        Cursor = Cursors.Cross;
        KeyDown += OnKeyDown;
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    /// <summary>
    /// Shows the overlay and asynchronously completes when selection is committed or canceled.
    /// </summary>
    public Task<RegionSelectionResult> ShowSelectionAsync(CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return Task.FromResult(new RegionSelectionResult
            {
                IsCanceled = true,
                RegionVirtualPixels = Int32Rect.Empty
            });
        }

        if (completionSource is not null)
        {
            throw new InvalidOperationException("RegionSelectionWindow can only be shown once.");
        }

        completionSource = new TaskCompletionSource<RegionSelectionResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        if (ct.CanBeCanceled)
        {
            cancellationRegistration = ct.Register(
                static state =>
                {
                    var window = (RegionSelectionWindow)state!;
                    _ = window.Dispatcher.BeginInvoke(() => window.CancelSelection());
                },
                this);
        }

        Show();
        Activate();
        Focus();
        Keyboard.Focus(this);

        return completionSource.Task;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        ApplyVirtualDesktopBounds();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Activate();
        Focus();
        Keyboard.Focus(this);
        _ = Dispatcher.BeginInvoke(() => ResetOverlayVisual(), DispatcherPriority.Loaded);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        cancellationRegistration.Dispose();

        completionSource?.TrySetResult(new RegionSelectionResult
        {
            IsCanceled = true,
            RegionVirtualPixels = Int32Rect.Empty
        });
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelSelection();
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        Keyboard.Focus(this);

        startScreenPx = GetClampedScreenPixelPoint(e);
        currentScreenPx = startScreenPx;
        currentSelectionPx = Rect.Empty;
        isSelecting = true;

        CaptureMouse();
        UpdateOverlayVisual(Rect.Empty);
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!isSelecting)
        {
            return;
        }

        currentScreenPx = GetClampedScreenPixelPoint(e);
        currentSelectionPx = BuildSelectionRectInPixels(startScreenPx, currentScreenPx);
        UpdateOverlayVisual(ConvertPixelRectToDip(currentSelectionPx));
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!isSelecting)
        {
            return;
        }

        currentScreenPx = GetClampedScreenPixelPoint(e);
        currentSelectionPx = BuildSelectionRectInPixels(startScreenPx, currentScreenPx);
        isSelecting = false;

        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        CompleteSelectionFromCurrentDrag();
        e.Handled = true;
    }

    private void ApplyVirtualDesktopBounds()
    {
        virtualLeftPixels = VirtualScreen.LeftPx;
        virtualTopPixels = VirtualScreen.TopPx;
        virtualWidthPixels = Math.Max(1, VirtualScreen.WidthPx);
        virtualHeightPixels = Math.Max(1, VirtualScreen.HeightPx);

        var dpi = VisualTreeHelper.GetDpi(this);
        dpiScaleX = IsFinitePositive(dpi.DpiScaleX) ? dpi.DpiScaleX : 1.0;
        dpiScaleY = IsFinitePositive(dpi.DpiScaleY) ? dpi.DpiScaleY : 1.0;

        WindowState = WindowState.Normal;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        Topmost = true;
        Left = 0;
        Top = 0;
        Width = 1;
        Height = 1;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            _ = VirtualScreen.PositionTopmostWindow(hwnd);
        }
    }

    private void CompleteSelectionFromCurrentDrag()
    {
        var selectionRect = currentSelectionPx == Rect.Empty
            ? BuildSelectionRectInPixels(startScreenPx, currentScreenPx)
            : currentSelectionPx;

        var width = Math.Max(0, (int)Math.Floor(selectionRect.Width));
        var height = Math.Max(0, (int)Math.Floor(selectionRect.Height));

        if ((width < 2 || height < 2) && options.TreatClickAsCancel)
        {
            CancelSelection();
            return;
        }

        if (!options.TreatClickAsCancel)
        {
            width = Math.Max(1, width);
            height = Math.Max(1, height);
        }

        if (width < 1 || height < 1)
        {
            CancelSelection();
            return;
        }

        CompleteSelection(new RegionSelectionResult
        {
            IsCanceled = false,
            RegionVirtualPixels = new Int32Rect(
                (int)Math.Floor(selectionRect.Left),
                (int)Math.Floor(selectionRect.Top),
                width,
                height)
        });
    }

    private Rect BuildSelectionRectInPixels(Point startPx, Point currentPx)
    {
        var minLeft = virtualLeftPixels;
        var minTop = virtualTopPixels;
        var maxRight = virtualLeftPixels + virtualWidthPixels;
        var maxBottom = virtualTopPixels + virtualHeightPixels;

        var left = Math.Max(Math.Min(startPx.X, currentPx.X), minLeft);
        var top = Math.Max(Math.Min(startPx.Y, currentPx.Y), minTop);
        var right = Math.Min(Math.Max(startPx.X, currentPx.X), maxRight);
        var bottom = Math.Min(Math.Max(startPx.Y, currentPx.Y), maxBottom);

        var width = Math.Max(0, right - left);
        var height = Math.Max(0, bottom - top);

        if (!options.TreatClickAsCancel)
        {
            width = Math.Max(1, width);
            height = Math.Max(1, height);

            if (left + width > maxRight)
            {
                left = maxRight - width;
            }

            if (top + height > maxBottom)
            {
                top = maxBottom - height;
            }

            left = Math.Max(left, minLeft);
            top = Math.Max(top, minTop);
        }

        return new Rect(left, top, width, height);
    }

    private Point GetClampedScreenPixelPoint(MouseEventArgs e)
    {
        var screenPoint = PointToScreen(e.GetPosition(this));

        var minLeft = virtualLeftPixels;
        var minTop = virtualTopPixels;
        var maxRight = virtualLeftPixels + virtualWidthPixels;
        var maxBottom = virtualTopPixels + virtualHeightPixels;

        var x = ClampFinite(Math.Floor(screenPoint.X), minLeft, maxRight);
        var y = ClampFinite(Math.Floor(screenPoint.Y), minTop, maxBottom);

        return new Point(x, y);
    }

    private Rect ConvertPixelRectToDip(Rect pixelRect)
    {
        if (pixelRect.IsEmpty || pixelRect.Width <= 0 || pixelRect.Height <= 0)
        {
            return Rect.Empty;
        }

        var topLeft = PointFromScreen(new Point(pixelRect.Left, pixelRect.Top));
        var bottomRight = PointFromScreen(new Point(pixelRect.Right, pixelRect.Bottom));

        var left = Math.Min(topLeft.X, bottomRight.X);
        var top = Math.Min(topLeft.Y, bottomRight.Y);
        var width = Math.Abs(bottomRight.X - topLeft.X);
        var height = Math.Abs(bottomRight.Y - topLeft.Y);

        return ClampRectToBounds(
            new Rect(
                SanitizeFinite(left),
                SanitizeFinite(top),
                Math.Max(0, SanitizeFinite(width)),
                Math.Max(0, SanitizeFinite(height))),
            GetOverlayWidthDip(),
            GetOverlayHeightDip());
    }

    private void CompleteSelection(RegionSelectionResult result)
    {
        if (completionSource?.TrySetResult(result) == true)
        {
            Close();
        }
    }

    private void CancelSelection()
    {
        CompleteSelection(new RegionSelectionResult
        {
            IsCanceled = true,
            RegionVirtualPixels = Int32Rect.Empty
        });
    }

    private void ResetOverlayVisual()
    {
        currentSelectionPx = Rect.Empty;

        var overlayWidth = GetOverlayWidthDip();
        var overlayHeight = GetOverlayHeightDip();

        RootCanvas.Width = overlayWidth;
        RootCanvas.Height = overlayHeight;

        SetShadeRect(TopShade, new Rect(0, 0, overlayWidth, overlayHeight), overlayWidth, overlayHeight);
        SetShadeRect(LeftShade, Rect.Empty, overlayWidth, overlayHeight);
        SetShadeRect(RightShade, Rect.Empty, overlayWidth, overlayHeight);
        SetShadeRect(BottomShade, Rect.Empty, overlayWidth, overlayHeight);

        SetElementPosition(SelectionBorder, 0, 0, 0, 0, overlayWidth, overlayHeight);
        SelectionBorder.Visibility = Visibility.Collapsed;
    }

    private void UpdateOverlayVisual(Rect selectionRectDip)
    {
        var overlayWidth = GetOverlayWidthDip();
        var overlayHeight = GetOverlayHeightDip();

        if (selectionRectDip.IsEmpty || selectionRectDip.Width <= 0 || selectionRectDip.Height <= 0)
        {
            SetShadeRect(TopShade, new Rect(0, 0, overlayWidth, overlayHeight), overlayWidth, overlayHeight);
            SetShadeRect(LeftShade, Rect.Empty, overlayWidth, overlayHeight);
            SetShadeRect(RightShade, Rect.Empty, overlayWidth, overlayHeight);
            SetShadeRect(BottomShade, Rect.Empty, overlayWidth, overlayHeight);
            SetElementPosition(SelectionBorder, 0, 0, 0, 0, overlayWidth, overlayHeight);
            SelectionBorder.Visibility = Visibility.Collapsed;
            return;
        }

        var clamped = ClampRectToBounds(selectionRectDip, overlayWidth, overlayHeight);

        SetShadeRect(TopShade, new Rect(0, 0, overlayWidth, clamped.Top), overlayWidth, overlayHeight);
        SetShadeRect(LeftShade, new Rect(0, clamped.Top, clamped.Left, clamped.Height), overlayWidth, overlayHeight);
        SetShadeRect(
            RightShade,
            new Rect(clamped.Right, clamped.Top, overlayWidth - clamped.Right, clamped.Height),
            overlayWidth,
            overlayHeight);
        SetShadeRect(
            BottomShade,
            new Rect(0, clamped.Bottom, overlayWidth, overlayHeight - clamped.Bottom),
            overlayWidth,
            overlayHeight);

        SetElementPosition(SelectionBorder, clamped.Left, clamped.Top, clamped.Width, clamped.Height, overlayWidth, overlayHeight);
        SelectionBorder.Visibility = Visibility.Visible;
    }

    private void SetShadeRect(FrameworkElement element, Rect rect, double overlayWidth, double overlayHeight)
    {
        var sanitized = ClampRectToBounds(rect, overlayWidth, overlayHeight);
        SetElementPosition(element, sanitized.Left, sanitized.Top, sanitized.Width, sanitized.Height, overlayWidth, overlayHeight);
    }

    private static void SetElementPosition(
        FrameworkElement element,
        double left,
        double top,
        double width,
        double height,
        double overlayWidth,
        double overlayHeight)
    {
        Canvas.SetLeft(element, ClampFinite(left, 0, overlayWidth));
        Canvas.SetTop(element, ClampFinite(top, 0, overlayHeight));
        element.Width = ClampFinite(width, 0, overlayWidth);
        element.Height = ClampFinite(height, 0, overlayHeight);
    }

    private static Rect ClampRectToBounds(Rect rect, double overlayWidth, double overlayHeight)
    {
        var safeOverlayWidth = Math.Max(0, SanitizeFinite(overlayWidth));
        var safeOverlayHeight = Math.Max(0, SanitizeFinite(overlayHeight));

        var left = ClampFinite(rect.Left, 0, safeOverlayWidth);
        var top = ClampFinite(rect.Top, 0, safeOverlayHeight);
        var right = ClampFinite(rect.Right, 0, safeOverlayWidth);
        var bottom = ClampFinite(rect.Bottom, 0, safeOverlayHeight);

        return new Rect(
            left,
            top,
            Math.Max(0, SanitizeFinite(right - left)),
            Math.Max(0, SanitizeFinite(bottom - top)));
    }

    private double GetOverlayWidthDip()
    {
        var actualWidth = SanitizeFinite(ActualWidth);
        if (actualWidth > 0)
        {
            return actualWidth;
        }

        var canvasWidth = SanitizeFinite(RootCanvas.Width);
        if (canvasWidth > 0)
        {
            return canvasWidth;
        }

        return Math.Max(1.0, SanitizeFinite(Width));
    }

    private double GetOverlayHeightDip()
    {
        var actualHeight = SanitizeFinite(ActualHeight);
        if (actualHeight > 0)
        {
            return actualHeight;
        }

        var canvasHeight = SanitizeFinite(RootCanvas.Height);
        if (canvasHeight > 0)
        {
            return canvasHeight;
        }

        return Math.Max(1.0, SanitizeFinite(Height));
    }

    private static bool IsFinitePositive(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value > 0;

    private static double SanitizeFinite(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : value;

    private static double ClampFinite(double value, double min, double max)
    {
        var safeMin = SanitizeFinite(min);
        var safeMax = Math.Max(safeMin, SanitizeFinite(max));
        var safeValue = SanitizeFinite(value);
        return Math.Clamp(safeValue, safeMin, safeMax);
    }
}
