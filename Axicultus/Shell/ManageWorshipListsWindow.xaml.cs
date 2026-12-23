using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Shell;

// 레거시 대체: FrmManageItemLists(예배 순서 저장/불러오기/삭제) — G2 / 라이브 큐 plumbing.
// MainViewModel 의 워십 리스트 명령을 호출하는 얇은 창(피커). 저장 목록은 로컬 ObservableCollection 으로 갱신.
public partial class ManageWorshipListsWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly IPraiseBookStore _praiseBooks;

    public ManageWorshipListsWindow(MainViewModel viewModel, IPraiseBookStore praiseBooks)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _praiseBooks = praiseBooks;
        DataContext = this;
        LicenceRefusal.DataContext = viewModel; // (the main window's status line is behind this dialog)
        RefreshSavedLists();
    }

    /// <summary>저장된 예배 순서 이름 목록(바인딩 대상).</summary>
    public ObservableCollection<string> SavedLists { get; } = [];

    private void RefreshSavedLists()
    {
        SavedLists.Clear();
        foreach (var name in _viewModel.GetSavedWorshipLists())
        {
            SavedLists.Add(name);
        }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        await _viewModel.SaveWorshipListAsync(NameBox.Text);
        RefreshSavedLists();
    }

    private async void Load_Click(object sender, RoutedEventArgs e)
    {
        if (SavedListBox.SelectedItem is string name)
        {
            await _viewModel.LoadWorshipListAsync(name);
            Close();
        }
    }

    // 선택 순서를 현재 큐 뒤에 이어 붙인다(불러오기=대체와 달리 병합=추가, 레거시 .esw 병합).
    private async void Merge_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.RefuseListEdit()) return;
        if (SavedListBox.SelectedItem is string name)
        {
            await _viewModel.MergeWorshipListAsync(name);
            Close();
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.RefuseListEdit()) return;
        if (SavedListBox.SelectedItem is string name)
        {
            // FrmManageItemLists asks before deleting.
            if (MessageBox.Show(this, UiText.Format("ManageWorshipListsWindow", "DeleteConfirm", name), UiText.Get("ManageWorshipListsWindow", "DeleteTitle"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _viewModel.DeleteWorshipList(name);
            RefreshSavedLists();
        }
    }

    /// <summary>Lists in Trash (FrmManageItemLists TrashList).</summary>
    public ObservableCollection<string> TrashedLists { get; } = [];

    private void RefreshTrashedLists()
    {
        TrashedLists.Clear();
        foreach (var name in _viewModel.GetTrashedWorshipLists())
        {
            TrashedLists.Add(name);
        }
    }

    // FrmManageItemLists.MainTabControl_SelectedIndexChanged: each tab refreshes its list and shows its own buttons.
    private void MainTabControl_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, MainTabControl) || TrashButtons is null || ListButtons is null)
        {
            return; // a list selection bubbling up, or the first selection during InitializeComponent
        }

        var trash = ReferenceEquals(MainTabControl.SelectedItem, TrashTab);
        TrashButtons.Visibility = trash ? Visibility.Visible : Visibility.Collapsed;
        ListButtons.Visibility = trash ? Visibility.Collapsed : Visibility.Visible;
        if (trash) RefreshTrashedLists();
        else RefreshSavedLists();
    }

    private string[] SelectedTrashedLists() => [.. TrashListBox.SelectedItems.OfType<string>()];

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.RefuseListEdit()) return;
        var names = SelectedTrashedLists();
        if (names.Length == 0)
        {
            MessageBox.Show(this, UiText.Get("ManageWorshipListsWindow", "RestoreNone"), UiText.Get("ManageWorshipListsWindow", "Restore"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var question = names.Length == 1 ? UiText.Format("ManageWorshipListsWindow", "RestoreOne", names[0]) : UiText.Format("ManageWorshipListsWindow", "RestoreMany", names.Length);
        if (MessageBox.Show(this, question, UiText.Get("ManageWorshipListsWindow", "Restore"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        ReportTrashResult(() => _viewModel.RestoreWorshipLists(names), names.Length, restore: true);
    }

    private void DeletePermanently_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.RefuseListEdit()) return;
        var names = SelectedTrashedLists();
        if (names.Length == 0)
        {
            MessageBox.Show(this, UiText.Get("ManageWorshipListsWindow", "DeleteNone"), UiText.Get("ManageWorshipListsWindow", "DeletePermanently"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var question = names.Length == 1
            ? UiText.Format("ManageWorshipListsWindow", "DeleteOne", names[0])
            : UiText.Format("ManageWorshipListsWindow", "DeleteMany", names.Length);
        if (MessageBox.Show(this, question, UiText.Get("ManageWorshipListsWindow", "DeletePermanently"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        ReportTrashResult(() => _viewModel.DeleteTrashedWorshipLists(names), names.Length, restore: false);
    }

    private void EmptyTrash_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.RefuseListEdit()) return;
        RefreshTrashedLists();
        if (TrashedLists.Count == 0)
        {
            MessageBox.Show(this, UiText.Get("ManageWorshipListsWindow", "TrashEmpty"), UiText.Get("ManageWorshipListsWindow", "EmptyTrash"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (MessageBox.Show(this, UiText.Get("ManageWorshipListsWindow", "EmptyTrashConfirm"), UiText.Get("ManageWorshipListsWindow", "EmptyTrash"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        string[] names = [.. TrashedLists];
        ReportTrashResult(() => _viewModel.DeleteTrashedWorshipLists(names), names.Length, restore: false);
    }

    // FrmManageItemLists reports the files it could not move or delete; the reason is in the status line.
    private void ReportTrashResult(Func<int> change, int requested, bool restore)
    {
        if (TrashReport(change, requested, restore) is { } text)
        {
            MessageBox.Show(this, text,
                UiText.Get("ManageWorshipListsWindow", restore ? "Restore" : "DeletePermanently"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Null when all was done, and when the licence refused (it may answer while the question is open): that sentence stands in this window.
    internal string? TrashReport(Func<int> change, int requested, bool restore)
    {
        int done = 0;
        bool refused = _viewModel.RefusalOf(() => done = change()).Length > 0;
        RefreshTrashedLists();
        return refused || done >= requested ? null
            : UiText.Format("ManageWorshipListsWindow", restore ? "RestoreIncomplete" : "DeleteIncomplete", requested - done, done, _viewModel.StatusText);
    }

    // 선택한 예배 순서의 이름을 바꾼다 — 재사용 이름 입력 다이얼로그(고유성 검증)를 띄우고, 확인 시 VM 에 위임.
    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (SavedListBox.SelectedItem is not string oldName)
        {
            return;
        }

        if (_viewModel.RefuseListEdit()) return;
        // 기존 이름 목록을 넘겨 중복을 막는다(다이얼로그 VM 이 자기 자신은 제외하고 검사).
        var dialogViewModel = new NameEntryViewModel(
            UiText.Get("ManageWorshipListsWindow", "RenameTitle"),
            UiText.Format("ManageWorshipListsWindow", "RenamePrompt", oldName),
            oldName,
            _viewModel.GetSavedWorshipLists());
        var dialog = new NameEntryWindow(dialogViewModel) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _viewModel.RenameWorshipList(oldName, dialog.EnteredName);
            RefreshSavedLists();
        }
    }

    private string? SelectedListOrNotice()
    {
        if (SavedListBox.SelectedItem is string name) return name;
        MessageBox.Show(this, UiText.Get("ManageWorshipListsWindow", "SelectList"), Title, MessageBoxButton.OK, MessageBoxImage.Information);
        return null;
    }

    private bool Replace(string key, string name) =>
        MessageBox.Show(this, UiText.Format("ManageWorshipListsWindow", key, name), Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <summary>The praise books this window wrote: the main window's praise book tab reads them again.</summary>
    public System.Collections.Generic.List<string> SavedPraiseBooks { get; } = [];

    // A praise book is being written: the window, its buttons off, stays open (the title bar's close button too)
    // until the book is in SavedPraiseBooks, which the main window reads when this window has closed.
    private bool _copying;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_copying) e.Cancel = true;
        base.OnClosing(e);
    }

    // FrmManageItemLists.SaveToBtn_Click (FrmUpdateFileName CopyToPraiseBook): a name, a question before a book is replaced.
    private async void SaveAsPraiseBook_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedListOrNotice() is not { } name) return;
        var dialog = new NameEntryWindow(new NameEntryViewModel(
            UiText.Get("ManageWorshipListsWindow", "PraiseBookTitle"),
            UiText.Format("ManageWorshipListsWindow", "PraiseBookPrompt", name), name, [])) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var book = dialog.EnteredName;
        try
        {
            if (_praiseBooks.ListNames().Contains(book, StringComparer.OrdinalIgnoreCase) && !Replace("PraiseBookExists", book)) return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _viewModel.StatusText = ex.Message; // the working folder cannot be reached
            ShowResult();
            return;
        }

        _copying = true;
        IsEnabled = false; // no second copy, load or merge while this one runs
        try
        {
            if (await _viewModel.SaveWorshipListAsPraiseBookAsync(name, book, _praiseBooks)) SavedPraiseBooks.Add(book);
        }
        finally
        {
            _copying = false;
            IsEnabled = true;
        }

        ShowResult();
    }

    // FrmManageItemLists.SaveTemplateBtn_Click: the template gets the list's name, a question before one is replaced.
    private async void SaveAsTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.RefuseListEdit()) return;
        if (SelectedListOrNotice() is not { } name) return;
        var path = Path.Combine(_viewModel.SessionTemplatesDirectory(), name + ".est");
        if (File.Exists(path) && !Replace("TemplateExists", name)) return;
        await _viewModel.SaveWorshipListAsTemplateAsync(name, path);
        ShowResult();
    }

    // The main window's status line is behind this dialog: the result is said here.
    private void ShowResult() => MessageBox.Show(this, _viewModel.StatusText, Title, MessageBoxButton.OK, MessageBoxImage.Information);
}
