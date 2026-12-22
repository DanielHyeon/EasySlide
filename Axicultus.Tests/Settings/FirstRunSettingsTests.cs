using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Axicultus.Wpf.Settings;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Settings;

// Every path is a temp folder and the registry is never read: the real profiles are not opened.
public sealed class FirstRunSettingsTests
{
    [Fact]
    public async Task TheWinFormsWorkingFolderIsTakenOverAsOnTheFirstStart()
    {
        using var temp = new TempFolder();
        string work = Directory.CreateDirectory(Path.Combine(temp.Root, "Worship")).FullName;
        temp.Write("Axicultuss/settings.json", $$"""{ "config": { "root_directory": { "kind": "String", "value": {{JsonValue.Create(work).ToJsonString()}} } } }""");

        (await FirstRunSettings.RunAsync([FirstRunSettings.Switch, "--profile-root", temp.Root, "--no-registry"], "unused")).Should().Be(0);

        WorkingFolder(temp).Should().Be(work);
    }

    [Fact]
    public async Task WithNothingEarlierTheDefaultsAreSavedSoTheAnswerStays()
    {
        using var temp = new TempFolder();

        (await FirstRunSettings.ImportAsync(temp.Root, registry: false)).Should().BeTrue();

        File.Exists(temp.Settings).Should().BeTrue();
        // A WinForms profile that comes later is not imported any more: the file is there.
        string before = File.ReadAllText(temp.Settings);
        temp.Write("Axicultuss/settings.json", """{ "config": { "root_directory": { "kind": "String", "value": "C:\\" } } }""");
        (await FirstRunSettings.ImportAsync(temp.Root, registry: false)).Should().BeTrue();
        File.ReadAllText(temp.Settings).Should().Be(before);
    }

    [Fact]
    public async Task AnEarlierWpfProfileIsCopiedBeforeTheWinFormsSettingsAreLookedAt()
    {
        using var temp = new TempFolder();
        string earlier = Directory.CreateDirectory(Path.Combine(temp.Root, "Earlier")).FullName, other = Directory.CreateDirectory(Path.Combine(temp.Root, "Other")).FullName;
        temp.Write("AxicultusNext/settings.json", $$"""{ "SchemaVersion": 1, "General": { "WorkingFolder": {{JsonValue.Create(earlier).ToJsonString()}} } }""");
        temp.Write("Axicultuss/settings.json", $$"""{ "config": { "root_directory": { "kind": "String", "value": {{JsonValue.Create(other).ToJsonString()}} } } }""");

        (await FirstRunSettings.ImportAsync(temp.Root, registry: false)).Should().BeTrue();

        WorkingFolder(temp).Should().Be(earlier);
    }

    [Fact]
    public async Task AWinFormsFileThatCannotBeReadSavesNothingSoTheNextStartTriesAgain()
    {
        using var temp = new TempFolder();
        temp.Write("Axicultuss/settings.json", "{ \"config\": ");

        (await FirstRunSettings.ImportAsync(temp.Root, registry: false)).Should().BeFalse();

        File.Exists(temp.Settings).Should().BeFalse();
    }

    [Fact]
    public async Task AWinFormsWorkingFolderThatIsNotThereNowSavesNothingSoTheFirstStartDecides()
    {
        using var temp = new TempFolder();
        string away = Path.Combine(temp.Root, "Drive not attached");
        temp.Write("Axicultuss/settings.json", $$"""{ "config": { "root_directory": { "kind": "String", "value": {{JsonValue.Create(away).ToJsonString()}} } } }""");

        (await FirstRunSettings.ImportAsync(temp.Root, registry: false)).Should().BeFalse();

        File.Exists(temp.Settings).Should().BeFalse();
        // With the folder there again, the same call takes it over.
        Directory.CreateDirectory(away);
        (await FirstRunSettings.ImportAsync(temp.Root, registry: false)).Should().BeTrue();
        WorkingFolder(temp).Should().Be(away);
    }

    [Fact]
    public async Task AnArgumentThatIsNotKnownIsRefusedAndNothingIsDone()
    {
        using var temp = new TempFolder();

        (await FirstRunSettings.RunAsync([FirstRunSettings.Switch, "--profile-root", temp.Root, "--no-registry", "--other"], "unused")).Should().Be(2);

        FirstRunSettings.Requested(["--demo"]).Should().BeFalse();
        File.Exists(temp.Settings).Should().BeFalse();
    }

    private static string? WorkingFolder(TempFolder temp) => JsonNode.Parse(File.ReadAllText(temp.Settings))!["General"]!["WorkingFolder"]!.GetValue<string>();

    private sealed class TempFolder : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("Axicultus_FirstRun_").FullName;

        public string Settings => Path.Combine(Root, "Axicultus", "settings.json");

        public string Write(string relativePath, string content)
        {
            var path = Path.Combine(Root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose()
        {
            try { Directory.Delete(Root, recursive: true); }
            catch (IOException) { }
        }
    }
}
