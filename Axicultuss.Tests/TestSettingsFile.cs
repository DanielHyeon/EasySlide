using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Axicultus.Util;
using Xunit;

namespace Axicultus.Tests;

// The app's code under test reads and saves its settings in an empty file of this test run, never in the real profile: a test
// of the live camera once saved another camera as the operator's choice (a140). No test runs when the store has another file.
// The assembly's only module initializer: the order of several is the compiler's, and the others use app classes, whose static
// fields could open the store first. They are called from here, after the check.
internal static class TestSettingsFile
{
    // (a folder no earlier run can have left behind, with the settings of its tests)
    internal static readonly string Folder = Path.Combine(Path.GetTempPath(), $"axicultuss-test-profile-{Environment.ProcessId}-{Guid.NewGuid():N}");

    [ModuleInitializer]
    internal static void Own()
    {
        string file = Path.Combine(Folder, "settings.json");
        Directory.CreateDirectory(Folder);
        File.WriteAllText(file, "{}"); // (there already: a missing one is filled from the registry's old settings)
        Environment.SetEnvironmentVariable("AXICULTUSS_SETTINGS_FILE", file);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(Folder, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } };
        Check(RegUtil.Profile.FilePath);
        TestOnAirMark.Own();
        TestUiLanguage.Korean();
        MediaPageRulesTests.WithoutVlc();
    }

    internal static void Check(string file)
    {
        if (!file.StartsWith(Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"The tests would save settings in {file}.");
    }
}

public sealed class TestSettingsFileTests
{
    [Fact]
    public void TheTestsHaveTheirOwnSettingsFile()
    {
        TestSettingsFile.Check(RegUtil.Profile.FilePath);
        Assert.Throws<InvalidOperationException>(() => TestSettingsFile.Check(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Axicultuss", "settings.json")));
    }

    // A second module initializer could run before the guard and open the real store.
    [Fact]
    public void TheGuardIsTheOnlyModuleInitializer()
    {
        var found = typeof(TestSettingsFile).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(method => method.IsDefined(typeof(ModuleInitializerAttribute), false)).Select(method => $"{method.DeclaringType!.Name}.{method.Name}");
        Assert.Equal(["TestSettingsFile.Own"], found);
    }
}
