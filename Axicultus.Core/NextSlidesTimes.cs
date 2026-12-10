using System;

namespace Axicultus.Core;

/// <summary>How an item's next slides were filled (a070), for the harness of both apps: when the thumbnails in view were
/// all there, the time spent in each stage of drawing them, and whether the item came whole from the cache (drawn
/// ahead). What is left of the fill time is waiting (timer ticks, painting, input). a074 (Axicultuss): the drawing split
/// further (the background made and shrunk, the layers' ink found, the layers combined) and what differs between slides
/// (how many backgrounds, how much of the picture has ink); zero where an app does not measure it.</summary>
public sealed class NextSlidesTimes
{
    public TimeSpan? Visible { get; set; }
    public TimeSpan Draw { get; set; }
    public TimeSpan Shrink { get; set; }
    public TimeSpan Save { get; set; }
    public TimeSpan Show { get; set; }
    public int Drawn { get; set; }
    public bool FromCache { get; set; }
    public TimeSpan Background { get; set; }
    public TimeSpan Ink { get; set; }
    public TimeSpan Compose { get; set; }
    public int Backgrounds { get; set; }
    public long InkPixels { get; set; }
    public long Pixels { get; set; }
    /// <summary>a074 (Axicultuss): when the item's thumbnails were laid out (placeholders) and when its first slide began
    /// to draw, from the fill's start; null where an app does not measure it.</summary>
    public TimeSpan? Loaded { get; set; }
    public TimeSpan? FirstSlide { get; set; }
    /// <summary>a074 (Axicultuss): the pictures saved for the cache after the fill (not part of it).</summary>
    public TimeSpan SavedAfter { get; set; }

    public string Describe(TimeSpan? fill)
    {
        static string Ms(TimeSpan? time) => time is { } t ? $"{t.TotalMilliseconds:0}" : "-";
        TimeSpan busy = Draw + Shrink + Save + Show + Background + Ink + Compose;
        string split = Background + Ink + Compose == TimeSpan.Zero && Pixels == 0 ? "" :
            $"background {Ms(Background)} ({Backgrounds} different), ink {Ms(Ink)} ({(Pixels == 0 ? 0 : 100.0 * InkPixels / Pixels):0}% of the picture), compose {Ms(Compose)}, ";
        string start = Loaded is null && FirstSlide is null ? "" : $"laid out at {Ms(Loaded)} ms, first slide at {Ms(FirstSlide)} ms, ";
        return $"{Drawn} drawn, {start}visible {Ms(Visible)} ms, draw {Ms(Draw)}, {split}shrink {Ms(Shrink)}, save {Ms(Save)}{(SavedAfter > TimeSpan.Zero ? $" (and {Ms(SavedAfter)} after the fill)" : "")}, show {Ms(Show)}, " +
            $"wait {Ms(fill - busy)} ms{(FromCache ? ", from the cache" : "")}";
    }
}
