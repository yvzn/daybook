using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;
using Daybook.App.Services;
using Microsoft.Win32;

namespace Daybook.App.ViewModels;

/// <summary>
/// The one clock: runs on a single task (or on "Meeting / non work") at a time, shown in the tab bar.
/// Doing can still hold several tasks; the clock is on one of them. It stops when that task leaves Doing.
/// It follows work hours by itself: pauses when a block ends, picks the same task up when the next one starts
/// (also the next morning, or when the app starts). Locking the screen, or no keyboard and mouse for a while, pause it too.
/// Every hour on the same thing, a popup checks it's still right ("Still on #319550?").
/// </summary>
public partial class ClockViewModel : ObservableObject
{
    /// <summary>Back within this: a coffee, it counts as worked. Longer: not counted, with a one-click "Count as meeting".</summary>
    private static readonly TimeSpan ShortBreak = TimeSpan.FromMinutes(5);

    /// <summary>Easy to drift: after this long on the same thing (or not tracking during work hours), ask.</summary>
    private static readonly TimeSpan AskEvery = TimeSpan.FromHours(1);

    /// <summary>No keyboard or mouse for this long: away from the desk, even with the screen unlocked.</summary>
    private static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(15);

    private const string ReminderKind = "reminder";
    private const string AwayKind = "away";

