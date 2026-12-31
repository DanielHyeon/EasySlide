using Axicultus.Module;
using Axicultus.Util;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace Axicultus;

	public partial class FrmLaunchMediaPlayer : Form
	{
		public delegate void Message(int MsgCode, string MsgString);

		private string PreviousItemLocation = "";

		private string standalonePath;
		private SongFormat standaloneFormat; // (the row's media options; null: as loud as the file, once)

		// The loaded clip's sound: its options, then what the operator changed. Stored nowhere: the next load reads the options again.
		private int clipVolume = 100, clipBalance;
		private bool clipMuted;
		private bool? repeatChosen; // (the operator's, over the live item's own repeat: DShowPlayer_ForeColorChanged)

		// An audio file plays on its own with this window hidden (a116): it has no picture to put over the output.
		private bool playingUnseen;

		/// <summary>Whether the window is shown or plays an audio file unseen.</summary>
		internal bool InUse => Visible || playingUnseen;

		/// <summary>The audio file that plays (or is paused) unseen; null without one.</summary>
		internal string UnseenFile => playingUnseen ? standalonePath : null;

		/// <summary>Unseen playing started or ended (the window's own showing raises VisibleChanged).</summary>
		internal event EventHandler PlayingUnseenChanged;

		// The clip played to its end; DShowLib still calls it running then.
		private bool ended;

		// The clip stands on a picture (a141, as Axicultus): stopped or ended, on its first one, or moved since. Its next play goes on from there.
		private bool stands;

		/// <summary>The clip broke off with an error (<see cref="ClipError"/>). Posted, before the player is closed.</summary>
		internal event EventHandler BrokeOff;

		/// <summary>The clip in the shown window played to its end (a140). Posted; not raised when it plays again by then.</summary>
		internal event EventHandler VideoEnded;

		private bool ItemFirstPlay = false;

		private Rectangle? outputBounds;

		private DShowLib DShowPlayer = new();

		/// <summary>The show's own player: libVLC plays its video files (a142).</summary>
		internal bool PlaysTheShow;

		// Whether the player shows the live camera (a069): the whole output, centred, whatever the media video size.
		private bool liveCamera;

		public event Message OnMessage;

		public FrmLaunchMediaPlayer()
		{
			InitializeComponent();
			StartPosition = FormStartPosition.Manual;
			TimerRefresh.Tick += (_, _) => UpdateProgress();
			DShowPlayer.ClipEnded += (_, _) =>
			{
				ended = true;
				DShowPlayer.BeginInvoke((MethodInvoker)(() =>
				{
					if (BrokenOff) BrokeOff?.Invoke(this, EventArgs.Empty);
					if (playingUnseen) Remote_StopItem();
					else if (ended && Visible && (standalonePath != null || !BrokenOff)) VideoEnded?.Invoke(this, EventArgs.Empty);
				}));
			};
		}

		// Live audio can play with the form hidden. Initialize the DirectShow control once
		// for both the hidden player and the standalone output window.
		internal void PreparePlayer()
		{
			if (!Gf.WMP_Present || DShowPlayer.Parent != null)
				return;
			DShowPlayer.Parent = this;
			DShowPlayer.Location = Point.Empty;
			ApplyPlayerBounds(ClientSize.Width, ClientSize.Height);
			DShowPlayer.ForeColorChanged += DShowPlayer_ForeColorChanged;
			TimerRefresh.Start();
		}

		private void FrmLaunchMediaPlayer_Load(object sender, EventArgs e)
		{
			Bounds = outputBounds ?? Gf.OutputScreen.Bounds;
			PreparePlayer();
		}

		protected override bool ShowWithoutActivation => true;

		internal void ApplyOutputMonitor(MonitorPlacement placement)
		{
			outputBounds = placement.Bounds;
			SetShowWindow(placement.Bounds);
		}

		private void SetShowWindow(Rectangle bounds)
		{
			Bounds = bounds;
			if (Gf.WMP_Present)
			{
				ApplyPlayerBounds(bounds.Width, bounds.Height);
				if (DShowPlayer.isVideo)
					DShowPlayer.InitVideoWindow();
			}
		}

		private void ApplyPlayerBounds(int screenWidth, int screenHeight)
		{
			int size = liveCamera ? 100 : Gf.MediaOutput.VideoSize;
			int align = liveCamera ? 1 : Gf.MediaOutput.VideoVAlign;
			int playerWidth = screenWidth * size / 100;
			int playerHeight = screenHeight * size / 100;
			int playerLeft = (screenWidth - playerWidth) / 2 - 1;
			playerLeft = ((playerLeft >= 0) ? playerLeft : 0);
			int playerTop = (align == 1) ? ((screenHeight - playerHeight) / 2) : ((align == 2) ? (screenHeight - playerHeight) : 0);
			DShowPlayer.SetDefaultSize(playerLeft, playerTop, playerWidth, playerHeight, (VAlign)align);
		}

		/// <summary>Where the capture's state goes (the main window's status bar and the caption tab); the live show's player sets it.</summary>
		internal void ReportCaptureTo(Action<Func<string>, bool> report) => DShowPlayer.CaptureReport = report;

		private void DShowPlayer_ForeColorChanged(object sender, EventArgs e)
		{
			if (standalonePath != null) return;
			if (DShowPlayer.ForeColor == Color.Red)
			{
				if (Gf.Show.Running)
				{
					if (DShowPlayer.MouseBtnPressed == MouseButtons.Left)
					{
						OnMessage?.Invoke(11, "");
					}
					else if (DShowPlayer.MouseBtnPressed == MouseButtons.Right)
					{
						OnMessage?.Invoke(12, "");
					}
				}
				return;
			}
			if (DShowPlayer.ForeColor == Color.Blue)
			{
				if (Gf.Show.Running)
				{
					OnMessage?.Invoke(13, "");
				}
				return;
			}
			// (it may connect or go while a later item is live, which keeps its clock: a141)
			bool rowsCamera = !liveCamera && DShowLib.IsCaptureSource(ClipFile);
			switch (DShowPlayer.currentState)
			{
			case PlayState.Paused:
				break;
			case PlayState.Running:
			{
				TimerAttemptConnect.Stop();
				if (rowsCamera) { } // (the live item keeps its clock: it is not the camera's)
				else if (Gf.Show.MediaRotates && !Gf.ShowLiveCam)
				{
					// (played on, or again: its item's clock goes on from the clip's place)
					Gf.Show.MediaDoRotate = true;
					Gf.Show.MediaMovedTo(ClipPosition, DateTime.Now);
				}
				else if (ItemFirstPlay)
				{
					if (!Gf.ShowLiveCam)
					{
						Gf.Show.MediaStartTime = DateTime.Now;
						Gf.Show.MediaPlayedTime = new TimeSpan(0L);
					}
				}
				else
				{
					Gf.Show.MediaDoRotate = false;
				}
				ItemFirstPlay = false;
				LoopAsTheItem();
				break;
			}
			case PlayState.Stopped:
				DShowPlayer.currentVolume = 0;
				if (!Gf.ShowLiveCam && !rowsCamera)
				{
					Gf.Show.MediaPlayedTime = DateTime.Now.Subtract(Gf.Show.MediaStartTime) + new TimeSpan(0, 0, 1);
				}
				break;
			}
		}

		// Whether the live item repeats its clip; the operator may have chosen otherwise.
		private void LoopAsTheItem()
		{
				bool loopClip = false;
				int clipDuration = DShowPlayer.GetClipDuration();
				if (clipDuration == Gf.LiveItem.RotateTotal || (Gf.LiveItem.RotateStyle == 2 && Gf.LiveItem.RotateTotal == 0))
				{
					if (!Gf.ShowLiveCam)
					{
						Gf.Show.MediaLengthAsRotateLength = true;
					}
				}
				else
				{
					if (!Gf.ShowLiveCam)
					{
						Gf.Show.MediaLengthAsRotateLength = false;
					}
					if (Gf.LiveItem.Format.MediaRepeat > 0 && !Gf.Show.RestartCurrentItem)
					{
						loopClip = true;
					}
				}
				DShowPlayer.LoopClip = repeatChosen ?? loopClip;
		}

		public void Remote_StopItem()
		{
			SetPlayingUnseen(false);
			ended = stands = false;
			if (Gf.WMP_Present)
			{
				DShowPlayer.CloseClip();
			}
		}

		public void Remote_PauseItem()
		{
			if (Gf.WMP_Present)
			{
				DShowPlayer.PauseClip();
			}
		}

		public void Remote_PausePlayItem()
		{
			if (ended || stands) PlayFrom(NextPlace); // (DShowLib still calls it running: a pause of it said "stopped" while the next press played it)
			else if (Gf.WMP_Present)
			{
				if (HasCamera) DShowPlayer.HoldCapture(!DShowPlayer.CaptureHeld);
				else DShowPlayer.PausePlayClip();
			}
		}

		// (also while the camera is waited for: a pause of it holds it until the next press, a141)
		internal bool HasCamera => DShowLib.IsCaptureSource(ClipFile) && CameraStatus != "";

		/// <summary>The clip broke off with an error and was not played since.</summary>
		internal bool BrokenOff => ended && ClipError != 0;

		internal bool PlayingOrPaused => HasCamera ? !stands : !ended && !stands && DShowPlayer.currentState is PlayState.Running or PlayState.Paused;

		// Where the next play begins, in seconds.
		internal double NextPlace => stands ? ClipPlace : NextStart;

		/// <summary>Pause or play; a file that was stopped or has ended plays from its start, or where the page set it to.</summary>
		internal void PausePlayOrRestart()
		{
			if (PlayingOrPaused) Remote_PausePlayItem();
			else PlayFrom(NextPlace);
		}

		/// <summary>Stops a clip on its first picture, a camera on its last, as Axicultus (a141).</summary>
		internal void StopAtStart()
		{
			if (HasCamera)
			{
				DShowPlayer.HoldCapture(true);
				stands = true;
				return;
			}
			if (ClipSeconds <= 0)
			{
				Remote_StopItem();
				return;
			}
			DShowPlayer.PauseClip();
			DShowPlayer.SetCurrentPosition(0);
			(ended, stands) = (false, true);
		}

		public int Remote_LoadItem()
		{
			if (Gf.WMP_Present)
			{
				return LoadMedia(ResumeFromPreviousPosition: false, FirstLoad: true);
			}
			return 0;
		}

		/// <summary>
		/// Loads the live item's media and leaves it running. Unlike Remote_LoadItem,
		/// which pauses on the first frame so the item can be started later, this
		/// builds the DirectShow graph once and plays it straight away, from start (seconds).
		/// </summary>
		public int Remote_PlayItem(double start = 0)
		{
			if (Gf.WMP_Present)
			{
				DShowPlayer.StartAt = start;
				return LoadMedia(ResumeFromPreviousPosition: false, FirstLoad: false);
			}
			return 0;
		}

		internal int PlayStandaloneFile(string path, bool unseen = false, SongFormat format = null, double start = 0)
		{
			standalonePath = path;
			standaloneFormat = format;
			SetPlayingUnseen(unseen);
			if (unseen)
			{
				Hide();
				PreparePlayer();
			}
			return Remote_PlayItem(start);
		}

		private void SetPlayingUnseen(bool on)
		{
			if (playingUnseen == on) return;
			playingUnseen = on;
			PlayingUnseenChanged?.Invoke(this, EventArgs.Empty);
		}

		internal void ToggleStandaloneMute() => DShowPlayer.SetMute(clipMuted = !clipMuted);

		// ---- what the media page and the output's media strip show and change (a140) ----

		/// <summary>The file (or "&lt;&lt;Capture&gt;&gt;n") loaded last; it stays after a stop.</summary>
		internal string ClipFile => DShowPlayer.newFilename;

		/// <summary>Running, Paused or Stopped (also after the clip's end, which DShowLib calls running).</summary>
		internal PlayState ClipState => !PlayingOrPaused ? PlayState.Stopped
			: HasCamera ? (DShowPlayer.CaptureHeld ? PlayState.Paused : PlayState.Running) : DShowPlayer.currentState;

		/// <summary>The clip's length in seconds; 0 when it has none (a camera, nothing open).</summary>
		internal int ClipSeconds => DShowLib.IsCaptureSource(ClipFile) ? 0 : DShowPlayer.GetClipDuration();

		internal int ClipPosition => DShowPlayer.GetCurrentPosition();

		/// <summary>The clip's position to the fraction of a second.</summary>
		internal double ClipPlace => DShowPlayer.GetExactPosition();

		/// <summary>Why the clip's camera shows nothing now; "" while it plays or none is asked for.</summary>
		internal string CameraProblem => DShowPlayer.CaptureProblem;

		/// <summary>The error (HRESULT) that broke the clip off; 0 when it played to its end.</summary>
		internal int ClipError => DShowPlayer.AbortError;

		/// <summary>What the clip's camera last told, connected too; "" for a file or after a stop.</summary>
		internal string CameraStatus => DShowPlayer.CaptureStatus;

		internal int ClipVolume => clipVolume;

		/// <summary>-100 (left) to 100 (right).</summary>
		internal int ClipBalance => clipBalance;

		internal bool ClipMuted => clipMuted;

		internal bool ClipRepeats => DShowPlayer.LoopClip;

		/// <summary>The clip's volume at once; a mute stays.</summary>
		internal void SetClipVolume(int volume)
		{
			clipVolume = volume;
			ApplySound();
		}

		/// <summary>The clip's balance at once.</summary>
		internal void SetClipBalance(int balance)
		{
			clipBalance = balance;
			ApplySound();
		}

		internal void ToggleRepeat() => DShowPlayer.LoopClip = (repeatChosen = !DShowPlayer.LoopClip).Value;

		/// <summary>Moves the clip to a place; paused stays paused, and one that has ended stands there.</summary>
		internal void Seek(double seconds)
		{
			int length = ClipSeconds;
			if (length <= 0) return;
			if (ended)
			{
				DShowPlayer.PauseClip();
				(ended, stands) = (false, true);
			}
			DShowPlayer.SetCurrentPosition(Math.Clamp(seconds, 0, length));
		}

		private void ApplySound()
		{
			DShowPlayer.SetVolume(clipVolume, clipMuted);
			DShowPlayer.SetBalance(clipBalance);
		}

		public int Remote_ResumeItem()
		{
			if (Gf.WMP_Present)
			{
				return LoadMedia(ResumeFromPreviousPosition: true, FirstLoad: false);
			}
			return 0;
		}

		public void Remote_ResumeItemFromStart() => PlayFrom(0);

		/// <summary>Where the page set a stopped clip's next play to start, in seconds.</summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal double NextStart { get; set; }

		internal void PlayFrom(double start)
		{
			ended = stands = false;
			if (HasCamera) DShowPlayer.HoldCapture(false); // (it is still there)
			else if (Gf.WMP_Present)
			{
				(DShowPlayer.StartAt, NextStart) = (start, 0);
				DShowPlayer.ResumeFromStart();
				ApplySound(); // (after a stop the file was opened anew)
			}
		}

		public int Remote_LoadLiveCam()
		{
			if (Gf.WMP_Present)
			{
				return LoadLiveCam();
			}
			return 0;
		}

		public void Remote_ClearScreen()
		{
			if (Gf.WMP_Present)
			{
				DShowPlayer.CloseClip();
			}
		}

		public int Remote_RepeatItem()
		{
			if (Gf.WMP_Present)
			{
				return LoadMedia(ResumeFromPreviousPosition: false, FirstLoad: false);
			}
			return 0;
		}

		public void Remote_StopShow()
		{
			Remote_StopItem();
			base.Left = 100;
			base.Top = 200;
			Hide();
		}

		public bool Remote_ItemPlayingStatus()
		{
			if (Gf.WMP_Present && DShowPlayer.currentState == PlayState.Running)
			{
				return true;
			}
			return false;
		}

		public void Remote_RefreshMediaWindow()
		{
			if (Gf.WMP_Present)
			{
				try
				{
					int left = DShowPlayer.Left;
					int top = DShowPlayer.Top;
					int width = DShowPlayer.Width;
					int height = DShowPlayer.Height;
					DShowPlayer.Width = 0;
					DShowPlayer.Height = 0;
					DShowPlayer.Width = width;
					DShowPlayer.Height = height;
					DShowPlayer.Invalidate();
				}
				catch
				{
				}
			}
		}

		public void Remote_SendScreenToBack()
		{
			SendToBack();
		}

		public bool MediaIsVideo()
		{
			if (Gf.WMP_Present)
			{
				return !DShowPlayer.isVideo;
			}
			return false;
		}

		private void UpdateProgress()
		{
			if (standalonePath != null || DShowPlayer.currentState != PlayState.Running || Gf.ShowLiveCam)
			{
				return;
			}
			int currentPosition = DShowPlayer.GetCurrentPosition();
			if (currentPosition < 0)
			{
				return;
			}
			if ((int)Gf.Show.MediaPlayedTime.TotalSeconds <= currentPosition)
			{
				if (!Gf.ShowLiveCam && Gf.Show.MediaDoRotate)
				{
					Gf.Show.MediaPlayedTime = new TimeSpan(0, 0, currentPosition);
				}
			}
			else if (!Gf.ShowLiveCam && Gf.Show.MediaDoRotate)
			{
				Gf.Show.MediaPlayedTime = DateTime.Now.Subtract(Gf.Show.MediaStartTime);
			}
		}

		private void FrmLaunchMediaPlayer_FormClosing(object sender, FormClosingEventArgs e)
		{
			DShowPlayer.TidyUp();
		}

		/// <summary>The device of the clip's camera, by its path.</summary>
		internal string CameraPath => DShowPlayer.CaptureDevicePath ?? "";

		/// <summary>A camera's options as they are now, for <see cref="PlayCamera"/>.</summary>
		internal SongFormat CameraOptions => new() { MediaVolume = clipVolume, MediaBalance = clipBalance, MediaMute = clipMuted ? 1 : 0, MediaWidescreen = itemOptions?.Item5 ?? 0 };

		/// <summary>A row's camera again, whatever item is live now, as it was: played, paused or stopped (a141).</summary>
		internal void PlayCamera(string source, SongFormat options, PlayState state)
		{
			LoadMedia(ResumeFromPreviousPosition: false, FirstLoad: false, source, options);
			if (state != PlayState.Running) DShowPlayer.HoldCapture(true);
			stands = state == PlayState.Stopped;
		}

		private int LoadMedia(bool ResumeFromPreviousPosition, bool FirstLoad, string camera = null, SongFormat cameraOptions = null)
		{
			string mediaLocation = camera ?? standalonePath ?? Gf.GetMediaLocation(Gf.LiveItem);
			if (mediaLocation == "")
			{
				DShowPlayer.CloseClip();
				return 0;
			}
			ended = stands = false;
			NextStart = 0;
			SetLiveCamera(false);
			bool capture = DataUtil.Left(mediaLocation, "<<Capture>>".Length) == "<<Capture>>";
			if (capture)
			{
				// The item's capture number means the device bound to it (a069), found by its path.
				var device = CaptureDevices.ForSlot(DataUtil.StringToInt(DataUtil.Mid(mediaLocation, "<<Capture>>".Length)));
				(DShowPlayer.CaptureDevicePath, DShowPlayer.CaptureDeviceName) = (device.Path, device.Name);
			}
			var format = cameraOptions ?? (standalonePath == null ? Gf.LiveItem.Format : standaloneFormat);
			SetOptions(format);
			DShowPlayer.SetWideScreen(format?.MediaWidescreen > 0, ResizeWindow: false);
			DShowPlayer.newFilename = mediaLocation;
			PreviousItemLocation = mediaLocation;
			ItemFirstPlay = true;
			DShowPlayer.ResumeFromPreviousPosition = ResumeFromPreviousPosition;
			DShowPlayer.MayBeVlc = PlaysTheShow && !capture && VlcClip.Plays(mediaLocation, clipBalance);
			if (standalonePath == null) Gf.Show.MediaRotates = false; // (an item loaded says it anew: Start_ItemRotate)
			if (!capture && !ResumeFromPreviousPosition)
			{
				DShowPlayer.CloseClip();
				DShowPlayer.SetVolume(clipVolume, clipMuted); // (it is heard from its first moment)
			}
			DShowPlayer.LoopClip = format?.MediaRepeat > 0; // (libVLC is told of it at its start; a live item may say otherwise then: LoopAsTheItem)
			DShowPlayer.OpenClip();
			ApplySound(); // (on the graph just built: a live item lost its mute and never had its balance)
			if (DShowPlayer.currentState == PlayState.Running)
			{
				int result = (!DShowPlayer.isVideo) ? 1 : 2;
				if (FirstLoad)
				{
					DShowPlayer.PauseClip();
				}
				return result;
			}
			// A capture not playing yet (missing, in use) shows black and is tried again (DShowLib): its picture appears when it
			// connects, so the window must not be hidden (a069).
			return capture && !string.IsNullOrEmpty(DShowPlayer.CaptureDevicePath) ? 2 : 0;
		}

		private (int, int, int, int, int)? itemOptions; // as last loaded

		private void SetOptions(SongFormat format)
		{
			itemOptions = FrmMain.MediaOptionsOf(format);
			(clipVolume, clipBalance, clipMuted, repeatChosen) = (format?.MediaVolume ?? 100, format?.MediaBalance ?? 0, format?.MediaMute > 0, null);
		}

		/// <summary>The live clip goes on for this item, with its options (a141). When they are those last loaded, what the page changed stays.</summary>
		internal void TakeOptions(SongFormat format)
		{
			if (itemOptions == FrmMain.MediaOptionsOf(format)) return;
			SetOptions(format);
			DShowPlayer.SetWideScreen(format.MediaWidescreen > 0, ResizeWindow: DShowPlayer.isVideo);
			ApplySound();
			LoopAsTheItem();
		}

		// The live camera (a069): the device chosen by name, by its path; the whole output, its aspect kept on black. A device
		// that is missing or goes is reported and tried again on the same path (DShowLib); the window stays up, black.
		private int LoadLiveCam()
		{
			SetLiveCamera(true);
			var device = CaptureDevices.ForLiveCamera();
			(clipVolume, clipBalance, clipMuted, repeatChosen) = (Gf.MediaOutput.CamVolume, Gf.MediaOutput.CamBalance, Gf.MediaOutput.CamMute, null);
			DShowPlayer.SetWideScreen(false, ResizeWindow: false);
			DShowPlayer.CaptureDevicePath = device.Path;
			DShowPlayer.CaptureDeviceName = device.Name;
			DShowPlayer.newFilename = "<<Capture>>" + Gf.MediaOutput.CamNumber;
			PreviousItemLocation = DShowPlayer.newFilename;
			ItemFirstPlay = true;
			DShowPlayer.ResumeFromPreviousPosition = false;
			DShowPlayer.OpenClip();
			ApplySound();
			if (DShowPlayer.currentState == PlayState.Running)
			{
				return (!DShowPlayer.isVideo) ? 1 : 2;
			}
			return 0;
		}

		private void SetLiveCamera(bool on)
		{
			if (liveCamera == on) return;
			liveCamera = on;
			ApplyPlayerBounds(ClientSize.Width, ClientSize.Height);
		}

		public bool Remote_GetMediaTimings(ref string Duration, ref string Position, ref int intDuration, ref int intPosition)
		{
			if (Gf.WMP_Present && DShowPlayer.newFilename != "")
			{
				Duration = ((DShowPlayer.newFilename != "") ? DShowPlayer.GetClipDurationString() : "00:00");
				Position = DShowPlayer.GetCurrentPositionString();
				intDuration = DShowPlayer.GetClipDuration();
				intPosition = DShowPlayer.GetCurrentPosition();
				return true;
			}
			Duration = "";
			Position = "";
			return false;
		}
	}
