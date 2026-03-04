//------------------------------------------------------------------------------
// File: EditorControl.xaml.cs
// Responsibility:
//   Hosts the zoomable editor surface, retained markup rendering, selection/editing
//   interactions, inline text editing, and style synchronization for markups.
// Key class:
//   EditorControl
// Workflow fit:
//   WorkingImage + markups -> viewport/renderer -> user interaction -> markup model updates.
//------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AutomationScreenStudio.Adorners;
using AutomationScreenStudio.Models.Markups;
using AutomationScreenStudio.Rendering;
using AutomationScreenStudio.UndoRedo;
using AutomationScreenStudio.Utilities;

namespace AutomationScreenStudio.Controls;

/// <summary>
/// Interactive editor surface used by Studio for image preview, markup interaction, and viewport control.
/// </summary>
public partial class EditorControl : UserControl, INotifyPropertyChanged
{
    //-------------------------------------------------------------------------
    // Dependency properties (bindable UI/editor state)
    //-------------------------------------------------------------------------
    public static readonly DependencyProperty SourceImageProperty =
        DependencyProperty.Register(
            nameof(SourceImage),
            typeof(BitmapSource),
            typeof(EditorControl),
            new PropertyMetadata(null, OnSourceImageChanged));

    public static readonly DependencyProperty ZoomProperty =
        DependencyProperty.Register(
            nameof(Zoom),
            typeof(double),
            typeof(EditorControl),
            new PropertyMetadata(1.0, OnZoomChanged, CoerceZoom));

    public static readonly DependencyProperty CurrentToolProperty =
        DependencyProperty.Register(
            nameof(CurrentTool),
            typeof(MarkupTool),
            typeof(EditorControl),
            new PropertyMetadata(MarkupTool.Select, OnCurrentToolChanged));

    public static readonly DependencyProperty DefaultBubbleStyleProperty =
        DependencyProperty.Register(
            nameof(DefaultBubbleStyle),
            typeof(BubbleStyle),
            typeof(EditorControl),
            new PropertyMetadata(BubbleStyle.Speech, OnDefaultBubbleStyleChanged));

    public static readonly DependencyProperty DefaultTailSideProperty =
        DependencyProperty.Register(
            nameof(DefaultTailSide),
            typeof(TailSide),
            typeof(EditorControl),
            new PropertyMetadata(TailSide.Left, OnDefaultTailSideChanged));

    public static readonly DependencyProperty IsBusyProperty =
        DependencyProperty.Register(
            nameof(IsBusy),
            typeof(bool),
            typeof(EditorControl),
            new PropertyMetadata(false));

    public static readonly DependencyProperty AreMarkupsVisibleProperty =
        DependencyProperty.Register(
            nameof(AreMarkupsVisible),
            typeof(bool),
            typeof(EditorControl),
            new PropertyMetadata(true, OnAreMarkupsVisibleChanged));

    public static readonly DependencyProperty CurrentStrokeThicknessProperty =
        DependencyProperty.Register(
            nameof(CurrentStrokeThickness),
            typeof(double),
            typeof(EditorControl),
            new PropertyMetadata(2.0, OnCurrentStrokeThicknessChanged));

    public static readonly DependencyProperty CurrentStrokeColorProperty =
        DependencyProperty.Register(
            nameof(CurrentStrokeColor),
            typeof(Color),
            typeof(EditorControl),
            new PropertyMetadata(Colors.Red, OnCurrentStrokeColorChanged));

    public static readonly DependencyProperty CurrentCornerRadiusPxProperty =
        DependencyProperty.Register(
            nameof(CurrentCornerRadiusPx),
            typeof(double),
            typeof(EditorControl),
            new PropertyMetadata(20.0, OnCurrentCornerRadiusPxChanged));

    public const double MinZoom = 0.25;
    public const double MaxZoom = 4.0;
    private const bool EnableDebugSeedMarkups = false;
    // TODO: Keep disabled in production; this is only for local interaction verification.

    private readonly MarkupInteractionState interactionState = new();
    private MarkupRenderer? markupRenderer;
    private SelectionAdorner? selectionAdorner;
    private MarkupBase? selectedMarkup;
    private MarkupBase? creatingMarkup;
    private TextMarkup? editingMarkup;
    private string? editOriginalText;
    private object? interactionStartSnapshot;
    private object? textEditStartSnapshot;
    private bool suppressSelectedBubbleUndo;
    private Point createStartPx;
    private bool isCreating;
    private bool isEditing;
    private readonly Stopwatch adornerRefreshStopwatch = Stopwatch.StartNew();
    private long lastAdornerRefreshTicks;
    private bool syncingStyle;

    //-------------------------------------------------------------------------
    // Public surface (bindings, commands, and editor actions)
    //-------------------------------------------------------------------------
    public EditorControl()
    {
        InitializeComponent();

        ZoomToFitCommand = new RelayCommand(_ => ZoomToFit(), _ => SourceImage is not null);
        Zoom100Command = new RelayCommand(_ => ZoomTo(1.0), _ => SourceImage is not null);
        Zoom200Command = new RelayCommand(_ => ZoomTo(2.0), _ => SourceImage is not null);

        ToolOptions = Enum.GetValues<MarkupTool>();
        BubbleStyleOptions = Enum.GetValues<BubbleStyle>();
        TailSideOptions = Enum.GetValues<TailSide>();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnEditorSizeChanged;
        PART_ScrollViewer.SizeChanged += OnScrollViewerSizeChanged;
        PART_ScrollViewer.ScrollChanged += OnScrollViewerScrollChanged;
    }

    /// <summary>
    /// Raised when an exposed editor property changes.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    public BitmapSource? SourceImage
    {
        get => (BitmapSource?)GetValue(SourceImageProperty);
        set => SetValue(SourceImageProperty, value);
    }

