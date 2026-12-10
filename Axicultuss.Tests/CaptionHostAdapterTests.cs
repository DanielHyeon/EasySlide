#nullable enable
using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus.Captions;
using Axicultus.Module;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Tests;

// Alone, never beside another test: these set Gf statics and an environment variable, and read lyrics while
// LyricsProcessingTests swaps the shared text boxes (Gf.tbWorkspace, tbTempSpace).
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CaptionHostGlobals
{
    public const string Name = "Caption host globals";
}

/// <summary>a047 Phase 1: the app's output state read for the caption tab, and the host that offers it (no main form).</summary>
[Collection(CaptionHostGlobals.Name)]
public class CaptionHostAdapterTests
{
    // ---- the state read (design 2.2) ----

    [Fact]
    public void TheShowWindowsItemIsReadWhileTheShowRunsElseTheOutputColumns() => Sta(() =>
    {
        var output = Song("D", "1", 1, (["output"], []));
        var live = Song("D", "2", 1, (["live"], []));
        var off = CaptionOutputState.Read(new(output, live, false, false, false, 0, false));
        Assert.Equal("D1", off.Item!.Id);
        Assert.Equal("output", off.Text);
        var on = CaptionOutputState.Read(new(output, live, true, false, false, 0, false));
        Assert.Equal("D2", on.Item!.Id);
        Assert.Equal("live", on.Text);
    });

    [Theory]
    [InlineData("D", CaptionItemKind.Text)]
    [InlineData("B", CaptionItemKind.Text)]
    [InlineData("T", CaptionItemKind.Text)]
    [InlineData("I", CaptionItemKind.Text)]
    [InlineData("W", CaptionItemKind.Text)]
    [InlineData("M", CaptionItemKind.Media)]
    [InlineData("G", CaptionItemKind.None)]
    public void EachTypeHasItsKind(string type, CaptionItemKind kind) => Sta(() =>
    {
        var item = Song(type, "9", 1, (["words"], []));
        var state = CaptionOutputState.Read(new(item, new(), false, false, false, 0, false));
        Assert.Equal(new CaptionItem(type + "9", "title 9", kind), state.Item);
        // only text has pages and a text
        Assert.Equal(kind == CaptionItemKind.Text ? "words" : "", state.Text);
        Assert.Equal(kind == CaptionItemKind.Text ? 1 : 0, state.Pages.Count);
    });

    [Fact]
    public void AnEmptyOutputIsNoItem() => Sta(() =>
    {
        var state = CaptionOutputState.Read(new(new(), new(), false, false, false, 0, false));
        Assert.Null(state.Item);
        Assert.Equal("", state.Text);
        Assert.Empty(state.Pages);
        Assert.Same(CaptionLiveSnapshot.Off, state.Live);
    });

    [Fact]
    public void ADeckIsItsFileAndSlide() => Sta(() =>
    {
        var deck = Deck(@"C:\decks\hymn.pptx", 3);
        var off = CaptionOutputState.Read(new(deck, new(), false, false, false, 0, false));
        Assert.Equal(new CaptionItem(@"PC:\decks\hymn.pptx", "hymn", CaptionItemKind.PowerPoint, @"C:\decks\hymn.pptx", 3), off.Item);
        Assert.Equal("", off.Text);
        Assert.Empty(off.Pages);
        Assert.Equal(CaptionLiveSnapshot.Off, off.Live);
        var on = CaptionOutputState.Read(new(new(), deck, true, false, false, 0, false));
        Assert.Equal(new CaptionLiveSnapshot(CaptionLiveState.Active, @"C:\decks\hymn.pptx", 3), on.Live);
    });

    [Fact]
    public void TheTextAndPagesOfASongWithTwoRegions() => Sta(() =>
    {
        var song = Song("D", "7", 2, (["one a", "one b"], []), (["two a"], ["two b"]), (["three"], []));
        var state = CaptionOutputState.Read(new(song, new(), false, false, false, 0, false));
        Assert.Equal("two a\n\ntwo b", state.Text);
        Assert.Equal([0, 1, 2], state.Pages.Select(page => page.Index));
        Assert.Equal(["1/3", "2/3", "3/3"], state.Pages.Select(page => page.Position));
        Assert.Equal(["one a\none b", "two a\n\ntwo b", "three"], state.Pages.Select(page => page.Text));
        Assert.Equal([false, true, false], state.Pages.Select(page => page.IsCurrent));
        // a page beyond the song: no text, no page marked
        song.CurSlide = 9;
        var beyond = CaptionOutputState.Read(new(song, new(), false, false, false, 0, false));
        Assert.Equal("", beyond.Text);
        Assert.DoesNotContain(beyond.Pages, page => page.IsCurrent);
    });

    [Fact]
    public void ReadingLeavesTheItemAsItWas() => Sta(() =>
    {
        var song = Song("D", "7", 9, (["one"], ["un"]), (["two"], []));
        // values Gf.BuildLyricsSlideTexts would put right (CurSlide to the last page, FolderNo to 1, Slide[i, 5..7])
        song.FolderNo = 0;
        for (int n = 1; n <= 2; n++) (song.Slide[n, 5], song.Slide[n, 6], song.Slide[n, 7]) = (-5, -6, -7);
        var slide = song.Slide.Cast<int>().ToArray();
        var rows = Rows(song);
        var state = CaptionOutputState.Read(new(song, new(), false, false, false, 0, false));
        Assert.Equal(2, state.Pages.Count);
        Assert.Equal(slide, song.Slide.Cast<int>());
        Assert.Equal(rows, Rows(song));
        Assert.Equal((9, 0, 2, "D", "7", "title 7"), (song.CurSlide, song.FolderNo, song.TotalSlides, song.Type, song.ItemID, song.Title));
    });

