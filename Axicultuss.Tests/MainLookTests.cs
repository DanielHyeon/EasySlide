using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using Xunit;

namespace Axicultus.Tests;

// a087: the main window as the WPF app's (FrmMain.MainLook.cs, ModernTabControl).
public class MainLookTests
{
    [Fact]
    public void TheViewMenuGoesToTheFootOfToolsAndUnderMore()
    {
        OnStaThread(() =>
        {
            using var bar = new MenuStrip();
            ToolStripMenuItem Item(string name) => new(name) { Name = name };
            var (file, view, tools) = (Item("File"), Item("View"), Item("Tools"));
            var (folder, options, refresh, notations, status, language, media) = (Item("Folder"), Item("Options"), Item("Refresh"), Item("Notations"), Item("Status"), Item("Language"), Item("Media"));
            status.ShortcutKeys = Keys.Control | Keys.OemCloseBrackets;
            tools.DropDownItems.Add(Item("Import"));
            view.DropDownItems.AddRange([folder, options, new ToolStripSeparator(), refresh, notations, status, new ToolStripSeparator(), language]);
            bar.Items.AddRange([file, view, tools]);
            using var strip = new ToolStrip();
            var more = new ToolStripDropDownButton("more");
            strip.Items.Add(more);

            FrmMain.MoveViewMenu(bar, view, tools, [folder, options], more, [media, refresh]);

            Assert.Equal(["File", "Tools"], bar.Items.Cast<ToolStripItem>().Select(item => item.Name));
            Assert.Equal(["Import", "-", "Folder", "Options"], tools.DropDownItems.Cast<ToolStripItem>().Select(Name));
            Assert.Equal(["Media", "Refresh", "-", "Notations", "Status", "-", "Language"], more.DropDownItems.Cast<ToolStripItem>().Select(Name));
            Assert.Empty(view.DropDownItems);
            Assert.Equal(Keys.Control | Keys.OemCloseBrackets, status.ShortcutKeys); // (its key goes with it)

            static string Name(ToolStripItem item) => item is ToolStripSeparator ? "-" : item.Name;
        });
    }

    // The chosen tab a white chip, the others on the track; the tabs where the system's tab control has them (their
    // font too: a control that paints itself is not given its font unless ModernTabControl hands it over).
    [Fact]
    public void TheTabsAreSegmentsOnATrackWhereTheSystemHasThem()
    {
        OnStaThread(() =>
        {
            using var host = new Form { ClientSize = new Size(420, 260), BackColor = ModernUiPalette.SurfaceAlt, ShowInTaskbar = false, Font = new Font("Segoe UI", 11f) };
            ModernTabControl Tabs(bool segmented, int top)
            {
                var tabs = new ModernTabControl { Alignment = TabAlignment.Bottom, Bounds = new Rectangle(0, top, 420, 120), Padding = new Point(5, 3), Segmented = segmented };
                foreach (string text in new[] { "예배 순서", "찬양집", "Pictures" }) tabs.TabPages.Add(new TabPage(text) { BackColor = ModernUiPalette.SurfaceAlt });
                host.Controls.Add(tabs);
                _ = tabs.Handle;
                return tabs;
            }
            var system = Tabs(false, 0);
            var tabs = Tabs(true, 130);
            var places = Enumerable.Range(0, 3).Select(tabs.GetTabRect).ToArray();
            Assert.Equal(Enumerable.Range(0, 3).Select(system.GetTabRect), places);

            Color At(Bitmap picture, Rectangle tab) => picture.GetPixel(tab.X + 2, tab.Y + tab.Height / 2); // (inside the chip's line, before its word)
            using var first = Draw(tabs, "tabs-first");
            Assert.Equal(ModernUiPalette.Surface.ToArgb(), At(first, places[0]).ToArgb());
            Assert.Equal(ModernUiPalette.Hover.ToArgb(), At(first, places[1]).ToArgb());
            Assert.Equal(ModernUiPalette.SurfaceAlt.ToArgb(), first.GetPixel(places[2].Right + 12, places[2].Y + places[2].Height / 2).ToArgb()); // past the track
            tabs.SelectedIndex = 1;
            using var second = Draw(tabs, "tabs-second");
            Assert.Equal(ModernUiPalette.Hover.ToArgb(), At(second, places[0]).ToArgb());
            Assert.Equal(ModernUiPalette.Surface.ToArgb(), At(second, places[1]).ToArgb());

            tabs.Segmented = false; // the gate closed: the system's own drawing, the tabs where they were
            Assert.Equal(places, Enumerable.Range(0, 3).Select(tabs.GetTabRect));
            using var plain = Draw(tabs, "tabs-system");
            Assert.NotEqual(ModernUiPalette.Hover.ToArgb(), At(plain, places[0]).ToArgb());
        });
    }

    // Text / Set / Info as flat chips: a chip is never narrower than its word (the harness's rule for the row, a079).
    [Fact]
    public void AFlatItemTabIsAsWideAsItsWord()
    {
        OnStaThread(() =>
        {
            using var host = new Form { ClientSize = new Size(300, 60), ShowInTaskbar = false };
            foreach (string word in new[] { "Preview", "미리보기", "Set", "Info" })
            {
                var tab = new RadioButton { Appearance = Appearance.Button, AutoSize = true, Dock = DockStyle.Left, Text = word, FlatStyle = FlatStyle.Flat };
                tab.FlatAppearance.BorderSize = 1;
                host.Controls.Add(tab);
                _ = tab.Handle;
                host.PerformLayout();
                Assert.True(tab.Width >= TextRenderer.MeasureText(word, tab.Font).Width, $"'{word}': {tab.Width} px for {TextRenderer.MeasureText(word, tab.Font).Width}");
            }
        });
    }

    // The picture, kept for review when AXI_A087_SHOTS names a folder.
    private static Bitmap Draw(Control control, string name)
    {
        var picture = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(picture, new Rectangle(Point.Empty, control.Size));
        if (Environment.GetEnvironmentVariable("AXI_A087_SHOTS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            picture.Save(Path.Combine(folder, "axicultuss-" + name + ".png"), ImageFormat.Png);
        }
        return picture;
    }

    private static void OnStaThread(Action check)
    {
        ExceptionDispatchInfo failure = null;
        var thread = new Thread(() =>
        {
            try { check(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
        failure?.Throw();
    }
}
