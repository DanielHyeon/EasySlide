using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LibVLCSharp.Shared;

namespace Axicultus;

/// <summary>
/// One video file played by libVLC in a control (a142). DShowLib asks it as it asks its own graph. DirectShow now and then ran a clip
/// without any picture; what libVLC cannot play goes back to it.
/// </summary>
internal sealed class VlcClip : IDisposable
{
	// How long a picture, or an answer of libVLC, is waited for, in milliseconds. This is the UI's thread.
	private const int Within = 1500;

	/// <summary>libVLC itself, once for the program; null: not loaded (yet), its files are not there, or it does not start.</summary>
	internal static LibVLC Library { get; private set; }

	/// <summary>At the program's start, beside the UI's thread: the first time on a PC it takes some ten seconds.</summary>
	internal static void Load()
	{
		try
		{
			LibVLCSharp.Shared.Core.Initialize();
			// (no search for subtitle files: in a full folder it held a clip's start for seconds, and one found would stand on the picture)
			Library = new LibVLC("--no-video-title-show", "--no-osd", "--no-sub-autodetect-file");
		}
		catch (Exception ex) when (ex is VLCException or DllNotFoundException or BadImageFormatException or TypeInitializationException)
		{
			FrmMain.WriteDebugLog("libVLC: " + ex.Message);
		}
	}

	// shortcut: libVLC has no balance, so a clip with one stays with DirectShow.
	internal static bool Plays(string file, int balance) =>
		!DShowLib.IsCaptureSource(file) && !Gf.IsAudioFile(file) && DShowLib.CentredBalance(balance) == 0;

	private readonly string file;
	private readonly MediaPlayer player;
	private readonly System.Windows.Forms.Timer late = new() { Interval = Within };
	private Media media;
	private bool shown, held, stands, closed; // (shown: it has its video output. Before that libVLC takes neither a place nor a pause)
	private double? moved;
	private double asked = -1; // (the place set last, until the clock says one itself)
	private bool loops; // (libVLC goes back to the clip's start by itself: told to it at a start, for all of that play)
	private double clock; // (the seconds it told last, or the place set since; 0: a start or a round)
	private long placed; // (when a place was set last)

	/// <summary>The control the clip is drawn in; its place is DShowLib's.</summary>
	internal Panel Screen { get; } = new() { BackColor = Color.Black };

	/// <summary>Told on the UI's thread: the clip played to its end (true; one that repeats by itself plays on), or broke off.</summary>
	internal event Action<bool> Over;

	internal double Seconds { get; private set; }
	internal Size Picture { get; private set; }
	internal Size Aspect { get; private set; }

	private VlcClip(string file)
	{
		this.file = file;
		player = new MediaPlayer(Library) { EnableMouseInput = false, EnableKeyInput = false };
		// (on libVLC's own threads: nothing of the player or of a window may be asked there)
		player.Vout += (_, e) => { if (e.Count > 0) Post(Shown); };
		player.TimeChanged += (_, e) => ClockTold(e.Time / 1000d);
		player.Buffering += (_, e) => { if (e.Cache <= 0) BufferEmptied(); };
		player.EndReached += (_, _) => Post(() => Over?.Invoke(true));
		player.EncounteredError += (_, _) => Post(() => Over?.Invoke(false));
		late.Tick += (_, _) => Late();
	}

	// What libVLC tells just after a place was set is of that place: its clock at once, before it goes there, and its buffer emptied, two or
	// three times for each place, playing or paused (within 0.1 s, measured).
	private bool JustPlaced => Environment.TickCount64 - placed < 250;

	private void ClockTold(double seconds)
	{
		if (JustPlaced) return;
		// (a round whose emptied buffer was not taken for one: just after a place set at the very end, or its file is shorter than it says)
		if (loops && seconds < 1 && clock > seconds + 1) GoneRound();
		(asked, clock) = (-1, seconds);
	}

	// At a round it empties its buffer, and only up to half a second later the clock says so. A drive that stalls empties it too, anywhere in
	// the clip: so only near its end, where the clock was told last 0.38 s before it at the most (120 rounds of 4 clips).
	private void BufferEmptied()
	{
		if (loops && !JustPlaced && clock > 0 && clock >= Seconds - 0.5) GoneRound();
	}

	private void GoneRound()
	{
		(asked, clock) = (0, 0); // (paused before the clock says it, the clip would be shown at its end)
		Post(() => Over?.Invoke(true));
	}

	private void Post(Action told, int? start = null)
	{
		int of = start ?? run;
		if (!closed) try { Screen.BeginInvoke(() => { if (!closed && of == run) told(); }); } catch (InvalidOperationException) { }
	}

	private int run; // (a start: what an earlier one still tells is not of this one)

	private void Late()
	{
		late.Stop();
		if (shown || stands) return;
		if (late.Interval == Within && player.State is (VLCState.Opening or VLCState.Buffering or VLCState.Playing))
		{
			late.Interval = Within / 3; // (it is at it: this thread may have been held, and the picture waits for it)
			late.Start();
			return;
		}
		Over?.Invoke(false);
	}

	private void Shown()
	{
		if (shown) return;
		shown = true;
		late.Stop();
		if (moved is { } place) Place = place;
		if (held) Hold(true);
		ApplyVolume();
	}

	/// <summary>The file, ready to be played in <paramref name="parent"/>; null when libVLC is not there or does not know the file.</summary>
	internal static VlcClip Open(string file, Control parent)
	{
		if (Library == null) return null;
		var clip = new VlcClip(file);
		if (!clip.Read())
		{
			clip.Dispose();
			return null;
		}
		parent.Controls.Add(clip.Screen);
		clip.player.Hwnd = clip.Screen.Handle;
		return clip;
	}

