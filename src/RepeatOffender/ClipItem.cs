using Avalonia.Media.Imaging;
using RepeatOffender.Core;

namespace RepeatOffender;

// What the list shows for one clip.
internal sealed class ClipItem(Clip clip, Bitmap? thumbnail)
{
    private const int PreviewLength = 4000;

    public Clip Clip => clip;
    public bool Pinned => clip.Pinned;
    public bool IsImage => clip.Kind == ClipKind.Image;
    public Bitmap? Thumbnail => thumbnail;
    public bool Expires => clip.Expires != null;
    public string? ExpiresTip => clip.Expires is { } at ? $"Self-destructs at {at.ToLocalTime():t}. Ctrl+T keeps it." : null;

    // The list shows three lines at most, so there's no point handing it a novel.
    public string Preview => clip.Text is { } text ? Shorten(text.Trim().Replace('\t', ' '), 400) : "";

    // For the preview window, which has more room than the list.
    public string? PreviewText => clip.Text is { } text ? Shorten(text, PreviewLength) : null;

    private static string Shorten(string text, int length) => text.Length <= length ? text : text[..length] + "…";
}
