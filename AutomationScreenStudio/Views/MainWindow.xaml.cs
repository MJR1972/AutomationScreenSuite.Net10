//------------------------------------------------------------------------------
// File: MainWindow.xaml.cs
// Responsibility:
//   Wires application services and editor callbacks to MainViewModel.
// Key class:
//   MainWindow
// Workflow fit:
//   Composition root for Studio runtime dependencies.
//------------------------------------------------------------------------------

using System.Windows;
using System.Linq;
using AutomationScreenCapture.Core.Capture;
using AutomationScreenCapture.Core.Export;
using AutomationScreenCapture.Core.Imaging;
using AutomationScreenCapture.Overlay;
using AutomationScreenStudio.Export;
using AutomationScreenStudio.Services;
using AutomationScreenStudio.UndoRedo;
using AutomationScreenStudio.ViewModels;

namespace AutomationScreenStudio.Views;

/// <summary>
/// Main Studio window and runtime composition root.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel vm;

    /// <summary>
    /// Creates the main window and wires service/view-model/editor dependencies.
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
        var undoManager = new UndoManager();
        vm = new MainViewModel(
            ScreenCapture.Create(new OverlayRegionSelector()),
            new MainWindowVisibilityService(),
            new ImageProcessingService(),
            new ImageExportService(),
            new CompositeRenderService(),
            undoManager);

        vm.ClearMarkupsRequested += (_, _) => EditorSurface.ClearMarkupsAndSelection();
        vm.DeleteSelectedRequested += (_, _) => EditorSurface.DeleteSelectedMarkup();
        vm.ExportMarkupSnapshotProvider = () => MarkupExportMapper.MapAll(EditorSurface.Markups.ToList());
        vm.MarkupSnapshotProvider = () => EditorSurface.CaptureMarkupSnapshots();
        vm.RotateMarkupsLeftAction = (w, h) => EditorSurface.RotateMarkups90Left(w, h);
        vm.RotateMarkupsRightAction = (w, h) => EditorSurface.RotateMarkups90Right(w, h);
        vm.CancelMarkupInteractionAction = () => EditorSurface.CancelActiveInteraction();
        EditorSurface.UndoManager = undoManager;
        DataContext = vm;
        Closed += OnClosed;
    }

    private void OnClosed(object? sender, EventArgs e) => vm.Dispose();
}
