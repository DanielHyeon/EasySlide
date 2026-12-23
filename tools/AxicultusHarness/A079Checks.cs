// a079 in the WPF app: the live tab's big picture hidden and shown by its button in the live title's band (at once, the
// button where it was, the list taking the height, the live line in view, the output window the same, the height back, the
// refit that waits, the caption tab, a restart); the item settings panel between the worship order and the live column, its
// two icons at one place; the strip's send buttons side by side. New parts are found by name, so the checks run on the code
// before a079 too and fail there. Results are [A079] PASS/FAIL lines.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Axicultus.Wpf;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Theme;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static void A079(bool pass, string what) => Log("A079", (pass ? "PASS " : "FAIL ") + what);

    // (by name: the code before a079 has neither)
    private static readonly PropertyInfo? LivePictureProperty = typeof(MainViewModel).GetProperty("IsLivePictureShown");
    private static bool LivePictureShown => LivePictureProperty?.GetValue(_vm) as bool? ?? true;

    private static bool LivePictureSaved() => _sp.GetRequiredService<ISettingsService>().Get((SettingKey<bool>)typeof(AxicultusSettingKeys).GetField("MainLivePictureShown")!.GetValue(null)!);

    private static T Part<T>(string name) where T : class => (T)_main.FindName(name);

    private static Rect At(string name) => At(Part<FrameworkElement>(name));

    // Where an element stands in the window, to a tenth of a DIP.
    private static Rect At(FrameworkElement element)
    {
        var at = element.TransformToAncestor(_main).TransformBounds(new Rect(element.RenderSize));
        return new(Math.Round(at.X, 1), Math.Round(at.Y, 1), Math.Round(at.Width, 1), Math.Round(at.Height, 1));
    }

    private static void Push(string name) => ((IInvokeProvider)new ButtonAutomationPeer(Part<Button>(name)).GetPattern(PatternInterface.Invoke)).Invoke();

    private static bool LiveLineShown(out string how)
    {
        bool deck = _vm.IsOutputPowerPointContext;
        var list = Part<ItemsControl>(deck ? "ClassicOutputThumbnailGrid" : "flowLayoutOutputLyrics");
        var scroll = Part<ScrollViewer>(deck ? "ClassicOutputPowerPointSurface" : "ClassicOutputLyricsScrollViewer");
        object? current = deck ? _vm.OutputPowerPoint.Thumbnails.FirstOrDefault(slide => slide.IsCurrent) : _vm.OutputLyricsPages.FirstOrDefault(page => page.IsCurrent);
        if (current == null || list.ItemContainerGenerator.ContainerFromItem(current) is not FrameworkElement line)
        {
            how = $"no live line ({(deck ? _vm.OutputPowerPoint.Thumbnails.Count : _vm.OutputLyricsPages.Count)} in the list)";
            return false;
        }
        var at = line.TransformToAncestor(scroll).TransformBounds(new Rect(line.RenderSize));
        how = $"{(deck ? "slide" : "line")} {list.ItemContainerGenerator.IndexFromContainer(line) + 1} of {list.Items.Count} at {at.Top:0}-{at.Bottom:0} of {scroll.ViewportHeight:0}";
        return at.Top >= -1 && (at.Bottom <= scroll.ViewportHeight + 1 || at.Height > scroll.ViewportHeight);
    }

    // The live column with the picture hidden or shown: the button in the band between the title and the icons, the rows under
    // the list, nothing left of the picture or its splitter.
    private static string LiveColumnFault()
    {
        bool hidden = !LivePictureShown;
        Rect band = At("OutputHeaderFrame"), button = At("livePictureButton"), title = At("ClassicOutputPanelDisplayName"), icons = At("ClassicOutputTopStrip");
        Rect list = At("ClassicOutputPane"), rows = At("ClassicOutputSlidePane"), split = At("OutputSplit");
        var faults = new List<string>();
        void Must(bool ok, string fault) { if (!ok) faults.Add(fault); }
        string word = UiText.Get("MainWindow", hidden ? "LivePictureShow" : "LivePictureHide");
        var control = Part<Button>("livePictureButton");
        // (a082: the icons on the caption strip's line while there is one: the button at the band's end then)
        double end = band.Contains(icons) ? icons.Left : band.Right;
        Must(band.Contains(button) && title.Right <= button.Left + .2 && button.Right <= end + .2 && title.Width > 30, $"the button {button} between the title {title} and the icons {icons} in {band}");
        Must(Equals(control.ToolTip, word) && AutomationProperties.GetName(control) == word && Part<TextBlock>("livePictureMark").Text == (hidden ? "▸" : "▾"), $"the button says '{control.ToolTip}' {Part<TextBlock>("livePictureMark").Text}");
        Must(Part<FrameworkElement>("ClassicOutputHolder").IsVisible != hidden && Part<FrameworkElement>("OutputSplitter").IsVisible != hidden, "the picture and its splitter");
        Must(Part<FrameworkElement>("ClassicOutputBottomStrip").IsVisible, "the button row under the list");
        Must(Math.Abs(rows.Bottom - split.Bottom) < 1 && Math.Abs(rows.Top - list.Bottom - (hidden ? 0 : 4)) < 1, $"the rows {rows} under the list {list}, to the foot of {split}");
        return string.Join("; ", faults);
    }

    private static string InPlace(string fault) => fault == "" ? "all in place" : fault;

    private static string OutputPicture(OutputWindow output)
    {
        var picture = Shrink((FrameworkElement)output.Content, 960, 540);
        var pixels = new byte[960 * 540 * 4];
        picture.CopyPixels(pixels, 960 * 4, 0);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels))[..12];
    }

    private static async Task A079LivePicture()
    {
        Ctx("a079 live picture");
        if (_main.FindName("livePictureButton") is not Button) { A079(false, "no button to hide the live picture"); return; }
        var queue = _vm.Queue.ToList();
        var top = Part<RowDefinition>("OutputTopControlRow");
        var bottom = Part<RowDefinition>("OutputBottomScreenRow");
        var waits = typeof(MainWindow).GetField("_refitOutputWhenShown", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var (topBefore, bottomBefore) = (top.Height, bottom.Height);
        _main.ShowCaptionTab(false);
        try
        {
            string words = string.Join("\n", Enumerable.Range(1, 12).Select(n => $"[{n}]\n{n}절 첫째 줄의 가사\n{n}절 둘째 줄의 가사"));
            _vm.LoadQueue([new LiveQueueItem("song:a079", "a079 열두 절 찬양", LiveItemKinds.Song) { Lyrics = words }, queue.First(i => !LiveItemKindMatcher.IsPowerPoint(i.Kind))]);
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(800);
            await Exec("OpenOutputCommand", null, 1500);
            await Exec("GoLiveCommand", null, 2500);
            var output = _app.Windows.OfType<OutputWindow>().FirstOrDefault(w => w.IsVisible);
            if (output == null) { A079(false, "no output window"); return; }
            (top.Height, bottom.Height) = (new GridLength(2, GridUnitType.Star), new GridLength(5, GridUnitType.Star)); // (as set by hand)
            _vm.GoToOutputLyricsPageCommand.Execute(9);
            await Settle(2500);
            bool turned = LiveLineShown(out string turnedHow);
            string shownFault = LiveColumnFault(), before = OutputPicture(output);
            Rect place = At("livePictureButton");
            double list = top.ActualHeight, picture = Part<FrameworkElement>("ClassicOutputSampleScreenHost").ActualHeight;
            A079(shownFault == "" && turned, $"the picture shown, its button in the live title's band; page 10 turned to: {turnedHow}; {InPlace(shownFault)}");
            SaveWindowPicture(_main, "a079-shown.png");
            Part<FrameworkElement>("ClassicOutputInfo").Focus();
            var focused = Keyboard.FocusedElement;
            var watch = Stopwatch.StartNew();
            Push("livePictureButton");
            await _main.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background); // (the automation peer posts the click; the layout after it)
            long took = watch.ElapsedMilliseconds;
            string hiddenFault = LiveColumnFault();
            A079(hiddenFault == "" && Math.Abs(top.ActualHeight - (list + 4 + picture)) < 1.5 && At("livePictureButton") == place,
                $"one press hides it in {took} ms: the list {list:0} -> {top.ActualHeight:0} DIP (the picture had {picture:0}, the splitter 4), the button where it was ({place} -> {At("livePictureButton")}); {InPlace(hiddenFault)}");
            await Settle(600);
            bool line = LiveLineShown(out string lineHow);
            string after = OutputPicture(output);
            A079(line && before == after && ReferenceEquals(focused, Keyboard.FocusedElement) && !LivePictureSaved(),
                $"hidden: {lineHow}; the output window the same ({before}, {after}); the keyboard where it was ({(Keyboard.FocusedElement as FrameworkElement)?.Name}); saved hidden");
            SaveWindowPicture(_main, "a079-hidden.png");
            await Exec("NextOutputSlideCommand", null, 2500);
            bool next = LiveLineShown(out string nextHow);
            string nextPicture = OutputPicture(output);
            _vm.GoToOutputLyricsPageCommand.Execute(0);
            await Settle(2500);
            bool first = LiveLineShown(out string firstHow);
            _vm.GoToOutputLyricsPageCommand.Execute(10);
            await Settle(2500);
            Push("livePictureButton");
            await Settle(600);
            string againFault = LiveColumnFault();
            bool again = LiveLineShown(out string againHow);
            A079(next && first && nextPicture != before && nextPicture == OutputPicture(output), $"hidden, the next page goes out as it does shown ({before} -> {nextPicture}, shown {OutputPicture(output)}); the live line follows: {nextHow}; {firstHow}");
            A079(againFault == "" && again && Math.Abs(top.ActualHeight - list) < 1 && At("livePictureButton") == place && !(bool)waits.GetValue(_main)!,
                $"a press shows it again at the height before: the list {top.ActualHeight:0} (was {list:0}), the button where it was ({At("livePictureButton")}), {againHow}; {InPlace(againFault)}");

            // The list scrolled by hand stays there while nothing turns (a black screen makes its cards again).
            var lines = Part<ScrollViewer>("ClassicOutputLyricsScrollViewer");
            lines.ScrollToTop();
            await Settle(300);
            await Exec("ToggleOutputBlackCommand", null, 600);
            await Exec("ToggleOutputBlackCommand", null, 600);
            double offset = lines.VerticalOffset;
            await Exec("PreviousOutputSlideCommand", null, 1500);
            A079(offset == 0 && LiveLineShown(out againHow), $"scrolled to its top by hand, the list stays there through a black screen ({offset:0}) and follows the next turn: {againHow}");

            // The slides row off and on while hidden: the refit waits for the picture, then is the one the row asks for.
            Push("livePictureButton");
            await Settle(300);
            bool rowOn = _vm.IsSlidesRowOn;
            _vm.IsSlidesRowOn = !rowOn;
            await Settle(600);
            _vm.IsSlidesRowOn = rowOn;
            await Settle(600);
            bool waiting = (bool)waits.GetValue(_main)!, stillHidden = !Part<FrameworkElement>("ClassicOutputHolder").IsVisible;
            string rowFault = LiveColumnFault();
            SaveWindowPicture(_main, "a079-hidden-slides-row.png");
            Push("livePictureButton");
            await Settle(800);
            double fitted = top.ActualHeight;
            typeof(MainWindow).GetMethod("RefitOutputPicture", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_main, null);
            await Settle(400);
            A079(waiting && stillHidden && rowFault == "" && Math.Abs(fitted - top.ActualHeight) < 1,
                $"the slides row off and on while hidden: the refit waits ({waiting}), then is made once: the list {fitted:0} (the refit itself {top.ActualHeight:0}, before {list:0}); {InPlace(rowFault)}");

            // The caption tab over it and back.
            Push("livePictureButton");
            _main.ShowCaptionTab(true);
            await Settle(800);
            bool strip = StripPictureShown(out string stripHow);
            SaveWindowPicture(_main, "a079-hidden-captiontab.png");
            _main.ShowCaptionTab(false);
            await Settle(800);
            string backFault = LiveColumnFault();
            A079(strip && backFault == "" && !LivePictureShown, $"the caption tab over it and back: the strip's picture there ({stripHow}), still hidden; {InPlace(backFault)}");
            await Exec("StopLiveCommand", null, 1500);

            // The other kinds in the output column (no show): a passage, a deck, a video.
            (string Kind, LiveQueueItem? Item)[] kinds =
            [
                ("a Bible passage", queue.FirstOrDefault(i => LiveItemKindMatcher.IsBible(i.Kind))),
                ("a PowerPoint deck", queue.FirstOrDefault(i => LiveItemKindMatcher.IsPowerPoint(i.Kind) && File.Exists(i.ContentPath))),
                ("a video", new LiveQueueItem("media:a079", "a079 동영상", LiveItemKinds.Media)),
            ];
            foreach (var (kind, item) in kinds)
            {
                if (item == null) { Log("A079", $"NOTE no {kind} in the copy's worship list"); continue; }
                string name = kind.Split(' ')[^1];
                _vm.LoadQueue([item]);
                _vm.SelectedItem = _vm.Queue[0];
                var reading = Stopwatch.StartNew();
                while (name == "deck" && _vm.PowerPoint.State != Axicultus.Wpf.Rendering.PowerPointPreviewState.Ready && reading.ElapsedMilliseconds < 90_000) await Idle(200);
                await Settle(1200);
                await Exec("CopyPreviewToOutputShortcutCommand", null, 1500);
                while (name == "deck" && _vm.OutputPowerPoint.Thumbnails.Count == 0 && reading.ElapsedMilliseconds < 120_000) await Idle(200);
                await Settle(1500);
                for (int i = 0; i < 12 && await Exec("NextOutputSlideCommand", null, 300); i++) { }
                await Settle(800);
                bool seen = LiveLineShown(out string how);
                string fault = LiveColumnFault();
                SaveWindowPicture(_main, $"a079-hidden-{name}.png");
                A079(fault == "" && (seen || name == "video"), $"{kind} in the output, the picture hidden: the live line marked and in view: {how}; {InPlace(fault)}");
            }
        }
        finally
        {
            LivePictureProperty?.SetValue(_vm, true);
            await Exec("StopLiveCommand", null, 1500);
            (top.Height, bottom.Height) = (topBefore, bottomBefore);
            _vm.LoadQueue(queue);
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(1000);
        }
    }

    // Worship order | item settings | live, by their places in the window; the fold and the unfold icon at one place, the
    // worship order's column and the panel's width kept; the peek over the live column, which does not move.
    private static async Task A079Columns()
    {
        Ctx("a079 columns");
        if (_main.CaptionTab != null) _main.ShowCaptionTab(false);
        bool pinned = _vm.IsItemSettingsPanelShown;
        _vm.IsItemSettingsPanelShown = true;
        await Settle(600);
        Rect order = At("ClassicSourcePane"), panel = At("ItemSettingsPanel"), live = At("OutputColumnHost"), fold = At("itemSettingsToggle");
        bool openOk = order.Right <= panel.Left + .5 && Math.Abs(panel.Right - live.Left) < 1 && Math.Abs(live.Right - At("ClassicFrmMainConsole").Right) < 1;
        // 2.7: the strip with the panel; the send buttons at one place open and folded; the picture's size and the list's.
        // a088: copy and start the show stand on the open panel's tab row, right of the tabs; folded, in the strip's row.
        (Rect, Rect) Sends() => (At("previousSend"), At("nextSend"));
        bool WaysOnTabs() => new[] { "copySend", "showSend" }.All(name => At("ItemSettingsBody").Contains(At(name)) && At(name).Left >= At("ItemSettingsTabs").Right
            && Math.Abs(At(name).Top + At(name).Height / 2 - (At("ItemSettingsTabs").Top + At("ItemSettingsTabs").Height / 2)) < 4) && At("copySend").Right <= At("showSend").Left;
        var sendsOpen = Sends();
        bool waysOpen = WaysOnTabs();
        bool stripOpen = StripInPlace();
        Rect large = At("nextThumb"), list = At("ItemSettingsPages");
        bool largeOk = large.Width > panel.Width * 3 / 4 && large.Height <= panel.Height / 3 + 1 && Math.Abs(large.Width / large.Height - 960 / _vm.SampleScreenHeight) < .02 && list.Height >= 170;
        Push("itemSettingsToggle");
        await Settle(600);
        var sendsFolded = Sends();
        bool stripFolded = StripInPlace();
        bool waysFolded = At("nextStrip").Contains(At("copySend")) && At("nextStrip").Contains(At("showSend")) && At("nextSend").Right <= At("copySend").Left && At("copySend").Right <= At("showSend").Left;
        Rect rail = At("ItemSettingsPanel"), foldedLive = At("OutputColumnHost"), unfold = At("itemSettingsExpand");
        // (a window too narrow for the three columns squeezes the worship order's; folding gives it its room back, so the icons part)
        bool squeezed = order.Width < 30;
        Rect foldedOrder = At("ClassicSourcePane");
        bool foldedOk = !_vm.IsItemSettingsPanelShown && Math.Abs(rail.Right - foldedLive.Left) < 1 && (squeezed ? foldedOrder.Width > 90 : foldedOrder == order && rail.Left == panel.Left && fold == unfold);
        Push("itemSettingsExpand"); // (the same place, the mouse not moved)
        await Settle(600);
        A079(openOk && foldedOk && _vm.IsItemSettingsPanelShown && !_vm.IsPeekOpen && At("ItemSettingsPanel") == panel && At("OutputColumnHost") == live
                && At("ClassicSourcePane") == order && At("itemSettingsToggle") == fold,
            $"worship order {order}{(squeezed ? " (squeezed)" : "")} | item settings {panel} | live {live}; folded: worship order {foldedOrder}, rail {rail}, live {foldedLive}; the fold icon at {fold}, the unfold icon at {unfold}; " +
            $"pressed again all as before ({At("ItemSettingsPanel")}, {At("OutputColumnHost")}, worship order {At("ClassicSourcePane")}), not floating ({!_vm.IsPeekOpen})");
        A079(stripOpen && stripFolded && StripInPlace() && (squeezed || sendsOpen == sendsFolded) && Sends() == sendsOpen && largeOk && waysOpen && waysFolded && WaysOnTabs(),
            $"the next strip at the open panel's foot ({stripOpen}) and under the live column folded ({stripFolded}); previous and next at one place: open {sendsOpen}, folded {sendsFolded}, open again {Sends()}; " +
            $"copy and start the show on the open panel's tab row ({waysOpen}, again {WaysOnTabs()}: {At("copySend")} {At("showSend")} after the tabs {At("ItemSettingsTabs")}) and in the row folded ({waysFolded}); " +
            $"the large picture {large.Size} of the panel's {panel.Size} ({largeOk}), the list over it {list.Height:0} DIP");
        string word = UiText.Get("MainWindow", "ItemPreviewTab");
        var tabs = new[] { "IndradioButtonText", "IndradioButtonFormat", "IndradioButtonInfo" }.Select(name => Part<ToggleButton>(name)).ToArray();
        A079(Equals(tabs[0].Content, word) && Equals(Part<Button>("itemSettingsRailText").ToolTip, word) && tabs.All(tab => At("ItemSettingsPanel").Contains(At(tab)) && tab.ActualWidth >= tab.DesiredSize.Width - tab.Margin.Left - tab.Margin.Right - .5),
            $"the first tab and the rail's button say '{word}'; the tabs: {string.Join("; ", tabs.Select(tab => $"'{tab.Content}' {At(tab)}"))}");
        Push("itemSettingsToggle");
        await Settle(500);
        foldedLive = At("OutputColumnHost");
        Push("itemSettingsRailTitle");
        await Settle(500);
        bool open = _vm.IsItemSettingsPeekOpen;
        Rect peek = open ? At("ItemSettingsPeekHost") : default, under = At("OutputColumnHost");
        bool over = open && Math.Abs(peek.Left - At("ItemSettingsPanel").Right) < 1 && under == foldedLive;
        Rect strip = At("nextStrip");
        bool free = open && Math.Abs(peek.Bottom - strip.Top) < 1 && strip.Height > 40 && _main.PeekOutside(Part<Button>("nextSend")) == false && _main.PeekOutside(Part<Button>("previousSend")) == false
            && _main.PeekOutside(Part<FrameworkElement>("OutputHeaderFrame")) == true;
        SaveWindowPicture(_main, "a079-peek.png");
        _main.TryHandlePeekKey(Key.Escape, ModifierKeys.None);
        await Settle(400);
        A079(over && free && !_vm.IsPeekOpen && !_vm.IsItemSettingsPanelShown, $"the rail's title floats the pages right of the rail at {peek}, the live column not moved ({under}), down to the strip at {strip.Top}, whose buttons take a press ({free}); Esc closes them ({!_vm.IsPeekOpen})");
        _vm.IsItemSettingsPanelShown = pinned;
        await Settle(600);
    }

    // The worship order's column at the start: a quarter of what the panel leaves, as before the panel moved.
    private static void A079StartWidth()
    {
        double both = At("ClassicSourcePane").Width + At("ClassicRightConsole").Width, expected = .25 * (both - At("ItemSettingsPanel").Width);
        A079(Math.Abs(At("ClassicSourcePane").Width - expected) < 1.5, $"the worship order's column starts {At("ClassicSourcePane").Width:0} DIP wide, as with the panel at the right end ({expected:0})");
    }

    // 2.7: the strip at the foot of the open item settings panel, its picture over the row; else the row alone at the live column's.
    private static bool StripInPlace()
    {
        if (_main.FindName("nextRow") is not FrameworkElement row) return false; // (the code before)
        bool open = _vm.IsItemSettingsPanelShown;
        Rect strip = At("nextStrip"), home = At(open ? "ItemSettingsPanelHost" : "OutputColumnHost"), thumb = At("nextThumb");
        return Part<FrameworkElement>("nextStrip").IsVisible && Math.Abs(strip.Bottom - home.Bottom) < 1 && Math.Abs(strip.Left - home.Left) < 1 && strip.Right <= home.Right + .5
            && strip.Contains(thumb) && (open ? thumb.Bottom <= At(row).Top + .5 : thumb.Left > At("showSend").Right);
    }

    // The foot of the live column's last row, the slides': over the strip, or the column's own.
    private static double SlidesFoot() => _vm.IsItemSettingsPanelShown ? At("OutputColumnHost").Bottom : At("nextStrip").Top;

    // 2.7: the strip's picture and n/m are those of the preview's slide at once, however it was picked (a click in the list, the
    // keys, the slides row, a jump to a section), for each kind of item; turning the live slide of the same item leaves both; F8
    // sends that slide.
    private static async Task A079Picks()
    {
        Ctx("a079 picks");
        if (_main.FindName("nextRow") is null) { A079(false, "no strip of a079"); return; }
        var queue = _vm.Queue.ToList();
        bool pinned = _vm.IsItemSettingsPanelShown, rowOn = _vm.IsSlidesRowOn;
        _main.ShowCaptionTab(false);
        _vm.IsItemSettingsPanelShown = true;
        _vm.IsSlidesRowOn = true;
        var thumb = Part<FrameworkElement>("nextThumb");
        var position = Part<TextBlock>("nextPosition");
        var slides = Part<ItemsControl>("nextSlides");
        try
        {
            string words = string.Join("\n", Enumerable.Range(1, 5).Select(n => $"[{n}]\n{n}절 첫째 줄의 가사\n{n}절 둘째 줄"));
            (string Kind, LiveQueueItem? Item)[] kinds =
            [
                ("a song", new LiveQueueItem("song:a079p", "a079 다섯 절 찬양", LiveItemKinds.Song) { Lyrics = words, SourceFolderNo = 1 }),
                ("a Bible passage", queue.FirstOrDefault(i => LiveItemKindMatcher.IsBible(i.Kind))),
                ("a text", queue.FirstOrDefault(i => i.Title.Contains("사도신경")) ?? queue.FirstOrDefault(i => i.Kind == LiveItemKinds.Notice)),
                ("a PowerPoint deck", queue.FirstOrDefault(i => LiveItemKindMatcher.IsPowerPoint(i.Kind) && File.Exists(i.ContentPath))),
            ];
            foreach (var (kind, item) in kinds)
            {
                if (item == null) { Log("A079", $"NOTE no {kind} in the copy's worship list"); continue; }
                _vm.LoadQueue([item, new LiveQueueItem("song:a079q", "다음 곡", LiveItemKinds.Song) { Lyrics = "[1]\n다음 곡" }]);
                _vm.SelectedItem = _vm.Queue[0];
                bool deck = LiveItemKindMatcher.IsPowerPoint(item.Kind);
                var reading = Stopwatch.StartNew();
                while (deck && (_vm.PowerPoint.State != Axicultus.Wpf.Rendering.PowerPointPreviewState.Ready || _vm.PowerPoint.Thumbnails.Any(t => t.Image == null)) && reading.ElapsedMilliseconds < 90_000) await Idle(200);
                await Settle(800);
                if (!deck) await SlidesFilled();
                int count = deck ? _vm.PowerPoint.Thumbnails.Count : _vm.PreviewLyricsPages.Count;
                if (count < 3) { Log("A079", $"NOTE {kind} '{item.Title}' has {count} slide(s)"); continue; }
                // The Set and Info pages show for every kind of item (a deck's own tab stood over them; operator 2026-12-13).
                var pages = new List<string>();
                foreach (string tab in new[] { "Format", "Info", "Text" })
                {
                    typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Part<ToggleButton>("IndradioButton" + tab), null);
                    await Settle(300);
                    pages.Add(Part<FrameworkElement>("IndPanel").IsVisible ? "Set"
                        : Part<FrameworkElement>(deck ? "ClassicPreviewPowerPointSurface" : "flowLayoutPreviewLyrics").IsVisible ? "Preview"
                        : Part<FrameworkElement>("ClassicPreviewInfo").IsVisible ? "Info" : "none");
                }
                A079(pages.SequenceEqual(["Set", "Info", "Preview"]), $"{kind}: the Set, Info and Preview tabs show {string.Join(", ", pages)}");
                BitmapSource[] pictures = [.. (deck ? _vm.PowerPoint.Thumbnails.Select(t => t.Image) : SlideThumbs().Select(t => t.Image)).OfType<BitmapSource>().Select(Small)];
                int Nearest(out double off)
                {
                    off = 255;
                    if (!StripPictureDrawn(thumb)) return 0;
                    var shown = Small(AsWindowShowsIt(thumb));
                    double[] differences = [.. pictures.Select(picture => PictureDifference(picture, shown))];
                    off = differences.Min();
                    return Array.IndexOf(differences, off) + 1;
                }
                int Current() => deck ? _vm.PowerPoint.SlideNumber : _vm.LyricsPageIndex + 1;
                bool Shows(int slide) => Current() == slide && position.Text.Contains($"{slide}/{count}") && Nearest(out double off) == slide && off < 14;
                async Task<bool> Until(Func<bool> done, int ms)
                {
                    var watch = Stopwatch.StartNew();
                    while (!done() && watch.ElapsedMilliseconds < ms) await Idle(15);
                    return done();
                }
                void Go(int slide) { if (deck) _vm.GoToSlideCommand.Execute(slide); else _vm.GoToPreviewLyricsPageCommand.Execute(slide - 1); }
                void Click(ItemsControl list, int slide)
                {
                    list.UpdateLayout();
                    var button = VisualDescendants(list.ItemContainerGenerator.ContainerFromIndex(slide - 1)).OfType<Button>().First();
                    ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
                }
                var ways = new List<(string Way, Action<int> Pick)>
                {
                    ("a click in the list", slide => Click(Part<ItemsControl>(deck ? "ClassicPreviewPowerPointThumbnailGrid" : "flowLayoutPreviewLyrics"), slide)),
                    ("the slides row", slide => Click(slides, slide)),
                };
                if (!deck) ways.Add(("the keys", slide =>
                {
                    Go(slide == count ? count - 1 : 1);
                    for (int n = slide == count ? count - 1 : 1; n < slide; n++) _vm.NextLyricsPageCommand.Execute(null);
                }));
                // (each of the song's five verses is two pages: 1, 3 and 9 are the first of verses 1, 2 and 5)
                if (kind == "a song") ways.Add(("a jump to its section", slide => _vm.JumpToLyricsSectionCommand.Execute(((slide + 1) / 2).ToString())));
                foreach (var (way, pick) in ways)
                {
                    var said = new List<string>();
                    bool right = true;
                    long slowest = 0;
                    foreach (int slide in new[] { 1, 3, way.StartsWith("a jump") ? count - 1 : count })
                    {
                        Go(2);
                        await Until(() => Shows(2), 3000);
                        var watch = Stopwatch.StartNew();
                        pick(slide);
                        bool shown = await Until(() => Shows(slide), 3000);
                        slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
                        bool inView = PreviewLineShown(deck, out string where);
                        right &= shown && inView;
                        int near = Nearest(out double off);
                        said.Add($"{slide}: picture of {near} ({off:0.0} off) '{position.Text}' in {watch.ElapsedMilliseconds} ms, {where}");
                    }
                    A079(right && slowest < 1000, $"{kind}, slide 1, 3 and the last picked by {way}: {string.Join("; ", said)}");
                }
                SaveWindowPicture(_main, $"a079-picked-{kind.Split(' ')[^1]}.png");

                // The same item live, its slide turned: the preview stays. F8 sends the slide shown.
                Go(3);
                await Until(() => Shows(3), 3000);
                await Exec("CopyPreviewToOutputShortcutCommand", null, 1500);
                int sent = deck ? _vm.OutputPowerPoint.SlideNumber : _vm.OutputLyricsPages.ToList().FindIndex(page => page.IsCurrent) + 1;
                Go(count);
                await Until(() => Shows(count), 3000);
                await Exec("PreviousOutputSlideCommand", null, 1200);
                int live = deck ? _vm.OutputPowerPoint.SlideNumber : _vm.OutputLyricsPages.ToList().FindIndex(page => page.IsCurrent) + 1;
                A079(sent == 3 && live == 2 && Shows(count), $"{kind}: F8 on slide 3 puts slide {sent} in the output; slide {count} picked and the live one turned to {live}: the preview on {Current()}, '{position.Text}', its picture that slide's ({Shows(count)})");

                // A double click on the row starts the item at its first slide, and the preview goes there with it.
                Go(3);
                await Until(() => Shows(3), 3000);
                await Exec("WorshipListDoubleClickCommand", null, 2500);
                int started = deck ? _vm.Session.Current.PptSlideNumber : _vm.Session.Current.CurrentLyricsPageIndex + 1;
                bool first = await Until(() => Shows(1), 3000);
                A079(_vm.IsShowRunning && started == 1 && first, $"{kind}: slide 3 picked, then a double click on its row: live ({_vm.IsShowRunning}) at slide {started}, the preview on {Current()}, '{position.Text}', its picture that slide's ({first})");
                await Exec("StopLiveCommand", null, 1500);
            }
        }
        finally
        {
            _vm.IsSlidesRowOn = rowOn;
            _vm.IsItemSettingsPanelShown = pinned;
            _vm.LoadQueue(queue);
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(1000);
        }

        static bool PreviewLineShown(bool deck, out string how)
        {
            var list = Part<ItemsControl>(deck ? "ClassicPreviewPowerPointThumbnailGrid" : "flowLayoutPreviewLyrics");
            var scroll = Part<ScrollViewer>(deck ? "ClassicPreviewPowerPointSurface" : "ClassicPreviewInfo");
            object? current = deck ? _vm.PowerPoint.Thumbnails.FirstOrDefault(slide => slide.IsCurrent) : _vm.PreviewLyricsPages.FirstOrDefault(page => page.IsCurrent);
            if (current == null || list.ItemContainerGenerator.ContainerFromItem(current) is not FrameworkElement line) { how = "no highlighted line"; return false; }
            var at = line.TransformToAncestor(scroll).TransformBounds(new Rect(line.RenderSize));
            how = $"highlighted at {at.Top:0}-{at.Bottom:0} of {scroll.ViewportHeight:0}";
            return at.Top >= -1 && (at.Bottom <= scroll.ViewportHeight + 1 || at.Height > scroll.ViewportHeight);
        }
        static bool StripPictureDrawn(FrameworkElement thumb) => thumb.IsVisible && ((Border)thumb).Child is FrameworkElement { IsVisible: true } && thumb.ActualWidth > 1;
        static BitmapSource Small(BitmapSource picture)
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen()) context.DrawImage(picture, new Rect(0, 0, 96, 54));
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.Fant);
            var small = new RenderTargetBitmap(96, 54, 96, 96, PixelFormats.Pbgra32);
            small.Render(visual);
            return small;
        }
    }

    private static async Task A079Strip(string where)
    {
        var queue = _vm.Queue.ToList();
        var selected = _vm.SelectedItem;
        string longTitle = string.Concat(Enumerable.Repeat("아주 긴 예배 항목의 제목 ", 30));
        var drawn = new WriteableBitmap(160, 90, 96, 96, PixelFormats.Bgra32, null);
        drawn.Freeze();
        var places = new HashSet<(Rect, Rect)>();
        var seen = new List<string>();
        var faults = new List<string>();
        string nextTip = "", againTip = "", nextIcon = "", againIcon = "";
        try
        {
            _vm.LoadQueue([
                new LiveQueueItem("image:a079s", "짧음", "Image") { PreviewSource = drawn }, new LiveQueueItem("media:a079l", longTitle, LiveItemKinds.Media),
                new LiveQueueItem("song:a079a", longTitle, LiveItemKinds.Song) { Lyrics = "[1]\n한 절" }]);
            await Settle(500);
            Rect strip = At("nextStrip");
            foreach (var (name, index) in new[] { ("short, a picture", 0), ("long, no picture", 1), ("long, a song", 2), ("again", 2) })
            {
                _vm.SelectedItem = _vm.Queue[index];
                await Settle(700);
                if (name == "again") await Exec("CopyPreviewToOutputShortcutCommand", null, 900);
                var next = Part<Button>("nextSend");
                string icon = (next.Content as Axicultus.Wpf.Controls.FrmIcon)?.Icon ?? "(words)", tip = next.ToolTip as string ?? "";
                if (name == "again") (againTip, againIcon) = (tip, icon); else if (index == 1) (nextTip, nextIcon) = (tip, icon); // (under the caption tab a picked song or picture goes to the output while the show is off, for its steps: "again")
                places.Add((At("previousSend"), At("nextSend")));
                foreach (string part in new[] { "previousSend", "nextSend", "copySend", "showSend" })
                {
                    Rect home = _vm.IsItemSettingsPanelShown && part is "copySend" or "showSend" ? At("ItemSettingsBody") : strip; // a088: on the open panel's tab row
                    if (!home.Contains(At(part))) faults.Add($"{name}: {part} {At(part)} not whole in {home}");
                }
                Rect position = At("nextPosition"), title = At("nextTitle");
                if (position.Right > strip.Right + .5 || Part<TextBlock>("nextPosition").Text.Length > 0 && Math.Abs(position.Left - title.Right - 6) > 1) faults.Add($"{name}: the position {position} after the title {title}");
                seen.Add($"{name}: {At("previousSend")} {At("nextSend")}");
                if (index == 1) SaveWindowPicture(_main, $"a079-strip-long-{where}.png");
            }
        }
        finally
        {
            _vm.LoadQueue(queue);
            _vm.SelectedItem = selected != null && _vm.Queue.Contains(selected) ? selected : _vm.Queue[0];
            await Settle(500);
        }
        // (the picture after the buttons, or over them at the open panel's foot: then the words come next)
        Rect p = At("previousSend"), n = At("nextSend"), c = At("copySend"), w = At("showSend"), t = At(_vm.IsItemSettingsPanelShown && _main.FindName("nextRow") != null ? "nextHeading" : "nextThumb");
        double gap = n.Left - p.Right;
        string previousTip = Part<Button>("previousSend").ToolTip as string ?? "";
        // a088: with the panel open the row is previous, next and the words; copy and start the show stand right of the tabs.
        bool onTabs = _vm.IsItemSettingsPanelShown;
        bool inOrder = onTabs ? n.Right <= t.Left && gap > t.Left - n.Right && At("ItemSettingsTabs").Right <= c.Left && c.Right <= w.Left
            : n.Right <= c.Left && c.Right <= w.Left && w.Right <= t.Left && gap > c.Left - n.Right && gap > w.Left - c.Right && gap > t.Left - w.Right;
        A079(places.Count == 1 && faults.Count == 0 && p.Left < n.Left && inOrder && gap is > 0 and < 40
                && p.Size == n.Size && n.Size == c.Size && c.Size == w.Size && n.Width >= 28 && nextTip == UiText.Get("MainWindow", "NextSendButton") && againTip == UiText.Get("MainWindow", "SendAgainButton") && nextIcon != againIcon
                && previousTip == UiText.Get("MainWindow", "PreviousSendButton") && !previousTip.Contains('◂'),
            $"{where}, the strip: previous, next, {(onTabs ? "the words (copy and start the show on the tab row)" : "copy, start the show, the picture")} from the left, four icons of {n.Size} at one place: {string.Join("; ", seen)}; " +
            $"apart {gap:0} DIP (next to copy {c.Left - n.Right:0}, copy to start {w.Left - c.Right:0}, to the picture {t.Left - w.Right:0}); '{previousTip}', '{nextTip}' {nextIcon}, '{againTip}' {againIcon}; {string.Join("; ", faults)}");
    }

    // Each text on the strip, the panel's head and rail and the live title's band against what it stands on, as drawn: 4.5:1.
    private static void A079TextOnBars(string theme)
    {
        var said = new List<string>();
        bool readable = true;
        foreach (var text in new[] { "nextStrip", "itemSettingsItemName", "liveBadge", "itemSettingsRail", "OutputHeaderFrame" }
            .SelectMany(name => _main.FindName(name) is FrameworkElement part ? VisualDescendants(part).Prepend(part).OfType<TextBlock>() : [])
            .Where(text => text.IsVisible && text.Text.Trim().Length > 0 && text.IsEnabled))
        {
            if (text.Foreground is not SolidColorBrush ink) continue;
            Color? under = null;
            for (DependencyObject? at = text; at != null && under == null; at = VisualTreeHelper.GetParent(at))
                under = (at switch { Border b => b.Background, Panel p => p.Background, Control c => c.Background, _ => null }) is SolidColorBrush { Color.A: 255 } fill ? fill.Color : null;
            if (under is not { } ground) continue;
            double[] light = [.. new[] { Light(ink.Color), Light(ground) }.Order()];
            double ratio = (light[1] + .05) / (light[0] + .05);
            readable &= ratio >= 4.5;
            said.Add($"'{(text.Text.Length > 14 ? text.Text[..14] : text.Text)}' {ink.Color} on {ground} {ratio:0.0}");
        }
        A079(readable && said.Count >= 4, $"{theme}: the text on the strip, the panel's head and rail and the live band at least 4.5:1: {string.Join("; ", said)}");

        static double Light(Color colour)
        {
            static double Part(byte value) => value / 255.0 is var c && c <= .03928 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
            return .2126 * Part(colour.R) + .7152 * Part(colour.G) + .0722 * Part(colour.B);
        }
    }

    // A part of the window twice its size, for the icons.
    private static void GalleryCrop(string part, string name, string note)
    {
        var element = Part<FrameworkElement>(part);
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(_main).Handle;
        GetWindowRect(handle, out var window);
        using var whole = new System.Drawing.Bitmap(window.Right - window.Left, window.Bottom - window.Top);
        using (var graphics = System.Drawing.Graphics.FromImage(whole))
        {
            IntPtr dc = graphics.GetHdc();
            try { PrintWindow(handle, dc, 2); }
            finally { graphics.ReleaseHdc(dc); }
        }
        Point from = element.PointToScreen(new Point(0, 0)), to = element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight));
        var at = System.Drawing.Rectangle.FromLTRB((int)from.X - window.Left, (int)from.Y - window.Top, (int)to.X - window.Left, (int)to.Y - window.Top);
        using var twice = new System.Drawing.Bitmap(at.Width * 2, at.Height * 2);
        using (var graphics = System.Drawing.Graphics.FromImage(twice))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            graphics.DrawImage(whole, new System.Drawing.Rectangle(0, 0, twice.Width, twice.Height), at, System.Drawing.GraphicsUnit.Pixel);
        }
        twice.Save(Path.Combine(_galleryDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        GalleryManifest.AppendLine($"{name}.png\t{name}\t\t{note}");
    }

    // In the gallery phase: the whole main window on both tabs with the panel open, folded and floating, at the gallery's and
    // the least width; the strip and the band twice their size, in the light and the dark theme.
    private static async Task A079Windows()
    {
        Ctx("a079 windows");
        var theme = _sp.GetRequiredService<IThemeService>();
        var startTheme = theme.CurrentTheme;
        bool pinned = _vm.IsItemSettingsPanelShown;
        double width = _main.Width, order = 0;
        try
        {
            foreach (bool least in new[] { false, true })
                foreach (string panel in new[] { "open", "folded", "floating" })
                {
                    _vm.IsItemSettingsPanelShown = panel == "open";
                    await Idle(400);
                    _main.Width = least ? 300 : width; // (the window takes its least)
                    await Idle(800);
                    if (panel == "open" && !least) order = At("ClassicSourcePane").Width;
                    foreach (bool captions in new[] { false, true })
                    {
                        _main.ShowCaptionTab(captions);
                        await Idle(800);
                        if (panel == "floating") Push("itemSettingsRailTitle");
                        await Idle(500);
                        string where = $"{(captions ? "captions" : "live")}-{panel}{(least ? "-least" : "")}";
                        GalleryShot(_main, "MainWindow-a079-" + where, $"a079: the {(captions ? "caption" : "live")} tab, the item settings {panel}, {(least ? "the least width" : "the gallery's width")} ({_main.ActualWidth:0} DIP)");
                        if (panel == "floating") _main.TryHandlePeekKey(Key.Escape, ModifierKeys.None);
                        else await A079Strip(where);
                        Rect live = At("OutputColumnHost"), root = At("ClassicFrmMainConsole");
                        A079(live.Right <= root.Right + 1 && live.Width >= 339 && At("nextStrip").Right <= root.Right + 1, $"{where}: the live column {live} inside the window ({root.Right:0})");
                    }
                    _main.ShowCaptionTab(false);
                }
            await A079Columns(); // (at the least width)
            // a086: the panel opened in a window too narrow for it grows the window and the worship order keeps its width
            // there, so its share of what the panel leaves is another from then on, as after a drag of the splitter.
            double kept = At("ClassicSourcePane").Width, grown = At("ClassicFrmMainConsole").Width - 4;
            _main.Width = width;
            _vm.IsItemSettingsPanelShown = true;
            await Idle(800);
            double left = order * 4, panelAtStart = At("ClassicFrmMainConsole").Width - 4 - left; // (a quarter of what the panel left at the start)
            double expected = kept / (grown - panelAtStart) * left;
            A079(Math.Abs(At("ClassicSourcePane").Width - expected) < 1, $"the window narrow (the panel folded, opened there: the worship order {kept} DIP of {grown}) and wide again: " +
                $"the worship order's column {At("ClassicSourcePane").Width} DIP, the same share of what the panel leaves ({expected:0.#}; {order} before the panel was opened in the narrow window)");
            foreach (var colours in new[] { ColorTheme.Light, ColorTheme.Dark })
            {
                theme.ApplyTheme(colours);
                await Idle(1200);
                string name = colours.ToString().ToLowerInvariant();
                A079TextOnBars(name);
                _vm.IsItemSettingsPanelShown = false;
                await Idle(600);
                if (colours == ColorTheme.Light) GalleryCrop("nextStrip", "crop-strip-folded", "a079: the next strip under the live column, the panel folded, twice its size");
                A079TextOnBars(name + ", the panel folded");
                GalleryShot(_main, "MainWindow-a079-folded-" + name, "a079: the main window, the panel folded, " + name);
                _vm.IsItemSettingsPanelShown = true;
                await Idle(600);
                GalleryShot(_main, "MainWindow-a079-" + name, "a079: the main window, " + name);
                GalleryCrop("nextStrip", "crop-strip-" + name, "a079: the next strip twice its size, " + name);
                GalleryCrop("OutputHeaderFrame", "crop-band-" + name, "a079: the live title's band twice its size, " + name);
            }
        }
        finally
        {
            theme.ApplyTheme(startTheme);
            _main.ShowCaptionTab(false);
            _main.Width = width;
            _vm.IsItemSettingsPanelShown = pinned;
            await Idle(800);
        }
    }

    // Hidden over a restart: "a079set" hides the picture and folds the panel and leaves them; the next run with -KeepState
    // starts with "a079kept", which finds them so and puts them back.
    private static async Task A079Set()
    {
        Ctx("a079 set before the restart");
        A079StartWidth();
        bool shown = LivePictureShown;
        Push("livePictureButton");
        _vm.IsItemSettingsPanelShown = false;
        await Settle(800);
        string fault = LiveColumnFault();
        A079(shown && !LivePictureShown && fault == "", $"shown in a fresh copy ({shown}), hidden for the restart; {InPlace(fault)}");
    }

    private static async Task A079Kept()
    {
        Ctx("a079 kept after the restart");
        A079StartWidth();
        string fault = LiveColumnFault();
        SaveWindowPicture(_main, "a079-after-restart.png");
        A079(!LivePictureShown && !_vm.IsItemSettingsPanelShown && Part<FrameworkElement>("itemSettingsRail").IsVisible && fault == "",
            $"after a restart the picture is hidden and the panel folded, as left; {InPlace(fault)}");
        Push("livePictureButton");
        await Settle(800);
        var top = Part<RowDefinition>("OutputTopControlRow");
        var bottom = Part<RowDefinition>("OutputBottomScreenRow");
        string shownFault = LiveColumnFault();
        SaveWindowPicture(_main, "a079-after-restart-shown.png");
        A079(shownFault == "" && Math.Abs(top.ActualHeight - bottom.ActualHeight) < 1, $"shown, the split is the one the app starts with (halves: {top.ActualHeight:0}, {bottom.ActualHeight:0}); {InPlace(shownFault)}");
        _vm.IsItemSettingsPanelShown = true;
        await Settle(500);
    }
}
