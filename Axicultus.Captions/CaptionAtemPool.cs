using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Atem;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// The caption's ATEM media pool destination (a068): what the session would put on air goes to the app's ATEM media pool
/// (<see cref="AtemStillOutput"/>, the camera switch's), as transparent premultiplied pictures drawn as the key screen draws
/// the caption, with the deck's pages around the current one made ready; on air while the session publishes a caption. Made by
/// the host app with the session, on its UI thread, and ended with the captions; the host gives it the ATEM's output when it
/// has one (<see cref="Output"/>). Nothing it does throws at the host.
/// </summary>
public sealed class CaptionAtemPool : IDisposable
{
    private readonly CaptionSession _session;
    private readonly Action<string, Exception>? _failed;
    private AtemStillOutput? _output;
    private bool _disposed;

    /// <param name="failed">Told of a failure (the host's error log).</param>
    public CaptionAtemPool(CaptionSession session, Action<string, Exception>? failed = null)
    {
        (_session, _failed) = (session, failed);
        session.PropertyChanged += SessionChanged;
    }

    /// <summary>The ATEM's media pool output (null: the app has no ATEM row yet: not connected).</summary>
    public AtemStillOutput? Output
    {
        get => _output;
        set
        {
            if (ReferenceEquals(value, _output) || _disposed) return;
            if (_output is { } old)
            {
                old.StatusChanged -= OutputChanged;
                Guard("leave the media pool", () => old.Show(false, null, [], false));
            }
            _output = value;
            if (value != null) value.StatusChanged += OutputChanged;
            Update();
            Tell();
        }
    }

    /// <summary>The output's state (no output: not connected).</summary>
    public AtemStillStatus Status => _output?.Status ?? new AtemStillStatus(_session.Style is { Key: true, KeyMethod: CaptionStyle.PoolMethod } ? AtemStillState.NotConnected : AtemStillState.Off);

    /// <summary>Why the media pool is on but not showing the caption, in words for the caption tab; empty when it is or it is off.</summary>
    public string Problem => Status switch
    {
        { State: AtemStillState.NotConnected } => CaptionText.Get("CaptionConsole", "PoolNotConnected"),
        { State: AtemStillState.UsbOnly } => CaptionText.Get("CaptionConsole", "PoolUsbOnly"),
        { State: AtemStillState.SdkMissing } => CaptionText.Get("CaptionConsole", "PoolSdkMissing"),
        { State: AtemStillState.SdkIncompatible } => CaptionText.Get("CaptionConsole", "PoolSdkIncompatible"),
        { State: AtemStillState.SettingUp } => CaptionText.Get("CaptionConsole", "PoolSettingUp"),
        { State: AtemStillState.Uploading } => CaptionText.Get("CaptionConsole", "PoolUploading"),
        { State: AtemStillState.Failed, Detail: var detail } => CaptionText.Format("CaptionConsole", "PoolFailed", detail),
        _ => "",
    };

    /// <summary><see cref="Status"/> changed. Raised on the UI thread.</summary>
    public event EventHandler? Changed;

    private void SessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CaptionSession.Style) or nameof(CaptionSession.ReadyText) or nameof(CaptionSession.ReadyImage) or nameof(CaptionSession.HasText)
            or nameof(CaptionSession.CurrentSlide) or nameof(CaptionSession.Following))
        {
            Update();
            if (e.PropertyName == nameof(CaptionSession.Style)) Tell(); // (on or off without an output: the status says so)
        }
    }

    private void OutputChanged(object? sender, EventArgs e) => Tell();

    /// <summary>Hands the output what the session would show now, the pages around it, and whether it is on air.</summary>
    internal void Update()
    {
        if (_disposed || _output is not { } output) return;
        Guard("show the caption in the media pool", () =>
        {
            var style = _session.Style;
            bool active = style is { Key: true, KeyMethod: CaptionStyle.PoolMethod };
            output.Settings = new AtemStillSettings(style.PoolKeyer == CaptionStyle.UpstreamKeyer ? AtemKeyer.Upstream1 : AtemKeyer.Downstream1,
                style.PoolFirst, style.PoolLast, style.PoolAuto);
            if (!active)
            {
                output.Show(false, null, [], false);
                return;
            }
            var current = _session.ReadyText.Length > 0 || _session.ReadyImage != null ? Still(_session.ReadyText, _session.ReadyImage as BitmapSource, style) : null;
            output.Show(true, current, Neighbours(style), _session.HasText);
        });
    }

    // The deck's pages nearest the current one (next, previous, the one after...) while the session follows it, each as its
    // text alone (as it goes out when the slide is turned); as many as the slots hold besides the current one.
    private List<AtemStill> Neighbours(CaptionStyle style)
    {
        var pages = new List<AtemStill>();
        if (!_session.Following || _session.Deck is not { } deck) return pages;
        int wanted = style.PoolLast - style.PoolFirst; // (the current page takes one slot)
        for (int step = 1; pages.Count < wanted && step < deck.Slides.Length; step++)
            foreach (int slide in new[] { _session.CurrentSlide + step, _session.CurrentSlide - step })
                if (slide >= 1 && slide <= deck.Slides.Length && pages.Count < wanted && _session.TextFor(slide, _session.BoxKey) is { Length: > 0 } text)
                    pages.Add(Still(text, null, style));
        return pages;
    }

    // Nothing is drawn here (on the UI thread, while a page is being turned): the page is drawn on the picture thread when the
    // output asks for it.
    private static AtemStill Still(string text, BitmapSource? image, CaptionStyle style)
    {
        var picture = image == null ? null : Picture(image);
        return new($"{text}\u0001{picture?.Key}\u0001{style.Color}|{style.Box}|{style.Lines}|{style.Score}|{style.Size}|{style.BackColor}|{style.Clear == 100}|{style.ScoreBack}", // (the box is drawn solid: only all clear differs)
            (width, height) => CaptionStillPicture.RenderAsync(text, picture?.Image, style, width, height));
    }

    // A score picture by the object, frozen (to be drawn on another thread), worked out once per picture.
    // shortcut: the same row cropped again is another object, so it goes up again; hash the pixels on the picture thread if
    // the upload time of a score shows on air.
    private sealed record SharedPicture(string Key, BitmapSource Image);
    private static readonly ConditionalWeakTable<BitmapSource, SharedPicture> Pictures = [];
    private static int _pictures;

    private static SharedPicture Picture(BitmapSource image) => Pictures.GetValue(image, picture =>
    {
        // (the session's pictures are frozen already; a copy of one that is not)
        var shared = picture.IsFrozen ? picture : new WriteableBitmap(picture);
        if (!shared.IsFrozen) shared.Freeze();
        return new($"picture {Interlocked.Increment(ref _pictures)}", shared);
    });

    private void Tell()
    {
        try { Changed?.Invoke(this, EventArgs.Empty); }
        catch (Exception error) { _failed?.Invoke("tell the media pool's state", error); }
    }

    private void Guard(string action, Action step)
    {
        try { step(); }
        catch (Exception error)
        {
            try { _failed?.Invoke(action, error); }
            catch { } // (a log that cannot be written is no reason to stop)
        }
    }

    /// <summary>The captions end: the media pool goes off (the keyer is put back by the output) and nothing brings it back.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _session.PropertyChanged -= SessionChanged;
        Output = null;
        _disposed = true;
    }
}

