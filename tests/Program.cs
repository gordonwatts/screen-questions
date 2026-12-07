using System.Text.RegularExpressions;
using ScreenQuestions.Core;

static void Check(bool pass, string scenario)
{
    if (!pass) throw new Exception(scenario);
    Console.WriteLine($"Passed: {scenario}");
}

var meeting = new ZoomWindow(1, 12, "Zoom Meeting", "MeetingFrame", false);
var shared = new ZoomWindow(2, 12, "Shared Screen", "SharingFrame", false);
var second = shared with { Handle = 3 };
ZoomWindow[] noise = [meeting with { Title = "Zoom Workplace" }, meeting with { Title = "Meeting Controls" },
    meeting with { Title = "Zoom Meeting Chat" }];
Check(WindowSelection.Candidates(noise, null).Count == 0, "exclude non-meeting windows");
Check(WindowSelection.Candidates([..noise, meeting], null).SequenceEqual([meeting]), "meeting fallback");
Check(WindowSelection.Candidates([meeting, shared], null).SequenceEqual([shared]), "shared slides preferred");
Check(WindowSelection.Candidates([meeting with { ClassName = "ZPContentViewWndClass" }, shared], null)
    .SequenceEqual([shared]), "detached shared screen takes priority over a meeting content window");
Check(WindowSelection.Candidates([meeting, shared, second], null).Count == 2, "ambiguous shares");
Check(WindowSelection.Candidates([meeting, shared, second], second).SequenceEqual([second]), "reuse selection");
Check(WindowSelection.Candidates([meeting], second).SequenceEqual([meeting]), "closed selection");

var hidden = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
var expires = hidden.AddHours(8);
var idle = new LogIdleTimeout();
Check(!idle.TryExpire(expires, false), "visible log does not expire");
idle.MarkHidden(hidden);
idle.MarkHidden(hidden.AddHours(1));
Check(!idle.TryExpire(expires.AddTicks(-1), false), "short hide preserves the log");
Check(!idle.TryExpire(expires, true), "active work defers expiration");
Check(idle.TryExpire(expires, false), "continuous hide expires at exactly eight hours");
Check(!idle.TryExpire(expires, false), "fresh session while still hidden does not expire immediately");
idle.MarkVisible();
Check(!idle.TryExpire(expires.AddDays(1), false), "showing the log ends its hidden interval");
idle.MarkHidden(expires.AddDays(1));
Check(!idle.TryExpire(expires.AddDays(1).AddHours(1), false), "separate hides do not add together");

var dir = Directory.CreateTempSubdirectory();
try
{
    byte[] Image(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, name));
    var first = new Snapshot(DateTimeOffset.Now, Image("Tile.png"));
    var next = new Snapshot(first.Time.AddSeconds(1), Image("Icon.png"));
    var log = new MeetingLog();
    log.Finish(first, null);
    Check(log.Entries.Count == 0, "cancel draft");
    log.Finish(first, "First line\nΔεύτερη γραμμή");
    log.Finish(next, "");
    Check(log.Entries.Select(e => e.Image).SequenceEqual([first, next]), "chronological and screenshot-only entries");
    var path = Path.Combine(dir.FullName, "meeting.md");
    await File.WriteAllTextAsync(path, "previous export");
    await Markdown.ExportAsync(path, log.Entries);
    var md = await File.ReadAllTextAsync(path);
    var images = Regex.Matches(md, @"data:image/png;base64,([^)]+)");
    Check(md.Contains(log.Entries[0].Note) && images.Count == 2, "multiline Unicode Markdown");
    for (int i = 0; i < images.Count; i++)
        Check(Convert.FromBase64String(images[i].Groups[1].Value).SequenceEqual(log.Entries[i].Image.Png),
            $"PNG {i + 1} round trip");
    try { await Markdown.ExportAsync(path, log.Entries, new CancellationToken(true)); throw new Exception("Expected cancellation"); }
    catch (OperationCanceledException) { }
    Check(await File.ReadAllTextAsync(path) == md && dir.GetFiles().Length == 1, "cancellation preserves export");
}
finally { dir.Delete(true); }
