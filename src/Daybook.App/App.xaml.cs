using System.Windows;
using Daybook.App.Services;
using Daybook.App.ViewModels;
using Forms = System.Windows.Forms;

namespace Daybook.App;

/// <summary>
/// One Daybook at a time, living in the tray: closing the window hides it so the clock keeps going.
/// Quit from the tray icon. Starting Daybook again brings the running one to the front.
/// </summary>
public partial class App : Application
{
    private const string InstanceName = @"Local\Daybook.App";

    private readonly TeamStore _teamStore = new();
    private readonly TaskStore _taskStore = new();
    private readonly RetroStore _retroStore = new();
    private readonly OneOnOneStore _oneOnOneStore = new();
    private readonly TimeStore _timeStore = new();
    private readonly Shell _shell = new();
    private Mutex? _instance;
    private EventWaitHandle? _showSignal;
    private RegisteredWaitHandle? _showWait;
    private MainViewModel? _main;
    private MainWindow? _window;
    private Forms.NotifyIcon? _tray;
    private bool _quitting;
    private bool _toldAboutTray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterCrashLogging();

        _instance = new Mutex(true, InstanceName, out var isFirst);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");
        if (!isFirst)
        {
            _showSignal.Set(); // the running one comes to the front
            _instance.Dispose();
            _instance = null;
            Shutdown();
            return;
        }
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.BeginInvoke(_shell.ShowApp), null, -1, false);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Damaged data file: offer the backup before anything loads (or reads, or overwrites) it.
        if (!SafeFile.Preflight([TeamStore.FilePath, TaskStore.FilePath, RetroStore.FilePath, OneOnOneStore.FilePath, TimeStore.FilePath]))
        {
            Shutdown();
            return;
        }

        _main = new MainViewModel(_teamStore.Load(), _taskStore.Load(), _retroStore.Load(), _oneOnOneStore.Load(), _timeStore.Load(), _shell);
        _window = new MainWindow { DataContext = _main };
        _window.Closing += OnWindowClosing;
        _shell.Attach(_window);
        CreateTray();
        _window.Show();
    }

    // Leaves a trace in %AppData%\Daybook\crash.log. Handlers only log: the crash itself still happens.
    private static void RegisterCrashLogging()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashLog.Write(e.IsTerminating ? "Fatal (AppDomain)" : "Unhandled (AppDomain)", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
            CrashLog.Write("Unobserved task exception", e.Exception);
        Current.DispatcherUnhandledException += (_, e) =>
            CrashLog.Write("Fatal (UI thread)", e.Exception);
    }

    // ✕ hides: the clock and its reminders keep going. Said once per session, since it surprises.
    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_quitting) return;
        e.Cancel = true;
        _window!.Hide();

        if (_toldAboutTray) return;
        _toldAboutTray = true;
        _shell.Nudge(new Nudge("tray", "Daybook is still running", "In the tray, for the clock and its reminders. Quit from the tray icon.",
            [new NudgeAction("OK", () => { }, IsPrimary: true), new NudgeAction("Quit now", Quit)], TimeSpan.FromSeconds(10)));
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, _) => FillTrayMenu(menu);
        menu.Items.Add("…"); // filled on opening; an empty menu doesn't open

        _tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "Daybook",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) _shell.ShowApp(); };
        _main!.Clock.PropertyChanged += (_, _) => _tray.Text = TrayText();
        _tray.Text = TrayText();
    }

    private void FillTrayMenu(Forms.ContextMenuStrip menu)
    {
        var clock = _main!.Clock;
        menu.Items.Clear();
        menu.Items.Add(new Forms.ToolStripMenuItem(clock.IsRunning ? $"● {clock.Label} · {clock.ElapsedText}" : "Not tracking") { Enabled = false });
        menu.Items.Add(new Forms.ToolStripSeparator());
        var open = new Forms.ToolStripMenuItem("Open Daybook", null, (_, _) => _shell.ShowApp());
        open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add(open);
        menu.Items.Add(new Forms.ToolStripMenuItem("Timesheet", null, (_, _) => _main.OpenTimesheet()));
        if (clock.IsRunning) menu.Items.Add(new Forms.ToolStripMenuItem("Stop tracking", null, (_, _) => clock.Stop()));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Quit Daybook", null, (_, _) => Quit()));
    }

    // Tray tooltips are capped at 63 characters.
    private string TrayText()
    {
        var clock = _main!.Clock;
        var text = clock.IsRunning ? $"Daybook · {clock.Label} · {clock.ElapsedText}" : "Daybook · not tracking";
        return text.Length <= 63 ? text : text[..62] + "…";
    }

    private void Quit()
    {
        _quitting = true;
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _quitting = true; // logging off: let the window close
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_main is not null)
        {
            _teamStore.Flush();
            _taskStore.Flush();
            _retroStore.Flush();
            _oneOnOneStore.Flush();
            _main.Clock.Shutdown(); // a closed app tracks nothing; the task is picked up again with work hours
            _timeStore.Flush();
        }

        _tray?.Dispose();
        _showWait?.Unregister(null);
        _instance?.ReleaseMutex();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
