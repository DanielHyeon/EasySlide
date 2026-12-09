#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;
using Axicultus.Module;
using Axicultus.Wpf.Captions;

namespace Axicultus.Captions;

/// <summary>
/// The app's output state the captions read (a047 design 2.2, 2e), passed in so that a test gives its own items.
/// DefaultShowLyrics and ShowRunningShowLyrics pick the regions shown (Gf.ListFormat.ShowLyrics, Gf.Show.LyricsOffset);
/// PowerPointRun and PowerPointShowLost say whether the show window's deck runs as a slide show; GapItemOption is
/// Gf.Flow.GapItemOption (a closing gap item after the last item).
/// </summary>
internal sealed record CaptionAppState(SongSettings Output, SongSettings Live, bool ShowRunning, bool Black, bool Clear, int LoadSerial, bool AdvanceNextItem,
    int DefaultShowLyrics = 2, int ShowRunningShowLyrics = 0, Gf.LivePowerPointRun PowerPointRun = Gf.LivePowerPointRun.None, bool PowerPointShowLost = false,
    GapType GapItemOption = GapType.None)
{
    /// <summary>The app's state now (UI thread).</summary>
    internal static CaptionAppState Now() => new(Gf.OutputItem, Gf.LiveItem, Gf.Show.Running, Gf.Show.Black, Gf.Show.Clear, Gf.PowerPointRuns.LiveLoadSerial,
        Gf.Flow.AdvanceNextItem, Gf.ListFormat.ShowLyrics, Gf.Show.LyricsOffset, Gf.PowerPointRuns.LiveRun, Gf.LivePP?.RunShowLost == true, Gf.Flow.GapItemOption);

    /// <summary>The item on the audience screen: the show window's while the show runs (it moves it itself), else the output column's.</summary>
    internal SongSettings Target => ShowRunning ? Live : Output;
}

/// <summary>
/// The audience screen as the caption tab sees it, read once from <see cref="CaptionAppState"/>: its item, the text of its
/// page and its pages (song, passage, text), and the live output. Immutable; read again only when a compared value changed.
/// </summary>
internal sealed class CaptionOutputState
{
    // The values compared on every read (no allocation while none changes). The item's own fields are copied, the app
    // changes its items in place; a layout made again in place shows in the first lyric row (rows added again), the
    // sequence and the Slide values (compared with _layout).
    private readonly record struct Seen(SongSettings? Item, string Type, string Id, string Title, string Path, string Lyrics, string Sequence,
        ListViewItem? FirstRow, int Rows, int Regions, int Slide, int Slides, int LoadSerial, bool ShowRunning, bool Black, bool Clear, bool SlideShowOff);

    private static readonly CaptionLiveSnapshot HiddenScreen = new(CaptionLiveState.Hidden, null, 0);

    private readonly Seen _seen;
    private readonly int[] _layout; // Slide[1..pages, 1..4] when the texts were read
    private readonly string[] _texts; // the pages' texts, kept while only the page or the screen's state changes

    private CaptionOutputState(Seen seen, int[] layout, string[] texts, CaptionLiveSnapshot live)
    {
        _seen = seen;
        _layout = layout;
        _texts = texts;
        Item = ItemOf(seen);
        int at = seen.Slide - 1;
        Text = at >= 0 && at < texts.Length ? texts[at] : "";
        var pages = new CaptionPage[texts.Length];
        for (int n = 0; n < texts.Length; n++) pages[n] = new(n, $"{n + 1}/{texts.Length}", texts[n], n == at);
        Pages = pages;
        Live = live;
    }

    /// <summary>The item (null: none, or not readable); a deck with its file and the slide it shows now.</summary>
    internal CaptionItem? Item { get; }

    /// <summary>The text of the page shown ("" for a deck, media, a gap, or a page beyond the item).</summary>
    internal string Text { get; }

    /// <summary>The pages of a song, passage or text: "n/total", the regions the screen shows (two joined by a blank line).</summary>
    internal IReadOnlyList<CaptionPage> Pages { get; }

    /// <summary>
    /// The live output: Off while no show runs; Hidden while black, clear, or while the show window's deck does not run as
    /// a slide show (its default background is shown); else Active. Never Standby: a pick is not sent while the show runs.
    /// </summary>
    internal CaptionLiveSnapshot Live { get; }

