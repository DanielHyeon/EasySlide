using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

internal partial class ImageTransitionControl : Control
	{
		private enum PanelType
		{
			NoAction,
			Current,
			CurrentWithTrans,
			New,
			NewWithTrans
		}

		public enum TransitionTypes
		{
			None,
			Ascend,
			Away,
			Blinds_H,
			Blinds_V,
			BowTie,
			Checkerboard,
			Circle,
			CircularWipe,
			Cross,
			Descend,
			Diamond,
			Dissolve,
			DoorsOpen,
			DoorsClose,
			Fade,
			FanUp,
			Flip_H,
			Flip_V,
			Gentle_Zoom,
			Heart,
			Mesh,
			InTop,
			InLeft,
			InRight,
			InBottom,
			InTopLeft,
			InTopRight,
			InBottomLeft,
			InBottomRight,
			Mosaic,
			OutTop,
			OutLeft,
			OutRight,
			OutBottom,
			OutTopLeft,
			OutTopRight,
			OutBottomLeft,
			OutBottomRight,
			Oval,
			RandomBars,
			Rectangle,
			RectangleIn,
			RevealTopDown,
			RevealLeftRight,
			RevealRightLeft,
			RevealDownUp,
			Scroll,
			Spin,
			Spiral,
			Star,
			Stretch_H,
			Stretch_V,
			Wedge,
			WindMill,
			Zoom_Away,
			Zoom_In,
			Zoom_Out
		}

		public enum TransitionAction
		{
			None,
			AsStored,
			AsStoredItem,
			AsStoredSlide,
			AsFade
		}

		public enum BackPicturesTransition
		{
			None,
			CurrentOnly,
			NewOnly,
			BothBackgrounds
		}

		public const int MaxTransitions = 58;

		private System.Threading.Timer t;

		private Graphics wsg;

		private string[] _transitionItem = new string[58];

		private bool ItemFirstShowing = false;

		// Cells (RandomBars, Dissolve, Mosaic) shown so far. UI thread only: Go (ResetBitsArray) and paint.
		private HashSet<int> BitsArraySet = [];

		private int TotalBitsArraySet = 0;

		private int DissolveSize = 0;

		private int DissolveCountX = 0;

		private int DissolveCountY = 0;

		private int DissolveTotal = 0;

		// Published frames may both be visible during a transition. Compose into a third
		// slot only while both are in use. Ordinary instant updates alternate two slots.
		private readonly Bitmap[] _compositeBuffers = new Bitmap[3];

		internal readonly record struct BackgroundFileKey(string Path, DateTime ModifiedUtc,
			long Length, ImageMode Mode, Size Buffer, Size Viewport);
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal BackgroundFileKey? RenderedBackground { get; set; }

		// What callers set (TransitionType); the control never changes it.
		private TransitionTypes _transitionType = TransitionTypes.None;

		// The type of the transition Go started last: TransitionType then, or Fade for AsFade. Only Tick,
		// paint and ResetBitsArray read it. Written on the UI thread by Go, under _transitionLock (Tick reads it).
		private TransitionTypes _activeTransitionType = TransitionTypes.None;

		private int _nHDivs = 10;

		private int _nVDivs = 8;

		private string _imageFileName = "";

		private int _picMode = 0;

		private Image _currentCombinedImage;

		private Image _newCombinedImage;

		private Image _newBackgroundPicture;

		private Image _currentBackgroundPicture;

		private Image _newTextImage;

		private Image _currentTextImage;

		private Image _newPanelImage;

		private Image _currentPanelImage;

		// The work space of the transitions that compose a frame first (Doors, Flip, Gentle Zoom, Zoom In,
		// Stretch, Slide In/Out/Reveal): this screen's own, kept from frame to frame during a transition and
		// made again only when its size changes (it was a new picture-size bitmap every frame); released when
		// the transition reaches 100 % and in Dispose. Never shown or handed out, not in _ownImages. See
		// CreateFrameWorkSpace.
		private Bitmap _workSpace;

		private BackPicturesTransition _transitBackPictureAction = BackPicturesTransition.BothBackgrounds;

		private string _backgroundID = "";

		private TimeSpan _transitionTime = new(0, 0, 0, 1, 0);

		// Progress of the running transition, written by Go, Tick (thread-pool thread) and
		// EndFailedTransition under _transitionLock.
		private float _currentPercentage = 0f;

		// _currentPercentage as one frame sees it: taken once at the start of the frame (PaintFrame), so a
		// Tick writing in the middle of a frame cannot change it halfway. UI thread (paint) only.
		private float _framePercentage = 0f;

		// When the running transition started (Timestamp).
		private long _startTimestamp;

		// The alert and the reference text drawn over the picture (see TextOverlay); made in the constructor.
		private readonly TextOverlay _alert;

		private readonly TextOverlay _reference;

		public string RefDisplayString = "";

		// Cached objects for performance optimization
		private ImageAttributes _cachedImageAttributes;
		private ColorMatrix _cachedColorMatrix;
		private static readonly Random _random = new();

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public TransitionTypes TransitionType
		{
			get
			{
				return _transitionType;
			}
			set
			{
				_transitionType = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public int HorizontalDivisions
		{
			get
			{
				return _nHDivs;
			}
			set
			{
				// The Checkerboard and Mesh steps divide by it; 0 or less would give a step of 0 (endless loop).
				if (value <= 0)
				{
					value = 10;
				}
				_nHDivs = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public int VerticalDivisions
		{
			get
			{
				return _nVDivs;
			}
			set
			{
				if (value <= 0)
				{
					value = 8;
				}
				_nVDivs = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public string ImageFileName
		{
			get
			{
				return _imageFileName;
			}
			set
			{
				_imageFileName = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public int PicMode
		{
			get
			{
				return _picMode;
			}
			set
			{
				_picMode = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Image CurrentCombinedImage
		{
			get
			{
				return _currentCombinedImage;
			}
			set
			{
				Image replaced = _currentCombinedImage;
				_currentCombinedImage = value;
				ReleaseOwnedImage(replaced);
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Image NewCombinedImage
		{
			get
			{
				return _newCombinedImage;
			}
			set
			{
				Image replaced = _newCombinedImage;
				_newCombinedImage = value;
				ReleaseOwnedImage(replaced);
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Image NewBackgroundPicture
		{
			get
			{
				return _newBackgroundPicture;
			}
			set
			{
				Image replaced = _newBackgroundPicture;
				if (!ReferenceEquals(replaced, value))
					RenderedBackground = null;
				_newBackgroundPicture = value;
				ReleaseOwnedImage(replaced);
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Image CurrentBackgroundPicture
		{
			get
			{
				return _currentBackgroundPicture;
			}
			set
			{
				Image replaced = _currentBackgroundPicture;
				_currentBackgroundPicture = value;
				ReleaseOwnedImage(replaced);
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Image NewTextImage
		{
			get
			{
				return _newTextImage;
			}
			set
			{
				Image replaced = _newTextImage;
				_newTextImage = value;
				ReleaseOwnedImage(replaced);
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Image CurrentTextImage
		{
			get
			{
				return _currentTextImage;
			}
			set
			{
				Image replaced = _currentTextImage;
				_currentTextImage = value;
				ReleaseOwnedImage(replaced);
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Image NewPanelImage
		{
			get
			{
				return _newPanelImage;
			}
			set
			{
				Image replaced = _newPanelImage;
				_newPanelImage = value;
				ReleaseOwnedImage(replaced);
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public Image CurrentPanelImage
		{
			get
			{
				return _currentPanelImage;
			}
			set
			{
				Image replaced = _currentPanelImage;
				_currentPanelImage = value;
				ReleaseOwnedImage(replaced);
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public BackPicturesTransition TransitBackPictureAction
		{
			get
			{
				return _transitBackPictureAction;
			}
			set
			{
				_transitBackPictureAction = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public string BackgroundID
		{
			get
			{
				return _backgroundID;
			}
			set
			{
				_backgroundID = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public float TransitionTime
		{
			get
			{
				return Convert.ToSingle(_transitionTime.TotalSeconds);
			}
			set
			{
				_transitionTime = new TimeSpan(0, 0, 0, 0, Convert.ToInt32(1000f * value));
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public float AlertTransitionTime
		{
			get
			{
				return _alert.TransitionTime;
			}
			set
			{
				_alert.TransitionTime = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public float AlertMessageTransitionTime
		{
			get
			{
				return _alert.MessageTransitionTime;
			}
			set
			{
				_alert.MessageTransitionTime = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public float RefTransitionTime
		{
			get
			{
				return _reference.TransitionTime;
			}
			set
			{
				_reference.TransitionTime = value;
			}
		}

		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		public float RefMessageTransitionTime
		{
			get
			{
				return _reference.MessageTransitionTime;
			}
			set
			{
				_reference.MessageTransitionTime = value;
			}
		}

		public void BuildTransitionArray()
		{
			_transitionItem[0] = "None";
			_transitionItem[1] = "Ascend";
			_transitionItem[2] = "Away";
			_transitionItem[3] = "Blinds Horizontal";
			_transitionItem[4] = "Blinds Vertical";
			_transitionItem[5] = "Bow Tie";
			_transitionItem[6] = "Checkerboard";
			_transitionItem[7] = "Circle";
			_transitionItem[8] = "Circular Wipe";
			_transitionItem[9] = "Cross";
			_transitionItem[10] = "Descend";
			_transitionItem[11] = "Diamond";
			_transitionItem[12] = "Dissolve";
			_transitionItem[13] = "Doors Open";
			_transitionItem[14] = "Doors Close";
			_transitionItem[15] = "Fade";
			_transitionItem[16] = "Fan Up";
			_transitionItem[17] = "Flip Horizontal";
			_transitionItem[18] = "Flip Vertical";
			_transitionItem[19] = "Gentle Zoom";
			_transitionItem[20] = "Heart";
			_transitionItem[21] = "Mesh";
			_transitionItem[22] = "In Top";
			_transitionItem[23] = "In Left";
			_transitionItem[24] = "In Right";
			_transitionItem[25] = "In Bottom";
			_transitionItem[26] = "In Top Left";
			_transitionItem[27] = "In Top Right";
			_transitionItem[28] = "In Bottom Left";
			_transitionItem[29] = "In Bottom Right";
			_transitionItem[30] = "Mosaic";
			_transitionItem[31] = "Out Top";
			_transitionItem[32] = "Out Left";
			_transitionItem[33] = "Out Right";
			_transitionItem[34] = "Out Bottom";
			_transitionItem[35] = "Out Top Left";
			_transitionItem[36] = "Out Top Right";
			_transitionItem[37] = "Out Bottom Left";
			_transitionItem[38] = "Out Bottom Right";
			_transitionItem[39] = "Oval";
			_transitionItem[40] = "Random Bars";
			_transitionItem[41] = "Rectangle";
			_transitionItem[42] = "Rectangle In";
			_transitionItem[43] = "Reveal Top Down";
			_transitionItem[44] = "Reveal Left Right";
			_transitionItem[45] = "Reveal Right Left";
			_transitionItem[46] = "Reveal Down Up";
			_transitionItem[47] = "Scroll";
			_transitionItem[48] = "Spin";
			_transitionItem[49] = "Spiral";
			_transitionItem[50] = "Star";
			_transitionItem[51] = "Stretch Horizontal";
			_transitionItem[52] = "Stretch Vertical";
			_transitionItem[53] = "Wedge";
			_transitionItem[54] = "WindMill";
			_transitionItem[55] = "Zoom Away";
			_transitionItem[56] = "Zoom In";
			_transitionItem[57] = "Zoom Out";
		}

		public void ResetBitsArray()
		{
			BitsArraySet.Clear();
			TotalBitsArraySet = 0;
			int sizeDivisor = (_activeTransitionType == TransitionTypes.Dissolve) ? 90000 : 20000;
			DissolveSize = base.Height * base.Width / sizeDivisor + 1;
			DissolveCountX = base.Width / DissolveSize + 1;
			DissolveCountY = base.Height / DissolveSize + 1;
			DissolveTotal = DissolveCountX * DissolveCountY;
		}

		public void BuildTransitionsList(ToolStripComboBox InCombo)
		{
			BuildTransitionsList(InCombo, TransitionTypes.None);
		}

		public void BuildTransitionsList(ToolStripComboBox InCombo, TransitionTypes SelectedTransition)
		{
			InCombo.Items.Clear();
			for (int i = 0; i < 58; i++)
			{
				// (the English names are saved in the format data; the list shows them in the UI language, by index)
				string key = "Transition" + _transitionItem[i].Replace(" ", "");
				InCombo.Items.Add(UiText.Get(nameof(ImageTransitionControl), key));
			}
			InCombo.SelectedIndex = (int)SelectedTransition;
		}

		public int GetTransitionType(string SelectedTransitionText)
		{
			SelectedTransitionText = DataUtil.Trim(SelectedTransitionText);
			if (SelectedTransitionText == "")
			{
				return 0;
			}
			for (int i = 0; i < 58; i++)
			{
				if (_transitionItem[i] == SelectedTransitionText)
				{
					return i;
				}
			}
			return 0;
		}

		public string GetTransitionText(int InTransitionType)
		{
			try
			{
				return _transitionItem[InTransitionType];
			}
			catch
			{
			}
			return _transitionItem[0];
		}

		public ImageTransitionControl()
		{
			_alert = new TextOverlay(this, OverlayKind.Alert);
			_reference = new TextOverlay(this, OverlayKind.Reference);
			SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
			BuildTransitionArray();
			
			// Initialize cached objects for performance
			_cachedImageAttributes = new ImageAttributes();
			_cachedColorMatrix = new ColorMatrix();
			
			BackColor = Gf.TransparentColour;
		}

		/// <summary>
		/// Puts the default background picture in. Gf.SetDefaultBackScreen makes a new one for this screen
		/// alone at every call (show start, default background changed), so it is this screen's own: the one
		/// it replaces is disposed once no field of this screen refers to it any more (it may still be a
		/// background picture of the item shown now).
		/// </summary>
		public void SetDefaultBackgroundPicture(Image InBitmap)
		{
			Image replaced = BackgroundImage;
			BackgroundImage = InBitmap;
			AdoptImage(InBitmap);
			ReleaseOwnedImage(replaced);
		}

		// Guards _transitionGeneration and the progress written by Tick (thread-pool thread).
		private readonly Lock _transitionLock = new();
		// Bumped whenever a transition starts or is ended early; a Tick carries the value it was started with.
		private int _transitionGeneration;
		// Adopted backgrounds, copies and overflow composites are released after the last
		// picture field drops them. Reusable buffers have their own lifetime on this control.
		private readonly HashSet<Image> _ownImages = [];

		/// <summary>
		/// Makes <paramref name="image"/>, a picture just made for this screen alone, this screen's own
		/// (see _ownImages) and returns it. UI thread only.
		/// </summary>
		internal Image AdoptImage(Image image)
		{
			if (image != null)
			{
				_ownImages.Add(image);
			}
			return image;
		}

		// Draw buffers of this screen for Gf.DrawText (text layer and panel layer), two per layer and
		// never more. Gf.DrawText takes the layer shown before the draw as the transition's starting
		// layer (CurrentTextImage / CurrentPanelImage, no copy), draws into the other buffer, and makes
		// that NewTextImage / NewPanelImage only when the whole draw has succeeded. A draw that throws
		// halfway therefore leaves the shown layer unchanged. Every screen has its own buffers; a
		// buffer is reused while its size stays the same.
		private readonly Bitmap[] _textDrawBuffers = new Bitmap[2];
		private readonly Graphics[] _textDrawGraphics = new Graphics[2];
		private readonly Bitmap[] _panelDrawBuffers = new Bitmap[2];
		private readonly Graphics[] _panelDrawGraphics = new Graphics[2];

		/// <summary>Cleared text draw buffer of this screen that is not shown now (UI thread only).</summary>
		internal Graphics GetTextDrawGraphics(int width, int height, out Image image)
		{
			return GetHiddenDrawBuffer(_textDrawBuffers, _textDrawGraphics, _newTextImage, width, height, KnownInk, out image);
		}

		/// <summary>Cleared panel draw buffer of this screen that is not shown now (UI thread only).</summary>
		internal Graphics GetPanelDrawGraphics(int width, int height, out Image image)
		{
			return GetHiddenDrawBuffer(_panelDrawBuffers, _panelDrawGraphics, _newPanelImage, width, height, KnownInk, out image);
		}

		/// <summary>
		/// a074: on the next slides' screen only (null elsewhere): where each draw buffer has ink, found after its draw
		/// (NextSlideThumbnail). A buffer found there is cleared there only when it is drawn into again (the same
		/// cleared buffer); any other is cleared whole.
		/// </summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal Dictionary<Image, Rectangle> KnownInk { get; init; }

		private static Graphics GetHiddenDrawBuffer(Bitmap[] buffers, Graphics[] graphics, Image shownImage, int width, int height, Dictionary<Image, Rectangle> knownInk, out Image image)
		{
			int index = ReferenceEquals(shownImage, buffers[0]) ? 1 : 0;
			if (buffers[index] == null || buffers[index].Width != width || buffers[index].Height != height)
			{
				// Not shown, so no paint can reach it: safe to replace.
				if (buffers[index] != null) knownInk?.Remove(buffers[index]);
				graphics[index]?.Dispose();
				buffers[index]?.Dispose();
				graphics[index] = null;
				buffers[index] = null;
				buffers[index] = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
				graphics[index] = Graphics.FromImage(buffers[index]);
			}
			Graphics g = graphics[index];
			// The Graphics is reused: a draw that threw halfway may have left its state changed.
			// Start every draw from the state a new Graphics had before the buffers were reused.
			g.ResetTransform();
			g.ResetClip();
			g.SmoothingMode = SmoothingMode.Default;
			g.InterpolationMode = InterpolationMode.Default;
			g.PixelOffsetMode = PixelOffsetMode.Default;
			g.CompositingMode = CompositingMode.SourceOver;
			g.CompositingQuality = CompositingQuality.Default;
			g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
			if (knownInk != null && knownInk.Remove(buffers[index], out Rectangle ink))
			{
				if (!ink.IsEmpty)
				{
					g.SetClip(ink);
					g.Clear(Color.Transparent);
					g.ResetClip();
				}
			}
			else
			{
				g.Clear(Color.Transparent);
			}
			image = buffers[index];
			return g;
		}

		/// <summary>
		/// True while a transition started by Go has not painted its last (100 %) frame yet. A screen shown
		/// without a transition is not counted (its picture is painted at the next paint; see Control.Update).
		/// Read on the UI thread.
		/// </summary>
		internal bool TransitionPending => t != null;

		private bool CurrentPicturesFit(Size size) => new[] { _currentCombinedImage, _currentBackgroundPicture, _currentTextImage, _currentPanelImage }
			.All(image => image == null || image.Size == size);

		/// <summary>
		/// a144: the screen went from a large picture to a small one (a PowerPoint slide on a pane) or back, with no transition:
		/// nothing starts from the old pictures, so they and the buffers of that size are released.
		/// </summary>
		private void DropPicturesOfAnotherSize(Size size)
		{
			if (!CurrentPicturesFit(size))
			{
				CurrentCombinedImage = NewCombinedImage;
				CurrentBackgroundPicture = NewBackgroundPicture;
				CurrentTextImage = NewTextImage;
				CurrentPanelImage = NewPanelImage;
			}
			foreach (var (buffers, graphics) in new (Bitmap[], Graphics[])[] { (_textDrawBuffers, _textDrawGraphics), (_panelDrawBuffers, _panelDrawGraphics), (_compositeBuffers, null) })
			{
				for (int i = 0; i < buffers.Length; i++)
				{
					if (buffers[i] == null || buffers[i].Size == size || IsReferenced(buffers[i]))
						continue;
					if (graphics != null)
					{
						graphics[i]?.Dispose();
						graphics[i] = null;
					}
					buffers[i].Dispose();
					buffers[i] = null;
				}
			}
		}

		/// <summary>a144: a transition draws the old and the new pictures with one size: old ones of another size are made that large.</summary>
		private void FitCurrentPictures(Size size)
		{
			if (CurrentPicturesFit(size))
				return;
			Image Fit(Image image)
			{
				if (image == null || image.Size == size)
					return image;
				var fitted = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
				using (Graphics graphics = Graphics.FromImage(fitted))
				{
					graphics.CompositingMode = CompositingMode.SourceCopy;
					graphics.PixelOffsetMode = PixelOffsetMode.Half;
					graphics.DrawImage(image, new Rectangle(Point.Empty, size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
				}
				return AdoptImage(fitted);
			}
			CurrentCombinedImage = Fit(CurrentCombinedImage);
			CurrentBackgroundPicture = Fit(CurrentBackgroundPicture);
			CurrentTextImage = Fit(CurrentTextImage);
			CurrentPanelImage = Fit(CurrentPanelImage);
		}

		private Bitmap GetCompositeBuffer(Size size)
		{
			int available = -1;
			Bitmap reusable = null;
			for (int i = 0; i < _compositeBuffers.Length; i++)
			{
				Bitmap buffer = _compositeBuffers[i];
				if (buffer != null && IsReferenced(buffer))
					continue;
				if (buffer?.Size == size)
					reusable ??= buffer;
				else
				{
					buffer?.Dispose();
					_compositeBuffers[i] = null;
					available = i;
				}
			}
			if (reusable != null)
				return reusable;
			if (available >= 0)
				return _compositeBuffers[available] = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);

			// A caller may have assigned past composites to additional picture fields.
			return (Bitmap)AdoptImage(new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb));
		}

		/// <summary>
		/// a074: false on a screen that is never shown and whose layers are read as they are (the next slides'
		/// thumbnails, NextSlideThumbnail, which draws with TransitionAction.None only): Go then leaves them uncombined
		/// and NewCombinedImage unset. Every screen that is shown keeps true.
		/// </summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal bool CombineOnGo { get; init; } = true;

		/// <summary>a145: a pane of the main window, seen by the operator alone: its pictures are small (Gf.SmallPictureSize), what
		/// is drawn on them is laid out for the output as on the show's screen.</summary>
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
		internal bool SmallPictures { get; init; }

		/// <summary>a074: the last Go was for the live camera (its picture the key colour), read where Go does not combine.</summary>
		internal bool LiveCamOnShowAtGo { get; private set; }

		public void Go(TransitionAction TransitionAction, bool InFirstShowing, bool ClearAll, bool DoActiveIndicator, bool LiveCamOnShow)
		{
			if (!InFirstShowing && !DoActiveIndicator)
			{
				StartDueReference(); // (the slide turned before this screen painted the reference: it goes on, as where it was painted)
			}
			ItemFirstShowing = InFirstShowing || DoActiveIndicator;
			_referenceDueAt = Timestamp();
			LiveCamOnShowAtGo = LiveCamOnShow;
			if (!CombineOnGo)
			{
				return;
			}
			Bitmap composed = GetCompositeBuffer(NewBackgroundPicture.Size);
			try
			{
				using Graphics graphics = Graphics.FromImage(composed);
				if (LiveCamOnShow)
					graphics.Clear(Gf.TransparentColour);
				else
				{
					graphics.CompositingMode = CompositingMode.SourceCopy;
					graphics.DrawImageUnscaled(NewBackgroundPicture, 0, 0);
					graphics.CompositingMode = CompositingMode.SourceOver;
					graphics.DrawImageUnscaled(NewTextImage, 0, 0);
					graphics.DrawImageUnscaled(NewPanelImage, 0, 0);
				}
			}
			catch
			{
				ReleaseOwnedImage(composed);
				throw;
			}

			// (with no room there is no paint, which would end the transition)
			if (TransitionAction == TransitionAction.None || Width <= 0 || Height <= 0)
			{
				lock (_transitionLock)
				{
					// Ends a transition that may still be running: its Ticks no longer write progress.
					_transitionGeneration++;
					_currentPercentage = 100f;
				}
				// Its timer is disposed here too, as the 100 % paint would (a running timer stops ticking by
				// itself at 100 %, but is disposed only by the 100 % paint, EndFailedTransition or Go).
				t?.Dispose();
				t = null;
				if (ClearAll)
				{
					StopRef();
				}
				NewCombinedImage = composed;
				DropPicturesOfAnotherSize(composed.Size);
				Invalidate();
				return;
			}
			if (NewCombinedImage != null)
			{
				CurrentCombinedImage = NewCombinedImage;
			}
			NewCombinedImage = composed;
			if (TransitionAction != TransitionAction.AsFade && TransitionType == TransitionTypes.None)
				DropPicturesOfAnotherSize(composed.Size); // (only the new picture is painted: scaling the old ones cost 140 ms)
			else
				FitCurrentPictures(composed.Size);
			// Dispose previous timer to prevent multiple timers running
			t?.Dispose();
			var tickState = new TransitionTickState();
			lock (_transitionLock)
			{
				tickState.Generation = ++_transitionGeneration;
				// AsFade fades this one transition; TransitionType itself (what callers set) is left as it is.
				_activeTransitionType = (TransitionAction == TransitionAction.AsFade) ? TransitionTypes.Fade : _transitionType;
				_currentPercentage = 0f;
				_startTimestamp = Timestamp();
				if (_activeTransitionType != TransitionTypes.None)
				{
					_referenceDueAt = _startTimestamp + (long)(_transitionTime.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
				}
			}
			// Created stopped and started only once its callback can see it (tickState.Timer), so even a first
			// Tick that comes at once can stop it at 100 %.
			System.Threading.Timer timer = new(Tick, tickState, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
			tickState.Timer = timer;
			t = timer;
			timer.Change(40, 40);
			ResetBitsArray();
			if (ClearAll)
			{
				StopRef();
			}
			Invalidate();
		}

		private void Tick(object state)
		{
			// Runs on a thread-pool thread. A Tick of a transition that has ended (replaced by Go,
			// ended after a failed paint) must not write progress: it could put a finished screen back
			// to a half blend with no timer left to finish it. The check and the write are one step
			// under the lock that also ends transitions.
			if (state is not TransitionTickState tickState)
			{
				return;
			}
			bool complete;
			lock (_transitionLock)
			{
				if (tickState.Generation != _transitionGeneration)
				{
					return;
				}
				_currentPercentage = ((_activeTransitionType == TransitionTypes.None) ? 100f : Convert.ToSingle(100.0 / _transitionTime.TotalSeconds * SecondsSince(_startTimestamp)));
				if (_currentPercentage > 100f)
				{
					_currentPercentage = 100f;
				}
				complete = _currentPercentage >= 100f;
			}
			if (complete)
			{
				// The last frame is due: the 100 % paint disposes the timer. Until then (a hidden screen may
				// not paint for a long time) it no longer ticks.
				StopTicking(tickState);
			}
			InvalidateFromTimer();
		}

		// What a transition's Tick is started with: its generation (see Tick) and its own timer, so a Tick
		// only ever stops the timer it runs on.
		private sealed class TransitionTickState : TimerHandle
		{
			public int Generation;
		}

		// A timer as its own callback sees it (set right after the timer is made).
		private class TimerHandle
		{
			public volatile System.Threading.Timer Timer;
		}

		/// <summary>
		/// Stops the timer of <paramref name="handle"/> firing (it stays to be disposed by its owner). Called
		/// from that timer's own callback; the owner may have disposed it meanwhile. Never throws.
		/// </summary>
		private static void StopTicking(TimerHandle handle)
		{
			try
			{
				handle?.Timer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
			}
			catch (ObjectDisposedException)
			{
			}
		}

		// A start timestamp so far back that any progress measured from it is complete: StopAlert / StopRef
		// (it was the date 2005-01-01 with the wall clock).
		private const long ExpiredTimestamp = long.MinValue / 4;

		/// <summary>
		/// Now, for transition and overlay progress: Stopwatch ticks, which only move forward (the wall clock,
		/// DateTime.Now, can step back with a time sync or a manual change, which made the progress negative).
		/// </summary>
		private static long Timestamp()
		{
			return System.Diagnostics.Stopwatch.GetTimestamp();
		}

		/// <summary>Seconds since <paramref name="timestamp"/> (Timestamp), never negative.</summary>
		private static double SecondsSince(long timestamp)
		{
			double seconds = (double)(System.Diagnostics.Stopwatch.GetTimestamp() - timestamp) / System.Diagnostics.Stopwatch.Frequency;
			return (seconds > 0.0) ? seconds : 0.0;
		}

		/// <summary>
		/// Invalidate for the timer callbacks (Tick, TextOverlay.Tick), which run on thread-pool threads.
		/// Timer.Dispose does not wait for a callback that is already running, so one can reach this while the
		/// control is being disposed (the show window closing, the app exiting). Invalidate there could try to
		/// create the handle on this thread and throw; an exception in a timer callback ends the process.
		/// </summary>
		private void InvalidateFromTimer()
		{
			if (IsDisposed || Disposing || !IsHandleCreated)
			{
				return;
			}
			try
			{
				Invalidate();
			}
			catch (Exception ex)
			{
				// The handle can still be destroyed between the check and Invalidate (ObjectDisposedException,
				// InvalidOperationException, Win32Exception from a handle re-created on this thread). Any
				// exception here would end the process; the next paint, if the screen still exists, catches up.
				System.Diagnostics.Trace.WriteLine("ImageTransitionControl timer repaint skipped: " + ex.Message);
			}
		}

		/// <summary>
		/// Disposes a picture this screen owns (a combined image Go made, a background picture or copy
		/// adopted with AdoptImage) once no field of this screen refers to it any more: paint and Go read
		/// pictures only through these fields, on this (UI) thread. Pictures of another owner are not this
		/// screen's and are left alone.
		/// </summary>
		private void ReleaseOwnedImage(Image image)
		{
			if (image == null || IsReferenced(image))
			{
				return;
			}
			if (_ownImages.Remove(image))
			{
				image.Dispose();
			}
		}

		private bool IsReferenced(Image image)
		{
			return ReferenceEquals(image, _currentCombinedImage) || ReferenceEquals(image, _newCombinedImage)
				|| ReferenceEquals(image, _newBackgroundPicture) || ReferenceEquals(image, _currentBackgroundPicture)
				|| ReferenceEquals(image, _newTextImage) || ReferenceEquals(image, _currentTextImage)
				|| ReferenceEquals(image, _newPanelImage) || ReferenceEquals(image, _currentPanelImage)
				|| ReferenceEquals(image, BackgroundImage);
		}

		private void DrawDefaultBackPattern(PaintEventArgs e)
		{
			Image background = BackgroundImage;
			if (background == null)
			{
				// No default background yet (a paint before SetDefaultBackgroundPicture): black, as the
				// screen shows before a show starts. It threw at every paint.
				e.Graphics.FillRectangle(Brushes.Black, base.ClientRectangle);
				return;
			}
			DrawImageToOutput(e, background, base.ClientRectangle, new Rectangle(0, 0, background.Width, background.Height), null);
		}

		private void DrawBackPatternOnWorkSpace(ref Graphics g, Image InBackgroundImage)
		{
			if (InBackgroundImage == null)
			{
				// No default background yet: black, as DrawDefaultBackPattern draws then (it used to throw).
				g.FillRectangle(Brushes.Black, 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height);
				return;
			}
			g.DrawImage(InBackgroundImage, new Rectangle(0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height), 0, 0, _newBackgroundPicture.Width, _newBackgroundPicture.Height, GraphicsUnit.Pixel);
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			// An exception leaving OnPaint makes WinForms stop painting this control for good (red
			// cross); on the show window that would be the projector until restart. A failed frame is
			// therefore caught here: logged (repeats only counted), shown in the main form's error
			// notice, and skipped. A failed transition frame also ends the transition (see
			// EndFailedTransition). The next paint is attempted normally.
			try
			{
				PaintScreen(e);
				_failedPaintRetries = 0;
			}
			catch (Exception ex)
			{
				FrmMain.WriteDebugLogThrottled("ImageTransitionControl.OnPaint (" + Name + ")", ex);
				FrmMain.ReportErrorNotice(UiText.Format(nameof(ImageTransitionControl), "ScreenNotDrawn", Name, ex.Message));
				EndFailedTransition();
				// The control paints double-buffered: WinForms puts the back buffer on the screen even
				// when this paint threw, so an empty or half-drawn frame would show black where nothing
				// was drawn, and stay until the next slide. Cover it with the last complete picture.
				PaintLastCompletePicture(e);
				RequestRetryPaint();
			}
		}

		// Retry paints requested in a row after failed paints (RequestRetryPaint); a paint that succeeds resets it.
		private int _failedPaintRetries;
		private const int MaxFailedPaintRetries = 3;

		/// <summary>
		/// Draws the last complete picture of this screen over a frame whose paint failed: the combined
		/// image Go composed last (background, text and panel of the item shown now), which is also
		/// what the screen shows at the end of a transition. Alert and reference text, drawn on top in
		/// each paint, are missing from this frame. Draws nothing when there is no such picture yet.
		/// Allocates no bitmap and never throws.
		/// </summary>
		private void PaintLastCompletePicture(PaintEventArgs e)
		{
			Image picture = _newCombinedImage;
			if (picture == null)
			{
				return;
			}
			try
			{
				Graphics g = e.Graphics;
				// The failed paint may have left a transform (zoom transitions), a clip (shape
				// transitions) or another mode set.
				g.ResetTransform();
				g.ResetClip();
				g.CompositingMode = CompositingMode.SourceCopy;
				g.DrawImage(picture, base.ClientRectangle, 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel);
			}
			catch
			{
			}
		}

		/// <summary>
		/// Asks for one more paint after a failed one, posted (not from inside this paint), at most
		/// MaxFailedPaintRetries times in a row: a paint that keeps failing cannot repaint itself in a
		/// loop. Never throws.
		/// </summary>
		private void RequestRetryPaint()
		{
			if (_failedPaintRetries >= MaxFailedPaintRetries)
			{
				return;
			}
			_failedPaintRetries++;
			try
			{
				if (IsHandleCreated && !IsDisposed)
				{
					BeginInvoke((MethodInvoker)delegate
					{
						if (!IsDisposed)
						{
							Invalidate();
						}
					});
				}
			}
			catch
			{
			}
		}

		/// <summary>
		/// Treats the running transition as finished after a paint failed. The transition timer stops
		/// ticking by itself only at 100 % and is disposed by the 100 % paint, so a frame failing before
		/// that would keep it invalidating (about 25 times a second, every frame failing again). The next
		/// paint then draws the new image as the end of a transition does.
		/// </summary>
		private void EndFailedTransition()
		{
			System.Threading.Timer timer = t;
			t = null;
			timer?.Dispose();
			lock (_transitionLock)
			{
				// Ticks of this transition still queued do not write progress any more (see Tick).
				_transitionGeneration++;
				_currentPercentage = 100f;
			}
		}

		// GDI+ objects made for one transition frame (the work space's Graphics, paths, regions, matrices).
		// PaintScreen disposes them when the frame ends, also when it throws. Most branches dispose them
		// themselves as well; disposing twice is harmless. UI thread only (paint).
		private readonly List<IDisposable> _frameObjects = [];

		private const PixelFormat WorkSpaceFormat = PixelFormat.Format32bppPArgb;

		private void PaintScreen(PaintEventArgs e)
		{
			if (_currentCombinedImage == null || _newCombinedImage == null)
			{
				DrawDefaultBackPattern(e);
				return;
			}
			try
			{
				PaintFrame(e);
			}
			finally
			{
				ReleaseFrameObjects();
				// A shape transition's clip and a zoom transition's transform end with the frame.
				try
				{
					e.Graphics.ResetClip();
					e.Graphics.ResetTransform();
				}
				catch
				{
				}
			}
			base.OnPaint(e);
		}
	
		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				// Stop and release the transition timer.
				t?.Dispose();
				// The alert and the reference: their timers, setup Graphics and bitmaps.
				_alert?.Dispose();
				_reference?.Dispose();

				// Graphics objects.
				wsg?.Dispose();
				foreach (var buffer in _compositeBuffers)
					buffer?.Dispose();

				// Dispose images adopted by this control. Borrowed picture fields have other owners.
				foreach (Image owned in _ownImages)
				{
					owned.Dispose();
				}
				_ownImages.Clear();
				// This screen's own layer buffers; their Graphics first, before the bitmaps they draw on.
				for (int i = 0; i < 2; i++)
				{
					_textDrawGraphics[i]?.Dispose();
					_panelDrawGraphics[i]?.Dispose();
					_textDrawBuffers[i]?.Dispose();
					_panelDrawBuffers[i]?.Dispose();
				}
				_workSpace?.Dispose();
				_workSpace = null;

				// Cached objects cleanup
				_cachedImageAttributes?.Dispose();
				// ColorMatrix does not have Dispose method
				_cachedColorMatrix = null;
			}

			base.Dispose(disposing);
		}
	}
