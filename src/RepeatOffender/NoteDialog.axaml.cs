using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace RepeatOffender;

// Closes with the note's text on Save, or null on Cancel.
public partial class NoteDialog : Window
{
    // Avalonia's runtime XAML loader needs a public parameterless constructor.
    public NoteDialog()
    {
        InitializeComponent();
    }

    internal NoteDialog(string? note) : this()
    {
        Memo.Text = note;
        Opened += (_, _) =>
        {
            Memo.Focus();
            Memo.CaretIndex = Memo.Text?.Length ?? 0;
        };
        // Enter makes a new line, so Ctrl+Enter saves.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Control) Close(Memo.Text ?? "");
            else return;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private void Save_Click(object? sender, RoutedEventArgs e) => Close(Memo.Text ?? "");

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();
}
