using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Daybook.App.Models;
using Daybook.App.ViewModels;

namespace Daybook.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Activated += (_, _) => (DataContext as MainViewModel)?.OnWindowActivated();
        PreviewKeyDown += Window_PreviewKeyDown;
        // Once the window is up and idle: the Timesheet tab then opens at once the first time too.
        Loaded += (_, _) => Dispatcher.BeginInvoke(() => (DataContext as MainViewModel)?.Timesheet.Refresh(), DispatcherPriority.ApplicationIdle);
    }

    // F6 / Shift+F6: tab list -> time tracking (clock) -> page content, and back. Left/Right then move between tabs.
    private const int ZoneTabs = 0, ZoneClock = 1, ZoneContent = 2, ZoneCount = 3;
    private WeakReference<IInputElement>? _lastContentFocus;

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F6 || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;

        var zone = CurrentZone();
        if (zone == ZoneContent && Keyboard.FocusedElement is { } inPage) _lastContentFocus = new(inPage);

        var step = Keyboard.Modifiers == ModifierKeys.Shift ? ZoneCount - 1 : 1;
        FocusZone((zone + step) % ZoneCount);
        e.Handled = true;
    }

    private int CurrentZone()
    {
        for (var d = Keyboard.FocusedElement as DependencyObject; d is not null;
             d = d is Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (ReferenceEquals(d, TabStrip)) return ZoneTabs;
            if (ReferenceEquals(d, ClockButton)) return ZoneClock;
        }
        return ZoneContent;
    }

    private void FocusZone(int zone)
    {
        switch (zone)
        {
            case ZoneTabs:
                // The current tab (its Tag is "is current"), else the first one
                var tabs = TabStrip.Children.OfType<Button>().ToList();
                (tabs.FirstOrDefault(b => b.Tag is true) ?? tabs.FirstOrDefault())?.Focus();
                break;
            case ZoneClock:
                ClockButton.Focus();
                break;
            default:
                if (_lastContentFocus is not null && _lastContentFocus.TryGetTarget(out var last)
                    && last is UIElement { IsVisible: true } element && element.Focus()) break;
                PageHost.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                break;
        }
    }

    // A mouse click on a tab must not leave focus on it (it would eat the page's keys); Enter/Space keep it for the keyboard.
    private void TabStrip_Click(object sender, RoutedEventArgs e)
    {
        if (!Keyboard.IsKeyDown(Key.Enter) && !Keyboard.IsKeyDown(Key.Space)) Keyboard.ClearFocus();
    }

    // Clock menu: tasks in Doing, "Meeting / non work", Stop. Built on click, so it is current.
    private void Clock_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel { Clock: var clock }) return;
        var button = (Button)sender;

        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "Track", IsEnabled = false });
        foreach (var task in clock.Doing)
            menu.Items.Add(Item(task.Title, task.IsClocked, () => clock.Track(task)));
        if (!clock.Doing.Any())
            menu.Items.Add(new MenuItem { Header = "Nothing in Doing (Today › Start)", IsEnabled = false });
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(TimeSheet.MeetingItem, clock.IsRunning && clock.Label == TimeSheet.MeetingItem,
            () => clock.TrackMeetingCommand.Execute(null)));
        if (clock.IsRunning)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Stop tracking", false, clock.Stop));
        }
        menu.IsOpen = true;

        static MenuItem Item(string header, bool isChecked, Action act)
        {
            // Header as a TextBlock: a title with "_" must not become an access key.
            var item = new MenuItem { Header = new TextBlock { Text = header }, IsChecked = isChecked };
            item.Click += (_, _) => act();
            return item;
        }
    }
}
