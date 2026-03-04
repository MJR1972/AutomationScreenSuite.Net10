//------------------------------------------------------------------------------
// File: Actions.cs
// Responsibility:
//   Contains concrete undoable action implementations for markup/image operations.
//------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using AutomationScreenStudio.Models.Markups;

namespace AutomationScreenStudio.UndoRedo;

/// <summary>
/// Undo action for adding a markup.
/// </summary>
public sealed class AddMarkupAction : IUndoableAction
{
    private readonly ObservableCollection<MarkupBase> collection;
    private readonly MarkupBase markup;
    private readonly int index;
    private readonly Action<MarkupBase?> setSelection;

    public AddMarkupAction(ObservableCollection<MarkupBase> collection, MarkupBase markup, int index, Action<MarkupBase?> setSelection)
    {
        this.collection = collection;
        this.markup = markup;
        this.index = index;
        this.setSelection = setSelection;
    }

    public string Name => "Add Markup";

    public void Undo()
    {
        collection.Remove(markup);
        setSelection(null);
    }

    public void Redo()
    {
        var insertIndex = Math.Clamp(index, 0, collection.Count);
        if (!collection.Contains(markup))
        {
            collection.Insert(insertIndex, markup);
        }

        setSelection(markup);
    }
}

/// <summary>
/// Undo action for removing a markup.
/// </summary>
public sealed class RemoveMarkupAction : IUndoableAction
{
    private readonly ObservableCollection<MarkupBase> collection;
    private readonly MarkupBase markup;
    private readonly int index;
    private readonly Action<MarkupBase?> setSelection;

    public RemoveMarkupAction(ObservableCollection<MarkupBase> collection, MarkupBase markup, int index, Action<MarkupBase?> setSelection)
    {
        this.collection = collection;
        this.markup = markup;
        this.index = index;
        this.setSelection = setSelection;
    }

    public string Name => "Delete Markup";

    public void Undo()
    {
        var insertIndex = Math.Clamp(index, 0, collection.Count);
        if (!collection.Contains(markup))
        {
            collection.Insert(insertIndex, markup);
        }

        setSelection(markup);
    }

    public void Redo()
    {
        collection.Remove(markup);
        setSelection(null);
    }
}

/// <summary>
/// Undo action for updating a single markup snapshot state.
/// </summary>
public sealed class UpdateMarkupAction : IUndoableAction
{
    private readonly MarkupBase markup;
    private readonly object beforeSnapshot;
    private readonly object afterSnapshot;
    private readonly string name;

    public UpdateMarkupAction(MarkupBase markup, object beforeSnapshot, object afterSnapshot, string name)
    {
        this.markup = markup;
        this.beforeSnapshot = beforeSnapshot;
        this.afterSnapshot = afterSnapshot;
        this.name = name;
    }

    public string Name => name;

    public void Undo() => markup.ApplySnapshot(beforeSnapshot);

    public void Redo() => markup.ApplySnapshot(afterSnapshot);
}

/// <summary>
/// Undo action for image replacement plus optional markup snapshot transforms.
/// </summary>
public sealed class ImageAction : IUndoableAction
{
    private readonly Action<BitmapSource> setImage;
    private readonly BitmapSource beforeImage;
    private readonly BitmapSource afterImage;
    private readonly IReadOnlyList<MarkupSnapshotEntry> beforeMarkupSnapshots;
    private readonly IReadOnlyList<MarkupSnapshotEntry> afterMarkupSnapshots;
    private readonly string name;

    public ImageAction(
        string name,
        Action<BitmapSource> setImage,
        BitmapSource beforeImage,
        BitmapSource afterImage,
        IReadOnlyList<MarkupSnapshotEntry> beforeMarkupSnapshots,
        IReadOnlyList<MarkupSnapshotEntry> afterMarkupSnapshots)
    {
        this.name = name;
        this.setImage = setImage;
        this.beforeImage = beforeImage;
        this.afterImage = afterImage;
        this.beforeMarkupSnapshots = beforeMarkupSnapshots;
        this.afterMarkupSnapshots = afterMarkupSnapshots;
    }

    public string Name => name;

    public void Undo()
    {
        setImage(beforeImage);
        ApplySnapshots(beforeMarkupSnapshots);
    }

    public void Redo()
    {
        setImage(afterImage);
        ApplySnapshots(afterMarkupSnapshots);
    }

    private static void ApplySnapshots(IReadOnlyList<MarkupSnapshotEntry> snapshots)
    {
        foreach (var snapshot in snapshots)
        {
            snapshot.Markup.ApplySnapshot(snapshot.Snapshot);
        }
    }
}

/// <summary>
/// Associates a markup instance with a captured snapshot payload.
/// </summary>
public sealed record MarkupSnapshotEntry(MarkupBase Markup, object Snapshot);