    [Theory]
    [InlineData(false, false, false, CaptionLiveState.Off)]
    [InlineData(false, true, true, CaptionLiveState.Off)]
    [InlineData(true, false, false, CaptionLiveState.Active)]
    [InlineData(true, true, false, CaptionLiveState.Hidden)] // black (F9)
    [InlineData(true, false, true, CaptionLiveState.Hidden)] // clear: as Axicultus's LiveSessionService.ClearOutput
    [InlineData(true, true, true, CaptionLiveState.Hidden)]
    public void BlackAndClearAreHiddenNeverStandby(bool running, bool black, bool clear, CaptionLiveState expected) => Sta(() =>
    {
        var song = Song("D", "1", 1, (["words"], []));
        var state = CaptionOutputState.Read(new(song, song, running, black, clear, 0, false));
        Assert.Equal(expected, state.Live.State);
    });

    // 2e.1: the app lays an item out again in place (same Slide array, rows added again, another sequence).
    [Fact]
    public void ALayoutMadeAgainInPlaceIsReadAgain() => Sta(() =>
    {
        var song = Song("D", "7", 1, (["one"], []), (["two"], ["deux"]));
        var app = new CaptionAppState(song, new(), false, false, false, 0, false);
        var first = CaptionOutputState.Read(app);
        Assert.Equal("two\n\ndeux", first.Pages[1].Text);
        (song.Slide[2, 3], song.Slide[2, 4]) = (-1, -1); // region 2 turned off
        var second = CaptionOutputState.Read(app, first);
        Assert.Equal("two", second.Pages[1].Text);
        var rows = song.LyricsAndNotationsList.Items;
        string[] texts = [.. rows.Cast<ListViewItem>().Select(row => row.SubItems[2].Text.ToUpperInvariant())];
        rows.Clear();
        foreach (string text in texts) rows.Add(new ListViewItem(["", "", text, ""]));
        var third = CaptionOutputState.Read(app, second);
        Assert.Equal("TWO", third.Pages[1].Text);
        song.SongSequence = "2 1";
        var fourth = CaptionOutputState.Read(app, third);
        Assert.NotSame(third, fourth);
        // nothing changed: the same state, nothing allocated
        Assert.Same(fourth, CaptionOutputState.Read(app, fourth));
        long before = GC.GetAllocatedBytesForCurrentThread();
        var again = CaptionOutputState.Read(app, fourth);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Same(fourth, again);
        Assert.Equal(0, allocated);
    });

    // 2e.2: (Format.ShowLyrics, or the default when the item uses it, + Gf.Show.LyricsOffset) % 3, as gfDisplay draws it.
    [Theory]
    [InlineData(true, 0, 0, 0, "two a")]
    [InlineData(true, 1, 0, 0, "two b")]
    [InlineData(true, 2, 0, 0, "two a\n\ntwo b")]
    [InlineData(true, 2, 0, 1, "two a")]
    [InlineData(true, 1, 0, 2, "two a")]
    [InlineData(false, 2, 1, 0, "two b")]
    [InlineData(false, 0, 2, 2, "two b")]
    public void TheRegionsAreTheOnesTheScreenShows(bool useDefault, int defaultRegions, int itemRegions, int runningRegions, string expected) => Sta(() =>
    {
        var song = Song("D", "7", 1, (["two a"], ["two b"]));
        (song.UseDefaultFormat, song.Format.ShowLyrics) = (useDefault, itemRegions);
        var app = new CaptionAppState(song, song, true, false, false, 0, false, defaultRegions, runningRegions);
        var state = CaptionOutputState.Read(app);
        Assert.Equal(expected, state.Text);
        Assert.NotSame(state, CaptionOutputState.Read(app with { ShowRunningShowLyrics = runningRegions + 1 }, state));
    });

    // 2e.9: the show window shows its default background for a deck whose slide show did not start or has ended.
    [Theory]
    [InlineData((int)Gf.LivePowerPointRun.None, false, CaptionLiveState.Active, true)] // (not run yet in this load)
    [InlineData((int)Gf.LivePowerPointRun.Started, false, CaptionLiveState.Active, true)]
    [InlineData((int)Gf.LivePowerPointRun.Started, true, CaptionLiveState.Hidden, false)] // ended
    [InlineData((int)Gf.LivePowerPointRun.NotStarted, false, CaptionLiveState.Hidden, false)]
    [InlineData((int)Gf.LivePowerPointRun.NotStarted, true, CaptionLiveState.Hidden, false)]
    public void ADeckWhoseSlideShowIsNotRunningIsNotOnAir(int runState, bool lost, CaptionLiveState expected, bool followed) => Sta(() =>
    {
        var (deck, run) = (Deck(@"C:\decks\hymn.pptx", 2), (Gf.LivePowerPointRun)runState);
        var app = new CaptionAppState(new(), deck, true, false, false, 0, false, PowerPointRun: run, PowerPointShowLost: lost);
        var state = CaptionOutputState.Read(app);
        Assert.Equal(new CaptionLiveSnapshot(expected, followed ? @"C:\decks\hymn.pptx" : null, followed ? 2 : 0), state.Live);
        // a song is drawn by the show window whatever the run state of an earlier deck
        var song = Song("D", "1", 1, (["words"], []));
        Assert.Equal(CaptionLiveState.Active, CaptionOutputState.Read(app with { Live = song }).Live.State);
        var changed = followed ? app with { PowerPointRun = Gf.LivePowerPointRun.NotStarted }
            : app with { PowerPointRun = Gf.LivePowerPointRun.Started, PowerPointShowLost = false };
        Assert.NotEqual(state.Live, CaptionOutputState.Read(changed, state).Live);
    });

