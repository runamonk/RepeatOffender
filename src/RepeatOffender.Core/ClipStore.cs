using System.Security.Cryptography;
using System.Text.Json;

namespace RepeatOffender.Core;

public enum ClipKind { Text, Image }

// Text is null for images. Hash is only kept for images, to spot the same picture copied twice.
// Expires (UTC) is set on a clip that deletes itself, such as a generated password.
// Note is the user's own reminder of what the clip is for.
public sealed record Clip(string Id, ClipKind Kind, string FilePath, string? Text, string? Hash, bool Pinned, DateTime? Expires = null, string? Note = null);

// One file per clip: text as .txt, images as .png. File names start with the time they were
// copied, so newest first is just reverse name order. Pinned clips (trophies) are listed in pins.json,
// and clips that delete themselves in expiring.json, so a restart doesn't make them permanent.
// Notes are kept in notes.json.
public sealed class ClipStore
{
    private const string PinsFile = "pins.json";
    private const string ExpiringFile = "expiring.json";
    private const string NotesFile = "notes.json";
    private readonly List<Clip> _clips = [];

    public string Folder { get; }

    // Trophies first in pin order, then the rest newest first.
    public IReadOnlyList<Clip> Clips => _clips;
    public int PinnedCount => _clips.Count(c => c.Pinned);

    public ClipStore(string folder)
    {
        Folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(Folder);
        Load();
    }

