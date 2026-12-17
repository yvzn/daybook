using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;

namespace Daybook.App.ViewModels;

/// <summary>
/// This week and last week, one row per item and one column per day, in tenths of a day ("Reported"),
/// ready to copy into the company timesheet. Refreshed when the tab opens and after each edit, in place: the page has
/// hundreds of controls, and building them again on every click is slow enough to lose clicks.
/// </summary>
public partial class TimesheetViewModel(TimeSheet sheet, ToastViewModel toast, Action showSettings) : ObservableObject
{
    // Rows added by hand ("+ Add item"), per week, until something is typed in them.
    private readonly Dictionary<DateOnly, HashSet<string>> _added = [];

    [ObservableProperty]
    private IReadOnlyList<WeekViewModel> _weeks = [];

    internal TimeSheet Sheet => sheet;
    internal ToastViewModel Toast => toast;

    /// <summary>"9:00–12:00, 14:00–18:00" under the title: why the clock paused, without editing it here.</summary>
    public string WorkHoursSummary => $"Work hours {FormatHours(sheet.WorkHours)}";

    /// <summary>Work hours and ticket link: set once, edited on their own page.</summary>
    [RelayCommand]
    private void ShowSettings() => showSettings();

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
        if (Weeks.Count == 0 || Weeks[0].Monday != monday)
            Weeks = [new WeekViewModel(this, monday, "This week"), new WeekViewModel(this, monday.AddDays(-7), "Last week")];
        else
            foreach (var week in Weeks) week.Refresh();
        OnPropertyChanged(nameof(WorkHoursSummary));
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
        Refresh();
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
}

public sealed partial class WeekViewModel : ObservableObject
{
    private readonly TimesheetViewModel _owner;
    private readonly DateOnly[] _dates;

    public WeekViewModel(TimesheetViewModel owner, DateOnly monday, string name)
    {
        _owner = owner;
        _dates = [.. Enumerable.Range(0, 5).Select(i => monday.AddDays(i))];
        Monday = monday;
        Title = $"{name} · {monday.ToString("d MMM", CultureInfo.InvariantCulture)} – {_dates[^1].ToString("d MMM", CultureInfo.InvariantCulture)}";
        Days = [.. _dates.Select(d => new DayColumnViewModel(owner, d))];
        Refresh();
    }

    public DateOnly Monday { get; }
    public string Title { get; }
    public IReadOnlyList<DayColumnViewModel> Days { get; }
    public ObservableCollection<ItemRowViewModel> Rows { get; } = [];

    /// <summary>Brings days, rows and cells up to date; only what changed is announced.</summary>
    internal void Refresh()
    {
        var sheet = _owner.Sheet;
        var now = DateTime.Now;
        var tracked = _dates.Select(d => sheet.Tracked(d, now)).ToArray();
        var reported = _dates.Select(d => sheet.Reported(d, now)).ToArray();

        for (var i = 0; i < _dates.Length; i++) Days[i].Update(sheet.Day(_dates[i]), tracked[i], reported[i]);

        // Most time first; "Meeting / non work" always there, near the end; "No ticket" last, to be fixed.
        var keys = tracked.SelectMany(t => t.Keys).Concat(reported.SelectMany(r => r.Keys)).Concat(_owner.Added(Monday))
            .Append(TimeSheet.MeetingItem).Distinct()
            .OrderBy(k => k == TimeSheet.NoItem ? 2 : k == TimeSheet.MeetingItem ? 1 : 0)
            .ThenByDescending(k => tracked.Sum(t => t.GetValueOrDefault(k).Ticks))
            .ThenBy(k => k, StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (var i = Rows.Count - 1; i >= 0; i--)
            if (!keys.Contains(Rows[i].Key)) Rows.RemoveAt(i);

        for (var i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            var row = Rows.FirstOrDefault(r => r.Key == key);
            var isNew = row is null;
            row ??= new ItemRowViewModel(_owner, key, _dates);
            row.Update(
                key == TimeSheet.NoItem ? sheet.TitlesFor(key, _dates[0], _dates[^1], now)
                : key == TimeSheet.MeetingItem ? []
                : sheet.RecentTitles(key, now),
                key is TimeSheet.NoItem or TimeSheet.MeetingItem ? null : TimeSheet.TicketLink(sheet.TicketUrl, key),
                [.. reported.Select(r => r.GetValueOrDefault(key))],
                [.. tracked.Select(t => t.GetValueOrDefault(key))]);

            if (isNew) Rows.Insert(i, row);
            else if (Rows.IndexOf(row) is var at && at != i) Rows.Move(at, i);
        }
    }

    [RelayCommand]
    private void Copy() => _owner.Copy(this);

    /// <summary>A row for an item with no tracked time this week (forgot the clock): type its tenths in.</summary>
    [RelayCommand]
    private void AddItem(string item) => _owner.AddItem(Monday, item);
}

public sealed partial class DayColumnViewModel(TimesheetViewModel owner, DateOnly date) : ObservableObject
{
    private (DayKind Kind, bool IsPinned, bool IsIntended, int Total, TimeSpan Tracked, DateOnly Today)? _shown;

