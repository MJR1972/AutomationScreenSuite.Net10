//------------------------------------------------------------------------------
// File: IUndoableAction.cs
// Responsibility:
//   Defines the contract for actions participating in undo/redo replay.
//------------------------------------------------------------------------------

namespace AutomationScreenStudio.UndoRedo;

/// <summary>
/// Represents an action that can be undone and redone.
/// </summary>
public interface IUndoableAction
{
    /// <summary>
    /// Gets a short display name for menu/status presentation.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Reverts the action.
    /// </summary>
    void Undo();

    /// <summary>
    /// Reapplies the action.
    /// </summary>
    void Redo();
}