/// <summary>
/// A caption as a picture for the ATEM media pool: the key screen's drawing (CameraCaptionView fitted to the size, its box
/// opaque) on a clear background, as premultiplied BGRA rows. The view keeps the key screen's safe area: 6% at each side, 5%
/// at the foot.
/// </summary>
internal static class CaptionStillPicture
{
    // The thread the pictures are drawn on: one STA thread with its own dispatcher and one view, made at the first picture, for
    // the life of the process (a page takes 10-80 ms to fit and draw: never on the UI thread). The view is made once, while the
    // thread that asked for the first picture waits: WPF reading one XAML resource on two threads at once can fail inside
    // System.IO.Packaging (a NullReferenceException in PackagePart), and the UI thread makes the same view for its previews.
    private static readonly Lazy<Painter> PictureThread = new(() =>
    {
        var ready = new TaskCompletionSource<Painter>();
        var thread = new Thread(() =>
        {
            try { ready.SetResult(new Painter()); }
            catch (Exception error)
            {
                ready.SetException(error);
                return;
            }
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Caption still pictures" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    });

    /// <summary>The picture thread's dispatcher (the tests look at it).</summary>
    internal static Dispatcher PictureDispatcher => PictureThread.Value.Dispatcher;

    /// <summary>Draws the page on the picture thread; the image must be frozen.</summary>
    internal static Task<byte[]> RenderAsync(string text, BitmapSource? image, CaptionStyle style, int width, int height)
    {
        var painter = PictureThread.Value;
        return painter.Dispatcher.InvokeAsync(() => painter.Render(text, image, style, width, height)).Task;
    }

    /// <summary>The picture thread's view, used for each page in turn (only on that thread).</summary>
    private sealed class Painter
    {
        private readonly CameraCaptionView _view = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        private readonly Grid _root = new();

        public Painter() => _root.Children.Add(_view);

        public Dispatcher Dispatcher { get; } = Dispatcher.CurrentDispatcher;

        public byte[] Render(string text, BitmapSource? image, CaptionStyle style, int width, int height)
        {
            _view.DataContext = new Frame(text, image, style);
            (_root.Width, _root.Height) = (width, height);
            var size = new Size(width, height);
            _root.Measure(size);
            _root.Arrange(new Rect(size));
            _view.Fit(size); // (in WPF units: drawn at 96 DPI, one unit is one pixel)
            _root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(_root);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }
    }

    /// <summary>What the view binds to, as the session gives it, for one page.</summary>
    private sealed class Frame(string text, BitmapSource? image, CaptionStyle style)
    {
        public string PublicText => text;
        public ImageSource? PublicImage => image;
        public bool HasPublicText => PublicText.Length > 0;
        public int CaptionLines => style.Lines;
        public int ScoreSize => style.Score;
        public Brush CaptionForeground { get; } = Frozen((Color)ColorConverter.ConvertFromString(style.Color));

        // The box opaque, as on the key screen (a half-clear one would leave the camera half showing through it).
        public Brush CaptionBackground { get; } = Opaque(style.Background());
        public Brush ScoreBackground { get; } = Opaque(style.ScoreBackground());
        public int CaptionSize => style.Size;

        private static Brush Opaque(Color box) => box.A > 0 ? Frozen(box with { A = 255 }) : Brushes.Transparent;

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
