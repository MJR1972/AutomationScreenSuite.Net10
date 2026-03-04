using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AutomationScreenCapture.Core.Capture;
using AutomationScreenCapture.Core.Export;
using AutomationScreenCapture.Core.Imaging;
using AutomationScreenCapture.Harness.Services;
using AutomationScreenCapture.Harness.Utilities;
using Microsoft.Win32;

namespace AutomationScreenCapture.Harness.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private const double MinZoom = 0.25;
    private const double MaxZoom = 4.0;
    private readonly IScreenCaptureService captureService;
    private readonly IWindowVisibilityService windowVisibilityService;
    private readonly ImageProcessingService imageProcessingService;
    private readonly ImageExportService imageExportService;
    private readonly DispatcherTimer estimateDebounceTimer;
    private CancellationTokenSource? captureCts;
    private CancellationTokenSource? processingCts;
    private CancellationTokenSource? estimateCts;
    private BitmapSource? originalImage;
    private BitmapSource? workingImage;
    private int imagePixelWidth;
    private int imagePixelHeight;
    private double imageDpiX = 96;
    private double imageDpiY = 96;
    private double imageWidthDip;
    private double imageHeightDip;
    private double previewExtentWidthDip;
    private double previewExtentHeightDip;
    private bool isBusy;
    private string busyText = "Idle";
    private string statusText = "Idle";
    private string imageInfoText = "No image loaded";
    private string estimatedSizeText = "Est: n/a";
    private string lastSavedPath = string.Empty;
    private long lastSavedBytes;
    private double zoomScale = 1.0;
    private bool hideDuringCapture = true;
    private bool includeCursor;
    private double rotateDegrees;
    private int jpegQuality = 90;
    private DenoiseStrength selectedDenoiseStrength = DenoiseStrength.Off;
    private double deskewMaxCorrectionDegrees = 45.0;
    private double deskewConfidenceThreshold = 0.15;
    private double deskewMinImprovementRatio = 0.08;
    private double deskewMinPeakRatio = 0.10;
    private double deskewStepDegrees = 0.5;
    private bool deskewForceApply;
    private readonly AsyncRelayCommand captureRegionCommand;
    private readonly RelayCommand fitCommand;
    private readonly AsyncRelayCommand grayscaleCommand;
    private readonly AsyncRelayCommand invertCommand;
    private readonly AsyncRelayCommand rotateLeft90Command;
    private readonly AsyncRelayCommand rotateRight90Command;
    private readonly AsyncRelayCommand rotateDegreesCommand;
    private readonly AsyncRelayCommand deskewCommand;
    private readonly AsyncRelayCommand denoiseCommand;
    private readonly RelayCommand resetToOriginalCommand;
    private readonly AsyncRelayCommand savePngCommand;
    private readonly AsyncRelayCommand saveJpegCommand;
    private readonly RelayCommand copyToClipboardCommand;

    public MainViewModel(IScreenCaptureService captureService, IWindowVisibilityService windowVisibilityService)
    {
        this.captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        this.windowVisibilityService = windowVisibilityService ?? throw new ArgumentNullException(nameof(windowVisibilityService));
        imageProcessingService = new ImageProcessingService();
        imageExportService = new ImageExportService();

        estimateDebounceTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(300)
        };
        estimateDebounceTimer.Tick += OnEstimateDebounceTick;

        captureRegionCommand = new AsyncRelayCommand(_ => CaptureRegionAsync(), _ => !IsBusy);
        fitCommand = new RelayCommand(FitToViewport, _ => HasImage);
        grayscaleCommand = new AsyncRelayCommand(_ => ApplyTransformAsync("Grayscale", source => imageProcessingService.ToGrayscale(source)), _ => CanRunImageCommands);
        invertCommand = new AsyncRelayCommand(_ => ApplyTransformAsync("Invert", source => imageProcessingService.Invert(source)), _ => CanRunImageCommands);
        rotateLeft90Command = new AsyncRelayCommand(_ => ApplyTransformAsync("Rotate Left 90", source => imageProcessingService.Rotate90Left(source)), _ => CanRunImageCommands);
        rotateRight90Command = new AsyncRelayCommand(_ => ApplyTransformAsync("Rotate Right 90", source => imageProcessingService.Rotate90Right(source)), _ => CanRunImageCommands);
        rotateDegreesCommand = new AsyncRelayCommand(_ => ApplyTransformAsync($"Rotate {RotateDegrees:0.##} deg", source => imageProcessingService.Rotate(source, RotateDegrees)), _ => CanRunImageCommands && IsRotateDegreesSupported);
        deskewCommand = new AsyncRelayCommand(_ => ApplyDeskewAsync(), _ => CanRunImageCommands);
        denoiseCommand = new AsyncRelayCommand(_ => ApplyDenoiseAsync(), _ => CanRunImageCommands);
        resetToOriginalCommand = new RelayCommand(_ => ResetToOriginal(), _ => OriginalImage is not null && !IsBusy);
        savePngCommand = new AsyncRelayCommand(_ => SaveAsync(ImageExportFormat.Png), _ => CanRunExportCommands);
        saveJpegCommand = new AsyncRelayCommand(_ => SaveAsync(ImageExportFormat.Jpeg), _ => CanRunExportCommands);
        copyToClipboardCommand = new RelayCommand(_ => CopyWorkingImageToClipboard(), _ => HasImage && !IsBusy);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public BitmapSource? OriginalImage
    {
        get => originalImage;
        set => SetProperty(ref originalImage, value);
    }

    public BitmapSource? WorkingImage
    {
        get => workingImage;
        set
        {
            if (!SetProperty(ref workingImage, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasImage));
            UpdateImageMetrics(value);
            ScheduleEstimatedSizeRefresh();
            RaiseCanExecuteChanged();
        }
    }

    public bool HasImage => WorkingImage is not null;

    public bool CanRunImageCommands => HasImage && !IsBusy;

    public bool CanRunExportCommands => HasImage && !IsBusy;

    public int ImagePixelWidth
    {
        get => imagePixelWidth;
        private set => SetProperty(ref imagePixelWidth, value);
    }

    public int ImagePixelHeight
    {
        get => imagePixelHeight;
        private set => SetProperty(ref imagePixelHeight, value);
    }

    public double ImageDpiX
    {
        get => imageDpiX;
        private set => SetProperty(ref imageDpiX, value);
    }

    public double ImageDpiY
    {
        get => imageDpiY;
        private set => SetProperty(ref imageDpiY, value);
    }

    public double ImageWidthDip
    {
        get => imageWidthDip;
        private set => SetProperty(ref imageWidthDip, value);
    }

    public double ImageHeightDip
    {
        get => imageHeightDip;
        private set => SetProperty(ref imageHeightDip, value);
    }

    public double PreviewExtentWidthDip
    {
        get => previewExtentWidthDip;
        private set => SetProperty(ref previewExtentWidthDip, value);
    }

    public double PreviewExtentHeightDip
    {
        get => previewExtentHeightDip;
        private set => SetProperty(ref previewExtentHeightDip, value);
    }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanRunImageCommands));
                OnPropertyChanged(nameof(CanRunExportCommands));
                RaiseCanExecuteChanged();
            }
        }
    }

    public string BusyText
    {
        get => busyText;
        private set => SetProperty(ref busyText, value);
    }

    public string StatusText
    {
        get => statusText;
        private set => SetProperty(ref statusText, value);
    }

    public string ImageInfoText
    {
        get => imageInfoText;
        private set => SetProperty(ref imageInfoText, value);
    }

    public string EstimatedSizeText
    {
        get => estimatedSizeText;
        private set => SetProperty(ref estimatedSizeText, value);
    }

    public string LastSavedPath
    {
        get => lastSavedPath;
        private set => SetProperty(ref lastSavedPath, value);
    }

    public long LastSavedBytes
    {
        get => lastSavedBytes;
        private set => SetProperty(ref lastSavedBytes, value);
    }

    public string LastSavedText =>
        LastSavedBytes > 0
            ? $"Saved: {LastSavedPath} ({FormatSize(LastSavedBytes)})"
            : "Saved: none";

    public double ZoomScale
    {
        get => zoomScale;
        set
        {
            if (SetProperty(ref zoomScale, Math.Clamp(value, MinZoom, MaxZoom)))
            {
                OnPropertyChanged(nameof(ZoomPercentText));
                UpdatePreviewExtent();
            }
        }
    }

    public string ZoomPercentText => $"{ZoomScale * 100:0}%";

    public bool HideDuringCapture
    {
        get => hideDuringCapture;
        set => SetProperty(ref hideDuringCapture, value);
    }

    public bool IncludeCursor
    {
        get => includeCursor;
        set => SetProperty(ref includeCursor, value);
    }

    public double RotateDegrees
    {
        get => rotateDegrees;
        set => SetProperty(ref rotateDegrees, value);
    }

    public bool IsRotateDegreesSupported => true;

    public int JpegQuality
    {
        get => jpegQuality;
        set
        {
            if (SetProperty(ref jpegQuality, Math.Clamp(value, 50, 100)))
            {
                ScheduleEstimatedSizeRefresh();
            }
        }
    }

    public IReadOnlyList<DenoiseStrength> DenoiseStrengthOptions { get; } = Enum.GetValues<DenoiseStrength>();

    public DenoiseStrength SelectedDenoiseStrength
    {
        get => selectedDenoiseStrength;
        set => SetProperty(ref selectedDenoiseStrength, value);
    }

    public double DeskewMaxCorrectionDegrees
    {
        get => deskewMaxCorrectionDegrees;
        set => SetProperty(ref deskewMaxCorrectionDegrees, Math.Clamp(value, 1, 45));
    }

    public double DeskewConfidenceThreshold
    {
        get => deskewConfidenceThreshold;
        set => SetProperty(ref deskewConfidenceThreshold, Math.Clamp(value, 0, 1));
    }

    public bool DeskewForceApply
    {
        get => deskewForceApply;
        set => SetProperty(ref deskewForceApply, value);
    }

    public double DeskewMinImprovementRatio
    {
        get => deskewMinImprovementRatio;
        set => SetProperty(ref deskewMinImprovementRatio, Math.Clamp(value, 0, 1));
    }

    public double DeskewMinPeakRatio
    {
        get => deskewMinPeakRatio;
        set => SetProperty(ref deskewMinPeakRatio, Math.Clamp(value, 0, 1));
    }

    public double DeskewStepDegrees
    {
        get => deskewStepDegrees;
        set => SetProperty(ref deskewStepDegrees, Math.Clamp(value, 0.5, 2));
    }

    public ICommand CaptureRegionCommand => captureRegionCommand;

    public ICommand FitCommand => fitCommand;

    public ICommand GrayscaleCommand => grayscaleCommand;

    public ICommand InvertCommand => invertCommand;

    public ICommand RotateLeft90Command => rotateLeft90Command;

    public ICommand RotateRight90Command => rotateRight90Command;

    public ICommand RotateDegreesCommand => rotateDegreesCommand;

    public ICommand DeskewCommand => deskewCommand;

    public ICommand DenoiseCommand => denoiseCommand;

    public ICommand ResetToOriginalCommand => resetToOriginalCommand;

    public ICommand SavePngCommand => savePngCommand;

    public ICommand SaveJpegCommand => saveJpegCommand;

    public ICommand CopyToClipboardCommand => copyToClipboardCommand;

    public void Dispose()
    {
        estimateDebounceTimer.Stop();
        estimateDebounceTimer.Tick -= OnEstimateDebounceTick;
        captureCts?.Cancel();
        captureCts?.Dispose();
        processingCts?.Cancel();
        processingCts?.Dispose();
        estimateCts?.Cancel();
        estimateCts?.Dispose();
    }

    private async Task CaptureRegionAsync()
    {
        captureCts?.Cancel();
        captureCts?.Dispose();
        captureCts = new CancellationTokenSource();

        try
        {
            SetBusy(true, "Capturing...");
            StatusText = "Capture requested...";

            var options = new CaptureOptions
            {
                IncludeCursor = IncludeCursor,
                CopyToClipboard = false
            };

            var result = await windowVisibilityService.HideMainWindowWhileAsync(
                () => captureService.CaptureRegionAsync(options, captureCts.Token),
                HideDuringCapture);

            if (result.IsCanceled || result.Error == CaptureError.UserCanceled || result.Image is null)
            {
                StatusText = "Capture cancelled.";
                return;
            }

            if (result.Error != CaptureError.None)
            {
                StatusText = $"Capture failed: {result.ErrorMessage ?? result.Error.ToString()}";
                return;
            }

            var captured = EnsureFrozen(result.Image);
            OriginalImage = captured;
            WorkingImage = captured;
            StatusText = $"Captured {captured.PixelWidth}x{captured.PixelHeight}.";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Capture cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = $"Capture failed: {ex.Message}";
        }
        finally
        {
            SetBusy(false, "Idle");
        }
    }

    private async Task ApplyTransformAsync(string label, Func<BitmapSource, BitmapSource> transform)
    {
        if (WorkingImage is null)
        {
            return;
        }

        var source = EnsureFrozen(WorkingImage);
        processingCts?.Cancel();
        processingCts?.Dispose();
        processingCts = new CancellationTokenSource();
        var token = processingCts.Token;

        try
        {
            SetBusy(true, $"Processing {label}...");
            StatusText = "Processing...";

            var transformed = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var image = transform(source);
                token.ThrowIfCancellationRequested();
                return EnsureFrozen(image);
            }, token);

            WorkingImage = transformed;
            StatusText = $"Applied {label}.";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Processing cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = $"Processing failed: {ex.Message}";
        }
        finally
        {
            SetBusy(false, "Idle");
        }
    }

    private async Task ApplyDeskewAsync()
    {
        if (WorkingImage is null)
        {
            return;
        }

        var source = EnsureFrozen(WorkingImage);
        processingCts?.Cancel();
        processingCts?.Dispose();
        processingCts = new CancellationTokenSource();
        var token = processingCts.Token;

        try
        {
            SetBusy(true, "Deskewing...");
            StatusText = "Processing...";

            var result = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                return imageProcessingService.Deskew(source, new DeskewOptions
                {
                    MaxCorrectionDegrees = DeskewMaxCorrectionDegrees,
                    ConfidenceThreshold = DeskewConfidenceThreshold,
                    MinImprovementRatio = DeskewMinImprovementRatio,
                    MinPeakRatio = DeskewMinPeakRatio,
                    AngleSearchStepDegrees = DeskewStepDegrees,
                    ForceApply = DeskewForceApply
                });
            }, token);

            if (!result.Applied)
            {
                StatusText = $"Deskew: Best={result.BestAngleDegrees:0.##}deg, Conf={result.Confidence:0.00}, Imp={result.ImprovementRatio:0.00}, Peak={result.PeakRatio:0.00}, Thresh={result.ThresholdUsed:0.00} (Not applied: {result.Reason ?? "No reason"})";
                return;
            }

            WorkingImage = EnsureFrozen(result.Image);
            StatusText = $"Deskew: Best={result.BestAngleDegrees:0.##}deg, Conf={result.Confidence:0.00}, Imp={result.ImprovementRatio:0.00}, Peak={result.PeakRatio:0.00}, Thresh={result.ThresholdUsed:0.00} (Applied)";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Processing cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = $"Deskew failed: {ex.Message}";
        }
        finally
        {
            SetBusy(false, "Idle");
        }
    }

    private Task ApplyDenoiseAsync()
    {
        var strength = SelectedDenoiseStrength;
        if (strength == DenoiseStrength.Off)
        {
            StatusText = "Denoise Off: no changes applied.";
            return Task.CompletedTask;
        }

        return ApplyTransformAsync($"Denoise ({strength})", source => imageProcessingService.Denoise(source, strength));
    }

    private void ResetToOriginal()
    {
        if (OriginalImage is null || IsBusy)
        {
            return;
        }

        WorkingImage = EnsureFrozen(OriginalImage);
        StatusText = "Reset to original image.";
    }

    private async Task SaveAsync(ImageExportFormat format)
    {
        if (WorkingImage is null || IsBusy)
        {
            return;
        }

        var extension = format == ImageExportFormat.Png ? "png" : "jpg";
        var filter = format == ImageExportFormat.Png
            ? "PNG Image (*.png)|*.png"
            : "JPEG Image (*.jpg;*.jpeg)|*.jpg;*.jpeg";

        var dialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = $".{extension}",
            Filter = filter,
            FileName = $"Capture.{extension}"
        };

        if (dialog.ShowDialog() != true)
        {
            StatusText = "Save cancelled.";
            return;
        }

        var source = EnsureFrozen(WorkingImage);
        var options = new ImageExportOptions
        {
            Format = format,
            JpegQuality = JpegQuality
        };
        var path = dialog.FileName;

        processingCts?.Cancel();
        processingCts?.Dispose();
        processingCts = new CancellationTokenSource();
        var token = processingCts.Token;

        try
        {
            SetBusy(true, "Exporting...");
            StatusText = "Saving...";

            var bytes = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var encoded = imageExportService.Encode(source, options);
                token.ThrowIfCancellationRequested();
                File.WriteAllBytes(path, encoded);
                return new FileInfo(path).Length;
            }, token);

            LastSavedPath = path;
            LastSavedBytes = bytes;
            OnPropertyChanged(nameof(LastSavedText));

            StatusText = format == ImageExportFormat.Png
                ? $"Saved PNG: {FormatSize(bytes)}"
                : $"Saved JPEG (Q={JpegQuality}): {FormatSize(bytes)}";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Save cancelled.";
        }
        catch (Exception ex)
        {
            StatusText = $"Save failed: {ex.Message}";
        }
        finally
        {
            SetBusy(false, "Idle");
        }
    }

    private void FitToViewport(object? parameter)
    {
        if (parameter is not ScrollViewer scrollViewer || ImageWidthDip <= 0 || ImageHeightDip <= 0)
        {
            return;
        }

        var viewportWidth = scrollViewer.ViewportWidth > 0 ? scrollViewer.ViewportWidth : scrollViewer.ActualWidth;
        var viewportHeight = scrollViewer.ViewportHeight > 0 ? scrollViewer.ViewportHeight : scrollViewer.ActualHeight;
        if (viewportWidth <= 0 || viewportHeight <= 0)
        {
            return;
        }

        var fitScale = Math.Min(viewportWidth / ImageWidthDip, viewportHeight / ImageHeightDip);
        ZoomScale = Math.Clamp(fitScale, MinZoom, MaxZoom);
        scrollViewer.ScrollToHorizontalOffset(0);
        scrollViewer.ScrollToVerticalOffset(0);
    }

    private void CopyWorkingImageToClipboard()
    {
        if (WorkingImage is null)
        {
            StatusText = "No image to copy.";
            return;
        }

        try
        {
            Clipboard.SetImage(WorkingImage);
            StatusText = "Image copied to clipboard.";
        }
        catch (Exception ex)
        {
            StatusText = $"Clipboard copy failed: {ex.Message}";
        }
    }

    private void UpdateImageMetrics(BitmapSource? image)
    {
        if (image is null)
        {
            ImagePixelWidth = 0;
            ImagePixelHeight = 0;
            ImageDpiX = 96;
            ImageDpiY = 96;
            ImageWidthDip = 0;
            ImageHeightDip = 0;
            PreviewExtentWidthDip = 0;
            PreviewExtentHeightDip = 0;
            ImageInfoText = "No image loaded";
            return;
        }

        ImagePixelWidth = image.PixelWidth;
        ImagePixelHeight = image.PixelHeight;
        ImageDpiX = image.DpiX > 0 ? image.DpiX : 96;
        ImageDpiY = image.DpiY > 0 ? image.DpiY : 96;
        ImageWidthDip = ImagePixelWidth * (96.0 / ImageDpiX);
        ImageHeightDip = ImagePixelHeight * (96.0 / ImageDpiY);
        UpdatePreviewExtent();
        ImageInfoText = $"Image: {ImagePixelWidth}x{ImagePixelHeight} | DPI: {ImageDpiX:0.#}x{ImageDpiY:0.#}";
    }

    private void UpdatePreviewExtent()
    {
        PreviewExtentWidthDip = Math.Max(ImageWidthDip, ImageWidthDip * ZoomScale);
        PreviewExtentHeightDip = Math.Max(ImageHeightDip, ImageHeightDip * ZoomScale);
    }

    private void ScheduleEstimatedSizeRefresh()
    {
        estimateDebounceTimer.Stop();
        estimateCts?.Cancel();
        estimateCts?.Dispose();
        estimateCts = null;

        if (WorkingImage is null)
        {
            EstimatedSizeText = "Est: n/a";
            return;
        }

        EstimatedSizeText = "Est: computing...";
        estimateDebounceTimer.Start();
    }

    private async void OnEstimateDebounceTick(object? sender, EventArgs e)
    {
        estimateDebounceTimer.Stop();
        await EstimateSizeAsync();
    }

    private async Task EstimateSizeAsync()
    {
        if (WorkingImage is null)
        {
            EstimatedSizeText = "Est: n/a";
            return;
        }

        estimateCts?.Cancel();
        estimateCts?.Dispose();
        estimateCts = new CancellationTokenSource();
        var token = estimateCts.Token;
        var source = EnsureFrozen(WorkingImage);
        var options = new ImageExportOptions
        {
            Format = ImageExportFormat.Jpeg,
            JpegQuality = JpegQuality
        };

        try
        {
            var bytes = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                return imageExportService.GetEncodedSizeBytes(source, options);
            }, token);

            EstimatedSizeText = $"Est (JPEG Q={JpegQuality}): {FormatSize(bytes)}";
        }
        catch (OperationCanceledException)
        {
            // Ignore stale estimation results.
        }
        catch
        {
            EstimatedSizeText = "Est: unavailable";
        }
    }

    private void SetBusy(bool value, string text)
    {
        IsBusy = value;
        BusyText = text;
    }

    private static BitmapSource EnsureFrozen(BitmapSource source)
    {
        if (source.IsFrozen)
        {
            return source;
        }

        var clone = source.Clone();
        if (clone.CanFreeze)
        {
            clone.Freeze();
        }

        return clone;
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        var kb = bytes / 1024.0;
        if (kb < 1024)
        {
            return $"{kb:F1} KB";
        }

        var mb = kb / 1024.0;
        return $"{mb:F2} MB";
    }

    private void RaiseCanExecuteChanged()
    {
        captureRegionCommand.RaiseCanExecuteChanged();
        fitCommand.RaiseCanExecuteChanged();
        grayscaleCommand.RaiseCanExecuteChanged();
        invertCommand.RaiseCanExecuteChanged();
        rotateLeft90Command.RaiseCanExecuteChanged();
        rotateRight90Command.RaiseCanExecuteChanged();
        rotateDegreesCommand.RaiseCanExecuteChanged();
        deskewCommand.RaiseCanExecuteChanged();
        denoiseCommand.RaiseCanExecuteChanged();
        resetToOriginalCommand.RaiseCanExecuteChanged();
        savePngCommand.RaiseCanExecuteChanged();
        saveJpegCommand.RaiseCanExecuteChanged();
        copyToClipboardCommand.RaiseCanExecuteChanged();
    }

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
