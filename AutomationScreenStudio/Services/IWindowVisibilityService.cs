//------------------------------------------------------------------------------
// File: IWindowVisibilityService.cs
// Responsibility:
//   Defines window hide/restore behavior around asynchronous operations.
//------------------------------------------------------------------------------

namespace AutomationScreenStudio.Services;

/// <summary>
/// Provides a helper for hiding the main window while an async operation runs.
/// </summary>
public interface IWindowVisibilityService
{
    /// <summary>
    /// Hides the main window, executes the operation, and restores the window in a finally path.
    /// </summary>
    Task<T> HideMainWindowWhileAsync<T>(Func<Task<T>> action);
}