    /// <summary>
    /// The state of app: last itself when no compared value changed, its page texts when only the page or the screen's
    /// state did. The items are not changed. When the item cannot be read and failed is given, it is told the failure and
    /// the state is no item (never the last item's caption), the live output as the flags say.
    /// </summary>
    internal static CaptionOutputState Read(CaptionAppState app, CaptionOutputState? last = null, Action<Exception>? failed = null)
    {
        Seen? read = null;
        try
        {
            var item = app.Target;
            var seen = SeenOf(app, item);
            read = seen;
            if (last != null && last._seen == seen && SameLayout(item, seen, last._layout)) return last;
            bool sameTexts = last != null && Content(last._seen) == Content(seen) && SameLayout(item, seen, last._layout);
            return new(seen, sameTexts ? last!._layout : Layout(item, seen), sameTexts ? last!._texts : PageTexts(item, seen), LiveOf(seen));
        }
        catch (Exception error) when (failed != null)
        {
            failed(error);
            // (the flags not read either: nothing goes out while the show runs)
            return new(default, [], [], read is { } seen ? LiveOf(seen) : app.ShowRunning ? HiddenScreen : CaptionLiveSnapshot.Off);
        }
    }

    /// <summary>No item, the app's state not read at all: off as before, else hidden (nothing goes out until it is read).</summary>
    internal static CaptionOutputState Unreadable(CaptionOutputState? last) =>
        new(default, [], [], last == null || last.Live.State == CaptionLiveState.Off ? CaptionLiveSnapshot.Off : HiddenScreen);

    private static Seen SeenOf(CaptionAppState app, SongSettings item)
    {
        var rows = item.LyricsAndNotationsList?.Items;
        int regions = ((item.UseDefaultFormat ? app.DefaultShowLyrics : item.Format.ShowLyrics) + app.ShowRunningShowLyrics) % 3; // as gfDisplay.RenderSongRegions
        // as FrmLaunchShow.ShowSlide: a deck whose slide show did not start or has ended shows the default background
        bool slideShowOff = app.ShowRunning && item.Type == "P"
            && (app.PowerPointRun == Gf.LivePowerPointRun.NotStarted || app.PowerPointRun == Gf.LivePowerPointRun.Started && app.PowerPointShowLost);
        return new(item, item.Type ?? "", item.ItemID ?? "", item.Title ?? "", item.Path ?? "", item.CompleteLyrics ?? "", item.SongSequence ?? "",
            rows is { Count: > 0 } ? rows[0] : null, rows?.Count ?? 0, regions, item.CurSlide, item.TotalSlides, app.LoadSerial,
            app.ShowRunning, app.Black, app.Clear, slideShowOff);
    }

    private static Seen Content(Seen seen) => seen with { Slide = 0, ShowRunning = false, Black = false, Clear = false, SlideShowOff = false };

    private static CaptionLiveSnapshot LiveOf(Seen seen)
    {
        if (!seen.ShowRunning) return CaptionLiveSnapshot.Off;
        if (seen.SlideShowOff) return HiddenScreen;
        bool deck = seen.Type == "P" && seen.Path.Length > 0;
        // Clear (text hidden, background kept) is Hidden as black is, as Axicultus's LiveSessionService.ClearOutput puts it.
        return new(seen.Black || seen.Clear ? CaptionLiveState.Hidden : CaptionLiveState.Active, deck ? seen.Path : null, deck ? seen.Slide : 0);
    }

    internal static CaptionItemKind KindOf(string type) => type switch
    {
        "P" => CaptionItemKind.PowerPoint,
        "M" => CaptionItemKind.Media,
        "G" or "" => CaptionItemKind.None,
        _ => CaptionItemKind.Text,
    };

    // The id as the worship list keeps it (type letter + id): a picked row and the output item are the same item by it.
    private static CaptionItem? ItemOf(Seen seen) => string.IsNullOrEmpty(seen.Type) ? null : KindOf(seen.Type) switch
    {
        CaptionItemKind.PowerPoint => new(seen.Type + seen.Id, seen.Title, CaptionItemKind.PowerPoint, seen.Path, seen.Slide),
        var kind => new(seen.Type + seen.Id, seen.Title, kind),
    };

