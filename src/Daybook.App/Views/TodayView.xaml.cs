using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Daybook.App.Models;
using Daybook.App.ViewModels;

namespace Daybook.App.Views;

public partial class TodayView : UserControl
{
    public TodayView()
    {
        InitializeComponent();
        Loaded += (_, _) => AddBox.Focus();
    }

    // Inline rename. The row shows the title without its id (the pill shows it); editing shows the whole title,
    // "#id" included, so the id is edited like the rest of the text. Enter commits, Esc cancels, clicking away commits.
    private void Title_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var box = (TextBox)sender;
        var caret = box.CaretIndex;
        box.Text = ((DayTask)box.DataContext).Title;
        box.CaretIndex = Math.Min(caret, box.Text.Length);
    }

    private void Title_KeyDown(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;
        if (e.Key == Key.Escape) box.Tag = Cancelled;
        else if (e.Key != Key.Enter) return;

        AddBox.Focus();
        e.Handled = true;
    }

    private const string Cancelled = "cancelled";

    private void Title_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var box = (TextBox)sender;
        var task = (DayTask)box.DataContext;
        var title = box.Text.Trim();
        if (title.EndsWith('#')) title = title[..^1].TrimEnd(); // "+ ticket" clicked, no number typed

        // Esc, or empty: quietly keep the old title (delete is the ✕).
        if (box.Tag is Cancelled || title.Length == 0) box.Tag = null;
        else task.Title = title;

        box.GetBindingExpression(TextBox.TextProperty)!.UpdateTarget(); // back to the title without its id
    }

    // Id pill: edit the title with the id selected, or with " #" added and the caret after it.
    private void IdPill_Click(object sender, RoutedEventArgs e)
    {
        var pill = (Button)sender;
        var task = (DayTask)pill.DataContext;
        var box = ((DockPanel)pill.Parent).Children.OfType<TextBox>().Single();

        box.Focus(); // shows the whole title
        if (task.ItemId is { } id && box.Text.IndexOf("#" + id, StringComparison.Ordinal) is var at and >= 0)
        {
            box.Select(at + 1, id.Length);
        }
        else
        {
            box.Text = box.Text.TrimEnd() + " #";
            box.CaretIndex = box.Text.Length;
        }
    }

    // Catch-up "Other…": tasks in Doing, Meeting / non work, items tracked lately.
    private void CatchupOther_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TodayViewModel vm) return;
        var button = (Button)sender;

        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "Count on", IsEnabled = false });
        foreach (var target in vm.Catchup.Targets(vm.Clock.Doing))
        {
            var label = target.Item is null ? target.Title
                : target.Item == target.Title ? target.Item
                : $"{target.Item} · {ItemIds.Strip(target.Title)}";
            var item = new MenuItem { Header = new TextBlock { Text = label } };
            item.Click += (_, _) => vm.Catchup.CountOn(target);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    // "→ 1:1": a short menu of this semester's objectives, "Outside objectives", then "Issues & asks". Built on click, so it is current.
    private void SendToOneOnOne_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TodayViewModel vm) return;
        var button = (Button)sender;
        var task = (DayTask)button.DataContext;

        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "Send to 1:1", IsEnabled = false });
        foreach (var objective in vm.OneOnOneObjectives)
            menu.Items.Add(Item(objective.Title, () => vm.SendToOneOnOne(task, objective)));
        if (vm.OneOnOneObjectives.Count == 0)
            menu.Items.Add(new MenuItem { Header = "No objectives yet (1:1 tab › Edit)", IsEnabled = false });
        menu.Items.Add(Item(vm.OneOnOneOther.Title, () => vm.SendToOneOnOne(task, vm.OneOnOneOther)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Issues & asks", () => vm.SendToOneOnOne(task, null)));
        menu.IsOpen = true;

        static MenuItem Item(string header, Action send)
        {
            // Header as a TextBlock: an objective title with "_" must not become an access key.
            var item = new MenuItem { Header = new TextBlock { Text = header } };
            item.Click += (_, _) => send();
            return item;
        }
    }
}
