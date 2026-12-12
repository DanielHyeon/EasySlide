// a073 (live view stage 2, the WinForms Stage2Checks' mirror): no preview column, its picture laid out off-screen; the live
// column the whole width; Ctrl+[ does nothing; the three send ways in the Output menu and under the strip's ▾, and F8; the
// session notes under the worship order; the edit button; the verse marks, the big picture in a thumbnail's tooltip and the
// preview slide's position by the strip's title. The edit button is not pressed (its editor is a modal window). Results are
// [LIVEVIEW] PASS/FAIL lines.
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Axicultus.Core;
using Axicultus.Wpf;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static async Task Stage2Checks(Action<bool, string> Check, Func<string> State)
    {
        T Named<T>(string name) where T : class => (T)_main.FindName(name);
        var settings = _sp.GetRequiredService<ISettingsService>();
        var shortcuts = _sp.GetRequiredService<ShortcutRegistry>();
        var slides = Named<ItemsControl>("nextSlides");
        bool OutputIs(LiveQueueItem item) => _vm.OutputItem?.Id == item.Id;
        void Invoke(FrameworkElement item)
        {
            if (UIElementAutomationPeer.CreatePeerForElement(item).GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke) invoke.Invoke();
        }
        async Task<bool> Filled()
        {
            var watch = Stopwatch.StartNew();
            while (_main.NextSlidesFillTime == null && watch.ElapsedMilliseconds < 60_000) await Idle(100);
            await Settle(300);
            return _main.NextSlidesFillTime != null;
        }

        // ---- no column; the live column the whole width; the preview picture laid out off-screen; Ctrl+[ does nothing ----
        Ctx("liveview stage2 column");
        _vm.SelectedItem = _vm.Queue[1];
        await Settle(1500);
        var console = Named<FrameworkElement>("ClassicRightConsole");
        var outputHost = Named<FrameworkElement>("OutputColumnHost");
        var sceneHost = Named<FrameworkElement>("PreviewSceneHost");
        var scene = Named<FrameworkElement>("ClassicPreviewScene");
        var gone = new[] { "PreviewSplit", "previewRail", "previewToggle", "previewPeekFrame", "ClassicPreviewColumn", "Menu_PreviewPane" }.Where(n => _main.FindName(n) != null).ToList();
        bool stripPictureOk = StripPictureShown(out string stripPicture);
        bool column = gone.Count == 0 && outputHost.ActualWidth >= console.ActualWidth - Named<FrameworkElement>("ItemSettingsPanel").ActualWidth - 1 && sceneHost.ActualWidth == 0 && scene.ActualWidth == 960
            && Named<FrameworkElement>("nextSlidesScroll").IsVisible && stripPictureOk;
        bool panelBefore = _vm.IsItemSettingsPanelShown, savedBefore = settings.Get(AxicultusSettingKeys.MainPreviewPaneShown);
        bool taken = _main.TryHandlePeekKey(Key.OemOpenBrackets, ModifierKeys.Control);
        await Settle(500);
        bool nothing = taken && _vm.IsItemSettingsPanelShown == panelBefore && settings.Get(AxicultusSettingKeys.MainPreviewPaneShown) == savedBefore && !_vm.IsPeekOpen;
        SaveWindowPicture(_main, "liveview-a073.png");
        Check(column && nothing,
            $"no preview column (left: {string.Join(", ", gone)}); the live column {outputHost.ActualWidth:0} of {console.ActualWidth:0} DIP; the preview picture " +
            $"{scene.ActualWidth:0}x{scene.ActualHeight:0} DIP in a {sceneHost.ActualWidth:0} DIP host; the next slides shown, the strip picture too (a076: {stripPicture}) ({column}); " +
            $"Ctrl+[ taken and nothing changed ({nothing})");

        // ---- D1: the Output menu's three send ways, the strip's icons (a081), and F8 ----
        Ctx("liveview stage2 send ways");
        var menu = new[] { "Menu_CopyToOutput", "Menu_CopyToOutputMoveNext", "Menu_CopyToOutputStartShow" }.Select(Named<MenuItem>).ToArray();
        var outputMenu = (ItemsControl)menu[0].Parent;
        int after = outputMenu.Items.IndexOf(Named<MenuItem>("Menu_SendPreviousItem"));
        bool listed = menu.Select(m => outputMenu.Items.IndexOf(m)).SequenceEqual(Enumerable.Range(after + 1, 3)) && menu[0].InputGestureText == "F8";
        _vm.SelectedItem = _vm.Queue[1];
        await Settle(1000);
        Invoke(menu[0]);
        await Settle(2000);
        bool copied = OutputIs(_vm.Queue[1]) && ReferenceEquals(_vm.SelectedItem, _vm.Queue[1]);
        string afterCopy = State();
        _vm.SelectedItem = _vm.Queue[0];
        await Settle(1000);
        // a081: copy and move on is the strip's next icon; copy and start the show have icons of their own.
        bool opened = new[] { "copySend", "showSend" }.All(n => Named<Button>(n).IsVisible && Named<Button>(n).IsEnabled);
        Invoke(Named<Button>("nextSend"));
        await Settle(2000);
        bool movedOn = OutputIs(_vm.Queue[0]) && ReferenceEquals(_vm.SelectedItem, _vm.Queue[1]);
        string afterMove = State();
        _vm.SelectedItem = _vm.Queue[2];
        await Settle(1000);
        bool f8 = shortcuts.TryHandle(Key.F8, ModifierKeys.None);
        await Settle(2000);
        f8 &= OutputIs(_vm.Queue[2]);
        _vm.SelectedItem = _vm.Queue[1];
        await Settle(1000);
        Invoke(menu[2]);
        await Settle(3000);
        bool started = OutputIs(_vm.Queue[1]) && _vm.Session.Current.State != Axicultus.Wpf.Controls.LiveState.Off;
        Check(listed && copied && opened && movedOn && f8 && started,
            $"the three ways follow Shift+F11 in the Output menu, F8 shown ({listed}); copy to output sends row 2 and keeps it picked ({copied}: {afterCopy}); " +
            $"the copy and start-the-show icons shown and enabled ({opened}); the next icon sends row 1 and picks row 2 ({movedOn}: {afterMove}); F8 sends row 3 ({f8}); " +
            $"copy and start the show sends row 2 live ({started}): " + State());

        // ---- D2: the session notes under the worship order ----
        Ctx("liveview stage2 notes");
        var queueList = Logical(_main).OfType<ListView>().First(l => l.Name == "QueueList");
        var strip = Logical(_main).OfType<TextBox>().First(t => t.Name == "SessionNotesStrip");
        bool notesBefore = _vm.IsSessionNotesShown;
        _vm.IsSessionNotesShown = true;
        await Settle(800);
        double below = strip.TranslatePoint(new Point(0, 0), queueList).Y;
        bool shown = strip.IsVisible && strip.IsReadOnly && strip.ActualHeight is > 79 and < 81 && below >= queueList.ActualHeight - 1 && strip.Text == (_vm.CurrentSessionNotes ?? "");
        SaveWindowPicture(_main, "liveview-a073-notes.png");
        _vm.IsSessionNotesShown = false;
        await Settle(800);
        bool hidden = !strip.IsVisible;
        _vm.IsSessionNotesShown = notesBefore;
        await Settle(300);
        Check(shown && hidden,
            $"the memo shows under the worship order ({shown}: {strip.ActualHeight:0} DIP, {below:0} DIP below the list's top, list {queueList.ActualHeight:0}; " +
            $"'{Trim(strip.Text, 30)}'), and hides ({hidden})");

        // ---- D4: the edit button ----
        Ctx("liveview stage2 edit");
        var edit = Named<Button>("itemSettingsEdit");
        _vm.SelectedItem = _vm.Queue[1];
        await Settle(800);
        Check(edit.IsVisible && edit.IsEnabled && _vm.PreviewPanelItem is not null && edit.ToolTip is string { Length: > 0 },
            $"the item settings header's edit button is shown and enabled with a picked row ('{edit.ToolTip}'); not pressed (a modal editor)");

        // ---- D5-D7: the verse marks, the big picture in the tooltip, the position ----
        Ctx("liveview stage2 marks");
        // A song of two marked sections: a worship list row, else a library song opened in the preview (its click,
        // PreviewLibrarySong; the copy's list holds readings of one section). D5 is not left unchecked: none fails.
        string? song = null;
        bool Sections() => _vm.PreviewLyricsPages.Count(p => VerseMarks.ForHeading(p.SectionHeading).Length > 0) >= 2;
        foreach (var row in _vm.Queue.Where(r => LiveItemKindMatcher.IsSong(r.Kind)))
        {
            _vm.SelectedItem = row;
            await Settle(800);
            if (Sections()) { song = $"{row.Title} (worship list)"; break; }
        }
        if (song is null)
        {
            foreach (var librarySong in _vm.Library.Songs.Take(40).ToList())
            {
                _vm.PreviewLibrarySong(librarySong);
                await Settle(500);
                if (Sections()) { song = $"{librarySong.Title} (library)"; break; }
            }
        }
        if (song is null) { Check(false, $"no song of two marked sections in the worship list or the library's first {Math.Min(40, _vm.Library.Songs.Count)}: the verse marks are not checked"); return; }
        bool filled = await Filled();
        var thumbs = slides.Items.OfType<NextSlideThumb>().ToList();
        var pages = _vm.PreviewLyricsPages;
        bool marked = filled && thumbs.Count == pages.Count && thumbs.Select(t => t.VerseMark).SequenceEqual(pages.Select(p => VerseMarks.ForHeading(p.SectionHeading)))
            && thumbs[0].VerseMark.Length > 0;
        slides.UpdateLayout();
        var first = (FrameworkElement)slides.ItemContainerGenerator.ContainerFromIndex(0);
        bool markShown = VisualDescendants(first).OfType<TextBlock>().Any(t => t.Name == "nextSlideVerseMark" && t.IsVisible && t.Text == thumbs[0].VerseMark);
        var button = VisualDescendants((FrameworkElement)slides.ItemContainerGenerator.ContainerFromIndex(Math.Min(1, thumbs.Count - 1))).OfType<Button>().First();
        var opening = (ToolTipEventArgs)Activator.CreateInstance(typeof(ToolTipEventArgs), BindingFlags.Instance | BindingFlags.NonPublic, null, [true], null)!;
        typeof(MainWindow).GetMethod("NextSlide_ToolTipOpening", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_main, [button, opening]);
        var zoom = button.ToolTip is ToolTip { Content: Panel { Children: [Image image, ..] } } ? image : null;
        bool big = zoom is { Width: 320, Source: BitmapSource { PixelWidth: >= 320 } };
        var position = Named<TextBlock>("nextPosition");
        bool positioned = position.Text == _vm.PreviewNavigationPositionLabel && position.Text.Contains('/') && position.IsVisible;
        SaveWindowPicture(_main, "liveview-a073-marks.png");
        Check(marked && markShown && big && positioned,
            $"'{song}': the thumbnails carry their section marks [{string.Join(",", thumbs.Select(t => t.VerseMark))}] ({marked}), shown on the first ({markShown}); " +
            $"slide 2's tooltip draws it 320 DIP wide ({big}: {(zoom?.Source as BitmapSource)?.PixelWidth} px); the strip shows '{position.Text}' ({positioned})");
        _vm.ShowWorshipSelectionPreview(); // (the worship list's row in the preview again, after a library song)
        await Settle(500);
    }
}
