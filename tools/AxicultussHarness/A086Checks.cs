// a086: the item settings panel in a smaller window: unfolding it leaves the worship list's width (its room comes from the
// live column); folding it again or hiding the live picture leaves the next strip's buttons on the window; the rail's tab
// buttons open the peek on their tab and a second press closes it. a118: the same with a wide saved panel width (a086wide).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static void A086(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("A086", (pass ? "PASS " : "FAIL ") + what);
    }

    private static string A086Sends(FrmMain form)
    {
        Rectangle window = form.RectangleToScreen(form.ClientRectangle);
        var lost = new[] { "_previousSend", "_nextSend" }.Select(name => (name, part: Field<Control>(form, name)!))
            .Where(p => !p.part.Visible || p.part.Width < 1 || !window.Contains(OnScreen(p.part)))
            .Select(p => $"{p.name} {OnScreen(p.part)} visible {p.part.Visible}").ToArray();
        return lost.Length == 0 ? "" : string.Join("; ", lost) + $" (window {window})";
    }

    // The live column's strip (the live and caption tabs, the ATEM row: WPF) as the window prints it: many colours, black when
    // WPF has drawn nothing there. WPF draws nothing for a window off every screen.
    private static bool A086StripPainted(FrmMain form, out string look)
    {
        var host = Field<Control>(form, "_captionStripHost");
        if (host == null) { look = "no strip"; return false; }
        using var bitmap = new Bitmap(form.Width, form.Height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            IntPtr dc = graphics.GetHdc();
            try { PrintWindow(form.Handle, dc, 2); } // PW_RENDERFULLCONTENT
            finally { graphics.ReleaseHdc(dc); }
        }
        var area = OnScreen(host);
        area.Offset(-form.Left, -form.Top);
        area.Intersect(new Rectangle(Point.Empty, bitmap.Size));
        var colours = new HashSet<int>();
        for (int y = area.Top; y < area.Bottom; y += 3)
            for (int x = area.Left; x < area.Right; x += 3) colours.Add(bitmap.GetPixel(x, y).ToArgb());
        look = $"{colours.Count} colours in {area}, on a screen {Screen.AllScreens.Any(screen => screen.Bounds.Contains(OnScreen(host)))}";
        return colours.Count > 20;
    }

    private static async Task A086Phase(FrmMain form)
    {
        Step("a086");
        if (form.CaptionTabShown) form.ShowCaptionTab(false);
        var main = Field<SplitContainer>(form, "splitContainerMain")!;
        var output = Field<Control>(form, "panel10")!; // (the live column)
        var expand = Field<Panel>(form, "_settingsRail")!.Controls.Find("itemSettingsRailOpen", true).Single();
        var toggle = Field<Button>(form, "_settingsToggle")!;
        // a118: the panel as wide as was wanted and the live column lets it; the window's least width as at the default width.
        var panel = Field<Panel>(form, "_settingsPanel")!;
        var grip = Field<Splitter>(form, "_settingsGrip")!;
        int Number(string property) => (int)typeof(FrmMain).GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
        int wanted = form.LogicalToDeviceUnits(_phases.Contains("a086wide") ? 700 : 0), least = Number("SettingsWidth"), liveLeast = Number("LiveColumnLeast");
        bool pinned = form.ItemSettingsShown, picture = form.LivePictureShown;
        var state = form.WindowState;
        var bounds = form.Bounds;
        try
        {
            form.WindowState = FormWindowState.Normal;
            // At the left of its screen: widened where the copy's settings put it, the live column was off the screens.
            form.Left = Screen.FromControl(form).WorkingArea.Left;
            foreach (int logical in new[] { 1400, 1150, 1000, 900 })
            {
                int size = form.LogicalToDeviceUnits(logical);
                form.SetItemSettingsShown(false);
                form.Width = size;
                await Pause(800);
                if (!form.LivePictureShown) Press(LivePictureButton(form)!);
                await Pause(500);
                int order = main.SplitterDistance;
                Press(expand);
                await Pause(800);
                int opened = main.SplitterDistance;
                Picture(form, $"a086-open-{logical}");
                A086(opened == order && form.ItemSettingsShown,
                    $"{logical} ({size} px): unfolded, the worship list {opened} px as folded ({order}); the window {form.Width} px, the live column {output.Width} px");
                var panes = Field<SplitContainer>(form, "splitContainer2")!;
                int shownWidth = Math.Max(least, Math.Min(wanted, main.Panel2.Width - grip.Width - liveLeast));
                int minimum = form.Width - form.ClientSize.Width + main.Panel1MinSize + main.SplitterWidth + least + grip.Width + liveLeast;
                A086(panel.Width == shownWidth && grip.Visible && grip.Left == panel.Right && panes.Left == grip.Right && panes.Width >= liveLeast && form.MinimumSize.Width <= minimum,
                    $"{logical} open: the panel {panel.Width} px ({shownWidth}: wanted {wanted}, least {least}), its grip at {grip.Left}, the live column at {panes.Left}, {panes.Width} px (least {liveLeast}); the window's least {form.MinimumSize.Width} (at most {minimum})");
                A086(A086StripPainted(form, out string look), $"{logical} open: the live column's strip painted ({look})");
                if (_phases.Contains("a086wide") && logical == 900)
                {
                    RegUtil.SaveRegValue("settings", "ItemSettingsPanelWidth", 0);
                    Call(form, "SaveLiveViewState");
                    int saved = RegUtil.GetRegValue("settings", "ItemSettingsPanelWidth", -1);
                    A086(saved == 700 && panel.Width < wanted, $"{logical} open: the width saved is the one wanted, {saved} DIP (700), with {panel.Width} of {wanted} px shown");
                }
                string fault = A086Sends(form);
                A086(fault == "", $"{logical} open: the send buttons on the window {fault}");
                Press(LivePictureButton(form)!);
                await Pause(800);
                fault = A086Sends(form) + (form.LivePictureShown ? " NOT HIDDEN" : "");
                A086(fault == "", $"{logical} open, the live picture hidden: the send buttons on the window {fault}");
                Press(LivePictureButton(form)!);
                await Pause(800);
                Press(toggle);
                await Pause(800);
                fault = A086Sends(form);
                Picture(form, $"a086-folded-again-{logical}");
                A086(A086StripPainted(form, out look), $"{logical} folded again: the live column's strip painted ({look})");
                A086(fault == "" && main.SplitterDistance == order && !form.ItemSettingsShown,
                    $"{logical} folded again: the worship list {main.SplitterDistance} ({order}); the send buttons on the window {fault}");
                Press(LivePictureButton(form)!);
                await Pause(800);
                fault = A086Sends(form);
                A086(fault == "", $"{logical} folded, the live picture hidden: the send buttons on the window {fault}");
                Press(LivePictureButton(form)!);
                await Pause(500);
            }

            // The rail's tab buttons: a press opens the peek on its tab, the same one again closes it, another moves it.
            form.SetItemSettingsShown(false);
            await Pause(500);
            var rail = Field<Panel>(form, "_settingsRail")!;
            Button RailButton(string name) => (Button)rail.Controls.Find("itemSettingsRail" + name, true).Single();
            Press(RailButton("Text"));
            await Pause(400);
            bool openText = form.PeekOpen && Field<RadioButton>(form, "IndradioButtonText")!.Checked;
            Picture(form, "a086-peek");
            A086(!grip.Visible && panel.Left == rail.Right && panel.Right <= main.Panel2.Width, $"the peek at {panel.Bounds} within the live side ({main.Panel2.Width} px), no grip");
            Press(RailButton("Info"));
            await Pause(400);
            bool movedInfo = form.PeekOpen && Field<RadioButton>(form, "IndradioButtonInfo")!.Checked;
            Press(RailButton("Info"));
            await Pause(400);
            bool closed = !form.PeekOpen;
            A086(openText && movedInfo && closed, $"the rail's Text opens the peek on its tab ({openText}), Info moves it ({movedInfo}), Info again closes it ({closed})");
        }
        finally
        {
            form.Bounds = bounds;
            form.WindowState = state;
            form.SetItemSettingsShown(pinned);
            if (form.LivePictureShown != picture) Press(LivePictureButton(form)!);
            await Pause(600);
        }
    }

    private static async Task Pause(int milliseconds)
    {
        var until = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < until) { Application.DoEvents(); await Task.Delay(20); }
    }
}