	private bool Read()
	{
		var media = new Media(Library, file);
		var read = Task.Run(() => media.Parse(MediaParseOptions.ParseLocal, Within));
		try
		{
			// (a limit of our own too: a drive that does not answer would hold this thread)
			if (!read.Wait(Within + 500) || read.Result != MediaParsedStatus.Done) return false;
			if (media.Tracks.Where(t => t.TrackType == TrackType.Video).Select(t => (VideoTrack?)t.Data.Video).FirstOrDefault() is not { Width: > 0, Height: > 0 } video) return false;
			Seconds = media.Duration / 1000d;
			Picture = new((int)video.Width, (int)video.Height);
			Aspect = video.SarNum > 0 && video.SarDen > 0 ? new((int)(video.Width * video.SarNum), (int)(video.Height * video.SarDen)) : Picture;
			return Seconds > 0;
		}
		finally
		{
			read.ContinueWith(_ => media.Dispose(), TaskScheduler.Default);
		}
	}

	// What may take a while, or must wait for libVLC, one after the other beside the UI's thread: a stop of a player that is gone ends the program.
	private void Behind(Action act) => behind = behind.ContinueWith(_ => act(), TaskScheduler.Default);
	private Task behind = Task.CompletedTask;

	/// <summary>
	/// Plays from a place, or stands there without a sound (<paramref name="stand"/>). Its first picture comes later, as this thread must go on
	/// for it; without one in time the clip tells that it broke off. <paramref name="repeats"/>: libVLC repeats it, with no black between.
	/// </summary>
	internal void Start(double from, bool stand = false, bool repeats = false)
	{
		int of = ++run;
		late.Stop();
		(shown, held, stands, moved) = (false, stand, stand, stand ? from : null);
		(asked, clock) = (from, 0);
		// shortcut: libVLC would repeat from the place it began at, so a clip begun elsewhere is started anew at its first end (black for 0.3 s, once).
		loops = repeats && from <= 0;
		if (media == null) Begin(from);
		else Behind(() => { player.Stop(); Post(() => Begin(from), of); }); // (a stop takes some tenths of a second)
	}

	private void Begin(double from)
	{
		media?.Dispose();
		media = new Media(Library, file);
		// (with more, a pause leaves one of them waiting for room for a picture; after 1 s it gives the picture up, and when the clip goes on
		// those after it are damaged up to the next key picture. The graphics card decodes: a clip starts no later with one)
		// shortcut: one thread also for a file the card cannot decode; 4K was in time on the dev PC, to be looked at again for a slow one.
		media.AddOption(":avcodec-threads=1");
		if (from > 0) media.AddOption(FormattableString.Invariant($":start-time={from:0.###}"));
		if (loops) media.AddOption(":input-repeat=65535"); // (the most it takes; after these the clip is over and started anew)
		ApplyVolume();
		player.Play(media);
		late.Interval = Within;
		late.Start();
	}

	/// <summary>It has to be started anew to play.</summary>
	internal bool IsOver => player.State is VLCState.Ended or VLCState.Stopped or VLCState.Error;

	/// <summary>Its end without a repeat: it stands on its first picture, silent.</summary>
	internal void Stand()
	{
		if (IsOver)
		{
			Start(0, stand: true);
			return;
		}
		(stands, asked) = (true, 0); // (it has just gone round by itself)
		ApplyVolume();
		Hold(true);
	}

	/// <summary>Goes on from a place; a clip that is over starts anew.</summary>
	internal void PlayFrom(double place, bool repeats)
	{
		if ((stands && !shown) || IsOver)
		{
			Start(place, repeats: repeats);
			return;
		}
		Place = place;
		Hold(false);
	}

	internal void Hold(bool on)
	{
		held = on;
		if (shown) player.SetPause(on);
		if (on) return;
		stands = false;
		ApplyVolume();
	}

	/// <summary>In seconds. (libVLC's clock moves in steps of about a quarter of a second.)</summary>
	internal double Place
	{
		get => asked is >= 0 and var place ? place : Math.Max(0, player.Time / 1000d);
		set
		{
			(placed, asked, clock) = (Environment.TickCount64, value, value);
			if (shown) player.Time = (long)(value * 1000);
			else moved = value;
		}
	}

	private int volume = 100;

	/// <summary>As loud as DirectShow plays the same percent: there (p/100)^1.25, here the cube.</summary>
	internal static int VolumeOf(int percent) => (int)Math.Round(100 * Math.Pow(Math.Clamp(percent, 0, 100) / 100d, 1.25 / 3));

	internal void SetVolume(int percent, bool muted)
	{
		volume = muted ? 0 : VolumeOf(percent);
		ApplyVolume();
	}

	private void ApplyVolume() => player.Volume = stands ? 0 : volume; // (one that only stands on its first picture was played for it)

	/// <summary>The rectangle the picture fills.</summary>
	internal void SetArea(Rectangle area)
	{
		Screen.Bounds = area;
		player.AspectRatio = $"{area.Width}:{area.Height}";
	}

	/// <summary>Out of its window at once; libVLC closes it beside the UI's thread, which goes on answering for its window meanwhile.</summary>
	public void Dispose()
	{
		if (closed) return;
		closed = true;
		Over = null;
		late.Dispose();
		Screen.Parent = null;
		Behind(() =>
		{
			player.SetPause(true); // (silent before the stop, which takes a while)
			player.Stop();
			player.Dispose();
			media?.Dispose();
			try { Screen.BeginInvoke(Screen.Dispose); } catch (InvalidOperationException) { }
		});
	}
}
