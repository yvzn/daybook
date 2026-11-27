using System.Text.RegularExpressions;

namespace Daybook.App.Models;

/// <summary>
/// Timesheet item ids live in the task title, as "#ABC-123": nothing extra to fill, rename the task to change it.
/// </summary>
public static partial class ItemIds
{
    // "#" at the start of a word, then letters, digits and - _ . / (not ending on punctuation).
    [GeneratedRegex(@"(?<!\S)#([\p{L}\p{N}](?:[\p{L}\p{N}_\-./]*[\p{L}\p{N}])?)")]
    private static partial Regex Token();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    /// <summary>First "#id" in the title, without the "#"; null when there is none.</summary>
    public static string? Parse(string title) => Token().Match(title) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Title without its "#id": tells the same task apart before and after an id was added.</summary>
    public static string Strip(string title) => Spaces().Replace(Token().Replace(title, ""), " ").Trim();
}
