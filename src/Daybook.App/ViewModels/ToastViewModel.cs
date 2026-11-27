using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Daybook.App.ViewModels;

/// <summary>
/// "Bob removed · Undo" bar. Replaces confirmation dialogs: act first, offer undo for a few seconds.
/// </summary>
public partial class ToastViewModel : ObservableObject
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private Action? _undo;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isVisible;

    [ObservableProperty]
    private bool _canUndo;

    /// <summary>"Undo" most of the time; another word when the action is not an undo ("Count as meeting").</summary>
    [ObservableProperty]
    private string _actionLabel = "Undo";

    /// <summary>Goes up on every Show, even one replacing a toast still visible: the view replays its entrance on it.</summary>
    [ObservableProperty]
    private int _showCount;

    public ToastViewModel() => _timer.Tick += (_, _) => Hide();

    public void Show(string message, Action? undo = null, string actionLabel = "Undo", TimeSpan? duration = null)
    {
        Message = message;
        _undo = undo;
        CanUndo = undo is not null;
        ActionLabel = actionLabel;
        IsVisible = true;
        ShowCount++;
        _timer.Stop();
        _timer.Interval = duration ?? TimeSpan.FromSeconds(5);
        _timer.Start();
    }

    [RelayCommand]
    private void Undo()
    {
        var undo = _undo;
        Hide();
        undo?.Invoke();
    }

    private void Hide()
    {
        _timer.Stop();
        _undo = null;
        IsVisible = false;
    }
}
