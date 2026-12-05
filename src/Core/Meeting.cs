namespace ScreenQuestions.Core;

public record ZoomWindow(nint Handle, int ProcessId, string Title, string ClassName, bool Minimized);

public static class WindowSelection
{
    static int Rank(ZoomWindow w)
    {
        var title = w.Title.ToLowerInvariant();
        var cls = w.ClassName;
        if (title.Length == 0 || title.Contains("toolbar") || title.Contains("meeting controls") ||
            title.Contains("chat") || title == "zoom workplace" || title == "zoom" ||
            cls.Contains("toolbar", StringComparison.OrdinalIgnoreCase)) return 0;
        if (cls.Equals("ZPContentViewWndClass") || title.Contains("screen sharing") ||
            title.Contains("shared screen") || title.Contains("screen share")) return 2;
        if (cls.Equals("ZPContentViewWndClassEx") || cls.Equals("ZPFloatFullScreenWndClass") ||
            cls.Equals("ZPPTMainFrmWndClassEx") || title.StartsWith("zoom meeting") ||
            title.StartsWith("zoom webinar") || title.StartsWith("zoom workplace meeting")) return 1;
        return 0;
    }

    public static List<ZoomWindow> Candidates(IEnumerable<ZoomWindow> windows, ZoomWindow? remembered)
    {
        var ranked = windows.Select(w => (Window: w, Rank: Rank(w))).Where(p => p.Rank > 0).ToList();
        if (remembered != null && ranked.FirstOrDefault(p => p.Window.Handle == remembered.Handle &&
            p.Window.ProcessId == remembered.ProcessId).Window is {} selected) return [selected];
        return ranked.Count == 0 ? [] : ranked.Where(p => p.Rank == ranked.Max(x => x.Rank))
            .Select(p => p.Window).ToList();
    }
}

public record Snapshot(DateTimeOffset Time, byte[] Png);
public record Entry(Snapshot Image, string Note);

public sealed class MeetingLog
{
    readonly List<Entry> entries = [];
    public IReadOnlyList<Entry> Entries => entries;
    public Entry? Finish(Snapshot image, string? note)
    {
        if (note == null) return null;
        var entry = new Entry(image, note);
        entries.Add(entry);
        return entry;
    }
}

public static class Markdown
{
    public static async Task ExportAsync(string path, IReadOnlyList<Entry> entries, CancellationToken token = default)
    {
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
            {
                await writer.WriteLineAsync("# Screen Questions");
                foreach (var entry in entries)
                {
                    token.ThrowIfCancellationRequested();
                    await writer.WriteLineAsync();
                    await writer.WriteLineAsync($"## {entry.Image.Time:yyyy-MM-dd HH:mm:ss zzz}");
                    await writer.WriteLineAsync();
                    await writer.WriteLineAsync(entry.Note);
                    await writer.WriteLineAsync();
                    await writer.WriteLineAsync($"![Meeting screenshot](data:image/png;base64,{Convert.ToBase64String(entry.Image.Png)})");
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}