    public void Load()
    {
        _clips.Clear();
        var found = Directory.EnumerateFiles(Folder)
            .Select(Read).OfType<Clip>().ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var id in ReadPins())
            if (found.Remove(id, out var clip)) _clips.Add(clip with { Pinned = true });
        var expiring = ReadJson<Dictionary<string, DateTime>>(ExpiringFile) ?? [];
        _clips.AddRange(found.Values.OrderByDescending(c => c.Id, StringComparer.Ordinal)
            .Select(c => expiring.TryGetValue(c.Id, out var at) ? c with { Expires = at } : c));
        var notes = ReadJson<Dictionary<string, string>>(NotesFile) ?? [];
        for (var i = 0; i < _clips.Count; i++)
            if (notes.TryGetValue(_clips[i].Id, out var note)) _clips[i] = _clips[i] with { Note = note };
    }

    // Null when nothing changed: blank text, a trophy, or what's already on top.
    // With expires, the clip deletes itself then (see RemoveExpired).
    public Clip? AddText(string text, DateTime? expires = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        // Copying a self-deleting clip again doesn't make it permanent.
        expires ??= _clips.FirstOrDefault(c => c.Kind == ClipKind.Text && c.Text == text)?.Expires;
        var clip = Add(c => c.Kind == ClipKind.Text && c.Text == text, ".txt",
            path => AtomicFile.WriteAllText(path, text), (id, path) => new Clip(id, ClipKind.Text, path, text, null, false, expires));
        if (clip?.Expires != null) WriteExpiring();
        return clip;
    }

    public Clip? AddImage(byte[] png)
    {
        var hash = Convert.ToHexString(SHA256.HashData(png));
        return Add(c => c.Kind == ClipKind.Image && c.Hash == hash, ".png",
            path => AtomicFile.WriteAllBytes(path, png), (id, path) => new Clip(id, ClipKind.Image, path, null, hash, false));
    }

    // A copy of something already here moves it to the top instead of adding it twice.
    private Clip? Add(Func<Clip, bool> same, string extension, Action<string> write, Func<string, string, Clip> create)
    {
        var existing = _clips.FirstOrDefault(same);
        if (existing is { Pinned: true }) return null;
        if (existing != null && _clips.IndexOf(existing) == PinnedCount) return null;
        if (existing != null) Delete(existing.Id);

        var id = NewId();
        var path = Path.Combine(Folder, id + extension);
        write(path);
        // Copying it again keeps its note.
        var clip = create(id, path) with { Note = existing?.Note };
        _clips.Insert(PinnedCount, clip);
        if (clip.Note != null) WriteNotes();
        return clip;
    }

    // Moves a history clip back to the top, for when it's used again. Trophies stay put.
    public void Touch(string id)
    {
        var clip = Find(id);
        if (clip == null || clip.Pinned || _clips.IndexOf(clip) == PinnedCount) return;
        var newId = NewId();
        var path = Path.Combine(Folder, newId + Path.GetExtension(clip.FilePath));
        File.Move(clip.FilePath, path);
        _clips.Remove(clip);
        _clips.Insert(PinnedCount, clip with { Id = newId, FilePath = path });
        if (clip.Expires != null) WriteExpiring();
        if (clip.Note != null) WriteNotes();
    }

    public void Delete(string id)
    {
        if (Find(id) is not { } clip) return;
        File.Delete(clip.FilePath);
        _clips.Remove(clip);
        if (clip.Pinned) WritePins();
        if (clip.Expires != null) WriteExpiring();
        if (clip.Note != null) WriteNotes();
    }

    // Blank removes the note.
    public void SetNote(string id, string? note)
    {
        if (Find(id) is not { } clip) return;
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note == clip.Note) return;
        _clips[_clips.IndexOf(clip)] = clip with { Note = note };
        WriteNotes();
    }

    // A trophy is kept, so pinning a self-deleting clip makes it permanent.
    public void Pin(string id)
    {
        if (Find(id) is not { Pinned: false } clip) return;
        _clips.Remove(clip);
        _clips.Insert(PinnedCount, clip with { Pinned = true, Expires = null });
        WritePins();
        if (clip.Expires != null) WriteExpiring();
    }

    // Puts a trophy where another one is, shifting that one along. Only trophies can be reordered.
    public void MovePin(string id, string toId)
    {
        if (id == toId || Find(id) is not { Pinned: true } clip || Find(toId) is not { Pinned: true } target) return;
        var at = _clips.IndexOf(target);
        _clips.Remove(clip);
        _clips.Insert(at, clip);
        WritePins();
    }

    // False when there was nothing due.
    public bool RemoveExpired(DateTime nowUtc)
    {
        var due = _clips.Where(c => c.Expires <= nowUtc).ToList();
        foreach (var clip in due) Delete(clip.Id);
        return due.Count > 0;
    }

    public DateTime? NextExpiry => _clips.Min(c => c.Expires);

    public void Unpin(string id)
    {
        if (Find(id) is not { Pinned: true } clip) return;
        _clips.Remove(clip);
        WritePins();
        // Back to where its age puts it among the rest.
        var at = _clips.FindIndex(PinnedCount, c => string.CompareOrdinal(c.Id, clip.Id) < 0);
        _clips.Insert(at < 0 ? _clips.Count : at, clip with { Pinned = false });
    }

    // Deletes the oldest history beyond the limit. Trophies don't count.
    public void Prune(int maxClips)
    {
        var history = _clips.Where(c => !c.Pinned).ToList();
        foreach (var clip in history.Skip(Math.Max(0, maxClips))) Delete(clip.Id);
    }

    // Destroys the evidence. Trophies are kept.
    public void ClearHistory()
    {
        foreach (var clip in _clips.Where(c => !c.Pinned).ToList()) Delete(clip.Id);
    }

    public Clip? Find(string id) => _clips.FirstOrDefault(c => c.Id == id);

    // ":image" and ":link" filter by kind; anything else is a plain text search.
    public static bool Matches(Clip clip, string query)
    {
        query = query.Trim();
        if (query.Length == 0) return true;
        if (query.Equals(":image", StringComparison.OrdinalIgnoreCase)) return clip.Kind == ClipKind.Image;
        if (clip.Note?.Contains(query, StringComparison.OrdinalIgnoreCase) == true && !query.StartsWith(':')) return true;
        if (clip.Text is not { } text) return false;
        if (query.Equals(":link", StringComparison.OrdinalIgnoreCase))
        {
            var start = text.TrimStart();
            return new[] { "http://", "https://", "www.", "ftp://" }.Any(p => start.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        }
        return text.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private static Clip? Read(string path)
    {
        var id = Path.GetFileNameWithoutExtension(path);
        try
        {
            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".txt" => new Clip(id, ClipKind.Text, path, File.ReadAllText(path), null, false),
                ".png" => new Clip(id, ClipKind.Image, path, null, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), false),
                _ => null
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private string[] ReadPins()
    {
        try { return JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(Folder, PinsFile))) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    private void WritePins() => AtomicFile.WriteAllText(Path.Combine(Folder, PinsFile),
        JsonSerializer.Serialize(_clips.Where(c => c.Pinned).Select(c => c.Id)));

    private T? ReadJson<T>(string file)
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(Folder, file))); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return default; }
    }

    private void WriteExpiring() => AtomicFile.WriteAllText(Path.Combine(Folder, ExpiringFile),
        JsonSerializer.Serialize(_clips.Where(c => c.Expires != null).ToDictionary(c => c.Id, c => c.Expires!.Value)));

    private void WriteNotes() => AtomicFile.WriteAllText(Path.Combine(Folder, NotesFile),
        JsonSerializer.Serialize(_clips.Where(c => c.Note != null).ToDictionary(c => c.Id, c => c.Note!)));

    // Sortable by time; the random tail keeps two copies in the same tick apart.
    private static string NewId() => $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}-{Random.Shared.Next(0x10000):x4}";
}
