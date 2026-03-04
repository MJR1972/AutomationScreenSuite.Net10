using System.Windows;
using AutomationScreenCapture.Core.Capture;
using AutomationScreenCapture.Harness.Services;
using AutomationScreenCapture.Harness.ViewModels;
using AutomationScreenCapture.Overlay;

namespace AutomationScreenCapture.Harness;

public partial class MainWindow : Window
{
    private readonly MainViewModel vm;

    public MainWindow()
    {
        InitializeComponent();
        vm = new MainViewModel(
            ScreenCapture.Create(new OverlayRegionSelector()),
            new MainWindowVisibilityService());
        DataContext = vm;
        Closed += OnClosed;
    }

    private void OnClosed(object? sender, EventArgs e) => vm.Dispose();
}
