using System;

namespace Axicultus.Core;

/// <summary>How an item's next slides were filled (a070), for the harness of both apps: when the thumbnails in view were
/// all there, the time spent in each stage of drawing them, and whether the item came whole from the cache (drawn
/// ahead). What is left of the fill time is waiting (timer ticks, painting, input).</summary>
public sealed class NextSlidesTimes
{
    public TimeSpan? Visible { get; set; }
    public TimeSpan Draw { get; set; }
    public TimeSpan Shrink { get; set; }
    public TimeSpan Save { get; set; }
    public TimeSpan Show { get; set; }
    public int Drawn { get; set; }
    public bool FromCache { get; set; }

    public string Describe(TimeSpan? fill)
    {
        static string Ms(TimeSpan? time) => time is { } t ? $"{t.TotalMilliseconds:0}" : "-";
        TimeSpan busy = Draw + Shrink + Save + Show;
        return $"{Drawn} drawn, visible {Ms(Visible)} ms, draw {Ms(Draw)}, shrink {Ms(Shrink)}, save {Ms(Save)}, show {Ms(Show)}, " +
            $"wait {Ms(fill - busy)} ms{(FromCache ? ", from the cache" : "")}";
    }
}
