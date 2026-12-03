using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using Daybook.App.Models;

namespace Daybook.App.Services;

/// <summary>
/// Loads tracked time from %AppData%\Daybook\time.json and saves every change automatically (debounced).
/// </summary>
public sealed class TimeStore
{
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Daybook", "time.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private TimeSheet? _sheet;

    public TimeStore() => _debounce.Tick += (_, _) => Save();

    public TimeSheet Load()
    {
        var sheet = new TimeSheet();
        try
        {
            if (File.Exists(FilePath) &&
                JsonSerializer.Deserialize<TimeData>(File.ReadAllText(FilePath), JsonOptions) is { } data)
            {
                sheet.Restore(
                    (data.Entries ?? []).Select(e => new TimeEntry(e.Item, e.Title, e.Start, e.End)),
                    (data.Days ?? []).Select(d => (d.Day, new DayState(d.Kind, d.Intended, d.Pinned, d.SettledUntil))),
                    data.Running is { } r ? new RunningClock(r.Item, r.Title, r.Since, r.LastSeen) : null,
                    data.WorkHours?.Select(ParseBlock).OfType<WorkBlock>().ToList(),
                    data.Resume is { } resume ? new ResumeInfo(resume.Item, resume.Title) : null,
                    DateTime.Now,
                    data.TicketUrl);
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            // Corrupt or unreadable file: set it aside and start empty rather than crash.
            SafeFile.Quarantine(FilePath, e);
        }

        sheet.Changed += (_, _) => ScheduleSave();
        _sheet = sheet;
        return sheet;
    }

    public void Flush()
    {
        if (_debounce.IsEnabled) Save();
    }

    private void ScheduleSave()
    {
        _debounce.Stop();
        _debounce.Start();
    }

    private void Save()
    {
        _debounce.Stop();
        if (_sheet is null) return;

        var running = _sheet.Running is { } r ? new RunningData(r.Item, r.Title, r.Since, r.LastSeen) : null;
        var data = new TimeData(
            _sheet.Entries.Select(e => new EntryData(e.Item, e.Title, e.Start, e.End)).ToList(),
            _sheet.Days.OrderBy(d => d.Key).Select(d => new DayData(d.Key, d.Value.Kind, d.Value.Intended, d.Value.Pinned, d.Value.SettledUntil)).ToList(),
            running,
            _sheet.WorkHours.Select(b => $"{b.Start:HH\\:mm}-{b.End:HH\\:mm}").ToList(),
            _sheet.Resume is { } resume ? new ResumeData(resume.Item, resume.Title) : null,
            _sheet.TicketUrl);
        SafeFile.WriteAtomic(FilePath, JsonSerializer.Serialize(data, JsonOptions));
    }

    // "09:00-12:00"
    private static WorkBlock? ParseBlock(string text) =>
        text.Split('-') is [var a, var b] && TimeOnly.TryParse(a, out var start) && TimeOnly.TryParse(b, out var end) && start < end
            ? new WorkBlock(start, end)
            : null;

    private sealed record TimeData(List<EntryData>? Entries, List<DayData>? Days, RunningData? Running,
        List<string>? WorkHours = null, ResumeData? Resume = null, string? TicketUrl = null);

    private sealed record ResumeData(string? Item, string Title);

    private sealed record EntryData(string? Item, string Title, DateTime Start, DateTime End);

    private sealed record DayData(DateOnly Day, DayKind Kind, bool Intended, Dictionary<string, int>? Pinned, DateTime? SettledUntil = null);

    private sealed record RunningData(string? Item, string Title, DateTime Since, DateTime LastSeen);
}
