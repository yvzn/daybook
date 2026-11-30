using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Daybook.App.Services;
using Daybook.App.ViewModels;

namespace Daybook.App.Views;

/// <summary>
/// The corner popup. Never takes focus (typing elsewhere goes on undisturbed), bottom-right of the main screen.
/// The timeout pauses while the mouse is over it: reading it doesn't make it vanish.
/// </summary>
public partial class NudgeWindow : Window
{
    private readonly DispatcherTimer _timeout = new();
    private bool _answered;

    public NudgeWindow(Nudge nudge)
    {
        InitializeComponent();
        Nudge = nudge;
        TitleText.Text = nudge.Title;
        DetailText.Text = nudge.Detail ?? "";
        DetailText.Visibility = nudge.Detail is null ? Visibility.Collapsed : Visibility.Visible;

        foreach (var action in nudge.Actions)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = action.Label },
                Style = (Style)FindResource(action.IsPrimary ? "PrimaryButton" : "LinkButton"),
                FontSize = 13,
                Margin = new Thickness(0, 4, 8, 0),
                Focusable = false,
            };
            if (action.IsPrimary) button.Padding = new Thickness(14, 5, 14, 5);
            button.Click += (_, _) => Answer(action.Run);
            Actions.Children.Add(button);
        }

        if (nudge.Timeout is { } timeout)
        {
            _timeout.Interval = timeout;
            _timeout.Tick += (_, _) => Answer(nudge.OnTimeout);
            _timeout.Start();
            MouseEnter += (_, _) => _timeout.Stop();
            MouseLeave += (_, _) => _timeout.Start();
        }

        SourceInitialized += (_, _) => NativeMethods.MakeNonActivating(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 8;
            Top = area.Bottom - ActualHeight - 8;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        };
    }

    public Nudge Nudge { get; }

    /// <summary>Closed without an answer: replaced by a newer popup, or the question no longer applies.</summary>
    public void Withdraw()
    {
        _answered = true;
        _timeout.Stop();
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Answer(Nudge.OnTimeout);

    private void Answer(Action? run)
    {
        if (_answered) return;
        _answered = true;
        _timeout.Stop();
        Close();
        run?.Invoke();
    }
}