    // 2e.10: one space between a verse's number and its words (GetSlideContents leaves none); other texts as it reads them.
    [Fact]
    public void AVerseNumberIsFollowedByOneSpace() => Sta(() =>
    {
        var bible = Song("B", "43 1:1", 1, (["1\u0098태초에 말씀이 계시니라", "2\u0098 For God"], []));
        Assert.Equal("1 태초에 말씀이 계시니라\n2 For God", CaptionOutputState.Read(new(bible, new(), false, false, false, 0, false)).Text);
        var song = Song("D", "1", 1, (["가----나 다", "  끝  "], ["둘째"]));
        string expected = string.Join("\n\n", Gf.GetSlideContents(song, 1, 0, Control.DefaultFont, false).Trim(), Gf.GetSlideContents(song, 1, 1, Control.DefaultFont, false).Trim());
        Assert.Equal(expected, CaptionOutputState.Read(new(song, new(), false, false, false, 0, false)).Text);
    });

    [Fact]
    public void TheAppsStateIsReadFromItsStatics() => Sta(() =>
    {
        var kept = (Gf.Show.Running, Gf.Show.Black, Gf.Show.Clear, Gf.PowerPointRuns.LiveLoadSerial, Gf.Flow.AdvanceNextItem,
            Gf.ListFormat.ShowLyrics, Gf.Show.LyricsOffset, Gf.PowerPointRuns.LiveRun, Gf.Paths.MainDbFile);
        try
        {
            (Gf.Show.Running, Gf.Show.Black, Gf.Show.Clear, Gf.PowerPointRuns.LiveLoadSerial, Gf.Flow.AdvanceNextItem) = (true, true, true, 41, true);
            (Gf.ListFormat.ShowLyrics, Gf.Show.LyricsOffset, Gf.PowerPointRuns.LiveRun, Gf.Paths.MainDbFile) = (1, 2, Gf.LivePowerPointRun.NotStarted, @"C:\songs\test.db");
            Assert.Equal(new CaptionAppState(Gf.OutputItem, Gf.LiveItem, true, true, true, 41, true, 1, 2, Gf.LivePowerPointRun.NotStarted, false), CaptionAppState.Now());
            Assert.Equal(@"C:\songs\test.db", new CaptionSongDatabase().DatabasePath);
        }
        finally
        {
            (Gf.Show.Running, Gf.Show.Black, Gf.Show.Clear, Gf.PowerPointRuns.LiveLoadSerial, Gf.Flow.AdvanceNextItem) =
                (kept.Item1, kept.Item2, kept.Item3, kept.Item4, kept.Item5);
            (Gf.ListFormat.ShowLyrics, Gf.Show.LyricsOffset, Gf.PowerPointRuns.LiveRun, Gf.Paths.MainDbFile) = (kept.Item6, kept.Item7, kept.Item8, kept.Item9);
        }
    });

    // ---- the polling host ----

    [Fact]
    public void EveryTurnOfADeckIsAnOutputChangeAndLiveFollowsTheShow() => Sta(() =>
    {
        var deck = Deck(@"C:\decks\hymn.pptx", 1);
        var app = new FakeApp { Output = deck };
        using var host = Host(app, out var commands, out var told, out var lives);
        Assert.Null(host.OutputPanel);
        host.Poll();
        Assert.Empty(told);
        deck.CurSlide = 2;
        host.Poll();
        Assert.Equal([CaptionHostChange.Output], told);
        Assert.Equal(2, host.OutputItem!.PptSlide);
        Assert.Empty(lives);
        told.Clear();
        (app.Live, app.Running) = (deck, true);
        host.Poll();
        Assert.Empty(told); // the same deck at the same slide
        Assert.Equal([new CaptionLiveSnapshot(CaptionLiveState.Active, @"C:\decks\hymn.pptx", 2)], lives);
        Assert.Same(lives[0], host.Live.Current);
        deck.CurSlide = 3;
        host.Poll();
        Assert.Equal([CaptionHostChange.Output], told);
        Assert.Equal(3, lives[^1].PptSlideNumber);
        Assert.Empty(commands.Errors);
    });

