using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>a057: lyrics read by PP-OCR have no word spaces; the song's spaces, or Kiwi's, set the words apart.</summary>
public sealed partial class CaptionConsoleTests
{
    [Fact]
    public void LinesReadWithoutSpacesGetTheSongsSpacesAndItsWords()
    {
        var corrected = SongLyrics.Correct(@"C:\decks\글자.pptx",
            [["나의맘받으소서\n오셔서주님의저소삼으소서"], ["내맘에거하여주옵소서", "사진속간판글씨"]], [MyGodAccept, AcceptMyHeart]);
        // (the last line is like no part of the song: as read, for Kiwi to space)
        Assert.Equal([["나의 맘 받으소서\n오셔서 주님의 처소 삼으소서"], ["내맘에 거하여 주옵소서", "사진속간판글씨"]], corrected);
    }

    [Fact]
    public void AVerseNumberStandsApartAndASignReadInsideAWordIsDropped()
    {
        var corrected = SongLyrics.Correct(@"C:\decks\글자.pptx",
            [["1나의맘받으소서\n오셔서주님의처1소삼으소서"], ["내맘에거하여주옵소서Amen"]], [AcceptMyHeart]);
        Assert.Equal([["1 나의 맘 받으소서\n오셔서 주님의 처소 삼으소서"], ["내맘에 거하여 주옵소서 Amen"]], corrected);
    }

    [Theory]
    [InlineData("오셔서주님의처소삼으소서", true)]
    [InlineData("오셔서 주님의 처소", false)] // read with spaces
    [InlineData("아멘", false)]              // too short to have words to set apart
    [InlineData("1234", false)]
    public void ALineWithoutWhiteSpaceAndFourSyllablesOrMoreIsUnspaced(string line, bool unspaced) =>
        Assert.Equal(unspaced, SongLyrics.Unspaced(line));

    [Fact]
    public void ThePiecesOfALineOfAPageReadWithoutSpacesAreRunTogether()
    {
        static OcrLine At(int left, string text) => new([new OcrWord(text, left, 300, 200, 20)]);
        OcrLine[] lines = [At(100, "주님의'"), At(320, "성전 되게")]; // (the quote sign: a mark beside a note)
        Assert.Equal(["주님의성전되게"], LyricsReader.RowLyrics(new OcrPage("1.png", null, lines, Unspaced: true), []));
        Assert.Equal(["주님의' 성전 되게"], LyricsReader.RowLyrics(new OcrPage("1.png", null, lines), []));
    }

    [Fact]
    public async Task WhenPpOcrEndsInAnErrorWindowsOcrReadsAndTheFailureIsToldOnce()
    {
        var runs = new List<string>();
        Task<(int, string, string)> Start(IReadOnlyList<string> arguments, string? input, CancellationToken cancellation)
        {
            runs.Add(arguments[0]);
            return Task.FromResult(arguments[0] == "--ppocr" ? (-1073741515, "", "onnxruntime.dll not loaded") : (0, "[]", ""));
        }
        var told = new List<string>();
        var read = await LyricsReader.ReadWithFallbackAsync(["1.png"], ppOcr: true, Start, told.Add, default);
        Assert.Equal((0, "[]"), (read.ExitCode, read.Output));
        Assert.Equal(["--ppocr", LyricsReader.Language], runs);
        Assert.Contains("onnxruntime.dll not loaded", Assert.Single(told));

        runs.Clear();
        await LyricsReader.ReadWithFallbackAsync(["1.png"], ppOcr: false, Start, told.Add, default);
        Assert.Equal([LyricsReader.Language], runs); // Windows OCR alone
        Assert.Single(told);
    }

    [Fact]
    public Task LinesOfASongNotInTheDatabaseReadWithoutSpacesAreSpacedByKiwi() => WithConsole(async (console, session, directory) =>
    {
        static OcrLine At(int center, string text) => new([new OcrWord(text, 100, center - 10, 200, 20)]);
        console.ReadLyrics = (files, _) => Task.FromResult<OcrPage[]>([.. files.Select(file =>
            new OcrPage(file, null, [At(177, "하늘위에빛나는별"), At(357, "아멘")], Unspaced: true))]);
        console.Songs = _ => Task.FromResult<IReadOnlyList<SongLyrics.Song>>([MyGodAccept, AcceptMyHeart]);
        var asked = new List<string>();
        console.SpaceLines = (lines, _) =>
        {
            asked.AddRange(lines);
            return Task.FromResult<string[]>([.. lines.Select(line => line.Replace("하늘위에빛나는별", "하늘 위에 빛나는 별"))]);
        };
        var path = CaptionAllTextTests.WriteDeck(directory.FullName, [CaptionScorePictureTests.ScorePng()], CaptionAllTextTests.ScoreSlide(0));
        Assert.True(await console.PrepareDeckAsync(path, 1));
        await console.ScorePreparation;
        await console.LyricsReading;
        Assert.Equal(["하늘위에빛나는별"], asked); // (the short line has no words to set apart)
        Assert.Equal("하늘 위에 빛나는 별\n아멘", session.Deck!.Slides[0].Boxes.Single(box => box.Key == CaptionSession.RecognizedKey).Text);
    });

    [Fact]
    public Task WhenKiwiCannotSpaceTheLinesTheyStayAsRead() => WithConsole(async (console, session, directory) =>
    {
        static OcrLine At(int center, string text) => new([new OcrWord(text, 100, center - 10, 200, 20)]);
        console.ReadLyrics = (files, _) => Task.FromResult<OcrPage[]>([.. files.Select(file =>
            new OcrPage(file, null, [At(177, "하늘위에빛나는별")], Unspaced: true))]);
        console.Songs = _ => Task.FromResult<IReadOnlyList<SongLyrics.Song>>([]);
        console.SpaceLines = (_, _) => Task.FromException<string[]>(new IOException("Kiwi not loaded"));
        var path = CaptionAllTextTests.WriteDeck(directory.FullName, [CaptionScorePictureTests.ScorePng()], CaptionAllTextTests.ScoreSlide(0));
        Assert.True(await console.PrepareDeckAsync(path, 1));
        await console.ScorePreparation;
        await console.LyricsReading;
        Assert.Equal("하늘위에빛나는별", session.Deck!.Slides[0].Boxes.Single(box => box.Key == CaptionSession.RecognizedKey).Text);
    });
}
