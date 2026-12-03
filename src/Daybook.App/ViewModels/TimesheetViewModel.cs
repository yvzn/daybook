using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;

namespace Daybook.App.ViewModels;

/// <summary>
/// This week and last week, one row per item and one column per day, in tenths of a day ("Reported"),
/// ready to copy into the company timesheet. Refreshed when the tab opens.
/// </summary>
public partial class TimesheetViewModel(TimeSheet sheet, ToastViewModel toast) : ObservableObject
{
    // Rows added by hand ("+ Add item"), per week, until something is typed in them.
    private readonly Dictionary<DateOnly, HashSet<string>> _added = [];

    [ObservableProperty]
    private IReadOnlyList<WeekViewModel> _weeks = [];

    internal TimeSheet Sheet => sheet;
    internal ToastViewModel Toast => toast;

    /// <summary>"9:00–12:00, 14:00–18:00": when the clock runs by itself. Typing "9-12, 14-18" is enough.</summary>
    public string WorkHoursText
    {
        get => FormatHours(sheet.WorkHours);
        set
        {
            if (ParseHours(value) is { } blocks)
            {
                var before = sheet.WorkHours.ToList();
                sheet.SetWorkHours(blocks);
                if (!before.SequenceEqual(blocks))
                    toast.Show($"Work hours: {FormatHours(blocks)}", () => { sheet.SetWorkHours(before); OnPropertyChanged(nameof(WorkHoursText)); });
            }
            else
            {
                toast.Show("Use e.g. 9-12, 14-18");
            }
            OnPropertyChanged(nameof(WorkHoursText));
        }
    }

    /// <summary>Bug tracker link with {0} for the ticket id: ticket ids in the sheet open it when set. Empty to stop.</summary>
    public string TicketUrlText
    {
        get => sheet.TicketUrl ?? "";
        set
        {
            var before = sheet.TicketUrl;
            var text = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (text is not null && TimeSheet.TicketLink(text, "123") is null)
            {
                toast.Show("Use a web address, e.g. https://jira.example.com/browse/{0}");
            }
            else if (text != before)
            {
                sheet.TicketUrl = text;
                Refresh();
                toast.Show(text is null ? "Ticket ids are plain text again" : "Click a ticket id to open it",
                    () => { sheet.TicketUrl = before; OnPropertyChanged(nameof(TicketUrlText)); Refresh(); });
            }
            OnPropertyChanged(nameof(TicketUrlText));
        }
    }

