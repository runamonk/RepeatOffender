using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RepeatOffender.Core;

namespace RepeatOffender;

public partial class MainWindow : Window
{
    private const int ShowHotkeyId = 1, PasswordHotkeyId = 2;
    private const int ThumbnailWidth = 320;
    // Roughly; Avalonia's Height and ClientSize leave the title bar out.
    private const double TitleBarHeight = 32;

    private readonly ClipStore _store;
    private readonly WindowsHooks _hooks = new();
    private readonly ToastWindow _toast = new();
    private readonly Dictionary<string, Bitmap> _thumbnails = [];
    private PasterSettings _settings;
    private AppColorTheme _theme;
    // themes.json beside the settings, so themes can be edited and shared like the other apps'.
    private readonly ThemeCatalog _themes = new(Program.DataFolder);
    private bool _monitoring = true;
    private bool _hotkeysReleased;
    // A file dialog is open, so losing the focus mustn't hide the window.
    private bool _busy;
    private bool _quitting;
    // Our own copies come straight back as clipboard changes; this tells us to ignore them.
    private DateTime _ownCopyUntil;
    // Typing anywhere searches; there's no search box, the title bar shows it instead.
    private string _query = "";
    private IDisposable? _noticeTimer;
    private IDisposable? _expiryTimer;

