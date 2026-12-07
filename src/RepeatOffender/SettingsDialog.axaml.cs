using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using RepeatOffender.Core;

namespace RepeatOffender;

public partial class SettingsDialog : Window
{
    private readonly PasterSettings _settings = new();
    private readonly bool _startsWithWindows;
    private const string DefaultFont = "Default (Inter)";

    // Avalonia's runtime XAML loader needs a public parameterless constructor.
    public SettingsDialog()
    {
        InitializeComponent();
    }

    internal SettingsDialog(PasterSettings settings) : this()
    {
        _settings = settings;
        MaxClips.Value = settings.MaxClips;
        AutoHide.IsChecked = settings.AutoHide;
        OpenAtCursor.IsChecked = settings.OpenAtCursor;
        _startsWithWindows = RepeatOffender.StartWithWindows.IsOn;
        StartWithWindows.IsChecked = _startsWithWindows;
        AutoUpdateApp.IsChecked = settings.AutoUpdateApp;
        AppCheckHours.Value = settings.AppCheckHours;
        AutoUpdateAppHint.Text = $"Installs new releases from GitHub by itself. You have version {MainWindow.AppVersion}.";
        UpdateAppCheckRow();
        AutoUpdateApp.IsCheckedChanged += (_, _) => UpdateAppCheckRow();
        Hotkey.Text = settings.Hotkey;
        PasswordHotkey.Text = settings.PasswordHotkey;
        IgnoreWindows.Text = string.Join(Environment.NewLine, settings.IgnoreWindows ?? []);
        PasswordLength.Value = settings.PasswordLength;
        PasswordNumbers.IsChecked = settings.PasswordNumbers;
        PasswordSymbols.IsChecked = settings.PasswordSymbols;
        KeepPasswords.IsChecked = settings.KeepPasswords;
        PasswordSeconds.Value = settings.PasswordSeconds;
        UpdatePasswordSecondsRow();
        KeepPasswords.IsCheckedChanged += (_, _) => UpdatePasswordSecondsRow();
        PasswordToast.IsChecked = settings.PasswordToast;
        ToastAt.SelectedIndex = (int)settings.ToastAt;
        ToastSeconds.Value = (decimal)settings.ToastSeconds;
        UpdateToastRows();
        PasswordToast.IsCheckedChanged += (_, _) => UpdateToastRows();
        // The theme's font first, then every font Windows has.
        var fonts = FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        ListFont.ItemsSource = fonts.Prepend(DefaultFont).ToList();
        ListFont.SelectedItem = string.IsNullOrWhiteSpace(settings.ListFont) ? DefaultFont : settings.ListFont;
        if (ListFont.SelectedIndex < 0) ListFont.SelectedIndex = 0;
        ListFontSize.Value = (decimal)settings.ListFontSize;
        ClipPadding.Value = settings.ClipPadding;
        RoundedSelection.IsChecked = settings.RoundedSelection;
        ListFont.SelectionChanged += (_, _) => UpdateFontSample();
        ListFontSize.ValueChanged += (_, _) => UpdateFontSample();
        UpdateFontSample();
        AutoHeight.IsChecked = settings.AutoHeight;
        MaxHeightPercent.Value = settings.MaxHeightPercent;
        UpdateMaxHeightRow();
        AutoHeight.IsCheckedChanged += (_, _) => UpdateMaxHeightRow();
        Preview.IsChecked = settings.Preview;
        PreviewAtWindow.IsChecked = settings.PreviewAt == PreviewPlacement.Window;
        PreviewAtMouse.IsChecked = settings.PreviewAt == PreviewPlacement.Mouse;
        PreviewSize.Value = settings.PreviewSize;
        PreviewDelay.Value = settings.PreviewDelay;
        PreviewMarkdown.IsChecked = settings.PreviewMarkdown;
        UpdatePreviewRows();
        Preview.IsCheckedChanged += (_, _) => UpdatePreviewRows();

        Hotkey.AddHandler(KeyDownEvent, RecordHotkey, RoutingStrategies.Tunnel);
        PasswordHotkey.AddHandler(KeyDownEvent, RecordHotkey, RoutingStrategies.Tunnel);
        PasswordLength.ValueChanged += (_, _) => UpdateSample();
        PasswordNumbers.IsCheckedChanged += (_, _) => UpdateSample();
        PasswordSymbols.IsCheckedChanged += (_, _) => UpdateSample();
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        }, RoutingStrategies.Tunnel);
        UpdateSample();
    }

    // Fade the whole group; disabled boxes alone turn into grey blocks next to bright labels.
    private void UpdatePreviewRows()
    {
        var on = Preview.IsChecked == true;
        PreviewRows.IsEnabled = on;
        PreviewRows.Opacity = on ? 1 : 0.4;
    }

    private void UpdateAppCheckRow()
    {
        var on = AutoUpdateApp.IsChecked == true;
        AppCheckRow.IsEnabled = on;
        AppCheckRow.Opacity = on ? 1 : 0.4;
    }

    private void UpdatePasswordSecondsRow()
    {
        var on = KeepPasswords.IsChecked == true;
        PasswordSecondsRow.IsEnabled = on;
        PasswordSecondsRow.Opacity = on ? 1 : 0.4;
    }

    private void UpdateFontSample()
    {
        if (ListFont.SelectedItem is string name && name != DefaultFont) FontSample.FontFamily = new FontFamily(name);
        else FontSample.ClearValue(FontFamilyProperty);
        FontSample.FontSize = (double)(ListFontSize.Value ?? 14);
    }

    private void UpdateMaxHeightRow()
    {
        var on = AutoHeight.IsChecked == true;
        MaxHeightRow.IsEnabled = on;
        MaxHeightRow.Opacity = on ? 1 : 0.4;
    }

    private void UpdateToastRows()
    {
        var on = PasswordToast.IsChecked == true;
        ToastRows.IsEnabled = on;
        ToastRows.Opacity = on ? 1 : 0.4;
    }

    private void UpdateSample() => PasswordSample.Text = PasswordGenerator.Generate(
        (int)(PasswordLength.Value ?? 20), PasswordNumbers.IsChecked == true, PasswordSymbols.IsChecked == true);

    // Turns the keys pressed into "Ctrl+Alt+V". Tab and Escape keep their usual jobs.
    private void RecordHotkey(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || e.Key is Key.Tab or Key.Escape) return;
        e.Handled = true;
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Back or Key.Delete)
        {
            box.Text = "";
            return;
        }
        if (KeyName(e.Key) is not { } key) return;
        var parts = new List<string>();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta)) parts.Add("Win");
        parts.Add(key);
        var gesture = string.Join("+", parts);
        // A key on its own would swallow ordinary typing, so wait for a modifier.
        if (Core.Hotkey.TryParse(gesture, out _, out _)) box.Text = gesture;
    }

    // Only the keys Hotkey.TryParse understands; modifiers on their own give null.
    private static string? KeyName(Key key) => key switch
    {
        >= Key.A and <= Key.Z => key.ToString(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.F1 and <= Key.F24 => key.ToString(),
        Key.Space => "Space", Key.Insert => "Insert", Key.Home => "Home", Key.End => "End",
        Key.PageUp => "PageUp", Key.PageDown => "PageDown", Key.OemTilde => "`",
        _ => null
    };

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        // Saved to Windows straight away; it isn't part of settings.json. Only when changed,
        // so saving here never removes an entry that starts another copy.
        try
        {
            if ((StartWithWindows.IsChecked == true) != _startsWithWindows)
                RepeatOffender.StartWithWindows.Set(StartWithWindows.IsChecked == true);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            StartupError.Text = "Couldn't change the startup setting: " + error.Message;
            StartupError.IsVisible = true;
            return;
        }
        string? Gesture(TextBox box) => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text;
        var ignore = (IgnoreWindows.Text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Close(_settings with
        {
            MaxClips = (int)(MaxClips.Value ?? 200),
            AutoHide = AutoHide.IsChecked == true,
            OpenAtCursor = OpenAtCursor.IsChecked == true,
            AutoUpdateApp = AutoUpdateApp.IsChecked == true,
            AppCheckHours = (int)(AppCheckHours.Value ?? 24),
            Hotkey = Gesture(Hotkey),
            PasswordHotkey = Gesture(PasswordHotkey),
            IgnoreWindows = ignore.Length == 0 ? null : ignore,
            PasswordLength = (int)(PasswordLength.Value ?? 20),
            PasswordNumbers = PasswordNumbers.IsChecked == true,
            PasswordSymbols = PasswordSymbols.IsChecked == true,
            KeepPasswords = KeepPasswords.IsChecked == true,
            PasswordSeconds = (int)(PasswordSeconds.Value ?? 60),
            PasswordToast = PasswordToast.IsChecked == true,
            ToastAt = ToastAt.SelectedIndex >= 0 ? (ToastPlacement)ToastAt.SelectedIndex : ToastPlacement.Mouse,
            ToastSeconds = (double)(ToastSeconds.Value ?? 2),
            ListFont = ListFont.SelectedItem is string font && font != DefaultFont ? font : null,
            ListFontSize = (double)(ListFontSize.Value ?? 14),
            ClipPadding = (int)(ClipPadding.Value ?? 6),
            RoundedSelection = RoundedSelection.IsChecked == true,
            AutoHeight = AutoHeight.IsChecked == true,
            MaxHeightPercent = (int)(MaxHeightPercent.Value ?? 60),
            Preview = Preview.IsChecked == true,
            PreviewAt = PreviewAtMouse.IsChecked == true ? PreviewPlacement.Mouse : PreviewPlacement.Window,
            PreviewSize = (int)(PreviewSize.Value ?? 480),
            PreviewDelay = (int)(PreviewDelay.Value ?? 500),
            PreviewMarkdown = PreviewMarkdown.IsChecked == true
        });
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();
}
