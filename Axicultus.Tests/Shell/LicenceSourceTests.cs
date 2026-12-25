using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Axicultus.Wpf.Tests.Accessibility;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a114, read from the source: every place that sends, or changes the service order or a list file, asks the licence. A
/// place that is added later fails here until it asks, or is put on a list below with its reason.
/// </summary>
public sealed class LicenceSourceTests
{
    private static string Read(string path) => File.ReadAllText(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus", path));

    // The methods of the file by name (a member of a type in the file: 4 blanks deeper), each with its whole text.
    private static IEnumerable<(string Name, string Text)> Methods(string code)
    {
        string[] lines = code.ReplaceLineEndings("\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var head = Regex.Match(lines[i], @"^(?<indent>    |        )(?:(?:public|private|internal|protected|static|async|override|sealed|partial) )+[^=;(]*?\b(?<name>\w+)(?:<\w+>)?\(");
            if (!head.Success) continue;
            int end = i;
            // (a body ends with the brace under the head, an expression with its semicolon)
            while (lines[end] != head.Groups["indent"].Value + "}" && !(lines[end].TrimEnd().EndsWith(';') && !lines[(i + 1)..(end + 1)].Contains(head.Groups["indent"].Value + "{"))) end++;
            yield return (head.Groups["name"].Value, string.Join('\n', lines[i..(end + 1)]));
        }
    }

    private static List<(string Name, string Text)> MainViewModel() =>
        [.. Directory.GetFiles(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus", "Shell"), "MainViewModel*.cs")
            .SelectMany(file => Methods(File.ReadAllText(file)))];

    private static string Method(string file, string name) => Methods(Read(file)).Single(method => method.Name == name).Text;

    private static readonly Regex ChangesAList = new(
        @"\bQueue\.(Add|Insert|Remove|RemoveAt|Move|Clear)\(|\bQueue\[[^\]]+\] = |_worshipLists\.(Save\w*|Delete\w*|MoveToTrash|RestoreFromTrash|Rename)\(|_listNotes = |SessionNotes\.SetNotes\(|LoadQueue\(|ApplySessionFormat\(|SaveWorshipListCoreAsync\(|SaveFormatData\(");

    // What the program does by itself, or what is no edit.
    private static readonly Dictionary<string, string> NotEdits = new()
    {
        ["LoadQueue"] = "opens a list; an edit that uses it asks first",
        ["LoadWordTextAsync"] = "reads the text of a row's Word document while the row is sent",
        ["RereadInfoScreenRows"] = "reads the text of a row's .esi file that the library saved; the list keeps only its path",
        ["SavePendingWorshipListChangesAsync"] = "the program's own save of an edit that was allowed",
        ["SaveWorshipListCoreAsync"] = "the same; the operator's save asks in SaveWorshipListAsync",
        ["WriteWorshipListAsync"] = "the same",
        ["LoadWorshipListAsync"] = "opens a list",
        ["SetCurrentWorshipList"] = "the notes of a list that was opened or saved",
        ["ApplySessionFormat"] = "the look of a list that was opened; ApplySessionTemplateAsync asks",
        ["LeaveListOfFormerFolder"] = "takes the name off a list of another working folder, so that no list is written",
        ["SaveWorshipListAsTemplateAsync"] = "writes a new template file and changes no list; ApplySessionTemplateAsync asks",
    };

    [Fact]
    public void EveryChangeOfTheOrderOrAListFileAsksTheLicence()
    {
        var changing = MainViewModel().Where(method => ChangesAList.IsMatch(method.Text)).ToList();
        changing.Count.Should().BeGreaterThan(35, "the reader of this test finds the methods");
        changing.Where(method => !method.Text.Contains("RefuseListEdit()") && !NotEdits.ContainsKey(method.Name)).Select(method => method.Name)
            .Should().BeEmpty();
        // The question comes before the change.
        foreach (var (name, text) in changing.Where(method => !NotEdits.ContainsKey(method.Name)))
            text.IndexOf("RefuseListEdit()", StringComparison.Ordinal).Should().BeLessThan(ChangesAList.Match(text).Index, name);
        NotEdits.Keys.Except(changing.Select(method => method.Name)).Should().BeEmpty("a reason without a method is old");
    }

    // The session and the audience window are reached from these methods only. "asks": RefuseSend or RefuseOutsideSend is in it.
    private static readonly Dictionary<string, string> Senders = new()
    {
        ["PublishNotice"] = "asks", ["OpenOutput"] = "asks", ["SendLiveMessage"] = "asks", ["RefreshHiddenOutputPayload"] = "asks",
        ["RefreshPreparedTextOutput"] = "its own rule (the item on air, from the order)",
        ["PublishLiveProjectionAsync"] = "PublishOutputItemAsync and PublishSelectedItemAsync ask; the gap screen is part of a show",
        ["ShowGapItemAsync"] = "part of a show that runs",
        ["RefreshHiddenOutputPayloadAtCurrentPosition"] = "a page of the item on air",
        ["ApplyNativeSlidePositionAsync"] = "a slide of the deck on air", ["GoToOutputSlideAsync"] = "a slide of the deck on air",
        ["PublishOutputLyricsPage"] = "a page of the item on air", ["RefreshOutputVisual"] = "the item on air again",
        ["RepublishLiveSongForBodyChange"] = "the item on air again",
        ["EnsureLiveOutputDisplay"] = "its callers ask", ["OpenAssignedMediaDisplay"] = "its callers ask",
        ["ClearLiveMessage"] = "takes away", ["CancelReferenceAlertAutoHide"] = "takes away",
        ["RefreshDisplays"] = "moves a window that is open", ["OnSelectedOutputDisplayChanged"] = "moves a window that is open",
    };

    [Fact]
    public void EverySendIsKnownAndAsksTheLicence()
    {
        var sends = new Regex(@"_session\.(GoLive|UpdateHiddenContent|SetLyricsAlertMessage|SetAudienceAlert)\(|_output\.(Open|MoveTo)\(");
        var found = MainViewModel().Where(method => sends.IsMatch(method.Text)).ToList();
        found.Select(method => method.Name).Except(Senders.Keys).Should().BeEmpty();
        found.Where(method => Senders[method.Name] == "asks" && !Regex.IsMatch(method.Text, @"\bRefuse(Outside)?Send\(")).Should().BeEmpty();
    }

    // Where the app looks whether there is an output at all it also looks at the licence, before the window opens.
    [Fact]
    public void EveryTestForAnOutputAlsoAsksTheLicence()
    {
        var lines = Read("Shell/MainViewModel.cs").Split('\n').Where(line => line.Contains("RefuseDisabledOutput()") && !line.Contains("private bool")).ToList();
        lines.Should().HaveCount(8);
        lines.Should().OnlyContain(line => Regex.IsMatch(line, @"RefuseDisabledOutput\(\) \|\| Refuse(Outside)?Send\("));
    }

    // Critic A1: a copy is judged before the panel, its deck and the preview change.
    [Theory]
    [InlineData("CopyPreviewToOutput", "PrepareOutputFromPreview(")]
    [InlineData("CopyPreviewToOutputAndNext", "PrepareOutputFromPreview(")]
    [InlineData("CopyPreviewToOutputFromShortcut", "PrepareOutputFromPreview(")]
    [InlineData("SendWorshipSelectionAsync", "PrepareOutputFromItem(")]
    [InlineData("SendWorshipSelectionAsync", "ShowWorshipSelectionPreviewAsync(")]
    [InlineData("StartOutputLiveAsync", "EnsureLiveOutputDisplay(")]
    [InlineData("TryRefreshOutputMedia", "Media.Load(")]
    [InlineData("PublishSelectedItemAsync", "EnsureLiveOutputDisplay(")]
    [InlineData("PublishOutputItemAsync", "LoadWordTextAsync(")]
    public void ACopyIsJudgedBeforeAnythingIsPrepared(string method, string first)
    {
        string text = Method("Shell/MainViewModel.cs", method);
        int asks = Regex.Match(text, @"\bRefuse(Preview)?Send\(").Index;
        asks.Should().BePositive();
        asks.Should().BeLessThan(text.IndexOf(first, StringComparison.Ordinal));
    }

    // The windows ask before their questions and file dialogs, and before what they remember.
    [Theory]
    [InlineData("MainWindow.xaml.cs", "AddSelectedSourceToWorshipListAsync", "RefuseListEdit()", "switch (tag)")]
    [InlineData("MainWindow.xaml.cs", "CMenuSongs_AddShow_Click", "RefuseListEdit()", "AddSelectedLibrarySongsToWorshipList(")]
    [InlineData("MainWindow.xaml.cs", "AddExternalFile_Click", "RefuseListEdit()", "OpenFileDialog")]
    [InlineData("MainWindow.xaml.cs", "ImportLegacyWorshipList_Click", "RefuseListEdit()", "OpenFileDialog")]
    [InlineData("MainWindow.xaml.cs", "OpenSelectedWorshipTextItemEditor", "RefuseListEdit()", "new WorshipTextItemEditorWindow")]
    [InlineData("MainWindow.xaml.cs", "OpenSelectedWorshipPassageEditorAsync", "RefuseListEdit()", "new WorshipPassageEditorWindow")]
    [InlineData("MainWindow.xaml.cs", "LoadPreviewItemTemplate_Click", "RefusePreviewEdit()", "OpenFileDialog")]
    [InlineData("MainWindow.xaml.cs", "LoadPreviewItemTemplate_Click", "RefusalOf(() => applied = ", "IndividualTemplateApplyFailed")]
    [InlineData("MainWindow.xaml.cs", "OpenBible_Click", "RefuseListEdit()", "GetRequiredService<BibleWindow>")]
    [InlineData("MainWindow.xaml.cs", "OpenLibrary_Click", "libraryWindow.RefuseAdd = () => shell.RefusalOf(() => shell.RefuseListEdit())", "libraryWindow.ShowDialog()")]
    [InlineData("MainWindow.OperatorMenus.cs", "EditItemDisplay_Click", "RefusePreviewEdit()", "new ItemDisplayOptionsWindow")]
    [InlineData("MainWindow.OperatorMenus.cs", "LoadSessionTemplate_Click", "RefuseListEdit()", "OpenFileDialog")]
    [InlineData("MainWindow.xaml.cs", "BindWindowLaunchers", "RefuseOutsideSend()", "ToggleOnAir()")]
    [InlineData("MainWindow.LiveDevices.cs", "OutputDevice_Click", "if (_viewModel.RefuseOutsideSend()) return _viewModel.StatusText;", "EnsureCameraOutputDisplay()")]
    [InlineData("Composites/WorshipListPanel.xaml.cs", "WL_Open_Click", "RefuseListEdit()", "OpenFileDialog")]
    [InlineData("Composites/WorshipListPanel.xaml.cs", "CMenuWorship_Clear_Click", "RefuseListEdit()", "MessageBox.Show")]
    [InlineData("Shell/ManageWorshipListsWindow.xaml.cs", "Merge_Click", "RefuseListEdit()", "MergeWorshipListAsync")]
    [InlineData("Shell/ManageWorshipListsWindow.xaml.cs", "Delete_Click", "RefuseListEdit()", "MessageBox.Show")]
    [InlineData("Shell/ManageWorshipListsWindow.xaml.cs", "Restore_Click", "RefuseListEdit()", "MessageBox.Show")]
    [InlineData("Shell/ManageWorshipListsWindow.xaml.cs", "DeletePermanently_Click", "RefuseListEdit()", "MessageBox.Show")]
    [InlineData("Shell/ManageWorshipListsWindow.xaml.cs", "EmptyTrash_Click", "RefuseListEdit()", "MessageBox.Show")]
    [InlineData("Shell/ManageWorshipListsWindow.xaml.cs", "Rename_Click", "RefuseListEdit()", "NameEntryViewModel(")]
    public void AWindowAsksBeforeItsOwnQuestions(string file, string method, string asks, string before)
    {
        string text = Method(file, method);
        int asked = text.IndexOf(asks, StringComparison.Ordinal);
        asked.Should().BePositive();
        asked.Should().BeLessThan(text.IndexOf(before, StringComparison.Ordinal));
    }

    // A template is a new file: saving one changes no list, in every state.
    [Theory]
    [InlineData("Shell/ManageWorshipListsWindow.xaml.cs", "SaveAsTemplate_Click")]
    [InlineData("Shell/MainViewModel.cs", "SaveWorshipListAsTemplateAsync")]
    public void SavingATemplateAsksNothing(string file, string method) => Method(file, method).Should().NotContain("Refus").And.NotContain("Licence");

    // Of the two saves with a file dialog only the name is judged, after the dialog that gives it and before the write: it
    // could be a service order.
    [Theory]
    [InlineData("MainWindow.OperatorMenus.cs", "SaveSessionTemplate_Click")]
    [InlineData("MainWindow.xaml.cs", "SavePreviewItemTemplate_Click")]
    public void SavingATemplateJudgesOnlyTheNameFromTheDialog(string file, string method)
    {
        string text = Method(file, method);
        var judged = Regex.Match(text, @"if \(dialog\.ShowDialog\(this\) != true \|\| _?viewModel\.RefuseTemplateFile\(dialog\.FileName\)\)\s*(\{\s*)?return;");
        judged.Success.Should().BeTrue();
        judged.Index.Should().BeLessThan(text.IndexOf("SaveFormatData(dialog.FileName,", StringComparison.Ordinal));
        text.Remove(judged.Index, judged.Length).Should().NotContain("Refus").And.NotContain("Licence").And.NotContain("ShowDialog");
    }

    [Fact]
    public void TheWindowsThatAddOrSendGiveTheReason()
    {
        string code = Read("MainWindow.xaml.cs");
        Regex.Matches(code, @"\.RefuseAdd = viewModel\.RefuseListEdit;").Should().HaveCount(Regex.Matches(code, @"new (Axicultus\.Wpf\.Library\.)?(PowerPoint|Media)LibraryViewModel\(").Count).And.HaveCount(4);
        Regex.Matches(code, @"RefusalOf = viewModel\.RefusalOf\b").Should().HaveCount(
            Regex.Matches(code, @"new (Axicultus\.Wpf\.Shell\.)?(NoticeScreenViewModel|WorshipSessionNotesViewModel)\(").Count).And.HaveCount(3);
    }

    // ---- the start ----

    [Fact]
    public void TheCheckStartsBesideTheStartAndOnlyForTheShell()
    {
        string code = Read("App.xaml.cs");
        int At(string text) { int at = code.IndexOf(text, StringComparison.Ordinal); at.Should().BePositive(text); return at; }
        int check = At("Licence = new LicenceSession(");
        check.Should().BeGreaterThan(At("PowerPointWorker.Switch")).And.BeGreaterThan(At("FirstRunSettings.RunAsync("))
            .And.BeGreaterThan(At("LegacyUiLauncher.CreateDefault()")).And.BeLessThan(At("WpfProfileUpgrade.TryImport("));
        code[..check].TrimEnd().Should().EndWith("if (!startup.UseDemo)\r\n        {".ReplaceLineEndings(code.Contains("\r\n") ? "\r\n" : "\n"));
        At("_ = Licence.StartAsync();").Should().BeGreaterThan(check);
        At("FollowLicence(Services.GetRequiredService<LicenceSession>(), shell, Dispatcher);").Should().BeLessThan(At("window.Show();"));
        At("Licence?.Dispose();").Should().BeGreaterThan(At("void OnExit("));
        // Nobody else names the real folder or the built-in server.
        foreach (string name in new[] { "LicenceStateDirectory", "LicenceCheckOptions.BuiltIn", "HardwareRead" })
            Directory.EnumerateFiles(Path.Combine(XamlAccessibilityScanner.FindRepoRoot(), "Axicultus"), "*.cs", SearchOption.AllDirectories)
                .Where(file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && File.ReadAllText(file).Contains(name))
                .Select(Path.GetFileName).Should().Equal(["App.xaml.cs"], name);
    }

    // The start makes no caption session (LicenceAppTests has the same for what the start calls): it is made when it is first needed.
    [Fact]
    public void TheStartMakesNoCaptionSession() => Method("App.xaml.cs", "OpenShell").Should().Contain("FollowLicence(").And.NotContain("CaptionSession");

    // ---- the banner ----

    [Fact]
    public void TheBannerIsUnderTheMenuAndCannotBeClosed()
    {
        string xaml = Read("MainWindow.xaml");
        int banner = xaml.IndexOf("<Border x:Name=\"LicenceBanner\"", StringComparison.Ordinal), bar = xaml.IndexOf("<composites:LiveBar x:Name=\"TopLiveBar\"", StringComparison.Ordinal);
        banner.Should().BeGreaterThan(xaml.LastIndexOf("</Menu>", bar, StringComparison.Ordinal)).And.BeLessThan(bar);
        string text = xaml[banner..bar];
        text.Should().Contain("DockPanel.Dock=\"Top\"").And.Contain("{Binding IsLicenceBannerVisible, Converter={StaticResource BoolToVis}}");
        Regex.Matches(text, "<Button").Should().ContainSingle("the one button opens the licence window");
        text.Should().Contain("Click=\"OpenLicence_Click\"").And.NotContain("CloseButton");
    }

    [Fact]
    public void TheLicenceWindowOpensOnceFromTheHelpMenuAndByItsCommand()
    {
        string xaml = Read("MainWindow.xaml");
        int item = xaml.IndexOf("<MenuItem x:Name=\"Menu_Licence\" Header=\"{loc:MenuText Help_Licence}\" Click=\"OpenLicence_Click\" />", StringComparison.Ordinal);
        item.Should().BePositive().And.BeLessThan(xaml.IndexOf("{loc:MenuText Help_Register}", StringComparison.Ordinal));
        Method("MainWindow.xaml.cs", "BindWindowLaunchers").Should().Contain("Bind(MainCommandIds.WindowLicence, OpenLicence_Click);");
        Method("MainWindow.xaml.cs", "OpenLicence_Click").Should().Contain("if (_licenceWindow is { } open) { open.Activate(); return; }")
            .And.Contain(".Show();").And.NotContain("ShowDialog").And.Contain("Owner = this");
    }

    // The key takes a caption off in every state.
    [Fact]
    public void OnlyTurningTheCaptionOnIsAsked() => Method("MainWindow.xaml.cs", "BindWindowLaunchers").Should()
        .Contain("if (_services.GetRequiredService<Captions.CaptionSession>().Visible || !_viewModel.RefuseOutsideSend()) _captionConsole?.ToggleOnAir();");
}
