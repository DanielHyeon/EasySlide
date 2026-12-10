using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    private static AtemStill Still(string text, BitmapSource? image, CaptionStyle style) =>
        new($"{text}\u0001{ImageKey(image)}\u0001{style.Color}|{style.Box}|{style.Lines}|{style.Score}",
            (width, height) => CaptionStillPicture.Render(text, image, style, width, height));

    // A score picture by its pixels (the same picture is the same still across runs), worked out once per picture.
    private static readonly ConditionalWeakTable<BitmapSource, string> ImageKeys = [];

    private static string ImageKey(BitmapSource? image)
    {
        if (image == null) return "";
        return ImageKeys.GetValue(image, picture =>
        {
            var converted = new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0);
            var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
            converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
            return $"{converted.PixelWidth}x{converted.PixelHeight}:{Convert.ToHexString(SHA256.HashData(pixels))}";
        });
    }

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
    internal static byte[] Render(string text, BitmapSource? image, CaptionStyle style, int width, int height)
    {
        var view = new CameraCaptionView
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            DataContext = new Frame(text, image, style),
        };
        var root = new Grid { Width = width, Height = height, Children = { view } };
        var size = new Size(width, height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        view.Fit(size); // (in WPF units: drawn at 96 DPI, one unit is one pixel)
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return pixels;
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
        public Brush CaptionBackground { get; } = style.Box ? Frozen(((Color)ColorConverter.ConvertFromString(CaptionStyle.BoxColor)) with { A = 255 }) : Brushes.Transparent;

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
