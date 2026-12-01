using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace Daybook.App.Services;

/// <summary>
/// Crash-safe persistence helpers shared by the stores.
/// </summary>
public static class SafeFile
{
    /// <summary>
    /// Writes to a temp file, then swaps it in, so a crash or power loss mid-write never leaves a
    /// truncated file. The previous version is kept as <c>path.bak</c>.
    /// </summary>
    public static void WriteAtomic(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, contents);

        if (File.Exists(path))
            File.Replace(temp, path, path + ".bak");
        else
            File.Move(temp, path);
    }

    /// <summary>
    /// Run before the stores load. For each data file that exists but is not valid JSON, asks the user:
    /// restore the <c>.bak</c> (Yes), start empty (No), or quit without touching anything (Cancel).
    /// Returns false when the user chose to quit.
    /// </summary>
    public static bool Preflight(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (!File.Exists(path) || IsValidJson(path)) continue;

            var name = Path.GetFileName(path);
            var backup = path + ".bak";
            if (File.Exists(backup) && IsValidJson(backup))
            {
                var answer = Ask(
                    $"{name} is damaged and can't be read.",
                    $"A backup from {File.GetLastWriteTime(backup):g} is available. It may miss your very last change. " +
                    $"Starting empty keeps the damaged file as {name}.corrupt. Exit changes nothing.",
                    "Restore backup", "Start empty", "Exit");

                if (answer == 2) return false;
                SetAside(path);
                if (answer == 0)
                {
                    File.Copy(backup, path);
                    CrashLog.Write("Load", note: $"{name} was damaged; restored from backup ({File.GetLastWriteTime(backup):g})");
                }
            }
            else
            {
                var answer = Ask(
                    $"{name} is damaged and can't be read.",
                    $"There is no backup. Starting empty keeps the damaged file as {name}.corrupt. Exit changes nothing.",
                    "Start empty", "Exit");

                if (answer == 1) return false;
                SetAside(path);
            }
        }
        return true;
    }

    /// <summary>Shows a warning with custom button labels; returns the index of the one clicked (closing the dialog picks the last).</summary>
    private static int Ask(string heading, string text, params string[] labels)
    {
        var buttons = labels.Select(l => new TaskDialogButton(l)).ToList();
        var page = new TaskDialogPage
        {
            Caption = "Daybook",
            Heading = heading,
            Text = text,
            Icon = TaskDialogIcon.Warning,
            AllowCancel = true, // Esc / ✕ is "Exit": the safe choice
        };
        foreach (var b in buttons) page.Buttons.Add(b);
        page.DefaultButton = buttons[0];

        var clicked = TaskDialog.ShowDialog(page);
        var index = buttons.IndexOf(clicked);
        return index < 0 ? labels.Length - 1 : index;
    }

    // An unreadable file (locked, access denied) is not "damaged": leave it to the store's own handling.
    private static bool IsValidJson(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var _ = JsonDocument.Parse(stream);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static void SetAside(string path)
    {
        var aside = path + ".corrupt";
        File.Move(path, aside, overwrite: true);
        CrashLog.Write("Load", note: $"{Path.GetFileName(path)} could not be read; moved to {Path.GetFileName(aside)}");
    }

    /// <summary>
    /// Call from a load failure. A file that exists but cannot be parsed is moved aside to
    /// <c>path.corrupt</c> (and logged) instead of being silently overwritten by the next save.
    /// Plain I/O failures (file locked, access denied) are left alone: the file may be fine.
    /// </summary>
    public static void Quarantine(string path, Exception cause)
    {
        if (cause is IOException or UnauthorizedAccessException) return;

        try
        {
            if (!File.Exists(path)) return;
            var aside = path + ".corrupt";
            File.Move(path, aside, overwrite: true);
            CrashLog.Write("Load", cause, $"{Path.GetFileName(path)} could not be read; moved to {Path.GetFileName(aside)}. A previous version may be in {Path.GetFileName(path)}.bak");
        }
        catch (Exception e)
        {
            CrashLog.Write("Load", e, $"could not quarantine {Path.GetFileName(path)}");
        }
    }
}
