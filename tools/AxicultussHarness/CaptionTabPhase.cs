// The captiontab phase (a047 Phase 2): the camera caption tab in the main form's output column, driven by calling the
// form's own handlers and the tab's routed events (no OS input: the InputFilter drops the user's). Each check logs a
// [CAPTIONTAB] PASS or FAIL line; pictures of the main form go to the logs folder. Nothing here starts the show or a
// PowerPoint slide show, edits a worship list or double-clicks a row (a double-click goes live).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Axicultus;
using Axicultus.Atem;
using Axicultus.Captions;
using Axicultus.Util;
using Axicultus.Wpf.Captions;
using Sw = System.Windows;
using SwInput = System.Windows.Input;

namespace Harness;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);

    private static void Check(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("CAPTIONTAB", (pass ? "PASS " : "FAIL ") + what);
    }

    private static void Note(string what) => Log("CAPTIONTAB", "NOTE " + what);

    private static async Task Settle(int milliseconds)
    {
        System.Threading.Interlocked.Exchange(ref _lastProgress, Environment.TickCount64); // (a wait is progress: no hang)
        await Task.Delay(milliseconds);
    }

    private static async Task<bool> Until(Func<bool> done, int milliseconds)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            if (watch.ElapsedMilliseconds > milliseconds) return false;
            await Settle(100);
        }
        return true;
    }

    // The main form as the screen shows it (PrintWindow with the full content: the WPF parts too), into the logs folder.
    private static void Picture(Form form, string name)
    {
        try
        {
            var bounds = form.Bounds;
            using var bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                IntPtr dc = graphics.GetHdc();
                try { PrintWindow(form.Handle, dc, 2); } // PW_RENDERFULLCONTENT
                finally { graphics.ReleaseHdc(dc); }
            }
            string path = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-" + name + ".png");
            bitmap.Save(path, ImageFormat.Png);
            Log("PICTURE", $"{path} ({bounds.Width}x{bounds.Height})");
        }
        catch (Exception ex) { HarnessError("saving the picture " + name, ex); }
    }

    // What the caption tab's WPF side has: its size, its source window, and a picture of it rendered by WPF itself.
    private static void Describe(CaptionConsole console, ElementHost host, string name)
    {
        try
        {
            var source = Sw.PresentationSource.FromVisual(console) as Sw.Interop.HwndSource;
            Log("CAPTIONTAB", $"NOTE the tab's WPF side: loaded={console.IsLoaded} visible={console.IsVisible} size={console.ActualWidth:0}x{console.ActualHeight:0} " +
                $"host={host.Width}x{host.Height} handle={host.IsHandleCreated} source={(source == null ? "none" : $"{source.Handle} root {(source.RootVisual as Sw.FrameworkElement)?.ActualWidth:0}x{(source.RootVisual as Sw.FrameworkElement)?.ActualHeight:0}")}");
            if (source != null)
            {
                Axicultus.Interop.DesktopWindows.GetWindowRect(source.Handle, out var at);
                Log("CAPTIONTAB", $"NOTE the tab's window: visible={Native.IsWindowVisible(source.Handle)} at {at}; the strip's: " +
                    $"{(Sw.PresentationSource.FromVisual(console.Strip) is Sw.Interop.HwndSource strip ? Native.IsWindowVisible(strip.Handle).ToString() : "none")}");
                // what the screen shows there (the form is in front while the run goes: the user's hands are off)
                var area = host.RectangleToScreen(host.ClientRectangle);
                using var shot = new Bitmap(area.Width, area.Height);
                using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
                string screenPath = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-" + name + "-screen.png");
                shot.Save(screenPath, ImageFormat.Png);
                Log("PICTURE", screenPath);
            }
            if (console.ActualWidth < 1 || console.ActualHeight < 1) return;
            var dpi = Sw.Media.VisualTreeHelper.GetDpi(console);
            var bitmap = new Sw.Media.Imaging.RenderTargetBitmap((int)(console.ActualWidth * dpi.DpiScaleX), (int)(console.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, Sw.Media.PixelFormats.Pbgra32);
            bitmap.Render(console);
            var encoder = new Sw.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(Sw.Media.Imaging.BitmapFrame.Create(bitmap));
            string path = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-" + name + "-wpf.png");
            using (var file = File.Create(path)) encoder.Save(file);
            Log("PICTURE", path);
        }
        catch (Exception ex) { HarnessError("describing the caption tab", ex); }
    }

    private static object? Call(object owner, string name, params object[] args) =>
        owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, args.Select(a => a.GetType()).ToArray(), null)!
            .Invoke(owner, args);

    private static string Trim(string? text, int length = 40)
    {
        string one = (text ?? "").Replace("\r", "").Replace("\n", "/");
        return one.Length > length ? one[..length] + "…" : one;
    }

    private static string Squeeze(string? text) => Regex.Replace(text ?? "", @"\s+", "");

    // A click on a button of the tab, as the mouse makes it (its automation peer's Invoke raises Click).
    private static void Click(Sw.Controls.Button button) =>
        ((Sw.Automation.Provider.IInvokeProvider)new Sw.Automation.Peers.ButtonAutomationPeer(button)).Invoke();

    // A key as the keyboard sends it to the element: its preview through the tab, then the key itself if not handled.
    private static bool Press(Sw.UIElement at, SwInput.Key key)
    {
        var source = Sw.PresentationSource.FromVisual(at);
        var down = new SwInput.KeyEventArgs(SwInput.Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = SwInput.Keyboard.PreviewKeyDownEvent };
        at.RaiseEvent(down);
        if (!down.Handled) at.RaiseEvent(new SwInput.KeyEventArgs(SwInput.Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = SwInput.Keyboard.KeyDownEvent });
        return down.Handled;
    }

    private static CaptionConsole? _openedConsole; // the last tab seen (AfterClose checks it ended)

    // a076: SplitContainer's own layout (FixedPanel None) puts a splitter set at d back at floor(H / (H / d)) in doubles,
    // one pixel less at some heights (746 at the column's 983 px; main's 1099 px gives 746). It does not ratchet: the next
    // layout gives the same value. Which of them the live list matched, or null. a077: the column is taller with the slides
    // row off, so each height it was laid out at counts.
    private static readonly HashSet<int> LiveColumnHeights = [];
    private static string? SameLiveList(int start, int now) =>
        now == start ? "the start's value"
        : LiveColumnHeights.Where(height => height > 0 && now == (int)Math.Floor(height / ((double)height / start)))
            .Select(height => $"SplitContainer's layout rounding at {height} px").FirstOrDefault();

    // a076: a picture with content: at least 0.5 % of its pixels away from its most common colour (channels in steps of 16,
    // for JPEG noise). The strip's black back, a solid fill and an empty picture fail (StripPictureCheckFailsUniform).
    internal static bool HasContent(Bitmap picture, out string how)
    {
        var counts = new Dictionary<int, int>();
        for (int y = 0; y < picture.Height; y++)
            for (int x = 0; x < picture.Width; x++)
            {
                Color c = picture.GetPixel(x, y);
                int q = (c.R >> 4) << 8 | (c.G >> 4) << 4 | c.B >> 4;
                counts[q] = counts.GetValueOrDefault(q) + 1;
            }
        int total = picture.Width * picture.Height;
        var top = counts.Count == 0 ? default : counts.MaxBy(p => p.Value);
        double other = total == 0 ? 0 : 1 - (double)top.Value / total;
        how = $"{picture.Width}x{picture.Height}, most common #{top.Key:x3} on {100 * (1 - other):0.0} %";
        return other >= 0.005;
    }

    // The check itself first: a solid black (the strip's back) and a solid fill must fail it.
    private static void StripPictureCheckFailsUniform()
    {
        using var black = new Bitmap(220, 124);
        using var fill = new Bitmap(220, 124);
        using (var g = Graphics.FromImage(black)) g.Clear(Color.Black);
        using (var g = Graphics.FromImage(fill)) g.Clear(Color.FromArgb(31, 78, 121));
        bool blackFails = !HasContent(black, out string blackHow), fillFails = !HasContent(fill, out string fillHow);
        Check(blackFails && fillFails,
            $"a076: the strip picture check fails a solid black ({blackHow}) and a solid fill ({fillHow})");
    }

    private static void Stage(string name)
    {
        Step(name);
        if (Gf.Show.Running) Check(false, $"the show runs at the stage '{name}'");
    }

    private static async Task CaptionTabPhase(FrmMain form)
    {
        Stage("captiontab");
        var list = Field<ListView>(form, "WorshipListItems")!;
        var outputColumn = Field<SplitContainer>(form, "splitContainerOutput")!;
        void Lyrics(string at) => Note($"a076 live list {outputColumn.SplitterDistance} of {outputColumn.Height} (shown {outputColumn.Visible}) at {at}"); // (where the splitter moves)
        var previewColumn = Field<SplitContainer>(form, "splitContainerPreview")!;
        var outputPanel = Field<SplitContainer>(form, "splitContainer2")!.Panel2;
        var sessions = Field<ComboBox>(form, "SessionList")!;
        if (!await Until(() => form.CaptionTab != null, 15_000)) { Check(false, "the caption tab was made within 15 s of the form being shown"); return; }
        var stripHost = Field<ElementHost>(form, "_captionStripHost")!;
        var tabHost = Field<ElementHost>(form, "_captionTabHost")!;
        var session = Field<CaptionSession>(form, "_captionSession")!;
        var server = Field<CaptionBroadcastServer>(form, "_captionServer")!;
        var obs = Field<ObsOperator>(form, "_captionObs")!;
        var host = form.CaptionHost!;
        var menu = Field<ToolStripItem[]>(form, "_captionMenu")!;
        var tabItem = (ToolStripMenuItem)menu[1];
        var onAirItem = (ToolStripMenuItem)menu[2];
        CaptionConsole console = form.CaptionTab!;
        _openedConsole = console;
        string State() => $"tab={form.CaptionTabShown} tabHost={tabHost.Visible} outputColumn={outputColumn.Visible} preview={previewColumn.Visible} " +
            $"tabVisible={form.CaptionTab?.IsVisible} show={Gf.Show.Running} live={host.Live.Current.State} output='{Trim(Gf.OutputItem.Title, 30)}' [{Gf.OutputItem.Type}] " +
            $"slide={Gf.OutputItem.CurSlide}/{Gf.OutputItem.TotalSlides} hostText='{Trim(host.OutputText)}' pages={host.OutputPages.Count} " +
            $"caption='{Trim(session.ReadyText)}' onAir={session.Visible} public='{Trim(session.PublicText)}' following={session.Following} " +
            $"deck={Path.GetFileName(session.Deck?.Path ?? "")} status='{Trim(form.CaptionTab?.Status.Text, 60)}'";
        // the steps of the tab shown now (another worship list makes a new tab)
        IReadOnlyList<CaptionStep> Steps() => ((CaptionConsoleViewModel)form.CaptionTab!.DataContext).Steps;
        int Index(Func<string, bool> id, int skip = -1) => Enumerable.Range(0, list.Items.Count).FirstOrDefault(i => i != skip && id(list.Items[i].SubItems[1].Text), -1);
        // A pick of a row, as the mouse makes it: the row selected, then the worship list's MouseUp (its handlers: the app's
        // WorshipList_MouseUp loads the row into the preview, then the caption tab's notes the pick).
        long Pick(int index)
        {
            list.SelectedItems.Clear();
            list.Items[index].Selected = true;
            list.Items[index].Focused = true;
            var bounds = list.Items[index].Bounds;
            var watch = Stopwatch.StartNew();
            typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(list, [new MouseEventArgs(MouseButtons.Left, 1, bounds.X + 4, bounds.Y + 2, 0)]);
            return watch.ElapsedMilliseconds;
        }
        string RowId(int index) => list.Items[index].SubItems[1].Text;
        bool InOutput(int index) => Gf.OutputItem.CurItemNo == index + 1 && Gf.OutputItem.Type + Gf.OutputItem.ItemID == RowId(index);
        var events = new List<string>();
        var clock = Stopwatch.StartNew();
        host.Changed += (_, change) => events.Add($"{clock.ElapsedMilliseconds} host {change}");
        void Watch(CaptionConsole tab) => tab.Ended += planChanged => events.Add($"{clock.ElapsedMilliseconds} tab ended (plan changed {planChanged})");
        Watch(console);
        // The show must never run: checked at every stage, and sampled every 100 ms through the phase (a047 design 2g.10).
        string? showSeen = null;
        var showWatch = new System.Windows.Forms.Timer { Interval = 100 };
        showWatch.Tick += (_, _) => { if (Gf.Show.Running && showSeen == null) showSeen = $"{clock.ElapsedMilliseconds} ms ({_ctx})"; };
        showWatch.Start();
        var picks = Field<WorshipListPicks>(form, "_captionPicks")!;
        try
        {
            // ---- the start ----
            Stage("captiontab start");
            await Settle(1000);
            Check(stripHost.Visible && stripHost.Height > 0 && stripHost.Parent == outputPanel && !tabHost.Visible && outputColumn.Visible
                    && console.Strip.LiveTab.IsChecked == true && !session.Visible,
                $"the strip is over the output column from the start (height {stripHost.Height}), the live tab shown, the caption hidden: " + State());
            Note($"the output column right after start: item '{Gf.OutputItem.Title}' [{Gf.OutputItem.Type}] slide {Gf.OutputItem.CurSlide}/{Gf.OutputItem.TotalSlides}, " +
                $"host item {host.OutputItem?.Id ?? "none"}, text '{Trim(host.OutputText)}', {host.OutputPages.Count} page(s), live {host.Live.Current.State}, " +
                $"preview '{Gf.PreviewItem.Title}' [{Gf.PreviewItem.Type}], picked {host.Picked?.Id ?? "none"}");
            Check(console.ToCamera.Visibility == Sw.Visibility.Visible,
                "the destination \"camera\" is offered (a047 Phase 2b)");
            Check(tabItem.ShortcutKeys == Keys.F2 && onAirItem.ShortcutKeys == Keys.F6 && tabItem.OwnerItem == Field<ToolStripMenuItem>(form, "Menu_MainOutput"),
                $"Output menu: '{tabItem.Text}' F2 and '{onAirItem.Text}' F6");
            var shortcuts = new Dictionary<string, Keys> { ["Menu_ClearScreen"] = Keys.F3, ["Menu_RestartCurrentItem"] = Keys.F5, ["Menu_BlackScreen"] = Keys.F9,
                ["Menu_GoLiveWithPreview"] = Keys.F11, ["Menu_StartShow"] = Keys.F12 };
            Check(shortcuts.All(pair => Field<ToolStripMenuItem>(form, pair.Key)!.ShortcutKeys == pair.Value),
                "the existing menu keys are as before: " + string.Join(", ", shortcuts.Select(pair => $"{pair.Key}={Field<ToolStripMenuItem>(form, pair.Key)!.ShortcutKeys}")));
            Picture(form, "start");
            // a052: the ATEM camera buttons, not used in the copy (no atem.json): a081: the row on the strip's line right of the
            // tabs (its own host 0 high), the output column right under the strip, its four cameras off, only its settings button on. Nothing here presses one or opens the settings.
            {
                var atemHost = Field<ElementHost>(form, "_atemHost");
                var row = Field<AtemCameraSwitch>(form, "_atem")?.Row;
                Sw.Controls.Button? Part(string name) => row == null ? null : Field<Sw.Controls.Button>(row, name);
                var cameras = Enumerable.Range(1, 4).Select(n => Part("Camera" + n)).ToList();
                var strip = Field<CaptionConsole>(form, "_captionConsole")!.Strip;
                Sw.Point rowAt = row?.TranslatePoint(new Sw.Point(0, 0), strip) ?? default, tabAt = strip.CaptionTab.TranslatePoint(new Sw.Point(0, 0), strip);
                bool onLine = row != null && ReferenceEquals(strip.Atem, row) && rowAt.X >= tabAt.X + strip.CaptionTab.ActualWidth
                    && rowAt.Y < tabAt.Y + strip.CaptionTab.ActualHeight && rowAt.Y + row.ActualHeight <= strip.ActualHeight + .5;
                Check(onLine && atemHost is { Height: 0 } && outputColumn.Top == stripHost.Bottom
                        && cameras.All(camera => camera is { IsEnabled: false }) && Part("SettingsButton") is { IsEnabled: true }
                        && !File.Exists(Path.Combine(CaptionStorage.Folder(), AtemSettings.FileName)),
                    $"the ATEM camera row is on the strip's line right of the tabs ({onLine}: strip {stripHost.Top}-{stripHost.Bottom} px, tabs to {tabAt.X + strip.CaptionTab.ActualWidth:0.#}, row at {rowAt.X:0.#},{rowAt.Y:0.#} DIP; its own host {atemHost?.Height} px high; " +
                    $"{row?.ActualWidth:0.#}x{row?.ActualHeight:0.#} DIP; output column from {outputColumn.Top}), cameras '{string.Join("|", cameras.Select(c => c?.Content))}' " +
                    $"all off, settings on, no atem.json in the copy: '{(row == null ? "" : Field<Sw.Shapes.Ellipse>(row, "StatusDot")?.ToolTip)}'");
                Picture(form, "atem");
                if (row != null)
                {
                    await AtemWidthPictures(row, "default");
                }
            }
            int[] splitsAtStart = [.. SplitContainers(form).Select(s => s.SplitterDistance)];
            Lyrics("start");
            LiveColumnHeights.Add(outputColumn.Height);
            Check(splitsAtStart.SequenceEqual(_splittersBefore), "the splitters at the start, with the strip in, are the saved ones: " +
                string.Join(", ", Splitters.Select((name, i) => $"{name} saved {_splittersBefore[i]}, now {splitsAtStart[i]}")));

            // ---- F2 ----
            await A077SlidesRowOn(form); // a077: off at first; on for the a076 checks below
            Stage("captiontab F2");
            string outputAtStart = Gf.OutputItem.Type + Gf.OutputItem.ItemID;
            var nextStrip = Field<Panel>(form, "_nextStrip")!;
            var nextThumb = Field<PictureBox>(form, "_nextThumb")!;
            var nextSlides = Field<FlowLayoutPanel>(form, "_nextSlides")!;
            var nextGrip = Field<Panel>(form, "_nextSlidesGrip")!;
            // a076: under the whole output column from the bottom: the next strip, the next item's slides, their grip.
            bool SlidesOverStrip() => StripInPlace(form)
                && nextSlides.Visible && nextSlides.Parent == outputPanel && nextSlides.Bottom == (nextStrip.Parent == outputPanel ? nextStrip.Top : outputPanel.ClientSize.Height)
                && nextGrip.Visible && nextGrip.Parent == outputPanel && nextGrip.Bottom == nextSlides.Top;
            string Rows() => $"grip {nextGrip.Visible} {nextGrip.Top}-{nextGrip.Bottom}, slides {nextSlides.Visible} {nextSlides.Top}-{nextSlides.Bottom}, " +
                $"strip {nextStrip.Visible} {nextStrip.Top}-{nextStrip.Bottom} of {outputPanel.ClientSize.Height}, tab ends {tabHost.Bottom}, strip picture {nextThumb.Visible} " +
                $"({(nextThumb.Image is Bitmap shown ? (HasContent(shown, out string how) ? "content " : "NO content ") + how : "none")}, key '{Field<string>(form, "_nextKey")}', " +
                $"preview {Gf.PreviewItem.Type}{Gf.PreviewItem.ItemID} slide {Gf.PreviewItem.CurSlide})";
            // a076 (operator 2026-12-10): the strip's picture always shows, on both tabs and with the slides: the preview slide's
            // picture (as the slides row draws it, not the hidden live picture), with content (not one colour: ss9 showed the
            // strip's black back); none while the preview is empty.
            bool StripPicture() => nextThumb.Visible && (Gf.PreviewItem.ItemID == ""
                || nextThumb.Image is Bitmap picture && HasContent(picture, out _)
                    && Field<string>(form, "_nextKey")?.StartsWith($"{Gf.PreviewItem.Type}{Gf.PreviewItem.ItemID}|{Gf.PreviewItem.CurSlide}|") == true);
            StripPictureCheckFailsUniform();
            // The strip whole: its buttons and picture in it, the buttons as wide as their text.
            var nextSendButton = Field<Button>(form, "_nextSend")!;
            var previousSendButton = Field<Button>(form, "_previousSend")!;
            Rectangle OnScreenOf(Control c) => c.RectangleToScreen(c.ClientRectangle);
            string StripClipped() => string.Join("; ", new Control[] { nextSendButton, previousSendButton, nextThumb }
                .Where(c => !c.Visible || !OnScreenOf(nextStrip).Contains(OnScreenOf(c)) || c is Button b && b.Width < TextRenderer.MeasureText(b.Text, b.Font).Width)
                .Select(c => $"{c.Name} {OnScreenOf(c)} in strip {OnScreenOf(nextStrip)}"));
            tabItem.PerformClick(); // (the menu item's handler: whether the key F2 reaches it from the WPF tab is a person's check)
            Lyrics("F2 clicked");
            await Settle(1500);
            Lyrics("F2 settled");
            await Until(StripPicture, 5000); // (taken on the 600 ms tick once the slide is drawn)
            Check(form.CaptionTabShown && tabHost.Visible && !outputColumn.Visible && !previewColumn.Visible && console.IsVisible && console.ScreenMode.IsChecked == true
                    && Gf.OutputItem.Type + Gf.OutputItem.ItemID == outputAtStart,
                $"the F2 menu item's handler (Output › 카메라 하단 자막, called, not the key) shows the caption tab in the output column, no preview column (a073), " +
                $"following the screen, and puts nothing in the output column (before '{outputAtStart}', now '{Gf.OutputItem.Type}{Gf.OutputItem.ItemID}'): " + State());
            // a076 (a073 D3): under the caption tab as on the live tab: the next item's slides and their grip over the next
            // strip at the foot of the output column; the strip's picture shown (the operator's choice).
            Check(SlidesOverStrip() && tabHost.Bottom <= nextGrip.Top && StripPicture(),
                "a076: the next item's slides and their grip lie under the caption tab, over the next strip, with the strip's picture of the preview item: " + Rows());
            Picture(form, "f2");
            Describe(console, tabHost, "f2");
            Check(Sw.PresentationSource.FromVisual(console) is Sw.Interop.HwndSource tabWindow && Native.IsWindowVisible(tabWindow.Handle),
                "the caption tab's own window is shown with it (else the tab is blank on the screen)");
            bool serverUp = await Until(() => server.Address != CaptionBroadcastServer.Url, 5000);
            Check(serverUp && !server.Address.Contains(":17948"), $"the caption server, started when the tab is seen, is on its own port: {server.Address}");
            Check(obs.Connection == null, $"OBS is not connected (no obs.json in the copy): {console.ObsChip.Text} ({console.ObsChip.Detail.ReplaceLineEndings(" / ")})");
            tabItem.PerformClick();
            Lyrics("live again");
            await Settle(800);
            Lyrics("live settled");
            await Until(StripPicture, 5000);
            Check(!form.CaptionTabShown && !tabHost.Visible && outputColumn.Visible && !console.IsVisible && SlidesOverStrip() && outputColumn.Bottom <= nextGrip.Top && StripPicture(),
                $"the F2 menu item's handler again shows the live tab, the slides in the same place, the next strip with its picture ({Rows()}): " + State());
            tabItem.PerformClick();
            Lyrics("caption again");
            await Settle(800);
            Lyrics("caption settled");
            Check(form.CaptionTabShown && tabHost.Visible && !outputColumn.Visible, "and once more the caption tab: " + State());

            // ---- showing the tab never reloads the preview: a row picked on the live tab, then a song opened in the
            // preview, then the caption tab shown: nothing is sent, the preview keeps the song ----
            Stage("captiontab preview kept");
            {
                var songs = Field<ListView>(form, "SongsList")!;
                int row = Enumerable.Range(0, list.Items.Count).FirstOrDefault(i => RowId(i) is { Length: > 0 } id && id[0] is 'T' or 'D' && !InOutput(i), -1);
                string failedText = CaptionText.Format("CaptionConsole", "SendPickedFailed", "").Split('·')[0].Trim();
                if (songs.Items.Count == 0 || row < 0) Note($"no song in the songs list ({songs.Items.Count}) or no text row: the kept preview is not checked");
                else
                {
                    tabItem.PerformClick(); // the live tab
                    await Settle(800);
                    Lyrics("preview kept: live tab");
                    Pick(row);
                    await Settle(SystemInformation.DoubleClickTime + 600);
                    Lyrics("row picked");
                    bool pickedInPreview = Gf.PreviewItem.Type + Gf.PreviewItem.ItemID == RowId(row);
                    songs.SelectedItems.Clear();
                    songs.Items[0].Selected = true;
                    Call(form, "SongsListIndexChanged"); // the songs list's click (SongsList_MouseUp, left)
                    await Settle(800);
                    Lyrics("song opened");
                    string song = Gf.PreviewItem.Type + Gf.PreviewItem.ItemID, output = Gf.OutputItem.Type + Gf.OutputItem.ItemID;
                    long logAt = AppLogLength();
                    tabItem.PerformClick(); // the caption tab, with the picked row not in the preview
                    await Settle(2000);
                    Lyrics("caption tab with the song");
                    string logged = AppLogSince(logAt);
                    Check(pickedInPreview && Gf.PreviewItem.Source == Axicultus.Module.ItemSource.SongsList && Gf.PreviewItem.Type + Gf.PreviewItem.ItemID == song
                            && Gf.OutputItem.Type + Gf.OutputItem.ItemID == output && host.Picked?.Id == RowId(row) && !host.CanSendPicked
                            && !console.Status.Text.Contains(failedText) && !logged.Contains("send picked row"),
                        $"row {row + 1} picked on the live tab (in the preview then: {pickedInPreview}), a song opened in the preview ('{Trim(song, 30)}'), the caption tab " +
                        $"shown: the preview keeps the song, the row is not sent and no error is told or logged (log: '{Trim(logged, 80)}'): " + State());

                    // a076: the song's slides under the caption tab as on the live tab, all drawn; a click on a thumbnail picks
                    // the preview slide only (nothing sent; the caption tab's keyboard, pick, step and caption kept, a047's
                    // row-pick send not run); a double click too; one row and two.
                    Stage("captiontab next slides");
                    {
                        ImageCanvas[] Canvases() => [.. nextSlides.Controls.OfType<ImageCanvas>()];
                        bool filled = await NextSlidesFilled(form, 60_000);
                        Lyrics("slides filled");
                        await Settle(300);
                        int count = Gf.PreviewItem.TotalSlides;
                        bool drawn = filled && count >= 2 && Canvases().Length == count
                            && Canvases().All(c => c.Visible && c.FileName.Contains("~NextSlide") && !c.FileName.Contains("Blank"));
                        GalleryShot(form, "FrmMain-a076-captiontab", "a076: the caption tab with the preview item's slides over the next strip, as on the live tab");
                        bool songPicture = Gf.PreviewItem.ItemID != "" && await Until(StripPicture, 5000);
                        Check(form.CaptionTabShown && SlidesOverStrip() && tabHost.Bottom <= nextGrip.Top && songPicture && drawn,
                            $"a076: under the caption tab the preview song's {Canvases().Length} thumbnails for its {count} slides are all drawn ({filled}, " +
                            $"{form.NextSlidesFillTime?.TotalMilliseconds:0} ms) over the next strip, the strip's picture the song's ({songPicture}): " + Rows());
                        if (drawn)
                        {
                            var tabSteps = (CaptionConsoleViewModel)console.DataContext;
                            string Kept() => $"{Gf.OutputItem.CurItemNo}:{Gf.OutputItem.Type}{Gf.OutputItem.ItemID}:{Gf.OutputItem.CurSlide}|{Gf.Show.Running}|{session.Visible}|" +
                                $"{session.ReadyText}|{session.PublicText}|{host.Picked?.Id}|{tabSteps.CurrentStep?.Text}|{tabHost.ContainsFocus}|{SwInput.Keyboard.FocusedElement?.GetHashCode()}";
                            string before = Kept();
                            long slidesLogAt = AppLogLength();
                            int target = Gf.PreviewItem.CurSlide == Math.Min(3, count) ? 1 : Math.Min(3, count);
                            var canvas = Canvases()[target - 1];
                            Mouse(canvas, "OnMouseUp", 1, canvas.Width / 2, canvas.Height / 2);
                            await Settle(SystemInformation.DoubleClickTime + 300);
                            bool picked = Gf.PreviewItem.CurSlide == target && Canvases().Count(c => c.IsDrawnSelected) == 1 && canvas.IsDrawnSelected;
                            string after = Kept();
                            int doubled = target == 1 ? 2 : target - 1;
                            var otherCanvas = Canvases()[doubled - 1];
                            typeof(Control).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(otherCanvas, [EventArgs.Empty]);
                            await Settle(SystemInformation.DoubleClickTime + 300);
                            bool doublePicked = Gf.PreviewItem.CurSlide == doubled && otherCanvas.IsDrawnSelected;
                            string slidesLogged = AppLogSince(slidesLogAt);
                            Check(picked && doublePicked && after == before && Kept() == before && !canvas.Focused && !otherCanvas.Focused && !slidesLogged.Contains("send picked row"),
                                $"a076: under the caption tab a click on thumbnail {target} picks preview slide {target} ({picked}), a double click on {doubled} picks it ({doublePicked}); " +
                                $"nothing else changes (before '{Trim(before, 120)}', after '{Trim(Kept(), 120)}'): the output, the caption, the pick, the step and the keyboard " +
                                $"(thumbnail focused: {canvas.Focused || otherCanvas.Focused}); no row-pick send logged ('{Trim(slidesLogged, 80)}'): " + State());
                            int tabHeight = tabHost.Height;
                            // (put back below to the start's value: the close check compares the splitters with the start. The slides'
                            // rows changing before this stage must have left the live list as it was: KeepingOutputSplit)
                            int lyricsBefore = _splittersBefore[2], lyricsNow = outputColumn.SplitterDistance;
                            bool leftBefore = Field<bool>(form, "_fitOutputWhenShown");
                            form.SetNextSlideRows(2);
                            await Settle(600);
                            await Until(StripPicture, 3000);
                            bool two = form.NextSlideRows == 2 && nextSlides.WrapContents && tabHost.Height < tabHeight && SlidesOverStrip() && tabHost.Bottom <= nextGrip.Top
                                && outputColumn.Bounds == tabHost.Bounds && StripPicture();
                            string clippedTwo = StripClipped();
                            GalleryShot(form, "FrmMain-a076-captiontab-two-rows", "a076: the caption tab with the next item's slides in two rows");
                            string twoRows = Rows();
                            form.SetNextSlideRows(1);
                            await Settle(600);
                            await Until(StripPicture, 3000);
                            bool one = form.NextSlideRows == 1 && !nextSlides.WrapContents && tabHost.Height == tabHeight && SlidesOverStrip() && outputColumn.Bounds == tabHost.Bounds
                                && StripPicture();
                            string clippedOne = StripClipped();
                            Check(two && one && Kept() == before && clippedTwo.Length == 0 && clippedOne.Length == 0,
                                $"a076: under the caption tab the slides go to two rows (the tab {tabHeight} -> shorter: {two}; {twoRows}) and back to one ({one}: tab {tabHost.Height}), " +
                                $"the strip whole with its picture at both (two '{clippedTwo}', one '{clippedOne}'), " +
                                $"the hidden output column keeping the tab's bounds, nothing else changed: " + State());
                            // a076: the fit asked for behind the caption tab waits for the live tab, which then gets one fit.
                            var holder = Field<Control>(form, "OutputHolder")!;
                            var outputBottom = Field<Control>(form, "panelOutputBottom")!;
                            bool pending = Field<bool>(form, "_fitOutputWhenShown");
                            // closed now (the form state saved), the live tab's fit is what is saved
                            form.GetType().GetMethod("SaveFormStateToRegistry", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
                            int savedFit = RegUtil.GetRegValue("settings", "outputLyricsHeightRatio", -1);
                            bool savedHidden = !outputColumn.Visible && Field<bool>(form, "_fitOutputWhenShown"); // (nothing shown, the fit still left for the live tab)
                            outputColumn.SplitterDistance = lyricsBefore;
                            form.SetNextSlideRows(2);
                            await Settle(600);
                            form.SetNextSlideRows(1);
                            await Settle(600);
                            pending &= Field<bool>(form, "_fitOutputWhenShown");
                            tabItem.PerformClick(); // the live tab
                            await Settle(600);
                            bool done = !Field<bool>(form, "_fitOutputWhenShown");
                            bool fitted = holder.Width >= outputBottom.Width * 18 / 20 - 2
                                || outputColumn.SplitterDistance <= Math.Max(outputColumn.Panel1MinSize, form.LogicalToDeviceUnits(180)) + 1;
                            int deferredFit = outputColumn.SplitterDistance;
                            string liveFit = $"picture {holder.Width} of {outputBottom.Width}, lyrics {deferredFit}";
                            // the same row change made on the live tab (as before a076): the same fit, so the same saved splitter
                            outputColumn.SplitterDistance = lyricsBefore;
                            form.SetNextSlideRows(2);
                            await Settle(600);
                            form.SetNextSlideRows(1);
                            await Settle(600);
                            int liveTabFit = outputColumn.SplitterDistance;
                            tabItem.PerformClick(); // the caption tab again
                            await Settle(600);
                            outputColumn.SplitterDistance = lyricsBefore;
                            Check(pending && done && fitted && liveTabFit == deferredFit && savedFit == deferredFit && savedHidden && SameLiveList(lyricsBefore, lyricsNow) != null && form.CaptionTabShown,
                                $"a076: the rows changed under the caption tab leave the hidden column's fit pending ({pending}); the live tab clears it ({done}) " +
                                $"and shows the picture fitted ({fitted}: {liveFit}), the fit the same row change on the live tab gives (lyrics {liveTabFit}) " +
                                $"and the fit saved by a close under the caption tab ({savedFit}; nothing shown for it, the fit still left: {savedHidden}); " +
                                $"the splitter put back to the start's {lyricsBefore} (at this stage {lyricsNow}: {SameLiveList(lyricsBefore, lyricsNow) ?? "neither the start's value nor the layout's rounding"}, a fit already left: {leftBefore}); back under the caption tab: " + State());
                        }
                    }
                    // the operator's next pick goes as before: the app's own click loads it into the preview, the tab sends it
                    int next = Enumerable.Range(0, list.Items.Count).FirstOrDefault(i => i != row && RowId(i) is { Length: > 0 } id && id[0] is 'T' or 'D' && !InOutput(i), -1);
                    list.Focus();
                    if (next >= 0) Pick(next);
                    bool sent = next >= 0 && await Until(() => InOutput(next), 6000);
                    await Settle(300);
                    Check(sent && Gf.PreviewItem.Type + Gf.PreviewItem.ItemID == RowId(next) && list.Focused,
                        $"then a pick of row {next + 1}: its own click loaded it into the preview, the tab sent it from there, and the keyboard stays " +
                        $"in the worship list (focused {list.Focused}) for the next pick: " + State());
                }
            }

            // ---- a picked text row ----
            Stage("captiontab pick");
            int text = -1;
            foreach (int index in Enumerable.Range(0, list.Items.Count).Where(i => RowId(i) is { Length: > 0 } id && id[0] is 'T' or 'D' && !InOutput(i)))
            {
                long ms = Pick(index);
                bool sent = await Until(() => InOutput(index) && host.OutputPages.Count > 0, 6000);
                await Settle(600);
                Note($"picked row {index + 1} '{Trim(list.Items[index].Text, 30)}' ({RowId(index)[..1]}): its load {ms} ms; in the output column {sent}; {host.OutputPages.Count} page(s)");
                if (sent && host.OutputPages.Count >= 3) { text = index; break; }
            }
            if (text < 0) { Check(false, "no text row of three pages or more in the worship list: " + State()); return; }
            Check(InOutput(text) && !Gf.Show.Running && !session.Visible && session.PublicText.Length == 0 && host.OutputText.Length > 0
                    && session.ReadyText == host.OutputText && Gf.OutputItem.TotalSlides == host.OutputPages.Count,
                "a picked text row goes to the output column and its caption is ready (its first page), nothing goes out: " + State());
            Picture(form, "pick");

            // ---- what is no pick (a047 design 2g.4, 2g.5) ----
            Stage("captiontab no picks");
            {
                void Raise(string name, EventArgs args) => typeof(Control).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [args]);
                string Out() => Gf.OutputItem.Type + Gf.OutputItem.ItemID;
                int wait = SystemInformation.DoubleClickTime + 900;
                int otherRow = Index(id => id.StartsWith('T') || id.StartsWith('D'), text);
                string before = Out();
                // a right click on another row: the app selects it and opens the row menu
                var bounds = list.Items[otherRow].Bounds;
                Raise("OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, bounds.X + 4, bounds.Y + 2, 0));
                Field<ContextMenuStrip>(form, "CMenuWorship")?.Close();
                await Settle(wait);
                Check(Out() == before && host.Picked?.Id != RowId(otherRow), $"a right click on row {otherRow + 1} is no pick: the output column keeps '{Trim(before, 30)}': " + State());
                // Tab into the list (its key up only) and a key that leaves the selection where it is (Right in the details view)
                Raise("OnKeyUp", new KeyEventArgs(Keys.Tab));
                Raise("OnKeyDown", new KeyEventArgs(Keys.Right));
                Raise("OnKeyUp", new KeyEventArgs(Keys.Right));
                await Settle(wait);
                Check(Out() == before && host.Picked?.Id != RowId(otherRow), "Tab into the list and a key that did not move the selection are no pick: " + State());
                // a double-click (its event is not raised here: the app's handler goes live; the pick watcher's is called)
                Raise("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, bounds.X + 4, bounds.Y + 2, 0));
                picks.DoubleClicked();
                Raise("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 2, bounds.X + 4, bounds.Y + 2, 0));
                await Settle(wait);
                Check(Out() == before && host.Picked?.Id != RowId(otherRow), "a double-click is not told as a pick (the watcher's double-click handler called; the app's goes live): " + State());
                // a key that moved the selection is one, at once
                Raise("OnKeyDown", new KeyEventArgs(Keys.Down));
                list.SelectedItems.Clear();
                list.Items[text].Selected = true;
                list.Items[text].Focused = true;
                Raise("OnKeyUp", new KeyEventArgs(Keys.Down));
                Check(await Until(() => host.Picked?.Id == RowId(text), 1000) && Out() == before,
                    "a key that moved the selection is a pick (the row already in the output column: nothing sent again): " + State());
            }

            // ---- F6 ----
            Stage("captiontab F6");
            onAirItem.PerformClick(); // (the menu item's handler, not the key)
            await Settle(800);
            Check(session.Visible && session.PublicText.Length > 0 && session.PublicText == host.OutputText,
                "the F6 menu item's handler (called, not the key) puts the caption on air, the output's text: " + State());

            // ---- page steps ----
            Stage("captiontab steps");
            var editor = (CaptionConsoleViewModel)console.DataContext;
            Check(editor.Steps.Count == host.OutputPages.Count && editor.CurrentStep == editor.Steps[0], $"the steps are the output's {host.OutputPages.Count} pages, the first current");
            Check(editor.Steps.Select(step => step.Text).SequenceEqual(host.OutputPages.Select(page => Regex.Replace(page.Text, @"\s+", " ").Trim())),
                $"a054: each step's card has its page's whole text in one paragraph; the first: '{Trim(editor.Steps[0].Text, 60)}'");
            Note($"a054: pages of several lines in this item: {host.OutputPages.Count(page => page.Text.Split('\n').Count(line => line.Trim().Length > 0) > 1)} of {host.OutputPages.Count}");
            console.StepStrip.SelectedItem = editor.Steps[2]; // a step picked (a click on it)
            bool turned = await Until(() => Gf.OutputItem.CurSlide == 3 && session.PublicText == host.OutputPages[2].Text, 3000);
            Check(turned && editor.CurrentStep == editor.Steps[2], "a picked step turns the output column to that page and the caption follows: " + State());
            // a077: a text item's page turns whatever the scope ("caption only", the default, here)
            Click(console.PreviousButton);
            Check(await Until(() => Gf.OutputItem.CurSlide == 2 && session.PublicText == host.OutputPages[1].Text, 3000), "the tab's previous: one page back, the caption follows: " + State());
            Click(console.NextButton);
            Check(await Until(() => Gf.OutputItem.CurSlide == 3 && session.PublicText == host.OutputPages[2].Text, 3000), "the tab's next: one page on, the caption follows: " + State());
            await Settle(400); // (the preview draws the step)
            Picture(form, "steps");
            Describe(console, tabHost, "steps");
            await A077CaptionTab(form, console, session);

            // ---- one step per key press ----
            Stage("captiontab keys");
            Gf.Shortcuts.GlobalArrow = true; // (the flag only: this run installs no hook)
            try
            {
                console.ReleaseFocus();
                int before = Gf.OutputItem.CurSlide;
                bool handled = Press(console.Surface, SwInput.Key.Up);
                await Settle(500);
                Check(handled && Gf.OutputItem.CurSlide == before,
                    $"with the global arrow hook on, an arrow in the tab is the hook's: the tab does not step (slide {before} -> {Gf.OutputItem.CurSlide}): " + State());
            }
            finally { Gf.Shortcuts.GlobalArrow = false; }
            {
                int before = Gf.OutputItem.CurSlide;
                Press(console.Surface, SwInput.Key.Up);
                bool once = await Until(() => Gf.OutputItem.CurSlide == before - 1, 3000);
                await Settle(500);
                Check(once && Gf.OutputItem.CurSlide == before - 1, $"with the hook off the tab's arrow steps once (slide {before} -> {Gf.OutputItem.CurSlide}): " + State());
                // (Space is Next since a077: A077CaptionChecks)

                // 2g.3: with the keyboard in the tab's text box the arrow and media hooks leave the key to the typing; outside, they act
                var router = Field<GlobalShortcutRouter>(form, "_globalShortcuts")!;
                bool outside = router.TypingInCaptions();
                console.DirectMode.IsChecked = true;
                await Settle(300);
                tabHost.Focus();
                console.Draft.Focus();
                await Settle(300);
                bool typing = router.TypingInCaptions();
                var keyboard = SwInput.Keyboard.FocusedElement;
                console.ScreenMode.IsChecked = true;
                await Settle(300);
                console.ReleaseFocus();
                await Settle(300);
                Check(!outside && typing && !router.TypingInCaptions(),
                    $"the hooks' test of the keyboard: on the tab's surface not typing ({outside}), in its text box typing ({typing}, focus " +
                    $"{(keyboard as Sw.FrameworkElement)?.Name}), back on the surface not ({router.TypingInCaptions()})");
                if (!session.Visible) onAirItem.PerformClick(); // (on air again for the region checks)
                await Settle(500);
            }

            // ---- a052: the ATEM row and the keyboard, on the live tab with pages in the output column ----
            if (Field<AtemCameraSwitch>(form, "_atem")?.Row is { } keyboardRow)
            {
                tabItem.PerformClick(); // the live tab
                await Settle(800);
                await AtemKeyboardChecks(form, list, keyboardRow);
                tabItem.PerformClick(); // the caption tab again
                await Settle(800);
            }

            // ---- region display 0, 1, 2 (the default format's Def_Region) ----
            Stage("captiontab regions");
            int kept = Gf.ListFormat.ShowLyrics;
            string[] regionItems = ["Def_ShowRegion1", "Def_ShowRegion2", "Def_ShowRegionBoth"];
            // the default format's region chosen, as its drop-down's item click does (Def_Region_DropDownItemClicked)
            void Region(int mode) => form.GetType().GetMethod("Def_Region_DropDownItemClicked", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(form, [Field<ToolStripDropDownButton>(form, "Def_Region"), new ToolStripItemClickedEventArgs(Field<ToolStripMenuItem>(form, regionItems[mode]))]);
            try
            {
                foreach (int mode in new[] { 0, 1, 2 })
                {
                    Region(mode);
                    await Settle(1200);
                    int slide = Gf.OutputItem.CurSlide;
                    string one = Gf.GetSlideContents(Gf.OutputItem, slide, 0, form.Font, false), two = Gf.GetSlideContents(Gf.OutputItem, slide, 1, form.Font, false);
                    string expected = mode == 0 ? one : mode == 1 ? two : one + two;
                    Check(Gf.ListFormat.ShowLyrics == mode && Squeeze(host.OutputText) == Squeeze(expected) && host.OutputPages.Count == Gf.OutputItem.TotalSlides
                            && session.PublicText == host.OutputText,
                        $"region display {mode}: the caption is the screen's region text (region 1 '{Trim(one, 20)}', region 2 '{Trim(two, 20)}'), " +
                        $"pages {host.OutputPages.Count}/{Gf.OutputItem.TotalSlides}: " + State());
                }
            }
            finally
            {
                if (Gf.ListFormat.ShowLyrics != kept) Region(Math.Clamp(kept, 0, 2));
                await Settle(800);
            }
            onAirItem.PerformClick(); // the caption hidden again
            await Settle(500);
            Check(!session.Visible, "the F6 menu item's handler hides the caption: " + State());

            // ---- FocusOutputArea with the caption tab shown: the keyboard goes to the tab, not left in the worship list ----
            Stage("captiontab focus");
            {
                list.Focus();
                bool inList = list.Focused;
                form.CopyPreviewToOutput(); // the preview's "send to output" (its handlers call it), which ends in FocusOutputArea
                await Settle(500);
                Check(inList && tabHost.ContainsFocus && !list.ContainsFocus && form.CaptionTabShown,
                    $"the preview's send to output, the keyboard in the worship list before ({inList}): it ends in the caption tab (tab {tabHost.ContainsFocus}, " +
                    $"list {list.ContainsFocus}, focus {(SwInput.Keyboard.FocusedElement as Sw.FrameworkElement)?.Name ?? SwInput.Keyboard.FocusedElement?.GetType().Name}): " + State());
            }

            // ---- other kinds: the Bible, another text file ----
            Stage("captiontab kinds");
            foreach (char kind in new[] { 'B', 'T' })
            {
                int index = Index(id => id.StartsWith(kind), text);
                if (index < 0) { Note($"no {kind} row in the list"); continue; }
                Pick(index);
                bool sent = await Until(() => InOutput(index) && host.OutputText.Length > 0, 6000);
                await Settle(500);
                bool verse = kind != 'B' || Regex.IsMatch(host.OutputText, @"^(\d+:)?\d+ \S", RegexOptions.Multiline);
                Check(sent && session.ReadyText == host.OutputText && host.OutputPages.Count == Gf.OutputItem.TotalSlides && verse && !session.Visible,
                    $"a picked {kind} row ('{Trim(list.Items[index].Text, 30)}'): its caption is the output's text{(kind == 'B' ? ", a verse's number then a space" : "")}: " + State());
            }
            Note("no info screen (I), Word (W) or two-version Bible row in the copied worship list '01.주일예배': not checked");

            // ---- the 200 ms read's cost on the longest Bible passage the copy offers (design §5) ----
            Stage("captiontab read cost");
            {
                // every Bible row of every copied worship list: "B<n>;<db>;;<book>;<chapter>;<verse>;<to chapter>;<to verse>;"
                var passages = Directory.EnumerateFiles(Gf.Paths.WorshipDir, "*.json")
                    .SelectMany(file =>
                    {
                        try
                        {
                            var items = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))?["items"]?.AsArray() ?? [];
                            return items.Select(item => (List: Path.GetFileNameWithoutExtension(file), Id: (string?)item?["itemId"] ?? "", Title: (string?)item?["title"] ?? ""));
                        }
                        catch { return []; }
                    })
                    .Where(p => p.Id.StartsWith('B'))
                    .Select(p => (p.List, p.Id, p.Title, Verses: p.Id.Split(';') is { Length: >= 8 } f && int.TryParse(f[4], out int c1) && int.TryParse(f[5], out int v1)
                        && int.TryParse(f[6], out int c2) && int.TryParse(f[7], out int v2) ? (c2 - c1) * 40 + v2 - v1 + 1 : 0))
                    .OrderByDescending(p => p.Verses).ToList();
                Note($"Bible rows in the copy: {passages.Count}; the longest: {string.Join(" | ", passages.Take(3).Select(p => $"{p.List}: {p.Title} (~{p.Verses} verses)"))}");
                if (passages.FirstOrDefault() is { Title.Length: > 0 } longest)
                {
                    string startList = Gf.OpenLists.WorshipList;
                    async Task OpenList(string name)
                    {
                        if (Gf.OpenLists.WorshipList == name) return;
                        var before = form.CaptionTab;
                        sessions.SelectedItem = name;
                        await Until(() => form.CaptionTab is { } tab && tab != before && tab.IsLoaded, 15_000);
                        await Settle(800);
                        console = form.CaptionTab ?? console;
                        _openedConsole = console;
                        Watch(console);
                    }
                    await OpenList(longest.List);
                    int row = Enumerable.Range(0, list.Items.Count).FirstOrDefault(i => list.Items[i].Text == longest.Title, -1);
                    if (row < 0) Check(false, $"the longest passage's row '{longest.Title}' is not in {longest.List}");
                    else
                    {
                        Pick(row);
                        bool sent = await Until(() => InOutput(row) && host.OutputPages.Count > 0, 10_000);
                        await Settle(500);
                        var steady = new List<double>();
                        for (int i = 0; i < 15; i++)
                        {
                            var watch = Stopwatch.StartNew();
                            host.Poll();
                            steady.Add(watch.Elapsed.TotalMilliseconds);
                            await Settle(200);
                        }
                        var afterTurn = new List<double>();
                        var fullRead = new List<double>();
                        int pages = Gf.OutputItem.TotalSlides;
                        for (int page = 2; page <= Math.Min(pages, 12); page++)
                        {
                            ((ICaptionCommands)form).ShowOutputSlide(page);
                            var read = Stopwatch.StartNew();
                            CaptionOutputState.Read(CaptionAppState.Now(), null); // the read alone, every page's text made anew
                            fullRead.Add(read.Elapsed.TotalMilliseconds);
                            var watch = Stopwatch.StartNew();
                            host.Poll(); // the timer's work: the read, then the tab told (its own work on the turn included)
                            afterTurn.Add(watch.Elapsed.TotalMilliseconds);
                            await Settle(200);
                        }
                        static string Stats(List<double> times) => times.Count == 0 ? "none" : $"avg {times.Average():0.00} ms max {times.Max():0.00} ms";
                        Note($"read cost on '{longest.Title}' ({pages} pages, {host.OutputPages.Sum(p => p.Text.Length)} characters): a tick with nothing changed " +
                            $"{Stats(steady)}; the read alone with every page made anew {Stats(fullRead)}; a tick after a page turn, the tab's own work " +
                            $"on it included, {Stats(afterTurn)} ({afterTurn.Count} turns)");
                        Check(sent && steady.Max() < 50 && (fullRead.Count == 0 || fullRead.Max() < 50),
                            "the caption's 200 ms read stays cheap on the longest Bible passage (under 50 ms a tick, and for a full read): " + State());
                    }
                    await OpenList(startList);
                }
            }

            // ---- a PowerPoint row: the freeze, and whether the tab's send runs inside the load ----
            Stage("captiontab PowerPoint");
            int deck = Index(id => id.StartsWith('P') && !id.StartsWith(@"P\\") && id.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) && File.Exists(id[1..]));
            if (deck < 0) Note("no local .pptx row in the list");
            else
            {
                var samples = new List<string>();
                bool inLoad = false;
                var sampler = new System.Windows.Forms.Timer { Interval = 100 };
                sampler.Tick += (_, _) => { if (inLoad) samples.Add($"{clock.ElapsedMilliseconds} picked={host.Picked?.Id} sends={Field<int>(form, "_captionSends")} output={Gf.OutputItem.Type}{Trim(Gf.OutputItem.ItemID, 25)}"); };
                sampler.Start();
                string outputBefore = Gf.OutputItem.Type + Gf.OutputItem.ItemID;
                inLoad = true;
                long freeze;
                try { freeze = Pick(deck); }
                finally { inLoad = false; }
                string outputAfterLoad = Gf.OutputItem.Type + Gf.OutputItem.ItemID;
                var sendWatch = Stopwatch.StartNew();
                bool sent = await Until(() => InOutput(deck), 60_000);
                long send = sendWatch.ElapsedMilliseconds;
                sampler.Stop();
                sampler.Dispose();
                Note($"PowerPoint row {deck + 1} '{Trim(list.Items[deck].Text, 40)}': the preview's load (the pick) froze the form {freeze} ms; " +
                    $"the tab's send took {send} ms more; output before '{Trim(outputBefore, 30)}', right after the pick's load '{Trim(outputAfterLoad, 30)}'");
                Note($"messages pumped during the pick's load: {samples.Count}" + (samples.Count > 0 ? ": " + string.Join(" | ", samples.Take(8)) : ""));
                Check(outputAfterLoad == outputBefore, "the tab's send did not run inside the pick's own load (no overlap; design 2f.2 asks to report one)");
                bool followed = sent && await Until(() => session.Deck?.Path is { } path && string.Equals(path, Gf.OutputItem.Path, StringComparison.OrdinalIgnoreCase)
                    && session.Following && Steps().Count >= session.Deck.Slides.Length, 20_000);
                await Settle(800);
                Check(sent && followed && Steps().Count >= session.Deck!.Slides.Length && (session.ReadyText.Length > 0 || session.ReadyImage != null) && !session.Visible,
                    $"a picked .pptx goes to the output column, the tab reads the deck and follows it ({session.Deck?.Slides.Length} slides, {Steps().Count} steps): " + State());
                Picture(form, "ppt");
                var body = form.CaptionTab!.Body;
                Check(body.ComputedVerticalScrollBarVisibility != Sw.Visibility.Visible,
                    $"following the deck (score steps), the tab shows whole with no scroll bar (viewport {body.ViewportHeight:0}, extent {body.ExtentHeight:0}, " +
                    $"preview {form.CaptionTab.Stage.ActualHeight:0} high)");

                // "score only" with no renderer of slides
                console.ScoreOnly.IsChecked = true;
                await Settle(2500);
                Note($"score only on a deck, no slide renderer: caption '{Trim(session.ReadyText)}', image {session.ReadyImage != null}, status '{console.Status.Text}': " + State());
                Check(_unhandled == 0, "score only without a renderer: no exception");
                Picture(form, "score-only");
                console.AutoShow.IsChecked = true;
                await Settle(800);

                // the window made narrower while the caption tab hides the output column: shown again, the column's deck
                // thumbnails are laid out for its new width (its own Resize handler skipped them while hidden)
                var thumbs = Field<Control>(form, "flowLayoutOutputPowerPoint")!;
                var keptState = form.WindowState;
                form.WindowState = FormWindowState.Normal;
                await Settle(800);
                var normal = form.Bounds;
                tabItem.PerformClick(); // the live tab at the normal size: the thumbnails laid out for it
                await Settle(1200);
                // a055: the first three thumbnails share a row, the fourth starts the next, the third ends before the vertical
                // scroll bar's place (kept even when no bar shows), no horizontal scroll bar
                var scrolled = (ScrollableControl)thumbs;
                int scrollBar = SystemInformation.GetVerticalScrollBarWidthForDpi(thumbs.DeviceDpi);
                int Room() => thumbs.ClientSize.Width + (scrolled.VerticalScroll.Visible ? scrollBar : 0) - scrollBar - thumbs.Padding.Horizontal;
                int ExpectedWidth() => thumbs.Controls.Count == 0 ? 1 : Math.Max(1, (Room() - 3 * thumbs.Controls[0].Margin.Horizontal) / 3);
                void CheckRows(string when)
                {
                    var c = thumbs.Controls;
                    string layout = $"{c.Count} slides, panel {thumbs.Width} wide, client {thumbs.ClientSize.Width}, room {Room()}, " +
                        $"tops {string.Join(",", c.Cast<Control>().Take(4).Select(t => t.Top))}, third ends at {(c.Count >= 3 ? c[2].Right : 0)}, " +
                        $"horizontal scroll bar {scrolled.HorizontalScroll.Visible}";
                    if (c.Count < 4) { Note($"{when}: the deck has {c.Count} slides, rows not checked ({layout})"); return; }
                    bool ok = c[1].Top == c[0].Top && c[2].Top == c[0].Top && c[3].Top > c[0].Top
                        && c[2].Right + c[2].Margin.Right <= Room() + thumbs.Padding.Left && !scrolled.HorizontalScroll.Visible;
                    Check(ok, $"{when}: the live column's slide thumbnails three per row ({layout})");
                }
                CheckRows("the live tab at the normal size");
                int widthBefore = thumbs.Width, renderedBefore = Field<int>(thumbs, "renderedWidth");
                tabItem.PerformClick(); // the caption tab, then the window narrower
                await Settle(800);
                form.Size = new Size(Math.Max(form.MinimumSize.Width, normal.Width - form.LogicalToDeviceUnits(240)), normal.Height);
                await Settle(1200);
                tabItem.PerformClick(); // the live tab again
                await Settle(1500);
                int rendered = Field<int>(thumbs, "renderedWidth"), expected = ExpectedWidth();
                Check(outputColumn.Visible && thumbs.Visible && thumbs.Width != widthBefore && rendered == expected,
                    $"the window narrower behind the caption tab, then the live tab: the deck's thumbnails are laid out for the column's width now " +
                    $"(panel {widthBefore} -> {thumbs.Width}, thumbnail width {renderedBefore} -> {rendered}, for this width {expected}): " + State());
                CheckRows("the window narrower behind the caption tab, then the live tab");
                Picture(form, "ppt-narrower-live");
                tabItem.PerformClick(); // the caption tab, the window as it was
                form.Bounds = normal;
                form.WindowState = keptState;
                await Settle(1200);
            }
            int legacy = Index(id => id.StartsWith('P') && !id.StartsWith(@"P\\") && (id.EndsWith(".ppt", StringComparison.OrdinalIgnoreCase) || id.EndsWith(".pps", StringComparison.OrdinalIgnoreCase)) && File.Exists(id[1..]));
            if (legacy < 0) Note("no local .ppt/.pps row in the list: the old-format notice is not checked here");

            // ---- the worship list read again with a row picked ----
            Stage("captiontab reload");
            {
                int index = Index(id => id.StartsWith('T'), text);
                if (index < 0) index = text;
                Pick(index);
                await Until(() => InOutput(index), 6000);
                await Settle(600);
                var pickedBefore = host.Picked;
                string outputBefore = Gf.OutputItem.Type + Gf.OutputItem.ItemID;
                int curBefore = Gf.OutputItem.CurItemNo;
                events.Clear();
                Call(form, "LoadWorshipList", 0);
                await Settle(1500);
                int selected = Gf.GetSelectedIndex(list);
                Note($"the list read again: picked before {pickedBefore?.Id}, picked now {host.Picked?.Id} (row {selected + 1}), same object {ReferenceEquals(pickedBefore, host.Picked)}; " +
                    $"events: {string.Join(", ", events)}");
                Check(Gf.OutputItem.Type + Gf.OutputItem.ItemID == outputBefore && Gf.OutputItem.CurItemNo == curBefore && form.CaptionTab == console,
                    "reading the same worship list again sends no other row to the output column and keeps the tab: " + State());
            }

            // ---- another worship list ----
            Stage("captiontab another list");
            string plan = Gf.OpenLists.WorshipList;
            string? other = sessions.Items.Cast<object>().Select(o => o.ToString()!).FirstOrDefault(name => name != plan && name.StartsWith("02"));
            if (other == null) Check(false, "no other worship list to open");
            else
            {
                events.Clear();
                sessions.SelectedItem = other;
                // (the live view's tick that came due while the list was read, before the first slide is drawn: by chance in
                // some runs, the strip then stayed black; here in every run)
                Call(form, "RefreshLiveView");
                bool renewed = await Until(() => form.CaptionTab is { } tab && tab != console && tab.IsLoaded, 15_000);
                await Settle(1000);
                var tab = form.CaptionTab;
                Check(renewed && Gf.OpenLists.WorshipList == other && tab!.IsVisible && form.CaptionTabShown && stripHost.Child == tab.Strip && !session.Visible,
                    $"another worship list ({other}): a new caption tab, on the caption tab still, the caption hidden: " + State());
                Note("the order of events: " + string.Join(", ", events));
                Check(await Until(StripPicture, 5000), $"another worship list: the strip's small picture is the preview item's, not its black back: {Rows()}");
                Picture(form, "another-list");
                if (tab != null) { console = tab; Watch(tab); _openedConsole = tab; }
                events.Clear();
                sessions.SelectedItem = plan;
                bool back = await Until(() => form.CaptionTab is { } again && again != console && again.IsLoaded, 15_000);
                await Settle(1000);
                console = form.CaptionTab ?? console;
                _openedConsole = console;
                Check(back && Gf.OpenLists.WorshipList == plan && console.IsVisible, $"and back to {plan}: a new tab again; events: {string.Join(", ", events)}: " + State());
            }

            // ---- the main form at its least size ----
            Stage("captiontab minimum size");
            var splits = SplitContainers(form);
            int[] splitsBefore = [.. splits.Select(s => s.SplitterDistance)];
            var state = form.WindowState;
            form.WindowState = FormWindowState.Normal;
            await Settle(500);
            var restored = form.Bounds;
            int least = form.LogicalToDeviceUnits(300);
            // the least width (the height a laptop's screen gives), then the form's least size as it is
            form.Size = new Size(form.MinimumSize.Width, Math.Max(form.MinimumSize.Height, form.LogicalToDeviceUnits(760)));
            await Settle(1500);
            Check(form.Width == form.MinimumSize.Width && tabHost.Width >= least - 1 && stripHost.Width == tabHost.Width && tabHost.Height > 0,
                $"at the least width {form.Size} (least {form.MinimumSize}) the caption tab is {tabHost.Width}x{tabHost.Height} (least {least}), the strip " +
                $"{stripHost.Width}x{stripHost.Height}, the preview column {previewColumn.Width}: " + State());
            Check(await Until(StripPicture, 5000), $"at the least width the strip's small picture is the preview item's, not its black back: {Rows()}");
            Picture(form, "least-width");
            Describe(console, tabHost, "least-width");
            Check(console.Body.ComputedHorizontalScrollBarVisibility != Sw.Visibility.Visible && console.Body.ScrollableWidth < 1,
                $"at the least width the caption tab does not scroll sideways (viewport {console.Body.ViewportWidth:0}, extent {console.Body.ExtentWidth:0})");
            // a053: the destination row with its three check boxes, whole at the least width
            {
                var keyRow = (Sw.FrameworkElement)console.ToKey.Parent;
                var edges = new[] { console.ToCamera, console.ToObs, console.ToKey }.Select(box => (box.Name, Right: box.TranslatePoint(new Sw.Point(box.ActualWidth, 0), console.Column).X)).ToList();
                Check(console.ToKey.IsVisible && edges.All(edge => edge.Right <= console.Column.ActualWidth + 0.5),
                    $"at the least width the destination row's boxes are in the column ({console.Column.ActualWidth:0.#} DIP): {string.Join(", ", edges.Select(edge => $"{edge.Name} ends at {edge.Right:0.#}"))}");
                PictureElement(keyRow, "key-row-least-width");
            }
            tabItem.PerformClick(); // the live tab at that size
            await Settle(800);
            Picture(form, "least-width-live");
            if (Field<AtemCameraSwitch>(form, "_atem")?.Row is { } atemRow) await AtemWidthPictures(atemRow, "least-width");
            Note($"live tab at the least width: output column {outputColumn.Width}x{outputColumn.Height}, preview {previewColumn.Width}x{previewColumn.Height}");
            tabItem.PerformClick();
            form.Size = form.MinimumSize;
            await Settle(1200);
            Note($"the form's least size {form.Size}: caption tab {tabHost.Width}x{tabHost.Height}, strip {stripHost.Width}x{stripHost.Height}");
            Picture(form, "minimum");
            form.Bounds = restored;
            form.WindowState = state;
            await Settle(1000);
            // The window made small on the live tab, the caption tab shown, the window made large again (the form closes on
            // the caption tab, below): the hidden output column has the size and splitter the live tab would show.
            int[] splitsAfterResize = [.. splits.Select(s => s.SplitterDistance)];
            Check(form.CaptionTabShown && !outputColumn.Visible && outputColumn.Bounds == tabHost.Bounds && splitsAfterResize.SequenceEqual(splitsBefore),
                $"small on the live tab, then the caption tab, then large: the hidden output column is the tab's size ({outputColumn.Bounds} / {tabHost.Bounds}) " +
                $"and the splitters are back as they were: {string.Join(", ", splitsBefore)} -> {string.Join(", ", splitsAfterResize)}");
            Picture(form, "end");

            await KeyScreenChecks(form, console, session);
            await KeyScreenOnASpareMonitor(form, console, session);

            // a068: the ATEM media pool destination with no ATEM (USB, then a network address where nothing answers)
            Stage("captiontab media pool");
            try
            {
                await MediaPoolChecks.Run(new(Check, Note, Settle, PictureElement, Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-"),
                    console, session, form.AtemPool, Field<AtemCameraSwitch>(form, "_atem"));
            }
            finally
            {
                if (console.Settings.IsVisible) console.Settings.Close(); // (hidden)
            }

            // ---- the operator back on the live tab (F2): a pick loads the preview only. The tab sends a pick only while it
            // is shown (a047); the phase ends on the live tab, the state the later phases start from ----
            if (!_phases.Contains("liveview")) await A077SlidesRowOff(form); // (else at the liveview phase's end)

            Stage("captiontab live tab pick");
            {
                if (form.CaptionTabShown) tabItem.PerformClick(); // the live tab
                await Settle(800);
                int row = Enumerable.Range(0, list.Items.Count).FirstOrDefault(i => RowId(i) is { Length: > 0 } id && id[0] is 'T' or 'D' && !InOutput(i), -1);
                if (row < 0) Note("no text row outside the output column: the live tab's pick is not checked");
                else
                {
                    string output = Gf.OutputItem.Type + Gf.OutputItem.ItemID;
                    int current = Gf.OutputItem.CurItemNo;
                    list.Focus();
                    Pick(row);
                    await Settle(SystemInformation.DoubleClickTime + 1500);
                    Check(!form.CaptionTabShown && Gf.PreviewItem.Type + Gf.PreviewItem.ItemID == RowId(row)
                            && Gf.OutputItem.Type + Gf.OutputItem.ItemID == output && Gf.OutputItem.CurItemNo == current,
                        $"after the caption tab, back on the live tab: a pick of row {row + 1} loads the preview only, nothing is sent: " + State());
                }
            }

            Stage("captiontab dispatcher");
            await DispatcherProbeCheck(form, console.Dispatcher);
        }
        finally
        {
            Stage("captiontab stop");
            if (session.Visible) session.SetVisible(false);
            showWatch.Stop();
            showWatch.Dispose();
            Check(showSeen == null && !Gf.Show.Running, $"the show never ran (checked at every stage and every 100 ms; first seen: {showSeen ?? "never"})");
        }
    }

    // FrmMain's splitters in the order of Program.Splitters.
    private static SplitContainer[] SplitContainers(FrmMain form) =>
        [.. new[] { "splitContainerMain", "splitContainer1", "splitContainerOutput" }.Select(name => Field<SplitContainer>(form, name)!)];

    // A WPF dispatcher exception (the caption tab's thread): the app logs it and keeps running (a047 design 2g.1).
    private static async Task DispatcherProbeCheck(FrmMain form, Sw.Threading.Dispatcher dispatcher)
    {
        long logAt = AppLogLength();
        dispatcher.BeginInvoke(new Action(() => throw new InvalidOperationException(DispatcherProbe)));
        await Settle(1000);
        string tail = AppLogSince(logAt);
        Check(_probeCaught == 1 && !form.IsDisposed && form.Visible && tail.Contains(DispatcherProbe),
            $"an exception thrown on the caption tab's WPF dispatcher is logged by the app (log has it: {tail.Contains(DispatcherProbe)}) and the form keeps running");
        _appLogBeforeClose = AppLogLength();
    }

    private static long _appLogBeforeClose = -1;
    private static string AppLogPath => Path.Combine(Path.GetDirectoryName(typeof(FrmMain).Assembly.Location)!, "Axicultus_Debug.log");
    private static long AppLogLength() => File.Exists(AppLogPath) ? new FileInfo(AppLogPath).Length : 0;

    // What the app's own log gained since the given length.
    private static string AppLogSince(long length)
    {
        try
        {
            using var stream = new FileStream(AppLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Position = Math.Clamp(length, 0, stream.Length);
            return new StreamReader(stream).ReadToEnd();
        }
        catch (Exception ex) { Log("CAPTIONTAB", "NOTE the app log was not read: " + ex.Message); return ""; }
    }

    // After the form closed: the tab ended with it (its settings window closed, nothing left open), and the splitters the
    // form saved are those it started with (a047 design 2g.2).
    private static void AfterClose(FrmMain form)
    {
        Check(form.CaptionTab == null && _openedConsole is { } tab && tab.Settings.IsClosed, $"closing the form ended the caption tab (settings window closed: {_openedConsole?.Settings.IsClosed})");
        string closing = _appLogBeforeClose < 0 ? "" : AppLogSince(_appLogBeforeClose);
        Check(closing.Contains("=== FORM CLOSED SUCCESSFULLY ===") && !closing.Contains("Closing: "),
            "the closing work ran every step with none failing (the app's log: " +
            string.Join(" | ", closing.Split('\n').Where(line => line.Contains("Closing") || line.Contains("FORM CLOSED")).Select(line => Trim(line.Trim(), 90)).Take(6)) + ")");
        int[] after = [.. Splitters.Select(name => RegUtil.GetRegValue("settings", name, -1))];
        string? liveList = SameLiveList(_splittersBefore[2], after[2]); // (a076: or SplitContainer's layout rounding)
        Check(after[..2].SequenceEqual(_splittersBefore[..2]) && liveList != null,
            $"the splitters saved at close are those read at the start: {string.Join(", ", Splitters.Select((name, i) => $"{name} {_splittersBefore[i]} -> {after[i]}"))} " +
            $"(live list: {liveList ?? "neither the start's value nor the layout's rounding"})");
        int[] unread = [.. Unread.Select(name => RegUtil.GetRegValue("settings", name, -1))];
        Check(unread.SequenceEqual(_unreadBefore) && _unreadBefore[^1] == 0,
            $"a073: the preview column's old settings are kept as they were, not read, written or deleted: {string.Join(", ", Unread.Select((name, i) => $"{name} {_unreadBefore[i]} -> {unread[i]}"))}");
        Log("CAPTIONTAB", $"summary: {_failed} FAIL line(s)");
    }
}
