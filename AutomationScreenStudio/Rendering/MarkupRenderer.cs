//------------------------------------------------------------------------------
// File: MarkupRenderer.cs
// Responsibility:
//   Maintains retained visuals for markups and performs incremental redraw/hit-test.
// Key class:
//   MarkupRenderer
// Workflow fit:
//   EditorControl delegates model-to-visual synchronization to this component.
//------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using AutomationScreenStudio.Models.Markups;

namespace AutomationScreenStudio.Rendering;

/// <summary>
/// Synchronizes markup models with retained <see cref="DrawingVisual"/> instances for efficient rendering.
/// </summary>
public sealed class MarkupRenderer
{
    private readonly MarkupVisualHost host;
    private readonly Func<Point, Point> pxToDip;
    private readonly Func<Point, Point> dipToPx;
    private readonly Dictionary<Guid, MarkupVisual> map = [];
    private ObservableCollection<MarkupBase>? markups;

    /// <summary>
    /// Creates a renderer bound to the provided visual host and coordinate converters.
    /// </summary>
    public MarkupRenderer(MarkupVisualHost host, Func<Point, Point> pxToDip, Func<Point, Point> dipToPx)
    {
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        this.pxToDip = pxToDip ?? throw new ArgumentNullException(nameof(pxToDip));
        this.dipToPx = dipToPx ?? throw new ArgumentNullException(nameof(dipToPx));
    }

    /// <summary>
    /// Attaches to a markup collection and starts incremental visual synchronization.
    /// </summary>
    public void Attach(ObservableCollection<MarkupBase> markups)
    {
        ArgumentNullException.ThrowIfNull(markups);

        Detach();
        this.markups = markups;
        markups.CollectionChanged += OnCollectionChanged;

        foreach (var markup in markups)
        {
            AttachMarkup(markup);
        }
    }

    /// <summary>
    /// Detaches from the current collection and clears retained visuals.
    /// </summary>
    public void Detach()
    {
        if (markups is null)
        {
            return;
        }

        markups.CollectionChanged -= OnCollectionChanged;

        foreach (var markup in markups)
        {
            markup.PropertyChanged -= OnMarkupPropertyChanged;
        }

        markups = null;
        map.Clear();
        host.Clear();
    }

    /// <summary>
    /// Forces redraw of all attached markups.
    /// </summary>
    public void RedrawAll()
    {
        if (markups is null)
        {
            return;
        }

        foreach (var markup in markups)
        {
            RedrawMarkup(markup);
        }
    }

    /// <summary>
    /// Finds the topmost markup hit at a DIP-space point.
    /// </summary>
    public MarkupBase? HitTestDip(Point dipPoint)
    {
        if (markups is null)
        {
            return null;
        }

        var pointPx = dipToPx(dipPoint);

        for (var i = markups.Count - 1; i >= 0; i--)
        {
            var markup = markups[i];
            if (!map.TryGetValue(markup.Id, out var visual))
            {
                continue;
            }

            var bounds = visual.BoundsDip;
            bounds.Inflate(4, 4);

            if (bounds.Contains(dipPoint) && markup.HitTestPx(pointPx, 6))
            {
                return markup;
            }
        }

        return null;
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var visual in map.Values)
            {
                host.Remove(visual.Visual);
            }

            map.Clear();

            if (markups is not null)
            {
                foreach (var markup in markups)
                {
                    AttachMarkup(markup);
                }
            }

            return;
        }

        if (e.OldItems is not null)
        {
            foreach (var markup in e.OldItems.OfType<MarkupBase>())
            {
                DetachMarkup(markup);
            }
        }

        if (e.NewItems is not null)
        {
            foreach (var markup in e.NewItems.OfType<MarkupBase>())
            {
                AttachMarkup(markup);
            }
        }
    }

    private void AttachMarkup(MarkupBase markup)
    {
        markup.PropertyChanged += OnMarkupPropertyChanged;

        var visual = new MarkupVisual(markup.Id);
        map[markup.Id] = visual;
        host.Add(visual.Visual);
        visual.Redraw(markup, pxToDip);
    }

    private void DetachMarkup(MarkupBase markup)
    {
        markup.PropertyChanged -= OnMarkupPropertyChanged;

        if (map.Remove(markup.Id, out var visual))
        {
            host.Remove(visual.Visual);
        }
    }

    private void OnMarkupPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is MarkupBase markup)
        {
            RedrawMarkup(markup);
        }
    }

    private void RedrawMarkup(MarkupBase markup)
    {
        if (map.TryGetValue(markup.Id, out var visual))
        {
            visual.Redraw(markup, pxToDip);
        }
    }
}
