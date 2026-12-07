using System.Text.Json;
using System.Text.Json.Serialization;
using RepeatOffender.Core;

namespace RepeatOffender;

// Where a clip's preview opens: beside the window, on whichever side has room, or next to the mouse.
internal enum PreviewPlacement { Window, Mouse }

// Where the toast shows: next to the mouse, or on the mouse's screen. Same order as the settings list.
internal enum ToastPlacement { Mouse, TopLeft, TopRight, BottomLeft, BottomRight, Center }

// Hotkeys look like "Ctrl+Alt+V"; null or "" turns one off.
// While a window whose title contains one of IgnoreWindows has the focus, the hotkeys are let go
// so that window gets the keys instead (remote desktops, games, VMs).
// AutoHide hides the window when it loses focus, unless it's kept on top.
// PreviewSize is the preview's largest width and height; PreviewDelay is how long to hover first, in milliseconds.
// PreviewMarkdown shows text that looks like Markdown formatted.
// KeepPasswords puts generated passwords in the history; they delete themselves after PasswordSeconds (0 keeps them).
// PasswordToast shows a toast when one is copied, at ToastAt, for ToastSeconds.
// ListFont and ListFontSize are for the clips; null is the theme's font (Inter). ClipPadding is the space
// above and below each text clip, in pixels. RoundedSelection rounds the corners of the clips' highlight.
// AutoHeight fits the window's height to the clips, up to MaxHeightPercent of the screen's height.
// AutoUpdateApp installs new releases from GitHub, looking every AppCheckHours; AppCheckUtc is when it last looked.
// LastVersion is the version that last ran, so the first start after an update can say so.
internal sealed record PasterSettings(string? ColorTheme = null, string? Hotkey = "Ctrl+Alt+V", string? PasswordHotkey = null,
    int MaxClips = 200, bool AutoHide = true, bool OpenAtCursor = true, bool KeepOnTop = false, string[]? IgnoreWindows = null,
    int PasswordLength = 20, bool PasswordNumbers = true, bool PasswordSymbols = true,
    double WindowWidth = 380, double WindowHeight = 560, int? WindowX = null, int? WindowY = null,
    bool Preview = true, PreviewPlacement PreviewAt = PreviewPlacement.Window, int PreviewSize = 480, int PreviewDelay = 500,
    bool KeepPasswords = false, int PasswordSeconds = 60,
    bool PasswordToast = true, ToastPlacement ToastAt = ToastPlacement.Mouse, double ToastSeconds = 2,
    string? ListFont = null, double ListFontSize = 14, int ClipPadding = 6, bool AutoHeight = false, int MaxHeightPercent = 60,
    bool PreviewMarkdown = true, bool RoundedSelection = true,
    bool AutoUpdateApp = true, int AppCheckHours = 24, DateTime? AppCheckUtc = null, string? LastVersion = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        // Keeps the + in "Ctrl+Alt+V" as it is instead of escaping it; the file is meant for hand editing.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string FilePath => Path.Combine(Program.DataFolder, "settings.json");

    public static PasterSettings Read()
    {
        try { return JsonSerializer.Deserialize<PasterSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save() => AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
}
