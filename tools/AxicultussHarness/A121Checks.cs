// a121: the item settings panel's edge dragged with the REAL pointer (SendInput): wider, narrower again, below the default width
// down to the least; the pages at the least width; the width kept over a close ("a121") and a start ("a121kept", a run of its own).
// The pointer is put on the edge only when the edge is the window under it, and goes back to where it was.
using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Util;

namespace Harness;

/// <summary>The driver's own pointer: its presses carry a mark, so InputFilter lets these through to one window and no others.</summary>
internal static class RealPointer
{
    private const nint Mark = 0xA121;
    private static nint _allowed;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { internal nint Type; internal int X, Y, Data; internal uint Flags, Time; internal nint Extra; }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point at);
    [DllImport("user32.dll")] private static extern nint GetMessageExtraInfo();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    internal static bool IsOurs(nint window) => _allowed != 0 && window == _allowed && GetMessageExtraInfo() == Mark;

    private static void Button(uint flags)
    {
        if (SendInput(1, [new Input { Flags = flags, Extra = Mark }], Marshal.SizeOf<Input>()) != 1) throw new System.ComponentModel.Win32Exception();
    }

    /// <summary>Presses on the control, moves sideways in steps, lets go. Null, or why nothing was pressed.</summary>
    internal static async Task<string?> Drag(Control on, int by, int clicks = 1)
    {
        var before = Cursor.Position;
        if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) return "a mouse button is held";
        var from = on.PointToScreen(new Point(on.Width / 2, on.Height / 3));
        try
        {
            SetCursorPos(from.X, from.Y);
            await Task.Delay(100);
            if (WindowFromPoint(Cursor.Position) != on.Handle) return $"another window is over the edge at {from}";
            _allowed = on.Handle;
            for (int click = 0; click < clicks; click++)
            {
                Button(2); // MOUSEEVENTF_LEFTDOWN
                try
                {
                    await Task.Delay(60); // (as a hand's)
                    int steps = by == 0 ? 0 : 12;
                    for (int step = 1; step <= steps; step++)
                    {
                        SetCursorPos(from.X + by * step / steps, from.Y);
                        await Task.Delay(20);
                    }
                }
                finally { Button(4); } // MOUSEEVENTF_LEFTUP
                await Task.Delay(60);
            }
            await Task.Delay(400);
            return null;
        }
        finally
        {
            _allowed = 0;
            SetCursorPos(before.X, before.Y);
        }
    }
}

internal static partial class Program
{
    private static void A121(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("A121", (pass ? "PASS " : "FAIL ") + what);
    }

    private static async Task A121Phase(FrmMain form, bool kept)
    {
        Step(kept ? "a121kept" : "a121");
        var panel = Field<Panel>(form, "_settingsPanel")!;
        var grip = Field<Splitter>(form, "_settingsGrip")!;
        int Number(string property) => (int)typeof(FrmMain).GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
        int normal = Number("SettingsWidth"), least = Number("SettingsLeast");
        if (kept) A121(panel.Width == least && least < normal, $"started with the narrow width saved: {panel.Width} px (the least {least}, the default {normal})");
        else if (panel.Width != normal) A121(false, $"does not start at the default: {panel.Width}, {normal}");
        var (state, bounds, top) = (form.WindowState, form.Bounds, form.TopMost);
        var area = Screen.FromControl(form).WorkingArea;
        try
        {
            form.TopMost = true; // (nothing over the edge)
            form.WindowState = FormWindowState.Normal;
            form.Bounds = new Rectangle(area.Left, area.Top, Math.Min(area.Width, form.LogicalToDeviceUnits(1500)), Math.Min(area.Height, form.LogicalToDeviceUnits(900)));
            await Pause(600);

            async Task To(int by, int expected, string what)
            {
                int was = panel.Width;
                string? refused = await RealPointer.Drag(grip, by);
                await Pause(300);
                A121(refused == null && Math.Abs(panel.Width - expected) <= 1, refused ?? $"{what}: the real pointer moved {by} px, the panel {was} -> {panel.Width} px ({expected})");
            }

            if (!kept)
            {
                int minimum = form.MinimumSize.Width;
                await To(200, normal + 200, "wider");
                await To(-120, normal + 80, "narrower again");
                await To(-120, normal - 40, "narrower than the default");
                await To(-400, least, "past the least");
                A121(form.MinimumSize.Width == minimum, $"the window's least width {form.MinimumSize.Width} as before ({minimum})");
                form.WindowState = FormWindowState.Maximized;
                await Pause(800);
                A121(panel.Width == least, $"maximized: {panel.Width} px ({least})");
                await To(150, least + 150, "maximized, wider");
                await To(-400, least, "maximized, past the least");
                form.WindowState = FormWindowState.Normal;
                await Pause(800);
                await A121Pages(form, panel);
                form.SetItemSettingsShown(false);
                await Pause(500);
                Press(Field<Panel>(form, "_settingsRail")!.Controls.Find("itemSettingsRailText", true).Single());
                await Pause(500);
                A121(form.PeekOpen && panel.Width == least, $"the peek has the same width: {panel.Width}");
                Picture(form, "a121-peek");
                form.SetItemSettingsShown(true);
                await Pause(500);
                A121(panel.Width == least, $"unfolded again: {panel.Width}"); // (closed like this: A121AfterClose)
            }
            else
            {
                string? refused = await RealPointer.Drag(grip, 0, clicks: 2);
                await Pause(300);
                A121(refused == null && panel.Width == normal, refused ?? $"a real double click: {panel.Width} px, the default {normal}");
                Picture(form, "a121-default");
            }
        }
        finally
        {
            form.TopMost = top;
            form.WindowState = FormWindowState.Normal;
            form.Bounds = bounds;
            form.WindowState = state;
            await Pause(500);
        }
    }

