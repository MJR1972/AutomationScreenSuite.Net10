//------------------------------------------------------------------------------
// File: MarkupVisualHost.cs
// Responsibility:
//   FrameworkElement host for retained DrawingVisual children representing markups.
//------------------------------------------------------------------------------

using System.Windows;
using System.Windows.Media;

namespace AutomationScreenStudio.Rendering;

/// <summary>
/// Visual host that owns markup <see cref="DrawingVisual"/> instances.
/// </summary>
public sealed class MarkupVisualHost : FrameworkElement
{
    private readonly VisualCollection children;

    /// <summary>
    /// Creates a new visual host for retained markup drawing.
    /// </summary>
    public MarkupVisualHost()
    {
        children = new VisualCollection(this);
        SnapsToDevicePixels = true;
        IsHitTestVisible = true;
    }

    protected override int VisualChildrenCount => children.Count;

    protected override Visual GetVisualChild(int index) => children[index];

    /// <summary>
    /// Adds a markup visual to the retained visual tree.
    /// </summary>
    public void Add(DrawingVisual visual) => children.Add(visual);

    /// <summary>
    /// Removes a markup visual from the retained visual tree.
    /// </summary>
    public void Remove(DrawingVisual visual) => children.Remove(visual);

    /// <summary>
    /// Clears all retained markup visuals.
    /// </summary>
    public void Clear() => children.Clear();

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
    }
}
