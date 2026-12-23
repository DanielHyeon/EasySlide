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
    private static string Method(string file, string signature)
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
    [InlineData("FrmMain.Logic", "SaveWorshipListTemplate(string InFileName", Edit)]
    [InlineData("FrmMain.Logic", "SaveIndividualTemplate(string InTitle)", Edit)]
    [InlineData("FrmMain.MediaPlayer", "Main_Media_Click(object sender", Edit)]
    [InlineData("FrmMain.MediaPlayer", "WorshipListPlayOnOutputMonitor()", Order)]
    [InlineData("FrmMain.Events", "AlertWindow_OnMessage(int MsgCode", Outside)]
    [InlineData("FrmMain.Show", "Start_Presentation()", Order)]
    [InlineData("FrmManageItemLists", "AddBtn_Click(object sender", "FrmMain." + Edit)]
    [InlineData("FrmManageItemLists", "DelBtn_Click(object sender", "FrmMain." + Edit)]
    [InlineData("FrmManageItemLists", "RenameBtn_Click(object sender", "FrmMain." + Edit)]
    [InlineData("FrmManageItemLists", "SaveAsBtn_Click(object sender", "FrmMain." + Edit)]
    [InlineData("FrmManageItemLists", "SaveToBtn_Click(object sender", "FrmMain." + Edit)]
    [InlineData("FrmManageItemLists", "SaveTemplateBtn_Click(object sender", "FrmMain." + Edit)]
    [InlineData("FrmManageItemLists", "RestoreBtn_Click(object sender", "FrmMain." + Edit)]
    [InlineData("FrmManageItemLists", "DeletePermanentlyBtn_Click(object sender", "FrmMain." + Edit)]
    [InlineData("FrmManageItemLists", "EmptyTrashBtn_Click(object sender", "FrmMain." + Edit)]
    public void ItAsksFirst(string file, string method, string ask)
    {
        string body = Method(file, method);
        Assert.Matches(@"^\{\s*if \(!" + Regex.Escape(ask) + @"\)\s*(return( false)?;|\{[^}]*return;\s*\})", body[body.IndexOf('{')..]);
    }

    // Those that ask in the middle: the question comes before what it protects.
    [Theory]
    [InlineData("FrmMain.Logic", "CopyPreviewToOutput()", "if (Gf.Show.Running && !MaySendPreview()) return false;", "Gf.OutputItem.InMainItemText =")]
    [InlineData("FrmMain.Logic", "ApplyBackground(string InImageFileName, int InMode", "if ((InMode == 0 || Gf.PreviewItem.Source == ItemSource.WorshipList) && !" + Edit + ") return false;", "BackgroundPicture =")]
    [InlineData("FrmMain.Show", "Start_Presentation()", "if (!Licence.AllowsSending(Gf.OutputItem.Source, Gf.OutputItem.CurItemNo))", "ValidateWorshipListItems(")]
    [InlineData("FrmMain.Show", "PreviewItemToLive()", "&& MaySendPreview())", "GoLive(InStatus: true)")]
    [InlineData("FrmMain.Show", "Menu_PreviewGoLiveNext_Click(", "if (!MaySendPreview()) return false;", "CopyPreviewToOutput();")]
    [InlineData("FrmMain.Show", "Menu_PreviewGoLiveNext_Click(", "else if (!" + Order + ") return false;", "MoveOnAfterSend();")]
    [InlineData("FrmMain.Show", "btnToOutputMoveNext_Click(", "!CopyPreviewToOutput()) return false;", "MoveOnAfterSend();")]
    [InlineData("FrmMain.WorshipList", "WorshipListItems_DoubleClick(", "if (!MaySendPreview()) return;", "GoLive(InStatus: true)")]
    [InlineData("FrmMain.WorshipList", "PraiseBookItems_MouseDoubleClick(", "if (!" + Edit + ") return;", "SelectedTab =")]
    [InlineData("FrmMain.WorshipList", "Edit_WorshipListSong()", "if (!" + Edit + ") return;", "Edit_Item(idString, ref InTitle)")]
    [InlineData("FrmMain.WorshipList", "WorshipList_DragDrop(", "== DataFormats.FileDrop && " + Edit + ")", "SelectWorshipListItem(dropAt, 1)")]
    [InlineData("FrmMain.WorshipList", "SetDocLayout(PraiseBookLayout", "if (" + Edit + ") SaveWorshipList();", "else LoadWorshipList(1);")]
    [InlineData("FrmMain.ExternalFiles", "PreviewScreen_DoubleClick(", "if (Gf.PreviewItem.Source == ItemSource.WorshipList && !" + Edit + ") return;", "Edit_Item(inIDString, ref")]
    [InlineData("FrmMain.Songs", "UseCorrectEditor(", "if (!" + Edit + ") return \"\";", "Ind_checkBox.Checked = true;")]
    [InlineData("FrmMain.LiveCamera", "SetLiveCamera(bool on)", "if (on && !Gf.ShowLiveCam && !" + Outside + ") on = false;", "Gf.ShowLiveCam = on;")]
    [InlineData("FrmMain.Bible", "CMenuBible_AddShow_Click(", "if (!MaySendPreview()) return;", "Gf.Show.StartPresAt =")]
    [InlineData("FrmMain.Songs", "CMenuSongs_AddShow_Click(", "if (!MaySendPreview()) return;", "Gf.Show.StartPresAt =")]
    [InlineData("FrmMain.ExternalFiles", "CMenuFiles_AddShow_Click(", "if (!MaySendPreview()) return;", "Gf.Show.StartPresAt =")]
    public void ItAsksBefore(string file, string method, string ask, string protectedStep)
    {
        string body = Method(file, method);
        int asked = body.IndexOf(ask, StringComparison.Ordinal), step = body.IndexOf(protectedStep, StringComparison.Ordinal);
        Assert.True(asked >= 0, $"{method} does not ask");
        Assert.True(step > asked, $"{method} asks too late");
    }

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

    [Fact]
    public void ARefusedStartPutsTheLiveButtonsBack()
    {
        string start = Method("FrmMain.Show", "Start_Presentation()");
        Assert.Equal(2, Regex.Count(start, @"if \(!Licence\.[^\n]*\n\s*\{\s*Menu_StartShow\.Checked = false;\s*cbGoLive\.Checked = false;\s*return;"));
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
        Assert.Contains("DefPanel.Enabled = IndPanel.Enabled = worshipMode && Licence.Gate.Allows(LicenceAction.EditLists);", Form("FrmMain.Licence"));
        Assert.Contains("EnableFormatPanels(EnableWorshipMode);", Method("FrmMain.Layout", "ModeEnableItems("));
        Assert.Contains("EnableFormatPanels(_worshipMode);", Method("FrmMain.Licence", "ApplyLicence()"));
        foreach (string file in Directory.GetFiles(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultuss", "Forms"), "FrmMain*.cs"))
            if (!file.EndsWith("FrmMain.Licence.cs", StringComparison.Ordinal)) Assert.DoesNotMatch(@"\b(Def|Ind)Panel\.Enabled\s*=[^=]", File.ReadAllText(file));
        // A group in a panel that is off reads as off itself: it must not be taken from there.
        Assert.Contains("part.Enabled = BoxChecked && AllowFormat;", Method("FrmMain.Layout", "AllowIndividualFormat(bool AllowFormat, bool BoxChecked)"));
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