    private readonly TimeSheet _sheet;
    private readonly TaskList _tasks;
    private readonly ToastViewModel _toast;
    private readonly IShell _shell;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(30) };
    private DayTask? _task;
    private DateTime? _lastTick;
    private Locked? _locked;
    private Locked? _idle;
    private DateTime _confirmedAt = DateTime.Now;
    private DateTime? _notTrackingSince;
    private DateTime? _askedAt;

    /// <summary>"+ New task…" from "What are you on?": the untracked time since then goes on the task once added.</summary>
    private DateTime? _newTaskSince;

    /// <summary>Screen locked at <see cref="At"/>; <see cref="Was"/> is what the clock was on (null: it wasn't running).</summary>
    private sealed record Locked(DateTime At, ResumeInfo? Was, DayTask? Task);

    public ClockViewModel(TimeSheet sheet, TaskList tasks, ToastViewModel toast, IShell shell)
    {
        _sheet = sheet;
        _tasks = tasks;
        _toast = toast;
        _shell = shell;
        _timer.Tick += (_, _) => Tick();
        tasks.Items.CollectionChanged += OnItemsChanged;
        foreach (var task in tasks.Items) task.PropertyChanged += OnTaskChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _timer.Start();
        Tick(); // app started during work hours: pick up where it left off
    }

    /// <summary>The user came back (screen unlocked): untracked time may need a look.</summary>
    public event EventHandler? Returned;

    /// <summary>The last work block of the day just ended: time for a look at today's numbers.</summary>
    public event EventHandler? DayEnded;

    /// <summary>"New task…" in a popup: open the window to type it; it starts and takes the clock once added.</summary>
    public event EventHandler? NewTaskAsked;

    private void AskNewTask(DateTime? since = null)
    {
        _newTaskSince = since;
        NewTaskAsked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The task typed after "New task…": the clock goes on it, with the untracked time the popup asked about.</summary>
    public void TrackNew(DayTask task)
    {
        Track(task);
        if (_newTaskSince is { } since) CountSince(since, task.ItemId, task.Title);
        _newTaskSince = null;
    }

    /// <summary>
    /// Counts today's untracked work time from <paramref name="since"/> to now on an item. Only the gaps: time counted
    /// meanwhile (after a lock, say) stays as it is.
    /// </summary>
    private void CountSince(DateTime since, string? item, string title)
    {
        var now = DateTime.Now;
        var added = _sheet.Untracked(DateOnly.FromDateTime(now), now, now)
            .Select(g => (From: g.From < since ? since : g.From, g.To)).Where(g => g.To > g.From)
            .SelectMany(g => _sheet.AddTime(item, title, g.From, g.To)).ToList();
        if (added.Count == 0) return;

        var total = added.Aggregate(TimeSpan.Zero, (sum, e) => sum + (e.End - e.Start));
        _toast.Show($"{TimeSheet.Format(total)} since {since:H:mm} counted on {(item is null ? ItemIds.Strip(title) : item == TimeSheet.MeetingItem ? "meeting" : "#" + item)}",
            () => _sheet.RemoveEntries(added));
    }

    public bool IsRunning => _sheet.Running is not null;

    /// <summary>"ABC-123", or the task's title when it has no id.</summary>
    [ObservableProperty]
    private string _label = "";

    /// <summary>Today's time on the running item.</summary>
    [ObservableProperty]
    private string _elapsedText = "";

    [ObservableProperty]
    private string _toolTip = "";

    /// <summary>Tasks the clock can move to from the tab bar.</summary>
    public IEnumerable<DayTask> Doing => _tasks.Items.Where(t => t.IsDoing);

    public void Track(DayTask task)
    {
        if (task == _task && IsRunning) return;

        SetTask(task);
        _sheet.Start(task.ItemId, task.Title, DateTime.Now);
        _sheet.Resume = null;
        Confirmed();
        if (task.ItemId is null) _toast.Show("Tracking. Add the ticket (#12345) to the title for the timesheet");
        Update();
    }

    [RelayCommand]
    private void TrackMeeting()
    {
        SetTask(null);
        _sheet.Start(TimeSheet.MeetingItem, TimeSheet.MeetingItem, DateTime.Now);
        _sheet.Resume = null;
        Confirmed();
        Update();
    }

    /// <summary>Stopped by hand: stays stopped, work hours won't restart it.</summary>
    [RelayCommand]
    public void Stop()
    {
        SetTask(null);
        _sheet.Stop(DateTime.Now);
        _sheet.Resume = null;
        Update();
    }

    /// <summary>App closing: stop, but pick the same task up next time work hours start.</summary>
    public void Shutdown()
    {
        if (_sheet.Running is { } running) Pause(DateTime.Now, new ResumeInfo(running.Item, running.Title));
    }

    private void Pause(DateTime at, ResumeInfo resume)
    {
        SetTask(null);
        _sheet.Stop(at);
        _sheet.Resume = resume;
        Update();
    }

    /// <summary>Back on what the clock was on before it paused by itself, if that task is still in Doing.</summary>
    private bool TryResume(ResumeInfo resume, DayTask? task = null)
    {
        if (resume.Item == TimeSheet.MeetingItem)
        {
            TrackMeeting();
            return true;
        }

        task = task is { IsDoing: true } && _tasks.Items.Contains(task)
            ? task
            : _tasks.Items.FirstOrDefault(t => t.IsDoing && t.Title == resume.Title)
              ?? _tasks.Items.FirstOrDefault(t => t.IsDoing && resume.Item is not null && t.ItemId == resume.Item);
        if (task is null)
        {
            _sheet.Resume = null; // that task is gone or done: nothing to pick up
            return false;
        }

        Track(task);
        return true;
    }

    /// <summary>What the clock is on was just picked or confirmed: next "Still on…?" in an hour.</summary>
    private void Confirmed()
    {
        _confirmedAt = DateTime.Now;
        _notTrackingSince = null;
        _askedAt = null;
        _shell.Dismiss(ReminderKind);
    }

    private void SetTask(DayTask? task)
    {
        if (_task is not null) _task.IsClocked = false;
        _task = task;
        if (task is not null) task.IsClocked = true;
    }

    private void Tick()
    {
        var now = DateTime.Now;
        if (_locked is not null)
        {
            _lastTick = now;
            return;
        }

        if (_sheet.Heartbeat(now) is { } away) Away(away.From, away.To);

        var last = _lastTick;
        _lastTick = now;

        if (CheckIdle(now)) return;

        // A work block just ended: pause, and come back with the next one.
        if (_sheet.Running is { } running && last is { } before && _sheet.BlockAt(before) is { } ended && now >= ended.To)
        {
            Pause(ended.To, new ResumeInfo(running.Item, running.Title));
            _toast.Show(_sheet.NextStart(now) is { } next
                ? $"Work hours: clock paused until {next:H:mm}"
                : "Work hours over: clock paused until tomorrow");
        }
        // A work block just started (or the app started during one): pick the task up again.
        else if (!IsRunning && _sheet.Resume is { } resume && _sheet.BlockAt(now) is { } started &&
                 (last is null || last < started.From) && TryResume(resume))
        {
            _toast.Show($"Work hours: tracking {Label} again");
        }

        if (last is { } previous && _sheet.WorkBlocks(DateOnly.FromDateTime(now)).LastOrDefault() is { To: var dayEnd } &&
            dayEnd != default && previous < dayEnd && now >= dayEnd)
            DayEnded?.Invoke(this, EventArgs.Empty);

        Update();
        Remind(now);
    }

    /// <summary>
    /// No keyboard or mouse for <see cref="IdleAfter"/>: pause from the last input. On return, ask what that was.
    /// Returns true while idle (nothing else to do).
    /// </summary>
    private bool CheckIdle(DateTime now)
    {
        var idle = NativeMethods.IdleTime();
        if (_idle is null && _sheet.Running is { } running && idle >= IdleAfter)
        {
            var since = now - idle;
            var was = new ResumeInfo(running.Item, running.Title);
            _idle = new Locked(since, was, _task);
            Pause(since, was);
            return true;
        }

        if (_idle is not { } away) return false;
        if (idle >= TimeSpan.FromMinutes(1)) return true;

        _idle = null;
        if (_sheet.BlockAt(now) is not null && away.Was is { } resume) TryResume(resume, away.Task);
        Away(away.At, now, away.Was, idle: true);
        Update();
        return true;
    }

    /// <summary>An hour on the same thing: still right? An hour of work time not tracking: what are you on?</summary>
    private void Remind(DateTime now)
    {
        if (_sheet.Running is { } running)
        {
            _notTrackingSince = _askedAt = null;
            if (now - _confirmedAt < AskEvery) return;
            _confirmedAt = now;
            AskStillOn(running);
            return;
        }

        if (_sheet.BlockAt(now) is null)
        {
            _notTrackingSince = _askedAt = null;
            return;
        }
        // Asked every hour; the answer covers all the untracked time since it began, not just the last hour.
        _notTrackingSince ??= now;
        if (now - (_askedAt ?? _notTrackingSince) < AskEvery) return;
        _askedAt = now;
        AskWhatNow(_notTrackingSince.Value);
    }

    private void AskStillOn(RunningClock running)
    {
        var actions = new List<NudgeAction> { new("Yes", Confirmed, IsPrimary: true) };
        actions.AddRange(Doing.Where(t => t != _task).Take(3).Select(t => new NudgeAction($"→ {Short(t)}", () => Track(t))));
        if (running.Item != TimeSheet.MeetingItem) actions.Add(new NudgeAction("→ Meeting", TrackMeeting));
        actions.Add(new NudgeAction("→ New task…", () => AskNewTask()));
        actions.Add(new NudgeAction("Stop", Stop));

        _shell.Nudge(new Nudge(ReminderKind, $"Still on {(running.Item is { } id && id != TimeSheet.MeetingItem ? "#" + id : Label)}?",
            $"{(running.Item is null ? "" : ItemIds.Strip(running.Title) + " · ")}{ElapsedText} today",
            actions, TimeSpan.FromSeconds(30), Confirmed));
    }

    /// <summary>Whatever is picked takes the clock and the untracked time since <paramref name="since"/>; ✕ counts nothing.</summary>
    private void AskWhatNow(DateTime since)
    {
        var actions = Doing.Take(3).Select(t => new NudgeAction(Short(t), () =>
        {
            Track(t);
            CountSince(since, t.ItemId, t.Title);
        })).ToList();
        actions.Add(new NudgeAction("Meeting", () =>
        {
            TrackMeeting();
            CountSince(since, TimeSheet.MeetingItem, TimeSheet.MeetingItem);
        }));
        actions.Add(new NudgeAction("+ New task…", () => AskNewTask(since)));
        _shell.Nudge(new Nudge(ReminderKind, $"Not tracking since {since:H:mm}. What are you on?",
            "Your pick counts from then", actions, TimeSpan.FromSeconds(30)));
    }

    private static string Short(DayTask task) => task.ItemId is { } id ? $"#{id}" : ItemIds.Strip(task.Title);

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock) _dispatcher.BeginInvoke(Lock);
        else if (e.Reason == SessionSwitchReason.SessionUnlock) _dispatcher.BeginInvoke(Unlock);
    }

    private void Lock()
    {
        var now = DateTime.Now;
        if (_sheet.Running is { } running)
        {
            var was = new ResumeInfo(running.Item, running.Title);
            _locked = new Locked(now, was, _task);
            Pause(now, was);
        }
        else
        {
            _locked = new Locked(now, null, null);
        }
    }

    private void Unlock()
    {
        if (_locked is not { } locked) return;
        _locked = null;
        var now = DateTime.Now;
        _lastTick = now;

        if (locked.Was is { } was)
        {
            var inWorkHours = _sheet.BlockAt(now) is not null;
            if (now - locked.At < ShortBreak)
            {
                _sheet.AddTime(was.Item, was.Title, locked.At, now); // a coffee: still work
                if (inWorkHours) TryResume(was, locked.Task);
            }
            else
            {
                if (inWorkHours) TryResume(was, locked.Task);
                Away(locked.At, now, was);
            }
        }

        Update();
        Returned?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Away during work hours while the clock ran: not counted, but one click counts it. In the window's toast when
    /// it's in front; otherwise a popup, which stays until answered (you're just back, you'll see it).
    /// After no activity, the likely answer is the same task (reading, thinking); after a lock, a meeting.
    /// </summary>
    private void Away(DateTime from, DateTime to, ResumeInfo? was = null, bool idle = false)
    {
        var work = _sheet.WorkTime(from, to);
        if (work < ShortBreak) return;

        void CountAsMeeting() => _sheet.AddTime(TimeSheet.MeetingItem, TimeSheet.MeetingItem, from, to);
        if (_shell.IsInFront && !idle)
        {
            _toast.Show($"Away {TimeSheet.Format(work)}: not counted", CountAsMeeting, "Count as meeting", TimeSpan.FromSeconds(15));
            return;
        }

        var actions = new List<NudgeAction>();
        if (was is { } item && item.Item != TimeSheet.MeetingItem)
            actions.Add(new NudgeAction($"Count on {item.Item ?? ItemIds.Strip(item.Title)}",
                () => _sheet.AddTime(item.Item, item.Title, from, to), IsPrimary: idle));
        actions.Add(new NudgeAction("Count as meeting", CountAsMeeting, IsPrimary: !idle));
        actions.Add(new NudgeAction("Not counted", () => { }));

        _shell.Nudge(new Nudge(AwayKind,
            idle ? $"No activity for {TimeSheet.Format(work)}" : $"Away {TimeSheet.Format(work)}",
            $"{from:H:mm}–{to:H:mm}, not counted yet. What was it?", actions));
    }

    private void Update()
    {
        var running = _sheet.Running;
        if (running is null)
        {
            Label = "";
            ElapsedText = "";
            ToolTip = _sheet.Resume is { } resume
                ? $"Paused. {resume.Item ?? resume.Title} starts again with work hours. Click to pick what you work on"
                : "Not tracking. Click to pick what you work on";
        }
        else
        {
            Label = running.Item ?? running.Title;
            ElapsedText = TimeSheet.Format(_sheet.TodayOn(running.Item, running.Title, DateTime.Now));
            ToolTip = $"{running.Title}: {ElapsedText} today. Click to switch or stop";
        }
        OnPropertyChanged(nameof(IsRunning));
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (DayTask task in e.OldItems ?? Array.Empty<DayTask>()) task.PropertyChanged -= OnTaskChanged;
        foreach (DayTask task in e.NewItems ?? Array.Empty<DayTask>()) task.PropertyChanged += OnTaskChanged;
        if (_task is not null && !_tasks.Items.Contains(_task)) Stop();
    }

    private void OnTaskChanged(object? sender, PropertyChangedEventArgs e)
    {
        var task = (DayTask)sender!;
        if (e.PropertyName == nameof(DayTask.Status) && task == _task && !task.IsDoing)
        {
            Stop();
        }
        else if (e.PropertyName == nameof(DayTask.Title))
        {
            if (task == _task && _sheet.Running is { } running)
            {
                // Id added late: the running stretch goes to it. Id changed: a new stretch on the new item.
                if (running.Item is null || running.Item == task.ItemId) _sheet.Relabel(task.ItemId, task.Title);
                else _sheet.Start(task.ItemId, task.Title, DateTime.Now);
            }
            if (task.ItemId is { } id) _sheet.AssignItem(task.Title, id);
            Update();
        }
    }
}
