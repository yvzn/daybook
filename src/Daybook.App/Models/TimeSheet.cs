namespace Daybook.App.Models;

/// <summary>A stretch of time on one item. <see cref="Item"/> is null for a task without "#id".</summary>
public sealed record TimeEntry(string? Item, string Title, DateTime Start, DateTime End);

/// <summary>The clock while it runs. <see cref="LastSeen"/> moves every heartbeat: a big jump means the PC slept.</summary>
public sealed record RunningClock(string? Item, string Title, DateTime Since, DateTime LastSeen);

public enum DayKind { Full, Half, Off }

/// <summary>
/// One day of the timesheet. <see cref="Pinned"/>: tenths typed by hand, which stop the automatic split.
/// <see cref="Intended"/>: a total other than the day's target, acknowledged on purpose.
/// <see cref="SettledUntil"/>: untracked time before this was looked at in the catch-up; don't ask again.
/// </summary>
public sealed record DayState(DayKind Kind, bool Intended = false, Dictionary<string, int>? Pinned = null, DateTime? SettledUntil = null);

/// <summary>A stretch of the working day, e.g. 9:00–12:00. Same every working day (Mon–Fri).</summary>
public sealed record WorkBlock(TimeOnly Start, TimeOnly End);

/// <summary>What the clock was on when it paused by itself (end of work hours, screen locked, app closed).</summary>
public sealed record ResumeInfo(string? Item, string Title);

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

    public static readonly IReadOnlyList<WorkBlock> DefaultWorkHours =
        [new(new TimeOnly(9, 0), new TimeOnly(12, 0)), new(new TimeOnly(14, 0), new TimeOnly(18, 0))];

    private readonly Dictionary<DateOnly, DayState> _days = [];
    private List<WorkBlock> _workHours = [.. DefaultWorkHours];
    private ResumeInfo? _resume;
    private string? _ticketUrl;

    public List<TimeEntry> Entries { get; } = [];

    public IReadOnlyList<WorkBlock> WorkHours => _workHours;

    /// <summary>Picked up again when work hours start or the screen is unlocked. A manual stop clears it.</summary>
    public ResumeInfo? Resume
    {
        get => _resume;
        set
        {
            if (_resume == value) return;
            _resume = value;
            OnChanged();
        }
    }

    /// <summary>
    /// Link to a ticket in the bug tracker, with {0} where the id goes (e.g. https://jira.example.com/browse/{0}).
    /// Null when not set: ticket ids are plain text then.
    /// </summary>
    public string? TicketUrl
    {
        get => _ticketUrl;
        set
        {
            value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (_ticketUrl == value) return;
            _ticketUrl = value;
            OnChanged();
        }
    }

    /// <summary>
    /// The address of one ticket, or null when there is no link set or it doesn't make a web address.
    /// "{0}", "{s}" or "%s" mark where the id goes; with none of them, the id goes at the end.
    /// </summary>
    public static Uri? TicketLink(string? template, string id)
    {
        if (string.IsNullOrWhiteSpace(template)) return null;
        var escaped = Uri.EscapeDataString(id);
        string[] marks = ["{0}", "{s}", "%s"];
        var text = marks.Any(m => template.Contains(m, StringComparison.OrdinalIgnoreCase))
            ? marks.Aggregate(template, (t, m) => t.Replace(m, escaped, StringComparison.OrdinalIgnoreCase))
            : template + escaped;
        return Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri
            : null;
    }

    public void SetWorkHours(IEnumerable<WorkBlock> blocks)
    {
        _workHours = [.. blocks.OrderBy(b => b.Start)];
        OnChanged();
    }

    /// <summary>The day's work blocks as times; none on a weekend or a day off.</summary>
    public IEnumerable<(DateTime From, DateTime To)> WorkBlocks(DateOnly day) =>
        Day(day).Kind == DayKind.Off ? [] : _workHours.Select(b => (day.ToDateTime(b.Start), day.ToDateTime(b.End))).ToList();

    /// <summary>The work block <paramref name="time"/> falls in, if any.</summary>
    public (DateTime From, DateTime To)? BlockAt(DateTime time)
    {
        foreach (var block in WorkBlocks(DateOnly.FromDateTime(time)))
            if (time >= block.From && time < block.To) return block;
        return null;
    }

    /// <summary>Next work block starting after <paramref name="time"/>, the same day.</summary>
    public DateTime? NextStart(DateTime time) =>
        WorkBlocks(DateOnly.FromDateTime(time)).Select(b => (DateTime?)b.From).FirstOrDefault(start => start > time);

    /// <summary>The parts of [from, to) inside work hours.</summary>
    public IEnumerable<(DateTime From, DateTime To)> WorkIntervals(DateTime from, DateTime to)
    {
        for (var day = DateOnly.FromDateTime(from); day <= DateOnly.FromDateTime(to); day = day.AddDays(1))
        {
            foreach (var (start, end) in WorkBlocks(day))
            {
                var a = start > from ? start : from;
                var b = end < to ? end : to;
                if (b > a) yield return (a, b);
            }
        }
    }

    public TimeSpan WorkTime(DateTime from, DateTime to) =>
        WorkIntervals(from, to).Aggregate(TimeSpan.Zero, (sum, i) => sum + (i.To - i.From));

    /// <summary>Counts [from, to) on an item after the fact, work hours only. Returns what was added, for undo.</summary>
    public IReadOnlyList<TimeEntry> AddTime(string? item, string title, DateTime from, DateTime to)
    {
        var added = WorkIntervals(from, to).Where(i => i.To - i.From >= MinEntry)
            .Select(i => new TimeEntry(item, title, i.From, i.To)).ToList();
        if (added.Count == 0) return added;
        Entries.AddRange(added);
        OnChanged();
        return added;
    }

    public void RemoveEntries(IEnumerable<TimeEntry> entries)
    {
        foreach (var entry in entries) Entries.Remove(entry);
        OnChanged();
    }

    /// <summary>Work time on that day before <paramref name="until"/> with nothing tracked.</summary>
    public List<(DateTime From, DateTime To)> Untracked(DateOnly day, DateTime until, DateTime now)
    {
        var start = day.ToDateTime(TimeOnly.MinValue);
        var end = start.AddDays(1) < until ? start.AddDays(1) : until;
        var free = WorkIntervals(start, end).ToList();
        foreach (var entry in AllEntries(now))
            free = [.. free.SelectMany(f => Subtract(f, entry.Start, entry.End))];
        return free;
    }

    /// <summary>First day anything was tracked: before it, empty days are not "missing", tracking hadn't started.</summary>
    public DateOnly? FirstTrackedDay => Entries.Count == 0 ? null : DateOnly.FromDateTime(Entries.Min(e => e.Start));

    /// <summary>
    /// Best guess for untracked time before <paramref name="time"/>: the work item with the most time on the last
    /// tracked day. "Meeting / non work" only when nothing else was tracked that day.
    /// </summary>
    public ResumeInfo? GuessBefore(DateTime time)
    {
        var before = Entries.Where(e => e.Start < time).ToList();
        if (before.Count == 0) return null;

        var lastDay = before.Max(e => DateOnly.FromDateTime(e.Start));
        var thatDay = before.Where(e => DateOnly.FromDateTime(e.Start) == lastDay).ToList();
        var work = thatDay.Where(e => e.Item != MeetingItem).ToList();
        var best = (work.Count > 0 ? work : thatDay)
            .GroupBy(e => e.Item ?? ItemIds.Strip(e.Title))
            .MaxBy(g => g.Sum(e => (e.End - e.Start).Ticks))!
            .MaxBy(e => e.End)!;
        return new ResumeInfo(best.Item, best.Title);
    }

    private static IEnumerable<(DateTime From, DateTime To)> Subtract((DateTime From, DateTime To) free, DateTime start, DateTime end)
    {
        if (end <= free.From || start >= free.To)
        {
            yield return free;
            yield break;
        }
        if (start > free.From) yield return (free.From, start);
        if (end < free.To) yield return (end, free.To);
    }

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

    /// <summary>Called regularly while the app runs. Returns when it was away, if the PC slept in between.</summary>
    public (DateTime From, DateTime To)? Heartbeat(DateTime now)
    {
        if (Running is not { } running) return null;

        if (now - running.LastSeen > AwayAfter)
        {
            Close(now);
            Running = running with { Since = now, LastSeen = now };
            OnChanged();
            return (running.LastSeen, now);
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
        if (state.Kind == DefaultKind(day) && !state.Intended && state.Pinned is null && state.SettledUntil is null)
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

    /// <summary>Titles tracked under one key between two days: tells what is behind "No ticket".</summary>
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

    /// <summary>
    /// Task titles tracked on an item lately, without the "#id", most recent first, each once:
    /// tells what is behind a bare ticket number.
    /// </summary>
    public IReadOnlyList<string> RecentTitles(string item, DateTime now, int max = 5) =>
        AllEntries(now)
            .Where(e => e.Item == item)
            .OrderByDescending(e => e.End)
            .Select(e => ItemIds.Strip(e.Title))
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();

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
    public void Restore(IEnumerable<TimeEntry> entries, IEnumerable<(DateOnly Day, DayState State)> days, RunningClock? running,
        IReadOnlyList<WorkBlock>? workHours, ResumeInfo? resume, DateTime now, string? ticketUrl = null)
    {
        _ticketUrl = string.IsNullOrWhiteSpace(ticketUrl) ? null : ticketUrl.Trim();
        Entries.AddRange(entries);
        foreach (var (day, state) in days) _days[day] = state;
        if (workHours is { Count: > 0 }) _workHours = [.. workHours.OrderBy(b => b.Start)];
        _resume = resume ?? (running is null ? null : new ResumeInfo(running.Item, running.Title));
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
