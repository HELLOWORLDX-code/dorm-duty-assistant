using System.IO;
using System.Security;

namespace DormDuty.App;

/// <summary>Resolves one writable data location for every part of the desktop app.</summary>
public static class AppPaths
{
    public static string BaseDirectory { get; } = AppContext.BaseDirectory;

    public static bool IsPreview { get; } = Environment.GetCommandLineArgs()
        .Any(arg => arg.Equals("--preview", StringComparison.OrdinalIgnoreCase) || arg.Equals("--self-test", StringComparison.OrdinalIgnoreCase));

    public static string DataDirectory { get; } = ResolveDataDirectory();

    private static string ResolveDataDirectory()
    {
        // Preview runs must never read or modify a resident's real settings/history.
        if (IsPreview)
        {
            var previewDirectory = Path.Combine(BaseDirectory, Environment.GetCommandLineArgs().Contains("--self-test")
                ? "data-selftest-" + Guid.NewGuid().ToString("N") : "data-preview");
            Directory.CreateDirectory(previewDirectory);
            return previewDirectory;
        }

        var portableDirectory = Path.Combine(BaseDirectory, "data-public");
        if (CanWriteTo(portableDirectory)) return portableDirectory;

        var userDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DutyRoster.OpenSource", "data-public");
        Directory.CreateDirectory(userDirectory);
        return userDirectory;
    }

    private static bool CanWriteTo(string directory)
    {
        var probePath = Path.Combine(directory, $".write-probe-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            Directory.CreateDirectory(directory);
            using (var probe = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                probe.WriteByte(0);
                probe.Flush();
            }
            File.Delete(probePath);
            created = false;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(probePath); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
                {
                    // If the directory becomes read-only during the probe, use the user folder.
                }
            }
        }
    }
}
