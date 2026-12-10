#nullable enable
using System;

namespace Axicultus.Captions;

/// <summary>
/// A row of the worship list: the row itself (Key, compared by reference: the list's ListViewItem), its id as the list
/// keeps it (type letter + id, "D123", "PC:\deck.pptx") and its title. The same Key and Id are the same pick, whatever
/// the row's place or title now.
/// </summary>
internal readonly record struct CaptionRow(object Key, string Id, string Title);

/// <summary>
/// What the caption host takes from the main form (a047 design 2.3, 2e): its worship list and its own output commands.
/// The main form implements it (Phase 2); the host decides nothing here, it only calls these on the UI thread.
/// </summary>
internal interface ICaptionCommands
{
    /// <summary>
    /// Whether the main form is loading an item into the preview or the output column, or sending one there, itself (its
    /// load may pump messages: a message box, a PowerPoint call): the picked row is not sent meanwhile.
    /// </summary>
    bool IsLoadingAnItem { get; }

    /// <summary>
    /// Whether the preview holds the picked row (its own click or key loaded it there before the pick was told). Only
    /// then is it sent: the tab never loads the preview itself (it would replace what the operator opened there).
    /// </summary>
    bool PickedInPreview { get; }

    /// <summary>The name of the worship list now (Gf.OpenLists.WorshipList).</summary>
    string PlanName { get; }

    /// <summary>The row selected in the worship list, or null (WorshipListItems: the ListViewItem, SubItems[1].Text as it is, SubItems[0].Text).</summary>
    CaptionRow? PickedRow { get; }

    /// <summary>
    /// Whether the worship list has an item after (1) or before (-1) the output item, the one the main form's next and
    /// previous go on to with "advance to the next item": Gf.OutputItem.CurItemNo against WorshipListItems.Items.Count
    /// (next: CurItemNo &lt; Count; previous: CurItemNo &gt; 1), as MoveToSlideOutputItem tells them.
    /// </summary>
    bool HasItemBeside(int direction);

    /// <summary>Turns the output column one step, as its own next and previous do: MoveToSlide(Gf.OutputItem, NextOne or PrevOne).</summary>
    void StepOutput(int direction);

    /// <summary>Shows the output column's slide (1-based), as a click on its page does: OutputRichTextBox_ShowSlide.</summary>
    void ShowOutputSlide(int slide);

    /// <summary>
    /// Puts the picked row, which the preview holds, in the output column as the preview's "send to output" does:
    /// CopyPreviewToOutput(). Returns when the row is in the output column; throws when it could not be put there.
    /// </summary>
    void SendPickedToOutput();

    /// <summary>Writes a failure to the app's log (FrmMain.WriteDebugLogThrottled).</summary>
    void WriteError(string action, Exception error);

    /// <summary>Turns the live camera on or off, as the Output menu does (FrmMain.ToggleLiveCamera, a069).</summary>
    void ToggleLiveCamera();

    /// <summary>OBS takes the camera: the live camera goes off (FrmMain.SetLiveCamera(false), a069).</summary>
    void StopLiveCamera();
}
