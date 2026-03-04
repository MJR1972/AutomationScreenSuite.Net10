//------------------------------------------------------------------------------
// File: UndoManager.cs
// Responsibility:
//   Tracks undo/redo stacks and replays user actions safely.
// Key class:
//   UndoManager
// Workflow fit:
//   Used by EditorControl/MainViewModel to record and replay editing/image actions.
//------------------------------------------------------------------------------

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AutomationScreenStudio.UndoRedo;

/// <summary>
/// Stack-based undo/redo coordinator for <see cref="IUndoableAction"/> instances.
/// </summary>
public sealed class UndoManager : INotifyPropertyChanged
{
    private readonly Stack<IUndoableAction> undoStack = [];
    private readonly Stack<IUndoableAction> redoStack = [];
    private bool isReplaying;

    /// <summary>
    /// Raised when undo/redo state changes.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsReplaying => isReplaying;

    public bool CanUndo => undoStack.Count > 0 && !IsReplaying;

    public bool CanRedo => redoStack.Count > 0 && !IsReplaying;

    public string? NextUndoName => undoStack.Count > 0 ? undoStack.Peek().Name : null;

    public string? NextRedoName => redoStack.Count > 0 ? redoStack.Peek().Name : null;

    /// <summary>
    /// Executes and records an action, clearing redo history.
    /// </summary>
    public void Execute(IUndoableAction action, bool alreadyExecuted = false)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (IsReplaying)
        {
            return;
        }

        if (!alreadyExecuted)
        {
            action.Redo();
        }

        undoStack.Push(action);
        redoStack.Clear();
        RaiseStateChanged();
    }

    /// <summary>
    /// Reverts the most recently executed action.
    /// </summary>
    public void Undo()
    {
        if (!CanUndo)
        {
            return;
        }

        var action = undoStack.Pop();
        try
        {
            isReplaying = true;
            action.Undo();
        }
        finally
        {
            isReplaying = false;
            redoStack.Push(action);
            RaiseStateChanged();
        }
    }

    /// <summary>
    /// Reapplies the most recently undone action.
    /// </summary>
    public void Redo()
    {
        if (!CanRedo)
        {
            return;
        }

        var action = redoStack.Pop();
        try
        {
            isReplaying = true;
            action.Redo();
        }
        finally
        {
            isReplaying = false;
            undoStack.Push(action);
            RaiseStateChanged();
        }
    }

    public void Clear()
    {
        undoStack.Clear();
        redoStack.Clear();
        RaiseStateChanged();
    }

    private void RaiseStateChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(NextUndoName));
        OnPropertyChanged(nameof(NextRedoName));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