    [Fact]
    public void NothingIsToldWhileNothingChanges() => Sta(() =>
    {
        var song = Song("D", "1", 2, (["one"], []), (["two"], []));
        var app = new FakeApp { Output = song, Live = song, Running = true };
        using var host = Host(app, out var commands, out var told, out var lives, Row("D1", "one"));
        var live = host.Live.Current;
        var picked = host.Picked;
        for (int n = 0; n < 50; n++) host.Poll();
        Assert.Empty(told);
        Assert.Empty(lives);
        Assert.Same(live, host.Live.Current);
        Assert.Same(picked, host.Picked);
        song.CurSlide = 1;
        host.Poll();
        Assert.Equal([CaptionHostChange.Output, CaptionHostChange.OutputPages], told);
        Assert.Equal("one", host.OutputText);
        Assert.True(host.OutputPages[0].IsCurrent);
        commands.Plan = "evening";
        host.Poll();
        Assert.Equal(CaptionHostChange.Plan, told[^1]);
        Assert.Equal("evening", host.PlanName);
    });

    // 2e.8: the live output is read at the call (one object while it is the same); its change is told by the poll.
    [Fact]
    public void TheLiveOutputIsReadAtTheCall() => Sta(() =>
    {
        var song = Song("D", "1", 1, (["one"], []));
        var app = new FakeApp { Output = song, Live = song, Running = true };
        using var host = Host(app, out _, out _, out var lives);
        var on = host.Live.Current;
        Assert.Equal(CaptionLiveState.Active, on.State);
        app.Running = false;
        var off = host.Live.Current;
        Assert.Equal(CaptionLiveState.Off, off.State);
        Assert.Same(off, host.Live.Current);
        Assert.Empty(lives);
        host.Poll();
        Assert.Equal([off], lives);
        host.Poll();
        Assert.Single(lives);
    });

    [Fact]
    public void ThePickedRowIsOneObjectPerRow() => Sta(() =>
    {
        var app = new FakeApp();
        var row = new object();
        using var host = Host(app, out var commands, out var told, out _, new CaptionRow(row, "D1", "one"));
        var first = host.Picked;
        Assert.Equal(new CaptionItem("D1", "one", CaptionItemKind.Text), first);
        Assert.Same(first, host.Picked);
        // 2e.6: the same row moved or renamed is the same pick
        commands.Picked = new CaptionRow(row, "D1", "one (renamed)");
        Assert.Same(first, host.Picked);
        host.Poll();
        Assert.Empty(told);
        // another row of the same item is another pick
        commands.Picked = new CaptionRow(new object(), "D1", "one");
        Assert.NotSame(first, host.Picked);
        host.Poll();
        Assert.Equal([CaptionHostChange.Picked], told);
        commands.Picked = Row(@"PC:\decks\hymn.pptx", "hymn");
        Assert.Equal(new CaptionItem(@"PC:\decks\hymn.pptx", "hymn", CaptionItemKind.PowerPoint, @"C:\decks\hymn.pptx"), host.Picked);
        commands.Picked = Row(@"MC:\clips\intro.mp4", "intro");
        Assert.Equal(CaptionItemKind.Media, host.Picked!.Kind);
        commands.Picked = null;
        Assert.Null(host.Picked);
    });

    [Fact]
    public void APickIsNotSentWhileTheShowRunsNorForMedia() => Sta(() =>
    {
        var app = new FakeApp();
        using var host = Host(app, out var commands, out _, out _, Row("D1", "one"));
        Assert.True(host.CanSendPicked);
        app.Running = true;
        Assert.False(host.CanSendPicked);
        var refused = host.SendPickedAsync();
        Assert.IsType<InvalidOperationException>(refused.Exception!.InnerException);
        Assert.Equal(0, commands.Sends);
        app.Running = false;
        // code review: the preview holds something else (a song opened after the pick): the tab never reloads the preview
        commands.InPreview = false;
        Assert.False(host.CanSendPicked);
        Assert.Empty(commands.Errors);
        commands.InPreview = true;
        Assert.True(host.CanSendPicked);
        commands.Picked = Row(@"MC:\clips\intro.mp4", "intro");
        Assert.False(host.CanSendPicked);
        commands.Picked = null;
        Assert.False(host.CanSendPicked);
    });

    [Fact]
    public void SendingEndsWithTheRowInTheOutputColumnOrFailsWithTheCause() => Sta(() =>
    {
        var app = new FakeApp();
        using var host = Host(app, out var commands, out var told, out _, Row("D2", "two"));
        bool sendingSeen = false;
        commands.Send = () =>
        {
            sendingSeen = !host.PickedSending.IsCompleted && !host.CanSendPicked;
            app.Output = Song("D", "2", 1, (["two"], []));
        };
        var sent = host.SendPickedAsync();
        Assert.True(sent.IsCompletedSuccessfully);
        Assert.True(sendingSeen);
        Assert.True(host.PickedSending.IsCompleted);
        // read at the call, not from the last poll
        Assert.Equal("D2", host.OutputItem!.Id);
        Assert.Equal("two", host.OutputText);
        Assert.Empty(told);
        host.Poll();
        Assert.Equal([CaptionHostChange.Output, CaptionHostChange.OutputPages], told);

        var cause = new InvalidOperationException("no preview");
        commands.Send = () => throw cause;
        var failed = host.SendPickedAsync();
        Assert.Same(cause, failed.Exception!.InnerException);
        Assert.True(host.PickedSending.IsCompleted);
        Assert.True(host.CanSendPicked);
    });