    // The pages with text: a text item's slides that its Slide array holds.
    private static int PageCount(SongSettings item, Seen seen) =>
        KindOf(seen.Type) != CaptionItemKind.Text || item.Slide is not { } slide || seen.FirstRow == null ? 0 : Math.Max(0, Math.Min(item.TotalSlides, slide.GetLength(0) - 1));

    private static int[] Layout(SongSettings item, Seen seen)
    {
        int pages = PageCount(item, seen);
        var layout = new int[pages * 4];
        for (int n = 1; n <= pages; n++)
            for (int column = 1; column <= 4; column++) layout[(n - 1) * 4 + column - 1] = item.Slide[n, column];
        return layout;
    }

    private static bool SameLayout(SongSettings item, Seen seen, int[] layout)
    {
        int pages = PageCount(item, seen);
        if (layout.Length != pages * 4) return false;
        for (int n = 1; n <= pages; n++)
            for (int column = 1; column <= 4; column++)
                if (layout[(n - 1) * 4 + column - 1] != item.Slide[n, column]) return false;
        return true;
    }

    private static string[] PageTexts(SongSettings item, Seen seen)
    {
        int pages = PageCount(item, seen);
        var texts = new string[pages];
        var rows = item.LyricsAndNotationsList.Items;
        for (int n = 1; n <= pages; n++)
        {
            string one = seen.Regions != 1 ? RegionText(item, rows, n, 0) : "";
            string two = seen.Regions != 0 ? RegionText(item, rows, n, 1) : "";
            texts[n - 1] = one.Length == 0 ? two : two.Length == 0 ? one : one + "\n\n" + two; // as Axicultus's JoinOutputBodyText
        }
        return texts;
    }

    // A region's rows as Gf.GetSlideContents reads them without chords (never Gf.BuildLyricsSlideTexts: it rewrites the
    // item), but a verse's number marker (gfBible, U+0098) is one space: GetSlideContents drops it ("16For God").
    private static string RegionText(SongSettings item, ListView.ListViewItemCollection rows, int slide, int region)
    {
        int column = region == 0 ? 1 : 3;
        int first = item.Slide[slide, column], last = Math.Min(item.Slide[slide, column + 1], rows.Count - 1);
        if (first < 0 || first > last) return "";
        var lines = new StringBuilder();
        for (int row = first; row <= last; row++) lines.Append(rows[row].SubItems[2].Text).Append('\n');
        string text = lines.ToString();
        Gf.SubstituteDashes(ref text, 0);
        return text.Replace("\u0098 ", "\u0098").Replace('\u0098', ' ').Trim();
    }

    /// <summary>
    /// Whether the output column's own item (Gf.OutputItem, the one the main form's next, previous and page click move)
    /// is the item whose pages are shown: always while no show runs, else when the show window holds the same item.
    /// </summary>
    internal static bool ShowsOutputItem(CaptionAppState app) => !app.ShowRunning || ReferenceEquals(app.Live, app.Output)
        || app.Live.Type == app.Output.Type && app.Live.ItemID == app.Output.ItemID && app.Live.TotalSlides == app.Output.TotalSlides;

    /// <summary>
    /// Whether the output column can turn one step (1 next, -1 previous): whether FrmMain.MoveToSlide on Gf.OutputItem
    /// would move it, branch by branch of it and MoveToSlideOutputItem. itemBeside: an item after (1) or before (-1) it.
    /// </summary>
    internal static bool CanStep(CaptionAppState app, int direction, Func<int, bool> itemBeside)
    {
        var item = app.Output;
        if (string.IsNullOrEmpty(item.Type)) return false;
        if (item.Type == "P" && item.TotalSlides <= 0) return true; // (MoveToSlide takes the show window's run of it first)
        bool advance = app.AdvanceNextItem;
        if (direction > 0)
        {
            if (item.CurSlide < item.TotalSlides) return true;
            if (!advance) return false; // (MoveToSlide's own check: nothing past the end without advancing)
            if (itemBeside(1)) return true;
            // the last item: a running deck asks PowerPoint (no gap after it); else the closing gap item, if there is one
            return !(app.ShowRunning && item.Type == "P") && app.GapItemOption != GapType.None;
        }
        if (advance && item.Type == "G") return true; // (back from a gap: the item it follows is shown again)
        if (item.CurSlide > 1) return true;
        return advance && itemBeside(-1);
    }
}
