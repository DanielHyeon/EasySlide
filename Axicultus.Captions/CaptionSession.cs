using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Axicultus.Wpf.Captions;

/// <summary>Image is a data URL of a score half shown instead of the text (ScoreBox: on the text's box). Back is the box's colour as CSS (#RRGGBBAA), Size the text size in %.</summary>
public sealed record PublishedCaption(long Revision, string Text, string Color = CaptionStyle.DefaultColor, bool Box = true, string? Image = null, int Lines = 3,
    double ScoreHeight = .22, string Back = "#101010CC", int Size = 100, bool ScoreBox = false);
public sealed record CaptionTake(DateTimeOffset Time, string Text);
/// <summary>
/// The caption console's kept choices: look and destinations (Camera is the output screen's camera caption, Obs
/// the browser source), Sync: the console's next/previous also turn the output screen, Lines: the fixed
/// height of the caption area (1 to 3 lines), and Preview: the height the operator gave the caption tab's camera
/// preview (0: the column's width at 16:9). Key: the third destination, the ATEM one, by KeyMethod: the key screen (a053), on
/// the monitor KeyMonitor (a Windows device name, null: none chosen; never on without one) in KeyColor (green or black), or the
/// ATEM media pool (a068) through the keyer PoolKeyer (DSK 1 or USK 1) with the still slots PoolFirst-PoolLast (1-based),
/// put on air by AUTO (PoolAuto) or CUT. LookOpen: the caption tab's "look" fold is open (a077; closed by default).
/// BackColor and Clear: the box's colour and how clear it is in % (0: solid), Size: the text size in % of the usual one (5%
/// of the screen's height); the caption area grows and shrinks with it (a094). ScoreBack: what is behind a score row (a097): 0
/// its own paper, 1 the text's box, 2 nothing; without its paper it is drawn in the text's colour.
/// </summary>
public sealed record CaptionStyle(string Color = CaptionStyle.DefaultColor, bool Box = true, bool Camera = true, bool Obs = true, bool Sync = false, int Lines = 3,
    int Score = 1, string Display = CaptionStyle.AutoDisplay, double Preview = 0, bool Key = false, string? KeyMonitor = null,
    string KeyColor = CaptionStyle.GreenKey, string KeyMethod = CaptionStyle.ScreenMethod, string PoolKeyer = CaptionStyle.DownstreamKeyer,
    int PoolFirst = 11, int PoolLast = 20, bool PoolAuto = false, bool LookOpen = false,
    string BackColor = CaptionStyle.DefaultBackColor, int Clear = 20, int Size = 100, int ScoreBack = 0)
{
    /// <summary>The ATEM destination's ways: the key screen (a053) and the media pool (a068).</summary>
    public const string ScreenMethod = "screen", PoolMethod = "pool";
    /// <summary>The media pool's keyers: downstream key 1 (the default) and upstream key 1 as a luma key.</summary>
    public const string DownstreamKeyer = "dsk", UpstreamKeyer = "usk";
    /// <summary>The still slots that may be chosen: an ATEM Mini Pro's 20.</summary>
    public const int PoolSlots = 20;
    public const string DefaultColor = "#FFFFFF";
    /// <summary>The key screen's colours: green for a chroma key (the default), black for a luma key.</summary>
    public const string GreenKey = "#00FF00", BlackKey = "#000000";
    /// <summary>The box behind the text unless another colour is chosen: dark.</summary>
    public const string DefaultBackColor = "#101010";
    /// <summary>The text sizes and the box's clearness to choose from, in %.</summary>
    public static IReadOnlyList<int> Sizes { get; } = [.. Enumerable.Range(6, 15).Select(n => n * 10)];
    public static IReadOnlyList<int> Clears { get; } = [.. Enumerable.Range(0, 11).Select(n => n * 10)];

    /// <summary>The box behind the text, as clear as chosen (the camera screen and the OBS page); all clear without a box.</summary>
    internal Color Background() => Box
        ? (Color)ColorConverter.ConvertFromString(BackColor) with { A = (byte)Math.Round(255 * (100 - Clear) / 100d) }
        : Colors.Transparent;

    /// <summary>The box behind a score row drawn without its paper: the text's, or nothing.</summary>
    internal Color ScoreBackground() => ScoreBack == 1 ? Background() : Colors.Transparent;

    // The nearest of the choices (a value typed into the file), so the lists always show the one in use.
    internal static int Nearest(IReadOnlyList<int> choices, int value) => choices.MinBy(choice => Math.Abs((long)choice - value));

    private static string ParseColor(string? color, string otherwise) =>
        color != null && System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$") ? color.ToUpperInvariant() : otherwise;
    /// <summary>Display: auto (per slide, the score where its content picture shows staves, else the text), text, score, scoretext.</summary>
    public const string AutoDisplay = "auto";
    /// <summary>
    /// The kept choices put in range: a missing (null) or malformed color is the default color; a blank key monitor is none,
    /// the key screen is off without one, and a key colour other than black is green; a method other than the media pool is
    /// the key screen, a keyer other than USK 1 is DSK 1, and the slots are within 1-20, the last not before the first.
    /// </summary>
    public static CaptionStyle Parse(string? color, bool box, bool camera = true, bool obs = true, bool sync = false, int lines = 3, int score = 1,
        string? display = null, double preview = 0, bool key = false, string? keyMonitor = null, string? keyColor = null, string? keyMethod = null,
        string? poolKeyer = null, int poolFirst = 11, int poolLast = 20, bool poolAuto = false, bool lookOpen = false,
        string? backColor = null, int clear = 20, int size = 100, int scoreBack = 0) =>
        new CaptionStyle(ParseColor(color, DefaultColor), box, camera, obs, sync,
            Math.Clamp(lines, 1, 3), Math.Clamp(score, 0, 2), ParseDisplay(display), double.IsFinite(preview) && preview > 0 ? preview : 0,
            KeyMethod: keyMethod ?? ScreenMethod, PoolKeyer: poolKeyer ?? DownstreamKeyer, PoolFirst: poolFirst, PoolLast: poolLast, PoolAuto: poolAuto, LookOpen: lookOpen,
            BackColor: ParseColor(backColor, DefaultBackColor), Clear: Nearest(Clears, clear), Size: Nearest(Sizes, size), ScoreBack: Math.Clamp(scoreBack, 0, 2))
            .WithKey(key, keyMonitor, keyColor);

    public static string ParseDisplay(string? display) => display is "text" or "score" or "scoretext" ? display : AutoDisplay;

    // The ATEM destination's choices in range (Parse's rule, also for a style the console sets).
    internal CaptionStyle WithKey(bool key, string? monitor, string? color)
    {
        monitor = string.IsNullOrWhiteSpace(monitor) ? null : monitor;
        string method = KeyMethod == PoolMethod ? PoolMethod : ScreenMethod;
        int first = Math.Clamp(PoolFirst, 1, PoolSlots);
        return this with
        {
            KeyMonitor = monitor, KeyMethod = method, Key = key && (monitor != null || method == PoolMethod),
            KeyColor = string.Equals(color, BlackKey, StringComparison.Ordinal) ? BlackKey : GreenKey,
            PoolKeyer = PoolKeyer == UpstreamKeyer ? UpstreamKeyer : DownstreamKeyer, PoolFirst = first, PoolLast = Math.Clamp(PoolLast, first, PoolSlots),
        };
    }

    /// <summary>Most of the screen height a score row may take: small, medium, large.</summary>
    public static double ScoreHeight(int score) => score switch { 0 => .18, 2 => .42, _ => .22 };
}

