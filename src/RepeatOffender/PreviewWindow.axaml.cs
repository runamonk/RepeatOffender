using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using RepeatOffender.Core;

namespace RepeatOffender;

public partial class PreviewWindow : Window
{
    public PreviewWindow()
    {
        InitializeComponent();
    }

    // place gets the preview's size in pixels and says where its top-left corner goes.
    internal void ShowClip(ClipItem item, int size, bool markdown, double scaling, Func<PixelSize, PixelPoint> place)
    {
        ClearImage();
        markdown = markdown && !item.IsImage && MarkdownDetector.LooksLikeMarkdown(item.Clip.Text);
        PreviewText.IsVisible = !item.IsImage && !markdown;
        PreviewImage.IsVisible = item.IsImage;
        PreviewMarkdown.IsVisible = markdown;
        PreviewText.Text = markdown ? null : item.PreviewText;
        PreviewMarkdown.Child = markdown ? MarkdownView.Build(item.PreviewText ?? "", PreviewText.FontSize) : null;
        PreviewText.MaxWidth = PreviewText.MaxHeight = size;
        PreviewMarkdown.MaxWidth = PreviewMarkdown.MaxHeight = size;
        PreviewImage.MaxWidth = PreviewImage.MaxHeight = size;
        NoteFrame.IsVisible = item.Clip.Note != null;
        NoteText.Text = item.Clip.Note;
        NoteText.MaxWidth = size;
        if (item.IsImage)
        {
            // The full image, not the list's thumbnail, so a big preview stays sharp.
            try { PreviewImage.Source = new Bitmap(item.Clip.FilePath); }
            catch (Exception) { return; }
        }

        // Measured before showing, so it can be placed where it fits.
        Frame.Measure(Size.Infinity);
        var desired = Frame.DesiredSize;
        Position = place(new PixelSize((int)Math.Ceiling(desired.Width * scaling), (int)Math.Ceiling(desired.Height * scaling)));
        Show();
    }

    internal void HideClip()
    {
        Hide();
        ClearImage();
        PreviewMarkdown.Child = null;
    }

    private void ClearImage()
    {
        var old = PreviewImage.Source as Bitmap;
        PreviewImage.Source = null;
        old?.Dispose();
    }
}