    public double Zoom
    {
        get => (double)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    public MarkupTool CurrentTool
    {
        get => (MarkupTool)GetValue(CurrentToolProperty);
        set => SetValue(CurrentToolProperty, value);
    }

    public ObservableCollection<MarkupBase> Markups { get; } = [];

    public IReadOnlyList<MarkupTool> ToolOptions { get; }

    public IReadOnlyList<BubbleStyle> BubbleStyleOptions { get; }

    public IReadOnlyList<TailSide> TailSideOptions { get; }

    public BubbleStyle DefaultBubbleStyle
    {
        get => (BubbleStyle)GetValue(DefaultBubbleStyleProperty);
        set => SetValue(DefaultBubbleStyleProperty, value);
    }

    public TailSide DefaultTailSide
    {
        get => (TailSide)GetValue(DefaultTailSideProperty);
        set => SetValue(DefaultTailSideProperty, value);
    }

    public string ZoomPercentText => $"{Zoom * 100:0}%";

    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    public bool AreMarkupsVisible
    {
        get => (bool)GetValue(AreMarkupsVisibleProperty);
        set => SetValue(AreMarkupsVisibleProperty, value);
    }

    public UndoManager? UndoManager { get; set; }

    public double CurrentStrokeThickness
    {
        get => (double)GetValue(CurrentStrokeThicknessProperty);
        set => SetValue(CurrentStrokeThicknessProperty, value);
    }

    public Color CurrentStrokeColor
    {
        get => (Color)GetValue(CurrentStrokeColorProperty);
        set => SetValue(CurrentStrokeColorProperty, value);
    }

    public double CurrentCornerRadiusPx
    {
        get => (double)GetValue(CurrentCornerRadiusPxProperty);
        set => SetValue(CurrentCornerRadiusPxProperty, value);
    }

    public ICommand ZoomToFitCommand { get; }

    public ICommand Zoom100Command { get; }

    public ICommand Zoom200Command { get; }

    /// <summary>
    /// Clears all markups and selection state from the editor.
    /// </summary>
    public void ClearMarkupsAndSelection()
    {
        CancelInlineEdit();
        CancelCreatingMarkup();
        EndInteraction();
        Markups.Clear();
        SelectMarkup(null);
    }

    /// <summary>
    /// Deletes the currently selected markup, recording undo when available.
    /// </summary>
    public void DeleteSelectedMarkup()
    {
        if (selectedMarkup is null)
        {
            return;
        }

        var markup = selectedMarkup;
        var index = Markups.IndexOf(markup);
        if (UndoManager is { IsReplaying: false } undo)
        {
            undo.Execute(new RemoveMarkupAction(Markups, markup, index, SelectMarkup));
        }
        else
        {
            Markups.Remove(markup);
            SelectMarkup(null);
        }
    }

    /// <summary>
    /// Cancels active drag/create interactions without mutating committed markups.
    /// </summary>
    public void CancelActiveInteraction()
    {
        EndInteraction();
        CancelCreatingMarkup();
    }

    /// <summary>
    /// Updates only the displayed working image while preserving the current markup collection.
    /// </summary>
    public void SetWorkingImage(BitmapSource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        CancelActiveInteraction();
        SourceImage = image;
    }

    /// <summary>
    /// Sets zoom to a target value and optionally keeps a viewer point anchored.
    /// </summary>
    public void ZoomTo(double zoom, Point? center = null)
    {
        if (SourceImage is null)
        {
            Zoom = CoerceZoomValue(zoom);
            return;
        }

        var targetZoom = CoerceZoomValue(zoom);
        if (Math.Abs(targetZoom - Zoom) < 0.0001)
        {
            return;
        }

        var scrollViewer = PART_ScrollViewer;
        var focusPoint = center ?? new Point(scrollViewer.ViewportWidth / 2.0, scrollViewer.ViewportHeight / 2.0);
        var imagePointBeforeZoom = ViewerToImageDip(focusPoint);

        Zoom = targetZoom;
        UpdateCanvasLayout();

        var offsetX = (imagePointBeforeZoom.X * targetZoom) + GetScaledRootOffsetX() - focusPoint.X;
        var offsetY = (imagePointBeforeZoom.Y * targetZoom) + GetScaledRootOffsetY() - focusPoint.Y;
        scrollViewer.ScrollToHorizontalOffset(Math.Max(0, offsetX));
        scrollViewer.ScrollToVerticalOffset(Math.Max(0, offsetY));
    }

    /// <summary>
    /// Adjusts zoom to fit the current image in the viewport.
    /// </summary>
    public void ZoomToFit(bool capAt100 = true)
    {
        if (SourceImage is null)
        {
            return;
        }

        var viewportWidth = PART_ScrollViewer.ViewportWidth;
        var viewportHeight = PART_ScrollViewer.ViewportHeight;
        var imageWidth = GetImageDipWidth();
        var imageHeight = GetImageDipHeight();

        if (viewportWidth <= 0 || viewportHeight <= 0 || imageWidth <= 0 || imageHeight <= 0)
        {
            return;
        }

        var fitZoom = Math.Min(viewportWidth / imageWidth, viewportHeight / imageHeight);
        if (capAt100)
        {
            fitZoom = Math.Min(1.0, fitZoom);
        }

        ZoomTo(fitZoom, new Point(viewportWidth / 2.0, viewportHeight / 2.0));
    }

    public Point ViewerToImagePixel(Point viewerPoint)
    {
        if (SourceImage is null)
        {
            return new Point(0, 0);
        }

        var imageDip = ViewerToImageDip(viewerPoint);
        return new Point(imageDip.X * GetPixelPerDipX(), imageDip.Y * GetPixelPerDipY());
    }

    public Point ImagePixelToViewer(Point imagePixel)
    {
        if (SourceImage is null)
        {
            return new Point(0, 0);
        }

        var imageDip = ImagePixelToImageDip(imagePixel);
        return new Point(
            (imageDip.X * Zoom) + GetScaledRootOffsetX() - PART_ScrollViewer.HorizontalOffset,
            (imageDip.Y * Zoom) + GetScaledRootOffsetY() - PART_ScrollViewer.VerticalOffset);
    }

    private static void OnSourceImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        var hadImage = e.OldValue is BitmapSource;
        control.CommitInlineEdit();
        control.CancelActiveInteraction();
        control.UpdateImageSurface();
        control.EnsureSeedMarkups();
        control.markupRenderer?.RedrawAll();
        CommandManager.InvalidateRequerySuggested();

        if (e.NewValue is not null && !hadImage)
        {
            _ = control.Dispatcher.BeginInvoke(() => control.ZoomToFit(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static object CoerceZoom(DependencyObject d, object baseValue) =>
        CoerceZoomValue((double)baseValue);

    private static void OnZoomChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        control.ApplyZoom();
        control.OnPropertyChanged(nameof(ZoomPercentText));
    }

    private static void OnAreMarkupsVisibleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        control.UpdateMarkupVisibility((bool)e.NewValue);
    }

    private static void OnCurrentStrokeThicknessChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        control.ApplySelectedStyleChange(
            "Stroke Thickness",
            m => m.StrokeThickness = Math.Max(1.0, (double)e.NewValue));
    }

    private static void OnCurrentStrokeColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        control.ApplySelectedStyleChange(
            "Stroke Color",
            m => m.StrokeColor = (Color)e.NewValue);
    }

    private static void OnCurrentCornerRadiusPxChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        if (control.selectedMarkup is not RoundedRectangleMarkup rounded || control.syncingStyle)
        {
            return;
        }

