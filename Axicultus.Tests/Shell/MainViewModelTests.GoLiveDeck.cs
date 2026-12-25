using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a129: Go Live on a deck while nothing is live. The first session snapshot of the show holds the slide's picture, also when
// the send itself opens or moves the output window; the deck's name is on no output.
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

        var sending = command switch
        {
            "GoLive" => sut.GoLiveCommand.ExecuteAsync(null),
            "SendAndNext" => sut.SendToOutputAndNextCommand.ExecuteAsync(null),
            "PreviewToLive" => sut.PreviewToLiveCommand.ExecuteAsync(null),
            _ => sut.ToggleOutputLiveCommand.ExecuteAsync(null),
        };
        await sending;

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
    }

    // The name of a live deck is in no output, whatever the panel's options say; other items keep their titles.
    [Theory]
    [InlineData(LiveItemKinds.PowerPoint, true, "")]
    [InlineData(LiveItemKinds.PowerPoint, false, "")]
    [InlineData("PPT", false, "")]
    [InlineData(LiveItemKinds.Media, false, "deck.pptx")]
    public void GoLiveDeck_TheOutputNeverDrawsItsName(string kind, bool picture, string title)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleHeading, true);
        using var window = new OutputWindowViewModel(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), settings);
        var session = new LiveSessionService();

        session.GoLive(new LiveQueueItem("1", "deck.pptx", kind) { ContentPath = "deck.pptx", PreviewSource = picture ? Frozen() : null }, "");
        window.ApplySession(session.Current);

        window.DisplayTitle.Should().Be(title);
        window.TitleOnPanelVisibility.Should().Be(title.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
        session.Current.CurrentItemTitle.Should().Be("deck.pptx", "the operator's side names it");
    }
}
