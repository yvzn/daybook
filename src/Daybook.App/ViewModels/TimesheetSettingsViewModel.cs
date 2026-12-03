using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;

namespace Daybook.App.ViewModels;

/// <summary>
/// Timesheet settings: work hours and the ticket link. Set once, so they live here rather than above the grid.
/// No Save button: Enter or leaving a field applies it, with undo in the toast.
/// </summary>
public partial class TimesheetSettingsViewModel(TimeSheet sheet, ToastViewModel toast, Action changed, Action back) : ObservableObject
{
    /// <summary>"9:00–12:00, 14:00–18:00": when the clock runs by itself. Typing "9-12, 14-18" is enough.</summary>
    public string WorkHoursText
    {
        get => TimesheetViewModel.FormatHours(sheet.WorkHours);
        set
        {
            if (TimesheetViewModel.ParseHours(value) is { } blocks)
            {
                var before = sheet.WorkHours.ToList();
                sheet.SetWorkHours(blocks);
                if (!before.SequenceEqual(blocks))
                {
                    changed();
                    toast.Show($"Work hours: {TimesheetViewModel.FormatHours(blocks)}", () =>
                    {
                        sheet.SetWorkHours(before);
                        OnPropertyChanged(nameof(WorkHoursText));
                        changed();
                    });
                }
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
                changed();
                toast.Show(text is null ? "Ticket ids are plain text again" : "Ticket ids now open their ticket", () =>
                {
                    sheet.TicketUrl = before;
                    OnPropertyChanged(nameof(TicketUrlText));
                    changed();
                });
            }
            OnPropertyChanged(nameof(TicketUrlText));
        }
    }

    /// <summary>Fields show what is saved, e.g. after an undo from the timesheet.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(WorkHoursText));
        OnPropertyChanged(nameof(TicketUrlText));
    }

    [RelayCommand]
    private void Back() => back();
}
