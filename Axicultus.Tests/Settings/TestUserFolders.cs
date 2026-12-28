using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Tests.Accessibility;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Settings;

// Whatever asks UserFolders for the user's Documents, %APPDATA% or %LOCALAPPDATA% gets a folder of this test run, in every
// test: the app reads its profile and its lists there, makes folders and imports the old lists it finds.
// Not so in Axicultus.Captions: KiwiModel and SingingModels ask Windows for %LOCALAPPDATA% themselves.
internal static class TestUserFolders
{
    internal static readonly string Root = Path.Combine(Path.GetTempPath(), $"AxicultusTestUser-{Environment.ProcessId}");

    [ModuleInitializer]
    internal static void Own()
    {
        UserFolders.Get = folder => Path.Combine(Root, folder.ToString());
        Axicultus.Wpf.Shell.WorshipListStore.AxicultussSystemId = () => null;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Root, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // (none was made, or a file is still open)
        };
    }
}

public sealed class TestUserFoldersTests
{
    [Fact]
    public void SettingsWithoutAWorkingFolder_StayOutOfTheUsersDocuments()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            // As the tests that build the whole app make them: no third value.
            var settings = new SettingsService(new SettingsServiceOptions(Path.Combine(folder.FullName, "settings.json"), Path.Combine(folder.FullName, "Backups")));

            settings.Current.General.WorkingFolder.Should().StartWith(TestUserFolders.Root);
            settings.Get(AxicultusSettingKeys.WorkingFolder).Should().StartWith(TestUserFolders.Root);
            SettingsServiceOptions.CreateDefault().SettingsFilePath.Should().StartWith(TestUserFolders.Root);
        }
        finally { folder.Delete(recursive: true); }
    }

    // A second place that asks Windows would get the user's real folder, also in a test.
    [Fact]
    public void OnlyOnePlaceOfTheAppAsksWindowsForTheUsersFolders()
        => Directory.EnumerateFiles(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains(@"\obj\") && !file.Contains(@"\bin\"))
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"\bGetFolderPath\b").Select(_ => Path.GetFileName(file)))
            .Should().Equal("SettingsService.cs");
}
