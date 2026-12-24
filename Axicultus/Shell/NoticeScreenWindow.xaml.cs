using System.Windows;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Shell;

/// <summary>
/// 공지 화면(InfoScreen) 창(레거시 FrmInfoScreen 대응) — 자유 텍스트 안내를 입력해 출력으로 송출한다.
/// 송출 로직은 NoticeScreenViewModel(→ MainViewModel.PublishNotice)에 위임하고, 창은 닫기만 맡는다.
/// </summary>
public partial class NoticeScreenWindow : Window
{
    private readonly NoticeScreenViewModel _viewModel;

    public NoticeScreenWindow(NoticeScreenViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        viewModel.ConfirmReplace = name => Ask(UiText.Format("NoticeScreenWindow", "ReplacePrompt", name));
        viewModel.ConfirmDiscard = () => Ask(UiText.Get("NoticeScreenWindow", "DiscardPrompt"));
    }

    private bool Ask(string question)
        => MessageBox.Show(this, question, Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        UnsavedChanges.AskBeforeClose(this, e, () => _viewModel.HasChanges, UiText.Get("NoticeScreenWindow", "SavePrompt"), async () =>
        {
            if (string.IsNullOrWhiteSpace(_viewModel.NewScreenName)) ScreenName.Focus();
            await _viewModel.SaveAsAsync().ConfigureAwait(true);
        });
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
