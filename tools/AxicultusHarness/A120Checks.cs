// a120: what the operator sets and edits is there after a restart, in the real window. "a120set" makes a list with a row of
// a text file, edits the text, changes a default format, drags the two splitters and moves the window; the next run with
// -KeepState starts with "a120kept", which finds all of it. a120kept then looks at the questions at a close: the list that
// cannot be written, and the song, folder and info screen editors with an edit. Results are [A120] PASS/FAIL lines.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Axicultus.Module;
using Axicultus.Wpf;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private const string A120List = "99.a120", A120Text = "new words\nsecond line", A120Colour = "#123456";
    private static string A120File => Path.Combine(_work, "a120.txt");
    private static string A120ListPath => Path.Combine(_work, "Admin", "WorshipLists", "Json", A120List + ".json");
    private static string A120Places => Path.Combine(_work, "a120-places.txt");

    private static void A120(bool pass, string what) => Log("A120", $"{(pass ? "PASS" : "FAIL")} {what}");

    // The window, the source column and the live list, to a DIP.
    private static double[] A120Now()
        => [.. new[] { _main.Left, _main.Top, _main.Width, _main.Height, Part<ColumnDefinition>("ClassicSourceColumn").ActualWidth, Part<RowDefinition>("OutputTopControlRow").ActualHeight }.Select(value => Math.Round(value))];

    private static async Task A120Set()
    {
        Ctx("a120 set before the restart");
        var settings = _sp.GetRequiredService<ISettingsService>();
        await File.WriteAllTextAsync(A120File, "old words");
        _vm.AddTextFileItem(A120File, "old words");
        await _vm.SaveWorshipListAsync(A120List);
        await Settle(800);
        var row = _vm.Queue.Last(item => item.ContentPath == A120File);
        _vm.SelectedItem = row;
        bool edited = _vm.UpdateSelectedTextQueueItem(null, A120Text, "old words");
        A120(edited && (await File.ReadAllTextAsync(A120File)).ReplaceLineEndings("\n") == A120Text, $"the edited text is in the file ({edited}, \"{_vm.StatusText}\")");

        // Nobody saves here: the window writes the list when it is idle.
        _vm.AddTextItem("a120 written at idle");
        _vm.DefaultPanelHeight = 13;
        _vm.ApplyTextColorHexCommand.Execute(A120Colour);
        await Settle(1500);
        var list = ServiceListDocument.ReadJson(await File.ReadAllTextAsync(A120ListPath));
        A120(!_vm.HasPendingWorshipListSave && list.Items.Any(item => item.Text == "a120 written at idle") && list.FormatData.Contains("16=13>", StringComparison.Ordinal),
            $"the added row and the changed default format are in the list file at idle (pending {_vm.HasPendingWorshipListSave}, {list.Items.Count} rows)");

        _main.WindowState = WindowState.Normal;
        (_main.Left, _main.Top, _main.Width, _main.Height) = (_main.Left + 24, _main.Top + 16, _main.Width - 40, _main.Height - 30);
        await Settle(800);
        _vm.IsLivePictureShown = true; // (hidden in some profiles: no splitter then)
        await Settle(800);
        var before = A120Now();
        void Drag(GridSplitter splitter, double x, double y)
        {
            splitter.RaiseEvent(new DragStartedEventArgs(0, 0));
            splitter.RaiseEvent(new DragDeltaEventArgs(x, y));
            splitter.RaiseEvent(new DragCompletedEventArgs(x, y, false));
        }
        Drag(Part<Grid>("ClassicFrmMainConsole").Children.OfType<GridSplitter>().First(splitter => splitter.ResizeDirection == GridResizeDirection.Columns), 70, 0);
        Drag(Part<GridSplitter>("OutputSplitter"), 0, 60);
        await Settle(800);
        var left = A120Now();
        A120(left[4] > before[4] + 30 && left[5] > before[5] + 30, $"both splitters moved: {string.Join(' ', before)} -> {string.Join(' ', left)}");
        _vm.IsLivePictureShown = false; // the restart is with the picture hidden
        await Settle(800);
        await File.WriteAllTextAsync(A120Places, string.Join(' ', left.Append(A120Now()[5]))); // (last: the live list then)
        Log("INFO", $"text colour {_vm.ActiveTextColorHex}, settings {settings.Get(AxicultusSettingKeys.MainSourceColumnPercent)} {settings.Get(AxicultusSettingKeys.MainLiveListPercent)}");
    }

    private static async Task A120Kept()
    {
        Ctx("a120 kept after the restart");
        var row = _vm.Queue.FirstOrDefault(item => item.ContentPath == A120File);
        A120(_vm.CurrentWorshipListName == A120List && row?.Lyrics == A120Text && _vm.Queue.Any(item => item.Lyrics == "a120 written at idle"),
            $"the list \"{_vm.CurrentWorshipListName}\" opens with the edited text \"{row?.Lyrics?.Replace("\n", "/")}\" and the added row");
        A120(_vm.DefaultPanelHeight == 13 && _vm.ActiveTextColorHex.EndsWith(A120Colour[1..], StringComparison.OrdinalIgnoreCase),
            $"the default formats are as changed (panel height {_vm.DefaultPanelHeight}, text colour {_vm.ActiveTextColorHex})");
        double[] left = [.. (await File.ReadAllTextAsync(A120Places)).Split(' ').Select(double.Parse)];
        double hidden = A120Now()[5];
        A120(!_vm.IsLivePictureShown && Math.Abs(hidden - left[^1]) <= 25, $"the live picture is still hidden ({!_vm.IsLivePictureShown}) and the live list has the height it had then ({left[^1]} -> {hidden}; {left[5]} with the picture)");
        _vm.IsLivePictureShown = true;
        await Settle(800);
        double[] now = A120Now();
        // The splitters are kept to a whole percent of their area.
        double[] slack = [1, 1, 1, 1, _main.ActualWidth / 100, _main.ActualHeight / 100];
        A120(left.Zip(now, (a, b) => Math.Abs(a - b)).Zip(slack, (gap, most) => gap <= most).All(ok => ok), $"the window and both splitters are as left: {string.Join(' ', left)} -> {string.Join(' ', now)}");
        SaveWindowPicture(_main, "a120-after-restart.png");

        string policy = _dialogPolicy;
        try
        {
            Ctx("a120 close with a list that cannot be written");
            _dialogPolicy = "cancel";
            using (new FileStream(A120ListPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                _vm.AddTextItem("a120 while the file is held");
                await Settle(1500);
                bool pending = _vm.HasPendingWorshipListSave;
                string told = _vm.StatusText;
                int asked = A120Dialogs();
                _main.Close();
                await Settle(2500);
                A120(pending && A120Dialogs() > asked && _main.IsVisible, $"the change stays pending ({pending}, \"{told}\"), the close asks and No keeps the window ({_main.IsVisible})");
            }
            _vm.AddTextItem("a120 after the file is free");
            await Settle(1500);
            var list = ServiceListDocument.ReadJson(await File.ReadAllTextAsync(A120ListPath));
            A120(!_vm.HasPendingWorshipListSave && list.Items.Any(item => item.Text == "a120 while the file is held"), "the next edit writes both rows");

            var song = _sp.GetRequiredService<SongEditorWindow>();
            await A120Editor(song, () => ((SongEditorViewModel)song.DataContext).Title = "a120");
            var folder = _sp.GetRequiredService<FolderEditorWindow>();
            await A120Editor(folder, () => ((FolderEditorViewModel)folder.DataContext).Name = "a120");
            var store = _sp.GetRequiredService<IInfoScreenStore>();
            var notice = new NoticeScreenViewModel((_, _) => false, () => { }, null, store);
            await A120Editor(new NoticeScreenWindow(notice), () => notice.Text = "a120");

            Ctx("a120 info screen saved by the question");
            var again = new NoticeScreenViewModel((_, _) => false, () => { }, null, store) { Text = "a120 saved at the close" };
            var window = new NoticeScreenWindow(again) { Owner = _main };
            Hold(window, true);
            window.Show();
            await Settle(500);
            _dialogPolicy = "yes";
            window.Close();
            await Settle(1500);
            bool stayed = window.IsVisible; // (no name yet)
            again.NewScreenName = "a120";
            window.Close();
            await Settle(1500);
            string esi = Path.Combine(_work, "InfoScreens", "a120.esi");
            A120(stayed && !window.IsVisible && File.Exists(esi) && (await File.ReadAllTextAsync(esi)).Contains("a120 saved at the close", StringComparison.Ordinal),
                $"Yes without a name keeps the window ({stayed}), with one the .esi is written and the window closes ({!window.IsVisible})");
            Hold(window, false);
        }
        finally { _dialogPolicy = policy; }
    }

    private static int A120Dialogs() { lock (Gate) return _dialogs; }

    // Closed without an edit there is no question; with one, Cancel keeps the window and No closes it.
    private static async Task A120Editor(Window window, Action edit)
    {
        Ctx("a120 close question of " + window.GetType().Name);
        window.Owner = _main;
        Hold(window, true);
        window.Show();
        await Settle(800);
        edit();
        int asked = A120Dialogs();
        _dialogPolicy = "cancel";
        window.Close();
        await Settle(1500);
        bool kept = window.IsVisible && A120Dialogs() == asked + 1;
        _dialogPolicy = "no";
        window.Close();
        await Settle(1500);
        A120(kept && !window.IsVisible && A120Dialogs() == asked + 2, $"{window.GetType().Name}: Cancel keeps the edit ({kept}), No closes ({!window.IsVisible}); {A120Dialogs() - asked} question(s)");
        Hold(window, false);
    }
}
