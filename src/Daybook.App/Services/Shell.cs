using System.Windows;
using System.Windows.Threading;
using Daybook.App.ViewModels;
using Daybook.App.Views;

namespace Daybook.App.Services;

/// <summary>
/// Popups and the main window. A popup that comes while you present (or play full screen) waits until you're done.
/// </summary>
public sealed class Shell : IShell
{
    private readonly DispatcherTimer _retry = new() { Interval = TimeSpan.FromSeconds(20) };
    private Window? _main;
    private NudgeWindow? _current;
    private Nudge? _pending;

    public Shell() => _retry.Tick += (_, _) => ShowPending();

    public void Attach(Window main) => _main = main;

    public bool IsInFront => _main is { IsVisible: true, IsActive: true } main && main.WindowState != WindowState.Minimized;

    public void Nudge(Nudge nudge)
    {
        _pending = nudge;
        ShowPending();
    }

    public void Dismiss(string kind)
    {
        if (_pending?.Kind == kind) _pending = null;
        if (_current?.Nudge.Kind == kind) _current.Withdraw();
    }

    public void ShowApp()
    {
        if (_main is null) return;
        _main.Show();
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    private void ShowPending()
    {
        if (_pending is not { } nudge)
        {
            _retry.Stop();
            return;
        }
        if (NativeMethods.IsUserBusy())
        {
            _retry.Start();
            return;
        }

        _retry.Stop();
        _pending = null;
        _current?.Withdraw();
        var window = new NudgeWindow(nudge);
        window.Closed += (_, _) => { if (_current == window) _current = null; };
        _current = window;
        window.Show();
    }
}