    internal void Update(DayState state, Dictionary<string, TimeSpan> tracked, Dictionary<string, int> reported)
    {
        var today = WorkDays.Today;
        var total = reported.Values.Sum();
        var target = TimeSheet.TargetTenths(state.Kind);
        var trackedTotal = tracked.Values.Aggregate(TimeSpan.Zero, (a, b) => a + b);

        var shown = (state.Kind, state.Pinned is not null, state.Intended, total, trackedTotal, today);
        if (_shown == shown) return;
        _shown = shown;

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
        OnPropertyChanged(string.Empty); // all of them
    }

    public DateOnly Date => date;
    public string Header { get; } = WorkDays.Short(date);
    public bool IsToday { get; private set; }
    public bool IsFuture { get; private set; }
    public string KindLabel { get; private set; } = "";
    public bool IsPinned { get; private set; }
    public bool IsEmpty { get; private set; }
    public bool IsIntended { get; private set; }
    public string TotalText { get; private set; } = "";
    public string TrackedText { get; private set; } = "";
    public bool IsMismatch { get; private set; }
    public bool CanAcknowledge { get; private set; }
    public string MismatchToolTip { get; private set; } = "";

    [RelayCommand]
    private void CycleKind() => owner.CycleKind(date);

    [RelayCommand]
    private void ToggleIntended() => owner.ToggleIntended(date);

    [RelayCommand]
    private void Reset() => owner.Reset(date);
}

public sealed partial class ItemRowViewModel(TimesheetViewModel owner, string key, IReadOnlyList<DateOnly> dates) : ObservableObject
{
    private IReadOnlyList<string> _titles = [];
    private Uri? _link;

    internal void Update(IReadOnlyList<string> titles, Uri? link, IReadOnlyList<int> tenths, IReadOnlyList<TimeSpan> tracked)
    {
        var changed = !titles.SequenceEqual(_titles) || link != _link;
        _titles = titles;
        _link = link;
        for (var i = 0; i < Cells.Count; i++) changed |= Cells[i].Update(tenths[i], tracked[i], dates[i] > WorkDays.Today);
        if (changed) OnPropertyChanged(string.Empty); // all of them
    }

    public string Key => key;
    public bool IsNoId => key == TimeSheet.NoItem;
    public bool IsMeeting => key == TimeSheet.MeetingItem;
    public string Label => IsNoId ? "No ticket" : key;

    /// <summary>Set when a ticket link is configured: the id reads as a link and opens the ticket.</summary>
    public bool HasLink => _link is not null;

    /// <summary>
    /// What the bare number is about: the tasks tracked on it lately, newest first. Shown faint next to the id
    /// while the row is hovered, where the eye already is (a tooltip lands under the cursor).
    /// </summary>
    public string Preview => string.Join(" · ", _titles);

    /// <summary>The same titles in full, one per line: shown only when <see cref="Preview"/> is cut short.</summary>
    public string PreviewToolTip => string.Join("\n", _titles);

    /// <summary>What clicking does, or how to make it do something. The titles are in <see cref="Preview"/>.</summary>
    public string? ToolTip =>
        IsNoId ? "Add the ticket (#12345) to these tasks' titles"
        : IsMeeting ? null
        : _link is not null ? $"Open #{key} on {_link.Host}"
        : "Set a ticket link in ⚙ Settings to open tickets from here";

    public IReadOnlyList<CellViewModel> Cells { get; } = [.. dates.Select(d => new CellViewModel(owner, d, key))];
    public bool HasTime => Cells.Any(c => c.Tenths > 0);
    public string WeekText => HasTime ? TimesheetViewModel.FormatTenths(Cells.Sum(c => c.Tenths)) : "";

    [RelayCommand]
    private void Open()
    {
        if (_link is not null) owner.OpenTicket(_link);
    }
}

/// <summary>One item on one day. Text is the reported tenths; typing in it, − / + or ↑ / ↓ pin the day.</summary>
public sealed partial class CellViewModel(TimesheetViewModel owner, DateOnly day, string key) : ObservableObject
{
    private TimeSpan _tracked;
    private bool _isFuture;

    /// <summary>Returns whether anything changed.</summary>
    internal bool Update(int tenths, TimeSpan tracked, bool isFuture)
    {
        if (tenths == Tenths && tracked == _tracked && isFuture == _isFuture) return false;
        Tenths = tenths;
        _tracked = tracked;
        _isFuture = isFuture;
        OnPropertyChanged(string.Empty); // all of them
        return true;
    }

    public DateOnly Day => day;
    public string Key => key;
    public int Tenths { get; private set; }

    [RelayCommand]
    private void Decrease() => owner.Step(day, key, null, Tenths, -1);

    [RelayCommand]
    private void Increase() => owner.Step(day, key, null, Tenths, +1);

    /// <summary>↑ / ↓ in the cell, from what is typed in it.</summary>
    internal void Step(string typed, int delta) => owner.Step(day, key, typed, Tenths, delta);

    public string Text
    {
        get => Tenths > 0 ? TimesheetViewModel.FormatTenths(Tenths) : "";
        set => owner.SetCell(day, key, value);
    }

    /// <summary>Tracked, but too little to earn a tenth.</summary>
    public string Hint => Tenths == 0 && _tracked > TimeSpan.Zero ? "<0.1" : "";
    public bool IsHint => Hint.Length > 0;

    /// <summary>What the cell shows until it is hovered or focused: the number, or the hint.</summary>
    public string RestingText => IsHint ? Hint : Text;

    public string? ToolTip => _tracked > TimeSpan.Zero ? $"Tracked {TimeSheet.Format(_tracked)}" : null;

    public bool IsEditable => !_isFuture;
}
