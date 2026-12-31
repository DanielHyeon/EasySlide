using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Axicultus.Licensing;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;
using static Axicultus.Licensing.LicenceGateKind;
using GateTests = Axicultus.Wpf.Tests.Licensing.LicenceGateTests;

namespace Axicultus.Wpf.Tests.Shell;

// a114: what each state of the licence lets through, and that a refusal comes before anything changes.
public partial class MainViewModelTests
{
    private static readonly LicenceGateKind[] OrderGoes = [Off, Valid, Warning, Grace];
    private static readonly LicenceGateKind[] OutsideGoes = [Off, Valid, Warning];
    private static readonly LicenceGateKind[] EditsRefused = [Grace, Locked];

    private static readonly SongSummary LibrarySong = new(9, "library song", "", 1, 0, "", "", "library words");

    private static LicenceSession LicenceOf(LicenceGateKind kind) => LicenceSession.Fixed(GateTests.GateOf(kind));

    // The session changes its gate at the end of the check and after a registration.
    private static void Becomes(MainViewModel sut, LicenceSession licence, LicenceGateKind kind)
    {
        typeof(LicenceSession).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(licence, GateTests.GateOf(kind));
        sut.ApplyLicence();
    }

    private static string? RefusalOf(LicenceGateKind kind, LicenceAction action) => LicenceText.Refusal(GateTests.GateOf(kind), action);

    // What a refused action may not touch.
    private static object[] Everything(MainViewModel sut, params object?[] more) =>
    [
        sut.Session.Current.State, sut.Session.Current.CurrentItemId ?? "", sut.Session.Current.CurrentItemBodyText ?? "",
        sut.Session.Current.LyricsAlertMessage ?? "", sut.RefreshOutputCommand.CanExecute(null), (object?)sut.OutputItem ?? "", sut.LiveItemId ?? "",
        (object?)sut.SelectedItem ?? "", sut.WorshipListHasUnsavedChanges, sut.HasPendingWorshipListSave, sut.CurrentWorshipListName,
        sut.CurrentSessionNotes, sut.Media.State, sut.Media.Source ?? "", sut.OutputPowerPoint.LoadedContentPath ?? "",
        .. sut.Queue, .. more.Select(value => value ?? ""),
    ];

    // ---- a template's file ----

