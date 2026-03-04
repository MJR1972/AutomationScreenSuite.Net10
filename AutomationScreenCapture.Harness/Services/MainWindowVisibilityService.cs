using System.Windows;
using System.Windows.Threading;

namespace AutomationScreenCapture.Harness.Services;

public sealed class MainWindowVisibilityService : IWindowVisibilityService
{
    public async Task<T> HideMainWindowWhileAsync<T>(Func<Task<T>> action, bool hideWindow)
    {
        ArgumentNullException.ThrowIfNull(action);

        var window = Application.Current?.MainWindow;
        if (!hideWindow || window is null)
        {
            return await action().ConfigureAwait(true);
        }

        var dispatcher = window.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return await action().ConfigureAwait(true);
        }

        var snapshot = await dispatcher.InvokeAsync(WindowSnapshot.Capture, DispatcherPriority.Send);

        try
        {
            await dispatcher.InvokeAsync(() =>
            {
                window.Topmost = false;
                window.Hide();
            }, DispatcherPriority.Send);

            await Task.Delay(50).ConfigureAwait(true);
            return await action().ConfigureAwait(true);
        }
        finally
        {
            await dispatcher.InvokeAsync(() => RestoreWindow(window, snapshot), DispatcherPriority.Send);
        }
    }

    private static void RestoreWindow(Window window, WindowSnapshot snapshot)
    {
        window.Show();

        if (snapshot.WindowState == WindowState.Normal)
        {
            window.WindowState = WindowState.Normal;
            window.Left = snapshot.Left;
            window.Top = snapshot.Top;
            window.Width = snapshot.Width;
            window.Height = snapshot.Height;
        }
        else if (snapshot.WindowState == WindowState.Maximized)
        {
            window.WindowState = WindowState.Maximized;
        }
        else
        {
            window.WindowState = WindowState.Minimized;
        }

        if (!snapshot.Topmost)
        {
            window.Topmost = true;
            window.Topmost = false;
        }

        window.Topmost = snapshot.Topmost;
        window.ShowInTaskbar = snapshot.ShowInTaskbar;
        window.Activate();
        window.Focus();

        if (snapshot.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Minimized;
        }
    }

    private sealed record WindowSnapshot(
        WindowState WindowState,
        bool Topmost,
        bool ShowInTaskbar,
        double Left,
        double Top,
        double Width,
        double Height)
    {
        public static WindowSnapshot Capture()
        {
            var window = Application.Current!.MainWindow!;
            return new WindowSnapshot(
                window.WindowState,
                window.Topmost,
                window.ShowInTaskbar,
                window.Left,
                window.Top,
                window.Width,
                window.Height);
        }
    }
}
