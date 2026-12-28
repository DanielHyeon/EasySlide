using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Axicultus.Global;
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

    // No PowerPoint is attached in a test: an opening that is tried fails at once, without starting one.
    private static void Queue(params string[] decks)
    {
        Assert.Null(Gf.LivePP.prePowerPointApp);
        Gf.TotalWorshipListItems = decks.Length;
        for (int i = 0; i < decks.Length; i++) (Gf.WorshipSongs[i + 1].Type, Gf.WorshipSongs[i + 1].IdString) = ("P", "P" + decks[i]);
        gfFileHelpers.QueuePowerpointFiles();
        Field("attachedForFiles").SetValue(null, true); // (attaching would start PowerPoint)
    }

    public PowerPointShowFilesTests() => Gf.ResetPowerPointShowState();

    private static FieldInfo Field(string name) => typeof(gfFileHelpers).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!;
    private static List<string> Files => (List<string>)Field("filesToOpen").GetValue(null)!;
    private static int FailuresToTell => (int)Field("failedFileCount").GetValue(null)!;

    public void Dispose()
    {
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
        Assert.Equal(1, FailuresToTell); // not yet: the others are still to be tried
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
