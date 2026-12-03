using System.Windows.Controls;
using System.Windows.Input;

namespace Daybook.App.Views;

public partial class TimesheetSettingsView : UserControl
{
    public TimesheetSettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) => WorkHoursBox.Focus();
    }

    // Enter saves, Esc puts back what is saved; clicking away saves too.
    private void Field_KeyDown(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;
        if (e.Key == Key.Escape) box.GetBindingExpression(TextBox.TextProperty)!.UpdateTarget();
        else if (e.Key == Key.Enter) box.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        else return;

        box.SelectAll();
        e.Handled = true;
    }

    private void Field_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
        ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
}
