#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Axicultus.Module;
using Axicultus.Util;
using Xunit;
using Xunit.Abstractions;

namespace Axicultus.Tests;

// a116: the media keys, Space and Esc (the same rules as in the WPF app).
[Collection("Global presentation hooks")]
public sealed class MediaKeyTests(ITestOutputHelper output) : IDisposable
{
    private readonly HookManager.HookApi _original = HookManager.Platform;
    private readonly GlobalHookTests.FakeHookApi _api = new();
    private readonly List<MediaKeyAction> _done = [];

    public void Dispose()
    {
        HookManager.Platform = _original;
        _api.Dispose();
    }

    // The router behind a pretended keyboard hook.
    private void WithHook(KeyboardFront front, bool video, bool show, Action press, bool typing = false)
    {
        HookManager.Platform = _api;
        var router = new GlobalShortcutRouter(_ => false, (_, _) => { }, _done.Add)
        {
            Front = () => front, VideoOnScreen = () => video, ShowRunning = () => show, TypingText = () => typing,
        };
        HookManager.KeyDown += router.OnMediaKeyDown;
        HookManager.KeyUp += router.OnMediaKeyUp;
        try { press(); }
        finally
        {
            HookManager.KeyDown -= router.OnMediaKeyDown;
            HookManager.KeyUp -= router.OnMediaKeyUp;
        }
    }

    // Whether the focused window got the key's press and its release.
    private (bool Down, bool Up) Press(Keys key, Keys modifiers = Keys.None, int repeats = 0)
    {
        if ((modifiers & Keys.Control) != 0) _api.Held.Add(Keys.ControlKey);
        if ((modifiers & Keys.Shift) != 0) _api.Held.Add(Keys.ShiftKey);
        bool down = _api.Key(key, down: true) == _api.NextResult;
        for (int i = 0; i < repeats; i++) down |= _api.Key(key, down: true) == _api.NextResult;
        bool up = _api.Key(key, down: false) == _api.NextResult;
        _api.Held.Clear();
        return (down, up);
    }

    [Theory]
    [InlineData(true, true, false, "CloseVideo")]
    [InlineData(true, false, false, "CloseVideo")]
    [InlineData(false, true, true, "EndShow")]
    [InlineData(false, true, false, "EndShow")]
    [InlineData(false, false, true, "StopSound")]
    [InlineData(false, false, false, "None")]
    public void EscActsOnTheVideoThenTheShowThenTheSound(bool video, bool show, bool sound, string action) =>
        Assert.Equal(action, MediaKeys.ForEsc(video, show, sound).ToString());

    [Theory]
    [InlineData("D", KeyDirection.SpaceOne, KeyDirection.NextOne)] // lyrics
    [InlineData("B", KeyDirection.SpaceOne, KeyDirection.NextOne)]
    [InlineData("P", KeyDirection.SpaceOne, KeyDirection.SpaceOne)] // (PowerPoint's own next, with the clicks of the last slide)
    [InlineData("D", KeyDirection.PrevOne, KeyDirection.PrevOne)]
    public void SpaceIsTheNextSlide(string itemType, KeyDirection key, KeyDirection step) => Assert.Equal(step, MediaKeys.StepOf(itemType, key));

    // The key is the video's alone: neither its press nor its release (what the live panels act on) goes on to the focused
    // window, so nothing steps behind the video; a held key acts once.
    [Theory]
    [InlineData(Keys.Space, "PausePlay")]
    [InlineData(Keys.Enter, "PausePlay")]
    [InlineData(Keys.S, "StopPlaying")]
    [InlineData(Keys.M, "Mute")]
    [InlineData(Keys.Escape, "CloseVideo")]
    public void AVideoOnScreenTakesItsKeysOnceAPress(Keys key, string action)
    {
        WithHook(KeyboardFront.App, video: true, show: true, () =>
        {
            Assert.Equal((false, false), Press(key, repeats: 3));
            Assert.Equal((false, false), Press(key));
        });
        Assert.Equal([action, action], _done.ConvertAll(done => done.ToString()));
    }

