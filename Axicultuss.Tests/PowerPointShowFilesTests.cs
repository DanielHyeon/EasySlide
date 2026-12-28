using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Axicultus.Global;
using Axicultus.Localization;
using Axicultus.Module;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a135: which files of the worship list are opened for the show, and in which order.</summary>
public sealed class PowerPointShowFilesTests : IDisposable
{
    private static WorshipItemList List(params string[] ids)
    {
        var list = new WorshipItemList();
        for (int i = 0; i < ids.Length; i++)
        {
            list[i].IdString = ids[i];
            list[i].Type = ids[i].Length > 0 ? ids[i][..1] : "";
        }
        return list;
    }

    [Fact]
    public void TheListsPowerPointFiles_OnceEach_InItsOrder()
    {
        var list = List("", @"PC:\decks\b.pptx", "D12", @"PC:\decks\a.pptx", @"PC:\DECKS\B.pptx", @"TC:\decks\c.txt");
        Assert.Equal([@"C:\decks\b.pptx", @"C:\decks\a.pptx"], gfFileHelpers.PowerpointFilesOf(list, 5));
    }

    [Fact]
    public void TheItemSentFromOutsideTheList_ComesFirst_AndRowsPastTheListsEnd_DoNotCount()
    {
        var list = List(@"PC:\other.pptx", "B0;x", @"PC:\a.pptx", @"PC:\left from a longer list.pptx");
        Assert.Equal([@"C:\other.pptx", @"C:\a.pptx"], gfFileHelpers.PowerpointFilesOf(list, 2));
    }

    // No PowerPoint is attached in a test: "opened" stands for it, and as a rule an opening fails at once.
    private const string Broken = "Error Loading: ";
    private readonly List<string> _tried = [], _told = [];
    private string _opened = Broken;
    private static FieldInfo Notices => typeof(FrmMain).GetField("noticeGiven", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object _open = Field("openFile").GetValue(null)!;
    private readonly bool _running = Gf.Show.Running;

    private string[] Told()
    {
        string[] told = [.. _told];
        _told.Clear();
        return told;
    }

    // One run of the row's item, as the show window does it. Without a copy of the file no slide show starts.
    private static void Send(string path)
    {
        Gf.Show.Running = true;
        var item = new SongSettings { Path = path };
        Assert.Equal(0, Gf.RunPowerpointSong(item, Gf.LivePP, 1));
    }

    private static string NotOpened(string file) => UiText.Format("gfFileHelpers", "PowerPointFileNotOpened", file);
    private static string NotOpened(int count, string first) => UiText.Format("gfFileHelpers", "PowerPointFilesNotOpened", count, first);
    private static void AssertNotStarted(string notice) => Assert.StartsWith(UiText.Format("gfPowerPoint", "ItemNotStarted", ""), notice);

    private static void Queue(params string[] decks)
    {
        Assert.Null(Gf.LivePP.prePowerPointApp);
        Gf.TotalWorshipListItems = decks.Length;
        for (int i = 0; i < decks.Length; i++) (Gf.WorshipSongs[i + 1].Type, Gf.WorshipSongs[i + 1].IdString) = ("P", "P" + decks[i]);
        gfFileHelpers.QueuePowerpointFiles();
        Field("attachedForFiles").SetValue(null, true); // (attaching would start PowerPoint)
    }

    public PowerPointShowFilesTests()
    {
        Gf.ResetPowerPointShowState();
        Notices.SetValue(null, (Action<string>)_told.Add);
        Field("openFile").SetValue(null, (Func<string, string>)(path => { _tried.Add(path); return _opened; }));
    }

    private static FieldInfo Field(string name) => typeof(gfFileHelpers).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!;
    private static List<string> Files => (List<string>)Field("filesToOpen").GetValue(null)!;
    private static int FailuresToTell => ((List<string>)Field("failedFiles").GetValue(null)!).Count;

    public void Dispose()
    {
        Notices.SetValue(null, null);
        Field("openFile").SetValue(null, _open);
        Gf.Show.Running = _running;
        Gf.ResetPowerPointShowState();
        Gf.LiveItem.Type = "";
        for (int i = 1; i <= Gf.TotalWorshipListItems; i++) (Gf.WorshipSongs[i].Type, Gf.WorshipSongs[i].IdString) = ("", "");
        Gf.TotalWorshipListItems = 0;
    }

    [Fact]
    public void ANewShowOrAStop_LeavesNothingToOpen()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        Assert.True(gfFileHelpers.HasPowerpointFilesToOpen);
        gfFileHelpers.ForgetPowerpointFiles();
        Assert.False(gfFileHelpers.HasPowerpointFilesToOpen);
    }

