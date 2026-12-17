using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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

    // ↑ / ↓: one tenth up or down, saved at once so the day's total follows.
    private void Cell_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down)) return;
        var box = (TextBox)sender;
        ((CellViewModel)box.DataContext).Step(box.Text, e.Key == Key.Up ? +1 : -1);
        ShowSaved(box);
        box.SelectAll();
        e.Handled = true;
    }

    private void Cell_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var box = (TextBox)sender;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        ShowSaved(box);
    }

    // What was typed may be no number, or the same one written otherwise (".3"): show what is saved.
    private static void ShowSaved(TextBox box) => box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();

    // Titles next to an id: the full list only when they don't fit, otherwise it would say the same thing again.
    private void Preview_ToolTipOpening(object sender, ToolTipEventArgs e)
    {
        var block = (TextBlock)sender;
        var full = new FormattedText(block.Text, System.Globalization.CultureInfo.CurrentCulture, block.FlowDirection,
            new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch), block.FontSize,
            block.Foreground, VisualTreeHelper.GetDpi(block).PixelsPerDip);
        if (full.WidthIncludingTrailingWhitespace <= block.ActualWidth) e.Handled = true;
    }

    private void AddItem_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var box = (TextBox)sender;
        if (box.DataContext is WeekViewModel week) week.AddItemCommand.Execute(box.Text);
        box.Clear();
        e.Handled = true;
    }
}
