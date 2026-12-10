using System;
using System.Threading.Tasks;

namespace Axicultus.Atem;

/// <summary>The keyer the media pool captions go through (a068): downstream key 1 (the default) or upstream key 1 as a luma key.</summary>
public enum AtemKeyer
{
    Downstream1,
    Upstream1,
}

/// <summary>The switcher's video size in pixels, read from its video mode.</summary>
public sealed record AtemVideoSize(int Width, int Height);

/// <summary>
/// A keyer's settings the app changes and puts back. Type is the upstream key's BMDSwitcherKeyType (0 for the downstream
/// key, which has none).
/// </summary>
internal sealed record AtemKeyerState(long Fill, long Cut, bool PreMultiplied, bool OnAir, int Type = 0);

/// <summary>Media player 1's source: a BMDSwitcherMediaPlayerSourceType and its 0-based index.</summary>
internal readonly record struct AtemPlayerSource(int Type, uint Index);

/// <summary>
/// What a connection can do with the switcher's media pool, media player 1 and keyers (a068). Only the USB connection has
/// it. Every call returns at once; the task ends once the switcher took it (true, a value, a null error) or could not (false,
/// null, the reason), never with an exception, and every one fails when the switcher is not connected.
/// </summary>
internal interface IAtemMediaPool
{
    Task<AtemVideoSize?> ReadVideoSizeAsync();

    /// <summary>Each still's name, null where the slot is empty; null when they could not be read.</summary>
    Task<string?[]?> ReadStillNamesAsync();

    /// <summary>Uploads premultiplied BGRA rows (width x 4 bytes each) into the 0-based still slot; null once done, else why not.</summary>
    Task<string?> UploadStillAsync(int index, string name, byte[] pixels, int width, int height);

    Task<AtemPlayerSource?> ReadPlayerSourceAsync();

    Task<bool> SetPlayerSourceAsync(AtemPlayerSource source);

    Task<AtemKeyerState?> ReadKeyerAsync(AtemKeyer keyer);

    /// <summary>Sets the keyer's fill, key (cut), pre-multiplied and (upstream) type; on air is left as it is.</summary>
    Task<bool> ApplyKeyerAsync(AtemKeyer keyer, AtemKeyerState state);

    /// <summary>Puts the keyer on or off air: a cut, or (downstream key, auto) its own transition.</summary>
    Task<bool> SetOnAirAsync(AtemKeyer keyer, bool onAir, bool auto);
}

/// <summary>The SDK's values the media pool work uses (BMDSwitcherAPI.idl, the same in SDK 8.5 and 11.0).</summary>
internal static class AtemSdkValues
{
    internal const int PixelFormat8BitArgb = 0x61726762;           // bmdSwitcherPixelFormat8BitARGB, 'argb'
    internal const int PlayerSourceStill = 0x736D7073;             // bmdSwitcherMediaPlayerSourceTypeStill, 'smps'
    internal const int KeyTypeLuma = 0x6C756D61;                   // bmdSwitcherKeyTypeLuma, 'luma'
    internal const int MediaPoolTransferCompleted = 0x636D7074;    // bmdSwitcherMediaPoolEventTypeTransferCompleted, 'cmpt'
    internal const int MediaPoolTransferCancelled = 0x636E636C;    // 'cncl'
    internal const int MediaPoolTransferFailed = 0x6661696C;       // 'fail'

    // shortcut: media player 1's fill and key input ids as every ATEM numbers them (3010, 3011); look them up by port type
    // (bmdSwitcherPortTypeMediaPlayerFill/Cut) if a model numbers them otherwise.
    internal const long MediaPlayer1Fill = 3010, MediaPlayer1Key = 3011;

    /// <summary>The size of a BMDSwitcherVideoMode (its FourCC: '72p*', '10i*', '10p*', '4H**', '8H**', SD), null when unknown.</summary>
    internal static AtemVideoSize? VideoSize(int mode) => mode switch
    {
        0x6E747363 or 0x6E747341 => new(720, 486),                          // 'ntsc', 'ntsA'
        0x70616C6C or 0x70616C41 => new(720, 576),                          // 'pall', 'palA'
        _ when (mode >> 8) == 0x373270 => new(1280, 720),                   // '72p*'
        _ when (mode >> 8) is 0x313069 or 0x313070 => new(1920, 1080),      // '10i*', '10p*'
        _ when (mode >> 16) == 0x3448 => new(3840, 2160),                   // '4H**'
        _ when (mode >> 16) == 0x3848 => new(7680, 4320),                   // '8H**'
        _ => null,                                                          // 'unkn' and anything newer
    };
}
