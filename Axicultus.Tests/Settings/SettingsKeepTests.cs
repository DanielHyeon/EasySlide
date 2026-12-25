using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Controls;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Tests.Accessibility;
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
        var told = new List<string>();
        int changed = 0;
        settings.SaveFailed += told.Add;
        settings.SettingsChanged += (_, _) => changed++;
        string before = File.ReadAllText(File_);
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var reset = settings.RestoreDefaults();
            (reset.Succeeded, reset.HoldsForThisRun).Should().Be((false, false), "a reset of all settings that failed is not made");
            settings.Get(AxicultusSettingKeys.MediaMuted).Should().BeTrue();
            var result = settings.Set(AxicultusSettingKeys.UseSongNumbering, !AxicultusSettingKeys.UseSongNumbering.DefaultValue);
            result.Succeeded.Should().BeFalse();
            result.Issues.Should().NotBeEmpty();
            result.HoldsForThisRun.Should().BeTrue();
            settings.SetValues(new Dictionary<string, object> { [AxicultusSettingKeys.JumpToA.Id] = 7 }).Succeeded.Should().BeFalse();
            settings.SetShortcutOverride("live.next", "Ctrl+K").Succeeded.Should().BeFalse();
        }
        told.Should().ContainSingle("once, not at every key typed").Which.Should().NotBeEmpty();
        changed.Should().Be(3, "each change of the operator holds for this run");
        settings.Get(AxicultusSettingKeys.JumpToA).Should().Be(7);
        File.ReadAllText(File_).Should().Be(before);
        Directory.GetFiles(_folder).Should().Equal(File_); // (no temporary file is left)

        settings.Set(AxicultusSettingKeys.JumpToB, 8).Succeeded.Should().BeTrue();
        var again = Open();
        again.Get(AxicultusSettingKeys.MediaMuted).Should().BeTrue("and is not made later");
        again.Get(AxicultusSettingKeys.UseSongNumbering).Should().Be(!AxicultusSettingKeys.UseSongNumbering.DefaultValue);
        (again.Get(AxicultusSettingKeys.JumpToA), again.Get(AxicultusSettingKeys.JumpToB)).Should().Be((7, 8));
        again.Current.Shortcuts["live.next"].Should().Be("Ctrl+K");
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.Read)) settings.Set(AxicultusSettingKeys.JumpToA, 5);
        told.Should().HaveCount(2, "a failure after a save that worked is a new one");
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"general\": { \"language\": \"ko")] // cut in the middle
    [InlineData("\0\0\0\0")]
    [InlineData("null")]
    [InlineData("[]")]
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
        var (settings, told) = StartWithAHeldFile();
        SettingsChangedEventArgs? change = null;
        settings.SettingsChanged += (_, args) => change = args;

        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue("the file can be read now");

        told.Should().ContainSingle();
        change!.ChangedKeys.Should().Contain([AxicultusSettingKeys.MediaMuted.Id, AxicultusSettingKeys.CurrentWorshipListName.Id, "shortcuts"], "the app shows what the file has");
        foreach (var service in new[] { settings, Open() })
        {
            service.Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas", "nothing in the file gives way to a default");
            service.Get(AxicultusSettingKeys.JumpToA).Should().Be(7, "what the operator changed in this run wins");
            service.Get(AxicultusSettingKeys.JumpToB).Should().Be(4);
            service.Get(AxicultusSettingKeys.MediaMuted).Should().BeTrue();
            service.Current.Shortcuts["live.next"].Should().Be("Ctrl+K");
            service.Current.Shortcuts["live.previous"].Should().Be("Ctrl+J");
        }
        Directory.GetFiles(_folder, "settings.invalid-*.json").Should().BeEmpty();
    }

    [Fact]
    public void AFileHeldAtTheStart_ThenAResetOfAllSettings_KeepsWhatAResetKeeps()
    {
        var (settings, _) = StartWithAHeldFile();
        settings.RestoreDefaults().Succeeded.Should().BeTrue();
        var again = Open();
        again.Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas", "a reset leaves it, so the file's stays");
        again.Get(AxicultusSettingKeys.JumpToB).Should().Be(AxicultusSettingKeys.JumpToB.DefaultValue);
        again.Current.Shortcuts.Should().NotContainKey("live.previous");
    }

    // The file has a list name, two folders and a shortcut; it is held at the start and while two settings are changed.
    private (SettingsService Settings, List<string> Told) StartWithAHeldFile()
    {
        var before = Open();
        before.Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        before.Set(AxicultusSettingKeys.JumpToA, 3).Succeeded.Should().BeTrue();
        before.Set(AxicultusSettingKeys.JumpToB, 4).Succeeded.Should().BeTrue();
        before.SetShortcutOverride("live.previous", "Ctrl+J").Succeeded.Should().BeTrue();
        string mine = File.ReadAllText(File_);
        var told = new List<string>();
        SettingsService settings;
        using (new FileStream(File_, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            settings = Open();
            settings.LoadProblem.Should().NotBeNullOrEmpty();
            settings.SaveFailed += told.Add;
            settings.Set(AxicultusSettingKeys.JumpToA, 7).Succeeded.Should().BeFalse();
            settings.SetShortcutOverride("live.next", "Ctrl+K").Succeeded.Should().BeFalse();
            settings.Get(AxicultusSettingKeys.JumpToA).Should().Be(7, "the change holds for this run");
        }
        File.ReadAllText(File_).Should().Be(mine);
        return (settings, told);
    }

    // A file that may be replaced but not read (its rights): only the program itself keeps the defaults off it.
    [Fact]
    public void AFileWithoutTheRightToReadIt_IsNotReplaced()
    {
        Open().Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        string look = Path.Combine(_folder, "caption-style.json");
        using (var before = new CaptionSession(new LiveSessionService().ForCaptions(), null, look)) before.SetStyle(before.Style with { Lines = 1 });
        string mine = File.ReadAllText(File_), myLook = File.ReadAllText(look);
        var denied = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ReadData, AccessControlType.Deny);
        void Rights(Action<FileSecurity> change)
        {
            foreach (var file in new[] { new FileInfo(File_), new FileInfo(look) })
            {
                var rights = file.GetAccessControl();
                change(rights);
                file.SetAccessControl(rights);
            }
        }

        Rights(rights => rights.AddAccessRule(denied));
        try
        {
            Open().Set(AxicultusSettingKeys.MediaMuted, true).HoldsForThisRun.Should().BeTrue();
            using var session = new CaptionSession(new LiveSessionService().ForCaptions(), null, look);
            session.SetStyle(session.Style with { Size = 140 });
        }
        finally { Rights(rights => rights.RemoveAccessRule(denied)); }
        File.ReadAllText(File_).Should().Be(mine);
        File.ReadAllText(look).Should().Be(myLook);
    }

    // A synchronizer has the file open for writing and shares it: the text is there to be read.
    [Fact]
    public void AFileOpenForWritingElsewhere_IsReadAsItIs()
    {
        Open().Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        using (new FileStream(File_, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            var settings = Open();
            settings.LoadProblem.Should().BeNull();
            settings.Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be("Christmas");
        }
        Directory.GetFiles(_folder).Should().Equal(File_);
    }

    // Held for a moment only: the start waits for it.
    [Fact]
    public void AFileHeldForAMomentAtTheStart_IsRead()
    {
        Open().Set(AxicultusSettingKeys.CurrentWorshipListName, "Christmas").Succeeded.Should().BeTrue();
        var held = new FileStream(File_, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var later = new System.Threading.Timer(_ => held.Dispose(), null, 60, System.Threading.Timeout.Infinite);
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
        var told = new List<Exception>();
        session.StyleSaveFailed += told.Add;
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            session.SetStyle(session.Style with { Lines = 1 });
            session.SetStyle(session.Style with { Size = 120 });
        }
        told.Should().ContainSingle("once, not at every step of a handle");
        File.ReadAllText(path).Should().Be(before);
        Directory.GetFiles(_folder).Should().Equal(path);
        session.Style.Lines.Should().Be(1, "the look on the screen is the chosen one");

        session.SetStyle(session.Style with { Clear = 50 });
        using var again = new CaptionSession(new LiveSessionService().ForCaptions(), null, path);
        (again.Style.Lines, again.Style.Size, again.Style.Clear).Should().Be((1, 120, 50), "the next save writes them all");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) session.SetStyle(session.Style with { Lines = 3 });
        told.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // the file is let go only after the first change of the look
    public void ACaptionLookHeldAtTheStart_IsNotLostToTheDefault(bool heldLonger)
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "caption-style.json");
        using (var before = new CaptionSession(new LiveSessionService().ForCaptions(), null, path))
            before.SetStyle(before.Style with { Lines = 1, Size = 140, Color = "#FFFF00", Obs = false });
        string mine = File.ReadAllText(path);
        CaptionSession session;
        int told = 0;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            session = new(new LiveSessionService().ForCaptions(), null, path);
            session.StyleNotRead.Should().NotBeNull("the console tells it");
            session.StyleSaveFailed += _ => told++;
            if (heldLonger) session.SetStyle(session.Style with { Lines = 2 });
        }
        File.ReadAllText(path).Should().Be(mine);
        told.Should().Be(heldLonger ? 1 : 0);

        session.SetStyle(session.Style with { LookOpen = true });

        session.StyleNotRead.Should().BeNull();
        using var again = new CaptionSession(new LiveSessionService().ForCaptions(), null, path);
        foreach (var style in new[] { session.Style, again.Style })
            (style.Lines, style.Size, style.Color, style.Obs, style.LookOpen).Should().Be((heldLonger ? 2 : 1, 140, "#FFFF00", false, true));
        session.Dispose();
    }

    [Fact]
    public void ACaptionLookOpenForWritingElsewhere_IsReadAsItIs()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "caption-style.json");
        using (var before = new CaptionSession(new LiveSessionService().ForCaptions(), null, path)) before.SetStyle(before.Style with { Lines = 1 });
        using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        using var session = new CaptionSession(new LiveSessionService().ForCaptions(), null, path);
        session.Style.Lines.Should().Be(1);
        session.StyleNotRead.Should().BeNull();
    }

    // What only the windows' own code shows (the main window is not made here): the two splitters are put back and saved, the
    // split is the one kept while the picture is hidden, what could not be read or saved is told, the library's media dialog names
    // the screen it opened, and the editors ask and open through the methods the tests run.
    [Theory]
    [InlineData("Axicultus/MainWindow.LiveView.cs", "SetSourceColumnWidth(SourceShare(_settings) *")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "SaveSplits(_settings, ClassicSourceColumn.ActualWidth, ClassicFrmMainConsole.ActualWidth - ConsoleSplitterWidth,")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "_livePictureRows ?? (OutputTopControlRow.Height, OutputBottomScreenRow.Height), place);")]
    [InlineData("Axicultus/Shell/ManageWorshipListsWindow.xaml.cs", "await _viewModel.SaveWorshipListAsync(NameBox.Text, name => Replace(\"ListExists\", name));")]
    [InlineData("Axicultus/Localization/Text/ManageWorshipListsWindow.ko.resx", "덮어쓰면 그 예배 순서의 지금 내용은 사라집니다.</value>")]
    [InlineData("Axicultus/Localization/Text/MainViewModel.ko.resx", "묻는 동안 다른 곳에서 바뀌었거나 읽을 수 없어 덮어쓰지 않았습니다.")]
    [InlineData("Axicultus/Shell/ManageWorshipListsWindow.xaml.cs", "MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "var place = PlaceOf(this, BrowserRow.ActualHeight, WorshipQueueRow.ActualHeight);")]
    [InlineData("Axicultus/App.xaml.cs", "GetRequiredService<ISettingsService>().LoadProblem is { } problem)")]
    [InlineData("Axicultus.Captions/CaptionConsole.xaml.cs", "_captions.StyleSaveFailed += TellStyleNotSaved;")]
    [InlineData("Axicultus.Captions/CaptionConsole.xaml.cs", "if (_captions.StyleNotRead is { } unread)")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "var editor = PassageEditorOf(viewModel, passage);")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "if (!MayEditText(_services.GetRequiredService<IInfoScreenStore>(), item, (question, otherwise) =>")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "MessageBoxImage.Warning, otherwise))) return;")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "var editor = TextEditorOf(viewModel, item);")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "UpdateSelectedTextQueueItem(title, text, openedText, item)")] // (a refusal is a message box)
    [InlineData("Axicultus/MainWindow.OperatorMenus.cs", "var (look, notations) = _viewModel.ItemLookDefaults();")]
    [InlineData("Axicultus/MainWindow.xaml.cs", "LegacyFormatData = savedOptions.ApplyTo(screen.LegacyFormatData) }, opened: screen);")]
    public void TheWindowsKeepAndTell(string file, string code)
        => File.ReadAllText(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), file)).Should().Contain(code);

    // The song editor's row: taken before the first wait, in which the rotation can select another one.
    [Fact]
    public void TheSongEditor_TakesItsRowBeforeItWaits()
    {
        string code = File.ReadAllText(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus/MainWindow.xaml.cs"));
        code = code[code.IndexOf("private async Task OpenSelectedWorshipSongEditorAsync", StringComparison.Ordinal)..];
        code.IndexOf("var row = viewModel.SelectedItem;", StringComparison.Ordinal).Should().BeInRange(0, code.IndexOf("await ", StringComparison.Ordinal));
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

    // The close of an ordinary run: the window's place, the browser's share and the two other splitters, each a value of its own.
    // A maximized window keeps the size it goes back to, not the screen's.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TheWindowsPlaceAndEverySplitter_AreAsLeftAtTheNextStart(bool maximized) => StaHelper.RunOnStaAsync(() =>
    {
        var settings = Open();
        var window = new System.Windows.Window
        {
            WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false, Opacity = 0,
            Left = 60, Top = 25, Width = 700, Height = 410,
        };
        try
        {
            window.Show();
            if (maximized) window.WindowState = System.Windows.WindowState.Maximized;
            MainWindow.SaveSplits(settings, source: 426, both: 1196, panel: 344, (new(70, System.Windows.GridUnitType.Star), new(30, System.Windows.GridUnitType.Star)),
                MainWindow.PlaceOf(window, browserHeight: 340, queueHeight: 660));
        }
        finally { window.Close(); }

        var again = Open();
        (again.Get(AxicultusSettingKeys.MainWindowLeft), again.Get(AxicultusSettingKeys.MainWindowTop), again.Get(AxicultusSettingKeys.MainWindowWidth),
            again.Get(AxicultusSettingKeys.MainWindowHeight), again.Get(AxicultusSettingKeys.MainWindowMaximized)).Should().Be((60, 25, 700, 410, maximized));
        (again.Get(AxicultusSettingKeys.MainBrowserSplitPercent), again.Get(AxicultusSettingKeys.MainSourceColumnPercent), again.Get(AxicultusSettingKeys.MainLiveListPercent))
            .Should().Be((34, 50, 70));
        return Task.CompletedTask;
    });

    private sealed class Typed { public string Name { get; set; } = ""; }
}
