using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Axicultus.Localization;

namespace Axicultus;

// a087: the main window as the WPF app's. Five menus: the View menu's app folder and options are at the foot of Tools,
// its other items under the tool bar's "more" button, after the two buttons that button replaces (play media, refresh).
// In the new look also: the delete button red, the jump buttons as chips, the tabs as segments on a track (the source
// and list tabs, and Text / Set / Info), the next-send button filled.
public partial class FrmMain
{
    private ToolStripDropDownButton Main_More;
    private ToolStripMenuItem Menu_PlayMedia;
    private Padding[] _jumpMargins;

    private ToolStripButton[] JumpButtons() => [Main_JumpA, Main_JumpB, Main_JumpC];
    private RadioButton[] ItemTabs() => [IndradioButtonText, IndradioButtonFormat, IndradioButtonInfo];

    // From BuildLiveView, after every part that adds to the View menu (ApplyMenuText, BuildNextSlides, AddLiveViewMenu).
    private void BuildMainLook()
    {
        Menu_PlayMedia = new ToolStripMenuItem(UiText.Get(nameof(FrmMain), "MorePlayMedia")) { Name = "Menu_PlayMedia" };
        Menu_PlayMedia.Click += Main_Media_Click;
        Main_More = new ToolStripDropDownButton("•••")
        {
            Name = "Main_More", DisplayStyle = ToolStripItemDisplayStyle.Text, ShowDropDownArrow = false,
            AccessibleName = UiText.Get(nameof(FrmMain), "ToolbarMore"), ToolTipText = UiText.Get(nameof(FrmMain), "ToolbarMoreTip"),
        };
        MoveViewMenu(menuStripMain, Menu_MainView, Menu_MainTools, [Menu_AxicultusFolder, Menu_Options], Main_More, [Menu_PlayMedia, Menu_Refresh]);
        toolStripMain.Items.Insert(toolStripMain.Items.IndexOf(Main_Media), Main_More);
        Main_Media.Available = Main_Refresh.Available = false; // (their work is under "more")
        _jumpMargins = [.. JumpButtons().Select(jump => jump.Margin)];
        foreach (var jump in JumpButtons()) jump.Paint += PaintJumpChip;
        foreach (var tab in ItemTabs()) tab.CheckedChanged += (_, _) => StyleItemTab(tab);
        _nextSend.EnabledChanged += (_, _) => StyleNextSend();
    }

    /// <summary>The View menu taken off the bar: toTools after a line at the foot of Tools, first and then the rest of its items under more.</summary>
    internal static void MoveViewMenu(MenuStrip bar, ToolStripMenuItem view, ToolStripMenuItem tools, ToolStripItem[] toTools, ToolStripDropDownItem more, ToolStripItem[] first)
    {
        tools.DropDownItems.Add(new ToolStripSeparator());
        tools.DropDownItems.AddRange(toTools); // (an item added to a menu leaves the one it was in)
        more.DropDownItems.AddRange(first);
        while (view.DropDownItems.Count > 0) more.DropDownItems.Add(view.DropDownItems[0]);
        bar.Items.Remove(view);
    }

    // The colours of the new look, put back when its gate closes (ApplyModernUi; the gate's refresh, before the find box's
    // width: the jump buttons' margins change the tool bar's).
    private void RefreshMainLookForGate()
    {
        bool modern = IsModernUiActive;
        Main_Delete.ForeColor = modern ? ModernUiPalette.Danger : Color.Empty; // (its icon: ApplyToolbarIcons)
        var jumps = JumpButtons();
        for (int i = 0; i < jumps.Length; i++)
        {
            jumps[i].BackColor = modern ? ModernUiPalette.Surface : Color.Empty;
            jumps[i].Margin = modern ? _jumpMargins[i] with { Left = LogicalToDeviceUnits(3) } : _jumpMargins[i];
        }
        tabControlSource.Segmented = tabControlLists.Segmented = modern;
        foreach (var tab in ItemTabs()) StyleItemTab(tab);
        StyleNextSend();
    }

    // A jump button at rest: a line round its white fill (under the pointer the renderer frames it).
    private static void PaintJumpChip(object sender, PaintEventArgs e)
    {
        if (!IsModernUiActive || sender is not ToolStripItem { Selected: false, Pressed: false } item) return;
        using var line = new Pen(ModernUiPalette.Border);
        e.Graphics.DrawRectangle(line, 0, 0, item.Width - 1, item.Height - 1);
    }

    // Text / Set / Info: the chosen one white, the others the track's colour.
    private static void StyleItemTab(RadioButton tab)
    {
        bool modern = IsModernUiActive;
        tab.FlatStyle = modern ? FlatStyle.Flat : FlatStyle.Standard;
        tab.BackColor = modern ? ModernUiPalette.Hover : Color.Empty;
        if (!modern) return;
        tab.FlatAppearance.BorderColor = ModernUiPalette.Border;
        tab.FlatAppearance.BorderSize = 1;
        tab.FlatAppearance.CheckedBackColor = ModernUiPalette.Surface;
        // (FlatStyle.Flat paints the pointer's colours over the checked one: they follow it, as UpdateLiveToggleLook)
        tab.FlatAppearance.MouseOverBackColor = tab.FlatAppearance.MouseDownBackColor = tab.Checked ? ModernUiPalette.Surface : ModernUiPalette.Pressed;
    }

    // The next-send button: the one filled button of the strip (its icon white on the fill: SetIcon); plain while it cannot send.
    private void StyleNextSend()
    {
        bool filled = IsModernUiActive && _nextSend.Enabled;
        _nextSend.BackColor = filled ? ModernUiPalette.PreviewAccent : SystemColors.Window;
        _nextSend.ForeColor = filled ? ModernUiPalette.OnAccent : SystemColors.ControlText; // (the glyph shown when the icon cannot be drawn)
        _nextSend.FlatAppearance.MouseOverBackColor = _nextSend.FlatAppearance.MouseDownBackColor =
            filled ? ControlPaint.Dark(ModernUiPalette.PreviewAccent, 0.1f) : SystemColors.ControlLight;
        var (icon, fallback) = ((string, string))_nextSend.Tag;
        SetIcon(_nextSend, icon, fallback, SendIconSize);
    }
}
