using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Shell;

namespace Axicultus.Wpf.Composites;

/// <summary>
/// LIVE badge of a worship-list row: inputs [the row, MainViewModel.LiveRow]. The row itself is compared, not its
/// id, so that only one of two rows of the same song carries the badge.
/// </summary>
public sealed class LiveRowBadgeConverter : System.Windows.Data.IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        => values is { Length: >= 2 } && values[0] is LiveQueueItem row && ReferenceEquals(row, values[1])
            ? Visibility.Visible
            : Visibility.Collapsed;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>
/// WorshipListPanel — 계획서 §5.2 재사용 컴포지트(예배 순서 목록 패널).
///
/// View만 분리한 UserControl이다. ViewModel은 호스트에서 상속되는 DataContext
/// (MainViewModel)를 그대로 사용하므로, 바인딩은 MainWindow 인라인 시절과 100% 동일하다.
/// 드래그-드롭 재정렬(§7.5 P1)만 코드비하인드에서 처리한다 — 드래그는 STA 입력 제스처라
/// 단위 테스트가 어렵고, 실제 순서 변경 로직은 테스트된 <see cref="MainViewModel.MoveQueueItem"/>에 위임한다
/// (자동회전 DispatcherTimer 와 동일한 "View=제스처, VM=로직" 분리).
/// </summary>
public partial class WorshipListPanel : UserControl
{
    // 드래그 시작 후보 지점(왼쪽 버튼 누른 위치)과 드래그 대상 항목. 임계 거리 이전엔 단순 클릭으로 둔다.
    private Point _dragStartPoint;
    private LiveQueueItem? _dragCandidate;
    private bool _refreshingSessionCombo;

    // The drag over the list: whether its files can go in is asked once for each data object, not at every move.
    private IDataObject? _checkedDropData;
    private bool _checkedDropDataGoesIn;
    private bool _dragOverList;
    private bool _dragLeftOwnRow; // the drag of a row of this list has been on another row or outside the list
    private double _pressedTop;   // the pressed row's place at the press
    private double _pressedBottom;
    private DataObject? _rowDrag; // what the running drag of a row of this list carries
    private double _dragY;        // the pointer's height at the last drag event
    private LiveQueueItem? _draggedRow;

