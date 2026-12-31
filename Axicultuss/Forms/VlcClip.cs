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

	// shortcut: libVLC has no balance, and a repeat of its is black for a moment, so a clip with either stays with DirectShow. (One whose
	// repeat is switched on once libVLC has it goes to DirectShow at its end.)
	internal static bool Plays(string file, int balance, bool repeats) =>
		!DShowLib.IsCaptureSource(file) && !Gf.IsAudioFile(file) && DShowLib.CentredBalance(balance) == 0 && !repeats;

	private readonly string file;
	private readonly MediaPlayer player;
	private readonly System.Windows.Forms.Timer late = new() { Interval = Within };
	private Media media;
	private bool shown, held, stands, closed; // (shown: it has its video output. Before that libVLC takes neither a place nor a pause)
	private double? moved;
	private double asked = -1; // (the place set last, until the clock says one itself)

	/// <summary>The control the clip is drawn in; its place is DShowLib's.</summary>
	internal Panel Screen { get; } = new() { BackColor = Color.Black };

	/// <summary>Told on the UI's thread: the clip played to its end (true), or broke off.</summary>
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
		player.TimeChanged += (_, _) => asked = -1;
		player.EndReached += (_, _) => Post(() => Over?.Invoke(true));
		player.EncounteredError += (_, _) => Post(() => Over?.Invoke(false));
		late.Tick += (_, _) => Late();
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
	/// for it; without one in time the clip tells that it broke off.
	/// </summary>
	internal void Start(double from, bool stand = false)
	{
		int of = ++run;
		late.Stop();
		(shown, held, stands, moved) = (false, stand, stand, stand ? from : null);
		asked = from;
		if (media == null) Begin(from);
		else Behind(() => { player.Stop(); Post(() => Begin(from), of); }); // (a stop takes some tenths of a second)
	}

	private void Begin(double from)
	{
		media?.Dispose();
		media = new Media(Library, file);
		if (from > 0) media.AddOption(FormattableString.Invariant($":start-time={from:0.###}"));
		ApplyVolume();
		player.Play(media);
		late.Interval = Within;
		late.Start();
	}

	/// <summary>Goes on from a place; a clip that is over starts anew.</summary>
	internal void PlayFrom(double place)
	{
		if ((stands && !shown) || player.State is VLCState.Ended or VLCState.Stopped or VLCState.Error)
		{
			Start(place);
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
			if (shown) player.Time = (long)(value * 1000);
			else moved = value;
			asked = value;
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
