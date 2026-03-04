//------------------------------------------------------------------------------
// File: MainWindowVisibilityService.cs
// Responsibility:
//   Implements hide/restore lifecycle for main window during capture-like flows.
// Key class:
//   MainWindowVisibilityService
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Threading;

namespace AutomationScreenStudio.Services;

/// <summary>
/// WPF implementation of <see cref="IWindowVisibilityService"/>.
/// </summary>
public sealed class MainWindowVisibilityService : IWindowVisibilityService
{
    /// <inheritdoc />
    public async Task<T> HideMainWindowWhileAsync<T>(Func<Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var application = Application.Current ?? throw new InvalidOperationException("No current WPF application is available.");
        var dispatcher = application.Dispatcher;
        var window = await dispatcher.InvokeAsync(() => application.MainWindow, DispatcherPriority.Normal);

        if (window is null)
        {
            return await action().ConfigureAwait(false);
        }

        var snapshot = await dispatcher.InvokeAsync(() => WindowSnapshot.Create(window), DispatcherPriority.Normal);

        await dispatcher.InvokeAsync(
            () =>
            {
                window.Topmost = false;
                window.Hide();
            },
            DispatcherPriority.Normal);

        await Task.Delay(50).ConfigureAwait(false);

        try
        {
            return await action().ConfigureAwait(false);
        }
        finally
        {
            await dispatcher.InvokeAsync(
                () =>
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
                    else
                    {
                        window.WindowState = WindowState.Normal;
                    }

                    window.ShowInTaskbar = snapshot.ShowInTaskbar;
                    window.Activate();

                    if (!snapshot.Topmost)
                    {
                        window.Topmost = true;
                        window.Topmost = false;
                    }

                    window.Topmost = snapshot.Topmost;

                    if (snapshot.WindowState == WindowState.Maximized)
                    {
                        window.WindowState = WindowState.Maximized;
                    }
                    else if (snapshot.WindowState == WindowState.Minimized)
                    {
                        window.WindowState = WindowState.Minimized;
                    }
                },
                DispatcherPriority.Normal);
        }
    }

    private readonly record struct WindowSnapshot(
        WindowState WindowState,
        bool Topmost,
        bool ShowInTaskbar,
        double Left,
        double Top,
        double Width,
        double Height)
    {
        public static WindowSnapshot Create(Window window)
        {
            var restoreBounds = window.RestoreBounds;
            var left = window.WindowState == WindowState.Normal ? window.Left : restoreBounds.Left;
            var top = window.WindowState == WindowState.Normal ? window.Top : restoreBounds.Top;
            var width = window.WindowState == WindowState.Normal ? window.Width : restoreBounds.Width;
            var height = window.WindowState == WindowState.Normal ? window.Height : restoreBounds.Height;

            return new WindowSnapshot(
                window.WindowState,
                window.Topmost,
                window.ShowInTaskbar,
                left,
                top,
                width,
                height);
        }
    }
}