    [Fact]
    public void StepsAndPagesGoToTheMainForm() => Sta(() =>
    {
        var song = Song("D", "1", 1, (["one"], []), (["two"], []), (["three"], []));
        var app = new FakeApp { Output = song };
        using var host = Host(app, out var commands, out _, out _);
        Assert.True(host.CanStepOutput(1));
        Assert.False(host.CanStepOutput(-1));
        song.CurSlide = 3;
        Assert.False(host.CanStepOutput(1));
        Assert.True(host.CanStepOutput(-1));
        // 2e.7: "advance to the next item" steps on only to an item there is
        app.Advance = true;
        Assert.False(host.CanStepOutput(1));
        commands.Beside = direction => direction > 0;
        Assert.True(host.CanStepOutput(1));
        song.CurSlide = 1;
        Assert.False(host.CanStepOutput(-1));
        // a deck the main form has no slides of yet: MoveToSlide takes the show window's run first
        app.Output = Deck(@"C:\decks\hymn.pptx", 1);
        app.Output.TotalSlides = 0;
        (app.Advance, commands.Beside) = (false, _ => false);
        Assert.True(host.CanStepOutput(1));
        app.Output = new();
        Assert.False(host.CanStepOutput(1));
        app.Output = song;
        Assert.True(host.StepOutputAsync(-1).IsCompletedSuccessfully);
        host.GoToOutputPage(1);
        host.GoToOutputPage(3); // no such page
        Assert.Equal([-1], commands.Steps);
        Assert.Equal([2], commands.Slides);
    });

    // review 1: the main form's page click and step act on the output column's item (Gf.OutputItem); the pages shown
    // are the show window's item while the show runs. A page is asked for only of the item it acts on.
    [Fact]
    public void APageIsAskedForOnlyOfTheItemTheOutputColumnHolds() => Sta(() =>
    {
        var output = Song("D", "1", 3, (["one"], []), (["two"], []), (["three"], []));
        var live = Song("D", "2", 1, (["a"], []), (["b"], []), (["c"], []), (["d"], []), (["e"], []), (["f"], []));
        var app = new FakeApp { Output = output, Live = live, Running = true };
        using var host = Host(app, out var commands, out _, out _);
        Assert.Equal(6, host.OutputPages.Count); // the show window's song
        host.GoToOutputPage(4); // page 5: the output column's song has 3
        host.GoToOutputPage(1); // a page of the show window's song, not of the output column's
        Assert.Empty(commands.Slides);
        // the step is the output column's own: at its last slide, whatever the show window shows
        Assert.False(host.CanStepOutput(1));
        Assert.True(host.CanStepOutput(-1));
        // the same item in both (the show window's copy of it): the page is one of the output column's
        var copy = Song("D", "1", 1, (["one"], []), (["two"], []), (["three"], []));
        app.Live = copy;
        host.GoToOutputPage(2);
        host.GoToOutputPage(3); // no such page
        Assert.Equal([3], commands.Slides);
        // not running: the output column's own pages
        (app.Running, app.Live) = (false, live);
        host.GoToOutputPage(0);
        Assert.Equal([3, 1], commands.Slides);
    });

    // review 2: not while the main form loads or sends an item itself (its load may pump messages).
    [Fact]
    public void APickIsNotSentWhileTheMainFormLoadsAnItem() => Sta(() =>
    {
        var app = new FakeApp();
        using var host = Host(app, out var commands, out _, out _, Row("D1", "one"));
        commands.Loading = true;
        Assert.False(host.CanSendPicked);
        Assert.IsType<InvalidOperationException>(host.SendPickedAsync().Exception!.InnerException);
        Assert.Equal(0, commands.Sends);
        commands.Loading = false;
        Assert.True(host.CanSendPicked);
    });

    // review 3: as FrmMain.MoveToSlide and MoveToSlideOutputItem would move the output column, branch by branch.
    [Theory]
    [InlineData("D", 2, 3, false, false, GapType.None, 1, false, true)]       // within the item
    [InlineData("D", 3, 3, false, false, GapType.Black, 1, true, false)]      // at its end, no advance (MoveToSlide's own check)
    [InlineData("D", 3, 3, true, false, GapType.None, 1, true, true)]         // on to the next item
    [InlineData("D", 3, 3, true, false, GapType.None, 1, false, false)]       // the last item, no gap
    [InlineData("D", 3, 3, true, false, GapType.Black, 1, false, true)]       // the last item: the closing gap
    [InlineData("D", 3, 3, true, true, GapType.Default, 1, false, true)]
    [InlineData("P", 3, 3, true, true, GapType.Black, 1, false, false)]       // a running deck at its end: PowerPoint, no gap
    [InlineData("P", 3, 3, true, false, GapType.Black, 1, false, true)]
    [InlineData("G", 1, 1, true, false, GapType.Black, 1, true, true)]        // a gap: on to the next item
    [InlineData("D", 1, 3, false, false, GapType.None, -1, true, false)]      // at the start, no advance
    [InlineData("D", 2, 3, false, false, GapType.None, -1, false, true)]
    [InlineData("G", 1, 1, true, false, GapType.Black, -1, false, true)]      // back from a gap: the item reloaded
    [InlineData("G", 1, 1, false, false, GapType.Black, -1, false, false)]
    [InlineData("D", 1, 3, true, false, GapType.None, -1, true, true)]        // back to the previous item
    [InlineData("D", 1, 3, true, false, GapType.Black, -1, false, false)]     // the first item
    [InlineData("P", 1, 0, false, true, GapType.None, 1, false, true)]        // a deck with no slides yet: MoveToSlide takes the show's
    [InlineData("P", 1, 0, false, true, GapType.None, -1, false, true)]
    public void AStepIsWhatTheMainFormWouldDo(string type, int at, int total, bool advance, bool running, GapType gap, int direction, bool itemBeside, bool expected) => Sta(() =>
    {
        var item = new SongSettings { Type = type, ItemID = "1", CurSlide = at, TotalSlides = total };
        var app = new CaptionAppState(item, item, running, false, false, 0, advance, GapItemOption: gap);
        var asked = new List<int>();
        Assert.Equal(expected, CaptionOutputState.CanStep(app, direction, d => { asked.Add(d); return itemBeside; }));
        Assert.All(asked, d => Assert.Equal(direction, d));
    });

