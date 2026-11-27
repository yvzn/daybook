using CommunityToolkit.Mvvm.ComponentModel;

namespace Daybook.App.Models;

public enum DayTaskStatus { Planned, Doing, Done }

public partial class DayTask(string title) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ItemId), nameof(ItemIdText), nameof(TitleText))]
    private string _title = title;

    /// <summary>Timesheet item, kept in the title as "#ABC-123" (typing it there is the shortcut).</summary>
    public string? ItemId => ItemIds.Parse(Title);

    /// <summary>
    /// Title as shown on the row, without its id: the pill shows it. Editing works on <see cref="Title"/> itself.
    /// Settable only so the row can bind two-way; it does not change the title.
    /// </summary>
    public string TitleText
    {
        get => ItemIds.Strip(Title);
        set { }
    }

    /// <summary>The pill's text: the id without "#", empty when there is none.</summary>
    public string ItemIdText => ItemId ?? "";

    /// <summary>The clock runs on this task. Only one at a time; not saved (the clock stops when the app exits).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTrack))]
    private bool _isClocked;

    /// <summary>In Doing but the clock is elsewhere: offer to move it here.</summary>
    public bool CanTrack => IsDoing && !IsClocked;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDone), nameof(IsDoing), nameof(IsPlanned), nameof(CanTrack))]
    private DayTaskStatus _status;

    /// <summary>Worth mentioning at standup.</summary>
    [ObservableProperty]
    private bool _isShared;

    /// <summary>Day it was finished: tells "done yesterday" from "done today".</summary>
    [ObservableProperty]
    private DateOnly? _doneOn;

    public bool IsDoing => Status == DayTaskStatus.Doing;
    public bool IsPlanned => Status == DayTaskStatus.Planned;

    /// <summary>Checkbox binding: ticking marks done, unticking puts it back in Planned.</summary>
    public bool IsDone
    {
        get => Status == DayTaskStatus.Done;
        set => Status = value ? DayTaskStatus.Done : DayTaskStatus.Planned;
    }

    partial void OnStatusChanged(DayTaskStatus value) =>
        DoneOn = value == DayTaskStatus.Done ? DoneOn ?? WorkDays.Today : null;
}
