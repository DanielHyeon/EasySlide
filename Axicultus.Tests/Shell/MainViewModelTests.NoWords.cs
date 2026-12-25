using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Axicultus.Module;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120: a row of a file without words (a picture alone, a file that is gone) shows none: not the file's path or its name.
public partial class MainViewModelTests
{
    private const string NoWordsPicture = @"C:\no such folder\picture.png";

    private static string PictureOnly(string text = "")
        => EsiPages(Yellow, text).Replace("155=2&gt;", $"155=2&gt;61={NoWordsPicture}&gt;");

    // What an output, a stage monitor or a slide drawn from a session shows as text in its middle.
    private static string Drawn(LiveSessionSnapshot session)
    {
        using var window = new OutputWindowViewModel();
        window.ApplySession(session);
        return string.Join("|", new[] { window.BodyText, window.DisplayTitleVisibility == Visibility.Visible ? window.DisplayTitle : "" }.Where(text => text.Length > 0));
    }

    // The list "list" of TextRowBetween, opened again with its middle file as the case says.
    private static async Task<(string File, MainViewModel Sut)> NoWordsRow(TempSettingsFolder folder, string how)
    {
        var (file, sut) = await TextRowBetween(folder, how.Contains("txt") ? "old" : PictureOnly("old"), how.Contains("txt") ? "notice.txt" : "notice.esi");
        if (how.StartsWith("gone")) File.Delete(file);
        else File.WriteAllText(file, how switch { "picture" => PictureOnly(), "half esi" => PictureOnly("new")[..150], "blank before esi" => "\r\n" + PictureOnly("new"), _ => "" });
        await sut.LoadWorshipListAsync("list");
        return (file, sut);
    }

    public static TheoryData<string> NoWords => ["picture", "gone esi", "gone txt", "empty txt", "empty esi", "half esi", "blank before esi"];

    [Theory]
    [MemberData(nameof(NoWords))]
    public async Task RowOfAFileWithoutWords_ShowsNoWordsAnywhere(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await NoWordsRow(folder, how);
        using var _s = sut;
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        OnAir(sut).Should().Be("before", "precondition");

        sut.SelectedItem = sut.Queue[1];

        sut.Queue[1].Lyrics.Should().BeNullOrEmpty();
        sut.Queue[1].Title.Should().Be(Path.GetFileName(file), "the list names the row");
        sut.PreviewLyricsPages.Should().BeEmpty();
        sut.PreviewLyricsText.Should().BeEmpty();
        Drawn(LiveSessionService.CreateSnapshot(LiveSessionSnapshot.Off, sut.ProjectLyricsPage(sut.Queue[1], 0), "", LiveState.Active, false, false))
            .Should().BeEmpty("the preview and the next slides are drawn from this");

        await sut.GoLiveCommand.ExecuteAsync(null);

        sut.LiveRow.Should().BeSameAs(sut.Queue[1]);
        OnAir(sut).Should().BeEmpty();
        Drawn(sut.Session.Current).Should().BeEmpty();
        sut.OutputLyricsText.Should().BeEmpty("the caption takes it");
        sut.OutputLyricsPages.Should().BeEmpty();
        sut.Session.SetBlackout(true);
        Drawn(StageSessionNormalizer.Normalize(sut.Session.Current)).Should().BeEmpty("the stage monitor");
        if (how == "picture") sut.Session.Current.OverrideBackgroundImagePath.Should().Be(NoWordsPicture);
    }

    [Theory]
    [MemberData(nameof(NoWords))]
    public async Task RowOfAFileWithoutWords_KeepsNoWordsInTheDraftAndTheList(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (_, sut) = await NoWordsRow(folder, how);
        using var _s = sut;
        MainViewModelCaptionHost.FromRecovery(MainViewModelCaptionHost.ToRecovery(sut.Queue[1])).Lyrics.Should().BeNullOrEmpty();
        await SaveListWithANote(sut, "m");
        var saved = ServiceListDocument.ReadJson(File.ReadAllText(ListFile(folder, "list"))).Items[1];
        saved.Text.Should().BeNull();
        saved.FormatData.Should().BeEmpty();
    }

