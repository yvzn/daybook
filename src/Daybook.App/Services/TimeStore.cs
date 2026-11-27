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
    private static readonly string FilePath = Path.Combine(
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
                    (data.Days ?? []).Select(d => (d.Day, new DayState(d.Kind, d.Intended, d.Pinned))),
                    data.Running is { } r ? new RunningClock(r.Item, r.Title, r.Since, r.LastSeen) : null,
                    DateTime.Now);
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            // Corrupt or unreadable file: start empty rather than crash.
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
            _sheet.Days.OrderBy(d => d.Key).Select(d => new DayData(d.Key, d.Value.Kind, d.Value.Intended, d.Value.Pinned)).ToList(),
            running);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(data, JsonOptions));
    }

    private sealed record TimeData(List<EntryData>? Entries, List<DayData>? Days, RunningData? Running);

    private sealed record EntryData(string? Item, string Title, DateTime Start, DateTime End);

    private sealed record DayData(DateOnly Day, DayKind Kind, bool Intended, Dictionary<string, int>? Pinned);

    private sealed record RunningData(string? Item, string Title, DateTime Since, DateTime LastSeen);
}