    // review 4: an item not read before its values were: hidden while the show runs, off otherwise.
    [Theory]
    [InlineData(true, CaptionLiveState.Hidden)]
    [InlineData(false, CaptionLiveState.Off)]
    public void AnItemNotReadAtAllIsHiddenWhileTheShowRuns(bool running, CaptionLiveState expected) => Sta(() =>
    {
        var song = Song("D", "1", 1, (["one"], []));
        (song.UseDefaultFormat, song.Format) = (false, null!); // (its regions cannot be read)
        var errors = new List<Exception>();
        var state = CaptionOutputState.Read(new(song, song, running, false, false, 0, false), null, errors.Add);
        Assert.Single(errors);
        Assert.Null(state.Item);
        Assert.Equal(new CaptionLiveSnapshot(expected, null, 0), state.Live);
    });

    // review 6: a failure is written once per action and source while it repeats: per listener, per check.
    [Fact]
    public void AFailureIsWrittenOncePerSourceWhileItRepeats() => Sta(() =>
    {
        var song = Song("D", "1", 1, (["one"], []), (["two"], []));
        var app = new FakeApp { Output = song, Advance = true };
        using var host = Host(app, out var commands, out _, out _);
        host.Changed += (_, _) => throw new InvalidOperationException("first");
        host.Changed += (_, _) => throw new ArgumentException("second");
        commands.Beside = _ => throw new InvalidOperationException("beside");
        for (int n = 0; n < 4; n++)
        {
            song.CurSlide = n % 2 + 1;
            host.Poll();
            Assert.False(host.CanStepOutput(song.CurSlide == 2 ? 1 : -1)); // (at either end: the item beside is asked)
            Assert.True(host.CanSendPicked == false);
        }
        // the two listeners for Output and for OutputPages, and the check of the item beside
        Assert.Equal(["beside", "first", "first", "second", "second"], commands.Errors.Select(error => error.Message).Order(StringComparer.Ordinal));
    });

    // 2e.5: an item that cannot be read is no item (never the last item's caption), until it can be read again.
    [Fact]
    public void AnItemThatCannotBeReadIsNoItem() => Sta(() =>
    {
        var song = Song("D", "1", 1, (["one"], []), (["two"], []));
        var app = new FakeApp { Output = song, Live = song, Running = true };
        using var host = Host(app, out var commands, out var told, out var lives);
        var broken = Song("D", "2", 1, (["half"], []));
        broken.LyricsAndNotationsList.Items[0].SubItems.Clear(); // (a row still being filled)
        app.Live = broken;
        host.Poll();
        host.Poll();
        Assert.Single(commands.Errors); // (a failure on every tick is written once)
        Assert.Null(host.OutputItem);
        Assert.Equal("", host.OutputText);
        Assert.Empty(host.OutputPages);
        Assert.Equal(new CaptionLiveSnapshot(CaptionLiveState.Active, null, 0), host.Live.Current); // the flags still read
        Assert.Equal([CaptionHostChange.Output, CaptionHostChange.OutputPages], told);
        app.Live = song;
        host.Poll();
        Assert.Equal("D1", host.OutputItem!.Id);
        Assert.Equal(CaptionHostChange.OutputPages, told[^1]);

        // the app's state not read at all: no item, and not on air
        told.Clear();
        app.Throws = new InvalidOperationException("the app");
        host.Poll();
        Assert.Null(host.OutputItem);
        Assert.Equal(CaptionLiveState.Hidden, host.Live.Current.State);
        Assert.Equal([CaptionHostChange.Output, CaptionHostChange.OutputPages], told);
        Assert.Equal(CaptionLiveState.Hidden, lives[^1].State);
        Assert.False(host.CanSendPicked);
        Assert.False(host.CanStepOutput(1));
        app.Throws = null;
        host.Poll();
        Assert.Equal("D1", host.OutputItem!.Id);
    });

