using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace RepeatOffender;

public partial class ToastWindow : Window
{
    private IDisposable? _timer;

    public ToastWindow()
    {
        InitializeComponent();
    }

    // place gets the toast's size in pixels and says where its top-left corner goes.
    internal void ShowToast(string heading, string detail, double seconds, double scaling, Func<PixelSize, PixelPoint> place)
    {
        Heading.Text = heading;
        Detail.Text = detail;
        Frame.Measure(Size.Infinity);
        var desired = Frame.DesiredSize;
        Position = place(new PixelSize((int)Math.Ceiling(desired.Width * scaling), (int)Math.Ceiling(desired.Height * scaling)));
        Show();
        // A second toast before the first has gone just restarts the clock.
        _timer?.Dispose();
        _timer = DispatcherTimer.RunOnce(Hide, TimeSpan.FromSeconds(seconds));
    }
}
