using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Axicultus.Tests;

/// <summary>
/// a114: every way to send or to change a list asks the licence before it does anything. The main form cannot be made in a
/// test, so its source is read; the harness phase "licence" sees the same things happen.
/// </summary>
public sealed class LicenceWiringTests
{
    private const string Edit = "Licence.Allows(LicenceAction.EditLists)";
    private const string Order = "Licence.Allows(LicenceAction.SendOrderItem)";
    private const string Outside = "Licence.Allows(LicenceAction.SendOutsideOrder)";

    private static string Read(string path) => File.ReadAllText(Path.Combine(CompactScaleTests.RepoRoot(), path)).ReplaceLineEndings("\n");

    private static string Form(string file) => Read($"Axicultuss/Forms/{file}.cs");

    // A method from its signature to the closing brace of the same indent, without comments.
    internal static string Method(string file, string signature)
    {
        string source = Form(file);
        var starts = Regex.Matches(source, @"^([ \t]+)[^\n/]*\b" + Regex.Escape(signature), RegexOptions.Multiline)
            .Where(match => Regex.IsMatch(match.Value, @"\b(private|internal|public)\b")).ToList();
        Assert.True(starts.Count == 1, $"{file}: '{signature}' is there {starts.Count} times");
        int end = source.IndexOf("\n" + starts[0].Groups[1].Value + "}", starts[0].Index, StringComparison.Ordinal);
        return Regex.Replace(source[starts[0].Index..end], @"(?m)//.*$", "");
    }

    // The statement of a refusal is the first of the method: nothing has been changed, no window opened.
    [Theory]
    [InlineData("FrmMain.WorshipList", "AddFromSongsList(int AddToLocation)", Edit)]
    [InlineData("FrmMain.WorshipList", "AddFromInfoScreensList(int AddToLocation)", Edit)]
    [InlineData("FrmMain.WorshipList", "AddFromMediaFilesList(int AddToLocation)", Edit)]
    [InlineData("FrmMain.WorshipList", "AddExternalFileToWorshipList(string FullPathFileName, int AddToLocation)", Edit)]
    [InlineData("FrmMain.WorshipList", "MoveSongUp()", Edit)]
    [InlineData("FrmMain.WorshipList", "MoveSongDown()", Edit)]
    [InlineData("FrmMain.WorshipList", "RemoveWorshipListSong(bool UpdateCurItemNo)", Edit)]
    [InlineData("FrmMain.WorshipList", "MoveSelectedWorshipListRows(int InsertAt)", Edit)]
    [InlineData("FrmMain.WorshipList", "CMenuWorship_Clear_Click(object sender", Edit)]
    [InlineData("FrmMain.WorshipList", "EditSessionNotes()", Edit)]
    [InlineData("FrmMain.WorshipList", "LocateFileWorshipList()", Edit)]
    [InlineData("FrmMain.Bible", "AddFromHolyBible(int AddToLocation)", Edit)]
    [InlineData("FrmMain.LiveView", "AddSongToWorshipList(string id)", Edit)]
    [InlineData("FrmMain.Logic", "LoadWorshipListTemplate()", Edit)]
    [InlineData("FrmMain.Logic", "LoadIndividualTemplate()", Edit)]
    [InlineData("FrmMain.MediaPlayer", "Main_Media_Click(object sender", Edit)]
    [InlineData("FrmMain.MediaPlayer", "WorshipListPlayOnOutputMonitor()", Order)]
    [InlineData("FrmMain.Events", "AlertWindow_OnMessage(int MsgCode", Outside)]
    [InlineData("FrmMain.Bible", "CMenuBible_AddShow_Click(object sender", Edit)]
    [InlineData("FrmShowAlert", "MessageShow_Click(object sender", "FrmMain." + Outside)]
    [InlineData("FrmShowAlert", "ParentalShow_Click(object sender", "FrmMain." + Outside)]
    public void ItAsksFirst(string file, string method, string ask)
    {
        string body = Method(file, method);
        Assert.Matches(@"^\{\s*if \(!" + Regex.Escape(ask) + @"\) return( false)?;", body[body.IndexOf('{')..]);
    }

