using System;
using System.IO;

namespace Axicultus;

public static class ProductStorage
{
    public const string ProductName = "Axicultus";
    public const string LegacyName = "EasiSlides";

    // Existing installations keep their chosen data directory. Fresh installations use the new name.
    public static string WorkingDirectory(string parent) => SelectDirectory(parent, ProductName, LegacyName);

    public static string WinFormsProfileDirectory(string parent) => Path.Combine(parent, "Axicultuss");

    public static string WinFormsWorkingDirectory(string parent)
    {
        var current = WinFormsProfileDirectory(parent);
        var previous = WorkingDirectory(parent);
        return !Directory.Exists(current) && Directory.Exists(previous) ? previous : current;
    }

    public static string WpfProfileDirectory(string parent) => Path.Combine(parent, ProductName);

    /// <summary>
    /// The folder of the licence state: one for a Windows user, shared by both apps. The caller gives %LOCALAPPDATA%,
    /// and only the real start of an app does so: a test or a harness gives a folder of its own.
    /// </summary>
    public static string LicenceStateDirectory(string localAppData) => Path.Combine(localAppData, "AxicultusLicence");

    private static string SelectDirectory(string parent, string current, string previous)
    {
        string preferred = Path.Combine(parent, current);
        string legacy = Path.Combine(parent, previous);
        return !Directory.Exists(preferred) && Directory.Exists(legacy) ? legacy : preferred;
    }

    public static string SongDatabase(string workingFolder) =>
        SongDatabaseIn(Path.Combine(workingFolder, "Admin", "Database"));

    /// <summary>
    /// Whether Axicultus works in the folder on the drive in place of its default one under Documents, which its settings
    /// name (<paramref name="saved"/>) or leave open. A saved default folder with a song database in it is the one the
    /// operator works in and stays (a120): a folder that comes to the drive later, or was there when the operator chose
    /// the default one, would take the lists and songs saved there out of sight at the next start.
    /// </summary>
    public static bool DriveFolderReplacesDefault(string defaultFolder, string driveFolder, bool saved) =>
        Directory.Exists(driveFolder) && !(saved && File.Exists(SongDatabase(defaultFolder)));

    public static string SongDatabaseIn(string directory) => SelectFile(directory, "AxicultusDb.db", "EasiSlidesDb.db");

    public static string HelpFileIn(string directory) => SelectFile(directory, "AxicultusHelp.chm", "EasiSlidesHelp.chm");

    private static string SelectFile(string directory, string current, string previous)
    {
        string preferred = Path.Combine(directory, current);
        string legacy = Path.Combine(directory, previous);
        return !File.Exists(preferred) && File.Exists(legacy) ? legacy : preferred;
    }

    public static string ResolveLegacyBackground(string path, string? workingFolder)
    {
        const string oldImages = @"C:\EasiSlides\Images\";
        if (string.IsNullOrEmpty(path) || string.IsNullOrWhiteSpace(workingFolder)
            || !path.StartsWith(oldImages, StringComparison.OrdinalIgnoreCase) || File.Exists(path))
            return path;

        string relative = path[oldImages.Length..];
        if (Path.IsPathRooted(relative) || Array.IndexOf(relative.Split('\\', '/'), "..") >= 0)
            return path;

        string relocated = Path.Combine(workingFolder, "Images", relative);
        return File.Exists(relocated) ? relocated : path;
    }

    public static bool IsDocumentRoot(string name) => name is ProductName or LegacyName;
}