    // 2e.3, 2e.4: each read and each listener on its own; a failure that repeats is written once per action.
    [Fact]
    public void AFailureStopsOnlyItsOwnPart() => Sta(() =>
    {
        var song = Song("D", "1", 1, (["one"], []), (["two"], []), (["three"], []));
        var app = new FakeApp { Output = song };
        using var host = Host(app, out var commands, out _, out _);
        var heard = new List<CaptionHostChange>();
        var heardLive = new List<CaptionLiveSnapshot>();
        var later = new WinFormsCaptionHost(commands, app.Read);
        using (later)
        {
            later.Changed += (_, _) => throw new InvalidOperationException("a listener");
            later.Changed += (_, change) => heard.Add(change);
            later.Live.Changed += (_, _) => throw new InvalidOperationException("a live listener");
            later.Live.Changed += (_, live) => heardLive.Add(live);
            commands.PlanFails = commands.PickedFails = true;
            for (int n = 0; n < 5; n++)
            {
                song.CurSlide = (n + 1) % 3 + 1;
                app.Running = n % 2 == 0;
                app.Live = song;
                later.Poll();
            }
            Assert.Equal(10, heard.Count); // Output and OutputPages on every tick
            Assert.Equal(5, heardLive.Count);
            // once each: the plan, the picked row, the listener for Output and for OutputPages, the live listener
            Assert.Equal(["a listener", "a listener", "a live listener", "the list", "the plan"],
                commands.Errors.Select(error => error.Message).Order(StringComparer.Ordinal));
        }

        // the main form's commands
        commands.Fails = new InvalidOperationException("a command");
        Assert.Same(commands.Fails, host.StepOutputAsync(1).Exception!.InnerException);
        int written = commands.Errors.Count;
        host.GoToOutputPage(1);
        Assert.Equal(written + 1, commands.Errors.Count);
        Assert.Null(host.Picked);
        host.Poll();
    });

    [Fact]
    public void TheTimerPollsUntilTheHostIsDisposed() => Sta(() =>
    {
        var song = Song("D", "1", 1, (["one"], []), (["two"], []));
        var app = new FakeApp { Output = song };
        var host = Host(app, out var commands, out var told, out _);
        song.CurSlide = 2;
        Pump(() => told.Count > 0, TimeSpan.FromSeconds(3));
        Assert.Equal([CaptionHostChange.Output, CaptionHostChange.OutputPages], told);
        host.Dispose();
        song.CurSlide = 1;
        Pump(() => false, TimeSpan.FromMilliseconds(700));
        Assert.Equal(2, told.Count);
        Assert.Empty(commands.Errors);
    });

    // ---- the storage folder (design 2.9, 2e.11) ----

    // review 5: the folder of the file the settings store resolved at start (its own rule: the environment, else %APPDATA%).
    [Fact]
    public void CaptionFilesLiveBesideTheSettingsFileTheAppResolved()
    {
        string root = Path.Combine(Path.GetTempPath(), "a047-folder-check"); // (only a name: a store made on it reads nothing)
        var store = new Axicultus.Util.JsonProfileStore(Path.Combine(root, "iso", "settings.json"), () => new());
        Assert.Equal(Path.Combine(root, "iso"), CaptionStorage.Folder(store));
        var relative = new Axicultus.Util.JsonProfileStore(Path.Combine("relative", "settings.json"), () => new());
        Assert.Equal(Path.GetFullPath("relative"), CaptionStorage.Folder(relative)); // (resolved when the store was made)
        Assert.False(Directory.Exists(root));
        // the app's own store, and the host takes it when it is made
        Assert.Equal(Path.GetDirectoryName(Axicultus.Util.RegUtil.Profile.FilePath), CaptionStorage.Folder());
        Assert.Equal(CaptionStorage.Folder(), StorageFolderOfAHostMade());
    }

    // ---- the song database (design 2.11) ----