        var before = rounded.CreateSnapshot();
        rounded.CornerRadiusPx = Math.Max(0, (double)e.NewValue);
        control.RecordMarkupUpdateIfChanged(rounded, before, "Corner Radius");
    }

    //-------------------------------------------------------------------------
    // Lifecycle and viewport event handling
    //-------------------------------------------------------------------------

    private static void OnCurrentToolChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        if (control.IsBusy)
        {
            control.SetCurrentValue(CurrentToolProperty, e.OldValue);
            return;
        }

        control.CommitInlineEdit();
        control.CancelCreatingMarkup();
        control.EndInteraction();
    }

    private static void OnDefaultBubbleStyleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        if (control.selectedMarkup is BubbleMarkup bubble)
        {
            var before = bubble.CreateSnapshot();
            bubble.BubbleStyle = (BubbleStyle)e.NewValue;
            bubble.TailEnabled = bubble.BubbleStyle != BubbleStyle.Caption;

            if (!bubble.TailAnchorIsCustom && bubble.TailEnabled)
            {
                bubble.ResetTailAnchorToDefault();
            }

            if (!control.suppressSelectedBubbleUndo &&
                control.UndoManager is { IsReplaying: false } undo &&
                !bubble.SnapshotEquals(before))
            {
                undo.Execute(new UpdateMarkupAction(bubble, before, bubble.CreateSnapshot(), "Bubble Style"), alreadyExecuted: true);
            }
        }
    }

    private static void OnDefaultTailSideChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EditorControl)d;
        if (control.selectedMarkup is BubbleMarkup bubble)
        {
            var before = bubble.CreateSnapshot();
            bubble.TailSide = (TailSide)e.NewValue;

            if (!bubble.TailAnchorIsCustom)
            {
                bubble.ResetTailAnchorToDefault();
            }

            if (!control.suppressSelectedBubbleUndo &&
                control.UndoManager is { IsReplaying: false } undo &&
                !bubble.SnapshotEquals(before))
            {
                undo.Execute(new UpdateMarkupAction(bubble, before, bubble.CreateSnapshot(), "Bubble Tail Side"), alreadyExecuted: true);
            }
        }
    }

    private static double CoerceZoomValue(double zoom)
    {
        if (double.IsNaN(zoom) || double.IsInfinity(zoom))
        {
            return 1.0;
        }

        return Math.Clamp(zoom, MinZoom, MaxZoom);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        InitializeRendering();
        UpdateImageSurface();
        EnsureSeedMarkups();
        UpdateMarkupVisibility(AreMarkupsVisible);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        markupRenderer?.Detach();

        if (selectionAdorner is not null)
        {
            var layer = AdornerLayer.GetAdornerLayer(PART_MarkupHost);
            layer?.Remove(selectionAdorner);
            selectionAdorner = null;
        }
    }

    private void OnEditorSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (SourceImage is not null)
        {
            UpdateCanvasLayout();
        }
    }

    private void OnScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (SourceImage is not null)
        {
            UpdateCanvasLayout();
        }
    }

    private void OnScrollViewerScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (isEditing)
        {
            UpdateInlineEditorPlacement();
        }
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (IsBusy || SourceImage is null || (Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            return;
        }

        var nextZoom = e.Delta > 0 ? Zoom * 1.1 : Zoom / 1.1;
        ZoomTo(nextZoom, e.GetPosition(PART_ScrollViewer));
        e.Handled = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (IsBusy)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (isEditing)
            {
                CancelInlineEdit();
            }
            else if (isCreating)
            {
                CancelCreatingMarkup();
            }
            else
            {
                SelectMarkup(null);
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && selectedMarkup is not null && !isCreating)
        {
            DeleteSelectedMarkup();
            e.Handled = true;
        }
    }

    private void OnMarkupHostMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsBusy)
        {
            return;
        }

        Focus();
        Keyboard.Focus(this);

        if (SourceImage is null || markupRenderer is null || isCreating || isEditing)
        {
            return;
        }

        var viewerPoint = e.GetPosition(PART_ScrollViewer);
        var pointDip = ViewerToImageDip(viewerPoint);
        var pointPx = ViewerToImagePixel(viewerPoint);

        var selectedHandle = selectedMarkup is not null
            ? selectionAdorner?.HitTestHandle(pointDip) ?? SelectionAdorner.HandleType.None
            : SelectionAdorner.HandleType.None;

        if (selectedMarkup is TextMarkup selectedTextMarkup &&
            selectedHandle == SelectionAdorner.HandleType.Move &&
            e.ClickCount >= 2)
        {
            BeginInlineEdit(selectedTextMarkup);
            e.Handled = true;
            return;
        }

        if (selectedMarkup is not null && selectedHandle != SelectionAdorner.HandleType.None)
        {
            BeginInteraction(selectedMarkup, selectedHandle, pointPx);
            e.Handled = true;
            return;
        }

        var hit = markupRenderer.HitTestDip(pointDip);
        if (hit is not null)
        {
            SelectMarkup(hit);

            if (e.ClickCount >= 2 && hit is TextMarkup textMarkup)
            {
                BeginInlineEdit(textMarkup);
                e.Handled = true;
                return;
            }

            var hitHandle = selectionAdorner?.HitTestHandle(pointDip) ?? SelectionAdorner.HandleType.None;
            if (hitHandle != SelectionAdorner.HandleType.None)
            {
                BeginInteraction(hit, hitHandle, pointPx);
            }

            e.Handled = true;
            return;
        }

        if (CurrentTool == MarkupTool.Select)
        {
            SelectMarkup(null);
            e.Handled = true;
            return;
        }

        if (selectedMarkup is not null)
        {
            SelectMarkup(null);
            e.Handled = true;
            return;
        }

        SelectMarkup(null);
        BeginCreateMarkup(pointPx);
        e.Handled = true;
    }

    private void OnMarkupHostMouseMove(object sender, MouseEventArgs e)
    {
        if (IsBusy)
        {
            return;
        }

        var currentPx = ViewerToImagePixel(e.GetPosition(PART_ScrollViewer));

        if (isCreating)
        {
            UpdateCreatingMarkup(currentPx);
            e.Handled = true;
            return;
        }

        if (interactionState.Mode == DragMode.None || interactionState.Markup is null || SourceImage is null)
        {
            return;
        }

        switch (interactionState.Mode)
        {
            case DragMode.Move:
                ApplyMove(currentPx);
                break;

            case DragMode.Resize:
                ApplyResize(currentPx);
                break;
        }

        interactionState.LastPointPx = currentPx;
        ThrottledRefreshSelectionAdorner();
        e.Handled = true;
    }

    private void OnMarkupHostMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (isCreating)
        {
            FinalizeCreatingMarkup();
            e.Handled = true;
            return;
        }

        EndInteraction();
        e.Handled = true;
    }

    private void OnEditorOverlayMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!isEditing)
        {
            return;
        }

        if (!IsInlineEditorSource(e.OriginalSource as DependencyObject))
        {
            CommitInlineEdit();
            Focus();
            Keyboard.Focus(this);
            e.Handled = true;
        }
    }

    private void OnInlineEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!isEditing)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            CancelInlineEdit();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && !IsShiftPressed())
        {
            CommitInlineEdit();
            e.Handled = true;
        }
    }

    private void OnInlineEditorLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (isEditing)
        {
            CommitInlineEdit();
        }
    }

    //-------------------------------------------------------------------------
    // Creation workflow (tool-based new markup creation)
    //-------------------------------------------------------------------------

    private void BeginCreateMarkup(Point startPx)
    {
        createStartPx = startPx;
        var strokeThickness = Math.Max(1.0, CurrentStrokeThickness);
        var strokeColor = CurrentStrokeColor;
        creatingMarkup = CurrentTool switch
        {
            MarkupTool.Rectangle => new RectangleMarkup
            {
                X = startPx.X,
                Y = startPx.Y,
                Width = 0,
                Height = 0,
                StrokeThickness = strokeThickness,
                StrokeColor = strokeColor
            },
            MarkupTool.RoundedRectangle => new RoundedRectangleMarkup
            {
                X = startPx.X,
                Y = startPx.Y,
                Width = 0,
                Height = 0,
                CornerRadiusPx = Math.Max(0, CurrentCornerRadiusPx),
                StrokeThickness = strokeThickness,
                StrokeColor = strokeColor
            },
            MarkupTool.Ellipse => new EllipseMarkup
            {
                X = startPx.X,
                Y = startPx.Y,
                Width = 0,
                Height = 0,
                StrokeThickness = strokeThickness,
                StrokeColor = strokeColor
            },
            MarkupTool.Line => new LineMarkup
            {
                StartPx = startPx,
                EndPx = startPx,
                StrokeThickness = strokeThickness,
                StrokeColor = strokeColor
            },
            MarkupTool.Arrow => new ArrowMarkup
            {
                StartPx = startPx,
                EndPx = startPx,
                StrokeThickness = strokeThickness,
                StrokeColor = strokeColor
            },
            MarkupTool.Text => new TextMarkup
            {
                X = startPx.X,
                Y = startPx.Y,
                Width = 0,
                Height = 0,
                Text = string.Empty,
                StrokeThickness = strokeThickness,
                StrokeColor = strokeColor
            },
            MarkupTool.Bubble => new BubbleMarkup
            {
                X = startPx.X,
                Y = startPx.Y,
                Width = 0,
                Height = 0,
                Text = string.Empty,
                BubbleStyle = DefaultBubbleStyle,
                TailSide = DefaultTailSide,
                TailEnabled = DefaultBubbleStyle != BubbleStyle.Caption,
                StrokeThickness = strokeThickness,
                StrokeColor = strokeColor
            },
            _ => null
        };

        if (creatingMarkup is null)
        {
            return;
        }

        Markups.Add(creatingMarkup);
        isCreating = true;
        PART_MarkupHost.CaptureMouse();
    }

    private void UpdateCreatingMarkup(Point currentPx)
    {
        if (creatingMarkup is null)
        {
            return;
        }

        switch (creatingMarkup)
        {
            case BubbleMarkup bubble:
                bubble.X = createStartPx.X;
                bubble.Y = createStartPx.Y;
                bubble.Width = currentPx.X - createStartPx.X;
                bubble.Height = currentPx.Y - createStartPx.Y;
                if (!bubble.TailAnchorIsCustom)
                {
                    bubble.ResetTailAnchorToDefault();
                }

                break;

            case RectangleMarkup rectangle:
                ApplyRectFromStart(rectangle, currentPx, constrainSquare: IsShiftPressed());
                break;

            case RoundedRectangleMarkup roundedRectangle:
                ApplyRectFromStart(roundedRectangle, currentPx, constrainSquare: false);
                break;

            case EllipseMarkup ellipse:
                ApplyRectFromStart(ellipse, currentPx, constrainSquare: IsShiftPressed());
                break;

            case LineMarkup line:
                line.EndPx = GetToolEndPoint(currentPx);
                break;

            case ArrowMarkup arrow:
                arrow.EndPx = GetToolEndPoint(currentPx);
                break;

            case TextMarkup textMarkup:
                textMarkup.X = createStartPx.X;
                textMarkup.Y = createStartPx.Y;
                textMarkup.Width = currentPx.X - createStartPx.X;
                textMarkup.Height = currentPx.Y - createStartPx.Y;
                break;
        }
    }

    private void FinalizeCreatingMarkup()
    {
        if (!isCreating)
        {
            return;
        }

        if (PART_MarkupHost.IsMouseCaptured)
        {
            PART_MarkupHost.ReleaseMouseCapture();
        }

        var created = creatingMarkup;
        creatingMarkup = null;
        isCreating = false;

        if (created is null)
        {
            return;
        }

        EnsureMinimumCreateSize(created);

        if (IsMarkupTooSmall(created))
        {
            Markups.Remove(created);
            SelectMarkup(null);
            return;
        }

        if (UndoManager is { IsReplaying: false } undo)
        {
            var index = Markups.IndexOf(created);
            Markups.Remove(created);
            undo.Execute(new AddMarkupAction(Markups, created, index, SelectMarkup));
        }
        else if (!Markups.Contains(created))
        {
            Markups.Add(created);
        }

        SelectMarkup(created);
    }

    private void CancelCreatingMarkup()
    {
        if (creatingMarkup is not null)
        {
            Markups.Remove(creatingMarkup);
        }

        creatingMarkup = null;
        isCreating = false;

        if (PART_MarkupHost.IsMouseCaptured)
        {
            PART_MarkupHost.ReleaseMouseCapture();
        }
    }

    private void BeginInlineEdit(TextMarkup markup)
    {
        if (IsBusy)
        {
            return;
        }

        if (isEditing && ReferenceEquals(editingMarkup, markup))
        {
            return;
        }

        CommitInlineEdit();
        EndInteraction();
        editingMarkup = markup;
        editOriginalText = markup.Text;
        textEditStartSnapshot = markup.CreateSnapshot();
        isEditing = true;

        PART_EditorOverlay.IsHitTestVisible = true;
        PART_InlineEditor.Visibility = Visibility.Visible;
        PART_InlineEditor.Text = markup.Text;
        PART_InlineEditor.Background = new SolidColorBrush(markup.BackgroundColor);
        PART_InlineEditor.Foreground = new SolidColorBrush(markup.TextColor);
        PART_InlineEditor.BorderBrush = new SolidColorBrush(markup.StrokeColor);
        PART_InlineEditor.BorderThickness = new Thickness(Math.Max(1, markup.StrokeThickness));
        PART_InlineEditor.FontSize = markup.FontSizeDip;
        PART_InlineEditor.Padding = new Thickness(6);
        UpdateInlineEditorPlacement();

        _ = Dispatcher.BeginInvoke(
            () =>
            {
                PART_InlineEditor.Focus();
                PART_InlineEditor.SelectAll();
            },
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    //-------------------------------------------------------------------------
    // Inline text editing workflow
    //-------------------------------------------------------------------------

    private void CommitInlineEdit()
    {
        if (!isEditing || editingMarkup is null)
        {
            return;
        }

        var before = textEditStartSnapshot;
        editingMarkup.Text = PART_InlineEditor.Text;
        if (before is not null &&
            UndoManager is { IsReplaying: false } undo &&
            !editingMarkup.SnapshotEquals(before))
        {
            undo.Execute(new UpdateMarkupAction(editingMarkup, before, editingMarkup.CreateSnapshot(), "Edit Text"), alreadyExecuted: true);
        }

        CloseInlineEditor();
    }

    private void CancelInlineEdit()
    {
        if (!isEditing || editingMarkup is null)
        {
            return;
        }

        editingMarkup.Text = editOriginalText ?? editingMarkup.Text;
        CloseInlineEditor();
    }

    private void CloseInlineEditor()
    {
        isEditing = false;
        editingMarkup = null;
        editOriginalText = null;
        textEditStartSnapshot = null;
        PART_InlineEditor.Visibility = Visibility.Collapsed;
        PART_EditorOverlay.IsHitTestVisible = false;
    }

    private void PositionInlineEditor(TextMarkup markup)
    {
        var left = Math.Min(markup.X, markup.X + markup.Width);
        var top = Math.Min(markup.Y, markup.Y + markup.Height);
        var right = Math.Max(markup.X, markup.X + markup.Width);
        var bottom = Math.Max(markup.Y, markup.Y + markup.Height);
        var topLeft = ImagePixelToMarkupDip(new Point(left, top));
        var bottomRight = ImagePixelToMarkupDip(new Point(right, bottom));
        var rect = new Rect(topLeft, bottomRight);

        Canvas.SetLeft(PART_InlineEditor, rect.Left);
        Canvas.SetTop(PART_InlineEditor, rect.Top);
        PART_InlineEditor.Width = Math.Max(40, rect.Width);
        PART_InlineEditor.Height = Math.Max(28, rect.Height);
    }

    private void UpdateInlineEditorPlacement()
    {
        if (isEditing && editingMarkup is not null)
        {
            PositionInlineEditor(editingMarkup);
        }
    }

    private bool IsInlineEditorSource(DependencyObject? source)
    {
        while (source is not null)
        {
            if (ReferenceEquals(source, PART_InlineEditor))
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private Point GetToolEndPoint(Point currentPx)
    {
        if (CurrentTool is not (MarkupTool.Line or MarkupTool.Arrow) || !IsShiftPressed())
        {
            return currentPx;
        }

        return SnapTo45(createStartPx, currentPx);
    }

    private static bool IsShiftPressed() =>
        Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

    private static bool IsMarkupTooSmall(MarkupBase markup) =>
        markup switch
        {
            RectangleMarkup rectangle => Math.Abs(rectangle.Width) < 3 || Math.Abs(rectangle.Height) < 3,
            RoundedRectangleMarkup roundedRectangle => Math.Abs(roundedRectangle.Width) < 3 || Math.Abs(roundedRectangle.Height) < 3,
            EllipseMarkup ellipse => Math.Abs(ellipse.Width) < 3 || Math.Abs(ellipse.Height) < 3,
            LineMarkup line => (line.EndPx - line.StartPx).Length < 3,
            ArrowMarkup arrow => (arrow.EndPx - arrow.StartPx).Length < 3,
            TextMarkup => false,
            _ => false
        };

    private void ApplyRectFromStart(RectangleMarkup rectangle, Point currentPx, bool constrainSquare)
    {
        var (width, height) = GetRectDeltaFromStart(currentPx, constrainSquare);
        rectangle.X = createStartPx.X;
        rectangle.Y = createStartPx.Y;
        rectangle.Width = width;
        rectangle.Height = height;
    }

    private void ApplyRectFromStart(RoundedRectangleMarkup roundedRectangle, Point currentPx, bool constrainSquare)
    {
        var (width, height) = GetRectDeltaFromStart(currentPx, constrainSquare);
        roundedRectangle.X = createStartPx.X;
        roundedRectangle.Y = createStartPx.Y;
        roundedRectangle.Width = width;
        roundedRectangle.Height = height;
    }

    private void ApplyRectFromStart(EllipseMarkup ellipse, Point currentPx, bool constrainSquare)
    {
        var (width, height) = GetRectDeltaFromStart(currentPx, constrainSquare);
        ellipse.X = createStartPx.X;
        ellipse.Y = createStartPx.Y;
        ellipse.Width = width;
        ellipse.Height = height;
    }

    private (double Width, double Height) GetRectDeltaFromStart(Point currentPx, bool constrainSquare)
    {
        var dx = currentPx.X - createStartPx.X;
        var dy = currentPx.Y - createStartPx.Y;
        if (!constrainSquare)
        {
            return (dx, dy);
        }

        var size = Math.Max(Math.Abs(dx), Math.Abs(dy));
        var width = Math.Sign(dx == 0 ? 1 : dx) * size;
        var height = Math.Sign(dy == 0 ? 1 : dy) * size;
        return (width, height);
    }

    private void EnsureMinimumCreateSize(MarkupBase markup)
    {
        switch (markup)
        {
            case BubbleMarkup bubble when Math.Abs(bubble.Width) < 3 && Math.Abs(bubble.Height) < 3:
                bubble.Width = 240;
                bubble.Height = 120;
                bubble.TailEnabled = bubble.BubbleStyle != BubbleStyle.Caption;
                bubble.ResetTailAnchorToDefault();
                break;

            case TextMarkup textMarkup when Math.Abs(textMarkup.Width) < 3 && Math.Abs(textMarkup.Height) < 3:
                textMarkup.Width = 220;
                textMarkup.Height = 80;
                break;
        }
    }

    //-------------------------------------------------------------------------
    // Rendering/visibility coordination
    //-------------------------------------------------------------------------

    private void InitializeRendering()
    {
        if (markupRenderer is null)
        {
            markupRenderer = new MarkupRenderer(PART_MarkupHost, ImagePixelToMarkupDip, MarkupDipToImagePixel);
            markupRenderer.Attach(Markups);
        }

        if (selectionAdorner is null)
        {
            var layer = AdornerLayer.GetAdornerLayer(PART_MarkupHost);
            if (layer is not null)
            {
                selectionAdorner = new SelectionAdorner(PART_MarkupHost, ImagePixelToMarkupDip);
                layer.Add(selectionAdorner);
            }
        }
    }

    private void UpdateMarkupVisibility(bool visible)
    {
        if (!visible)
        {
            CommitInlineEdit();
            CancelActiveInteraction();
        }

        PART_MarkupHost.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        PART_MarkupHost.IsHitTestVisible = visible;

        if (selectionAdorner is not null)
        {
            selectionAdorner.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ApplyZoom()
    {
        PART_ScaleTransform.ScaleX = Zoom;
        PART_ScaleTransform.ScaleY = Zoom;
        UpdateCanvasLayout();
        markupRenderer?.RedrawAll();
        RefreshSelectionAdornerNow();
        UpdateInlineEditorPlacement();
    }

    //-------------------------------------------------------------------------
    // Interaction state transitions and drag-resize operations
    //-------------------------------------------------------------------------

    private void UpdateImageSurface()
    {
        var imageWidth = GetImageDipWidth();
        var imageHeight = GetImageDipHeight();

        PART_ScaledRoot.Width = imageWidth;
        PART_ScaledRoot.Height = imageHeight;
        PART_Image.Width = imageWidth;
        PART_Image.Height = imageHeight;
        PART_MarkupHost.Width = imageWidth;
        PART_MarkupHost.Height = imageHeight;
        PART_EditorOverlay.Width = imageWidth;
        PART_EditorOverlay.Height = imageHeight;
        PART_CanvasRoot.Width = imageWidth;
        PART_CanvasRoot.Height = imageHeight;
        UpdateCanvasLayout();
    }

    private void UpdateCanvasLayout()
    {
        var imageWidth = GetImageDipWidth();
        var imageHeight = GetImageDipHeight();
        PART_ScaledRoot.Width = imageWidth;
        PART_ScaledRoot.Height = imageHeight;

        var scaledWidth = imageWidth * Zoom;
        var scaledHeight = imageHeight * Zoom;
        var viewportWidth = PART_ScrollViewer.ViewportWidth;
        var viewportHeight = PART_ScrollViewer.ViewportHeight;

        var canvasWidth = Math.Max(imageWidth, scaledWidth);
        var canvasHeight = Math.Max(imageHeight, scaledHeight);

        if (viewportWidth > 0)
        {
            canvasWidth = Math.Max(canvasWidth, viewportWidth);
        }

        if (viewportHeight > 0)
        {
            canvasHeight = Math.Max(canvasHeight, viewportHeight);
        }

        PART_CanvasRoot.Width = canvasWidth;
        PART_CanvasRoot.Height = canvasHeight;

        var left = 0.0;
        var top = 0.0;

        if (Zoom < 1.0)
        {
            if (viewportWidth > scaledWidth)
            {
                left = (viewportWidth - scaledWidth) / 2.0;
            }

            if (viewportHeight > scaledHeight)
            {
                top = (viewportHeight - scaledHeight) / 2.0;
            }
        }

        Canvas.SetLeft(PART_ScaledRoot, left);
        Canvas.SetTop(PART_ScaledRoot, top);
        UpdateInlineEditorPlacement();
    }

    private void EnsureSeedMarkups()
    {
        if (!EnableDebugSeedMarkups || SourceImage is null || Markups.Count > 0)
        {
            return;
        }

        Markups.Add(new RectangleMarkup
        {
            X = 50,
            Y = 50,
            Width = 300,
            Height = 200,
            StrokeColor = System.Windows.Media.Colors.OrangeRed,
            StrokeThickness = 3
        });

        Markups.Add(new LineMarkup
        {
            StartPx = new Point(100, 100),
            EndPx = new Point(400, 250),
            StrokeColor = System.Windows.Media.Colors.DeepSkyBlue,
            StrokeThickness = 3
        });
    }

    private void BeginInteraction(MarkupBase markup, SelectionAdorner.HandleType handle, Point currentPx)
    {
        interactionState.Markup = markup;
        interactionState.Handle = handle;
        interactionState.LastPointPx = currentPx;
        interactionState.Mode = handle == SelectionAdorner.HandleType.Move ? DragMode.Move : DragMode.Resize;
        interactionStartSnapshot = markup.CreateSnapshot();
        PART_MarkupHost.CaptureMouse();
    }

    private void EndInteraction()
    {
        var markup = interactionState.Markup;
        var before = interactionStartSnapshot;

        interactionState.Mode = DragMode.None;
        interactionState.Markup = null;
        interactionState.Handle = SelectionAdorner.HandleType.None;
        interactionStartSnapshot = null;

        if (PART_MarkupHost.IsMouseCaptured)
        {
            PART_MarkupHost.ReleaseMouseCapture();
        }

        if (markup is not null &&
            before is not null &&
            UndoManager is { IsReplaying: false } undo &&
            !markup.SnapshotEquals(before))
        {
            undo.Execute(new UpdateMarkupAction(markup, before, markup.CreateSnapshot(), "Edit Markup"), alreadyExecuted: true);
        }

        RefreshSelectionAdornerNow();
    }

    private void ApplyMove(Point currentPx)
    {
        var dx = currentPx.X - interactionState.LastPointPx.X;
        var dy = currentPx.Y - interactionState.LastPointPx.Y;

        if (Math.Abs(dx) < double.Epsilon && Math.Abs(dy) < double.Epsilon)
        {
            return;
        }

        interactionState.Markup?.MoveByPx(dx, dy);
    }

    private void ApplyResize(Point currentPx)
    {
        switch (interactionState.Markup)
        {
            case RectangleMarkup rectangle:
                ResizeRectangle(rectangle, currentPx);
                break;

            case RoundedRectangleMarkup roundedRectangle:
                ResizeRoundedRectangle(roundedRectangle, currentPx);
                break;

            case EllipseMarkup ellipse:
                ResizeEllipse(ellipse, currentPx);
                break;

            case BubbleMarkup bubble:
                if (interactionState.Handle == SelectionAdorner.HandleType.Bubble_Tail)
                {
                    ResizeBubbleTail(bubble, currentPx);
                }
                else
                {
                    ResizeTextLike(bubble, currentPx);
                }

                break;

            case TextMarkup textMarkup:
                ResizeTextLike(textMarkup, currentPx);
                break;

            case LineMarkup line:
                ResizeLine(line, currentPx);
                break;

            case ArrowMarkup arrow:
                ResizeArrow(arrow, currentPx);
                break;
        }
    }

    private void ResizeRectangle(RectangleMarkup rectangle, Point currentPx)
    {
        var left = rectangle.X;
        var top = rectangle.Y;
        var right = rectangle.X + rectangle.Width;
        var bottom = rectangle.Y + rectangle.Height;
        var dx = currentPx.X - interactionState.LastPointPx.X;
        var dy = currentPx.Y - interactionState.LastPointPx.Y;

        switch (interactionState.Handle)
        {
            case SelectionAdorner.HandleType.Rect_NW:
                left += dx;
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_N:
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_NE:
                right += dx;
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_E:
                right += dx;
                break;
            case SelectionAdorner.HandleType.Rect_SE:
                right += dx;
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_S:
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_SW:
                left += dx;
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_W:
                left += dx;
                break;
        }

        if (right < left)
        {
            (left, right) = (right, left);
            interactionState.Handle = SwapHorizontalHandle(interactionState.Handle);
        }

        if (bottom < top)
        {
            (top, bottom) = (bottom, top);
            interactionState.Handle = SwapVerticalHandle(interactionState.Handle);
        }

        rectangle.X = left;
        rectangle.Y = top;
        rectangle.Width = Math.Max(5, right - left);
        rectangle.Height = Math.Max(5, bottom - top);
    }

    private void ResizeRoundedRectangle(RoundedRectangleMarkup roundedRectangle, Point currentPx)
    {
        var left = roundedRectangle.X;
        var top = roundedRectangle.Y;
        var right = roundedRectangle.X + roundedRectangle.Width;
        var bottom = roundedRectangle.Y + roundedRectangle.Height;
        var dx = currentPx.X - interactionState.LastPointPx.X;
        var dy = currentPx.Y - interactionState.LastPointPx.Y;
        ApplyRectResize(ref left, ref top, ref right, ref bottom, dx, dy);
        roundedRectangle.X = left;
        roundedRectangle.Y = top;
        roundedRectangle.Width = Math.Max(5, right - left);
        roundedRectangle.Height = Math.Max(5, bottom - top);
    }

    private void ResizeEllipse(EllipseMarkup ellipse, Point currentPx)
    {
        var left = ellipse.X;
        var top = ellipse.Y;
        var right = ellipse.X + ellipse.Width;
        var bottom = ellipse.Y + ellipse.Height;
        var dx = currentPx.X - interactionState.LastPointPx.X;
        var dy = currentPx.Y - interactionState.LastPointPx.Y;
        ApplyRectResize(ref left, ref top, ref right, ref bottom, dx, dy);
        ellipse.X = left;
        ellipse.Y = top;
        ellipse.Width = Math.Max(5, right - left);
        ellipse.Height = Math.Max(5, bottom - top);
    }

    private void ResizeTextLike(TextMarkup markup, Point currentPx)
    {
        var left = markup.X;
        var top = markup.Y;
        var right = markup.X + markup.Width;
        var bottom = markup.Y + markup.Height;
        var dx = currentPx.X - interactionState.LastPointPx.X;
        var dy = currentPx.Y - interactionState.LastPointPx.Y;

        switch (interactionState.Handle)
        {
            case SelectionAdorner.HandleType.Rect_NW:
                left += dx;
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_N:
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_NE:
                right += dx;
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_E:
                right += dx;
                break;
            case SelectionAdorner.HandleType.Rect_SE:
                right += dx;
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_S:
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_SW:
                left += dx;
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_W:
                left += dx;
                break;
        }

        if (right < left)
        {
            (left, right) = (right, left);
            interactionState.Handle = SwapHorizontalHandle(interactionState.Handle);
        }

        if (bottom < top)
        {
            (top, bottom) = (bottom, top);
            interactionState.Handle = SwapVerticalHandle(interactionState.Handle);
        }

        markup.X = left;
        markup.Y = top;
        markup.Width = Math.Max(5, right - left);
        markup.Height = Math.Max(5, bottom - top);

        if (markup is BubbleMarkup bubble && !bubble.TailAnchorIsCustom)
        {
            bubble.ResetTailAnchorToDefault();
        }

        if (isEditing && ReferenceEquals(editingMarkup, markup))
        {
            PositionInlineEditor(markup);
        }
    }

    private void ApplyRectResize(ref double left, ref double top, ref double right, ref double bottom, double dx, double dy)
    {
        switch (interactionState.Handle)
        {
            case SelectionAdorner.HandleType.Rect_NW:
                left += dx;
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_N:
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_NE:
                right += dx;
                top += dy;
                break;
            case SelectionAdorner.HandleType.Rect_E:
                right += dx;
                break;
            case SelectionAdorner.HandleType.Rect_SE:
                right += dx;
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_S:
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_SW:
                left += dx;
                bottom += dy;
                break;
            case SelectionAdorner.HandleType.Rect_W:
                left += dx;
                break;
        }

        if (right < left)
        {
            (left, right) = (right, left);
            interactionState.Handle = SwapHorizontalHandle(interactionState.Handle);
        }

        if (bottom < top)
        {
            (top, bottom) = (bottom, top);
            interactionState.Handle = SwapVerticalHandle(interactionState.Handle);
        }
    }

    private void ResizeBubbleTail(BubbleMarkup bubble, Point currentPx)
    {
        bubble.TailAnchorPx = GetSnappedBubbleTailAnchor(bubble, currentPx);
        bubble.TailAnchorIsCustom = true;
    }

    private void ResizeLine(LineMarkup line, Point currentPx)
    {
        switch (interactionState.Handle)
        {
            case SelectionAdorner.HandleType.Line_Start:
                line.StartPx = IsShiftPressed() ? SnapTo45(line.EndPx, currentPx) : currentPx;
                break;

            case SelectionAdorner.HandleType.Line_End:
                line.EndPx = IsShiftPressed() ? SnapTo45(line.StartPx, currentPx) : currentPx;
                break;
        }
    }

    private void ResizeArrow(ArrowMarkup arrow, Point currentPx)
    {
        switch (interactionState.Handle)
        {
            case SelectionAdorner.HandleType.Line_Start:
                arrow.StartPx = IsShiftPressed() ? SnapTo45(arrow.EndPx, currentPx) : currentPx;
                break;

            case SelectionAdorner.HandleType.Line_End:
                arrow.EndPx = IsShiftPressed() ? SnapTo45(arrow.StartPx, currentPx) : currentPx;
                break;
        }
    }

    private void SelectMarkup(MarkupBase? markup)
    {
        selectedMarkup = markup;

        foreach (var item in Markups)
        {
            item.IsSelected = ReferenceEquals(item, markup);
        }

        selectionAdorner?.SetSelected(markup);

        if (markup is BubbleMarkup bubble)
        {
            suppressSelectedBubbleUndo = true;
            SetCurrentValue(DefaultBubbleStyleProperty, bubble.BubbleStyle);
            SetCurrentValue(DefaultTailSideProperty, bubble.TailSide);
            suppressSelectedBubbleUndo = false;
        }

        syncingStyle = true;
        if (markup is null)
        {
            // Keep current style defaults for next creations.
        }
        else
        {
            SetCurrentValue(CurrentStrokeThicknessProperty, markup.StrokeThickness);
            SetCurrentValue(CurrentStrokeColorProperty, markup.StrokeColor);
            if (markup is RoundedRectangleMarkup rounded)
            {
                SetCurrentValue(CurrentCornerRadiusPxProperty, rounded.CornerRadiusPx);
            }
        }

        syncingStyle = false;
    }

    private void ApplySelectedStyleChange(string actionName, Action<MarkupBase> apply)
    {
        if (selectedMarkup is null || syncingStyle)
        {
            return;
        }

        var before = selectedMarkup.CreateSnapshot();
        apply(selectedMarkup);
        RecordMarkupUpdateIfChanged(selectedMarkup, before, actionName);
    }

    private void RecordMarkupUpdateIfChanged(MarkupBase markup, object beforeSnapshot, string actionName)
    {
        if (UndoManager is { IsReplaying: false } undo && !markup.SnapshotEquals(beforeSnapshot))
        {
            undo.Execute(new UpdateMarkupAction(markup, beforeSnapshot, markup.CreateSnapshot(), actionName), alreadyExecuted: true);
        }
    }

    public IReadOnlyList<MarkupSnapshotEntry> CaptureMarkupSnapshots() =>
        Markups.Select(m => new MarkupSnapshotEntry(m, m.CreateSnapshot())).ToList();

    public void ApplyMarkupSnapshots(IReadOnlyList<MarkupSnapshotEntry> snapshots)
    {
        foreach (var snapshot in snapshots)
        {
            snapshot.Markup.ApplySnapshot(snapshot.Snapshot);
        }

        RefreshSelectionAdornerNow();
    }

    public void RotateMarkups90Left(int oldWidth, int oldHeight)
    {
        foreach (var markup in Markups)
        {
            RotateMarkup(markup, oldWidth, oldHeight, left: true);
        }

        RefreshSelectionAdornerNow();
    }

    public void RotateMarkups90Right(int oldWidth, int oldHeight)
    {
        foreach (var markup in Markups)
        {
            RotateMarkup(markup, oldWidth, oldHeight, left: false);
        }

        RefreshSelectionAdornerNow();
    }

    private void ThrottledRefreshSelectionAdorner()
    {
        if (selectionAdorner is null)
        {
            return;
        }

        var elapsedMs = adornerRefreshStopwatch.ElapsedMilliseconds;
        if (elapsedMs - lastAdornerRefreshTicks < 16)
        {
            return;
        }

        lastAdornerRefreshTicks = elapsedMs;
        selectionAdorner.Refresh();
    }

    private void RefreshSelectionAdornerNow()
    {
        if (selectionAdorner is null)
        {
            return;
        }

        lastAdornerRefreshTicks = adornerRefreshStopwatch.ElapsedMilliseconds;
        selectionAdorner.Refresh();
    }

    private Point ViewerToImageDip(Point viewerPoint)
    {
        var imageDipX = (viewerPoint.X + PART_ScrollViewer.HorizontalOffset - GetScaledRootOffsetX()) / Zoom;
        var imageDipY = (viewerPoint.Y + PART_ScrollViewer.VerticalOffset - GetScaledRootOffsetY()) / Zoom;
        return new Point(imageDipX, imageDipY);
    }

    private Point ImagePixelToImageDip(Point imagePixel) =>
        new(
            imagePixel.X / GetPixelPerDipX(),
            imagePixel.Y / GetPixelPerDipY());

    private Point ImagePixelToMarkupDip(Point imagePixel) => ImagePixelToImageDip(imagePixel);

    private Point MarkupDipToImagePixel(Point dipPoint) =>
        new(
            dipPoint.X * GetPixelPerDipX(),
            dipPoint.Y * GetPixelPerDipY());

    private double GetScaledRootOffsetX()
    {
        var left = Canvas.GetLeft(PART_ScaledRoot);
        return double.IsNaN(left) ? 0 : left;
    }

    private double GetScaledRootOffsetY()
    {
        var top = Canvas.GetTop(PART_ScaledRoot);
        return double.IsNaN(top) ? 0 : top;
    }

    private double GetImageDipWidth()
    {
        if (SourceImage is null)
        {
            return 0;
        }

        var dpiX = SourceImage.DpiX > 0 ? SourceImage.DpiX : 96.0;
        return SourceImage.PixelWidth * (96.0 / dpiX);
    }

    private double GetImageDipHeight()
    {
        if (SourceImage is null)
        {
            return 0;
        }

        var dpiY = SourceImage.DpiY > 0 ? SourceImage.DpiY : 96.0;
        return SourceImage.PixelHeight * (96.0 / dpiY);
    }

    private double GetPixelPerDipX()
    {
        if (SourceImage is null || PART_Image.ActualWidth <= 0)
        {
            return 1.0;
        }

        return SourceImage.PixelWidth / PART_Image.ActualWidth;
    }

    private double GetPixelPerDipY()
    {
        if (SourceImage is null || PART_Image.ActualHeight <= 0)
        {
            return 1.0;
        }

        return SourceImage.PixelHeight / PART_Image.ActualHeight;
    }

    private static SelectionAdorner.HandleType SwapHorizontalHandle(SelectionAdorner.HandleType handle) =>
        handle switch
        {
            SelectionAdorner.HandleType.Rect_NW => SelectionAdorner.HandleType.Rect_NE,
            SelectionAdorner.HandleType.Rect_NE => SelectionAdorner.HandleType.Rect_NW,
            SelectionAdorner.HandleType.Rect_E => SelectionAdorner.HandleType.Rect_W,
            SelectionAdorner.HandleType.Rect_W => SelectionAdorner.HandleType.Rect_E,
            SelectionAdorner.HandleType.Rect_SE => SelectionAdorner.HandleType.Rect_SW,
            SelectionAdorner.HandleType.Rect_SW => SelectionAdorner.HandleType.Rect_SE,
            _ => handle
        };

    private static SelectionAdorner.HandleType SwapVerticalHandle(SelectionAdorner.HandleType handle) =>
        handle switch
        {
            SelectionAdorner.HandleType.Rect_NW => SelectionAdorner.HandleType.Rect_SW,
            SelectionAdorner.HandleType.Rect_N => SelectionAdorner.HandleType.Rect_S,
            SelectionAdorner.HandleType.Rect_NE => SelectionAdorner.HandleType.Rect_SE,
            SelectionAdorner.HandleType.Rect_SE => SelectionAdorner.HandleType.Rect_NE,
            SelectionAdorner.HandleType.Rect_S => SelectionAdorner.HandleType.Rect_N,
            SelectionAdorner.HandleType.Rect_SW => SelectionAdorner.HandleType.Rect_NW,
            _ => handle
        };

    private static Point GetSnappedBubbleTailAnchor(BubbleMarkup bubble, Point currentPx)
    {
        if (!IsShiftPressed())
        {
            return currentPx;
        }

        var center = bubble.GetBodyCenterPx();
        var vector = currentPx - center;
        var length = vector.Length;
        if (length <= double.Epsilon)
        {
            return currentPx;
        }

        var angle = Math.Atan2(vector.Y, vector.X);
        var snap = Math.PI / 4.0;
        var snappedAngle = Math.Round(angle / snap) * snap;

        return new Point(
            center.X + (Math.Cos(snappedAngle) * length),
            center.Y + (Math.Sin(snappedAngle) * length));
    }

    private static Point SnapTo45(Point anchorPx, Point movingPx)
    {
        var vector = movingPx - anchorPx;
        var length = vector.Length;
        if (length <= double.Epsilon)
        {
            return movingPx;
        }

        var angle = Math.Atan2(vector.Y, vector.X);
        var snap = Math.PI / 4.0;
        var snappedAngle = Math.Round(angle / snap) * snap;

        return new Point(
            anchorPx.X + (Math.Cos(snappedAngle) * length),
            anchorPx.Y + (Math.Sin(snappedAngle) * length));
    }

    private static void RotateMarkup(MarkupBase markup, int oldWidth, int oldHeight, bool left)
    {
        switch (markup)
        {
            case RectangleMarkup rectangle:
                RotateRectangle(rectangle, oldWidth, oldHeight, left);
                break;
            case RoundedRectangleMarkup roundedRectangle:
                RotateRoundedRectangle(roundedRectangle, oldWidth, oldHeight, left);
                break;
            case EllipseMarkup ellipse:
                RotateEllipse(ellipse, oldWidth, oldHeight, left);
                break;
            case BubbleMarkup bubble:
                RotateTextLike(bubble, oldWidth, oldHeight, left);
                bubble.TailAnchorPx = RotatePoint(bubble.TailAnchorPx, oldWidth, oldHeight, left);
                break;
            case TextMarkup text:
                RotateTextLike(text, oldWidth, oldHeight, left);
                break;
            case ArrowMarkup arrow:
                arrow.StartPx = RotatePoint(arrow.StartPx, oldWidth, oldHeight, left);
                arrow.EndPx = RotatePoint(arrow.EndPx, oldWidth, oldHeight, left);
                break;
            case LineMarkup line:
                line.StartPx = RotatePoint(line.StartPx, oldWidth, oldHeight, left);
                line.EndPx = RotatePoint(line.EndPx, oldWidth, oldHeight, left);
                break;
        }
    }

    private static void RotateRectangle(RectangleMarkup rectangle, int oldWidth, int oldHeight, bool left)
    {
        var points = new[]
        {
            new Point(rectangle.X, rectangle.Y),
            new Point(rectangle.X + rectangle.Width, rectangle.Y),
            new Point(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height),
            new Point(rectangle.X, rectangle.Y + rectangle.Height)
        };

        for (var i = 0; i < points.Length; i++)
        {
            points[i] = RotatePoint(points[i], oldWidth, oldHeight, left);
        }

        var minX = points.Min(p => p.X);
        var maxX = points.Max(p => p.X);
        var minY = points.Min(p => p.Y);
        var maxY = points.Max(p => p.Y);
        rectangle.X = minX;
        rectangle.Y = minY;
        rectangle.Width = maxX - minX;
        rectangle.Height = maxY - minY;
    }

    private static void RotateRoundedRectangle(RoundedRectangleMarkup roundedRectangle, int oldWidth, int oldHeight, bool left)
    {
        var points = new[]
        {
            new Point(roundedRectangle.X, roundedRectangle.Y),
            new Point(roundedRectangle.X + roundedRectangle.Width, roundedRectangle.Y),
            new Point(roundedRectangle.X + roundedRectangle.Width, roundedRectangle.Y + roundedRectangle.Height),
            new Point(roundedRectangle.X, roundedRectangle.Y + roundedRectangle.Height)
        };

        for (var i = 0; i < points.Length; i++)
        {
            points[i] = RotatePoint(points[i], oldWidth, oldHeight, left);
        }

        var minX = points.Min(p => p.X);
        var maxX = points.Max(p => p.X);
        var minY = points.Min(p => p.Y);
        var maxY = points.Max(p => p.Y);
        roundedRectangle.X = minX;
        roundedRectangle.Y = minY;
        roundedRectangle.Width = maxX - minX;
        roundedRectangle.Height = maxY - minY;
    }

    private static void RotateEllipse(EllipseMarkup ellipse, int oldWidth, int oldHeight, bool left)
    {
        var points = new[]
        {
            new Point(ellipse.X, ellipse.Y),
            new Point(ellipse.X + ellipse.Width, ellipse.Y),
            new Point(ellipse.X + ellipse.Width, ellipse.Y + ellipse.Height),
            new Point(ellipse.X, ellipse.Y + ellipse.Height)
        };

        for (var i = 0; i < points.Length; i++)
        {
            points[i] = RotatePoint(points[i], oldWidth, oldHeight, left);
        }

        var minX = points.Min(p => p.X);
        var maxX = points.Max(p => p.X);
        var minY = points.Min(p => p.Y);
        var maxY = points.Max(p => p.Y);
        ellipse.X = minX;
        ellipse.Y = minY;
        ellipse.Width = maxX - minX;
        ellipse.Height = maxY - minY;
    }

    private static void RotateTextLike(TextMarkup markup, int oldWidth, int oldHeight, bool left)
    {
        var points = new[]
        {
            new Point(markup.X, markup.Y),
            new Point(markup.X + markup.Width, markup.Y),
            new Point(markup.X + markup.Width, markup.Y + markup.Height),
            new Point(markup.X, markup.Y + markup.Height)
        };

        for (var i = 0; i < points.Length; i++)
        {
            points[i] = RotatePoint(points[i], oldWidth, oldHeight, left);
        }

        var minX = points.Min(p => p.X);
        var maxX = points.Max(p => p.X);
        var minY = points.Min(p => p.Y);
        var maxY = points.Max(p => p.Y);
        markup.X = minX;
        markup.Y = minY;
        markup.Width = maxX - minX;
        markup.Height = maxY - minY;
    }

    private static Point RotatePoint(Point p, int oldWidth, int oldHeight, bool left) =>
        left
            ? new Point(p.Y, (oldWidth - 1) - p.X)
            : new Point((oldHeight - 1) - p.Y, p.X);

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private enum DragMode
    {
        None,
        Move,
        Resize
    }

    private sealed class MarkupInteractionState
    {
        public DragMode Mode { get; set; }

        public MarkupBase? Markup { get; set; }

        public SelectionAdorner.HandleType Handle { get; set; }

        public Point LastPointPx { get; set; }
    }
}