/// <summary>All mutations run on the operator Dispatcher. Remote observers receive only published text.</summary>
public sealed class CaptionSession : ObservableObject, IDisposable
{
    private readonly ICaptionLiveSource _live;
    private string _text = "";
    private bool _visible;
    private CaptionLiveState _previousState;
    private string? _lastSlidePath;
    private int _lastSlideNumber;
    private readonly ICaptionSlideShow? _show;
    private readonly DispatcherTimer? _poll;
    private bool _polling;
    private int? _showSlide; // the native show's slide when last seen
    private long _generation;

    private readonly string? _stylePath;
    private BitmapSource? _image, _drawnImage; // (as given, and as it goes out: without its paper when chosen so)
    private string? _imageUrl;

    // The thread the session was made on (made for it there when it has none yet: a WinForms host's UI thread).
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Lock _liveGate = new(); // a live change is handled at once or queued as one step: in arrival order
    private int _queuedLive; // live changes queued, not handled yet (under _liveGate)
    private bool _disposed;

    public CaptionSession(ICaptionLiveSource live, ICaptionSlideShow? show = null, string? stylePath = null)
    {
        _live = live;
        _show = show;
        _stylePath = stylePath;
        Style = ReadStyle(tries: 5) ?? Style;
        if (show != null)
        {
            _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            _poll.Tick += PollNativeSlide;
        }
        _previousState = live.Current.State;
        live.Changed += OnLiveChanged;
    }