    [Fact]
    public async Task SongsAreReadFromTheSongTableReadOnly()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(directory.FullName, "songs.db");
            using (var db = new SQLiteConnection(new SQLiteConnectionStringBuilder { DataSource = path, Pooling = false }.ConnectionString))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = """
                    create table SONG (SONGID integer primary key, TITLE_1 text, TITLE_2 text, LYRICS text, FOLDERNO integer, WRITER text);
                    insert into SONG (TITLE_1, TITLE_2, LYRICS, FOLDERNO) values ('주 하나님', 'How Great', '주 하나님 지으신 모든 세계', 3);
                    insert into SONG (TITLE_1) values ('deleted');
                    """;
                command.ExecuteNonQuery();
            }
            var written = File.GetLastWriteTimeUtc(path);
            ICaptionSongSource songs = new CaptionSongDatabase();
            Assert.Equal([new CaptionSong("주 하나님", "How Great", "주 하나님 지으신 모든 세계", 3), new CaptionSong("deleted", "", "", 0)],
                await songs.ReadAsync(path));
            Assert.Equal(written, File.GetLastWriteTimeUtc(path));
            string missing = Path.Combine(directory.FullName, "none.db");
            await Assert.ThrowsAnyAsync<Exception>(() => songs.ReadAsync(missing));
            Assert.False(File.Exists(missing)); // opened read-only: never made
            Assert.True(songs.IsBusy(new SQLiteException(SQLiteErrorCode.Busy, "busy")));
            Assert.True(songs.IsBusy(new SQLiteException(SQLiteErrorCode.Locked, "locked")));
            Assert.False(songs.IsBusy(new SQLiteException(SQLiteErrorCode.Corrupt, "corrupt")));
            Assert.False(songs.IsBusy(new IOException("other")));
            // review 7: the app's SQLite access opens it read-only and tells why it could not
            using (var readOnly = Axicultus.SQLite.DbController.OpenReadOnly(path))
            {
                using var write = readOnly.CreateCommand();
                write.CommandText = "delete from SONG";
                Assert.Equal(SQLiteErrorCode.ReadOnly, Assert.Throws<SQLiteException>(() => write.ExecuteNonQuery()).ResultCode);
            }
            Assert.ThrowsAny<SQLiteException>(() => Axicultus.SQLite.DbController.OpenReadOnly(missing));
            Assert.False(File.Exists(missing));
        }
        finally { directory.Delete(true); }
    }

    // ---- helpers ----

    private sealed class FakeApp
    {
        public SongSettings Output = new(), Live = new();
        public bool Running, Advance;
        public Exception? Throws;
        public CaptionAppState Read() => Throws is { } error ? throw error : new(Output, Live, Running, false, false, 0, Advance);
    }

    private sealed class FakeCommands : ICaptionCommands
    {
        public string Plan = "morning";
        public CaptionRow? Picked;
        public bool PlanFails, PickedFails;
        public Func<int, bool> Beside = _ => false;
        public Action? Send;
        public int Sends;
        public Exception? Fails;
        public readonly List<int> Steps = [], Slides = [];
        public readonly List<Exception> Errors = [];

        public bool Loading, InPreview = true;
        public bool IsLoadingAnItem => Loading;
        public bool PickedInPreview => InPreview;
        public string PlanName => PlanFails ? throw new InvalidOperationException("the plan") : Plan;
        public CaptionRow? PickedRow => PickedFails ? throw new InvalidOperationException("the list") : Picked;
        public bool HasItemBeside(int direction) => Beside(direction);
        public void StepOutput(int direction) { if (Fails != null) throw Fails; Steps.Add(direction); }
        public void ShowOutputSlide(int slide) { if (Fails != null) throw Fails; Slides.Add(slide); }
        public void SendPickedToOutput() { Sends++; Send?.Invoke(); }
        public void WriteError(string action, Exception error) => Errors.Add(error);
        public int CameraToggles, CameraStops;
        public void ToggleLiveCamera() => CameraToggles++;
        public void StopLiveCamera() => CameraStops++;
    }

    private static CaptionRow Row(string id, string title) => new(new object(), id, title);

    private static WinFormsCaptionHost Host(FakeApp app, out FakeCommands commands, out List<CaptionHostChange> told,
        out List<CaptionLiveSnapshot> lives, CaptionRow? picked = null)
    {
        commands = new FakeCommands { Picked = picked };
        var host = new WinFormsCaptionHost(commands, app.Read);
        var changes = told = [];
        var snapshots = lives = [];
        host.Changed += (_, change) => changes.Add(change);
        host.Live.Changed += (_, snapshot) => snapshots.Add(snapshot);
        return host;
    }

    // A song of pages, each with its region 1 and region 2 lines, laid out in the lyrics rows as LoadItem lays them.
    private static SongSettings Song(string type, string id, int at, params (string[] One, string[] Two)[] pages)
    {
        var song = new SongSettings
        {
            Type = type, ItemID = id, Title = "title " + id, CurSlide = at, TotalSlides = pages.Length, FolderNo = 1,
            CompleteLyrics = string.Join("\n", pages.SelectMany(page => page.One.Concat(page.Two))), Slide = new int[pages.Length + 1, 8],
        };
        song.Format.ShowLyrics = 2;
        for (int n = 1; n <= pages.Length; n++)
        {
            song.Slide[n, 0] = 1;
            (song.Slide[n, 1], song.Slide[n, 2]) = AddRows(song, pages[n - 1].One);
            (song.Slide[n, 3], song.Slide[n, 4]) = AddRows(song, pages[n - 1].Two);
        }
        return song;
    }

    private static (int First, int Last) AddRows(SongSettings song, string[] lines)
    {
        if (lines.Length == 0) return (-1, -1);
        var rows = song.LyricsAndNotationsList.Items;
        int first = rows.Count;
        foreach (string line in lines) rows.Add(new ListViewItem(["", "", line, ""]));
        return (first, rows.Count - 1);
    }

    private static SongSettings Deck(string path, int slide) => new()
    {
        Type = "P", ItemID = path, Path = path, Title = Path.GetFileNameWithoutExtension(path), CurSlide = slide, TotalSlides = 5,
    };

    private static string[] Rows(SongSettings song) =>
        [.. song.LyricsAndNotationsList.Items.Cast<ListViewItem>().Select(row => string.Join("|", row.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(field => field.Text)))];

    // Messages pumped on this thread (the WinForms timer's ticks) until done or the time is up.
    private static void Pump(Func<bool> done, TimeSpan limit)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.Elapsed < limit)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    [Fact]
    public void TheCaptionTabTurnsTheLiveCameraAndSharesItsOwnership() => Sta(() =>
    {
        var commands = new FakeCommands();
        using var host = new WinFormsCaptionHost(commands, new FakeApp().Read);
        Assert.Same(CaptureDevices.Ownership, host.Camera); // (a069: OBS or the app's live camera, never both)
        host.ToggleOutputCamera!();
        host.StopLocalCamera();
        Assert.Equal((1, 1), (commands.CameraToggles, commands.CameraStops));
    });

    // The storage folder of a host made (and disposed) on an STA thread.
    private static string StorageFolderOfAHostMade()
    {
        string folder = "";
        Sta(() =>
        {
            using var host = new WinFormsCaptionHost(new FakeCommands(), new FakeApp().Read);
            folder = host.StorageFolder;
        });
        return folder;
    }

    // (the lyrics rows are a ListView and the slide text uses the app's shared text boxes: an STA thread, as the UI's)
    private static void Sta(Action check) => MonitorPresentationTests.RunOnSta(check);
}
