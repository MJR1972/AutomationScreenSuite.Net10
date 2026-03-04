//------------------------------------------------------------------------------
// File: MarkupBase.cs
// Responsibility:
//   Defines shared markup contract/state and snapshot capabilities for undo/redo.
// Key types:
//   IMarkup, MarkupBase
//------------------------------------------------------------------------------

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace AutomationScreenStudio.Models.Markups;

/// <summary>
/// Common markup contract used by renderer, hit-testing, and interaction logic.
/// </summary>
public interface IMarkup
{
    Guid Id { get; }

    Color StrokeColor { get; set; }

    double StrokeThickness { get; set; }

    bool IsSelected { get; set; }

    Rect GetBoundsPx();

    bool HitTestPx(Point pPx, double tolerancePx);

    void MoveByPx(double dxPx, double dyPx);
}

/// <summary>
/// Base class for concrete markups with shared style and notification behavior.
/// </summary>
public abstract class MarkupBase : INotifyPropertyChanged, IMarkup
{
    private Color strokeColor = Colors.Red;
    private double strokeThickness = 2.0;
    private bool isSelected;

    protected MarkupBase()
    {
        Id = Guid.NewGuid();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; }

    public Color StrokeColor
    {
        get => strokeColor;
        set => SetProperty(ref strokeColor, value);
    }

    public double StrokeThickness
    {
        get => strokeThickness;
        set => SetProperty(ref strokeThickness, value);
    }

    public bool IsSelected
    {
        get => isSelected;
        set => SetProperty(ref isSelected, value);
    }

    public abstract Rect GetBoundsPx();

    public abstract bool HitTestPx(Point pPx, double tolerancePx);

    public abstract void MoveByPx(double dxPx, double dyPx);

    public abstract object CreateSnapshot();

    public abstract void ApplySnapshot(object snapshot);

    public bool SnapshotEquals(object snapshot) => Equals(CreateSnapshot(), snapshot);

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    protected void RaisePropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
