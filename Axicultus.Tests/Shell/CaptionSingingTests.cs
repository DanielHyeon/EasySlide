using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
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

    // As heard in a recording of another song (a058): the next caption's first syllables are all in it, scattered.
    private const string OtherLyrics = "나의 영혼이 잠잠히 하나님만 바람이여 나의 구원이 그에게서 나오는도다";
    private const string OtherNext = "오직 그만이 나의 반석이시요 나의 구원이시요 나의 요새이시니";
    private const string OtherSong =
        "그  으로 만를 지으신 분 그만 바라볼쉐는 보기이 좋 았 더라 목에 좋았았 더라 난둘 다 지으신 분 그 만들 가 이 사랑 워모 그들 로 생 기고 우 만드 시도고 바라시";

    [Fact]
    public void TheNextCaptionsSyllablesScatteredInALongHearingAreNoBeginning() =>
        Assert.False(LyricsProgress.Began(OtherNext, OtherLyrics, OtherSong));

    [Fact]
    public void TheNextCaptionsFirstWordsAtTheEndOfALongHearingMeanItBegan() =>
        Assert.True(LyricsProgress.Began(OtherNext, OtherLyrics, OtherSong + " 오직 그만이 나의 반석이시요"));

    // The next caption's beginning is sung after this caption: heard long before the end, it was something else.
    [Fact]
    public void TheNextCaptionsFirstWordsHeardLongBeforeTheEndAreNoBeginning() =>
        Assert.False(LyricsProgress.Began(OtherNext, OtherLyrics, "오직 그만이 나의 반석이시요 " + OtherSong));
}

/// <summary>a056: the tracker with its real models (the VAD and the recognizer, run by the native library).</summary>
public sealed class SingingTrackerTests
{
    // shortcut: only when AXICULTUS_SINGING_MODELS names a folder with the models (the app fetches them to
    // %LOCALAPPDATA%\Axicultus\Singing; no test looks there by itself); a recording of singing
    // is not in the repository, so what is heard in one is checked by hand (a056 tasks).
    private sealed class SingingModelsFactAttribute : FactAttribute
    {
        public SingingModelsFactAttribute()
        {
            if (string.IsNullOrEmpty(Folder)) Skip = "Set AXICULTUS_SINGING_MODELS to a folder with the models of the singing tracker.";
        }
    }

    private static string Folder => System.Environment.GetEnvironmentVariable("AXICULTUS_SINGING_MODELS") ?? "";

    [SingingModelsFact]
    public void WithItsModelsTheTrackerHearsNoLyricsInSilence()
    {
        Assert.True(System.IO.File.Exists(System.IO.Path.Combine(Folder, SingingModels.Speech)), $"no {SingingModels.Speech} in '{Folder}'");
        using var tracker = new SingingTracker(Folder);
        tracker.Listen("하나님 말씀으로 만물을 지으신 후", "그 만물 바라보시며");
        double sung = 0;
        var silence = new float[SingingTracker.Rate / 5];
        for (int i = 0; i < 25; i++) sung = tracker.Feed(silence); // five seconds
        Assert.Equal(0, sung);
        Assert.Equal("", tracker.Heard.Trim());
    }
}

/// <summary>a058: quiet sound is brought up before the tracker's VAD and recognizer hear it.</summary>
public sealed class InputLevelTests
{
    private const int Second = SingingTracker.Rate;

    // A 440 Hz tone with this peak.
    private static float[] Tone(float peak, double seconds = 1)
    {
        var tone = new float[(int)(seconds * Second)];
        for (int i = 0; i < tone.Length; i++) tone[i] = peak * MathF.Sin(2 * MathF.PI * 440 * i / Second);
        return tone;
    }

    private static float Peak(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (float sample in samples) peak = Math.Max(peak, Math.Abs(sample));
        return peak;
    }

    // The sound levelled in calls of these sizes, taken in turn.
    private static float[] InCalls(float[] sound, params int[] sizes)
    {
        var level = new InputLevel();
        var output = new List<float>();
        for (int at = 0, call = 0; at < sound.Length; call++)
        {
            int size = Math.Min(sizes[call % sizes.Length], sound.Length - at);
            output.AddRange(level.Apply(sound.AsSpan(at, size)));
            at += size;
        }
        return [.. output];
    }

    [Fact]
    public void AQuietSoundIsBroughtUpOnceItsLevelIsKnown()
    {
        var quiet = Tone(0.02f);
        float[] level = new InputLevel().Apply(quiet);
        Assert.InRange(Peak(level.AsSpan(Second * 4 / 10)), 0.199, 0.201); // (0.02 brought up no more than 10 times)
        Assert.InRange(Peak(quiet), 0.0199, 0.0201); // (the caller's sound is not changed)
        Assert.InRange(Peak(new InputLevel().Apply(Tone(0.1f)).AsSpan(Second * 4 / 10)), 0.199, 0.201); // (brought up 2 times)
    }

    [Fact]
    public void ALoudSoundIsLeftAsItCame() => Assert.Equal(Tone(0.6f), new InputLevel().Apply(Tone(0.6f)));

    [Fact]
    public void SilenceStaysSilence() => Assert.All(new InputLevel().Apply(new float[Second]), s => Assert.Equal(0, s));

