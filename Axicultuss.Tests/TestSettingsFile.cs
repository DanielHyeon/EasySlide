using System;
using System.IO;
using System.Runtime.CompilerServices;
using Axicultus.Util;

namespace Axicultus.Tests;

// The app's code under test reads and saves its settings in an empty file of this test run, never in the real profile: a test
// of the live camera once saved another camera as the operator's choice (a140). No test runs when the store has another file.
internal static class TestSettingsFile
{
    internal static readonly string Folder = Path.Combine(Path.GetTempPath(), $"axicultuss-test-profile-{Environment.ProcessId}");

    [ModuleInitializer]
    internal static void Own()
    {
        string file = Path.Combine(Folder, "settings.json");
        Directory.CreateDirectory(Folder);
        File.WriteAllText(file, "{}"); // (there already: a missing one is filled from the registry's old settings)
        Environment.SetEnvironmentVariable("AXICULTUSS_SETTINGS_FILE", file);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(Folder, recursive: true); } catch (IOException) { } };
        Check(RegUtil.Profile.FilePath);
    }

    internal static void Check(string file)
    {
        if (!file.StartsWith(Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The tests would save settings in {file}.");
    }
}
