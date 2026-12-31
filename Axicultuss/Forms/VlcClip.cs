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

	private static LibVLC library;
	private static bool looked;
	private static readonly Lock loading = new();

	/// <summary>libVLC itself, once for the program; null: its files are not there, or it does not start.</summary>
	internal static LibVLC Library
	{
		get
		{
			lock (loading)
			{
				if (looked) return library;
				looked = true;
				try
				{
					LibVLCSharp.Shared.Core.Initialize();
					library = new LibVLC("--no-video-title-show", "--no-osd");
				}
				catch (Exception ex) when (ex is VLCException or DllNotFoundException or BadImageFormatException or TypeInitializationException)
				{
					FrmMain.WriteDebugLog("libVLC: " + ex.Message);
				}
				return library;
			}
		}
	}

	// shortcut: libVLC has no balance, so a clip with one stays with DirectShow.
	internal static bool Plays(string file, int balance) =>
		!DShowLib.IsCaptureSource(file) && !Gf.IsAudioFile(file) && DShowLib.CentredBalance(balance) == 0;

	private readonly string file;
	private readonly MediaPlayer player;
	private readonly AutoResetEvent answered = new(false);
	private Media media;
	private bool pictures, closed;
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
		player.Vout += (_, e) => { if (e.Count > 0) { pictures = true; answered.Set(); } };
		player.TimeChanged += (_, _) => asked = -1;
		player.EndReached += (_, _) => { answered.Set(); Post(true); };
		player.EncounteredError += (_, _) => { answered.Set(); Post(false); };
	}

	private void Post(bool end)
	{
		int of = run;
		if (!closed && opened) try { Screen.BeginInvoke(() => { if (!closed && of == run) Over?.Invoke(end); }); } catch (InvalidOperationException) { }
	}

	private bool opened;
	private int run; // (a start: what an earlier one still tells is not of this one)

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
		using var media = new Media(Library, file);
		var read = Task.Run(() => media.Parse(MediaParseOptions.ParseLocal, Within));
		if (!Wait(read) || read.Result != MediaParsedStatus.Done) return false;
		if (media.Tracks.Where(t => t.TrackType == TrackType.Video).Select(t => (VideoTrack?)t.Data.Video).FirstOrDefault() is not { Width: > 0, Height: > 0 } video) return false;
		Seconds = media.Duration / 1000d;
		Picture = new((int)video.Width, (int)video.Height);
		Aspect = video.SarNum > 0 && video.SarDen > 0 ? new((int)(video.Width * video.SarNum), (int)(video.Height * video.SarDen)) : Picture;
		return Seconds > 0;
	}

	/// <summary>Plays from a place, or stands there (held). False: no picture came in time.</summary>
	internal bool Start(double from, bool held = false)
	{
		run++;
		opened = pictures = false;
		if (!Stop()) return false;
		media?.Dispose();
		media = new Media(Library, file);
		if (from > 0) media.AddOption(FormattableString.Invariant($":start-time={from:0.###}"));
		asked = from;
		answered.Reset();
		player.Volume = held ? 0 : volume;
		player.Play(media);
		answered.WaitOne(Within);
		if (!pictures) return false;
		opened = true;
		if (held)
		{
			player.SetPause(true);
			Place = from;
		}
		player.Volume = volume;
		return true;
	}

	/// <summary>Goes on from a place; a clip that is over starts anew.</summary>
	internal bool PlayFrom(double place)
	{
		if (player.State is not (VLCState.Playing or VLCState.Paused)) return Start(place);
		Place = place;
		Hold(false);
		return true;
	}

	internal void Hold(bool on) => player.SetPause(on);

	/// <summary>In seconds. (libVLC's clock moves in steps of about a quarter of a second.)</summary>
	internal double Place
	{
		get => asked is >= 0 and var place ? place : Math.Max(0, player.Time / 1000d);
		set
		{
			player.Time = (long)(value * 1000);
			asked = value;
		}
	}

	private int volume = 100;

	/// <summary>As loud as DirectShow plays the same percent: there (p/100)^1.25, here the cube.</summary>
	internal static int VolumeOf(int percent) => (int)Math.Round(100 * Math.Pow(Math.Clamp(percent, 0, 100) / 100d, 1.25 / 3));

	internal void SetVolume(int percent, bool muted) => player.Volume = volume = muted ? 0 : VolumeOf(percent);

	/// <summary>The rectangle the picture fills.</summary>
	internal void SetArea(Rectangle area)
	{
		Screen.Bounds = area;
		player.AspectRatio = $"{area.Width}:{area.Height}";
	}

	// Beside the UI's thread, which goes on answering libVLC's window meanwhile (a wait on this thread does).
	private static bool Wait(Task task)
	{
		try { return ((IAsyncResult)task).AsyncWaitHandle.WaitOne(2 * Within) && task.IsCompletedSuccessfully; }
		catch (ObjectDisposedException) { return false; }
	}

	private bool Stop() => Wait(Task.Run(player.Stop));

	public void Dispose()
	{
		if (closed) return;
		closed = true;
		Over = null;
		if (Stop()) // (one that does not stop is left as it is: its window may not go before it)
		{
			player.Dispose();
			media?.Dispose();
			Screen.Dispose();
		}
		else Screen.Hide();
	}
}
