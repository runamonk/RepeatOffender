using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace RepeatOffender;

// Trophies can be dragged into another order; the list reorders as the mouse goes.
// Ctrl+Up and Ctrl+Down do the same from the keyboard.
public partial class MainWindow
{
    private string? _dragId;
    private Point _dragStart;
    // Set once the mouse has moved far enough to count as a drag, so letting go doesn't also copy.
    private bool _dragMoved;

    private void HookDrag()
    {
        ClipList.AddHandler(PointerPressedEvent, (_, e) =>
        {
            var point = e.GetCurrentPoint(ClipList);
            _dragMoved = false;
            _dragStart = point.Position;
            _dragId = point.Properties.IsLeftButtonPressed && ItemAt(e.Source as Visual) is { Pinned: true } item ? item.Clip.Id : null;
        }, RoutingStrategies.Tunnel);
        ClipList.AddHandler(PointerMovedEvent, (_, e) => OnDrag(e), RoutingStrategies.Tunnel, handledEventsToo: true);
        ClipList.AddHandler(PointerReleasedEvent, (_, _) => EndDrag(), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private bool Dragging => _dragId != null && _dragMoved;

    private void OnDrag(PointerEventArgs e)
    {
        if (_dragId == null) return;
        var point = e.GetCurrentPoint(ClipList);
        // Let go somewhere the release didn't reach us.
        if (!point.Properties.IsLeftButtonPressed)
        {
            EndDrag();
            return;
        }
        if (!_dragMoved)
        {
            var moved = point.Position - _dragStart;
            if (Math.Abs(moved.X) + Math.Abs(moved.Y) < 6) return;
            _dragMoved = true;
            HidePreview();
            ClipList.Cursor = new Cursor(StandardCursorType.DragMove);
        }
        // The pointer is captured by the clip it pressed on, so look for what's under it instead.
        if (ItemAt(ClipList.InputHitTest(point.Position) as Visual) is not { Pinned: true } target || target.Clip.Id == _dragId
            || ClipList.ContainerFromItem(target) is not { } container || ClipList.ItemsSource is not List<ClipItem> items) return;
        // Only past the middle of the other clip, or clips of different heights would swap back and forth.
        var later = items.IndexOf(target) > items.FindIndex(i => i.Clip.Id == _dragId);
        var at = e.GetPosition(container);
        var past = target.IsImage ? at.X > container.Bounds.Width / 2 : at.Y > container.Bounds.Height / 2;
        if (past != later) return;
        _store.MovePin(_dragId, target.Clip.Id);
        Refresh();
    }

    private void EndDrag()
    {
        _dragId = null;
        ClipList.ClearValue(CursorProperty);
    }

    // Swaps the selected trophy with the one before or after it in the list.
    private void MoveSelectedPin(int step)
    {
        if (ClipList.SelectedItem is not ClipItem { Pinned: true } item
            || ClipList.ItemsSource is not List<ClipItem> items) return;
        var to = items.IndexOf(item) + step;
        if (to < 0 || to >= items.Count || !items[to].Pinned) return;
        _store.MovePin(item.Clip.Id, items[to].Clip.Id);
        Refresh();
        ClipList.ScrollIntoView(ClipList.SelectedIndex);
    }

    private static ClipItem? ItemAt(Visual? visual) => visual?.FindAncestorOfType<ListBoxItem>(true)?.DataContext as ClipItem;
}
