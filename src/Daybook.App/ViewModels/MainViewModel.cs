using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;

namespace Daybook.App.ViewModels;

/// <summary>
/// Navigation: Today | Standup | Retro | 1:1 | Timesheet tabs, and the clock in the tab bar. Edit team is a page under Standup, Settings under Timesheet; Semester review and
/// Objectives are pages under 1:1.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly OneOnOneBook _oneOnOneBook;
    private readonly TimeSheet _time;
    private readonly IShell _shell;

    public ToastViewModel Toast { get; } = new();
    public ClockViewModel Clock { get; }
    public CatchupViewModel Catchup { get; }
    public TodayViewModel Today { get; }
    public TimesheetViewModel Timesheet { get; }
    public TimesheetSettingsViewModel TimesheetSettings { get; }
    public StandupNotesViewModel Notes { get; }
    public StandupViewModel Standup { get; }
    public EditTeamViewModel EditTeam { get; }
    public RetroViewModel Retro { get; }
    public OneOnOneViewModel OneOnOne { get; }
    public EditObjectivesViewModel EditObjectives { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodayTab), nameof(IsStandupTab), nameof(IsRetroTab), nameof(IsOneOnOneTab), nameof(IsTimesheetTab),
        nameof(IsTimesheetPage), nameof(TemplatedPage))]
    private ObservableObject _currentPage;

    public bool IsTodayTab => CurrentPage == Today;
    public bool IsStandupTab => CurrentPage == Standup || CurrentPage == EditTeam;
    public bool IsRetroTab => CurrentPage == Retro;
    public bool IsTimesheetTab => CurrentPage == Timesheet || CurrentPage == TimesheetSettings;

    /// <summary>The window keeps the timesheet page alive and shows or hides it; the other pages are built when opened.</summary>
    public bool IsTimesheetPage => CurrentPage == Timesheet;
    public ObservableObject? TemplatedPage => IsTimesheetPage ? null : CurrentPage;

    public bool IsOneOnOneTab => CurrentPage == OneOnOne || CurrentPage == EditObjectives || CurrentPage is SharedEarlierViewModel;

    public MainViewModel(Team team, TaskList tasks, RetroList retro, OneOnOneBook oneOnOne, TimeSheet time, IShell shell)
    {
        _oneOnOneBook = oneOnOne;
        _time = time;
        _shell = shell;
        Clock = new ClockViewModel(time, tasks, Toast, shell);
        Clock.DayEnded += (_, _) => AskEndOfDay();
        Clock.NewTaskAsked += (_, _) => OpenNewTask();
        Catchup = new CatchupViewModel(time, Toast);
        Clock.Returned += (_, _) => Catchup.Refresh();
        Today = new TodayViewModel(tasks, oneOnOne, Clock, Catchup, Toast);
        Timesheet = new TimesheetViewModel(time, Toast, ShowTimesheetSettings);
        TimesheetSettings = new TimesheetSettingsViewModel(time, Toast, changed: () => Timesheet.Refresh(), back: ShowTimesheet);
        Notes = new StandupNotesViewModel(tasks, Toast);
        Standup = new StandupViewModel(team, Notes, Toast, () => CurrentPage = EditTeam!);
        EditTeam = new EditTeamViewModel(team, Toast, ShowStandup);
        Retro = new RetroViewModel(retro, Toast);
        OneOnOne = new OneOnOneViewModel(oneOnOne, Toast, () => OpenSemesterReview(oneOnOne.Current), ShowEditObjectives);
        EditObjectives = new EditObjectivesViewModel(oneOnOne, Toast, ShowOneOnOne);
        _currentPage = Today;
    }

    /// <summary>End of the work day: today's numbers, to catch a forgotten switch while it's fresh.</summary>
    private void AskEndOfDay()
    {
        var today = WorkDays.Today;
        var reported = _time.Reported(today, DateTime.Now).Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).ToList();
        if (reported.Count == 0) return;

        var summary = string.Join(" · ", reported.Select(kv =>
            $"{TimesheetViewModel.FormatTenths(kv.Value)} {(kv.Key == TimeSheet.NoItem ? "no ticket" : kv.Key == TimeSheet.MeetingItem ? "meeting" : "#" + kv.Key)}"));
        _shell.Nudge(new Nudge("day", "Today's timesheet. Looks right?", summary,
        [
            new NudgeAction("Looks right", () => { }, IsPrimary: true),
            new NudgeAction("Open timesheet", OpenTimesheet),
        ]));
    }

    /// <summary>From a popup or the tray: the window, on the Timesheet tab.</summary>
    public void OpenTimesheet()
    {
        _shell.ShowApp();
        ShowTimesheet();
    }

    /// <summary>From a popup: the window, on Today, add box focused; the next task added starts and takes the clock.</summary>
    private void OpenNewTask()
    {
        _shell.ShowApp();
        ShowToday();
        Today.TracksNext = true;
    }

    partial void OnCurrentPageChanging(ObservableObject value)
    {
        if (CurrentPage is SharedEarlierViewModel leaving) leaving.Detach();
    }

    /// <summary>Tab order, as in the tab bar. Keyboard: Ctrl+1..5 pick one, Ctrl+Tab / Ctrl+Shift+Tab cycle.</summary>
    private Action[] TabShows => [ShowToday, ShowStandup, ShowRetro, ShowOneOnOne, ShowTimesheet];

    private int CurrentTabIndex => IsTodayTab ? 0 : IsStandupTab ? 1 : IsRetroTab ? 2 : IsOneOnOneTab ? 3 : 4;

    [RelayCommand]
    private void ShowTab(string index) => TabShows[int.Parse(index)]();

    [RelayCommand]
    private void NextTab() => TabShows[(CurrentTabIndex + 1) % TabShows.Length]();

    [RelayCommand]
    private void PreviousTab() => TabShows[(CurrentTabIndex + TabShows.Length - 1) % TabShows.Length]();

    [RelayCommand]
    private void ShowRetro() => CurrentPage = Retro;

    [RelayCommand]
    private void ShowOneOnOne()
    {
        OneOnOne.Refresh();
        CurrentPage = OneOnOne;
    }

    private void ShowEditObjectives()
    {
        EditObjectives.Refresh();
        CurrentPage = EditObjectives;
    }

    /// <summary>The current semester (back to 1:1), or a past one (back to the current semester).</summary>
    private void OpenSemesterReview(Semester semester)
    {
        var isCurrent = semester == _oneOnOneBook.Current;
        CurrentPage = new SharedEarlierViewModel(_oneOnOneBook, semester, Toast,
            back: isCurrent ? ShowOneOnOne : () => OpenSemesterReview(_oneOnOneBook.Current),
            openSemester: OpenSemesterReview,
            semesterStarted: ShowOneOnOne);
    }

    /// <summary>Window got focus: pick up a new day if the app stayed open overnight.</summary>
    public void OnWindowActivated()
    {
        Today.RefreshDay();
        Catchup.Refresh();
    }

    [RelayCommand]
    private void ShowToday()
    {
        Catchup.Refresh();
        CurrentPage = Today;
    }

    [RelayCommand]
    private void ShowTimesheet()
    {
        Timesheet.Refresh();
        CurrentPage = Timesheet;
    }

    private void ShowTimesheetSettings()
    {
        TimesheetSettings.Refresh();
        CurrentPage = TimesheetSettings;
    }

    [RelayCommand]
    private void ShowStandup()
    {
        Standup.SyncWithTeam();
        Notes.Refresh();
        CurrentPage = Standup;
    }
}