    // Those that ask further down: what the handler does before the question is named here in full (reads left out), so
    // that nothing is moved, written or closed before a refusal.
    [Theory]
    [InlineData("FrmMain.Logic", "CopyPreviewToOutput()", "if (Gf.Show.Running && !MaySendPreview()) return false;")]
    [InlineData("FrmMain.Logic", "ApplyBackground(string InImageFileName, int InMode", "if ((InMode == 0 || Gf.PreviewItem.Source == ItemSource.WorshipList) && !" + Edit + ") return false;")]
    [InlineData("FrmMain.Show", "GoLive(bool InStatus)", "if (InStatus && !Gf.Show.Running && !MayStartShow())")]
    [InlineData("FrmMain.Show", "PreviewItemToLive()", "&& MaySendPreview())", "CopyPreviewToOutput()")] // (a show runs: it asks itself)
    [InlineData("FrmMain.Show", "Menu_PreviewGoLiveNext_Click(", "if (!MaySendPreview()) return false;")]
    [InlineData("FrmMain.Show", "Menu_PreviewGoLiveNext_Click(", "else if (!Gf.Show.Running && !MayStartShow()) return false;", "CopyPreviewToOutput()")] // (the other branch)
    [InlineData("FrmMain.Show", "btnToOutputMoveNext_Click(", "!CopyPreviewToOutput()) return false;")]
    [InlineData("FrmMain.WorshipList", "WorshipListItems_DoubleClick(", "if (!CopyPreviewToOutput()) return;", "mediaPath= PlaySoundRow() Gf.RunProcess() WorshipListDoubleClick= FocusOutputArea()")] // (a media file, then return)
    [InlineData("FrmMain.WorshipList", "WorshipListItems_DoubleClick(", "if (!MaySendPreview()) return;", "mediaPath= PlaySoundRow() Gf.RunProcess() WorshipListDoubleClick= FocusOutputArea() CopyPreviewToOutput()")]
    [InlineData("FrmMain.WorshipList", "PraiseBookItems_MouseDoubleClick(", "if (!" + Edit + ") return;")]
    [InlineData("FrmMain.WorshipList", "Edit_WorshipListSong()", "if (!" + Edit + ") return;")]
    [InlineData("FrmMain.WorshipList", "WorshipList_DragDrop(", "if (changes && !" + Edit + ")", "EndWorshipListDragWait() WorshipListInsertAt=")] // (the timer and the mark of the drag)
    [InlineData("FrmMain.WorshipList", "SetDocLayout(PraiseBookLayout", "if (" + Edit + ") SaveWorshipList();", "LoadWorshipList() documentName= prepared= PrepareWorshipListLyricsForRTF() LoadPraiseBook() documentName= prepared= PreparePraiseBookLyricsForRTF() frmGenerateDoc.ShowDialog()")]
    [InlineData("FrmMain.ExternalFiles", "PreviewScreen_DoubleClick(", "if (Gf.PreviewItem.Source == ItemSource.WorshipList && !" + Edit + ") return;", "Edit_Item() Edit_Item()")] // (other types)
    [InlineData("FrmMain.Songs", "UseCorrectEditor(", "if (typeSymbol == \"M\" && !" + Edit + ") return \"\";")]
    [InlineData("FrmMain.LiveCamera", "SetLiveCamera(bool on)", "if (on && !Gf.ShowLiveCam && !" + Outside + ") return;", "on&=")]
    [InlineData("FrmMain.LiveView", "OpenSearchHit(bool send)", "if (hit.Adds && !" + Edit + ") return;")]
    [InlineData("FrmMain.MediaPage", "StripPlayOrPause()", Order, "LiveClip() LiveItemKey() PlayOrPause()")] // (that one asks in PlayFrom)
    [InlineData("FrmMain.MediaPage", "PlayFrom(PageClip clip, double start)", "if (!sound && !(clip.Player == null ? MaySendPreview() : Licence.Allows(LicenceAction.SendOrderItem))) return;", "Gf.IsAudioFile()")] // (a file from outside the order as its sending; a sound file's own playing: as PlaySoundRow)
    [InlineData("FrmMain.Bible", "CMenuBible_AddShow_Click(", "if (!MaySendPreview()) return;", "HB_StartBuildStringProcess() AddToWorshipList() WorshipListItems.EnsureVisible()")] // (added, not sent)
    [InlineData("FrmMain.Songs", "CMenuSongs_AddShow_Click(", "if (!MaySendPreview()) return;", "AddToWorshipList() WorshipListItems.EnsureVisible()")]
    [InlineData("FrmMain.ExternalFiles", "CMenuFiles_AddShow_Click(", "if (!MaySendPreview()) return;", "AddToWorshipList() WorshipListItems.EnsureVisible()")]
    public void ItAsksBeforeItChangesAnything(string file, string method, string ask, string stepsBefore = "")
    {
        string body = Method(file, method);
        int asked = body.IndexOf(ask, StringComparison.Ordinal);
        Assert.True(asked >= 0, $"{method} does not ask");
        body = body[..asked];
        string before = Regex.Replace(body[body.IndexOf('{')..], "\"[^\"]*\"", "");
        var steps = Regex.Matches(before, @"(?<call>[\w.]+)\(|^\s*(?<set>[\w.\[\]]+)\s*(?<how>[-+&|]?=(?!=)|\+\+|--)", RegexOptions.Multiline)
            .Select(step => step.Groups["call"].Success ? step.Groups["call"].Value + "()" : step.Groups["set"].Value + step.Groups["how"].Value)
            .Where(step => !Reads.Contains(step));
        Assert.Equal(stepsBefore, string.Join(" ", steps));
    }

