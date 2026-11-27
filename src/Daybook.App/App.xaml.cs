using System.Windows;
using Daybook.App.Services;
using Daybook.App.ViewModels;

namespace Daybook.App;

public partial class App : Application
{
    private readonly TeamStore _teamStore = new();
    private readonly TaskStore _taskStore = new();
    private readonly RetroStore _retroStore = new();
    private readonly OneOnOneStore _oneOnOneStore = new();
    private readonly TimeStore _timeStore = new();
    private MainViewModel? _main;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _main = new MainViewModel(_teamStore.Load(), _taskStore.Load(), _retroStore.Load(), _oneOnOneStore.Load(), _timeStore.Load());
        new MainWindow { DataContext = _main }.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _teamStore.Flush();
        _taskStore.Flush();
        _retroStore.Flush();
        _oneOnOneStore.Flush();
        _main?.Clock.Shutdown(); // a closed app tracks nothing; the task is picked up again with work hours
        _timeStore.Flush();
        base.OnExit(e);
    }
}