    // The kept look; null when there is none. A file that cannot be read now (another program holds or writes it) sets
    // StyleNotRead; of one that is no look a copy is kept (StyleRejected). An item that cannot be read is its default.
    private CaptionStyle? ReadStyle(int tries)
    {
        StyleNotRead = null;
        _styleMissing = _stylePath != null && !File.Exists(_stylePath);
        try
        {
            if (_stylePath == null || _styleMissing) return null;
            var saved = SettingsJson.ReadFile(_stylePath, tries, static text => SettingsJson.Read<CaptionStyle>(text) ?? throw new JsonException());
            return CaptionStyle.Parse(saved.Color, saved.Box, saved.Camera, saved.Obs, saved.Sync, saved.Lines, saved.Score, saved.Display, saved.Preview,
                    saved.Key, saved.KeyMonitor, saved.KeyColor, saved.KeyMethod, saved.PoolKeyer, saved.PoolFirst, saved.PoolLast, saved.PoolAuto, saved.LookOpen,
                    saved.BackColor, saved.Clear, saved.Size, saved.ScoreBack);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { StyleNotRead = error; }
        catch (Exception error) // (no look at all: the start goes on)
        {
            StyleRejected = SettingsJson.KeepRejected(_stylePath!);
            if (StyleRejected == null) StyleNotRead = error; // (no copy: nothing is written over it)
            else OnPropertyChanged(nameof(StyleRejected));
        }
        return null;
    }

    private bool _styleMissing; // (taken away for a moment by a program that replaces it: looked for again at the next change)

    /// <summary>The copy that was kept of a look file that is broken; null when it was not.</summary>
    public string? StyleRejected { get; private set; }

    /// <summary>The operator was told so by a console (each worship list has its own).</summary>
    internal bool StyleRejectedTold { get; set; }

    /// <summary>Why the kept look could not be read; null when it was. Nothing is written over it then: each change of the look
    /// reads it again first, and what was chosen in this run goes over it.</summary>
    public Exception? StyleNotRead { get; private set; }
    private readonly HashSet<string> _chosenUnread = []; // the look's items chosen until then

    // The file's look with this run's choices, read while a caption is visible: it is in the file, and in use once the caption is hidden.
    private CaptionStyle? _lateStyle;

    // The look for the file; style becomes the one to use now.
    private CaptionStyle OverKeptStyle(ref CaptionStyle style)
    {
        var (now, next) = (Items(Style), Items(style));
        _chosenUnread.UnionWith(next.Where(item => !JsonNode.DeepEquals(item.Value, now[item.Key])).Select(item => item.Key));
        if ((_lateStyle ?? ReadStyle(tries: 1)) is not { } kept) return style;
        var items = Items(kept);
        foreach (string name in _chosenUnread) items[name] = next[name]?.DeepClone();
        kept = items.Deserialize<CaptionStyle>()!;
        kept = kept.WithKey(kept.Key, kept.KeyMonitor, kept.KeyColor);
        _lateStyle = Visible ? kept : null;
        if (!Visible) style = kept;
        return kept;
        static JsonObject Items(CaptionStyle look) => JsonSerializer.SerializeToNode(look)!.AsObject();
    }

    private void UseLateStyle()
    {
        if (_lateStyle is not { } late || Visible) return;
        _lateStyle = null;
        SetStyle(late);
    }

    /// <summary>
    /// May a caption be shown now (the app's licence)? Asked each time one is put on air: when the answer is no, nothing
    /// at all changes. Hiding is never asked about. Always yes unless the app sets it.
    /// </summary>
    public Func<bool> MayShow { get; set; } = static () => true;
    /// <summary>Why not, in a sentence for the operator; the console shows it. Set together with <see cref="MayShow"/>.</summary>
    public Func<string?> Refusal { get; set; } = static () => null;

    public CaptionDeck? Deck { get; private set; }
    public Dictionary<int, string> Overrides { get; } = [];
    public List<CaptionTake> History { get; } = [];
    public int CurrentSlide { get; private set; } = 1;
    public string BoxKey { get; private set; } = "";
    public bool Following { get; private set; }
    public bool Visible => _visible;
    /// <summary>The output screen is blacked out or on standby: a caption chosen on air does not go out (a023).</summary>
    public bool ScreenOff => _live.Current.State is CaptionLiveState.Hidden or CaptionLiveState.Standby;
    public PublishedCaption Published { get; private set; } = new(0, "");
    public string PublicText => Published.Text;
    public ImageSource? PublicImage { get; private set; }
    public bool HasText => PublicText.Length > 0 || PublicImage != null;
    public bool HasPublicText => PublicText.Length > 0;
    /// <summary>The text and picture that would be published if the caption were on air (only shown by the console).</summary>
    public string ReadyText { get; private set; } = "";
    public ImageSource? ReadyImage { get; private set; }
    public CaptionStyle Style { get; private set; } = new();
    public Brush CaptionForeground => Look().Foreground;
    public Brush CaptionBackground => Look().Background;
    public Brush ScoreBackground => Style.ScoreBack == 1 ? CaptionBackground : Brushes.Transparent;
    // The brushes of the current look, made once per look (one object until it changes, so the console sees no change).
    private (string Color, Color Back, Brush? Foreground, Brush? Background) _look;
    private (Brush Foreground, Brush Background) Look()
    {
        var back = Style.Background();
        if (_look.Foreground == null || _look.Color != Style.Color || _look.Back != back)
            _look = (Style.Color, back, Frozen((Color)ColorConverter.ConvertFromString(Style.Color)), Frozen(back));
        return (_look.Foreground!, _look.Background!);
    }
    private static Brush Frozen(Color color) { var brush = new SolidColorBrush(color); brush.Freeze(); return brush; }

    /// <summary>The look could not be written to its file: it is the look now, and the next change writes it too. Raised once
    /// until a save works again.</summary>
    public event Action<Exception>? StyleSaveFailed;

    public void SetStyle(CaptionStyle style)
    {
        style = (style with { Display = CaptionStyle.ParseDisplay(style.Display) }).WithKey(style.Key, style.KeyMonitor, style.KeyColor);
        if (style == Style) return;
        var forTheFile = StyleNotRead != null || _styleMissing || _lateStyle != null ? OverKeptStyle(ref style) : style;
        bool obsChanged = style.Obs != Style.Obs;
        bool scoreChanged = ScoreLook(style) != ScoreLook(Style);
        Style = style;
        if (scoreChanged) DrawImage();
        OnPropertyChanged(nameof(Style));
        OnPropertyChanged(nameof(CaptionForeground));
        OnPropertyChanged(nameof(CaptionBackground));
        OnPropertyChanged(nameof(ScoreBackground));
        OnPropertyChanged(nameof(AudienceEnabled));
        OnPropertyChanged(nameof(ObsEnabled));
        OnPropertyChanged(nameof(KeyEnabled));
        OnPropertyChanged(nameof(SyncShow));
        OnPropertyChanged(nameof(CaptionLines));
        OnPropertyChanged(nameof(ScoreSize));
        OnPropertyChanged(nameof(ScoreBack));
        OnPropertyChanged(nameof(CaptionSize));
        OnPropertyChanged(nameof(CaptionClear));
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(HasAudienceText));
        SaveStyle(forTheFile);
        Emit();
        if (obsChanged) PublishedChanged?.Invoke(Published); // the OBS page shows or drops the current caption
    }

