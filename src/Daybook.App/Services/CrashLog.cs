using System.IO;

namespace Daybook.App.Services;

/// <summary>
/// Appends crashes and data-recovery events to %AppData%\Daybook\crash.log.
/// Never throws: logging must not make a bad situation worse.
/// </summary>
public static class CrashLog
{
    private const long MaxBytes = 1_000_000;

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Daybook", "crash.log");

    public static void Write(string source, Exception? exception = null, string? note = null)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

            // Keep one previous generation rather than growing forever.
            var info = new FileInfo(FilePath);
            if (info.Exists && info.Length > MaxBytes)
                File.Move(FilePath, FilePath + ".old", overwrite: true);

            var text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}"
                       + (note is null ? "" : $": {note}")
                       + Environment.NewLine
                       + (exception is null ? "" : exception + Environment.NewLine)
                       + Environment.NewLine;
            File.AppendAllText(FilePath, text);
        }
        catch
        {
            // Nothing sensible left to do.
        }
    }
}
