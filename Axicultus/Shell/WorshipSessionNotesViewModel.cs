using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Shell;

/// <summary>
/// 세션 메모 편집 뷰모델(레거시 FrmMain Session Notes) — 현재 예배 세션(예배 순서 이름)의 메모를
/// 불러와 편집하고 저장한다. 저장/불러오기는 IWorshipSessionNotes 에 위임한다.
/// </summary>
public sealed partial class WorshipSessionNotesViewModel : ObservableObject
{
    private readonly IWorshipSessionNotes _notes;
    private readonly string _sessionKey;

    [ObservableProperty]
    private string _notesText = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    public WorshipSessionNotesViewModel(IWorshipSessionNotes notes, string sessionKey)
    {
        _notes = notes ?? throw new ArgumentNullException(nameof(notes));
        _sessionKey = string.IsNullOrWhiteSpace(sessionKey) ? "일반" : sessionKey.Trim(); // not UI text

        NotesText = _notes.GetNotes(_sessionKey);
        SaveCommand = new RelayCommand(Save);
    }

    /// <summary>메모가 속한 세션 이름(창 제목·안내에 표시).</summary>
    public string SessionKey => _sessionKey;

    public IRelayCommand SaveCommand { get; }

    /// <summary>Runs the change; why the licence refused it, "" when it did not (<see cref="MainViewModel.RefusalOf"/>).</summary>
    internal Func<Action, string> RefusalOf { get; init; } = action => { action(); return ""; };

    private void Save()
    {
        var ok = false;
        var why = RefusalOf(() => ok = _notes.SetNotes(_sessionKey, NotesText ?? string.Empty));
        StatusText = !ok
            ? why.Length > 0 ? why : UiText.Get("WorshipSessionNotesWindow", "SaveFailed")
            : string.IsNullOrWhiteSpace(NotesText)
                ? UiText.Get("WorshipSessionNotesWindow", "Cleared")
                : UiText.Get("WorshipSessionNotesWindow", "Saved");
    }
}
