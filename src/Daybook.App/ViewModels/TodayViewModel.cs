using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;

namespace Daybook.App.ViewModels;

/// <summary>
/// Today's tasks in three groups (Doing, Planned, Done), plus the morning check-up.
/// </summary>
public partial class TodayViewModel : ObservableObject
{
    private const int FocusLimit = 3;

    private readonly ToastViewModel _toast;
    private readonly OneOnOneBook _oneOnOne;

    public TodayViewModel(TaskList list, OneOnOneBook oneOnOne, ClockViewModel clock, CatchupViewModel catchup, ToastViewModel toast)
    {
        List = list;
        Clock = clock;
        Catchup = catchup;
        catchup.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CatchupViewModel.HasGap)) OnPropertyChanged(nameof(ShowCatchup)); };
        _oneOnOne = oneOnOne;
        _toast = toast;
        List.Items.CollectionChanged += OnItemsChanged;
        foreach (var task in List.Items) task.PropertyChanged += OnTaskChanged;
        Rebuild();
        _day = WorkDays.Today;
    }

    private DateOnly _day;

    /// <summary>
    /// Call when the user comes back to the window: if the app stayed open past midnight,
    /// nothing else raises a change, so the banner and date would stay stale.
    /// </summary>
    public void RefreshDay()
    {
        var today = WorkDays.Today;
        if (today == _day) return;

        _day = today;
        BannerDismissed = false; // yesterday's "Later" does not apply to the new day
        OnPropertyChanged(nameof(DateText));
        OnPropertyChanged(nameof(ShowBanner));
    }

    public TaskList List { get; }

    public ClockViewModel Clock { get; }

    public CatchupViewModel Catchup { get; }

    /// <summary>After the morning check-up: one question at a time.</summary>
    public bool ShowCatchup => Catchup.HasGap && !ShowBanner && !IsCheckupOpen;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(ShowBanner) or nameof(IsCheckupOpen)) base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(ShowCatchup)));
    }

    public ObservableCollection<DayTask> Doing { get; } = [];
    public ObservableCollection<DayTask> Planned { get; } = [];
    public ObservableCollection<DayTask> Done { get; } = [];

    public string DateText => DateTime.Today.ToString("ddd d MMM", CultureInfo.InvariantCulture);

    [ObservableProperty]
    private string _newTitle = "";

    /// <summary>Opened from a popup's "New task…": the next task added goes to Doing and takes the clock.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddHint))]
    private bool _tracksNext;

    public string AddHint => TracksNext ? "What are you on? Enter starts it   e.g. fix login #12345" : "Add a task…   e.g. fix login #12345";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCheckupOpen), nameof(ShowBanner), nameof(ShowList))]
    private CheckupViewModel? _checkup;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBanner))]
    private bool _bannerDismissed;

    public bool IsCheckupOpen => Checkup is not null;
    public bool ShowList => !IsCheckupOpen;
    public bool ShowBanner => List.IsCheckupDue && !IsCheckupOpen && !BannerDismissed;

    public bool HasDoing => Doing.Count > 0;
    public bool HasPlanned => Planned.Count > 0;
    public bool HasDone => Done.Count > 0;
    public bool IsEmpty => List.Items.Count == 0;

    /// <summary>A nudge, not a block.</summary>
    public string? FocusHint => Doing.Count > FocusLimit ? $"{Doing.Count} in progress. Focus?" : null;

    [RelayCommand]
    private void Add()
    {
        var title = NewTitle.Trim();
        if (title.Length == 0) return;

        // Shared by default: most of the day's work is standup material; 📣 off is for private tasks.
        var task = new DayTask(title) { IsShared = true };
        List.Items.Add(task);
        NewTitle = "";

        if (!TracksNext) return;
        TracksNext = false;
        task.Status = DayTaskStatus.Doing;
        Clock.TrackNew(task);
    }

    /// <summary>Starting a task puts the clock on it.</summary>
    [RelayCommand]
    private void Start(DayTask task)
    {
        task.Status = DayTaskStatus.Doing;
        Clock.Track(task);
    }

    /// <summary>Moves the clock to a task already in Doing.</summary>
    [RelayCommand]
    private void Track(DayTask task) => Clock.Track(task);

    /// <summary>Pauses the clock; the task stays in Doing.</summary>
    [RelayCommand]
    private void Pause() => Clock.Stop();

    [RelayCommand]
    private void Stop(DayTask task) => task.Status = DayTaskStatus.Planned;

    [RelayCommand]
    private void Delete(DayTask task)
    {
        var index = List.Items.IndexOf(task);
        if (index < 0) return;

        List.Items.RemoveAt(index);
        _toast.Show($"\"{task.Title}\" deleted", () => List.Items.Insert(Math.Min(index, List.Items.Count), task));
    }

    /// <summary>"→ 1:1" menu: this semester's objectives, "Outside objectives", then issues and asks.</summary>
    public IReadOnlyList<Objective> OneOnOneObjectives => _oneOnOne.Current.Objectives;

    public Objective OneOnOneOther => _oneOnOne.Current.Other;

    /// <summary>
    /// Progress happens while working, not the evening before the 1:1: copy the task's title there, dated today.
    /// The task itself stays as it is.
    /// </summary>
    /// <param name="task">Task whose title is copied.</param>
    /// <param name="objective">Where it goes; null for "Issues & asks".</param>
    public void SendToOneOnOne(DayTask task, Objective? objective)
    {
        if (objective is null)
        {
            var issue = new Issue(task.Title, WorkDays.Today);
            _oneOnOne.Issues.Add(issue);
            _toast.Show("Sent to issues & asks", () => _oneOnOne.Issues.Remove(issue));
            return;
        }

        var subject = new OneOnOneSubject(task.Title, WorkDays.Today);
        objective.Subjects.Add(subject);
        _toast.Show($"Sent to {objective.Title}", () => objective.Subjects.Remove(subject));
    }

    [RelayCommand]
    private void StartCheckup()
    {
        var checkup = new CheckupViewModel(List, FinishCheckup, () => { Checkup = null; BannerDismissed = true; });
        if (checkup.IsEmpty) FinishCheckup([]);
        else Checkup = checkup;
    }

    [RelayCommand]
    private void DismissBanner() => BannerDismissed = true;

    private void FinishCheckup(IEnumerable<CheckupItem> items)
    {
        var undo = TakeSnapshot();
        var yesterday = new List<string>();

        foreach (var item in items)
        {
            var task = item.Task;
            switch (item.Choice)
            {
                case CheckupChoice.Clear:
                case CheckupChoice.MarkDone: // finished yesterday: belongs to yesterday's notes
                    if (task.IsShared) yesterday.Add(task.Title);
                    List.Items.Remove(task);
                    break;
                case CheckupChoice.BackToPlanned:
                    task.Status = DayTaskStatus.Planned;
                    break;
                case CheckupChoice.Start:
                    task.Status = DayTaskStatus.Doing;
                    break;
                case CheckupChoice.Drop:
                    List.Items.Remove(task);
                    break;
            }
        }

        List.Yesterday = yesterday;
        List.YesterdayFor = WorkDays.Today;
        List.LastCheckup = WorkDays.Today;
        Checkup = null;
        OnPropertyChanged(nameof(ShowBanner));
        _toast.Show("Day ready", undo);
    }

    private Action TakeSnapshot()
    {
        var tasks = List.Items.Select(t => (Task: t, t.Status, t.DoneOn)).ToArray();
        var (lastCheckup, yesterday, yesterdayFor) = (List.LastCheckup, List.Yesterday, List.YesterdayFor);
        return () =>
        {
            List.Items.Clear();
            foreach (var (task, status, doneOn) in tasks)
            {
                task.Status = status;
                task.DoneOn = doneOn;
                List.Items.Add(task);
            }
            (List.LastCheckup, List.Yesterday, List.YesterdayFor) = (lastCheckup, yesterday, yesterdayFor);
            BannerDismissed = false;
            OnPropertyChanged(nameof(ShowBanner));
        };
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (DayTask task in e.OldItems ?? Array.Empty<DayTask>()) task.PropertyChanged -= OnTaskChanged;
        foreach (DayTask task in e.NewItems ?? Array.Empty<DayTask>()) task.PropertyChanged += OnTaskChanged;
        Rebuild();
    }

    private void OnTaskChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DayTask.Status)) Rebuild();
    }

    // Groups follow the list's order; Doing first because it's what matters now.
    private void Rebuild()
    {
        Fill(Doing, DayTaskStatus.Doing);
        Fill(Planned, DayTaskStatus.Planned);
        Fill(Done, DayTaskStatus.Done);

        OnPropertyChanged(nameof(HasDoing));
        OnPropertyChanged(nameof(HasPlanned));
        OnPropertyChanged(nameof(HasDone));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(FocusHint));
        OnPropertyChanged(nameof(ShowBanner));
    }

    private void Fill(ObservableCollection<DayTask> group, DayTaskStatus status)
    {
        var wanted = List.Items.Where(t => t.Status == status).ToList();
        if (group.SequenceEqual(wanted)) return;

        group.Clear();
        foreach (var task in wanted) group.Add(task);
    }
}
