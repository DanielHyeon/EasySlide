using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>a056: how far a caption's lyrics were sung, by what a recognizer heard of the singing.</summary>
public sealed class LyricsProgressTests
{
    private const string Lyrics = "하나님 말씀으로 만물을 지으신 후 그 만물 바라보시며";

    [Fact]
    public void NothingHeardIsNothingSung() => Assert.Equal(0, LyricsProgress.Of(Lyrics, ""));

    [Fact]
    public void TheLyricsHeardWholeAreSungThrough() => Assert.Equal(1, LyricsProgress.Of(Lyrics, "하나님 말씀으로 만물을 지으신 후 그 만물 바라보시며"));

    // Half the line heard is half sung, not more: what was not sung yet is not counted.
    [Fact]
    public void HalfTheLineHeardIsHalfSung() => Assert.InRange(LyricsProgress.Of(Lyrics, "하나님 말씀으로 만물을"), 0.4, 0.55);

    // As SenseVoice read the line in a recording: final consonants wrong, syllables missed, words run together.
    [Fact]
    public void ARoughReadingOfTheWholeLineStillReachesItsEnd() =>
        Assert.True(LyricsProgress.Of(Lyrics, "하나님 말씀 으로 만물 을 지르신 후 그 만 바라 보 시는") >= 0.8);

    [Fact]
    public void OtherWordsAreNotTheLyrics() =>
        Assert.True(LyricsProgress.Of(Lyrics, "천국은 마치 밭에 감추인 보화 땅 속에 묻힌 아무도 모르는 보석") < 0.5);

    // One syllable of the line's end heard by chance is no place in the line.
    [Fact]
    public void AStraySyllableOfTheEndIsNoPlace() => Assert.True(LyricsProgress.Of(Lyrics, "하나님 말씀으로 며") < 0.5);

    // A line sung twice in a caption: sung once, it is half sung.
    [Fact]
    public void ALineSungOnceOfTwoIsHalf() =>
        Assert.InRange(LyricsProgress.Of("아주 아주 보기 좋았더라 아주 아주 보기 좋았더라", "아주 아주 보기 좋았더라"), 0.45, 0.55);

    [Fact]
    public void TheNextCaptionsFirstWordsHeardMeanItBegan()
    {
        const string next = "만물 다 지으신 후 그 만물 다스릴 사람";
        Assert.True(LyricsProgress.Began(next, "심히 보기 좋았더라", "보기 좋았더라 만물 다 지으신 후 그"));
        Assert.False(LyricsProgress.Began(next, "심히 보기 좋았더라", "보기 좋았더라"));
        // (this caption has those words itself: singing it is not the next one beginning)
        Assert.False(LyricsProgress.Began("아주 아주 보기 좋았더라", "아주 아주 보기 좋았더라", "아주 아주 보기 좋았더라"));
    }
}

/// <summary>a056: the tracker with its real models (the VAD and the recognizer, run by the native library).</summary>
public sealed class SingingTrackerTests
{
    // shortcut: only on a PC where the models were fetched (the "auto" switch turned on once); a recording of singing
    // is not in the repository, so what is heard in one is checked by hand (a056 tasks).
    [Fact]
    public void WithItsModelsTheTrackerHearsNoLyricsInSilence()
    {
        if (!System.IO.File.Exists(System.IO.Path.Combine(SingingModels.Folder, SingingModels.Speech))) return;
        using var tracker = new SingingTracker(SingingModels.Folder);
        tracker.Listen("하나님 말씀으로 만물을 지으신 후", "그 만물 바라보시며");
        double sung = 0;
        var silence = new float[SingingTracker.Rate / 5];
        for (int i = 0; i < 25; i++) sung = tracker.Feed(silence); // five seconds
        Assert.Equal(0, sung);
        Assert.Equal("", tracker.Heard.Trim());
    }
}

/// <summary>a056: the caption tab's "auto" switch turns the caption when 80% of its lyrics were sung.</summary>
public sealed partial class CaptionConsoleTests
{
    private sealed class FakeSinging : ISingingListener
    {
        public List<(string Lyrics, string Next)> Told { get; } = [];
        public bool Disposed { get; private set; }
        public event Action<double, int>? Progress;
        public event Action<Exception>? Failed;
        public void Listen(string lyrics, string next) => Told.Add((lyrics, next));
        public void Sing(double sung, int caption) => Progress?.Invoke(sung, caption);
        public void Fail(Exception error) => Failed?.Invoke(error);
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public Task WithAutoOnAPageSungTo80PercentTurnsToTheNextOnce() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        var singing = new FakeSinging();
        console.StartSinging = (_, _) => Task.FromResult<ISingingListener>(singing);
        host.Show(Verses, ThreeVerses, 0);
        await Pump(console, 300);
        console.AutoNext.IsChecked = true;
        await Pump(console, 200);
        Assert.Equal([("첫째 절", "둘째 절")], singing.Told);

        singing.Sing(0.5, 1);
        await Pump(console, 100);
        Assert.Empty(host.PagesAsked); // not sung far enough
        Assert.EndsWith("50%", (string)console.AutoNext.Content);
        singing.Sing(0.8, 1);
        singing.Sing(0.9, 1); // (the same caption again: turned from once)
        await Pump(console, 300);
        Assert.Equal([1], host.PagesAsked);
        Assert.Equal(("둘째 절", "셋째 절"), singing.Told[^1]);

        singing.Sing(1, 1); // a progress of the page left: not this page's
        await Pump(console, 100);
        Assert.Equal([1], host.PagesAsked);
        singing.Sing(1, singing.Told.Count);
        await Pump(console, 300);
        Assert.Equal([1, 2], host.PagesAsked);
        Assert.Equal(("셋째 절", ""), singing.Told[^1]);
        singing.Sing(1, singing.Told.Count); // the last page: nowhere to turn
        await Pump(console, 100);
        Assert.Equal([1, 2], host.PagesAsked);

        console.AutoNext.IsChecked = false;
        Assert.True(singing.Disposed);
        Assert.Equal(CaptionText.Get("CaptionConsole", "AutoNextShort"), console.AutoNext.Content);

        // Turned on again: the new listener's first caption is followed.
        var again = new FakeSinging();
        console.StartSinging = (_, _) => Task.FromResult<ISingingListener>(again);
        host.Show(Verses, ThreeVerses, 0);
        await Pump(console, 300);
        console.AutoNext.IsChecked = true;
        await Pump(console, 200);
        again.Sing(0.85, 1);
        await Pump(console, 300);
        Assert.Equal([1, 2, 1], host.PagesAsked);
    });

    [Fact]
    public Task AListeningThatCannotStartOrEndsIsToldAndTheSwitchGoesOff() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        console.StartSinging = (_, _) => Task.FromException<ISingingListener>(new InvalidOperationException("no recording device"));
        console.AutoNext.IsChecked = true;
        await Pump(console, 200);
        Assert.False(console.AutoNext.IsChecked);
        Assert.Equal(CaptionText.Format("CaptionConsole", "SingingFailed", "no recording device"), console.Status.Text);

        var singing = new FakeSinging();
        console.StartSinging = (_, _) => Task.FromResult<ISingingListener>(singing);
        console.AutoNext.IsChecked = true;
        await Pump(console, 200);
        singing.Fail(new InvalidOperationException("device removed"));
        await Pump(console, 200);
        Assert.False(console.AutoNext.IsChecked);
        Assert.True(singing.Disposed);
        Assert.Equal(CaptionText.Format("CaptionConsole", "SingingFailed", "device removed"), console.Status.Text);
    });
}