    public MainWindow()
    {
        InitializeComponent();
        _settings = PasterSettings.Read();
        // Written straight away so there's a file to edit.
        if (!File.Exists(PasterSettings.FilePath)) _settings.Save();
        _store = new ClipStore(Path.Combine(Program.DataFolder, "clips"));
        // Anything that ran out while Repeat Offender was closed goes now.
        _store.RemoveExpired(DateTime.UtcNow);
        _store.Prune(_settings.MaxClips);

        try { _themes.Reload(_settings.ColorTheme); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        { Trace.TraceWarning("Couldn't read themes.json, so the built-in themes are used: " + e.Message); }
        _theme = _themes.Resolve(_settings.ColorTheme);
        AppThemes.Apply(_theme);

        Width = _settings.WindowWidth;
        Height = _settings.WindowHeight;
        Topmost = _settings.KeepOnTop;
        ApplyFont();
        HookTitleBarMenu();

        _hooks.ClipboardChanged += OnClipboardChanged;
        _hooks.HotkeyPressed += OnHotkey;
        _hooks.ForegroundChanged += UpdateHotkeys;
        RegisterHotkeys();

        HookPreview();
        HookDrag();
        ClipList.ContainerPrepared += (_, e) => SizeContainer(e.Container);
        ClipList.SizeChanged += (_, _) =>
        {
            foreach (var container in ClipList.GetRealizedContainers()) SizeContainer(container);
        };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
        // Right-click picks the clip under the pointer, so the menu acts on that one.
        ClipList.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(ClipList).Properties.IsRightButtonPressed
                && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true) is { DataContext: ClipItem item })
                ClipList.SelectedItem = item;
        }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) =>
        {
            if (_settings.AutoHide && !Topmost && !_busy && IsVisible) HidePaster();
        };
        // The close button only hides it; Quit in the menu or tray ends it.
        Closing += (_, e) =>
        {
            if (_quitting || e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true;
            HidePaster();
        };
        Refresh();
        UpdateTrayMenu();
        InitializeAppUpdates();
    }

    public void ShowPaster()
    {
        if (_settings.OpenAtCursor)
        {
            ApplyHeight(Screens.ScreenFromPoint(WindowsHooks.CursorPosition()));
            PlaceAtCursor();
        }
        else if (_settings.WindowX is { } x && _settings.WindowY is { } y)
        {
            Position = new PixelPoint(x, y);
            ApplyHeight(Screens.ScreenFromPoint(Position));
        }
        else ApplyHeight(Screens.ScreenFromWindow(this));
        Show();
        WindowState = WindowState.Normal;
        Activate();
        AppThemes.ApplyTitleBar(this, _theme);
        Search("");
        Select(0);
        ClipList.Focus();
    }

    public void HidePaster()
    {
        HidePreview();
        RememberWindow();
        Hide();
    }

    public void TogglePaster()
    {
        if (IsVisible && IsActive) HidePaster();
        else ShowPaster();
    }

    public void Quit()
    {
        _quitting = true;
        RememberWindow();
        _hooks.Dispose();
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    // Opens with the cursor near the top-left corner, kept inside the screen.
    private void PlaceAtCursor()
    {
        var cursor = WindowsHooks.CursorPosition();
        if ((Screens.ScreenFromPoint(cursor) ?? Screens.Primary) is not { } screen) return;
        var area = screen.WorkingArea;
        var width = (int)(Width * screen.Scaling);
        // Allow for the title bar, which Height doesn't include. A window that fits its clips
        // gets room for the most it can grow to, so it doesn't run off the bottom later.
        var height = (int)(((SizeToContent == SizeToContent.Height ? MaxHeight : Height) + TitleBarHeight) * screen.Scaling);
        var x = Math.Clamp(cursor.X - 24, area.X, Math.Max(area.X, area.Right - width));
        var y = Math.Clamp(cursor.Y - 24, area.Y, Math.Max(area.Y, area.Bottom - height));
        Position = new PixelPoint(x, y);
    }

    // The clips' font and size. Everything else keeps the theme's.
    private void ApplyFont()
    {
        if (string.IsNullOrWhiteSpace(_settings.ListFont)) ClipList.ClearValue(FontFamilyProperty);
        else ClipList.FontFamily = new FontFamily(_settings.ListFont);
        ClipList.FontSize = _settings.ListFontSize;
    }

    // With AutoHeight the window grows and shrinks to fit the clips, up to a share of the screen;
    // otherwise it's the height it was left at. Dragging the height turns fitting off until it's next shown.
    private void ApplyHeight(Avalonia.Platform.Screen? screen)
    {
        if (!_settings.AutoHeight)
        {
            ClearValue(MaxHeightProperty);
            if (SizeToContent == SizeToContent.Manual) return;
            SizeToContent = SizeToContent.Manual;
            Height = _settings.WindowHeight;
            return;
        }
        if (screen != null)
            MaxHeight = Math.Max(MinHeight, screen.WorkingArea.Height * _settings.MaxHeightPercent / 100.0 / screen.Scaling - TitleBarHeight);
        // A set Height wins over fitting, so let go of it.
        ClearValue(HeightProperty);
        SizeToContent = SizeToContent.Height;
    }

    private void RememberWindow()
    {
        if (!IsVisible || WindowState != WindowState.Normal) return;
        var settings = _settings with
        {
            // A fitted height isn't one the user picked, so the saved one stays for when fitting is off.
            WindowWidth = ClientSize.Width, WindowHeight = _settings.AutoHeight ? _settings.WindowHeight : ClientSize.Height,
            WindowX = Position.X, WindowY = Position.Y
        };
        if (settings == _settings) return;
        _settings = settings;
        _settings.Save();
    }

    private void Refresh()
    {
        // The list is about to be rebuilt, so whatever was hovered is gone.
        HidePreview();
        var query = _query;
        Title = query.Length == 0 ? "Repeat Offender" : $"Repeat Offender · “{query}”";
        var selected = (ClipList.SelectedItem as ClipItem)?.Clip.Id;
        foreach (var id in _thumbnails.Keys.Except(_store.Clips.Select(c => c.Id)).ToList())
        {
            _thumbnails[id].Dispose();
            _thumbnails.Remove(id);
        }
        var items = _store.Clips.Where(c => ClipStore.Matches(c, query))
            .Select(c => new ClipItem(c, c.Kind == ClipKind.Image ? Thumbnail(c) : null)).ToList();
        ClipList.ItemsSource = items;
        var index = items.FindIndex(i => i.Clip.Id == selected);
        Select(index < 0 ? 0 : index);

        EmptyText.IsVisible = items.Count == 0;
        EmptyText.Text = _store.Clips.Count == 0 ? "No evidence yet. Copy something." : "Nothing matches. Clean getaway.";
        var pinned = _store.PinnedCount;
        var history = _store.Clips.Count - pinned;
        var status = $"{history} {(history == 1 ? "clip" : "clips")} · {pinned} {(pinned == 1 ? "trophy" : "trophies")}";
        if (query.Trim().Length > 0) status = $"{items.Count} found · {status}";
        if (!_monitoring) status += " · not monitoring";
        StatusText.Text = status;
        ScheduleExpiry();
    }

    // One timer, set for whichever self-deleting clip is due first.
    private void ScheduleExpiry()
    {
        _expiryTimer?.Dispose();
        _expiryTimer = null;
        if (_store.NextExpiry is not { } next) return;
        var wait = next - DateTime.UtcNow;
        _expiryTimer = DispatcherTimer.RunOnce(() =>
        {
            if (_store.RemoveExpired(DateTime.UtcNow)) Refresh();
            else ScheduleExpiry();
        }, (wait < TimeSpan.Zero ? TimeSpan.Zero : wait) + TimeSpan.FromMilliseconds(50));
    }

    private static string Duration(int seconds) => seconds switch
    {
        < 60 => $"{seconds} seconds",
        _ when seconds % 3600 == 0 => seconds == 3600 ? "an hour" : $"{seconds / 3600} hours",
        _ when seconds % 60 == 0 => seconds == 60 ? "a minute" : $"{seconds / 60} minutes",
        _ => $"{seconds / 60}m {seconds % 60}s"
    };

    private Bitmap? Thumbnail(Clip clip)
    {
        if (_thumbnails.TryGetValue(clip.Id, out var cached)) return cached;
        try
        {
            using var stream = File.OpenRead(clip.FilePath);
            var full = new Bitmap(stream);
            if (full.PixelSize.Width <= ThumbnailWidth) return _thumbnails[clip.Id] = full;
            var height = Math.Max(1, full.PixelSize.Height * ThumbnailWidth / full.PixelSize.Width);
            using (full) return _thumbnails[clip.Id] = full.CreateScaledBitmap(new PixelSize(ThumbnailWidth, height));
        }
        // A missing or broken image just shows nothing.
        catch (Exception) { return null; }
    }

    // The list wraps, so a text clip is given the full width to keep it on its own row.
    // Images are tiles, sized by the "tile" style, and sit side by side.
    private void SizeContainer(Control container)
    {
        var image = container.DataContext is ClipItem { IsImage: true };
        container.Classes.Set("tile", image);
        // Square corners on request; the style's 8 otherwise.
        if (_settings.RoundedSelection) container.ClearValue(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty);
        else container.SetValue(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(0));
        if (image)
        {
            container.ClearValue(WidthProperty);
            container.ClearValue(PaddingProperty);
            return;
        }
        container.Width = Math.Max(0, ClipList.Bounds.Width - ClipList.Padding.Left - ClipList.Padding.Right
            - ClipList.BorderThickness.Left - ClipList.BorderThickness.Right);
        container.SetValue(PaddingProperty, new Thickness(10, _settings.ClipPadding));
    }

    private void Select(int index)
    {
        if (index < 0 || index >= ClipList.ItemCount)
        {
            ClipList.SelectedIndex = -1;
            return;
        }
        ClipList.SelectedIndex = index;
        ClipList.ScrollIntoView(index);
    }

    private async void OnClipboardChanged()
    {
        if (!_monitoring || DateTime.UtcNow < _ownCopyUntil || Clipboard is not { } clipboard) return;
        try
        {
            if (_hooks.ClipboardIsPrivate()) return;
            Clip? added;
            if (await clipboard.TryGetTextAsync() is { } text) added = _store.AddText(text);
            else if (await clipboard.TryGetBitmapAsync() is { } bitmap)
            {
                using (bitmap)
                {
                    using var png = new MemoryStream();
                    bitmap.Save(png, PngBitmapEncoderOptions.Default);
                    added = _store.AddImage(png.ToArray());
                }
            }
            else return;
            if (added == null) return;
            _store.Prune(_settings.MaxClips);
            Refresh();
        }
        // Another program can hold the clipboard or hand over junk; that copy is just missed.
        catch (Exception e) { Notice("Couldn't read the clipboard: " + e.Message, error: true); }
    }

    private async Task UseSelected()
    {
        if (ClipList.SelectedItem is not ClipItem item || Clipboard is not { } clipboard) return;
        try
        {
            _ownCopyUntil = DateTime.UtcNow.AddSeconds(1);
            // The image is only handed over at the flush, so keep it alive until then.
            using var bitmap = item.Clip.Text == null ? new Bitmap(item.Clip.FilePath) : null;
            if (item.Clip.Text is { } text) await clipboard.SetTextAsync(text);
            else await clipboard.SetBitmapAsync(bitmap!);
            // Puts it on the clipboard for real, so it survives this app closing.
            await clipboard.FlushAsync();
            _store.Touch(item.Clip.Id);
        }
        catch (Exception e)
        {
            Notice("Couldn't copy: " + e.Message, error: true);
            return;
        }
        Refresh();
        if (_settings.AutoHide && !Topmost) HidePaster();
    }

    // Marked so clipboard tools, Windows' clipboard history and this app all leave it alone.
    private async Task CopyPassword()
    {
        if (Clipboard is not { } clipboard) return;
        var item = new DataTransferItem();
        var password = PasswordGenerator.Generate(_settings.PasswordLength, _settings.PasswordNumbers, _settings.PasswordSymbols);
        item.SetText(password);
        foreach (var format in WindowsHooks.PrivateFormats.Append(WindowsHooks.HistoryFormat).Append("CanUploadToCloudClipboard"))
            item.Set(DataFormat.CreateBytesPlatformFormat(format), new byte[4]);
        var data = new DataTransfer();
        data.Add(item);
        try
        {
            _ownCopyUntil = DateTime.UtcNow.AddSeconds(1);
            await clipboard.SetDataAsync(data);
            await clipboard.FlushAsync();
            if (!_settings.KeepPasswords)
            {
                Notice("Password copied. No witnesses.");
                Toast("No witnesses. It isn't kept anywhere.");
                return;
            }
            // Kept here only, never in Windows' clipboard history, and for a while if asked.
            var seconds = _settings.PasswordSeconds;
            _store.AddText(password, seconds > 0 ? DateTime.UtcNow.AddSeconds(seconds) : null);
            _store.Prune(_settings.MaxClips);
            Refresh();
            Notice(seconds > 0 ? $"Password copied. It self-destructs in {Duration(seconds)}." : "Password copied.");
            Toast(seconds > 0 ? $"It self-destructs in {Duration(seconds)}." : "Kept in the history.");
        }
        catch (Exception e) { Notice("Couldn't copy the password: " + e.Message, error: true); }
    }

    // Mostly for the password hotkey, which fires while this window is hidden and the status line can't be seen.
    private void Toast(string detail)
    {
        if (!_settings.PasswordToast) return;
        var cursor = WindowsHooks.CursorPosition();
        if ((Screens.ScreenFromPoint(cursor) ?? Screens.Primary) is not { } screen) return;
        _toast.ShowToast("Password copied", detail, _settings.ToastSeconds, screen.Scaling, size => PlaceToast(size, screen, cursor));
    }

    private PixelPoint PlaceToast(PixelSize size, Avalonia.Platform.Screen screen, PixelPoint cursor)
    {
        var area = screen.WorkingArea;
        var gap = (int)(16 * screen.Scaling);
        int x, y;
        switch (_settings.ToastAt)
        {
            case ToastPlacement.TopLeft: x = area.X + gap; y = area.Y + gap; break;
            case ToastPlacement.TopRight: x = area.Right - gap - size.Width; y = area.Y + gap; break;
            case ToastPlacement.BottomLeft: x = area.X + gap; y = area.Bottom - gap - size.Height; break;
            case ToastPlacement.BottomRight: x = area.Right - gap - size.Width; y = area.Bottom - gap - size.Height; break;
            case ToastPlacement.Center: x = area.X + (area.Width - size.Width) / 2; y = area.Y + (area.Height - size.Height) / 2; break;
            default:
                // Below and right of the mouse, flipped to the other side where there's no room.
                x = cursor.X + gap;
                y = cursor.Y + gap;
                if (x + size.Width > area.Right) x = cursor.X - gap - size.Width;
                if (y + size.Height > area.Bottom) y = cursor.Y - gap - size.Height;
                break;
        }
        x = Math.Clamp(x, area.X, Math.Max(area.X, area.Right - size.Width));
        y = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - size.Height));
        return new PixelPoint(x, y);
    }

    private void DeleteSelected()
    {
        if (ClipList.SelectedItem is not ClipItem item) return;
        var index = ClipList.SelectedIndex;
        _store.Delete(item.Clip.Id);
        Refresh();
        Select(Math.Min(index, ClipList.ItemCount - 1));
    }

    private void SetKeepOnTop(bool on)
    {
        Topmost = on;
        _settings = _settings with { KeepOnTop = on };
        _settings.Save();
        UpdateTrayMenu();
    }

    private void RegisterHotkeys()
    {
        var failed = new List<string>();
        if (!string.IsNullOrWhiteSpace(_settings.Hotkey) && !_hooks.RegisterHotkey(ShowHotkeyId, _settings.Hotkey))
            failed.Add(_settings.Hotkey);
        if (!string.IsNullOrWhiteSpace(_settings.PasswordHotkey) && !_hooks.RegisterHotkey(PasswordHotkeyId, _settings.PasswordHotkey))
            failed.Add(_settings.PasswordHotkey);
        if (failed.Count > 0) Notice($"Hotkey not available: {string.Join(", ", failed)}", error: true, fade: false);
    }

    // Lets go of the hotkeys while an ignored window has the focus, so it gets those keys.
    private void UpdateHotkeys(string title)
    {
        var release = _settings.IgnoreWindows?.Any(w => !string.IsNullOrWhiteSpace(w)
            && title.Contains(w.Trim(), StringComparison.OrdinalIgnoreCase)) == true;
        if (release == _hotkeysReleased) return;
        _hotkeysReleased = release;
        if (!release)
        {
            RegisterHotkeys();
            return;
        }
        _hooks.UnregisterHotkey(ShowHotkeyId);
        _hooks.UnregisterHotkey(PasswordHotkeyId);
    }

    private void OnHotkey(int id)
    {
        if (id == ShowHotkeyId) TogglePaster();
        else if (id == PasswordHotkeyId) _ = CopyPassword();
    }

    private void Notice(string text, bool error = false, bool fade = true)
    {
        NoticeText.Text = text;
        NoticeText.Foreground = Application.Current?.Resources[error ? "AppErrorBrush" : "AppAccentBrush"] as IBrush;
        _noticeTimer?.Dispose();
        if (fade) _noticeTimer = DispatcherTimer.RunOnce(() => NoticeText.Text = "", TimeSpan.FromSeconds(5));
    }

    private void SetTheme(AppColorTheme theme)
    {
        _theme = theme;
        AppThemes.Apply(theme);
        AppThemes.ApplyTitleBar(this, theme);
        _settings = _settings with { ColorTheme = theme.Name };
        _settings.Save();
        UpdateTrayMenu();
    }

    private async Task EditThemes()
    {
        // A dialog needs a visible owner, and from the tray the window may be hidden.
        if (!IsVisible) ShowPaster();
        _busy = true;
        try
        {
            var dialog = new ThemeEditorDialog(_themes, _theme.Name);
            dialog.Opened += (_, _) => AppThemes.ApplyTitleBar(dialog, _theme);
            if (await dialog.ShowDialog<bool>(this)) SetTheme(_themes.Resolve(_theme.Name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { Notice("Could not open the themes file: " + e.Message, error: true); }
        finally
        {
            _busy = false;
            Activate();
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when _query.Length > 0:
                Search("");
                break;
            case Key.Back when _query.Length > 0:
                Search(_query[..^1]);
                break;
            case Key.Escape:
                HidePaster();
                break;
            case Key.P when e.KeyModifiers == KeyModifiers.Control:
                SetKeepOnTop(!Topmost);
                break;
            case Key.K when e.KeyModifiers == KeyModifiers.Control:
                TogglePin();
                break;
            case Key.Up when e.KeyModifiers == KeyModifiers.Control:
                MoveSelectedPin(-1);
                break;
            case Key.Down when e.KeyModifiers == KeyModifiers.Control:
                MoveSelectedPin(1);
                break;
            // Images share rows, but every arrow still steps one clip at a time, in order.
            case Key.Down or Key.Right:
                Select(Math.Min(ClipList.SelectedIndex + 1, ClipList.ItemCount - 1));
                break;
            case Key.Up or Key.Left:
                Select(Math.Max(ClipList.SelectedIndex - 1, 0));
                break;
            case Key.Enter:
                _ = UseSelected();
                break;
            case Key.Delete:
                DeleteSelected();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text) || e.Text.Any(char.IsControl)) return;
        Search(_query + e.Text);
        e.Handled = true;
    }

    private void Search(string query)
    {
        _query = query;
        Refresh();
    }

    private void ClipList_Tapped(object? sender, TappedEventArgs e)
    {
        // The end of a drag isn't a click.
        if (_dragMoved) return;
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true) != null) _ = UseSelected();
    }

    private void ClipMenu_Opening(object? sender, CancelEventArgs e)
    {
        HidePreview();
        if (ClipList.SelectedItem is not ClipItem item)
        {
            e.Cancel = true;
            return;
        }
        PinItem.Header = item.Pinned ? "Release the trophy" : "Keep as a trophy";
        NoteItem.Header = item.Clip.Note == null ? "Add a note…" : "Edit the note…";
    }

    private void Copy_Click(object? sender, RoutedEventArgs e) => _ = UseSelected();

    private void Pin_Click(object? sender, RoutedEventArgs e) => TogglePin();

    // The clip stays selected as it moves up to the trophies or back down.
    private void TogglePin()
    {
        if (ClipList.SelectedItem is not ClipItem item) return;
        if (item.Pinned) _store.Unpin(item.Clip.Id);
        else _store.Pin(item.Clip.Id);
        Refresh();
    }

    private void Delete_Click(object? sender, RoutedEventArgs e) => DeleteSelected();

    private async void Note_Click(object? sender, RoutedEventArgs e)
    {
        if (ClipList.SelectedItem is not ClipItem item) return;
        // A dialog takes the focus, which mustn't hide the window.
        _busy = true;
        try
        {
            if (await new NoteDialog(item.Clip.Note).ShowDialog<string?>(this) is not { } note) return;
            _store.SetNote(item.Clip.Id, note);
            Refresh();
        }
        finally
        {
            _busy = false;
            Activate();
        }
    }

    private async void SaveAs_Click(object? sender, RoutedEventArgs e)
    {
        if (ClipList.SelectedItem is not ClipItem item) return;
        _busy = true;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save clip",
                SuggestedFileName = item.IsImage ? "clip.png" : "clip.txt",
                DefaultExtension = item.IsImage ? "png" : "txt",
                FileTypeChoices = [item.IsImage ? FilePickerFileTypes.ImagePng : FilePickerFileTypes.TextPlain]
            });
            if (file == null) return;
            await using var target = await file.OpenWriteAsync();
            await using var source = File.OpenRead(item.Clip.FilePath);
            await source.CopyToAsync(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Notice("Couldn't save: " + ex.Message, error: true); }
        finally
        {
            _busy = false;
            Activate();
        }
    }

    private void ToggleMonitoring()
    {
        _monitoring = !_monitoring;
        Refresh();
        UpdateTrayMenu();
    }

    private async void OpenSettings()
    {
        // A dialog needs a visible owner, and from the tray the window may be hidden.
        if (!IsVisible) ShowPaster();
        _busy = true;
        // Let go of the hotkeys, or pressing the current one in the dialog would toggle this window.
        _hooks.UnregisterHotkey(ShowHotkeyId);
        _hooks.UnregisterHotkey(PasswordHotkeyId);
        try
        {
            if (await new SettingsDialog(_settings).ShowDialog<PasterSettings?>(this) is not { } settings) return;
            _settings = settings;
            _settings.Save();
            _store.Prune(_settings.MaxClips);
            ApplyFont();
            ApplyHeight(Screens.ScreenFromWindow(this));
            Refresh();
            // For the padding; containers that are kept don't get prepared again.
            foreach (var container in ClipList.GetRealizedContainers()) SizeContainer(container);
        }
        finally
        {
            _busy = false;
            NoticeText.Text = "";
            _hotkeysReleased = false;
            RegisterHotkeys();
            Activate();
        }
    }

    private void ClearHistory()
    {
        _store.ClearHistory();
        Refresh();
        Notice("Evidence destroyed.");
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) when (e is Win32Exception or IOException) { Notice("Couldn't open: " + e.Message, error: true); }
    }
}
