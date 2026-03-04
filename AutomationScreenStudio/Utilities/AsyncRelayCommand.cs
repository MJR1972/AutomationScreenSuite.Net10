//------------------------------------------------------------------------------
// File: AsyncRelayCommand.cs
// Responsibility:
//   ICommand wrapper for async UI operations with in-flight execution guarding.
//------------------------------------------------------------------------------

using System.Windows.Input;

namespace AutomationScreenStudio.Utilities;

/// <summary>
/// Asynchronous <see cref="ICommand"/> implementation that prevents re-entry while executing.
/// </summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<object?, Task> executeAsync;
    private readonly Predicate<object?>? canExecute;
    private bool isExecuting;

    /// <summary>
    /// Creates a new async relay command.
    /// </summary>
    public AsyncRelayCommand(Func<object?, Task> executeAsync, Predicate<object?>? canExecute = null)
    {
        this.executeAsync = executeAsync ?? throw new ArgumentNullException(nameof(executeAsync));
        this.canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => !isExecuting && (canExecute?.Invoke(parameter) ?? true);

    /// <inheritdoc />
    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        try
        {
            isExecuting = true;
            RaiseCanExecuteChanged();
            await executeAsync(parameter).ConfigureAwait(true);
        }
        finally
        {
            isExecuting = false;
            RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Raises <see cref="CanExecuteChanged"/> to refresh command availability in the UI.
    /// </summary>
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
