using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Controls;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Settings;

/// <summary>
/// a120: whatever the operator sets is on the disk and there for the next start. Every setting is changed, saved and read
/// by a NEW service from the file; a save that fails is told and never ends the app; a file that cannot be read is kept.
/// </summary>
public sealed class SettingsKeepTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"Axicultus_Keep_{Guid.NewGuid():N}");
    private string File_ => Path.Combine(_folder, "settings.json");

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private SettingsService Open() => new(new SettingsServiceOptions(File_, Path.Combine(_folder, "Backups")));

    private static readonly MethodInfo SetMethod = typeof(SettingsService).GetMethod(nameof(SettingsService.Set))!;
    private static readonly MethodInfo GetMethod = typeof(SettingsService).GetMethod(nameof(SettingsService.Get))!;
    private static string Id(object key) => (string)key.GetType().GetProperty("Id")!.GetValue(key)!;
    private static Type ValueType(object key) => key.GetType().GetGenericArguments()[0];
    private static object Get(SettingsService settings, object key) => GetMethod.MakeGenericMethod(ValueType(key)).Invoke(settings, [key])!;
    private static bool Set(SettingsService settings, object key, object value)
        => ((SettingsResult)SetMethod.MakeGenericMethod(ValueType(key)).Invoke(settings, [key, value, SettingsChangeSource.User])!).Succeeded;

    // Values to try, the first the setting accepts is used.
    private static IEnumerable<object> Candidates(object key)
    {
        object standard = key.GetType().GetProperty("DefaultValue")!.GetValue(key)!;
        IEnumerable<object> values = standard switch
        {
            bool on => [!on],
            int number => [number + 1, number - 1, 1, 10, 50, 1000],
            double number => [number + .125, number - .125],
            string => ["#123456", @"C:\Kept folder", "ko-KR", "Kept words", "Arial"],
            Enum => Enum.GetValues(standard.GetType()).Cast<object>(),
            _ => throw new InvalidOperationException(Id(key)),
        };
        return values.Where(value => !value.Equals(standard));
    }

    // Sets every key; the values set, by key.
    private static Dictionary<object, object> SetAll(SettingsService settings)
    {
        var set = new Dictionary<object, object>();
        foreach (var key in AxicultusSettingKeys.All)
            set[key] = Candidates(key).FirstOrDefault(value => Set(settings, key, value)) ?? throw new Xunit.Sdk.XunitException($"no value for {Id(key)}");
        // (a setting can change another: what the operator sees when all are set is what is to be kept)
        return AxicultusSettingKeys.All.ToDictionary(key => key, key => Get(settings, key));
    }

    [Fact]
    public void EverySetting_IsThereForANewServiceFromTheFile()
    {
        var lost = new List<string>();
        foreach (var key in AxicultusSettingKeys.All)
        {
            if (File.Exists(File_)) File.Delete(File_);
            var first = Open();
            object value = Candidates(key).First(candidate => Set(first, key, candidate));
            if (!Get(first, key).Equals(value) || !Get(Open(), key).Equals(value)) lost.Add(Id(key));
        }
        lost.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // the options window: a draft, kept by OK
    public void AllSettingsTogether_AreThereForANewService_AndNoFieldOfTheFileIsWithoutASetting(bool options)
    {
        var first = Open();
        var editor = options ? first.BeginEdit() : first;
        var set = SetAll(editor);
        editor.SetShortcutOverride("live.next", "Ctrl+Alt+K").Succeeded.Should().BeTrue();
        if (options)
        {
            File.Exists(File_).Should().BeFalse("a draft that is not confirmed writes nothing");
            editor.CommitEdit().Succeeded.Should().BeTrue();
        }

        var again = Open();
        AxicultusSettingKeys.All.Where(key => !Get(again, key).Equals(set[key])).Select(Id).Should().BeEmpty();
        again.Current.Shortcuts["live.next"].Should().Be("Ctrl+Alt+K");

        // The other way round: a field of the file no setting reaches would be one nobody can keep.
        string untouched = Path.Combine(_folder, "untouched.json");
        File.WriteAllText(untouched, System.Text.Json.JsonSerializer.Serialize(AxicultusSettingsSnapshot.CreateDefault(), SettingsService.JsonOptions));
        var before = Fields(JsonNode.Parse(File.ReadAllText(untouched))!);
        var after = Fields(JsonNode.Parse(File.ReadAllText(File_))!);
        before.Where(field => after[field.Key] == field.Value).Select(field => field.Key).Should().Equal(OnlySchema(before));
    }

    private static IEnumerable<string> OnlySchema(Dictionary<string, string> fields) => fields.Keys.Where(name => name.EndsWith("schemaVersion", StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, string> Fields(JsonNode node)
    {
        var fields = new Dictionary<string, string>();
        void Walk(JsonNode? at) { if (at is JsonObject owner) foreach (var pair in owner) Walk(pair.Value); else if (at != null) fields[at.GetPath()] = at.ToJsonString(); }
        Walk(node);
        return fields;
    }

    // A file another program holds, a full disk, no rights: told, and the app goes on (the error escaped from every toggle).
    [Fact]
    public void ASaveThatFails_IsAnAnswerAndNotAnError_AndTheNextSaveKeepsBoth()
    {
        var settings = Open();
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        string? told = null;
        settings.SaveFailed += message => told = message;
        string before = File.ReadAllText(File_);
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var result = settings.Set(AxicultusSettingKeys.UseSongNumbering, !AxicultusSettingKeys.UseSongNumbering.DefaultValue);
            result.Succeeded.Should().BeFalse();
            result.Issues.Should().NotBeEmpty();
            settings.SetValues(new Dictionary<string, object> { [AxicultusSettingKeys.MediaMuted.Id] = false }).Succeeded.Should().BeFalse();
            settings.SetShortcutOverride("live.next", "Ctrl+K").Succeeded.Should().BeFalse();
            settings.RestoreDefaults().Succeeded.Should().BeFalse();
        }
        told.Should().NotBeNullOrEmpty();
        File.ReadAllText(File_).Should().Be(before);
        Directory.GetFiles(_folder).Should().Equal(File_); // (no temporary file is left)
        settings.Set(AxicultusSettingKeys.UseSongNumbering, !AxicultusSettingKeys.UseSongNumbering.DefaultValue).Succeeded.Should().BeTrue();
        Open().Get(AxicultusSettingKeys.MediaMuted).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"general\": { \"language\": \"ko")] // cut in the middle
    [InlineData("\0\0\0\0")]
    public void AFileThatIsNotSettings_IsKeptBesideAndTold(string broken)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, broken);
        var settings = Open();
        string kept = Directory.GetFiles(_folder, "settings.invalid-*.json").Should().ContainSingle().Subject;
        File.ReadAllText(kept).Should().Be(broken);
        settings.LoadProblem.Should().Contain(kept);
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        Open().LoadProblem.Should().BeNull("the file written since is whole");
    }

    [Fact]
    public void NoFileAtAll_IsNoProblem() => Open().LoadProblem.Should().BeNull();

    // A backup or a virus scanner holds the file at the start: the settings in it were replaced by the defaults at the first change.
    [Fact]
    public void AFileHeldAtTheStart_IsNotLostToTheDefaults()
    {
        Open().Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        string mine = File.ReadAllText(File_);
        SettingsService settings;
        using (new FileStream(File_, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            settings = Open();
            settings.LoadProblem.Should().NotBeNullOrEmpty();
            Directory.GetFiles(_folder, "settings.invalid-*.json").Should().BeEmpty();
        }
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeFalse("the defaults must not go over the operator's file");
        File.ReadAllText(File_).Should().Be(mine);
        Open().Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
    }

    // The church's PC before anything was ever saved: the profile folder does not exist yet.
    [Fact]
    public void TheCaptionLook_IsKeptOnAPcWithoutAProfileFolder()
    {
        string path = Path.Combine(_folder, "Axicultus", "caption-style.json");
        using (var session = new CaptionSession(new LiveSessionService().ForCaptions(), null, path))
            session.SetStyle(session.Style with { Lines = 2 });
        using var again = new CaptionSession(new LiveSessionService().ForCaptions(), null, path);
        again.Style.Lines.Should().Be(2);
    }

    [Fact]
    public void ACaptionLookThatCannotBeSaved_IsTold_AndTheFileStaysWhole()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "caption-style.json");
        using var session = new CaptionSession(new LiveSessionService().ForCaptions(), null, path);
        session.SetStyle(session.Style with { Lines = 2 });
        string before = File.ReadAllText(path);
        Exception? told = null;
        session.StyleSaveFailed += error => told = error;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) session.SetStyle(session.Style with { Lines = 1 });
        told.Should().NotBeNull();
        File.ReadAllText(path).Should().Be(before);
        Directory.GetFiles(_folder).Should().Equal(path);
        session.Style.Lines.Should().Be(1, "the look on the screen is the chosen one");
    }

    // OK by Enter while a name is typed: the font boxes are lists one can type in, and the field with the keyboard is inside them.
    [Fact]
    public Task ANameTypedInAList_IsTakenByEnter() => StaHelper.RunOnStaAsync(() =>
    {
        var typed = new Typed();
        var combo = new ComboBox { IsEditable = true, DataContext = typed };
        combo.SetBinding(ComboBox.TextProperty, new System.Windows.Data.Binding(nameof(Typed.Name)) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.LostFocus });
        combo.Template = new ControlTemplate(typeof(ComboBox)) { VisualTree = new System.Windows.FrameworkElementFactory(typeof(TextBox), "PART_EditableTextBox") };
        combo.ApplyTemplate();
        var field = (TextBox)combo.Template.FindName("PART_EditableTextBox", combo);
        field.Text = "Malgun Gothic";
        typed.Name.Should().BeEmpty();
        SettingsWindow.TakeTypedText(field);
        typed.Name.Should().Be("Malgun Gothic");
        return Task.CompletedTask;
    });

    // FrmMain keeps its three splitters; here the source column's width and the live list's height were the starts' own each time.
    [Fact]
    public Task TheTwoOtherSplitters_AreAsLeftAtTheNextStart() => StaHelper.RunOnStaAsync(() =>
    {
        var settings = Open();
        MainWindow.SourceShare(settings).Should().Be(.25);
        MainWindow.LiveListRows(settings).Should().BeNull();

        // 1200 wide with a 4 splitter, a panel of 344 open: the operator dragged the source column to 426, the live list to 70 %.
        MainWindow.SaveSplits(settings, source: 426, both: 1196, panel: 344, (new(420, System.Windows.GridUnitType.Star), new(180, System.Windows.GridUnitType.Star)));

        var again = Open();
        MainWindow.SourceShare(again).Should().Be(.5);
        (MainWindow.SourceShare(again) * (1196 - 344)).Should().Be(426);
        MainWindow.LiveListRows(again).Should().Be((new System.Windows.GridLength(70, System.Windows.GridUnitType.Star), new System.Windows.GridLength(30, System.Windows.GridUnitType.Star)));

        // Before a layout there is nothing to keep.
        MainWindow.SaveSplits(again, source: 0, both: 0, panel: 344, (new(1, System.Windows.GridUnitType.Star), System.Windows.GridLength.Auto));
        MainWindow.SourceShare(Open()).Should().Be(.5);
        MainWindow.LiveListRows(Open()).Should().NotBeNull();
        return Task.CompletedTask;
    });

    private sealed class Typed { public string Name { get; set; } = ""; }
}