    [Fact]
    public void AnotherList_ReplacesWhatIsLeftOfTheFirst()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        Queue(@"C:\c.pptx");
        Assert.Equal([@"C:\c.pptx"], Files);
    }

    [Fact]
    public void WhileADeckIsLive_NothingIsOpenedAhead_ButARowThatIsSent()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx", @"C:\c.pptx");
        Gf.LiveItem.Type = "P";
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Equal(3, Files.Count);
        gfFileHelpers.OpenPowerpointFileNow(@"C:\b.pptx");
        Assert.Equal([@"C:\a.pptx", @"C:\c.pptx"], Files);
        Gf.LiveItem.Type = "D";
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Equal([@"C:\c.pptx"], Files);
    }

    [Fact]
    public void ARowSentBeforeItsTurn_TakesItsOwnFileOffTheQueue_AndNoOther()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx", @"C:\c.pptx");
        gfFileHelpers.OpenPowerpointFileNow(@"c:\B.PPTX");
        Assert.Equal([@"C:\a.pptx", @"C:\c.pptx"], Files);
        gfFileHelpers.OpenPowerpointFileNow(@"C:\not in the list.pptx");
        Assert.Equal(2, Files.Count);
        Assert.Single(_tried);
    }

    [Fact]
    public void ARowWhoseFileDoesNotOpen_IsToldByNameAtEverySending_AndNotByTheListsNotice()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx", @"C:\c.pptx");
        for (int n = 0; n < 3; n++)
        {
            Send(@"C:\b.pptx");
            Assert.Equal([NotOpened("b.pptx")], Told()); // (and no "could not be started")
        }
        Assert.Equal(3, _tried.Count);
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Empty(Told());
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Equal([NotOpened(2, "a.pptx")], Told());
    }

    [Fact]
    public void AFileThatIsRepaired_IsOpenedWithItsRow_AndNoNoticeIsHeldBack()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        Send(@"C:\a.pptx");
        Told();
        _opened = ""; // (no copy is listed: its slide show does not start, as with a deck without slides)
        Send(@"C:\a.pptx");
        Assert.Equal([@"C:\a.pptx", @"C:\a.pptx"], _tried);
        AssertNotStarted(Assert.Single(Told()));
    }

    // The orders of review 4: q<list>, i = the timer's turn, s<x> = row sent, r = new show; the notices of each step.
    [Theory]
    [InlineData("q:abc i sb i", "||b|2a")]
    [InlineData("q:abc i i sc", "|||3c")]
    [InlineData("q:c sc", "|c")]
    [InlineData("q:abcd sa sb i i", "|a|b||2c")]
    [InlineData("q:ab sa sb", "|a|b")]
    [InlineData("q:abc sb i i", "|b||2a")]
    [InlineData("q:abc sb q:abc i i i", "|b||||2a")]
    [InlineData("q:abc i q:abd sa i i i", "|||a||2b|")]
    [InlineData("q:abc sb q:abc sb i i", "|b||b||2a")]
    [InlineData("q:ab sa i r q:ab sa i", "|a|b|||a|b")]
    [InlineData("q:abc i i i sa sa sb", "|||3a|a|a|b")]
    public void EachNotice_InItsOrder(string steps, string notices)
    {
        var told = new List<string>();
        var expected = new List<string>();
        foreach (string step in steps.Split(' '))
        {
            if (step[0] == 'q') Queue([.. step[2..].Select(c => $@"C:\{c}.pptx")]);
            else if (step == "i") gfFileHelpers.OpenNextPowerpointFile();
            else if (step == "r") Gf.ResetPowerPointShowState();
            else Send($@"C:\{step[1]}.pptx");
            told.Add(string.Join('|', Told()));
        }
        foreach (string n in notices.Split('|')) expected.Add(n.Length == 0 ? "" : n.Length == 1 ? NotOpened(n + ".pptx") : NotOpened(n[0] - '0', n[1..] + ".pptx"));
        Assert.Equal(expected, told);
    }

    [Theory]
    [InlineData(PowerPoint.NotAvailableText)]
    [InlineData(PowerPoint.NotRespondingText)]
    public void PowerPointGoneOrSilent_IsNoFailureOfTheFile_AndIsAttachedAgain(string answer)
    {
        Queue(@"C:\a.pptx");
        _opened = answer;
        WhilePowerPointStandsStill(() => Send(@"C:\a.pptx"));
        AssertNotStarted(Assert.Single(Told()));
        Assert.Equal([@"C:\a.pptx"], Files);
        Assert.False((bool)Field("attachedForFiles").GetValue(null)!);
    }

    [Fact]
    public void PowerPointGone_WhileNobodyWaits_IsNotTriedForEver()
    {
        Queue(@"C:\a.pptx");
        _opened = PowerPoint.NotAvailableText;
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Empty(Files);
    }

    // PowerPoint is not asked, attached or started: the gate holds it for "not responding" for the next 2 s.
    private static void WhilePowerPointStandsStill(Action action)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            PowerPointGate.NoteNotResponding("a test");
            try { action(); }
            catch (Exception ex) { failed = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failed != null) throw new InvalidOperationException("on the STA thread", failed);
    }

    [Theory]
    [InlineData(true, true, 2)]
    [InlineData(true, false, 2)]
    [InlineData(false, false, 1)] // (attached for this sending already)
    public void PowerPointGone_IsAttachedOnceAtASending_AndTheFileOpenedInIt(bool wasAttached, bool comesBack, int tries)
    {
        int attached = 0, tried = 0;
        void Count(string line) { if (line.Contains("attach to PowerPoint", StringComparison.Ordinal)) attached++; }
        Queue(@"C:\a.pptx");
        Field("attachedForFiles").SetValue(null, wasAttached);
        Field("openFile").SetValue(null, (Func<string, string>)(_ => ++tried == 1 || !comesBack ? PowerPoint.NotAvailableText : ""));
        PowerPointGate.Trace += Count;
        try { WhilePowerPointStandsStill(() => Assert.False(gfFileHelpers.OpenPowerpointFileNow(@"C:\a.pptx"))); }
        finally { PowerPointGate.Trace -= Count; }
        Assert.Equal((1, tries), (attached, tried));
        Assert.Equal(comesBack ? 0 : 1, Files.Count); // (left for the next sending)
    }

    [Fact]
    public void ARowThatIsNotRun_IsTold_ThoughTheShowBeforeItIsStillOnTop()
    {
        var window = typeof(PowerPoint).GetField("currentSlideShowWindow", BindingFlags.Instance | BindingFlags.NonPublic)!;
        WhilePowerPointStandsStill(() =>
        {
            var before = new NativeWindow(); // (never shown)
            before.CreateHandle(new CreateParams { ExStyle = 0x8 /* WS_EX_TOPMOST */, Style = unchecked((int)0x80000000) /* WS_POPUP */ });
            window.SetValue(Gf.LivePP, before.Handle);
            Assert.True(PowerPoint.IsTopMostWindow(before.Handle));
            try
            {
                for (int n = 0; n < 2; n++)
                {
                    Send(@"C:\a.pptx");
                    AssertNotStarted(Assert.Single(Told()));
                }
            }
            finally
            {
                window.SetValue(Gf.LivePP, IntPtr.Zero);
                before.DestroyHandle();
            }
        });
    }

    // A dual monitor show runs an item twice at one sending; the report waits until both runs are done.
    private void SendInOneTurn(params string[] paths)
    {
        object report = typeof(Gf).GetField("raiseReport", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        report.GetType().GetField("PostedAtUtc")!.SetValue(report, DateTime.UtcNow);
        foreach (string path in paths) Send(path);
        typeof(Gf).GetMethod("ReportPendingSlideShowRaiseError", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
    }

    [Fact]
    public void TheSecondRunOfOneSending_DoesNotTryTheFileAgain_AndOneNoticeTellsIt()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        SendInOneTurn(@"C:\a.pptx", @"C:\a.pptx");
        Assert.Equal([@"C:\a.pptx"], _tried);
        Assert.Equal([NotOpened("a.pptx")], Told());
    }

    [Fact]
    public void AnotherRowBeforeTheReport_IsTriedItself()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx", @"C:\c.pptx");
        SendInOneTurn(@"C:\a.pptx", @"C:\b.pptx");
        Assert.Equal([@"C:\a.pptx", @"C:\b.pptx"], _tried);
        Assert.Equal([NotOpened("a.pptx"), NotOpened("b.pptx")], Told());
    }

    [Fact]
    public void AMissingFileWhoseCopyDoesNotStart_IsNotToldAgain()
    {
        Queue(@"C:\a.pptx");
        Gf.FirstMissingFileReport(@"C:\a.pptx");
        _opened = "";
        SendInOneTurn(@"C:\a.pptx", @"C:\a.pptx");
        Assert.Empty(Told());
    }

    [Fact]
    public void ASentFileThatOpensAsTheLast_BringsTheListsNotice()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Empty(Told());
        _opened = "";
        gfFileHelpers.OpenPowerpointFileNow(@"C:\b.pptx");
        Assert.Equal([NotOpened("a.pptx")], Told());
    }

    [Fact]
    public void AMissingFile_IsToldOnce()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        Assert.True(Gf.FirstMissingFileReport(@"C:\b.pptx")); // (told as not found when its row was loaded)
        Send(@"C:\b.pptx");
        Assert.Empty(Told());
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Equal([NotOpened("a.pptx")], Told());
    }

    [Fact]
    public void ADeckOfAnotherList_IsOpenedWhenItIsAboutToRun()
    {
        Queue(@"C:\a.pptx");
        gfFileHelpers.AddPowerpointFile(@"c:\A.pptx"); // (there already)
        gfFileHelpers.AddPowerpointFile(@"C:\not in the list.pptx");
        Assert.Equal([@"C:\a.pptx", @"C:\not in the list.pptx"], Files);
        gfFileHelpers.OpenPowerpointFileNow(@"C:\not in the list.pptx");
        Assert.Equal([@"C:\a.pptx"], Files);
    }

    [Fact]
    public void ARowWhoseFileIsOpen_IsLookedAtAgain_ItsCopyMayBeGone()
    {
        Queue();
        Gf.PowerpointList.Add(@"C:\a.pptx", "Presentation1");
        gfFileHelpers.OpenPowerpointFileNow(@"C:\A.pptx");
        Assert.False(Gf.FirstPreloadFailureReport(@"C:\a.pptx")); // tried (and told: there is no PowerPoint here)
        Gf.PowerpointList.Clear();
    }

    [Fact]
    public void AFileThatTookTooLong_IsPassedOver_ButOpensWithItsRow()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        gfFileHelpers.LeaveForItsRow(@"C:\a.pptx");
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Equal([@"C:\a.pptx"], Files);
        Assert.False(gfFileHelpers.HasPowerpointFilesToOpen);
        gfFileHelpers.OpenPowerpointFileNow(@"C:\a.pptx");
        Assert.Empty(Files);
    }

    [Fact]
    public void TheLastFileTookTooLong_TheOnesThatDidNotOpenAreTold()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Equal(1, FailuresToTell);
        gfFileHelpers.LeaveForItsRow(@"C:\b.pptx");
        Assert.Equal(0, FailuresToTell);
    }

    // PowerPoint is only asked whether it answers (with none running it is not started). On an STA thread, as the gate wants.
    [Fact]
    public void AShowThatStartsRightAfterPowerPointCameBack_AsksIt()
    {
        bool askedTooSoon = true, atOnce = true;
        var thread = new Thread(() =>
        {
            PowerPointGate.NoteNotResponding("a test");
            Queue(@"C:\a.pptx");
            askedTooSoon = !PowerPointGate.NotResponding;
            PowerPointGate.AskAtOnce();
            Queue(@"C:\a.pptx");
            atOnce = !PowerPointGate.NotResponding;
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.False(askedTooSoon);
        Assert.True(atOnce);
    }

    [Fact]
    public void TheFilesThatDidNotOpen_AreToldWithTheLastOne_AndOnceInAShow()
    {
        Queue(@"C:\a.pptx", @"C:\b.pptx");
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Equal(1, FailuresToTell); // not yet: another file is still to be tried
        gfFileHelpers.OpenNextPowerpointFile();
        Assert.Equal(0, FailuresToTell);
        Assert.False(Gf.FirstPreloadFailureReport(@"C:\a.pptx")); // told: not again in this show
        Assert.False(Gf.FirstPreloadFailureReport(@"C:\b.pptx"));
    }
}
