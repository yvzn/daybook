using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Daybook.App.Views;

/// <summary>
/// One number in the timesheet. Plain text until it is hovered or focused, then a text box with − / + ("live"):
/// a busy week has 200 cells, and a text box and two buttons in each made the page slow to open.
/// Both templates are in TimesheetView and must put the text at the same place.
/// </summary>
[TemplatePart(Name = BoxPart, Type = typeof(TextBox))]
public sealed class TimesheetCell : Control
{
    private const string BoxPart = "PART_Box";

    public static readonly DependencyProperty IsLiveProperty = DependencyProperty.Register(
        nameof(IsLive), typeof(bool), typeof(TimesheetCell), new PropertyMetadata(false));

    public bool IsLive
    {
        get => (bool)GetValue(IsLiveProperty);
        private set => SetValue(IsLiveProperty, value);
    }

    private TextBox? Box => Template?.FindName(BoxPart, this) as TextBox;

    /// <summary>Puts the caret in the cell, its number selected.</summary>
    public void Edit()
    {
        FocusBox()?.SelectAll();
    }

    /// <summary>Puts the focus in the cell, nothing selected. Returns its text box.</summary>
    public TextBox? FocusBox()
    {
        GoLive();
        Box?.Focus();
        return Box;
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        GoLive();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        RestWhenDone();
    }

    // Touch: the tap can land before the cell went live. Clicks in the text box or on − / + don't get here.
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        FocusBox();
        e.Handled = true;
    }

    // Reached with Tab: the focus goes on to the text box.
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (e.OriginalSource == this) FocusBox();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        RestWhenDone();
    }

    private void GoLive()
    {
        IsLive = true;
        ApplyTemplate();
    }

    // Not right away: the text box still has to save what was typed, and the focus may be on its way back.
    private void RestWhenDone() => Dispatcher.BeginInvoke(() =>
    {
        if (IsMouseOver || IsKeyboardFocusWithin) return;
        // Another app is in front: the caret comes back here with the window.
        if (Box is { IsFocused: true } && Window.GetWindow(this) is { IsActive: false }) return;
        IsLive = false;
    }, DispatcherPriority.Input);
}