    // Held at the top (-1) or bottom (1) edge on this row since then. The timer runs only while something that can go in is
    // over the list: a pointer that rests need not send drag events.
    private int _edge;
    private int _edgeRow;
    private long _edgeSince;
    internal readonly DispatcherTimer EdgeTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    internal Func<long> TickCount = static () => Environment.TickCount64; // (the tests set the time)
    private bool _buttonWasDown; // at the last drag event (a drag by touch may hold no mouse button)
    internal Func<bool> PointerOverList;
    internal Func<bool> MouseButtonDown = static () => ((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8000) != 0;

    public event RoutedEventHandler? AddSelectedSourceRequested;
    public event RoutedEventHandler? ManageWorshipListsRequested;
    public event RoutedEventHandler? OpenSessionNotesRequested;
    public event RoutedEventHandler? EditSelectedItemRequested;

    public WorshipListPanel()
    {
        InitializeComponent();
        PointerOverList = CursorIsOverList;
        EdgeTimer.Tick += EdgeTimer_Tick;
        Unloaded += (_, _) => EndDropPlace();
        // A dragged row whose object is replaced (a Word row when its document has been read) is followed.
        ((INotifyCollectionChanged)QueueList.Items).CollectionChanged += (_, e) =>
        {
            if (e.Action != NotifyCollectionChangedAction.Replace || _rowDrag?.GetData(typeof(LiveQueueItem)) is not LiveQueueItem row
                || !ReferenceEquals(e.OldItems?[0], row) || e.NewItems?[0] is not LiveQueueItem now) return;
            _rowDrag.SetData(typeof(LiveQueueItem), now);
            if (_draggedRow is not null) _draggedRow = now;
        };
        // The list is multi-select; removal acts on every selected row, as FrmMain does.
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is MainViewModel viewModel)
                viewModel.SelectedQueueRows = () => [.. QueueList.SelectedItems.OfType<LiveQueueItem>()];
        };
    }

    private void WL_Add_Click(object sender, RoutedEventArgs e)
    {
        AddSelectedSourceRequested?.Invoke(this, e);
        e.Handled = true;
    }

    private void WL_Manage_Click(object sender, RoutedEventArgs e)
    {
        ManageWorshipListsRequested?.Invoke(this, e);
        e.Handled = true;
    }

    private void WL_Notes_Click(object sender, RoutedEventArgs e)
    {
        OpenSessionNotesRequested?.Invoke(this, e);
        e.Handled = true;
    }

    private void WL_Word_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (viewModel.Queue.Count == 0)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                UiText.Get("WorshipListPanel", "EmptyListNoDocument"),
                UiText.Get("WorshipListPanel", "GenerateRtf"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            e.Handled = true;
            return;
        }

        var documentName = string.IsNullOrWhiteSpace(viewModel.CurrentWorshipListName)
            ? UiText.Get("WorshipListPanel", "DefaultDocumentName")
            : viewModel.CurrentWorshipListName;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = UiText.Get("WorshipListPanel", "GenerateRtf"),
            DefaultExt = ".rtf",
            Filter = UiText.Get("WorshipListPanel", "FilterRtf") + " (*.rtf)|*.rtf|" + UiText.Get("WorshipListPanel", "FilterAllFiles") + " (*.*)|*.*",
            FileName = BuildWorshipListExportFileName(documentName),
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            var rtf = WorshipListRtfExporter.BuildRtf(documentName, viewModel.Queue.ToArray());
            try
            {
                File.WriteAllText(dialog.FileName, rtf, new UTF8Encoding(false));
                viewModel.StatusText = UiText.Format("WorshipListPanel", "RtfSaved", dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The target is often still open in Word.
                viewModel.StatusText = UiText.Format("WorshipListPanel", "RtfSaveFailed", ex.Message);
            }
        }

        e.Handled = true;
    }

    private static string BuildWorshipListExportFileName(string name)
    {
        var safe = string.IsNullOrWhiteSpace(name) ? UiText.Get("WorshipListPanel", "DefaultDocumentName") : name.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(invalid, '_');
        }

        return safe.EndsWith(".rtf", StringComparison.OrdinalIgnoreCase) ? safe : $"{safe}.rtf";
    }

    private async void WL_Open_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (viewModel.RefuseListEdit()) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiText.Get("WorshipListPanel", "AddExternalFileTitle"),
            Filter = UiText.Get("WorshipListPanel", "FilterValidExternal") + " (*.ppt;*.pptx;*.doc;*.docx;*.txt;*.esi;*.esw;*.json)|*.ppt;*.pptx;*.doc;*.docx;*.txt;*.esi;*.esw;*.json"
                + "|" + SourceFileExtensions.DialogFilter("PowerPoint", SourceFileExtensions.PowerPoint)
                + "|" + UiText.Get("WorshipListPanel", "FilterWordDocuments") + " (*.doc;*.docx)|*.doc;*.docx"
                + "|" + UiText.Get("WorshipListPanel", "FilterTextInfoScreen") + " (*.txt;*.esi)|*.txt;*.esi"
                + "|" + UiText.Get("WorshipListPanel", "FilterWorshipLists") + " (*.esw;*.json)|*.esw;*.json"
                + "|" + viewModel.MediaDialogFilter(UiText.Get("WorshipListPanel", "FilterMedia"))
                + "|" + UiText.Get("WorshipListPanel", "FilterAllFiles") + " (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = true,
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        await AddExternalFilesFromToolbarAsync(viewModel, dialog.FileNames).ConfigureAwait(true);
        e.Handled = true;
    }

    private static async Task AddExternalFilesFromToolbarAsync(MainViewModel viewModel, IReadOnlyList<string> fileNames)
    {
        foreach (var fileName in fileNames)
        {
            var extension = Path.GetExtension(fileName).ToLowerInvariant();
            if (extension is ".doc" or ".docx")
            {
                await AddWordDocumentAsync(viewModel, fileName).ConfigureAwait(true);
            }
            else if (extension is ".txt" or ".esi")
            {
                await AddTextFileAsNoticeAsync(viewModel, fileName).ConfigureAwait(true);
            }
            else
            {
                viewModel.AddExternalFiles(new[] { fileName });
            }
        }
    }

    private static async Task AddWordDocumentAsync(MainViewModel viewModel, string fileName)
    {
        viewModel.StatusText = UiText.Get("WorshipListPanel", "ReadingWordDocument");
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);

        var documentText = new OfficeLib.WordDoc().GetContents(fileName);
        viewModel.AddWordTextItem(documentText);
    }

    private static async Task AddTextFileAsNoticeAsync(MainViewModel viewModel, string fileName)
    {
        try
        {
            var fileContents = await File.ReadAllTextAsync(fileName).ConfigureAwait(true);
            viewModel.AddTextFileItem(fileName, ExtractLegacyInfoScreenText(fileContents));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            viewModel.StatusText = UiText.Format("WorshipListPanel", "TextFileReadFailed", ex.Message);
        }
    }

    private static string ExtractLegacyInfoScreenText(string text)
    {
        try
        {
            var document = XDocument.Parse(text, LoadOptions.PreserveWhitespace);
            var item = document.Descendants().FirstOrDefault(element =>
                string.Equals(element.Name.LocalName, "Item", StringComparison.OrdinalIgnoreCase));
            var contents = item?.Elements().FirstOrDefault(element =>
                string.Equals(element.Name.LocalName, "Contents", StringComparison.OrdinalIgnoreCase))?.Value.Trim();
            if (!string.IsNullOrWhiteSpace(contents))
            {
                return NormalizeLegacyInfoScreenText(contents);
            }
        }
        catch (System.Xml.XmlException)
        {
        }

        return NormalizeLegacyInfoScreenText(text);
    }

    private static string NormalizeLegacyInfoScreenText(string text)
    {
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (!normalized.StartsWith('['))
        {
            return normalized;
        }

        var close = normalized.IndexOf(']', StringComparison.Ordinal);
        return close >= 0 && close < normalized.Length - 1
            ? normalized[(close + 1)..].TrimStart('\n')
            : normalized;
    }

    // 예배 순서 목록에 포커스가 있을 때 Delete 키 = 선택 항목 제거(목록 삭제 표준 키). 판단은 순수 WorshipListKeyMap,
    // 실제 제거는 검증된 VM.RemoveSelectedItemCommand 에 위임. 컨트롤 레벨 KeyDown 이라 검색창 등 다른 입력의 Delete 는 안 가로챈다.
    private void QueueList_KeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (Axicultus.Wpf.Input.WorshipListKeyMap.IsRemoveSelectedItem(e.Key, Keyboard.Modifiers)
            && viewModel.RemoveSelectedItemCommand.CanExecute(null))
        {
            viewModel.RemoveSelectedItemCommand.Execute(null);
            e.Handled = true;
        }
    }

    // 세션 콤보를 열 때 저장된 예배 순서 목록을 새로고침한다(저장·삭제가 다른 창에서 일어나도 항상 최신 목록을 보여 주기 위해).
    // 새로고침 로직은 검증된 VM.RefreshSavedWorshipListNames 가, 여기선 "콤보 열림" 제스처만 감지한다.
    private void SessionCombo_DropDownOpened(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            _refreshingSessionCombo = true;
            try
            {
                viewModel.RefreshSavedWorshipListNames();
            }
            finally
            {
                _refreshingSessionCombo = false;
            }
        }
    }

    private void SessionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshingSessionCombo
            || !ReferenceEquals(e.OriginalSource, sender)
            || e.AddedItems.Count == 0
            || sender is not ComboBox { IsKeyboardFocusWithin: true })
        {
            return;
        }

        if (TryLoadSelectedWorshipList())
        {
            e.Handled = true;
        }
    }

    private void SessionCombo_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return && TryLoadSelectedWorshipList())
        {
            e.Handled = true;
        }
    }

    private void SessionCombo_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TryLoadSelectedWorshipList())
        {
            e.Handled = true;
        }
    }

    private bool TryLoadSelectedWorshipList()
    {
        if (DataContext is not MainViewModel viewModel
            || !viewModel.LoadSelectedWorshipListCommand.CanExecute(null))
        {
            return false;
        }

        viewModel.LoadSelectedWorshipListCommand.Execute(null);
        return true;
    }

    private void CMenuWorship_Opened(object sender, RoutedEventArgs e)
    {
        var selected = QueueList.SelectedItem as LiveQueueItem;
        CMenuWorship_Edit.Header = MainWindow.EditItemMenuHeader(selected?.Title);
        CMenuWorship_Edit.IsEnabled = !string.IsNullOrEmpty(selected?.Title);
        bool mediaSelected = QueueList.SelectedItems.Count == 1 && selected != null && LiveItemKindMatcher.IsMedia(selected.Kind);
        CMenuWorship_Play.IsEnabled = mediaSelected;
        CMenuWorship_PlayOnOutput.IsEnabled = mediaSelected;
    }

    private void CMenuWorship_Clear_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.RefuseListEdit()) return;
        var owner = Window.GetWindow(this);
        if (vm.Queue.Count == 0 || string.IsNullOrWhiteSpace(vm.CurrentWorshipListName))
        {
            MessageBox.Show(owner, UiText.Get("WorshipListPanel", vm.Queue.Count == 0 ? "ListAlreadyEmpty" : "NoListLoaded"), UiText.Get("WorshipListPanel", "ClearWorshipList"));
            return;
        }
        if (MessageBox.Show(owner, UiText.Format("WorshipListPanel", "ClearListConfirm", vm.CurrentWorshipListName),
                UiText.Get("WorshipListPanel", "ClearWorshipList"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            vm.ArchiveAndClearCurrentWorshipList();
    }

    internal void FocusQueue() => QueueList.Focus();

    private void CMenuWorship_SelectAll_Click(object sender, RoutedEventArgs e)
    {
        QueueList.SelectAll();
        QueueList.Focus();
        e.Handled = true;
    }

    private void CMenuWorship_UnselectAll_Click(object sender, RoutedEventArgs e)
    {
        QueueList.SelectedItems.Clear();
        QueueList.Focus();
        e.Handled = true;
    }

    private void CMenuWorship_Edit_Click(object sender, RoutedEventArgs e)
    {
        EditSelectedItemRequested?.Invoke(this, e);
        e.Handled = true;
    }

    private async void CMenuWorship_AddUsages_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            await viewModel.AddWorshipListSongsToUsagesAsync().ConfigureAwait(true);
        }

        e.Handled = true;
    }

    // 왼쪽 버튼 누름: 어느 항목 위인지 기억하되, 아직 드래그는 시작하지 않는다(클릭/선택과 공존).
    private void QueueList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
        PressAt(e.GetPosition(QueueList));
        // FrmMain WorshipList_MouseUp reloads the preview on every click. Clicking the row that is already
        // selected changes no selection here, so a library or praise-book preview is dropped explicitly.
        if (_dragCandidate is not null && DataContext is MainViewModel viewModel && ReferenceEquals(_dragCandidate, viewModel.SelectedItem))
        {
            viewModel.ShowWorshipSelectionPreview();
            _dragCandidate = viewModel.SelectedItem; // (another object when its text file was written since)
        }
    }

    internal void PressAt(Point point)
    {
        _dragCandidate = ItemFromPoint(point);
        var (row, top, height) = RowAt(point.Y);
        // The lowest row in sight owns the list's bottom edge too: when it is cut off, the press puts the next row there.
        (_pressedTop, _pressedBottom) = (top, row == RowAt(double.MaxValue).Row ? double.PositiveInfinity : top + height);
    }

    // The start of the drag of the pressed row: what it carries.
    internal DataObject BeginRowDrag()
    {
        _dragLeftOwnRow = false;
        return _rowDrag = new DataObject(typeof(LiveQueueItem), _dragCandidate!);
    }

    // 우클릭 메뉴 대상도 FrmMain처럼 "마우스 아래 항목"으로 맞춘다. 기존 선택과 다른 항목을 우클릭해도 Edit/Play가 그 행에 적용된다.
    private void QueueList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var item = ItemFromPoint(e.GetPosition(QueueList));
        // The context menu acts on the preview item: a right-click on the selected row shows that row again.
        if (item is not null && DataContext is MainViewModel current && ReferenceEquals(item, current.SelectedItem))
        {
            current.ShowWorshipSelectionPreview();
            item = current.SelectedItem; // (another object when its text file was written since)
        }

        if (item is null || QueueList.SelectedItems.Contains(item))
        {
            return;
        }

        QueueList.SelectedItem = item;
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.SelectedItem = item;
        }
    }

    // 임계 거리 이상 움직이면 드래그를 시작 — 항목 인스턴스를 데이터로 실어 보낸다.
    private void QueueList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is null)
        {
            return;
        }

        var moved = e.GetPosition(null) - _dragStartPoint;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var data = BeginRowDrag();
        try
        {
            DragDrop.DoDragDrop(QueueList, data, DragDropEffects.Move);
        }
        finally
        {
            _dragCandidate = null; // 드래그가 끝나면(드롭/취소) 후보 해제
            _rowDrag = null;
            EndDropPlace();
        }
    }

    // 드래그가 목록 위를 지날 때 커서로 드롭 가능함을 알린다(운영자 확신·UX).
    //  - 큐 항목(LiveQueueItem) = 재정렬(Move), 성경 본문 선택(BibleSelection) = 추가(Copy).
    // a117: a line shows the gap the drop goes to. Also the DragEnter handler: WPF raises DragLeave and DragEnter, no
    // DragOver, when the pointer passes from one part of a row to another.
    private void QueueList_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(LiveQueueItem)))
        {
            e.Effects = DragDropEffects.Move;
        }
        else if (e.Data.GetDataPresent(typeof(BibleSelection))
            || e.Data.GetDataPresent(typeof(Axicultus.Wpf.Data.SongSummary))
            || e.Data.GetDataPresent(typeof(InfoScreenSelection))
            || e.Data.GetDataPresent(typeof(InfoScreenSelection[]))
            || e.Data.GetDataPresent(typeof(PraiseBookIndexEntry))
            || e.Data.GetDataPresent(typeof(PraiseBookIndexEntry[]))
            || FilesGoIn(e.Data))
        {
            // 성경 본문 선택·라이브러리 곡·InfoScreen·PraiseBook·탐색기 외부 파일(PPT/미디어) = 큐에 추가(Copy).
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }

        e.Handled = true;
        _dragOverList = true;
        if (e.Effects == DragDropEffects.None)
        {
            EndDropPlace();
            return;
        }

        _dragY = e.GetPosition(QueueList).Y;
        _draggedRow = e.Data.GetData(typeof(LiveQueueItem)) as LiveQueueItem;
        _buttonWasDown = MouseButtonDown();
        ShowDropPlace();
        EdgeTimer.Start();
    }

    // Also raised when the drag is cancelled (Esc).
    private void QueueList_DragLeave(object sender, DragEventArgs e)
    {
        DropLine.Visibility = Visibility.Collapsed;
        // Between two parts of the list the enter follows in the same call; when it did not, the pointer left the list.
        _dragOverList = false;
        Dispatcher.BeginInvoke(() =>
        {
            if (_dragOverList) return;
            _dragLeftOwnRow |= _draggedRow is not null;
            EndDropPlace();
            _checkedDropData = null;
        });
    }

    private void EndDropPlace()
    {
        DropLine.Visibility = Visibility.Collapsed;
        EdgeTimer.Stop();
        _edge = 0;
        _draggedRow = null;
    }

    // A leave that starts at a row no longer in the list (loaded anew, or scrolled far away) does not reach this panel, so
    // each tick asks the system whether the pointer is still here and the button still down.
    internal void EdgeTimer_Tick(object? sender, EventArgs e)
    {
        bool over = PointerOverList();
        if (over && (!_buttonWasDown || MouseButtonDown()))
        {
            ShowDropPlace();
            return;
        }

        _dragLeftOwnRow |= !over && _draggedRow is not null; // (the leave comes later and finds no dragged row)
        EndDropPlace();
    }

    // Not Mouse.GetPosition: WPF gets no mouse messages during a drag.
    internal bool CursorIsOverList()
        => PresentationSource.FromVisual(QueueList) is not null && GetCursorPos(out var at)
            && new Rect(QueueList.RenderSize).Contains(QueueList.PointFromScreen(new Point(at.X, at.Y)));

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out ScreenPoint point);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    // The scroll at an edge and the line, for the pointer's last place: at every drag event and at the timer's ticks.
    private void ShowDropPlace()
    {
        bool ownRow = _draggedRow is not null;
        int from = ownRow ? QueueList.Items.IndexOf(_draggedRow) : -1;
        bool goesIn = !ownRow || MayMove(from, _dragY);
        ScrollHeldAtEdge(goesIn);
        var (gap, lineY) = DropGap(_dragY);
        DropLine.Margin = new Thickness(0, Math.Clamp(lineY - DropLine.Height / 2, 0, Math.Max(0, QueueList.ActualHeight - DropLine.Height)), 0, 0);
        // The gaps right before and right after the dragged row leave the order as it is: no line (the cursor stays, as in
        // the WinForms app).
        DropLine.Visibility = !goesIn || (ownRow && (gap == from || gap == from + 1)) ? Visibility.Collapsed : Visibility.Visible;
    }

    // Whether the dragged row of this list may go anywhere yet. A click that slips by a few pixels is a drag to Windows, and
    // the press on a cut-off row brings it into sight, so another row comes under a pointer that has not moved. So the pointer
    // must once have been on another row and off the place where the pressed row was, or outside the list. False also for a row
    // that is no longer in the list.
    private bool MayMove(int from, double y)
        => from >= 0 && (_dragLeftOwnRow |= RowAt(y).Row != from && (y < _pressedTop || y >= _pressedBottom));

    private bool FilesGoIn(IDataObject data)
    {
        if (!ReferenceEquals(data, _checkedDropData))
        {
            _checkedDropData = data;
            _checkedDropDataGoesIn = data.GetDataPresent(DataFormats.FileDrop)
                && data.GetData(DataFormats.FileDrop) is string[] files
                && DataContext is MainViewModel viewModel
                && files.Any(viewModel.CanAddExternalFile);
        }

        return _checkedDropDataGoesIn;
    }

    /// <summary>
    /// The place (0..count) of a drop: the gap nearest to the pointer. The WinForms app has the same function and the same
    /// table of test cases.
    /// </summary>
    internal static int InsertIndex(int rowUnderPointer, int count, double y, double rowTop, double rowHeight)
        => rowUnderPointer < 0 ? count : y < rowTop + rowHeight / 2 ? rowUnderPointer : rowUnderPointer + 1;

    // The gap for a pointer at this height of the list, and the height of its line.
    private (int Index, double LineY) DropGap(double y)
    {
        var (row, top, height) = RowAt(y);
        int index = InsertIndex(row, QueueList.Items.Count, y, top, height);
        return (index, index == row ? top : top + height);
    }

    // The row in sight at this height, whatever is under the pointer sideways; the first or last one in sight when the
    // pointer is above or below them, -1 in an empty list.
    private (int Row, double Top, double Height) RowAt(double y)
    {
        (int Row, double Top, double Height) found = (-1, 0, 0);
        for (int i = 0; i < QueueList.Items.Count; i++)
        {
            if (QueueList.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement row) continue;
            var rows = (FrameworkElement)VisualTreeHelper.GetParent(row);
            double inSight = row.TranslatePoint(default, rows).Y;
            if (inSight + row.ActualHeight <= 0.5 || inSight >= rows.ActualHeight - 0.5) continue; // made ahead, out of sight
            double top = row.TranslatePoint(default, QueueList).Y;
            found = (i, top, row.ActualHeight);
            if (y < top + row.ActualHeight) break;
        }

        return found;
    }

    // The pointer held for 300 ms on a row whose neighbour (or at the bottom the row itself) is not wholly in sight: the list
    // scrolls by one row (a line of this list). Another row under the pointer or a scroll starts the 300 ms again. The same
    // rule as in the WinForms app. LineUp and LineDown are one row of this list, whatever part of a row is in sight.
    private void ScrollHeldAtEdge(bool mayScroll)
    {
        int row = RowAt(_dragY).Row;
        int edge = !mayScroll || row < 0 ? 0
            : _dragY < QueueList.ActualHeight / 2 ? (WhollyInSight(row - 1) ? 0 : -1)
            : WhollyInSight(row) && WhollyInSight(row + 1) ? 0 : 1;
        if (edge == 0 || edge != _edge || row != _edgeRow)
        {
            (_edge, _edgeRow, _edgeSince) = (edge, row, TickCount());
            return;
        }

        if (TickCount() - _edgeSince < 300) return;
        DependencyObject? at = QueueList.ItemContainerGenerator.ContainerFromIndex(row);
        while (at is not null and not ScrollViewer) at = VisualTreeHelper.GetParent(at);
        if (at is not ScrollViewer scroll) return;
        if (edge < 0) scroll.LineUp(); else scroll.LineDown();
        QueueList.UpdateLayout();
        (_edgeRow, _edgeSince) = (RowAt(_dragY).Row, TickCount());
    }

    // True also for a place before the first row or after the last one: there is nothing more to show.
    private bool WhollyInSight(int index)
    {
        if (index < 0 || index >= QueueList.Items.Count) return true;
        if (QueueList.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement row) return false;
        var rows = (FrameworkElement)VisualTreeHelper.GetParent(row);
        double top = row.TranslatePoint(default, rows).Y;
        return top >= -0.5 && top + row.ActualHeight <= rows.ActualHeight + 0.5;
    }

    // 드롭: 떨어뜨린 위치의 "타깃 항목"을 그대로 VM에 넘긴다(인덱스 계산은 참조-안전한 VM이 전담).
    // 빈 공간(마지막 항목 아래)에 드롭하면 타깃이 null → VM 이 맨 끝으로.
    // a117: the target is the row after the gap at the drop's own point. The row is held, not its index: the praise book
    // path awaits.
    //  - 큐 항목이면 그 위치로 재정렬, 성경 본문 선택이면 그 위치 앞에 추가(레거시 BibleText DragDrop).
    private async void QueueList_Drop(object sender, DragEventArgs e)
    {
        EndDropPlace();
        _checkedDropData = null;
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        double y = e.GetPosition(QueueList).Y;
        int gap = DropGap(y).Index;
        var targetItem = gap < viewModel.Queue.Count ? viewModel.Queue[gap] : null;

        if (e.Data.GetData(typeof(LiveQueueItem)) is LiveQueueItem dragged)
        {
            if (MayMove(QueueList.Items.IndexOf(dragged), y)) viewModel.MoveQueueItemRelativeTo(dragged, targetItem);
        }
        else if (e.Data.GetData(typeof(BibleSelection)) is BibleSelection selection)
        {
            viewModel.AddBibleSelectionRelativeTo(selection, targetItem);
        }
        else if (e.Data.GetData(typeof(Axicultus.Wpf.Data.SongSummary)) is Axicultus.Wpf.Data.SongSummary song)
        {
            // 라이브러리 곡 목록에서 끌어다 놓은 곡 — 드롭 위치 앞에 추가(레거시 외부 소스 드래그).
            viewModel.AddSongRelativeTo(song, targetItem);
        }
        else if (e.Data.GetData(typeof(InfoScreenSelection)) is InfoScreenSelection infoScreen)
        {
            // InfoScr 소스 탭에서 끌어다 놓은 저장 공지 — 드롭 위치 앞에 추가(레거시 InfoScreenList DragDrop).
            viewModel.AddTextItemRelativeTo(infoScreen.Text, infoScreen.Options, targetItem);
        }
        else if (e.Data.GetData(typeof(InfoScreenSelection[])) is InfoScreenSelection[] infoScreens)
        {
            // InfoScr 다중 선택 드래그 — FrmMain ListView.SelectedItems 처럼 선택된 저장 공지를 순서대로 같은 타깃 앞에 묶음 삽입.
            LiveQueueItem? firstAdded = null;
            foreach (var selectedInfoScreen in infoScreens)
            {
                var added = viewModel.AddTextItemRelativeTo(
                    selectedInfoScreen.Text,
                    selectedInfoScreen.Options,
                    targetItem);
                firstAdded ??= added;
            }

            if (firstAdded is not null)
            {
                viewModel.SelectedItem = firstAdded;
            }
        }
        else if (e.Data.GetData(typeof(PraiseBookIndexEntry)) is PraiseBookIndexEntry praiseBookEntry)
        {
            // 하단 PraiseBook 항목을 예배 순서에 드롭 — 더블클릭 추가와 같은 곡 해석을 쓰되 드롭 위치를 보존한다.
            await viewModel.AddPraiseBookSongRelativeToAsync(praiseBookEntry, targetItem).ConfigureAwait(true);
        }
        else if (e.Data.GetData(typeof(PraiseBookIndexEntry[])) is PraiseBookIndexEntry[] praiseBookEntries)
        {
            LiveQueueItem? firstAdded = null;
            foreach (var selectedPraiseBookEntry in praiseBookEntries)
            {
                var added = await viewModel.AddPraiseBookSongRelativeToAsync(selectedPraiseBookEntry, targetItem).ConfigureAwait(true);
                firstAdded ??= added;
            }

            if (firstAdded is not null)
            {
                viewModel.SelectedItem = firstAdded;
            }
        }
        else if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            // 탐색기 등에서 끌어다 놓은 외부 파일(PPT/미디어) — 떨어뜨린 위치(타깃 항목) 앞에 묶음으로 추가
            //  (성경/곡 드래그와 동일한 드롭-위치 삽입). 분류·삽입은 참조-안전한 검증된 VM 이 맡는다.
            viewModel.AddExternalFilesRelativeTo(files, targetItem);
        }
    }

    // 주어진 좌표 아래에 있는 ListBoxItem 의 데이터(LiveQueueItem)를 찾는다(없으면 null).
    private LiveQueueItem? ItemFromPoint(Point point)
    {
        var element = QueueList.InputHitTest(point) as DependencyObject;
        while (element is not null and not ListBoxItem)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        return (element as ListBoxItem)?.DataContext as LiveQueueItem;
    }
}