    private static readonly string[] Reads = ["if()", "nameof()", "new()", "DataUtil.Left()", "DataUtil.Mid()", "DragDropItemType()", "DragDropSource.WorshipList.ToString()", "Gf.GetSelectedIndex()", "MaySendPreview()",
        "Licence.Allows()", "MessageBox.Show()", "PraiseBookItems.GetItemAt()", "UiText.Get()", "WorshipListDropPlace()", "WorshipListMoveChangesOrder()", "Point()"];

    // A refused edit must not write the list file either: its stamp would move.
    [Fact]
    public void TheCallersOfARefusedStepStop()
    {
        string buttons = Method("FrmMain.WorshipList", "WL_Btn_MouseUp(");
        foreach (string step in new[] { "MoveSongUp()", "MoveSongDown()", "RemoveWorshipListSong()" })
            Assert.Contains($"if ({step}) SaveWorshipList();", buttons);
        Assert.DoesNotMatch(@"(?<!\) )SaveWorshipList\(\);", buttons);
        Assert.Contains("if (RemoveWorshipListSong()) SaveWorshipList();", Method("FrmMain.WorshipList", "WorshipList_KeyUp("));
        Assert.Contains("if (!CopyPreviewToOutput()) return;", Method("FrmMain.WorshipList", "WorshipListItems_DoubleClick("));
        Assert.Matches(@"if \(ApplyBackground\([^\n]*\)\)\s*UpdateBackgroundImageButtons", Method("FrmMain.Logic", "ApplyBackground(int ImageTag"));
        // F7 with nothing sent leaves the black screen on.
        Assert.Matches(@"if \(_form\.CopyPreviewToOutput\(\)\)\s*_form\.BeginInvoke\([^\n]*LiveBlack\(Gf\.Show\.Black = false\)", Form("KeyboardActionHandler").Replace("// (nothing sent: the black screen stays)", ""));
        Assert.Contains("private bool MaySendPreview() => Licence.AllowsSending(Gf.PreviewItem.Source, Gf.PreviewItem.CurItemNo);", Form("FrmMain.Show"));
    }

    // The program's own saves (a closed form, a renamed song) go through it: a refusal there would lose the order.
    [Fact]
    public void SavingTheListItselfAsksNothing() => Assert.DoesNotContain("Licence", Method("FrmMain.Logic", "SaveWorshipList(bool PreloadPowerpoint"));

    // A template is saved in every state (to apply one asks: ItAsksFirst). Only the name is judged, after the dialog that
    // gives it and before the write: it could be a service order.
    [Theory]
    [InlineData("FrmMain.Logic", "SaveWorshipListTemplate(string InFileName")]
    [InlineData("FrmMain.Logic", "SaveIndividualTemplate(string InTitle)")]
    public void SavingATemplateJudgesOnlyTheNameFromTheDialog(string file, string method)
    {
        string body = Method(file, method);
        Assert.Matches(@"saveFileDialog1\.ShowDialog\(\) == DialogResult\.OK\)\s*\{\s*string fileName = saveFileDialog1\.FileName;\s*if \(!Licence\.AllowsTemplateFile\(fileName\)\) return;\s*try\s*\{\s*gfFileHelpers\.SaveIndexFile\(fileName,", body);
        Assert.Single(Regex.Matches(body, "Licence"));
        Assert.Single(Regex.Matches(body, @"SaveIndexFile\("));
    }