    internal void OpenTicket(Uri link)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            toast.Show("Couldn't open the browser");
        }
    }

    internal static string FormatHours(IEnumerable<WorkBlock> blocks) =>
        string.Join(", ", blocks.Select(b => $"{b.Start:H:mm}–{b.End:H:mm}"));

    /// <summary>"9-12, 14-18", "9:30–12h", "08.45-17"... Blocks must not overlap. Null when it doesn't make sense.</summary>
    internal static IReadOnlyList<WorkBlock>? ParseHours(string text)
    {
        var blocks = new List<WorkBlock>();
        foreach (var part in text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Split(['-', '–'], StringSplitOptions.TrimEntries) is not [var a, var b] ||
                ParseTime(a) is not { } start || ParseTime(b) is not { } end || start >= end) return null;
            blocks.Add(new WorkBlock(start, end));
        }

        blocks.Sort((x, y) => x.Start.CompareTo(y.Start));
        for (var i = 1; i < blocks.Count; i++)
            if (blocks[i].Start < blocks[i - 1].End) return null;
        return blocks.Count > 0 ? blocks : null;
    }

    private static TimeOnly? ParseTime(string text)
    {
        text = text.Trim().ToLowerInvariant().Replace('h', ':').Replace('.', ':').TrimEnd(':');
        if (!text.Contains(':')) text += ":00";
        return TimeOnly.TryParseExact(text, ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;
    }

    public void Refresh()
    {
        var today = WorkDays.Today;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        Weeks = [new WeekViewModel(this, monday, "This week"), new WeekViewModel(this, monday.AddDays(-7), "Last week")];
    }

    internal IReadOnlySet<string> Added(DateOnly monday) => _added.TryGetValue(monday, out var keys) ? keys : [];

    internal void AddItem(DateOnly monday, string item)
    {
        item = item.Trim().TrimStart('#');
        if (item.Length == 0) return;
        if (!_added.TryGetValue(monday, out var keys)) _added[monday] = keys = [];
        keys.Add(item);
        Refresh();
    }

    /// <summary>
    /// A tenth typed by hand. The day gets pinned: today's split is frozen with that value in it,
    /// and stops following tracked time. ↺ Reset goes back to automatic.
    /// </summary>
    internal void SetCell(DateOnly day, string key, string text)
    {
        if (!TryParseTenths(text, out var tenths))
        {
            toast.Show("Use tenths of a day, e.g. 0.3");
            Later();
            return;
        }

        SetTenths(day, key, tenths);
    }

    /// <summary>One tenth up or down: from <paramref name="text"/> when typed in the cell (not saved yet), else from the saved value.</summary>
    internal void Step(DateOnly day, string key, string? text, int saved, int delta)
    {
        var from = text is not null && TryParseTenths(text, out var typed) ? typed : saved;
        SetTenths(day, key, Math.Clamp(from + delta, 0, 10));
    }

    private void SetTenths(DateOnly day, string key, int tenths)
    {
        var current = sheet.Reported(day, DateTime.Now);
        if (current.GetValueOrDefault(key) == tenths) return;

        var state = sheet.Day(day);
        var pinned = state.Pinned is { } p ? new Dictionary<string, int>(p) : current;
        pinned[key] = tenths;
        foreach (var zero in pinned.Where(kv => kv.Value == 0).Select(kv => kv.Key).ToList()) pinned.Remove(zero);

        sheet.SetDay(day, state with { Pinned = pinned });
        Later();
    }

    internal void CycleKind(DateOnly day)
    {
        var state = sheet.Day(day);
        var next = state.Kind switch { DayKind.Full => DayKind.Half, DayKind.Half => DayKind.Off, _ => DayKind.Full };
        sheet.SetDay(day, state with { Kind = next, Intended = false });
        Refresh();
    }

    internal void ToggleIntended(DateOnly day)
    {
        var state = sheet.Day(day);
        sheet.SetDay(day, state with { Intended = !state.Intended });
        Refresh();
    }

    internal void Reset(DateOnly day)
    {
        var undo = sheet.Day(day);
        sheet.SetDay(day, undo with { Pinned = null, Intended = false });
        Refresh();
        toast.Show($"{WorkDays.Short(day)} follows tracked time again", () => { sheet.SetDay(day, undo); Refresh(); });
    }

    internal void Copy(WeekViewModel week)
    {
        var text = new StringBuilder();
        foreach (var row in week.Rows.Where(r => r.HasTime))
            text.AppendLine(string.Join('\t', [row.Label, .. row.Cells.Select(c => c.Text)]));

        if (text.Length == 0)
        {
            toast.Show("Nothing to copy yet");
            return;
        }

        try
        {
            Clipboard.SetText(text.ToString().TrimEnd());
            var notes = new List<string>();
            if (week.Rows.Any(r => r.IsNoId && r.HasTime)) notes.Add("some time has no ticket");
            var off = week.Days.Where(d => d.IsMismatch).Select(d => d.Header).ToList();
            if (off.Count > 0) notes.Add($"{string.Join(", ", off)} doesn't add up");
            toast.Show(notes.Count == 0 ? "Copied" : $"Copied, but {string.Join("; ", notes)}");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            toast.Show("Clipboard busy, try again");
        }
    }

    /// <summary>"0.3", "0,3", ".3" or "3" (3 tenths: a single item never gets more than a day). Empty means 0.</summary>
    internal static bool TryParseTenths(string text, out int tenths)
    {
        tenths = 0;
        text = text.Trim().Replace(',', '.');
        if (text.Length == 0) return true;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return false;
        if (value > 1 && value <= 10 && value == Math.Floor(value)) value /= 10;
        if (value < 0 || value > 1) return false;
        tenths = (int)Math.Round(value * 10);
        return true;
    }

    /// <summary>"0.3" in the user's culture ("0,3" in French), as the homemade sheet will expect when pasting.</summary>
    internal static string FormatTenths(int tenths) => (tenths / 10.0).ToString("0.0", CultureInfo.CurrentCulture);

    // Rebuilding the grid from inside a cell's binding update would pull it from under the text box.
    private void Later() => Dispatcher.CurrentDispatcher.BeginInvoke(Refresh, DispatcherPriority.Background);
}