    // Through a file beside it, so a stop in the middle leaves the earlier look; the profile folder may not exist yet.
    private void SaveStyle(CaptionStyle style)
    {
        if (_stylePath == null) return;
        string temp = _stylePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (StyleNotRead != null) throw new IOException(StyleNotRead.Message);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_stylePath))!);
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, style);
                output.Flush(flushToDisk: true); // (a power cut after the move would leave a file of zeros)
            }
            File.Move(temp, _stylePath, overwrite: true);
            _saveFailureTold = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); }
            catch (Exception left) when (left is IOException or UnauthorizedAccessException) { }
            if (_saveFailureTold) return;
            _saveFailureTold = true;
            StyleSaveFailed?.Invoke(error);
        }
    }

    private bool _saveFailureTold;

    private bool _imageWithText;
    private string? _imageCaption;

    /// <summary>
    /// Shows a picture (a row of a score slide) instead of the text, or above it; null returns to the text.
    /// caption, when given, is the text under the picture instead of the slide's (the lyrics of that row).
    /// </summary>
    public void SetImage(BitmapSource? image, bool withText = false, string? caption = null)
    {
        if (ReferenceEquals(image, _image) && withText == _imageWithText && caption == _imageCaption) return;
        _imageWithText = withText;
        _imageCaption = caption;
        if (ReferenceEquals(image, _image)) { Emit(); return; }
        _image = image;
        DrawImage();
        Emit();
    }

    // How a score row is drawn in the look: null as it is; else in this colour, with an outline when nothing is behind it.
    private static (string Color, bool Outline)? ScoreLook(CaptionStyle style) =>
        style.ScoreBack == 0 ? null : (style.Color, style.ScoreBackground().A == 0);

    private void DrawImage()
    {
        _drawnImage = _image != null && ScoreLook(Style) is var (color, outline) ? ScoreInk.Draw(_image, (Color)ColorConverter.ConvertFromString(color), outline) : _image;
        _imageUrl = _drawnImage == null ? null
            : ReferenceEquals(_drawnImage, _image) ? "data:image/jpeg;base64," + Encode(_drawnImage, new JpegBitmapEncoder { QualityLevel = 88 })
            : "data:image/png;base64," + Encode(_drawnImage, new PngBitmapEncoder()); // (clear where there is no ink)
    }

    private static string Encode(BitmapSource image, BitmapEncoder encoder)
    {
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return Convert.ToBase64String(stream.ToArray());
    }
    /// <summary>Destination: the camera caption on Axicultus's output screen.</summary>
    public bool AudienceEnabled
    {
        get => Style.Camera;
        set { if (value != Style.Camera) SetStyle(Style with { Camera = value }); }
    }

    /// <summary>Destination: the OBS browser source.</summary>
    public bool ObsEnabled
    {
        get => Style.Obs;
        set { if (value != Style.Obs) SetStyle(Style with { Obs = value }); }
    }

    /// <summary>Destination: the ATEM one, the key screen (a053; it cannot be on without a monitor chosen) or the media pool (a068).</summary>
    public bool KeyEnabled
    {
        get => Style.Key;
        set { if (value != Style.Key) SetStyle(Style with { Key = value }); }
    }

    /// <summary>The console's next/previous turn the output screen too; the caption then follows the screen.</summary>
    public bool SyncShow
    {
        get => Style.Sync;
        set { if (value != Style.Sync) SetStyle(Style with { Sync = value }); }
    }

    /// <summary>Height of the caption area in lines (1 to 3); longer text shrinks to fit it (the area grows for it at a size over 100 %).</summary>
    public int CaptionLines
    {
        get => Style.Lines;
        set { value = Math.Clamp(value, 1, 3); if (value != Style.Lines) SetStyle(Style with { Lines = value }); }
    }

    /// <summary>Score row size: 0 small, 1 medium, 2 large (see <see cref="CaptionStyle.ScoreHeight"/>).</summary>
    public int ScoreSize
    {
        get => Style.Score;
        set { value = Math.Clamp(value, 0, 2); if (value != Style.Score) SetStyle(Style with { Score = value }); }
    }

    /// <summary>What is behind a score row: 0 its own paper, 1 the text's box, 2 nothing.</summary>
    public int ScoreBack
    {
        get => Style.ScoreBack;
        set { value = Math.Clamp(value, 0, 2); if (value != Style.ScoreBack) SetStyle(Style with { ScoreBack = value }); }
    }

    /// <summary>The text size in % of the usual one; the caption area's height follows it.</summary>
    public int CaptionSize
    {
        get => Style.Size;
        set { value = CaptionStyle.Nearest(CaptionStyle.Sizes, value); if (value != Style.Size) SetStyle(Style with { Size = value }); }
    }

    /// <summary>How clear the box behind the text is in %: 0 solid, 100 not seen.</summary>
    public int CaptionClear
    {
        get => Style.Clear;
        set { value = CaptionStyle.Nearest(CaptionStyle.Clears, value); if (value != Style.Clear) SetStyle(Style with { Clear = value }); }
    }

    /// <summary>What a followed PPT sends: auto, text, score or scoretext (see <see cref="CaptionStyle.Display"/>).</summary>
    public string Display
    {
        get => Style.Display;
        set { value = CaptionStyle.ParseDisplay(value); if (value != Style.Display) SetStyle(Style with { Display = value }); }
    }

    public bool HasAudienceText => AudienceEnabled && HasText;
    /// <summary>What the OBS browser source shows: empty while OBS is not a destination.</summary>
    public PublishedCaption ForObs => ObsEnabled ? Published : Published with { Text = "", Image = null };
    public event Action<PublishedCaption>? PublishedChanged;

    private string? _plan;
    public void BeginPlan(string plan)
    {
        if (_plan == plan) return;
        StopFollowing();
        _lastSlidePath = null;
        _lastSlideNumber = 0;
        _plan = plan;
        Deck = null;
        Overrides.Clear();
        History.Clear();
        BoxKey = "";
        CurrentSlide = 1;
        _text = "";
        SetVisible(false);
    }

    public void Prepare(CaptionDeck deck)
    {
        StopFollowing();
        Deck = deck;
        Overrides.Clear();
        BoxKey = "";
        CurrentSlide = 1;
        OnPropertyChanged(nameof(Following));
    }

    /// <summary>The box holding the lyrics read from the slide's picture.</summary>
    public const string RecognizedKey = "ocr:lyrics";

    /// <summary>Text that reads as Korean lyrics: 4 Hangul syllables or more, and 60% or more of its letters.</summary>
    internal static bool Lyrical(string text)
    {
        // (letters only: digits, punctuation and note signs read from a score do not count against it)
        int syllables = text.Count(c => c is >= (char)0xAC00 and <= (char)0xD7A3), letters = text.Count(char.IsLetter); // Hangul syllables
        return syllables >= 4 && syllables >= 0.6 * letters;
    }

    /// <summary>
    /// Sets the slide's recognized lyrics box. staves: they were read under staves found in the picture (a score, not a
    /// photo); then they also become the slide's whole text when that says little (a page mark over the score).
    /// </summary>
    public void AddRecognized(int slide, string text, bool staves = false)
    {
        if (Deck is null || slide < 1 || slide > Deck.Slides.Length) return;
        var current = Deck.Slides[slide - 1];
        var boxes = current.Boxes.Where(box => box.Key != RecognizedKey);
        if (staves && Lyrical(text))
            boxes = boxes.Select(box => box.Key == CaptionDeck.AllTextKey && CaptionDeck.ShortText(box.Text) ? box with { Text = text } : box);
        Deck.Slides[slide - 1] = current with { Boxes = [.. boxes, new(RecognizedKey, CaptionText.Get("CaptionConsole", "RecognizedBox"), text)] };
        if (slide == CurrentSlide) Resend();
    }

    /// <summary>Follows another box of the slide on air (a choice made for the operator): only the caption text changes.</summary>
    public void ChangeBox(string key)
    {
        if (!Following) return;
        BoxKey = key;
        Resend();
    }

    // The slide on air says something new: only its caption text goes out again (not a slide change: the score row on
    // air, the slide viewed and a caption being edited stay); nothing goes out when it reads the same.
    private void Resend()
    {
        if (!Following || TextFor(CurrentSlide, BoxKey) is not { } caption || caption == _text) return;
        _text = caption;
        Emit();
    }

    public string TextFor(int slide, string key)
    {
        if (Deck is null || slide < 1 || slide > Deck.Slides.Length) return "";
        if (Overrides.TryGetValue(slide, out var text)) return text;
        // A box this slide does not have (text boxes are named per slide), or lyrics not read on it, gives the slide's
        // whole text, not an empty caption.
        var boxes = Deck.Slides[slide - 1].Boxes;
        var box = boxes.FirstOrDefault(b => b.Key == key);
        if (box is null || key == RecognizedKey && box.Text.Length == 0) box = boxes.FirstOrDefault(b => b.Key == CaptionDeck.AllTextKey);
        return box?.Text ?? "";
    }

    public void Follow(int slide, string key)
    {
        if (Deck is null || slide < 1 || slide > Deck.Slides.Length) return;
        _generation++;
        _poll?.Start();
        BoxKey = key;
        Following = true;
        var live = _live.Current;
        // The show's slide now, whatever the output screen's state: only a turn from it moves the caption later.
        bool showsDeck = string.Equals(Deck.Path, live.PptPath, StringComparison.OrdinalIgnoreCase)
            && live.PptSlideNumber >= 1 && live.PptSlideNumber <= Deck.Slides.Length;
        _showSlide = showsDeck ? live.PptSlideNumber : null;
        if (showsDeck && live.State == CaptionLiveState.Active) slide = live.PptSlideNumber;
        MoveToSlide(slide);
        OnPropertyChanged(nameof(Following));
    }

    public void MoveToSlide(int slide)
    {
        if (!Following || Deck is null || slide < 1 || slide > Deck.Slides.Length) return;
        CurrentSlide = slide;
        _text = TextFor(slide, BoxKey);
        OnPropertyChanged(nameof(CurrentSlide));
        Emit();
    }

    /// <summary>Caption follows the output screen, live or not: the console follows its deck, or hands its text here.</summary>
    public bool Mirroring { get; private set; }

    public void Mirror(bool on)
    {
        Mirroring = on;
        if (!on) StopFollowing();
        OnPropertyChanged(nameof(Mirroring));
        OnPropertyChanged(nameof(Following));
        Emit();
    }

    /// <summary>The text on the output screen (not a deck) while mirroring.</summary>
    public void ShowScreenText(string text)
    {
        if (!Mirroring) return;
        if (Following) { StopFollowing(); OnPropertyChanged(nameof(Following)); }
        _text = text.Trim();
        Emit();
    }

    /// <summary>
    /// Sets the typed caption. show puts it on air (the send button); otherwise a hidden caption stays hidden until
    /// it is shown: following the screen or typing never reveals it by itself.
    /// </summary>
    public void Publish(string text, bool show = true)
    {
        if (show && !MayShow()) return;
        Mirroring = false;
        OnPropertyChanged(nameof(Mirroring));
        StopFollowing();
        _text = text.Trim();
        if (show) _visible = true;
        OnPropertyChanged(nameof(Following));
        Emit();
    }

    public void RememberTake()
    {
        if (_text.Length == 0 || History.LastOrDefault()?.Text == _text) return;
        History.Add(new(DateTimeOffset.UtcNow, _text));
        if (History.Count > 100) History.RemoveAt(0);
    }

    public void SetVisible(bool visible)
    {
        if (visible && !MayShow()) return;
        _visible = visible;
        Emit();
        UseLateStyle();
    }

    // ICaptionLiveSource.Changed may come from another thread: the session changes and tells it on its own thread, at
    // once when told there and nothing is waiting, else in the order told (a050 design 4).
    private void OnLiveChanged(object? sender, CaptionLiveSnapshot current)
    {
        // Deciding and queueing under one lock: a change can only be handled at once when none told before it waits.
        // shortcut: not tested with two threads racing (no hook for it); the lock is what keeps the order.
        lock (_liveGate)
        {
            if (!_dispatcher.CheckAccess() || _queuedLive > 0)
            {
                _queuedLive++;
                _dispatcher.BeginInvoke(new Action(() =>
                {
                    lock (_liveGate) _queuedLive--;
                    if (!_disposed) LiveChanged(current);
                }));
                return;
            }
        }
        LiveChanged(current);
    }

    private void LiveChanged(CaptionLiveSnapshot current)
    {
        if (current.State == CaptionLiveState.Off && _previousState != CaptionLiveState.Off && !Mirroring) _visible = false;
        _previousState = current.State;
        if (current.State == CaptionLiveState.Active &&
            (_lastSlideNumber != current.PptSlideNumber || _lastSlidePath != current.PptPath))
        {
            var trackedDeck = Following && Deck != null && string.Equals(Deck.Path, _lastSlidePath, StringComparison.OrdinalIgnoreCase);
            _lastSlideNumber = current.PptSlideNumber;
            _lastSlidePath = current.PptPath;
            if (Deck != null && string.Equals(Deck.Path, current.PptPath, StringComparison.OrdinalIgnoreCase))
            {
                // A show started again on the slide it last showed is no turn: a caption the operator moved stays.
                bool turned = _showSlide != current.PptSlideNumber;
                _showSlide = current.PptSlideNumber;
                if (turned) MoveToSlide(current.PptSlideNumber);
            }
            // Mirroring, the console hands over what replaced the deck; blanking first would flash an empty caption.
            else if (trackedDeck && !Mirroring) _text = "";
        }
        Emit();
        UseLateStyle();
    }

    private int _holding;
    private bool _held;

    /// <summary>What changes until the returned object is disposed goes out as one caption (no flash of a step between).</summary>
    internal IDisposable Hold()
    {
        _holding++;
        return new Release(this);
    }

    private sealed class Release(CaptionSession session) : IDisposable
    {
        private bool _done;
        public void Dispose()
        {
            if (_done) return;
            _done = true;
            if (--session._holding == 0 && session._held) { session._held = false; session.Emit(); }
        }
    }

    private void Emit()
    {
        if (_holding > 0) { _held = true; return; }
        // What would go out on air, for the console's preview while hidden; nothing is sent for it.
        var readyText = _image == null ? _text : _imageWithText ? _imageCaption ?? _text : "";
        if (readyText != ReadyText || !ReferenceEquals(_drawnImage, ReadyImage))
        {
            (ReadyText, ReadyImage) = (readyText, _drawnImage);
            OnPropertyChanged(nameof(ReadyText));
            OnPropertyChanged(nameof(ReadyImage));
        }
        OnPropertyChanged(nameof(Visible));
        OnPropertyChanged(nameof(ScreenOff));
        bool onAir = _visible && !ScreenOff;
        var image = onAir ? _imageUrl : null;
        var rendered = !onAir ? "" : image == null ? _text : _imageWithText ? _imageCaption ?? _text : "";
        var back = Style.Background();
        var next = new PublishedCaption(Published.Revision, rendered, Style.Color, Style.Box, image, Style.Lines, CaptionStyle.ScoreHeight(Style.Score),
            $"#{back.R:X2}{back.G:X2}{back.B:X2}{back.A:X2}", Style.Size, Style.ScoreBack == 1);
        if (next == Published) return;
        Published = next with { Revision = next.Revision + 1 };
        PublicImage = image == null ? null : _drawnImage;
        OnPropertyChanged(nameof(PublicImage));
        OnPropertyChanged(nameof(PublicText));
        OnPropertyChanged(nameof(HasText));
        OnPropertyChanged(nameof(HasPublicText));
        OnPropertyChanged(nameof(HasAudienceText));
        PublishedChanged?.Invoke(Published);
    }

    private async void PollNativeSlide(object? sender, EventArgs e) => await SyncNativeSlideAsync();

    internal async Task SyncNativeSlideAsync()
    {
        if (_polling || !Following || _show == null || Deck == null || _live.Current.State != CaptionLiveState.Active) return;
        if (!string.Equals(_live.Current.PptPath, Deck.Path, StringComparison.OrdinalIgnoreCase)) return;
        var generation = _generation;
        var snapshot = _live.Current;
        _polling = true;
        try
        {
            var slide = await _show.ReadSlideAsync(Deck.Path);
            // Only a turn of the show moves the caption: one moved by the operator (strip, arrows) stays until the show turns.
            // Not known yet (followed before the show was seen): this reading only records it.
            if (generation == _generation && ReferenceEquals(snapshot, _live.Current) && slide.HasValue && slide != _showSlide)
            {
                bool turned = _showSlide.HasValue;
                _showSlide = slide;
                if (turned && slide != CurrentSlide) MoveToSlide(slide.Value);
            }
        }
        catch (Exception error) { System.Diagnostics.Debug.WriteLine(error.Message); }
        finally { _polling = false; }
    }

    private void StopFollowing()
    {
        _generation++;
        _poll?.Stop();
        Following = false;
    }

    public void Dispose()
    {
        _disposed = true;
        StopFollowing();
        _poll?.Tick -= PollNativeSlide;
        _live.Changed -= OnLiveChanged;
    }
}
