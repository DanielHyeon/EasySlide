using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// A content picture, its measured rows and their thumbnails, its pixels packed without loss: a score is mostly paper, so
/// 14 MB take about 0.2 MB, and opening it takes a few milliseconds.
/// </summary>
internal sealed class PackedScore
{
    private readonly int _width, _height, _stride;
    private readonly PixelFormat _format;
    private readonly byte[] _pixels, _owner;
    private readonly ScorePage _rows; // (without the owners of its pixels)

    public PackedScore(BitmapSource image, ScorePage page)
    {
        (_width, _height, _format) = (image.PixelWidth, image.PixelHeight, image.Format);
        _stride = (_width * _format.BitsPerPixel + 7) / 8;
        var pixels = new byte[_stride * _height];
        image.CopyPixels(pixels, _stride, 0);
        (_pixels, _owner) = (Pack(pixels), Pack(page.Owner));
        _rows = new(page.Rows, page.Reach, page.Spacing, [], page.Stride);
        Thumbs = [.. page.Rows.Select(row => CaptionConsole.Thumbnail(image, row.Area))];
    }

    public ImageSource?[] Thumbs { get; }

    public long Bytes => _pixels.Length + _owner.Length;

    public (BitmapSource Image, ScorePage Page) Open()
    {
        var image = BitmapSource.Create(_width, _height, 96, 96, _format, null, Unpack(_pixels, _stride * _height), _stride);
        image.Freeze();
        return (image, new(_rows.Rows, _rows.Reach, _rows.Spacing, Unpack(_owner, _rows.Stride * _height), _rows.Stride));
    }

    private static byte[] Pack(byte[] bytes)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.Fastest)) deflate.Write(bytes);
        return packed.ToArray();
    }

    private static byte[] Unpack(byte[] packed, int length)
    {
        var bytes = new byte[length];
        using var inflate = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        inflate.ReadExactly(bytes);
        return bytes;
    }
}

/// <summary>
/// The followed deck's content pictures and their measured rows, kept packed up to capacity bytes: the least recently used
/// go first, never the slide on air nor the one being kept. Only the last one used stays open.
/// </summary>
internal sealed class ScorePictures(long capacity)
{
    private readonly Dictionary<(string Path, int Slide), (PackedScore Packed, long Used)> _kept = [];
    private ((string Path, int Slide) Key, (BitmapSource Image, ScorePage Page) Picture)? _open;
    private long _clock;

    /// <summary>The slide whose row is on air: it is not dropped.</summary>
    public (string Path, int Slide)? OnAir { get; set; }

    public int Count => _kept.Count;

    public bool Contains((string Path, int Slide) key) => _kept.ContainsKey(key);

    /// <summary>The slide's picture as it is kept, not opened (null when it is not kept).</summary>
    public PackedScore? Packed((string Path, int Slide) key) => _kept.TryGetValue(key, out var kept) ? kept.Packed : null;

    public bool TryGet((string Path, int Slide) key, out (BitmapSource Image, ScorePage Page) picture)
    {
        if (!_kept.TryGetValue(key, out var kept)) { picture = default; return false; }
        _kept[key] = kept with { Used = ++_clock };
        if (_open is not { } open || open.Key != key) _open = open = (key, kept.Packed.Open());
        picture = open.Picture;
        return true;
    }

    public void Keep((string Path, int Slide) key, PackedScore picture)
    {
        _kept.Remove(key);
        if (_open?.Key == key) _open = null;
        while (_kept.Count > 0 && _kept.Values.Sum(kept => kept.Packed.Bytes) + picture.Bytes > capacity)
        {
            var oldest = _kept.Where(kept => !kept.Key.Equals(OnAir)).OrderBy(kept => kept.Value.Used).Select(kept => ((string, int)?)kept.Key).FirstOrDefault();
            if (oldest is not { } drop) break;
            _kept.Remove(drop);
        }
        _kept[key] = (picture, ++_clock);
    }

    public void Clear()
    {
        _kept.Clear();
        _open = null;
        OnAir = null;
    }
}