public sealed partial class WeekViewModel : ObservableObject
{
    private readonly TimesheetViewModel _owner;

    public WeekViewModel(TimesheetViewModel owner, DateOnly monday, string name)
    {
        _owner = owner;
        Monday = monday;
        var sheet = owner.Sheet;
        var now = DateTime.Now;
        var dates = Enumerable.Range(0, 5).Select(i => monday.AddDays(i)).ToArray();
        var tracked = dates.Select(d => sheet.Tracked(d, now)).ToArray();
        var reported = dates.Select(d => sheet.Reported(d, now)).ToArray();

        Title = $"{name} · {monday.ToString("d MMM", CultureInfo.InvariantCulture)} – {dates[^1].ToString("d MMM", CultureInfo.InvariantCulture)}";
        Days = [.. dates.Select((d, i) => new DayColumnViewModel(owner, d, sheet.Day(d), tracked[i], reported[i]))];

        // Most time first; "Meeting / non work" always there, near the end; "No ticket" last, to be fixed.
        var keys = tracked.SelectMany(t => t.Keys).Concat(reported.SelectMany(r => r.Keys)).Concat(owner.Added(monday))
            .Append(TimeSheet.MeetingItem).Distinct()
            .OrderBy(k => k == TimeSheet.NoItem ? 2 : k == TimeSheet.MeetingItem ? 1 : 0)
            .ThenByDescending(k => tracked.Sum(t => t.GetValueOrDefault(k).Ticks))
            .ThenBy(k => k, StringComparer.OrdinalIgnoreCase);

        Rows = [.. keys.Select(key => new ItemRowViewModel(
            owner,
            key,
            key == TimeSheet.NoItem ? sheet.TitlesFor(key, dates[0], dates[^1], now)
            : key == TimeSheet.MeetingItem ? []
            : sheet.RecentTitles(key, now),
            key is TimeSheet.NoItem or TimeSheet.MeetingItem ? null : TimeSheet.TicketLink(sheet.TicketUrl, key),
            [.. dates.Select((d, i) => new CellViewModel(owner, d, key,
                reported[i].GetValueOrDefault(key), tracked[i].GetValueOrDefault(key), d > WorkDays.Today))]))];
    }

    public DateOnly Monday { get; }
    public string Title { get; }
    public IReadOnlyList<DayColumnViewModel> Days { get; }
    public IReadOnlyList<ItemRowViewModel> Rows { get; }

    [RelayCommand]
    private void Copy() => _owner.Copy(this);

    /// <summary>A row for an item with no tracked time this week (forgot the clock): type its tenths in.</summary>
    [RelayCommand]
    private void AddItem(string item) => _owner.AddItem(Monday, item);
}

public sealed partial class DayColumnViewModel : ObservableObject
{
    private readonly TimesheetViewModel _owner;

    public DayColumnViewModel(TimesheetViewModel owner, DateOnly date, DayState state, Dictionary<string, TimeSpan> tracked, Dictionary<string, int> reported)
    {
        _owner = owner;
        Date = date;
        var today = WorkDays.Today;
        var total = reported.Values.Sum();
        var target = TimeSheet.TargetTenths(state.Kind);
        var trackedTotal = tracked.Values.Aggregate(TimeSpan.Zero, (a, b) => a + b);

        Header = WorkDays.Short(date);
        IsToday = date == today;
        IsFuture = date > today;
        KindLabel = state.Kind switch { DayKind.Full => "Full day", DayKind.Half => "Half day", _ => "Off" };
        IsPinned = state.Pinned is not null;
        IsIntended = state.Intended;
        // Nothing at all that day: a calm dash, not a warning (a day off, or before tracking started).
        IsEmpty = total == 0 && trackedTotal == TimeSpan.Zero && !IsPinned;
        TotalText = IsFuture ? "" : IsEmpty ? "—" : TimesheetViewModel.FormatTenths(total);
        TrackedText = trackedTotal > TimeSpan.Zero ? TimeSheet.Format(trackedTotal) : "";

        // Today still fills up as you go, unless you already typed numbers in.
        var settled = !IsEmpty && (date < today || (IsToday && IsPinned));
        IsMismatch = total != target && settled && !state.Intended;
        CanAcknowledge = total != target && settled;
        MismatchToolTip = $"Expected {TimesheetViewModel.FormatTenths(target)} for a {KindLabel.ToLowerInvariant()}. " +
                          "Fix a cell, change the day type, or click OK if it's right as it is";
    }