    [Theory]
    [InlineData(Keys.Space)]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.S)]
    [InlineData(Keys.M)]
    [InlineData(Keys.Escape)] // (the main window's or the show window's own: ForEsc)
    public void WithNoVideoTheHookLeavesTheKeysToTheFocusedWindow(Keys key)
    {
        WithHook(KeyboardFront.App, video: false, show: true, () => Assert.Equal((true, true), Press(key)));
        Assert.Empty(_done);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void CtrlMPausesAndCtrlShiftMStops(bool inSlideShow, bool show)
    {
        WithHook(inSlideShow ? KeyboardFront.LiveDeck : KeyboardFront.App, video: false, show, () =>
        {
            Assert.Equal((false, false), Press(Keys.M, Keys.Control, repeats: 2));
            Assert.Equal((false, false), Press(Keys.M, Keys.Control | Keys.Shift));
        }, typing: true);
        Assert.Equal([MediaKeyAction.SoundPausePlay, MediaKeyAction.StopSound], _done);
    }

    [Fact]
    public void EscInTheLiveDecksSlideShowEndsTheShowAndNotPowerPointsAlone()
    {
        WithHook(KeyboardFront.LiveDeck, video: false, show: true, () => Assert.Equal((false, false), Press(Keys.Escape, repeats: 2)));
        Assert.Equal([MediaKeyAction.EndShow], _done);
        WithHook(KeyboardFront.LiveDeck, video: false, show: true, () => Assert.Equal((true, true), Press(Keys.Space)));
        Assert.Single(_done);
    }

    [Fact]
    public void AnotherProgramKeepsEscAndTheMusicKeys()
    {
        WithHook(KeyboardFront.Other, video: false, show: true, () =>
        {
            Assert.Equal((true, true), Press(Keys.Escape));
            Assert.Equal((true, true), Press(Keys.M, Keys.Control));
            Assert.Equal((true, true), Press(Keys.M, Keys.Control | Keys.Shift));
        });
        Assert.Empty(_done);
    }

    [Fact]
    public void TypingUnderAVideoKeepsTheLettersAndAShortcutIsNoMediaKey()
    {
        WithHook(KeyboardFront.App, video: true, show: true, () =>
        {
            foreach (var key in new[] { Keys.Space, Keys.Enter, Keys.S, Keys.M, Keys.Escape }) Assert.Equal((true, true), Press(key));
        }, typing: true);
        WithHook(KeyboardFront.App, video: true, show: true, () => Assert.Equal((true, true), Press(Keys.S, Keys.Control)));
        Assert.Empty(_done);
    }

    [Fact]
    public void TheStatusLineNamesTheSoundFile()
    {
        Assert.Equal("[1/3] song 1/4", FrmMain.MediaStatusText("[1/3] song 1/4", "", null));
        Assert.Equal("[1/3] song 1/4 - 00:05 [03:00]", FrmMain.MediaStatusText("[1/3] song 1/4", "00:05 [03:00]", null));
        string text = FrmMain.MediaStatusText("", "", @"C:\media\carol.mp3");
        Assert.Contains("carol.mp3", text);
        Assert.DoesNotContain(@"C:\media", text);
        Assert.StartsWith("[1/3] song 1/4 - ", FrmMain.MediaStatusText("[1/3] song 1/4", "", @"C:\media\carol.mp3"));
    }

    private const BindingFlags Part = BindingFlags.Instance | BindingFlags.NonPublic;

    // A minute of silence through the real player, its window hidden.
    private void WithSound(Action<FrmLaunchMediaPlayer> exercise)
    {
        bool present = Gf.WMP_Present;
        string file = Path.Combine(Path.GetTempPath(), $"axicultuss-silence-{Guid.NewGuid():N}.wav");
        UnseenAudioTests.WriteSilence(file, halfSeconds: 120);
        try
        {
            MonitorPresentationTests.RunOnSta(() =>
            {
                Gf.WMP_Present = true;
                using var player = new FrmLaunchMediaPlayer();
                if (player.PlayStandaloneFile(file, unseen: true) == 0)
                {
                    output.WriteLine("No sound device here: not checked.");
                    return;
                }
                Assert.Equal(file, player.UnseenFile);
                exercise(player);
            });
        }
        finally
        {
            Gf.WMP_Present = present;
            File.Delete(file);
        }
    }

    // (the main form cannot be made in a test: one without its constructor, with the player it holds)
    private static FrmMain MainFormWith(FrmLaunchMediaPlayer player)
    {
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
        GC.SuppressFinalize(form);
        typeof(FrmMain).GetField("_mediaPlayerWindow", Part)!.SetValue(form, player);
        return form;
    }

    [Fact]
    public void TheMusicKeysPausePlayAndStopASoundFile() => WithSound(player =>
    {
        var run = typeof(FrmMain).GetMethod("RunMediaKey", Part)!.CreateDelegate<Action<MediaKeyAction>>(MainFormWith(player));
        run(MediaKeyAction.SoundPausePlay);
        Assert.False(player.Remote_ItemPlayingStatus());
        Assert.True(player.InUse, "paused, still held");
        run(MediaKeyAction.SoundPausePlay);
        Assert.True(player.Remote_ItemPlayingStatus());
        bool showing = Gf.Show.Running;
        try
        {
            Gf.Show.Running = true; // in a show the player's keys are the slides'
            foreach (var key in PlayerKeys) run(MediaKeys.ForPlayer(key));
        }
        finally { Gf.Show.Running = showing; }
        Assert.True(player.Remote_ItemPlayingStatus());
        Assert.False(Muted(player));
        run(MediaKeyAction.CloseVideo);
        Assert.True(player.InUse);
        run(MediaKeyAction.StopSound);
        Assert.False(player.InUse);
        Assert.Null(player.UnseenFile);
    });

    private static readonly Keys[] PlayerKeys = [Keys.Space, Keys.Enter, Keys.S, Keys.M];

    private static bool Muted(FrmLaunchMediaPlayer player) => (bool)typeof(FrmLaunchMediaPlayer).GetField("standaloneMuted", Part)!.GetValue(player)!;

    // No show, a sound file alone: the keys act on it as on a video, and it can be played again at once.
    [Fact]
    public void WithNoShowTheSoundFileHasThePlayersKeys() => WithSound(player =>
    {
        Assert.False(Gf.Show.Running);
        string file = player.UnseenFile;
        var run = typeof(FrmMain).GetMethod("RunMediaKey", Part)!.CreateDelegate<Action<MediaKeyAction>>(MainFormWith(player));
        run(MediaKeys.ForPlayer(Keys.Space));
        Assert.False(player.Remote_ItemPlayingStatus());
        run(MediaKeys.ForPlayer(Keys.Enter));
        Assert.True(player.Remote_ItemPlayingStatus());
        run(MediaKeys.ForPlayer(Keys.M));
        Assert.True(Muted(player));
        run(MediaKeys.ForPlayer(Keys.S));
        Assert.False(player.InUse);
        Assert.NotEqual(0, player.PlayStandaloneFile(file, unseen: true));
        Assert.True(player.Remote_ItemPlayingStatus());
        Assert.False(player.Visible);
        run(MediaKeys.ForEsc(videoOnScreen: false, showRunning: false, soundFile: true));
        Assert.False(player.InUse);
    });

    // The main window uses the press and hides only its release: Windows and the hook see both, so the next press is a new one.
    [Fact]
    public void AKeyTheMainWindowUsedHidesOneRelease()
    {
        WithHook(KeyboardFront.App, video: false, show: false, () => Assert.Equal((true, true), Press(Keys.Space, repeats: 2)));
        var used = new UsedKeys();
        for (int press = 0; press < 2; press++)
        {
            used.Pressed(Keys.Space, used: true);
            Assert.False(used.Released(Keys.M));
            Assert.True(used.Released(Keys.Space));
        }
        Assert.False(used.Released(Keys.Space));
        used.Pressed(Keys.Space, used: true); // (released in another window)
        used.Pressed(Keys.Space, used: false);
        Assert.False(used.Released(Keys.Space));
    }

    // The Enter that starts a video went to a window: its repeats do not pause the video and its release is not swallowed.
    [Fact]
    public void AKeyHeldWhenTheHookStartsIsNoNewPress()
    {
        HookManager.Platform = _api;
        var router = new GlobalShortcutRouter(_ => false, (_, _) => { }, _done.Add) { VideoOnScreen = () => true };
        _api.Held.Add(Keys.Enter);
        router.ForgetHeldKeys();
        HookManager.KeyDown += router.OnMediaKeyDown;
        HookManager.KeyUp += router.OnMediaKeyUp;
        try
        {
            Assert.Equal((true, true), Press(Keys.Enter));
            Assert.Empty(_done);
            Assert.Equal((false, false), Press(Keys.Enter));
            Assert.Single(_done);
        }
        finally
        {
            HookManager.KeyDown -= router.OnMediaKeyDown;
            HookManager.KeyUp -= router.OnMediaKeyUp;
        }
    }

    [Fact]
    public void OnlyABoxThatTakesTextIsATextEntry() => MonitorPresentationTests.RunOnSta(() =>
    {
        using TextBox lookup = new(), holder = new() { ReadOnly = true };
        using var number = new NumericUpDown();
        using ComboBox typed = new(), chosen = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (Control box in new Control[] { lookup, number, number.Controls[1], typed }) Assert.True(FrmMain.IsTextEntry(box));
        foreach (Control box in new Control[] { holder, chosen }) Assert.False(FrmMain.IsTextEntry(box));
        Assert.False(FrmMain.IsTextEntry(null!));
    });

    // A clip with the window up that has played to its end: one press plays it again.
    [Fact]
    public void AnEndedClipPlaysAgainAtOnePress() => WithSound(player =>
    {
        var clip = (DShowLib)typeof(FrmLaunchMediaPlayer).GetField("DShowPlayer", Part)!.GetValue(player)!;
        player.ApplyOutputMonitor(new MonitorPlacement("", new(-32000, -32000, 10, 10), Enabled: true));
        Assert.NotEqual(0, player.PlayStandaloneFile(player.UnseenFile));
        player.Show();
        bool ended = false;
        clip.ClipEnded += (_, _) => ended = true;
        clip.SetCurrentPosition(59.5);
        var until = DateTime.Now.AddSeconds(10);
        while (!ended && DateTime.Now < until)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(10);
        }
        Assert.True(ended);
        Assert.True(player.Visible);
        player.PausePlayOrRestart();
        Assert.True(player.Remote_ItemPlayingStatus());
        player.PausePlayOrRestart();
        Assert.False(player.Remote_ItemPlayingStatus());
        player.PausePlayOrRestart();
        Assert.True(player.Remote_ItemPlayingStatus());
        player.Remote_StopShow();
    });

    // PowerPoint's slide show of the live deck is ours, its editing window is not (Ctrl+M is its new slide).
    [Theory]
    [InlineData(10, false, "LiveDeck")]
    [InlineData(20, false, "Other")]
    [InlineData(30, true, "App")]
    [InlineData(0, false, "Other")] // (no window in front, no slide show found)
    public void OnlyTheLiveSlideShowOfPowerPointIsOurs(int window, bool own, string front) =>
        Assert.Equal(front, MediaKeys.FrontOf(window, [10, 0], own).ToString());

    // With the player's window up (a video) the music keys do nothing.
    [Fact]
    public void TheMusicKeysLeaveAVideoAlone() => WithSound(player =>
    {
        player.ApplyOutputMonitor(new MonitorPlacement("", new(-32000, -32000, 10, 10), Enabled: true));
        player.Show();
        var run = typeof(FrmMain).GetMethod("RunMediaKey", Part)!.CreateDelegate<Action<MediaKeyAction>>(MainFormWith(player));
        run(MediaKeyAction.SoundPausePlay);
        run(MediaKeyAction.StopSound);
        Assert.True(player.Remote_ItemPlayingStatus());
        run(MediaKeyAction.PausePlay);
        Assert.False(player.Remote_ItemPlayingStatus());
        run(MediaKeyAction.StopPlaying);
        Assert.True(player.Visible);
        run(MediaKeyAction.PausePlay); // (from the start)
        Assert.True(player.Remote_ItemPlayingStatus());
        run(MediaKeyAction.CloseVideo);
        Assert.False(player.Visible);
    });

    // The output media button and Ctrl+M on a live item with sound of its own: the show window's player.
    [Fact]
    public void TheLiveItemsOwnSoundPausesPlaysAndStops() => WithSound(player =>
    {
        using var show = new FrmLaunchShow();
        var field = typeof(FrmLaunchShow).GetField("liveMediaWindow", Part)!;
        field.SetValue(show, player);
        string location = Gf.Show.MediaLocation;
        try
        {
            Gf.Show.MediaLocation = "carol.mp3";
            show.Remote_MediaItemPausePlay();
            Assert.False(player.Remote_ItemPlayingStatus());
            show.Remote_SoundPausePlay();
            Assert.True(player.Remote_ItemPlayingStatus());
            show.Remote_SoundStop();
            Assert.Null(field.GetValue(show));
            Assert.True(player.IsDisposed);
            show.Remote_MediaItemPausePlay(); // (nothing left to play)
        }
        finally { Gf.Show.MediaLocation = location; }
    });

    // What needs the real main form is read from its source, as OnAirTests does.
    [Theory]
    [InlineData("FrmLaunchShow.cs", "private void FormClosingCleanup()", "FrmMain.frmMain?.CloseMediaPlayer();")]
    [InlineData("FrmMain.Show.cs", "private void OutputBtnMedia_Click(", "PausePlayMedia();")]
    [InlineData("FrmMain.Show.cs", "internal void MoveToSlide(", "InDirection = MediaKeys.StepOf(InItem.Type, InDirection);")]
    [InlineData("FrmMain.MediaPlayer.cs", "private void WireMediaKeys()", "if (Gf.Show.Running) AddHookMediaPlayer();")]
    [InlineData("FrmMain.Show.cs", "int? slide = Gf.LivePP.ReadRunSlideNumber();", "NoticeEndedSlideShow();")]
    [InlineData("FrmMain.Show.cs", "private void NoticeEndedSlideShow()", "Gf.ReportPowerpointShowEnded(Gf.LivePP, Gf.LiveItem);")]
    [InlineData("FrmMain.Show.cs", "internal void LivePowerPointEnded()", "CloseMediaPlayer();")]
    [InlineData("FrmMain.LiveView.cs", "if (SoundFileAlone && MediaKeys.ForPlayer(keyData)", "_usedKeys.Pressed(keyData, used: true);")]
    [InlineData("FrmMain.LiveView.cs", "private bool EscStaysHere(", "IsTextEntry(Control.FromChildHandle(target))")]
    [InlineData("FrmMain.LiveView.cs", "protected override bool ProcessKeyPreview(", "_usedKeys.Released(")]
    [InlineData("FrmMain.Designer.cs", "OutputInfo.Name = \"OutputInfo\";", "OutputInfo.ReadOnly = true;")]
    [InlineData("FrmMain.LiveView.cs", "if (keyData == Keys.Escape && !SendRepeatGuard.IsAutoRepeat(msg) && !EscStaysHere(msg.HWnd)", "RunMediaKey(esc)")]
    public void TheFormsUseTheRules(string file, string after, string call) => OnAirTests.AssertCallFollows(file, after, call);
}
