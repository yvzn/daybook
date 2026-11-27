namespace Daybook.App.Models;

/// <summary>A stretch of time on one item. <see cref="Item"/> is null for a task without "#id".</summary>
public sealed record TimeEntry(string? Item, string Title, DateTime Start, DateTime End);

/// <summary>The clock while it runs. <see cref="LastSeen"/> moves every heartbeat: a big jump means the PC slept.</summary>
public sealed record RunningClock(string? Item, string Title, DateTime Since, DateTime LastSeen);

public enum DayKind { Full, Half, Off }

/// <summary>
/// One day of the timesheet. <see cref="Pinned"/>: tenths typed by hand, which stop the automatic split.
/// <see cref="Intended"/>: a total other than the day's target, acknowledged on purpose.
/// </summary>
public sealed record DayState(DayKind Kind, bool Intended = false, Dictionary<string, int>? Pinned = null);

/// <summary>
/// Time tracked per item and what gets reported in the company timesheet, in tenths of a day.
/// Tracked time is split proportionally so that a normal day always adds up to exactly 1.0.
/// </summary>
public sealed class TimeSheet
{
    /// <summary>Built-in item for meetings and anything that is not on a work item.</summary>
    public const string MeetingItem = "Meeting / non work";

    /// <summary>Key of the row for time tracked on tasks without "#id".</summary>
    public const string NoItem = "";

    /// <summary>No heartbeat for this long: the PC was asleep or the app was not running. That time is not counted.</summary>
    public static readonly TimeSpan AwayAfter = TimeSpan.FromMinutes(5);

    /// <summary>Shorter stretches are noise from switching around.</summary>
    private static readonly TimeSpan MinEntry = TimeSpan.FromSeconds(30);

    /// <summary>Older data is purged silently: the sheet only shows this week and last week.</summary>
    private const int KeepDays = 35;

    private readonly Dictionary<DateOnly, DayState> _days = [];

    public List<TimeEntry> Entries { get; } = [];

    public IReadOnlyDictionary<DateOnly, DayState> Days => _days;

    public RunningClock? Running { get; private set; }

    /// <summary>Anything worth saving changed.</summary>
    public event EventHandler? Changed;

    public static string Key(string? item) => item ?? NoItem;

    public static int TargetTenths(DayKind kind) => kind switch { DayKind.Full => 10, DayKind.Half => 5, _ => 0 };

    /// <summary>Starts the clock on an item, closing whatever ran before.</summary>
    public void Start(string? item, string title, DateTime now)
    {
        Close(now);
        Running = new RunningClock(item, title, now, now);
        OnChanged();
    }

    public void Stop(DateTime now)
    {
        if (Running is null) return;
        Close(now);
        Running = null;
        OnChanged();
    }

    /// <summary>The running task was renamed, or got its "#id" late: the whole running stretch goes to it.</summary>
    public void Relabel(string? item, string title)
    {
        if (Running is null) return;
        Running = Running with { Item = item, Title = title };
        OnChanged();
    }

    /// <summary>Called regularly while the app runs. Returns how long it was away, if the PC slept in between.</summary>
    public TimeSpan? Heartbeat(DateTime now)
    {
        if (Running is not { } running) return null;

        var away = now - running.LastSeen;
        if (away > AwayAfter)
        {
            Close(now);
            Running = running with { Since = now, LastSeen = now };
            OnChanged();
            return away;
        }

        Running = running with { LastSeen = now };
        OnChanged();
        return null;
    }

    /// <summary>
    /// A task got its "#id" after some time was tracked on it: that earlier time goes to the item too.
    /// Matched on the title without its id.
    /// </summary>
    public void AssignItem(string title, string item)
    {
        var bare = ItemIds.Strip(title);
        var changed = false;
        for (var i = 0; i < Entries.Count; i++)
        {
            if (Entries[i].Item is not null || ItemIds.Strip(Entries[i].Title) != bare) continue;
            Entries[i] = Entries[i] with { Item = item, Title = title };
            changed = true;
        }
        if (changed) OnChanged();
    }

    public DayState Day(DateOnly day) =>
        _days.TryGetValue(day, out var state) ? state : new DayState(DefaultKind(day));

    public void SetDay(DateOnly day, DayState state)
    {
        if (state.Kind == DefaultKind(day) && !state.Intended && state.Pinned is null)
            _days.Remove(day);
        else
            _days[day] = state;
        OnChanged();
    }

    /// <summary>Time per item on that day, the running stretch included.</summary>
    public Dictionary<string, TimeSpan> Tracked(DateOnly day, DateTime now)
    {
        var from = day.ToDateTime(TimeOnly.MinValue);
        var to = from.AddDays(1);
        var result = new Dictionary<string, TimeSpan>();
        foreach (var entry in AllEntries(now))
        {
            var time = Clip(entry, from, to);
            if (time <= TimeSpan.Zero) continue;
            var key = Key(entry.Item);
            result[key] = result.GetValueOrDefault(key) + time;
        }
        return result;
    }