    public DateOnly Date { get; }
    public string Header { get; }
    public bool IsToday { get; }
    public bool IsFuture { get; }
    public string KindLabel { get; }
    public bool IsPinned { get; }
    public bool IsEmpty { get; }
    public bool IsIntended { get; }
    public string TotalText { get; }
    public string TrackedText { get; }
    public bool IsMismatch { get; }
    public bool CanAcknowledge { get; }
    public string MismatchToolTip { get; }

    [RelayCommand]
    private void CycleKind() => _owner.CycleKind(Date);

    [RelayCommand]
    private void ToggleIntended() => _owner.ToggleIntended(Date);

    [RelayCommand]
    private void Reset() => _owner.Reset(Date);
}

public sealed partial class ItemRowViewModel(TimesheetViewModel owner, string key, IReadOnlyList<string> titles, Uri? link,
    IReadOnlyList<CellViewModel> cells)
{
    public string Key => key;
    public bool IsNoId => key == TimeSheet.NoItem;
    public bool IsMeeting => key == TimeSheet.MeetingItem;
    public string Label => IsNoId ? "No ticket" : key;

    /// <summary>Set when a ticket link is configured: the id reads as a link and opens the ticket.</summary>
    public bool HasLink => link is not null;

    /// <summary>What the bare number is about: the tasks tracked on it lately.</summary>
    public string ToolTip
    {
        get
        {
            if (IsNoId) return $"Add the ticket (#12345) to these tasks' titles:\n{string.Join("\n", titles)}";
            if (IsMeeting) return key;
            var lines = new List<string> { $"#{key}" };
            lines.AddRange(titles.Select(t => $"• {t}"));
            if (link is not null) lines.Add($"Click to open {link.Host}");
            return string.Join("\n", lines);
        }
    }

    public IReadOnlyList<CellViewModel> Cells => cells;
    public bool HasTime => cells.Any(c => c.Tenths > 0);
    public string WeekText => HasTime ? TimesheetViewModel.FormatTenths(cells.Sum(c => c.Tenths)) : "";

    [RelayCommand]
    private void Open()
    {
        if (link is not null) owner.OpenTicket(link);
    }
}

/// <summary>One item on one day. Text is the reported tenths; typing in it, − / + or ↑ / ↓ pin the day.</summary>
public sealed partial class CellViewModel(TimesheetViewModel owner, DateOnly day, string key, int tenths, TimeSpan tracked, bool isFuture)
{
    public DateOnly Day => day;
    public string Key => key;
    public int Tenths => tenths;

    [RelayCommand]
    private void Decrease() => owner.Step(day, key, null, tenths, -1);

    [RelayCommand]
    private void Increase() => owner.Step(day, key, null, tenths, +1);

    /// <summary>↑ / ↓ in the cell, from what is typed in it.</summary>
    internal void Step(string typed, int delta) => owner.Step(day, key, typed, tenths, delta);

    public string Text
    {
        get => tenths > 0 ? TimesheetViewModel.FormatTenths(tenths) : "";
        set => owner.SetCell(day, key, value);
    }

    /// <summary>Tracked, but too little to earn a tenth.</summary>
    public string Hint => tenths == 0 && tracked > TimeSpan.Zero ? "<0.1" : "";

    public string? ToolTip => tracked > TimeSpan.Zero ? $"Tracked {TimeSheet.Format(tracked)}" : null;

    public bool IsEditable => !isFuture;
}