    [Fact]
    public void TheFirstFourTenthsOfASecondAreLeftAsTheyCame()
    {
        var quiet = Tone(0.02f);
        Assert.Equal(quiet.AsSpan(0, Second * 4 / 10).ToArray(), new InputLevel().Apply(quiet).AsSpan(0, Second * 4 / 10).ToArray());
    }

    [Fact]
    public void HowTheSoundIsCutIntoCallsChangesNothing()
    {
        float[] sound = [.. Tone(0.02f, 2), .. Tone(0.6f, 0.5), .. Tone(0.05f, 3)];
        sound[Second] = 0.8f;
        sound[Second * 3] = float.NaN;
        float[] whole = InCalls(sound, sound.Length);
        Assert.Equal(whole, InCalls(sound, 3200));
        Assert.Equal(whole, InCalls(sound, 480));
        Assert.Equal(whole, InCalls(sound, 7));
        Assert.Equal(whole, InCalls(sound, 1, 13, 160, 999, 4000, 7));
    }

    // A click or a drum hit (shorter than 0.2 s) sets no level: the singing after it stays brought up.
    [Theory]
    [InlineData(17200, 18000)] // 50 ms across two frames
    [InlineData(17500, 19900)] // 0.15 s across three frames
    public void AShortLoudBurstDoesNotLowerTheGain(int from, int to)
    {
        var quiet = Tone(0.02f, 3);
        var burst = (float[])quiet.Clone();
        for (int i = from; i < to; i++) burst[i] = 0.8f;
        float[] after = new InputLevel().Apply(burst).AsSpan(to).ToArray();
        Assert.Equal(new InputLevel().Apply(quiet).AsSpan(to).ToArray(), after);
        Assert.InRange(Peak(after), 0.199, 0.201);
    }

    // The gain is held while the levelled sound stays between 0.1 and 0.4, and set again (to bring it to 0.2) when it leaves.
    [Fact]
    public void TheGainIsHeldWhileTheSoundStaysInTheBand()
    {
        float[] level = InCalls([.. Tone(0.05f), .. Tone(0.08f), .. Tone(0.12f)], 160);
        Assert.InRange(Peak(level.AsSpan(Second / 2, Second / 2)), 0.199, 0.201); // (brought up 4 times)
        Assert.InRange(Peak(level.AsSpan(Second * 3 / 2, Second / 2)), 0.319, 0.321); // (still 4 times: 0.32 is inside)
        Assert.InRange(Peak(level.AsSpan(Second * 5 / 2, Second / 2)), 0.199, 0.201); // (0.48 was over: 0.2 / 0.12 times)
    }

    // The loud level falls by half in 10 seconds of sound (fed in short calls: the fall goes by the sound, not the calls).
    // After a loud second (0.6) it reaches 0.1, the band's foot, after log2(6) = 2.59 half-lives: at 26.9 s.
    [Fact]
    public void AQuietSoundAfterALoudOneIsBroughtUpSlowly()
    {
        float[] level = InCalls([.. Tone(0.6f), .. Tone(0.02f, 29)], 160);
        Assert.InRange(Peak(level.AsSpan(Second, Second)), 0.0199, 0.0201); // (brought up 1 time)
        Assert.InRange(Peak(level.AsSpan(Second * 25, Second)), 0.0199, 0.0201); // (the level 0.11: still in the band)
        Assert.InRange(Peak(level.AsSpan(Second * 28, Second)), 0.039, 0.041); // (the level under 0.1: 0.2 / 0.1 times)
    }

    [Fact]
    public void ANonFiniteSampleCountsAsZero()
    {
        var quiet = Tone(0.02f, 2);
        var broken = (float[])quiet.Clone();
        int[] at = [100, 5000, 20000];
        (quiet[at[0]], quiet[at[1]], quiet[at[2]]) = (0, 0, 0);
        (broken[at[0]], broken[at[1]], broken[at[2]]) = (float.NaN, float.PositiveInfinity, float.NegativeInfinity);
        float[] level = new InputLevel().Apply(broken);
        Assert.All(at, i => Assert.Equal(0, level[i]));
        Assert.Equal(new InputLevel().Apply(quiet), level);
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
        Assert.EndsWith("50%", console.ListeningText.Text); // the "listening" band under the steps
        Assert.Equal(Visibility.Visible, console.ListeningBand.Visibility);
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
        Assert.Equal(Visibility.Collapsed, console.ListeningBand.Visibility);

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
        // told on the record chip (one problem, one place), not in the status line
        Assert.Equal((ChipState.Problem, CaptionText.Get("CaptionConsole", "ChipRecordFailed"), "no recording device"),
            (console.RecordChip.State, console.RecordChip.Text, console.RecordChip.Detail));
        Assert.Equal("", console.Status.Text);

        var singing = new FakeSinging();
        console.StartSinging = (_, _) => Task.FromResult<ISingingListener>(singing);
        console.AutoNext.IsChecked = true;
        await Pump(console, 200);
        singing.Fail(new InvalidOperationException("device removed"));
        await Pump(console, 200);
        Assert.False(console.AutoNext.IsChecked);
        Assert.True(singing.Disposed);
        Assert.Equal((ChipState.Problem, "device removed"), (console.RecordChip.State, console.RecordChip.Detail));
    });
}