    // The start check may end while the file dialog is open: the template is applied only after a second question.
    [Theory]
    [InlineData("LoadWorshipListTemplate()")]
    [InlineData("LoadIndividualTemplate()")]
    public void ApplyingATemplateAsksAgainAfterTheDialog(string method)
    {
        string body = Method("FrmMain.Logic", method);
        int dialog = body.IndexOf(".ShowDialog()", StringComparison.Ordinal), asked = body.LastIndexOf("if (!" + Edit + ") return;", StringComparison.Ordinal);
        Assert.InRange(asked, dialog + 1, body.IndexOf("LoadWorshipList(", dialog, StringComparison.Ordinal));
    }

    // After a refusal the handler returns: what is undone first is named.
    [Fact]
    public void ARefusalIsTheEndOfTheHandler()
    {
        Assert.Matches(@"!MayStartShow\(\)\)\s*\{\s*Menu_StartShow\.Checked = false;\s*cbGoLive\.Checked = false;\s*return;\s*\}", Method("FrmMain.Show", "GoLive(bool InStatus)"));
        Assert.Matches(@"\)\)\s*\{\s*ResetListViewBackgroundColour\(WorshipListItems\);\s*return;\s*\}", Method("FrmMain.WorshipList", "WorshipList_DragDrop("));
        // The document's format goes back, the place of the show does not (LoadWorshipList sets it to the start).
        Assert.Matches(@"SaveWorshipList\(\);\s*else LoadIndexFile\(1, [^\n]*\);\s*\}", Method("FrmMain.WorshipList", "SetDocLayout(PraiseBookLayout"));
        // One way starts the show, and one way plays a file on the output: each behind its question.
        string forms = string.Concat(Directory.GetFiles(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultuss", "Forms"), "FrmMain*.cs").Select(File.ReadAllText));
        Assert.Equal(2, Regex.Count(forms, @"(?m)^(?!\s*//).*(?<![""\w])Start_Presentation\(\)"));
        Assert.Equal(4, Regex.Count(forms, @"PlayMediaOnOutputMonitor\("));
        Assert.Single(Regex.Matches(Method("FrmMain.MediaPage", "PlayFrom(PageClip clip, double start)"), @"PlayMediaOnOutputMonitor\(")); // (a140: asks above)
        Assert.Equal(2, Regex.Count(Method("FrmMain.MediaPlayer", "WorshipListPlayOnOutputMonitor()"), @"PlayMediaOnOutputMonitor\("));
        // The hits of the quick find that add to the order say so.
        Assert.Matches(@"AddSongToWorshipList\([^\n]*, Adds: true\);", Method("FrmMain.LiveView", "FindSongHits(string query)"));
        Assert.Contains("PreviewOnly: chapter, Adds: !chapter);", Method("FrmMain.LiveView", "FindBibleHit(string query)"));
    }

    // The licence window opens on the operator's click and never holds the main window.
    [Fact]
    public void TheBannersButtonOpensTheLicenceWindowBesideTheMainWindow()
    {
        Assert.Contains("_licenceBannerButton.Click += (_, _) => OpenLicenceWindow();", Method("FrmMain.Licence", "AddLicenceBanner()"));
        Assert.Contains("licence.Click += (_, _) => OpenLicenceWindow();", Method("FrmMain.Licence", "AddLicenceMenu()"));
        Assert.Contains("_licenceWindow.Show(this);", Method("FrmMain.Licence", "OpenLicenceWindow()"));
        Assert.DoesNotContain("ShowDialog", Form("FrmMain.Licence"));
    }

    [Fact]
    public void TheCaptionsAskAndTellTheBannerToo()
    {
        string start = Method("FrmMain.Captions", "StartCaptions()");
        Assert.Contains("_captionSession.MayShow = () => Licence.Gate.Allows(LicenceAction.SendOutsideOrder);", start);
        Assert.Contains("_captionSession.Refusal = () => Licence.Refuse(LicenceAction.SendOutsideOrder);", start);
    }

    [Fact]
    public void TheFormatPanelsFollowTheLicenceInBothPlaces()
    {
        Assert.Contains("EnableFormatPanels(EnableWorshipMode);", Method("FrmMain.Layout", "ModeEnableItems("));
        Assert.Contains("EnableFormatPanels(_worshipMode);", Method("FrmMain.Licence", "ApplyLicence()"));
        foreach (string file in Directory.GetFiles(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultuss", "Forms"), "FrmMain*.cs"))
            if (!file.EndsWith("FrmMain.Licence.cs", StringComparison.Ordinal)) Assert.DoesNotMatch(@"\b(Def|Ind)Panel\.Enabled\s*=[^=]", File.ReadAllText(file));
    }

    // Every refusal and every change of the state reaches the window; what comes before the first paint is read then.
    [Fact]
    public void TheMainWindowFollowsTheRefusalsAndTheState()
    {
        string watch = Method("FrmMain.Licence", "WatchLicence()");
        Assert.Contains("Licence.Refused += ShowLicenceRefusal;", watch);
        Assert.Contains("session.Changed += LicenceChanged;", watch);
        Assert.Matches(@"_licenceReady = true;\s*Guard\([^\n]*, ApplyLicence\);", watch);
        Assert.Contains("BeginInvoke(() => Guard(\"show the licence state\", ApplyLicence));", Method("FrmMain.Licence", "LicenceChanged()"));
        Assert.Contains("ShowLicenceBanner", Method("FrmMain.Licence", "ShowLicenceRefusal(string sentence)"));
        string apply = Method("FrmMain.Licence", "ApplyLicence()");
        Assert.True(apply.IndexOf("_licenceRefusal = null;", StringComparison.Ordinal) is var taken and >= 0 && taken < apply.IndexOf("ShowLicenceBanner();", StringComparison.Ordinal));
    }

    [Fact]
    public void TheProgramStartsTheCheckBesideTheSplashScreenAndTheCloseEndsIt()
    {
        string program = Form("Program");
        int start = program.IndexOf("StartLicence(new LicenceSession(LicenceCheckOptions.BuiltIn,", StringComparison.Ordinal);
        Assert.InRange(start, program.IndexOf("                ApplyUiFont();", StringComparison.Ordinal), program.IndexOf("Task.Run(", StringComparison.Ordinal));
        Assert.Contains("WatchLicence();", Method("FrmMain", "Form1_Load("));
        string closing = Method("FrmMain.Events", "RunClosingWork(");
        Assert.True(closing.IndexOf("LicenceSession?.Dispose()", StringComparison.Ordinal) > closing.IndexOf("EndOnAirMark();", StringComparison.Ordinal));
        // The saved splitter distances are those without the banner.
        string save = Method("FrmMain.Logic", "SaveFormStateToRegistry()");
        Assert.InRange(save.IndexOf("HideLicenceBanner();", StringComparison.Ordinal), 0, save.IndexOf("SaveLiveViewState();", StringComparison.Ordinal));
        Assert.Contains("Menu_MainHelp.DropDownItems.Insert(Menu_MainHelp.DropDownItems.IndexOf(Menu_Register), licence);", Form("FrmMain.Licence"));
        Assert.Contains("AddLicenceMenu();", Method("FrmMain.MenuText", "ApplyMenuText()"));
    }

    // Only the program names the real folder; the tests and the harness never reach it, and the harness watches it.
    [Fact]
    public void TheStateFolderIsNamedByTheProgramAlone()
    {
        string app = Path.Combine(CompactScaleTests.RepoRoot(), "Axicultuss");
        Assert.Equal(["Program.cs"], Directory.GetFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(file => !Regex.IsMatch(file, @"[\\/](obj|bin)[\\/]") && Regex.IsMatch(File.ReadAllText(file), "LicenceStateDirectory|AxicultusLicence")).Select(Path.GetFileName));
        Assert.Contains("\"$local\\AxicultusLicence\"", Read("tools/AxicultussHarness/HarnessSafety.ps1"));
        Assert.Contains("'AxicultusLicence') $true 'licence state'", Read("tools/AxicultussHarness/Run-Harness.ps1"));
        string phase = Read("tools/AxicultussHarness/LicencePhase.cs");
        Assert.Contains("Program.StartLicence(LicenceSession.Fixed(gate));", phase);
        Assert.DoesNotContain("new LicenceSession(", phase);
    }
}
