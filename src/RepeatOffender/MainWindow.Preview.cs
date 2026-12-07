using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace RepeatOffender;

// Hovering over a clip shows it in the preview window, after the hover time in the settings.
public partial class MainWindow
{
    private readonly PreviewWindow _preview = new();
    private ClipItem? _hovered;
    private IDisposable? _previewTimer;
    private PixelSize _previewSize;

    private void HookPreview()
    {
        ClipList.AddHandler(PointerMovedEvent, (_, e) => OnHover(e), RoutingStrategies.Bubble, handledEventsToo: true);
        ClipList.PointerExited += (_, _) => HidePreview();
        // Scrolling moves another clip under the mouse without the mouse moving.
        ClipList.AddHandler(PointerWheelChangedEvent, (_, _) => HidePreview(), RoutingStrategies.Tunnel);
    }

    private void OnHover(PointerEventArgs e)
    {
        // A dragged trophy stays selected and nothing pops up over it.
        if (Dragging) return;
        var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true)?.DataContext as ClipItem;
        // The mouse moves the selection, so Delete and Enter act on the clip it's over,
        // even after the arrow keys moved it away from the same clip.
        if (item != null && ClipList.SelectedItem != item) ClipList.SelectedItem = item;
        if (item == _hovered)
        {
            // Next to the mouse, it follows the mouse.
            if (item != null && _preview.IsVisible && _settings.PreviewAt == PreviewPlacement.Mouse)
                _preview.Position = PlacePreview(_previewSize);
            return;
        }
        HidePreview();
        _hovered = item;
        if (item == null || !_settings.Preview) return;
        if (_settings.PreviewDelay <= 0) ShowPreview(item);
        else _previewTimer = DispatcherTimer.RunOnce(() => ShowPreview(item), TimeSpan.FromMilliseconds(_settings.PreviewDelay));
    }

    private void ShowPreview(ClipItem item)
    {
        if (!IsVisible || item != _hovered) return;
        _preview.ShowClip(item, _settings.PreviewSize, _settings.PreviewMarkdown, DesktopScaling, PlacePreview);
    }

    private void HidePreview()
    {
        _previewTimer?.Dispose();
        _previewTimer = null;
        _hovered = null;
        if (_preview.IsVisible) _preview.HideClip();
    }

    // Beside the window on whichever side has room, like the old Clips, or below and right of the mouse.
    private PixelPoint PlacePreview(PixelSize size)
    {
        _previewSize = size;
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is not { } screen) return Position;
        var area = screen.WorkingArea;
        var gap = (int)(8 * DesktopScaling);
        var cursor = WindowsHooks.CursorPosition();
        int x, y;
        if (_settings.PreviewAt == PreviewPlacement.Mouse)
        {
            x = cursor.X + 2 * gap;
            y = cursor.Y + 2 * gap;
            if (x + size.Width > area.Right) x = cursor.X - gap - size.Width;
        }
        else
        {
            var width = (int)((FrameSize?.Width ?? Bounds.Width) * DesktopScaling);
            x = Position.X + width + gap;
            if (x + size.Width > area.Right) x = Position.X - gap - size.Width;
            y = Position.Y;
        }
        x = Math.Clamp(x, area.X, Math.Max(area.X, area.Right - size.Width));
        y = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - size.Height));
        // Never under the mouse: that would take the mouse off the list and hide it again.
        if (new PixelRect(x, y, size.Width, size.Height).Contains(cursor))
            y = Math.Max(area.Y, cursor.Y - 2 * gap - size.Height);
        return new PixelPoint(x, y);
    }
}