    /// <summary>Today's time on one item; for a task without id, on that task only.</summary>
    public TimeSpan TodayOn(string? item, string title, DateTime now)
    {
        var from = DateOnly.FromDateTime(now).ToDateTime(TimeOnly.MinValue);
        var bare = ItemIds.Strip(title);
        return AllEntries(now)
            .Where(e => e.Item == item && (item is not null || ItemIds.Strip(e.Title) == bare))
            .Aggregate(TimeSpan.Zero, (sum, e) => sum + Clip(e, from, from.AddDays(1)));
    }

    /// <summary>Titles tracked under one key between two days: tells what is behind "No item id".</summary>
    public IReadOnlyList<string> TitlesFor(string key, DateOnly first, DateOnly last, DateTime now)
    {
        var from = first.ToDateTime(TimeOnly.MinValue);
        var to = last.ToDateTime(TimeOnly.MinValue).AddDays(1);
        return AllEntries(now)
            .Where(e => Key(e.Item) == key && Clip(e, from, to) > TimeSpan.Zero)
            .Select(e => e.Title)
            .Distinct()
            .ToList();
    }

    /// <summary>Tenths per item: typed by hand if the day is pinned, otherwise tracked time split to the day's target.</summary>
    public Dictionary<string, int> Reported(DateOnly day, DateTime now)
    {
        var state = Day(day);
        return state.Pinned is { } pinned
            ? new Dictionary<string, int>(pinned)
            : Share(Tracked(day, now), TargetTenths(state.Kind));
    }

    /// <summary>
    /// Splits <paramref name="tenths"/> proportionally to tracked time, by largest remainder: everyone gets the
    /// tenths they fully earned, then the leftover ones go to the biggest remainders (on a tie, the most time).
    /// The result always adds up to <paramref name="tenths"/>, which rounding each item on its own does not.
    /// </summary>
    public static Dictionary<string, int> Share(IReadOnlyDictionary<string, TimeSpan> tracked, int tenths)
    {
        var result = tracked.Keys.ToDictionary(k => k, _ => 0);
        var total = tracked.Values.Sum(t => t.Ticks);
        if (total <= 0 || tenths <= 0) return result;

        var exact = tracked.Select(kv => (kv.Key, Value: (double)kv.Value.Ticks / total * tenths, Time: kv.Value)).ToList();
        foreach (var (key, value, _) in exact) result[key] = (int)Math.Floor(value);

        var left = tenths - result.Values.Sum();
        foreach (var (key, _, _) in exact.OrderByDescending(e => e.Value - Math.Floor(e.Value)).ThenByDescending(e => e.Time).Take(left))
            result[key]++;
        return result;
    }

    /// <summary>Loading from disk. A clock still running means the app did not exit cleanly: it ends when last seen.</summary>
    public void Restore(IEnumerable<TimeEntry> entries, IEnumerable<(DateOnly Day, DayState State)> days, RunningClock? running, DateTime now)
    {
        Entries.AddRange(entries);
        foreach (var (day, state) in days) _days[day] = state;
        Running = running;
        Stop(now);

        var oldest = DateOnly.FromDateTime(now).AddDays(-KeepDays);
        Entries.RemoveAll(e => DateOnly.FromDateTime(e.End) < oldest);
        foreach (var day in _days.Keys.Where(d => d < oldest).ToList()) _days.Remove(day);
    }

    private IEnumerable<TimeEntry> AllEntries(DateTime now) =>
        Running is { } r ? Entries.Append(new TimeEntry(r.Item, r.Title, r.Since, End(r, now))) : Entries;

    // Ends the running stretch: now, or when last seen if the PC slept or the app was closed since.
    private void Close(DateTime now)
    {
        if (Running is not { } r) return;
        var end = End(r, now);
        if (end - r.Since >= MinEntry) Entries.Add(new TimeEntry(r.Item, r.Title, r.Since, end));
    }

    private static DateTime End(RunningClock r, DateTime now) => now - r.LastSeen > AwayAfter ? r.LastSeen : now;

    private static TimeSpan Clip(TimeEntry e, DateTime from, DateTime to)
    {
        var start = e.Start > from ? e.Start : from;
        var end = e.End < to ? e.End : to;
        return end > start ? end - start : TimeSpan.Zero;
    }

    private static DayKind DefaultKind(DateOnly day) =>
        day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? DayKind.Off : DayKind.Full;

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>"45 min", "1h05": short enough for a tab bar.</summary>
    public static string Format(TimeSpan time) =>
        time < TimeSpan.FromMinutes(1) ? "<1 min"
        : time < TimeSpan.FromHours(1) ? $"{(int)time.TotalMinutes} min"
        : $"{(int)time.TotalHours}h{time.Minutes:00}";
}
