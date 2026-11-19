using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daybook.App.Models;

namespace Daybook.App.ViewModels;

public enum NoteKind { Done, Doing, Planned }

/// <summary>One line in the notes; the view picks the icon from <see cref="Kind"/>.</summary>
public sealed record NoteLine(string Text, NoteKind Kind);

/// <summary>"My standup notes": the shared tasks, as yesterday / today. Refreshed when the Standup tab opens.</summary>
public partial class StandupNotesViewModel(TaskList list, ToastViewModel toast) : ObservableObject
{
    [ObservableProperty]
    private IReadOnlyList<NoteLine> _yesterday = [];

    [ObservableProperty]
    private IReadOnlyList<NoteLine> _today = [];

    public bool HasNotes => Yesterday.Count > 0 || Today.Count > 0;
    public bool HasYesterday => Yesterday.Count > 0;
    public bool HasToday => Today.Count > 0;

    public void Refresh()
    {
        var today = WorkDays.Today;
        var shared = list.Items.Where(t => t.IsShared).ToList();

        Yesterday =
        [
            .. (list.YesterdayFor == today ? list.Yesterday : []).Select(title => new NoteLine(title, NoteKind.Done)),
            .. shared.Where(t => t.IsDone && t.DoneOn < today).Select(t => new NoteLine(t.Title, NoteKind.Done)),
        ];
        Today =
        [
            .. shared.Where(t => t.IsDoing).Select(t => new NoteLine(t.Title, NoteKind.Doing)),
            .. shared.Where(t => t.IsDone && t.DoneOn == today).Select(t => new NoteLine(t.Title, NoteKind.Done)),
            .. shared.Where(t => t.IsPlanned).Select(t => new NoteLine(t.Title, NoteKind.Planned)),
        ];

        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(HasYesterday));
        OnPropertyChanged(nameof(HasToday));
    }

    /// <summary>Plain text with the same marks as the screen (✔ done, ▶ doing), ready to paste in a chat.</summary>
    [RelayCommand]
    private void Copy()
    {
        var text = new StringBuilder();
        AppendSection(text, "Yesterday", Yesterday);
        AppendSection(text, "Today", Today);

        try
        {
            Clipboard.SetText(text.ToString().TrimEnd());
            toast.Show("Copied");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            toast.Show("Clipboard busy, try again");
        }
    }

    private static void AppendSection(StringBuilder text, string label, IReadOnlyList<NoteLine> lines)
    {
        if (lines.Count == 0) return;
        if (text.Length > 0) text.AppendLine();
        text.AppendLine(label);
        foreach (var line in lines)
        {
            var mark = line.Kind switch { NoteKind.Done => "✔", NoteKind.Doing => "▶", _ => "•" };
            text.AppendLine($"{mark} {line.Text}");
        }
    }
}
