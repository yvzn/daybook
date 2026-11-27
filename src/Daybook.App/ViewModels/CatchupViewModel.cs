using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;

namespace Daybook.App.ViewModels;

/// <summary>
/// Untracked work time worth a question, one at a time, as a banner on Today:
/// a working day this week or last with nothing tracked at all (a day off? or count it),
/// then today's work time before the app started (count it on what you were on, or not worked).
/// </summary>
public partial class CatchupViewModel : ObservableObject
{
    /// <summary>Less than this before the app started is not worth a question.</summary>
    private static readonly TimeSpan MinGap = TimeSpan.FromMinutes(30);

    private readonly TimeSheet _sheet;
    private readonly ToastViewModel _toast;
    private readonly DateTime _startedAt = DateTime.Now;
    private readonly HashSet<DateOnly> _later = [];
    private List<(DateTime From, DateTime To)> _intervals = [];

    public CatchupViewModel(TimeSheet sheet, ToastViewModel toast)
    {
        _sheet = sheet;
        _toast = toast;
        Refresh();
    }

    /// <summary>The day being asked about; null when there is nothing to ask.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGap), nameof(OffLabel))]
    private DateOnly? _day;

    [ObservableProperty]
    private string _message = "";

    /// <summary>Best guess for what the time went to: what the clock was last on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GuessLabel), nameof(HasGuess))]
    private ResumeInfo? _guess;

    public bool HasGap => Day is not null;
    public bool HasGuess => Guess is not null;
    public string GuessLabel => Guess is { } g ? $"Count on {g.Item ?? g.Title}" : "";

    /// <summary>A whole missed day: "Day off". Today before the app started: "Not worked".</summary>
    public string OffLabel => Day == WorkDays.Today ? "Not worked" : "Day off";

    /// <summary>What "Other…" offers: tasks in Doing, Meeting / non work, then items tracked lately.</summary>
    public IReadOnlyList<ResumeInfo> Targets(IEnumerable<DayTask> doing)
    {
        var since = DateTime.Today.AddDays(-14);
        var recent = _sheet.Entries.Where(e => e.Item is not null && e.Start >= since)
            .OrderByDescending(e => e.End).Select(e => e.Item!).Distinct();
        var targets = doing.Select(t => new ResumeInfo(t.ItemId, t.Title)).ToList();
        targets.Add(new ResumeInfo(TimeSheet.MeetingItem, TimeSheet.MeetingItem));
        targets.AddRange(recent.Where(item => targets.All(t => t.Item != item)).Take(8).Select(item => new ResumeInfo(item, item)));
        return targets;
    }

    public void Refresh()
    {
        var today = WorkDays.Today;
        var now = DateTime.Now;
        Day = null;
        _intervals = [];

        // Nothing tracked yet ever, or only today: empty days are from before tracking started, not missing.
        if (_sheet.FirstTrackedDay is not { } first || first >= today) return;

        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7) - 7);
        for (var day = first > monday ? first : monday; day < today; day = day.AddDays(1))
        {
            var state = _sheet.Day(day);
            if (state.Kind == DayKind.Off || state.Pinned is not null || state.SettledUntil is not null || _later.Contains(day)) continue;
            if (_sheet.Tracked(day, now).Count > 0) continue;

            Ask(day, [.. _sheet.WorkBlocks(day)], $"Nothing tracked on {WorkDays.Short(day)}.");
            return;
        }

        if (_later.Contains(today)) return;
        var settled = _sheet.Day(today).SettledUntil ?? DateTime.MinValue;
        var gaps = _sheet.Untracked(today, _startedAt, now).Where(g => g.From >= settled).ToList();
        var total = gaps.Aggregate(TimeSpan.Zero, (sum, g) => sum + (g.To - g.From));
        if (total < MinGap) return;

        Ask(today, gaps, $"Not tracked today: {gaps[0].From:H:mm}–{gaps[^1].To:H:mm} ({TimeSheet.Format(total)}).");
    }

    private void Ask(DateOnly day, List<(DateTime From, DateTime To)> intervals, string message)
    {
        _intervals = intervals;
        Message = message;
        Guess = _sheet.Resume ?? _sheet.GuessBefore(intervals[0].From);
        Day = day;
    }

    [RelayCommand]
    private void CountOnGuess()
    {
        if (Guess is { } guess) CountOn(guess);
    }

    /// <summary>The gap goes to that item, work hours only.</summary>
    public void CountOn(ResumeInfo target)
    {
        if (Day is not { } day) return;

        var added = _intervals.SelectMany(i => _sheet.AddTime(target.Item, target.Title, i.From, i.To)).ToList();
        var time = added.Aggregate(TimeSpan.Zero, (sum, e) => sum + (e.End - e.Start));
        Settle(day);
        _toast.Show($"{TimeSheet.Format(time)} counted on {target.Item ?? target.Title}", () =>
        {
            _sheet.RemoveEntries(added);
            Unsettle(day);
        });
    }

    /// <summary>A missed day becomes a day off; today's gap is not work time.</summary>
    [RelayCommand]
    private void Off()
    {
        if (Day is not { } day) return;

        var before = _sheet.Day(day);
        if (day == WorkDays.Today)
        {
            Settle(day);
            _toast.Show("Not counted", () => Unsettle(day));
        }
        else
        {
            _sheet.SetDay(day, before with { Kind = DayKind.Off });
            Refresh();
            _toast.Show($"{WorkDays.Short(day)} marked off", () => { _sheet.SetDay(day, before); Refresh(); });
        }
    }

    /// <summary>Ask again next time Daybook starts.</summary>
    [RelayCommand]
    private void Later()
    {
        if (Day is { } day) _later.Add(day);
        Refresh();
    }

    private void Settle(DateOnly day)
    {
        _sheet.SetDay(day, _sheet.Day(day) with { SettledUntil = day == WorkDays.Today ? _startedAt : day.ToDateTime(TimeOnly.MaxValue) });
        Refresh();
    }

    private void Unsettle(DateOnly day)
    {
        _sheet.SetDay(day, _sheet.Day(day) with { SettledUntil = null });
        Refresh();
    }
}
