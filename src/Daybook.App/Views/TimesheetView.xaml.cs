using System.Windows.Controls;
using System.Windows.Input;
using Daybook.App.ViewModels;

namespace Daybook.App.Views;

public partial class TimesheetView : UserControl
{
    public TimesheetView() => InitializeComponent();

    // A cell: Enter commits, Esc cancels, clicking away commits.
    private void Cell_KeyDown(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;
        if (e.Key == Key.Escape) box.GetBindingExpression(TextBox.TextProperty)!.UpdateTarget();
        else if (e.Key != Key.Enter) return;

        Keyboard.ClearFocus();
        e.Handled = true;
    }

    private void Cell_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
        ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)!.UpdateSource();

    private void AddItem_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var box = (TextBox)sender;
        if (box.DataContext is WeekViewModel week) week.AddItemCommand.Execute(box.Text);
        e.Handled = true;
    }
}
