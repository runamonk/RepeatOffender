using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;

namespace RepeatOffender;

public partial class App : Application
{
    // There's no MainWindow: closing the window only hides it, and the tray icon keeps the app alive.
    internal static MainWindow? Paster { get; private set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Paster = new MainWindow();
            var tray = new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://RepeatOffender/Assets/RepeatOffender.ico"))),
                ToolTipText = "Repeat Offender " + MainWindow.AppVersion,
                Menu = Paster.TrayMenu
            };
            tray.Clicked += (_, _) => Paster.TogglePaster();
            // Starts in the tray; the hotkey, the tray icon or starting it again shows the window.
            TrayIcon.SetIcons(this, new TrayIcons { tray });
            if (Program.StartShown) Paster.ShowPaster();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
