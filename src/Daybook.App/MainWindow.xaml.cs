using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Daybook.App.Models;
using Daybook.App.ViewModels;

namespace Daybook.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Activated += (_, _) => (DataContext as MainViewModel)?.OnWindowActivated();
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
