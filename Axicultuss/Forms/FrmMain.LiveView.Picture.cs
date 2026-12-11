using System;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// a079: the live tab's big picture hidden and shown by one button, at the right end of the button row over it. Hidden, the
/// picture's half of splitContainerOutput is collapsed (its splitter too) and the button and status rows stand under the live
/// list, which takes the height. The picture goes on being drawn unseen; nothing that goes out is taken from it.
/// </summary>
public partial class FrmMain
{
    private const string Reg_LivePictureShown = "LivePictureShown";
    private const int LeastLyricsHeight = 25, MostLyricsHeight = 1500; // (ApplySplitterValues reads a saved height within these)
    private Button _livePictureButton;

    // The column's height the live list's height (SplitterDistance, kept by the collapsed container) was set at.
    private int _lyricsHiddenAt;

    internal bool LivePictureShown => !splitContainerOutput.Panel2Collapsed;

    // From BuildLiveView: before the saved splitters, which the collapsed container keeps as they are.
    private void BuildLivePictureButton()
    {
        // (takes no keyboard: it stays where it was)
        _livePictureButton = new RailButton { Name = "livePictureButton", Dock = DockStyle.Right, TabStop = false, UseMnemonic = false, FlatStyle = FlatStyle.Flat };
        _livePictureButton.Click += (_, _) => Guard("hide or show the live picture", () => ShowLivePicture(!LivePictureShown));
        panel2.Controls.Add(_livePictureButton); // (docked first: the right end is always its own)
        flowLayoutPanel2.Dock = DockStyle.Fill;  // (the verse buttons end where it begins)
        panel2.Layout += (_, _) => FitLivePictureButton();
        flowLayoutPanel2.Layout += (_, _) => FitLivePictureButton();
        Shown += (_, _) => // (hidden at the start: the saved height is for the column as it starts)
        {
            _lyricsHiddenAt = splitContainerOutput.Height;
            KeepOutputRows();
        };
        if (RegUtil.GetRegValue("settings", Reg_LivePictureShown, 1) == 0) ShowLivePicture(false);
        FitLivePictureButton();
    }

    // What a press does and a fold's mark; beside verse buttons that leave no room for the words, the mark alone (they are
    // its tooltip). As wide hidden as shown.
    private void FitLivePictureButton()
    {
        string hide = UiText.Get(nameof(FrmMain), "LivePictureHide"), show = UiText.Get(nameof(FrmMain), "LivePictureShow");
        string text = LivePictureShown ? hide : show, mark = LivePictureShown ? "▾" : "▸";
        int pad = LogicalToDeviceUnits(16);
        int Wide(string words) => TextRenderer.MeasureText(words, _livePictureButton.Font).Width + pad;
        int whole = Math.Max(Wide(hide + " ▾"), Wide(show + " ▸"));
        bool fits = panel2.ClientSize.Width >= panel6.Width + flowLayoutPanel2.GetPreferredSize(Size.Empty).Width + whole;
        _livePictureButton.Text = fits ? text + " " + mark : mark;
        _livePictureButton.Width = fits ? whole : LogicalToDeviceUnits(31);
        if (_livePictureButton.AccessibleName == text) return;
        _livePictureButton.AccessibleName = text;
        toolTip1.SetToolTip(_livePictureButton, text);
    }

    /// <summary>The big live picture shown or hidden, at once (saved at close). The front screen and the keyboard are not touched.</summary>
    internal void ShowLivePicture(bool shown)
    {
        if (shown == LivePictureShown) return;
        var split = splitContainerOutput;
        bool keyboardInList = flowLayoutOutputLyrics.ContainsFocus;
        int lyrics = LyricsHeightShown();
        split.SuspendLayout();
        try
        {
            if (shown)
            {
                split.Panel2Collapsed = false;
                PlaceLiveRows(split.Panel2, DockStyle.Top, panel8, panel2);
                int most = split.Height - split.SplitterWidth - split.Panel2MinSize;
                if (most >= split.Panel1MinSize) split.SplitterDistance = Math.Clamp(lyrics, split.Panel1MinSize, most);
            }
            else
            {
                _lyricsHiddenAt = split.Height;
                KeepOutputRows();
                PlaceLiveRows(split.Panel1, DockStyle.Bottom, panel2, panel8);
                split.Panel2Collapsed = true;
            }
        }
        finally { split.ResumeLayout(true); }
        FitLivePictureButton();
        if (shown) FitOutputPictureIfPending(); // (a fit asked for while it was hidden)
        // the live line or slide in view in the list's new height
        flowLayoutOutputLyrics.ShowSelected(takeFocus: keyboardInList);
        if (flowLayoutOutputPowerPoint is { Visible: true, SelectedSlide: > 0 and var slide } && slide <= flowLayoutOutputPowerPoint.Controls.Count)
            flowLayoutOutputPowerPoint.ScrollControlIntoView(flowLayoutOutputPowerPoint.SlideAt(slide - 1));
    }

    // The button and status rows docked in a half of the live column (the later one is docked first, at its edge).
    private static void PlaceLiveRows(SplitterPanel half, DockStyle edge, Panel inner, Panel outer)
    {
        foreach (var row in new[] { inner, outer })
        {
            row.Dock = edge;
            half.Controls.Add(row);
            half.Controls.SetChildIndex(row, half.Controls.Count - 1);
        }
    }

    // The live column is about to be hidden, or its picture: the sizes a fit is worked out from meanwhile.
    private void KeepOutputRows() =>
        _outputRowsWhenHidden = (panel2.Height + panel8.Height, splitContainerOutput.Width - splitContainerOutput.Panel1.ClientSize.Width);

    // The live list's height with the picture shown: as it was when hidden, in step with the column's height since.
    private int LyricsHeightShown() => LivePictureShown ? splitContainerOutput.SplitterDistance
        : LyricsHeightAt(splitContainerOutput.SplitterDistance, _lyricsHiddenAt, splitContainerOutput.Height);

    internal static int LyricsHeightAt(int lyrics, int columnThen, int column) =>
        columnThen <= 0 || column <= 0 || column == columnThen ? lyrics : (int)Math.Round((double)lyrics * column / columnThen);
}
