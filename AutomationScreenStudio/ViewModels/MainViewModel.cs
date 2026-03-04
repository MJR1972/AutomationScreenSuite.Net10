//------------------------------------------------------------------------------
// File: MainViewModel.cs
// Responsibility:
//   Application-level state and command orchestration for capture, image actions,
//   markup operations, undo/redo, and export.
// Key class:
//   MainViewModel
// Workflow fit:
//   MainWindow bindings -> MainViewModel commands -> Core/Overlay services -> UI state.
//------------------------------------------------------------------------------

using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
using AutomationScreenCapture.Core.Capture;
using AutomationScreenCapture.Core.Export;
using AutomationScreenCapture.Core.Export.MarkupDtos;
using AutomationScreenCapture.Core.Imaging;
using AutomationScreenStudio.Services;
using AutomationScreenStudio.UndoRedo;
using AutomationScreenStudio.Utilities;
using Microsoft.Win32;

namespace AutomationScreenStudio.ViewModels;

/// <summary>
/// Coordinates the primary Studio workflows and exposes bindable state/commands for the shell UI.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IScreenCaptureService captureService;
    private readonly IWindowVisibilityService windowVisibilityService;
    private readonly ImageProcessingService imageProcessingService;
    private readonly ImageExportService imageExportService;
    private readonly CompositeRenderService compositeRenderService;
    private readonly AsyncJobRunner jobRunner = new();
    private readonly DispatcherTimer estimateDebounceTimer;
    private readonly AsyncRelayCommand captureRegionCommand;
    private readonly AsyncRelayCommand applyGrayscaleCommand;
    private readonly AsyncRelayCommand applyInvertCommand;
    private readonly AsyncRelayCommand rotateLeft90Command;
    private readonly AsyncRelayCommand rotateRight90Command;
    private readonly AsyncRelayCommand deskewCommand;
    private readonly AsyncRelayCommand setDenoiseStrengthCommand;
    private readonly AsyncRelayCommand saveCommand;
    private readonly RelayCommand clearMarkupsCommand;
    private readonly RelayCommand deleteSelectedCommand;
    private readonly RelayCommand resetImageCommand;
    private readonly RelayCommand undoCommand;
    private readonly RelayCommand redoCommand;
    private readonly RelayCommand toggleMarkupsVisibilityCommand;
    private readonly UndoManager undoManager;
    private BitmapSource? originalImage;
    private BitmapSource? workingImage;
    private string statusText = "Ready";
    private string imageInfoText = "No image loaded";
    private ImageExportFormat selectedExportFormat = ImageExportFormat.Png;
    private int jpegQuality = 85;
    private bool areMarkupsVisible = true;
    private bool syncingStrokeOption;
    private double currentStrokeThickness = 2.0;
    private Color currentStrokeColor = Colors.Red;
    private double currentCornerRadiusPx = 20.0;
    private StrokeColorOption selectedStrokeColorOption = StrokeColorOption.Red;

    /// <summary>
    /// Creates a new workflow coordinator with capture, processing, export, and undo dependencies.
    /// </summary>
    public MainViewModel(
        IScreenCaptureService captureService,
        IWindowVisibilityService windowVisibilityService,
        ImageProcessingService imageProcessingService,
        ImageExportService imageExportService,
        CompositeRenderService compositeRenderService,
        UndoManager undoManager)
    {
        this.captureService = captureService ?? throw new ArgumentNullException(nameof(captureService));
        this.windowVisibilityService = windowVisibilityService ?? throw new ArgumentNullException(nameof(windowVisibilityService));
        this.imageProcessingService = imageProcessingService ?? throw new ArgumentNullException(nameof(imageProcessingService));
        this.imageExportService = imageExportService ?? throw new ArgumentNullException(nameof(imageExportService));
        this.compositeRenderService = compositeRenderService ?? throw new ArgumentNullException(nameof(compositeRenderService));
        this.undoManager = undoManager ?? throw new ArgumentNullException(nameof(undoManager));

        this.undoManager.PropertyChanged += OnUndoManagerPropertyChanged;
        jobRunner.PropertyChanged += OnJobRunnerPropertyChanged;
        estimateDebounceTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(300)
        };
        estimateDebounceTimer.Tick += OnEstimateDebounceTick;

        captureRegionCommand = new AsyncRelayCommand(_ => CaptureRegionAsync(), _ => !IsBusy);
        applyGrayscaleCommand = new AsyncRelayCommand(_ => ApplyTransformAsync("Grayscale", static (svc, img) => svc.ToGrayscale(img)), _ => CanRunImageAction());
        applyInvertCommand = new AsyncRelayCommand(_ => ApplyTransformAsync("Invert", static (svc, img) => svc.Invert(img)), _ => CanRunImageAction());
        rotateLeft90Command = new AsyncRelayCommand(_ => ApplyTransformAsync("Rotate Left 90", static (svc, img) => svc.Rotate90Left(img), rotateLeft: true), _ => CanRunImageAction());
        rotateRight90Command = new AsyncRelayCommand(_ => ApplyTransformAsync("Rotate Right 90", static (svc, img) => svc.Rotate90Right(img), rotateRight: true), _ => CanRunImageAction());
        deskewCommand = new AsyncRelayCommand(_ => ApplyDeskewAsync(), _ => CanRunImageAction());
        setDenoiseStrengthCommand = new AsyncRelayCommand(ApplyDenoiseAsync, _ => CanRunImageAction());
        saveCommand = new AsyncRelayCommand(_ => SaveAsync(), _ => HasImage && !IsBusy);

        clearMarkupsCommand = new RelayCommand(_ => ClearMarkups(), _ => HasImage && !IsBusy);
        deleteSelectedCommand = new RelayCommand(_ => DeleteSelected(), _ => HasImage && !IsBusy);
        resetImageCommand = new RelayCommand(_ => ResetImage(), _ => OriginalImage is not null && !IsBusy);
        undoCommand = new RelayCommand(_ => Undo(), _ => !IsBusy && undoManager.CanUndo);
        redoCommand = new RelayCommand(_ => Redo(), _ => !IsBusy && undoManager.CanRedo);
        toggleMarkupsVisibilityCommand = new RelayCommand(_ => AreMarkupsVisible = !AreMarkupsVisible, _ => true);

        ExportFormats = Enum.GetValues<ImageExportFormat>();
        JpegQualityOptions = [60, 75, 85, 95];
        StrokeColorOptions =
        [
            StrokeColorOption.Red,
            StrokeColorOption.DeepSkyBlue,
            StrokeColorOption.LimeGreen,
            StrokeColorOption.Gold,
            StrokeColorOption.White,
            StrokeColorOption.Black
        ];
    }

    /// <summary>
    /// Raised when a public property changes.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Raised when the editor should clear all markups.
    /// </summary>
    public event EventHandler? ClearMarkupsRequested;

    /// <summary>
    /// Raised when the editor should delete the currently selected markup.
    /// </summary>
    public event EventHandler? DeleteSelectedRequested;

    public Func<IReadOnlyList<MarkupDtoBase>>? ExportMarkupSnapshotProvider { get; set; }

    public Func<IReadOnlyList<MarkupSnapshotEntry>>? MarkupSnapshotProvider { get; set; }

    public Action<int, int>? RotateMarkupsLeftAction { get; set; }

    public Action<int, int>? RotateMarkupsRightAction { get; set; }

    public Action? CancelMarkupInteractionAction { get; set; }

    public BitmapSource? OriginalImage
    {
        get => originalImage;
        set
        {
            if (SetProperty(ref originalImage, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public BitmapSource? WorkingImage
    {
        get => workingImage;
        set
        {
            if (SetProperty(ref workingImage, value))
            {
                OnPropertyChanged(nameof(HasImage));
                ScheduleEstimate();
                CommandManager.InvalidateRequerySuggested();
                RaiseCommandCanExecuteChanged();
            }
        }
    }

    public bool HasImage => WorkingImage is not null;

    public bool IsBusy => jobRunner.IsBusy;

    public string BusyText => jobRunner.BusyText;

    public string StatusText
    {
        get => statusText;
        set => SetProperty(ref statusText, value);
    }

    public string ImageInfoText
    {
        get => imageInfoText;
        set => SetProperty(ref imageInfoText, value);
    }

    public ImageExportFormat SelectedExportFormat
    {
        get => selectedExportFormat;
        set
        {
            if (SetProperty(ref selectedExportFormat, value))
            {
                OnPropertyChanged(nameof(IsJpegSelected));
                ScheduleEstimate();
            }
        }
    }

    public bool IsJpegSelected => SelectedExportFormat == ImageExportFormat.Jpeg;

    public int JpegQuality
    {
        get => jpegQuality;
        set
        {
            if (SetProperty(ref jpegQuality, value))
            {
                ScheduleEstimate();
            }
        }
    }

    public bool AreMarkupsVisible
    {
        get => areMarkupsVisible;
        set => SetProperty(ref areMarkupsVisible, value);
    }

    public double CurrentStrokeThickness
    {
        get => currentStrokeThickness;
        set => SetProperty(ref currentStrokeThickness, Math.Max(1.0, value));
    }

    public Color CurrentStrokeColor
    {
        get => currentStrokeColor;
        set
        {
            if (SetProperty(ref currentStrokeColor, value))
            {
                if (syncingStrokeOption)
                {
                    return;
                }

                syncingStrokeOption = true;
                var match = StrokeColorOptions.FirstOrDefault(c => c.Color == value);
                if (match is not null)
                {
                    SelectedStrokeColorOption = match;
                }

                syncingStrokeOption = false;
            }
        }
    }

    public double CurrentCornerRadiusPx
    {
        get => currentCornerRadiusPx;
        set => SetProperty(ref currentCornerRadiusPx, Math.Max(0, value));
    }

    public IReadOnlyList<StrokeColorOption> StrokeColorOptions { get; }

    public StrokeColorOption SelectedStrokeColorOption
    {
        get => selectedStrokeColorOption;
        set
        {
            if (SetProperty(ref selectedStrokeColorOption, value))
            {
                if (!syncingStrokeOption)
                {
                    CurrentStrokeColor = value.Color;
                }
            }
        }
    }

    public string UndoMenuText => undoManager.NextUndoName is { Length: > 0 } name ? $"_Undo {name}" : "_Undo";

    public string RedoMenuText => undoManager.NextRedoName is { Length: > 0 } name ? $"_Redo {name}" : "_Redo";

    public IReadOnlyList<ImageExportFormat> ExportFormats { get; }

    public IReadOnlyList<int> JpegQualityOptions { get; }

    public ICommand CaptureRegionCommand => captureRegionCommand;

    public ICommand SaveCommand => saveCommand;

    public ICommand ClearMarkupsCommand => clearMarkupsCommand;

    public ICommand DeleteSelectedCommand => deleteSelectedCommand;

    public ICommand ApplyGrayscaleCommand => applyGrayscaleCommand;

    public ICommand ApplyInvertCommand => applyInvertCommand;

    public ICommand RotateLeft90Command => rotateLeft90Command;

    public ICommand RotateRight90Command => rotateRight90Command;

    public ICommand DeskewCommand => deskewCommand;

    public ICommand SetDenoiseStrengthCommand => setDenoiseStrengthCommand;

    public ICommand ResetImageCommand => resetImageCommand;

    public ICommand UndoCommand => undoCommand;

    public ICommand RedoCommand => redoCommand;

    public ICommand ToggleMarkupsVisibilityCommand => toggleMarkupsVisibilityCommand;

    public void Dispose()
    {
        estimateDebounceTimer.Stop();
        estimateDebounceTimer.Tick -= OnEstimateDebounceTick;
        jobRunner.PropertyChanged -= OnJobRunnerPropertyChanged;
        undoManager.PropertyChanged -= OnUndoManagerPropertyChanged;
        jobRunner.Dispose();
    }

    private async Task CaptureRegionAsync()
    {
        StatusText = "Capture requested...";
        var result = await jobRunner.RunAsync(
            AsyncJobCategory.Processing,
            async _ => await windowVisibilityService.HideMainWindowWhileAsync(
                () => captureService.CaptureRegionAsync(new CaptureOptions())),
            affectsBusy: true,
            busyText: "Capturing...");

        if (result.Canceled)
        {
            StatusText = "Capture canceled.";
            return;
        }

        if (!result.Succeeded)
        {
            StatusText = $"Capture failed: {result.Exception?.Message ?? "Unknown error"}";
            return;
        }

        var capture = result.Value;
        if (capture is null || capture.IsCanceled || capture.Image is null)
        {
            StatusText = "Capture canceled.";
            return;
        }

        var image = CloneFrozen(capture.Image);
        OriginalImage = image;
        WorkingImage = image;
        RequestClearMarkups();
        undoManager.Clear();
        StatusText = $"Captured {image.PixelWidth}x{image.PixelHeight} pixels.";
    }

    private async Task ApplyTransformAsync(
        string label,
        Func<ImageProcessingService, BitmapSource, BitmapSource> transform,
        bool rotateLeft = false,
        bool rotateRight = false)
    {
        if (!CanRunImageAction() || WorkingImage is null)
        {
            return;
        }

        StatusText = "Processing...";
        var beforeImage = CloneFrozen(WorkingImage);
        var beforeMarkupSnapshots = GetMarkupSnapshots();

        var result = await jobRunner.RunAsync(
            AsyncJobCategory.Processing,
            ct => Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var transformed = transform(imageProcessingService, beforeImage);
                if (!transformed.IsFrozen && transformed.CanFreeze)
                {
                    transformed.Freeze();
                }

                return transformed;
            }, ct),
            affectsBusy: true,
            busyText: $"Processing {label}...");

        if (result.Canceled)
        {
            StatusText = "Processing canceled.";
            return;
        }

        if (!result.Succeeded || result.Value is null)
        {
            StatusText = $"Failed to apply {label}: {result.Exception?.Message ?? "Unknown error"}";
            return;
        }

        CancelMarkupInteractionAction?.Invoke();
        var afterImage = result.Value;
        WorkingImage = afterImage;

        if (rotateLeft)
        {
            RotateMarkupsLeftAction?.Invoke(beforeImage.PixelWidth, beforeImage.PixelHeight);
        }
        else if (rotateRight)
        {
            RotateMarkupsRightAction?.Invoke(beforeImage.PixelWidth, beforeImage.PixelHeight);
        }

        var afterMarkupSnapshots = GetMarkupSnapshots();
        undoManager.Execute(
            new ImageAction(
                label,
                SetWorkingImageFromUndo,
                beforeImage,
                afterImage,
                beforeMarkupSnapshots,
                afterMarkupSnapshots),
            alreadyExecuted: true);

        StatusText = $"Applied {label}.";
    }

    private async Task ApplyDeskewAsync()
    {
        if (!CanRunImageAction() || WorkingImage is null)
        {
            return;
        }

        StatusText = "Processing...";
        var beforeImage = CloneFrozen(WorkingImage);
        var beforeMarkupSnapshots = GetMarkupSnapshots();

        var result = await jobRunner.RunAsync(
            AsyncJobCategory.Processing,
            ct => Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                return imageProcessingService.Deskew(beforeImage, new DeskewOptions());
            }, ct),
            affectsBusy: true,
            busyText: "Deskewing...");

        if (result.Canceled)
        {
            StatusText = "Processing canceled.";
            return;
        }

        var deskew = result.Value;
        if (!result.Succeeded || deskew is null || deskew.Image is null)
        {
            StatusText = $"Failed to apply Deskew: {result.Exception?.Message ?? "Unknown error"}";
            return;
        }

        if (!deskew.Applied)
        {
            StatusText = string.IsNullOrWhiteSpace(deskew.Reason)
                ? "Deskew was not applied."
                : $"Deskew not applied: {deskew.Reason}";
            return;
        }

        CancelMarkupInteractionAction?.Invoke();
        var afterImage = deskew.Image;
        if (!afterImage.IsFrozen && afterImage.CanFreeze)
        {
            afterImage.Freeze();
        }

        WorkingImage = afterImage;
        var afterMarkupSnapshots = GetMarkupSnapshots();
        undoManager.Execute(
            new ImageAction(
                "Deskew",
                SetWorkingImageFromUndo,
                beforeImage,
                afterImage,
                beforeMarkupSnapshots,
                afterMarkupSnapshots),
            alreadyExecuted: true);

        StatusText = "Applied Deskew.";
    }

    private async Task ApplyDenoiseAsync(object? parameter)
    {
        if (!CanRunImageAction())
        {
            return;
        }

        if (!TryParseDenoiseStrength(parameter, out var strength))
        {
            StatusText = "Invalid denoise option.";
            return;
        }

        await ApplyTransformAsync($"Denoise ({strength})", (svc, img) => svc.Denoise(img, strength));
    }

    private void ResetImage()
    {
        if (OriginalImage is null || IsBusy)
        {
            return;
        }

        WorkingImage = CloneFrozen(OriginalImage);
        RequestClearMarkups();
        StatusText = "Reset to original image. Markups cleared.";
    }

    private async Task SaveAsync()
    {
        if (WorkingImage is null || IsBusy)
        {
            StatusText = "No image to save.";
            return;
        }

        var extension = SelectedExportFormat == ImageExportFormat.Png ? "png" : "jpg";
        var dialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = $".{extension}",
            Filter = "PNG Image (*.png)|*.png|JPEG Image (*.jpg;*.jpeg)|*.jpg;*.jpeg",
            FileName = $"Capture.{extension}"
        };

        if (dialog.ShowDialog() != true)
        {
            StatusText = "Save canceled.";
            return;
        }

        StatusText = "Processing...";

        var filePath = dialog.FileName;
        var source = CloneFrozen(WorkingImage);
        var markups = GetExportMarkupsSnapshot();
        var exportOptions = CreateExportOptions();

        var result = await jobRunner.RunAsync(
            AsyncJobCategory.Export,
            ct => Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var composite = compositeRenderService.RenderComposite(source, markups);
                var data = imageExportService.Encode(composite, exportOptions);
                ct.ThrowIfCancellationRequested();
                File.WriteAllBytes(filePath, data);
                return new FileInfo(filePath).Length;
            }, ct),
            affectsBusy: true,
            busyText: "Exporting...");

        if (result.Canceled)
        {
            StatusText = "Export canceled.";
            return;
        }

        if (!result.Succeeded)
        {
            StatusText = $"Save failed: {result.Exception?.Message ?? "Unknown error"}";
            return;
        }

        StatusText = $"Saved: {filePath} ({FormatSize(result.Value)}).";
        ScheduleEstimate();
    }

    private void ClearMarkups()
    {
        if (!HasImage || IsBusy)
        {
            StatusText = "No image loaded.";
            return;
        }

        RequestClearMarkups();
        StatusText = "Markups cleared.";
    }

    private void DeleteSelected()
    {
        if (!HasImage || IsBusy)
        {
            return;
        }

        DeleteSelectedRequested?.Invoke(this, EventArgs.Empty);
        StatusText = "Deleted selected markup.";
    }

    private void Undo()
    {
        if (IsBusy || !undoManager.CanUndo)
        {
            return;
        }

        CancelMarkupInteractionAction?.Invoke();
        undoManager.Undo();
        StatusText = "Undo completed.";
        ScheduleEstimate();
    }

    private void Redo()
    {
        if (IsBusy || !undoManager.CanRedo)
        {
            return;
        }

        CancelMarkupInteractionAction?.Invoke();
        undoManager.Redo();
        StatusText = "Redo completed.";
        ScheduleEstimate();
    }

    private void RequestClearMarkups() => ClearMarkupsRequested?.Invoke(this, EventArgs.Empty);

    private bool CanRunImageAction() => HasImage && !IsBusy;

    private void ScheduleEstimate()
    {
        jobRunner.Cancel(AsyncJobCategory.SizeEstimate);
        estimateDebounceTimer.Stop();

        if (WorkingImage is null)
        {
            ImageInfoText = "No image loaded";
            return;
        }

        ImageInfoText = $"Image: {WorkingImage.PixelWidth}x{WorkingImage.PixelHeight} | Est: computing...";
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
            return;
        }

        var width = WorkingImage.PixelWidth;
        var height = WorkingImage.PixelHeight;
        var source = CloneFrozen(WorkingImage);
        var markups = GetExportMarkupsSnapshot();
        var exportOptions = CreateExportOptions();

        var result = await jobRunner.RunAsync(
            AsyncJobCategory.SizeEstimate,
            ct => Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var composed = compositeRenderService.RenderComposite(source, markups);
                return imageExportService.GetEncodedSizeBytes(composed, exportOptions);
            }, ct),
            affectsBusy: false);

        if (result.Succeeded)
        {
            ImageInfoText = $"Image: {width}x{height} | Est: {FormatSize(result.Value)}";
        }
    }

    private IReadOnlyList<MarkupDtoBase> GetExportMarkupsSnapshot()
    {
        try
        {
            return ExportMarkupSnapshotProvider?.Invoke() ?? [];
        }
        catch
        {
            return [];
        }
    }

    private IReadOnlyList<MarkupSnapshotEntry> GetMarkupSnapshots()
    {
        try
        {
            return MarkupSnapshotProvider?.Invoke() ?? [];
        }
        catch
        {
            return [];
        }
    }

    private void SetWorkingImageFromUndo(BitmapSource image)
    {
        WorkingImage = CloneFrozen(image);
    }

    private ImageExportOptions CreateExportOptions() =>
        new()
        {
            Format = SelectedExportFormat,
            JpegQuality = JpegQuality,
            RemoveAlphaIfOpaque = true,
            ConvertToBgr24WhenPossible = true
        };

    private static BitmapSource CloneFrozen(BitmapSource source)
    {
        if (source.IsFrozen)
        {
            return source;
        }

        var clone = source.Clone();
        clone.Freeze();
        return clone;
    }

    private static bool TryParseDenoiseStrength(object? parameter, out DenoiseStrength strength)
    {
        switch (parameter)
        {
            case DenoiseStrength typed:
                strength = typed;
                return true;
            case string text when Enum.TryParse(text, ignoreCase: true, out DenoiseStrength parsed):
                strength = parsed;
                return true;
            default:
                strength = DenoiseStrength.Off;
                return false;
        }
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

    private void OnJobRunnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AsyncJobRunner.IsBusy) or nameof(AsyncJobRunner.BusyText))
        {
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(BusyText));
            RaiseCommandCanExecuteChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void OnUndoManagerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(UndoManager.CanUndo) or nameof(UndoManager.CanRedo) or nameof(UndoManager.NextUndoName) or nameof(UndoManager.NextRedoName))
        {
            OnPropertyChanged(nameof(UndoMenuText));
            OnPropertyChanged(nameof(RedoMenuText));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void RaiseCommandCanExecuteChanged()
    {
        captureRegionCommand.RaiseCanExecuteChanged();
        applyGrayscaleCommand.RaiseCanExecuteChanged();
        applyInvertCommand.RaiseCanExecuteChanged();
        rotateLeft90Command.RaiseCanExecuteChanged();
        rotateRight90Command.RaiseCanExecuteChanged();
        deskewCommand.RaiseCanExecuteChanged();
        setDenoiseStrengthCommand.RaiseCanExecuteChanged();
        saveCommand.RaiseCanExecuteChanged();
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

public sealed record StrokeColorOption(string Name, Color Color)
{
    public static StrokeColorOption Red { get; } = new("Red", Colors.Red);

    public static StrokeColorOption DeepSkyBlue { get; } = new("Blue", Colors.DeepSkyBlue);

    public static StrokeColorOption LimeGreen { get; } = new("Green", Colors.LimeGreen);

    public static StrokeColorOption Gold { get; } = new("Gold", Colors.Gold);

    public static StrokeColorOption White { get; } = new("White", Colors.White);

    public static StrokeColorOption Black { get; } = new("Black", Colors.Black);
}
