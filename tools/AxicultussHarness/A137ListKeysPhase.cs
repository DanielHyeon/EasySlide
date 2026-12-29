// The a137 case of the a134 phase (A134_CASE=decks=<n>,change=1,listkeys=1): a row is live, another list is chosen in the
// operator window, and the slide keys of the live row go on. A deck (every key, Black and Clear, a format button, then a
// deck of the new list), a Bible row and a song. [A137] PASS/FAIL lines. No OS input.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static void A137Check(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("A137", (pass ? "PASS " : "FAIL ") + what);
    }

    // All of the item but the slide shown.
    private static string A137State(SongSettings item) =>
        $"{item.Type} row {item.CurItemNo} '{Path.GetFileName(item.Path)}' {item.TotalSlides} slides, verses {string.Join(",", item.SongVerses.Take(10))}, marks {string.Join(",", Enumerable.Range(1, Math.Min(30, item.Slide.GetLength(0) - 1)).Select(i => item.Slide[i, 0]))}";

    private static string A137Now() => $"output {Gf.OutputItem.CurSlide}/{Gf.OutputItem.TotalSlides}, live {Gf.LiveItem.CurSlide}/{Gf.LiveItem.TotalSlides}, PowerPoint {(Gf.LiveItem.Type == "P" ? Gf.LivePP.ReadRunSlideNumber() : 0)}";

    private static async Task A137Key(FrmMain form, string what, KeyDirection key, int slide)
    {
        form.MoveToSlide(Gf.OutputItem, key);
        bool there = await Until(() => Gf.OutputItem.CurSlide == slide && Gf.LiveItem.CurSlide == slide && (Gf.LiveItem.Type != "P" || Gf.LivePP.ReadRunSlideNumber() == slide), 2000);
        A137Check(there, $"{what}: slide {slide} wanted; {A137Now()}");
    }

    private static async Task A137ListKeys(FrmMain form)
    {
        var list = Field<ListView>(form, "WorshipListItems")!;
        var sessions = Field<ComboBox>(form, "SessionList")!;
        object first = sessions.SelectedItem!;

        Step("a137 a deck, another list");
        await A134Select(form, 4);
        Call(form, "PreviewItemToLive");
        await Settle(2000);
        int last = Gf.OutputItem.TotalSlides;
        Gf.OutputItem.CurSlide = 3;
        await A137Key(form, "before the list change, slide 3 chosen", KeyDirection.Refresh, 3);
        string output = A137State(Gf.OutputItem), live = A137State(Gf.LiveItem);
        int open = Gf.PowerpointList.Count;
        sessions.SelectedItem = A134List + "b";
        await Settle(2000);
        A137Check(Gf.OpenLists.WorshipList == A134List + "b" && Gf.LiveItem.Type == "P" && Gf.LivePP.ReadRunSlideNumber() == 3 && Gf.OutputItem.CurSlide == 3 && Gf.LiveItem.CurSlide == 3, "the other list is open, the deck stays on its slide 3: " + A137Now());
        A137Check(A137State(Gf.OutputItem) == output, $"the output item is the same: {output} -> {A137State(Gf.OutputItem)}");
        A137Check(A137State(Gf.LiveItem) == live, $"the live item is the same: {A137State(Gf.LiveItem)}");
        A137Check(Gf.PowerpointList.Count == open, $"no file of the other list is opened ahead: {open} -> {Gf.PowerpointList.Count}");
        for (int n = 4; n <= 6; n++) await A137Key(form, "next", KeyDirection.NextOne, n);
        await A137Key(form, "previous", KeyDirection.PrevOne, 5);
        await A137Key(form, "last", KeyDirection.LastOne, last);
        await A137Key(form, "first", KeyDirection.FirstOne, 1);
        Gf.OutputItem.CurSlide = 7;
        await A137Key(form, "slide 7 chosen", KeyDirection.Refresh, 7);
        form.LiveBlack(true);
        await Settle(500);
        form.LiveBlack(false);
        await A137Key(form, "next after Black", KeyDirection.NextOne, 8);
        Call(form, "LiveClear", true);
        await Settle(500);
        Call(form, "LiveClear", false);
        await A137Key(form, "next after Clear", KeyDirection.NextOne, 9);
        Call(form, "UpdateDisplayPanelData", false); // (what each button of the list's data panel ends with)
        A137Check(A137State(Gf.OutputItem) == output, $"a format button leaves the output item: {A137State(Gf.OutputItem)}");
        await A137Key(form, "next after a format button", KeyDirection.NextOne, 10);

        Step("a137 a deck of the new list");
        await A134Select(form, 5);
        Call(form, "PreviewItemToLive");
        A137Check(await A135On(1) && Gf.LiveItem.Title.Contains("other 02", StringComparison.Ordinal), $"it is shown: '{Gf.LiveItem.Title}', {A137Now()}");

        foreach (var (row, what) in new[] { (1, "a Bible row"), (0, "a song") })
        {
            Step("a137 " + what);
            await A134Select(form, row);
            Call(form, "PreviewItemToLive");
            await Settle(1500);
            output = A137State(Gf.OutputItem);
            object other = sessions.SelectedItem!.Equals(first) ? A134List + "b" : first;
            if (Gf.OutputItem.TotalSlides > 1) await A137Key(form, "next before the list change", KeyDirection.NextOne, 2);
            sessions.SelectedItem = other;
            await Settle(1500);
            A137Check(A137State(Gf.OutputItem) == output, $"another list with {what} live, the output item is the same: {output} -> {A137State(Gf.OutputItem)}; {A137Now()}");
            if (Gf.OutputItem.TotalSlides > 2) await A137Key(form, "next", KeyDirection.NextOne, 3);
            if (Gf.OutputItem.TotalSlides > 1) await A137Key(form, "first", KeyDirection.FirstOne, 1);
        }
        GoLiveMethod().Invoke(form, [false]);
        await Settle(2500);
        A137Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed");
    }
}
