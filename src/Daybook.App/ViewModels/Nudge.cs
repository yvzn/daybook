namespace Daybook.App.ViewModels;

/// <summary>A button on a popup. <see cref="IsPrimary"/>: the likely answer, drawn as the blue button.</summary>
public sealed record NudgeAction(string Label, Action Run, bool IsPrimary = false);

/// <summary>
/// A small question in the corner of the screen ("Still on #319550?"), Slack-style. One at a time: a new one replaces
/// the old. <see cref="OnTimeout"/> runs if nobody answers within <see cref="Timeout"/> (null: it stays until answered),
/// and when it's closed with ✕: ignoring it means the default answer.
/// </summary>
public sealed record Nudge(
    string Kind,
    string Title,
    string? Detail,
    IReadOnlyList<NudgeAction> Actions,
    TimeSpan? Timeout = null,
    Action? OnTimeout = null);

/// <summary>What view models need from the app around them: popups, and bringing the window back.</summary>
public interface IShell
{
    /// <summary>The Daybook window is visible and active: a toast in it will be seen.</summary>
    bool IsInFront { get; }

    void Nudge(Nudge nudge);

    /// <summary>Closes the popup if it is of that kind (the question was answered another way).</summary>
    void Dismiss(string kind);

    /// <summary>Shows the window (from the tray), in front.</summary>
    void ShowApp();
}
