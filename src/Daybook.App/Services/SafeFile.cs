using System.IO;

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
