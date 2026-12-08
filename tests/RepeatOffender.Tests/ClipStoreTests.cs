using RepeatOffender.Core;

namespace RepeatOffender.Tests;

public sealed class ClipStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "RepeatOffenderTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static string[] Texts(ClipStore store) => store.Clips.Select(c => c.Text ?? "<image>").ToArray();

    [Fact]
    public void NewestComesFirstAndSurvivesReload()
    {
        var store = new ClipStore(_folder);
        store.AddText("one");
        store.AddText("two");
        store.AddText("three");

        Assert.Equal(["three", "two", "one"], Texts(store));
        Assert.Equal(["three", "two", "one"], Texts(new ClipStore(_folder)));
    }

    [Fact]
    public void CopyingAgainMovesToTopInsteadOfDuplicating()
    {
        var store = new ClipStore(_folder);
        store.AddText("one");
        store.AddText("two");

        Assert.NotNull(store.AddText("one"));
        Assert.Null(store.AddText("one"));
        Assert.Equal(["one", "two"], Texts(store));
        Assert.Equal(2, Directory.GetFiles(_folder, "*.txt").Length);
    }

    [Fact]
    public void BlankTextIsIgnored()
    {
        var store = new ClipStore(_folder);
        Assert.Null(store.AddText("  \r\n\t"));
        Assert.Empty(store.Clips);
    }

    [Fact]
    public void TrophiesStayOnTopAndAreNotDuplicated()
    {
        var store = new ClipStore(_folder);
        var keep = store.AddText("keep")!;
        store.Pin(keep.Id);
        store.AddText("newer");

        Assert.Null(store.AddText("keep"));
        Assert.Equal(["keep", "newer"], Texts(store));
        var reloaded = new ClipStore(_folder);
        Assert.Equal(["keep", "newer"], Texts(reloaded));
        Assert.True(reloaded.Clips[0].Pinned);
    }

    [Fact]
    public void TrophiesCanBeReorderedAndHistoryCannot()
    {
        var store = new ClipStore(_folder);
        var a = store.AddText("a")!;
        var b = store.AddText("b")!;
        var c = store.AddText("c")!;
        var loose = store.AddText("loose")!;
        foreach (var clip in new[] { a, b, c }) store.Pin(clip.Id);

        store.MovePin(a.Id, c.Id);
        Assert.Equal(["b", "c", "a", "loose"], Texts(store));
        store.MovePin(a.Id, b.Id);
        Assert.Equal(["a", "b", "c", "loose"], Texts(store));
        store.MovePin(a.Id, loose.Id);
        store.MovePin(loose.Id, a.Id);
        Assert.Equal(["a", "b", "c", "loose"], Texts(store));

        store.MovePin(c.Id, a.Id);
        Assert.Equal(["c", "a", "b", "loose"], Texts(new ClipStore(_folder)));
    }

    [Fact]
    public void NotesFollowTheClipAndGoWithIt()
    {
        var store = new ClipStore(_folder);
        var secret = store.AddText("x7Fq!")!;
        store.AddText("newer");
        store.SetNote(secret.Id, "  router admin  ");
        Assert.Equal("router admin", store.Clips.Single(c => c.Text == "x7Fq!").Note);

        // Using it again renames it, and copying it again replaces it; the note stays either way.
        store.Touch(secret.Id);
        store.AddText("newer");
        store.AddText("x7Fq!");
        var reloaded = new ClipStore(_folder);
        var clip = reloaded.Clips.Single(c => c.Text == "x7Fq!");
        Assert.Equal("router admin", clip.Note);
        Assert.True(ClipStore.Matches(clip, "ROUTER"));

        reloaded.SetNote(clip.Id, " ");
        Assert.Null(new ClipStore(_folder).Clips.Single(c => c.Text == "x7Fq!").Note);

        reloaded.SetNote(clip.Id, "again");
        reloaded.Delete(clip.Id);
        Assert.DoesNotContain("again", File.ReadAllText(Path.Combine(_folder, "notes.json")));
    }

    [Fact]
    public void UnpinnedClipGoesBackToItsPlaceByAge()
    {
        var store = new ClipStore(_folder);
        var old = store.AddText("old")!;
        store.AddText("middle");
        store.Pin(old.Id);
        store.AddText("new");

        store.Unpin(old.Id);

        Assert.Equal(["new", "middle", "old"], Texts(store));
        Assert.Equal(["new", "middle", "old"], Texts(new ClipStore(_folder)));
    }

    [Fact]
    public void PruneAndClearKeepTrophies()
    {
        var store = new ClipStore(_folder);
        var trophy = store.AddText("trophy")!;
        store.Pin(trophy.Id);
        foreach (var i in Enumerable.Range(1, 5)) store.AddText($"clip {i}");

        store.Prune(2);
        Assert.Equal(["trophy", "clip 5", "clip 4"], Texts(store));

        store.ClearHistory();
        Assert.Equal(["trophy"], Texts(store));
        Assert.Equal(["trophy"], Texts(new ClipStore(_folder)));
    }

    [Fact]
    public void TouchMovesAHistoryClipToTheTop()
    {
        var store = new ClipStore(_folder);
        var first = store.AddText("first")!;
        store.AddText("second");

        store.Touch(first.Id);

        Assert.Equal(["first", "second"], Texts(store));
        Assert.Equal(["first", "second"], Texts(new ClipStore(_folder)));
    }

    [Fact]
    public void SameImageIsKeptOnce()
    {
        var store = new ClipStore(_folder);
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
        store.AddImage(png);
        store.AddText("text");

        Assert.NotNull(store.AddImage(png));
        Assert.Equal(["<image>", "text"], Texts(store));
        Assert.Single(Directory.GetFiles(_folder, "*.png"));
        Assert.Equal(store.Clips[0].Hash, new ClipStore(_folder).Clips[0].Hash);
    }

    [Fact]
    public void ExpiredClipsRemoveThemselvesEvenAfterARestart()
    {
        var store = new ClipStore(_folder);
        var start = DateTime.UtcNow;
        store.AddText("keeper");
        store.AddText("secret", start.AddSeconds(30));

        var reloaded = new ClipStore(_folder);
        Assert.Equal(start.AddSeconds(30), reloaded.NextExpiry);
        Assert.False(reloaded.RemoveExpired(start.AddSeconds(29)));
        Assert.True(reloaded.RemoveExpired(start.AddSeconds(30)));

        Assert.Equal(["keeper"], Texts(reloaded));
        Assert.Null(reloaded.NextExpiry);
        Assert.Equal(["keeper"], Texts(new ClipStore(_folder)));
    }

    [Fact]
    public void PinningAnExpiringClipKeepsIt()
    {
        var store = new ClipStore(_folder);
        var secret = store.AddText("secret", DateTime.UtcNow.AddSeconds(-1))!;

        store.Pin(secret.Id);

        Assert.False(store.RemoveExpired(DateTime.UtcNow));
        Assert.Null(new ClipStore(_folder).Clips[0].Expires);
    }

    [Fact]
    public void UsingOrCopyingAnExpiringClipAgainKeepsItsExpiry()
    {
        var store = new ClipStore(_folder);
        var at = DateTime.UtcNow.AddMinutes(1);
        var secret = store.AddText("secret", at)!;
        store.AddText("other");

        store.Touch(secret.Id);
        Assert.Equal(at, store.Clips[0].Expires);

        store.AddText("other");
        store.AddText("secret");
        Assert.Equal(at, store.Clips[0].Expires);
        Assert.Equal(at, new ClipStore(_folder).Clips[0].Expires);
    }

    [Theory]
    [InlineData("Hello World", "world", true)]
    [InlineData("Hello World", "planet", false)]
    [InlineData("  https://example.com", ":link", true)]
    [InlineData("www.example.com", ":LINK", true)]
    [InlineData("see https://example.com", ":link", false)]
    [InlineData("anything", ":image", false)]
    [InlineData("anything", "   ", true)]
    public void SearchMatchesText(string text, string query, bool expected) =>
        Assert.Equal(expected, ClipStore.Matches(new Clip("id", ClipKind.Text, "x.txt", text, null, false), query));

    [Fact]
    public void ImageSearchFindsOnlyImages()
    {
        var image = new Clip("id", ClipKind.Image, "x.png", null, "hash", false);
        Assert.True(ClipStore.Matches(image, ":image"));
        Assert.False(ClipStore.Matches(image, "x"));
    }
}