    [Theory]
    [InlineData("gone esi")]
    [InlineData("gone txt")]
    public async Task RowOfAFileThatIsGone_IsNamedInTheListsProblems(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await NoWordsRow(folder, how);
        using var _s = sut;
        await sut.ValidateWorshipListCommand.ExecuteAsync(null);
        var problem = sut.WorshipListProblems.Should().ContainSingle().Which;
        problem.Item.Should().BeSameAs(sut.Queue[1]);
        problem.Kind.Should().Be(WorshipItemProblemKind.FileNotFound);
        problem.Message.Should().Contain(Path.GetFileName(file));
        sut.WorshipListProblems.Clear();
        sut.CopyPreviewToOutputCommand.Execute(null);
        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);
        sut.Session.Current.State.Should().Be(LiveState.Off, "the output is not switched on with a broken list");
        sut.WorshipListProblems.Should().ContainSingle();
    }

    // An old list has the path in the row's id and a title of its own: the title is no text of the file either.
    [Theory]
    [InlineData("I")]
    [InlineData("T")]
    [InlineData("W")]
    public async Task RowOfAFileThatIsGone_WithATitleOfItsOwn_ShowsNoWords(string code)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry(code + @"C:\none\notice" + (code == "I" ? ".esi" : code == "T" ? ".txt" : ".docx"), "환영", "", ""));
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일");
        app.Queue[0].Title.Should().Be("환영");
        app.Queue[0].Lyrics.Should().BeNullOrEmpty();
        Drawn(LiveSessionService.CreateSnapshot(LiveSessionSnapshot.Off, app.ProjectLyricsPage(app.Queue[0], 0), "", LiveState.Active, false, false)).Should().BeEmpty();
    }

    // A draft or a list of an older build holds the path as the row's words.
    [Theory]
    [InlineData("gone esi", "path", "")]
    [InlineData("gone txt", "path", "")]
    [InlineData("gone txt", "name", "")]
    [InlineData("gone txt", "its words", "its words")]
    [InlineData("picture", "path", "")]
    public async Task DraftOfAnOlderBuildWithThePathAsWords_ShowsNone(string how, string kept, string shown)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await NoWordsRow(folder, how);
        using var _s = sut;
        var row = MainViewModelCaptionHost.FromRecovery(MainViewModelCaptionHost.ToRecovery(
            sut.Queue[1] with { Lyrics = kept switch { "path" => file, "name" => Path.GetFileName(file), _ => kept } }));
        sut.LoadRecoveredQueue([row], "list").Should().BeTrue();
        (sut.Queue[0].Lyrics ?? "").Should().Be(shown);
    }

    // A typed row has no file: its title stands in for words, as before. Any row that is titled after a file has none, also
    // when it is sent as it is, without its pages cut.
    [Theory]
    [InlineData("text:1", "환영", null, "환영")]
    [InlineData("esw:I:x", "notice.esi", @"C:\none\notice.esi", "")]
    [InlineData("esw:T:x", "환영", @"C:\none\notice.txt", "")]
    [InlineData("esw:T:x", @"C:\none\notice.txt", null, "")]
    [InlineData("esw:W:x", @"C:\none\notice.docx", null, "")]
    [InlineData("infoscreen:notice", "notice", null, "")] // (of the library)
    public void RowWithoutWords_ShowsItsTitleOnlyWhenItIsNoFiles(string id, string title, string? path, string shown)
        => Drawn(LiveSessionService.CreateSnapshot(LiveSessionSnapshot.Off, new LiveQueueItem(id, title, LiveItemKinds.Notice) { ContentPath = path },
            "", LiveState.Active, false, false)).Should().Be(shown);

    // The words are taken out of an info screen while the list is open.
    [Theory]
    [InlineData("library", false)]
    [InlineData("library", true)] // the look is the same as before
    [InlineData("pick", false)]
    [InlineData("restart", false)]
    public async Task InfoScreenRow_WordsTakenOutOfItsFile_TheRowHasNone(string how, bool sameLook)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        await sut.GoLiveCommand.ExecuteAsync(null);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[how == "library" ? 1 : 0];
        int colour = sameLook ? Yellow : Red;
        File.WriteAllText(file, EsiPages(colour, ""));

        if (how == "library") sut.RereadInfoScreenRows();
        else if (how == "pick") sut.SelectedItem = sut.Queue[1];
        else await sut.LoadWorshipListAsync("list");

        sut.Queue[1].Lyrics.Should().BeEmpty();
        sut.Queue[1].FormatData.Should().Contain($"29={colour}>");
        MainViewModelCaptionHost.FromRecovery(MainViewModelCaptionHost.ToRecovery(sut.Queue[1])).Lyrics.Should().BeEmpty();
        if (how != "library") return;
        sut.PreviewLyricsPages.Should().BeEmpty();
        sut.OutputLyricsPages.Should().BeEmpty();
        sut.OutputLyricsText.Should().BeEmpty();
        Drawn(sut.Session.Current).Should().BeEmpty();
        sut.Session.Current.OverrideTextColorArgb.Should().Be(colour);
    }

    // A step on the output takes no empty text (a program that writes a file empties it first): the words go at the next pick.
    [Fact]
    public async Task InfoScreenRow_WordsTakenOutOfItsFile_AStepKeepsThem()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        await sut.GoLiveCommand.ExecuteAsync(null);
        File.WriteAllText(file, EsiPages(Red, ""));
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        OnAir(sut).Should().Be("two");
        sut.Session.Current.OverrideTextColorArgb.Should().Be(Yellow, "the words and the look are of one moment");
    }

    // A file that is gone, empty, half written or no info screen says nothing: the row keeps what it showed until the next start.
    [Theory]
    [InlineData("gone")]
    [InlineData("empty")]
    [InlineData("half")]
    [InlineData("blank line, then half")]
    [InlineData("another document")]
    public async Task InfoScreenRow_FileThatSaysNothing_TheRowKeepsWhatItShowed(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        var before = (sut.Queue[1].Lyrics, sut.Queue[1].FormatData);
        if (how == "gone") File.Delete(file);
        else File.WriteAllText(file, how switch { "empty" => " \r\n", "half" => EsiPages(Red)[..150], "another document" => "<a>b</a>", _ => "\r\n" + EsiPages(Red)[..150] });

        sut.RereadInfoScreenRows();
        sut.SelectedItem = sut.Queue[0];
        sut.SelectedItem = sut.Queue[1];

        (sut.Queue[1].Lyrics, sut.Queue[1].FormatData).Should().Be(before);
    }
}
