using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Threading;

namespace RepeatOffender;

// The one menu, shown from the tray icon and from right-clicking the title bar.
public partial class MainWindow
{
    private const uint WmContextMenu = 0x007B;

    // Checked is null for a plain item. Items makes a submenu.
    private sealed record Command(string Header, Action? Run = null, bool? Checked = null, bool Radio = false,
        string? Gesture = null, Command[]? Items = null);

    private static readonly Command Separator = new("-");

    // The tray's menu. It's rebuilt whenever a check mark changes.
    internal NativeMenu TrayMenu { get; } = new();

    private IEnumerable<Command> Commands(bool tray)
    {
        if (tray) yield return new("Show Repeat Offender", ShowPaster);
        yield return new("Keep on top", () => SetKeepOnTop(!Topmost), Topmost, Gesture: "Ctrl+P");
        yield return new("Monitor clipboard", ToggleMonitoring, _monitoring);
        yield return new("Generate password", () => _ = CopyPassword());
        yield return Separator;
        yield return new("Theme", Items: _themes.Themes.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => new Command(t.Name, () => SetTheme(t), t.Name == _theme.Name, Radio: true))
            .Append(Separator).Append(new Command("Edit themes…", () => _ = EditThemes())).ToArray());
        yield return new("Settings…", OpenSettings);
        yield return new("Check for updates", () => _ = CheckNow());
        yield return new("Open evidence locker", () => Open(_store.Folder));
        yield return Separator;
        yield return new("Destroy the evidence", Items: [new("Yes, every clip but the trophies", ClearHistory)]);
        yield return Separator;
        yield return new("Quit", Quit);
    }

    private void UpdateTrayMenu()
    {
        TrayMenu.Items.Clear();
        foreach (var command in Commands(tray: true)) TrayMenu.Items.Add(ToNative(command));
    }

    private static NativeMenuItemBase ToNative(Command command)
    {
        if (command == Separator) return new NativeMenuItemSeparator();
        var item = new NativeMenuItem(command.Header) { ToggleType = ToggleType(command), IsChecked = command.Checked == true };
        if (command.Run is { } run) item.Click += (_, _) => run();
        if (command.Items is { } items)
        {
            item.Menu = new NativeMenu();
            foreach (var child in items) item.Menu.Items.Add(ToNative(child));
        }
        return item;
    }

    private static MenuItemToggleType ToggleType(Command command) => command.Checked == null ? MenuItemToggleType.None
        : command.Radio ? MenuItemToggleType.Radio : MenuItemToggleType.CheckBox;

    private static Control ToMenuItem(Command command)
    {
        if (command == Separator) return new Separator();
        var item = new MenuItem
        {
            Header = command.Header,
            ToggleType = ToggleType(command),
            IsChecked = command.Checked == true,
            InputGesture = command.Gesture == null ? null : KeyGesture.Parse(command.Gesture)
        };
        if (command.Run is { } run) item.Click += (_, _) => run();
        if (command.Items is { } items) item.ItemsSource = items.Select(ToMenuItem).ToList();
        return item;
    }

    // Right-clicking the title bar shows our menu instead of Windows' system menu,
    // which Alt+Space still opens.
    private void HookTitleBarMenu() => Win32Properties.AddWndProcHookCallback(this,
        (IntPtr window, uint message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            // lParam is the screen point, or -1 from the keyboard. Only clicks above the content are the title bar's.
            if (message != WmContextMenu || lParam == -1) return IntPtr.Zero;
            var point = new PixelPoint((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));
            if (this.PointToClient(point).Y >= 0) return IntPtr.Zero;
            handled = true;
            // Not from inside the window message; the popup won't open there.
            Dispatcher.UIThread.Post(ShowWindowMenu);
            return IntPtr.Zero;
        });

    // Drops down from the title bar where it was clicked.
    private void ShowWindowMenu()
    {
        var x = Math.Max(0, this.PointToClient(WindowsHooks.CursorPosition()).X);
        var menu = new MenuFlyout
        {
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = PopupAnchor.TopLeft,
            PlacementGravity = PopupGravity.BottomRight,
            HorizontalOffset = x,
            ItemsSource = Commands(tray: false).Select(ToMenuItem).ToList()
        };
        menu.ShowAt(Root);
    }
}
