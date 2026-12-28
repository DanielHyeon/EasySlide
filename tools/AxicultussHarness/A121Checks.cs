// a121: the item settings panel's edge dragged with the REAL pointer (SendInput): wider, narrower again, below the default width
// down to the least; the pages at the least width; the width kept over a close ("a121") and a start ("a121kept", a run of its own).
// The pointer is put on the edge only when the edge is the window under it, and goes back to where it was. A step that another
// window or the user's own mouse keeps from running is a NOTE, no PASS and no FAIL (RealDrag).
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

    /// <summary>Presses on the control, moves sideways in steps, lets go. Nothing is pressed unless the control is under the
    /// pointer and the app's window at the drag's end too; a pointer moved from outside ends the drag.</summary>
    internal static async Task<(DragEnd End, string Why)> Drag(Control on, int by, int clicks = 1, int gap = 60)
    {
        var home = Cursor.Position;
        if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) return (DragEnd.Moved, "a mouse button is held");
        var edge = on.PointToScreen(new Point(on.Width / 2, on.Height / 3));
        nint app = on.FindForm()!.Handle;
        if (await RealDrag.StillOver(app, edge, edge with { X = edge.X + by }) is { } over) return (DragEnd.Covered, over);
        string? moved = null;
        try
        {
            SetCursorPos(edge.X, edge.Y);
            await Task.Delay(100);
            if ((moved = RealDrag.MovedFrom(edge)) != null) return (DragEnd.Moved, moved);
            if (RealDrag.Over(app, edge) is { } late) return (DragEnd.Covered, late);
            if (WindowFromPoint(edge) != on.Handle) return (DragEnd.Ran, $"another part of the app is at {edge}"); // (a FAIL: nothing was dragged)
            _allowed = on.Handle;
            for (int click = 0; click < clicks && moved == null; click++)
            {
                var at = edge;
                Button(2); // MOUSEEVENTF_LEFTDOWN
                try
                {
                    await Task.Delay(60); // (as a hand's)
                    moved = RealDrag.MovedFrom(at);
                    if (moved == null && click == 0 && !on.Capture) return (DragEnd.NotTaken, "the edge did not take the press");
                    int steps = by == 0 ? 0 : 12;
                    for (int step = 1; step <= steps && moved == null; step++)
                    {
                        at.X = edge.X + by * step / steps;
                        SetCursorPos(at.X, at.Y);
                        await Task.Delay(20);
                        moved = RealDrag.MovedFrom(at);
                    }
                }
                finally { Button(4); } // MOUSEEVENTF_LEFTUP
                if (click + 1 < clicks && gap > 0) await Task.Delay(gap);
            }
            await Task.Delay(400);
            return moved == null ? (DragEnd.Ran, "") : (DragEnd.Moved, moved);
        }
        finally
        {
            _allowed = 0;
            if (moved == null) SetCursorPos(home.X, home.Y); // (else the user has it)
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

            void Note(string line) => Log("A121", line);
            async Task Set(int width) // the panel as if dragged to this width
            {
                typeof(FrmMain).GetField("_settingsWanted", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, width == normal ? 0 : width);
                typeof(FrmMain).GetMethod("FitSettingsPanel", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
                await Pause(200);
            }

            async Task To(int start, int by, int expected, string what)
            {
                string why = "";
                if (!await RealDrag.Step(what, () => Set(start), async () =>
                {
                    var went = await RealPointer.Drag(grip, by);
                    why = went.Why;
                    return went;
                }, () => Set(expected), Note)) return;
                await Pause(300);
                A121(why == "" && Math.Abs(panel.Width - expected) <= 1, $"{what}: the real pointer moved {by} px, the panel {start} -> {panel.Width} px ({expected}) {why}");
            }

            if (!kept)
            {
                int minimum = form.MinimumSize.Width;
                await To(normal, 200, normal + 200, "wider");
                await To(normal + 200, -120, normal + 80, "narrower again");
                await To(normal + 80, -120, normal - 40, "narrower than the default");
                await To(normal - 40, -400, least, "past the least");
                A121(form.MinimumSize.Width == minimum, $"the window's least width {form.MinimumSize.Width} as before ({minimum})");
                form.WindowState = FormWindowState.Maximized;
                await Pause(800);
                A121(panel.Width == least, $"maximized: {panel.Width} px ({least})");
                await To(least, 150, least + 150, "maximized, wider");
                await To(least + 150, -400, least, "maximized, past the least");
                form.WindowState = FormWindowState.Normal;
                await Pause(800);
                await A121Pages(form, panel);
                await A121Items(form, panel);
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
                var seen = new System.Collections.Generic.List<string>();
                grip.MouseDown += (_, e) => seen.Add($"down {e.Clicks}");
                grip.MouseUp += (_, e) => seen.Add($"up {e.Clicks}");
                grip.DoubleClick += (_, _) => seen.Add($"double click, {panel.Width} px");
                grip.SplitterMoved += (_, _) => seen.Add($"moved, {panel.Width} px");
                foreach (int gap in new[] { 60, 0, 60, 0 }) // (0: the second press comes while the first release is handled)
                {
                    string why = "", what = $"a real double click, {gap} ms between";
                    if (await RealDrag.Step(what, () => Set(least), async () =>
                    {
                        seen.Clear();
                        var went = await RealPointer.Drag(grip, 0, clicks: 2, gap: gap);
                        why = went.Why;
                        return went;
                    }, () => Set(normal), Note))
                    {
                        await Pause(300);
                        A121(why == "" && panel.Width == normal, $"{what}: {panel.Width} px, the default {normal} [{string.Join("; ", seen)}] {why}");
                    }
                    await To(normal, -400, least, "narrow again");
                }
                await Set(normal);
                Picture(form, "a121-default");
            }
        }
        finally
        {
            RealDrag.Summary(line => Log("A121", line));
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

    // A Bible passage, a PowerPoint deck and a video in the panel, high and low windows: nothing is cut at the least width that is whole at 260 DIP.
    private static async Task A121Items(FrmMain form, Panel panel)
    {
        var order = Field<ListView>(form, "WorshipListItems")!;
        foreach (var (kind, type) in new[] { ("bible", "B"), ("deck", "P") })
        {
            int row = order.Items.Cast<ListViewItem>().ToList().FindIndex(item => item.SubItems.Count > 1 && item.SubItems[1].Text is var id && id.StartsWith(type)
                && (type == "B" || id.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(id[1..])));
            if (row < 0) { A121(false, $"no {kind} in the copy's worship list"); continue; }
            order.SelectedItems.Clear();
            order.Items[row].Selected = order.Items[row].Focused = true;
            Mouse(order, "OnMouseUp", 1, order.Items[row].Bounds.X + 4, order.Items[row].Bounds.Y + 2);
            await Until(() => Gf.PreviewItem.Type == type, 60_000);
            await Settle(5000); // (its slides drawn)
            await A121Cut(form, panel, kind, type);
        }
        object?[] load = [Gf.PreviewItem, "M" + System.IO.Path.Combine(System.IO.Path.GetTempPath(), "a121 video.mp4"), "", 1, "a121 video", false];
        typeof(FrmMain).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).First(m => m.Name == "LoadItem" && m.GetParameters().Length == load.Length).Invoke(form, load);
        await Settle(1500);
        await A121Cut(form, panel, "video", "M");
        form.Height = form.LogicalToDeviceUnits(900);
        Field<RadioButton>(form, "IndradioButtonText")!.PerformClick();
        await Pause(300);
    }

    private static async Task A121Cut(FrmMain form, Panel panel, string kind, string type)
    {
        int least = panel.Width, wide = form.LogicalToDeviceUnits(260);
        A121(Gf.PreviewItem.Type == type, $"{kind}: '{Gf.PreviewItem.Title}' in the panel (type {Gf.PreviewItem.Type})");
        foreach (int height in new[] { 900, 620 })
        {
            form.Height = form.LogicalToDeviceUnits(height);
            await Pause(400);
            foreach (var (tab, name) in new[] { ("IndradioButtonText", "text"), ("IndradioButtonFormat", "format"), ("IndradioButtonInfo", "info") })
            {
                Field<RadioButton>(form, tab)!.PerformClick();
                panel.Width = wide;
                await Pause(1500);
                Picture(form, $"a121-260-{kind}-{height}-{name}");
                var whole = A121CutParts(panel);
                panel.Width = least;
                await Pause(1500);
                Picture(form, $"a121-least-{kind}-{height}-{name}");
                var cut = A121CutParts(panel);
                A121(!cut.Except(whole).Any(), $"{kind}, window {height} DIP high, page {name}: cut at {least} px and not at {wide}: [{string.Join("; ", cut.Except(whole))}]; at both: [{string.Join("; ", cut.Intersect(whole))}]");
            }
        }
    }

    // The parts whose right end no scroll bar reaches, and those with a text wider or higher than they are.
    private static string[] A121CutParts(Panel panel)
    {
        var cut = new System.Collections.Generic.List<string>();
        void Look(Control parent, bool scrolls)
        {
            foreach (Control part in parent.Controls)
            {
                if (!part.Visible) continue;
                string name = $"{part.GetType().Name} {part.Name} '{part.Text}'";
                if (!scrolls && part.Right > parent.ClientSize.Width) cut.Add(name + " past the edge");
                if (part is Label or ButtonBase && part.Text.Length > 0 && part.GetPreferredSize(new Size(part.Width, 0)) is var wants && !part.AutoSize
                    && (wants.Height > part.Height || wants.Width > part.Width)) cut.Add(name + " text");
                Look(part, part is ScrollableControl { AutoScroll: true });
            }
        }
        Look(panel, false);
        return [.. cut];
    }

    private static void A121AfterClose()
    {
        int saved = RegUtil.GetRegValue("settings", "ItemSettingsPanelWidth", -1);
        A121(saved == ItemSettingsWidth.Least, $"closed narrow: saved {saved} DIP (the least {ItemSettingsWidth.Least})");
    }
}
