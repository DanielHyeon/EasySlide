// a086: the item settings panel in a smaller window: unfolding it leaves the worship list's width (its room comes from the
// live column); folding it again or hiding the live picture leaves the next strip's buttons on the window; the rail's tab
// buttons open the peek on their tab and a second press closes it.
using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;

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

    private static async Task A086Phase(FrmMain form)
    {
        Step("a086");
        if (form.CaptionTabShown) form.ShowCaptionTab(false);
        var main = Field<SplitContainer>(form, "splitContainerMain")!;
        var output = Field<Control>(form, "panel10")!; // (the live column)
        var expand = Field<Panel>(form, "_settingsRail")!.Controls.Find("itemSettingsRailOpen", true).Single();
        var toggle = Field<Button>(form, "_settingsToggle")!;
        bool pinned = form.ItemSettingsShown, picture = form.LivePictureShown;
        var state = form.WindowState;
        var bounds = form.Bounds;
        try
        {
            form.WindowState = FormWindowState.Normal;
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
