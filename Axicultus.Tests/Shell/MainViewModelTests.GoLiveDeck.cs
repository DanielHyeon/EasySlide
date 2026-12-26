using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Axicultus.Wpf.Input;
using System.Windows.Media;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Platform;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a129: Go Live on a deck while nothing is live. The first session snapshot of the show holds the slide's picture, also when
// the send itself opens or moves the output window; the deck's name is in the middle of no output.
public partial class MainViewModelTests
{
    private static (MainViewModel Sut, HeldDeckRender Render) DeckSut(params LiveQueueItem[] rows)
    {
        var render = new HeldDeckRender();
        var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()),
            outputPowerPoint: new PowerPointPreviewViewModel(new SuccessPowerPointRenderService(), _ => Frozen()));
        sut.LoadQueue(rows);
        return (sut, render);
    }

    private static LiveQueueItem DeckRow(string path = "deck.pptx") => new("ppt:" + path, path, LiveItemKinds.PowerPoint) { ContentPath = path };

    private static Task PreviewReady(MainViewModel sut, string path) => Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready
        && sut.PowerPoint.LoadedContentPath == path && sut.PowerPoint.Thumbnails.Count == 3);

    [Theory]
    [InlineData("GoLive", false)]
    [InlineData("GoLive", true)]
    [InlineData("SendAndNext", false)]
    [InlineData("SendAndNext", true)]
    [InlineData("PreviewToLive", false)]
    [InlineData("PreviewToLive", true)]
    [InlineData("OutputLive", false)]
    [InlineData("OutputLive", true)]
    public async Task GoLiveDeck_ItsPicturesMade_GoesOutWithThePickedSlidesPicture(string command, bool preparationWindow)
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(path, "deck"); // (the output panel's start asks whether the list's files are there)
        var (sut, render) = DeckSut(DeckRow(path));
        using var _s = sut;
        await PreviewReady(sut, path);
        await sut.GoToSlideCommand.ExecuteAsync(2);
        var picture = sut.PowerPoint.PreviewImage;
        if (preparationWindow) sut.OpenOutputCommand.Execute(null); // (a small window; the send makes it fill the screen)
        await PreviewReady(sut, path);
        var held = render.Held = new(); // a slide drawn from now on is not there in time

        await SendDeck(sut, command);

        sut.Session.Current.State.Should().Be(LiveState.Active);
        sut.Session.Current.CurrentItemPreviewSource.Should().NotBeNull("the audience sees the slide at once").And.BeSameAs(picture);
        sut.Session.Current.PptSlideNumber.Should().Be(2);
        sut.PowerPoint.State.Should().Be(PowerPointPreviewState.Ready, "the preview shows this deck already: it is not drawn again");
        render.Held = null;
        held.SetResult();
    }

    // A deck in the preview that is no row of the order (the PowerPoint library), a deck row selected: the preview's goes out.
    [Fact]
    public async Task GoLiveDeck_ADeckOfTheLibrary_GoesOutWithItsOwnPicture()
    {
        var (sut, _) = DeckSut(DeckRow());
        using var _s = sut;
        await PreviewReady(sut, "deck.pptx");
        await sut.PreviewExternalPowerPointSourceAsync("other.pptx");
        await PreviewReady(sut, "other.pptx");
        var picture = sut.PowerPoint.PreviewImage;

        await sut.GoLiveCommand.ExecuteAsync(null);

        sut.Session.Current.PptPath.Should().Be("other.pptx");
        sut.Session.Current.CurrentItemPreviewSource.Should().NotBeNull().And.BeSameAs(picture);
        sut.PowerPoint.LoadedContentPath.Should().Be("other.pptx", "the preview stays on it");
    }

    // The same deck of the library, saved since: the preview is drawn again with it, not with the selected row's deck.
    [Fact]
    public async Task GoLiveDeck_ADeckOfTheLibrarySavedSince_IsDrawnAgainItself()
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "other.pptx");
        File.WriteAllText(path, "one");
        var (sut, _) = DeckSut(DeckRow());
        using var _s = sut;
        await PreviewReady(sut, "deck.pptx");
        await sut.PreviewExternalPowerPointSourceAsync(path);
        await PreviewReady(sut, path);
        var old = sut.PowerPoint.PreviewImage;
        File.WriteAllText(path, "one, saved again");

        sut.OpenOutputCommand.Execute(null);

        await Until(() => !ReferenceEquals(sut.PowerPoint.PreviewImage, old) && sut.PowerPoint.State == PowerPointPreviewState.Ready);
        sut.PowerPoint.LoadedContentPath.Should().Be(path);
    }

    // The deck was saved since its preview was drawn: the old slide does not go out, the preview is drawn again.
    [Fact]
    public async Task GoLiveDeck_ChangedSinceItsPreview_DoesNotGoOutWithTheOldPicture()
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(path, "one");
        var (sut, render) = DeckSut(DeckRow(path));
        using var _s = sut;
        await PreviewReady(sut, path);
        var old = sut.PowerPoint.PreviewImage;
        File.WriteAllText(path, "one, saved again");
        var held = render.Held = new();

        await sut.GoLiveCommand.ExecuteAsync(null);

        sut.Session.Current.PptPath.Should().Be(path);
        sut.Session.Current.CurrentItemPreviewSource.Should().NotBeSameAs(old);
        render.Held = null;
        held.SetResult();
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready);
        sut.PowerPoint.PreviewImage.Should().NotBeNull().And.NotBeSameAs(old);
    }

    // No picture yet: the background alone, and the slide once PowerPoint's show tells where it is.
    [Fact]
    public async Task GoLiveDeck_ItsPictureNotMadeYet_ShowsNoName_ThenTheSlide()
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(path, "deck");
        var show = new HeldPowerPointShow { Poll = () => new(1, 3, OfficeLib.SlideImageManifest.ReadSource(path)) };
        var render = new HeldDeckRender();
        using var sut = CreateSut(seedSampleQueue: false, powerPointSlideShow: show, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()),
            outputPowerPoint: new PowerPointPreviewViewModel(new SuccessPowerPointRenderService(), _ => Frozen()));
        var held = render.Held = new();
        sut.LoadQueue([DeckRow(path)]);

        await sut.GoLiveCommand.ExecuteAsync(null);

        sut.Session.Current.PptPath.Should().Be(path);
        Drawn(sut.Session.Current).Should().BeEmpty();
        await sut.SyncNativePowerPointPositionAsync();
        sut.Session.Current.CurrentItemPreviewSource.Should().NotBeNull();
        Drawn(sut.Session.Current).Should().BeEmpty();
        render.Held = null;
        held.SetResult();
    }

    // The preview could not be drawn (PowerPoint was not there): the output's opening tries it again, as before.
    [Fact]
    public async Task GoLiveDeck_APreviewThatFailed_IsDrawnAgainWhenTheOutputOpens()
    {
        var render = new ChangingDeckRender { Count = 0 }; // (no slide 1: the draw fails)
        using var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()));
        sut.LoadQueue([DeckRow()]);
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Failed);
        render.Count = 3;
        int width = render.Requests[0].PixelWidth;
        int Asked() => render.Requests.FindAll(r => r.PixelWidth == width).Count; // (the thumbnails are asked for in another size)
        int asked = Asked();

        sut.OpenOutputCommand.Execute(null);

        Asked().Should().BeGreaterThan(asked);
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready);
        sut.PowerPoint.SlideNumber.Should().Be(1);
        render.Requests.Should().OnlyContain(r => r.SlideNumber >= 1, "a failed preview holds slide 0: that is asked for by nobody");
    }

    // The deck was saved since its preview was drawn. Whatever sends it, and with the output closed or open: no session of the
    // show holds the old file's picture, and it goes out at the slide it would have gone out at.
    [Theory]
    [InlineData("DoubleClick", false, 1)]
    [InlineData("DoubleClick", true, 1)]
    [InlineData("DoubleClickAtSlide1", false, 1)]
    [InlineData("DoubleClickAtSlide1", true, 1)]
    [InlineData("GoLive", false, 2)]
    [InlineData("GoLive", true, 2)]
    [InlineData("SendAndNext", true, 2)]
    [InlineData("PreviewToLive", false, 2)]
    [InlineData("PreviewToLive", true, 2)]
    [InlineData("OutputLive", false, 2)]
    [InlineData("OutputLive", true, 2)]
    public async Task GoLiveDeck_SavedSinceItsPreview_NeverShowsTheOldSlide(string command, bool preparationWindow, int slide)
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(path, "one");
        var (sut, render) = DeckSut(DeckRow(path));
        using var _s = sut;
        await PreviewReady(sut, path);
        if (command != "DoubleClickAtSlide1") await sut.GoToSlideCommand.ExecuteAsync(2);
        if (preparationWindow) sut.OpenOutputCommand.Execute(null);
        await PreviewReady(sut, path);
        var old = sut.PowerPoint.PreviewImage;
        var shown = Pictures(sut);
        File.WriteAllText(path, "one, saved again");
        var held = render.Held = new();

        var sending = SendDeck(sut, command);
        render.Held = null;
        held.SetResult();
        await sending;

        sut.Session.Current.State.Should().Be(LiveState.Active);
        shown.Should().NotBeEmpty().And.NotContain(old);
        sut.Session.Current.PptSlideNumber.Should().Be(slide);
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready);
        sut.PowerPoint.PreviewImage.Should().NotBeSameAs(old, "the operator sees the new file as well");
        sut.PowerPoint.SlideNumber.Should().Be(slide);
    }

    // The same from a live song: the window is full screen already, so its opening asks for no new draw.
    [Fact]
    public async Task GoLiveDeck_SavedSinceItsPreview_FromALiveSong_NeverShowsTheOldSlide()
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(path, "one");
        var (sut, _) = DeckSut(DeckRow(path));
        using var _s = sut;
        var deck = sut.Queue[0];
        sut.Queue.Insert(0, new LiveQueueItem("song", "Song", LiveItemKinds.Song) { Lyrics = "words" });
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = deck;
        await PreviewReady(sut, path);
        var old = sut.PowerPoint.PreviewImage;
        var shown = Pictures(sut);
        File.WriteAllText(path, "one, saved again");

        await sut.GoLiveCommand.ExecuteAsync(null);

        await Until(() => sut.Session.Current is { PptPath: { } live, CurrentItemPreviewSource: not null } && live == path);
        shown.Should().NotContain(old);
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready);
        sut.PowerPoint.PreviewImage.Should().NotBeSameAs(old, "the operator sees the new file as well");
    }

    // Saved with fewer slides than the one picked: its first slide.
    [Theory]
    [InlineData("GoLive")]
    [InlineData("OutputLive")]
    public async Task GoLiveDeck_SavedWithFewerSlides_StartsAtTheFirst(string command)
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(path, "one");
        var render = new ChangingDeckRender();
        using var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()),
            outputPowerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()));
        sut.LoadQueue([DeckRow(path)]);
        await PreviewReady(sut, path);
        await sut.GoToSlideCommand.ExecuteAsync(3);
        sut.OpenOutputCommand.Execute(null);
        render.Count = 1;
        File.WriteAllText(path, "one, saved again");

        await SendDeck(sut, command);

        sut.Session.Current.PptSlideNumber.Should().Be(1);
        sut.Session.Current.CurrentItemPreviewSource.Should().NotBeNull();
    }

    // With the output closed, the double click opens it once: full screen, on the monitor the settings give (as Go Live).
    [Theory]
    [InlineData("DoubleClick", "projector", true, "projector")]
    [InlineData("DoubleClick", "primary", true, "primary")]
    [InlineData("DoubleClick", "", true, "projector")]
    [InlineData("DoubleClick", "", false, "primary")]
    [InlineData("DoubleClick", "removed", false, "primary")]
    [InlineData("GoLive", "projector", true, "projector")]
    [InlineData("GoLive", "", false, "primary")]
    public async Task GoLiveDeck_OutputClosed_OpensItOnceFullScreenOnTheSetMonitor(string command, string monitor, bool secondary, string expected)
    {
        var settings = TempSettingsFolder.CreateDetachedSettings();
        settings.Set(AxicultusSettingKeys.DefaultOutputMonitorId, monitor);
        settings.Set(AxicultusSettingKeys.DisplayAlwaysUseSecondaryMonitor, secondary);
        var output = new OutputWindowService();
        using var sut = CreateSut(seedSampleQueue: false, output: output, settings: settings, display: new FixedDisplayService(
            new OutputDisplay("primary", "Primary", 0, 0, 1920, 1080, 1, IsPrimary: true),
            new OutputDisplay("projector", "Projector", 1920, 0, 1920, 1080, 1)));
        sut.LoadQueue([DeckRow(@"D:\deck.pptx")]);
        await PreviewReady(sut, @"D:\deck.pptx");
        List<(string? Display, bool Windowed)> opened = [];
        output.OutputChanged += (_, _) =>
        {
            if (output.Current.IsOpen) opened.Add((output.Current.Display?.Id, output.Current.Placement.IsWindowed));
        };

        await SendDeck(sut, command);

        opened.Should().Equal((expected, false));
        sut.Session.Current.State.Should().Be(LiveState.Active);
    }

    // The deck's file is gone: nothing of it is shown, its last picture neither.
    [Theory]
    [InlineData("DoubleClick", false)]
    [InlineData("DoubleClick", true)]
    [InlineData("GoLive", false)]
    [InlineData("GoLive", true)]
    [InlineData("PreviewToLive", false)]
    [InlineData("NextItem", true)]
    public async Task GoLiveDeck_ItsFileGone_ShowsTheBackgroundAlone(string command, bool preparationWindow)
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(path, "one");
        var render = new FileDeckRender();
        using var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()),
            outputPowerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()));
        sut.LoadQueue([DeckRow(path)]);
        await PreviewReady(sut, path);
        if (command == "NextItem") await SongLiveBefore(sut); // (before the file goes: the output's opening reads the preview again)
        else if (preparationWindow) sut.OpenOutputCommand.Execute(null);
        await PreviewReady(sut, path);
        var shown = Pictures(sut);
        File.Delete(path);

        await SendDeck(sut, command);

        shown.Should().NotBeEmpty().And.OnlyContain(picture => picture == null);
        Drawn(sut.Session.Current).Should().BeEmpty();
        (command == "NextItem" ? sut.OutputPowerPoint : sut.PowerPoint).State.Should().Be(PowerPointPreviewState.Failed, "the operator is told where the deck was read");
    }

    private sealed class FileDeckRender : IPowerPointRenderService
    {
        public Task<PowerPointRenderResult> RenderSlideAsync(PowerPointRenderRequest request, System.Threading.CancellationToken cancellationToken = default)
            => Task.FromResult(File.Exists(request.FilePath) ? SuccessResult(request)
                : new PowerPointRenderResult(PowerPointRenderErrorKind.CorruptFile, null, "gone", false, System.TimeSpan.Zero));

        public void ClearCache() { }
    }

    // The slide pictures of every session from now on.
    private static List<ImageSource?> Pictures(MainViewModel sut)
    {
        List<ImageSource?> shown = [];
        sut.Session.SessionChanged += (_, e) => { if (e.Snapshot.State == LiveState.Active) shown.Add(e.Snapshot.CurrentItemPreviewSource); };
        return shown;
    }

    private static Task SendDeck(MainViewModel sut, string command) => command switch
    {
        "GoLive" => sut.GoLiveCommand.ExecuteAsync(null),
        "SendAndNext" => sut.SendToOutputAndNextCommand.ExecuteAsync(null),
        "PreviewToLive" => sut.PreviewToLiveCommand.ExecuteAsync(null),
        "OutputLive" => sut.ToggleOutputLiveCommand.ExecuteAsync(null),
        "NextItem" => NextItem(sut),
        _ => sut.WorshipListDoubleClickCommand.ExecuteAsync(null),
    };

    // A live song before the deck, with the deck selected.
    private static async Task SongLiveBefore(MainViewModel sut)
    {
        var deck = sut.Queue[0];
        sut.Queue.Insert(0, new LiveQueueItem("song", "Song", LiveItemKinds.Song) { Lyrics = "words" });
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = deck;
    }

    private static async Task NextItem(MainViewModel sut)
    {
        await sut.NextOutputItemCommand.ExecuteAsync(null);
        await Until(() => sut.Session.Current.PptPath == sut.Queue[1].ContentPath);
    }

    // The output's opening draws a saved deck again at the slide picked in it, one being drawn is let finish, and its closing
    // draws nothing.
    [Fact]
    public async Task OpeningOutput_ADeckSavedSince_IsDrawnAgainAtItsPickedSlide_AndClosingDrawsNothing()
    {
        using var folder = TempSettingsFolder.Create();
        string path = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(path, "one");
        var render = new ChangingDeckRender();
        using var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()));
        sut.LoadQueue([DeckRow(path)]);
        await PreviewReady(sut, path);
        await sut.GoToSlideCommand.ExecuteAsync(2);
        File.WriteAllText(path, "one, saved again");
        var gate = render.Gate = new();
        int asked = render.Requests.Count;

        sut.OpenOutputCommand.Execute(null);

        sut.PowerPoint.SlideBeingDrawn(path).Should().Be(2);
        sut.SelectedOutputDisplay = new OutputDisplay("other", "Other", 1920, 0, 1280, 720, 1.0); // (the window moves)
        render.Requests.Should().HaveCount(asked + 1, "the slide is being drawn already");
        render.Gate = null;
        gate.SetResult();
        await PreviewReady(sut, path);
        sut.PowerPoint.SlideNumber.Should().Be(2);

        File.WriteAllText(path, "one, saved a third time");
        asked = render.Requests.Count;
        await sut.CloseOutputCommand.ExecuteAsync(null);
        render.Requests.Should().HaveCount(asked);
    }

    // A clip that was played and stopped is taken down when a deck (or any row that does not play it) goes live: its still
    // picture, or the player's black, would lie over the slide.
    [Theory]
    [InlineData(LiveItemKinds.PowerPoint, true)]
    [InlineData(LiveItemKinds.PowerPoint, false)]
    [InlineData(LiveItemKinds.Song, true)]
    [InlineData(LiveItemKinds.Song, false)]
    public async Task GoLive_AfterAStoppedClip_TheClipIsNotInTheAudiencesWindow(string kind, bool closeOutput)
    {
        using var folder = TempSettingsFolder.Create();
        var (rig, next) = StoppedMediaRig(folder, kind);
        using var sut = rig.Vm;
        string file = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(file, "clip");
        var clip = new LiveQueueItem("clip", "clip.mp4", LiveItemKinds.Media) { ContentPath = file };
        sut.LoadQueue([clip, next]);
        sut.SelectedItem = clip;
        sut.CopyPreviewToOutputCommand.Execute(null);
        sut.SelectedItem = next;
        sut.PlayOutputMediaCommand.Execute(null);
        rig.Window.Sounding.Should().BeTrue();
        sut.Media.StopCommand.Execute(null);
        rig.Window.Holds.Should().BeTrue("its still picture is seen");
        if (closeOutput) await sut.CloseOutputCommand.ExecuteAsync(null);

        await sut.GoLiveCommand.ExecuteAsync(null);

        rig.Output.Current.IsOpen.Should().BeTrue();
        // (it may still be loaded, hidden: what a real window shows is held by OutputWindowSelectedMediaTests,
        // AStoppedClipOfTheOutputPanel_DoesNotCoverTheRowThatStartsTheShow)
        sut.IsVideoOnScreen.Should().BeFalse("it would lie over the live item");
        rig.Window.Sounding.Should().BeFalse();
    }

    // The deck of a selected row is drawn slowly: the row went live before, so the paused clip was set aside meanwhile.
    [Fact]
    public async Task ARowSentBeforeItsDeckWasDrawn_LeavesThePausedClipSetAside()
    {
        using var folder = TempSettingsFolder.Create();
        string deck = Path.Combine(folder.Root, "deck.pptx"), file = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(deck, "deck");
        File.WriteAllText(file, "clip");
        var render = new HeldDeckRender();
        using var sut = CreateSut(seedSampleQueue: false, playback: new MediaPlaybackService(), powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()));
        sut.LoadQueue([new("clip", "clip", LiveItemKinds.Media) { ContentPath = file }, DeckRow(deck), new("song", "Song", LiveItemKinds.Song) { Lyrics = "one" }]);
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.Media.PlayPauseCommand.Execute(null);
        sut.Media.PlayPauseCommand.Execute(null);
        sut.Media.State.Should().Be(MediaPlaybackState.Paused);

        render.Held = new TaskCompletionSource();
        var loading = sut.ApplySelectedItemContentAsync(sut.Queue[1]);
        await sut.NextOutputItemCommand.ExecuteAsync(null);
        sut.Session.Current.CurrentItemId.Should().NotBe("clip");
        loading.IsCompleted.Should().BeFalse();
        render.Held.SetResult();
        await loading;

        sut.Media.State.Should().Be(MediaPlaybackState.Paused);
        sut.Media.Source.Should().Be(file);
    }

    // A selection leaves a video that stands still on the screen (a128); the sound that is selected is still Ctrl+M's.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CtrlM_PlaysTheSelectedSound_WhileTheLiveVideoStandsStill(bool played)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        using var sut = rig.Vm;
        string file = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(file, "clip");
        sut.LoadQueue([new("clip", "clip.mp4", LiveItemKinds.Media) { ContentPath = file }, rig.Mp3, rig.Song]);
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        if (played) { sut.Media.PlayPauseCommand.Execute(null); sut.Media.StopCommand.Execute(null); }
        rig.Keys.TryInvoke(MainCommandIds.SoundPlayPause).Should().BeFalse("a video is not the sound keys'");

        sut.SelectedItem = rig.Mp3;
        rig.Window.Sounding.Should().BeFalse();
        rig.Keys.TryInvoke(MainCommandIds.SoundPlayPause).Should().BeTrue();

        rig.Window.Sounding.Should().BeTrue();
        sut.Media.Source.Should().Be(rig.Mp3.ContentPath);
        rig.Keys.TryInvoke(MainCommandIds.SoundPlayPause).Should().BeTrue();
        rig.Window.Sounding.Should().BeFalse("it is paused");
    }

    // a116's rows "a show, no video" hold while a paused video is set aside.
    [Fact]
    public async Task APausedVideoSetAside_LeavesTheKeysToTheLiveSong()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        using var sut = rig.Vm;
        string file = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(file, "clip");
        sut.LoadQueue([rig.Song, new("clip", "clip.mp4", LiveItemKinds.Media) { ContentPath = file }]);
        sut.SelectedItem = sut.Queue[1];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.Media.PlayPauseCommand.Execute(null);
        PressMediaKey(rig, System.Windows.Input.Key.Space).Should().BeTrue();
        sut.Media.State.Should().Be(MediaPlaybackState.Paused);

        await sut.PreviousOutputItemCommand.ExecuteAsync(null);
        sut.IsVideoOnScreen.Should().BeFalse();
        rig.Window.Sounding.Should().BeFalse();
        foreach (var key in new[] { System.Windows.Input.Key.Space, System.Windows.Input.Key.Enter, System.Windows.Input.Key.S, System.Windows.Input.Key.M }) PressMediaKey(rig, key).Should().BeFalse($"{key} is the show's");
        int page = sut.Session.Current.CurrentLyricsPageIndex;
        rig.Keys.TryInvoke(MainCommandIds.OutputSpace).Should().BeTrue();
        sut.Session.Current.CurrentLyricsPageIndex.Should().Be(page + 1, "Space is the next page");
        sut.Media.State.Should().Be(MediaPlaybackState.Paused);

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Yield();
        sut.IsShowRunning.Should().BeFalse("Esc ends the show at its first press");
        rig.Window.Sounding.Should().BeFalse();
    }

    // A clip that was never played is no left-over: the row the operator is on can still be played after the show's next step.
    [Fact]
    public async Task NextItem_WhileAnUnplayedClipIsSelected_LeavesItReadyToPlay()
    {
        using var folder = TempSettingsFolder.Create();
        var (rig, next) = StoppedMediaRig(folder, LiveItemKinds.Song);
        using var sut = rig.Vm;
        string file = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(file, "clip");
        var clip = new LiveQueueItem("clip", "clip.mp4", LiveItemKinds.Media) { ContentPath = file };
        sut.LoadQueue([rig.Song, next, clip]);
        sut.SelectedItem = rig.Song;
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = clip;

        await sut.NextOutputItemCommand.ExecuteAsync(null);

        sut.Session.Current.CurrentItemId.Should().Be(next.Id);
        sut.SelectedItem.Should().Be(clip);
        sut.Media.PlayPauseCommand.Execute(null);
        sut.Media.State.Should().Be(MediaPlaybackState.Playing);
    }

    private static (SoundRig Rig, LiveQueueItem Next) StoppedMediaRig(TempSettingsFolder folder, string kind)
    {
        string deck = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(deck, "deck");
        return (CreateSoundRig(folder, new HeldPowerPointShow()),
            kind == LiveItemKinds.Song ? new LiveQueueItem("next", "Next", kind) { Lyrics = "words" } : DeckRow(deck));
    }

    // A stopped sound covers nothing: it is kept when another item goes live, and Ctrl+M plays it again (a116).
    [Theory]
    [InlineData(LiveItemKinds.Song, "GoLive")]
    [InlineData(LiveItemKinds.Song, "NextItem")]
    [InlineData(LiveItemKinds.Song, "Black")]
    [InlineData(LiveItemKinds.Song, "Hide")]
    [InlineData(LiveItemKinds.Song, "NewShow")]
    [InlineData(LiveItemKinds.PowerPoint, "GoLive")]
    [InlineData(LiveItemKinds.PowerPoint, "NextItem")]
    [InlineData(LiveItemKinds.PowerPoint, "NewShow")]
    public async Task StoppedSound_AfterTheNextItemWentLive_CtrlMPlaysItAgain(string kind, string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (rig, next) = StoppedMediaRig(folder, kind);
        using var sut = rig.Vm;
        sut.LoadQueue([rig.Song, next, rig.Mp3]);
        sut.SelectedItem = rig.Song;
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = rig.Mp3;
        sut.Media.PlayPauseCommand.Execute(null);
        sut.SelectedItem = next;
        rig.Window.Sounding.Should().BeTrue("it plays on beside the show");
        rig.Keys.TryInvoke(MainCommandIds.SoundStop).Should().BeTrue();
        rig.Window.Sounding.Should().BeFalse();

        if (how == "Black") await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        if (how == "Hide") await sut.HideOutputCommand.ExecuteAsync(null);
        if (how == "NewShow") await sut.StopLiveCommand.ExecuteAsync(null);
        if (how is "NextItem" or "Black" or "Hide") await sut.NextOutputItemCommand.ExecuteAsync(null);
        else await sut.GoLiveCommand.ExecuteAsync(null);
        sut.Session.Current.CurrentItemId.Should().Be(next.Id);

        rig.Keys.TryInvoke(MainCommandIds.SoundPlayPause).Should().BeTrue("Ctrl+M is the sound's");
        rig.Window.Sounding.Should().BeTrue();
        sut.Media.Source.Should().Be(rig.Mp3.ContentPath);
    }

    // The clip of the live row itself stays, stopped: it can be played again.
    [Fact]
    public async Task GoLive_OnTheStoppedClipsOwnRow_KeepsIt()
    {
        using var folder = TempSettingsFolder.Create();
        string clip = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(clip, "clip");
        var (sut, _) = DeckSut(new LiveQueueItem("clip", "clip.mp4", LiveItemKinds.Media) { ContentPath = clip });
        using var _s = sut;
        sut.CopyPreviewToOutputCommand.Execute(null);
        sut.PlayOutputMediaCommand.Execute(null);
        sut.Media.StopCommand.Execute(null);

        await sut.GoLiveCommand.ExecuteAsync(null);

        sut.Media.State.Should().Be(MediaPlaybackState.Stopped);
        sut.Media.Source.Should().Be(clip);
    }

    // The name of a live deck is not in the middle of an output; "Show title on panel" writes it in the corner, as for any row.
    [Theory]
    [InlineData(LiveItemKinds.PowerPoint, true, true)]
    [InlineData(LiveItemKinds.PowerPoint, false, true)]
    [InlineData(LiveItemKinds.PowerPoint, true, false)]
    [InlineData(LiveItemKinds.PowerPoint, false, false)]
    [InlineData("P", false, true)]
    [InlineData("PPT", false, true)]
    [InlineData("Presentation", false, false)]
    public void GoLiveDeck_ItsNameIsInTheCornerAlone_WhenTheOptionAsksForIt(string kind, bool picture, bool option)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, option);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleHeading, option);
        using var window = new OutputWindowViewModel(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), settings);
        var session = new LiveSessionService();

        session.GoLive(new LiveQueueItem("1", "deck.pptx", kind) { ContentPath = "deck.pptx", PreviewSource = picture ? Frozen() : null }, "");
        window.ApplySession(session.Current);

        window.PanelOverlayVisibility.Should().Be(Visibility.Visible, "the panel lies over a slide too, so its middle must be empty");
        window.DisplayTitleVisibility.Should().Be(Visibility.Collapsed);
        window.TitleHeadingVisibility.Should().Be(Visibility.Collapsed, "it stands over words");
        window.TitleOnPanelVisibility.Should().Be(option ? Visibility.Visible : Visibility.Collapsed);
        window.DisplayTitle.Should().Be("deck.pptx");
        session.Current.CurrentItemTitle.Should().Be("deck.pptx", "the operator's side names it");
    }
}
