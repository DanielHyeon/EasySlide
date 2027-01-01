#define DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;
using DirectShowLib;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

	internal class DShowLib : Control
	{
    private const int VolumeFull = 0;

		private const int VolumeSilence = -10000;

		private const int WM_GRAPHNOTIFY = 32769;

		public int VolumeStored = 2000;

		private IGraphBuilder graphBuilder = null;

		private IMediaControl mediaControl = null;

		// A video file on the output is played by libVLC in place of the graph (a142); null: the graph plays, or nothing is open.
		private VlcClip vlc;

		/// <summary>The next clip may be libVLC's: a video file without a balance (a142; the operator's play on the output too, a143).</summary>
		internal bool MayBeVlc;

		/// <summary>libVLC plays the clip.</summary>
		internal bool IsVlc => vlc != null;

		private static readonly HashSet<string> toldWithoutVlc = [];

		private IMediaEventEx mediaEventEx = null;

		private IVideoWindow videoWindow = null;

		private IBasicAudio basicAudio = null;

		private IBasicVideo2 basicVideo2 = null;

		private IMediaSeeking mediaSeeking = null;

		private IVideoFrameStep frameStep = null;

		private ICaptureGraphBuilder2 captureGraphBuilder = null;

		public IMediaPosition mediaPosition = null;

		public string newFilename = string.Empty;

		public string curFilename = string.Empty;

		/// <summary>The capture device a "&lt;&lt;Capture&gt;&gt;" clip plays, by path (a069): never another one. Null or "" when none is known.</summary>
		internal string CaptureDevicePath;

		/// <summary>The capture device's name for the status (the path's own name while it is connected).</summary>
		internal string CaptureDeviceName = "";

		/// <summary>Told of the capture's state on the UI thread: the status text and whether the device is lost (a069).</summary>
		internal Action<Func<string>, bool> CaptureReport;

		// Tries the capture device again while it is missing or lost (a069: unplugged and plugged back on the same path).
		private System.Windows.Forms.Timer reconnectTimer;

		// Whether this player holds the camera ownership (a069: OBS or the app, one local owner).
		private bool ownsCamera;

		public bool isVideo = false;

		public int currentVolume = 0;

		public bool isWidescreen = false;

		private IntPtr hDrain = IntPtr.Zero;

		public PlayState currentState = PlayState.Stopped;

		public bool LoopClip = false;

		public int PreviousMediaStoppedPosition = 0;

		public bool ResumeFromPreviousPosition = false;

		/// <summary>Where the next play of a file begins, in seconds (a140); used once.</summary>
		internal double StartAt;

		public int Default_Left = 0;

		public int Default_Top = 0;

		public int Default_Width = 0;

		public int Default_Heigth = 0;

		public VAlign Default_Align = VAlign.Centre;

		public int Media_Width = 0;

		public int Media_Height = 0;

		public MouseButtons MouseBtnPressed = MouseButtons.Left;

		/// <summary>A media file played to its end and does not loop, or its graph aborted. Raised while the graph's events are read: post any call that closes the clip.</summary>
		internal event EventHandler ClipEnded;

		/// <summary>The error (HRESULT) that ended the last clip; 0 for its end.</summary>
		internal int AbortError { get; private set; }

		// One for the process: a Cursor made from an icon handle does not own it, so one per instance leaked a handle.
		internal static readonly Cursor HiddenCursor = CreateHiddenCursor();

		private static Cursor CreateHiddenCursor()
		{
			using Bitmap bitmap = new(55, 25);
			return new Cursor(bitmap.GetHicon());
		}

		public DShowLib()
		{
			// Black around a video kept in its aspect (a069: a 4:3 webcam on a 16:9 screen gets black bars).
			BackColor = Color.Black;
			Cursor = HiddenCursor;
			base.MouseDown += DShowLib_MouseDown;
			base.MouseUp += DShowLib_MouseUp;
    }

		private void DShowLib_MouseDown(object sender, MouseEventArgs e)
		{
			MouseBtnPressed = e.Button;
			ForeColor = Color.Red;
		}

		private void DShowLib_MouseUp(object sender, MouseEventArgs e)
		{
			ForeColor = Color.Blue;
		}

		public void SetDefaultSize(int l, int t, int w, int h, VAlign a)
		{
			Default_Left = l;
			Default_Top = t;
			Default_Width = w;
			Default_Heigth = h - 1;
			Default_Align = a;
		}

		private void SetPlayState(PlayState InState)
		{
			currentState = InState;
			ForeColor = ((ForeColor == Color.Black) ? Color.White : Color.Black);
		}

		public void OpenClip()
		{
			try
			{
				if (!(newFilename == string.Empty))
				{
					if (currentState != PlayState.Running || !ResumeFromPreviousPosition)
					{
						CloseClip();
						if (DataUtil.Left(newFilename, "<<Capture>>".Length) == "<<Capture>>")
						{
							CaptureVideo();
						}
						else
						{
							PlayMovieInWindow(newFilename);
						}
					}
					curFilename = newFilename;
				}
			}
			catch
			{
				CloseClip();
			}
			finally
			{
				StartAt = 0; // (of this play only, also when it failed)
			}
		}

		private void PlayMovieInWindow(string filename)
		{
			int hr = 0;
			if (MayBeVlc && OpenVlc(filename)) return;
			if (!(filename == string.Empty))
			{
				OpenInterfaces();
				hr = graphBuilder.RenderFile(filename, null);
				DsError.ThrowExceptionForHR(hr);
				int visibilityResult = CheckVisibility();
				hr = mediaEventEx.SetNotifyWindow(base.Handle, 32769, IntPtr.Zero);
				DsError.ThrowExceptionForHR(hr);
				if (isVideo)
				{
					try
					{
						hr = videoWindow.put_Owner(base.Handle);
						DsError.ThrowExceptionForHR(hr);
						hr = videoWindow.put_WindowStyle(WindowStyle.Child | WindowStyle.ClipSiblings | WindowStyle.ClipChildren);
						DsError.ThrowExceptionForHR(hr);
						// Position the video window before showing it, so it never
						// appears at its default size and then jumps into place.
						int sizeResult = InitVideoWindow();
						Update(); // (black: a video window without a picture yet shows what was painted under it)
						hr = videoWindow.put_Visible(OABool.True);
						DsError.ThrowExceptionForHR(hr);
						DsError.ThrowExceptionForHR(sizeResult);
						GetFrameStepInterface();
					}
					catch
					{
					}
				}
				else
				{
					hr = InitPlayerWindow();
					DsError.ThrowExceptionForHR(hr);
				}
				GetReady(StartAt); // (before it runs: nothing of the file's start is seen or heard)
				ApplyVolumeSettings(muted); // (a muted clip was heard until its volume was set)
				hr = mediaControl.Run();
				DsError.ThrowExceptionForHR(hr);
				if (ResumeFromPreviousPosition)
				{
					SetCurrentPosition(PreviousMediaStoppedPosition);
				}
				SetPlayState(PlayState.Running);
			}
		}

		// False: the graph plays it, as before a142.
		private bool OpenVlc(string filename)
		{
			string why = VlcClip.Library == null ? "not there, or not loaded yet" : "could not open it";
			try
			{
				vlc = VlcClip.Open(filename, this);
				if (vlc != null)
				{
					vlc.Over += VlcIsOver;
					vlc.Screen.Cursor = HiddenCursor;
					isVideo = true;
					InitVideoWindow();
					Update(); // (black until its first picture)
					vlc.SetVolume(volumePercent, muted);
					vlc.Start(ResumeFromPreviousPosition ? PreviousMediaStoppedPosition : StartAt, repeats: LoopClip);
					SetPlayState(PlayState.Running);
					return true;
				}
			}
			catch (Exception ex)
			{
				CloseVlc();
				isVideo = false;
				why = ex.Message;
			}
			TellWithoutVlc(filename, why);
			return false;
		}

		private static void TellWithoutVlc(string filename, string why)
		{
			FrmMain.WriteDebugLog($"libVLC: {why}: {filename}");
			if (toldWithoutVlc.Add(VlcClip.Library == null ? "" : filename)) FrmMain.ReportErrorNotice(UiText.Format(nameof(FrmMain), "MediaWithoutVlc", System.IO.Path.GetFileName(filename)));
		}

		private void CloseVlc()
		{
			vlc?.Dispose();
			vlc = null;
		}

		// The graph plays the clip on from a place: libVLC lost it, or it has a balance now.
		private void GoOnWithoutVlc(double place)
		{
			var state = currentState;
			CloseVlc();
			(MayBeVlc, ResumeFromPreviousPosition, StartAt) = (false, false, place);
			OpenClip();
			if (state != PlayState.Running) PauseClip();
			if (currentState is PlayState.Running or PlayState.Paused) return;
			AbortError = unchecked((int)0x80004005); // E_FAIL
			ClipEnded?.Invoke(this, EventArgs.Empty);
		}

		// As the graph's events: the end stands on the clip's first picture, or the clip repeats.
		private void VlcIsOver(bool end)
		{
			if (end && LoopClip)
			{
				if (!vlc.IsOver) return; // (libVLC has gone round by itself)
				vlc.Start(0, repeats: true); // (it was not told of the repeat at its start)
				if (currentState == PlayState.Paused) vlc.Hold(true);
				return;
			}
			if (end)
			{
				vlc.Stand();
				AbortError = 0;
				ClipEnded?.Invoke(this, EventArgs.Empty);
				return;
			}
			TellWithoutVlc(newFilename, "no picture in time, or broke off");
			GoOnWithoutVlc(vlc.Place);
		}

		/// <summary>How long a video may take to have its first picture ready, in milliseconds.</summary>
		internal static int ReadyWithin = 1500;

		/// <summary>The clip that runs had its first picture ready before it ran (a141).</summary>
		internal bool StartedReady { get; private set; }

		// The clip at its place with its picture ready. A graph that runs at once loses what comes before the clip's next key picture;
		// not so when it was ready once, its window seen, and is then set to its place; set once, 1 start in 10 still did (measured, a141).
		// Within a time: this is the UI's thread.
		private void GetReady(double start)
		{
			StartedReady = false;
			if (!isVideo)
			{
				if (start > 0) SetCurrentPosition(start);
				return;
			}
			mediaControl.Pause();
			bool ready = PictureReady();
			for (int time = 0; time < 2; time++)
			{
				SetCurrentPosition(start);
				ready = ready && PictureReady();
			}
			StartedReady = ready;
			if (!StartedReady) FrmMain.ReportErrorNotice(UiText.Format(nameof(FrmMain), "MediaStartedUnready", System.IO.Path.GetFileName(newFilename)));

			bool PictureReady() => ReadyWithin >= 0 && mediaControl.GetState(ReadyWithin, out _) == 0;
		}

		private void OpenInterfaces()
		{
			graphBuilder = (IGraphBuilder)new FilterGraph();
			captureGraphBuilder = (ICaptureGraphBuilder2)new CaptureGraphBuilder2();
			mediaControl = (IMediaControl)graphBuilder;
			mediaEventEx = (IMediaEventEx)graphBuilder;
			mediaSeeking = (IMediaSeeking)graphBuilder;
			mediaPosition = (IMediaPosition)graphBuilder;
			basicVideo2 = (IBasicVideo2)graphBuilder;
			videoWindow = (IVideoWindow)graphBuilder;
			basicAudio = (IBasicAudio)graphBuilder;
		}

		public void CloseClip()
		{
			int stopResult = 0;
			PauseClip();
			if (DataUtil.Left(newFilename, "<<Capture>>".Length) == "<<Capture>>")
			{
				PreviousMediaStoppedPosition = GetCurrentPosition();
			}
			if (mediaControl != null)
			{
				stopResult = mediaControl.Stop();
			}
			SetPlayState(PlayState.Stopped);
			isVideo = false;
			CloseInterfaces();
			EndCapture();
			captureState = "";
			CaptureHeld = false;
			SetPlayState(PlayState.Init);
			Media_Width = 0;
			Media_Height = 0;
			InitPlayerWindow();
		}

		public void StopClip()
		{
			int hr = 0;
			DsLong pCurrent = new(0L);
			if (mediaControl != null && mediaSeeking != null && (currentState == PlayState.Paused || currentState == PlayState.Running))
			{
				hr = mediaControl.Stop();
				SetPlayState(PlayState.Stopped);
				hr = mediaSeeking.SetPositions(pCurrent, AMSeekingSeekingFlags.AbsolutePositioning, null, AMSeekingSeekingFlags.NoPositioning);
				hr = mediaControl.Pause();
			}
		}

		public int InitVideoWindow()
		{
			bool capture = IsCaptureSource(newFilename);
			if (vlc != null)
			{
				Dock = DockStyle.Fill;
				vlc.SetArea(FitVideo(new Rectangle(Default_Left, Default_Top, Default_Width, Default_Heigth), vlc.Picture.Width, vlc.Picture.Height,
					vlc.Aspect.Width, vlc.Aspect.Height, isWidescreen, Default_Align));
				(Media_Width, Media_Height) = (vlc.Picture.Width, vlc.Picture.Height);
				return 0;
			}
			if (videoWindow == null || basicVideo2 == null)
			{
				DebugMessage("InitVideoWindow Quit: no video window");
				return 0;
			}
			int hr = basicVideo2.GetVideoSize(out int pWidth, out int pHeight);
			DebugMessage("InitVideoWindow Invideo " + pWidth + " " + pHeight);
			if (hr == -2147220971)
			{
				DebugMessage("InitVideoWindow Quit: GetVideoSize Error");
				return 0;
			}
			hr = basicVideo2.GetPreferredAspectRatio(out int plAspectX, out int plAspectY);
			if (hr == -2147220971)
			{
				DebugMessage("InitVideoWindow Quit: GetPreferredAspectRatio Error");
				return 0;
			}
			if (pWidth <= 0 || pHeight <= 0)
			{
				DebugMessage("Cannot continue with video because of invalid video size");
				return -1;
			}
			// A capture keeps its own aspect (a069): it was sized from the player's area before, so a 4:3 webcam was stretched.
			var window = FitVideo(new Rectangle(Default_Left, Default_Top, Default_Width, Default_Heigth), pWidth, pHeight,
				plAspectX, plAspectY, isWidescreen && !capture, Default_Align);
			double videoAspectRatio = (double)window.Width / Math.Max(1, window.Height);
			if (window.Width == Default_Width)
				pHeight = (int)(pWidth / videoAspectRatio);
			else
				pWidth = (int)(pHeight * videoAspectRatio);
			Media_Width = pWidth;
			Media_Height = pHeight;
			DebugMessage("Final Media Size: " + Media_Width + " " + Media_Height);
			// Setting Dock lays the control out synchronously. Application.DoEvents()
			// used to follow here; it let queued input (e.g. the media hot keys) re-enter
			// OpenClip/CloseClip while the graph was still being built.
			Dock = DockStyle.Fill;
			hr = videoWindow.SetWindowPosition(window.Left, window.Top, window.Width, window.Height);
			OABool hideCursor = OABool.True;
			videoWindow.HideCursor(hideCursor);
			return hr;
		}

		/// <summary>
		/// The video window in the player's area: the video's aspect (its size, or the aspect it prefers; 16:9 when forced and the
		/// clip is not 16:9 already), as large as fits, centred across and placed down by the alignment. Never stretched.
		/// </summary>
		internal static Rectangle FitVideo(Rectangle area, int videoWidth, int videoHeight, int aspectX, int aspectY, bool forceWide, VAlign align)
		{
			double aspect = aspectX == 16 && aspectY == 9 ? 16d / 9
				: forceWide ? 16d / 9
				: aspectX > 0 && aspectY > 0 ? (double)aspectX / aspectY
				: (double)videoWidth / videoHeight;
			if ((double)area.Width / area.Height < aspect)
			{
				int height = (int)(area.Width / aspect);
				int top = align == VAlign.Top ? area.Top : align == VAlign.Centre ? area.Top + (area.Height - height) / 2 : area.Top + area.Height - height;
				return new Rectangle(area.Left, top, area.Width, height);
			}
			int width = (int)(area.Height * aspect);
			return new Rectangle(area.Left + (area.Width - width) / 2, area.Top, width, area.Height);
		}

		public string GetVideoSize()
		{
			if (Media_Width > 0)
			{
				return Media_Width + " x " + Media_Height;
			}
			return "";
		}

		private int CheckVisibility()
		{
			int hr = 0;
			if (videoWindow == null || basicVideo2 == null)
			{
				isVideo = false;
				return -1;
			}
			isVideo = true;
			hr = videoWindow.get_Visible(out OABool _);
			if (hr < 0)
			{
				if (hr == -2147467262)
				{
					isVideo = false;
				}
				else
				{
					DsError.ThrowExceptionForHR(hr);
				}
			}
			return hr;
		}

		private bool GetFrameStepInterface()
		{
			// The graph's own RCW seen through another interface: releasing it here released the whole graph
			// (InvalidComObjectException at the next call) when the graph cannot step. CloseInterfaces releases it.
			IVideoFrameStep videoFrameStep = (IVideoFrameStep)graphBuilder;
			if (videoFrameStep.CanStep(0, null) == 0)
			{
				frameStep = videoFrameStep;
				return true;
			}
			return false;
		}

		public void CloseInterfaces()
		{
			int hr = 0;
			CloseVlc();
			// (not StopWhenReady: it stops later, on the graph's own thread, which then met a graph already released and took the program down)
			mediaControl?.Stop();
			SetPlayState(PlayState.Stopped);
			lock (this)
			{
				if (videoWindow != null)
				{
					try
					{
						hr = videoWindow.put_Visible(OABool.False);
						DsError.ThrowExceptionForHR(hr);
					}
					catch
					{
					}
					try
					{
						hr = videoWindow.put_Owner(IntPtr.Zero);
						DsError.ThrowExceptionForHR(hr);
					}
					catch
					{
					}
					try
					{
						if (mediaEventEx != null)
						{
							hr = mediaEventEx.SetNotifyWindow(IntPtr.Zero, 0, IntPtr.Zero);
							DsError.ThrowExceptionForHR(hr);
						}
					}
					catch
					{
					}
				}
				if (mediaSeeking != null)
				{
					mediaSeeking = null;
				}
				if (mediaPosition != null)
				{
					mediaPosition = null;
				}
				if (basicAudio != null)
				{
					basicAudio = null;
				}
				if (basicVideo2 != null)
				{
					basicVideo2 = null;
				}
				if (frameStep != null)
				{
					frameStep = null;
				}
				if (mediaControl != null)
				{
					mediaControl = null;
				}
				if (mediaEventEx != null)
				{
					mediaEventEx = null;
				}
				if (videoWindow != null)
				{
					videoWindow = null;
				}
				if (graphBuilder != null)
				{
					try
					{
						Marshal.ReleaseComObject(graphBuilder);
						graphBuilder = null;
					}
					catch
					{
					}
				}
				if (captureGraphBuilder != null)
				{
					try
					{
						Marshal.ReleaseComObject(captureGraphBuilder);
						captureGraphBuilder = null;
					}
					catch
					{
					}
				}
				//GC.Collect();
			}
		}

		public void PausePlayClip()
		{
			if (vlc == null && mediaControl == null)
			{
				return;
			}
			if (currentState is PlayState.Paused or PlayState.Stopped)
			{
				if (RunIt())
				{
					SetPlayState(PlayState.Running);
				}
			}
			else if (HoldIt())
			{
				SetPlayState(PlayState.Paused);
			}
		}

		private bool RunIt()
		{
			vlc?.Hold(false);
			return vlc != null || mediaControl?.Run() >= 0;
		}

		private bool HoldIt()
		{
			vlc?.Hold(true);
			return vlc != null || mediaControl?.Pause() >= 0;
		}

		public void PlayClip()
		{
			if (currentState == PlayState.Paused && RunIt())
			{
				SetPlayState(PlayState.Running);
			}
		}

		public void PauseClip()
		{
			if (currentState == PlayState.Running && HoldIt())
			{
				SetPlayState(PlayState.Paused);
			}
		}

		/// <summary>The volume in percent; muted: kept for the end of the mute, and nothing is heard of it.</summary>
		public void SetVolume(int InVolume, bool Muted = false)
		{
			if (InVolume is < 0 or > 100)
			{
				InVolume = 20;
			}
			VolumeStored = PercentToLog(InVolume);
			volumePercent = InVolume;
			ApplyVolumeSettings(Muted);
		}

		private static int PercentToLog(int InPct)
		{
			if (InPct is < 0 or > 100)
			{
				InPct = 50;
			}
			double adjustedPercent = (double)InPct + 0.01;
			return (int)(Math.Log10(adjustedPercent / 100.0) * 2500.0);
		}

		private int volumePercent = 100;
		private bool muted;

		private void ApplyVolumeSettings(bool Muted)
		{
			currentVolume = Muted ? VolumeSilence : VolumeStored;
			muted = Muted;
			vlc?.SetVolume(volumePercent, Muted);
			int plVolume = 0;
			basicAudio?.get_Volume(out plVolume);
			basicAudio?.put_Volume(currentVolume);
		}

		public void SetWideScreen(bool InMode, bool ResizeWindow)
		{
			isWidescreen = InMode;
			if (ResizeWindow)
			{
				InitVideoWindow();
			}
		}

		/// <summary>A saved balance as it is played and shown: -1, an old "no balance", is the middle.</summary>
		internal static int CentredBalance(int saved) => saved == -1 ? 0 : saved;

		/// <summary>The quieter side's attenuation in 1/100 dB for a balance of -100 (left only) to 100: that side plays 100 - |balance| % of the full level.</summary>
		internal static int BalanceAttenuation(int balance) => Math.Abs(CentredBalance(balance)) switch
		{
			> 100 => 0,
			100 => 100 * balance, // (silent)
			var share => Math.Sign(balance) * (int)(-2000 * Math.Log10(1 - share / 100d))
		};

		public void SetBalance(int InBalance)
		{
			if (vlc != null && CentredBalance(InBalance) != 0) GoOnWithoutVlc(vlc.Place);
			basicAudio?.put_Balance(BalanceAttenuation(InBalance));
		}

		public int SetMute(bool SetMuteOn)
		{
			muted = SetMuteOn;
			if (vlc != null)
			{
				ApplyVolumeSettings(SetMuteOn);
				return 0;
			}
			int hr = 0;
			if (graphBuilder == null || basicAudio == null)
			{
				return 0;
			}
			hr = basicAudio.get_Volume(out currentVolume);
			if (hr == -1)
			{
				return 0;
			}
			if (hr < 0)
			{
				return hr;
			}
			if (SetMuteOn)
			{
				currentVolume = -10000;
			}
			else
			{
				currentVolume = VolumeStored;
			}
			return basicAudio.put_Volume(currentVolume);
		}

		/// <summary>Whether the last <see cref="GetStatusText"/> said a clip (audio or video) was running.</summary>
		public bool LastStatusWasMedia { get; private set; }

		public string GetStatusText()
		{
			LastStatusWasMedia = currentState == PlayState.Running;
			if (currentState == PlayState.Running)
			{
				if (isVideo)
				{
					return UiText.Get(nameof(DShowLib), "Video");
				}
				return UiText.Get(nameof(DShowLib), "AudioOnly");
			}
			return UiText.Get(nameof(DShowLib), "NoMediaPlaying");
		}

		public void ResumeFromStart()
		{
			ResumeFromPreviousPosition = false;
			if (TryRestartLoadedClip())
			{
				return;
			}
			StopClip();
			OpenClip();
		}

		/// <summary>
		/// Rewinds the clip that is already loaded and runs it again. Going through
		/// OpenClip instead would close the graph, hide the video window and render
		/// the file again, which blanks the output for a moment.
		/// </summary>
		private bool TryRestartLoadedClip()
		{
			if (vlc == null && (mediaControl == null || mediaSeeking == null))
			{
				return false;
			}
			if (newFilename == string.Empty || newFilename != curFilename || IsCaptureSource(newFilename))
			{
				return false;
			}
			if (vlc != null)
			{
				vlc.PlayFrom(StartAt, LoopClip);
				StartAt = 0;
				SetPlayState(PlayState.Running);
				return true;
			}
			try
			{
				mediaControl.Stop();
				DsLong start = new((long)(StartAt * 10_000_000)); // (100 ns)
				if (mediaSeeking.SetPositions(start, AMSeekingSeekingFlags.AbsolutePositioning, null, AMSeekingSeekingFlags.NoPositioning) < 0)
				{
					return false;
				}
				GetReady(StartAt);
				StartAt = 0;
				if (mediaControl.Run() < 0)
				{
					return false;
				}
			}
			catch
			{
				return false;
			}
			SetPlayState(PlayState.Running);
			return true;
		}

		internal static bool IsCaptureSource(string fileName)
		{
			return DataUtil.Left(fileName, "<<Capture>>".Length) == "<<Capture>>";
		}

		public int GetCurrentPosition() => (int)GetExactPosition();

		internal double GetExactPosition()
		{
			if (vlc != null) return vlc.Place;
			double pllTime = 0.0;
			mediaPosition?.get_CurrentPosition(out pllTime);
			return pllTime;
		}

		public string GetCurrentPositionString()
		{
			int currentPosition = GetCurrentPosition();
			return TimeText(currentPosition);
		}

		public int SetCurrentPosition(double llTime)
		{
			try
			{
				if (vlc != null) vlc.Place = llTime;
				mediaPosition?.put_CurrentPosition(llTime);
			}
			catch
			{
			}
			return (int)llTime;
		}

		public int GetClipDuration()
		{
			if (vlc != null) return (int)vlc.Seconds;
			double pLength = 0.0;
			if (mediaPosition != null)
			{
				mediaPosition.get_Duration(out pLength);
				if (DataUtil.Left(curFilename, "<<Capture>>".Length) == "<<Capture>>")
				{
					pLength = 86400.0;
				}
			}
			return (int)pLength;
		}

		public string GetClipDurationString()
		{
			return TimeText(IsCaptureSource(curFilename) ? 0 : GetClipDuration()); // (a camera's 24 hours are no length)
		}

		/// <summary>A clip's time as the operator reads it: mm:ss, from one hour on h:mm:ss.</summary>
		internal static string TimeText(int seconds)
		{
			var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
			return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time:mm\\:ss}" : $"{time:mm\\:ss}";
		}

		private void HandleGraphEvent_MediaFile()
		{
			int hr = 0;
			if (mediaEventEx == null)
			{
				return;
			}
			EventCode lEventCode;
			IntPtr lParam;
			IntPtr lParam2;
			while (mediaEventEx.GetEvent(out lEventCode, out lParam, out lParam2, 0) == 0)
			{
				hr = mediaEventEx.FreeEventParams(lEventCode, lParam, lParam2);
				if (lEventCode == EventCode.Complete)
				{
					DsLong pCurrent = new(0L);
					hr = mediaSeeking.SetPositions(pCurrent, AMSeekingSeekingFlags.AbsolutePositioning, null, AMSeekingSeekingFlags.NoPositioning);
					// (the running graph plays on from there: after a Stop the picture stood until the clip's next key picture, a142)
					if (LoopClip && hr >= 0) continue;
					hr = mediaControl.Stop();
					if (LoopClip)
					{
						hr = mediaControl.Run();
					}
					else
					{
						AbortError = 0;
						ClipEnded?.Invoke(this, EventArgs.Empty);
					}
				}
				else if (lEventCode == EventCode.ErrorAbort)
				{
					AbortError = unchecked((int)lParam.ToInt64());
					ClipEnded?.Invoke(this, EventArgs.Empty);
				}
			}
		}

		protected override void WndProc(ref Message m)
		{
			int msg = m.Msg;
			if (msg == 32769)
			{
				if (DataUtil.Left(newFilename, "<<Capture>>".Length) == "<<Capture>>")
				{
					HandleGraphEvent_CaptureDevice();
				}
				else
				{
					HandleGraphEvent_MediaFile();
				}
			}
			try
			{
				videoWindow?.NotifyOwnerMessage(m.HWnd, m.Msg, m.WParam, m.LParam);
			}
			catch
			{
			}
			base.WndProc(ref m);
		}

		private int InitPlayerWindow()
		{
			base.ClientSize = new Size(0, 0);
			return 0;
		}

		public void TidyUp()
		{
			if (DataUtil.Left(newFilename, "<<Capture>>".Length) != "<<Capture>>")
			{
				StopClip();
			}
			CloseInterfaces();
			EndCapture();
		}

		/// <summary>
		/// Plays the capture device <see cref="CaptureDevicePath"/> (a069): that device or none, never another. A device that is
		/// missing, lost or cannot be opened is tried again on the same path (every 1.5 s; 5 s after it failed to open) until the clip is closed; the camera
		/// ownership keeps it from opening while OBS owns the camera or another player of the app holds it.
		/// </summary>
		public void CaptureVideo()
		{
			reconnectTimer?.Stop();
			if (string.IsNullOrEmpty(CaptureDevicePath))
			{
				ReportCapture("NoCamera", lost: true); // (no path to wait for: the operator picks a camera)
				return;
			}
			IBaseFilter baseFilter = null;
			try
			{
				string found = null;
				baseFilter = FindCaptureDevice(CaptureDevicePath, ref found);
				if (baseFilter == null)
				{
					ReportCapture("CameraNotConnected", lost: true);
					WaitForCaptureDevice();
					return;
				}
				CaptureDeviceName = found;
				// (the camera is owned only once it is there: a missing one keeps nobody else from a camera)
				if (!ownsCamera)
				{
					if (CaptureDevices.Ownership.ObsOwnsCamera)
					{
						ReportCapture("ObsOwnsCamera", lost: false);
						WaitForCaptureDevice(); // (opens once the camera is free)
						return;
					}
					if (!CaptureDevices.Ownership.TryAcquire(this))
					{
						ReportCapture("CameraInUse", lost: false);
						WaitForCaptureDevice(); // (opens once the camera is free)
						return;
					}
					ownsCamera = true;
					CaptureDevices.Ownership.ReleaseLocalCamera += YieldCamera;
				}
				OpenInterfaces();
				int hr = mediaEventEx.SetNotifyWindow(base.Handle, WM_GRAPHNOTIFY, IntPtr.Zero);
				DsError.ThrowExceptionForHR(hr);
				hr = captureGraphBuilder.SetFiltergraph(graphBuilder);
				DsError.ThrowExceptionForHR(hr);
				hr = graphBuilder.AddFilter(baseFilter, "Video Capture");
				DsError.ThrowExceptionForHR(hr);
				bool configResult = SetConfigParms(captureGraphBuilder, baseFilter);
				hr = GetVideoStream(baseFilter, configResult);
				DsError.ThrowExceptionForHR(hr);
				hr = videoWindow.put_Owner(base.Handle);
				DsError.ThrowExceptionForHR(hr);
				hr = videoWindow.put_WindowStyle(WindowStyle.Child | WindowStyle.ClipSiblings | WindowStyle.ClipChildren);
				DsError.ThrowExceptionForHR(hr);
				int sizeResult = InitVideoWindow();
				hr = videoWindow.put_Visible(OABool.True);
				DsError.ThrowExceptionForHR(hr);
				DsError.ThrowExceptionForHR(sizeResult);
				GetFrameStepInterface();
				hr = mediaControl.Run();
				DsError.ThrowExceptionForHR(hr);
				isVideo = true;
				SetPlayState(PlayState.Running);
				if (CaptureHeld) PauseClip(); // (paused while it was away)
				ReportCapture("CameraConnected", lost: false);
			}
			catch (Exception ex)
			{
				// (a half-built graph was left open before; it is closed and the same device tried again)
				DebugMessage("CaptureVideo: " + ex.Message);
				CloseInterfaces();
				isVideo = false;
				ReportCapture("CameraFailed", lost: true);
				EndCapture(); // (let go while it cannot be opened)
				// (slower: a device another program holds fails every time, and each try builds a graph on the UI thread)
				WaitForCaptureDevice(5000);
			}
			finally
			{
				if (baseFilter != null) Marshal.ReleaseComObject(baseFilter);
			}
		}

		// The capture graph tells that its device is gone (EC_DEVICE_LOST, removed) or that it failed: the graph is closed and the
		// same path tried again until it is back (a069). Posted from the graph's notification, not run inside it.
		private void CaptureLost()
		{
			if (!IsCaptureSource(curFilename) || graphBuilder == null) return;
			CloseInterfaces();
			isVideo = false;
			Media_Width = Media_Height = 0;
			ReportCapture("CameraLost", lost: true);
			WaitForCaptureDevice();
		}

		private void WaitForCaptureDevice(int interval = 1500)
		{
			if (reconnectTimer == null)
			{
				reconnectTimer = new System.Windows.Forms.Timer();
				reconnectTimer.Tick += (_, _) =>
				{
					reconnectTimer.Stop();
					if (IsDisposed || !IsCaptureSource(curFilename) || graphBuilder != null) return;
					try
					{
						// (cheap looks first, the camera free and its path there again: a graph is built only then)
						var ownership = CaptureDevices.Ownership;
						if (!ownsCamera && (ownership.ObsOwnsCamera || ownership.HasLocalCapture)) reconnectTimer.Start();
						else if (CaptureDevices.Find(CaptureDevices.List(), CaptureDevicePath) == null) reconnectTimer.Start();
						else CaptureVideo();
					}
					catch (Exception ex)
					{
						// (the device list can fail while devices come and go: the next tick tries again)
						DebugMessage("Capture retry: " + ex.Message);
						reconnectTimer.Start();
					}
				};
				Disposed += (_, _) => reconnectTimer.Dispose();
			}
			reconnectTimer.Interval = interval;
			reconnectTimer.Start();
		}

		// A capture this player stops playing: the retries stop and the camera is free for OBS or another player.
		private void EndCapture()
		{
			reconnectTimer?.Stop();
			if (!ownsCamera) return;
			ownsCamera = false;
			CaptureDevices.Ownership.ReleaseLocalCamera -= YieldCamera;
			CaptureDevices.Ownership.Release(this);
		}

		// OBS took the camera (the caption tab's settings): this player lets it go at once.
		private void YieldCamera()
		{
			// (the caption tab may have turned the live camera off first: this player is closed already)
			if (!ownsCamera || IsDisposed) return;
			// The graph goes and the camera is let go, but the clip stays: it opens again once OBS gives the camera back.
			try { mediaControl?.Stop(); }
			catch (Exception ex) { DebugMessage("YieldCamera: " + ex.Message); }
			CloseInterfaces();
			isVideo = false;
			EndCapture();
			ReportCapture("ObsOwnsCamera", lost: false);
			WaitForCaptureDevice();
		}

		/// <summary>The capture is paused by the operator, also while its device is waited for (a141).</summary>
		internal bool CaptureHeld { get; private set; }

		internal void HoldCapture(bool hold)
		{
			CaptureHeld = hold;
			if (currentState == (hold ? PlayState.Running : PlayState.Paused)) PausePlayClip();
		}

		private string captureState = ""; // (the text's name in this class's texts)

		/// <summary>What the camera's last report says, with its name as every text has it now; "" after the clip was closed.</summary>
		internal string CaptureStatus => captureState == "" ? "" : StatusOf(captureState, CaptureDevicePath, CaptureDeviceName);

		/// <summary>The last report of a camera that shows nothing; "" while it plays or after the clip was closed.</summary>
		internal string CaptureProblem => graphBuilder == null ? CaptureStatus : "";

		private static string StatusOf(string state, string path, string name) =>
			UiText.Format(nameof(DShowLib), state, CaptureDevices.ShownName(path, string.IsNullOrEmpty(name) ? "?" : name));

		private void ReportCapture(string state, bool lost)
		{
			captureState = state;
			var (path, name) = (CaptureDevicePath, CaptureDeviceName);
			try { CaptureReport?.Invoke(() => StatusOf(state, path, name), lost); }
			catch (Exception ex) { DebugMessage("CaptureReport: " + ex.Message); }
		}

		/// <summary>The capture filter of the connected device with this path, or null when it is not connected; its name in <paramref name="name"/>.</summary>
		public static IBaseFilter FindCaptureDevice(string path, ref string name)
		{
			var devices = DsDevice.GetDevicesOfCat(FilterCategory.VideoInputDevice);
			try
			{
				foreach (var device in devices)
				{
					if (device.Mon == null || !string.Equals(device.DevicePath, path, StringComparison.OrdinalIgnoreCase)) continue;
					Guid riidResult = typeof(IBaseFilter).GUID;
					device.Mon.BindToObject(null, null, ref riidResult, out object ppvResult);
					name = device.Name ?? "";
					return (IBaseFilter)ppvResult;
				}
				return null;
			}
			finally
			{
				foreach (var device in devices) device.Dispose();
			}
		}

		/// <summary>The item-format capture numbers 1-5 with the device each means now (CaptureDevices.SlotDevices).</summary>
		public static void ListCaptureDevices(ToolStripComboBox InComboBox)
		{
			var slots = CaptureDevices.SlotDevices(CaptureDevices.List(), Gf.MediaOutput.CaptureSlotPaths);
			InComboBox.Items.Clear();
			for (int i = 0; i < slots.Length; i++)
				InComboBox.Items.Add($"{i + 1}. {slots[i]?.Name ?? ""}");
		}

		private int GetVideoStream(IBaseFilter sourceFilter, bool ConfigResult)
		{
			int hr = 0;
			FindCorrectVideoStream(sourceFilter, ConfigResult, ref hr);
			return hr;
		}

		private int FindCorrectVideoStream(IBaseFilter sourceFilter, bool ConfigResult, ref int hr)
		{
			hr = -1;
			hr = captureGraphBuilder.RenderStream(PinCategory.Preview, MediaType.Interleaved, sourceFilter, null, null);
			if (hr >= 0)
			{
				return 0;
			}
			hr = captureGraphBuilder.RenderStream(PinCategory.Capture, MediaType.Interleaved, sourceFilter, null, null);
			if (hr >= 0)
			{
				return 0;
			}
			hr = captureGraphBuilder.RenderStream(PinCategory.Preview, MediaType.Video, sourceFilter, null, null);
			if (hr >= 0)
			{
				return 1;
			}
			hr = captureGraphBuilder.RenderStream(PinCategory.Capture, MediaType.Video, sourceFilter, null, null);
			return 1;
		}

		public void HandleGraphEvent_CaptureDevice()
		{
			if (mediaEventEx == null)
			{
				return;
			}
			bool lost = false;
			while (mediaEventEx.GetEvent(out EventCode lEventCode, out IntPtr lParam, out IntPtr lParam2, 0) == 0)
			{
				// EC_DEVICE_LOST's second parameter is 0 when the device went, 1 when it came back.
				if ((lEventCode == EventCode.DeviceLost && lParam2 == IntPtr.Zero) || lEventCode == EventCode.ErrorAbort) lost = true;
				// (never thrown here: an exception in a window procedure ends the app)
				mediaEventEx.FreeEventParams(lEventCode, lParam, lParam2);
			}
			if (lost) BeginInvoke((MethodInvoker)CaptureLost);
		}

		// Preview pin first; a webcam with a Capture pin only gets its format there (a069: the Preview pin alone was looked at).
		private static bool SetConfigParms(ICaptureGraphBuilder2 capGraph, IBaseFilter capFilter)
		{
			foreach (var category in new[] { PinCategory.Preview, PinCategory.Capture })
			{
				int hr = capGraph.FindInterface(category, MediaType.Video, capFilter, typeof(IAMStreamConfig).GUID, out object instance);
				try
				{
					if (hr >= 0 && instance is IAMStreamConfig config) return ApplyCaptureFormat(config);
				}
				finally
				{
					if (instance != null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance);
				}
			}
			return false;
		}

		/// <summary>Sets the format CaptureDevices.PickFormat chooses, at 30 frames a second where the format allows it.</summary>
		internal static bool ApplyCaptureFormat(IAMStreamConfig config)
		{
			IntPtr caps = IntPtr.Zero;
			var types = new List<AMMediaType>();
			try
			{
				if (config.GetNumberOfCapabilities(out int count, out int size) != 0 || count <= 0 || size <= 0)
					return false;
				caps = Marshal.AllocCoTaskMem(size);
				bool rangesKnown = size >= Marshal.SizeOf<VideoStreamConfigCaps>();
				var formats = new List<CaptureFormat>();
				for (int i = 0; i < count; i++)
				{
					AMMediaType candidate = null;
					try
					{
						if (config.GetStreamCaps(i, out candidate, caps) != 0 || candidate is null || candidate.formatPtr == IntPtr.Zero) continue;
						BitmapInfoHeader header;
						if (candidate.formatType == FormatType.VideoInfo && candidate.formatSize >= Marshal.SizeOf<VideoInfoHeader>())
							header = Marshal.PtrToStructure<VideoInfoHeader>(candidate.formatPtr).BmiHeader;
						else if (candidate.formatType == FormatType.VideoInfo2 && candidate.formatSize >= Marshal.SizeOf<VideoInfoHeader2>())
							header = Marshal.PtrToStructure<VideoInfoHeader2>(candidate.formatPtr).BmiHeader;
						else continue;
						if (header.Height == int.MinValue) continue;
						var range = rangesKnown ? Marshal.PtrToStructure<VideoStreamConfigCaps>(caps) : null;
						formats.Add(new CaptureFormat(header.Width, Math.Abs(header.Height), range?.MinFrameInterval ?? 0, range?.MaxFrameInterval ?? 0));
						types.Add(candidate);
						candidate = null;
					}
					finally { DsUtils.FreeAMMediaType(candidate); }
				}
				int best = CaptureDevices.PickFormat(formats);
				if (best < 0) return false;
				SetFrameInterval(types[best], CaptureDevices.FrameInterval(formats[best]));
				return config.SetFormat(types[best]) == 0;
			}
			finally
			{
				foreach (var type in types) DsUtils.FreeAMMediaType(type);
				Marshal.FreeCoTaskMem(caps);
			}
		}

		// The frame interval in the format's header (VIDEOINFOHEADER and VIDEOINFOHEADER2 both have AvgTimePerFrame); 0 leaves it.
		private static void SetFrameInterval(AMMediaType type, long interval)
		{
			if (interval <= 0 || type.formatPtr == IntPtr.Zero) return;
			var header = type.formatType == FormatType.VideoInfo ? typeof(VideoInfoHeader) : typeof(VideoInfoHeader2);
			Marshal.WriteInt64(type.formatPtr, Marshal.OffsetOf(header, nameof(VideoInfoHeader.AvgTimePerFrame)).ToInt32(), interval);
		}

		public static void DebugMessage(string Message)
		{
			if (Gf.OutputScreen.Dual && Gf.ShowDebugVideoMessages)
			{
				MessageBox.Show(Message);
			}
		}
	}