    // The name comes from a file dialog, so it can be a service order: the template would take its place.
    [Theory]
    [InlineData(Grace, "x.json", false)]
    [InlineData(Grace, "x.esw", false)]
    [InlineData(Grace, "x.est.json", false)]
    [InlineData(Grace, "x", false)]
    [InlineData(Grace, "x.est", true)]
    [InlineData(Grace, "x.EST", true)]
    [InlineData(Locked, "x.json", false)]
    [InlineData(Locked, "x.est", true)]
    [InlineData(Off, "x.json", true)]
    [InlineData(Valid, "x.json", true)]
    public void ATemplateReplacesNoServiceOrderWhileEditsAreRefused(LicenceGateKind kind, string name, bool saved)
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, name);
        File.WriteAllText(path, "the service order");
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind));

        if (!sut.RefuseTemplateFile(path)) IndividualFormatTemplateFile.SaveFormatData(path, "29=1>"); // (as the two saves do)

        (File.ReadAllText(path) != "the service order").Should().Be(saved);
        sut.LicenceRefusalText.Should().Be(saved ? "" : RefusalOf(kind, LicenceAction.EditLists));
    }

    [Theory]
    [InlineData(Off)]
    [InlineData(Valid)]
    [InlineData(Warning)]
    public void WhileEditsAreAllowedTheNameOfATemplateIsNotLookedAt(LicenceGateKind kind)
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind));
        sut.RefuseTemplateFile(null!).Should().BeFalse("looked at, it would throw");
    }

    // ---- sends ----

    // The name of the entry: how the item gets there, and whether it belongs to the order.
    public static TheoryData<string, LicenceGateKind> SendsWithTheShowOff()
    {
        var data = new TheoryData<string, LicenceGateKind>();
        foreach (string entry in new[] { "live", "live and next", "preview to live", "double click", "start the panel's row", "start the first row", "open the output",
            "row's clip on the output", "panel's clip on the output",
            "outside: live", "outside: live and next", "outside: preview to live", "outside: start the panel's item", "outside: notice", "outside: camera",
            "outside: panel's clip on the output" })
            foreach (var kind in Enum.GetValues<LicenceGateKind>()) data.Add(entry, kind);
        return data;
    }

    [Theory]
    [MemberData(nameof(SendsWithTheShowOff))]
    public async Task ASendGoesOutOrIsRefusedBeforeAnythingChanges(string entry, LicenceGateKind kind)
    {
        using var folder = TempSettingsFolder.Create();
        string clip = Path.Combine(folder.Root, "clip.mp4"), otherClip = Path.Combine(folder.Root, "other.mp4");
        File.WriteAllText(clip, "clip");
        File.WriteAllText(otherClip, "clip");
        bool outside = entry.StartsWith("outside: ", StringComparison.Ordinal);
        string how = outside ? entry["outside: ".Length..] : entry;
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind));
        // The rows are from the library: the item that goes out is a copy of the row.
        LiveQueueItem row = how.Contains("clip") ? new("clip", "clip", LiveItemKinds.Media) { ContentPath = clip } : OneVerse("a", "row a") with { SourceFolderNo = 1 };
        sut.LoadQueue([row, OneVerse("b", "row b") with { SourceFolderNo = 1 }]);
        sut.SelectedItem = sut.Queue[0];
        if (outside && how.Contains("clip")) sut.PreviewMediaSource(otherClip);
        else if (outside) sut.PreviewLibrarySong(LibrarySong);
        if (how.Contains("panel")) sut.CopyPreviewToOutputCommand.Execute(null); // (with the show off that sends nothing)
        var before = Everything(sut);

        switch (how)
        {
            case "live": await sut.GoLiveCommand.ExecuteAsync(null); break;
            case "live and next": await sut.SendToOutputAndNextCommand.ExecuteAsync(null); break;
            case "preview to live": await sut.PreviewToLiveCommand.ExecuteAsync(null); break;
            case "double click": await sut.WorshipListDoubleClickCommand.ExecuteAsync(null); break;
            case "start the panel's row" or "start the panel's item" or "start the first row": await sut.ToggleOutputLiveCommand.ExecuteAsync(null); break;
            case "open the output": sut.OpenOutputCommand.Execute(null); break;
            case "row's clip on the output": sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null); break;
            case "panel's clip on the output": sut.PlayOutputMediaCommand.Execute(null); break;
            case "notice": sut.PublishNotice("come in").Should().Be(OutsideGoes.Contains(kind)); break;
            case "camera": sut.ToggleOutputCameraCommand.Execute(null); break;
            default: throw new ArgumentOutOfRangeException(nameof(entry), entry, null);
        }

        if ((outside ? OutsideGoes : OrderGoes).Contains(kind))
        {
            Everything(sut).Should().NotEqual(before, "the entry works");
            sut.LicenceRefusalText.Should().BeEmpty();
            if (how is not ("open the output" or "row's clip on the output" or "panel's clip on the output" or "camera"))
                sut.Session.Current.State.Should().Be(LiveState.Active);
            return;
        }
        Everything(sut).Should().Equal(before);
        string why = RefusalOf(kind, outside ? LicenceAction.SendOutsideOrder : LicenceAction.SendOrderItem)!;
        sut.StatusText.Should().Be(why);
        sut.LicenceRefusalText.Should().Be(why);
        sut.IsLicenceBannerVisible.Should().BeTrue();
    }

    // a141: the window that a played video opens for itself is a send of the order.
    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public void AVideoPlayedWithNoOutputWindow_OpensItOnlyWhereTheOrderMayBeSent(LicenceGateKind kind)
    {
        using var folder = TempSettingsFolder.Create();
        var output = new OutputWindowService();
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind), output: output,
            playback: new MediaPlaybackService(new AttachableMediaPlaybackBackend(() => new SoundRecorder(), () => new SoundRecorder())));
        string clip = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(clip, "clip");
        sut.LoadQueue([new("clip", "clip", LiveItemKinds.Media) { ContentPath = clip }]);
        sut.SelectedItem = sut.Queue[0];
        bool opened = false;
        output.OutputChanged += (_, e) => opened |= e.State.IsOpen;

        sut.Media.PagePlayCommand.Execute(null);

        opened.Should().Be(kind == Grace);
        sut.LicenceRefusalText.Should().Be(kind == Grace ? "" : RefusalOf(kind, LicenceAction.SendOrderItem));
    }

    private static async Task<(MainViewModel Sut, LicenceSession Licence)> GraceShow(params LiveQueueItem[] rows)
    {
        var licence = LicenceOf(Grace);
        var sut = CreateSut(seedSampleQueue: false, licence: licence);
        sut.LoadQueue(rows);
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.Session.Current.State.Should().Be(LiveState.Active);
        return (sut, licence);
    }

    public static TheoryData<string, bool> CopiesDuringAShow()
    {
        var data = new TheoryData<string, bool>();
        foreach (string entry in new[] { "copy", "copy and next", "copy by key", "copy and end black", "preview to live", "live", "live and next" })
            foreach (bool black in new[] { false, true }) data.Add(entry, black);
        return data;
    }

    private static async Task Copy(MainViewModel sut, string entry)
    {
        switch (entry)
        {
            case "copy": sut.CopyPreviewToOutputCommand.Execute(null); break;
            case "copy and next": sut.CopyPreviewToOutputAndNextCommand.Execute(null); break;
            case "copy by key": sut.CopyPreviewToOutputShortcutCommand.Execute(null); break;
            case "copy and end black": sut.CopyPreviewToOutputAndClearBlackCommand.Execute(null); break;
            case "preview to live": await sut.PreviewToLiveCommand.ExecuteAsync(null); break;
            case "live": await sut.GoLiveCommand.ExecuteAsync(null); break;
            case "live and next": await sut.SendToOutputAndNextCommand.ExecuteAsync(null); break;
        }
        await Task.Yield();
    }

    // Critic A1, C1, C2: a refused copy leaves the panel, its deck and the preview, and the text stays the reason.
    [Theory]
    [MemberData(nameof(CopiesDuringAShow))]
    public async Task Grace_ALibrarySongDuringTheShowIsRefusedAndNothingChanges(string entry, bool black)
    {
        var (sut, _) = await GraceShow(OneVerse("a", "row a"), OneVerse("b", "row b"));
        using var end = sut;
        if (black) await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        sut.PreviewLibrarySong(LibrarySong);
        var before = Everything(sut, sut.PreviewPanelItem);

        await Copy(sut, entry);

        Everything(sut, sut.PreviewPanelItem).Should().Equal(before);
        sut.StatusText.Should().Be(RefusalOf(Grace, LicenceAction.SendOutsideOrder));
    }

    [Theory]
    [MemberData(nameof(CopiesDuringAShow))]
    public async Task Grace_ARowOfTheOrderDuringTheShowGoesOut(string entry, bool black)
    {
        var (sut, _) = await GraceShow(OneVerse("a", "row a"), OneVerse("b", "row b") with { SourceFolderNo = 1 }, OneVerse("c", "row c"));
        using var end = sut;
        if (black) await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[1];

        await Copy(sut, entry);

        sut.LicenceRefusalText.Should().BeEmpty();
        sut.Session.Current.CurrentItemId.Should().Be("b");
        sut.Session.Current.CurrentItemBodyText.Should().Be("row b");
    }

    // A row that is taken over by its id alone would let the library's version of the same song out.
    [Fact]
    public async Task Grace_ALibrarySongWithTheIdOfTheLiveRowIsRefused()
    {
        var (sut, _) = await GraceShow(new LiveQueueItem("song:9", "row", LiveItemKinds.Song) { Lyrics = "row words" });
        using var end = sut;
        sut.PreviewLibrarySong(LibrarySong);
        sut.PreviewPanelItem!.Id.Should().Be("song:9");

        sut.CopyPreviewToOutputCommand.Execute(null);

        sut.LicenceRefusalText.Should().NotBeEmpty();
        sut.Session.Current.CurrentItemBodyText.Should().Be("row words");
    }

    // Critic B8: the caption tab puts the picked row in the panel by itself while the output is off.
    [Theory]
    [InlineData(Checking)]
    [InlineData(Locked)]
    [InlineData(NotRegistered)]
    public async Task PuttingARowInThePanelWithTheOutputOffIsNeverRefused(LicenceGateKind kind)
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind));
        sut.LoadQueue([OneVerse("a", "row a")]);
        sut.SelectedItem = sut.Queue[0];

        await sut.SendWorshipSelectionToOutputCommand.ExecuteAsync(null);

        sut.OutputItem!.Id.Should().Be("a");
        sut.LicenceRefusalText.Should().BeEmpty();
    }

    // Critic A1 a-d: what sends the panel's item again never brings the refused song.
    [Theory]
    [InlineData("chinese", false)]
    [InlineData("chinese", true)]
    [InlineData("look of the preview", false)]
    [InlineData("settings", false)]
    [InlineData("settings", true)]
    public async Task Grace_AfterARefusedCopyARefreshSendsTheOrdersRow(string refresh, bool black)
    {
        var settings = TempSettingsFolder.CreateDetachedSettings();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false, licence: LicenceOf(Grace));
        sut.LoadQueue([OneVerse("a", "主愛國")]);
        await sut.WorshipListDoubleClickCommand.ExecuteAsync(null);
        if (black) await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        sut.PreviewLibrarySong(LibrarySong with { Lyrics = "聖靈國" });
        sut.CopyPreviewToOutputCommand.Execute(null);
        sut.LicenceRefusalText.Should().NotBeEmpty();

        switch (refresh)
        {
            case "chinese": sut.ToggleOutputChineseCommand.Execute(null); break;
            case "look of the preview": sut.ToggleSelectedItemBoldCommand.Execute(null); break;
            case "settings": sut.RefreshLibraryFormatting(); break;
        }

        sut.Session.Current.CurrentItemId.Should().Be("a");
        sut.Session.Current.CurrentItemBodyText.Should().StartWith("主");
    }

    // The second line of critic A1: the panel's item is another one than the one on air, or came from outside.
    [Theory]
    [InlineData(Grace, true, true, true)]
    [InlineData(Grace, false, true, false)] // (from outside)
    [InlineData(Grace, true, false, false)] // (not the one on air)
    [InlineData(Valid, false, true, true)]
    public async Task ARefreshSendsThePanelsItemOnlyWhenItMayGoOut(LicenceGateKind kind, bool fromOrder, bool onAir, bool sent)
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind));
        sut.LoadQueue([OneVerse("a", "主愛國")]);
        await sut.WorshipListDoubleClickCommand.ExecuteAsync(null);
        if (!onAir) sut.OutputItem = OneVerse("x", "主愛國");
        typeof(MainViewModel).GetField("_outputFromOrder", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(sut, fromOrder);

        sut.ToggleOutputChineseCommand.Execute(null);

        sut.Session.Current.CurrentItemBodyText.Should().Be(sent ? "主爱国" : "主愛國");
    }

    // Critic A2 a: the panel holds a copy of a library row (its folder's look is put in).
    [Fact]
    public async Task Grace_TheShowStartsWithTheRowThatWaitsInThePanel()
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(Grace));
        sut.LoadQueue([OneVerse("a", "row a"), OneVerse("b", "row b") with { SourceFolderNo = 1 }]);
        sut.SelectedItem = sut.Queue[1];
        sut.CopyPreviewToOutputCommand.Execute(null);
        sut.Queue.Should().NotContain(sut.OutputItem!, "the panel's item is a copy");

        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);

        sut.Session.Current.State.Should().Be(LiveState.Active);
        sut.Session.Current.CurrentItemId.Should().Be("b");
        sut.LicenceRefusalText.Should().BeEmpty();
    }

    // The panel keeps its item when an empty list is opened: it is no row of that list, and is one again in a list that has it.
    [Fact]
    public async Task Grace_ThePanelsItemIsOfTheOrderOnlyWhileTheOpenListHasIt()
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(Grace));
        sut.LoadQueue([OneVerse("a", "row a") with { SourceFolderNo = 1 }]);
        sut.SelectedItem = sut.Queue[0];
        sut.CopyPreviewToOutputCommand.Execute(null);
        sut.LoadQueue([]);
        sut.OutputItem!.Id.Should().Be("a");

        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);
        sut.Session.Current.State.Should().Be(LiveState.Off);
        sut.LicenceRefusalText.Should().NotBeEmpty();

        sut.LoadQueue([OneVerse("a", "new row a") with { SourceFolderNo = 1 }]);
        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);
        sut.Session.Current.CurrentItemBodyText.Should().Be("new row a");
    }

    // A show that started without a press on any row (the panel was empty) can end on a later page and start again.
    [Fact]
    public async Task Grace_TheFirstRowStaysOfTheOrderAfterItsPagesTurned()
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(Grace));
        sut.LoadQueue([new LiveQueueItem("a", "song", LiveItemKinds.Song) { Lyrics = "[1]\none\n[2]\ntwo\n[3]\nthree", SourceFolderNo = 1 }]);
        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        await sut.StopLiveCommand.ExecuteAsync(null);
        sut.Queue.Should().NotContain(sut.OutputItem!, "the panel's item is a copy at its page");

        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);

        sut.Session.Current.State.Should().Be(LiveState.Active);
        sut.LicenceRefusalText.Should().BeEmpty();
    }

    // Every way a row gets into the panel says that it is of the order.
    [Theory]
    [InlineData("row's camera on the output")]
    [InlineData("panel's clip on the output")]
    [InlineData("refresh")]
    public void ARowThatIsPlayedOnTheOutputIsOfTheOrder(string entry)
    {
        using var folder = TempSettingsFolder.Create();
        string clip = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(clip, "clip");
        using var sut = CreateSut(seedSampleQueue: false);
        sut.LoadQueue([entry.Contains("camera") ? OneVerse("a", "row a") with { FormatData = "50=3>", UseIndividualFormatting = true } // (its media is the camera)
            : new LiveQueueItem("clip", "clip", LiveItemKinds.Media) { ContentPath = clip }]);
        sut.SelectedItem = sut.Queue[0];
        if (!entry.Contains("camera")) sut.OutputItem = sut.Queue[0];
        var origin = typeof(MainViewModel).GetField("_outputFromOrder", BindingFlags.Instance | BindingFlags.NonPublic)!;
        origin.GetValue(sut).Should().Be(false);

        switch (entry)
        {
            case "row's camera on the output": sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null); break;
            case "panel's clip on the output": sut.PlayOutputMediaCommand.Execute(null); break;
            case "refresh": sut.OpenOutputCommand.Execute(null); sut.RefreshOutputCommand.Execute(null); break;
        }

        sut.OutputItem.Should().BeSameAs(sut.Queue[0]);
        origin.GetValue(sut).Should().Be(true);
    }

    // Critic A2 b and c: pages and slides are copies too, under Black and after it, and the show can end and start again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Grace_PagesOfTheRowTurnUnderBlackAndTheRowStaysOfTheOrder(bool deck)
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "service.pptx");
        File.WriteAllText(path, "slides");
        var row = deck ? new LiveQueueItem("a", "deck", LiveItemKinds.PowerPoint) { ContentPath = path }
            : new LiveQueueItem("a", "song", LiveItemKinds.Song) { Lyrics = "[1]\none\n[2]\ntwo\n[3]\nthree", SourceFolderNo = 1 };
        var renderer = new FixedSlideCountPowerPointRenderService(3);
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(Grace), powerPointSlideShow: new RecordingPowerPointSlideShowControl(),
            powerPoint: new PowerPointPreviewViewModel(renderer, _ => Frozen()), outputPowerPoint: new PowerPointPreviewViewModel(renderer, _ => Frozen()));
        sut.LoadQueue([row]);
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        await sut.ToggleOutputBlackCommand.ExecuteAsync(null);

        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        if (deck) sut.Session.Current.PptSlideNumber.Should().Be(2);
        else sut.Session.Current.CurrentItemBodyText.Should().Be("two");
        await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        if (deck) sut.Session.Current.PptSlideNumber.Should().Be(3);
        else sut.Session.Current.CurrentItemBodyText.Should().Be("three");
        await sut.StopLiveCommand.ExecuteAsync(null);
        sut.Session.Current.State.Should().Be(LiveState.Off);
        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);

        sut.Session.Current.State.Should().Be(LiveState.Active);
        sut.LicenceRefusalText.Should().BeEmpty();
    }

    // The order's own moves, with a library song left in the preview (critic B1).
    [Theory]
    [InlineData("next item")]
    [InlineData("previous item")]
    [InlineData("first item")]
    [InlineData("last item")]
    [InlineData("output next")]
    [InlineData("output previous")]
    [InlineData("output first")]
    [InlineData("output last")]
    [InlineData("next that does not rotate")]
    [InlineData("rotation")]
    public async Task Grace_TheOrdersMovesGoOnWithALibrarySongInThePreview(string move)
    {
        var settings = TempSettingsFolder.CreateDetachedSettings();
        settings.Set(AxicultusSettingKeys.AutoRotateMode, AutoRotateMode.GroupRepeat);
        using var sut = CreateSut(settings: settings, seedSampleQueue: false, licence: LicenceOf(Grace));
        sut.LoadQueue([OneVerse("a", "row a"), OneVerse("b", "row b"), OneVerse("c", "row c")]);
        sut.SelectedItem = sut.Queue[1];
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.Session.Current.CurrentItemId.Should().Be("b");
        sut.SelectedItem = sut.Queue[1];
        sut.PreviewLibrarySong(LibrarySong);

        switch (move)
        {
            case "next item": sut.NextItemCommand.Execute(null); break;
            case "previous item": sut.PreviousItemCommand.Execute(null); break;
            case "first item": sut.FirstItemCommand.Execute(null); break;
            case "last item": sut.LastItemCommand.Execute(null); break;
            case "output next": await sut.NextOutputItemCommand.ExecuteAsync(null); break;
            case "output previous": await sut.PreviousOutputItemCommand.ExecuteAsync(null); break;
            case "output first": await sut.FirstOutputItemCommand.ExecuteAsync(null); break;
            case "output last": await sut.LastOutputItemCommand.ExecuteAsync(null); break;
            case "next that does not rotate": await sut.JumpToNextNonRotateOutputItemCommand.ExecuteAsync(null); break;
            case "rotation": sut.AdvanceAutoRotation(); break;
        }

        sut.LicenceRefusalText.Should().BeEmpty();
        sut.Session.Current.CurrentItemId.Should().Be(move.Contains("previous") || move.Contains("first") ? "a" : "c");
    }

    [Fact]
    public async Task Grace_AMessageLineOverTheShowIsRefusedAndHidingAndEndingAreNot()
    {
        var (sut, licence) = await GraceShow(OneVerse("a", "row a"));
        using var end = sut;
        sut.OutputLiveMessage = "car 1234";
        sut.SendLiveMessageCommand.Execute(null);
        sut.Session.Current.LyricsAlertMessage.Should().BeNullOrEmpty();
        sut.StatusText.Should().Be(RefusalOf(Grace, LicenceAction.SendOutsideOrder));

        Becomes(sut, licence, Locked); // (worse than any state a show can be in: what hides or ends is never asked)
        await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        sut.Session.Current.State.Should().Be(LiveState.Hidden);
        await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        await sut.StopLiveCommand.ExecuteAsync(null);
        await sut.CloseOutputCommand.ExecuteAsync(null);
        sut.Session.Current.State.Should().Be(LiveState.Off);
        sut.LicenceRefusalText.Should().BeEmpty();
    }

    [Fact]
    public void TheCameraCanAlwaysBeTurnedOff()
    {
        var licence = LicenceOf(Valid);
        using var sut = CreateSut(seedSampleQueue: false, licence: licence);
        sut.ToggleOutputCameraCommand.Execute(null);
        var on = sut.Media.State;
        on.Should().NotBe(MediaPlaybackState.Empty);
        Becomes(sut, licence, Locked);

        sut.ToggleOutputCameraCommand.Execute(null);

        sut.Media.State.Should().NotBe(on);
        sut.LicenceRefusalText.Should().BeEmpty();
    }

    // Critic B2.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Grace_RefreshPlaysTheClipOfTheOrderAndNoOther(bool fromOrder)
    {
        using var folder = TempSettingsFolder.Create();
        string clip = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(clip, "clip");
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(Grace));
        sut.LoadQueue([fromOrder ? new LiveQueueItem("clip", "clip", LiveItemKinds.Media) { ContentPath = clip } : OneVerse("a", "row a")]);
        sut.SelectedItem = sut.Queue[0];
        if (!fromOrder) sut.PreviewMediaSource(clip);
        sut.CopyPreviewToOutputCommand.Execute(null);
        sut.Media.Unload();
        sut.OpenOutputCommand.Execute(null);

        sut.RefreshOutputCommand.Execute(null);

        sut.Media.State.Should().Be(fromOrder ? MediaPlaybackState.Ready : MediaPlaybackState.Empty);
        (sut.LicenceRefusalText.Length > 0).Should().Be(!fromOrder);
    }

    // Critic B3: the transport plays what is loaded, so in the grace nothing foreign is loaded.
    [Fact]
    public void Grace_APreviewedClipIsNotLoadedAndTheOneThatWasLeavesThePlayer()
    {
        using var folder = TempSettingsFolder.Create();
        string clip = Path.Combine(folder.Root, "clip.mp4"), other = Path.Combine(folder.Root, "other.mp4");
        File.WriteAllText(clip, "clip");
        File.WriteAllText(other, "clip");
        var licence = LicenceOf(Checking);
        using var sut = CreateSut(seedSampleQueue: false, licence: licence);
        sut.LoadQueue([new LiveQueueItem("clip", "clip", LiveItemKinds.Media) { ContentPath = clip }]);
        sut.SelectedItem = sut.Queue[0];
        sut.PreviewMediaSource(other);
        sut.Media.Source.Should().Be(other);

        Becomes(sut, licence, Grace);
        sut.Media.Source.Should().Be(clip, "the selected row's own clip comes back");
        sut.PreviewMediaSource(other);
        sut.Media.Source.Should().Be(clip);

        Becomes(sut, licence, Valid);
        sut.PreviewMediaSource(other);
        sut.Media.Source.Should().Be(other);
    }

    // A clip of the open order is no outside clip: the operator hears it, and the end of the start check does not stop it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheClipOfARowGoesOnPlayingWhenTheGraceBegins(bool rowStaysSelected)
    {
        using var folder = TempSettingsFolder.Create();
        string clip = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(clip, "clip");
        var licence = LicenceOf(Checking);
        using var sut = CreateSut(seedSampleQueue: false, licence: licence);
        sut.LoadQueue([new LiveQueueItem("clip", "clip", LiveItemKinds.Media) { ContentPath = clip }, OneVerse("b", "row b")]);
        sut.SelectedItem = sut.Queue[0];
        sut.Media.PlayPauseCommand.Execute(null);
        sut.Media.State.Should().Be(MediaPlaybackState.Playing);
        if (!rowStaysSelected) sut.SelectedItem = sut.Queue[1];

        Becomes(sut, licence, Grace);

        sut.Media.State.Should().Be(MediaPlaybackState.Playing);
        sut.Media.Source.Should().Be(clip);
    }

    // Whatever becomes of the licence, the player is left alone while a show runs.
    [Fact]
    public async Task ARunningShowKeepsItsClipWhenTheStateChanges()
    {
        using var folder = TempSettingsFolder.Create();
        string clip = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(clip, "clip");
        var licence = LicenceOf(Valid);
        using var sut = CreateSut(seedSampleQueue: false, licence: licence);
        sut.LoadQueue([OneVerse("a", "row a")]);
        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);
        sut.PreviewMediaSource(clip);
        sut.IsShowRunning.Should().BeTrue();
        sut.Media.Source.Should().Be(clip);

        Becomes(sut, licence, Grace);

        sut.Media.Source.Should().Be(clip);
    }

    // Critic C4.
    [Fact]
    public async Task ANoticeOverARowIsNotOfTheOrder()
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(Valid));
        sut.LoadQueue([OneVerse("a", "row a")]);
        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);
        var origin = typeof(MainViewModel).GetField("_outputFromOrder", BindingFlags.Instance | BindingFlags.NonPublic)!;
        origin.GetValue(sut).Should().Be(true);

        sut.PublishNotice("come in").Should().BeTrue();

        origin.GetValue(sut).Should().Be(false);
    }

    [Fact]
    public async Task ABetterStateDuringTheShowLeavesTheShowAndOpensTheRest()
    {
        var (sut, licence) = await GraceShow(OneVerse("a", "row a"));
        using var end = sut;
        sut.RefuseOutsideSend().Should().BeTrue();

        Becomes(sut, licence, Valid);

        sut.Session.Current.CurrentItemId.Should().Be("a");
        sut.Session.Current.State.Should().Be(LiveState.Active);
        sut.IsLicenceBannerVisible.Should().BeFalse("the refusal told of the state before");
        sut.PublishNotice("come in").Should().BeTrue();
    }

    // ---- edits ----

    private static readonly LiveQueueItem EditRow = new("song:9", "row", LiveItemKinds.Song) { Lyrics = "[1]\none\n[2]\ntwo", FormatData = "29=-65536>" };

    private static readonly Dictionary<string, Func<MainViewModel, string, Task>> Edits = new()
    {
        ["add song"] = (sut, _) => Done(sut.AddSong(LibrarySong)),
        ["add song at a row"] = (sut, _) => Done(sut.AddSongRelativeTo(LibrarySong, sut.Queue[0])),
        ["add passage"] = (sut, _) => Done(sut.AddBibleSelection(new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1"))),
        ["add passage at a row"] = (sut, _) => Done(sut.AddBibleSelectionRelativeTo(new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1"), sut.Queue[0])),
        ["add text"] = (sut, _) => Done(sut.AddTextItem("text", null)),
        ["add text at a row"] = (sut, _) => Done(sut.AddTextItemRelativeTo("text", null, sut.Queue[0])),
        ["add text file"] = (sut, _) => Done(sut.AddTextFileItem("a.txt", "text")),
        ["add deck"] = (sut, folder) => Done(sut.AddPowerPoint(Path.Combine(folder, "a.pptx"))),
        ["add clip"] = (sut, folder) => Done(sut.AddMedia(Path.Combine(folder, "a.mp4"))),
        ["add dropped files"] = (sut, folder) => Done(sut.AddExternalFilesRelativeTo([Path.Combine(folder, "a.pptx")], null)),
        ["change song"] = (sut, _) => Done(sut.UpdateSelectedSongQueueItem(LibrarySong, "2", null)),
        ["change text"] = (sut, _) => { sut.SelectedItem = sut.Queue[2]; return Done(sut.UpdateSelectedTextQueueItem("new", "new words")); },
        ["move"] = (sut, _) => Done(sut.MoveSelectedItemDownCommand),
        ["move to a row"] = (sut, _) => { sut.MoveQueueItem(sut.Queue[0], 2); return Task.CompletedTask; },
        ["duplicate"] = (sut, _) => Done(sut.DuplicateSelectedItem()),
        ["remove"] = (sut, _) => Done(sut.RemoveSelectedItemCommand),
        ["clear"] = (sut, _) => Done(sut.ClearWorshipListCommand),
        ["clear to trash"] = (sut, _) => { sut.ArchiveAndClearCurrentWorshipList(); return Task.CompletedTask; },
        ["merge"] = (sut, _) => sut.MergeWorshipListAsync("other"),
        ["import"] = (sut, _) => { sut.ImportEswWorshipList(EswWorshipListParser.Parse(Esw)); return Task.CompletedTask; },
        ["import from a file"] = (sut, folder) =>
        {
            string file = Path.Combine(folder, "a.esw");
            File.WriteAllText(file, Esw);
            sut.ImportEswWorshipListFileRelativeTo(file, null);
            File.Delete(file);
            return Task.CompletedTask;
        },
        ["import as a new list"] = (sut, _) => sut.OpenLegacySessionAsync("imported", Esw, importCopy: true),
        ["recovered rows"] = (sut, _) => { sut.LoadRecoveredQueue([OneVerse("r", "r")], sut.CurrentWorshipListName); return Task.CompletedTask; },
        ["verse order"] = (sut, _) => { sut.SelectedItemSequenceInput = "2,1"; return Task.CompletedTask; },
        ["look"] = (sut, _) => { sut.ToggleSelectedItemBoldCommand.Execute(null); return Task.CompletedTask; },
        ["look to all"] = (sut, _) => { sut.CopySelectedItemFormattingCommand.Execute(null); sut.ApplyCopiedFormatToAll(); return Task.CompletedTask; },
        ["no looks"] = (sut, _) => { sut.ClearAllItemsFormatting(); return Task.CompletedTask; },
        ["background"] = (sut, folder) => sut.ApplyPreviewBackgroundAsync(Path.Combine(folder, "a.png"), [sut.Queue[0]]),
        ["save"] = (sut, _) => sut.SaveWorshipListAsync("sunday"),
        ["save as"] = (sut, _) => sut.SaveWorshipListAsync("copy"),
        ["delete list"] = (sut, _) => { sut.DeleteWorshipList("other"); return Task.CompletedTask; },
        ["rename list"] = (sut, _) => Done(sut.RenameWorshipList("other", "renamed")),
        ["template to the list"] = (sut, _) => sut.ApplySessionTemplateAsync("29=1>"),
        ["notes"] = (sut, _) => Done(sut.SessionNotesEditor.SetNotes("", "bring the bread")),
    };

    private const string Esw = "<Axicultus><ListItem><Item><ItemID>T1</ItemID><Title1>notice</Title1><Folder /></Item></ListItem></Axicultus>";

    private static Task Done(object? _) => Task.CompletedTask;
    private static Task Done(System.Windows.Input.ICommand command) { command.Execute(null); return Task.CompletedTask; }

    public static TheoryData<string, LicenceGateKind> EditsInEveryState()
    {
        var data = new TheoryData<string, LicenceGateKind>();
        foreach (string edit in Edits.Keys)
            foreach (var kind in Enum.GetValues<LicenceGateKind>()) data.Add(edit, kind);
        return data;
    }

    [Theory]
    [MemberData(nameof(EditsInEveryState))]
    public async Task AnEditIsMadeOrRefusedBeforeAnythingChanges(string edit, LicenceGateKind kind)
    {
        using var folder = TempSettingsFolder.Create();
        foreach (string name in new[] { "a.pptx", "a.mp4", "a.png" }) File.WriteAllText(Path.Combine(folder.Root, name), "x");
        var store = new InMemoryWorshipListStore();
        await store.SaveAsync("sunday", [EditRow]);
        await store.SaveAsync("other", [OneVerse("o", "other")]);
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: LicenceOf(kind));
        await sut.LoadWorshipListAsync("sunday");
        sut.LoadQueue([EditRow, OneVerse("b", "row b"), new LiveQueueItem("text", "text", LiveItemKinds.Notice) { Lyrics = "words" }]);
        sut.SelectedItem = sut.Queue[0];
        async Task<object[]> State()
        {
            var state = new List<object?> { Directory.GetFiles(folder.Root).Length };
            foreach (string name in store.ListNames()) { state.Add(name); state.AddRange(await store.LoadAsync(name)); }
            return Everything(sut, [.. state]);
        }
        var before = await State();
        if (edit == "change text") before[7] = sut.Queue[2]; // (the entry picks its row itself)

        await Edits[edit](sut, folder.Root);

        if (!EditsRefused.Contains(kind))
        {
            (await State()).Should().NotEqual(before, "the edit works");
            sut.LicenceRefusalText.Should().BeEmpty();
            return;
        }
        (await State()).Should().Equal(before);
        sut.StatusText.Should().Be(RefusalOf(kind, LicenceAction.EditLists));
        sut.LicenceRefusalText.Should().Be(sut.StatusText);
    }

    public static TheoryData<LicenceGateKind> EveryState() => [.. Enum.GetValues<LicenceGateKind>()];

    // A template is a new file: no list changes. To apply one is an edit ("template to the list").
    [Theory]
    [MemberData(nameof(EveryState))]
    public async Task ATemplateOfAListIsSavedInEveryState(LicenceGateKind kind)
    {
        using var folder = TempSettingsFolder.Create();
        var store = new InMemoryWorshipListStore();
        await store.SaveAsync("sunday", [EditRow]);
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: LicenceOf(kind));
        await sut.LoadWorshipListAsync("sunday");
        var before = Everything(sut);
        store.Calls.Clear();
        string file = Path.Combine(folder.Root, "t.est");

        (await sut.SaveWorshipListAsTemplateAsync("sunday", file)).Should().BeTrue();

        File.Exists(file).Should().BeTrue();
        store.Calls.Should().NotContain("save");
        Everything(sut).Should().Equal(before);
        sut.LicenceRefusalText.Should().BeEmpty();
        sut.StatusText.Should().Contain("t.est");
    }

    // Opening an old list is no edit, and the program gives the notes back as they are.
    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public async Task OpeningAnOldListAndUnchangedNotesAreNoEdits(LicenceGateKind kind)
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind));

        await sut.OpenLegacySessionAsync("old", Esw);
        sut.SessionNotesEditor.SetNotes("", sut.CurrentSessionNotes).Should().BeTrue();

        sut.Queue.Should().ContainSingle();
        sut.LicenceRefusalText.Should().BeEmpty();
    }

    // The boxes of the panel show the row again after a refusal.
    [Fact]
    public void Grace_ARefusedVerseOrderOrLookIsTakenBackInThePanel()
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(Grace));
        sut.LoadQueue([EditRow]);
        sut.SelectedItem = sut.Queue[0];
        var told = new List<string?>();
        sut.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        sut.SelectedItemSequenceInput = "2,1";
        told.Should().Contain(nameof(MainViewModel.SelectedItemSequenceInput));
        sut.SelectedItemSequenceInput.Should().BeEmpty();
        told.Clear();
        sut.ToggleSelectedItemBoldCommand.Execute(null);
        told.Should().Contain(nameof(MainViewModel.SelectedItemBold));
    }

    // Critic C5: the look and the background of a previewed song are no edit of the list.
    [Fact]
    public async Task Grace_TheLookOfAPreviewedSongIsNoListEdit()
    {
        using var folder = TempSettingsFolder.Create();
        string picture = Path.Combine(folder.Root, "a.png");
        File.WriteAllText(picture, "x");
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(Grace));
        sut.LoadQueue([EditRow]);
        sut.PreviewLibrarySong(LibrarySong);

        sut.ToggleSelectedItemBoldCommand.Execute(null);
        await sut.ApplyPreviewBackgroundAsync(picture, []);

        sut.LicenceRefusalText.Should().BeEmpty();
        sut.PreviewPanelItem!.FormatData.Should().NotBeNullOrEmpty();
        sut.Queue.Should().Equal(EditRow);
    }

    // Critic A4: rows added during the check to an order without a name are in no file yet.
    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public async Task TheFirstSaveOfAnOrderWithoutANameIsLetThrough(LicenceGateKind kind)
    {
        var store = new InMemoryWorshipListStore();
        var licence = LicenceOf(Checking);
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: licence);
        sut.AddTextItem("text", null);
        Becomes(sut, licence, kind);

        await sut.SaveWorshipListAsync("sunday");
        store.ListNames().Should().Equal("sunday");
        sut.LicenceRefusalText.Should().BeEmpty();

        await sut.SaveWorshipListAsync("copy");
        store.ListNames().Should().Equal("sunday");
        sut.LicenceRefusalText.Should().NotBeEmpty();
    }

    // Before a save under another name the names are read once (is there a list of that name?), whatever the licence says; the
    // write itself reads them (does the list keep its format?) and the box after it. The open list's own name needs no look.
    [Theory]
    [MemberData(nameof(EveryState))]
    public async Task TheNamesAreReadOnceBeforeASaveUnderAnotherName(LicenceGateKind kind)
    {
        var store = new InMemoryWorshipListStore();
        var licence = LicenceOf(Checking);
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: licence);
        sut.AddTextItem("text", null);
        Becomes(sut, licence, kind);
        store.Calls.Clear();

        await sut.SaveWorshipListAsync("sunday");

        store.Calls.Should().Equal("names", "names", "save", "names");
        if (EditsRefused.Contains(kind)) return;
        store.Calls.Clear();
        await sut.QuickSaveWorshipListAsync();
        store.Calls.Should().Equal("names", "save", "names");
    }

    // What the licence refuses is not asked about first; and it may answer while the question is open.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Grace_AListIsNotSavedOverAnother_AndNothingIsAsked(bool whileAsked)
    {
        var store = new InMemoryWorshipListStore();
        await store.SaveAsync("sunday", [EditRow]);
        var licence = LicenceOf(whileAsked ? Checking : Grace);
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: licence);
        sut.LoadQueue([EditRow, EditRow with { Id = "other" }]);
        int asked = 0;

        await sut.SaveWorshipListAsync("sunday", _ => { asked++; Becomes(sut, licence, Grace); return true; });

        asked.Should().Be(whileAsked ? 1 : 0);
        (await store.LoadAsync("sunday")).Should().ContainSingle();
        sut.CurrentWorshipListName.Should().BeEmpty();
        sut.LicenceRefusalText.Should().NotBeEmpty();
    }

    // The new rows are kept under a new name; a list that exists is not replaced by them.
    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public async Task TheFirstSaveReplacesNoListThatExists(LicenceGateKind kind)
    {
        var store = new InMemoryWorshipListStore();
        await store.SaveAsync("sunday", [OneVerse("a", "row a"), OneVerse("b", "row b")]);
        var licence = LicenceOf(Checking);
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: licence);
        sut.AddTextItem("text", null);
        Becomes(sut, licence, kind);

        await sut.SaveWorshipListAsync(" Sunday ");
        (await store.LoadAsync("sunday")).Should().HaveCount(2);
        store.ListNames().Should().Equal("sunday");
        // The sentence says what works: "the order cannot be changed" would send the rows away.
        sut.StatusText.Should().Be(LicenceText.Get("Licence", "Refuse_Edit_NameTaken")).And.NotBe(RefusalOf(kind, LicenceAction.EditLists));
        sut.LicenceRefusalText.Should().Be(sut.StatusText);
        sut.HasUnnamedWorshipListChanges.Should().BeTrue();

        await sut.SaveWorshipListAsync("new");
        store.ListNames().Should().Equal("new", "sunday");
    }

    // ---- what a window learns of its own action ----

    [Fact]
    public void AFailureForAnotherReasonAfterARefusalIsNotTheLicences()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false, licence: LicenceOf(Grace));
        string why = RefusalOf(Grace, LicenceAction.SendOutsideOrder)!;
        bool sent = true;
        sut.RefusalOf(() => sent = sut.PublishNotice("one")).Should().Be(why);
        sent.Should().BeFalse();

        settings.Set(AxicultusSettingKeys.DefaultOutputMonitorId, "None").Succeeded.Should().BeTrue();
        sut.LicenceRefusalText.Should().Be(why, "the ten seconds are not over");
        sut.RefusalOf(() => sent = sut.PublishNotice("two")).Should().BeEmpty("there is no output");
        sent.Should().BeFalse();
        sut.StatusText.Should().NotBe(why);
    }

    // The look of a row belongs to the order; that of an item from a source tab does not.
    [Theory]
    [InlineData(Checking, false)]
    [InlineData(Valid, false)]
    [InlineData(Grace, true)]
    [InlineData(Locked, true)]
    public void TheLookOfARowIsAskedForBeforeItsDialog(LicenceGateKind kind, bool refused)
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind));
        sut.LoadQueue([OneVerse("a", "row a")]);
        sut.PreviewLibrarySong(LibrarySong);
        sut.RefusePreviewEdit().Should().BeFalse();
        sut.LicenceRefusalText.Should().BeEmpty();

        sut.SelectedItem = sut.Queue[0];
        sut.ShowWorshipSelectionPreview();
        sut.RefusePreviewEdit().Should().Be(refused);
        (sut.LicenceRefusalText.Length > 0).Should().Be(refused);
    }

    // ---- the entries that no command of the tests above reaches ----

    private static object? Call(MainViewModel sut, string method, params object?[] args)
        => typeof(MainViewModel).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(sut, args);

    private static object? Field(MainViewModel sut, string name)
        => typeof(MainViewModel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(sut);

    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public void AClearedOrderDoesNotComeBackAndItsBackupIsKept(LicenceGateKind kind)
    {
        var licence = LicenceOf(Checking);
        using var sut = CreateSut(seedSampleQueue: false, licence: licence);
        sut.LoadQueue([OneVerse("a", "row a"), OneVerse("b", "row b")]);
        sut.ClearWorshipListCommand.Execute(null);
        sut.RestoreClearedWorshipListCommand.CanExecute(null).Should().BeTrue();
        Becomes(sut, licence, kind);
        var before = Everything(sut);
        int queued = 0;
        sut.Queue.CollectionChanged += (_, _) => queued++;

        sut.RestoreClearedWorshipListCommand.Execute(null);
        Everything(sut).Should().Equal(before);
        queued.Should().Be(0);
        sut.StatusText.Should().Be(RefusalOf(kind, LicenceAction.EditLists));

        Becomes(sut, licence, Valid);
        sut.RestoreClearedWorshipListCommand.Execute(null);
        sut.Queue.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public async Task TheRowsOfAnEarlierListAreNotInserted(LicenceGateKind kind)
    {
        using var sut = CreateSut(seedSampleQueue: false, licence: LicenceOf(kind));
        sut.LoadQueue([OneVerse("a", "row a")]);
        var before = Everything(sut);
        int queued = 0;
        sut.Queue.CollectionChanged += (_, _) => queued++;

        Call(sut, "InsertEswWorshipListItems", EswWorshipListParser.Parse(Esw), null).Should().Be(0);
        (await (Task<int>)Call(sut, "InsertEswWorshipListItemsAsync", EswWorshipListParser.Parse(Esw), null)!).Should().Be(0);

        Everything(sut).Should().Equal(before);
        queued.Should().Be(0);
    }

    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public async Task TheTrashStaysAsItIs(LicenceGateKind kind)
    {
        using var folder = TempSettingsFolder.Create();
        string lists = Path.Combine(folder.Root, "lists");
        var store = new WorshipListStore(lists);
        await store.SaveAsync("sunday", [OneVerse("a", "row a")]);
        await store.SaveAsync("old", [OneVerse("o", "old")]);
        store.MoveToTrash("old");
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: LicenceOf(kind));
        await sut.LoadWorshipListAsync("sunday");
        string[] Files() => [.. Directory.GetFiles(lists, "*", SearchOption.AllDirectories).Order().Select(file => file + File.GetLastWriteTimeUtc(file).Ticks)];
        var files = Files();
        var before = Everything(sut);

        sut.RestoreWorshipLists(["old", "sunday"]).Should().Be(0);
        sut.DeleteTrashedWorshipLists(["old"]).Should().Be(0);

        Files().Should().Equal(files);
        Everything(sut).Should().Equal(before);
    }

    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public async Task TheRowsKeepTheirOwnLook(LicenceGateKind kind)
    {
        var store = new InMemoryWorshipListStore();
        await store.SaveAsync("sunday", [EditRow]);
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: LicenceOf(kind));
        await sut.LoadWorshipListAsync("sunday");
        sut.LoadQueue([EditRow with { UseIndividualFormatting = true }]);
        var before = Everything(sut);
        int queued = 0;
        sut.Queue.CollectionChanged += (_, _) => queued++;

        await sut.ApplyGlobalFormatToAllCommand.ExecuteAsync(null);

        Everything(sut).Should().Equal(before);
        queued.Should().Be(0);
        (await store.LoadAsync("sunday")).Should().Equal(EditRow);
    }

    // The last question before the session, behind those of the entries.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatReachesTheOutputIsAskedForAgain(bool black)
    {
        var (sut, _) = await GraceShow(OneVerse("a", "row a"), OneVerse("b", "row b"));
        using var end = sut;
        if (black) await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        var foreign = OneVerse("x", "foreign words");
        var before = Everything(sut);
        var source = Field(sut, "_outputFormatSource");

        if (black) Call(sut, "RefreshHiddenOutputPayload", foreign, "x", null).Should().Be(false);
        else await (Task)Call(sut, "PublishOutputItemAsync", foreign, "x", 0)!;
        Everything(sut).Should().Equal(before);
        Field(sut, "_outputFormatSource").Should().BeSameAs(source);
        Field(sut, "_outputFromOrder").Should().Be(true);
        sut.LicenceRefusalText.Should().NotBeEmpty();

        if (black) Call(sut, "RefreshHiddenOutputPayload", sut.Queue[1], "x", null).Should().Be(true);
        else await (Task)Call(sut, "PublishOutputItemAsync", sut.Queue[1], "x", 0)!;
        sut.Session.Current.CurrentItemBodyText.Should().Be("row b");
    }

    // What the program saves by itself goes on: an edit from before the answer reaches its file.
    [Theory]
    [InlineData(Grace)]
    [InlineData(Locked)]
    public async Task AnEditFromBeforeTheAnswerIsStillSavedByTheProgram(LicenceGateKind kind)
    {
        var store = new InMemoryWorshipListStore();
        await store.SaveAsync("sunday", [OneVerse("a", "row a")]);
        await store.SaveAsync("other", [OneVerse("o", "other")]);
        var licence = LicenceOf(Checking);
        using var sut = CreateSut(seedSampleQueue: false, worshipLists: store, licence: licence);
        await sut.LoadWorshipListAsync("sunday");
        sut.AddTextItem("text", null);
        Becomes(sut, licence, kind);

        (await sut.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        await sut.LoadWorshipListAsync("other");

        (await store.LoadAsync("sunday")).Should().HaveCount(2);
        sut.CurrentWorshipListName.Should().Be("other", "another list may be opened in every state");
        sut.LicenceRefusalText.Should().BeEmpty();
    }

    // ---- the banner's texts ----

    [Theory]
    [InlineData(Off, false)]
    [InlineData(Checking, false)]
    [InlineData(Valid, false)]
    [InlineData(Warning, true)]
    [InlineData(Grace, true)]
    [InlineData(Locked, true)]
    [InlineData(NotRegistered, true)]
    [InlineData(NotThisPc, true)]
    [InlineData(HardwareUnreadable, true)]
    public void TheBannerShowsTheState(LicenceGateKind kind, bool banner)
    {
        using var sut = CreateSut(licence: LicenceOf(kind));
        sut.IsLicenceBannerVisible.Should().Be(banner);
        sut.LicenceBannerText.Should().Be(LicenceText.Banner(GateTests.GateOf(kind)));
        sut.LicenceBannerButtonText.Should().Be(LicenceText.Get("Licence",
            kind is Locked or NotRegistered or NotThisPc or HardwareUnreadable ? "Banner_SignIn" : "Banner_Details"));
    }

    [Fact]
    public void ARefusalShowsForTenSecondsAlsoWithoutABanner()
    {
        var delay = new RecordingReferenceAlertDelay();
        using var sut = CreateSut(licence: LicenceOf(Checking), referenceAlertDelayScheduler: delay.Schedule);
        sut.OpenOutputCommand.Execute(null);
        delay.Delays.Should().Equal(TimeSpan.FromSeconds(10));
        sut.IsLicenceBannerVisible.Should().BeTrue();
        sut.PublishNotice("again");
        delay.DisposeCount.Should().Be(1, "the time starts again");

        delay.Fire();

        sut.LicenceRefusalText.Should().BeEmpty();
        sut.IsLicenceBannerVisible.Should().BeFalse();
    }

    [Fact]
    public void AnAnswerTellsTheWindowAndOneAfterTheEndDoesNothing()
    {
        var licence = LicenceOf(Checking);
        var sut = CreateSut(licence: licence);
        var told = new List<string?>();
        sut.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        int asked = 0;
        sut.GoLiveCommand.CanExecuteChanged += (_, _) => asked++;

        Becomes(sut, licence, Grace);
        told.Should().Contain([nameof(MainViewModel.LicenceBannerText), nameof(MainViewModel.IsLicenceBannerVisible), nameof(MainViewModel.LicenceBannerButtonText)]);
        asked.Should().BePositive();

        sut.Dispose();
        told.Clear();
        Becomes(sut, licence, Valid);
        told.Should().BeEmpty();
    }

    // a141: the strip's button plays nothing on the output either, whatever clip is there.
    [Theory]
    [InlineData("the row's")]
    [InlineData("another item's")]
    [InlineData("no row's")]
    public void StripsButton_OnAPausedVideo_IsRefused(string clip)
    {
        using var folder = TempSettingsFolder.Create();
        var licence = LicenceOf(Grace);
        using var sut = CreateSut(seedSampleQueue: false, licence: licence, output: new OutputWindowService(),
            playback: new MediaPlaybackService(new AttachableMediaPlaybackBackend(() => new SoundRecorder(), () => new SoundRecorder())));
        string file = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(file, "clip");
        sut.LoadQueue([new("clip", "clip", LiveItemKinds.Media) { ContentPath = file }, new("song", "song", LiveItemKinds.Song) { Lyrics = "one" }]);
        sut.SelectedItem = sut.Queue[0];
        if (clip == "another item's") sut.OutputItem = sut.Queue[1];
        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        if (clip == "no row's") sut.LoadQueue([sut.Queue[1]]);
        sut.PlayOutputMediaCommand.Execute(null);
        sut.Media.State.Should().Be(MediaPlaybackState.Paused);

        Becomes(sut, licence, Locked);
        sut.PlayOutputMediaCommand.Execute(null);

        sut.Media.State.Should().Be(MediaPlaybackState.Paused);
    }
}
