using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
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

    // ↑ / ↓: one tenth up or down, saved at once so the day's total follows. The grid is rebuilt by then:
    // put the caret back in the same cell.
    private void Cell_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down)) return;
        var box = (TextBox)sender;
        var cell = (CellViewModel)box.DataContext;
        _stepped = box; // its own text is already saved by the step: don't save it again when it loses focus

        cell.Step(box.Text, e.Key == Key.Up ? +1 : -1);
        Dispatcher.BeginInvoke(() => FocusCell(cell.Day, cell.Key), DispatcherPriority.ContextIdle);
        e.Handled = true;
    }

    private TextBox? _stepped;

    private void FocusCell(DateOnly day, string key)
    {
        var box = Descendants(this).OfType<TextBox>()
            .FirstOrDefault(b => b.DataContext is CellViewModel c && c.Day == day && c.Key == key);
        _stepped = null;
        if (box is null) return;
        box.Focus();
        box.SelectAll();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var grandchild in Descendants(child)) yield return grandchild;
        }
    }

    private void Cell_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender == _stepped) return;
        ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
    }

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
        e.Handled = true;
    }
}
