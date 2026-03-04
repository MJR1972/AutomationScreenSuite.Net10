//------------------------------------------------------------------------------
// File: RelayCommand.cs
// Responsibility:
//   Lightweight ICommand wrapper for synchronous UI actions.
//------------------------------------------------------------------------------

using System.Windows.Input;

namespace AutomationScreenStudio.Utilities;

/// <summary>
/// Simple synchronous <see cref="ICommand"/> implementation.
/// </summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> execute;
    private readonly Predicate<object?>? canExecute;

    /// <summary>
    /// Creates a new relay command.
    /// </summary>
    public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
    {
        this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
        this.canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    /// <inheritdoc />
    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;

    /// <inheritdoc />
    public void Execute(object? parameter) => execute(parameter);
}