    // What the pages lose at the least width: nothing of the tab row, the header and the next strip's buttons; the format page scrolls.
    private static async Task A121Pages(FrmMain form, Panel panel)
    {
        var inside = OnScreen(panel);
        var parts = new[] { "IndradioButtonText", "IndradioButtonFormat", "IndradioButtonInfo", "_copySend", "_showSend", "_previousSend", "_nextSend", "_settingsToggle", "_settingsEdit" }
            .Select(name => (name, part: Field<Control>(form, name)!)).ToArray();
        int tabs = parts.Take(3).Sum(p => p.part.Width) + parts[3].part.Parent!.Width + parts[4].part.Parent!.Width;
        Log("A121", $"the tab row needs {tabs} px ({tabs * 96 / form.DeviceDpi} DIP); texts {string.Join(", ", parts.Take(3).Select(p => $"{p.part.Text} {p.part.Width} (wants {p.part.PreferredSize.Width})"))}; the next strip's words {Field<Control>(form, "_nextText")!.Width} px");
        var lost = parts.Where(p => !p.part.Visible || !inside.Contains(OnScreen(p.part))).Select(p => $"{p.name} {OnScreen(p.part)}").ToList();
        for (int i = 0; i < parts.Length; i++)
            for (int j = i + 1; j < parts.Length; j++)
                if (OnScreen(parts[i].part).IntersectsWith(OnScreen(parts[j].part))) lost.Add($"{parts[i].name} over {parts[j].name}");
        A121(lost.Count == 0, $"at {panel.Width} px the tabs and buttons are whole and apart in {inside} {string.Join("; ", lost)}");
        foreach (var (tab, name) in new[] { ("IndradioButtonText", "text"), ("IndradioButtonFormat", "format"), ("IndradioButtonInfo", "info") })
        {
            Field<RadioButton>(form, tab)!.PerformClick();
            await Pause(600);
            Picture(form, "a121-least-" + name);
            if (name != "format") continue;
            var page = Field<Panel>(form, "IndPanel")!;
            var group = Field<Control>(form, "IndgroupBox1")!;
            form.Height = form.LogicalToDeviceUnits(620); // (low: the bar down its side takes room too)
            await Pause(500);
            page.AutoScrollPosition = new Point(5000, 0);
            await Pause(300);
            Picture(form, "a121-least-format-scrolled");
            A121(OnScreen(page).Right >= OnScreen(group).Right, $"scrolled sideways (a bar: {page.HorizontalScroll.Visible}) the format page shows its right end: {OnScreen(group)} in {OnScreen(page)}");
            for (int turn = 0; turn < 3; turn++) // (sized while scrolled: nothing wanders off to the right)
            {
                panel.Width += 20;
                panel.Width -= 20;
                page.AutoScrollPosition = new Point(5000, 0);
            }
            int begins = group.Left - page.AutoScrollPosition.X, middle = Math.Max(0, (page.Width - group.Width) / 2);
            A121(begins == middle, $"sized while scrolled, the page still begins at {begins} ({middle})");
            page.AutoScrollPosition = Point.Empty;
            form.Height = form.LogicalToDeviceUnits(900);
            await Pause(300);
        }
        Field<RadioButton>(form, "IndradioButtonText")!.PerformClick();
        await Pause(300);
    }

    private static void A121AfterClose()
    {
        int saved = RegUtil.GetRegValue("settings", "ItemSettingsPanelWidth", -1);
        A121(saved == ItemSettingsWidth.Least, $"closed narrow: saved {saved} DIP (the least {ItemSettingsWidth.Least})");
    }
}
