using Microsoft.Win32;

namespace RepeatOffender;

// The current user's Run key, so no admin rights are needed. Windows is the record,
// not settings.json, so the setting can't disagree with what actually happens.
internal static class StartWithWindows
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "RepeatOffender";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    // Only on when it starts this copy; an entry left by a copy that has since moved counts as off.
    public static bool IsOn
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return false;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    // An entry from when it was Serial Paster: replaced with one that starts this copy.
    public static void MoveOldEntry()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key?.GetValue("SerialPaster") == null) return;
        key.DeleteValue("SerialPaster");
        key.SetValue(Name, Command);
    }

    public static void Set(bool on)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(Name, Command);
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
