using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Settings;

// One of these tests puts a song database under the test run's Documents\Axicultus, the default working folder of every
// settings object: no other test may run meanwhile.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DefaultWorkingFolderCollection { public const string Name = "Default working folder"; }

/// <summary>
/// a120: Axicultus on a PC of its own, and beside Axicultuss. A temp folder stands for %APPDATA% (Roaming) and for the
/// drive (Drive\Axicultus, Drive\Axicultuss, Drive\EasiSlides); a "restart" is new objects on the same files. The registry
/// is never read.
/// </summary>
[Collection(DefaultWorkingFolderCollection.Name)]
public sealed class AxicultusAloneTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("Axicultus_Alone_").FullName;

    private string Roaming => Path.Combine(_root, "Roaming");
    private string Profile => Path.Combine(Roaming, "Axicultus");
    private string Drive => Path.Combine(_root, "Drive");
    private string Work => Path.Combine(Drive, "Axicultus");
    private SettingsServiceOptions Options => new(Path.Combine(Profile, "settings.json"), Path.Combine(Profile, "Backups"), ProductStorage.WorkingDirectory(Drive));

    // The start of the app (App.OnStartup) up to the settings.
    private async Task<SettingsService> StartAsync()
    {
        WpfProfileUpgrade.TryImport(Roaming, ex => throw ex).Should().BeTrue();
        var settings = new SettingsService(Options);
        await LegacySettingsBootstrap.ImportOnFirstRunAsync(settings, Options.SettingsFilePath,
            () => File.Exists(WinFormsSettings) ? LegacySettingsBootstrap.OpenDefaultSource(Roaming) : null, ex => throw ex);
        return settings;
    }

    private string WinFormsSettings => Path.Combine(Roaming, "Axicultuss", "settings.json");
    private WorshipListStore Lists(ISettingsService settings) => new(Path.Combine(Profile, "WorshipLists"), settings, Path.Combine(Profile, "SessionNotes"), () => null);
    private PraiseBookStore Books(ISettingsService settings) => new(Path.Combine(Profile, "PraiseBooks"), settings, () => null);
    private InfoScreenStore Screens(ISettingsService settings) => new(Path.Combine(Profile, "InfoScreens"), settings);

    private static string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private Dictionary<string, string> Files(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .ToDictionary(file => Path.GetRelativePath(folder, file), File.ReadAllText);

    [Theory]
    [InlineData(false)] // the Setup's base settings name the install folder
    [InlineData(true)] // no settings: the app finds its folder on the drive itself
    public async Task Alone_WhatIsSavedGoesToItsOwnFoldersAndIsThereAfterARestart(bool withoutSettings)
    {
        Directory.CreateDirectory(Work);
        if (!withoutSettings) Write(Options.SettingsFilePath, $$"""{"General":{"WorkingFolder":"{{Work.Replace(@"\", @"\\")}}" } }""");

        var first = await StartAsync();
        first.Set(AxicultusSettingKeys.CurrentWorshipListName, "성탄절 예배").Succeeded.Should().BeTrue();
        await Lists(first).SaveAsync("성탄절 예배", [new LiveQueueItem("song:7", "기도", LiveItemKinds.Song)]);
        await Books(first).SaveAsync("성탄", [new PraiseBookIndexEntry("고요한 밤", 1, 7)]);
        await Screens(first).SaveAsync("광고", new InfoScreenDto("성탄 축하"));

        var next = await StartAsync();
        next.Current.General.WorkingFolder.Should().Be(Work);
        next.Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("성탄절 예배");
        (await Lists(next).LoadAsync("성탄절 예배")).Should().ContainSingle().Which.Title.Should().Be("기도");
        (await Books(next).LoadAsync("성탄")).Should().ContainSingle().Which.Title.Should().Be("고요한 밤");
        (await Screens(next).LoadAsync("광고"))!.Text.Should().Be("성탄 축하");
        // Nothing is made at the place of another app.
        Directory.GetDirectories(Roaming).Select(Path.GetFileName).Should().Equal("Axicultus");
        Directory.GetDirectories(Drive).Select(Path.GetFileName).Should().Equal("Axicultus");
    }

    [Fact]
    public async Task BesideAxicultuss_EachAppKeepsItsOwnListsAndSettings()
    {
        string other = Path.Combine(Drive, "Axicultuss");
        Write(WinFormsSettings, $$"""{"config":{"root_directory":{"kind":"String","value":"{{other.Replace(@"\", @"\\")}}\\" } } }""");
        Write(Path.Combine(other, "Admin", "WorshipLists", "Json", "성탄절 예배.json"), """{"version":2,"items":[{"itemId":"D1","title":"다른 앱","folder":"","formatData":{}}]}""");
        Write(Path.Combine(other, "Admin", "Database", "AxicultusDb.db"), "songs");
        Directory.CreateDirectory(Work);
        Write(Options.SettingsFilePath, $$"""{"General":{"WorkingFolder":"{{Work.Replace(@"\", @"\\")}}" } }""");
        var before = Files(other);
        string otherSettings = File.ReadAllText(WinFormsSettings);

        var first = await StartAsync();
        var lists = Lists(first);
        lists.ListNames().Should().BeEmpty("the other app's lists are not this app's");
        await lists.SaveAsync("성탄절 예배", [new LiveQueueItem("song:7", "기도", LiveItemKinds.Song)]);

        (await Lists(await StartAsync()).LoadAsync("성탄절 예배")).Should().ContainSingle().Which.Title.Should().Be("기도");
        Files(other).Should().Equal(before);
        File.ReadAllText(WinFormsSettings).Should().Be(otherSettings);
    }

    [Fact]
    public async Task AxicultussInstalledLater_ItsSettingsAreNotImportedOverTheOnesSavedHere()
    {
        Directory.CreateDirectory(Work);
        (await StartAsync()).Set(AxicultusSettingKeys.JumpToA, 7).Succeeded.Should().BeTrue();

        string other = Directory.CreateDirectory(Path.Combine(Drive, "Axicultuss")).FullName;
        Write(WinFormsSettings, $$"""{"config":{"root_directory":{"kind":"String","value":"{{other.Replace(@"\", @"\\")}}" } },"options":{"JumpToA":{"kind":"DWord","value":3 } } }""");
        Write(Path.Combine(Roaming, "AxicultusNext", "settings.json"), """{"General":{"JumpToA":4}}""");

        var next = await StartAsync();
        next.Current.General.WorkingFolder.Should().Be(Work);
        next.Get(AxicultusSettingKeys.JumpToA).Should().Be(7);
    }

    // The default folder under Documents was the working folder (chosen in the settings, or no folder was on the drive);
    // then EasiSlides or a Setup puts a folder on the drive.
    [Fact]
    public async Task ASavedDefaultFolderWithItsOwnSongDatabaseIsNotLeftForAFolderOnTheDrive()
    {
        string documents = AxicultusSettingKeys.WorkingFolder.DefaultValue;
        documents.Should().StartWith(TestUserFolders.Root);
        try
        {
            Write(Path.Combine(documents, "Admin", "Database", "AxicultusDb.db"), "songs");
            var first = await StartAsync();
            first.Set(AxicultusSettingKeys.JumpToA, 7).Succeeded.Should().BeTrue();
            await Lists(first).SaveAsync("성탄절 예배", [new LiveQueueItem("song:7", "기도", LiveItemKinds.Song)]);

            Directory.CreateDirectory(Path.Combine(Drive, "EasiSlides"));

            var next = await StartAsync();
            next.Current.General.WorkingFolder.Should().Be(documents);
            Lists(next).ListNames().Should().Equal("성탄절 예배");
            Directory.GetFileSystemEntries(Path.Combine(Drive, "EasiSlides")).Should().BeEmpty();

            // Without settings of its own the folder on the drive (the one just installed) is taken, as before.
            File.Delete(Options.SettingsFilePath);
            (await StartAsync()).Current.General.WorkingFolder.Should().Be(Path.Combine(Drive, "EasiSlides"));
            // ... and so it is after a file that cannot be read.
            File.WriteAllText(Options.SettingsFilePath, "{ \"General\": ");
            (await StartAsync()).Current.General.WorkingFolder.Should().Be(Path.Combine(Drive, "EasiSlides"));
        }
        finally { Directory.Delete(documents, recursive: true); }
    }

    // --init-settings --profile-root must not look into the user's own profile (it read the language there first).
    [Fact]
    public void TheSetupsCallIsAnsweredBeforeTheUsersProfileIsRead()
    {
        string code = File.ReadAllText(Path.Combine(Accessibility.XamlAccessibilityScanner.FindRepoRoot(), "Axicultus", "App.xaml.cs"));
        code.IndexOf("FirstRunSettings.Requested(e.Args)", StringComparison.Ordinal).Should().BePositive()
            .And.BeLessThan(code.IndexOf("SettingsService.ReadLanguage(", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }
}
