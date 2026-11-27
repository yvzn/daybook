using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;

namespace Daybook.App.ViewModels;

/// <summary>
/// The one clock: runs on a single task (or on "Meeting / non work") at a time, shown in the tab bar.
/// Doing can still hold several tasks; the clock is on one of them. It stops when that task leaves Doing.
/// </summary>
public partial class ClockViewModel : ObservableObject
{
    private readonly TimeSheet _sheet;
    private readonly TaskList _tasks;
    private readonly ToastViewModel _toast;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(30) };
    private DayTask? _task;

    public ClockViewModel(TimeSheet sheet, TaskList tasks, ToastViewModel toast)
    {
        _sheet = sheet;
        _tasks = tasks;
        _toast = toast;
        _timer.Tick += (_, _) => Tick();
        tasks.Items.CollectionChanged += OnItemsChanged;
        foreach (var task in tasks.Items) task.PropertyChanged += OnTaskChanged;
        Update();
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
        if (task.ItemId is null) _toast.Show("Tracking. Add #ID to the title for the timesheet");
        Update();
    }

    [RelayCommand]
    private void TrackMeeting()
    {
        SetTask(null);
        _sheet.Start(TimeSheet.MeetingItem, TimeSheet.MeetingItem, DateTime.Now);
        Update();
    }

    [RelayCommand]
    public void Stop()
    {
        SetTask(null);
        _sheet.Stop(DateTime.Now);
        Update();
    }

    private void SetTask(DayTask? task)
    {
        if (_task is not null) _task.IsClocked = false;
        _task = task;
        if (task is not null) task.IsClocked = true;
    }

    private void Tick()
    {
        if (_sheet.Heartbeat(DateTime.Now) is { } away)
            _toast.Show($"Away {TimeSheet.Format(away)}: not counted");
        Update();
    }

    private void Update()
    {
        var running = _sheet.Running;
        if (running is null)
        {
            _timer.Stop();
            Label = "";
            ElapsedText = "";
            ToolTip = "Not tracking. Click to pick what you work on";
        }
        else
        {
            _timer.Start();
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
