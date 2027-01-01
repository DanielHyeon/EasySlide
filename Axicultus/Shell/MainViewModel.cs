using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Axicultus.Wpf.Composites;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Platform;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Theme;
using Wpf.Ui.Controls;

using static Axicultus.Wpf.Shell.LiveItemKindMatcher;
using LegacyListItemKind = Axicultus.Module.LegacyListItemKind;
using ServiceListChangedException = Axicultus.Module.ServiceListChangedException;

namespace Axicultus.Wpf.Shell;

public enum PreviewPanelMode
{
    Text,
    Format,
    Info,
}

public sealed record AutoRotateModeOption(string Name, string Text, string LegacyTag, AutoRotateMode Value);

public sealed record OperatorLyricsPageCard(
    int PageIndex,
    string Label,
    string PositionText,
    string BodyText,
    bool IsCurrent)
{
    public string SectionHeading { get; init; } = string.Empty;
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private static readonly TransitionEffectService LegacyTransitionEffectService = new();
    private static readonly IReadOnlyList<TransitionEffectDescriptor> LegacyTransitionDescriptors =
        LegacyTransitionEffectService.GetEffects();

    private readonly ILiveSessionService _session;
    private readonly IOutputWindowService _output;
    // 스테이지(Preview) 모니터 서비스 — 회중용 출력과 별개로 리더·밴드가 보는 확인 모니터를 열고/옮기고/닫는다(gap §3.1).
    // DI 에선 PreviewWindowHost 와 같은 싱글톤이 주입돼, 여기서 Open/Close 하면 그 호스트가 실제 창을 띄운다.
    private readonly IPreviewWindowService _preview;
    private readonly ILiveSafetyPrompt _safetyPrompt;
    private readonly ICommandTelemetry _telemetry;
    private readonly IDisplayService _display;
    private readonly ICommandCatalog _commandCatalog;
    private readonly ISettingsService _settings;
    private readonly IWorshipListStore _worshipLists;
    private readonly System.Threading.SemaphoreSlim _worshipListSaveGate = new(1, 1);
    private long _queueRevision;
    private bool _hasPendingWorshipListSave;
    private bool _worshipListSaveScheduled;
    private bool _replacingQueue;
    private Task? _worshipListWrite;

    /// <summary>Rows were added to a queue that has no list name: nothing saves them, so closing asks first.</summary>
    internal bool HasUnnamedWorshipListChanges
        => Queue.Count > 0 && string.IsNullOrWhiteSpace(CurrentWorshipListName) && WorshipListHasUnsavedChanges;

    /// <summary>
    /// Runs an action once the UI is idle; the main window sets it. Without it (tests) the list is saved on
    /// close and on a list switch only.
    /// </summary>
    internal Action<Action>? WorshipListSaveScheduler { get; set; }

    internal bool HasPendingWorshipListSave
    {
        get => _hasPendingWorshipListSave;
        private set
        {
            _hasPendingWorshipListSave = value;
            // FrmMain saves the list after every add, move and remove, so a crash or power cut loses nothing.
            // Here one save follows the edits of one UI action (a drag of many rows is one save); the save on
            // close or list switch stays as the last flush.
            if (!value || _worshipListSaveScheduled || WorshipListSaveScheduler is not { } schedule) return;
            _worshipListSaveScheduled = true;
            schedule(() =>
            {
                _worshipListSaveScheduled = false;
                _ = SavePendingWorshipListChangesAsync();
            });
        }
    }
    private readonly IRecentWorshipLists _recentWorshipLists;
    private readonly Func<string, bool> _worshipMediaLauncher;
    private readonly Func<string, bool> _worshipItemEditLauncher;
    private readonly IPowerPointSlideShowControl _powerPointSlideShow;
    private readonly Func<TimeSpan, Action, IDisposable> _referenceAlertDelayScheduler;
    // 예배 순서 검증기 — 라이브 송출 전 깨진 PPT·미디어 파일을 미리 거른다(레거시 ValidateWorshipListItems).
    private readonly WorshipListValidator _worshipValidator;
    private readonly IAppearanceTemplateStore _appearanceTemplates;
    // 좌측 "검색" 탭의 교차 검색 결과를 큐에 추가할 때, 결과(SongSearchResult)엔 가사가 없어 SongId 로 곡 상세(가사)를 불러온다.
    private readonly Data.IAdminSongDetailRepository _songDetail;
    // 명령 팔레트 실행에 쓰는 단축키 레지스트리 — BindShortcuts(앱 시작)에서 주입된다. 그 전엔 null.
    private ShortcutRegistry? _shortcutRegistry;
    private bool _refreshingDisplays;
    private string? _sessionOutputMonitorId;
    private bool _stageWaitingForDisplay;

    [ObservableProperty] private LiveQueueItem? _selectedItem;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOutputPowerPointContext))]
    [NotifyPropertyChangedFor(nameof(IsOutputHeaderTextVisible))]
    [NotifyPropertyChangedFor(nameof(IsOutputMediaContext))]
    [NotifyPropertyChangedFor(nameof(IsOutputVisualContext))]
    [NotifyPropertyChangedFor(nameof(OutputPanelTitleText))]
    [NotifyPropertyChangedFor(nameof(OutputPanelItem))]
    [NotifyPropertyChangedFor(nameof(OutputMediaTitle))]
    [NotifyPropertyChangedFor(nameof(OutputMediaSourceText))]
    [NotifyPropertyChangedFor(nameof(OutputMediaStatusText))]
    [NotifyPropertyChangedFor(nameof(OutputMediaPlayPauseSymbol))]
    [NotifyPropertyChangedFor(nameof(OutputVisualSource))]
    [NotifyPropertyChangedFor(nameof(OutputVisualFillMode))]
    [NotifyPropertyChangedFor(nameof(HasOutputVisualSource))]
    private LiveQueueItem? _outputItem;
    [ObservableProperty] private OutputDisplay? _selectedOutputDisplay;
    // 스테이지(Preview) 모니터로 선택된 디스플레이 + 창 열림 여부(메뉴·버튼 활성 상태에 쓰임).
    [ObservableProperty] private OutputDisplay? _selectedPreviewDisplay;
    [ObservableProperty] private bool _isStageMonitorOpen;
    [ObservableProperty] private string _statusText = UiText.Get("MainViewModel", "Ready");
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendLiveMessageCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearLiveMessageCommand))]
    private string _outputLiveMessage = string.Empty;
    // 예배 순서 검증에서 문제가 하나라도 있으면 true — 좌측 패널의 경고 목록 표시 여부에 쓰인다.
    [ObservableProperty] private bool _hasWorshipListProblems;
    // 예배 순서(큐)가 비어 있으면 true — 좌측 패널의 "비어 있음" 안내 표시 여부. 시작 시 빈 큐(더미 시드 제거).
    [ObservableProperty] private bool _isQueueEmpty = true;

    // 예배 순서가 마지막 저장/불러오기 이후 바뀌었는지(미저장 변경) — 세션 콤보 옆 "● 수정됨" 표시에 바인딩.
    // 큐 변경(추가·삭제·이동·서식 편집)마다 true, 저장/불러오기/시작 시 false. 운영자가 저장을 잊지 않게 한다.
    [ObservableProperty] private bool _worshipListHasUnsavedChanges;
    // 라이브 조옮김 반음 수(레거시 Transpose ±Semi-Tone) — 코드 표시가 켜졌을 때 송출 코드를 이동. 0=원조.
    // 새 곡을 송출하면 0 으로 초기화되어 각 곡이 작성된 키에서 시작한다.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LiveTransposeLabel))]
    private int _liveTransposeSemitones;

    // 좌측 "검색" 탭에서 선택한 교차 검색 결과(폴더 가로지름). "예배 순서에 추가" 활성 여부를 좌우한다.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewSearchedSongCommand))]
    [NotifyCanExecuteChangedFor(nameof(AddSearchedSongCommand))]
    private SongSearchResult? _selectedSearchResult;

    // 검색 탭 "제목" 모드에서 선택한 제목 조회 후보. "예배 순서에 추가"(제목) 활성 여부를 좌우한다.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddLookupTitleCommand))]
    private LookupTitleCandidate? _selectedTitleCandidate;

    // 중앙 미리보기 탭 인덱스(0=Preview, 1=PowerPoint, 2=Media) — 선택 항목 종류에 맞춰 자동 전환(FrmMain식 멀티페인).
    // 운영자가 항목을 고르면 알맞은 미리보기가 바로 보여 수동 탭 전환을 없앤다(§7.4 단일 콘솔).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownContentTabIndex))]
    private int _selectedContentTabIndex;

    // The tab the panel shows: the Set and Info pages stand in the first one, so a PowerPoint or media item shows
    // them too (its own tab stood over them; operator 2026-12-13).
    public int ShownContentTabIndex
    {
        get => IsPreviewTextMode ? SelectedContentTabIndex : 0;
        set { if (IsPreviewTextMode) SelectedContentTabIndex = value; }
    }

    // FrmMain Preview 하단 Text/Set/Info 버튼 상태. WinForms 는 RadioButton(Appearance=Button)으로
    // flowLayoutPreviewLyrics / IndPanel / PreviewInfo 중 하나만 보이게 한다.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownContentTabIndex))]
    [NotifyPropertyChangedFor(nameof(IsPreviewTextMode))]
    [NotifyPropertyChangedFor(nameof(IsPreviewFormatMode))]
    [NotifyPropertyChangedFor(nameof(IsPreviewInfoMode))]
    private PreviewPanelMode _previewPanelMode = PreviewPanelMode.Text;

    // 우측 출력 모양 인스펙터 펼침 여부(FrmMain식 가변 패널, §7.4). 접으면 우측 컬럼이 0 으로 줄어 중앙 미리보기가 넓어진다.
    // 기본 펼침(true). 운영바 토글로 전환. 변경 시 설정에 저장돼 다음 실행에도 접힘/펼침 상태가 유지된다(레거시 패널 상태 저장).
    [ObservableProperty] private bool _isInspectorExpanded = true;
    // 설정에서 인스펙터 상태를 "복원하는 중"인지 표시 — 복원이 OnChanged 를 울려 같은 값을 되저장하는 군더더기·재진입을 막는다.
    private bool _isApplyingOperationalSettings;

    // 인스펙터를 접거나 펼치면 그 상태를 설정에 저장한다(다음 실행에도 유지). 단, 복원 중에는 되저장하지 않는다.
    partial void OnIsInspectorExpandedChanged(bool value)
    {
        if (_isApplyingOperationalSettings)
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.MainInspectorExpanded, value);
    }

    [ObservableProperty] private bool _isPowerPointTabVisible;
    [ObservableProperty] private bool _isPowerPointPanelOverlayEnabled = true;
    [ObservableProperty] private int _powerPointMaxFiles = AxicultusSettingKeys.PowerPointMaxFiles.DefaultValue;
    [ObservableProperty] private int _powerPointFileCount;
    [ObservableProperty] private bool _hasPowerPointLimitViolation;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOutputLyricsText))]
    [NotifyPropertyChangedFor(nameof(IsOutputHeaderTextVisible))]
    [NotifyPropertyChangedFor(nameof(IsOutputVisualContext))]
    private string _outputLyricsText = string.Empty;
    [ObservableProperty] private bool _isMediaTabVisible;
    [ObservableProperty] private bool _isMediaPanelOverlayEnabled = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOutputMediaContext))]
    [NotifyPropertyChangedFor(nameof(OutputMediaSourceText))]
    [NotifyPropertyChangedFor(nameof(OutputMediaStatusText))]
    private string _mediaDirectory = AxicultusSettingKeys.MediaDirectory.DefaultValue;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LiveCameraName))]
    private int _liveCameraNumber = AxicultusSettingKeys.LiveCameraNumber.DefaultValue;
    [ObservableProperty] private string _liveCameraSource = MediaPlaybackService.CreateLiveCameraSource(AxicultusSettingKeys.LiveCameraNumber.DefaultValue);
    // 현재 출력 모양과 일치하는 프리셋 이름(없으면 "사용자 지정"). 인스펙터에서 활성 프리셋 강조용.
    [ObservableProperty] private string _activeAppearanceName = "";
    // 현재 적용된 가사 정렬(인-셸 인스펙터 강조용). 설정에서 유래.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveLyricsAlignmentLabel))]
    [NotifyPropertyChangedFor(nameof(DefaultRegion1AlignmentChoice))]
    [NotifyPropertyChangedFor(nameof(DefaultRegion2AlignmentChoice))]
    private LyricsTextAlignment _activeLyricsAlignment = AxicultusSettingKeys.LyricsMonitorTextAlignment.DefaultValue;
    // 현재 적용된 가사 세로 정렬.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveLyricsVerticalAlignmentLabel))]
    [NotifyPropertyChangedFor(nameof(DefaultVerticalChoice))]
    private LyricsVerticalAlignment _activeLyricsVerticalAlignment = AxicultusSettingKeys.LyricsMonitorVerticalAlignment.DefaultValue;
    // 현재 적용된 배경 이미지 표시 모드(채움/맞춤/가운데/타일) — 메뉴 체크 표시에 쓰인다.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackgroundModeIsFill))]
    [NotifyPropertyChangedFor(nameof(BackgroundModeIsFit))]
    [NotifyPropertyChangedFor(nameof(BackgroundModeIsCenter))]
    [NotifyPropertyChangedFor(nameof(BackgroundModeIsTile))]
    [NotifyPropertyChangedFor(nameof(DefaultImageModeChoice))]
    private LyricsBackgroundMode _activeBackgroundMode = AxicultusSettingKeys.LyricsMonitorBackgroundMode.DefaultValue;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanClearOutputBackgroundImage))]
    [NotifyPropertyChangedFor(nameof(OutputBackgroundNoImageToolTip))]
    [NotifyCanExecuteChangedFor(nameof(ClearOutputBackgroundImageCommand))]
    private string _activeOutputBackgroundImagePath = AxicultusSettingKeys.LyricsMonitorBackgroundImagePath.DefaultValue;
    // 현재 적용된 배경 그라데이션 방향(세로/가로/대각↘/대각↗) — 라디오 체크 표시에 쓰인다.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GradientDirectionIsVertical))]
    [NotifyPropertyChangedFor(nameof(GradientDirectionIsHorizontal))]
    [NotifyPropertyChangedFor(nameof(GradientDirectionIsDiagonalDown))]
    [NotifyPropertyChangedFor(nameof(GradientDirectionIsDiagonalUp))]
    private LyricsGradientDirection _activeGradientDirection = AxicultusSettingKeys.LyricsMonitorBackgroundGradientDirection.DefaultValue;
    // 현재 적용된 이중 언어 영역 표시 모드(둘다/Region1만/Region2만) — 메뉴 체크 표시에 쓰인다.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RegionDisplayIsBoth))]
    [NotifyPropertyChangedFor(nameof(RegionDisplayIsRegion1Only))]
    [NotifyPropertyChangedFor(nameof(RegionDisplayIsRegion2Only))]
    [NotifyPropertyChangedFor(nameof(DefaultRegionChoice))]
    private LyricsRegionDisplay _activeRegionDisplay = AxicultusSettingKeys.LyricsMonitorRegionDisplay.DefaultValue;
    // 현재 적용된 가사 폰트 크기(px). +/- 커맨드 활성/비활성 판별에도 쓰인다.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IncreaseLyricsFontSizeCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseLyricsFontSizeCommand))]
    private int _activeLyricsFontSize = AxicultusSettingKeys.LyricsMonitorFontSize.DefaultValue;
    // 현재 보조 영역(Region2) 전역 폰트 크기(px). 0 = 본문(Region1)과 동일(자동). 직접 입력 박스에 바인딩.
    [ObservableProperty] private int _activeLyricsFontSize2 = AxicultusSettingKeys.LyricsMonitorFontSize2.DefaultValue;
    // 현재 적용된 출력 가사 전역 글꼴명(FrmMain Def_FontName). 빈 문자열=테마 기본 글꼴 상속. 글꼴 선택 콤보에 바인딩.
    [ObservableProperty] private string _activeLyricsFontFamily = AxicultusSettingKeys.LyricsMonitorFontFamily.DefaultValue;
    // 현재 적용된 보조 영역(Region2) 전역 글꼴명(FrmMain Ind_Reg2Font). 빈 문자열=본문(Region1) 글꼴 추종. 글꼴 선택 콤보에 바인딩.
    [ObservableProperty] private string _activeLyricsFontFamily2 = AxicultusSettingKeys.LyricsMonitorFontFamily2.DefaultValue;
    // 현재 적용된 보조 영역(Region2) 전역 글자색(ARGB). 0=본문(Region1) 색 추종. 색 선택 콤보에 바인딩.
    [NotifyPropertyChangedFor(nameof(DefaultRegion2ColorHex))]
    [ObservableProperty] private int _activeLyricsTextColor2Argb = AxicultusSettingKeys.LyricsMonitorTextColor2Argb.DefaultValue;
    // 현재 적용된 보조 영역(Region2) 전역 가로 정렬. FollowRegion1=본문 정렬 추종. 정렬 선택 콤보에 바인딩.
    [NotifyPropertyChangedFor(nameof(DefaultRegion2AlignmentChoice))]
    [ObservableProperty] private LyricsRegion2Alignment _activeLyricsRegion2Alignment = AxicultusSettingKeys.LyricsMonitorRegion2Alignment.DefaultValue;
    // 현재 적용된 보조 영역(Region2) 전역 굵게(3-상태). FollowRegion1=본문 굵게 추종. 굵게 선택 콤보에 바인딩.
    [ObservableProperty] private LyricsRegion2Emphasis _activeLyricsRegion2Bold = AxicultusSettingKeys.LyricsMonitorRegion2Bold.DefaultValue;
    // 현재 적용된 보조 영역(Region2) 전역 기울임(3-상태). FollowRegion1=본문 기울임 추종. 기울임 선택 콤보에 바인딩.
    [ObservableProperty] private LyricsRegion2Emphasis _activeLyricsRegion2Italic = AxicultusSettingKeys.LyricsMonitorRegion2Italic.DefaultValue;
    // 현재 적용된 보조 영역(Region2) 전역 밑줄(3-상태). FollowRegion1=본문 밑줄 추종. 밑줄 선택 콤보에 바인딩.
    [ObservableProperty] private LyricsRegion2Emphasis _activeLyricsRegion2Underline = AxicultusSettingKeys.LyricsMonitorRegion2Underline.DefaultValue;

    /// <summary>FrmMain cbOutputBlack 체크 상태: 현재 출력이 검은 화면으로 숨겨져 있는가.</summary>
    public bool IsOutputBlackActive => _session.Current.State == LiveState.Hidden && _session.Current.IsBlackout;

    /// <summary>FrmMain cbOutputClear 체크 상태: 현재 출력이 배경만 남기고 비워져 있는가.</summary>
    public bool IsOutputClearActive => _session.Current.State == LiveState.Hidden && _session.Current.IsCleared;

    /// <summary>FrmMain cbGoLive 체크 상태: 현재 출력이 라이브로 표시 중인가.</summary>
    public bool IsOutputLiveActive => _session.Current.State == LiveState.Active;

    public bool IsShowRunning => _session.Current.State != LiveState.Off;

    /// <summary>FrmMain labelGapItem: the gap screen is on the output between two worship items.</summary>
    public bool IsGapItemOnDisplay => IsShowRunning && _session.Current.CurrentItemKind == LiveItemKinds.Gap;

    // FrmMain.MoveToOutputItem: with a gap option the show reaches the next item through the gap screen.
    private bool UsesGapItem => _settings.Get(AxicultusSettingKeys.GapItemOption) != GapItemMode.None;

    // Only a running show has a gap screen, and only after a worship-list row (FrmMain: StartPresAt > 0).
    private bool CanShowGapItem()
        => IsShowRunning && UsesGapItem && !IsGapItemOnDisplay && TryGetOutputNavigationIndex(out _);

    // The gap screen (FrmLaunchShow item "G1") follows the output row, which stays the output item, so Next opens
    // the row after it and Previous returns to it. The live id is a sentinel while the gap shows.
    private async Task ShowGapItemAsync()
    {
        var gap = new LiveQueueItem(LiveItemKinds.GapLiveId, string.Empty, LiveItemKinds.Gap);
        SetLiveItemId(gap.Id);
        if (_session.Current.State == LiveState.Hidden)
        {
            // Nothing un-blacks a deck's native show once the session has no deck: it would cover the gap.
            if (_powerPointSlideShow.HasOutputShow || _nativeShowMayExist) await StopPowerPointSlideShowForLiveAsync().ConfigureAwait(true);
            _session.UpdateHiddenContent(gap, _output.Current.Display?.Name ?? OutputDisplay.PrimaryFallback.Name);
        }
        else if (!await PublishLiveProjectionAsync(gap, EnsureLiveOutputDisplay()).ConfigureAwait(true))
        {
            return;
        }

        StatusText = UiText.Get("MainViewModel", "GapShown");
        _telemetry.Record(MainCommandIds.LiveNext, succeeded: true, StatusText);
        NotifyCommandStates();
    }

    internal OutputWindowPlacement AudiencePlacement => _output.Current.IsOpen ? _output.Current.Placement
        : new WindowPlacementService(_settings, _display).CreateOutputPlacement(SelectedOutputDisplay ?? OutputDisplay.PrimaryFallback, false);

    /// <summary>The audience output as it is, or as it would open (a075: the main window draws its pictures at its size).</summary>
    internal OutputWindowState AudienceState => _output.Current.IsOpen ? _output.Current
        : new(true, SelectedOutputDisplay ?? OutputDisplay.PrimaryFallback, AudiencePlacement);

    /// <summary>
    /// Where the app shows an output or is set to (device pixels; the captions' key screen keeps off them): the audience
    /// output's window, the place the chosen output display puts it, and the stage monitor's window. (The media and the
    /// PowerPoint show go on the output display: LoadMedia's PlayerDisplay, PowerPointSlideShowControl's bounds.) The chosen
    /// display is read, not IsOutputDisabled: it is already the new one at the first notice of a change of the output display.
    /// </summary>
    internal IReadOnlyList<Captions.CaptionOutputArea> OutputAreas
    {
        get
        {
            static System.Windows.Rect Area(OutputWindowPlacement place) => new(place.Left, place.Top, Math.Max(0, place.Width), Math.Max(0, place.Height));
            var areas = new List<Captions.CaptionOutputArea>();
            if (_output.Current.IsOpen) areas.Add(new(Area(_output.Current.Placement)));
            if (SelectedOutputDisplay is { } audience)
                areas.Add(new(Area(new WindowPlacementService(_settings, _display).CreateOutputPlacement(audience, false))));
            // The stage only while its window is open or waiting for its display: a display the app chose for it by itself
            // (StagePreferSecondary) is no output until the stage is opened.
            if (_preview.Current.IsOpen) areas.Add(new(Area(_preview.Current.Placement), Congregation: false));
            else if (_stageWaitingForDisplay && SelectedPreviewDisplay is { } stage)
                areas.Add(new(new(stage.X, stage.Y, Math.Max(0, stage.Width), Math.Max(0, stage.Height)), Congregation: false));
            return areas;
        }
    }

    public double SampleScreenHeight => _settings.Get(AxicultusSettingKeys.IsMonitorWide) ? 540d : 720d;

    // Hide: the output is hidden and neither Black nor Clear is on.
    private bool IsOutputHideActive => _session.Current is { State: LiveState.Hidden, IsBlackout: false, IsCleared: false };

    public string OutputScreenStatus =>
        UiText.Format("MainViewModel", "OutputScreenStatus", (_session.Current.State == LiveState.Off ? UiText.Get("MainViewModel", "StateOff") : UiText.Get("MainViewModel", "StateOn")), (IsOutputClearActive ? UiText.Get("MainViewModel", "StateHidden") : UiText.Get("MainViewModel", "StateShown")), (IsOutputBlackActive ? UiText.Get("MainViewModel", "StateBlack") : IsOutputHideActive ? UiText.Get("MainViewModel", "StateHidden") : IsGapItemOnDisplay ? UiText.Get("MainViewModel", "StateGap") : UiText.Get("MainViewModel", "StateNormal")));

    /// <summary>FrmMain OutputBtnRefAlert 상태: 현재 라이브 출력의 구절/제목 알림 오버레이가 표시 중인가.</summary>
    public bool IsOutputReferenceAlertActive => _session.Current.IsReferenceAlertVisible;

    /// <summary>FrmMain panelOutputLM1 visibility follows ShowLyricsMonitorAlertBox.</summary>
    public bool IsOutputLiveMessagePanelVisible => _settings.Get(AxicultusSettingKeys.ShowLyricsMonitorAlertBox);

    /// <summary>FrmMain flowLayoutOutputPowerPoint 표시 대상인가.</summary>
    public bool IsOutputPowerPointContext => GetOutputPowerPointNavigationItem() is not null;

    public bool IsOutputMediaContext => TryGetOutputStripMedia(out _, out _);

    public string OutputMediaTitle
        => TryGetOutputStripMedia(out var item, out var mediaPath) ? item?.Title ?? MediaDisplayName(mediaPath) : string.Empty;

    public string OutputMediaSourceText
        => TryGetOutputStripMedia(out _, out var mediaPath) ? MediaPlaybackService.IsCameraSource(mediaPath) ? MediaDisplayName(mediaPath) : mediaPath : string.Empty;

    // What the operator reads for a media path: the file's name, or the device's for the inner "<<Capture>>1" (a140),
    // "Live camera 1" while no name of that device is known.
    private string MediaDisplayName(string path)
    {
        if (!MediaPlaybackService.IsCameraSource(path)) return Path.GetFileName(path);
        string? loaded = string.Equals(Media.Source, path, StringComparison.OrdinalIgnoreCase) ? Media.CurrentCameraPath : null;
        return (int.TryParse(path.AsSpan(MediaPlaybackService.LiveCameraSourcePrefix.Length), out int number) ? CameraDeviceName(number, loaded) : null)
            ?? MediaPlaybackService.HideCameraToken(path);
    }

    private InputDevice[] _cameras = [];
    private readonly Dictionary<string, string> _cameraNames = new(StringComparer.OrdinalIgnoreCase); // (the last name of each device)
    /// <summary>a140: the cameras connected now. The main window reads them; the texts below are read too often for that.</summary>
    internal InputDevice[] Cameras
    {
        set
        {
            string? before = LoadedCameraName;
            _cameras = value;
            foreach (var camera in value) _cameraNames[camera.Id] = camera.Name;
            OnPropertyChanged(nameof(LiveCameraName));
            NotifyOutputMediaProperties();
            Media.CameraStatusChanged();
            // A status line that speaks of this camera by the name it had says what the camera does, by the name of now.
            if (before != null && before != LoadedCameraName && StatusText.Contains(before, StringComparison.Ordinal)) StatusText = Media.CameraStatusText ?? StatusText;
            // (every text about a camera has the name after "· ": there only, not in the words or in a longer name)
            if (before != null && LoadedCameraName is { } now && _cameraOwnership is { } ownership)
                NameCamera(Regex.Replace(ownership.Status, $@"(?<=· ){Regex.Escape(before)}(?= ·|$)", _ => now));
        }
    }
    private string? LoadedCameraName => MediaPlaybackService.IsCameraSource(Media.Source) ? MediaDisplayName(Media.Source) : null;

    private CameraOwnership? _cameraOwnership;
    private bool _namesCamera;

    /// <summary>a069, a140: the news of the output camera. The settings window and the caption window read the same text, with the name of now.</summary>
    internal void WatchCamera(CameraOwnership ownership)
    {
        _cameraOwnership = ownership;
        ownership.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(CameraOwnership.Status) || _namesCamera || !Media.HasCamera) return;
            ShowCameraStatus(ownership.Status);
            NameCamera(Media.CameraStatusText ?? ownership.Status);
        };
    }

    // (no news: only the name in it)
    private void NameCamera(string status)
    {
        _namesCamera = true;
        try { _cameraOwnership!.Status = status; }
        finally { _namesCamera = false; }
    }

    /// <summary>The camera's news on the status line, the strip and the page; what else is said of the devices comes with its own words.</summary>
    internal void ShowCameraStatus(string otherwise)
    {
        StatusText = Media.CameraStatusText ?? otherwise;
        Media.CameraStatusChanged();
    }

    /// <summary>The live camera of the settings, for the media page: its device's name, or its number while no name is known.</summary>
    public string LiveCameraName
        => CameraDeviceName(LiveCameraNumber, _settings.Get(AxicultusSettingKeys.LiveCameraPath) is { Length: > 0 } path ? path : null)
            ?? LiveCameraNumber.ToString(CultureInfo.InvariantCulture);

    // As DirectShowVideo.ConnectCamera picks it: a known device path wins over the number.
    // The loaded camera keeps its last name after it was unplugged, as in the status line.
    private string? CameraDeviceName(int number, string? path)
    {
        var name = Array.Find(_cameras, camera => path is null ? camera.CameraNumber == number : string.Equals(camera.Id, path, StringComparison.OrdinalIgnoreCase))?.Name;
        if (name is null && Media.CurrentCameraPath is { } loaded && (path is null
            ? Media.Source == MediaPlaybackService.CreateLiveCameraSource(number) : string.Equals(loaded, path, StringComparison.OrdinalIgnoreCase)))
            name = _cameraNames.GetValueOrDefault(loaded);
        return name is { Length: > 0 } ? name : null;
    }

    public string OutputMediaStatusText
    {
        get
        {
            if (!TryGetOutputStripMedia(out _, out var mediaPath))
            {
                return string.Empty;
            }

            var status = string.Equals(Media.Source, mediaPath, StringComparison.OrdinalIgnoreCase)
                ? BuildOutputMediaStatusText()
                : UiText.Get("MainViewModel", "MediaReady");
            if (Media.CameraProblem is { } problem // (a140: it names the camera itself)
                && string.Equals(Media.Source, mediaPath, StringComparison.OrdinalIgnoreCase)) return problem;
            var fileName = MediaDisplayName(mediaPath);
            return string.IsNullOrWhiteSpace(fileName)
                ? status
                : $"{status} | {fileName}";
        }
    }

    public SymbolRegular OutputMediaPlayPauseSymbol
    {
        get
        {
            if (!TryGetOutputStripMedia(out _, out var mediaPath))
            {
                return EsIcons.MediaPlay;
            }

            return string.Equals(Media.Source, mediaPath, StringComparison.OrdinalIgnoreCase)
                && Media.State == MediaPlaybackState.Playing
                    ? EsIcons.MediaPause
                    : EsIcons.MediaPlay;
        }
    }

    private string BuildOutputMediaStatusText()
    {
        var status = Media.StatusText;
        return Media.Duration > TimeSpan.Zero
            ? $"{status} {Media.PositionText}/{Media.DurationText}"
            : status;
    }

    /// <summary>FrmMain flowLayoutOutputLyrics/OutputInfo 에 보여 줄 비-PPT Output 본문이 있는가.</summary>
    public bool HasOutputLyricsText => !string.IsNullOrWhiteSpace(OutputLyricsText);

    // The output panel already displays the item title in its display row.
    public bool IsOutputHeaderTextVisible { get; }

    public string PreviewPanelTitleText => PreviewItem?.Title ?? string.Empty;

    public LiveQueueItem? PreviewPanelItem => PreviewItem;

    /// <summary>FrmMain PreviewPanelDisplayName 출처 셀: 선택된 Preview 항목의 legacy 종류.</summary>
    public string PreviewPanelSourceText => BuildPanelSourceText(PreviewItem, UiText.Get("MainViewModel", "PanelPreview"));

    /// <summary>FrmMain PreviewPanelDisplayName 상태 셀: Preview 전용 절/슬라이드 위치.</summary>
    public string PreviewPanelStatusText => BuildPreviewPanelStatusText();

    /// <summary>FrmMain OutputPanelDisplayName 제목 셀: 준비/라이브 Output 항목의 현재 제목.</summary>
    public string OutputPanelTitleText => GetOutputNavigationItem()?.Title ?? string.Empty;

    public LiveQueueItem? OutputPanelItem => GetOutputNavigationItem();

    /// <summary>FrmMain OutputPanelDisplayName 출처 셀: 준비/라이브 Output 항목의 legacy 종류.</summary>
    public string OutputPanelSourceText => BuildPanelSourceText(GetOutputNavigationItem(), UiText.Get("MainViewModel", "PanelOutput"));

    /// <summary>FrmMain OutputPanelDisplayName 상태 셀: Output 전용 준비/LIVE/숨김 상태와 위치.</summary>
    public string OutputPanelStatusText => BuildOutputPanelStatusText(GetOutputNavigationItem());

    private bool _disposed;
    private IDisposable? _referenceAlertHideDelay;
    private int _referenceAlertHideGeneration;

    // 폰트 크기 조절 범위·단계(설정 Validate 범위 24~120 과 일치).
    private const int LyricsFontSizeMin = 24;
    private const int LyricsFontSizeMax = 120;
    private const int LyricsFontSizeStep = 4;

    // 줄 간격 조절 범위·단계(설정 Validate 범위 100~220% 와 일치).
    private const int LyricsLineSpacingMin = 100;
    private const int LyricsLineSpacingMax = 220;
    private const int LyricsLineSpacingStep = 10;

    // 현재 줄 간격(%). +/- 커맨드 활성/비활성 판별에도 쓰인다.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IncreaseLyricsLineSpacingCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseLyricsLineSpacingCommand))]
    private int _activeLyricsLineSpacing = AxicultusSettingKeys.LyricsMonitorLineSpacingPercent.DefaultValue;

    // Display Panel 글자 크기 비율 조절 범위·단계(설정 Validate 범위 50~200% 와 일치). FrmMain Def_PanelFont 크기.
    private const int LyricsPanelFontScaleMin = 50;
    private const int LyricsPanelFontScaleMax = 200;
    private const int LyricsPanelFontScaleStep = 10;

    // 현재 Display Panel 글자 크기 비율(%). +/- 커맨드 활성/비활성 판별에도 쓰인다.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IncreasePanelFontScaleCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecreasePanelFontScaleCommand))]
    private int _activePanelFontScale = AxicultusSettingKeys.LyricsMonitorPanelFontScalePercent.DefaultValue;

    [ObservableProperty] private bool _activePanelTextColorAsRegion1 = AxicultusSettingKeys.LyricsMonitorPanelTextColorFollowRegion1.DefaultValue;
    [ObservableProperty] private bool _activePanelFontBold = AxicultusSettingKeys.LyricsMonitorPanelBold.DefaultValue;
    [ObservableProperty] private bool _activePanelFontItalic = AxicultusSettingKeys.LyricsMonitorPanelItalic.DefaultValue;
    [ObservableProperty] private bool _activePanelFontUnderline = AxicultusSettingKeys.LyricsMonitorPanelUnderline.DefaultValue;
    [ObservableProperty] private bool _activePanelFontShadow = AxicultusSettingKeys.LyricsMonitorPanelShadow.DefaultValue;
    [ObservableProperty] private bool _activePanelFontOutline = AxicultusSettingKeys.LyricsMonitorPanelOutline.DefaultValue;

    // 본문 여백 조절 범위·단계(설정 Validate 범위 0~400px 와 일치). FrmMain ShowLeftMargin/Right/Bottom 대응.
    private const int LyricsBodyMarginMin = 0;
    private const int LyricsBodyMarginMax = 400;
    private const int LyricsBodyMarginStep = 8;

    // 현재 본문 좌/우/아래 여백(px). +/- 커맨드 활성/비활성 판별에도 쓰인다.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IncreaseLyricsLeftMarginCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseLyricsLeftMarginCommand))]
    private int _activeLyricsLeftMargin = AxicultusSettingKeys.LyricsMonitorBodyLeftMargin.DefaultValue;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IncreaseLyricsRightMarginCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseLyricsRightMarginCommand))]
    private int _activeLyricsRightMargin = AxicultusSettingKeys.LyricsMonitorBodyRightMargin.DefaultValue;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IncreaseLyricsBottomMarginCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseLyricsBottomMarginCommand))]
    private int _activeLyricsBottomMargin = AxicultusSettingKeys.LyricsMonitorBodyBottomMargin.DefaultValue;

    // 이중 언어 영역 간 세로 간격 조절 범위·단계(설정 Validate 범위 0~100px 와 일치). FrmMain Ind_Reg2TopUpDown.
    private const int LyricsRegionGapMin = 0;
    private const int LyricsRegionGapMax = 100;
    private const int LyricsRegionGapStep = 4;

    // 현재 이중 언어 영역 간 세로 간격(px). +/- 커맨드 활성/비활성 판별에도 쓰인다.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IncreaseRegionGapCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseRegionGapCommand))]
    private int _activeRegionGap = AxicultusSettingKeys.LyricsMonitorRegionGapPx.DefaultValue;

    // 본문 세로 위치 오프셋 조절 범위·단계(설정 Validate 범위 -300~300px 와 일치). FrmMain Ind_Reg1TopUpDown.
    private const int LyricsBodyVOffsetMin = -300;
    private const int LyricsBodyVOffsetMax = 300;
    private const int LyricsBodyVOffsetStep = 8;

    // 현재 본문 세로 위치 오프셋(px, 음수=위). +/- 커맨드 활성/비활성 판별에도 쓰인다.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveBodyDownCommand))]
    [NotifyCanExecuteChangedFor(nameof(MoveBodyUpCommand))]
    private int _activeBodyVerticalOffset = AxicultusSettingKeys.LyricsMonitorBodyVerticalOffset.DefaultValue;

    // 현재 폰트 효과 상태(인스펙터 ToggleButton IsChecked 바인딩용). 설정에서 유래.
    [ObservableProperty] private bool _activeLyricsBold = AxicultusSettingKeys.LyricsMonitorBold.DefaultValue;
    [ObservableProperty] private bool _activeLyricsItalic = AxicultusSettingKeys.LyricsMonitorItalic.DefaultValue;
    [ObservableProperty] private bool _activeLyricsShadow = AxicultusSettingKeys.LyricsMonitorShadow.DefaultValue;
    [ObservableProperty] private bool _activeLyricsUnderline = AxicultusSettingKeys.LyricsMonitorUnderline.DefaultValue;
    // 현재 "코드/악상 표시"(FrmMain Def_Notations) 상태 — on 이면 송출 본문에 코드 줄을 함께 그린다(조옮김은 코드 표시 on 일 때만 의미).
    [ObservableProperty] private bool _activeLyricsNotations = AxicultusSettingKeys.LyricsMonitorShowNotations.DefaultValue;
    [ObservableProperty] private bool _activeLyricsEmphasisChorusOnly = AxicultusSettingKeys.LyricsMonitorEmphasisChorusOnly.DefaultValue;
    [ObservableProperty] private bool _activeLyricsInterlace = AxicultusSettingKeys.LyricsMonitorInterlace.DefaultValue;
    // 현재 Display Panel 전체 표시 상태(FrmMain Def_PanelShow).
    [ObservableProperty] private bool _activeLyricsDisplayPanel = AxicultusSettingKeys.LyricsMonitorShowDisplayPanel.DefaultValue;
    // 현재 Display Panel 투명 배경 상태(메뉴 체크 바인딩용).
    [ObservableProperty] private bool _activeLyricsPanelTransparent = AxicultusSettingKeys.LyricsMonitorPanelTransparent.DefaultValue;
    // 현재 위치 인디케이터 표시 상태(인스펙터 ToggleButton IsChecked 바인딩용).
    [ObservableProperty] private bool _activeLyricsPositionIndicator = AxicultusSettingKeys.LyricsMonitorShowPositionIndicator.DefaultValue;
    // 현재 "절 헤딩 표시" 상태(인스펙터/메뉴 토글 IsChecked 바인딩용, FrmMain Def_Head All).
    [ObservableProperty] private bool _activeLyricsVerseHeading = AxicultusSettingKeys.LyricsMonitorShowVerseHeading.DefaultValue;
    // 현재 곡 번호 표시 상태(메뉴 체크 바인딩용, Display Panel).
    [ObservableProperty] private bool _activeLyricsItemNumber = AxicultusSettingKeys.LyricsMonitorShowItemNumber.DefaultValue;
    // 현재 "정보 패널 제목 표시"(FrmMain Def_PanelTitle) 상태(메뉴 토글 IsChecked 바인딩용).
    [ObservableProperty] private bool _activeLyricsTitleOnPanel = AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel.DefaultValue;
    // 현재 저작권 표시 상태(메뉴 체크 바인딩용, Display Panel).
    [ObservableProperty] private bool _activeLyricsCopyright = AxicultusSettingKeys.LyricsMonitorShowCopyright.DefaultValue;
    // 현재 다음 항목 표시 상태(메뉴 체크 바인딩용, Display Panel PrevNext).
    [ObservableProperty] private bool _activeLyricsNextItem = AxicultusSettingKeys.LyricsMonitorShowNextItem.DefaultValue;
    // 현재 전환 페이드 사용 상태(메뉴 체크 바인딩용, FrmMain 전환 효과).
    [ObservableProperty] private bool _activeFadeTransition = AxicultusSettingKeys.LyricsMonitorUseFadeTransition.DefaultValue;
    // 현재 전환 길이(ms). 메뉴 프리셋(빠르게/보통/느리게) 체크 표시 계산에 쓰인다.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TransitionIsFast))]
    [NotifyPropertyChangedFor(nameof(TransitionIsNormal))]
    [NotifyPropertyChangedFor(nameof(TransitionIsSlow))]
    private int _activeTransitionDurationMs = AxicultusSettingKeys.LyricsMonitorTransitionDurationMs.DefaultValue;

    // 전환 길이 프리셋 메뉴 체크 표시(빠르게 150 / 보통 250 / 느리게 500). 현재 ms 와 일치할 때만 체크.
    public bool TransitionIsFast => ActiveTransitionDurationMs == 150;
    public bool TransitionIsNormal => ActiveTransitionDurationMs == 250;
    public bool TransitionIsSlow => ActiveTransitionDurationMs == 500;

    // 현재 전환 모션 종류(메뉴 체크 바인딩용, Fade/Slide 4방향).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsFade))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsSlideLeft))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsSlideRight))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsSlideUp))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsSlideDown))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsZoomIn))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsZoomOut))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsSpin))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsFlipH))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsFlipV))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsRevealCircle))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsRevealRectangle))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsWipeRight))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsWipeLeft))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsWipeDown))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsWipeUp))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsBlindsH))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsBlindsV))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsCheckerboard))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsDiamond))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsDoorsOpen))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsDoorsClose))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsStar))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsCross))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsBowTie))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsHeart))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsWedge))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsSpiral))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsWindMill))]
    [NotifyPropertyChangedFor(nameof(TransitionKindIsFanUp))]
    private LyricsTransitionKind _activeTransitionKind = AxicultusSettingKeys.LyricsMonitorTransitionKind.DefaultValue;
    // 현재 적용된 슬라이드/절 전환 종류(같은 항목 안 절·슬라이드 이동 때). 항목 전환(_activeTransitionKind)과 별개. 콤보에 바인딩.
    [ObservableProperty] private LyricsTransitionKind _activeSlideTransitionKind = AxicultusSettingKeys.LyricsMonitorSlideTransitionKind.DefaultValue;

    public bool TransitionKindIsFade => ActiveTransitionKind == LyricsTransitionKind.Fade;
    public bool TransitionKindIsSlideLeft => ActiveTransitionKind == LyricsTransitionKind.SlideFromLeft;
    public bool TransitionKindIsSlideRight => ActiveTransitionKind == LyricsTransitionKind.SlideFromRight;
    public bool TransitionKindIsSlideUp => ActiveTransitionKind == LyricsTransitionKind.SlideFromTop;
    public bool TransitionKindIsSlideDown => ActiveTransitionKind == LyricsTransitionKind.SlideFromBottom;
    public bool TransitionKindIsZoomIn => ActiveTransitionKind == LyricsTransitionKind.ZoomIn;
    public bool TransitionKindIsZoomOut => ActiveTransitionKind == LyricsTransitionKind.ZoomOut;
    public bool TransitionKindIsSpin => ActiveTransitionKind == LyricsTransitionKind.Spin;
    public bool TransitionKindIsFlipH => ActiveTransitionKind == LyricsTransitionKind.FlipHorizontal;
    public bool TransitionKindIsFlipV => ActiveTransitionKind == LyricsTransitionKind.FlipVertical;
    public bool TransitionKindIsRevealCircle => ActiveTransitionKind == LyricsTransitionKind.RevealCircle;
    public bool TransitionKindIsRevealRectangle => ActiveTransitionKind == LyricsTransitionKind.RevealRectangle;
    public bool TransitionKindIsWipeRight => ActiveTransitionKind == LyricsTransitionKind.WipeRight;
    public bool TransitionKindIsWipeLeft => ActiveTransitionKind == LyricsTransitionKind.WipeLeft;
    public bool TransitionKindIsWipeDown => ActiveTransitionKind == LyricsTransitionKind.WipeDown;
    public bool TransitionKindIsWipeUp => ActiveTransitionKind == LyricsTransitionKind.WipeUp;
    public bool TransitionKindIsBlindsH => ActiveTransitionKind == LyricsTransitionKind.BlindsHorizontal;
    public bool TransitionKindIsBlindsV => ActiveTransitionKind == LyricsTransitionKind.BlindsVertical;
    public bool TransitionKindIsCheckerboard => ActiveTransitionKind == LyricsTransitionKind.Checkerboard;
    public bool TransitionKindIsDiamond => ActiveTransitionKind == LyricsTransitionKind.Diamond;
    public bool TransitionKindIsDoorsOpen => ActiveTransitionKind == LyricsTransitionKind.DoorsOpen;
    public bool TransitionKindIsDoorsClose => ActiveTransitionKind == LyricsTransitionKind.DoorsClose;
    public bool TransitionKindIsStar => ActiveTransitionKind == LyricsTransitionKind.Star;
    public bool TransitionKindIsCross => ActiveTransitionKind == LyricsTransitionKind.Cross;
    public bool TransitionKindIsBowTie => ActiveTransitionKind == LyricsTransitionKind.BowTie;
    public bool TransitionKindIsHeart => ActiveTransitionKind == LyricsTransitionKind.Heart;
    public bool TransitionKindIsWedge => ActiveTransitionKind == LyricsTransitionKind.Wedge;
    public bool TransitionKindIsSpiral => ActiveTransitionKind == LyricsTransitionKind.Spiral;
    public bool TransitionKindIsWindMill => ActiveTransitionKind == LyricsTransitionKind.WindMill;
    public bool TransitionKindIsFanUp => ActiveTransitionKind == LyricsTransitionKind.FanUp;
    // 현재 제목 헤딩 표시 상태(인스펙터 ToggleButton IsChecked 바인딩용, §7.3-A).
    [NotifyPropertyChangedFor(nameof(DefaultHeadingChoice))]
    [ObservableProperty] private bool _activeLyricsTitleHeading = AxicultusSettingKeys.LyricsMonitorShowTitleHeading.DefaultValue;
    // 현재 외곽선 효과 상태(인스펙터 ToggleButton IsChecked 바인딩용, §7.3-A 폰트 효과).
    [ObservableProperty] private bool _activeLyricsOutline = AxicultusSettingKeys.LyricsMonitorOutline.DefaultValue;
    // 현재 제목 헤딩 가로 정렬 상태(인스펙터 정렬 버튼 강조용, §7.3-A Heading Align).
    [NotifyPropertyChangedFor(nameof(DefaultHeadingAlignmentChoice))]
    [ObservableProperty] private LyricsTextAlignment _activeTitleHeadingAlignment = AxicultusSettingKeys.LyricsMonitorTitleHeadingAlignment.DefaultValue;
    // 현재 "제목 헤딩 첫 화면만" 상태(인스펙터 ToggleButton IsChecked 바인딩용, §7.3-A).
    [NotifyPropertyChangedFor(nameof(DefaultHeadingChoice))]
    [ObservableProperty] private bool _activeTitleHeadingFirstScreenOnly = AxicultusSettingKeys.LyricsMonitorTitleHeadingFirstScreenOnly.DefaultValue;
    // 현재 "헤딩이 본문 정렬 따름"(FrmMain AsR1) 상태 — on 이면 헤딩이 본문(Region1) 정렬을 그대로 사용.
    [NotifyPropertyChangedFor(nameof(DefaultHeadingAlignmentChoice))]
    [ObservableProperty] private bool _activeTitleHeadingFollowBody = AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowBody.DefaultValue;
    // 현재 "헤딩이 보조 영역(Region2) 정렬 따름"(FrmMain AsR2) 상태 — on 이면 헤딩이 Region2 정렬을 사용(AsR1 보다 우선).
    [NotifyPropertyChangedFor(nameof(DefaultHeadingAlignmentChoice))]
    [ObservableProperty] private bool _activeTitleHeadingFollowRegion2 = AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowRegion2.DefaultValue;
    // 자동 회전 활성 상태(View 가 이 값을 보고 DispatcherTimer 시작/정지). 라이브 종료 시 자동 해제.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoRotateChecked))]
    private bool _isAutoRotating;
    // 자동 회전 간격(초) — 설정에서 유래, View 타이머가 참조.
    [ObservableProperty] private int _autoRotateIntervalSeconds = AxicultusSettingKeys.AutoRotateIntervalSeconds.DefaultValue;
    // 자동 회전 모드(One/One-Repeat/Group/Group-Repeat) — 설정에서 유래, 콤보 선택에 바인딩. 끝 절/슬라이드 도달 시 동작이 모드별로 다르다.
    [ObservableProperty] private AutoRotateMode _activeAutoRotateMode = AxicultusSettingKeys.AutoRotateMode.DefaultValue;
    // 대기 화면(Gap) 모드(없음/검정/기본/로고) — 출력 메뉴 "대기 화면(Gap)" 콤보에 바인딩. 설정에서 유래, 출력이 라이브 갱신한다.
    [ObservableProperty] private GapItemMode _activeGapItemOption = AxicultusSettingKeys.GapItemOption.DefaultValue;
    // 대기 화면(Gap) 전환 페이드 사용 여부 — 출력 메뉴 토글.
    [ObservableProperty] private bool _activeGapItemUseFade = AxicultusSettingKeys.GapItemUseFade.DefaultValue;
    // 대기 화면(Gap) "로고" 모드에서 보여줄 이미지 경로 — 출력 메뉴 로고 선택/지우기.
    [ObservableProperty] private string _activeGapItemLogoFile = AxicultusSettingKeys.GapItemLogoFile.DefaultValue;
    private GapItemMode _alternateGapItemOption = GapItemMode.None;

    // 현재 글자색/배경색/Display Panel 배경색의 hex 표기("#RRGGBB"). 인스펙터 hex 입력칸 표시·프리셋 너머 세분 색 지정용.
    [NotifyPropertyChangedFor(nameof(DefaultRegion2ColorHex))]
    [ObservableProperty] private string _activeTextColorHex = "#000000";
    [ObservableProperty] private string _activeBackgroundColorHex = "#FFFFFF";
    [ObservableProperty] private string _activePanelColorHex = "#000000";
    [ObservableProperty] private string _activePanelTextColorHex = "#000000";

    // 출력 모양 템플릿(저장/불러오기) — 새 템플릿 이름 입력, 선택된 기존 템플릿.
    [ObservableProperty] private string _newAppearanceTemplateName = "";
    [ObservableProperty] private string? _selectedAppearanceTemplate;

    /// <summary>저장된 출력 모양 템플릿 이름 목록(우측 인스펙터 콤보 바인딩, §7.3-A).</summary>
    public ObservableCollection<string> AppearanceTemplateNames { get; } = [];

    /// <summary>현재 가사 가로 정렬의 한글 라벨(인스펙터 "현재 정렬" 표시용).</summary>
    public string ActiveLyricsAlignmentLabel
        => ActiveLyricsAlignment switch
        {
            LyricsTextAlignment.Left => UiText.Get("MainViewModel", "AlignLeft"),
            LyricsTextAlignment.Right => UiText.Get("MainViewModel", "AlignRight"),
            _ => UiText.Get("MainViewModel", "AlignCenter"),
        };

    /// <summary>현재 가사 세로 정렬의 한글 라벨.</summary>
    public string ActiveLyricsVerticalAlignmentLabel
        => ActiveLyricsVerticalAlignment switch
        {
            LyricsVerticalAlignment.Top => UiText.Get("MainViewModel", "AlignTop"),
            LyricsVerticalAlignment.Bottom => UiText.Get("MainViewModel", "AlignBottom"),
            _ => UiText.Get("MainViewModel", "AlignCenter"),
        };

    private async Task<bool> TryLoadLegacyWorshipListAsync(string name)
    {
        if (_worshipLists is not ILegacyWorshipListStore legacyStore)
        {
            return false;
        }

        var xml = await legacyStore.LoadLegacyXmlAsync(name).ConfigureAwait(true);
        if (xml is null)
        {
            return false;
        }

        await OpenLegacySessionAsync(name, xml).ConfigureAwait(true);
        return true;
    }

    private string? _sessionTemplateFormat;
    // a123: the setting DefaultMediaFormat is this list's: its header has media fields, or the operator set it with the list open.
    // Until a list is opened the setting is all there is: a new list takes it.
    private bool _listCarriesMedia = true;

    internal void ApplySessionFormat(string format)
    {
        RestoreShowKeySettings(); // (what a key changed for the show is no value to come back over this format)
        SessionFormatTemplate.Transfer(_settings, format, load: true);
        _sessionTemplateFormat = format;
        if (ItemMediaOptions.Read(format) != new ItemMediaOptions()) _listCarriesMedia = true;
    }

    internal async Task<bool> ApplySessionTemplateAsync(string format)
    {
        if (RefuseListEdit()) return false;
        ApplySessionFormat(format);
        WorshipListHasUnsavedChanges = true;
        if (string.IsNullOrWhiteSpace(CurrentWorshipListName)) return true;
        HasPendingWorshipListSave = true; // (when the save below fails, closing tries again and asks)
        await QuickSaveWorshipListAsync();
        return !WorshipListHasUnsavedChanges;
    }

    internal string GetSessionFormat() => SessionFormatTemplate.Transfer(SettingsWithoutShowKeys(), _sessionTemplateFormat, load: false, _listCarriesMedia);

    private string _knownListFormat = "";

    // FrmMain keeps the default formats in the list and saves the list at each change of one (ApplyDefaultData). A list
    // that kept its old formats would put them back over the change at the next start. The reset of all settings leaves
    // the list file as it is.
    private void SaveListWithChangedFormat(bool byOperator)
    {
        var format = GetSessionFormat();
        if (format == _knownListFormat) return;
        _knownListFormat = format;
        if (_replacingQueue || !byOperator
            || string.IsNullOrWhiteSpace(CurrentWorshipListName) || !ListEditsAllowed) return;
        _sessionTemplateFormat ??= ""; // the list has a format of its own from now on (WriteWorshipListAsync)
        _queueRevision++;
        WorshipListHasUnsavedChanges = true;
        HasPendingWorshipListSave = true;
    }

    // The open list is a file of the working folder it was read from. In another folder its name can be another list's: the
    // rows stay on screen without a name, so nothing is saved over that one until the operator opens a list or names this one.
    private void LeaveListOfFormerFolder(SettingsChangedEventArgs args)
    {
        if (!ContainsKey(args.ChangedKeys, AxicultusSettingKeys.WorkingFolder.Id) || string.IsNullOrWhiteSpace(CurrentWorshipListName)
            || IsSameFolder(args.Previous.General.WorkingFolder, args.Current.General.WorkingFolder)) return;
        string told = UiText.Format("MainViewModel", "ListOfAnotherFolder", CurrentWorshipListName);
        // Notes typed a moment ago are in no file yet: they go to the notes of the unnamed session, after the ones it has.
        if (HasPendingWorshipListSave && _listNotes.Length > 0)
        {
            string unnamed = SessionNotes.GetNotes(UnnamedSessionKey);
            told += " " + (SessionNotes.SetNotes(UnnamedSessionKey, unnamed.Length == 0 ? _listNotes : unnamed + "\r\n----------\r\n" + _listNotes)
                ? UiText.Get("MainViewModel", "NotesKeptUnnamed") : UiText.Format("MainViewModel", "NotesNotKept", _listNotes));
        }
        HasPendingWorshipListSave = false; // (WorshipListHasUnsavedChanges stays: closing asks)
        SetCurrentWorshipList("", null);
        TellAfterTheCommand(told);
    }

    private static bool IsSameFolder(string one, string other)
    {
        static string Full(string folder) => string.IsNullOrWhiteSpace(folder) ? "" : Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return string.Equals(Full(one), Full(other), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The working folder now, for a recovery draft: it belongs to the lists of the folder it was made in.</summary>
    internal string WorkingFolder => _settings.Current.General.WorkingFolder;

    internal async Task OpenLegacySessionAsync(string name, string xml, bool importCopy = false)
    {
        if (importCopy && RefuseListEdit()) return; // (without it a saved list is opened)
        if (!await SavePendingWorshipListChangesAsync()) return;
        var items = EswWorshipListParser.Parse(xml, out var sessionFormat, out var sessionNotes);
        if (items.Count == 0 && sessionNotes is null)
        {
            StatusText = UiText.Format("MainViewModel", "LegacyListEmpty", name);
            return;
        }

        if (importCopy) name = GetAvailableImportName(name);
        _songDatabaseError = null;
        var queueItems = await BuildEswQueueItemsAsync(items).ConfigureAwait(true);
        // An edit made while the songs were read belongs to the list on screen and is saved there first.
        if (!await SavePendingWorshipListChangesAsync()) return;
        LoadQueue(queueItems, sessionFormat);
        if (importCopy)
        {
            SetCurrentWorshipList(name, sessionNotes);
            _worshipLists.ExpectAtNextSave(name, replace: false);
            WorshipListHasUnsavedChanges = true;
            // The copy exists only on screen: closing or switching lists must save it like any other edit,
            // and the next start opens it once it has been saved.
            HasPendingWorshipListSave = true;
            _settings.Set(AxicultusSettingKeys.CurrentWorshipListName, name);
            StatusText = UiText.Format("MainViewModel", "WorshipListImported", name, items.Count) + SongDatabaseErrorSuffix();
            return;
        }
        RecordRecentWorshipList(name, sessionNotes);
        WorshipListHasUnsavedChanges = false;
        StatusText = UiText.Format("MainViewModel", "LegacyListLoaded", name, items.Count) + SongDatabaseErrorSuffix();
    }

    private string GetAvailableImportName(string name)
    {
        var saved = _worshipLists.ListNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidate = name.Trim();
        try
        {
            if (!saved.Contains(candidate) && !SessionNotes.HasNotes(candidate)) return candidate;
        }
        catch (ArgumentException)
        {
            candidate = UiText.Get("MainViewModel", "ImportedListName");
            if (!saved.Contains(candidate) && !SessionNotes.HasNotes(candidate)) return candidate;
        }

        var prefix = candidate.Length > 90 ? candidate[..90] : candidate;
        for (var suffix = 2; ; suffix++)
        {
            candidate = $"{prefix} ({suffix})";
            if (!saved.Contains(candidate) && !SessionNotes.HasNotes(candidate)) return candidate;
        }
    }

    private async Task<bool> TryMergeLegacyWorshipListAsync(string name)
    {
        if (_worshipLists is not ILegacyWorshipListStore legacyStore)
        {
            return false;
        }

        var xml = await legacyStore.ReadLegacyXmlAsync(name).ConfigureAwait(true);
        if (xml is null)
        {
            return false;
        }

        var items = EswWorshipListParser.Parse(xml);
        if (items.Count == 0)
        {
            StatusText = UiText.Format("MainViewModel", "LegacyListMergeSkipped", name);
            return true;
        }

        _songDatabaseError = null;
        var added = await InsertEswWorshipListItemsAsync(items, targetItem: null).ConfigureAwait(true);
        StatusText = UiText.Format("MainViewModel", "LegacyListMerged", name, added, Queue.Count) + SongDatabaseErrorSuffix();
        return true;
    }

    /// <summary>
    /// 인-셸 "출력 모양" 인스펙터 프리셋(글자색 + 배경) — 별도 Settings 모달 없이 MainWindow 에서 즉시 적용,
    /// 설정→출력 VM(SettingsChanged) 경로로 라이브 반영(§7.5 P0 — 단일 콘솔 통합 첫걸음). 색은 ARGB 정수.
    /// </summary>
    public IReadOnlyList<OutputAppearancePreset> OutputAppearancePresets { get; } = new[]
    {
        new OutputAppearancePreset(UiText.Get("MainViewModel", "PresetWhiteOnBlack"), unchecked((int)0xFFFFFFFF), unchecked((int)0xFF000000), unchecked((int)0xFF000000), IsGradient: false),
        new OutputAppearancePreset(UiText.Get("MainViewModel", "PresetWhiteOnNavyGradient"), unchecked((int)0xFFFFFFFF), unchecked((int)0xFF1B2A4A), unchecked((int)0xFF0A1020), IsGradient: true),
        new OutputAppearancePreset(UiText.Get("MainViewModel", "PresetBlackOnWhite"), unchecked((int)0xFF000000), unchecked((int)0xFFFFFFFF), unchecked((int)0xFFFFFFFF), IsGradient: false),
        new OutputAppearancePreset(UiText.Get("MainViewModel", "PresetYellowOnDeepNavy"), unchecked((int)0xFFFFD24A), unchecked((int)0xFF101830), unchecked((int)0xFF101830), IsGradient: false),
    };

    /// <summary>
    /// 인-셸 가사 정렬 옵션(좌/중/우) — MainWindow 우측 인스펙터가 바인딩. 별도 Settings 모달 없이 즉시 적용,
    /// 설정→출력 VM(SettingsChanged) 경로로 라이브 반영(§7.3-A / §7.5 P0-a).
    /// </summary>
    public IReadOnlyList<LyricsTextAlignment> LyricsAlignmentOptions { get; } = new[]
    {
        LyricsTextAlignment.Left,
        LyricsTextAlignment.Center,
        LyricsTextAlignment.Right,
    };

    /// <summary>인-셸 가사 세로 정렬 옵션(위/가운데/아래) — 우측 인스펙터 바인딩(§7.3-A).</summary>
    public IReadOnlyList<LyricsVerticalAlignment> LyricsVerticalAlignmentOptions { get; } = new[]
    {
        LyricsVerticalAlignment.Top,
        LyricsVerticalAlignment.Center,
        LyricsVerticalAlignment.Bottom,
    };

    // 현재 라이브 송출 중인 큐 항목의 Id(없으면 null). 슬라이드 이동이 "선택 항목 == 라이브 항목"일 때만
    // 출력을 갱신하도록 판별하는 데 쓴다.
    private string? _liveItemId;

    /// <summary>
    /// 현재 라이브 송출 중인 큐 항목의 Id(없으면 null). 예배 순서 목록이 "지금 출력 중인 항목"에 LIVE 표시를 붙이는 데 바인딩한다
    /// (선택 하이라이트는 선택일 뿐 라이브와 다를 수 있어 — 송출 후 다음으로 자동 이동하면 선택≠라이브). 공지 송출 시엔 센티넬(NoticeLiveId)이라 큐 항목과 안 맞아 표시 안 됨.
    /// </summary>
    public string? LiveItemId => _liveItemId;

    /// <summary>
    /// The worship-list row that is live, for the LIVE badge: a row, not an id, so the second row of a song that
    /// is in the list twice is not marked as well. Null for a notice, the gap screen and an item from outside the list.
    /// </summary>
    public LiveQueueItem? LiveRow => GetLiveQueueItem();

    // _liveItemId 를 바꾸는 단일 통로 — 값이 바뀌면 LiveItemId 변경을 알려 목록의 LIVE 표시가 갱신되게 한다(직접 대입 대신 이걸로).
    private void SetLiveItemId(string? id)
    {
        if (_liveItemId == id)
        {
            return;
        }

        _liveItemId = id;
        OnPropertyChanged(nameof(LiveItemId));
        OnPropertyChanged(nameof(LiveRow));
        OnPropertyChanged(nameof(CanSelectLiveItem)); // 라이브 항목이 바뀌면 "현재 송출 항목 선택" 활성/비활성도 바뀐다.
        OnPropertyChanged(nameof(IsOutputPowerPointContext));
        OnPropertyChanged(nameof(IsOutputHeaderTextVisible));
        OnPropertyChanged(nameof(OutputVisualSource));
        OnPropertyChanged(nameof(OutputVisualFillMode));
        OnPropertyChanged(nameof(OutputVisualSlideNumber));
        OnPropertyChanged(nameof(OutputVisualTitle));
        OnPropertyChanged(nameof(OutputVisualKind));
        OnPropertyChanged(nameof(HasOutputVisualSource));
        OnPropertyChanged(nameof(IsOutputVisualContext));
        OnPropertyChanged(nameof(OutputNavigationPositionLabel));
        RefreshOutputSurfaceText();
        NotifyOutputMediaProperties();
        NotifyOutputPanelDisplayProperties();
        SelectLiveItemCommand?.NotifyCanExecuteChanged();
    }

    // 현재 송출 중인 큐 항목을 선택한다(LIVE 배지 항목으로 점프). 라이브가 아니거나 그 항목이 큐에 없으면(공지 센티넬 등) 아무 일도 안 한다.
    private void SelectLiveItem()
    {
        var live = GetLiveQueueItem();
        if (live is not null)
        {
            SelectedItem = live;
            StatusText = UiText.Format("MainViewModel", "LiveItemSelected", live.Title);
        }
    }

    /// <summary>
    /// 검증 문제 목록에서 한 문제를 클릭하면 그 항목을 예배 순서에서 선택한다 — 운영자가 깨진 PPT·미디어로 바로 가 제거·교체하게 한다.
    /// 검증 후 항목 인스턴스가 교체됐을 수 있어 참조 대신 <b>Id</b> 로 큐의 현재 인스턴스를 찾는다. 이미 제거된 항목이면 상태바로 알린다.
    /// </summary>
    private void SelectWorshipProblemItem(WorshipItemProblem? problem)
    {
        if (problem is null)
        {
            return;
        }

        var match = Queue.FirstOrDefault(q => q is not null && string.Equals(q.Id, problem.Item.Id, StringComparison.Ordinal));
        if (match is null)
        {
            StatusText = UiText.Get("MainViewModel", "ItemAlreadyRemoved");
            return;
        }

        SelectedItem = match;
        StatusText = UiText.Format("MainViewModel", "ProblemItemSelected", (string.IsNullOrWhiteSpace(match.Title) ? match.Id : match.Title));
    }

    // "이 항목 서식 복사"로 담아 둔 항목별 서식(FormatData 문자열). 다른 항목에 "붙여넣기"하면 그대로 적용된다(없으면 null=붙여넣기 비활성).
    private string? _copiedItemFormatData;

    // 절 단위 페이지네이션 상태 — PPT 의 SlideNumber 와 대칭.
    // LyricsPageIndex: 현재 보여주는 절 인덱스(0-based). LyricsPageCount: 선택 곡의 총 절 수.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LyricsPageLabel))]
    [NotifyCanExecuteChangedFor(nameof(NextLyricsPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousLyricsPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextSlideCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousSlideCommand))]
    private int _lyricsPageIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LyricsPageLabel))]
    [NotifyCanExecuteChangedFor(nameof(NextLyricsPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousLyricsPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextSlideCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousSlideCommand))]
    private int _lyricsPageCount;

    /// <summary>
    /// 가사 절 페이지 표시 문자열(예: "2/3절"). 단일 절이거나 곡이 아니면 빈 문자열.
    /// MainWindow Preview 탭에서 절 이동 버튼 옆에 표시한다.
    /// </summary>
    public string LyricsPageLabel
        => LyricsPageCount <= 1
            ? string.Empty
            : UiText.Format("MainViewModel", "VersePosition", LyricsPageIndex + 1, LyricsPageCount);

    // 현재 곡의 페이지별 절 라벨(ToVersePages 와 1:1 정렬) — 절 라벨 직접 점프(JumpToLyricsSection)의 인덱스 근거.
    private IReadOnlyList<string> _pageLabels = Array.Empty<string>();

    /// <summary>
    /// 현재 선택 곡의 절 라벨 목록(중복 제거, 첫 등장 순서). Preview 탭의 절 라벨 점프 버튼이 바인딩한다.
    /// 곡이 아니거나 라벨이 없으면 비어 있음(레거시 FrmInfoScreen 절 버튼 1~9·c·b 즉시 이동 대응).
    /// </summary>
    public ObservableCollection<string> AvailableSectionLabels { get; } = [];

    /// <summary>
    /// FrmMain flowLayoutPreviewLyrics 대응: 선택 Preview 항목의 가사/성경 페이지 카드.
    /// </summary>
    public ObservableCollection<OperatorLyricsPageCard> PreviewLyricsPages { get; } = [];

    /// <summary>
    /// FrmMain flowLayoutOutputLyrics 대응: 현재 준비/라이브 Output 항목의 가사/성경 페이지 카드.
    /// </summary>
    public ObservableCollection<OperatorLyricsPageCard> OutputLyricsPages { get; } = [];

    public bool PreviewAreaShowNotations
    {
        get => _settings.Get(AxicultusSettingKeys.PreviewAreaShowNotations);
        set => _settings.Set(AxicultusSettingKeys.PreviewAreaShowNotations, value);
    }

    public bool HasPreviewLyricsPages => PreviewLyricsPages.Count > 0;

    public bool HasOutputLyricsPages => OutputLyricsPages.Count > 0;

    public string PreviewLyricsText
        => PreviewLyricsPages.FirstOrDefault(card => card.IsCurrent)?.BodyText ?? string.Empty;

    public bool HasPreviewLyricsText => !string.IsNullOrWhiteSpace(PreviewLyricsText);

    public string PreviewNavigationPositionLabel
        => PreviewItem is null || IsPowerPointItem(PreviewItem) && !PreviewDeckRead
            ? string.Empty
            : ComputePositionLabel(
                PreviewItem with { LyricsPageIndex = LyricsPageIndex },
                PowerPoint);

    public string OutputNavigationPositionLabel
    {
        get
        {
            if (_session.Current.State != LiveState.Off
                && !string.IsNullOrWhiteSpace(LiveBar.PositionLabel))
            {
                return LiveBar.PositionLabel;
            }

            return GetOutputNavigationItem() is { } item
                ? ComputePositionLabel(item, OutputPowerPoint)
                : string.Empty;
        }
    }

    // a078: while another deck is read PowerPoint still holds the last one's slide and count: not this item's.
    private bool PreviewDeckRead => string.Equals(PowerPoint.LoadedContentPath, PreviewItem?.ContentPath, StringComparison.OrdinalIgnoreCase);

    public ImageSource? PreviewVisualSource
        => PreviewItem is not null && IsPowerPointItem(PreviewItem)
            ? PreviewDeckRead && (PowerPoint.SlideBeingDrawn(PreviewItem.ContentPath) ?? PowerPoint.SlideNumber) == PowerPoint.SlideNumber ? PowerPoint.PreviewImage : null
            : PreviewItem?.PreviewSource;

    public Rendering.ImageFillMode PreviewVisualFillMode
        => PreviewItem is not null && IsPowerPointItem(PreviewItem)
            ? Rendering.ImageFillMode.Fit
            : PreviewItem?.PreviewFillMode ?? Rendering.ImageFillMode.Fit;

    public int PreviewVisualSlideNumber
        => PreviewItem is not null && IsPowerPointItem(PreviewItem)
            ? PowerPoint.SlideNumber
            : PreviewItem?.SlideNumber ?? 0;

    public string PreviewVisualTitle => PreviewItem?.Title ?? string.Empty;

    public string PreviewVisualKind => PreviewItem?.Kind ?? string.Empty;

    public bool HasPreviewVisualSource => PreviewVisualSource is not null;

    /// <summary>a077: the preview's scene holds the item's picture for the strip: not for a deck or a video without one
    /// (missing, broken or not exported yet), whose scene is a black box.</summary>
    public bool HasNextPicture => HasPreviewVisualSource
        || PreviewItem is { } item && !IsPowerPointItem(item) && (!LiveItemKindMatcher.IsMedia(item.Kind)
            || item.UseIndividualFormatting && SongFormatData.Parse(item.FormatData) is { BackgroundImagePath.Length: > 0 }); // (a078: its own background)

    public ImageSource? OutputVisualSource
    {
        get
        {
            var item = GetOutputNavigationItem();
            return item is not null && IsPowerPointItem(item)
                ? OutputPowerPoint.PreviewImage
                : item?.PreviewSource;
        }
    }

    public Rendering.ImageFillMode OutputVisualFillMode
        => GetOutputNavigationItem()?.PreviewFillMode ?? Rendering.ImageFillMode.Fit;

    public int OutputVisualSlideNumber
    {
        get
        {
            var item = GetOutputNavigationItem();
            return item is not null && IsPowerPointItem(item)
                ? OutputPowerPoint.SlideNumber
                : item?.SlideNumber ?? 0;
        }
    }

    public string OutputVisualTitle => GetOutputNavigationItem()?.Title ?? string.Empty;

    public string OutputVisualKind => GetOutputNavigationItem()?.Kind ?? string.Empty;

    public bool HasOutputVisualSource => OutputVisualSource is not null;

    public bool IsOutputVisualContext
        => HasOutputVisualSource
            && !IsOutputPowerPointContext
            && !IsOutputMediaContext
            && !HasOutputLyricsText;

    /// <summary>
    /// 미디어 재생 컨트롤 VM(상태·위치·볼륨·재생/정지/탐색). MainWindow Media 탭이 바인딩한다.
    /// (G1.2 / gap-analysis.md §4 G-α — 기존 placeholder 텍스트 대체, 테스트된 VM 의 UI 연결.)
    /// </summary>
    public MediaPlaybackViewModel Media { get; }

    /// <summary>
    /// PPT 미리보기 VM(슬라이드 렌더 이미지·상태). MainWindow PowerPoint 탭이 바인딩한다.
    /// (G1 / gap-analysis.md §4 G-α — placeholder "Decks: N" 대체, orphaned 렌더 서비스의 UI 연결.)
    /// </summary>
    public Rendering.PowerPointPreviewViewModel PowerPoint { get; }

    /// <summary>
    /// 송출(Output) PPT 상태. FrmMain 의 OutputItem 처럼 Preview 선택 변경과 별개로 현재 라이브 덱/슬라이드를 유지한다.
    /// </summary>
    public Rendering.PowerPointPreviewViewModel OutputPowerPoint { get; }

    /// <summary>
    /// 인라인 콘텐츠 브라우저 VM(폴더·곡·검색). MainWindow 좌측 "라이브러리" 탭이 바인딩한다
    /// — 별도 LibraryWindow 를 열지 않고 셸에서 곡을 찾아 예배 순서에 추가(§7.5 P0 단일 콘솔 통합).
    /// </summary>
    public LibraryViewModel Library { get; }

    /// <summary>
    /// 인라인 성경 브라우저 VM(버전·책·검색·구절). MainWindow 좌측 "성경" 탭이 바인딩한다
    /// — 별도 BibleWindow 없이 셸에서 구절을 찾아 예배 순서에 추가(§7.5 P0 단일 콘솔 통합).
    /// </summary>
    public BibleViewModel Bible { get; }

    /// <summary>
    /// 인라인 곡 검색 VM(폴더 가로지르는 다중 필드 검색). MainWindow 좌측 "검색" 탭이 바인딩한다
    /// — 별도 SearchUsageWindow 를 열지 않고 셸에서 곡을 찾아 예배 순서에 추가(§7.4 단일 콘솔 통합).
    /// (Titles/Usage 같은 관리용 기능은 기존 SearchUsageWindow 에 남겨 두고 팔레트로 연다.)
    /// </summary>
    public SearchUsageViewModel Search { get; }

    /// <summary>
    /// 명령 팔레트 VM(⌘K, §7.4) — 명령 카탈로그를 검색해 단일 진입점으로 실행. MainWindow 오버레이가 바인딩한다.
    /// </summary>
    public CommandPaletteViewModel CommandPalette { get; }

    public MainViewModel(
        ILiveSessionService session,
        IOutputWindowService output,
        ILiveSafetyPrompt safetyPrompt,
        ICommandTelemetry telemetry,
        IDisplayService display,
        ICommandCatalog commandCatalog,
        ISettingsService settings,
        MediaPlaybackViewModel media,
        Rendering.PowerPointPreviewViewModel powerPoint,
        Rendering.PowerPointPreviewViewModel outputPowerPoint,
        LibraryViewModel library,
        BibleViewModel bible,
        SearchUsageViewModel search,
        IWorshipListStore worshipLists,
        IAppearanceTemplateStore appearanceTemplates,
        Data.IAdminSongDetailRepository songDetail,
        IRecentWorshipLists recentWorshipLists,
        WorshipListValidator? worshipValidator = null,
        IPreviewWindowService? preview = null,
        Func<string, bool>? worshipMediaLauncher = null,
        Func<string, bool>? worshipItemEditLauncher = null,
        IPowerPointSlideShowControl? powerPointSlideShow = null,
        Func<TimeSpan, Action, IDisposable>? referenceAlertDelayScheduler = null,
        WorshipSessionNotesService? sessionNotes = null,
        Licensing.LicenceSession? licence = null)
    {
        _licence = licence ?? Licensing.LicenceSession.Off();
        _session = session;
        _output = output;
        // 스테이지 모니터 서비스 — DI 에선 PreviewWindowHost 와 같은 싱글톤이 주입된다(여기서 Open/Close 하면 그 호스트가 창을 띄움).
        // 테스트에서 미주입이면 독립 인스턴스(상태머신만 — 창 호스트 없이 상태 변화만 검증).
        _preview = preview ?? new PreviewWindowService();
        _safetyPrompt = safetyPrompt;
        _telemetry = telemetry;
        _display = display;
        _commandCatalog = commandCatalog;
        _settings = settings;
        _worshipLists = worshipLists;
        SessionNotes = sessionNotes ?? new WorshipSessionNotesService();
        _appearanceTemplates = appearanceTemplates;
        _songDetail = songDetail;
        _recentWorshipLists = recentWorshipLists;
        _worshipMediaLauncher = worshipMediaLauncher ?? LaunchWorshipMediaProcess;
        _worshipItemEditLauncher = worshipItemEditLauncher ?? LaunchWorshipItemEditProcess;
        _powerPointSlideShow = powerPointSlideShow ?? NullPowerPointSlideShowControl.Instance;
        _referenceAlertDelayScheduler = referenceAlertDelayScheduler ?? ScheduleReferenceAlertHideWithDispatcher;
        // 예배 순서 검증기 — 기본은 실제 파일 존재(File.Exists). 테스트는 가짜 판정을 주입해 디스크 없이 검증.
        _worshipValidator = worshipValidator ?? new WorshipListValidator();
        Media = media;
        Library = library;
        // A song row carries its folder's name, as FrmMain writes it (another PC finds the song by title and folder).
        if (worshipLists is WorshipListStore store) store.FolderName = no => Library.Folders.FirstOrDefault(f => f.FolderNo == no)?.Name;
        Bible = bible;
        Search = search;
        PowerPoint = powerPoint;
        OutputPowerPoint = outputPowerPoint;
        // 명령 팔레트(⌘K, §7.4) — 카탈로그를 검색해 ShortcutRegistry 바인딩으로 실행.
        // registry 는 BindShortcuts 에서 주입되므로(앱 시작 시) invoke 는 그 시점 이후 유효하다.
        CommandPalette = new CommandPaletteViewModel(_commandCatalog, id => _shortcutRegistry?.TryInvoke(id) ?? false);

        _session.SessionChanged += (_, e) =>
        {
            SettleSentVideo();
            ApplyLiveSnapshot(e.Snapshot);
            SyncOnAirMark();
        };
        _output.OutputChanged += OnOutputChanged;
        _preview.PreviewChanged += OnPreviewChanged;
        _settings.SettingsChanged += OnSettingsChanged;
        _knownListFormat = GetSessionFormat();
        _settings.SaveFailed += OnSettingNotSaved;
        _settings.LoadProblemFound += OnSettingsFileBroken;
        if (_settings is SettingsService own) own.ShowRuns = () => IsShowRunning;
        // 큐가 바뀔 때마다 "비어 있음" 상태를 갱신한다(추가·제거·로드 등 모든 변경 경로를 한 곳에서 반영).
        Queue.CollectionChanged += (_, e) =>
        {
            _queueRevision++;
            IsQueueEmpty = Queue.Count == 0;
            // An edited row is a new object in the old one's place.
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Replace && ReferenceEquals(e.OldItems![0], _sentRow))
                _sentRow = (LiveQueueItem?)e.NewItems![0];
            // A replacing load clears first and then adds; it checks once at its end.
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove) EndShowIfQueueEmpty();
            if (!_replacingQueue) SettleSentVideo();
            OnPropertyChanged(nameof(CanAddWorshipListSongsToUsages));
            OnPropertyChanged(nameof(NextStripHeading));
            // 큐가 비거나 차면 "전체 비우기" 가능 여부가 바뀌므로 명령 활성 상태를 갱신(생성 도중엔 명령이 아직 null 일 수 있어 가드).
            ClearWorshipListCommand?.NotifyCanExecuteChanged();
            // 큐 내용이 바뀌면 미저장 변경으로 표시 — 불러오기(LoadQueue)·저장·시작은 끝에서 false 로 되돌려 깨끗한 상태로 만든다.
            WorshipListHasUnsavedChanges = true;
            // FrmMain saves the list after every add/move/remove; here the named list is saved once the UI is idle
            // (HasPendingWorshipListSave). A replacing load is not an edit of the list it replaces.
            if (!_replacingQueue && !string.IsNullOrWhiteSpace(CurrentWorshipListName)) HasPendingWorshipListSave = true;
            // 라이브 항목이 큐에서 빠지면 "현재 송출 항목 선택" 가능 여부도 바뀐다.
            OnPropertyChanged(nameof(CanSelectLiveItem));
            OnPropertyChanged(nameof(LiveRow));
            SelectLiveItemCommand?.NotifyCanExecuteChanged();
            // 항목이 들고 나면 "전 항목 서식 지우기" 가능 여부(큐에 지울 서식 있는 항목 유무)도 바뀐다 — RelayCommand 는 수동 통지 필요.
            OnPropertyChanged(nameof(CanClearAllItemsFormatting));
            ClearAllItemsFormattingCommand?.NotifyCanExecuteChanged();
            NextPreviewItemCommand?.NotifyCanExecuteChanged();
            PreviousPreviewItemCommand?.NotifyCanExecuteChanged();
            FirstPreviewItemCommand?.NotifyCanExecuteChanged();
            LastPreviewItemCommand?.NotifyCanExecuteChanged();
        };
        // PPT 렌더 상태/슬라이드 변화에 슬라이드 이동 커맨드 활성 상태를 맞춘다.
        PowerPoint.PropertyChanged += OnPowerPointPropertyChanged;
        OutputPowerPoint.PropertyChanged += OnOutputPowerPointPropertyChanged;
        Media.PropertyChanged += OnMediaPropertyChanged;
        Media.CameraName = () => MediaDisplayName(Media.Source);
        Media.PlayRefused += OnMediaPlayRefused;
        Media.MayPlay = clip =>
        {
            if (clip.SourceKind != MediaSourceKind.File || TryResolveExistingFile(clip.Source, out _)) return true;
            StatusText = UiText.Format("MainViewModel", "MediaFileNotFound", clip.Source); // (what plays goes on)
            return false;
        };
        Media.Started += (_, _) => CloseVideosOutput(); // (it could not play)

        OpenOutputCommand = new RelayCommand(OpenOutput);
        CloseOutputCommand = new AsyncRelayCommand(CloseOutputAsync, () => _output.Current.IsOpen || Media.IsOutputPlayerVisible);
        OpenStageMonitorCommand = new RelayCommand(OpenStageMonitor);
        CloseStageMonitorCommand = new RelayCommand(CloseStageMonitor, () => IsStageMonitorOpen || _stageWaitingForDisplay);
        CopyPreviewToOutputCommand = new RelayCommand(CopyPreviewToOutput, CanCopyPreviewToOutput);
        CopyPreviewToOutputAndNextCommand = new RelayCommand(() => _ = GuardedSendAsync(next: true, () => { CopyPreviewToOutputAndNext(); return Task.CompletedTask; }), CanCopyPreviewToOutput);
        CopyPreviewToOutputShortcutCommand = new RelayCommand(CopyPreviewToOutputShortcut, CanCopyPreviewToOutput);
        CopyPreviewToOutputAndClearBlackCommand = new RelayCommand(CopyPreviewToOutputAndClearBlack, CanCopyPreviewToOutput);
        ShowPreviewTextModeCommand = new RelayCommand(() => ShowPreviewPanelMode(PreviewPanelMode.Text));
        ShowPreviewFormatModeCommand = new RelayCommand(() => ShowPreviewPanelMode(PreviewPanelMode.Format));
        ShowPreviewInfoModeCommand = new RelayCommand(() => ShowPreviewPanelMode(PreviewPanelMode.Info));
        WorshipListDoubleClickCommand = new AsyncRelayCommand(WorshipListDoubleClickAsync, CanWorshipListDoubleClick);
        SendWorshipSelectionToOutputCommand = new AsyncRelayCommand(() => SendWorshipSelectionAsync(goLive: false), CanWorshipListDoubleClick);
        PreviewToLiveCommand = new AsyncRelayCommand(() => GuardedSendAsync(next: true, PreviewToLiveAsync), CanPreviewToLive);
        GoLiveCommand = new AsyncRelayCommand(GoLiveAsync, CanGoLive);
        SendToOutputAndNextCommand = new AsyncRelayCommand(() => GuardedSendAsync(next: true, SendToOutputAndNextAsync), CanGoLive);
        StopLiveCommand = new AsyncRelayCommand(StopLiveAsync, () => _session.Current.State != LiveState.Off);
        NextItemCommand = new RelayCommand(NextItem, CanMoveNext);
        PreviousItemCommand = new RelayCommand(PreviousItem, CanMovePrevious);
        NextPreviewItemCommand = new RelayCommand(() => MovePreviewItem(+1), CanMovePreviewItem);
        PreviousPreviewItemCommand = new RelayCommand(() => MovePreviewItem(-1), CanMovePreviewItem);
        FirstPreviewItemCommand = new RelayCommand(() => MovePreviewItemToIndex(0), CanMovePreviewItem);
        LastPreviewItemCommand = new RelayCommand(() => MovePreviewItemToIndex(Queue.Count - 1), CanMovePreviewItem);
        JumpToNextNonRotatePreviewItemCommand = new AsyncRelayCommand(
            JumpToNextNonRotatePreviewItemAsync,
            CanJumpToNextNonRotatePreviewItem);
        LiveNextShortcutCommand = new AsyncRelayCommand(() => ExecuteLiveNavigationShortcutAsync(+1));
        LivePreviousShortcutCommand = new AsyncRelayCommand(() => ExecuteLiveNavigationShortcutAsync(-1));
        NextOutputItemCommand = new AsyncRelayCommand(() => MoveOutputItemAsync(+1), CanMoveOutputNext);
        PreviousOutputItemCommand = new AsyncRelayCommand(() => GuardedSendAsync(next: false, () => MoveOutputItemAsync(-1)), CanMoveOutputPrevious);
        FirstOutputItemCommand = new AsyncRelayCommand(
            () => MoveOutputItemToIndexAsync(0, MainCommandIds.LiveFirst),
            CanUseOutputItemNavigation);
        LastOutputItemCommand = new AsyncRelayCommand(
            () => MoveOutputItemToIndexAsync(Queue.Count - 1, MainCommandIds.LiveLast),
            CanUseOutputItemNavigation);
        JumpToNextNonRotateOutputItemCommand = new AsyncRelayCommand(
            JumpToNextNonRotateOutputItemAsync,
            CanJumpToNextNonRotateOutputItem);
        ToggleGapItemOptionCommand = new RelayCommand(ToggleGapItemOption);
        FirstItemCommand = new RelayCommand(FirstItem, CanMovePrevious);
        LastItemCommand = new RelayCommand(LastItem, CanMoveNext);
        HideOutputCommand = new AsyncRelayCommand(() => HideOutputAsync(blackout: false), CanUseLiveSafetyAction);
        BlackScreenCommand = new AsyncRelayCommand(() => HideOutputAsync(blackout: true), CanUseLiveSafetyAction);
        ClearOutputCommand = new AsyncRelayCommand(ClearOutputAsync, CanUseLiveSafetyAction);
        ToggleOutputBlackCommand = new AsyncRelayCommand(ToggleOutputBlackAsync, CanUseLiveSafetyAction);
        ToggleOutputClearCommand = new AsyncRelayCommand(ToggleOutputClearAsync, CanUseLiveSafetyAction);
        ToggleOutputLiveCommand = new AsyncRelayCommand(ToggleOutputLiveAsync, CanToggleOutputLive);
        SendLiveMessageCommand = new RelayCommand(SendLiveMessage, CanSendLiveMessage);
        ClearLiveMessageCommand = new RelayCommand(ClearLiveMessage, CanClearLiveMessage);
        ToggleOutputReferenceAlertCommand = new RelayCommand(ToggleOutputReferenceAlert, CanToggleOutputReferenceAlert);
        RestoreOutputCommand = new RelayCommand(RestoreOutput, () => _session.Current.State == LiveState.Hidden);
        RestartCurrentItemCommand = new AsyncRelayCommand(RestartCurrentItemAsync, CanRestartCurrentItem);
        RefreshOutputCommand = new RelayCommand(RefreshOutput, () => _output.Current.IsOpen);
        RefreshOutputVisualCommand = new RelayCommand(RefreshOutputVisual, CanRefreshOutputVisual);
        NextSlideCommand = new AsyncRelayCommand(NextPreviewPageAsync, CanGoNextSlide);
        PreviousSlideCommand = new AsyncRelayCommand(PreviousPreviewPageAsync, CanGoPreviousSlide);
        GoToSlideCommand = new AsyncRelayCommand<int>(GoToSlideAsync, CanGoToSlide);
        ReplayPreviewPowerPointSlideCommand = new AsyncRelayCommand<int>(ReplayPreviewPowerPointSlideAsync, CanGoToSlide);
        NextOutputSlideCommand = new AsyncRelayCommand(NextOutputPageAsync, CanGoNextOutputSlide);
        PreviousOutputSlideCommand = new AsyncRelayCommand(PreviousOutputPageAsync, CanGoPreviousOutputSlide);
        GoToOutputSlideCommand = new AsyncRelayCommand<int>(GoToOutputSlideAsync, CanGoToOutputSlide);
        ReplayOutputPowerPointSlideCommand = new AsyncRelayCommand<int>(ReplayOutputPowerPointSlideAsync, CanGoToOutputSlide);
        GoToPreviewLyricsPageCommand = new RelayCommand<int>(GoToPreviewLyricsPage, CanGoToPreviewLyricsPage);
        GoToOutputLyricsPageCommand = new RelayCommand<int>(GoToOutputLyricsPage, CanGoToOutputLyricsPage);
        GoToLastPreviewLyricsPageCommand = new RelayCommand(GoToLastPreviewLyricsPage, () => PreviewLyricsPages.Count > 0);
        GoToLastOutputLyricsPageCommand = new RelayCommand(GoToLastOutputLyricsPage, () => OutputLyricsPages.Count > 0);
        JumpToOutputLyricsSectionCommand = new RelayCommand<string>(JumpToOutputLyricsSection, CanJumpToOutputLyricsSection);
        ApplyOutputAppearanceCommand = new RelayCommand<OutputAppearancePreset>(ApplyOutputAppearance);
        ApplyLyricsAlignmentCommand = new RelayCommand<LyricsTextAlignment>(ApplyLyricsAlignment);
        ApplyLyricsVerticalAlignmentCommand = new RelayCommand<LyricsVerticalAlignment>(ApplyLyricsVerticalAlignment);
        ApplyBackgroundModeCommand = new RelayCommand<LyricsBackgroundMode>(ApplyBackgroundMode);
        ApplyGradientDirectionCommand = new RelayCommand<LyricsGradientDirection>(ApplyGradientDirection);
        ApplyRegionDisplayCommand = new RelayCommand<LyricsRegionDisplay>(ApplyRegionDisplay);
        IncreaseLyricsFontSizeCommand = new RelayCommand(() => StepLyricsFontSize(+LyricsFontSizeStep), () => ActiveLyricsFontSize < LyricsFontSizeMax);
        DecreaseLyricsFontSizeCommand = new RelayCommand(() => StepLyricsFontSize(-LyricsFontSizeStep), () => ActiveLyricsFontSize > LyricsFontSizeMin);
        IncreaseLyricsLineSpacingCommand = new RelayCommand(() => StepLyricsLineSpacing(+LyricsLineSpacingStep), () => ActiveLyricsLineSpacing < LyricsLineSpacingMax);
        DecreaseLyricsLineSpacingCommand = new RelayCommand(() => StepLyricsLineSpacing(-LyricsLineSpacingStep), () => ActiveLyricsLineSpacing > LyricsLineSpacingMin);
        // Display Panel 글자 크기 비율 +/- (FrmMain Def_PanelFont 크기).
        IncreasePanelFontScaleCommand = new RelayCommand(() => StepPanelFontScale(+LyricsPanelFontScaleStep), () => ActivePanelFontScale < LyricsPanelFontScaleMax);
        DecreasePanelFontScaleCommand = new RelayCommand(() => StepPanelFontScale(-LyricsPanelFontScaleStep), () => ActivePanelFontScale > LyricsPanelFontScaleMin);
        // 본문 좌/우/아래 여백 +/- (FrmMain ShowLeftMargin/Right/Bottom) — 폰트·줄간격 증감과 동일 구조.
        IncreaseLyricsLeftMarginCommand = new RelayCommand(() => StepLyricsLeftMargin(+LyricsBodyMarginStep), () => ActiveLyricsLeftMargin < LyricsBodyMarginMax);
        DecreaseLyricsLeftMarginCommand = new RelayCommand(() => StepLyricsLeftMargin(-LyricsBodyMarginStep), () => ActiveLyricsLeftMargin > LyricsBodyMarginMin);
        IncreaseLyricsRightMarginCommand = new RelayCommand(() => StepLyricsRightMargin(+LyricsBodyMarginStep), () => ActiveLyricsRightMargin < LyricsBodyMarginMax);
        DecreaseLyricsRightMarginCommand = new RelayCommand(() => StepLyricsRightMargin(-LyricsBodyMarginStep), () => ActiveLyricsRightMargin > LyricsBodyMarginMin);
        IncreaseLyricsBottomMarginCommand = new RelayCommand(() => StepLyricsBottomMargin(+LyricsBodyMarginStep), () => ActiveLyricsBottomMargin < LyricsBodyMarginMax);
        DecreaseLyricsBottomMarginCommand = new RelayCommand(() => StepLyricsBottomMargin(-LyricsBodyMarginStep), () => ActiveLyricsBottomMargin > LyricsBodyMarginMin);
        // 이중 언어 영역 간 세로 간격 +/- (FrmMain Ind_Reg2TopUpDown).
        IncreaseRegionGapCommand = new RelayCommand(() => StepRegionGap(+LyricsRegionGapStep), () => ActiveRegionGap < LyricsRegionGapMax);
        DecreaseRegionGapCommand = new RelayCommand(() => StepRegionGap(-LyricsRegionGapStep), () => ActiveRegionGap > LyricsRegionGapMin);
        // 본문 세로 위치 이동(FrmMain Ind_Reg1TopUpDown) — 아래(+)/위(-).
        MoveBodyDownCommand = new RelayCommand(() => StepBodyVerticalOffset(+LyricsBodyVOffsetStep), () => ActiveBodyVerticalOffset < LyricsBodyVOffsetMax);
        MoveBodyUpCommand = new RelayCommand(() => StepBodyVerticalOffset(-LyricsBodyVOffsetStep), () => ActiveBodyVerticalOffset > LyricsBodyVOffsetMin);
        ApplyTextColorHexCommand = new RelayCommand<string>(hex => ApplyColorHex(hex, isBackground: false));
        ApplyBackgroundColorHexCommand = new RelayCommand<string>(hex => ApplyColorHex(hex, isBackground: true));
        // 선택한 곡 항목의 글자색·정렬(이 항목만) — 프리셋/전역기본을 우클릭 메뉴에서 적용. 곡일 때만 활성.
        SetSelectedItemTextColorCommand = new RelayCommand<string?>(SetSelectedItemTextColor, _ => CanEditSelectedItemColor);
        SetSelectedItemAlignmentCommand = new RelayCommand<string?>(SetSelectedItemAlignment, _ => CanEditSelectedItemColor);
        SetSelectedItemFontSizeCommand = new RelayCommand<string?>(SetSelectedItemFontSize, _ => CanEditSelectedItemColor);
        SetSelectedItemFontNameCommand = new RelayCommand<string?>(SetSelectedItemFontName, _ => CanEditSelectedItemColor);
        SetSelectedItemBackgroundColorCommand = new RelayCommand<string?>(SetSelectedItemBackgroundColor, _ => CanEditSelectedItemColor);
        SetSelectedItemBackgroundImageCommand = new RelayCommand<string?>(SetSelectedItemBackgroundImage, _ => CanEditSelectedItemColor);
        SetSelectedItemBackgroundImageModeCommand = new RelayCommand<LyricsBackgroundMode>(SetSelectedItemBackgroundImageMode, _ => CanEditSelectedItemColor);
        SetSelectedItemMediaCommand = new RelayCommand<string?>(SetSelectedItemMedia, _ => CanEditSelectedItemColor);
        SetSelectedItemVerticalAlignmentCommand = new RelayCommand<LyricsVerticalAlignment>(SetSelectedItemVerticalAlignment, _ => CanEditSelectedItemColor);
        SetSelectedItemLeftMarginCommand = new RelayCommand<string?>(SetSelectedItemLeftMargin, _ => CanEditSelectedItemColor);
        SetSelectedItemRightMarginCommand = new RelayCommand<string?>(SetSelectedItemRightMargin, _ => CanEditSelectedItemColor);
        SetSelectedItemBottomMarginCommand = new RelayCommand<string?>(SetSelectedItemBottomMargin, _ => CanEditSelectedItemColor);
        SetSelectedItemTransitionCommand = new RelayCommand<TransitionEffectKind>(SetSelectedItemTransition, _ => CanEditSelectedItemColor);
        SetSelectedSlideTransitionCommand = new RelayCommand<TransitionEffectKind>(SetSelectedSlideTransition, _ => CanEditSelectedItemColor);
        // 항목별 강조(굵게·기울임·밑줄, FormatData 코드41 비트) — 우클릭 토글. 곡일 때만 활성.
        ToggleSelectedItemBoldCommand = new RelayCommand(ToggleSelectedItemBold, () => CanEditSelectedItemColor);
        ToggleSelectedItemItalicCommand = new RelayCommand(ToggleSelectedItemItalic, () => CanEditSelectedItemColor);
        ToggleSelectedItemUnderlineCommand = new RelayCommand(ToggleSelectedItemUnderline, () => CanEditSelectedItemColor);
        // 이중 언어(보조 영역 Region2) 글자색(FormatData 코드30) — 비우면 본문(Region1) 색 추종. 곡일 때만 활성.
        SetSelectedItemTextColor2Command = new RelayCommand<string?>(SetSelectedItemTextColor2, _ => CanEditSelectedItemColor);
        // 이중 언어(보조 영역 Region2) 가로 정렬(FormatData 코드32) — 비우면 본문(Region1) 정렬 추종. 곡일 때만 활성.
        SetSelectedItemAlignment2Command = new RelayCommand<string?>(SetSelectedItemAlignment2, _ => CanEditSelectedItemColor);
        // 이중 언어(보조 영역 Region2) 글자 크기(코드48)·글꼴(코드44) — 비우면 본문(Region1) 추종. 곡일 때만 활성.
        SetSelectedItemFontSize2Command = new RelayCommand<string?>(SetSelectedItemFontSize2, _ => CanEditSelectedItemColor);
        SetSelectedItemFontName2Command = new RelayCommand<string?>(SetSelectedItemFontName2, _ => CanEditSelectedItemColor);
        // 이중 언어(보조 영역 Region2) 강조(굵게·기울임·밑줄, 코드41 상위비트 bit3/4/5) — 우클릭 토글. 곡일 때만 활성.
        ToggleSelectedItemBold2Command = new RelayCommand(ToggleSelectedItemBold2, () => CanEditSelectedItemColor);
        ToggleSelectedItemItalic2Command = new RelayCommand(ToggleSelectedItemItalic2, () => CanEditSelectedItemColor);
        ToggleSelectedItemUnderline2Command = new RelayCommand(ToggleSelectedItemUnderline2, () => CanEditSelectedItemColor);
        // 이 항목 서식 모두 지우기(레거시 Clear All Formatting) — 항목별 FormatData 전부 제거 → 전역 기본으로 송출. 서식이 있을 때만 활성.
        ClearSelectedItemFormattingCommand = new RelayCommand(ClearSelectedItemFormatting, () => CanClearSelectedItemFormatting);
        // 이 항목 서식 복사/붙여넣기 — 한 항목의 서식을 담아 다른 항목들에 그대로 적용(여러 항목 통일에 편리). 복사는 서식 있을 때, 붙여넣기는 담아둔 서식 있고 대상이 편집 가능할 때.
        CopySelectedItemFormattingCommand = new RelayCommand(CopySelectedItemFormatting, () => CanCopySelectedItemFormatting);
        PasteSelectedItemFormattingCommand = new RelayCommand(PasteSelectedItemFormatting, () => CanPasteSelectedItemFormatting);
        // 복사한 서식을 전 항목(곡·성경)에 일괄 적용 — 담아 둔 서식 있고 대상 항목 있을 때만 활성.
        ApplyCopiedFormatToAllCommand = new RelayCommand(ApplyCopiedFormatToAll, () => CanApplyCopiedFormatToAll);
        // 전 항목 서식 한 번에 지우기 — 큐에 지울 서식 있는 곡·성경 항목이 하나라도 있을 때만 활성(전역 기본으로 일괄 리셋).
        ClearAllItemsFormattingCommand = new RelayCommand(ClearAllItemsFormatting, () => CanClearAllItemsFormatting);
        ApplyPanelColorHexCommand = new RelayCommand<string>(ApplyPanelColorHex);
        ApplyPanelTextColorHexCommand = new RelayCommand<string>(ApplyPanelTextColorHex);
        SaveAppearanceTemplateCommand = new AsyncRelayCommand(SaveAppearanceTemplateAsync);
        ApplyAppearanceTemplateCommand = new AsyncRelayCommand(ApplyAppearanceTemplateAsync, () => !string.IsNullOrWhiteSpace(SelectedAppearanceTemplate));
        DeleteAppearanceTemplateCommand = new RelayCommand(DeleteAppearanceTemplate, () => !string.IsNullOrWhiteSpace(SelectedAppearanceTemplate));
        ResetOutputAppearanceCommand = new RelayCommand(ResetOutputAppearance);
        // 세션 콤보(예배 순서 빠른 전환) — 콤보에서 고른 저장 목록을 명시적 "불러오기" 버튼으로 적재(자동 적재 안 함 = 실수로 작업물 날림 방지).
        LoadSelectedWorshipListCommand = new AsyncRelayCommand(LoadSelectedWorshipListAsync, () => !string.IsNullOrWhiteSpace(SelectedSavedWorshipList));
        // 빠른 저장(Ctrl+S) — 현재 세션 이름이 있으면 그 이름으로 덮어 저장. 이름이 없으면(한 번도 저장 안 함) 안내만.
        QuickSaveWorshipListCommand = new AsyncRelayCommand(QuickSaveWorshipListAsync);
        // 현재 송출 항목 선택 — 미리보기로 앞서 가다가 라이브 항목으로 선택을 되돌린다(송출 중인 큐 항목 있을 때만).
        SelectLiveItemCommand = new RelayCommand(SelectLiveItem, () => CanSelectLiveItem);
        // FrmMain CMenuWorship_Play — 소리 파일(다른 행에 연결된 것도)은 앱의 플레이어로, 그 밖의 미디어는 연결 앱으로 연다(a126).
        PlaySelectedWorshipMediaCommand = new RelayCommand(
            PlaySelectedWorshipMedia,
            CanPlaySelectedWorshipMedia);
        // FrmMain CMenuWorship_PlayOnOutput — 선택 Worship 항목의 연결 미디어를 Output 창에서 즉시 재생한다.
        PlaySelectedWorshipMediaOnOutputCommand = new RelayCommand(
            PlaySelectedWorshipMediaOnOutput,
            CanPlaySelectedWorshipMediaOnOutput);
        // FrmMain OutputBtnMedia — Preview 선택이 아니라 현재 OutputItem/live 항목의 미디어를 재생/일시정지한다.
        PlayOutputMediaCommand = new RelayCommand(
            PlayOutputMedia,
            CanPlayOutputMedia);
        // 검증 문제 항목 클릭 → 큐에서 그 항목 선택(깨진 항목으로 바로 이동해 고치도록). 항상 클릭 가능(없는 항목은 메서드가 안내).
        SelectWorshipProblemItemCommand = new RelayCommand<WorshipItemProblem?>(SelectWorshipProblemItem);
        RefreshSavedWorshipListNames();
        // 대기 화면(Gap) 빠른 조작 — 페이드 토글·로고 지우기(로고 선택은 View 파일 픽커). 모드는 콤보(GapItemModeInput).
        ToggleGapItemUseFadeCommand = new RelayCommand(ToggleGapItemUseFade);
        ClearGapItemLogoFileCommand = new RelayCommand(() => SetGapItemLogoFile(null));
        ToggleLyricsBoldCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorBold, ActiveLyricsBold));
        ToggleLyricsItalicCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorItalic, ActiveLyricsItalic));
        ToggleLyricsShadowCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShadow, ActiveLyricsShadow));
        // "코드 표시" 토글 — 설정만 바꾸면 OnSettingsChanged 가 라이브 곡을 재송출해 코드 줄을 켜고 끈다(본문 재계산).
        ToggleLyricsNotationsCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowNotations, ActiveLyricsNotations));
        ToggleLyricsUnderlineCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorUnderline, ActiveLyricsUnderline));
        ToggleEmphasisChorusOnlyCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorEmphasisChorusOnly, ActiveLyricsEmphasisChorusOnly));
        ToggleInterlaceCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorInterlace, ActiveLyricsInterlace));
        ToggleUseIndividualFormattingCommand = new RelayCommand(ToggleUseIndividualFormatting, () => PreviewItem is not null);
        ApplyGlobalFormatToAllCommand = new AsyncRelayCommand(ApplyGlobalFormatToAllAsync);
        ToggleLyricsDisplayPanelCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, ActiveLyricsDisplayPanel));
        TogglePanelTransparentCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorPanelTransparent, ActiveLyricsPanelTransparent));
        TogglePanelTextColorAsRegion1Command = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorPanelTextColorFollowRegion1, ActivePanelTextColorAsRegion1));
        TogglePanelFontBoldCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorPanelBold, ActivePanelFontBold));
        TogglePanelFontItalicCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorPanelItalic, ActivePanelFontItalic));
        TogglePanelFontUnderlineCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorPanelUnderline, ActivePanelFontUnderline));
        TogglePanelFontShadowCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorPanelShadow, ActivePanelFontShadow));
        TogglePanelFontOutlineCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorPanelOutline, ActivePanelFontOutline));
        ToggleLyricsPositionIndicatorCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowPositionIndicator, ActiveLyricsPositionIndicator));
        ToggleLyricsVerseHeadingCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowVerseHeading, ActiveLyricsVerseHeading));
        ToggleLyricsItemNumberCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowItemNumber, ActiveLyricsItemNumber));
        ToggleLyricsTitleOnPanelCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, ActiveLyricsTitleOnPanel));
        ToggleLyricsCopyrightCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowCopyright, ActiveLyricsCopyright));
        ToggleLyricsNextItemCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowNextItem, ActiveLyricsNextItem));
        ToggleFadeTransitionCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorUseFadeTransition, ActiveFadeTransition));
        ApplyTransitionDurationCommand = new RelayCommand<int>(ApplyTransitionDuration);
        ApplyTransitionKindCommand = new RelayCommand<LyricsTransitionKind>(ApplyTransitionKind);
        SetDefaultItemTransitionCommand = new RelayCommand<TransitionEffectKind>(SetDefaultItemTransition);
        SetDefaultSlideTransitionCommand = new RelayCommand<TransitionEffectKind>(SetDefaultSlideTransition);
        ClearOutputBackgroundImageCommand = new RelayCommand(ClearOutputBackgroundImage, () => CanClearOutputBackgroundImage);
        ClearDefaultMediaCommand = new RelayCommand(ClearDefaultMedia, () => CanClearDefaultMedia);
        OpenRecentWorshipListCommand = new AsyncRelayCommand<string>(OpenRecentWorshipListAsync);
        ValidateWorshipListCommand = new AsyncRelayCommand(ValidateWorshipListAsync);
        // 라이브 조옮김 ↑/↓/원조 — ±반음 이동(±11 클램프) 후 라이브 곡을 재송출해 코드 줄을 다시 그린다.
        TransposeLiveUpCommand = new RelayCommand(() => SetLiveTranspose(LiveTransposeSemitones + 1));
        TransposeLiveDownCommand = new RelayCommand(() => SetLiveTranspose(LiveTransposeSemitones - 1));
        TransposeLiveResetCommand = new RelayCommand(() => SetLiveTranspose(0));
        RefreshRecentWorshipLists();
        ToggleLyricsTitleHeadingCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorShowTitleHeading, ActiveLyricsTitleHeading));
        ToggleLyricsOutlineCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorOutline, ActiveLyricsOutline));
        ApplyTitleHeadingAlignmentCommand = new RelayCommand<LyricsTextAlignment>(ApplyTitleHeadingAlignment);
        ApplyTitleHeadingLegacyModeCommand = new RelayCommand<string?>(ApplyTitleHeadingLegacyMode);
        ToggleTitleHeadingFirstScreenOnlyCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorTitleHeadingFirstScreenOnly, ActiveTitleHeadingFirstScreenOnly));
        ToggleTitleHeadingFollowBodyCommand = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowBody, ActiveTitleHeadingFollowBody));
        ToggleTitleHeadingFollowRegion2Command = new RelayCommand(() => ToggleLyricsEffect(AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowRegion2, ActiveTitleHeadingFollowRegion2));
        ToggleAutoRotateCommand = new RelayCommand(ToggleAutoRotate, () => _session.Current.State == LiveState.Active);
        AddSelectedLibrarySongCommand = new RelayCommand(AddSelectedLibrarySong, () => Library.SelectedSong is not null);
        PreviewSearchedSongCommand = new AsyncRelayCommand(PreviewSearchedSongAsync, () => SelectedSearchResult is not null);
        AddSearchedSongCommand = new AsyncRelayCommand(AddSearchedSongAsync, () => SelectedSearchResult is not null);
        AddLookupTitleCommand = new AsyncRelayCommand(AddLookupTitleAsync, () => SelectedTitleCandidate is not null);
        MoveSelectedItemUpCommand = new RelayCommand(() => MoveSelectedItem(-1), () => CanMoveSelectedItem(-1));
        MoveSelectedItemDownCommand = new RelayCommand(() => MoveSelectedItem(+1), () => CanMoveSelectedItem(+1));
        MoveSelectedItemToTopCommand = new RelayCommand(MoveSelectedItemToTop, () => CanMoveSelectedToBoundary(toTop: true));
        MoveSelectedItemToBottomCommand = new RelayCommand(MoveSelectedItemToBottom, () => CanMoveSelectedToBoundary(toTop: false));
        RemoveSelectedItemCommand = new RelayCommand(RemoveSelectedItem, () => SelectedItem is not null);
        DuplicateSelectedItemCommand = new RelayCommand(() => DuplicateSelectedItem(), () => SelectedItem is not null);
        ClearWorshipListCommand = new RelayCommand(ClearWorshipList, () => Queue.Count > 0);
        RestoreClearedWorshipListCommand = new RelayCommand(RestoreClearedWorshipList, () => _clearedWorshipBackup.Count > 0);
        NextLyricsPageCommand = new RelayCommand(NextLyricsPage, CanGoNextLyricsPage);
        JumpToLyricsSectionCommand = new RelayCommand<string>(JumpToLyricsSection, CanJumpToLyricsSection);
        PreviousLyricsPageCommand = new RelayCommand(PreviousLyricsPage, CanGoPreviousLyricsPage);
        // 라이브러리 선택 곡이 바뀌면 "예배 순서에 추가" 활성 상태를 맞춘다.
        Library.PropertyChanged += OnLibraryPropertyChanged;
        // A version's size or folder changed in the Bible version manager: the passage on screen is cut anew.
        Bible.Versions.CollectionChanged += OnBibleVersionsChanged;
        // 재검색으로 결과가 통째로 교체되면 부모의 선택을 비워 stale 방지(아래 OnSearchResultsChanged 참고).
        Search.SearchResults.CollectionChanged += OnSearchResultsChanged;
        // 제목 재조회로 후보가 통째로 교체될 때도 동일하게 stale 선택을 정리한다.
        Search.LookupCandidates.CollectionChanged += OnLookupCandidatesChanged;

        ApplyOperationalSettings(updateStatus: false);
        // 시작 시 큐는 비어 있다 — 과거의 더미 3항목 시드(SeedPlaceholderQueue)를 제거(§7 P0).
        // 운영자가 곡·성경·파일을 직접 추가하거나 "최근 예배 순서"로 불러온다. 좌측 패널이 빈 상태 안내를 보여 준다.
        RefreshDisplays();
        IsStageMonitorOpen = _preview.Current.IsOpen;
        RefreshAppearanceTemplateNames();
    }

    public ObservableCollection<LiveQueueItem> Queue { get; } = [];
    public ObservableCollection<OutputDisplay> OutputDisplays { get; } = [];
    // 스테이지(Preview) 모니터 선택 후보 — 출력 모니터 목록과 같은 방식(IDisplayService)으로 채운다.
    public ObservableCollection<OutputDisplay> PreviewDisplays { get; } = [];

    public LiveBarViewModel LiveBar { get; } = new();

    public ILiveSessionService Session => _session;

    /// <summary>
    /// a116: a video is on the audience screen: the player over the slides, or in the open output window a clip that plays or
    /// is paused, or the live item's own clip. In a show only then Space, Enter, S and M are media keys and Esc closes the video. A
    /// sound file covers nothing; a deck's slide show covers the output window, and Black and Hide cover all of it.
    /// </summary>
    internal bool IsVideoOnScreen => Media.IsOutputPlayerOverSlides
        || (_output.Current.IsOpen && _session.Current.PptPath is null && !IsOutputBlackActive && !IsOutputHideActive
            && Media.HasFilePlayback && !Media.HasSoundFile && ((Media.IsPlayingOrPaused && !IsClipSetAside) || IsLiveItemsOwnClip));

    // a128: another item went live while the sent video stood still. It is hidden and silent until its row is live again. (One
    // that plays is never set aside: SettleSentVideo.)
    private bool IsClipSetAside => Media.IsSetAside(_session.Current.CurrentItemId);

    // a116: the keys Space, Enter, S and M typed in one of our own windows.
    internal bool TryHandleMediaKey(System.Windows.Input.Key key, bool hasModifiers, bool isTextInputFocused, bool isButtonFocused)
    {
        // With no show there is nothing to step: the keys act on a sound file as on a video.
        if (!IsVideoOnScreen && (IsShowRunning || _nativeShowMayExist || !Media.HasSoundFile)) return false;
        var action = MediaPlayerKeyRouter.Resolve(key, hasModifiers, isTextInputFocused, isButtonFocused,
            candidate => Media.CommandFor(candidate)?.CanExecute(null) == true);
        if (action == MediaPlayerKeyAction.None) return false;
        Media.CommandFor(action)!.Execute(null);
        return true;
    }

    private bool IsLiveItemsOwnClip => IsShowRunning && OutputItem is { } item && item.Id == _liveItemId && IsMediaItem(item) && IsOutputMediaOf(item);

    public bool IsPreviewTextMode => PreviewPanelMode == PreviewPanelMode.Text;

    public bool IsPreviewFormatMode => PreviewPanelMode == PreviewPanelMode.Format;

    public bool IsPreviewInfoMode => PreviewPanelMode == PreviewPanelMode.Info;

    public string PreviewItemInfoText => BuildPreviewItemInfoText(PreviewItem);

    public IRelayCommand OpenOutputCommand { get; }
    public IAsyncRelayCommand CloseOutputCommand { get; }
    // 스테이지(Preview) 모니터 열기/닫기 — 선택한 모니터에 풀스크린으로 띄우거나 닫는다(회중 출력엔 영향 없음).
    public IRelayCommand OpenStageMonitorCommand { get; }
    public IRelayCommand CloseStageMonitorCommand { get; }
    /// <summary>FrmMain btnToOutput: PreviewItem 을 OutputItem 으로 복사하되 라이브 송출은 시작하지 않는다.</summary>
    public IRelayCommand CopyPreviewToOutputCommand { get; }
    /// <summary>FrmMain btnToOutputMoveNext: PreviewItem 을 OutputItem 으로 복사하고 Preview 선택만 다음 항목으로 옮긴다.</summary>
    public IRelayCommand CopyPreviewToOutputAndNextCommand { get; }
    /// <summary>FrmMain 글로벌 F8: PreviewItem 을 OutputItem 으로 복사하고, 라이브 중이면 현재 Preview 를 재송출한다.</summary>
    public IRelayCommand CopyPreviewToOutputShortcutCommand { get; }
    /// <summary>FrmMain 글로벌 F7: PreviewItem 을 OutputItem 으로 복사하고 Black 화면을 해제한다.</summary>
    public IRelayCommand CopyPreviewToOutputAndClearBlackCommand { get; }
    /// <summary>FrmMain IndradioButtonText: Preview 상단을 가사 텍스트 보기로 전환한다.</summary>
    public IRelayCommand ShowPreviewTextModeCommand { get; }
    /// <summary>FrmMain IndradioButtonFormat: Preview 상단을 항목별 서식(IndPanel) 보기로 전환한다.</summary>
    public IRelayCommand ShowPreviewFormatModeCommand { get; }
    /// <summary>FrmMain IndradioButtonInfo: Preview 상단을 항목 정보(PreviewInfo) 보기로 전환한다.</summary>
    public IRelayCommand ShowPreviewInfoModeCommand { get; }
    /// <summary>FrmMain btnToLive: PreviewItem 을 OutputItem 으로 복사하고, live off 면 시작, live 중이면 현재 Output 을 갱신한다.</summary>
    public IAsyncRelayCommand PreviewToLiveCommand { get; }
    /// <summary>FrmMain WorshipListItems_DoubleClick: media 는 실행, 그 외 항목은 PreviewItemToLive 흐름.</summary>
    public IAsyncRelayCommand WorshipListDoubleClickCommand { get; }
    /// <summary>The picked worship row to the output panel; unlike a double-click it never starts the live output.</summary>
    public IAsyncRelayCommand SendWorshipSelectionToOutputCommand { get; }
    public IAsyncRelayCommand GoLiveCommand { get; }

    /// <summary>상단/메뉴 F11: 선택 항목을 라이브로 송출하고 곧바로 다음 항목으로 넘어간다(자동 다음 설정과 무관).</summary>
    public IAsyncRelayCommand SendToOutputAndNextCommand { get; }
    public IAsyncRelayCommand StopLiveCommand { get; }
    public IRelayCommand NextItemCommand { get; }
    public IRelayCommand PreviousItemCommand { get; }
    /// <summary>FrmMain PreviewBtnItemDown: live Output 과 별개로 Preview 선택만 다음 항목으로 이동한다.</summary>
    public IRelayCommand NextPreviewItemCommand { get; }
    /// <summary>FrmMain PreviewBtnItemUp: live Output 과 별개로 Preview 선택만 이전 항목으로 이동한다.</summary>
    public IRelayCommand PreviousPreviewItemCommand { get; }
    /// <summary>FrmMain Preview PPT focus Home: live Output 과 별개로 첫 Preview 항목을 선택한다.</summary>
    public IRelayCommand FirstPreviewItemCommand { get; }
    /// <summary>FrmMain Preview PPT focus End: live Output 과 별개로 마지막 Preview 항목을 선택한다.</summary>
    public IRelayCommand LastPreviewItemCommand { get; }
    /// <summary>FrmMain focused Preview J: move the selected Preview context to the next non-rotating item.</summary>
    public IAsyncRelayCommand JumpToNextNonRotatePreviewItemCommand { get; }
    /// <summary>FrmMain Space/F5: 라이브 중에는 Output 슬라이드/절을 우선 이동하고, 끝에서는 설정에 따라 다음 Output 항목으로 진행한다.</summary>
    public IAsyncRelayCommand LiveNextShortcutCommand { get; }
    /// <summary>FrmMain Shift+Space/F4: 라이브 중에는 Output 슬라이드/절을 우선 되돌리고, 처음에서는 설정에 따라 이전 Output 항목으로 진행한다.</summary>
    public IAsyncRelayCommand LivePreviousShortcutCommand { get; }
    /// <summary>FrmMain OutputBtnItemDown: Preview 선택과 별개로 현재 OutputItem/live 항목을 다음 항목으로 이동한다.</summary>
    public IAsyncRelayCommand NextOutputItemCommand { get; }
    /// <summary>FrmMain OutputBtnItemUp: Preview 선택과 별개로 현재 OutputItem/live 항목을 이전 항목으로 이동한다.</summary>
    public IAsyncRelayCommand PreviousOutputItemCommand { get; }
    /// <summary>FrmMain Output PPT focus Home: Preview 선택과 별개로 현재 Output/live context 를 첫 항목으로 이동한다.</summary>
    public IAsyncRelayCommand FirstOutputItemCommand { get; }
    /// <summary>FrmMain Output PPT focus End: Preview 선택과 별개로 현재 Output/live context 를 마지막 항목으로 이동한다.</summary>
    public IAsyncRelayCommand LastOutputItemCommand { get; }
    /// <summary>FrmMain OutputBtnJumpToNonRotate: 현재 OutputItem/live 이후의 다음 비회전 항목으로 이동한다.</summary>
    public IAsyncRelayCommand JumpToNextNonRotateOutputItemCommand { get; }
    /// <summary>FrmMain focused G key: toggle Gap item mode between None and the previous non-None mode.</summary>
    public IRelayCommand ToggleGapItemOptionCommand { get; }
    /// <summary>예배 순서의 첫 항목으로 이동(레거시 First). 라이브 중이면 그 항목을 송출.</summary>
    public IRelayCommand FirstItemCommand { get; }
    /// <summary>예배 순서의 마지막 항목으로 이동(레거시 Last). 라이브 중이면 그 항목을 송출.</summary>
    public IRelayCommand LastItemCommand { get; }
    public IAsyncRelayCommand HideOutputCommand { get; }
    public IAsyncRelayCommand BlackScreenCommand { get; }
    public IAsyncRelayCommand ClearOutputCommand { get; }
    /// <summary>FrmMain cbOutputBlack: 체크하면 Black, 체크 해제하면 Restore.</summary>
    public IAsyncRelayCommand ToggleOutputBlackCommand { get; }
    /// <summary>FrmMain cbOutputClear: 체크하면 Clear, 체크 해제하면 Restore.</summary>
    public IAsyncRelayCommand ToggleOutputClearCommand { get; }
    /// <summary>FrmMain cbGoLive: Off 에서는 GoLive, Hidden 에서는 Restore, Active 에서는 Stop.</summary>
    public IAsyncRelayCommand ToggleOutputLiveCommand { get; }
    public IRelayCommand SendLiveMessageCommand { get; }
    public IRelayCommand ClearLiveMessageCommand { get; }
    public IRelayCommand ToggleOutputReferenceAlertCommand { get; }
    public IRelayCommand RestoreOutputCommand { get; }
    public IAsyncRelayCommand RestartCurrentItemCommand { get; }
    public IRelayCommand RefreshOutputCommand { get; }
    public IRelayCommand RefreshOutputVisualCommand { get; }
    public IAsyncRelayCommand NextSlideCommand { get; }
    public IAsyncRelayCommand PreviousSlideCommand { get; }
    public IAsyncRelayCommand<int> GoToSlideCommand { get; }
    public IAsyncRelayCommand<int> ReplayPreviewPowerPointSlideCommand { get; }
    public IAsyncRelayCommand NextOutputSlideCommand { get; }
    public IAsyncRelayCommand PreviousOutputSlideCommand { get; }
    public IAsyncRelayCommand<int> GoToOutputSlideCommand { get; }
    public IAsyncRelayCommand<int> ReplayOutputPowerPointSlideCommand { get; }
    public IRelayCommand<int> GoToPreviewLyricsPageCommand { get; }
    public IRelayCommand<int> GoToOutputLyricsPageCommand { get; }
    public IRelayCommand GoToLastPreviewLyricsPageCommand { get; }
    public IRelayCommand GoToLastOutputLyricsPageCommand { get; }
    public IRelayCommand<string> JumpToOutputLyricsSectionCommand { get; }
    public IRelayCommand<OutputAppearancePreset> ApplyOutputAppearanceCommand { get; }
    public IRelayCommand<LyricsTextAlignment> ApplyLyricsAlignmentCommand { get; }
    public IRelayCommand<LyricsVerticalAlignment> ApplyLyricsVerticalAlignmentCommand { get; }

    /// <summary>배경 이미지 표시 모드(채움/맞춤/가운데/타일) 적용 — 설정→출력 VM 라이브 반영(레거시 Def_ImageMode).</summary>
    public IRelayCommand<LyricsBackgroundMode> ApplyBackgroundModeCommand { get; }

    public bool BackgroundModeIsFill => ActiveBackgroundMode == LyricsBackgroundMode.Fill;
    public bool BackgroundModeIsFit => ActiveBackgroundMode == LyricsBackgroundMode.Fit;
    public bool BackgroundModeIsCenter => ActiveBackgroundMode == LyricsBackgroundMode.Center;
    public bool BackgroundModeIsTile => ActiveBackgroundMode == LyricsBackgroundMode.Tile;
    public bool CanClearOutputBackgroundImage => !string.IsNullOrWhiteSpace(ActiveOutputBackgroundImagePath);
    public string OutputBackgroundNoImageToolTip => CanClearOutputBackgroundImage
        ? UiText.Format("MainViewModel", "RemoveDefaultBackground", ActiveOutputBackgroundImagePath)
        : UiText.Get("MainViewModel", "NoDefaultBackground");
    public string PanelFontFamily
    {
        get => _settings.Get(AxicultusSettingKeys.PanelFontFamily) is { Length: > 0 } name ? name : "Microsoft Sans Serif";
        set { if (!string.IsNullOrWhiteSpace(value) && value != PanelFontFamily) _settings.Set(AxicultusSettingKeys.PanelFontFamily, value); }
    }

    public string DefaultRegionChoice
    {
        get => ActiveRegionDisplay.ToString();
        set { if (Enum.TryParse<LyricsRegionDisplay>(value, out var choice) && choice != ActiveRegionDisplay) ApplyRegionDisplay(choice); }
    }

    public string DefaultVerticalChoice
    {
        get => ActiveLyricsVerticalAlignment.ToString();
        set { if (Enum.TryParse<LyricsVerticalAlignment>(value, out var choice) && choice != ActiveLyricsVerticalAlignment) ApplyLyricsVerticalAlignment(choice); }
    }

    public string DefaultRegion1AlignmentChoice
    {
        get => ActiveLyricsAlignment.ToString();
        set { if (Enum.TryParse<LyricsTextAlignment>(value, out var choice) && choice != ActiveLyricsAlignment) ApplyLyricsAlignment(choice); }
    }

    public string DefaultRegion2AlignmentChoice
    {
        get => ActiveLyricsRegion2Alignment == LyricsRegion2Alignment.FollowRegion1 ? ActiveLyricsAlignment.ToString() : ActiveLyricsRegion2Alignment.ToString();
        set { if (Enum.TryParse<LyricsRegion2Alignment>(value, out var choice) && choice != ActiveLyricsRegion2Alignment) LyricsRegion2AlignmentInput = choice; }
    }

    public string DefaultImageModeChoice
    {
        get => ActiveBackgroundMode.ToString();
        set { if (Enum.TryParse<LyricsBackgroundMode>(value, out var choice) && choice != ActiveBackgroundMode) ApplyBackgroundMode(choice); }
    }

    public string DefaultHeadingChoice
    {
        get => !ActiveLyricsTitleHeading ? "None" : ActiveTitleHeadingFirstScreenOnly ? "First" : "All";
        set
        {
            if (value is not ("None" or "First" or "All") || value == DefaultHeadingChoice) return;
            _settings.SetValues(new Dictionary<string, object>
            {
                [AxicultusSettingKeys.LyricsMonitorShowTitleHeading.Id] = value != "None",
                [AxicultusSettingKeys.LyricsMonitorTitleHeadingFirstScreenOnly.Id] = value == "First"
            });
        }
    }

    public string DefaultHeadingAlignmentChoice
    {
        get => ActiveTitleHeadingFollowBody ? "AsR1" : ActiveTitleHeadingFollowRegion2 ? "AsR2"
            : ActiveTitleHeadingAlignment == LyricsTextAlignment.Center ? "Centre" : ActiveTitleHeadingAlignment.ToString();
        set { if (!string.IsNullOrEmpty(value) && value != DefaultHeadingAlignmentChoice) ApplyTitleHeadingLegacyMode(value); }
    }

    public int DefaultPanelHeight
    {
        get => Math.Clamp(PanelHeightPercent, 6, 20);
        set => PanelHeightPercent = Math.Clamp(value, 6, 20);
    }

    public string DefaultRegion2ColorHex => LyricsTextColor2Input == 0 ? ActiveTextColorHex : FormatColorHex(LyricsTextColor2Input);
    public string DefaultMediaCaption => UiText.Get("MainViewModel", "DefaultMediaCaptionPrefix") + (ItemMediaOptions.Read(DefaultMediaFormat).Mode switch
    {
        1 => UiText.Get("MainViewModel", "MediaAsTitle"), 2 => UiText.Get("MainViewModel", "MediaSpecific"), 3 => UiText.Get("MainViewModel", "MediaLiveFeed"), _ => string.IsNullOrWhiteSpace(DefaultMediaPath) ? UiText.Get("MainViewModel", "MediaNone") : UiText.Get("MainViewModel", "MediaSpecific")
    });

    public int PanelHeightPercent
    {
        get => _settings.Get(AxicultusSettingKeys.PanelHeightPercent);
        set => _settings.Set(AxicultusSettingKeys.PanelHeightPercent, Math.Clamp(value, 0, 20));
    }

    internal string DefaultMediaFormat => _settings.Get(AxicultusSettingKeys.DefaultMediaFormat);
    public string DefaultMediaPath => DefaultMediaFormat.Length == 0
        ? _settings.Get(AxicultusSettingKeys.DefaultMediaPath) : ItemMediaOptions.Read(DefaultMediaFormat).FileName;
    public bool CanClearDefaultMedia => DefaultMediaFormat.Length > 0 || !string.IsNullOrWhiteSpace(DefaultMediaPath);
    public string DefaultMediaToolTip => CanClearDefaultMedia
        ? UiText.Format("MainViewModel", "RemoveDefaultMedia", Path.GetFileName(DefaultMediaPath))
        : UiText.Get("MainViewModel", "NoDefaultMedia");

    public IRelayCommand<LyricsGradientDirection> ApplyGradientDirectionCommand { get; }

    public bool GradientDirectionIsVertical => ActiveGradientDirection == LyricsGradientDirection.Vertical;
    public bool GradientDirectionIsHorizontal => ActiveGradientDirection == LyricsGradientDirection.Horizontal;
    public bool GradientDirectionIsDiagonalDown => ActiveGradientDirection == LyricsGradientDirection.DiagonalDown;
    public bool GradientDirectionIsDiagonalUp => ActiveGradientDirection == LyricsGradientDirection.DiagonalUp;

    /// <summary>이중 언어 영역 표시 모드(둘다/Region1만/Region2만) 적용 — 설정→출력 VM 라이브 반영(레거시 Def_ShowRegion).</summary>
    public IRelayCommand<LyricsRegionDisplay> ApplyRegionDisplayCommand { get; }

    public bool RegionDisplayIsBoth => ActiveRegionDisplay == LyricsRegionDisplay.Both;
    public bool RegionDisplayIsRegion1Only => ActiveRegionDisplay == LyricsRegionDisplay.Region1Only;
    public bool RegionDisplayIsRegion2Only => ActiveRegionDisplay == LyricsRegionDisplay.Region2Only;
    public IRelayCommand IncreaseLyricsFontSizeCommand { get; }
    public IRelayCommand DecreaseLyricsFontSizeCommand { get; }
    public IRelayCommand IncreaseLyricsLineSpacingCommand { get; }
    public IRelayCommand DecreaseLyricsLineSpacingCommand { get; }
    public IRelayCommand IncreasePanelFontScaleCommand { get; }
    public IRelayCommand DecreasePanelFontScaleCommand { get; }
    // 본문 좌/우/아래 여백 +/- (FrmMain ShowLeftMargin/Right/Bottom).
    public IRelayCommand IncreaseLyricsLeftMarginCommand { get; }
    public IRelayCommand DecreaseLyricsLeftMarginCommand { get; }
    public IRelayCommand IncreaseLyricsRightMarginCommand { get; }
    public IRelayCommand DecreaseLyricsRightMarginCommand { get; }
    public IRelayCommand IncreaseLyricsBottomMarginCommand { get; }
    public IRelayCommand DecreaseLyricsBottomMarginCommand { get; }
    public IRelayCommand IncreaseRegionGapCommand { get; }
    public IRelayCommand DecreaseRegionGapCommand { get; }
    public IRelayCommand MoveBodyDownCommand { get; }
    public IRelayCommand MoveBodyUpCommand { get; }
    public IRelayCommand<string> ApplyTextColorHexCommand { get; }
    public IRelayCommand<string> ApplyBackgroundColorHexCommand { get; }
    public IRelayCommand<string?> SetSelectedItemTextColorCommand { get; }
    public IRelayCommand<string?> SetSelectedItemAlignmentCommand { get; }
    public IRelayCommand<string?> SetSelectedItemFontSizeCommand { get; }
    public IRelayCommand<string?> SetSelectedItemFontNameCommand { get; }
    public IRelayCommand<string?> SetSelectedItemBackgroundColorCommand { get; }
    public IRelayCommand<string?> SetSelectedItemBackgroundImageCommand { get; }
    public IRelayCommand<LyricsBackgroundMode> SetSelectedItemBackgroundImageModeCommand { get; }
    public IRelayCommand<string?> SetSelectedItemMediaCommand { get; }
    public IRelayCommand<LyricsVerticalAlignment> SetSelectedItemVerticalAlignmentCommand { get; }
    public IRelayCommand<string?> SetSelectedItemLeftMarginCommand { get; }
    public IRelayCommand<string?> SetSelectedItemRightMarginCommand { get; }
    public IRelayCommand<string?> SetSelectedItemBottomMarginCommand { get; }
    public IRelayCommand ToggleSelectedItemBoldCommand { get; }
    public IRelayCommand ToggleSelectedItemItalicCommand { get; }
    public IRelayCommand ToggleSelectedItemUnderlineCommand { get; }
    public IRelayCommand<string?> SetSelectedItemTextColor2Command { get; }
    public IRelayCommand<string?> SetSelectedItemAlignment2Command { get; }
    public IRelayCommand<string?> SetSelectedItemFontSize2Command { get; }
    public IRelayCommand<string?> SetSelectedItemFontName2Command { get; }
    public IRelayCommand ToggleSelectedItemBold2Command { get; }
    public IRelayCommand ToggleSelectedItemItalic2Command { get; }
    public IRelayCommand ToggleSelectedItemUnderline2Command { get; }

    /// <summary>이 항목의 항목별 서식(색·정렬·크기·글꼴·배경·강조)을 모두 지워 전역 기본으로 되돌린다(레거시 Clear All Formatting).</summary>
    public IRelayCommand ClearSelectedItemFormattingCommand { get; }

    /// <summary>이 항목의 항목별 서식을 클립보드처럼 담아 둔다(다른 항목에 "붙여넣기"로 그대로 적용).</summary>
    public IRelayCommand CopySelectedItemFormattingCommand { get; }

    /// <summary>담아 둔 항목별 서식을 이 항목에 그대로 적용한다(여러 항목 서식 통일).</summary>
    public IRelayCommand PasteSelectedItemFormattingCommand { get; }

    /// <summary>복사해 둔 항목별 서식을 예배 순서의 모든 곡·성경 항목에 한 번에 적용한다.</summary>
    public IRelayCommand ApplyCopiedFormatToAllCommand { get; }

    /// <summary>예배 순서의 모든 곡·성경 항목에서 항목별 서식을 한 번에 지워 전역 기본으로 되돌린다(레거시 Clear All Formatting 전체판).</summary>
    public IRelayCommand ClearAllItemsFormattingCommand { get; }

    public IRelayCommand<string> ApplyPanelColorHexCommand { get; }

    public IRelayCommand<string> ApplyPanelTextColorHexCommand { get; }

    public IAsyncRelayCommand SaveAppearanceTemplateCommand { get; }
    public IAsyncRelayCommand ApplyAppearanceTemplateCommand { get; }
    public IRelayCommand DeleteAppearanceTemplateCommand { get; }
    public IRelayCommand ResetOutputAppearanceCommand { get; }
    public IAsyncRelayCommand LoadSelectedWorshipListCommand { get; }

    /// <summary>빠른 저장(Ctrl+S) — 현재 세션 이름으로 덮어 저장(이름 없으면 안내). 미저장 변경 표시(● 수정됨)와 짝.</summary>
    public IAsyncRelayCommand QuickSaveWorshipListCommand { get; }

    /// <summary>현재 송출 중인 큐 항목을 선택한다 — 미리보기로 앞서 본 뒤 라이브 항목으로 되돌릴 때(LIVE 배지 항목으로 점프).</summary>
    public IRelayCommand SelectLiveItemCommand { get; }

    /// <summary>"현재 송출 항목 선택"을 누를 수 있는지 — 라이브 송출 중이고 그 항목이 큐에 있을 때만(공지 센티넬은 큐에 없어 false).</summary>
    public bool CanSelectLiveItem => GetLiveQueueItem() is not null;

    /// <summary>FrmMain CMenuWorship_Play: 선택 Worship 항목의 미디어를 재생한다: 소리 파일은 앱의 플레이어, 그 밖에는 기본 앱(a126).</summary>
    public IRelayCommand PlaySelectedWorshipMediaCommand { get; }

    /// <summary>FrmMain CMenuWorship_PlayOnOutput: 선택 Worship 항목의 미디어를 Output 창에서 재생한다.</summary>
    public IRelayCommand PlaySelectedWorshipMediaOnOutputCommand { get; }

    /// <summary>FrmMain OutputBtnMedia: 현재 Output/live 항목의 미디어를 Output 창에서 재생/일시정지한다.</summary>
    public IRelayCommand PlayOutputMediaCommand { get; }

    /// <summary>검증 문제 항목을 클릭하면 그 항목을 예배 순서에서 선택한다 — 운영자가 깨진 항목으로 바로 가 고치게(수동 스크롤 없이).</summary>
    public IRelayCommand<WorshipItemProblem?> SelectWorshipProblemItemCommand { get; }
    public IRelayCommand ToggleGapItemUseFadeCommand { get; }
    public IRelayCommand ClearGapItemLogoFileCommand { get; }
    public IRelayCommand ToggleLyricsBoldCommand { get; }
    public IRelayCommand ToggleLyricsItalicCommand { get; }
    public IRelayCommand ToggleLyricsShadowCommand { get; }
    public IRelayCommand ToggleLyricsNotationsCommand { get; }

    public IRelayCommand ToggleLyricsUnderlineCommand { get; }

    public IRelayCommand ToggleEmphasisChorusOnlyCommand { get; }

    [ObservableProperty] private bool _defaultCapoZero;
    [RelayCommand] private void ToggleDefaultCapo() => _settings.Set(AxicultusSettingKeys.LyricsMonitorCapoZero, !DefaultCapoZero);

    public IRelayCommand ToggleInterlaceCommand { get; }

    /// <summary>선택 항목의 "개별 서식 사용"을 토글한다(레거시 Ind_checkBox). off 면 전역 기본 서식으로 송출.</summary>
    public IRelayCommand ToggleUseIndividualFormattingCommand { get; }
    public IAsyncRelayCommand ApplyGlobalFormatToAllCommand { get; }
    /// <summary>Display Panel 전체 표시 토글(레거시 Def_PanelShow) — 설정→출력 VM 라이브 반영.</summary>
    public IRelayCommand ToggleLyricsDisplayPanelCommand { get; }

    /// <summary>Display Panel 배경 투명 토글(레거시 Def_PanelTransparent) — 설정→출력 VM 라이브 반영.</summary>
    public IRelayCommand TogglePanelTransparentCommand { get; }

    public IRelayCommand TogglePanelTextColorAsRegion1Command { get; }
    public IRelayCommand TogglePanelFontBoldCommand { get; }
    public IRelayCommand TogglePanelFontItalicCommand { get; }
    public IRelayCommand TogglePanelFontUnderlineCommand { get; }
    public IRelayCommand TogglePanelFontShadowCommand { get; }
    public IRelayCommand TogglePanelFontOutlineCommand { get; }

    public IRelayCommand ToggleLyricsPositionIndicatorCommand { get; }
    public IRelayCommand ToggleLyricsVerseHeadingCommand { get; }
    public IRelayCommand ToggleLyricsItemNumberCommand { get; }
    public IRelayCommand ToggleLyricsTitleOnPanelCommand { get; }
    public IRelayCommand ToggleLyricsCopyrightCommand { get; }
    public IRelayCommand ToggleLyricsNextItemCommand { get; }
    public IRelayCommand ToggleFadeTransitionCommand { get; }
    public IRelayCommand<int> ApplyTransitionDurationCommand { get; }
    public IRelayCommand<LyricsTransitionKind> ApplyTransitionKindCommand { get; }
    public IRelayCommand<TransitionEffectKind> SetDefaultItemTransitionCommand { get; }
    public IRelayCommand<TransitionEffectKind> SetDefaultSlideTransitionCommand { get; }
    public IRelayCommand<TransitionEffectKind> SetSelectedItemTransitionCommand { get; }
    public IRelayCommand<TransitionEffectKind> SetSelectedSlideTransitionCommand { get; }
    public IRelayCommand ClearOutputBackgroundImageCommand { get; }
    public IRelayCommand ClearDefaultMediaCommand { get; }
    public IAsyncRelayCommand<string> OpenRecentWorshipListCommand { get; }

    /// <summary>최근 연/저장한 예배 순서 이름(최신순) — 파일 메뉴 "최근 예배 순서" 서브메뉴 바인딩(레거시 Recent Edits).</summary>
    public ObservableCollection<string> RecentWorshipLists { get; } = [];

    /// <summary>저장된 모든 예배 순서 이름(가나다순) — 예배 순서 패널 세션 콤보 바인딩(레거시 FrmMain 세션 콤보). 콤보 열 때 새로고침된다.</summary>
    public ObservableCollection<string> SavedWorshipListNames { get; } = [];

    /// <summary>세션 콤보에서 고른 저장 예배 순서 이름. "불러오기" 버튼(LoadSelectedWorshipListCommand)으로 명시적 적재.</summary>
    [ObservableProperty]
    private string? _selectedSavedWorshipList;

    /// <summary>예배 순서 검증으로 발견한 문제 목록(없으면 비어 있음) — 도구 메뉴 "예배 순서 검증" 결과.</summary>
    public ObservableCollection<WorshipItemProblem> WorshipListProblems { get; } = [];

    /// <summary>예배 순서 검증을 실행한다(라이브 송출 전 깨진 PPT·미디어 파일 + 곡 DB 존재 점검, 레거시 ValidateWorshipListItems).</summary>
    public IAsyncRelayCommand ValidateWorshipListCommand { get; }

    /// <summary>라이브 조옮김 상태 라벨(예: "원조", "조옮김 +2", "조옮김 -1") — 메뉴/툴팁 표시용.</summary>
    public string LiveTransposeLabel => LiveTransposeSemitones == 0
        ? UiText.Get("MainViewModel", "OriginalKey")
        : UiText.Format("MainViewModel", "TransposeLabel", (LiveTransposeSemitones > 0 ? "+" : ""), LiveTransposeSemitones);

    /// <summary>라이브 코드 조옮김 ↑(반음 올림, 레거시 Transpose Up Semi-Tone). 코드 표시 on 일 때 송출 코드 이동.</summary>
    public IRelayCommand TransposeLiveUpCommand { get; }

    /// <summary>라이브 코드 조옮김 ↓(반음 내림, 레거시 Transpose Down Semi-Tone).</summary>
    public IRelayCommand TransposeLiveDownCommand { get; }

    /// <summary>라이브 코드 조옮김 원조 복귀(0, 레거시 To Capo 0 의 운영 단순화).</summary>
    public IRelayCommand TransposeLiveResetCommand { get; }

    public IRelayCommand ToggleLyricsTitleHeadingCommand { get; }

    public IRelayCommand ToggleLyricsOutlineCommand { get; }

    public IRelayCommand<LyricsTextAlignment> ApplyTitleHeadingAlignmentCommand { get; }

    public IRelayCommand<string?> ApplyTitleHeadingLegacyModeCommand { get; }

    public IRelayCommand ToggleTitleHeadingFirstScreenOnlyCommand { get; }
    public IRelayCommand ToggleTitleHeadingFollowBodyCommand { get; }
    public IRelayCommand ToggleTitleHeadingFollowRegion2Command { get; }
    public IRelayCommand ToggleAutoRotateCommand { get; }
    public IRelayCommand AddSelectedLibrarySongCommand { get; }
    public IAsyncRelayCommand PreviewSearchedSongCommand { get; }

    public IAsyncRelayCommand AddSearchedSongCommand { get; }
    public IAsyncRelayCommand AddLookupTitleCommand { get; }
    public IRelayCommand MoveSelectedItemUpCommand { get; }
    public IRelayCommand MoveSelectedItemDownCommand { get; }
    public IRelayCommand MoveSelectedItemToTopCommand { get; }
    public IRelayCommand MoveSelectedItemToBottomCommand { get; }
    public IRelayCommand RemoveSelectedItemCommand { get; }
    public IRelayCommand DuplicateSelectedItemCommand { get; }
    public IRelayCommand ClearWorshipListCommand { get; }
    public IRelayCommand RestoreClearedWorshipListCommand { get; }
    public IRelayCommand NextLyricsPageCommand { get; }
    public IRelayCommand<string> JumpToLyricsSectionCommand { get; }
    public IRelayCommand PreviousLyricsPageCommand { get; }

    internal event Action? QueueReplacing;

    public void LoadQueue(IEnumerable<LiveQueueItem> items) => LoadQueue(items, null);

    private void LoadQueue(IEnumerable<LiveQueueItem> items, string? sessionFormat)
    {
        ArgumentNullException.ThrowIfNull(items);
        // A source that fails must fail before the list on screen is touched.
        var rows = items.ToList();
        QueueReplacing?.Invoke();
        _sessionTemplateFormat = null;
        _listCarriesMedia = false;
        if (!string.IsNullOrWhiteSpace(sessionFormat))
        {
            _replacingQueue = true; // (the formats of the list being opened are no edit of the one on screen)
            try { ApplySessionFormat(sessionFormat); }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or OverflowException)
            {
                System.Diagnostics.Trace.WriteLine(ex.Message);
            }
            finally { _replacingQueue = false; }
        }
        _knownListFormat = GetSessionFormat();

        int sentAt = IndexOfReference(_sentRow);
        _replacingQueue = true;
        try
        {
            Queue.Clear();
            foreach (var item in rows)
            {
                Queue.Add(item);
            }

            // (the same list loaded again: the sent row is the one in its place, else the first with its id)
            if (sentAt >= 0) _sentRow = Queue.ElementAtOrDefault(sentAt) is { } there && there.Id == _sentRow!.Id ? there : Queue.FirstOrDefault(row => row.Id == _sentRow!.Id);
            SelectedItem = Queue.FirstOrDefault();
        }
        catch
        {
            // The rows on screen are not the named list any more: without a name no later edit saves them over it.
            HasPendingWorshipListSave = false;
            SetCurrentWorshipList("", null);
            throw;
        }
        finally
        {
            _replacingQueue = false;
        }

        EndShowIfQueueEmpty();
        SettleSentVideo();
        FollowOutputRowIntoLoadedList();
        StatusText = Queue.Count == 0 ? UiText.Get("MainViewModel", "NothingToShow") : UiText.Format("MainViewModel", "ItemsLoaded", Queue.Count);
        RefreshPowerPointLimitState(updateStatus: true);
        // 전체 교체(불러오기/시작 시드)는 "깨끗한" 상태 — 위 Add 들이 켠 미저장 표시를 끈다(사용자 편집만 미저장으로 남게).
        WorshipListHasUnsavedChanges = false;
        HasPendingWorshipListSave = false;
        NotifyCommandStates();
    }

    /// <summary>
    /// Puts back the queue the caption console saved for the list <paramref name="listName"/>. The operator asked
    /// for it, so it is an edit of that list and saved like one; rows saved for another list keep no name, so
    /// they cannot be written over the list that is current now. (Rows of another working folder never come here: the store
    /// keeps them for that folder.)
    /// </summary>
    /// <returns>False when the licence does not let the list be changed.</returns>
    internal bool LoadRecoveredQueue(IEnumerable<LiveQueueItem> items, string listName)
    {
        if (RefuseListEdit()) return false;
        bool carriesMedia = _listCarriesMedia && string.Equals(listName, CurrentWorshipListName, StringComparison.Ordinal);
        LoadQueue(items.Select(AsItsFileIs));
        _listCarriesMedia = carriesMedia; // (the same list: its header still holds)
        _knownListFormat = GetSessionFormat(); // (LoadQueue took it without the media)
        WorshipListHasUnsavedChanges = true;
        if (!string.Equals(listName, CurrentWorshipListName, StringComparison.Ordinal))
            SetCurrentWorshipList("", null);
        else if (!string.IsNullOrWhiteSpace(CurrentWorshipListName)) HasPendingWorshipListSave = true;
        return true;
    }

    public LiveQueueItem? AddBibleSelection(BibleSelection selection)
    {
        if (RefuseListEdit()) return null;
        var item = CreateBibleItem(selection);
        if (item is null)
        {
            return null;
        }

        // 선택 항목 바로 뒤에 끼운다(없으면 맨 끝) — 버튼·우클릭·typed 추가의 기존 규칙.
        var selectedIndex = SelectedItem is null ? -1 : Queue.IndexOf(SelectedItem);
        var insertIndex = selectedIndex >= 0 ? selectedIndex + 1 : Queue.Count;
        Queue.Insert(insertIndex, item);
        SelectedItem = item;
        if (!string.IsNullOrEmpty(item.FormatData) || !item.UseIndividualFormatting) SaveItemFormatting();
        StatusText = UiText.Format("MainViewModel", "BibleVersesAdded", selection.Title);
        NotifyCommandStates();
        return item;
    }

    internal void UnselectBiblePassage()
    {
        Bible.ClearSelection();
        if (_sourcePreviewItem is not { } source || !LiveItemKindMatcher.IsBible(source.Kind)) return;
        _sourcePreviewItem = null;
        RefreshLyricsPages(PreviewItem);
        UpdateContentTabForItem(PreviewItem);
        NotifyPreviewItemProperties();
        NotifyCommandStates();
    }

    public LiveQueueItem? PreviewBibleSelection(BibleSelection selection)
    {
        var item = CreateBibleItem(selection);
        if (item is null)
        {
            return null;
        }

        if (_sourcePreviewItem is { Kind: LiveItemKinds.Bible } current && current.Id == item.Id && current.Lyrics == item.Lyrics && current.Title == item.Title) return current;
        _sourcePreviewItem = item;
        RefreshLyricsPages(item);
        UpdateContentTabForItem(item);
        StatusText = UiText.Format("MainViewModel", "PreviewBible", selection.Title);
        NotifyPreviewItemProperties();
        NotifyCommandStates();
        return item;
    }

    /// <summary>
    /// 자유 텍스트(공지/안내) 항목을 예배 순서(큐)에 추가한다(레거시 InfoScreen 항목). 선택 항목 뒤에 끼우고 새 항목을 선택.
    /// 송출(GoLive)하면 공지 렌더 경로로 그 텍스트가 회중 화면에 표시된다 — NoticeScreen 즉시 송출과 달리 예배 순서에 저장돼
    /// 나중에 다른 항목처럼 골라 송출할 수 있다. 항목 종류는 Notice(공지)라 절·슬라이드 이동과 무관하다.
    /// </summary>
    public LiveQueueItem? AddTextItem(string? text, NoticeOptions? options = null) => AddTextItem(text, options, "text");

    private LiveQueueItem? AddTextItem(string? text, NoticeOptions? options, string idPrefix)
    {
        if (RefuseListEdit()) return null;
        var item = CreateTextQueueItem(text, options, idPrefix);
        if (item is null)
        {
            NotifyCommandStates();
            return null;
        }

        var selectedIndex = SelectedItem is null ? -1 : Queue.IndexOf(SelectedItem);
        var insertIndex = selectedIndex >= 0 ? selectedIndex + 1 : Queue.Count;
        Queue.Insert(insertIndex, item);
        SelectedItem = item;
        StatusText = UiText.Format("MainViewModel", "TextItemAdded", item.Title);
        NotifyCommandStates();
        return item;
    }

    /// <summary>
    /// 자유 텍스트(공지/안내) 항목을 드롭 위치(타깃 항목) 앞에 끼운다 — InfoScr source drag/drop path.
    /// 타깃이 없으면 맨 끝에 추가한다.
    /// </summary>
    public LiveQueueItem? AddTextItemRelativeTo(string? text, NoticeOptions? options, LiveQueueItem? targetItem)
    {
        if (RefuseListEdit()) return null;
        var item = CreateTextQueueItem(text, options);
        if (item is null)
        {
            NotifyCommandStates();
            return null;
        }

        var targetIndex = targetItem is null ? -1 : IndexOfReference(targetItem);
        var insertIndex = targetIndex >= 0 ? targetIndex : Queue.Count;
        Queue.Insert(insertIndex, item);
        SelectedItem = item;
        StatusText = UiText.Format("MainViewModel", "TextItemAdded", item.Title);
        NotifyCommandStates();
        return item;
    }

    private LiveQueueItem? CreateTextQueueItem(string? text, NoticeOptions? options, string idPrefix = "text")
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            StatusText = UiText.Get("MainViewModel", "NoTextToAdd");
            return null;
        }

        var trimmed = text.Trim();
        var title = BuildTextItemTitle(trimmed);
        // 공지 편집기에서 정한 서식(크기·정렬·색·배경·강조·글꼴)을 곡 FormatData 파이프라인으로 인코드해 항목에 실어 둔다.
        // 그래야 "송출"뿐 아니라 "순서에 추가"로 큐에 넣은 항목도 나중에 송출될 때 같은 서식으로 보인다(송출 경로는 Kind 무관).
        // 서식이 없으면(options 미지정 또는 전부 기본) null → 전역 기본 서식으로 송출(무회귀). UseIndividualFormatting 기본 true 라 서식이 있으면 그대로 렌더.
        var formatData = options is null ? null : BuildNoticeFormatData(options);
        // 고유 Id(센티넬 NoticeLiveId 와 겹치지 않게) — 큐 내 다른 항목과 구별되는 새 식별자.
        return new LiveQueueItem($"{idPrefix}:{Guid.NewGuid():N}", title, LiveItemKinds.Notice)
        {
            Lyrics = trimmed,
            FormatData = formatData,
        };
    }

    /// <summary>
    /// Word 문서에서 추출한 본문 텍스트를 예배 순서에 텍스트(공지) 항목으로 추가한다(레거시 Word 항목 — OfficeLib.WordDoc 추출).
    /// 추출 결과가 비어 있으면(Word 미설치·읽기 실패·빈 문서) 항목을 만들지 않고 안내만 한다. 본문 적재는 검증된 AddTextItem 재사용.
    /// (Word 본문 추출 자체는 인터롭이라 View 가 담당하고, 이 메서드는 그 결과를 받아 판단·적재만 한다.)
    /// </summary>
    public LiveQueueItem? AddWordTextItem(string? extractedText)
    {
        if (string.IsNullOrWhiteSpace(extractedText))
        {
            StatusText = UiText.Get("MainViewModel", "WordReadFailed");
            NotifyCommandStates();
            return null;
        }

        return AddTextItem(extractedText, null, "word");
    }

    // 큐 목록 표시용 짧은 제목 — 첫 줄을 쓰되 너무 길면 줄여 표시(본문 전체는 Lyrics 에 보존).
    public LiveQueueItem? AddTextFileItem(string fileName, string? text)
    {
        if (RefuseListEdit()) return null;
        if (string.IsNullOrWhiteSpace(text))
        {
            StatusText = UiText.Get("MainViewModel", "TextFileEmpty");
            NotifyCommandStates();
            return null;
        }

        var title = DisplayTitleForPath(Path.GetFileName(fileName), fileName);
        var item = new LiveQueueItem($"text-file:{Guid.NewGuid():N}", title, LiveItemKinds.Notice)
        {
            ContentPath = fileName,
            Lyrics = text.Trim('\r', '\n'),
        };

        var selectedIndex = SelectedItem is null ? -1 : Queue.IndexOf(SelectedItem);
        var insertIndex = selectedIndex >= 0 ? selectedIndex + 1 : Queue.Count;
        Queue.Insert(insertIndex, item);
        SelectedItem = item;
        StatusText = UiText.Format("MainViewModel", "TextFileItemAdded", item.Title);
        NotifyCommandStates();
        return item;
    }

    private static string BuildTextItemTitle(string text)
    {
        var firstLine = text.Replace("\r", string.Empty).Split('\n')[0].Trim();
        if (firstLine.Length == 0)
        {
            return UiText.Get("MainViewModel", "TextItemTitle");
        }

        const int max = 30;
        return firstLine.Length <= max ? firstLine : firstLine[..max] + "…";
    }

    /// <summary>
    /// 성경 구절을 드롭한 위치(타깃 항목) 앞에 끼운다 — 본문에서 큐로 끌어다 놓는 드래그-드롭 경로(레거시 BibleText DragDrop).
    /// 타깃이 없으면(빈 공간) 맨 끝에. 항목 생성·본문 확장은 AddBibleSelection 과 동일(CreateBibleItem 공유).
    /// </summary>
    public LiveQueueItem? AddBibleSelectionRelativeTo(BibleSelection selection, LiveQueueItem? targetItem)
    {
        if (RefuseListEdit()) return null;
        var item = CreateBibleItem(selection);
        if (item is null)
        {
            return null;
        }

        // 같은 값(제목·Id)의 항목이 큐에 여러 번 있을 수 있으므로(입례/봉헌 반복 등) 값-동일 IndexOf 가 아니라
        // 참조 일치(IndexOfReference)로 "드롭한 바로 그 인스턴스"의 위치를 찾는다 — 재정렬(MoveQueueItemRelativeTo)과 동일 규칙.
        var targetIndex = targetItem is null ? -1 : IndexOfReference(targetItem);
        var insertIndex = targetIndex >= 0 ? targetIndex : Queue.Count;
        Queue.Insert(insertIndex, item);
        SelectedItem = item;
        if (!string.IsNullOrEmpty(item.FormatData) || !item.UseIndividualFormatting) SaveItemFormatting();
        StatusText = UiText.Format("MainViewModel", "BibleVersesAdded", selection.Title);
        NotifyCommandStates();
        return item;
    }

    /// <summary>
    /// 라이브러리 곡을 드롭한 위치(타깃 항목) 앞에 끼운다 — 곡 목록에서 큐로 끌어다 놓는 드래그-드롭 경로(레거시 외부 소스 드래그).
    /// 타깃이 없으면(빈 공간) 맨 끝에. 항목 생성은 AddSong 과 동일하지만 삽입 위치만 타깃 기준이다(라이브러리 곡은 가사를 이미 들고 있어 동기).
    /// </summary>
    public LiveQueueItem? AddSongRelativeTo(
        Data.SongSummary? song,
        LiveQueueItem? targetItem,
        string? sequence = null,
        string? formatData = null,
        string? bookReference = null,
        string? userReference = null)
    {
        if (RefuseListEdit()) return null;
        if (song is null || string.IsNullOrWhiteSpace(song.Title))
        {
            StatusText = UiText.Get("MainViewModel", "NoSongSelected");
            NotifyCommandStates();
            return null;
        }

        var item = CreateSongQueueItem(song, sequence, formatData, bookReference, userReference);

        // 참조 일치(IndexOfReference)로 "드롭한 바로 그 인스턴스"의 위치를 찾는다 — 성경 드롭·재정렬과 동일 규칙(같은-값 중복 안전).
        var targetIndex = targetItem is null ? -1 : IndexOfReference(targetItem);
        var insertIndex = targetIndex >= 0 ? targetIndex : Queue.Count;
        Queue.Insert(insertIndex, item);
        SelectedItem = item;
        StatusText = UiText.Format("MainViewModel", "SongAdded", song.Title);
        NotifyCommandStates();
        return item;
    }

    private LiveQueueItem RestoreBibleLayout(LiveQueueItem item)
    {
        if (!LiveItemKindMatcher.IsBible(item.Kind) || ResolveBibleLayout(ResolveBibleSelectionId(item)) is not { } layout)
            return item;
        return item with { SongLayout = layout };
    }

    // The layout of a Bible version that has no song folder; also what a passage flows by when its version is
    // not listed (GetSongPages).
    private Data.SongPageLayout DefaultBibleLayout()
        => new(Math.Max(1, (int)Math.Round(_settings.Current.LiveOutput.LyricsMonitorFontSize * 0.75)), "", 0, 0, 0, 0, 1, 100, 0);

    private Data.SongPageLayout? ResolveBibleLayout(string id)
    {
        if (!BibleSelectionId.TryParse(id, out var parsed)) return null;
        BibleVersion? Version(string file) => Bible.Versions.FirstOrDefault(v => string.Equals(v.FileName, file, StringComparison.OrdinalIgnoreCase));
        Data.SongPageLayout? Layout(BibleVersion v) => Library.Folders.FirstOrDefault(f => f.FolderNo == v.SongFolderNo)?.SlideLayout;
        if (Version(parsed.Region1FileName) is not { } first) return null;
        var folder = Layout(first) ?? DefaultBibleLayout();
        var primary = first.Size == 100 ? folder : folder with { FontPoints = Math.Max(1, (int)Math.Round(folder.FontPoints * first.Size / 100d)) };
        if (Version(parsed.Region2FileName) is not { } second) return primary;
        var fields = folder.Fields is null ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(folder.Fields, StringComparer.OrdinalIgnoreCase);

        var secondFolder = Layout(second) ?? folder;
        fields["Size1"] = Math.Max(1, (int)Math.Round(secondFolder.FontPoints * second.Size / 100d)).ToString();
        fields["FontName1"] = secondFolder.FontName;
        fields["BIU1"] = secondFolder.FontStyleBits.ToString();
        fields["LineSpacing2"] = secondFolder.LineSpacing.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return primary with { Fields = fields };
    }

    private LiveQueueItem? CreateBibleItem(BibleSelection selection)
    {
        if (string.IsNullOrWhiteSpace(selection.IdString) || string.IsNullOrWhiteSpace(selection.Title))
        {
            StatusText = UiText.Get("MainViewModel", "NoBibleVersesSelected");
            NotifyCommandStates();
            return null;
        }

        // 선택 구절을 실제 본문(절 단위 페이지·이중 언어면 보조 언어까지)으로 확장해 항목에 싣는다 —
        // 예전엔 성경 항목이 제목만 송출했으나 이제 회중 화면에 구절 본문이 보인다. 본문이 비면(파일 없음 등) 제목만(폴백).
        var body = Bible.ExpandSelectionBody(selection.IdString);
        var layout = ResolveBibleLayout(selection.IdString);
        var preview = _sourcePreviewItem is { Kind: LiveItemKinds.Bible } current && current.Id == selection.IdString ? current : null;
        return new LiveQueueItem(selection.IdString, selection.Title, LiveItemKinds.Bible)
        {
            Lyrics = string.IsNullOrWhiteSpace(body) ? selection.Title : body,
            SongLayout = layout,
            FormatData = preview?.FormatData,
            UseIndividualFormatting = preview?.UseIndividualFormatting ?? true,
        };
    }

    /// <summary>
    /// 라이브러리에서 고른 실제 곡을 예배 순서(큐)에 추가한다(라이브 큐 도메인 plumbing — placeholder 대체 기반).
    /// 선택 항목 바로 뒤에 삽입하고 새 항목을 선택. AddBibleSelection 과 동일 규칙.
    /// sequence: 곡 절 순서(있으면 절을 그 순서로 반복 송출). SongSummary 엔 없어 상세 로드 경로에서 넘긴다.
    /// </summary>
    public LiveQueueItem? AddSong(
        Data.SongSummary? song,
        string? sequence = null,
        string? formatData = null,
        string? bookReference = null,
        string? userReference = null)
    {
        if (RefuseListEdit()) return null;
        if (song is null || string.IsNullOrWhiteSpace(song.Title))
        {
            StatusText = UiText.Get("MainViewModel", "NoSongSelected");
            NotifyCommandStates();
            return null;
        }

        var item = CreateSongQueueItem(song, sequence, formatData, bookReference, userReference);
        var selectedIndex = SelectedItem is null ? -1 : Queue.IndexOf(SelectedItem);
        var insertIndex = selectedIndex >= 0 ? selectedIndex + 1 : Queue.Count;
        Queue.Insert(insertIndex, item);
        SelectedItem = item;
        StatusText = UiText.Format("MainViewModel", "SongAdded", song.Title);
        NotifyCommandStates();
        return item;
    }

    /// <summary>
    /// 예배 순서에서 선택 중인 DB 곡 항목을 곡 편집기 저장 결과로 갱신한다(FrmMain CMenuWorship_Edit → Edit item 대응).
    /// 같은 곡이 여러 번 들어간 예배 순서에서도 선택한 인스턴스만 바꾸기 위해 참조 일치로 위치를 찾는다.
    /// </summary>
    /// <param name="song">The song as saved.</param>
    /// <param name="sequence">Its verse order.</param>
    /// <param name="formatData">Its look, for a row without one.</param>
    /// <param name="row">The row the editor was opened for: automatic rotation or a phone can select another one meanwhile.
    /// Null: the selected row.</param>
    public bool UpdateSelectedSongQueueItem(Data.SongSummary song, string? sequence, string? formatData, LiveQueueItem? row = null)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (RefuseListEdit()) return false;

        if ((row ?? SelectedItem) is not { Kind: LiveItemKinds.Song } item || !TryGetSongDatabaseId(item, out var selectedSongId))
        {
            StatusText = UiText.Get("MainViewModel", "SelectSongItemToEdit");
            NotifyCommandStates();
            return false;
        }

        if (selectedSongId != song.SongId)
        {
            StatusText = UiText.Get("MainViewModel", "EditedSongMismatch");
            NotifyCommandStates();
            return false;
        }

        var index = IndexOfReference(item);
        if (index < 0)
        {
            StatusText = UiText.Get("MainViewModel", "SelectedItemNotInList");
            NotifyCommandStates();
            return false;
        }

        var normalizedSequence = string.IsNullOrWhiteSpace(sequence) ? null : sequence.Trim();
        var editorFormatData = string.IsNullOrWhiteSpace(formatData) ? null : formatData;
        var updated = item with
        {
            Title = song.Title,
            Lyrics = song.Lyrics,
            Notations = song.Notations,
            Sequence = normalizedSequence,
            Capo = song.Capo,
            SongNumber = song.SongNumber,
            Copyright = song.Copyright,
            LicenceAdmin1 = song.LicenceAdmin1,
            LicenceAdmin2 = song.LicenceAdmin2,
            BookReference = song.BookReference,
            UserReference = song.UserReference,
            // 이미 예배순서 항목에 서식이 있으면 .esw/항목별 override 로 보고 보존한다.
            // 서식이 비어 있던 항목만 DB 곡 편집기의 FormatData 를 따라간다.
            FormatData = string.IsNullOrWhiteSpace(item.FormatData) ? editorFormatData : item.FormatData,
        };

        int selected = SelectedItem is { } current ? IndexOfReference(current) : -1;
        Queue[index] = updated;
        SelectEditedOr(selected);
        RepublishLiveSongForBodyChange();
        NotifyCommandStates();
        StatusText = UiText.Format("MainViewModel", "ListItemUpdated", song.Title);
        return true;
    }

    /// <summary>
    /// 예배 순서에서 선택 중인 공지/텍스트 파일/정보 화면 항목의 본문을 갱신한다(FrmMain CMenuWorship_Edit 대응).
    /// </summary>
    /// <remarks>a120: the text of a .txt or .esi row is the file's (both apps read it from there at every list load, and a list
    /// keeps only the path), so the edit is written to the file first; the row is changed only when that worked.
    /// Any other row that names something else (a passage, a Word document) has no text of its own to edit.
    /// <paramref name="openedText"/> is the text the editor started from: a file changed since then is not written over.
    /// <paramref name="row"/> is the row the editor was opened for (null: the selected one).</remarks>
    public bool UpdateSelectedTextQueueItem(string? title, string? text, string? openedText = null, LiveQueueItem? row = null)
    {
        if (RefuseListEdit()) return false;
        if ((row ?? SelectedItem) is not { } item || item.Kind is not (LiveItemKinds.Bible or LiveItemKinds.Notice))
        {
            StatusText = UiText.Get("MainViewModel", "SelectBibleOrTextToEdit");
            NotifyCommandStates();
            return false;
        }

        if (!HasOwnText(item))
        {
            StatusText = UiText.Format("MainViewModel", "ItemHasNoEditor", item.Title);
            NotifyCommandStates();
            return false;
        }

        var textFile = IsTextFileRow(item) ? item.ContentPath : null;
        if (string.IsNullOrWhiteSpace(text) && (textFile is null || IsInfoScreenFile(textFile))) // (a .txt may be empty)
        {
            StatusText = UiText.Get("MainViewModel", "NoTextToEdit");
            NotifyCommandStates();
            return false;
        }

        var index = IndexOfReference(item);
        if (index < 0)
        {
            StatusText = UiText.Get("MainViewModel", row is null ? "SelectedItemNotInList" : "EditedRowGone");
            NotifyCommandStates();
            return false;
        }

        // A text file keeps its text as typed.
        var trimmedText = textFile is null ? text!.Trim() : WithLineFeeds(text ?? "");
        if (textFile is not null && TextFileSaveProblem(textFile, trimmedText, openedText) is { } problem)
        {
            StatusText = UiText.Format("MainViewModel", "TextFileNotSaved", textFile, problem);
            NotifyCommandStates();
            return false;
        }

        if (textFile is not null)
        {
            // The rows of the file take what the next start will read from it. (The title of such a row is the file's name.)
            // Another program can hold the file right after the save: then they take what was written.
            RereadTextRow(item, toOutput: true, written: IsInfoScreenFile(textFile) ? InfoScreenStore.TextOfContents(trimmedText) : trimmedText);
            if (ReferenceEquals(item, SelectedItem))
            {
                ShowWorshipSelectionPreview();
                LyricsPageIndex = 0;
            }
        }
        else
        {
            var updated = item with
            {
                Title = string.IsNullOrWhiteSpace(title) ? BuildTextItemTitle(trimmedText) : title.Trim(),
                Lyrics = trimmedText,
                LyricsPageIndex = 0,
            };
            int selected = SelectedItem is { } current ? IndexOfReference(current) : -1;
            Queue[index] = updated;
            SelectEditedOr(selected);
            if (OutputItem is not null && string.Equals(OutputItem.Id, item.Id, StringComparison.Ordinal)) OutputItem = updated;
            item = updated;
        }

        RepublishLiveSongForBodyChange();
        NotifyCommandStates();
        StatusText = UiText.Format("MainViewModel", "ListItemUpdated", item.Title);
        return true;
    }

    // An edited row is a new object at its old place: the selection stays at the place it was (the edited row, mostly).
    private void SelectEditedOr(int index)
    {
        if (index >= 0) SelectedItem = Queue[index];
    }

    /// <summary>The rows of an info screen that the library saved take its new text, as an edit of the row itself does, and
    /// its new look where the row has none of its own.</summary>
    internal void RereadInfoScreenRows()
    {
        if (!RereadTextRows(row => IsInfoScreenFile(row.ContentPath), toOutput: true)) return;
        RepublishLiveSongForBodyChange();
        NotifyCommandStates();
    }

    /// <summary>
    /// a125: a text file row (and every other row of its file) takes the text and the look the file has now; another program may have
    /// written it while the list is open. True when that is another text or look than before. The audience's screen is not touched
    /// here: <paramref name="toOutput"/> says that the row on the output is about to be drawn again.
    /// </summary>
    /// <param name="step">A step in the row on the output: an empty file is not taken. A program that writes a file empties it
    /// first, and a row without a text has no next page.</param>
    /// <param name="written">The text that was just saved in the file, for when it cannot be read now.</param>
    internal bool RereadTextRow(LiveQueueItem item, bool toOutput = false, bool step = false, string? written = null)
        => IsTextFileRow(item)
            && RereadTextRows(row => string.Equals(row.ContentPath, item.ContentPath, StringComparison.OrdinalIgnoreCase), toOutput, step, written);

    // The rows keep their objects (LiveQueueItem.TakeFile), and the list keeps only the file's path: nothing is marked to
    // be saved. Each file is read once, so a row's words and look are of the same moment.
    private bool RereadTextRows(Func<LiveQueueItem, bool> which, bool toOutput, bool step = false, string? written = null)
    {
        var files = new Dictionary<string, (string? Text, bool HasLook, string? Look)>(StringComparer.OrdinalIgnoreCase);
        // Gives the row what its file has now; false when that is what it shows already.
        bool Take(LiveQueueItem row)
        {
            if (!IsTextFileRow(row) || !which(row)) return false;
            if (!files.TryGetValue(row.ContentPath!, out var file)) files[row.ContentPath!] = file = ReadNoticeFile(row.ContentPath);
            if (step && string.IsNullOrWhiteSpace(file.Text ?? written)) return false;
            var text = file.Text ?? written ?? row.Lyrics;
            var fileLook = file.HasLook ? file.Look : row.FileFormatData;
            var look = file.HasLook ? FollowedLook(row, fileLook) : row.FormatData;
            bool changed = text != row.Lyrics || look != row.FormatData;
            if (changed || fileLook != row.FileFormatData) row.TakeFile(text, look, fileLook);
            return changed;
        }

        var changed = false;
        var shownOnOutput = (OutputItem?.Lyrics, OutputItem?.FormatData); // (the item on the output can be the row itself)
        foreach (var row in Queue)
        {
            if (!Take(row)) continue;
            changed = true;
            if (!ReferenceEquals(row, PreviewItem)) continue;
            int page = LyricsPageIndex;
            RefreshLyricsPages(row);
            LyricsPageIndex = Math.Clamp(page, 0, Math.Max(0, LyricsPageCount - 1));
            NotifyPreviewItemProperties();
        }

        // With the output off its panel only shows what would go out.
        if ((toOutput || _session.Current.State == LiveState.Off) && OutputItem is { } output)
        {
            var updated = output with { };
            Take(updated);
            if ((updated.Lyrics, updated.FormatData) != shownOnOutput)
            {
                OutputItem = updated with { LyricsPageIndex = Math.Clamp(output.LyricsPageIndex, 0, Math.Max(0, BuildLyricsPageModel(updated).Count - 1)) };
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>The versions of the passage row (the selected one when null), as its reference names them (null: not listed on this PC).</summary>
    internal (BibleVersion? Region1, BibleVersion? Region2) SelectedBibleVersions(LiveQueueItem? row = null)
    {
        if ((row ?? SelectedItem) is not { } item || !BibleSelectionId.TryParse(ResolveBibleSelectionId(item), out var id)) return default;
        BibleVersion? Version(string file) => Bible.Versions.FirstOrDefault(v => string.Equals(v.FileName, file, StringComparison.OrdinalIgnoreCase));
        return (Version(id.Region1FileName), Version(id.Region2FileName));
    }

    /// <summary>
    /// Shows the selected passage row in other versions. FrmMain edits a passage row this way only (FrmEditBibleItem):
    /// the list keeps the reference with its versions, and the words come from the Bible at every start.
    /// </summary>
    /// <param name="region1">The version of region 1.</param>
    /// <param name="region2">The version of region 2, or none.</param>
    /// <param name="row">The row the editor was opened for (null: the selected one).</param>
    internal bool ChangeSelectedBibleVersions(BibleVersion region1, BibleVersion? region2, LiveQueueItem? row = null)
    {
        if (RefuseListEdit()) return false;
        if ((row ?? SelectedItem) is not { Kind: LiveItemKinds.Bible } item || IndexOfReference(item) is var index && index < 0)
        {
            StatusText = UiText.Get("MainViewModel", row is null ? "SelectBibleOrTextToEdit" : "EditedRowGone");
            return false;
        }
        if (SelectedBibleVersions(item) == (region1, region2)) return true;

        var reference = ResolveBibleSelectionId(item);
        var changed = Bible.ChangeVersions(item.Title, reference, region1, region2);
        var body = Bible.ExpandSelectionBody(changed.IdString);
        if (body.Length == 0)
        {
            StatusText = UiText.Format("MainViewModel", "PassageNotInVersion", region1.Name);
            return false;
        }

        var updated = item with
        {
            Id = item.Id[..^reference.Length] + changed.IdString,
            Title = changed.Title,
            Lyrics = body,
            SongLayout = ResolveBibleLayout(changed.IdString),
            LyricsPageIndex = 0,
        };
        var onOutput = !_outputFromSourcePreview && (ReferenceEquals(item, _outputFormatSource) || ReferenceEquals(item, OutputItem));
        var live = onOutput && item.Id == _liveItemId;
        int selected = SelectedItem is { } current ? IndexOfReference(current) : -1;
        Queue[index] = updated;
        SelectEditedOr(selected);
        if (onOutput) // the row on the output stays the output's row under its new reference
        {
            _outputFormatSource = updated;
            if (live) SetLiveItemId(updated.Id);
            OutputItem = updated;
            RefreshPreparedTextOutput(updated);
        }
        NotifyCommandStates();
        StatusText = UiText.Format("MainViewModel", "ListItemUpdated", updated.Title);
        return true;
    }

    private static bool IsUsageSong(LiveQueueItem item)
        => item is { Kind: LiveItemKinds.Song } && TryGetSongDatabaseId(item, out _);

    public bool CanAddWorshipListSongsToUsages => Queue.Any(IsUsageSong);

    /// <summary>
    /// FrmMain AddToUsages 대응: 현재 Worship List 전체를 훑어 DB 곡(song:{id})만 USAGE DB 에 기록한다.
    /// 컨텍스트 메뉴가 선택 행에서 열려도 legacy 는 전체 목록을 기록하므로 WPF 도 같은 범위를 유지한다.
    /// </summary>
    public async Task<int> AddWorshipListSongsToUsagesAsync()
    {
        if (Queue.Count == 0)
        {
            StatusText = UiText.Get("MainViewModel", "WorshipListHasNoItems");
            NotifyCommandStates();
            return 0;
        }

        var songItems = Queue.Where(IsUsageSong).ToArray();
        if (songItems.Length == 0)
        {
            StatusText = UiText.Get("MainViewModel", "NoDatabaseSongsInList");
            NotifyCommandStates();
            return 0;
        }

        var records = await BuildUsageAddRecordsAsync(songItems).ConfigureAwait(true);
        var report = await Search.AddUsageRecordsAsync(records).ConfigureAwait(true);
        if (!report.Succeeded)
        {
            var detail = string.Join(" ", report.Issues.Select(issue => issue.Message).Where(message => !string.IsNullOrWhiteSpace(message)));
            StatusText = string.IsNullOrWhiteSpace(detail)
                ? UiText.Get("MainViewModel", "UsageRecordFailed")
                : UiText.Format("MainViewModel", "UsageRecordFailedDetail", detail);
            NotifyCommandStates();
            return 0;
        }

        StatusText = report.AddedCount == 1
            ? UiText.Get("MainViewModel", "UsageAddedOne")
            : UiText.Format("MainViewModel", "UsageAddedMany", report.AddedCount);
        NotifyCommandStates();
        return report.AddedCount;
    }

    private async Task<IReadOnlyList<UsageAddRecord>> BuildUsageAddRecordsAsync(LiveQueueItem[] songItems)
    {
        var databasePath = ResolveSongDetailDatabasePath();
        var detailCache = new Dictionary<int, Data.SongDetail?>();
        var sessionName = ResolveUsageSessionName();
        var records = new List<UsageAddRecord>(songItems.Length);

        foreach (var item in songItems)
        {
            if (item is not { Kind: LiveItemKinds.Song } || !TryGetSongDatabaseId(item, out var songId))
            {
                continue;
            }

            Data.SongDetail? detail = null;
            if (!string.IsNullOrWhiteSpace(databasePath))
            {
                if (!detailCache.TryGetValue(songId, out detail))
                {
                    detail = await ReadSongDetailOrNullAsync(databasePath, songId).ConfigureAwait(true);
                    detailCache[songId] = detail;
                }
            }

            records.Add(new UsageAddRecord(
                DateTime.Today,
                sessionName,
                item.Title,
                item.SongNumber != 0 ? item.SongNumber : detail?.SongNumber ?? 0,
                songId,
                detail?.LicenceAdmin1 ?? "",
                detail?.LicenceAdmin2 ?? ""));
        }

        return records;
    }

    private string ResolveUsageSessionName()
    {
        var sessionName = SelectedSavedWorshipList;
        if (string.IsNullOrWhiteSpace(sessionName))
        {
            sessionName = CurrentWorshipListName;
        }

        return sessionName?.Trim() ?? "";
    }

    /// <summary>
    /// 찬양집 색인에서 더블클릭한 곡을 예배 순서에 추가한다(FrmMain PraiseBook 인터랙티브 목록 대응).
    /// 색인 항목엔 가사가 없으므로 현재 라이브러리에서 같은 곡(가사 포함 SongSummary)을 찾아 AddSong 으로 넘긴다.
    /// 해석 우선순위: ① SongId(있으면 정확 — 같은 제목·번호의 다른 곡/언어를 안전히 가름) → ② 제목+번호 → ③ 제목만
    /// (저장된 찬양집은 SongId=0 이라 ②③으로 폴백). 라이브러리에 같은 곡이 없으면 안내만 하고 큐는 그대로 둔다.
    /// </summary>
    public LiveQueueItem? AddPraiseBookSong(string? title, int songNumber, int songId = 0)
    {
        var song = ResolvePraiseBookSong(title, songNumber, songId);
        return song is null ? null : AddSong(song);
    }

    public async Task<LiveQueueItem?> AddPraiseBookSongAsync(PraiseBookIndexEntry? entry)
    {
        ++_praiseBookPreviewRequest; // An earlier single-click preview must not replace the added row.
        var destination = CurrentWorshipListName;
        var resolved = await ResolvePraiseBookSongAsync(entry).ConfigureAwait(true);
        if (resolved is null || destination != CurrentWorshipListName)
        {
            return null;
        }

        var added = AddSong(resolved.Song, resolved.Sequence, resolved.FormatData, resolved.BookReference, resolved.UserReference);
        if (added is not null && !string.IsNullOrWhiteSpace(destination)) HasPendingWorshipListSave = true;
        return added;
    }

    private int _praiseBookPreviewRequest;
    private const string PraiseBookPreviewIdPrefix = "praisebook-preview:";

    public async Task<LiveQueueItem?> PreviewPraiseBookSongAsync(PraiseBookIndexEntry? entry)
    {
        var request = ++_praiseBookPreviewRequest;
        if (entry is null)
        {
            // Only the praise-book preview goes away; the worship-list row stays selected (FrmMain keeps it too).
            if (_sourcePreviewItem is { } shown && shown.Id.StartsWith(PraiseBookPreviewIdPrefix, StringComparison.Ordinal))
            {
                ShowWorshipSelectionPreview();
            }
            StatusText = UiText.Get("MainViewModel", "NoPraiseBookSelected");
            NotifyCommandStates();
            return null;
        }

        var resolved = await ResolvePraiseBookSongAsync(entry).ConfigureAwait(true);
        if (request != _praiseBookPreviewRequest || resolved is null)
        {
            return null;
        }

        var item = CreateSongQueueItem(
                resolved.Song,
                resolved.Sequence,
                resolved.FormatData,
                resolved.BookReference,
                resolved.UserReference)
            with { Id = $"{PraiseBookPreviewIdPrefix}{resolved.Song.SongId}" };
        // A source preview, as for a library song: FrmMain PraiseBookListIndexChanged fills the preview and
        // leaves the worship-list selection alone, so the next add still goes in after the selected row.
        SetSourcePreview(item);
        StatusText = UiText.Format("MainViewModel", "PraiseBookPreview", item.Title);
        NotifyCommandStates();
        return item;
    }

    /// <summary>
    /// 하단 PraiseBook 항목을 예배 순서의 드롭 위치 앞에 끼운다(FrmMain PraiseBookItems → WorshipList drag/drop 대응).
    /// 곡 해석은 더블클릭 경로와 동일하게 SongId/제목+번호/제목 폴백을 쓰고, 삽입 위치만 타깃 항목 기준으로 보존한다.
    /// </summary>
    public LiveQueueItem? AddPraiseBookSongRelativeTo(PraiseBookIndexEntry? entry, LiveQueueItem? targetItem)
    {
        if (entry is null)
        {
            StatusText = UiText.Get("MainViewModel", "NoSongSelected");
            NotifyCommandStates();
            return null;
        }

        var song = ResolvePraiseBookSong(entry.Title, entry.Number, entry.SongId);
        return song is null ? null : AddSongRelativeTo(song, targetItem);
    }

    public async Task<LiveQueueItem?> AddPraiseBookSongRelativeToAsync(PraiseBookIndexEntry? entry, LiveQueueItem? targetItem)
    {
        var resolved = await ResolvePraiseBookSongAsync(entry).ConfigureAwait(true);
        if (resolved is null)
        {
            return null;
        }

        return AddSongRelativeTo(
            resolved.Song,
            targetItem,
            resolved.Sequence,
            resolved.FormatData,
            resolved.BookReference,
            resolved.UserReference);
    }

    private async Task<ResolvedPraiseBookSong?> ResolvePraiseBookSongAsync(PraiseBookIndexEntry? entry)
    {
        if (entry is null || string.IsNullOrWhiteSpace(entry.Title))
        {
            StatusText = UiText.Get("MainViewModel", "NoSongSelected");
            NotifyCommandStates();
            return null;
        }

        _songDatabaseError = null;
        if (entry.SongId != 0)
        {
            var databasePath = ResolveSongDetailDatabasePath();
            if (!string.IsNullOrWhiteSpace(databasePath))
            {
                var detail = await ReadSongDetailOrNullAsync(databasePath, entry.SongId).ConfigureAwait(true);
                if (detail is { FolderNo: <= 0 })
                {
                    StatusText = UiText.Format("MainViewModel", "PraiseBookSongDeleted", entry.Title);
                    return null;
                }
                if (detail is not null)
                {
                    return new ResolvedPraiseBookSong(
                        new Data.SongSummary(
                            detail.SongId,
                            detail.Title,
                            detail.AlternateTitle,
                            detail.FolderNo,
                            detail.SongNumber,
                            detail.Category,
                            detail.Key,
                            detail.Lyrics,
                            detail.Copyright, LicenceAdmin1: detail.LicenceAdmin1, LicenceAdmin2: detail.LicenceAdmin2, Capo: detail.Capo, Notations: detail.Notations),
                        string.IsNullOrWhiteSpace(detail.Sequence) ? null : detail.Sequence,
                        string.IsNullOrWhiteSpace(detail.FormatData) ? null : detail.FormatData,
                        detail.BookReference,
                        detail.UserReference);
                }
            }
        }

        var song = entry.SongId == 0
            ? await Library.FindLegacyPraiseBookSongAsync(entry)
            : ResolvePraiseBookSong(entry.Title, entry.Number, entry.SongId);
        // The songs already listed in the library tab still serve when the database cannot be read.
        if (song is null) StatusText = _songDatabaseError ?? UiText.Format("MainViewModel", "PraiseBookSongUnknown", entry.Title);
        return song is null ? null : new ResolvedPraiseBookSong(song, null, null, null, null);
    }

    private Data.SongSummary? ResolvePraiseBookSong(string? title, int songNumber, int songId)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            StatusText = UiText.Get("MainViewModel", "NoSongSelected");
            NotifyCommandStates();
            return null;
        }

        var song = songId != 0
            ? Library.Songs.FirstOrDefault(candidate => candidate.SongId == songId)
            : PraiseBookIndexEntry.MatchLegacySong(Library.Songs.Where(candidate =>
                string.Equals(candidate.Title, title, StringComparison.OrdinalIgnoreCase)), songNumber);

        if (song is null)
        {
            StatusText = UiText.Format("MainViewModel", "SongNotInLibrary", title);
            NotifyCommandStates();
            return null;
        }

        return song;
    }

    private sealed record ResolvedPraiseBookSong(
        Data.SongSummary Song,
        string? Sequence,
        string? FormatData,
        string? BookReference,
        string? UserReference);

    /// <summary>
    /// 좌측 "검색" 탭에서 고른 교차 검색 결과를 예배 순서(큐)에 추가한다(§7.4 단일 콘솔 통합 — 검색 창 인라인 흡수).
    /// 검색 결과(SongSearchResult)에는 가사가 없으므로, 선택 결과의 SongId 로 곡 상세(가사 포함)를 불러온 뒤 AddSong 으로 채운다.
    /// </summary>
    private async Task AddSearchedSongAsync()
    {
        var result = SelectedSearchResult;
        if (result is null)
        {
            StatusText = UiText.Get("MainViewModel", "NoSearchResultSelected");
            NotifyCommandStates();
            return;
        }

        await AddSongByIdAsync(result.SongId, result.Title).ConfigureAwait(true);
    }

    /// <summary>
    /// 검색 탭 "제목" 모드에서 고른 제목 후보를 예배 순서에 추가한다(SearchUsageWindow 의 Titles 인라인 흡수).
    /// 곡 검색과 동일하게 SongId 로 곡 상세(가사)를 불러와 큐에 채운다.
    /// </summary>
    private async Task AddLookupTitleAsync()
    {
        var candidate = SelectedTitleCandidate;
        if (candidate is null)
        {
            StatusText = UiText.Get("MainViewModel", "NoTitleSelected");
            NotifyCommandStates();
            return;
        }

        await AddSongByIdAsync(candidate.SongId, candidate.Title).ConfigureAwait(true);
    }

    private async Task PreviewSearchedSongAsync()
    {
        if (SelectedSearchResult is { } result)
            await AddSongByIdAsync(result.SongId, result.Title, previewOnly: true);
    }

    private async Task AddSongByIdAsync(int songId, string fallbackTitle, bool previewOnly = false, string? databasePath = null)
    {
        databasePath ??= Search.DatabasePath;
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            StatusText = UiText.Get("MainViewModel", "SearchDatabasePathNotSet");
            NotifyCommandStates();
            return;
        }

        _songDatabaseError = null;
        var detail = await ReadSongDetailOrNullAsync(databasePath, songId).ConfigureAwait(true);
        if (detail is null)
        {
            StatusText = _songDatabaseError ?? UiText.Format("MainViewModel", "SongNotFound", fallbackTitle);
            NotifyCommandStates();
            return;
        }

        var song = new Data.SongSummary(
                detail.SongId,
                detail.Title,
                detail.AlternateTitle,
                detail.FolderNo,
                detail.SongNumber,
                detail.Category,
                detail.Key,
                detail.Lyrics,
                detail.Copyright, LicenceAdmin1: detail.LicenceAdmin1, LicenceAdmin2: detail.LicenceAdmin2, Capo: detail.Capo, Notations: detail.Notations);
        if (previewOnly)
        {
            if (SelectedSearchResult?.SongId == songId)
                SetSourcePreview(CreateSongQueueItem(song, detail.Sequence, detail.FormatData, detail.BookReference, detail.UserReference));
            return;
        }
        AddSong(song, // 저작권 — 출력 "저작권 표시"에 쓰인다.
            detail.Sequence, // 곡 절 순서 — 있으면 절을 그 순서로 반복 송출(레거시 인코딩이면 매칭 0→선형 폴백).
            detail.FormatData, // 곡별 출력 색(레거시 v32) — 라이브 송출 시 그 곡의 글자·배경색 적용.
            detail.BookReference,
            detail.UserReference);
    }

    // 예배 순서 항목 이동(↑/↓) — 큐 순서를 재정렬한다(FrmMain Move Item Up/Down). 선택 항목은 유지.
    // The same song is often in the order twice: the selected row itself is found, not its twin
    // (LiveQueueItem compares by identity).
    private int IndexOfSelectedReference() => IndexOfReference(SelectedItem);

    // 큐에서 특정 인스턴스의 위치를 참조(ReferenceEquals)로 찾는다.
    // LiveQueueItem compares by identity too, so two rows with the same values are told apart.
    private int IndexOfReference(LiveQueueItem? item)
    {
        if (item is null)
        {
            return -1;
        }

        for (var i = 0; i < Queue.Count; i++)
        {
            if (ReferenceEquals(Queue[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// 예배 순서에서 한 항목을 임의 위치로 이동(드래그 재정렬, §7.5 P1).
    /// 항목은 참조로 찾고(같은-값 중복 안전), 목표 위치는 큐 범위로 클램프한다. 이동한 항목의 선택을 유지.
    /// </summary>
    public void MoveQueueItem(LiveQueueItem item, int targetIndex)
    {
        var from = IndexOfReference(item);
        if (from < 0)
        {
            return; // 큐에 없는 항목이면 무시(빈 큐도 여기서 걸림 — IndexOfReference 가 -1)
        }

        var target = Math.Clamp(targetIndex, 0, Queue.Count - 1);
        if (from == target)
        {
            return; // 제자리면 아무 것도 하지 않음(불필요한 컬렉션 이벤트 방지)
        }

        if (RefuseListEdit()) return;
        Queue.Move(from, target);
        SelectedItem = item; // 이동 후에도 같은 항목이 선택되어 있도록 유지
        NotifyCommandStates();
    }

    /// <summary>
    /// 드롭 위치의 "타깃 항목"을 기준으로 항목을 이동(드래그 재정렬, §7.5 P1).
    /// 타깃 인덱스도 참조(IndexOfReference)로 구한다 — 같은 곡이 두 번 있어도 바로 그 줄이다.
    /// target 이 null 이거나 큐에 없으면 맨 끝으로 이동(빈 공간 드롭).
    /// a117: the item always lands right before the target. Queue.Move takes the item out first, so a target below it has
    /// moved up by one.
    /// </summary>
    public void MoveQueueItemRelativeTo(LiveQueueItem item, LiveQueueItem? target)
    {
        var targetIndex = target is null ? -1 : IndexOfReference(target);
        if (targetIndex < 0)
        {
            targetIndex = Queue.Count; // 타깃이 큐에 없으면 맨 끝
        }

        MoveQueueItem(item, targetIndex > IndexOfReference(item) ? targetIndex - 1 : targetIndex);
    }

    private void MoveSelectedItem(int delta)
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        var index = IndexOfSelectedReference();
        var target = index + delta;
        if (index < 0 || target < 0 || target >= Queue.Count)
        {
            return;
        }

        if (RefuseListEdit()) return;
        Queue.Move(index, target);
        SelectedItem = item; // 같은 항목 유지(이동 후에도 선택 따라감)
        NotifyCommandStates();
    }

    private bool CanMoveSelectedItem(int delta)
    {
        var index = IndexOfSelectedReference();
        var target = index + delta;
        return index >= 0 && target >= 0 && target < Queue.Count;
    }

    // 선택 항목을 맨 위로 이동(드래그 여러 번 없이 한 번에, 모던 재정렬 UX). MoveQueueItem 이 참조로 옮기고 선택 유지.
    private void MoveSelectedItemToTop()
    {
        if (SelectedItem is { } item)
        {
            MoveQueueItem(item, 0);
        }
    }

    // 선택 항목을 맨 아래로 이동.
    private void MoveSelectedItemToBottom()
    {
        if (SelectedItem is { } item)
        {
            MoveQueueItem(item, Queue.Count - 1);
        }
    }

    // 맨 위로는 첫 항목이 아닐 때만, 맨 아래로는 마지막 항목이 아닐 때만 가능(이미 끝이면 비활성).
    private bool CanMoveSelectedToBoundary(bool toTop)
    {
        var index = IndexOfSelectedReference();
        if (index < 0)
        {
            return false;
        }

        return toTop ? index > 0 : index < Queue.Count - 1;
    }

    /// <summary>
    /// Duplicates the selected worship list item and inserts the copy right after it (e.g. the same song sung twice).
    /// A record `with` copies everything (lyrics, format, slide and so on). The copy keeps the id (a song stays that
    /// song for the database); the two rows are told apart by reference. The copy is selected.
    /// </summary>
    public LiveQueueItem? DuplicateSelectedItem()
    {
        if (RefuseListEdit()) return null;
        if (SelectedItem is not { } item)
        {
            return null;
        }

        var index = IndexOfSelectedReference();
        if (index < 0)
        {
            return null;
        }

        // A new row with the same id: rows are told apart by reference, and the song id must stay so that the
        // copy is refreshed from the database like the row it was copied from (RefreshSongsFromDatabaseAsync).
        var copy = item with { };
        Queue.Insert(index + 1, copy);
        SelectedItem = copy;
        StatusText = UiText.Format("MainViewModel", "ItemDuplicated", copy.Title);
        NotifyCommandStates();
        return copy;
    }

    /// <summary>Rows selected in the worship-list view (the view sets this; SelectedItem is only the current row).</summary>
    internal Func<IReadOnlyList<LiveQueueItem>>? SelectedQueueRows { get; set; }

    // 예배 순서에서 선택 항목 제거 — 인접 항목을 새로 선택(라이브 송출 자체는 세션이 유지).
    private void RemoveSelectedItem()
    {
        if (RefuseListEdit()) return;
        if (SelectedItem is not { } item)
        {
            return;
        }

        // FrmMain RemoveWorshipListSong removes every selected row.
        var rows = SelectedQueueRows?.Invoke().Select(IndexOfReference).Where(i => i >= 0).OrderByDescending(i => i).ToArray();
        if (rows is { Length: > 1 })
        {
            var outputRowRemoved = rows.Any(row => IsOutputRow(Queue[row]));
            var liveRow = GetLiveQueueItem();
            foreach (var row in rows)
            {
                // Only the live row itself: another row of the same song has the same id.
                if (ReferenceEquals(liveRow, Queue[row])) SetLiveItemId(null);
                Queue.RemoveAt(row);
            }

            SelectedItem = Queue.Count == 0 ? null : Queue[Math.Min(rows[^1], Queue.Count - 1)];
            StatusText = UiText.Format("MainViewModel", "ItemsRemoved", rows.Length);
            if (outputRowRemoved) CopySelectionToOutputAfterRemoval();
            NotifyCommandStates();
            return;
        }

        var index = IndexOfSelectedReference();
        if (index < 0)
        {
            return;
        }

        var outputRemoved = IsOutputRow(item);
        var liveRowRemoved = ReferenceEquals(GetLiveQueueItem(), item);
        Queue.RemoveAt(index); // 참조로 찾은 정확한 인덱스를 제거(동일-값 중복 안전)
        HasPendingWorshipListSave = !string.IsNullOrWhiteSpace(CurrentWorshipListName);

        // 라이브 송출 중인 바로 그 항목을 큐에서 뺐다면, 슬라이드 이동 가드(_liveItemId)가
        // 큐에 없는 고아 Id 를 기준으로 판단하지 않도록 라이브 추적을 정리한다(세션 송출 자체는 유지).
        // The row itself, not its id: the same song can be in the list twice.
        if (liveRowRemoved)
        {
            SetLiveItemId(null);
        }

        SelectedItem = Queue.Count == 0 ? null : Queue[Math.Min(index, Queue.Count - 1)];
        StatusText = UiText.Format("MainViewModel", "ItemRemoved", item.Title);
        if (outputRemoved) CopySelectionToOutputAfterRemoval();
        NotifyCommandStates();
    }

    // The worship-list row the output item was taken from (not a library, search or praise-book preview).
    internal bool IsOutputRow(LiveQueueItem row)
        => OutputItem is { } output && !_outputFromSourcePreview
            && (ReferenceEquals(row, output) || ReferenceEquals(row, _outputFormatSource));

    // FrmMain RemoveWorshipListSong: when the row on output is removed, the newly selected row is copied to
    // output (and shown at once while the show is running). An emptied list leaves the output as it is.
    private void CopySelectionToOutputAfterRemoval()
    {
        if (SelectedItem is null || !CanCopyPreviewToOutput()) return;
        var removal = StatusText;
        CopyPreviewToOutput();
        if (_session.Current.State != LiveState.Active) StatusText = $"{removal} · {StatusText}";
    }

    // 방금 비운 예배 순서를 담아 두는 복구용 스냅샷("휴지통"). "되돌리기"로 한 번 복구할 수 있다.
    // 레거시 Empty→Trash 폴더 이동의 WPF 대응 — 실제 폴더 대신 세션 내 1단계 실행취소.
    private readonly List<LiveQueueItem> _clearedWorshipBackup = [];

    // 예배 순서 전체 비우기(레거시 Empty Worship List). 비우기 전에 현재 목록을 스냅샷으로 보관해
    // "되돌리기"로 복구할 수 있게 한다(실수로 다 지워도 한 번은 되살릴 수 있음).
    internal void ArchiveAndClearCurrentWorshipList()
    {
        if (RefuseListEdit()) return;
        if (Queue.Count == 0 || string.IsNullOrWhiteSpace(CurrentWorshipListName)) return;
        // The list that goes to Trash is the one on screen, with its unsaved edits.
        if (!SaveCurrentWorshipListNow()) return;
        try
        {
            _worshipLists.MoveToTrash(CurrentWorshipListName);
            _worshipLists.ExpectAtNextSave(CurrentWorshipListName, replace: false); // (the emptied list keeps its name)
            ClearWorshipList();
            HasPendingWorshipListSave = false; // the list file is in Trash; do not write an empty one back on close
            RefreshSavedWorshipListNames();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = UiText.Format("MainViewModel", "MoveListToTrashFailed", ex.Message);
        }
    }

    private void ClearWorshipList()
    {
        if (RefuseListEdit()) return;
        if (Queue.Count == 0)
        {
            return;
        }

        // 복구용 스냅샷 보관(직전 비우기 1회만 복구 가능 — 새로 비우면 이전 스냅샷은 대체된다).
        _clearedWorshipBackup.Clear();
        _clearedWorshipBackup.AddRange(Queue);

        var count = Queue.Count;
        Queue.Clear();
        SelectedItem = null;
        EndShowIfQueueEmpty();
        SetLiveItemId(null); // 큐가 비었으니 라이브 추적 정리(큐에 없는 고아 Id 로 슬라이드 가드가 오판하지 않도록)
        StatusText = UiText.Format("MainViewModel", "ListCleared", count);
        NotifyCommandStates();
    }

    // FrmMain.UpdateOutputCurItemNo: a running show ends when the worship list becomes empty.
    private void EndShowIfQueueEmpty()
    {
        if (Queue.Count == 0 && IsShowRunning) _ = EndShowAsync();
    }

    private bool _listLoadedDuringShow;

    // Another worship list was loaded: the output panel takes the new list's row of its item (its lyrics and format, at
    // the slide or page shown), or empties when the new list does not have it, so a start from the output panel cannot
    // send a row of the old list. A running show keeps its item; this is done when it ends. (An emptied list leaves
    // the output panel as it is, as FrmMain does.)
    private void FollowOutputRowIntoLoadedList()
    {
        if (IsShowRunning) { _listLoadedDuringShow = true; return; }
        _listLoadedDuringShow = false;
        // An empty list leaves the output panel as it is (as emptying the list does); its item is no row of that list.
        if (Queue.Count == 0) _outputFromOrder = false;
        if (Queue.Count == 0 || OutputItem is not { } output || _outputFromSourcePreview || output.Id == LiveItemKinds.NoticeLiveId) return;
        if (Queue.FirstOrDefault(row => row.Id == output.Id) is { } row)
        {
            // The new row may have fewer pages: the kept page stays within it. A deck keeps the slide its panel shows
            // (live turns move the panel, not the item); a row of the same id naming another deck file is drawn instead
            // of the old one, at that slide clamped to its own count (SettleKeptOutputPanelAsync; EndShowAsync settles
            // after it).
            var prepared = PrepareLiveItemForOutput(row);
            int pages = BuildLyricsPageModel(prepared).Count;
            int slide = IsPowerPointItem(row) && OutputPowerPoint.SlideNumber > 0 ? OutputPowerPoint.SlideNumber : output.SlideNumber;
            bool otherDeck = IsPowerPointItem(row) && OutputPowerPoint.LoadedContentPath is { } shown
                && !string.Equals(shown, row.ContentPath, StringComparison.OrdinalIgnoreCase);
            if (otherDeck) OutputPowerPoint.Clear();
            _outputFormatSource = row;
            _outputFromOrder = true;
            OutputItem = prepared with
            {
                SlideNumber = slide,
                LyricsPageIndex = Math.Clamp(output.LyricsPageIndex, 0, Math.Max(0, pages - 1)),
            };
            if (otherDeck && !_endingShow) _ = SettleKeptOutputPanelAsync();
            return;
        }
        OutputItem = null;
        OutputPowerPoint.Clear();
    }

    // 방금 비운 예배 순서를 복구(되돌리기). 스냅샷이 있을 때만 동작하고, 복구 후 스냅샷은 비운다(중복 복구 방지).
    private void RestoreClearedWorshipList()
    {
        if (RefuseListEdit()) return;
        if (_clearedWorshipBackup.Count == 0)
        {
            return;
        }

        // 방어적: 스냅샷은 비우기 직후(큐가 빈 상태)에만 존재하지만, 혹시 큐에 항목이 있어도
        // 중복이 쌓이지 않도록 먼저 비우고 복구한다(append 가 아니라 replace 의미를 보장).
        Queue.Clear();
        foreach (var item in _clearedWorshipBackup)
        {
            Queue.Add(item);
        }

        var count = _clearedWorshipBackup.Count;
        _clearedWorshipBackup.Clear();
        SelectedItem = Queue.FirstOrDefault();
        StatusText = UiText.Format("MainViewModel", "ListRestored", count);
        NotifyCommandStates();
    }

    /// <summary>PowerPoint 파일을 예배 순서(큐)에 추가(선택 시 썸네일 렌더 디스패치).</summary>
    public LiveQueueItem? AddPowerPoint(string filePath) => AddExternalFileItem(filePath, LiveItemKinds.PowerPoint, UiText.Get("MainViewModel", "PowerPointFileLabel"));

    /// <summary>미디어 파일을 예배 순서(큐)에 추가(선택 시 미디어 Load 디스패치).</summary>
    public LiveQueueItem? AddMedia(string filePath) => AddExternalFileItem(filePath, LiveItemKinds.Media, UiText.Get("MainViewModel", "MediaFileLabel"));

    /// <summary>
    /// 탐색기 등에서 끌어다 놓은 외부 파일 여러 개를 확장자에 맞춰 예배 순서의 <b>드롭 위치</b>에 추가한다(레거시 외부 파일 드래그).
    /// <paramref name="targetItem"/> 앞에 끼우고(성경/곡 드래그와 동일), 빈 공간(타깃 없음)에 떨어뜨리면 맨 끝에 붙인다.
    /// 여러 파일은 순서를 유지한 채 한 묶음으로 연속 삽입한다. PowerPoint·미디어만 추가하고 모르는 확장자는 건너뛴다(개수 안내).
    /// 추가된 항목 수를 돌려준다. 파일 종류 판별은 순수 <see cref="ExternalFileClassifier"/>, 위치는 참조-안전한 <see cref="IndexOfReference"/>.
    /// </summary>
    public int AddExternalFilesRelativeTo(IReadOnlyList<string> paths, LiveQueueItem? targetItem)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (RefuseListEdit()) return 0;

        // 떨어뜨린 항목(타깃) 앞에 삽입할 위치. 타깃이 없거나 큐에 없으면 맨 끝.
        var targetIndex = targetItem is null ? -1 : IndexOfReference(targetItem);
        var insertIndex = targetIndex >= 0 ? targetIndex : Queue.Count;

        var added = 0;
        var skipped = 0;
        LiveQueueItem? firstAdded = null;
        foreach (var path in paths)
        {
            if (IsLegacyWorshipListFile(path))
            {
                string xml;
                try
                {
                    xml = File.ReadAllText(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped++;
                    continue;
                }

                var legacyItems = EswWorshipListParser.Parse(xml);
                if (legacyItems.Count == 0)
                {
                    skipped++;
                    continue;
                }

                foreach (var importedItem in legacyItems.Select(BuildEswQueueItem))
                {
                    Queue.Insert(insertIndex++, importedItem);
                    firstAdded ??= importedItem;
                    added++;
                }

                continue;
            }

            var kind = QueueKindOfFile(path);
            if (kind is null)
            {
                skipped++; // 지원하지 않는 확장자 — 추가하지 않음.
                continue;
            }

            var item = CreateExternalFileItem(path, kind);
            Queue.Insert(insertIndex++, item); // 순서 유지: 다음 파일은 방금 넣은 것 뒤에(타깃 앞에서 묶음 유지).
            firstAdded ??= item;
            added++;
        }

        if (firstAdded is not null)
        {
            SelectedItem = firstAdded; // 묶음의 첫 항목 선택(곡/성경 드래그와 같은 결).
        }

        StatusText = skipped > 0
            ? UiText.Format("MainViewModel", "ExternalFilesAddedSkipped", added, skipped)
            : UiText.Format("MainViewModel", "ExternalFilesAdded", added);
        NotifyCommandStates();
        return added;
    }

    /// <summary>Whether <see cref="AddExternalFilesRelativeTo"/> takes this file (a list file is not opened here).</summary>
    internal bool CanAddExternalFile(string path) => IsLegacyWorshipListFile(path) || QueueKindOfFile(path) is not null;

    private string? QueueKindOfFile(string path) => ExternalFileClassifier.Classify(path, _settings.Current.General.WorkingFolder) switch
    {
        ExternalFileKind.PowerPoint => LiveItemKinds.PowerPoint,
        ExternalFileKind.Media => LiveItemKinds.Media,
        _ => null,
    };

    /// <summary>
    /// 외부 파일들을 현재 선택 뒤에 추가한다(드롭 위치 없는 경로 — 끝이 아니라 선택 뒤). 다중 파일 메뉴 추가 등에 쓸 수 있다.
    /// 선택은 묶음의 <b>첫</b> 항목에 둔다(AddExternalFilesRelativeTo 와 동일 — 드롭 경로와 결을 맞춤).
    /// </summary>
    public int AddExternalFiles(IReadOnlyList<string> paths)
        => AddExternalFilesRelativeTo(paths, NextAfterSelectedOrNull()); // NextAfterSelectedOrNull 이 선택 없음(null)도 처리.

    // 현재 선택 "다음" 항목을 돌려준다 — 외부 파일을 선택 바로 뒤에 끼우려고 그 다음 항목을 타깃(앞에 삽입)으로 쓴다.
    // 선택이 마지막이면 다음이 없어 null → 맨 끝에 붙는다(=선택 뒤). 선택 없으면 호출 측에서 null 을 넘겨 끝에 붙는다.
    private LiveQueueItem? NextAfterSelectedOrNull()
    {
        if (SelectedItem is null)
        {
            return null;
        }

        var index = IndexOfReference(SelectedItem);
        return index >= 0 && index + 1 < Queue.Count ? Queue[index + 1] : null;
    }

    // 외부 파일 한 개를 큐 항목(LiveQueueItem)으로 만든다(삽입은 안 함). Id="kind:경로", 제목=확장자 뺀 파일명, ContentPath=경로.
    private static LiveQueueItem CreateExternalFileItem(string filePath, string kind)
    {
        var title = Path.GetFileNameWithoutExtension(filePath);
        return new LiveQueueItem($"{kind.ToLowerInvariant()}:{filePath}", title, kind) { ContentPath = filePath };
    }

    private LiveQueueItem? AddExternalFileItem(string filePath, string kind, string label)
    {
        if (RefuseListEdit()) return null;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            StatusText = UiText.Format("MainViewModel", "NoFileSelected", label);
            NotifyCommandStates();
            return null;
        }

        var item = CreateExternalFileItem(filePath, kind);
        var selectedIndex = SelectedItem is null ? -1 : Queue.IndexOf(SelectedItem);
        var insertIndex = selectedIndex >= 0 ? selectedIndex + 1 : Queue.Count;
        Queue.Insert(insertIndex, item);
        SelectedItem = item;
        StatusText = UiText.Format("MainViewModel", "FileItemAdded", label, item.Title);
        NotifyCommandStates();
        return item;
    }

    /// <summary>저장된 예배 순서(워십 리스트) 이름 목록(레거시 FrmManageItemLists 대응 — G2).</summary>
    public IReadOnlyList<string> GetSavedWorshipLists() => _worshipLists.ListNames();

    /// <summary>
    /// 세션 콤보 목록(SavedWorshipListNames)을 저장된 예배 순서 이름으로 새로 채운다. 콤보를 열 때(View) 호출해 항상 최신 목록을 보여 준다.
    /// 현재 고른 이름이 목록에서 사라졌으면 선택을 비운다(없어진 목록 적재 시도 방지).
    /// </summary>
    public void RefreshSavedWorshipListNames()
    {
        // 새로고침 전에 현재 선택을 기억한다 — 콤보의 ItemsSource 를 Clear 하면 WPF Selector 가
        // "선택 항목이 사라졌다"며 SelectedItem 을 null 로 풀어 버리기 때문(TwoWay 라 VM 선택도 함께 풀림).
        var previousSelection = SelectedSavedWorshipList;
        var savedCurrentSession = _settings.Get(AxicultusSettingKeys.CurrentWorshipListName);

        SavedWorshipListNames.Clear();
        foreach (var name in _worshipLists.ListNames())
        {
            SavedWorshipListNames.Add(name);
        }

        // 선택했던 이름이 여전히 있으면 되살리고(새로고침으로 선택이 사라지지 않게), 없으면 첫 저장 목록을 고른다.
        // FrmMain 시작 화면처럼 SessionList 에 기본 목록이 잡혀 있어야 곧바로 불러오기/자동 초기 로드가 가능하다.
        SelectedSavedWorshipList =
            previousSelection is not null && SavedWorshipListNames.Contains(previousSelection)
                ? previousSelection
                : !string.IsNullOrWhiteSpace(savedCurrentSession) && SavedWorshipListNames.Contains(savedCurrentSession)
                    ? savedCurrentSession
                    : SavedWorshipListNames.FirstOrDefault();
    }

    /// <summary>
    /// 시작 직후 큐가 비어 있으면 SessionList 의 기본 선택 목록을 한 번 불러온다(FrmMain 시작 화면의 예배 순서 표시 대응).
    /// 이미 큐가 있으면 운영자가 만든 현재 순서를 보존한다.
    /// </summary>
    public async Task<bool> LoadInitialSelectedWorshipListIfQueueEmptyAsync()
    {
        if (Queue.Count > 0 || string.IsNullOrWhiteSpace(SelectedSavedWorshipList))
        {
            return false;
        }

        var name = SelectedSavedWorshipList;
        _openingAtStart = true;
        try { await LoadWorshipListAsync(name).ConfigureAwait(true); }
        finally { _openingAtStart = false; }
        return true;
    }

    private bool _openingAtStart; // by the program itself: the list's name is no choice of the operator's

    // 세션 콤보에서 고른 예배 순서를 명시적으로 적재한다(콤보 선택만으로는 적재 안 함 — "불러오기" 버튼이 호출).
    private async Task LoadSelectedWorshipListAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedSavedWorshipList))
        {
            return;
        }

        await LoadWorshipListAsync(SelectedSavedWorshipList).ConfigureAwait(true);
    }

    // 콤보 선택이 바뀌면 "불러오기" 버튼의 활성 상태를 갱신한다(고른 게 있어야 활성).
    partial void OnSelectedSavedWorshipListChanged(string? value)
        => LoadSelectedWorshipListCommand.NotifyCanExecuteChanged();

    /// <summary>현재 예배 순서(큐)를 이름으로 저장한다.</summary>
    // Rows of an order that has no name yet are in no file: their first save is let through, or closing would lose them
    // (they were added while the licence was still being checked). Under a new name only: a list that exists is not replaced.
    // mayReplace: asked, with its name, before another list that has this name is replaced; without it none is. The open list
    // under its own name is no other one.
    public Task SaveWorshipListAsync(string name, Func<string, bool>? mayReplace = null)
    {
        bool firstSave = !ListEditsAllowed && HasUnnamedWorshipListChanges;
        if (!firstSave && RefuseListEdit()) return Task.CompletedTask;
        if (string.IsNullOrWhiteSpace(name)) return SaveWorshipListCoreAsync(name);
        if (string.Equals(name.Trim(), CurrentWorshipListName, StringComparison.OrdinalIgnoreCase)) return SaveWorshipListCoreAsync(CurrentWorshipListName);

        if (_worshipLists.SavedName(name) is not { } taken)
        {
            _worshipLists.ExpectAtNextSave(name, replace: false);
            return SaveWorshipListCoreAsync(name);
        }
        if (firstSave) RefuseTakenListName();
        else if (mayReplace is null) StatusText = UiText.Format("MainViewModel", "NameExists", taken);
        else
        {
            _worshipLists.ExpectAtNextSave(taken, replace: true); // (the list the question is about)
            if (mayReplace(taken) && !RefuseListEdit()) return SaveWorshipListCoreAsync(taken, replaces: true); // (the licence may have answered meanwhile)
        }
        return Task.CompletedTask;
    }

    // Save to the list that owns the queue, even when the combo already points to the next list.
    internal async Task<bool> SavePendingWorshipListChangesAsync()
    {
        while (HasPendingWorshipListSave)
        {
            if (!await SaveWorshipListCoreAsync(CurrentWorshipListName, pendingChangesOnly: true)) return false;
        }
        return true;
    }

    private async Task<bool> SaveWorshipListCoreAsync(string name, bool pendingChangesOnly = false, bool replaces = false)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            StatusText = UiText.Get("MainViewModel", "EnterListNameToSave");
            return false;
        }

        name = name.Trim();
        var owner = CurrentWorshipListName;
        await _worshipListSaveGate.WaitAsync();
        try
        {
            if (owner != CurrentWorshipListName || (pendingChangesOnly && !HasPendingWorshipListSave))
            {
                // The open list went elsewhere while the question was open (its copy, another list): the Yes was for its rows.
                if (replaces) StatusText = $"{StatusText} {UiText.Format("MainViewModel", "ListNotReplaced", name)}".TrimStart();
                return true;
            }
            var revision = _queueRevision;
            var notes = CurrentSessionNotes;
            var write = WriteWorshipListAsync(name, notes, replaces);
            _worshipListWrite = write;
            var savedAs = await write.ConfigureAwait(true);
            if (owner != CurrentWorshipListName) return true;
            // The notes as they are now: they may have been edited while the file was written.
            if (savedAs != name) TakeWorshipListCopy(name, savedAs, CurrentSessionNotes);
            else if (!pendingChangesOnly)
            {
                RecordRecentWorshipList(name, CurrentSessionNotes);
                RefreshSavedWorshipListNames();
            }
            if (revision == _queueRevision)
            {
                HasPendingWorshipListSave = false;
                WorshipListHasUnsavedChanges = false;
            }
            // The save that follows every edit must not replace the status line of the edit itself.
            if (!pendingChangesOnly && savedAs == name) StatusText = UiText.Format("MainViewModel", "ListSaved", name, Queue.Count);
            return true;
        }
        catch (ArgumentException)
        {
            StatusText = UiText.Get("MainViewModel", "ListNameInvalid");
        }
        catch (ServiceListChangedException) when (replaces)
        {
            StatusText = UiText.Format("MainViewModel", "ListChangedMeanwhile", name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // async void 핸들러로 새지 않도록 IO 실패를 status 로 변환(앱 크래시 방지).
            StatusText = UiText.Format("MainViewModel", "ListSaveFailed", ex.Message);
        }
        finally { _worshipListSaveGate.Release(); }
        return false;
    }

    // Writes the list on screen under the name and returns the name it was written under. The list file is shared
    // with Axicultuss: when it changed there after it was read here, it is not written over. This list goes to a
    // copy beside it ("name (WPF)") instead, so neither version is lost. replaces: another list's file, whose format goes with it; changed
    // since the operator was asked, it stays and nothing is written.
    private async Task<string> WriteWorshipListAsync(string name, string notes, bool replaces = false)
    {
        var rows = Queue.ToArray();
        // FrmMain writes its list format into every list; a new list (and a copy) takes the current one.
        var current = GetSessionFormat();
        var format = replaces || _sessionTemplateFormat is not null || !_worshipLists.ListNames().Contains(name, StringComparer.OrdinalIgnoreCase) ? current : null;
        // No UI work after the awaits: SaveCurrentWorshipListNow waits for this on the UI thread.
        try
        {
            await _worshipLists.SaveSessionAsync(name, rows, format, notes).ConfigureAwait(false);
            return name;
        }
        catch (ServiceListChangedException) when (!replaces)
        {
            var names = _worshipLists.ListNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var copy = WorshipListStore.FreeCopyName(name, names.Contains);
            _worshipLists.ExpectAtNextSave(copy, replace: false); // (a list of that name may have been open here before)
            await _worshipLists.SaveSessionAsync(copy, rows, current, notes).ConfigureAwait(false);
            return copy;
        }
    }

    private void TakeWorshipListCopy(string name, string copy, string notes)
    {
        RecordRecentWorshipList(copy, notes);
        RefreshSavedWorshipListNames();
        StatusText = UiText.Format("MainViewModel", "ListChangedElsewhereSavedAsCopy", name, copy);
    }

    // Clear, Delete and Restore act on the list file at once, so the list on screen must be in the file first:
    // FrmMain has saved it after every change. Waits for a save that is being written (its file write needs no UI
    // thread) and then writes what is on screen. False, with the reason in the status line, when it cannot.
    private bool SaveCurrentWorshipListNow(bool pendingChangesOnly = true)
    {
        var name = CurrentWorshipListName;
        if (string.IsNullOrWhiteSpace(name) || (pendingChangesOnly && !HasPendingWorshipListSave)) return true;
        try
        {
            try { _worshipListWrite?.GetAwaiter().GetResult(); }
            catch (Exception) { /* the save that started it reports its own failure */ }
            var notes = CurrentSessionNotes;
            var savedAs = WriteWorshipListAsync(name, notes).GetAwaiter().GetResult();
            HasPendingWorshipListSave = false;
            WorshipListHasUnsavedChanges = false;
            if (savedAs == name) return true;
            // The list changed in Axicultuss: the rows on screen went to a copy, which is now the open list. Clear,
            // Delete or Restore of the name the operator chose would act on Axicultuss's version, so it stops here.
            TakeWorshipListCopy(name, savedAs, notes);
            return false;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            StatusText = UiText.Format("MainViewModel", "ListSaveFailed", ex.Message);
            return false;
        }
    }

    /// <summary>
    /// 빠른 저장(Ctrl+S) — 현재 세션 이름(CurrentWorshipListName)으로 곧바로 덮어 저장한다(미저장 변경 표시와 짝).
    /// 한 번도 저장·불러온 적이 없어 이름이 없으면 저장하지 않고 안내만 한다(이름은 "순서" 관리 창에서 정한다).
    /// </summary>
    public async Task QuickSaveWorshipListAsync()
    {
        if (string.IsNullOrWhiteSpace(CurrentWorshipListName))
        {
            StatusText = UiText.Get("MainViewModel", "NoSessionNameToSave");
            return;
        }

        await SaveWorshipListAsync(CurrentWorshipListName).ConfigureAwait(true);
    }

    /// <summary>저장된 예배 순서를 불러와 현재 큐를 교체한다.</summary>
    public async Task LoadWorshipListAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            if (!await SavePendingWorshipListChangesAsync()) return;
            if (await TryLoadLegacyWorshipListAsync(name.Trim()).ConfigureAwait(true))
            {
                return;
            }

            // A renamed or deleted list can still be in the recent menu; FrmMain keeps the current list in that case.
            if (!_worshipLists.ListNames().Contains(name.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                StatusText = UiText.Format("MainViewModel", "ListNotFound", name.Trim());
                return;
            }

            IReadOnlyList<LiveQueueItem> items;
            string? format;
            long revision;
            do
            {
                // An edit made while the file was read belongs to the list on screen: it is saved there, and the
                // file is read again in case that list is the one being opened.
                revision = _queueRevision;
                (items, format) = await _worshipLists.LoadSessionAsync(name.Trim()).ConfigureAwait(true);
                items = RefreshTextFromFiles(await RefreshSongsFromDatabaseAsync(items).ConfigureAwait(true));
                if (!await SavePendingWorshipListChangesAsync()) return;
            }
            while (revision != _queueRevision);

            LoadQueue(items.Select(RestoreBibleLayout), format);
            RecordRecentWorshipList(name.Trim());
            StatusText = UiText.Format("MainViewModel", "ListLoaded", name.Trim(), items.Count) + SongDatabaseErrorSuffix() + SongsKeptFromListSuffix();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException || IsSongDatabaseError(ex))
        {
            StatusText = UiText.Format("MainViewModel", "ListLoadFailed", ex.Message);
        }
    }

    /// <summary>Reads a Word row's text (FrmMain GetOfficeDocContents). Set by tests; Word itself is never started at list load.</summary>
    internal IDocumentTextExtractor DocumentTextExtractor { get; set; } = new OfficeDocumentTextExtractor();

    private readonly Dictionary<string, (DateTime Written, Task<string> Text)> _wordTexts = new(StringComparer.OrdinalIgnoreCase);

    // A Word row of a worship list holds only its title until it is previewed or sent: then its document is read
    // once, off the UI thread, and the row takes the text (and pages like any text row). A document saved since (Word is
    // its editor) is read again, as FrmMain reads it at every selection. Returns the row as it is now.
    private async Task<LiveQueueItem?> LoadWordTextAsync(LiveQueueItem? item)
    {
        if (item is null || !string.Equals(ResolveLegacyTypeCode(item), "W", StringComparison.OrdinalIgnoreCase)
            || item.ContentPath is not { Length: > 0 } path
            || Path.GetExtension(path).ToLowerInvariant() is not (".doc" or ".docx")
            || !File.Exists(path)) return item;
        bool known = _wordTexts.TryGetValue(path, out var read);
        if (!known && !(string.IsNullOrWhiteSpace(item.Lyrics) || item.Lyrics == item.Title || item.Lyrics.Trim() == path.Trim())) return item;
        var (before, written) = (read, File.GetLastWriteTimeUtc(path));
        bool first = !known || read.Written != written;
        if (first)
        {
            StatusText = UiText.Get("MainWindow", "ReadingWordDocument");
            var extractor = DocumentTextExtractor;
            _wordTexts[path] = read = (written, Task.Run(() =>
            {
                try { return extractor.ExtractText(path) ?? ""; }
                catch (Exception ex) when (ex is not OutOfMemoryException) { return ""; }
            }));
        }
        string text = await read.Text.ConfigureAwait(true);
        if (text.Length > 0 && text == item.Lyrics)
        {
            if (first) StatusText = string.Empty;
            return item;
        }
        int index = Queue.IndexOf(item);
        // Another caller waiting on the same read has already put the text in the row.
        if (index < 0) return Queue.FirstOrDefault(row => row.Id == item.Id) ?? item;
        if (string.IsNullOrWhiteSpace(text))
        {
            if (first) StatusText = UiText.Get("MainViewModel", "WordReadFailed");
            if (first && known) _wordTexts[path] = before; // (still open in Word: the next selection tries again)
            return item;
        }
        var loaded = item with { Lyrics = text };
        bool selected = ReferenceEquals(SelectedItem, item);
        // Reading the document is not an edit of the list: nothing is marked to be saved.
        bool unsaved = WorshipListHasUnsavedChanges, replacing = _replacingQueue;
        _replacingQueue = true;
        try { Queue[index] = loaded; }
        finally { _replacingQueue = replacing; WorshipListHasUnsavedChanges = unsaved; }
        if (selected) SelectedItem = loaded;
        StatusText = string.Empty;
        return loaded;
    }

    // A text or info-screen row reads its file each time the list opens, as FrmMain does (LoadTextFile,
    // LoadInfoFile); the saved copy stays when the file is gone or unreadable.
    private static IReadOnlyList<LiveQueueItem> RefreshTextFromFiles(IReadOnlyList<LiveQueueItem> items)
        => [.. items.Select(AsItsFileIs)];

    // The row with the words and the look its file has now, both from one read. An older build kept the file's path as the
    // words of a row whose file has none or is gone: that is no text for the audience.
    // An info screen row without a look of its own shows the one of its .esi file. A list of a build before a120's review
    // holds a copy of the file's look: while the copy is still the file's, the row follows the file; else it stays.
    private static LiveQueueItem AsItsFileIs(LiveQueueItem row)
    {
        if (!LiveItemKindMatcher.IsNotice(row.Kind) || string.IsNullOrWhiteSpace(row.ContentPath)) return row;
        var file = ReadNoticeFile(row.ContentPath);
        var named = row.Lyrics?.Trim() is { } words && (words.Equals(row.ContentPath.Trim(), StringComparison.OrdinalIgnoreCase)
            || words.Equals(Path.GetFileName(row.ContentPath.Trim()), StringComparison.OrdinalIgnoreCase));
        var text = file.Text ?? (named ? "" : row.Lyrics);
        if (text != row.Lyrics) row = row with { Lyrics = text };
        return file.HasLook ? row with { FormatData = FollowedLook(row, file.Look), FileFormatData = file.Look } : row;
    }

    // The row's look when its file has this one.
    private static string? FollowedLook(LiveQueueItem row, string? fileLook)
        => string.IsNullOrWhiteSpace(row.FormatData) || row.FormatData == row.FileFormatData ? fileLook : row.FormatData;

    // The text of a .txt file or of a legacy .esi info screen (null for any other file or when it cannot be read) with the
    // look of an info screen, both from one read. A whole info screen without words has the text "": the row follows that
    // too. One that is empty or half written says nothing (InfoScreenStore.ReadLegacyFile).
    private static (string? Text, bool HasLook, string? Look) ReadNoticeFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return default;
        return InfoScreenStore.ReadLegacyFile(path) is { } screen ? (screen.Text ?? "", true, screen.LegacyFormatData) : (TryReadTextFile(path), false, null);
    }

    // A saved list carries a copy of every song, but FrmMain reads the song from the database each time it
    // loads a list, so a lyric corrected in the library must reach lists saved before the correction. The
    // item keeps its own formatting, and the saved copy stays when the song or the database is gone.
    private async Task<IReadOnlyList<LiveQueueItem>> RefreshSongsFromDatabaseAsync(IReadOnlyList<LiveQueueItem> items)
    {
        _songDatabaseError = null;
        _songsKeptFromList = 0;
        var databasePath = ResolveSongDetailDatabasePath();
        if (string.IsNullOrWhiteSpace(databasePath)) return items;

        var details = new Dictionary<int, Data.SongDetail?>();
        var refreshed = new List<LiveQueueItem>(items.Count);
        foreach (var item in items)
        {
            if (_songDatabaseError is not null || !LiveItemKindMatcher.IsSong(item.Kind) || !TryGetSongDatabaseId(item, out var songId))
            {
                refreshed.Add(item);
                continue;
            }

            if (!details.TryGetValue(songId, out var detail))
            {
                details[songId] = detail = await ReadSongDetailOrNullAsync(databasePath, songId).ConfigureAwait(true);
            }

            // FolderNo 0 is the deleted-songs folder: such a song is gone for the operator.
            // The lists live in one profile folder whatever the working folder or database is, so the id alone
            // does not say it is the same song: the title or the lyrics must still match, or the row has no
            // lyrics of its own. Otherwise the saved copy stays and the status line says so.
            if (detail is { FolderNo: > 0 } && !string.IsNullOrWhiteSpace(item.Lyrics)
                && !string.Equals(item.Title.Trim(), detail.Title.Trim(), StringComparison.OrdinalIgnoreCase)
                && !string.Equals(item.Lyrics, detail.Lyrics, StringComparison.Ordinal))
            {
                _songsKeptFromList++;
                detail = null;
            }

            refreshed.Add(detail is not { FolderNo: > 0 } ? item : item with
            {
                Title = detail.Title,
                Lyrics = detail.Lyrics,
                Notations = detail.Notations,
                Sequence = string.IsNullOrWhiteSpace(detail.Sequence) ? null : detail.Sequence,
                Capo = detail.Capo,
                SongNumber = detail.SongNumber,
                Copyright = detail.Copyright,
                LicenceAdmin1 = detail.LicenceAdmin1,
                LicenceAdmin2 = detail.LicenceAdmin2,
                BookReference = detail.BookReference,
                UserReference = detail.UserReference,
            });
        }

        return refreshed;
    }

    // Set by ReadSongDetailOrNullAsync; an operation clears it first and reports it with its own result.
    private string? _songDatabaseError;

    // Rows whose song id now belongs to another song in the database (RefreshSongsFromDatabaseAsync).
    private int _songsKeptFromList;

    private string SongDatabaseErrorSuffix() => _songDatabaseError is not null ? $" — {_songDatabaseError}" : "";

    private string SongsKeptFromListSuffix() => _songDatabaseError is null && _songsKeptFromList > 0
        ? UiText.Format("MainViewModel", "SongsKeptFromList", _songsKeptFromList) : "";

    // The song database can be locked, replaced or on a share that dropped. A failed read is reported and
    // treated as "no detail": no UI handler crashes and the caller keeps what it already has.
    private async Task<Data.SongDetail?> ReadSongDetailOrNullAsync(string databasePath, int songId)
    {
        try
        {
            return await _songDetail.GetSongDetailAsync(databasePath, songId).ConfigureAwait(true);
        }
        catch (Exception ex) when (IsSongDatabaseError(ex))
        {
            _songDatabaseError = UiText.Format("MainViewModel", "SongDatabaseUnreadable", ex.Message);
            StatusText = _songDatabaseError;
            return null;
        }
    }

    internal static bool IsSongDatabaseError(Exception ex)
        => ex is InvalidOperationException or System.Data.Common.DbException or IOException or UnauthorizedAccessException;

    /// <summary>
    /// 저장된 예배 순서를 현재 큐 "뒤에 이어 붙인다"(불러오기=대체, 병합=추가, 레거시 .esw 병합).
    /// 현재 진행 중인 순서를 지우지 않고 다른 순서의 항목을 합칠 때 쓴다. 빈 큐에 병합하면 불러오기와 같은 효과(첫 항목 선택).
    /// 세션 이름(CurrentWorshipListName)은 바꾸지 않는다 — 결과는 두 순서의 조합이라 어느 한쪽 이름이 아니기 때문.
    /// </summary>
    public async Task MergeWorshipListAsync(string name)
    {
        if (RefuseListEdit()) return;
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            if (await TryMergeLegacyWorshipListAsync(name.Trim()).ConfigureAwait(true))
            {
                return;
            }

            var items = await _worshipLists.LoadAsync(name.Trim()).ConfigureAwait(true);
            items = RefreshTextFromFiles(await RefreshSongsFromDatabaseAsync(items).ConfigureAwait(true));
            var wasEmpty = Queue.Count == 0;
            foreach (var item in items)
            {
                Queue.Add(RestoreBibleLayout(item));
            }

            // 빈 큐에 병합했으면 불러오기처럼 첫 항목을 선택해 둔다(비어 있지 않았으면 현재 선택 유지).
            if (wasEmpty)
            {
                SelectedItem = Queue.FirstOrDefault();
            }

            StatusText = UiText.Format("MainViewModel", "ListMerged", name.Trim(), items.Count, Queue.Count) + SongDatabaseErrorSuffix() + SongsKeptFromListSuffix();
            RefreshPowerPointLimitState(updateStatus: false);
            NotifyCommandStates();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException || IsSongDatabaseError(ex))
        {
            StatusText = UiText.Format("MainViewModel", "ListMergeFailed", ex.Message);
        }
    }

    /// <summary>The folder both apps keep session templates in (Axicultuss Gf.Paths.WorshipTemplatesDir).</summary>
    public string SessionTemplatesDirectory() =>
        Path.Combine(_settings.Current.General.WorkingFolder, "Admin", "Templates", "WorshipListsTemplates");

    /// <summary>
    /// FrmManageItemLists.SaveTemplateBtn_Click: the look of a saved list becomes a session template. Axicultuss copies
    /// the list file whole; here only its format is written, in the XML form the template loaders of both apps read.
    /// False when the list cannot be read or the file cannot be written (the reason is the status text).
    /// </summary>
    public async Task<bool> SaveWorshipListAsTemplateAsync(string name, string filePath)
    {
        try
        {
            // FrmManageItemLists.SaveTemplateBtn_Click: a list that is gone makes no template.
            if (await ReadListToCopyAsync(name).ConfigureAwait(true) is not { } list) return false;
            // The look of the open list is the one on screen, as the menu's "Save session template" saves it: the list
            // file gets it only with the next save of the list.
            var format = string.Equals(name, CurrentWorshipListName, StringComparison.OrdinalIgnoreCase) ? GetSessionFormat() : list.Format;
            // A template without a format cannot be loaded (IndividualFormatTemplateFile.LoadFormatData).
            if (string.IsNullOrWhiteSpace(format))
            {
                StatusText = UiText.Format("MainViewModel", "ListHasNoFormat", name);
                return false;
            }

            IndividualFormatTemplateFile.SaveFormatData(filePath, format);
            StatusText = UiText.Format("MainWindow", "SessionTemplateSaved", Path.GetFileName(filePath));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            StatusText = ex.Message;
            return false;
        }
    }

    // A saved list read to copy it; null, with the reason in the status text, when there is nothing to copy. The open
    // list is copied as it is on screen: an edit whose save is still on its way goes to the file first.
    private async Task<(IReadOnlyList<LiveQueueItem> Items, string? Format)?> ReadListToCopyAsync(string name)
    {
        if (string.Equals(name, CurrentWorshipListName, StringComparison.OrdinalIgnoreCase))
        {
            if (!await SavePendingWorshipListChangesAsync().ConfigureAwait(true)) return null;
            // Another program had changed the file: the list on screen was saved as a copy under another name, and
            // the status text says so. The file under this name is the other program's list, not the one chosen.
            if (!string.Equals(name, CurrentWorshipListName, StringComparison.OrdinalIgnoreCase)) return null;
        }

        var list = await _worshipLists.ReadSessionAsync(name).ConfigureAwait(true);
        if (list is null) StatusText = UiText.Format("MainViewModel", "ListNotFound", name);
        return list;
    }

    /// <summary>
    /// FrmManageItemLists.SaveToBtn_Click: a saved list becomes a praise book. Axicultuss copies the list file whole; a
    /// praise book here holds songs only, so the list's songs go into the book in the list's order, with the title and
    /// the number the database has now: a song the database does not have now (deleted, or another song under the id)
    /// gets no entry, and nothing is saved while the database cannot be read. False when nothing was saved (the reason
    /// is the status text).
    /// </summary>
    public async Task<bool> SaveWorshipListAsPraiseBookAsync(string name, string bookName, IPraiseBookStore books)
    {
        ArgumentNullException.ThrowIfNull(books);
        try
        {
            if (await ReadListToCopyAsync(name).ConfigureAwait(true) is not { } list) return false;
            var items = await RefreshSongsFromDatabaseAsync(list.Items).ConfigureAwait(true);
            if (_songDatabaseError is not null)
            {
                StatusText = _songDatabaseError;
                return false;
            }

            var songs = new List<PraiseBookIndexEntry>();
            var leftOut = 0;
            for (var i = 0; i < items.Count; i++)
            {
                if (!LiveItemKindMatcher.IsSong(items[i].Kind) || !TryGetSongDatabaseId(items[i], out var songId)) continue;
                // RefreshSongsFromDatabaseAsync hands a row back as it is when the database has no such song (or no
                // database is found). A row is the song the database has under its id, as when the list is opened
                // (BuildEswQueueItemAsync): a check of the title would drop every song renamed in the library.
                if (ReferenceEquals(items[i], list.Items[i])) leftOut++;
                else songs.Add(new PraiseBookIndexEntry(items[i].Title, items[i].SongNumber, songId));
            }

            if (songs.Count == 0)
            {
                StatusText = leftOut > 0 ? UiText.Format("MainViewModel", "ListSongsNotInDatabase", name, leftOut)
                    : UiText.Format("MainViewModel", "ListHasNoSongs", name);
                return false;
            }

            string saved;
            try
            {
                await books.SaveAsync(bookName, songs).ConfigureAwait(true);
                saved = UiText.Format("PraiseBookIndexWindow", "Saved", bookName, songs.Count);
            }
            catch (Axicultus.Module.ServiceListChangedException)
            {
                // Axicultuss changed the book after the praise book tab read it: this one goes beside it, as when the
                // tab saves (PraiseBookIndexViewModel.SaveAsAsync).
                var names = books.ListNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
                var copy = WorshipListStore.FreeCopyName(bookName.Trim(), names.Contains);
                await books.SaveAsync(copy, songs).ConfigureAwait(true);
                saved = UiText.Format("PraiseBookIndexWindow", "SavedAsCopy", bookName, copy);
            }

            StatusText = saved + (leftOut > 0 ? " " + UiText.Format("MainViewModel", "PraiseBookSongsLeftOut", leftOut) : "");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 레거시 .esw(Axicultus v3.2) 파서 결과를 현재 예배 순서로 가져온다(대체) — 레거시 예배 순서 구조 복원.
    /// 최선 노력(best-effort): 항목 순서·제목·종류는 복원하고, 곡(D)은 라이브러리에 같은 곡이 있으면 가사까지 채운다.
    /// PowerPoint·미디어는 파일 참조(ContentPath), 성경·텍스트·InfoScreen·Word 는 제목/참조 수준으로 가져온다
    /// (곡 가사 DB 조회·성경 본문 확장·정확한 파일 경로 재해석은 후속 — 원본 환경 의존이라 가져오기 후 운영자가 보정).
    /// </summary>
    public void ImportEswWorshipList(IReadOnlyList<EswWorshipListItem> items)
    {
        ArgumentNullException.ThrowIfNull(items); // LoadQueue 와 동일하게 입력을 방어(널이면 즉시 알림).
        if (RefuseListEdit()) return;

        LoadQueue(items.Select(BuildEswQueueItem));
        StatusText = UiText.Format("MainViewModel", "LegacyListImported", Queue.Count);
        // PPT 개수 제한 위반 플래그(HasPowerPointLimitViolation)는 갱신하되 상태줄은 덮지 않는다(updateStatus:false)
        // — 방금 띄운 "가져옴: N개" 안내를 PPT 경고가 즉시 지우지 않게(위반은 UI 배지로 계속 보인다). LoadQueue(true)와 의도된 차이.
    }

    // .esw 원시 항목 → WPF 큐 항목 매핑(종류 코드별). 내용 해석은 가능한 한(곡=라이브러리 가사), 나머지는 참조/제목 수준.
    public int ImportEswWorshipListFileRelativeTo(string filePath, LiveQueueItem? targetItem)
    {
        if (RefuseListEdit()) return 0;
        if (!IsLegacyWorshipListFile(filePath))
        {
            StatusText = UiText.Get("MainViewModel", "LegacyListFileNotFound");
            NotifyCommandStates();
            return 0;
        }

        string xml;
        try
        {
            xml = File.ReadAllText(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = UiText.Format("MainViewModel", "ListFileReadFailed", ex.Message);
            NotifyCommandStates();
            return 0;
        }

        var items = EswWorshipListParser.Parse(xml);
        if (items.Count == 0)
        {
            StatusText = UiText.Get("MainViewModel", "LegacyListFileNoItems");
            NotifyCommandStates();
            return 0;
        }

        var added = InsertEswWorshipListItems(items, targetItem);
        StatusText = UiText.Format("MainViewModel", "LegacyListAdded", Path.GetFileNameWithoutExtension(filePath), added);
        return added;
    }

    private int InsertEswWorshipListItems(IReadOnlyList<EswWorshipListItem> items, LiveQueueItem? targetItem)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (RefuseListEdit()) return 0;

        var targetIndex = targetItem is null ? -1 : IndexOfReference(targetItem);
        var insertIndex = targetIndex >= 0 ? targetIndex : Queue.Count;
        LiveQueueItem? firstAdded = null;
        var added = 0;
        foreach (var item in items.Select(BuildEswQueueItem))
        {
            Queue.Insert(insertIndex++, item);
            firstAdded ??= item;
            added++;
        }

        if (firstAdded is not null)
        {
            SelectedItem = firstAdded;
        }

        RefreshPowerPointLimitState(updateStatus: false);
        NotifyCommandStates();
        return added;
    }

    private async Task<int> InsertEswWorshipListItemsAsync(IReadOnlyList<EswWorshipListItem> items, LiveQueueItem? targetItem)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (RefuseListEdit()) return 0;

        var queueItems = await BuildEswQueueItemsAsync(items).ConfigureAwait(true);
        var targetIndex = targetItem is null ? -1 : IndexOfReference(targetItem);
        var insertIndex = targetIndex >= 0 ? targetIndex : Queue.Count;
        LiveQueueItem? firstAdded = null;
        foreach (var item in queueItems)
        {
            Queue.Insert(insertIndex++, item);
            firstAdded ??= item;
        }

        if (firstAdded is not null)
        {
            SelectedItem = firstAdded;
        }

        RefreshPowerPointLimitState(updateStatus: false);
        NotifyCommandStates();
        return queueItems.Count;
    }

    private static bool IsLegacyWorshipListFile(string? filePath)
        => !string.IsNullOrWhiteSpace(filePath)
            && (string.Equals(Path.GetExtension(filePath), ".esw", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetExtension(filePath), ".json", StringComparison.OrdinalIgnoreCase))
            && File.Exists(filePath);

    // A row with no file carries its text (a notice typed in Axicultus); a switched-off format comes back switched off.
    private LiveQueueItem BuildEswQueueItem(EswWorshipListItem esw)
        => esw.Text is not null ? WorshipListEntries.FromEntry(new(esw.TypeCode + esw.Id, esw.Title, esw.Folder, esw.FormatData)
            { Text = esw.Text, DisabledFormatData = esw.DisabledFormatData })
            : WithDisabledFormat(esw, BuildEswRow(esw));

    private static LiveQueueItem WithDisabledFormat(EswWorshipListItem esw, LiveQueueItem item)
        => string.IsNullOrEmpty(esw.FormatData) && esw.DisabledFormatData is { } off
            ? item with { FormatData = off.Length == 0 ? item.FileFormatData : off, UseIndividualFormatting = false }
            : item;

    private LiveQueueItem BuildEswRow(EswWorshipListItem esw)
    {
        var title = string.IsNullOrWhiteSpace(esw.Title) ? esw.Id : esw.Title;
        switch (esw.Reference.Kind)
        {
            case LegacyListItemKind.DatabaseSong: // DB 곡 — 라이브러리에 같은 곡(가사 포함)이 있으면 가사·번호·저작권까지, 없으면 제목만(가사 해석은 후속).
                // FrmMain resolves each list entry from the database. The folder shown in the library tab is only
                // the fallback when the database cannot be read, and builds the row the same way, so a list
                // file gives the same row (verse order, folder, layout, format) whichever folder is open.
                if (esw.Reference.SongId is int songId)
                {
                    if (TryReadSongDetail(songId) is { } detail)
                    {
                        return CreateEswSongQueueItem(detail, esw);
                    }

                    if (Library.Songs.FirstOrDefault(s => s.SongId == songId) is { } song)
                    {
                        return CreateSongQueueItem(song, formatData: esw.FormatData ?? "");
                    }
                }

                return new LiveQueueItem($"song:{esw.Id}", title, LiveItemKinds.Song) { FormatData = esw.FormatData };

            case LegacyListItemKind.PowerPoint: // PowerPoint — 식별자가 파일 참조. 경로가 안 맞으면 검증이 잡아 운영자가 보정.
                var powerPointPath = esw.Reference.ContentPath ?? esw.Id;
                return new LiveQueueItem($"powerpoint:{powerPointPath}", DisplayTitleForPath(title, powerPointPath), LiveItemKinds.PowerPoint)
                { ContentPath = powerPointPath, FormatData = esw.FormatData };

            case LegacyListItemKind.Media: // 미디어 — 식별자가 파일 참조.
                var mediaPath = esw.Reference.ContentPath ?? esw.Id;
                return new LiveQueueItem($"media:{mediaPath}", MediaPlaybackService.HideCameraToken(DisplayTitleForPath(title, mediaPath)), LiveItemKinds.Media)
                { ContentPath = mediaPath, FormatData = esw.FormatData };

            case LegacyListItemKind.BiblePassage: // 성경 — 참조+제목(본문 확장은 후속).
                return new LiveQueueItem($"bible:{esw.Id}", title, LiveItemKinds.Bible)
                {
                    Lyrics = Bible.ExpandSelectionBody(esw.Reference.BibleReference!),
                    SongLayout = ResolveBibleLayout(esw.Reference.BibleReference!),
                    FormatData = esw.FormatData,
                };

            default: // T(텍스트)·I(InfoScreen)·W(Word)·미상 → 텍스트(공지) 항목.
                var contentPath = esw.Reference.ContentPath ?? esw.Id;
                // An info screen's text and format come from its .esi file, as FrmMain loads it (gfFileHelpers.LoadInfoFile);
                // the row's own format wins when it has one. A Word row has no words until it is picked: they need Office.
                return AsItsFileIs(new LiveQueueItem($"esw:{esw.TypeCode}:{contentPath}", DisplayTitleForPath(title, contentPath), LiveItemKinds.Notice)
                {
                    ContentPath = contentPath,
                    Lyrics = "",
                    FormatData = esw.FormatData,
                });
        }
    }

    private async Task<IReadOnlyList<LiveQueueItem>> BuildEswQueueItemsAsync(IReadOnlyList<EswWorshipListItem> items)
    {
        var queueItems = new List<LiveQueueItem>(items.Count);
        foreach (var item in items)
        {
            queueItems.Add(await BuildEswQueueItemAsync(item).ConfigureAwait(true));
        }

        return queueItems;
    }

    private async Task<LiveQueueItem> BuildEswQueueItemAsync(EswWorshipListItem esw)
    {
        if (esw.Reference.SongId is not int songId)
        {
            return BuildEswQueueItem(esw);
        }

        var databasePath = ResolveSongDetailDatabasePath();
        if (!string.IsNullOrWhiteSpace(databasePath))
        {
            var detail = await ReadSongDetailOrNullAsync(databasePath, songId).ConfigureAwait(true);
            if (detail is not null)
            {
                return WithDisabledFormat(esw, CreateEswSongQueueItem(detail, esw));
            }
        }

        return BuildEswQueueItem(esw);
    }

    private LiveQueueItem CreateEswSongQueueItem(Data.SongDetail detail, EswWorshipListItem esw)
        => CreateSongQueueItem(
            new Data.SongSummary(
                detail.SongId,
                detail.Title,
                detail.AlternateTitle,
                detail.FolderNo,
                detail.SongNumber,
                detail.Category,
                detail.Key,
                detail.Lyrics,
                detail.Copyright, LicenceAdmin1: detail.LicenceAdmin1, LicenceAdmin2: detail.LicenceAdmin2, Capo: detail.Capo, Notations: detail.Notations),
            string.IsNullOrWhiteSpace(detail.Sequence) ? null : detail.Sequence,
            esw.FormatData ?? "", // as FrmMain: a list row without a format has the default look, not the song's own
            detail.BookReference,
            detail.UserReference);

    // Library.Songs holds only the folder shown in the library tab, so list files dropped or opened from the
    // toolbar need the database for every other song (FrmMain resolves each list entry from the database).
    private Data.SongDetail? TryReadSongDetail(int songId)
    {
        var databasePath = ResolveSongDetailDatabasePath();
        if (string.IsNullOrWhiteSpace(databasePath)) return null;
        try
        {
            // shortcut: the repository completes synchronously; make the callers async if it ever stops doing so.
            return _songDetail.GetSongDetailAsync(databasePath, songId).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (IsSongDatabaseError(ex))
        {
            return null;
        }
    }

    private LiveQueueItem CreateSongQueueItem(
        Data.SongSummary song,
        string? sequence = null,
        string? formatData = null,
        string? bookReference = null,
        string? userReference = null)
        => new($"song:{song.SongId}", song.Title, LiveItemKinds.Song)
        {
            Lyrics = song.Lyrics,
            Notations = song.Notations,
            Sequence = sequence ?? song.Sequence,
            SourceFolderNo = song.FolderNo,
            SongLayout = Library.Folders.FirstOrDefault(folder => folder.FolderNo == song.FolderNo)?.SlideLayout,
            Capo = song.Capo,
            SongNumber = song.SongNumber,
            Copyright = song.Copyright,
            LicenceAdmin1 = song.LicenceAdmin1,
            LicenceAdmin2 = song.LicenceAdmin2,
            FormatData = formatData ?? song.FormatData,
            BookReference = bookReference ?? song.BookReference,
            UserReference = userReference ?? song.UserReference,
        };

    /// <summary>The song database in use (the library's, the search's or the working folder's); empty when there is none.</summary>
    internal string SongDatabasePath => ResolveSongDetailDatabasePath();

    private string ResolveSongDetailDatabasePath()
    {
        if (!string.IsNullOrWhiteSpace(Library.DatabasePath) && File.Exists(Library.DatabasePath))
        {
            return Library.DatabasePath;
        }

        if (!string.IsNullOrWhiteSpace(Search.DatabasePath) && File.Exists(Search.DatabasePath))
        {
            return Search.DatabasePath;
        }

        var workingFolder = _settings.Current.General.WorkingFolder;
        if (!string.IsNullOrWhiteSpace(workingFolder))
        {
            var databasePath = ProductStorage.SongDatabase(workingFolder);
            if (File.Exists(databasePath))
            {
                return databasePath;
            }
        }

        return "";
    }

    private static string DisplayTitleForPath(string title, string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !LooksLikeFilePath(title))
        {
            return string.IsNullOrWhiteSpace(title) ? path : title;
        }

        var fileName = Path.GetFileName(path);
        return string.IsNullOrWhiteSpace(fileName) ? title : fileName;
    }

    private static bool LooksLikeFilePath(string value)
        => !string.IsNullOrWhiteSpace(value)
            && (Path.IsPathRooted(value) || !string.IsNullOrWhiteSpace(Path.GetExtension(value)));

    // FrmMain's LoadTextFile: a vertical tab (a line break pasted from Word) is a new line, as is CR LF.
    private static string? TryReadTextFile(string path)
        => ReadTextFileAsIs(path) is { } text ? WithLineFeeds(text) : null;

    private static string WithLineFeeds(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\v', '\n');

    private static bool HasExtension(string? path, string extension)
        => string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase);

    private static bool IsInfoScreenFile(string? path) => HasExtension(path, ".esi");

    /// <summary>A row whose text is a .txt or .esi file's.</summary>
    internal static bool IsTextFileRow(LiveQueueItem item)
        => LiveItemKindMatcher.IsNotice(item.Kind) && (HasExtension(item.ContentPath, ".txt") || IsInfoScreenFile(item.ContentPath));

    private static bool IsWordFileRow(LiveQueueItem item)
        => LiveItemKindMatcher.IsNotice(item.Kind) && (HasExtension(item.ContentPath, ".doc") || HasExtension(item.ContentPath, ".docx"));

    /// <summary>A row the text editor can keep: a typed one (its text is in the list) or one of a .txt or .esi file.</summary>
    internal static bool HasOwnText(LiveQueueItem item)
        => LiveItemKindMatcher.IsNotice(item.Kind) && (string.IsNullOrWhiteSpace(item.ContentPath) || IsTextFileRow(item));

    private static string? FileText(string path) => IsInfoScreenFile(path) ? InfoScreenStore.ReadLegacyContents(path) : TryReadTextFile(path);

    /// <summary>The text for an editor that opens now (<see cref="EditTextOf"/>); the row and the preview take it as well.</summary>
    internal string OpenEditText(LiveQueueItem item)
    {
        RereadTextRow(item);
        return EditTextOf(item);
    }

    /// <summary>The text an editor of this row starts from: a text file may have changed since the list was opened.</summary>
    internal static string EditTextOf(LiveQueueItem item)
        => (IsTextFileRow(item) ? FileText(item.ContentPath!) : null) ?? item.Lyrics ?? string.Empty;

    // Writes the text and returns null, or why it was not written. UTF-8 with its mark and CR LF, as the text editor
    // FrmMain opens leaves these files: an old Korean code page cannot hold every character, so it is not kept.
    private static string? TextFileSaveProblem(string path, string text, string? openedText)
    {
        if (FileText(path) is not { } current) return UiText.Get("MainViewModel", "TextFileNotReadable");
        if (current == text) return null;
        if (openedText is not null && current != WithLineFeeds(openedText)) return UiText.Get("MainViewModel", "TextFileChangedElsewhere");
        try
        {
            byte[]? bytes = IsInfoScreenFile(path) ? InfoScreenStore.WithLegacyContents(path, text)
                : [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text.Replace("\n", "\r\n", StringComparison.Ordinal))];
            if (bytes is null) return UiText.Get("MainViewModel", "InfoScreenHasChords");
            InfoScreenStore.ReplaceFile(path, bytes);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) // (a character XML cannot hold)
        {
            return ex.Message;
        }
    }

    // How often this thread read a text file: a test counts the reads of one step.
    [ThreadStatic] internal static int TextFileReads;

    private static string? ReadTextFileAsIs(string path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !File.Exists(path)
            || !string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            TextFileReads++;
            return Axicultus.Module.TextFileText.Decode(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string CurrentWorshipListName { get; private set; } = string.Empty;
    internal WorshipSessionNotesService SessionNotes { get; }
    // A named list's notes are in its file (FrmMain keeps them in the list header, ServiceListDocument.Notes), so both
    // apps show the same notes; notes kept per name in the profile folder by older builds are not read for a list.
    private string _listNotes = "";
    private const string UnnamedSessionKey = "일반"; // not UI text: the notes file name of the unnamed session
    public string CurrentSessionNotes => string.IsNullOrWhiteSpace(CurrentWorshipListName)
        ? SessionNotes.GetNotes(UnnamedSessionKey) : _listNotes;
    internal void RefreshSessionNotes() => OnPropertyChanged(nameof(CurrentSessionNotes));

    /// <summary>The notes window's store: a named list's notes go into its file with the next save.</summary>
    internal IWorshipSessionNotes SessionNotesEditor => field ??= new CurrentListNotes(this);

    private sealed class CurrentListNotes(MainViewModel owner) : IWorshipSessionNotes
    {
        public string GetNotes(string sessionKey) => owner.CurrentSessionNotes;

        public bool SetNotes(string sessionKey, string notes)
        {
            if ((string.IsNullOrWhiteSpace(notes) ? "" : notes) != owner.CurrentSessionNotes && owner.RefuseListEdit()) return false;
            if (string.IsNullOrWhiteSpace(owner.CurrentWorshipListName)) return owner.SessionNotes.SetNotes(UnnamedSessionKey, notes);
            notes = string.IsNullOrWhiteSpace(notes) ? "" : notes;
            if (notes == owner._listNotes) return true;
            owner._listNotes = notes;
            owner.RefreshSessionNotes();
            owner._queueRevision++; // (a save that is being written holds the notes from before)
            owner.WorshipListHasUnsavedChanges = true;
            owner.HasPendingWorshipListSave = true;
            return true;
        }
    }

    // 최근 예배 순서에 이름을 기록하고 메뉴 바인딩 컬렉션을 갱신한다(저장·불러오기 성공 시 호출).
    private void RecordRecentWorshipList(string name, string? importedNotes = null)
    {
        SetCurrentWorshipList(name, importedNotes);
        _settings.Set(AxicultusSettingKeys.CurrentWorshipListName, name, _openingAtStart ? SettingsChangeSource.App : SettingsChangeSource.User);
        _recentWorshipLists.Record(name);
        RefreshRecentWorshipLists();
    }

    private void SetCurrentWorshipList(string name, string? importedNotes)
    {
        _listNotes = importedNotes ?? "";
        if (CurrentWorshipListName != name)
        {
            CurrentWorshipListName = name;
            OnPropertyChanged(nameof(CurrentWorshipListName));
        }
        RefreshSessionNotes();
    }

    private void RefreshRecentWorshipLists()
    {
        RecentWorshipLists.Clear();
        foreach (var name in _recentWorshipLists.GetRecent())
        {
            RecentWorshipLists.Add(name);
        }
    }

    // 라이브 조옮김 값을 설정한다(±11 반음 클램프). 값이 바뀌면 라이브 곡을 같은 절로 재송출해 코드를 다시 그리고,
    // 상태바에 현재 조옮김을 알린다. 코드 표시가 꺼져 있으면 코드가 안 보이므로 시각 효과는 없지만 값은 유지된다.
    private void SetLiveTranspose(int semitones)
    {
        // ±11 로 클램프 — 12음 체계에서 ±12 는 옥타브라 원조와 코드가 똑같아진다(라벨만 "조옮김 +12"로 헷갈림).
        // 그래서 원조와 구별되는 최대 이동인 ±11 까지만 허용한다(ChordTransposer 는 % 12 로 계산).
        var clamped = Math.Clamp(semitones, -11, 11);
        if (clamped == LiveTransposeSemitones)
        {
            return; // 변화 없음(이미 한계값) — 불필요한 재송출 방지.
        }

        LiveTransposeSemitones = clamped;
        RepublishLiveSongForBodyChange();
        StatusText = LiveTransposeSemitones == 0 ? UiText.Get("MainViewModel", "TransposeOriginal") : UiText.Format("MainViewModel", "TransposeStatus", LiveTransposeLabel);
    }

    /// <summary>
    /// 예배 순서를 검증해 깨진 PPT·미디어 파일을 찾는다(레거시 ValidateWorshipListItems — 예배 중 사고 예방).
    /// 결과를 WorshipListProblems 에 채우고 StatusText 로 요약한다. 문제 없으면 "모든 항목 정상".
    /// </summary>
    public async Task ValidateWorshipListAsync()
    {
        // Search.DatabasePath alone is empty until the search tab has been opened once.
        var databasePath = ResolveSongDetailDatabasePath() is { Length: > 0 } resolved ? resolved : Search.DatabasePath;
        var problems = await GetWorshipListProblemsAsync(databasePath).ConfigureAwait(true);
        ApplyWorshipListValidationResults(problems, databasePath);

        // 텔레메트리의 succeeded 는 "검증 명령이 정상 수행됨"을 뜻한다(문제를 찾는 것도 검증의 정상 동작이므로
        // 문제 발견 = 실패가 아니다). 발견한 문제 수는 StatusText 메시지에 담긴다.
        _telemetry.Record(MainCommandIds.WorshipListValidate, succeeded: true, StatusText);
        NotifyCommandStates();
    }

    private async Task<IReadOnlyList<WorshipItemProblem>> GetWorshipListProblemsAsync(string databasePath)
    {
        // 1) 파일 차원 검사(동기) — 깨진/이동·삭제된 PPT·미디어 파일.
        var problems = _worshipValidator.Validate(Queue).ToList();
        // 2) 곡 DB 존재 검사(비동기·DB 의존) — DB 경로가 있을 때만. song:{id} 항목이 가사 DB 에 아직 있는지 확인한다.
        //    DB 경로가 없으면(설정 전·테스트) 건너뛴다 — 이 경우 await 에 닿지 않아 동기적으로 완료된다(무회귀).
        _songDatabaseError = null;
        if (!string.IsNullOrWhiteSpace(databasePath))
        {
            // The queue can change while a read is awaited.
            foreach (var item in Queue.ToArray())
            {
                if (item is null || !TryGetSongDatabaseId(item, out var songId))
                {
                    continue; // a text or anything else that is no song (song:{id}) is not checked in the database
                }

                var detail = await ReadSongDetailOrNullAsync(databasePath, songId).ConfigureAwait(true);
                // An unreadable database says nothing about the songs: the check is skipped and reported.
                if (_songDatabaseError is not null) break;
                if (detail is null)
                {
                    var label = string.IsNullOrWhiteSpace(item.Title) ? item.Id : item.Title;
                    problems.Add(new WorshipItemProblem(
                        item, WorshipItemProblemKind.SongNotInDatabase, IsSongShownFromSavedCopy(item)
                            ? UiText.Format("MainViewModel", "SongNotInDatabaseShownFromList", label)
                            : UiText.Format("MainViewModel", "SongNotInDatabase", label)));
                }
            }
        }

        return problems;
    }

    // FrmMain cannot show a song that left the database; here the list item carries its own lyrics.
    private static bool IsSongShownFromSavedCopy(LiveQueueItem item) => !string.IsNullOrWhiteSpace(item.Lyrics);

    // A problem that must stop the show from starting. A song missing from the database is only a warning
    // while its list item still has the lyrics to show.
    private static bool BlocksGoLive(WorshipItemProblem problem)
        => problem.Kind != WorshipItemProblemKind.SongNotInDatabase || !IsSongShownFromSavedCopy(problem.Item);

    private void ApplyWorshipListValidationResults(IReadOnlyList<WorshipItemProblem> problems, string databasePath)
    {
        WorshipListProblems.Clear();
        foreach (var problem in problems)
        {
            WorshipListProblems.Add(problem);
        }

        HasWorshipListProblems = problems.Count > 0;

        if (problems.Count == 0)
        {
            StatusText = Queue.Count == 0
                ? UiText.Get("MainViewModel", "ListEmpty")
                : UiText.Format("MainViewModel", "ValidationAllGood", Queue.Count);
        }
        else
        {
            // 문제 항목 제목을 앞에서 몇 개만 요약(많으면 "외 N건")해 운영자가 바로 알아보게 한다.
            var titles = problems.Take(3).Select(p => p.Message);
            var summary = string.Join(" · ", titles);
            if (problems.Count > 3)
            {
                summary += UiText.Format("MainViewModel", "ValidationMore", problems.Count - 3);
            }

            StatusText = UiText.Format("MainViewModel", "ValidationProblems", problems.Count, summary);
        }

        // DB 경로가 없어 곡 DB 검사를 건너뛰었고, 검사 대상 곡이 큐에 있었다면 그 사실을 상태바에 명시한다 —
        // "모든 항목 정상"만 보고 운영자가 곡 DB 까지 검증된 것으로 오해하지 않도록(리뷰어 지적: 조용한 생략 방지).
        if (string.IsNullOrWhiteSpace(databasePath)
            && Queue.Any(i => i is not null && TryGetSongDatabaseId(i, out _)))
        {
            StatusText += UiText.Get("MainViewModel", "ValidationSkippedNoPath");
        }
        else if (_songDatabaseError is not null)
        {
            StatusText += UiText.Format("MainViewModel", "ValidationSkipped", _songDatabaseError);
        }
    }

    // A queue item Id of the form "song:{integer}" gives the song's database Id (the id AddSong gives); any other (text:, bible:, ppt: and so on) is false.
    // A duplicated row keeps the id of the row it was copied from. Lists saved earlier can still hold "dup:" ids:
    // those rows keep their saved copy.
    private static bool TryGetSongDatabaseId(LiveQueueItem item, out int songId)
    {
        songId = 0;
        const string prefix = "song:";
        if (item.Id is null || !item.Id.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        return int.TryParse(item.Id.AsSpan(prefix.Length), out songId);
    }

    // 최근 예배 순서 메뉴 항목 클릭 → 해당 이름으로 다시 불러온다.
    private async Task OpenRecentWorshipListAsync(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            await LoadWorshipListAsync(name).ConfigureAwait(true);
        }
    }

    /// <summary>저장된 예배 순서를 삭제한다.</summary>
    public void DeleteWorshipList(string name)
    {
        if (RefuseListEdit()) return;
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        // The current list goes to Trash as it is on screen, with its unsaved edits.
        if (string.Equals(CurrentWorshipListName, name.Trim(), StringComparison.OrdinalIgnoreCase) && !SaveCurrentWorshipListNow()) return;

        // FrmManageItemLists moves a deleted list to Trash and survives a locked file.
        try
        {
            _worshipLists.MoveToTrash(name.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            StatusText = UiText.Format("MainViewModel", "ListDeleteFailed", ex.Message);
            return;
        }

        if (string.Equals(CurrentWorshipListName, name.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            // The on-screen queue no longer belongs to a saved list, so later edits must not re-create the file.
            HasPendingWorshipListSave = false;
            SetCurrentWorshipList("", null);
        }
        RefreshSavedWorshipListNames(); // 삭제한 목록이 세션 콤보에서 바로 빠지도록(저장 경로와 대칭).
        StatusText = UiText.Format("MainViewModel", "ListDeleted", name.Trim());
    }

    /// <summary>Lists in Trash (FrmManageItemLists Trash tab). A folder that cannot be read gives an empty list.</summary>
    public IReadOnlyList<string> GetTrashedWorshipLists()
    {
        try
        {
            return _worshipLists.ListTrashNames();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = UiText.Format("MainViewModel", "TrashUnreadable", ex.Message);
            return [];
        }
    }

    /// <summary>
    /// FrmManageItemLists.RestoreBtn_Click: moves the lists out of Trash. A list whose name is taken comes back
    /// with a time stamp; a file that cannot be moved is counted and reported, the others are still restored.
    /// Returns how many were restored.
    /// </summary>
    public int RestoreWorshipLists(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (RefuseListEdit()) return 0;
        // The list on screen keeps its name after Clear, or exists only on screen (an imported copy), while it has
        // no file. It is written first, so that a restored list of the same name gets the time stamp instead of
        // being overwritten by the next save of the list on screen.
        if (names.Contains(CurrentWorshipListName, StringComparer.OrdinalIgnoreCase)
            && !SaveCurrentWorshipListNow(pendingChangesOnly: false)) return 0;
        return ChangeTrashedWorshipLists(names, name => _worshipLists.RestoreFromTrash(name), UiText.Get("MainViewModel", "VerbRestored"));
    }

    /// <summary>FrmManageItemLists.DeletePermanentlyBtn_Click / EmptyTrashBtn_Click: deletes lists in Trash for good.</summary>
    public int DeleteTrashedWorshipLists(IReadOnlyList<string> names)
        => RefuseListEdit() ? 0 : ChangeTrashedWorshipLists(names, name => _worshipLists.DeleteFromTrash(name), UiText.Get("MainViewModel", "VerbDeletedForGood"));

    private int ChangeTrashedWorshipLists(IReadOnlyList<string> names, Action<string> change, string verb)
    {
        ArgumentNullException.ThrowIfNull(names);
        var done = 0;
        string? firstError = null;
        foreach (var name in names)
        {
            try
            {
                change(name);
                done++;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                firstError ??= ex.Message;
            }
        }

        if (done > 0) RefreshSavedWorshipListNames();
        var failed = names.Count - done;
        StatusText = failed == 0
            ? UiText.Format("MainViewModel", "TrashChanged", verb, done)
            : UiText.Format("MainViewModel", "TrashChangedWithFailures", verb, done, failed, firstError);
        return done;
    }

    /// <summary>
    /// 저장된 예배 순서의 이름을 바꾼다(레거시 FrmManageItemLists + FrmUpdateFileName 이름 변경 대응).
    /// 이름이 같으면 변경 없이 성공으로 처리하고, 이미 있는 이름(대소문자 무시)으로는 거부한다.
    /// 반환값: 실제로 처리됐으면 true, 입력이 잘못됐거나 중복이면 false.
    /// </summary>
    public bool RenameWorshipList(string oldName, string newName)
    {
        if (RefuseListEdit()) return false;
        var from = (oldName ?? "").Trim();
        var to = (newName ?? "").Trim();
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to))
        {
            StatusText = UiText.Get("MainViewModel", "RenameEmpty");
            return false;
        }

        // 이름이 같으면(대소문자 무시) 바꿀 게 없다 — 성공으로 처리.
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // 이미 있는 이름으로는 덮어쓰지 않는다(스토어도 방어하지만 VM 에서 먼저 막아 사용자에게 알린다).
        // The current list counts even when it is not on disk yet (an imported copy, a cleared list): its next
        // save would overwrite the renamed list.
        if (string.Equals(CurrentWorshipListName, to, StringComparison.OrdinalIgnoreCase)
            || _worshipLists.ListNames().Any(n => string.Equals(n, to, StringComparison.OrdinalIgnoreCase)))
        {
            StatusText = UiText.Format("MainViewModel", "NameExists", to);
            return false;
        }

        // 사전 검사를 통과해도 스토어가 막을 수 있다(파일명에 못 쓰는 문자/예약명, 검사~이동 사이 경쟁, 쓰기 권한 등).
        // 이런 예외는 운영자에게 친절한 상태 메시지로 바꿔 보여 주고, 개발자용 예외 창이 뜨지 않게 한다.
        try
        {
            _worshipLists.Rename(from, to);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            StatusText = UiText.Format("MainViewModel", "RenameFailed", to);
            return false;
        }

        // 선택 중이던 이름이 바뀌었으면 세션 콤보 선택도 새 이름으로 따라가게 먼저 맞춘 뒤 목록을 새로고침한다.
        if (string.Equals(CurrentWorshipListName, from, StringComparison.OrdinalIgnoreCase))
            RecordRecentWorshipList(to, CurrentSessionNotes);
        if (string.Equals(SelectedSavedWorshipList, from, StringComparison.Ordinal))
        {
            SelectedSavedWorshipList = to;
        }

        RefreshSavedWorshipListNames(); // 바뀐 이름이 세션 콤보에 바로 반영되도록(저장·삭제 경로와 대칭).
        StatusText = UiText.Format("MainViewModel", "ListRenamed", from, to);
        return true;
    }

    public void BindShortcuts(ShortcutRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        // 명령 팔레트가 명령 id 로 실행할 수 있도록 레지스트리를 보관(아래 Bind 들이 id→동작을 등록).
        _shortcutRegistry = registry;

        RefreshShortcutBindings(registry);

        registry.Bind(MainCommandIds.OutputOpen, () => OpenOutputCommand.Execute(null));
        registry.Bind(MainCommandIds.OutputClose, () => _ = CloseOutputCommand.ExecuteAsync(null));
        registry.Bind(MainCommandIds.LiveGo, () => _ = ToggleOutputLiveCommand.ExecuteAsync(null));
        // F11 = 송출 후 다음 항목. 형제 명령 LiveGo 와 같은 방식으로 바인딩 —
        // 둘 다 CanGoLive 조건·내부 안전 확인을 SendToOutputAndNextAsync 안에서 처리하므로 여기서 따로 게이트하지 않는다.
        registry.Bind(MainCommandIds.LiveGoAndNext, () => _ = SendToOutputAndNextCommand.ExecuteAsync(null));
        // Shift+F11 = the previous item sent (the live tool row's ⇈): nothing before the first row.
        registry.Bind(MainCommandIds.LiveSendPrevious, () => { if (PreviousOutputItemCommand.CanExecute(null)) _ = PreviousOutputItemCommand.ExecuteAsync(null); });
        registry.IsPowerPointOutputWindow = _powerPointSlideShow.OwnsOutputWindow;
        // a116: PowerPoint may show the live deck in a window it did not report: Esc there stays the show's.
        registry.MayBeShowWindow = window => (_nativeShowMayExist || _powerPointSlideShow.HasOutputShow) && Axicultus.Interop.DesktopWindows.WindowHasClass(window, "screenClass");
        registry.ResolveOutputMediaKey = key =>
        {
            if (!IsVideoOnScreen) return null;
            var action = MediaPlayerKeyMap.MapKey(System.Windows.Input.KeyInterop.KeyFromVirtualKey((int)key));
            var command = Media.CommandFor(action);
            return command?.CanExecute(null) == true
                ? () => { if (IsVideoOnScreen && command.CanExecute(null)) command.Execute(null); }
                : null;
        };
        // Esc: one thing for one press (a116, the same order in Axicultuss).
        registry.Bind(MainCommandIds.EndShow, () =>
        {
            if (VideoToClose()) Media.StopCommand.Execute(null);
            else if (ShowToEnd()) _ = EndShowAsync();
            else if (SoundToStop()) Media.StopCommand.Execute(null);
        }, () => VideoToClose() || ShowToEnd() || SoundToStop());
        registry.Bind(MainCommandIds.ShowOff, () => _ = EndShowAsync(), ShowToEnd);
        bool VideoToClose() => IsVideoOnScreen && Media.IsPlayingOrPaused;
        bool ShowToEnd() => IsShowRunning || _nativeShowMayExist;
        bool SoundToStop() => Media.HasSoundFile && Media.IsPlayingOrPaused;
        // (the loaded sound, whatever clip the page names, a143; else the page's)
        registry.Bind(MainCommandIds.SoundPlayPause, () => (Media.HasSoundFile ? Media.PlayPauseCommand : Media.PagePlayCommand).Execute(null),
            () => Media.HasSoundFile || ((!Media.IsPlayingOrPaused || IsClipSetAside) && Media.Waiting is { MediaType: "Audio" }));
        registry.Bind(MainCommandIds.SoundStop, () => Media.StopCommand.Execute(null), SoundToStop);
        registry.Bind(MainCommandIds.OutputSpace, () =>
        {
            if (IsVideoOnScreen) Media.PlayPauseCommand.Execute(null);
            // The Next path: it steps the native show, and starts it again when it was lost (PowerPoint closed).
            else if (_session.Current.State == LiveState.Active) _ = LiveNextShortcutCommand.ExecuteAsync(null);
        }, () => IsShowRunning || IsVideoOnScreen);
        registry.Bind(MainCommandIds.LiveStop, () => _ = StopLiveCommand.ExecuteAsync(null));
        registry.Bind(MainCommandIds.LiveNext, () => _ = LiveNextShortcutCommand.ExecuteAsync(null));
        registry.Bind(MainCommandIds.LivePrevious, () => _ = LivePreviousShortcutCommand.ExecuteAsync(null));
        registry.Bind(MainCommandIds.LiveBlack, () => _ = ToggleOutputBlackCommand.ExecuteAsync(null));
        registry.Bind(MainCommandIds.LiveHide, () => _ = HideOutputCommand.ExecuteAsync(null));

        // 화면 제어 보강(§7.3-B) — 명령 팔레트(⌘K)에서 실행. CanExecute 가 false 면(예: 출력 창 닫힘·라이브 아님)
        // 실행하지 않아 버튼 비활성과 동일하게 동작한다(code-review MINOR — RelayCommand.Execute 는 CanExecute 를
        // 자체 검사하지 않으므로 여기서 명시 게이트). IRelayCommand.Execute 는 async 커맨드면 fire-and-forget.
        void BindGated(string commandId, CommunityToolkit.Mvvm.Input.IRelayCommand command)
            => registry.Bind(commandId, () =>
            {
                if (command.CanExecute(null))
                {
                    command.Execute(null);
                }
            });

        BindGated(MainCommandIds.LiveClear, ToggleOutputClearCommand);
        BindGated(MainCommandIds.LivePreviewToOutput, CopyPreviewToOutputShortcutCommand);
        BindGated(MainCommandIds.LivePreviewToOutputClearBlack, CopyPreviewToOutputAndClearBlackCommand);
        BindGated(MainCommandIds.LiveRestart, RestartCurrentItemCommand);
        BindGated(MainCommandIds.LiveRefresh, RefreshOutputCommand);
        BindGated(MainCommandIds.LiveRestore, RestoreOutputCommand);
        BindGated(MainCommandIds.LiveAutoRotate, ToggleAutoRotateCommand);
        // 예배 순서 항목 복제(Ctrl+D + 명령 팔레트) — 선택 없으면 CanExecute 가 막아 무동작.
        BindGated(MainCommandIds.WorshipDuplicateItem, DuplicateSelectedItemCommand);
        // 예배 순서 재정렬(Ctrl+Shift+Up/Down + 팔레트) — CanExecute(경계·선택 없음)가 막으면 무동작.
        BindGated(MainCommandIds.WorshipMoveItemUp, MoveSelectedItemUpCommand);
        BindGated(MainCommandIds.WorshipMoveItemDown, MoveSelectedItemDownCommand);
        BindGated(MainCommandIds.WorshipMoveItemToTop, MoveSelectedItemToTopCommand);
        BindGated(MainCommandIds.WorshipMoveItemToBottom, MoveSelectedItemToBottomCommand);
        // 빠른 저장(Ctrl+S) — 메서드가 이름 없음/실패를 스스로 안내하므로 게이트 없이 실행(fire-and-forget).
        registry.Bind(MainCommandIds.WorshipQuickSave, () => _ = QuickSaveWorshipListCommand.ExecuteAsync(null));
        // 현재 송출 항목 선택(팔레트) — CanExecute(송출 중·큐에 있음)가 막으면 무동작.
        BindGated(MainCommandIds.WorshipSelectLiveItem, SelectLiveItemCommand);
    }

    public void RefreshOutputDisplays() => RefreshDisplays();
    public void RefreshPreviewDisplays() => RefreshDisplays();

    public void RefreshDisplays()
    {
        if (_refreshingDisplays)
            return;
        _refreshingDisplays = true;
        try
        {
            var available = _display.GetDisplays();
            var preferred = _sessionOutputMonitorId ?? _settings.Get(AxicultusSettingKeys.DefaultOutputMonitorId);
            var audience = GetPreferredOutputDisplay(preferred, available);
            UpdateDisplayList(OutputDisplays, available);
            // Saved monitor "None" and none picked in this session: the combo names no monitor, as none is used.
            SelectedOutputDisplay = IsOutputDisabled ? null : audience;
            OnPropertyChanged(nameof(OutputMonitorCaption));
            StopPlayerIfDisplayChanged(audience);
            if (_output.Current.IsOpen)
            {
                _output.MoveTo(audience, _output.Current.Placement.IsWindowed);
                LiveBar.OutputMonitorName = audience.Name;
            }

            RefreshStageSelection(available, audience);
        }
        finally
        {
            _refreshingDisplays = false;
        }
    }

    private void RefreshStageSelection(IReadOnlyList<OutputDisplay> available, OutputDisplay audience)
    {
        bool previous = _refreshingDisplays;
        _refreshingDisplays = true;
        try
        {
            var savedStage = _settings.Get(AxicultusSettingKeys.PreviewMonitorId);
            var options = _settings.Current.Operator;
            var candidates = available.Where(display => !OverlapsOpenOutput(display)).ToArray();
            if (options.StageCustom)
            {
                var rect = new System.Windows.Rect(options.StageLeft, options.StageTop, options.StageWidth,
                    Axicultus.Core.SlideAspectRatio.HeightForWidth(options.StageWidth, _settings.Current.LiveOutput.IsMonitorWide));
                candidates = [.. candidates.Where(d => DisplayIntersection(d, rect) > 0)
                    .OrderByDescending(d => DisplayIntersection(d, rect)).Take(1)];
            }
            var stage = candidates.FirstOrDefault(display => string.Equals(display.Id, savedStage, StringComparison.OrdinalIgnoreCase))
                ?? (options.StagePreferSecondary ? candidates.FirstOrDefault(display => !display.IsPrimary && !string.Equals(display.Id, audience.Id, StringComparison.OrdinalIgnoreCase)) : null)
                ?? (options.StagePreferSecondary ? candidates.FirstOrDefault(display => !string.Equals(display.Id, audience.Id, StringComparison.OrdinalIgnoreCase)) : null)
                ?? (options.StageCustom || options.StagePreferSecondary ? candidates.FirstOrDefault() : null);
            UpdateDisplayList(PreviewDisplays, candidates);
            SelectedPreviewDisplay = stage;
            if (stage == null && _preview.Current.IsOpen)
            {
                _stageWaitingForDisplay = true;
                _preview.Close();
            }
            else if (stage != null && _stageWaitingForDisplay)
            {
                _stageWaitingForDisplay = false;
                _preview.Open(stage, windowed: false);
            }
            else if (stage != null && _preview.Current.IsOpen)
            {
                _preview.MoveTo(stage, windowed: false);
            }
        }
        finally
        {
            _refreshingDisplays = previous;
        }
    }

    private static double DisplayIntersection(OutputDisplay display, System.Windows.Rect rect)
    {
        rect.Intersect(new System.Windows.Rect(display.X, display.Y, display.Width, display.Height));
        return rect.IsEmpty ? 0 : rect.Width * rect.Height;
    }

    private bool OverlapsOpenOutput(OutputDisplay display)
    {
        if (!_output.Current.IsOpen)
            return false;
        var area = _output.Current.Placement;
        if (_settings.Current.Operator is { StageCustom: true } stage)
        {
            int height = Axicultus.Core.SlideAspectRatio.HeightForWidth(stage.StageWidth, _settings.Current.LiveOutput.IsMonitorWide);
            return stage.StageLeft < area.Left + area.Width && stage.StageLeft + stage.StageWidth > area.Left &&
                stage.StageTop < area.Top + area.Height && stage.StageTop + height > area.Top;
        }
        return display.X < area.Left + area.Width && display.X + display.Width > area.Left
            && display.Y < area.Top + area.Height && display.Y + display.Height > area.Top;
    }

    private static void UpdateDisplayList(ObservableCollection<OutputDisplay> list, IReadOnlyList<OutputDisplay> displays)
    {
        if (list.SequenceEqual(displays))
            return;
        list.Clear();
        foreach (var display in displays)
            list.Add(display);
    }

    private void StopPlayerIfDisplayChanged(OutputDisplay display)
    {
        if (Media.PlayerDisplay is { } playingOn && playingOn != display) Media.Unload();
    }

    partial void OnSelectedOutputDisplayChanged(OutputDisplay? value)
    {
        OnPropertyChanged(nameof(AudiencePlacement));
        if (_refreshingDisplays || value == null)
            return;
        _sessionOutputMonitorId = value.Id;
        OnPropertyChanged(nameof(OutputMonitorCaption));
        StopPlayerIfDisplayChanged(value);
        if (_output.Current.IsOpen)
        {
            _output.MoveTo(value, _output.Current.Placement.IsWindowed);
            LiveBar.OutputMonitorName = value.Name;
            StatusText = UiText.Format("MainViewModel", "OutputMonitorMoved", value.Name);
        }
        else
        {
            RefreshStageSelection(OutputDisplays, value);
        }
    }

    private void OpenStageMonitor()
    {
        RefreshDisplays();
        if (SelectedPreviewDisplay is not { } stage)
        {
            StatusText = UiText.Get("MainViewModel", "NoStageMonitorScreen");
            return;
        }
        _preview.Open(stage, windowed: false);
        StatusText = UiText.Format("MainViewModel", "StageMonitorOpened", stage.Name);
    }

    // 스테이지 모니터를 닫는다 — 회중 출력과 무관(송출 안 함)하므로 출력 닫기(CloseOutputAsync)와 달리 라이브 안전 확인이 필요 없다.
    private void CloseStageMonitor()
    {
        _stageWaitingForDisplay = false;
        _preview.Close();
        CloseStageMonitorCommand.NotifyCanExecuteChanged();
        StatusText = UiText.Get("MainViewModel", "StageMonitorClosed");
    }

    // 스테이지 창 상태(열림/닫힘)가 바뀌면 메뉴·버튼 활성(IsStageMonitorOpen)을 따라가게 한다.
    private void OnPreviewChanged(object? sender, PreviewWindowChangedEventArgs e)
        => IsStageMonitorOpen = e.State.IsOpen;

    // 스테이지 모니터로 닫기 명령은 창이 열려 있을 때만 가능 — 상태가 바뀌면 활성 상태를 갱신한다.
    partial void OnIsStageMonitorOpenChanged(bool value)
        => CloseStageMonitorCommand.NotifyCanExecuteChanged();

    // 스테이지 모니터 선택이 바뀌면 — 창이 이미 열려 있을 때 그 모니터로 즉시 옮긴다(출력 OnSelectedOutputDisplayChanged 와 같은 취지).
    // 닫혀 있으면 다음 열기 때 반영되므로 아무것도 안 한다. 같은 모니터(값 전체 동일)면 재이동하지 않는다(무한 이동 방지).
    partial void OnSelectedPreviewDisplayChanged(OutputDisplay? value)
    {
        if (value is null)
        {
            return;
        }

        // 사용자가 콤보에서 직접 고른 경우에만 영속화한다 — 목록 갱신(RefreshPreviewDisplays)의 프로그램적 선택은 제외해
        // 분리된 모니터 fallback 으로 저장된 선호를 덮어쓰지 않게. 출력은 설정 창에서 저장하지만 스테이지는 설정 창 UI 가
        // 없어 여기(콤보 선택)서 바로 영속화한다(다음 실행에도 같은 모니터를 기본 선택).
        if (_refreshingDisplays)
            return;
        _settings.Set(AxicultusSettingKeys.PreviewMonitorId, value.Id);
        if (OverlapsOpenOutput(value))
        {
            RefreshDisplays();
            return;
        }

        // 창이 이미 열려 있으면 그 모니터로 즉시 옮긴다(닫혀 있으면 다음 열기 때 반영). 같은 모니터(값 전체 동일)면 재이동 안 함(무한 이동 방지).
        if (!_preview.Current.IsOpen)
        {
            return;
        }

        if (_preview.Current.Display is { } current && current == value)
        {
            return;
        }

        _preview.MoveTo(value, windowed: false);
        StatusText = UiText.Format("MainViewModel", "StageMonitorMoved", value.Name);
    }

    // PPT 렌더 크기 — FrmMain OfficeLib.PowerPoint의 JPG export 크기(640x480)에 맞춘다.
    private const int PptPreviewWidth = Rendering.LegacyPowerPointImageSize.Width;
    private const int PptPreviewHeight = Rendering.LegacyPowerPointImageSize.Height;

    // 덱 썸네일 스트립 원본도 같은 4:3 export 크기를 사용한다.
    private const int PptThumbnailWidth = Rendering.LegacyPowerPointImageSize.Width;
    private const int PptThumbnailHeight = Rendering.LegacyPowerPointImageSize.Height;

    // Audio then video, from the lists the operator edits (AudioExtensions.txt, VideoExtensions.txt), in the
    // order Gf.MediaFileExtensions holds them.
    private IReadOnlySet<string> WorshipOutputMediaExtensions => SourceFileExtensions.Media(_settings.Current.General.WorkingFolder);

    /// <summary>The media entry of a file dialog filter, from the same lists as FrmMain builds its own.</summary>
    public string MediaDialogFilter(string label) => SourceFileExtensions.DialogFilter(label, WorshipOutputMediaExtensions);

    private LiveQueueItem? _sourcePreviewItem;
    private LiveQueueItem? _outputFormatSource;
    private bool _outputFromSourcePreview;
    private bool _preserveSourcePreviewSelection;

    private LiveQueueItem? PreviewItem => _sourcePreviewItem ?? SelectedItem;

    partial void OnSelectedItemChanged(LiveQueueItem? value)
    {
        if (_preserveSourcePreviewSelection) return;
        _sourcePreviewItem = null;
        if (value is not null) RereadTextRow(value);

        if (_session.Current.State != LiveState.Active)
        {
            LiveBar.CurrentItemTitle = value?.Title ?? string.Empty;
        }

        // 항목이 바뀌면 가사 페이지를 첫 절로 리셋(PPT 의 SlideNumber 리셋과 대칭).
        RefreshLyricsPages(value);

        // 항목 종류에 맞춰 중앙 미리보기 탭을 자동 전환(수동 탭 전환 제거 — FrmMain식).
        UpdateContentTabForItem(value);

        // 선택 항목의 실제 콘텐츠를 적절한 미리보기 VM 으로 적재(라이브 큐 콘텐츠 plumbing).
        // UI 경로라 fire-and-forget; 테스트는 ApplySelectedItemContentAsync 를 직접 await.
        _ = ApplySelectedItemContentAsync(value);

        // 절 순서 입력칸(곡만)·항목별 색(곡·성경)이 새로 선택된 항목을 따라가도록 통지(대상이면 활성, 아니면 비활성).
        OnPropertyChanged(nameof(SelectedItemSequenceInput));
        OnPropertyChanged(nameof(CanEditSelectedItemSequence));
        NotifyItemFormattingProperties();
        OnPropertyChanged(nameof(PreviewItemInfoText));
        OnPropertyChanged(nameof(PreviewNavigationPositionLabel));
        NotifyPreviewPanelDisplayProperties();
        OnPropertyChanged(nameof(PreviewVisualSource));
        OnPropertyChanged(nameof(PreviewVisualFillMode));
        OnPropertyChanged(nameof(PreviewVisualSlideNumber));
        OnPropertyChanged(nameof(PreviewVisualTitle));
        OnPropertyChanged(nameof(PreviewVisualKind));
        OnPropertyChanged(nameof(HasPreviewVisualSource));
        OnPropertyChanged(nameof(HasNextPicture));


        NotifyCommandStates();
    }

    private void NotifyItemFormattingProperties()
    {
        OnPropertyChanged(nameof(CanEditSelectedItemColor));
        OnPropertyChanged(nameof(SelectedItemTransitionKind));
        OnPropertyChanged(nameof(SelectedItemTransitionKindInput));
        OnPropertyChanged(nameof(SelectedSlideTransitionKind));
        OnPropertyChanged(nameof(SelectedSlideTransitionKindInput));
        OnPropertyChanged(nameof(CanEditSelectedExternalWorshipItem));
        OnPropertyChanged(nameof(CanClearSelectedItemFormatting));
        OnPropertyChanged(nameof(CanCopySelectedItemFormatting));
        OnPropertyChanged(nameof(CanPasteSelectedItemFormatting));
        OnPropertyChanged(nameof(CanApplyCopiedFormatToAll));
        OnPropertyChanged(nameof(CanClearAllItemsFormatting));
        OnPropertyChanged(nameof(SelectedItemTextColorHex));
        OnPropertyChanged(nameof(SelectedItemAlignment));
        OnPropertyChanged(nameof(PrimaryFontPoints));
        OnPropertyChanged(nameof(SecondaryFontPoints));
        OnPropertyChanged(nameof(PrimaryTopPercent));
        OnPropertyChanged(nameof(SecondaryTopPercent));
        OnPropertyChanged(nameof(SelectedItemFontSize));
        OnPropertyChanged(nameof(SelectedItemFontName));
        OnPropertyChanged(nameof(SelectedItemBackgroundColorHex));
        OnPropertyChanged(nameof(SelectedItemBackgroundImagePath));
        OnPropertyChanged(nameof(SelectedItemBackgroundImageMode));
        OnPropertyChanged(nameof(SelectedItemBackgroundModeIsFit));
        OnPropertyChanged(nameof(SelectedItemBackgroundModeIsCenter));
        OnPropertyChanged(nameof(SelectedItemBackgroundModeIsTile));
        OnPropertyChanged(nameof(SelectedItemMediaPath));
        OnPropertyChanged(nameof(CanClearSelectedItemMedia));
        OnPropertyChanged(nameof(SelectedItemMediaToolTip));
        OnPropertyChanged(nameof(SelectedItemVerticalAlignment));
        OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsTop));
        OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsCenter));
        OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsBottom));
        OnPropertyChanged(nameof(SelectedItemLeftMarginInput));
        OnPropertyChanged(nameof(SelectedItemRightMarginInput));
        OnPropertyChanged(nameof(SelectedItemBottomMarginInput));
        OnPropertyChanged(nameof(CanClearSelectedItemBackgroundImage));
        OnPropertyChanged(nameof(SelectedItemBackgroundNoImageToolTip));
        OnPropertyChanged(nameof(SelectedItemFormatData));
        OnPropertyChanged(nameof(SelectedItemBold));
        OnPropertyChanged(nameof(SelectedItemItalic));
        OnPropertyChanged(nameof(SelectedItemUnderline));
        OnPropertyChanged(nameof(SelectedItemTextColor2Hex));
        OnPropertyChanged(nameof(SelectedItemAlignment2));
        OnPropertyChanged(nameof(SelectedItemFontSize2));
        OnPropertyChanged(nameof(SelectedItemFontName2));
        OnPropertyChanged(nameof(SelectedItemBold2));
        OnPropertyChanged(nameof(SelectedItemItalic2));
        OnPropertyChanged(nameof(SelectedItemUnderline2));
    }

    private void NotifyPreviewPanelDisplayProperties()
    {
        OnPropertyChanged(nameof(PreviewPanelTitleText));
        OnPropertyChanged(nameof(PreviewPanelItem));
        OnPropertyChanged(nameof(PreviewPanelSourceText));
        OnPropertyChanged(nameof(PreviewPanelStatusText));
        NotifyLiveViewProperties();
    }

    private void NotifyOutputPanelDisplayProperties()
    {
        OnPropertyChanged(nameof(OutputPanelTitleText));
        OnPropertyChanged(nameof(OutputPanelItem));
        OnPropertyChanged(nameof(OutputPanelSourceText));
        OnPropertyChanged(nameof(OutputPanelStatusText));
        NotifyLiveViewProperties();
    }

    private void NotifyOutputMediaProperties()
    {
        OnPropertyChanged(nameof(IsOutputMediaContext));
        OnPropertyChanged(nameof(IsOutputVisualContext));
        OnPropertyChanged(nameof(OutputMediaTitle));
        OnPropertyChanged(nameof(OutputMediaSourceText));
        OnPropertyChanged(nameof(OutputMediaStatusText));
        OnPropertyChanged(nameof(OutputMediaPlayPauseSymbol));
    }

    private void NotifyDefaultMediaProperties()
    {
        OnPropertyChanged(nameof(DefaultMediaPath));
        OnPropertyChanged(nameof(CanClearDefaultMedia));
        OnPropertyChanged(nameof(DefaultMediaCaption));
        OnPropertyChanged(nameof(DefaultMediaToolTip));
        ClearDefaultMediaCommand.NotifyCanExecuteChanged();
        NotifyOutputMediaProperties();
    }

    private static readonly JsonSerializerOptions FormatInfoOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new Axicultus.Module.ListFormatJsonConverter() }
    };

    private static string BuildPreviewItemInfoText(LiveQueueItem? item)
    {
        if (item is null)
        {
            return UiText.Get("MainViewModel", "NoItemSelected");
        }

        var lines = new List<string>
        {
            UiText.Format("MainViewModel", "InfoTitle", item.Title),
            UiText.Format("MainViewModel", "InfoKind", item.Kind),
            $"ID: {item.Id}",
            UiText.Format("MainViewModel", "InfoIndividualFormat", (item.UseIndividualFormatting ? UiText.Get("MainViewModel", "On") : UiText.Get("MainViewModel", "Off"))),
        };

        if (item.SongNumber > 0)
        {
            lines.Add(UiText.Format("MainViewModel", "InfoSongNumber", item.SongNumber));
        }

        if (!string.IsNullOrWhiteSpace(item.ContentPath))
        {
            lines.Add(UiText.Format("MainViewModel", "InfoFile", item.ContentPath));
        }

        if (item.SlideNumber > 0)
        {
            lines.Add(UiText.Format("MainViewModel", "InfoSlide", item.SlideNumber));
        }

        if (!string.IsNullOrWhiteSpace(item.Sequence))
        {
            lines.Add(UiText.Format("MainViewModel", "InfoSequence", item.Sequence));
        }

        if (!string.IsNullOrWhiteSpace(item.Copyright))
        {
            lines.Add(UiText.Format("MainViewModel", "InfoCopyright", item.Copyright));
        }

        if (!string.IsNullOrWhiteSpace(item.FormatData))
        {
            lines.Add(UiText.Format("MainViewModel", "InfoFormatData", JsonSerializer.Serialize(item.FormatData, FormatInfoOptions)));
        }

        if (!string.IsNullOrWhiteSpace(item.Lyrics))
        {
            lines.Add(UiText.Format("MainViewModel", "InfoLyricsLines", CountNonEmptyLines(item.Lyrics)));
        }

        return MediaPlaybackService.HideCameraToken(string.Join(Environment.NewLine, lines)); // (the id and the file of a row of the token)
    }

    private static string BuildPanelSourceText(LiveQueueItem? item, string fallback)
        => item?.Kind switch
        {
            LiveItemKinds.Song => UiText.Get("MainViewModel", "KindSong"),
            LiveItemKinds.Bible => UiText.Get("MainViewModel", "KindBible"),
            LiveItemKinds.PowerPoint => "PowerPoint",
            LiveItemKinds.Media => UiText.Get("MainViewModel", "KindMedia"),
            LiveItemKinds.Notice => UiText.Get("MainViewModel", "KindNotice"),
            null => fallback,
            "" => fallback,
            _ => UiText.Get("MainViewModel", "KindItem"),
        };

    private string BuildPreviewPanelStatusText()
    {
        if (PreviewItem is not { } item)
        {
            return UiText.Get("MainViewModel", "PanelWaiting");
        }

        var position = PreviewNavigationPositionLabel;
        return string.IsNullOrWhiteSpace(position)
            ? UiText.Get("MainViewModel", "PanelSelected")
            : UiText.Format("MainViewModel", "PanelSelectedAt", position);
    }

    private string BuildOutputPanelStatusText(LiveQueueItem? item)
    {
        if (item is null)
        {
            return _session.Current.State == LiveState.Off
                ? UiText.Get("MainViewModel", "PanelWaiting")
                : BuildOutputLiveStateText();
        }

        var state = BuildOutputLiveStateText();
        var position = OutputNavigationPositionLabel;
        return string.IsNullOrWhiteSpace(position)
            ? state
            : $"{state} {position}";
    }

    private string BuildOutputLiveStateText()
        => _session.Current.State switch
        {
            LiveState.Active => UiText.Get("MainViewModel", "PanelLive"),
            LiveState.Hidden when _session.Current.IsBlackout => UiText.Get("MainViewModel", "PanelBlack"),
            LiveState.Hidden when _session.Current.IsCleared => UiText.Get("MainViewModel", "PanelClear"),
            LiveState.Hidden => UiText.Get("MainViewModel", "PanelHidden"),
            LiveState.Standby => UiText.Get("MainViewModel", "PanelStandby"),
            _ => UiText.Get("MainViewModel", "PanelReady"),
        };

    private static int CountNonEmptyLines(string value)
        => value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Length;

    private void ShowPreviewPanelMode(PreviewPanelMode mode)
    {
        if (PreviewPanelMode != mode)
        {
            PreviewPanelMode = mode;
            return;
        }

        // ToggleButton 은 이미 켜진 버튼을 다시 누르면 로컬 IsChecked 가 false 로 떨어질 수 있다.
        // 값은 그대로라도 파생 상태를 다시 알려 FrmMain RadioButton처럼 항상 한 모드가 눌린 상태를 유지한다.
        OnPropertyChanged(nameof(IsPreviewTextMode));
        OnPropertyChanged(nameof(IsPreviewFormatMode));
        OnPropertyChanged(nameof(IsPreviewInfoMode));
    }

    // 선택 항목 종류에 맞는 중앙 탭을 고른다 — PPT→PowerPoint(미리보기+썸네일), 미디어→Media, 그 외(곡/성경/공지)→Preview.
    // 해당 탭이 설정상 숨겨져 있으면(UsePowerPointTab/UseMediaTab off) Preview(0)로 폴백해 빈 탭을 선택하지 않는다.
    private void UpdateContentTabForItem(LiveQueueItem? item)
    {
        if (item is not null && IsPowerPointItem(item))
        {
            SelectedContentTabIndex = 1;
        }
        else if (item is not null && IsMediaItem(item))
        {
            SelectedContentTabIndex = 2;
        }
        else
        {
            SelectedContentTabIndex = 0;
        }
    }

    // 선택된 항목의 가사/구절 총 절 수를 갱신하고 현재 페이지를 첫 절로 리셋.
    // 곡·성경이 아니거나 본문이 없으면 LyricsPageCount=0(절 이동 버튼 비활성).
    private void RefreshLyricsPages(LiveQueueItem? item)
    {
        if (item?.SourceFolderNo is > 0 && !IsExternalTextFileItem(item))
            _previewTextFolderNo = item.SourceFolderNo.Value;
        var (Count, Labels) = BuildLyricsPageModel(item);
        LyricsPageCount = Count;
        _pageLabels = Labels;
        RebuildAvailableSectionLabels();
        LyricsPageIndex = 0;
        RebuildPreviewLyricsPages();
    }

    partial void OnLyricsPageIndexChanged(int value)
    {
        RebuildPreviewLyricsPages();
        OnPropertyChanged(nameof(PreviewNavigationPositionLabel));
        NotifyPreviewPanelDisplayProperties();
        GoToPreviewLyricsPageCommand.NotifyCanExecuteChanged();
        GoToLastPreviewLyricsPageCommand.NotifyCanExecuteChanged();
    }

    partial void OnLyricsPageCountChanged(int value)
    {
        RebuildPreviewLyricsPages();
        OnPropertyChanged(nameof(PreviewNavigationPositionLabel));
        NotifyPreviewPanelDisplayProperties();
        GoToPreviewLyricsPageCommand.NotifyCanExecuteChanged();
        GoToLastPreviewLyricsPageCommand.NotifyCanExecuteChanged();
    }

    partial void OnOutputLyricsTextChanged(string value)
    {
        RebuildOutputLyricsPages();
        OnPropertyChanged(nameof(IsOutputVisualContext));
    }

    partial void OnMediaDirectoryChanged(string value)
    {
        NotifyOutputMediaProperties();
        PlayOutputMediaCommand?.NotifyCanExecuteChanged();
    }

    partial void OnLiveTransposeSemitonesChanged(int value)
    {
        RebuildPreviewLyricsPages();
        RefreshOutputSurfaceText();
        RebuildOutputLyricsPages();
    }

    private (string? Lyrics, string? Sequence, TextFileLayout? Layout, bool TextFile, bool Fit, IReadOnlyList<string> Pages)? _textFilePages;

    private IReadOnlyList<string> GetTextFilePages(LiveQueueItem item)
    {
        var options = _settings.Current.LiveOutput;
        TextFileLayout? layout = null;
        // Fit Text File Paragraphs keeps a text file's paragraphs whole (gfSlides.FitWholeLyricPage: type T only).
        bool textFile = IsExternalTextFileItem(item);
        if (options.AutoTextOverflow && !(textFile && options.FitTextFileParagraphs))
        {
            var display = SelectedOutputDisplay ?? OutputDisplay.PrimaryFallback;
            var placement = AudiencePlacement;
            double scale = (_output.Current.Display ?? display).DpiScale;
            double width = Math.Round(placement.Width / (scale > 0 ? scale : 1));
            double height = Math.Round(placement.Height / (scale > 0 ? scale : 1));
            string? raw = item.UseIndividualFormatting ? item.FormatData : null;
            var format = SongFormatData.Parse(raw);
            var itemDisplay = ItemDisplayFormat.Read(raw);
            // An info-screen or Word row is drawn by its own layout when it has one, else at the output's font and margins
            // in pixels (OutputRenderer), so it is measured that way.
            var folder = textFile ? ResolveTextFileLayout(item) : item.SongLayout;
            bool scaled = textFile || folder is not null;
            double fontPx = LiveSessionService.LegacyPointToPixel(format?.FontSize1 ?? folder?.FontPoints) ?? options.LyricsMonitorFontSize;
            double size = scaled ? TextFileLayout.FontAtWidth(fontPx, width) : fontPx;
            double Margin(double dimension, int? own, int? percent, int fallback) =>
                scaled ? TextFileLayout.MarginAt(dimension, own ?? percent, fallback) : own ?? fallback;
            double left = Margin(width, format?.BodyLeftMargin, folder?.LeftPercent, options.LyricsMonitorBodyLeftMargin);
            double right = Margin(width, format?.BodyRightMargin, folder?.RightPercent, options.LyricsMonitorBodyRightMargin);
            double bottom = Margin(height, format?.BodyBottomMargin, folder?.BottomPercent, options.LyricsMonitorBodyBottomMargin)
                + (textFile ? TextFileLayout.BottomInset(height) : 0);
            if (options.LyricsMonitorShowDisplayPanel && itemDisplay?.Flag(64) != true)
                bottom += height * options.PanelHeightPercent / 100;
            double top = TextFileLayout.TopInset(height, itemDisplay?.Top1 ?? folder?.TopPercent);
            string family = string.IsNullOrWhiteSpace(format?.FontName1) ? folder?.FontName ?? options.LyricsMonitorFontFamily : format.FontName1;
            var lineSpacing = folder?.Fields != null ? Math.Clamp(folder.LineSpacing, .5, 2) : options.LyricsMonitorLineSpacingPercent / 100d;
            double advance = folder is null ? size * lineSpacing : TextFileLayout.LineAdvance(family, size, lineSpacing);
            layout = new(width - left - right, height - top - bottom, family, size, advance);
        }
        bool fit = options.FitTextFileParagraphs;
        if (_textFilePages is { } cached && cached.Lyrics == item.Lyrics && cached.Sequence == item.Sequence && cached.Layout == layout && cached.TextFile == textFile && cached.Fit == fit)
            return cached.Pages;
        // An info screen is free text: its » is a character, not a chord marker.
        var pages = textFile ? TextFilePagination.Create(item.Lyrics, item.Sequence, layout, spacesEndAParagraph: fit)
            : [.. TextFilePagination.Create(LyricsDisplayFormatter.GuardLiteralNotation(item.Lyrics), item.Sequence, layout)
                .Select(LyricsDisplayFormatter.UnguardLiteralNotation)];
        _textFilePages = (item.Lyrics, item.Sequence, layout, textFile, fit, pages);
        return pages;
    }

    private readonly Dictionary<(string Lyrics, string? Sequence, Data.SongPageLayout Layout, string Region2, string? Format, double Height, int Panel),
        (List<string> Bodies, List<string> Labels, List<double> FontScales)> _songPages = [];

    // FontScales: the part of the font size each page is drawn with; below 1 where the font was reduced for a first line too high for a screen.
    // showChords: the global chord switch to cut with instead of the setting (the pages before it changed).
    private (List<string> Bodies, List<string> Labels, List<double> FontScales)? GetSongPages(LiveQueueItem item, bool? showChords = null)
    {
        // gfLyrics.FitWholeLyricPage exempts type "B": a Bible passage flows over as many slides as it needs
        // whatever the Auto Text Overflow switch says, so it also gets a layout when its version gave none.
        bool bible = LiveItemKindMatcher.IsBible(item.Kind);
        // The page count and the cards use the layout the projected page uses (ProjectLyricsPage): the version's
        // layout as it is now, not the one the row was given when it was added.
        if (bible) item = RestoreBibleLayout(item);
        if ((bible ? CurrentSongLayout(item) ?? DefaultBibleLayout() : SongLayoutOf(item)) is not { } layout || item.LyricsWithChords is not { Length: > 0 } lyrics ||
            (!bible && !_settings.Get(AxicultusSettingKeys.AutoTextOverflow))) return null;
        // With a second region (a two-language song, a passage in two Bible versions) region 1 decides the screens
        // and region 2 follows (gfLyrics.BuildSlides, BuildSlidesReg2).
        // A Bible verse may start with a quotation mark », which is not a chord marker there.
        bool regions = LyricsDisplayFormatter.HasRegion2(bible ? LyricsDisplayFormatter.GuardLiteralNotation(lyrics) : lyrics);
        string? format = item.UseIndividualFormatting ? item.FormatData : null;
        int panel = _settings.Get(AxicultusSettingKeys.PanelHeightPercent);
        var display = ItemDisplayFormat.Read(format);
        // gfSlides.GetOneScreen: with the chords shown every line keeps room for a chord line (NotationFontFactor),
        // by the same switch the output draws them by (ResolveLiveProjection).
        double notationFactor = display?.Flag(4) ?? showChords ?? _settings.Get(AxicultusSettingKeys.LyricsMonitorShowNotations)
            ? _settings.Current.Operator.NotationPercent / 100d : 0;
        // The key holds what the measurement reads. Fields is left out: a two-version Bible layout gets a new
        // dictionary on every call (ResolveBibleLayout), which would make every key a new one. Of the fields, the
        // top of region 2 and the font a verse with region 2 only is cut with are read.
        var key = (lyrics, item.Sequence, layout with { Fields = null },
            string.Join('|', layout.Field("Vpos1"), layout.Field("Size1"), layout.Field("FontName1"), layout.Field("BIU1"), notationFactor), format, SampleScreenHeight, panel);
        if (_songPages.TryGetValue(key, out var pages)) return pages;
        List<double> fontScales = [];
        int? region2Top = regions ? display?.Top2 ?? layout.Integer("Vpos1") ?? 50 : null;
        if (regions && bible)
        {
            // The saved passage holds a verse of both versions in each block.
            var verses = LyricsDisplayFormatter.GetRegionPages(
                    LyricsDisplayFormatter.GuardLiteralNotation(LyricsDisplayFormatter.NormalizeText(lyrics)), null)
                .Select(verse => new LyricsRegionPage(
                    LyricsDisplayFormatter.UnguardLiteralNotation(verse.Region1), LyricsDisplayFormatter.UnguardLiteralNotation(verse.Region2)))
                .ToArray();
            var bodies = layout.PaginateRegions(verses, SongFormatData.Parse(format), SampleScreenHeight, panel, display?.Top1,
                region2Top!.Value, fontScales, notationFactor);
            pages = (bodies, bodies.ConvertAll(_ => ""), fontScales);
        }
        else
        {
            var (bodies, labels) = layout.Paginate(lyrics, item.Sequence, SongFormatData.Parse(format), SampleScreenHeight, panel, display?.Top1, fontScales, region2Top, notationFactor);
            pages = (bodies, labels, fontScales);
        }
        if (_songPages.Count >= 4) _songPages.Clear();
        _songPages.Add(key, pages);
        return pages;
    }

    private (int Count, IReadOnlyList<string> Labels) BuildLyricsPageModel(LiveQueueItem? item)
    {
        var paginated = IsLyricsPaginated(item);
        if (!paginated)
        {
            return (0, Array.Empty<string>());
        }

        if (IsPagedText(item!))
            return (GetTextFilePages(item!).Count, Array.Empty<string>());
        if (GetSongPages(item!) is { } songPages) return (songPages.Bodies.Count, songPages.Labels);

        // 성경 본문은 인용부호 »…« 가 코드 마커로 오인돼 절 수가 어긋나지 않도록 분할 전 보호한다(본문 추출과 동일 규칙).
        var lyrics = GuardBibleNotation(item!);
        // 이중 언어([region 2]) 곡·성경은 영역-인식 페이지 수(GetRegionPages)를 쓴다 — [region 2] 가 절 경계로
        // 오인돼 절 수가 부풀던 문제 해소. 단일 영역은 기존 ToVersePages(Sequence 적용) 경로 그대로(무회귀).
        var dual = LyricsDisplayFormatter.HasRegion2(lyrics);
        var count = dual
            ? LyricsDisplayFormatter.GetRegionPages(lyrics, item!.Sequence).Count
            : LyricsDisplayFormatter.ToVersePages(lyrics, item!.Sequence).Count;

        // 페이지별 절 라벨(절 점프 근거). 단일 영역은 GetSectionLabels, 이중 언어는 region-aware 라벨을 쓰되
        // 페이지 수와 1:1 정렬될 때만 채운다(라벨 없는 머리말 등으로 어긋나면 비워 점프 비활성 — 잘못된 점프 방지).
        // 성경 본문엔 [라벨] 마커가 없어 라벨 목록은 비고(절 점프 바 없음), 이전/다음 절 이동만 동작한다.
        if (!dual)
        {
            return (count, LyricsDisplayFormatter.GetSectionLabels(lyrics, item!.Sequence));
        }

        var regionLabels = LyricsDisplayFormatter.GetRegionSectionLabels(lyrics, item!.Sequence);
        return (count, regionLabels.Count == count ? regionLabels : Array.Empty<string>());
    }

    // 절 수·본문 계산 전 항목 본문을 정리한다. 성경은 코드 마커(») 규약을 안 쓰므로 인용부호 »…« 를 보호 문자로
    // 임시 치환해 절 경계·본문이 잘리지 않게 한다. 곡 등 다른 항목은 원본 그대로(무회귀).
    private static string? GuardBibleNotation(LiveQueueItem item)
        => LiveItemKindMatcher.IsBible(item.Kind)
            ? LyricsDisplayFormatter.GuardLiteralNotation(item.Lyrics)
            : item.Lyrics;

    // 절 단위로 페이지네이션되는(가사/구절 본문이 있는) 항목인지 — 곡과 성경. 본문 계산·절 이동·위치 라벨의 공통 판정.
    private static bool IsLyricsPaginated(LiveQueueItem? item)
        => item is not null
            && (LiveItemKindMatcher.IsSong(item.Kind)
                || LiveItemKindMatcher.IsBible(item.Kind)
                || IsPagedText(item))
            && !string.IsNullOrEmpty(item.Lyrics);

    // Text that flows over screens as a text file's does: text files, and the info-screen (I) and Word (W) rows, which
    // FrmMain pages as it pages any lyrics (gfSlides.BuildSlides, GetOneScreen); a blank line ends a screen.
    // The notice sent at once from the info-screen window (PublishNotice) stays one screen, as before.
    private static bool IsPagedText(LiveQueueItem item)
        => IsExternalTextFileItem(item)
            || LiveItemKindMatcher.IsNotice(InferLegacyKind(item)) && item.Id != LiveItemKinds.NoticeLiveId;

    // 페이지 라벨에서 중복을 제거(첫 등장 순서)해 점프 버튼 목록을 만든다.
    private void RebuildAvailableSectionLabels()
    {
        AvailableSectionLabels.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var label in _pageLabels)
        {
            if (!string.IsNullOrEmpty(label) && seen.Add(label))
            {
                AvailableSectionLabels.Add(label);
            }
        }

        JumpToLyricsSectionCommand.NotifyCanExecuteChanged();
        JumpToOutputLyricsSectionCommand.NotifyCanExecuteChanged();
        GoToPreviewLyricsPageCommand.NotifyCanExecuteChanged();
        GoToOutputLyricsPageCommand.NotifyCanExecuteChanged();
        GoToLastPreviewLyricsPageCommand.NotifyCanExecuteChanged();
        GoToLastOutputLyricsPageCommand.NotifyCanExecuteChanged();
    }

    private void RebuildPreviewLyricsPages()
    {
        var item = PreviewItem;
        ReplaceLyricsPageCards(
            PreviewLyricsPages,
            BuildLyricsPageCards(item, IsLyricsPaginated(item) ? LyricsPageIndex : 0, preview: true));
        OnPropertyChanged(nameof(HasPreviewLyricsPages));
        OnPropertyChanged(nameof(PreviewLyricsText));
        OnPropertyChanged(nameof(HasPreviewLyricsText));
        GoToPreviewLyricsPageCommand.NotifyCanExecuteChanged();
        GoToLastPreviewLyricsPageCommand.NotifyCanExecuteChanged();
    }

    private void RebuildOutputLyricsPages()
    {
        var item = GetOutputLyricsCardItem();
        var currentPage = item is not null && IsLyricsPaginated(item)
            ? GetOutputLyricsPageIndex(item)
            : 0;
        ReplaceLyricsPageCards(OutputLyricsPages, BuildLyricsPageCards(item is null ? null : ApplyOutputScript(item), currentPage));
        OnPropertyChanged(nameof(HasOutputLyricsPages));
        GoToOutputLyricsPageCommand.NotifyCanExecuteChanged();
        GoToLastOutputLyricsPageCommand.NotifyCanExecuteChanged();
    }

    private static void ReplaceLyricsPageCards(
        ObservableCollection<OperatorLyricsPageCard> target,
        IReadOnlyList<OperatorLyricsPageCard> source)
    {
        target.Clear();
        foreach (var card in source)
        {
            target.Add(card);
        }
    }

    private OperatorLyricsPageCard[] BuildLyricsPageCards(LiveQueueItem? item, int currentPage, bool preview = false)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.Lyrics))
        {
            return [];
        }

        if (!IsLyricsPaginated(item))
        {
            return
            [
                new OperatorLyricsPageCard(
                    0,
                    "",
                    "",
                    item.Lyrics,
                    true),
            ];
        }

        var (Count, Labels) = BuildLyricsPageModel(item);
        if (Count == 0)
        {
            return [];
        }

        var clamped = Math.Clamp(currentPage, 0, Count - 1);
        var textAt = PrepareLyricsPageText(item, preview);
        var cards = new OperatorLyricsPageCard[Count];
        for (var index = 0; index < Count; index++)
        {
            var label = Labels.Count > index && !string.IsNullOrWhiteSpace(Labels[index])
                ? Labels[index]
                : (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            cards[index] = new OperatorLyricsPageCard(
                index,
                label,
                $"{index + 1}/{Count}",
                textAt(index),
                index == clamped)
            {
                SectionHeading = index < Labels.Count && (index == 0 || Labels[index] != Labels[index - 1])
                    ? Labels[index] : string.Empty,
            };
        }

        return cards;
    }

    private LiveQueueItem? GetOutputLyricsCardItem()
    {
        if (GetOutputLyricsNavigationItem() is { } paginated)
        {
            return paginated;
        }

        return OutputItem is not null
            && !IsPowerPointItem(OutputItem)
            && !IsMediaItem(OutputItem)
            && !string.IsNullOrWhiteSpace(OutputLyricsText)
            ? OutputItem
            : null;
    }

    private void GoToPreviewLyricsPage(int target)
    {
        if (!CanGoToPreviewLyricsPage(target))
        {
            return;
        }

        if (!IsLyricsPaginated(PreviewItem) || target == LyricsPageIndex)
        {
            return;
        }

        LyricsPageIndex = target;
        StatusText = LyricsPageCount > 1
            ? UiText.Format("MainViewModel", "LyricsVersePosition", LyricsPageIndex + 1, LyricsPageCount)
            : StatusText;
        NotifyCommandStates();
    }

    private bool CanGoToPreviewLyricsPage(int target)
        => target >= 0 && target < PreviewLyricsPages.Count;

    private void GoToLastPreviewLyricsPage()
    {
        var target = PreviewLyricsPages.Count - 1;
        if (target >= 0)
        {
            GoToPreviewLyricsPage(target);
        }
    }

    private void GoToOutputLyricsPage(int target)
    {
        if (!CanGoToOutputLyricsPage(target))
        {
            return;
        }

        if (GetOutputLyricsNavigationItem() is null)
        {
            RebuildOutputLyricsPages();
            return;
        }

        MoveOutputLyricsPage((_, _) => target);
    }

    private bool CanGoToOutputLyricsPage(int target)
        => target >= 0 && target < OutputLyricsPages.Count;

    private void GoToLastOutputLyricsPage()
    {
        var target = OutputLyricsPages.Count - 1;
        if (target >= 0)
        {
            GoToOutputLyricsPage(target);
        }
    }

    // Preview 절 라벨로 직접 점프 — 그 라벨의 첫 페이지로 이동한다.
    // FrmMain PreviewItem/OutputItem 분리와 같이, 이 Preview 명령은 live Output 을 즉시 갱신하지 않는다.
    private void JumpToLyricsSection(string? label)
    {
        var index = IndexOfPageLabel(label);
        if (index < 0)
        {
            return; // 없는 라벨은 무시(이동 없음).
        }

        LyricsPageIndex = index;
        StatusText = LyricsPageCount > 1
            ? UiText.Format("MainViewModel", "LyricsVersePosition", LyricsPageIndex + 1, LyricsPageCount)
            : StatusText;
    }

    // 점프 가능 여부 — 비어 있지 않은 라벨이 현재 곡의 페이지 라벨에 존재할 때만.
    private bool CanJumpToLyricsSection(string? label) => IndexOfPageLabel(label) >= 0;

    // 라벨의 첫 페이지 인덱스(대소문자 무시). 없으면 -1. 점프/CanExecute 공통.
    private int IndexOfPageLabel(string? label) => IndexOfPageLabel(_pageLabels, label);

    private static int IndexOfPageLabel(IReadOnlyList<string> labels, string? label)
    {
        if (string.IsNullOrEmpty(label))
        {
            return -1;
        }

        for (var i = 0; i < labels.Count; i++)
        {
            // Page labels are the heading text ("chorus"); the verse keys send the short token ("c").
            if (LyricsDisplayFormatter.MatchesSection(labels[i], label))
            {
                return i;
            }
        }

        return -1;
    }

    // Preview 다음 절로 이동 — Output 은 Output 전용 명령으로만 이동한다.
    private void NextLyricsPage()
    {
        LyricsPageIndex++;
        StatusText = LyricsPageCount > 1
            ? UiText.Format("MainViewModel", "LyricsVersePosition", LyricsPageIndex + 1, LyricsPageCount)
            : StatusText;
    }

    private bool CanGoNextLyricsPage()
        => LyricsPageCount > 1 && LyricsPageIndex < LyricsPageCount - 1;

    // 이전 절로 이동.
    private void PreviousLyricsPage()
    {
        LyricsPageIndex--;
        StatusText = LyricsPageCount > 1
            ? UiText.Format("MainViewModel", "LyricsVersePosition", LyricsPageIndex + 1, LyricsPageCount)
            : StatusText;
    }

    private bool CanGoPreviousLyricsPage()
        => LyricsPageCount > 1 && LyricsPageIndex > 0;

    // 자동 회전 토글(레거시 Auto Rotate) — 라이브 중 절/슬라이드를 일정 간격으로 자동 전환.
    // 실제 타이머는 View(코드비하인드)가 IsAutoRotating 변화를 보고 구동하고, 매 tick 에 AdvanceAutoRotation 을 부른다.
    private void ToggleAutoRotate()
    {
        IsAutoRotating = !IsAutoRotating;
        StatusText = IsAutoRotating ? UiText.Format("MainViewModel", "AutoRotateOn", AutoRotateIntervalSeconds) : UiText.Get("MainViewModel", "AutoRotateOff");
    }

    /// <summary>
    /// 자동 회전 한 스텝(View 타이머가 매 간격마다 호출).
    /// 먼저 현재 항목 안에서 "다음 절/슬라이드"가 남아 있으면 그것부터 진행한다(모든 모드 공통).
    /// 현재 항목의 끝(마지막 절/슬라이드 또는 회전할 내부 페이지가 없음)에 다다르면 모드별로 마무리한다
    /// (OneRepeat=같은 항목 순환, One=정지, Group=다음 항목/끝이면 정지, GroupRepeat=다음 항목/끝이면 첫 항목으로).
    /// 라이브가 아니거나 현재 라이브 항목을 큐에서 찾을 수 없으면 아무것도 하지 않는다.
    /// </summary>
    public void AdvanceAutoRotation()
    {
        if (_session.Current.State != LiveState.Active) return;
        if (GetLiveQueueItem() is not { } item) return;
        bool newText = RereadTextRow(item, toOutput: true, step: true);

        // 1) live Output 항목 안에 다음 슬라이드가 남아 있으면 그것부터(끝 슬라이드면 통과해 2)로).
        if (IsPowerPointItem(item) && IsOutputPowerPointSlideNavReady())
        {
            if (OutputPowerPoint.SlideNumber < OutputPowerPoint.SlideCount)
            {
                _ = GoToOutputSlideAsync(OutputPowerPoint.SlideNumber + 1);
                return;
            }
        }
        // 1) live 곡·성경 항목은 절 단위로 — 다음 절이 남아 있으면 그것부터(마지막 절이면 통과해 2)로).
        else if (IsLyricsPaginated(item))
        {
            var (Count, Labels) = BuildLyricsPageModel(item);
            if (Count > 1 && _session.Current.CurrentLyricsPageIndex + 1 < Count)
            {
                PublishOutputLyricsPage(item, _session.Current.CurrentLyricsPageIndex + 1, Count);
                return;
            }
        }

        // 2) 현재 항목의 끝 — 자동 회전 모드에 따라 마무리.
        HandleAutoRotationItemEnd(item, newText);
    }

    // 현재 항목의 마지막 절/슬라이드(또는 회전할 내부 페이지 없음)에 다다랐을 때 모드별 동작.
    private void HandleAutoRotationItemEnd(LiveQueueItem item, bool newText)
    {
        switch (ActiveAutoRotateMode)
        {
            case AutoRotateMode.OneRepeat:
                // 같은 항목 첫 절/슬라이드로 순환(기존 기본 동작 — 무회귀).
                RewindCurrentItemToStart(item, newText);
                break;
            case AutoRotateMode.One:
                // 한 항목만 — 끝까지 가면 자동 회전을 멈춘다(반복·항목 이동 없음).
                IsAutoRotating = false;
                StatusText = UiText.Get("MainViewModel", "AutoRotateDoneItem");
                // FrmLaunchShow TimerRotate: a rotation with no next target ends on the gap screen.
                if (CanShowGapItem()) _ = ShowGapItemAsync();
                break;
            case AutoRotateMode.Group:
                // 다음 예배 순서 항목으로; 마지막 항목이면 멈춘다.
                if (!TryAdvanceAutoRotationToNextItem())
                {
                    IsAutoRotating = false;
                    StatusText = UiText.Get("MainViewModel", "AutoRotateDoneGroup");
                    if (CanShowGapItem()) _ = ShowGapItemAsync();
                }
                break;
            case AutoRotateMode.GroupRepeat:
                // 다음 항목으로; 마지막 항목이면 첫 항목으로 돌아가 계속 순환.
                if (!TryAdvanceAutoRotationToNextItem())
                {
                    RewindAutoRotationToFirstItem();
                }
                break;
        }
    }

    // 같은 항목의 첫 절/슬라이드로 되돌려 다시 송출(OneRepeat 순환). 단일 페이지 항목은 되돌릴 게 없어 그대로.
    // newText: a text file that has one page now, which the audience has not seen yet.
    private void RewindCurrentItemToStart(LiveQueueItem item, bool newText = false)
    {
        if (IsPowerPointItem(item) && IsOutputPowerPointSlideNavReady() && OutputPowerPoint.SlideCount > 1)
        {
            _ = GoToOutputSlideAsync(1);
        }
        else if (IsLyricsPaginated(item))
        {
            var (Count, Labels) = BuildLyricsPageModel(item);
            if (Count > 1 || newText)
            {
                PublishOutputLyricsPage(item, 0, Count);
            }
        }
    }

    // 다음 예배 순서 항목으로 이동해 송출. 다음 항목이 있으면 true, 마지막(다음 없음)이면 false.
    // 자동 회전은 live Output 항목 기준으로 다음을 계산하고, 선택은 송출할 다음 항목으로만 이동한다.
    private bool TryAdvanceAutoRotationToNextItem()
    {
        var live = GetLiveQueueItem();
        if (live is null) return false;
        var index = Queue.IndexOf(live);
        if (index < 0 || index + 1 >= Queue.Count) return false;

        PublishRotationRow(Queue[index + 1]);
        return true;
    }

    // 첫 항목으로 돌아가 송출(GroupRepeat 순환). 큐가 비면 아무것도 안 한다.
    private void RewindAutoRotationToFirstItem()
    {
        if (Queue.Count == 0) return;
        PublishRotationRow(Queue[0]);
    }

    // The selection can stand on the row already ("next item after a send"). A library or Bible preview shown since then
    // stays in that case, and the timer would send that.
    private void PublishRotationRow(LiveQueueItem row)
    {
        SelectedItem = row;
        ShowWorshipSelectionPreview();
        PublishSelectedItem(autoAdvance: false);
    }

    public bool IsNoRotateChecked => !IsAutoRotating;

    /// <summary>FrmMain Main_RotateStyle dropdown items in legacy order.</summary>
    public IReadOnlyList<AutoRotateModeOption> AutoRotateModeOptions { get; } =
    [
        new("Main_Rotate0", UiText.Get("MainViewModel", "AutoRotateOne"), "0", AutoRotateMode.One),
        new("Main_Rotate1", UiText.Get("MainViewModel", "AutoRotateOneRepeat"), "1", AutoRotateMode.OneRepeat),
        new("Main_Rotate2", UiText.Get("MainViewModel", "AutoRotateGroup"), "2", AutoRotateMode.Group),
        new("Main_Rotate3", UiText.Get("MainViewModel", "AutoRotateGroupRepeat"), "3", AutoRotateMode.GroupRepeat),
    ];

    /// <summary>자동 회전 모드 선택(콤보 양방향 바인딩). 바뀌면 설정에 저장하고 인스펙터 표시를 동기화한다.</summary>
    public AutoRotateMode AutoRotateModeInput
    {
        get => ActiveAutoRotateMode;
        set
        {
            if (value == ActiveAutoRotateMode)
            {
                return;
            }

            _settings.Set(AxicultusSettingKeys.AutoRotateMode, value);
            ActiveAutoRotateMode = value;
        }
    }

    // 모드가 다른 경로(설정 동기화 등)로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveAutoRotateModeChanged(AutoRotateMode value) => OnPropertyChanged(nameof(AutoRotateModeInput));

    /// <summary>대기 화면(Gap) 모드 콤보의 (한글 라벨 → 모드) 목록 — 출력 메뉴에서 빠르게 고른다.</summary>
    public IReadOnlyList<KeyValuePair<string, GapItemMode>> GapItemModeOptions { get; } =
    [
        new(UiText.Get("MainViewModel", "GapModeNone"), GapItemMode.None),
        new(UiText.Get("MainViewModel", "GapModeBlack"), GapItemMode.Black),
        new(UiText.Get("MainViewModel", "GapModeDefault"), GapItemMode.Default),
        new(UiText.Get("MainViewModel", "GapModeLogo"), GapItemMode.User),
    ];

    /// <summary>대기 화면(Gap) 모드 선택(콤보 양방향). 바뀌면 설정에 저장(출력이 라이브 갱신)하고 Active 동기화.</summary>
    public GapItemMode GapItemModeInput
    {
        get => ActiveGapItemOption;
        set
        {
            if (value == ActiveGapItemOption)
            {
                return;
            }

            _settings.Set(AxicultusSettingKeys.GapItemOption, value);
            ActiveGapItemOption = value;
            var label = GapItemModeOptions.FirstOrDefault(o => o.Value == value).Key;
            StatusText = UiText.Format("MainViewModel", "GapModeStatus", (string.IsNullOrEmpty(label) ? value.ToString() : label));
        }
    }

    // 모드가 다른 경로(설정 창 등)로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveGapItemOptionChanged(GapItemMode value) => OnPropertyChanged(nameof(GapItemModeInput));

    /// <summary>FrmMain G key: temporarily disables the current Gap item mode, then restores it on the next press.</summary>
    public void ToggleGapItemOption()
    {
        if (ActiveGapItemOption == GapItemMode.None)
        {
            var restore = _alternateGapItemOption;
            _alternateGapItemOption = GapItemMode.None;
            GapItemModeInput = restore;
        }
        else
        {
            _alternateGapItemOption = ActiveGapItemOption;
            GapItemModeInput = GapItemMode.None;
        }

        StatusText = ActiveGapItemOption == GapItemMode.None
            ? UiText.Get("MainViewModel", "GapItemOff")
            : UiText.Format("MainViewModel", "GapItemRestored", GapItemModeOptions.FirstOrDefault(o => o.Value == ActiveGapItemOption).Key ?? ActiveGapItemOption.ToString());
    }

    /// <summary>대기 화면(Gap) 전환 페이드 사용을 켜고 끈다(출력 메뉴 토글). 설정 저장 → 출력 라이브 갱신.</summary>
    public void ToggleGapItemUseFade()
    {
        var next = !ActiveGapItemUseFade;
        _settings.Set(AxicultusSettingKeys.GapItemUseFade, next);
        ActiveGapItemUseFade = next;
        StatusText = next ? UiText.Get("MainViewModel", "GapFadeOn") : UiText.Get("MainViewModel", "GapFadeOff");
    }

    /// <summary>
    /// 대기 화면(Gap) "로고" 모드에서 쓸 이미지 경로를 설정한다(출력 메뉴 → 파일 선택은 View). 비우면 로고를 지운다.
    /// 로고를 고르면 모드도 "로고"(User)로 자동 전환해 바로 보이게 한다. 경로/모드 모두 설정 저장 → 출력 라이브 갱신.
    /// </summary>
    public void SetGapItemLogoFile(string? path)
    {
        var logo = string.IsNullOrWhiteSpace(path) ? string.Empty : path.Trim();
        _settings.Set(AxicultusSettingKeys.GapItemLogoFile, logo);
        ActiveGapItemLogoFile = logo;

        if (logo.Length == 0)
        {
            StatusText = UiText.Get("MainViewModel", "GapLogoCleared");
            return;
        }

        // 로고를 골랐으면 보이도록 모드도 "로고"로 전환(없음/검정이면 로고가 안 보이므로 운영자 의도대로).
        if (ActiveGapItemOption != GapItemMode.User)
        {
            GapItemModeInput = GapItemMode.User;
        }

        StatusText = UiText.Format("MainViewModel", "GapLogoSet", System.IO.Path.GetFileName(logo));
    }

    /// <summary>
    /// 선택된 큐 항목의 종류에 따라 콘텐츠를 적재한다:
    ///  - PowerPoint 항목 → 썸네일 렌더(PowerPoint.LoadAsync), 그 외 → PPT 미리보기 비움.
    ///  - Media 항목 → 미디어 재생 VM 에 Load(MediaPlaybackRequest).
    /// 곡 가사는 항목(LiveQueueItem.Lyrics)이 직접 들고 있어 바인딩으로 표시되므로 여기서 추가 적재 불필요.
    /// </summary>
    public async Task PreviewExternalPowerPointSourceAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            StatusText = UiText.Get("MainViewModel", "PreviewPowerPointPathEmpty");
            NotifyCommandStates();
            return;
        }

        var item = CreateExternalFileItem(filePath, LiveItemKinds.PowerPoint);
        _sourcePreviewItem = item;
        RefreshLyricsPages(item);
        UpdateContentTabForItem(item);
        NotifyPreviewItemProperties();

        try
        {
            var (renderWidth, renderHeight) = ResolvePptRenderSize();
            await PowerPoint.LoadAsync(filePath, 1, renderWidth, renderHeight).ConfigureAwait(true);
            EnsurePowerPointThumbnails(PowerPoint, filePath);

            StatusText = UiText.Format("MainViewModel", "PreviewPowerPoint", item.Title);
        }
        catch (Exception ex)
        {
            StatusText = UiText.Format("MainViewModel", "PreviewPowerPointLoadFailed", ex.Message);
        }
        finally
        {
            NotifyPreviewItemProperties();
            NotifyCommandStates();
        }
    }

    private void NotifyPreviewItemProperties()
    {
        NotifyItemFormattingProperties();
        OnPropertyChanged(nameof(PreviewItemInfoText));
        OnPropertyChanged(nameof(PreviewNavigationPositionLabel));
        NotifyPreviewPanelDisplayProperties();
        OnPropertyChanged(nameof(PreviewVisualSource));
        OnPropertyChanged(nameof(PreviewVisualFillMode));
        OnPropertyChanged(nameof(PreviewVisualSlideNumber));
        OnPropertyChanged(nameof(PreviewVisualTitle));
        OnPropertyChanged(nameof(PreviewVisualKind));
        OnPropertyChanged(nameof(HasPreviewVisualSource));
        OnPropertyChanged(nameof(HasNextPicture));
    }

    private int _itemContentGeneration;

    // deckSlide: the slide a deck is shown at (its row's own, or the first, when null).
    public async Task ApplySelectedItemContentAsync(LiveQueueItem? item, int? deckSlide = null)
    {
        // fire-and-forget(OnSelectedItemChanged)로 호출되므로 예외가 새면 unobserved 가 된다.
        // 안전 불변식을 호출 메서드 안에서 봉인.
        try
        {
            if (await LoadWordTextAsync(item).ConfigureAwait(true) is { } loaded && !ReferenceEquals(loaded, item)) return;
            var generation = ++_itemContentGeneration;
            if (item is { Kind: LiveItemKinds.PowerPoint, ContentPath: { Length: > 0 } pptPath })
            {
                var slide = deckSlide ?? (item.SlideNumber <= 0 ? 1 : item.SlideNumber);
                var (renderWidth, renderHeight) = ResolvePptRenderSize();
                if (await PowerPoint.LoadAsync(pptPath, slide, renderWidth, renderHeight).ConfigureAwait(true) == Rendering.PowerPointLoadResult.Failed && deckSlide is > 1)
                    await PowerPoint.LoadAsync(pptPath, 1, renderWidth, renderHeight).ConfigureAwait(true); // (saved with fewer slides meanwhile)
                // A slow deck render must not unload the media of an item selected in the meantime.
                if (generation != _itemContentGeneration) return;

                EnsurePowerPointThumbnails(PowerPoint, pptPath);
            }
            else
            {
                PowerPoint.Clear();
            }

            LoadSelectedMedia(ClipOf(item));
        }
        catch (Exception ex)
        {
            StatusText = UiText.Format("MainViewModel", "ItemContentLoadFailed", ex.Message);
        }
    }

    private MediaPlaybackRequest? ClipOf(LiveQueueItem? item)
        => item is { Kind: LiveItemKinds.Media, ContentPath: { Length: > 0 } path } ? GetItemMediaRequest(item, path) : null;

    private MediaPlaybackRequest? UnlessLoaded(MediaPlaybackRequest? clip)
        => string.Equals(clip?.Source, Media.Source, StringComparison.OrdinalIgnoreCase) ? null : clip;

    // The item the media page is about. (While only the order may be sent, a file from outside it is no clip to play: PreviewMediaSource.)
    private LiveQueueItem? PageItem => OnlyOrderAllowed ? SelectedItem : PreviewItem;

    // a143: another clip than the selected one was started: the page stays the selected one's.
    private void KeepPageOnSelectedClip()
    {
        if (Media.IsPlayingOrPaused) Media.Waiting = UnlessLoaded(ClipOf(PageItem));
    }

    // a128: another item is live, or the list changed: what that means for the video that was sent.
    private void SettleSentVideo()
    {
        if (Media.State == MediaPlaybackState.Playing)
        {
            // (it plays on over another live item: it is that moment's clip, not its own row's. Paused then, it stands there)
            if (IsClipSetAside) Media.MarkSent(null);
            return;
        }
        if (!IsClipSetAside) return;
        // It waits for its row. When the list does not have that row (any more), it is let go, and its file with it.
        if (!Queue.Any(row => row.Id == Media.SentFor)) Media.Unload();
        else Media.Waiting ??= UnlessLoaded(ClipOf(PageItem));
    }

    // selected: the clip of the row or file that is selected; null for one that has none.
    private void LoadSelectedMedia(MediaPlaybackRequest? selected)
    {
        // a128: a selection alone never takes a video from the row it was sent for, whether that row is live or comes back later.
        // There is one player: only while the video is set aside does another clip that is selected get it (its length is read).
        // (The live row's own clip is loaded again, for the row's media options: the picture and the place stay.)
        bool ownClip = selected is not null && UnlessLoaded(selected) is null && PreviewItem?.Id == Media.SentFor;
        bool sentVideoStays = IsShowRunning && Media.HasSentVideo && !ownClip && (selected is null || !IsClipSetAside);
        // a143: the page is the selected clip's, also while another one plays or is paused: that one has the output's strip.
        Media.Waiting = UnlessLoaded(selected); // (loaded below, it waits no more)
        if (Media.IsOutputPlayerVisible) return;
        // FrmMain drives its media player from the live item, never from the list selection: media or a
        // camera that is playing or paused stays on screen when another row is selected.
        if (sentVideoStays || (Media.IsPlayingOrPaused && !IsClipSetAside)) return;
        if (selected is not null) Media.Load(selected);
        // 다른 종류 항목으로 넘어가면 직전 미디어를 완전히 내린다 — PPT.Clear 와 대칭.
        // Stop(정지 후 첫 프레임 잔류)이 아니라 Unload 라야 출력 창에서 영상이 사라지고
        // 그 아래 가사/타이틀이 다시 보인다(출력 패리티). 이미 비어 있으면 내부에서 무시.
        else Media.Unload();
    }

    private bool CanPlaySelectedWorshipMedia()
        => SelectedItem is not null;

    private bool CanPlaySelectedWorshipMediaOnOutput()
        => CanPlaySelectedWorshipMedia();

    private bool CanPlayOutputMedia()
        => TryGetOutputStripMedia(out _, out _) || GetOutputNavigationItem() is { } item && HasOwnMediaFile(item); // (missing: the press names it)

    // a123: a media row plays its own file or nothing: the default media is for items that have none of their own.
    private static bool HasOwnMediaFile(LiveQueueItem item)
        => IsMediaItem(item) && !string.IsNullOrWhiteSpace(item.ContentPath) && !MediaPlaybackService.IsCameraSource(item.ContentPath);

    private string LiveStatusOf(LiveQueueItem item) => SentStatus(item, UiText.Format("MainViewModel", "LiveStatus", item.Title, OutputAreaNote));

    // a141: a missing file is named at each send, also while the output is hidden. (With no show an item is only prepared.)
    private string SentStatus(LiveQueueItem item, string usual)
        => _session.Current.State == LiveState.Hidden && IsOutputDisabled ? UiText.Get("MainViewModel", "OutputDisabled") // (refused)
            : _session.Current.State != LiveState.Off && HasOwnMediaFile(item) && !TryResolveExistingFile(item.ContentPath, out _)
                ? UiText.Format("MainViewModel", "OutputMediaNotFound", MissingMediaName(item)) : usual;

    private static string MissingMediaName(LiveQueueItem item) => HasOwnMediaFile(item) ? item.ContentPath! : item.Title;

    // a141: a video or a camera that plays or is paused on the output monitor, for whatever item.
    private bool IsClipOnOutput => Media.IsPlayingOrPaused && !Media.HasSoundFile && !IsClipSetAside;

    // a141: what the output media strip is about: the clip on the output monitor, else the output item's medium. (In a show the live
    // item's own medium comes first, also while another clip plays over it.) No item: the clip is no row's of the list.
    private bool TryGetOutputStripMedia(out LiveQueueItem? item, out string mediaPath)
    {
        bool hasOwn = TryGetOutputMediaContext(out item!, out mediaPath);
        if (!IsClipOnOutput || (hasOwn && (IsShowRunning || IsLoaded(mediaPath)))) return hasOwn;
        mediaPath = Media.Source;
        item = Queue.FirstOrDefault(row => IsLoaded(row.ContentPath));
        return true;
    }

    private bool IsLoaded(string? path) => string.Equals(path, Media.Source, StringComparison.OrdinalIgnoreCase);

    private bool TryGetOutputMediaContext(out LiveQueueItem item, out string mediaPath)
    {
        item = null!;
        mediaPath = string.Empty;

        if (GetOutputNavigationItem() is not { } outputItem)
        {
            return false;
        }

        var resolved = TryResolveWorshipOutputMediaPathForDisplay(outputItem);
        if (string.IsNullOrWhiteSpace(resolved))
        {
            return false;
        }

        item = outputItem;
        mediaPath = resolved;
        return true;
    }

    private string? TryResolveWorshipOutputMediaPathForDisplay(LiveQueueItem item)
    {
        if (IsMediaItem(item) && TryResolveExistingFile(item.ContentPath, out var directMediaPath))
        {
            return directMediaPath;
        }

        if (HasOwnMediaFile(item)) return null;

        if (TryGetExplicitItemMedia(item, out var specificMediaPath))
        {
            return specificMediaPath;
        }

        if (TryResolveDefaultMediaPath(out var defaultMediaPath))
        {
            return defaultMediaPath;
        }

        if (!string.IsNullOrWhiteSpace(item.ContentPath)
            && IsSupportedWorshipOutputMediaFile(item.ContentPath)
            && TryResolveExistingFile(item.ContentPath, out var contentMediaPath))
        {
            return contentMediaPath;
        }

        return TryFindWorshipOutputMediaByTitleForDisplay(item.Title);
    }

    private string? TryFindWorshipOutputMediaByTitleForDisplay(string title)
    {
        var root = ResolveWorshipOutputMediaRoot();
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var extensions = WorshipOutputMediaExtensions;
        foreach (var extension in extensions)
        {
            var direct = Path.Combine(root, $"{title}{extension}");
            if (File.Exists(direct))
            {
                return direct;
            }
        }

        var normalizedTitle = NormalizeWorshipMediaLookupName(title);
        if (string.IsNullOrWhiteSpace(normalizedTitle))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
                .Where(file => extensions.Contains(Path.GetExtension(file)))
                .FirstOrDefault(file => string.Equals(
                    NormalizeWorshipMediaLookupName(Path.GetFileNameWithoutExtension(file)),
                    normalizedTitle,
                    StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private void PlaySelectedWorshipMedia()
    {
        if (SelectedItem is not { } item)
        {
            StatusText = UiText.Get("MainViewModel", "SelectItemToPlay");
            return;
        }

        var mediaPath = ResolveWorshipOutputMediaPath(item);
        // a126: "no medium" of the row or the list (Axicultuss writes it into every list without one) still leaves the file of the title.
        if (mediaPath is null && !IsMediaItem(item) && GetItemMediaOptions(item).Mode == 0) mediaPath = FindWorshipOutputMediaByTitle(item.Title);
        if (string.IsNullOrWhiteSpace(mediaPath))
        {
            StatusText = UiText.Format("MainViewModel", "MediaFileNotFound", MissingMediaName(item));
            return;
        }

        if (MediaPlaybackService.IsCameraSource(mediaPath))
        {
            StatusText = UiText.Get("MainViewModel", "CameraOpensInOutput");
            return;
        }

        // a126: a sound file, the row's own or one linked to a song, plays here, from its start. There is one player: while the audience has
        // something of it, and for a file it cannot open, the sound goes to Windows' player as a video does.
        if (InferMediaType(mediaPath) == "Audio" && !IsPlayerTheAudiences)
        {
            _rowSound = null;
            LoadOrApplyItemOptions(GetItemMediaRequest(item, mediaPath), newStart: true);
            if (Media.RestartCommand.CanExecute(null)) Media.RestartCommand.Execute(null);
            if (Media.State != MediaPlaybackState.Failed)
            {
                _rowSound = mediaPath;
                StatusText = UiText.Format("MainViewModel", "MediaPlaying", Path.GetFileName(mediaPath));
                NotifyCommandStates();
                return;
            }
        }

        OpenInWindowsPlayer(mediaPath);
    }

    // The sound file the last double click or Play Media started here, until the player's state changes: a file that cannot be
    // decoded fails only after the press.
    private string? _rowSound;

    // The player holds the camera, a video that plays or is paused, the live row's video also when it only stands there, or the live
    // item's own sound. (Not a sent video that waits for its row, and not a sound the operator started beside the live item.)
    private bool IsPlayerTheAudiences => Media.HasSoundFile
        ? Media.IsPlayingOrPaused && !Media.IsByHand && PlayerRow is { } live && IsOutputMediaOf(live)
        : !IsClipSetAside && (Media.IsPlayingOrPaused || (IsShowRunning && Media.HasSentVideo));

    // The live item's own medium. (A sound that is not is the operator's: it plays beside the live item, a141.)
    private bool IsLoadedTheLiveItems => PlayerRow is { } live && HasOwnMedium(live) && IsOutputMediaOf(live);

    // The live item, whose medium the player may hold.
    private LiveQueueItem? PlayerRow => !IsShowRunning ? null : OutputItem?.Id == _liveItemId ? OutputItem : LiveRow;

    private void OpenInWindowsPlayer(string mediaPath)
    {
        try
        {
            if (_worshipMediaLauncher(mediaPath))
            {
                StatusText = UiText.Format("MainViewModel", "MediaPlaying", Path.GetFileName(mediaPath));
            }
            else
            {
                StatusText = UiText.Format("MainViewModel", "MediaOpenFailed", mediaPath);
            }
        }
        catch (Exception ex)
        {
            StatusText = UiText.Format("MainViewModel", "MediaOpenFailed", ex.Message);
        }

        NotifyCommandStates();
    }

    public bool CanEditSelectedExternalWorshipItem
        => SelectedItem is { } item
           && (IsPowerPointItem(item) || IsMediaItem(item) || IsWordFileRow(item))
           && !string.IsNullOrWhiteSpace(item.ContentPath);

    public bool EditSelectedExternalWorshipItem()
    {
        if (SelectedItem is not { } item || !(IsPowerPointItem(item) || IsMediaItem(item) || IsWordFileRow(item)))
        {
            StatusText = UiText.Get("MainViewModel", "SelectExternalItemToEdit");
            NotifyCommandStates();
            return false;
        }

        var label = IsPowerPointItem(item) ? "PowerPoint" : IsWordFileRow(item) ? "Word" : UiText.Get("MainViewModel", "KindMedia");
        if (string.IsNullOrWhiteSpace(item.ContentPath))
        {
            StatusText = UiText.Format("MainViewModel", "ExternalFilePathEmpty", label, item.Title);
            NotifyCommandStates();
            return false;
        }

        if (!TryResolveExistingFile(item.ContentPath, out var resolvedPath))
        {
            StatusText = UiText.Format("MainViewModel", "ExternalFileNotFound", label, MediaPlaybackService.HideCameraToken(item.ContentPath));
            NotifyCommandStates();
            return false;
        }

        try
        {
            if (_worshipItemEditLauncher(resolvedPath))
            {
                StatusText = UiText.Format("MainViewModel", "ExternalFileEditOpened", label, Path.GetFileName(resolvedPath));
                NotifyCommandStates();
                return true;
            }

            StatusText = UiText.Format("MainViewModel", "ExternalFileOpenFailed", label, resolvedPath);
        }
        catch (Exception ex)
        {
            StatusText = UiText.Format("MainViewModel", "ExternalFileOpenFailed", label, ex.Message);
        }

        NotifyCommandStates();
        return false;
    }

    partial void OnOutputItemChanged(LiveQueueItem? value)
    {
        if (value is null)
        {
            _outputFormatSource = null;
            _outputFromSourcePreview = false;
        }
        OnPropertyChanged(nameof(LiveRow)); // another row of the same song has the same live id
        if (value?.Id != _chineseOutputItemId) _outputScript = null;
        ToggleOutputChineseCommand.NotifyCanExecuteChanged();
        RefreshOutputSurfaceText();
        RebuildOutputLyricsPages();
        OnPropertyChanged(nameof(IsOutputPowerPointContext));
        OnPropertyChanged(nameof(IsOutputHeaderTextVisible));
        NotifyOutputMediaProperties();
        OnPropertyChanged(nameof(OutputVisualSource));
        OnPropertyChanged(nameof(OutputVisualFillMode));
        OnPropertyChanged(nameof(OutputVisualSlideNumber));
        OnPropertyChanged(nameof(OutputVisualTitle));
        OnPropertyChanged(nameof(OutputVisualKind));
        OnPropertyChanged(nameof(HasOutputVisualSource));
        OnPropertyChanged(nameof(IsOutputVisualContext));
        OnPropertyChanged(nameof(OutputNavigationPositionLabel));
        NotifyOutputPanelDisplayProperties();
        NotifyCommandStates();
    }

    private void RefreshPreparedTextOutput(LiveQueueItem output, int? pageIndex = null)
    {
        var projection = ResolveLiveProjection(output with { LyricsPageIndex = pageIndex ?? GetOutputLyricsPageIndex(output) });
        string monitor = _output.Current.Display?.Name ?? OutputDisplay.PrimaryFallback.Name;
        // A format change of the output row must not bring the row back over the gap screen.
        // While only the order may be sent, only the order's item that is on air goes out again: the output item can be
        // another one, and its id alone does not tell (a library song has the id of its row).
        bool sends = !IsGapItemOnDisplay && (_licence.Gate.Allows(Licensing.LicenceAction.SendOutsideOrder)
            || (_outputFromOrder && output.Id == _liveItemId && _licence.Gate.Allows(Licensing.LicenceAction.SendOrderItem)));
        var state = sends ? _session.Current.State : LiveState.Off;
        if (state == LiveState.Active) _session.GoLive(projection, monitor);
        else if (state == LiveState.Hidden) _session.UpdateHiddenContent(projection, monitor);
        RefreshOutputSurfaceText();
        RebuildOutputLyricsPages();
    }

    private void RefreshOutputSurfaceText()
    {
        if (OutputItem is not { } item || IsPowerPointItem(item) || IsMediaItem(item) || IsGapItemOnDisplay)
        {
            OutputLyricsText = string.Empty;
            return;
        }

        if (_session.Current.State != LiveState.Off
            && string.Equals(item.Id, _liveItemId, StringComparison.Ordinal))
        {
            var liveText = JoinOutputBodyText(_session.Current.CurrentItemBodyText, _session.Current.CurrentItemBodyText2);
            if (!string.IsNullOrWhiteSpace(liveText))
            {
                OutputLyricsText = liveText;
                return;
            }
        }

        OutputLyricsText = BuildOutputSurfaceText(ApplyOutputScript(item));
    }

    private static string JoinOutputBodyText(string region1, string region2)
    {
        if (string.IsNullOrWhiteSpace(region2))
        {
            return region1;
        }

        if (string.IsNullOrWhiteSpace(region1))
        {
            return region2;
        }

        return $"{region1}{Environment.NewLine}{Environment.NewLine}{region2}";
    }

    /// <summary>a082: the live camera is on the output (the camera switches are lit; Ctrl+Shift+C turns it off).</summary>
    public bool IsOutputCameraOn => Media.MediaType == "Live Camera" && Media.State != MediaPlaybackState.Failed;

    private bool _cameraOpenedOutput;
    private LiveQueueItem? _cameraOutputItem;
    private bool IsOutputTheCamerasAlone => _cameraOpenedOutput && _output.Current.IsOpen && _session.Current.State == LiveState.Off && ReferenceEquals(OutputItem, _cameraOutputItem);

    [RelayCommand]
    private void ToggleOutputCamera()
    {
        if (IsOutputCameraOn)
        {
            Media.Unload();
            // a083: the output window the camera itself opened goes with it, unless something was sent to it meanwhile.
            if (IsOutputTheCamerasAlone) _ = CloseOutputAsync();
            _cameraOpenedOutput = false;
            _cameraOutputItem = null;
            return;
        }
        if (RefuseDisabledOutput() || RefuseOutsideSend()) return;
        _cameraOpenedOutput = !_output.Current.IsOpen || _videoOpenedOutput;
        _videoOpenedOutput = false; // (from now on it is the camera's window)
        _cameraOutputItem = OutputItem;
        var display = EnsureLiveOutputDisplay();
        Media.LoadLiveCamera(display.Id);
        if (Media.PlayPauseCommand.CanExecute(null)) Media.PlayPauseCommand.Execute(null);
        StatusText = Media.State == MediaPlaybackState.Failed ? Media.StatusText : UiText.Format("MainWindow", "OutputCameraSet", MediaDisplayName(Media.Source));
    }

    private void PlaySelectedWorshipMediaOnOutput()
    {
        if (SelectedItem is not { } item)
        {
            StatusText = UiText.Get("MainViewModel", "SelectItemToPlayInOutput");
            return;
        }

        var mediaPath = ResolveWorshipOutputMediaPath(item);
        if (string.IsNullOrWhiteSpace(mediaPath))
        {
            StatusText = UiText.Format("MainViewModel", "OutputMediaNotFound", MissingMediaName(item));
            return;
        }

        if (RefuseDisabledOutput() || RefuseSend(item)) return;
        var request = GetItemMediaRequest(item, mediaPath);
        if (request.SourceKind == MediaSourceKind.CaptureDevice)
        {
            if (!OpenAssignedMediaDisplay(request) && !_output.Current.IsOpen) EnsureLiveOutputDisplay();
            _videoOpenedOutput = false;
            _outputFromOrder = IsFromOrder(item);
            OutputItem = item;
        }
        else if (request.MediaType != "Audio") // (a141: a sound file shows nothing: it is the operator's sound, as from every other button)
        {
            var display = _output.Current.Display ?? SelectedOutputDisplay ?? GetPreferredOutputDisplay(null);
            request = request with { OutputDisplayId = display.Id, PlayerDisplay = display };
        }
        Media.Load(request);

        if (Media.PlayPauseCommand.CanExecute(null))
        {
            Media.PlayPauseCommand.Execute(null);
        }

        StatusText = Media.State == MediaPlaybackState.Failed ? Media.StatusText : UiText.Format("MainViewModel", "OutputMediaPlaying", MediaDisplayName(mediaPath));
        NotifyCommandStates();
    }

    private void PlayOutputMedia()
    {
        // a141: a clip that is not the output item's, or is in the player over the slides: only it is played or paused.
        if (IsClipOnOutput && TryGetOutputStripMedia(out var row, out var clip) && IsLoaded(clip)
            && (Media.PlayerDisplay != null || !TryGetOutputMediaContext(out _, out var own) || !IsLoaded(own)))
        {
            if (RefuseDisabledOutput() || RefuseSend(fromOrder: row is null || IsFromOrder(row))) return; // (no row's clip: as when it was played)
            PlayPauseOnOutput(clip);
            return;
        }

        if (GetOutputNavigationItem() is not { } item)
        {
            StatusText = UiText.Get("MainViewModel", "NoOutputMediaItem");
            NotifyCommandStates();
            return;
        }

        var mediaPath = ResolveWorshipOutputMediaPath(item);
        if (string.IsNullOrWhiteSpace(mediaPath))
        {
            StatusText = UiText.Format("MainViewModel", "OutputMediaNotFound", MissingMediaName(item));
            NotifyCommandStates();
            return;
        }

        if (RefuseDisabledOutput() || RefuseSend(item)) return;
        var request = GetItemMediaRequest(item, mediaPath);
        // (a116: a sound file opens no audience window, it would show an empty one)
        bool opensForVideo = !_output.Current.IsOpen && request is { SourceKind: MediaSourceKind.File, MediaType: not "Audio" };
        if (opensForVideo) OpenOutputForVideo(request.OutputDisplayId);
        else if (request.MediaType != "Audio" && !OpenAssignedMediaDisplay(request))
        {
            if (!_output.Current.IsOpen) OpenOutput();
            // Only a row with its own monitor takes the window off the chosen one: back for a row without.
            else if (SelectedOutputDisplay is { } usual && _output.Current.Display?.Id != usual.Id) _output.MoveTo(usual, _windowedOnChosenDisplay);
        }

        _outputFromOrder = IsFromOrder(item);
        OutputItem = item;
        LoadOrApplyItemOptions(request);
        _videoOpenedOutput |= opensForVideo;

        NameMediaDisplay();

        PlayPauseOnOutput(mediaPath);
        CloseVideosOutput(); // (it could not play)
    }

    private void PlayPauseOnOutput(string mediaPath)
    {
        if (!Media.PlayPauseCommand.CanExecute(null))
        {
            StatusText = UiText.Format("MainViewModel", "OutputMediaCannotControl", MediaDisplayName(mediaPath));
            NotifyCommandStates();
            return;
        }

        Media.PlayPauseCommand.Execute(null);
        var action = Media.State == MediaPlaybackState.Playing ? UiText.Get("MainViewModel", "MediaActionPlay") : UiText.Get("MainViewModel", "MediaActionPause");
        StatusText = UiText.Format("MainViewModel", "OutputMediaAction", action, MediaDisplayName(mediaPath));
        NotifyCommandStates();
    }

    // The file that is loaded already keeps its place.
    private void LoadOrApplyItemOptions(MediaPlaybackRequest request, bool newStart = false)
    {
        if (Media.PlayerDisplay != null || !string.Equals(Media.Source, request.Source, StringComparison.OrdinalIgnoreCase)
            || Media.State is MediaPlaybackState.Empty or MediaPlaybackState.Failed) Media.Load(request);
        else Media.ApplyItemOptions(request, newStart);
    }

    private string? ResolveWorshipOutputMediaPath(LiveQueueItem item)
    {
        if (IsMediaItem(item) && TryResolveExistingFile(item.ContentPath, out var directMediaPath))
        {
            return directMediaPath;
        }

        if (HasOwnMediaFile(item)) return null;

        if (TryGetExplicitItemMedia(item, out var specificMediaPath))
        {
            return specificMediaPath;
        }

        if (TryResolveDefaultMediaPath(out var defaultMediaPath))
        {
            return defaultMediaPath;
        }

        if (!string.IsNullOrWhiteSpace(item.ContentPath)
            && IsSupportedWorshipOutputMediaFile(item.ContentPath)
            && TryResolveExistingFile(item.ContentPath, out var contentMediaPath))
        {
            return contentMediaPath;
        }

        return FindWorshipOutputMediaByTitle(item.Title);
    }

    private string? FindWorshipOutputMediaByTitle(string title)
    {
        var root = ResolveWorshipOutputMediaRoot();
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var extensions = WorshipOutputMediaExtensions;
        foreach (var extension in extensions)
        {
            var direct = Path.Combine(root, $"{title}{extension}");
            if (File.Exists(direct))
            {
                return direct;
            }
        }

        var normalizedTitle = NormalizeWorshipMediaLookupName(title);
        if (string.IsNullOrWhiteSpace(normalizedTitle))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
                .Where(file => extensions.Contains(Path.GetExtension(file)))
                .FirstOrDefault(file => string.Equals(
                    NormalizeWorshipMediaLookupName(Path.GetFileNameWithoutExtension(file)),
                    normalizedTitle,
                    StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = UiText.Format("MainViewModel", "OutputMediaFolderSearchFailed", ex.Message);
            return null;
        }
    }

    private string? ResolveWorshipOutputMediaRoot()
    {
        var candidates = new[]
        {
            MediaDirectory,
            _settings.Get(AxicultusSettingKeys.MediaDirectory),
            Path.Combine(_settings.Current.General.WorkingFolder, "Media")
        };

        return candidates
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path.Trim())
            .FirstOrDefault(Directory.Exists);
    }

    private static bool TryResolveExistingFile(string? path, out string resolvedPath)
    {
        resolvedPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            var candidate = Path.IsPathFullyQualified(path)
                ? path
                : Path.GetFullPath(path);
            if (!File.Exists(candidate))
            {
                return false;
            }

            resolvedPath = candidate;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    private bool IsSupportedWorshipOutputMediaFile(string filePath)
        => WorshipOutputMediaExtensions.Contains(Path.GetExtension(filePath));

    private bool TryGetExplicitItemMedia(LiveQueueItem item, out string? source)
    {
        source = null;
        var media = GetItemMediaOptions(item);
        switch (media.Mode)
        {
            case 0: return true;
            case 1:
                source = FindWorshipOutputMediaByTitle(item.Title);
                return true;
            case 3:
                source = MediaPlaybackService.CreateLiveCameraSource(media.Camera);
                return true;
            default:
                if (TryResolveAssignedMedia(media.FileName, out var path)) { source = path; return true; }
                return media.Mode == 2;
        }
    }

    private bool TryResolveAssignedMedia(string? path, out string resolved)
    {
        if (!string.IsNullOrWhiteSpace(path) && !Path.IsPathFullyQualified(path) && ResolveWorshipOutputMediaRoot() is { } root
            && TryResolveExistingFile(Path.Combine(root, path), out resolved)) return true;
        return TryResolveExistingFile(path, out resolved);
    }

    private ItemMediaOptions GetItemMediaOptions(LiveQueueItem item)
    {
        // gfHeaderData: a field the item does not carry is the list's. Field 54 is one field with all three flags.
        var own = ItemMediaOptions.Read(item.UseIndividualFormatting ? item.FormatData : null);
        // The setting outlives its list: after a list without media fields it still reaches a row that carries none, as before
        // a123, and never single fields of a row that carries some.
        var list = _listCarriesMedia || own == new ItemMediaOptions() ? ItemMediaOptions.Read(DefaultMediaFormat) : new();
        var media = own.Mode >= 0 || own.FileName.Length > 0 ? own : list; // (which media: these fields belong together)
        // MonitorLayout.ResolveMedia: the item's monitor when it is connected, else the list's.
        string monitor = list.Monitor.Length > 0 && FindMediaDisplay(own.Monitor) is null ? list.Monitor : own.Monitor;
        return new(media.Mode, media.FileName, own.Volume ?? list.Volume, own.Balance ?? list.Balance, own.Flags ?? list.Flags, media.Camera, monitor);
    }

    private OutputDisplay? FindMediaDisplay(string? monitor)
        => string.IsNullOrWhiteSpace(monitor) ? null : _display.GetDisplays().FirstOrDefault(d => string.Equals(monitor, d.Id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(monitor, d.Name, StringComparison.OrdinalIgnoreCase));

    private MediaPlaybackRequest GetItemMediaRequest(LiveQueueItem item, string source)
    {
        var options = GetItemMediaOptions(item);
        bool camera = MediaPlaybackService.IsCameraSource(source);
        return new MediaPlaybackRequest(source, camera ? MediaSourceKind.CaptureDevice : MediaSourceKind.File,
            TimeSpan.Zero, camera ? "Live Camera" : InferMediaType(source), OutputDisplayId: string.IsNullOrEmpty(options.Monitor) ? null : options.Monitor, ItemOptions: options);
    }

    // How the window was on the chosen monitor when a row's own monitor took it away.
    private bool _windowedOnChosenDisplay;

    private void NameMediaDisplay()
    {
        if (_output.Current is { IsOpen: true, Display: { } display }) Media.SetOutputDisplay(display.Id);
    }

    private bool OpenAssignedMediaDisplay(MediaPlaybackRequest request)
    {
        if (FindMediaDisplay(request.OutputDisplayId) is not { } display) return false;
        if (!_output.Current.IsOpen || _output.Current.Display?.Id == SelectedOutputDisplay?.Id)
            _windowedOnChosenDisplay = _output.Current is { IsOpen: true, Placement.IsWindowed: true };
        if (!_output.Current.IsOpen) _output.Open(display, windowed: false);
        else if (_output.Current.Display?.Id != display.Id) _output.MoveTo(display, windowed: false);
        return true;
    }

    private bool TryResolveDefaultMediaPath(out string mediaPath)
    {
        var assigned = DefaultMediaPath;
        return TryResolveAssignedMedia(assigned, out mediaPath);
    }

    private static string NormalizeWorshipMediaLookupName(string value)
        => new([.. value.Where(char.IsLetterOrDigit)]);

    private static bool LaunchWorshipMediaProcess(string mediaPath)
    {
        Process.Start(new ProcessStartInfo(mediaPath)
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Normal
        });
        return true;
    }

    private static bool LaunchWorshipItemEditProcess(string filePath)
    {
        Process.Start(new ProcessStartInfo(filePath)
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Normal
        });
        return true;
    }

    private void OnOutputChanged(object? sender, OutputWindowChangedEventArgs e)
    {
        if (!e.State.IsOpen) _cameraOpenedOutput = false; // (the next window is another's)
        SyncOnAirMark();
        NameMediaDisplay();
        OnPropertyChanged(nameof(AudiencePlacement));
        if (!_refreshingDisplays && (e.State.Display ?? SelectedOutputDisplay) is { } audience)
            RefreshStageSelection(OutputDisplays, audience);
        NotifyCommandStates();

        // a116: a sound file needs no window, so it can go on when the audience window closes, and a video would be said to
        // play with nothing to show it. The window closing ends both. (The service raises this event only when
        // its state changes and has one closed state: closed here means that the window was open.)
        if (!e.State.IsOpen && Media is { PlayerDisplay: null, HasFilePlayback: true, IsPlayingOrPaused: true, IsByHand: false })
            Media.StopCommand.Execute(null);

        // The operator closed the audience window itself (Alt+F4 / X) while live: end the show instead of
        // staying "LIVE" with nothing on screen. Our own close paths stop the session before closing the window.
        if (!e.State.IsOpen && IsShowRunning && !_endingShow)
        {
            _ = EndShowAsync();
        }

        // The output opens or moves: a preview deck that is not drawn, or was saved since, is drawn again. One that is drawn
        // stays: a send opens the window just before it takes the preview's picture, and a new draw left the audience
        // without the slide until PowerPoint's own show was up (a129).
        // (The canonical kind only, as in ApplySelectedItemContentAsync, which clears the preview for any other.)
        if (_output.Current.IsOpen) RedrawOutdatedPreviewDeck();
    }

    // The preview's deck is not drawn, or its file was saved or taken away since: it is drawn again, at the slide picked in it
    // (a079). Until that is done its old picture goes out nowhere (AtPreviewSlide, PrepareOutputPowerPointForPublish).
    private void RedrawOutdatedPreviewDeck()
    {
        if (PreviewItem is not { Kind: LiveItemKinds.PowerPoint, ContentPath: { Length: > 0 } path } deck || PowerPoint.SlideBeingDrawn(path) != null
            || (PreviewDeckRead && !DeckChangedOnDisk(PowerPoint, path))) return;
        _ = ApplySelectedItemContentAsync(deck, PreviewDeckRead ? PowerPoint.SlideNumber : null);
    }

    // PPT 슬라이드 렌더 크기 결정 — 출력 창 상태와 무관하게 WinForms dump 크기를 유지한다.
    private static (int Width, int Height) ResolvePptRenderSize()
    {
        return (PptPreviewWidth, PptPreviewHeight);
    }

    // Preview 하단 슬라이드 버튼 — FrmMain MoveToSlide(Gf.PreviewItem, ...)처럼 현재 PreviewItem 내부에서만 이동한다.
    // PPT 는 슬라이드 렌더를 넘기고, 곡/성경은 Preview 가사 페이지를 넘긴다. Output/live 는 건드리지 않는다.
    private async Task NextPreviewPageAsync()
    {
        if (IsPowerPointSlideNavReady())
        {
            await GoToSlideAsync(Math.Min(PowerPoint.SlideNumber + 1, PowerPoint.SlideCount)).ConfigureAwait(true);
            return;
        }

        if (IsPreviewLyricsPageNavReady())
        {
            GoToPreviewLyricsPage(Math.Min(LyricsPageIndex + 1, LyricsPageCount - 1));
            NotifyCommandStates();
        }
    }

    private async Task PreviousPreviewPageAsync()
    {
        if (IsPowerPointSlideNavReady())
        {
            await GoToSlideAsync(Math.Max(PowerPoint.SlideNumber - 1, 1)).ConfigureAwait(true);
            return;
        }

        if (IsPreviewLyricsPageNavReady())
        {
            GoToPreviewLyricsPage(Math.Max(LyricsPageIndex - 1, 0));
            NotifyCommandStates();
        }
    }

    // Preview PPT 썸네일/키보드 직접 이동 — 현재 선택된 PPT 의 미리보기만 지정 슬라이드로 다시 렌더한다.
    // FrmMain 처럼 PreviewItem 과 OutputItem 을 분리해야 하므로, 선택 항목이 현재 live 항목과 같더라도
    // Output 은 여기서 갱신하지 않는다. live Output 이동은 GoToOutputSlideAsync 전용 경로가 맡는다.
    private async Task GoToSlideAsync(int target)
    {
        if (PreviewItem is not { Kind: LiveItemKinds.PowerPoint, ContentPath: { Length: > 0 } path })
        {
            return;
        }

        if (PowerPoint.State != Rendering.PowerPointPreviewState.Ready
            || target < 1 || target > PowerPoint.SlideCount
            || target == PowerPoint.SlideNumber)
        {
            return;
        }

        await ShowPreviewDeckSlideAsync(path, target).ConfigureAwait(true);
    }

    // a079: at once from the deck's thumbnails when they hold it (the strip's large picture and n/m follow the pick, and a send
    // right after it goes out at that slide), then drawn at the preview's size over it; else shown once it is drawn.
    private async Task ShowPreviewDeckSlideAsync(string path, int target)
    {
        var (width, height) = ResolvePptRenderSize();
        var shown = PowerPoint.TryShowThumbnail(path, target) ? PowerPoint.LoadedSourceVersion : null;
        await PowerPoint.LoadAsync(path, target, width, height, expectedVersion: shown).ConfigureAwait(true);
        EnsurePowerPointThumbnails(PowerPoint, path);

        NotifyCommandStates();
    }

    // FrmMain: a preview thumbnail double-click behaves like a single click and must not drive the PowerPoint
    // slide show (it would move the audience's slide, or start a second full-screen show for another deck).
    private async Task ReplayPreviewPowerPointSlideAsync(int target)
    {
        if (PreviewItem is not { Kind: LiveItemKinds.PowerPoint, ContentPath: { Length: > 0 } path })
        {
            return;
        }

        if (PowerPoint.State != Rendering.PowerPointPreviewState.Ready
            || target < 1 || target > PowerPoint.SlideCount)
        {
            return;
        }

        var (width, height) = ResolvePptRenderSize();
        await PowerPoint.LoadAsync(path, target, width, height).ConfigureAwait(true);
        EnsurePowerPointThumbnails(PowerPoint, path);
        StatusText = PowerPoint.SlideCount > 1
            ? UiText.Format("MainViewModel", "PreviewSlideReplayedAt", target, PowerPoint.SlideCount)
            : UiText.Get("MainViewModel", "PreviewSlideReplayed");

        NotifyCommandStates();
    }

    private async Task TriggerPowerPointSlideShowNextAsync(
        string filePath,
        int slideNumber,
        PowerPointSlideShowTarget target)
    {
        try
        {
            await _powerPointSlideShow.TriggerNextAsync(
                new PowerPointSlideShowRequest(filePath, slideNumber, target)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[PPT] Slide show trigger failed: {ex.Message}");
        }
    }

    // A start was asked for and no stop has completed since: a native show may be on the screen even when the
    // control reports none (the start failed or was given up after PowerPoint had opened the show).
    private bool _nativeShowMayExist;

    private async Task<bool> StartPowerPointSlideShowForLiveAsync(LiveQueueItem item, string monitorName)
    {
        try
        {
            if (!IsPowerPointItem(item) || string.IsNullOrWhiteSpace(item.ContentPath))
            {
                if ((_powerPointSlideShow.HasOutputShow || _nativeShowMayExist)
                    && await StopPowerPointSlideShowForLiveAsync().ConfigureAwait(true) is { } stopError)
                {
                    // The deck's show may still cover the audience window: the operator has to know.
                    StatusText = UiText.Format("MainViewModel", "SlideShowStopFailed", stopError);
                    NotifyCommandStates();
                    return false;
                }
                return true;
            }
            var slideNumber = item.SlideNumber > 0 ? item.SlideNumber : Math.Max(OutputPowerPoint.SlideNumber, 1);
            _nativeShowMayExist = true;
            SyncOnAirMark();
            _toldShowError = null; // (a133: the same failure of another show is told again)
            await _powerPointSlideShow.StartAsync(
                new PowerPointSlideShowRequest(item.ContentPath, slideNumber, PowerPointSlideShowTarget.Output),
                monitorName).ConfigureAwait(true);
            // Black or Hide pressed while PowerPoint was still starting the show: it comes up over the black
            // audience window, so it is blacked now.
            if (_nativeBlackout) await SetPowerPointBlackoutAsync(true).ConfigureAwait(true);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[PPT] Slide show start failed: {ex.Message}");
            StatusText = UiText.Format("MainViewModel", "SlideShowStartFailed", ex.Message);
            _telemetry.Record(MainCommandIds.LiveGo, succeeded: false, StatusText);
            NotifyCommandStates();
            return false;
        }
    }

    private bool CanGoToSlide(int target)
        => IsPowerPointSlideNavReady() && target >= 1 && target <= PowerPoint.SlideCount;

    private bool CanGoNextSlide()
        => IsPowerPointSlideNavReady()
            || IsPreviewLyricsPageNavReady();

    private bool CanGoPreviousSlide()
        => IsPowerPointSlideNavReady()
            || IsPreviewLyricsPageNavReady();

    private bool IsPowerPointSlideNavReady()
        => PreviewItem is { Kind: LiveItemKinds.PowerPoint } selected
            && PowerPoint.State == Rendering.PowerPointPreviewState.Ready
            && PowerPoint.SlideCount > 0
            && !string.IsNullOrEmpty(selected.ContentPath);

    private bool IsPreviewLyricsPageNavReady()
        => LyricsPageCount > 0;

    // The audience sees the deck's native slide show: live, or under Clear, which leaves a deck showing
    // (ApplyLiveSnapshot). Under Black and Hide the show is blacked and must not be stepped.
    internal static bool ShowsNativeDeck(LiveSessionSnapshot session)
        => session.PptPath is { Length: > 0 }
            && (session.State == LiveState.Active || session is { State: LiveState.Hidden, IsCleared: true, IsBlackout: false });

    // A deck is on the audience screen as a native slide show that can be stepped (no media player over it).
    private bool IsLivePowerPointShowSteppable()
        => ShowsNativeDeck(_session.Current) && _powerPointSlideShow.HasOutputShow && !Media.IsOutputPlayerOverSlides;

    // One native Next/Previous of the live deck, as FrmLaunchShow.MoveToSlideLiveItem: click animations play and
    // hidden slides are skipped. False when there is no native show to step (the caller moves by slide number).
    // stepped: called once PowerPoint has moved, before the slide picture is rendered for the panes.
    private async Task<bool> TryStepLivePowerPointAsync(bool forward, Action? stepped = null)
    {
        var session = _session.Current;
        if (!ShowsNativeDeck(session) || Media.IsOutputPlayerOverSlides || session.PptPath is not { } path)
        {
            return false;
        }
        if (ShowClosing) return true; // the native show is being closed: the step is not taken, nor any other

        try
        {
            var position = forward
                ? await _powerPointSlideShow.AdvanceOutputAsync(path).ConfigureAwait(true)
                : await _powerPointSlideShow.RetreatOutputAsync(path).ConfigureAwait(true);
            if (position is null)
            {
                return false;
            }

            if (position == Rendering.IPowerPointSlideShowControl.EndOfShow)
            {
                // Past the last slide: the next item when "advance to next item" is on, else the deck stays.
                if (_settings.Get(AxicultusSettingKeys.AdvanceNextItem) && (CanMoveOutputItem(+1) || CanShowGapItem())
                    && NextOutputItemCommand.CanExecute(null))
                {
                    await NextOutputItemCommand.ExecuteAsync(null).ConfigureAwait(true);
                }
                else
                {
                    StatusText = UiText.Get("MainViewModel", "NoNextOutputSlide");
                }

                return true;
            }

            // The picture is started first so that the pictures of two quick steps are asked for in step order.
            var picture = ApplyNativeSlidePositionAsync(session, position);
            stepped?.Invoke();
            await picture.ConfigureAwait(true);
        }
        catch (Exception ex) { StatusText = UiText.Format("MainViewModel", "SlideAdvanceFailed", ex.Message); }
        return true;
    }

    private bool _readingNativePosition;
    private bool _nativeShowGone;
    private string? _toldShowError;

    internal async Task SyncNativePowerPointPositionAsync()
    {
        var session = _session.Current;
        if (_disposed || _readingNativePosition || !_powerPointSlideShow.HasOutputShow ||
            session is not { State: LiveState.Active, PptPath: { Length: > 0 } path } ||
            Media.IsOutputPlayerOverSlides || OutputPowerPoint.State == Rendering.PowerPointPreviewState.Rendering) return;

        _readingNativePosition = true;
        try
        {
            var position = await _powerPointSlideShow.PollOutputAsync(path).ConfigureAwait(true);
            if (!_disposed && !ShowClosing && _powerPointSlideShow.OutputShowError is var error && error != _toldShowError)
            {
                _toldShowError = error;
                if (error != null) StatusText = UiText.Format("MainViewModel", "SlideShowBehindOutput", error);
            }
            if (position == null || _disposed || ShowClosing || !ReferenceEquals(session, _session.Current)) return;
            bool gone = position == PowerPointOutputPosition.ShowGone;
            // a116: the show was ended in PowerPoint itself. Once: a video started after that is the operator's.
            if (gone && !_nativeShowGone) EndMediaWithTheShow();
            _nativeShowGone = gone;
            if (gone) return;
            await ApplyNativeSlidePositionAsync(session, position.Slide, position.SourceVersion).ConfigureAwait(true);

            if (!_disposed && position.SourceVersion is { } version && position.Count > 0 &&
                _session.Current is { State: LiveState.Active } live && string.Equals(live.PptPath, path, StringComparison.OrdinalIgnoreCase) &&
                PreviewItem is { Kind: LiveItemKinds.PowerPoint } preview && string.Equals(preview.ContentPath, path, StringComparison.OrdinalIgnoreCase) &&
                PowerPoint.State != Rendering.PowerPointPreviewState.Rendering && !version.Matches(PowerPoint.LoadedSourceVersion))
            {
                var (width, height) = ResolvePptRenderSize();
                int target = Math.Clamp(PowerPoint.SlideNumber, 1, position.Count);
                await PowerPoint.LoadAsync(path, target, width, height, expectedVersion: version).ConfigureAwait(true);
                if (version.Matches(PowerPoint.LoadedSourceVersion)) EnsurePowerPointThumbnails(PowerPoint, path);
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        finally { _readingNativePosition = false; }
    }

    private async Task ApplyNativeSlidePositionAsync(LiveSessionSnapshot session, int? position,
        OfficeLib.SlideImageManifest.SourceVersion? version = null)
    {
        if (_disposed || ShowClosing || position is not int slide || slide < 1 || !ReferenceEquals(session, _session.Current) ||
            GetOutputPowerPointNavigationItem() is not { ContentPath: { Length: > 0 } path } item ||
            !string.Equals(path, session.PptPath, StringComparison.OrdinalIgnoreCase)) return;
        int show = _showGeneration;

        bool changed = version != null && !version.Matches(OutputPowerPoint.LoadedSourceVersion);
        if (!changed && OutputPowerPoint.State == Rendering.PowerPointPreviewState.Failed &&
            session.PptSlideNumber == slide && OutputPowerPoint.SlideNumber == slide) return;

        if (changed || OutputPowerPoint.SlideNumber != slide ||
            !string.Equals(path, OutputPowerPoint.LoadedContentPath, StringComparison.OrdinalIgnoreCase))
        {
            var (width, height) = ResolvePptRenderSize();
            int knownCount = OutputPowerPoint.SlideCount;
            await OutputPowerPoint.LoadAsync(path, slide, width, height, expectedVersion: version).ConfigureAwait(true);
            if (_disposed || show != _showGeneration || !ReferenceEquals(session, _session.Current)) return;
            if (version != null && (!version.Matches(OutputPowerPoint.LoadedSourceVersion) || OutputPowerPoint.SlideNumber != slide))
            {
                if (!OutputPowerPoint.TryUseNativeThumbnail(slide, version)) return;
            }
            else if (OutputPowerPoint.State == Rendering.PowerPointPreviewState.Failed)
                OutputPowerPoint.MarkNativeSlideAfterRenderFailure(path, slide, knownCount);
            else if (OutputPowerPoint.SlideNumber != slide) return;
            else EnsurePowerPointThumbnails(OutputPowerPoint, path);
        }
        if (session.PptSlideNumber != slide || (version != null &&
            !ReferenceEquals(session.CurrentItemPreviewSource, OutputPowerPoint.PreviewImage)))
        {
            var projection = ResolveLiveProjection(item with { SlideNumber = slide, PreviewSource = OutputPowerPoint.PreviewImage }, OutputPowerPoint);
            // A deck stepped under Clear stays cleared.
            if (session.State == LiveState.Hidden) _session.UpdateHiddenContent(projection, session.OutputMonitorName);
            else _session.GoLive(projection, session.OutputMonitorName);
        }
    }

    // Output moves (slide, item, replay, native position) belong to the show running when they start: none starts while
    // a show closes, and one whose await outlives a show's start or end (_showGeneration changed) stops there, so it
    // neither publishes into the next show nor turns the panel kept after Esc.
    private int _showGeneration;
    private bool _showRunningSeen;
    private bool ShowClosing => _endingShow && IsShowRunning;

    private async Task GoToOutputSlideAsync(int target)
    {
        if (ShowClosing || GetOutputPowerPointNavigationItem() is not { ContentPath: { Length: > 0 } path } item)
        {
            return;
        }
        int show = _showGeneration;

        if (OutputPowerPoint.State != Rendering.PowerPointPreviewState.Ready
            || target < 1 || target > OutputPowerPoint.SlideCount)
        {
            return;
        }

        var (width, height) = ResolvePptRenderSize();
        await OutputPowerPoint.LoadAsync(path, target, width, height).ConfigureAwait(true);
        if (show != _showGeneration) return;
        EnsurePowerPointThumbnails(OutputPowerPoint, path);

        if (_session.Current.State == LiveState.Active)
        {
            var display = _output.Current.Display ?? OutputDisplay.PrimaryFallback;
            var monitorName = display.Name;
            var updated = item with { SlideNumber = target };
            _session.GoLive(ResolveLiveProjection(updated, OutputPowerPoint), monitorName);
            await StartPowerPointSlideShowForLiveAsync(updated, GetPowerPointOutputMonitorName(display)).ConfigureAwait(true);
        }
        else if (_session.Current.State == LiveState.Hidden)
        {
            var updated = item with { SlideNumber = target };
            RefreshHiddenOutputPayloadAtCurrentPosition(updated, MainCommandIds.LivePreviewToOutput);
            // Under Clear the deck is still on the audience screen, so it has to follow.
            if (ShowsNativeDeck(_session.Current))
                await StartPowerPointSlideShowForLiveAsync(updated, GetPowerPointOutputMonitorName(_output.Current.Display ?? OutputDisplay.PrimaryFallback)).ConfigureAwait(true);
            StatusText = OutputPowerPoint.SlideCount > 1
                ? UiText.Format("MainViewModel", "OutputSlideHiddenReady", target, OutputPowerPoint.SlideCount)
                : StatusText;
        }
        else
        {
            OutputItem = item with { SlideNumber = target };
            StatusText = OutputPowerPoint.SlideCount > 1
                ? UiText.Format("MainViewModel", "OutputSlideReady", target, OutputPowerPoint.SlideCount)
                : StatusText;
        }

        NotifyCommandStates();
    }

    // Output replay shares the live/prepared Output slide path so Active/Hidden/Off states stay independent from Preview.
    private async Task ReplayOutputPowerPointSlideAsync(int target)
    {
        if (ShowClosing || GetOutputPowerPointNavigationItem() is not { ContentPath: { Length: > 0 } path })
        {
            return;
        }

        int show = _showGeneration;
        await GoToOutputSlideAsync(target).ConfigureAwait(true);
        if (show != _showGeneration) return;
        // Only a running show has animations to replay; triggering while not live would start a full-screen show
        // that End Show does not close (FrmMain's SafePlayNext is a no-op without a running show).
        if (_session.Current.State == LiveState.Active
            && IsOutputPowerPointSlideNavReady() && OutputPowerPoint.SlideNumber == target)
        {
            await TriggerPowerPointSlideShowNextAsync(
                path,
                target,
                PowerPointSlideShowTarget.Output).ConfigureAwait(true);
            StatusText = OutputPowerPoint.SlideCount > 1
                ? UiText.Format("MainViewModel", "OutputSlideReplayedAt", target, OutputPowerPoint.SlideCount)
                : UiText.Get("MainViewModel", "OutputSlideReplayed");
            NotifyCommandStates();
        }
    }

    private async Task NextOutputPageAsync()
    {
        if (await TryStepLivePowerPointAsync(forward: true).ConfigureAwait(true)) return;
        if (IsOutputPowerPointSlideNavReady())
        {
            await GoToOutputSlideAsync(Math.Min(OutputPowerPoint.SlideNumber + 1, OutputPowerPoint.SlideCount)).ConfigureAwait(true);
            return;
        }

        MoveOutputLyricsPage((page, _) => page + 1);
    }

    private async Task PreviousOutputPageAsync()
    {
        if (await TryStepLivePowerPointAsync(forward: false).ConfigureAwait(true)) return;
        if (IsOutputPowerPointSlideNavReady())
        {
            await GoToOutputSlideAsync(Math.Max(OutputPowerPoint.SlideNumber - 1, 1)).ConfigureAwait(true);
            return;
        }

        MoveOutputLyricsPage((page, _) => page - 1);
    }

    // to: the page shown now and the labels of the pages -> the page to show; null: stay. A text file is read once, before its
    // pages are counted: it may have fewer than the page shown (the step starts at the page shown before the read).
    private void MoveOutputLyricsPage(Func<int, IReadOnlyList<string>, int?> to)
    {
        if ((GetOutputLyricsNavigationItem() ?? EmptyTextFileOnOutput()) is not { } shown) return;
        int from = GetOutputLyricsPageIndex(shown);
        RereadTextRow(shown, toOutput: true, step: true);
        if (GetOutputLyricsNavigationItem() is not { } item)
        {
            return;
        }

        var (Count, Labels) = BuildLyricsPageModel(item);
        if (to(from, Labels) is not { } page)
        {
            return;
        }

        int target = Math.Clamp(page, 0, Math.Max(0, Count - 1));

        if (_session.Current.State == LiveState.Active)
        {
            PublishOutputLyricsPage(item, target, Count);
            return;
        }

        if (_session.Current.State == LiveState.Hidden)
        {
            RefreshHiddenOutputLyricsPage(item, target, Count);
            return;
        }

        PrepareOutputLyricsPage(item, target, Count);
    }

    private bool CanGoToOutputSlide(int target)
        => IsOutputPowerPointSlideNavReady() && target >= 1 && target <= OutputPowerPoint.SlideCount;

    private bool CanGoNextOutputSlide()
        => IsLivePowerPointShowSteppable()
            || IsOutputPowerPointSlideNavReady()
            || IsOutputLyricsPageNavReady();

    private bool CanGoPreviousOutputSlide()
        => IsLivePowerPointShowSteppable()
            || IsOutputPowerPointSlideNavReady()
            || IsOutputLyricsPageNavReady();

    private bool CanMoveOutputSlidePage(int direction)
    {
        if (direction > 0)
        {
            // The native show decides: the last slide may still have click animations, and running past it is
            // the hand-off to the next item (TryStepLivePowerPointAsync).
            if (IsLivePowerPointShowSteppable())
            {
                return true;
            }

            if (IsOutputPowerPointSlideNavReady() && OutputPowerPoint.SlideNumber < OutputPowerPoint.SlideCount)
            {
                return true;
            }

            if (GetOutputLyricsNavigationItem() is { } nextItem)
            {
                var (Count, Labels) = BuildLyricsPageModel(nextItem);
                return GetOutputLyricsPageIndex(nextItem) < Count - 1;
            }

            return false;
        }

        // The native show can step back whether or not its slide picture could be rendered for the panes.
        if (IsLivePowerPointShowSteppable() && _session.Current.PptSlideNumber > 1)
        {
            return true;
        }

        if (IsOutputPowerPointSlideNavReady() && OutputPowerPoint.SlideNumber > 1)
        {
            return true;
        }

        if (GetOutputLyricsNavigationItem() is { } previousItem)
        {
            return GetOutputLyricsPageIndex(previousItem) > 0;
        }

        return false;
    }

    private bool IsOutputPowerPointSlideNavReady()
        => GetOutputPowerPointNavigationItem() is { ContentPath.Length: > 0 }
            && OutputPowerPoint.State == Rendering.PowerPointPreviewState.Ready
            && OutputPowerPoint.SlideCount > 0;

    private LiveQueueItem? GetLiveQueueItem()
    {
        if (_outputFormatSource is { } source && source.Id == _liveItemId)
        {
            if (_outputFromSourcePreview) return null;
            if (IndexOfReference(source) >= 0) return source;
        }
        return Queue.FirstOrDefault(item => string.Equals(item.Id, _liveItemId, StringComparison.Ordinal));
    }

    private LiveQueueItem? GetLivePowerPointItem()
        => GetLiveQueueItem() is { } live && IsPowerPointItem(live) ? live : null;

    private LiveQueueItem? GetOutputPowerPointNavigationItem()
    {
        if (_session.Current.State is LiveState.Active or LiveState.Hidden)
        {
            return GetLivePowerPointItem() ?? (OutputItem is { } outputItem && IsPowerPointItem(outputItem) &&
                outputItem.Id == _session.Current.CurrentItemId ? outputItem : null);
        }

        return _session.Current.State == LiveState.Off
            && OutputItem is { } output
            && IsPowerPointItem(output)
            ? output
            : null;
    }

    // A text file that was empty when it was sent or picked has no pages, but it can have some by the next step.
    private LiveQueueItem? EmptyTextFileOnOutput()
        => (_session.Current.State == LiveState.Off ? OutputItem : GetLiveQueueItem()) is { } item
            && IsTextFileRow(item) && string.IsNullOrWhiteSpace(item.Lyrics) ? item : null;

    private bool IsOutputLyricsPageNavReady()
    {
        if (EmptyTextFileOnOutput() is not null) return true;
        if (GetOutputLyricsNavigationItem() is not { } item)
        {
            return false;
        }

        var (Count, Labels) = BuildLyricsPageModel(item);
        return Count > 0;
    }

    private void JumpToOutputLyricsSection(string? label)
        => MoveOutputLyricsPage((_, labels) => IndexOfPageLabel(labels, label) is >= 0 and var page ? page : null);

    // A page of the item on the output. Its text file was read by the step that asks for the page.
    private void PublishOutputLyricsPage(LiveQueueItem item, int target, int pageCount)
    {
        var monitorName = _output.Current.Display?.Name ?? OutputDisplay.PrimaryFallback.Name;
        _session.GoLive(ResolveLiveProjection(item with { LyricsPageIndex = target }, fileWasRead: true), monitorName);
        StatusText = pageCount > 1
            ? UiText.Format("MainViewModel", "OutputLyricsPosition", target + 1, pageCount)
            : StatusText;
        NotifyCommandStates();
    }

    private bool CanJumpToOutputLyricsSection(string? label)
    {
        if (GetOutputLyricsNavigationItem() is not { } item)
        {
            return false;
        }

        var (Count, Labels) = BuildLyricsPageModel(item);
        return IndexOfPageLabel(Labels, label) >= 0;
    }

    private LiveQueueItem? GetOutputLyricsNavigationItem()
    {
        if (_session.Current.State is LiveState.Active or LiveState.Hidden)
        {
            return GetLiveLyricsItem();
        }

        return _session.Current.State == LiveState.Off
            && OutputItem is { } output
            && IsLyricsPaginated(output)
            ? output
            : null;
    }

    private int GetOutputLyricsPageIndex(LiveQueueItem item)
        => _session.Current.State is LiveState.Active or LiveState.Hidden
            ? _session.Current.CurrentLyricsPageIndex
            : item.LyricsPageIndex;

    private void RefreshHiddenOutputLyricsPage(LiveQueueItem item, int target, int pageCount)
    {
        var updated = item with { LyricsPageIndex = target };
        // The page copy must not take the place of the row the output was taken from: that row says which of two
        // rows of the same song is on output.
        var (row, fromSourcePreview) = (_outputFormatSource, _outputFromSourcePreview);
        RefreshHiddenOutputPayloadAtCurrentPosition(updated, MainCommandIds.LivePreviewToOutput, fileWasRead: true);
        if (row is not null && row.Id == updated.Id) (_outputFormatSource, _outputFromSourcePreview) = (row, fromSourcePreview);
        StatusText = pageCount > 1
            ? UiText.Format("MainViewModel", "OutputLyricsHiddenReady", target + 1, pageCount)
            : StatusText;
    }

    private void PrepareOutputLyricsPage(LiveQueueItem item, int target, int pageCount)
    {
        var updated = item with { LyricsPageIndex = target };
        OutputItem = updated;
        OutputLyricsText = BuildOutputSurfaceText(updated);
        StatusText = pageCount > 1
            ? UiText.Format("MainViewModel", "OutputLyricsReady", target + 1, pageCount)
            : StatusText;
        NotifyCommandStates();
    }

    private string BuildOutputSurfaceText(LiveQueueItem item)
    {
        if (IsLyricsPaginated(item))
        {
            var textAt = PrepareLyricsPageText(item);
            return textAt(item.LyricsPageIndex);
        }

        if (IsExternalTextFileItem(item) || LiveItemKindMatcher.IsNotice(item.Kind) || LiveItemKindMatcher.IsBible(item.Kind))
        {
            return TextOrTitle(item.Lyrics, item.TitleAsWords);
        }

        return item.Lyrics ?? string.Empty;
    }

    private int ResolveChordTranspose(LiveQueueItem item, ItemDisplayFormat? format) =>
        LiveTransposeSemitones + (format?.Transpose ?? (DefaultCapoZero && item.Capo > 0 ? item.Capo % 12 : 0));

    // Prepare the displayed content once. The card list and the live surface use the same index and fallback rules.
    private Func<int, string> PrepareLyricsPageText(LiveQueueItem item, bool preview = false)
    {
        if (IsPagedText(item))
        {
            var pages = GetTextFilePages(item);
            return index => TextOrTitle(PageAt(pages, index), item.TitleAsWords);
        }

        bool bible = LiveItemKindMatcher.IsBible(item.Kind);
        var itemDisplay = item.UseIndividualFormatting ? ItemDisplayFormat.Read(item.FormatData) : null;
        bool showChords = preview ? PreviewAreaShowNotations : itemDisplay?.Flag(4) ?? _settings.Get(AxicultusSettingKeys.LyricsMonitorShowNotations);
        if (GetSongPages(item) is { } songPages)
        {
            // A Bible page is plain text: its quotation marks » « are not chord markers. With a second version the
            // page holds both regions (SongPageLayout.PaginateRegions).
            return bible
                ? index => PageAt(songPages.Bodies, index) is { } page && Data.SongPageLayout.SplitRegions(page) is var (region1, region2)
                    ? TextOrTitle(JoinOutputBodyText(region1, region2), item.Title)
                    : item.Title
                : PrepareSongPages(songPages.Bodies, item, itemDisplay, showChords);
        }
        string lyrics = bible
            ? LyricsDisplayFormatter.GuardLiteralNotation(LyricsDisplayFormatter.NormalizeText(item.Lyrics ?? string.Empty))
            : LyricsDisplayFormatter.ExpandNotations(item.LyricsWithChords, showChords, ResolveChordTranspose(item, itemDisplay));

        string DisplayText(string? text) => bible
            ? TextOrTitle(LyricsDisplayFormatter.UnguardLiteralNotation(text), item.Title)
            : text ?? string.Empty;

        if (LyricsDisplayFormatter.HasRegion2(lyrics))
        {
            var pages = LyricsDisplayFormatter.GetRegionPages(lyrics, item.Sequence);
            return index => PageAt(pages, index) is { } page
                ? DisplayText(JoinOutputBodyText(page.Region1, page.Region2))
                : DisplayText(null);
        }

        var verses = LyricsDisplayFormatter.ToVersePages(lyrics, item.Sequence);
        return index => DisplayText(PageAt(verses, index));
    }

    // A page repeated by the sequence (a chorus sung twice) is formatted once and its text shared.
    private Func<int, string> PrepareSongPages(IReadOnlyList<string> bodies, LiveQueueItem item, ItemDisplayFormat? itemDisplay, bool showChords)
    {
        var formatted = new Dictionary<(string Page, int Transpose), string>();
        return index =>
        {
            string page = PageAt(bodies, index) ?? "";
            int transpose = ResolveChordTranspose(item, itemDisplay);
            if (formatted.TryGetValue((page, transpose), out var text)) return text;
            var (region1, region2) = Data.SongPageLayout.SplitRegions(page);
            text = JoinOutputBodyText(LyricsDisplayFormatter.FormatSongSlide(region1, showChords, transpose),
                LyricsDisplayFormatter.FormatSongSlide(region2, showChords, transpose));
            formatted[(page, transpose)] = text;
            return text;
        };
    }

    private static T? PageAt<T>(IReadOnlyList<T> pages, int index) where T : class
        => pages.Count == 0 ? null : pages[Math.Clamp(index, 0, pages.Count - 1)];

    private static string TextOrTitle(string? text, string title)
        => string.IsNullOrWhiteSpace(text) ? title : text;

    private LiveQueueItem? GetLiveLyricsItem()
        => GetLiveQueueItem() is { } row && IsLyricsPaginated(row) ? row
            : OutputItem is { } prepared && prepared.Id == _liveItemId && IsLyricsPaginated(prepared) ? prepared : null;

    // PPT 미리보기 VM 의 상태/슬라이드 변화에 슬라이드 이동 커맨드 활성 상태를 동기화.
    private void OnPowerPointPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PowerPoint.PreviewImage) or nameof(PowerPoint.State) or nameof(PowerPoint.AskedSlide)) // (its deck is known once it is Ready)
        {
            OnPropertyChanged(nameof(PreviewVisualSource));
            OnPropertyChanged(nameof(HasPreviewVisualSource));
            OnPropertyChanged(nameof(HasNextPicture));
        }

        if (e.PropertyName is nameof(PowerPoint.State)
            or nameof(PowerPoint.AskedSlide)
            or nameof(PowerPoint.SlideNumber)
            or nameof(PowerPoint.SlideCount)
            or nameof(PowerPoint.PreviewImage))
        {
            OnPropertyChanged(nameof(PreviewNavigationPositionLabel));
            OnPropertyChanged(nameof(PreviewVisualSlideNumber));
            OnPropertyChanged(nameof(PreviewVisualFillMode));
            NotifyPreviewPanelDisplayProperties();
            NotifyCommandStates();
        }
    }

    private void OnOutputPowerPointPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OutputPowerPoint.PreviewImage))
        {
            OnPropertyChanged(nameof(OutputVisualSource));
            OnPropertyChanged(nameof(HasOutputVisualSource));
            OnPropertyChanged(nameof(IsOutputVisualContext));
        }

        if (e.PropertyName is nameof(OutputPowerPoint.State)
            or nameof(OutputPowerPoint.SlideNumber)
            or nameof(OutputPowerPoint.SlideCount)
            or nameof(OutputPowerPoint.PreviewImage))
        {
            OnPropertyChanged(nameof(OutputNavigationPositionLabel));
            OnPropertyChanged(nameof(OutputVisualSlideNumber));
            NotifyOutputPanelDisplayProperties();
            NotifyCommandStates();
        }
    }

    private void OnMediaPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        SyncOnAirMark();
        if (e.PropertyName is nameof(Media.MediaType) or nameof(Media.State)) OnPropertyChanged(nameof(IsOutputCameraOn));
        if (e.PropertyName == nameof(Media.State)) CloseOutputCommand.NotifyCanExecuteChanged();
        if (e.PropertyName == nameof(Media.State))
        {
            // a116: a clip stopped over another live item is taken down: its still picture would cover the lyrics.
            if (Media.State == MediaPlaybackState.Stopped && IsShowRunning && _output.Current.IsOpen
                && Media.HasFilePlayback && !Media.HasSoundFile && !IsLiveItemsOwnClip) Media.Unload();
            else LoadSelectedMediaAgain();
            NameMediaDisplay(); // (a123: also for a clip the player's own buttons start)
            if (Media.State == MediaPlaybackState.Playing && OutputItem is { } live) MarkSentMedia(live);
            if (Media.State == MediaPlaybackState.Playing) SettleSentVideo();
            // (Played on after a pause it stays whose it was: under a notice the sent row's sound is not the live item's.)
            if (Media.State == MediaPlaybackState.Playing && Media.HasSoundFile && !_clipStarted) Media.MarkByHand(!IsLoadedTheLiveItems);
            // Whichever button or key started it: a sound file shows nothing else of itself.
            if (Media.State == MediaPlaybackState.Playing && Media.HasSoundFile)
                StatusText = UiText.Format("MainViewModel", "OutputMediaPlaying", MediaDisplayName(Media.Source));
            var rowSound = _rowSound;
            _rowSound = null;
            // (only at its start: a sound that played, whose device is gone, would begin again in a window of that player)
            bool toWindows = Media.State == MediaPlaybackState.Failed && rowSound != null && Media.Position == TimeSpan.Zero;
            if (Media.State != MediaPlaybackState.Failed) _clipStarted = Media.IsPlayingOrPaused; else if (toWindows) _clipStarted = false;
            if (toWindows) OpenInWindowsPlayer(rowSound!);
            // The file took the one player from the live camera: the window the camera opened (a083) is the file's now.
            if (Media.State == MediaPlaybackState.Playing && Media.HasFilePlayback && IsOutputTheCamerasAlone)
                (_cameraOpenedOutput, _videoOpenedOutput) = (false, true);
            CloseVideosOutput();
        }
        if (e.PropertyName == nameof(Media.StatusText) && Media.State == MediaPlaybackState.Failed
            && (Media.PlayerDisplay != null || _clipStarted))
            StatusText = Media.StatusText;
        if (e.PropertyName is nameof(Media.Source) or nameof(Media.State)) // (a camera's name)
        {
            KeepPageOnSelectedClip();
            NotifyOutputMediaProperties(); // (a141: also whether there is a strip)
            PlayOutputMediaCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(LiveCameraName));
        }
        if (e.PropertyName is nameof(Media.Source)
            or nameof(Media.State)
            or nameof(Media.StatusText)
            or nameof(Media.Position)
            or nameof(Media.Duration)
            or nameof(Media.PositionText)
            or nameof(Media.DurationText))
        {
            OnPropertyChanged(nameof(OutputMediaStatusText));
            OnPropertyChanged(nameof(OutputMediaPlayPauseSymbol));
        }
    }

    private bool _clipStarted; // what failed had been started: the operator is told (a141: also when it fails before its first second)

    // Media that plays is not replaced by a list selection (ApplySelectedItemContentAsync). Once it is stopped
    // outside a show, the transport belongs to the selected row again; in a show it stays with the live item.
    // a116: output media leaves nothing loaded when it ends, so the selected row is loaded then, in a show too, and the
    // preview's play button works at once. (a128: the audience does not see it, so a video too while their window is open.)
    private void LoadSelectedMediaAgain()
    {
        if (PageItem is not { Kind: LiveItemKinds.Media, ContentPath: { Length: > 0 } path } row) return;
        if (Media.State == MediaPlaybackState.Empty
            || (Media.State == MediaPlaybackState.Stopped && !IsShowRunning && !string.Equals(Media.Source, path, StringComparison.OrdinalIgnoreCase)))
            Media.Load(GetItemMediaRequest(row, path));
        else if (Media.State == MediaPlaybackState.Stopped && !IsShowRunning)
            Media.ApplyItemOptions(GetItemMediaRequest(row, path));
    }

    // a141: a video that has no output window gets one on the output monitor, as the live camera does (ToggleOutputCamera). No show starts.
    private void OnMediaPlayRefused(object? sender, EventArgs e)
    {
        if (_output.Current.IsOpen || RefuseDisabledOutput() || RefuseSend(fromOrder: true)) return;
        OpenOutputForVideo(Media.OutputDisplayId);
        _videoOpenedOutput = true;
        Media.PlayPauseCommand.Execute(null);
        CloseVideosOutput(); // (it could not play)
    }

    private bool _videoOpenedOutput; // the output window is there for the video alone: it closes with it

    private void OpenOutputForVideo(string? displayId)
    {
        if (FindMediaDisplay(displayId) is { } display) _output.Open(display, windowed: false);
        else EnsureLiveOutputDisplay();
    }

    private void CloseVideosOutput()
    {
        if (!_videoOpenedOutput || (Media.IsPlayingOrPaused && !Media.HasSoundFile)) return;
        // a143: another video is about to play on this monitor: the desktop is not seen between the two.
        if (Media.Starting is { MediaType: not "Audio" } next
            && (FindMediaDisplay(next.OutputDisplayId) ?? SelectedOutputDisplay ?? GetPreferredOutputDisplay(null)).Id == _output.Current.Display?.Id) return;
        _videoOpenedOutput = false;
        CloseOutputWindow();
    }

    private void CloseOutputWindow()
    {
        _output.Close();
        LiveBar.OutputMonitorName = string.Empty;
    }

    // The show starts in the window a video opened for itself: the video ends and the show has the window. (Its own row's show goes on with it.)
    private void EndVideoForTheShow(LiveQueueItem? first = null)
    {
        if (!_videoOpenedOutput) return;
        _videoOpenedOutput = false;
        if (first is null || !HasOwnMediaFile(first) || !IsLoaded(first.ContentPath)) Media.Unload();
    }

    // a116: nothing plays on after the show, wherever it plays. (A live camera is not the show's: it has its own switch. Nor is a
    // sound the operator started, a126.)
    private void EndMediaWithTheShow()
    {
        if (Media.IsByHand) return;
        if (Media.IsOutputPlayerVisible) Media.Unload();
        else if (Media is { HasFilePlayback: true, IsPlayingOrPaused: true }) Media.StopCommand.Execute(null);
    }

    // a128: after the show no row is waited for: the sent video is let go. The clip that waited for the player, the selected row's or
    // a file from the media tab, gets it; without one the selected row is loaded as before the show.
    private void LetSentVideoGo()
    {
        if (!Media.HasSentVideo) Media.MarkSent(null);
        else if (Media.Waiting is { } next) Media.Load(next);
        else Media.Unload();
    }

    /// <summary>확장자로 오디오/비디오를 추정(미디어 요청 MediaType).</summary>
    private string InferMediaType(string filePath)
        => SourceFileExtensions.Audio(_settings.Current.General.WorkingFolder).Contains(Path.GetExtension(filePath).ToLowerInvariant())
            ? "Audio"
            : "Video";

    // FrmMain: output monitor "None" means no audience window and no show (MonitorLayout.ResolveOutput,
    // Start_Presentation). A monitor the operator picks in this session wins over the saved "None".
    // A custom output area wins over the monitor name, as in MonitorLayout.ResolveOutput: FrmOptions stores
    // "None" for the (disabled) monitor list while the custom area is in use.
    internal bool IsOutputDisabled => _sessionOutputMonitorId is null
        && string.Equals(_settings.Get(AxicultusSettingKeys.DefaultOutputMonitorId), "None", StringComparison.OrdinalIgnoreCase)
        && !Platform.WindowPlacementService.UsesCustomBounds(_settings.Current.LiveOutput);

    /// <summary>The caption of the output monitor combo; it says so when the output is off.</summary>
    public string OutputMonitorCaption => IsOutputDisabled ? UiText.Get("MainViewModel", "OutputCaptionDisabled") : UiText.Get("MainViewModel", "OutputCaption");

    // True, with the reason in the status line, when nothing may be put on an audience screen.
    private bool RefuseDisabledOutput()
    {
        if (!IsOutputDisabled) return false;
        StatusText = UiText.Get("MainViewModel", "OutputDisabled");
        NotifyCommandStates();
        return true;
    }

    // The saved custom output area lies off every screen, so the whole monitor is used instead.
    private string OutputAreaNote => _output.Current is { IsOpen: true, Placement.CustomAreaOffScreen: true }
        ? UiText.Get("MainViewModel", "OutputAreaOffScreen")
        : string.Empty;

    private void OpenOutput()
    {
        if (RefuseDisabledOutput() || RefuseSend(fromOrder: true)) return; // (an empty window: it is opened for the order)
        RefreshDisplays();
        var display = SelectedOutputDisplay ?? GetPreferredOutputDisplay(null);
        _output.Open(display, windowed: true);
        _videoOpenedOutput = _cameraOpenedOutput = false; // (the operator's window now: it stays)
        SelectedOutputDisplay = display;
        LiveBar.OutputMonitorName = _output.Current.Display?.Name ?? string.Empty;
        StatusText = UiText.Format("MainViewModel", "OutputWindowOpened", LiveBar.OutputMonitorName, OutputAreaNote);
        _telemetry.Record(MainCommandIds.OutputOpen, succeeded: true, StatusText);
        NotifyCommandStates();
    }

    private OutputDisplay GetPreferredOutputDisplay(string? preferredId, IReadOnlyList<OutputDisplay>? displays = null)
    {
        var availableDisplays = displays ?? _display.GetDisplays();
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            var preferred = availableDisplays.FirstOrDefault(display =>
                string.Equals(display.Id, preferredId, StringComparison.OrdinalIgnoreCase));
            if (preferred is not null)
            {
                return preferred;
            }
        }

        if (_settings.Get(AxicultusSettingKeys.DisplayAlwaysUseSecondaryMonitor))
        {
            return availableDisplays.FirstOrDefault(display => !display.IsPrimary)
                ?? availableDisplays.FirstOrDefault(display => display.IsPrimary)
                ?? _display.GetPrimaryDisplay();
        }

        return availableDisplays.FirstOrDefault(display => display.IsPrimary)
            ?? (availableDisplays.Count > 0 ? availableDisplays[0] : null)
            ?? _display.GetPrimaryDisplay();
    }

    private async Task CloseOutputAsync()
    {
        if (_session.Current.State != LiveState.Off)
        {
            var ok = await ConfirmLiveSafetyAsync(
                MainCommandIds.OutputClose,
                UiText.Get("MainViewModel", "ConfirmCloseOutputTitle"),
                UiText.Get("MainViewModel", "ConfirmCloseOutputMessage")).ConfigureAwait(true);
            if (!ok)
            {
                return;
            }
        }

        EndMediaWithTheShow();
        BeginEndingShow();
        try
        {
            // The native PowerPoint show is a separate full-screen window; without this it stays on the audience monitor.
            await StopPowerPointSlideShowForLiveAsync().ConfigureAwait(true);
            if (_session.Current.State != LiveState.Off)
            {
                _session.Stop();
                RestoreShowKeySettings();
                LetSentVideoGo();
            }
        }
        finally { _endingShow = false; }

        CloseOutputWindow();
        LoadSelectedMediaAgain();
        SetLiveItemId(null);
        OutputItem = null;
        _listLoadedDuringShow = false; // the panel is emptied; a list loaded during the show has nothing to follow
        OutputPowerPoint.Clear();
        StatusText = UiText.Get("MainViewModel", "OutputWindowClosed");
        _telemetry.Record(MainCommandIds.OutputClose, succeeded: true, StatusText);
        NotifyCommandStates();
    }

    private bool CanCopyPreviewToOutput()
        => PreviewItem is not null && !HasPowerPointLimitViolation;

    private void CopyPreviewToOutput()
    {
        if (RefusePreviewSend()) return;
        var item = PrepareOutputFromPreview();
        if (item is null)
        {
            return;
        }

        if (_session.Current.State == LiveState.Active)
        {
            PublishOutputItemAtPreviewPage(item, MainCommandIds.LivePreviewToOutput);
            return;
        }

        RefreshHiddenOutputPayload(item, MainCommandIds.LivePreviewToOutput);
        _ = DrawOutputDeckAsync(item);
        StatusText = SentStatus(item, UiText.Format("MainViewModel", "OutputReady", item.Title));
        NotifyCommandStates();
    }

    private void CopyPreviewToOutputAndNext()
    {
        if (RefusePreviewSend()) return;
        bool fromSource = IsNonOrderPreview;
        var item = PrepareOutputFromPreview();
        if (item is null)
        {
            return;
        }

        if (_session.Current.State == LiveState.Active)
        {
            PublishOutputItemAtPreviewPage(item, MainCommandIds.LivePreviewToOutput);
        }
        else
        {
            RefreshHiddenOutputPayload(item, MainCommandIds.LivePreviewToOutput);
            _ = DrawOutputDeckAsync(item);
        }

        var next = fromSource ? BringSelectedRowBackToPreview() : MovePreviewSelectionToNext(item);
        StatusText = SentStatus(item, next is null
            ? UiText.Format("MainViewModel", "OutputReady", item.Title)
            : UiText.Format("MainViewModel", "OutputReadyNextPreview", item.Title, next.Title));
        NotifyCommandStates();
    }

    private void CopyPreviewToOutputShortcut()
        => CopyPreviewToOutputFromShortcut(clearBlackAfterCopy: false, MainCommandIds.LivePreviewToOutput);

    private void CopyPreviewToOutputAndClearBlack()
        => CopyPreviewToOutputFromShortcut(clearBlackAfterCopy: true, MainCommandIds.LivePreviewToOutputClearBlack);

    private void CopyPreviewToOutputFromShortcut(bool clearBlackAfterCopy, string commandId)
    {
        if (RefusePreviewSend()) return;
        var item = PrepareOutputFromPreview();
        if (item is null)
        {
            return;
        }

        // FrmMain F7 (KeyboardActionHandler.HandleGlobalFunctionKey): copy, then LiveBlack(false). Clear is its
        // own switch and stays on, so the new item waits under the cleared screen.
        if (clearBlackAfterCopy && IsOutputBlackActive && IsOutputClearActive)
        {
            RefreshHiddenOutputPayload(item, commandId);
            _session.SetBlackout(false);
            StatusText = SentStatus(item, UiText.Get("MainViewModel", "ScreenCleared"));
            NotifyCommandStates();
            return;
        }

        var shouldPublish = _session.Current.State == LiveState.Active
            || (clearBlackAfterCopy && IsOutputBlackActive);
        if (shouldPublish)
        {
            PublishOutputItemAtPreviewPage(item, commandId);
            return;
        }

        RefreshHiddenOutputPayload(item, commandId);
        _ = DrawOutputDeckAsync(item);
        StatusText = SentStatus(item, UiText.Format("MainViewModel", "OutputReady", item.Title));
        NotifyCommandStates();
    }

    private async Task PreviewToLiveAsync()
    {
        if (RefusePreviewSend(starts: true)) return;
        bool fromSource = IsNonOrderPreview;
        var item = PrepareOutputFromPreview(starts: true);
        await PreviewToLiveAsync(item).ConfigureAwait(true);
        if (fromSource && item is not null) BringSelectedRowBackToPreview();
    }

    // A preview that is no worship-order row (a chapter from the unified search, a Bible lookup, a library song).
    private bool IsNonOrderPreview => _sourcePreviewItem is { } source && IndexOfReference(source) < 0;

    // a066: once such a preview is sent, the selected row comes back to the preview, not the row after it: moving on
    // would skip the row the operator had picked. Returns the selected row.
    private LiveQueueItem? BringSelectedRowBackToPreview()
    {
        _ = ShowWorshipSelectionPreviewAsync();
        return SelectedItem;
    }

    private Task PreviewToLiveAsync(LiveQueueItem? item)
    {
        if (item is null)
        {
            return Task.CompletedTask;
        }

        if (_session.Current.State == LiveState.Active)
        {
            PublishOutputItemAtPreviewPage(item, MainCommandIds.LiveGo);
            return Task.CompletedTask;
        }

        if (_session.Current.State == LiveState.Hidden)
        {
            RefreshHiddenOutputPayload(item, MainCommandIds.LiveGo);
            StatusText = SentStatus(item, UiText.Format("MainViewModel", "OutputReady", item.Title));
            NotifyCommandStates();
            return Task.CompletedTask;
        }

        PublishOutputItemAtPreviewPage(item, MainCommandIds.LiveGo); // (it opens the output)
        return Task.CompletedTask;
    }

    private bool CanWorshipListDoubleClick()
        => SelectedItem is { } item && (IsMediaItem(item) || !HasPowerPointLimitViolation);

    private Task WorshipListDoubleClickAsync() => SendWorshipSelectionAsync(goLive: true);

    // goLive false (the caption console's send): an output that is off stays off. The item waits in the output panel,
    // where the caption follows it; live on the screen as well it would be shown twice.
    private async Task SendWorshipSelectionAsync(bool goLive)
    {
        if (SelectedItem is not { } item)
        {
            StatusText = UiText.Get("MainViewModel", "SelectItemToDoubleClick");
            NotifyCommandStates();
            return;
        }

        // Asked of the row now: the text of a Word document is read below, which puts another row in its place. A media row
        // goes to a player of its own, and the caption tab's row waits in the panel while the output is off.
        bool fromOrder = IsFromOrder(item);
        if (!IsMediaItem(item) && (goLive || _session.Current.State is LiveState.Active or LiveState.Hidden) && RefuseSend(item)) return;

        // The row goes out as itself: a library, search or praise-book preview shown since the row was picked would lend
        // it its page (FrmMain reloads the preview on each click of the row; the caption console sends without a click).
        await ShowWorshipSelectionPreviewAsync().ConfigureAwait(true);

        if (IsMediaItem(item))
        {
            PlaySelectedWorshipMedia();
            return;
        }

        // a079: a double click on the row starts the item, at its first slide, whatever slide was picked in the preview; the
        // preview goes there with it, so its picture is what goes out (FrmMain loads the preview again on the row's click).
        if (goLive && ReferenceEquals(SelectedItem, item)) // (another row may have been picked meanwhile: its preview is left)
        {
            LyricsPageIndex = 0;
            if (IsPowerPointItem(item) && item.ContentPath is { Length: > 0 } file
                && (PowerPoint.State == Rendering.PowerPointPreviewState.Rendering || PreviewDeckRead) && PowerPoint.AskedSlide != 1)
            {
                // Waited for only a moment, for its picture in the output: the deck goes out at slide 1, drawn by then or not.
                var drawn = ShowPreviewDeckSlideAsync(file, 1);
                if (PowerPoint.State != Rendering.PowerPointPreviewState.Ready) await Task.WhenAny(drawn, Task.Delay(2000)).ConfigureAwait(true);
            }
        }

        var prepared = PrepareOutputFromItem(item, goLive, fromOrder);
        if (goLive || _session.Current.State is LiveState.Active or LiveState.Hidden)
        {
            await PreviewToLiveAsync(prepared).ConfigureAwait(true);
            return;
        }

        if (!await DrawOutputDeckAsync(prepared).ConfigureAwait(true)) return;

        StatusText = UiText.Format("MainViewModel", "OutputReady", prepared.Title);
        NotifyCommandStates();
    }

    // A deck sent before its preview was drawn (a double-click, F8 right after a pick), the output off: the panel draws it
    // itself. False when another item was sent meanwhile.
    private async Task<bool> DrawOutputDeckAsync(LiveQueueItem prepared)
    {
        if (_session.Current.State != LiveState.Off || !IsPowerPointItem(prepared) || prepared.ContentPath is not { Length: > 0 } deck
            || OutputPowerPoint.State == Rendering.PowerPointPreviewState.Ready) return true;
        var (width, height) = ResolvePptRenderSize();
        await OutputPowerPoint.LoadAsync(deck, Math.Max(1, prepared.SlideNumber), width, height).ConfigureAwait(true);
        if (!ReferenceEquals(OutputItem, prepared)) return false;
        EnsurePowerPointThumbnails(OutputPowerPoint, deck);
        return true;
    }

    private bool CanPreviewToLive()
        => CanCopyPreviewToOutput();

    private void PublishOutputItemAtPreviewPage(LiveQueueItem item, string commandId)
        => PublishOutputItem(item, commandId, LyricsPageIndex);

    // page: the page an item move opens (FrmMain.MoveToOutputItem opens the item on the page it names, whatever
    // the output shows); null for a copy of the preview, which brings the preview's page (a079: for every item. Asked
    // whether the copy was the selected row itself, a library song, copied with its folder's layout, and a preview that is
    // no order row opened on their first page).
    private bool RefreshHiddenOutputPayload(LiveQueueItem item, string commandId, int? page = null)
    {
        if (_session.Current.State != LiveState.Hidden || RefuseDisabledOutput() || RefuseSend(item))
        {
            return false;
        }

        var monitorName = _output.Current.Display?.Name ?? OutputDisplay.PrimaryFallback.Name;
        var prepared = PrepareOutputFromSource(item);
        var lyricsPageIndex = page ?? LyricsPageIndex;
        var projection = prepared with { LyricsPageIndex = lyricsPageIndex };
        if (IsPowerPointItem(prepared) && OutputPowerPoint.SlideNumber > 0)
        {
            projection = projection with { SlideNumber = OutputPowerPoint.SlideNumber };
        }

        SetLiveItemId(prepared.Id);
        LiveTransposeSemitones = 0;
        var start = StartOfSentMedia(projection);
        FollowLiveItemMedia(projection);
        NameMediaDisplay();
        _session.UpdateHiddenContent(ResolveLiveProjection(projection, OutputPowerPoint), monitorName);
        MarkSentMedia(projection);
        PlaySentMedia(projection, start);
        _telemetry.Record(commandId, succeeded: true, $"{prepared.Title} (hidden)");
        return true;
    }

    private bool RefreshHiddenOutputPayloadAtCurrentPosition(LiveQueueItem item, string commandId, bool fileWasRead = false)
    {
        if (_session.Current.State != LiveState.Hidden)
        {
            return false;
        }

        var monitorName = _output.Current.Display?.Name ?? OutputDisplay.PrimaryFallback.Name;
        var prepared = PrepareOutputFromSource(item, fileWasRead);
        OutputItem = prepared;
        SetLiveItemId(prepared.Id);
        LiveTransposeSemitones = 0;
        _session.UpdateHiddenContent(ResolveLiveProjection(prepared, OutputPowerPoint, fileWasRead), monitorName);
        _telemetry.Record(commandId, succeeded: true, $"{prepared.Title} (hidden)");
        return true;
    }

    // starts: the show starts with it (it takes the page itself); else, with the output off, the output panel shows it.
    private LiveQueueItem? PrepareOutputFromPreview(bool starts = false)
    {
        if (PreviewItem is not { } item)
        {
            StatusText = UiText.Get("MainViewModel", "NoPreviewItemToCopy");
            NotifyCommandStates();
            return null;
        }

        RereadTextRow(item);
        return PrepareOutputFromItem(item, starts, IsFromOrder(item));
    }

    private LiveQueueItem PrepareOutputFromItem(LiveQueueItem item, bool starts, bool fromOrder)
    {
        RedrawOutdatedPreviewDeck();
        var prepared = AtPreviewSlide(PrepareOutputFromSource(item), starts);
        _outputFromOrder = fromOrder;
        OutputItem = prepared;
        PrepareOutputPowerPointForPublish(prepared);
        return prepared;
    }

    // a079: the preview's item as it goes out, at the slide picked in it, where what follows does not take it from the preview
    // itself: a deck's slide still being drawn, and with the output off, where the output panel shows the item's own page.
    private LiveQueueItem AtPreviewSlide(LiveQueueItem item, bool starts)
    {
        if (IsPowerPointItem(item)) return PowerPoint.SlideBeingDrawn(item.ContentPath) is { } slide ? item with { SlideNumber = slide } : item;
        return !starts && _session.Current.State == LiveState.Off && IsLyricsPaginated(item) && item.LyricsPageIndex != LyricsPageIndex ? item with { LyricsPageIndex = LyricsPageIndex } : item;
    }

    private LiveQueueItem? MovePreviewSelectionToNext(LiveQueueItem copiedItem)
    {
        var index = IndexOfReference(copiedItem);
        if (index < 0 && SelectedItem is not null)
        {
            index = IndexOfReference(SelectedItem);
        }

        if (index < 0 || index >= Queue.Count - 1)
        {
            return null;
        }

        SelectedItem = Queue[index + 1];
        return SelectedItem;
    }

    /// <summary>The row F11 brings to the preview after sending it (SendToOutputAndNextAsync), for its next slides drawn
    /// ahead (a070); null when the preview stays or there is no row after it.</summary>
    internal LiveQueueItem? RowAfterSend()
    {
        if (PreviewItem is not { } item) return null;
        if (IsNonOrderPreview) return SelectedItem;
        if (ReferenceEquals(item, SelectedItem) && IsPowerPointItem(item)) return null;
        var index = IndexOfReference(item);
        if (index < 0 && SelectedItem is not null) index = IndexOfReference(SelectedItem);
        return index >= 0 && index < Queue.Count - 1 ? Queue[index + 1] : null;
    }

    /// <summary>The page cards the preview would show for <paramref name="item"/> (RebuildPreviewLyricsPages), at its
    /// first page (a070: the next slides drawn ahead).</summary>
    internal IReadOnlyList<OperatorLyricsPageCard> PreviewPagesOf(LiveQueueItem item) => BuildLyricsPageCards(item, 0, preview: true);

    private bool CanGoLive()
        => PreviewItem is not null && !HasPowerPointLimitViolation;

    private bool CanStartOutputLive()
        => GetOutputLiveStartItem() is not null && !HasPowerPointLimitViolation;

    private LiveQueueItem? GetOutputLiveStartItem()
        => OutputItem ?? Queue.FirstOrDefault();

    private async Task GoLiveAsync()
    {
        if (PreviewItem is not { } item)
        {
            _telemetry.Record(MainCommandIds.LiveGo, succeeded: false, "No item selected");
            return;
        }

        await PublishSelectedItemAsync().ConfigureAwait(true);
    }

    private async Task StartOutputLiveAsync()
    {
        if (GetOutputLiveStartItem() is { } waiting) RereadTextRow(waiting);
        if (GetOutputLiveStartItem() is not { } item)
        {
            _telemetry.Record(MainCommandIds.LiveGo, succeeded: false, "No output item");
            NotifyOutputLiveSafetyProperties();
            return;
        }

        // Before the window opens and before the item is copied.
        bool fromOrder = IsFromOrder(item);
        if (RefuseDisabledOutput() || RefuseSend(item))
        {
            NotifyOutputLiveSafetyProperties();
            return;
        }

        // Same database as the validate command, so the gate does not depend on the search tab having been opened.
        var databasePath = ResolveSongDetailDatabasePath() is { Length: > 0 } resolved ? resolved : Search.DatabasePath;
        var problems = await GetWorshipListProblemsAsync(databasePath).ConfigureAwait(true);
        ApplyWorshipListValidationResults(problems, databasePath);
        if (problems.Any(BlocksGoLive))
        {
            _telemetry.Record(MainCommandIds.LiveGo, succeeded: false, StatusText);
            NotifyOutputLiveSafetyProperties();
            NotifyCommandStates();
            return;
        }

        if (!_output.Current.IsOpen)
        {
            EnsureLiveOutputDisplay();
        }

        switch (await KeepOutputPanelDeckAsync(item).ConfigureAwait(true))
        {
            case null:
                if (IsShowRunning) return; // another start went live meanwhile
                StatusText = UiText.Get("MainViewModel", "OutputItemChanged");
                _telemetry.Record(MainCommandIds.LiveGo, succeeded: false, StatusText);
                NotifyCommandStates();
                return;
            case false: await PrepareOutputItemForNavigationAsync(item, fromOrder).ConfigureAwait(true); break;
        }
        var prepared = OutputItem ?? item;
        var lyricsPageIndex = IsLyricsPaginated(prepared) ? GetOutputLyricsPageIndex(prepared) : 0;
        await PublishOutputItemAsync(prepared, MainCommandIds.LiveGo, lyricsPageIndex).ConfigureAwait(true);
    }

    // Starting the show from the output panel: a deck the panel already shows goes out at the slide shown there
    // (kept after the show ended, or picked there), read again first when its file changed since. False: not that deck
    // (prepare it as any start does); null: the panel took another item, or a show started, while the deck was read
    // (start nothing). The row the output was taken from stays its source (a list may hold the deck twice), as does a
    // deck from a source preview.
    private async Task<bool?> KeepOutputPanelDeckAsync(LiveQueueItem item)
    {
        if (!IsOutputDeck(item) || !IsPowerPointItem(item) || item.ContentPath is not { Length: > 0 } path
            || OutputPowerPoint.State != Rendering.PowerPointPreviewState.Ready
            || !string.Equals(OutputPowerPoint.LoadedContentPath, path, StringComparison.OrdinalIgnoreCase)) return false;

        if (DeckChangedOnDisk(OutputPowerPoint, path))
        {
            int show = _showGeneration;
            if (!await LoadOutputDeckNearAsync(path, OutputPowerPoint.SlideNumber, () => show == _showGeneration && IsOutputDeck(item)).ConfigureAwait(true))
                return show != _showGeneration || !IsOutputDeck(item) ? null : false; // a newer draw of the same deck: prepare it
            // Not drawn again: no slide of it is known to go out, so the item is prepared as any start prepares it.
            if (OutputPowerPoint.State != Rendering.PowerPointPreviewState.Ready) return false;
        }

        EnsurePowerPointThumbnails(OutputPowerPoint, path);
        return true;
    }

    private static bool DeckChangedOnDisk(Rendering.PowerPointPreviewViewModel shown, string path)
        => OfficeLib.SlideImageManifest.ReadSource(path) is { } source
            ? !source.Matches(shown.LoadedSourceVersion)
            : shown.LoadedSourceVersion is not null;

    private bool IsOutputDeck(LiveQueueItem item)
        => OutputItem is { } output && output.Id == item.Id
            && string.Equals(output.ContentPath, item.ContentPath, StringComparison.OrdinalIgnoreCase);

    // Draws the output panel's deck at the slide, or at its last one when it has fewer slides now (its first slide tells
    // how many); only a failure of these renders falls back. False: a newer load or clear replaced one of them, or the
    // panel is wanted for something else (stillWanted), so drawing stopped.
    private async Task<bool> LoadOutputDeckNearAsync(string path, int slide, Func<bool> stillWanted)
    {
        var (width, height) = ResolvePptRenderSize();
        slide = Math.Max(1, slide);
        var result = await OutputPowerPoint.LoadAsync(path, slide, width, height).ConfigureAwait(true);
        if (result == Rendering.PowerPointLoadResult.Superseded || !stillWanted()) return false;
        if (result == Rendering.PowerPointLoadResult.Shown || slide == 1) return true;
        result = await OutputPowerPoint.LoadAsync(path, 1, width, height).ConfigureAwait(true);
        if (result == Rendering.PowerPointLoadResult.Superseded || !stillWanted()) return false;
        if (result == Rendering.PowerPointLoadResult.Shown && OutputPowerPoint.SlideCount > 1)
        {
            result = await OutputPowerPoint.LoadAsync(path, Math.Min(slide, OutputPowerPoint.SlideCount), width, height).ConfigureAwait(true);
            if (result == Rendering.PowerPointLoadResult.Superseded || !stillWanted()) return false;
        }
        return true;
    }

    private Task _settlingOutputPanel = Task.CompletedTask;

    // After a show ends the output panel shows its item's deck: drawn again when a render for the show was dropped
    // (another deck was being drawn, or a changed file was being read again), with its whole strip. One settle runs at
    // a time: a later one waits for the earlier and then looks at the panel as it is.
    private Task SettleKeptOutputPanelAsync()
    {
        var earlier = _settlingOutputPanel;
        return _settlingOutputPanel = SettleAfterAsync();

        async Task SettleAfterAsync()
        {
            int show = _showGeneration;
            await Task.WhenAny(earlier).ConfigureAwait(true); // how the earlier one ended does not matter here
            if (IsShowRunning || show != _showGeneration) return; // a show started meanwhile: the panel is its own
            try
            {
                if (OutputItem is not { ContentPath: { Length: > 0 } path } item || !IsPowerPointItem(item)) return;
                bool holdsDeck = OutputPowerPoint.State == Rendering.PowerPointPreviewState.Ready
                    && string.Equals(OutputPowerPoint.LoadedContentPath, path, StringComparison.OrdinalIgnoreCase);
                if (!holdsDeck || DeckChangedOnDisk(OutputPowerPoint, path))
                {
                    int slide = holdsDeck ? OutputPowerPoint.SlideNumber : item.SlideNumber;
                    if (!await LoadOutputDeckNearAsync(path, slide, () => show == _showGeneration && IsOutputDeck(item)).ConfigureAwait(true))
                        return;
                }
                EnsurePowerPointThumbnails(OutputPowerPoint, path);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); } // started without being awaited
        }
    }

    internal Task OutputPanelSettled => _settlingOutputPanel;

    // 상단/메뉴 "송출 후 다음" — 선택 항목을 라이브로 송출하고 곧바로 다음 항목으로 선택을 옮긴다(자동 다음 설정과 무관).
    // FrmMain 지역 btnToOutputMoveNext 의 비송출 복사+다음은 CopyPreviewToOutputAndNextCommand 가 담당한다.
    private async Task SendToOutputAndNextAsync()
    {
        if (PreviewItem is not { } item)
        {
            _telemetry.Record(MainCommandIds.LiveGo, succeeded: false, "No item selected");
            return;
        }

        if (RefuseSend(item)) return; // (the preview stays as well)

        // 자동 advance 를 끈 채 송출한 뒤(중복 이동 방지), 설정과 무관하게 명시적으로 다음 항목으로 이동.
        var published = item;
        bool fromSource = IsNonOrderPreview;
        await PublishSelectedItemAsync(autoAdvance: false).ConfigureAwait(true);
        if (fromSource)
        {
            BringSelectedRowBackToPreview();
        }
        else if (ReferenceEquals(published, SelectedItem))
        {
            AdvanceSelectionToNext(published);
        }
        else
        {
            MovePreviewSelectionToNext(published);
        }

    }

    private bool _endingShow;

    private async Task StopLiveAsync()
    {
        var ok = await ConfirmLiveSafetyAsync(
            MainCommandIds.LiveStop,
            UiText.Get("MainViewModel", "ConfirmStopLiveTitle"),
            UiText.Get("MainViewModel", "ConfirmStopLiveMessage")).ConfigureAwait(true);
        if (!ok)
        {
            NotifyOutputLiveSafetyProperties();
            return;
        }

        await EndShowAsync().ConfigureAwait(true);
    }

    private async Task EndShowAsync()
    {
        if (_endingShow) return;
        if (!IsShowRunning)
        {
            // The show ended, but PowerPoint could not close its slide show then (busy, or not answering): the
            // operator asks again.
            if (!_nativeShowMayExist) return;
            _endingShow = true;
            try
            {
                StatusText = await StopPowerPointSlideShowForLiveAsync().ConfigureAwait(true) is { } stopError
                    ? UiText.Format("MainViewModel", "PowerPointStopFailed", stopError)
                    : UiText.Get("MainViewModel", "SlideShowEnded");
            }
            finally { _endingShow = false; }
            return;
        }
        BeginEndingShow();
        try
        {
            EndMediaWithTheShow();
            var powerPointStopError = await StopPowerPointSlideShowForLiveAsync().ConfigureAwait(true);
            _session.Stop();
            RestoreShowKeySettings();
            LetSentVideoGo();
            if (_output.Current.IsOpen && !_output.Current.Placement.IsWindowed) _output.Close();
            SetLiveItemId(null);
            // The output panel keeps its item, so its deck's thumbnails and slide too (WinForms GoLive(false)).
            if (_listLoadedDuringShow) FollowOutputRowIntoLoadedList();
            StatusText = powerPointStopError is null
                ? UiText.Get("MainViewModel", "LiveStopped")
                : UiText.Format("MainViewModel", "LiveStoppedPowerPointFailed", powerPointStopError);
            _telemetry.Record(MainCommandIds.LiveStop, powerPointStopError is null, StatusText);
            NotifyCommandStates();
        }
        finally { _endingShow = false; }
        LoadSelectedMediaAgain(); // (the transport was the live item's until now)
        _ = SettleKeptOutputPanelAsync(); // not awaited: the live commands are back at once while the deck is drawn
    }

    // The start of a show's end (Esc, live stop, output window close): the show's output moves stop (ShowClosing, a new
    // _showGeneration), and a slide still being drawn for it is dropped, so it neither turns the kept panel nor starts
    // the native show again while PowerPoint closes it.
    private void BeginEndingShow()
    {
        _endingShow = true;
        _showGeneration++;
        OutputPowerPoint.AbandonPendingRender();
    }

    // An error that reached the dispatcher: while a show runs the operator is told and the show stays up
    // (OperationalErrorLog.OnUiException). Returns false when no show runs, so the default policy applies.
    internal bool ReportErrorDuringShow(Exception error)
    {
        if (!IsShowRunning) return false;
        try { StatusText = UiText.Format("MainViewModel", "ErrorOutputKept", error.Message); }
        catch (Exception) { /* the status line is best effort; the show must stay up */ }
        return true;
    }

    private async Task<string?> StopPowerPointSlideShowForLiveAsync()
    {
        try
        {
            await _powerPointSlideShow.StopAsync().ConfigureAwait(true);
            _nativeShowMayExist = false;
            SyncOnAirMark();
            return null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[PPT] Slide show stop failed: {ex.Message}");
            return ex.Message;
        }
    }

    private bool CanMoveNext()
    {
        if (SelectedItem is null) return false;
        var index = Queue.IndexOf(SelectedItem);
        return index >= 0 && index < Queue.Count - 1;
    }

    private bool CanMovePrevious()
    {
        if (SelectedItem is null) return false;
        return Queue.IndexOf(SelectedItem) > 0;
    }

    // The Next/Previous key before this one, up to the point where the next key may act.
    private Task _liveKeyTurn = Task.CompletedTask;
    // A key that cannot act within this time is dropped: a slide change that arrives late is worse than none.
    private static readonly TimeSpan LiveKeyWait = TimeSpan.FromSeconds(2);

    // Next/Previous keys act one at a time, in the order pressed. A key pressed while the one before is still on
    // its way (two click animations in quick succession) belongs to the same item: it must neither be dropped
    // nor, because a command is still running, fall through to the next worship item.
    private async Task ExecuteLiveNavigationShortcutAsync(int direction)
    {
        var deadline = Environment.TickCount64 + (long)LiveKeyWait.TotalMilliseconds;
        while (!_liveKeyTurn.IsCompleted)
        {
            var wait = TimeSpan.FromMilliseconds(Math.Max(1, deadline - Environment.TickCount64));
            try { await _liveKeyTurn.WaitAsync(wait).ConfigureAwait(true); }
            catch (TimeoutException)
            {
                StatusText = UiText.Get("MainViewModel", "KeySkippedBusy");
                return;
            }
        }

        var turn = new TaskCompletionSource();
        _liveKeyTurn = turn.Task;
        try { await MoveLiveByKeyAsync(direction, () => turn.TrySetResult()).ConfigureAwait(true); }
        finally { turn.TrySetResult(); }
    }

    // nextKeyMayAct: called as soon as a native step has moved PowerPoint, before its slide picture is rendered.
    private async Task MoveLiveByKeyAsync(int direction, Action nextKeyMayAct)
    {
        // FrmLaunchShow moves the output slide while Black/Clear is on too; the list selection stays put.
        if (_session.Current.State is LiveState.Active or LiveState.Hidden)
        {
            if (IsGapItemOnDisplay)
            {
                // FrmMain.MoveToSlideOutputItem on item "G": only with "advance to next item" Next opens the
                // next item and Previous returns to the last slide of the item before the gap
                // (FrmLaunchShow.MoveToSlideLiveItem, slide 30000). Without it the gap stays.
                if (_settings.Get(AxicultusSettingKeys.AdvanceNextItem))
                    await MoveOutputItemAsync(direction, atLastPage: direction < 0).ConfigureAwait(true);
                return;
            }

            // A live deck is stepped directly, not through the slide command: that command still counts as
            // running while it renders the picture of the step before.
            if (IsLivePowerPointShowSteppable() && (direction > 0 || _session.Current.PptSlideNumber > 1)
                && await TryStepLivePowerPointAsync(direction > 0, nextKeyMayAct).ConfigureAwait(true))
            {
                return;
            }

            var slideCommand = direction > 0
                ? NextOutputSlideCommand
                : PreviousOutputSlideCommand;
            if (CanMoveOutputSlidePage(direction) && slideCommand.CanExecute(null))
            {
                await slideCommand.ExecuteAsync(null).ConfigureAwait(true);
                return;
            }

            if (_settings.Get(AxicultusSettingKeys.AdvanceNextItem))
            {
                var itemCommand = direction > 0
                    ? NextOutputItemCommand
                    : PreviousOutputItemCommand;
                if ((CanMoveOutputItem(direction) || (direction > 0 && CanShowGapItem())) && itemCommand.CanExecute(null))
                {
                    // FrmLaunchShow.MoveToSlideLiveItem: Previous from the first slide opens the previous item on
                    // its last slide (slide 30000). The item keys (PageUp) keep opening it on the first.
                    if (direction < 0) await MoveOutputItemAsync(-1, atLastPage: true).ConfigureAwait(true);
                    else await itemCommand.ExecuteAsync(null).ConfigureAwait(true);
                    return;
                }
            }

            StatusText = direction > 0
                ? UiText.Get("MainViewModel", "NoNextOutputSlide")
                : UiText.Get("MainViewModel", "NoPreviousOutputSlide");
            NotifyCommandStates();
            return;
        }

        var previewCommand = direction > 0
            ? NextItemCommand
            : PreviousItemCommand;
        if (previewCommand.CanExecute(null))
        {
            previewCommand.Execute(null);
        }
    }

    private void NextItem()
    {
        if (!CanMoveNext() || SelectedItem is null)
        {
            return;
        }

        SelectedItem = Queue[Queue.IndexOf(SelectedItem) + 1];
        _telemetry.Record(MainCommandIds.LiveNext, succeeded: true, SelectedItem.Title);
        if (_session.Current.State == LiveState.Active)
        {
            PublishSelectedItem();
        }
    }

    private void PreviousItem()
    {
        if (!CanMovePrevious() || SelectedItem is null)
        {
            return;
        }

        SelectedItem = Queue[Queue.IndexOf(SelectedItem) - 1];
        _telemetry.Record(MainCommandIds.LivePrevious, succeeded: true, SelectedItem.Title);
        if (_session.Current.State == LiveState.Active)
        {
            PublishSelectedItem();
        }
    }

    private bool CanMovePreviewItem()
        => Queue.Count > 0;

    private void MovePreviewItem(int delta)
    {
        if (Queue.Count == 0)
        {
            return;
        }

        var index = GetPreviewSelectionIndex();
        var targetIndex = delta < 0
            ? Math.Max(index - 1, 0)
            : Math.Min(index + 1, Queue.Count - 1);
        if (index < 0)
        {
            targetIndex = 0;
        }

        MovePreviewItemToIndex(targetIndex);
    }

    private void MovePreviewItemToIndex(int targetIndex)
    {
        if (Queue.Count == 0)
        {
            return;
        }

        var clamped = Math.Clamp(targetIndex, 0, Queue.Count - 1);
        SelectedItem = Queue[clamped];
        StatusText = UiText.Format("MainViewModel", "PreviewSelected", SelectedItem.Title);
        NotifyCommandStates();
    }

    private int GetPreviewSelectionIndex()
    {
        if (SelectedItem is null)
        {
            return -1;
        }

        var index = IndexOfReference(SelectedItem);
        if (index >= 0)
        {
            return index;
        }

        for (var i = 0; i < Queue.Count; i++)
        {
            if (string.Equals(Queue[i].Id, SelectedItem.Id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private bool CanJumpToNextNonRotatePreviewItem()
    {
        var index = GetPreviewSelectionIndex();
        if (index < 0)
        {
            return false;
        }

        for (var i = index + 1; i < Queue.Count; i++)
        {
            if (IsKnownOrPotentialNonRotatingOutputItem(Queue[i]))
            {
                return true;
            }
        }

        return false;
    }

    private async Task JumpToNextNonRotatePreviewItemAsync()
    {
        var target = await FindNextNonRotatingPreviewItemAsync().ConfigureAwait(true);
        if (target is null)
        {
            StatusText = UiText.Get("MainViewModel", "NoNextPreviewNonRotating");
            NotifyCommandStates();
            return;
        }

        MovePreviewItemToIndex(IndexOfReference(target));
        StatusText = UiText.Format("MainViewModel", "PreviewNonRotatingSelected", target.Title);
        NotifyCommandStates();
    }

    internal OutputDisplay EnsureCameraOutputDisplay()
        => _output.Current.IsOpen && _output.Current.Display is { } display ? display : EnsureLiveOutputDisplay();

    private OutputDisplay EnsureLiveOutputDisplay()
    {
        RefreshDisplays();
        var display = SelectedOutputDisplay
            ?? _output.Current.Display
            ?? GetPreferredOutputDisplay(null);

        if (!_output.Current.IsOpen)
        {
            _output.Open(display, windowed: false);
        }
        else if (_output.Current.Display != display || _output.Current.Placement.IsWindowed)
        {
            _output.MoveTo(display, windowed: false);
        }

        SelectedOutputDisplay = display;
        LiveBar.OutputMonitorName = display.Name;
        return display;
    }

    private static string GetPowerPointOutputMonitorName(OutputDisplay display)
        => string.IsNullOrWhiteSpace(display.Id) ? display.Name : display.Id;

    private async Task<LiveQueueItem?> FindNextNonRotatingPreviewItemAsync()
    {
        var index = GetPreviewSelectionIndex();
        if (index < 0)
        {
            return null;
        }

        var inspectedPowerPoint = false;
        for (var i = index + 1; i < Queue.Count; i++)
        {
            var candidate = Queue[i];
            var hadKnownSlideCount = !IsPowerPointItem(candidate)
                || TryGetKnownPowerPointSlideCount(candidate, out _);
            if (await IsNonRotatingPreviewItemAsync(candidate).ConfigureAwait(true))
            {
                return candidate;
            }

            inspectedPowerPoint |= IsPowerPointItem(candidate) && !hadKnownSlideCount;
        }

        if (inspectedPowerPoint)
        {
            await ApplySelectedItemContentAsync(SelectedItem).ConfigureAwait(true);
        }

        return null;
    }

    private bool CanMoveOutputNext()
        => CanUseOutputItemNavigation();

    private bool CanMoveOutputPrevious()
        => CanUseOutputItemNavigation();

    private bool CanUseOutputItemNavigation()
        => Queue.Count > 0 && TryGetOutputNavigationIndex(out _);

    private bool CanMoveOutputItem(int delta)
    {
        if (!TryGetOutputNavigationIndex(out var index))
        {
            return false;
        }

        return delta > 0
            ? index < Queue.Count - 1
            : index > 0;
    }

    private bool CanJumpToNextNonRotateOutputItem()
    {
        if (!TryGetOutputNavigationIndex(out var index))
        {
            return false;
        }

        for (var i = index + 1; i < Queue.Count; i++)
        {
            if (IsKnownOrPotentialNonRotatingOutputItem(Queue[i]))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryGetOutputNavigationIndex(out int index)
    {
        index = -1;
        var item = GetOutputNavigationItem();
        if (item is null)
        {
            return false;
        }

        index = IndexOfOutputRow(item);
        return index >= 0;
    }

    // The row an output item stands for. The output item of a library song is a copy of its row, and the same
    // song can be in the list twice, so the row it was taken from comes before a search by id.
    private int IndexOfOutputRow(LiveQueueItem item)
    {
        var index = IndexOfReference(item);
        if (index < 0 && !_outputFromSourcePreview && _outputFormatSource is { } row
            && string.Equals(row.Id, item.Id, StringComparison.Ordinal))
        {
            index = IndexOfReference(row);
        }

        for (var i = 0; index < 0 && i < Queue.Count; i++)
        {
            if (string.Equals(Queue[i].Id, item.Id, StringComparison.Ordinal))
            {
                index = i;
            }
        }

        return index;
    }

    private LiveQueueItem? GetOutputNavigationItem()
    {
        if (_session.Current.State != LiveState.Off && GetLiveQueueItem() is { } live)
        {
            return live;
        }

        if (OutputItem is { } output)
        {
            return output;
        }

        return null;
    }

    private async Task MoveOutputItemAsync(int delta, bool atLastPage = false)
    {
        if (ShowClosing || !TryGetOutputNavigationIndex(out var index))
        {
            return;
        }
        int show = _showGeneration;

        // FrmMain.MoveToOutputItem: with a gap option Next shows the gap screen first, also after the last item.
        // From the gap, Next opens the following item and Previous the item the gap follows.
        var onGap = IsGapItemOnDisplay;
        if (delta > 0 && !onGap && CanShowGapItem())
        {
            await ShowGapItemAsync().ConfigureAwait(true);
            return;
        }

        var targetIndex = Math.Clamp(onGap && delta < 0 ? index : index + delta, 0, Queue.Count - 1);
        if (targetIndex == index && !(onGap && delta < 0))
        {
            return;
        }

        var target = Queue[targetIndex];
        RereadTextRow(target);
        await PrepareOutputItemForNavigationAsync(target).ConfigureAwait(true);
        if (show != _showGeneration) return;
        var page = 0;
        if (atLastPage)
        {
            if (IsPowerPointItem(target))
            {
                if (target.ContentPath is { Length: > 0 } deck
                    && OutputPowerPoint.State == Rendering.PowerPointPreviewState.Ready && OutputPowerPoint.SlideCount > 1)
                {
                    var (width, height) = ResolvePptRenderSize();
                    await OutputPowerPoint.LoadAsync(deck, OutputPowerPoint.SlideCount, width, height).ConfigureAwait(true);
                }
            }
            else
            {
                // The pages of a Bible passage or a text file exist only once the row is prepared for output.
                page = Math.Max(0, BuildLyricsPageModel(PrepareLiveItemForOutput(target)).Count - 1);
            }
        }

        if (show != _showGeneration) return;
        if (_session.Current.State == LiveState.Active)
        {
            PublishOutputItem(target, delta > 0 ? MainCommandIds.LiveNext : MainCommandIds.LivePrevious, page);
            return;
        }

        if (_session.Current.State == LiveState.Hidden)
        {
            RefreshHiddenOutputPayload(target, delta > 0 ? MainCommandIds.LiveNext : MainCommandIds.LivePrevious, page);
            StatusText = SentStatus(target, UiText.Format("MainViewModel", "OutputHiddenReady", target.Title));
            NotifyCommandStates();
            return;
        }

        StatusText = UiText.Format("MainViewModel", "OutputReady", target.Title);
        NotifyCommandStates();
    }

    private async Task MoveOutputItemToIndexAsync(int targetIndex, string commandId)
    {
        if (ShowClosing || !TryGetOutputNavigationIndex(out var index))
        {
            return;
        }
        int show = _showGeneration;

        // From the gap screen the item it follows is a move too (FrmMain First/Last load the item directly).
        if (targetIndex < 0 || targetIndex >= Queue.Count || (targetIndex == index && !IsGapItemOnDisplay))
        {
            return;
        }

        var target = Queue[targetIndex];
        RereadTextRow(target);
        await PrepareOutputItemForNavigationAsync(target).ConfigureAwait(true);
        if (show != _showGeneration) return;
        if (_session.Current.State == LiveState.Active)
        {
            PublishOutputItem(target, commandId);
            return;
        }

        if (_session.Current.State == LiveState.Hidden)
        {
            RefreshHiddenOutputPayload(target, commandId, page: 0);
            StatusText = SentStatus(target, UiText.Format("MainViewModel", "OutputHiddenReady", target.Title));
            NotifyCommandStates();
            return;
        }

        StatusText = UiText.Format("MainViewModel", "OutputReady", target.Title);
        NotifyCommandStates();
    }

    // fromOrder: what the caller found before the item was copied; null: judged here.
    private async Task PrepareOutputItemForNavigationAsync(LiveQueueItem item, bool? fromOrder = null)
    {
        _outputFromOrder = fromOrder ?? IsFromOrder(item);
        _outputFormatSource = item;
        _outputFromSourcePreview = false;
        OutputItem = item;

        if (!IsPowerPointItem(item) || string.IsNullOrEmpty(item.ContentPath))
        {
            OutputPowerPoint.Clear();
            return;
        }

        bool previewed = PowerPoint.State == Rendering.PowerPointPreviewState.Ready
            && string.Equals(PowerPoint.LoadedContentPath, item.ContentPath, StringComparison.OrdinalIgnoreCase);
        if (previewed && !DeckChangedOnDisk(PowerPoint, item.ContentPath))
        {
            OutputPowerPoint.CopyFrom(PowerPoint);
            EnsurePowerPointThumbnails(OutputPowerPoint, item.ContentPath);
            return;
        }

        // Saved since its preview was drawn: read again, at the slide the preview is at (or goes to).
        var slide = PowerPoint.SlideBeingDrawn(item.ContentPath) ?? (previewed ? PowerPoint.SlideNumber : Math.Max(1, item.SlideNumber));
        var (width, height) = ResolvePptRenderSize();
        if (await OutputPowerPoint.LoadAsync(item.ContentPath, slide, width, height).ConfigureAwait(true) == Rendering.PowerPointLoadResult.Failed && slide > 1)
            await OutputPowerPoint.LoadAsync(item.ContentPath, 1, width, height).ConfigureAwait(true); // (saved with fewer slides)
        if (OutputPowerPoint.State == Rendering.PowerPointPreviewState.Ready)
        {
            EnsurePowerPointThumbnails(OutputPowerPoint, item.ContentPath);
        }
    }

    private void PublishOutputItem(LiveQueueItem item, string commandId, int lyricsPageIndex = 0)
        => _ = PublishOutputItemAsync(item, commandId, lyricsPageIndex);

    // A show is closing (PowerPoint was told to stop it): nothing new goes live until it has, or a new native show could
    // start after the stop and stay on the audience screen.
    private bool RefuseWhileShowCloses()
    {
        if (!ShowClosing) return false;
        StatusText = UiText.Get("MainViewModel", "ShowEnding");
        return true;
    }

    private async Task PublishOutputItemAsync(LiveQueueItem item, string commandId, int lyricsPageIndex = 0)
    {
        if (RefuseWhileShowCloses() || RefuseDisabledOutput() || RefuseSend(item)) return;
        item = await LoadWordTextAsync(item).ConfigureAwait(true) ?? item;
        var display = EnsureLiveOutputDisplay();
        var prepared = PrepareOutputFromSource(item);
        OutputItem = prepared;
        SetLiveItemId(prepared.Id);
        LiveTransposeSemitones = 0;

        var projection = prepared with { LyricsPageIndex = lyricsPageIndex };
        if (IsPowerPointItem(prepared) && OutputPowerPoint.SlideNumber > 0)
        {
            projection = projection with { SlideNumber = OutputPowerPoint.SlideNumber };
        }

        if (!await PublishLiveProjectionAsync(projection, display).ConfigureAwait(true))
        {
            return;
        }

        StatusText = LiveStatusOf(prepared);
        _telemetry.Record(commandId, succeeded: true, prepared.Title);
        NotifyCommandStates();
    }

    private Task<bool> PublishLiveProjectionAsync(LiveQueueItem projection, OutputDisplay display)
    {
        var start = StartOfSentMedia(projection);
        FollowLiveItemMedia(projection);
        NameMediaDisplay();
        _session.GoLive(ResolveLiveProjection(projection, OutputPowerPoint), display.Name);
        MarkSentMedia(projection);
        PlaySentMedia(projection, start);
        return StartPowerPointSlideShowForLiveAsync(projection, GetPowerPointOutputMonitorName(display));
    }

    // a141: a media row's file plays at the send, also under Black or Clear (FrmLaunchShow.LoadItem). Asked before the send: where it
    // starts, which is where the bar stands. Null: nothing is to be played, or its clip stays as it is: it plays, or the operator
    // paused it and its row is still live. A file that is missing plays nothing, and the live camera keeps the output while its own
    // switch is on. (A row's camera gives way to it.)
    private TimeSpan? StartOfSentMedia(LiveQueueItem projection)
    {
        // (Two rows of one file have the same id. Items from outside the list: a new preview of the same file is the same item.)
        bool sameRow = ReferenceEquals(_outputFormatSource, _sentRow)
            || (_sentRow is { } last && IndexOfReference(last) < 0 && IndexOfReference(_outputFormatSource) < 0);
        _sentRow = _outputFormatSource;
        if (!HasOwnMediaFile(projection) || !TryResolveExistingFile(projection.ContentPath, out _) || Media.IsLiveCameraOn) return null;
        if (!IsLoaded(projection.ContentPath)) return TimeSpan.Zero;
        bool stays = Media.PlayerDisplay is null && (Media.State == MediaPlaybackState.Playing
            || (Media.State == MediaPlaybackState.Paused && _session.Current.CurrentItemId == projection.Id && sameRow));
        return stays ? null : Media.Position;
    }

    private LiveQueueItem? _sentRow; // the row of the last send, as the list has it now

    private void PlaySentMedia(LiveQueueItem projection, TimeSpan? start)
    {
        if (start is not { } place) return;
        if (!IsLoaded(projection.ContentPath) || Media.State == MediaPlaybackState.Failed) // (the row was not chosen, or its file failed)
            Media.Load(GetItemMediaRequest(projection, projection.ContentPath!));
        if (Media.Position != place) Media.Seek(place);
        if (Media.PlayPauseCommand.CanExecute(null)) Media.PlayPauseCommand.Execute(null);
    }

    // FrmLaunchShow.LoadItem: the media player follows the live item, also while the output is black, cleared or
    // hidden. Selecting another row no longer replaces media that is playing or paused
    // (ApplySelectedItemContentAsync), so a new live item does it here: its own clip is loaded, and any other
    // item takes the old clip (also audio only) down. A video that was sent and is stopped or paused is only set aside: the
    // output window hides it, and its picture is there again when its row comes back (a128). There is one player, so a media
    // row takes it. A stopped sound covers nothing: it stays, for Ctrl+M (a116). A sound the operator started plays on until
    // an item with a medium of its own is live (a126); when that is the same sound, it is the live item's from then on.
    private void FollowLiveItemMedia(LiveQueueItem projection)
    {
        EndVideoForTheShow(projection);
        if (Media.PlayerDisplay is null
            && (Media.State is MediaPlaybackState.Empty or MediaPlaybackState.Failed || Media.MediaType == "Live Camera"))
        {
            return;
        }

        if (Media.IsByHand && !HasOwnMedium(projection)) return;

        if (Media.PlayerDisplay is null && IsOutputMediaOf(projection))
        {
            // The same clip goes on as this item's, also when it stopped: Space and the player's own button only play what is loaded.
            Media.ApplyItemOptions(GetItemMediaRequest(projection, Media.Source));
            if (HasOwnMedium(projection)) Media.MarkByHand(false);
            return;
        }

        if (Media.PlayerDisplay is null && !(Media.IsPlayingOrPaused || (Media.State == MediaPlaybackState.Stopped && !Media.HasSoundFile))) return;

        if (projection is { Kind: LiveItemKinds.Media, ContentPath: { Length: > 0 } path })
            Media.Load(GetItemMediaRequest(projection, path) with { Duration = IsLoaded(path) ? Media.Duration : TimeSpan.Zero });
        else if (Media.State == MediaPlaybackState.Playing || !Media.HasSentVideo)
            Media.Unload();
    }

    // a128: the clip in the output window is this media row's own, and the row was sent or its clip played: the window shows it
    // from now on, as long as the row is live. (OutputWindow.UpdateClipShown)
    private void MarkSentMedia(LiveQueueItem live)
    {
        if (IsMediaItem(live) && IsOutputMediaOf(live)) Media.MarkSent(live.Id);
    }

    // True when the media in the output window is the one this item plays (its file, its assigned media or
    // the default media), so that going live with the item itself keeps it running.
    private bool IsOutputMediaOf(LiveQueueItem item) => IsMediaOf(item, Media.Source);

    private bool IsMediaOf(LiveQueueItem item, string source)
        => string.Equals(source, item.ContentPath, StringComparison.OrdinalIgnoreCase)
            || string.Equals(source, ResolveWorshipOutputMediaPath(item), StringComparison.OrdinalIgnoreCase);

    // A media row, or an item that a medium is given to: its own or the list's. (FrmLaunchShow.LoadItem plays the same ones. A deck plays
    // none, and a file that only has the item's title is given to nothing. a141: nor does a media row whose file is missing.)
    private bool HasOwnMedium(LiveQueueItem item) => IsMediaItem(item) ? !HasOwnMediaFile(item) || TryResolveExistingFile(item.ContentPath, out _)
        : (!IsPowerPointItem(item) && (TryGetExplicitItemMedia(item, out var source) || TryResolveDefaultMediaPath(out source)) && source is not null);

    private async Task JumpToNextNonRotateOutputItemAsync()
    {
        if (ShowClosing) return;
        int show = _showGeneration;
        var target = await FindNextNonRotatingOutputItemAsync().ConfigureAwait(true);
        if (show != _showGeneration) return;
        if (target is null)
        {
            StatusText = UiText.Get("MainViewModel", "NoNextOutputNonRotating");
            NotifyCommandStates();
            return;
        }

        await PrepareOutputItemForNavigationAsync(target).ConfigureAwait(true);
        if (show != _showGeneration) return;
        if (_session.Current.State == LiveState.Active)
        {
            await PublishOutputItemAsync(target, MainCommandIds.LiveNext).ConfigureAwait(true);
            return;
        }

        if (_session.Current.State == LiveState.Hidden)
        {
            RefreshHiddenOutputPayload(target, MainCommandIds.LiveNext, page: 0);
            StatusText = SentStatus(target, UiText.Format("MainViewModel", "OutputNonRotatingHiddenReady", target.Title));
            NotifyCommandStates();
            return;
        }

        StatusText = UiText.Format("MainViewModel", "OutputNonRotatingReady", target.Title);
        NotifyCommandStates();
    }

    private async Task<LiveQueueItem?> FindNextNonRotatingOutputItemAsync()
    {
        if (!TryGetOutputNavigationIndex(out var index))
        {
            return null;
        }

        var restoreItem = GetOutputNavigationItem();
        bool? restoreFromOrder = restoreItem is null ? null : IsFromOrder(restoreItem);
        for (var i = index + 1; i < Queue.Count; i++)
        {
            RereadTextRow(Queue[i]);
            if (await IsNonRotatingOutputItemAsync(Queue[i]).ConfigureAwait(true))
            {
                return Queue[i];
            }
        }

        if (restoreItem is not null && !ReferenceEquals(OutputItem, restoreItem))
        {
            await PrepareOutputItemForNavigationAsync(restoreItem, restoreFromOrder).ConfigureAwait(true);
        }

        return null;
    }

    private async Task<bool> IsNonRotatingOutputItemAsync(LiveQueueItem item)
    {
        if (!IsPowerPointItem(item))
        {
            return IsNonRotatingOutputItem(item);
        }

        if (TryGetKnownPowerPointSlideCount(item, out var slideCount))
        {
            return slideCount <= 1;
        }

        await PrepareOutputItemForNavigationAsync(item).ConfigureAwait(true);
        return TryGetKnownPowerPointSlideCount(item, out slideCount) && slideCount <= 1;
    }

    private async Task<bool> IsNonRotatingPreviewItemAsync(LiveQueueItem item)
    {
        if (!IsPowerPointItem(item))
        {
            return IsNonRotatingOutputItem(item);
        }

        if (TryGetKnownPowerPointSlideCount(item, out var slideCount))
        {
            return slideCount <= 1;
        }

        if (string.IsNullOrWhiteSpace(item.ContentPath))
        {
            return true;
        }

        var slide = item.SlideNumber <= 0 ? 1 : item.SlideNumber;
        var (width, height) = ResolvePptRenderSize();
        await PowerPoint.LoadAsync(item.ContentPath, slide, width, height).ConfigureAwait(true);
        return TryGetKnownPowerPointSlideCount(item, out slideCount) && slideCount <= 1;
    }

    private bool IsKnownOrPotentialNonRotatingOutputItem(LiveQueueItem item)
    {
        if (!IsPowerPointItem(item))
        {
            return IsNonRotatingOutputItem(item);
        }

        return !TryGetKnownPowerPointSlideCount(item, out var slideCount) || slideCount <= 1;
    }

    private bool IsNonRotatingOutputItem(LiveQueueItem item)
    {
        if (IsPowerPointItem(item))
        {
            return TryGetKnownPowerPointSlideCount(item, out var slideCount) && slideCount <= 1;
        }

        if (IsLyricsPaginated(item))
        {
            return BuildLyricsPageModel(item).Count <= 1;
        }

        return true;
    }

    private bool TryGetKnownPowerPointSlideCount(LiveQueueItem item, out int slideCount)
    {
        slideCount = 0;
        if (string.IsNullOrWhiteSpace(item.ContentPath))
        {
            return true;
        }

        if (OutputPowerPoint.State == Rendering.PowerPointPreviewState.Ready
            && string.Equals(OutputPowerPoint.LoadedContentPath, item.ContentPath, StringComparison.OrdinalIgnoreCase))
        {
            slideCount = OutputPowerPoint.SlideCount;
            return true;
        }

        if (PowerPoint.State == Rendering.PowerPointPreviewState.Ready
            && string.Equals(PowerPoint.LoadedContentPath, item.ContentPath, StringComparison.OrdinalIgnoreCase))
        {
            slideCount = PowerPoint.SlideCount;
            return true;
        }

        return false;
    }

    // 예배 순서의 첫 항목으로 이동(레거시 First). 이미 첫 항목이거나 큐가 비면 아무것도 안 한다. 라이브면 송출.
    private void FirstItem()
    {
        if (!CanMovePrevious() || Queue.Count == 0)
        {
            return;
        }

        SelectedItem = Queue[0];
        _telemetry.Record(MainCommandIds.LiveFirst, succeeded: true, SelectedItem!.Title);
        if (_session.Current.State == LiveState.Active)
        {
            PublishSelectedItem();
        }
    }

    // 예배 순서의 마지막 항목으로 이동(레거시 Last). 이미 마지막이거나 큐가 비면 아무것도 안 한다. 라이브면 송출.
    private void LastItem()
    {
        if (!CanMoveNext() || Queue.Count == 0)
        {
            return;
        }

        SelectedItem = Queue[Queue.Count - 1];
        _telemetry.Record(MainCommandIds.LiveLast, succeeded: true, SelectedItem!.Title);
        if (_session.Current.State == LiveState.Active)
        {
            PublishSelectedItem();
        }
    }

    private bool CanUseLiveSafetyAction() => _session.Current.State is LiveState.Active or LiveState.Hidden;

    private bool CanToggleOutputLive()
        => _session.Current.State is LiveState.Active or LiveState.Hidden || CanStartOutputLive();

    // FrmMain LiveBlack / LiveClear: two independent switches. Turning Black off returns to Clear when Clear is on.
    private async Task ToggleOutputBlackAsync()
    {
        if (IsOutputBlackActive)
        {
            // Hide is a switch of its own, as Clear is: Black went on over a hidden output, so it stays hidden.
            if (_hiddenUnderBlack && !IsOutputClearActive) _session.HideOutput(blackout: false);
            else _session.SetBlackout(false);
            _hiddenUnderBlack = false;
            StatusText = IsOutputClearActive ? UiText.Get("MainViewModel", "ScreenCleared") : IsOutputHideActive ? UiText.Get("MainViewModel", "OutputHidden") : UiText.Get("MainViewModel", "OutputRestored");
            NotifyCommandStates();
            return;
        }

        await HideOutputAsync(blackout: true).ConfigureAwait(true);
    }

    private bool _hiddenUnderBlack;

    private async Task ToggleOutputClearAsync()
    {
        if (IsOutputClearActive)
        {
            _session.SetCleared(false);
            StatusText = IsOutputBlackActive ? UiText.Get("MainViewModel", "BlackScreenShown") : UiText.Get("MainViewModel", "OutputRestored");
            NotifyCommandStates();
            return;
        }

        await ClearOutputAsync().ConfigureAwait(true);
    }

    private async Task ToggleOutputLiveAsync()
    {
        if (_session.Current.State is LiveState.Active or LiveState.Hidden)
        {
            await StopLiveAsync().ConfigureAwait(true);
            return;
        }

        if (CanStartOutputLive())
        {
            await StartOutputLiveAsync().ConfigureAwait(true);
            return;
        }

        NotifyOutputLiveSafetyProperties();
    }

    private async Task HideOutputAsync(bool blackout)
    {
        var actionName = blackout ? MainCommandIds.LiveBlack : MainCommandIds.LiveHide;
        if (!blackout)
        {
            var ok = await ConfirmLiveSafetyAsync(
                actionName,
                UiText.Get("MainViewModel", "ConfirmHideTitle"),
                UiText.Get("MainViewModel", "ConfirmHideMessage")).ConfigureAwait(true);
            if (!ok)
            {
                NotifyOutputLiveSafetyProperties();
                return;
            }
        }

        if (Media.IsOutputPlayerVisible) Media.Unload();
        if (blackout) _hiddenUnderBlack = IsOutputHideActive;
        if (blackout) _session.SetBlackout(true);
        else _session.HideOutput(blackout: false);
        StatusText = blackout ? UiText.Get("MainViewModel", "BlackScreenShown") : UiText.Get("MainViewModel", "OutputHidden");
        _telemetry.Record(actionName, succeeded: true, StatusText);
        NotifyCommandStates();
    }

    // 화면 비우기(레거시 Clear Screen) — 콘텐츠를 감추되 배경은 유지(완전 검정인 Black 과 구별).
    // At once, as Black and as FrmMain.LiveClear / FrmLaunchShow F3: no confirmation in the middle of a service.
    private Task ClearOutputAsync()
    {
        if (Media.IsOutputPlayerVisible) Media.Unload();
        _session.SetCleared(true);
        StatusText = IsOutputBlackActive ? UiText.Get("MainViewModel", "BlackScreenShown") : UiText.Get("MainViewModel", "ScreenCleared");
        _telemetry.Record(MainCommandIds.LiveClear, succeeded: true, StatusText);
        NotifyCommandStates();
        return Task.CompletedTask;
    }

    // 숨김/블랙/비우기에서 송출 화면 복귀 — 직전 항목을 그대로 다시 보인다(저위험이라 안전 확인 없음).
    private void RestoreOutput()
    {
        _session.Restore();
        StatusText = UiText.Get("MainViewModel", "OutputRestored");
        NotifyCommandStates();
    }

    // 현재 항목 처음으로(레거시 Restart Current Item) — Preview 선택이 아니라 현재 Output/live 항목을
    // 첫 절/첫 슬라이드로 되돌려 재송출한다.
    //
    // 안전 확인 정책: Restart 는 안전 확인(5초)을 두지 않는다 — Clear/Hide/Black(화면을 가리는 행위)과 달리
    // "처음으로"는 다음/이전 절·슬라이드 이동과 같은 *네비게이션* 계열이고(되돌릴 수 있음: 다시 넘기면 됨),
    // 라이브 글리치 복구처럼 빠른 조작이 중요하므로 즉시 적용한다(Next/Prev 가 무확인인 것과 일관).
    private async Task RestartCurrentItemAsync()
    {
        if (!CanRestartCurrentItem() || GetOutputNavigationItem() is not { } item)
        {
            return;
        }

        if (IsGapItemOnDisplay)
        {
            // FrmLaunchShow F5 on the gap screen: MoveToLiveItem(Refresh) reloads the item the gap follows.
            await MoveOutputItemAsync(-1).ConfigureAwait(true);
            return;
        }

        if (IsPowerPointItem(item))
        {
            // PPT 덱: live Output 첫 슬라이드로. 이미 1번이면 GoToOutputSlideAsync 가 무시하므로(target==현재) Refresh 로 강제 재렌더.
            if (OutputPowerPoint.SlideNumber <= 1)
            {
                _session.Refresh();
            }
            else
            {
                await GoToOutputSlideAsync(1).ConfigureAwait(true);
            }
        }
        else if (TryRestartOutputMedia(item))
        {
            _telemetry.Record(MainCommandIds.LiveRestart, succeeded: true, StatusText);
            NotifyCommandStates();
            return;
        }
        else
        {
            // 곡: live Output 첫 절로 되돌려 출력 재송출. Preview 절 인덱스는 건드리지 않는다.
            var (Count, Labels) = BuildLyricsPageModel(item);
            if (Count > 0)
            {
                PublishOutputLyricsPage(item, 0, Count);
            }
        }

        StatusText = UiText.Format("MainViewModel", "BackToStart", item.Title);
        _telemetry.Record(MainCommandIds.LiveRestart, succeeded: true, StatusText);
        NotifyCommandStates();
    }

    // 라이브 활성 + 현재 Output/live 항목이 있을 때만. Preview 선택이 다른 항목을 보고 있어도 오른쪽
    // Output "처음으로"는 live Output 항목에 작용해야 한다(FrmMain Output 영역 분리).
    private bool TryRestartOutputMedia(LiveQueueItem item)
    {
        if (HasOwnMediaFile(item) && !TryResolveExistingFile(item.ContentPath, out _))
        {
            StatusText = UiText.Format("MainViewModel", "OutputMediaNotFound", MissingMediaName(item));
            return true;
        }

        if (!TryGetOutputMediaContext(out var mediaItem, out var mediaPath)
            || !string.Equals(mediaItem.Id, item.Id, StringComparison.Ordinal))
        {
            return false;
        }

        if (!_output.Current.IsOpen)
        {
            EnsureLiveOutputDisplay();
        }

        OutputItem = item;
        if (!string.Equals(Media.Source, mediaPath, StringComparison.OrdinalIgnoreCase)
            || Media.State is MediaPlaybackState.Empty or MediaPlaybackState.Failed)
        {
            Media.Load(GetItemMediaRequest(item, mediaPath));
        }
        else
        {
            Media.ApplyItemOptions(GetItemMediaRequest(item, mediaPath));
        }

        NameMediaDisplay();

        if (!Media.RestartCommand.CanExecute(null))
        {
            StatusText = UiText.Format("MainViewModel", "OutputMediaCannotRestart", MediaDisplayName(mediaPath));
            return true;
        }

        Media.RestartCommand.Execute(null);
        StatusText = UiText.Format("MainViewModel", "OutputMediaRestarted", MediaDisplayName(mediaPath));
        return true;
    }

    private bool CanRestartCurrentItem()
        => _session.Current.State == LiveState.Active
           && GetOutputNavigationItem() is not null;

    // 출력 새로고침(레거시 Refresh Output) — 현재 세션 스냅샷으로 출력 창을 강제 재렌더한다.
    private void RefreshOutput()
    {
        var shouldResumeOutputMedia = Media.State == MediaPlaybackState.Playing;
        _session.Refresh();
        StatusText = UiText.Get("MainViewModel", "OutputRefreshed");
        // (a126: a sound the operator started is not the output's)
        if (!(Media.IsByHand && Media.IsPlayingOrPaused) && TryRefreshOutputMedia(shouldResumeOutputMedia, out var refreshedMediaName))
        {
            StatusText = UiText.Format("MainViewModel", "OutputMediaRefreshed", refreshedMediaName);
        }

        _telemetry.Record(MainCommandIds.LiveRefresh, succeeded: true, StatusText);
        // 사이드이펙트(ApplyLiveSnapshot)에 기대지 않고 명시적으로 커맨드 상태를 갱신(리뷰 #1).
        NotifyCommandStates();
    }

    private bool CanRefreshOutputVisual()
        => IsOutputVisualContext;

    private bool TryRefreshOutputMedia(bool shouldResume, out string mediaFileName)
    {
        mediaFileName = string.Empty;
        if (!TryGetOutputMediaContext(out var item, out var mediaPath) || RefuseSend(item))
        {
            return false;
        }

        _outputFromOrder = IsFromOrder(item);
        OutputItem = item;
        Media.Load(GetItemMediaRequest(item, mediaPath));

        if (shouldResume && Media.PlayPauseCommand.CanExecute(null))
        {
            Media.PlayPauseCommand.Execute(null);
        }

        mediaFileName = MediaDisplayName(mediaPath);
        return true;
    }

    private void RefreshOutputVisual()
    {
        if (!CanRefreshOutputVisual() || GetOutputNavigationItem() is not { } item)
        {
            return;
        }

        var monitorName = _output.Current.Display?.Name ?? OutputDisplay.PrimaryFallback.Name;
        var prepared = PrepareOutputFromSource(item);
        if (_session.Current.State == LiveState.Active)
        {
            OutputItem = prepared;
            SetLiveItemId(prepared.Id);
            _session.GoLive(ResolveLiveProjection(prepared), monitorName);
            StatusText = UiText.Format("MainViewModel", "OutputVisualRefreshed", prepared.Title);
            _telemetry.Record(MainCommandIds.LiveRefresh, succeeded: true, StatusText);
            NotifyCommandStates();
            return;
        }

        if (_session.Current.State == LiveState.Hidden)
        {
            OutputItem = prepared;
            SetLiveItemId(prepared.Id);
            _session.UpdateHiddenContent(ResolveLiveProjection(prepared), monitorName);
            StatusText = UiText.Format("MainViewModel", "OutputVisualRefreshedHidden", prepared.Title);
            _telemetry.Record(MainCommandIds.LiveRefresh, succeeded: true, StatusText);
            NotifyCommandStates();
            return;
        }

        OutputItem = prepared;
        StatusText = UiText.Format("MainViewModel", "OutputVisualReady", prepared.Title);
        NotifyCommandStates();
    }

    private async Task<bool> ConfirmLiveSafetyAsync(string actionName, string question, string subtext)
    {
        var ok = await _safetyPrompt.ConfirmAsync(new LiveSafetyRequest(
            actionName,
            question,
            subtext,
            TimeSpan.FromSeconds(5))).ConfigureAwait(true);

        if (ok)
        {
            return true;
        }

        _telemetry.Record(actionName, succeeded: false, "Cancelled by the user");
        StatusText = UiText.Get("MainViewModel", "LiveSafetyCancelled");
        NotifyCommandStates();
        return false;
    }

    // autoAdvance: true 면 "자동 다음 항목" 설정에 따라 선택을 다음으로 옮긴다(기존 동작).
    // false 면 옮기지 않는다 — "전송 후 다음"(btnToOutputMoveNext) 처럼 호출부가 직접 이동을 제어할 때 쓴다.
    private void PublishSelectedItem(bool autoAdvance = true)
        => _ = PublishSelectedItemAsync(autoAdvance);

    private async Task PublishSelectedItemAsync(bool autoAdvance = true)
    {
        if (PreviewItem is not { } item)
        {
            _telemetry.Record(MainCommandIds.LiveGo, succeeded: false, "No item selected");
            return;
        }

        if (RefuseWhileShowCloses() || RefuseDisabledOutput() || RefuseSend(item)) return;
        RereadTextRow(item);
        var display = EnsureLiveOutputDisplay();
        RedrawOutdatedPreviewDeck(); // (the window was open already)
        _outputFromOrder = IsFromOrder(item);
        var prepared = PrepareOutputFromSource(item);
        prepared = AtPreviewSlide(prepared, starts: true);
        OutputItem = prepared;
        SetLiveItemId(prepared.Id); // Output 전용 이동/상태 표시가 참조할 live 항목 기록.
        PrepareOutputPowerPointForPublish(prepared);
        // 새 곡을 송출하면 조옮김을 원조(0)로 초기화 — 각 곡이 작성된 키에서 시작하도록(절·슬라이드 이동은 유지).
        LiveTransposeSemitones = 0;
        // 가사 항목이면 현재 절 인덱스를 투영에 얹는다(절 단위 페이지네이션 — PR B).
        var projection = prepared with { LyricsPageIndex = LyricsPageIndex };
        if (!await PublishLiveProjectionAsync(projection, display).ConfigureAwait(true))
        {
            return;
        }

        StatusText = LiveStatusOf(prepared);
        _telemetry.Record(MainCommandIds.LiveGo, succeeded: true, StatusText);
        if (autoAdvance && ReferenceEquals(item, SelectedItem))
        {
            AdvanceSelectionAfterPublish(item);
        }

        NotifyCommandStates();
    }

    private void PrepareOutputPowerPointForPublish(LiveQueueItem item)
    {
        if (IsPowerPointItem(item)
            && PowerPoint.State == Rendering.PowerPointPreviewState.Ready
            && !string.IsNullOrEmpty(item.ContentPath)
            && string.Equals(PowerPoint.LoadedContentPath, item.ContentPath, StringComparison.OrdinalIgnoreCase))
        {
            OutputPowerPoint.CopyFrom(PowerPoint);
            EnsurePowerPointThumbnails(OutputPowerPoint, item.ContentPath);
            return;
        }

        OutputPowerPoint.Clear();
    }

    private static void EnsurePowerPointThumbnails(Rendering.PowerPointPreviewViewModel preview, string requestedPath)
    {
        if (preview.State == Rendering.PowerPointPreviewState.Ready && preview.SlideCount > 0
            && string.Equals(preview.LoadedContentPath, requestedPath, StringComparison.OrdinalIgnoreCase))
            _ = preview.LoadThumbnailsAsync(requestedPath, preview.SlideCount, PptThumbnailWidth, PptThumbnailHeight);
    }

    // 출력 송출 항목 결정 — PPT 항목이고 지정한 PPT VM(Preview/Output)의 슬라이드 렌더가 준비됐으면
    // 해당 이미지를 출력 창 PreviewSource 에 실은 복사본을 만든다(G1.2 출력 송출).
    // LiveQueueItem 은 불변(init) 이므로 큐를 건드리지 않고 with 로 전이 복사본만 만든다.
    // (복사본은 큐에 넣지 않는다 — IndexOf/자동 다음 항목은 원본 SelectedItem 기준이어야 함.)
    //
    // 신원 가드: 렌더는 항목 선택 시 fire-and-forget 로 돌아가므로, 빠른 전환 경쟁에서 PreviewImage 가
    // "다른 항목"의 stale 슬라이드일 수 있다. 그래서 단순히 Ready 인지가 아니라, VM 이 마지막으로 성공
    // 렌더한 파일이 송출 항목의 파일과 일치할 때만 슬라이드를 싣는다(불일치/미준비면 타이틀만 — 안전 강등).
    // 슬라이드 번호는 PPT VM 의 현재 렌더 슬라이드를 "단일 진실"로 신뢰하고
    // 송출 항목에도 반영한다 — Output 전용 슬라이드 이동으로 item.SlideNumber 와 실제 렌더 슬라이드가 달라져도
    // (이동한 슬라이드가 그대로 송출되고, 재개·재송출 시에도 일관). 파일이 다르면(cross-item stale) 거른다.
    // 선택 항목의 "개별 서식 사용" 토글(레거시 Ind_checkBox "Use Individual Settings").
    // 레코드는 불변이라 큐의 해당 인스턴스를 토글된 복사본으로 교체한다(참조 일치로 정확히 그 항목만).
    // 라이브 항목이면 즉시 재송출해 서식 변화를 화면에 반영한다.
    private void ToggleUseIndividualFormatting()
    {
        if (PreviewItem is not { } item) return;
        var updated = item with { UseIndividualFormatting = !item.UseIndividualFormatting };
        if (ReplacePreviewFormatting(item, updated))
            StatusText = updated.UseIndividualFormatting ? UiText.Get("MainViewModel", "IndividualFormatOn") : UiText.Get("MainViewModel", "GlobalFormatUsed");
    }

    /// <summary>
    /// 선택한 곡 항목의 절 순서를 편집할 수 있는가 — 곡(가사 있음)일 때만 true. 성경/PPT/미디어/공지는 절 순서 개념이 없어 false.
    /// 절 순서 입력칸의 활성화에 바인딩한다.
    /// </summary>
    public bool CanEditSelectedItemSequence
        => SelectedItem is { Kind: LiveItemKinds.Song } item && !string.IsNullOrWhiteSpace(item.Lyrics);

    /// <summary>
    /// 선택한 곡 항목의 절 순서(레거시 절 순서 모델, LiveQueueItem.Sequence)와 양방향 바인딩. 예: "1 2 C 3 C C"
    /// — 가사에 [라벨]로 절을 정의한 뒤 라벨을 나열해 부르는 순서·반복을 지정한다(후렴 반복 등). 비우면 가사를 선형으로 페이지네이션(기본).
    /// </summary>
    public string SelectedItemSequenceInput
    {
        get => SelectedItem?.Sequence ?? string.Empty;
        set => CommitSelectedItemSequence(value);
    }

    // 선택 곡 항목의 절 순서를 바꾼다 — 레코드는 불변이라 큐의 그 인스턴스를 새 Sequence 복사본으로 교체(참조 일치로 정확히 그 항목만).
    // 선택을 교체본으로 바꾸면 RefreshLyricsPages 가 새 절 순서로 절 수·라벨을 다시 계산하고, 라이브 항목이면 즉시 재송출해 반영한다.
    private void CommitSelectedItemSequence(string? value)
    {
        if (!CanEditSelectedItemSequence || SelectedItem is not { } item)
        {
            return; // 곡이 아니거나 선택 없음 — 절 순서 편집 대상이 아님.
        }

        // 빈 입력은 "순서 없음"(null) → 선형 페이지네이션으로 복귀. 앞뒤 공백은 다듬는다.
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (string.Equals(trimmed ?? string.Empty, item.Sequence ?? string.Empty, StringComparison.Ordinal))
        {
            return; // 같은 값이면 무시 — 불필요한 교체·재송출 방지.
        }

        var index = IndexOfReference(item);
        if (index < 0)
        {
            return;
        }

        if (RefuseListEdit())
        {
            OnPropertyChanged(nameof(SelectedItemSequenceInput)); // (the box goes back to the row's order)
            return;
        }

        var updated = item with { Sequence = trimmed };
        Queue[index] = updated;
        SelectedItem = updated; // 선택 변경 → RefreshLyricsPages 로 새 절 순서 기준 페이지·라벨 재계산(LyricsPageIndex 0 리셋).
        StatusText = trimmed is null ? UiText.Get("MainViewModel", "SequenceCleared") : UiText.Format("MainViewModel", "SequenceSet", trimmed);

        // 라이브 송출 중이면 같은 절로 다시 송출해 새 절 순서를 즉시 반영(세션 실제 라이브 절 사용 — 0절로 안 튀게).
        RepublishLiveSongForBodyChange();

        NotifyCommandStates();
    }

    /// <summary>
    /// 선택한 항목에 항목별 서식(색·정렬·크기·글꼴·배경·강조 — 이 항목만)을 편집할 수 있는지 — <b>곡·성경 구절·텍스트 파일</b> 항목이고 본문(가사/구절)이 있을 때.
    /// 성경도 본문(구절)을 회중 화면에 렌더하고 송출 경로(GoLive)가 Kind 무관이라, 곡과 똑같이 항목별 서식을 적용할 수 있다(레거시 Ind_* 도 항목 종류 무관).
    /// 우클릭 "이 항목 글자색"·"이 항목 정렬" 등 메뉴의 활성화에 공통으로 쓴다(이름은 호환을 위해 Color 유지). 절 순서 편집은 곡만이라 별도 조건(CanEditSelectedItemSequence).
    /// </summary>
    public bool CanEditSelectedItemColor
        => PreviewItem is { } item && IsPerItemFormattable(item);

    /// <summary>
    /// "이 항목 서식 모두 지우기"를 누를 수 있는지 — 서식 편집 대상(곡·성경)이면서 실제로 지울 항목별 서식(FormatData)이 있을 때만.
    /// 서식이 없으면 지울 게 없어 비활성(불필요한 재송출 방지).
    /// </summary>
    public bool CanClearSelectedItemFormatting
        => CanEditSelectedItemColor && !string.IsNullOrEmpty(PreviewItem?.FormatData);

    /// <summary>현재 선택 항목의 원본 FormatData 문자열 — FrmMain 개별 설정 템플릿(.est) 저장에 사용한다.</summary>
    public string SelectedItemFormatData => PreviewItem?.FormatData ?? string.Empty;

    /// <summary>
    /// FrmMain Ind_LoadTemplate 경로: .est 의 ListHeader/FormatData 를 선택 항목에 그대로 적용한다.
    /// 알 수 없는 레거시 코드도 잃지 않도록 Parse/Encode 왕복을 하지 않고 원본 문자열을 보존한다.
    /// </summary>
    public bool ApplySelectedItemFormatDataTemplate(string? formatData)
    {
        if (!CanEditSelectedItemColor || PreviewItem is not { } item)
        {
            return false;
        }

        var normalized = NormalizeTemplateFormatData(formatData);
        var encoded = string.IsNullOrEmpty(normalized) ? null : normalized;
        if (string.Equals(item.FormatData, encoded, StringComparison.Ordinal) && item.UseIndividualFormatting)
        {
            return false;
        }

        var updated = item with
        {
            FormatData = encoded,
            UseIndividualFormatting = true,
        };
        if (!ReplacePreviewFormatting(item, updated)) return false;
        StatusText = encoded is null
            ? UiText.Get("MainViewModel", "TemplateAppliedEmpty")
            : UiText.Get("MainViewModel", "TemplateApplied");
        return true;
    }

    private bool ReplacePreviewFormatting(LiveQueueItem original, LiveQueueItem edited)
    {
        int page = LyricsPageIndex;
        bool source = ReferenceEquals(original, _sourcePreviewItem);
        if (source)
        {
            _sourcePreviewItem = edited;
            RefreshLyricsPages(edited);
            NotifyPreviewItemProperties();
        }
        else
        {
            int index = IndexOfReference(original);
            if (index < 0) return false;
            if (RefuseListEdit())
            {
                NotifyItemFormattingProperties(); // (the panel's boxes and switches go back to the row's look)
                return false;
            }
            Queue[index] = edited;
            SelectedItem = edited;
        }
        GoToPreviewLyricsPage(page);

        if (OutputItem is { } output && (ReferenceEquals(original, _outputFormatSource) || ReferenceEquals(original, output)))
        {
            _outputFormatSource = edited;
            var updatedOutput = output with { FormatData = edited.FormatData, UseIndividualFormatting = edited.UseIndividualFormatting };
            OutputItem = updatedOutput;
            if (!IsPowerPointItem(output) && !IsMediaItem(output))
                RefreshPreparedTextOutput(updatedOutput);
        }
        if (!source) SaveItemFormatting();
        NotifyCommandStates();
        return true;
    }

    private void SaveItemFormatting()
    {
        if (string.IsNullOrWhiteSpace(CurrentWorshipListName)) return;
        HasPendingWorshipListSave = true;
        _ = SavePendingWorshipListChangesAsync();
    }

    private static string NormalizeTemplateFormatData(string? formatData)
        => string.IsNullOrWhiteSpace(formatData) ? string.Empty : formatData.Trim();

    /// <summary>
    /// 선택한 항목의 항목별 서식(FormatData 전체 — 색·정렬·크기·글꼴·배경·강조, Region1·Region2)을 모두 지워 전역 기본 서식으로 되돌린다(레거시 Clear All Formatting).
    /// 빈 <see cref="SongFormatData"/> 로 교체하면 인코딩 결과가 비어 FormatData 가 null 이 되고, 라이브면 즉시 같은 절로 재송출돼 전역 모양으로 바뀐다.
    /// 개별 서식 사용(UseIndividualFormatting) 플래그는 건드리지 않는다 — FormatData 가 비면 어차피 전역으로 송출되므로 무해하고, 각 facet 해제와 동작이 일관된다.
    /// </summary>
    public void ClearSelectedItemFormatting()
    {
        if (ApplySelectedSongFormatChange(_ => new SongFormatData(), wantsIndividual: false, out _, clearAll: true))
        {
            StatusText = UiText.Get("MainViewModel", "ItemFormatCleared");
        }
    }

    /// <summary>"이 항목 서식 복사"를 누를 수 있는지 — 복사할 항목별 서식(FormatData)이 있을 때만(지우기와 같은 조건).</summary>
    public bool CanCopySelectedItemFormatting => CanClearSelectedItemFormatting;

    /// <summary>"이 항목에 서식 붙여넣기"를 누를 수 있는지 — 담아 둔 서식이 있고, 대상이 서식 편집 가능(곡·성경, 본문 있음)일 때만.</summary>
    public bool CanPasteSelectedItemFormatting
        => CanEditSelectedItemColor && !string.IsNullOrEmpty(_copiedItemFormatData);

    /// <summary>
    /// 선택한 항목의 항목별 서식(FormatData)을 클립보드처럼 담아 둔다 — 다른 항목에 "붙여넣기"하면 그대로 적용된다.
    /// 본문·제목은 복사하지 않고 서식만 담는다(여러 항목을 같은 색·글꼴로 빠르게 통일하는 용도).
    /// </summary>
    public void CopySelectedItemFormatting()
    {
        if (!CanCopySelectedItemFormatting)
        {
            return;
        }

        _copiedItemFormatData = PreviewItem?.FormatData;
        StatusText = UiText.Get("MainViewModel", "ItemFormatCopied");
        NotifyCommandStates(); // 붙여넣기 활성화 통지.
    }

    /// <summary>
    /// 담아 둔 항목별 서식을 선택한 항목에 그대로 적용한다(본문은 그대로 두고 서식만 교체). 적용 시 개별 서식을 켜 송출에 보이게 하고, 라이브면 즉시 재송출한다.
    /// 담아 둔 서식이 없거나(복사 먼저), 대상이 편집 대상이 아니거나, 이미 같은 서식이면 아무 일도 안 한다.
    /// </summary>
    public void PasteSelectedItemFormatting()
    {
        if (!CanPasteSelectedItemFormatting)
        {
            return;
        }

        if (ApplySelectedItemFormatDataTemplate(_copiedItemFormatData))
            StatusText = UiText.Get("MainViewModel", "ItemFormatPasted");
    }

    /// <summary>"복사한 서식을 전 항목에 적용"을 누를 수 있는지 — 담아 둔 서식이 있고, 큐에 서식 적용 가능한 항목(곡·성경)이 하나라도 있을 때.</summary>
    public bool CanApplyCopiedFormatToAll
        => !string.IsNullOrEmpty(_copiedItemFormatData) && Queue.Any(IsPerItemFormattable);

    /// <summary>
    /// 복사("이 항목 서식 복사")해 둔 항목별 서식을 예배 순서의 모든 곡·성경 항목(본문 있음)에 한 번에 적용한다 — 여러 곡을 같은 색·글꼴로 빠르게 통일.
    /// PPT·미디어·공지 항목은 항목별 서식 대상이 아니라 건너뛴다(레거시 "Apply to All Except InfoScreens" 와 같은 취지). 이미 같은 서식인 항목은 바꾸지 않는다(불필요한 재송출 방지).
    /// 라이브 항목이 영향을 받으면 세션 실제 절로 다시 송출해 즉시 반영한다.
    /// </summary>
    public void ApplyCopiedFormatToAll()
    {
        if (RefuseListEdit()) return;
        if (!CanApplyCopiedFormatToAll)
        {
            return;
        }

        // 담아 둔 서식을 Parse→Encode 로 한 번 정규화한다(잘못된 코드 걸러지고, 비교용 표준 문자열 확보).
        var encoded = _copiedItemFormatData?.TrimEnd('>');
        if (string.IsNullOrEmpty(encoded))
        {
            StatusText = UiText.Get("MainViewModel", "CopiedFormatEmpty");
            return;
        }

        // 선택 항목은 인스턴스가 교체되므로 위치를 잡아 두었다가 같은 자리의 새 인스턴스로 다시 선택한다(선택 유지).
        var selectedIndex = SelectedItem is { } sel ? IndexOfReference(sel) : -1;

        var changed = 0;
        for (var i = 0; i < Queue.Count; i++)
        {
            var item = Queue[i];
            if (!IsPerItemFormattable(item))
            {
                continue; // 곡·성경(본문 있음)만 대상 — 나머지는 건너뜀.
            }

            if (string.Equals(item.FormatData, encoded, StringComparison.Ordinal) && item.UseIndividualFormatting)
            {
                continue; // 이미 같은 서식이면 그대로 둔다.
            }

            Queue[i] = item with { FormatData = encoded, UseIndividualFormatting = true };
            changed++;
        }

        if (changed == 0)
        {
            StatusText = UiText.Get("MainViewModel", "FormatAlreadySame");
            return;
        }

        if (selectedIndex >= 0 && selectedIndex < Queue.Count)
        {
            SelectedItem = Queue[selectedIndex];
        }

        RepublishLiveSongForBodyChange();
        NotifyCommandStates();
        SaveItemFormatting();
        StatusText = UiText.Format("MainViewModel", "FormatPastedOnItems", changed);
    }

    /// <summary>
    /// "전 항목 서식 지우기"를 누를 수 있는지 — 예배 순서에 실제로 지울 항목별 서식(FormatData)이 있는 곡·성경 항목이 하나라도 있을 때만.
    /// 지울 서식이 하나도 없으면 비활성(불필요한 일괄 교체·재송출 방지).
    /// </summary>
    public bool CanClearAllItemsFormatting
        => Queue.Any(item => IsPerItemFormattable(item) && !string.IsNullOrEmpty(item.FormatData));

    /// <summary>
    /// 예배 순서의 모든 곡·성경 항목에서 항목별 서식(FormatData 전체 — 색·정렬·크기·글꼴·배경·강조, Region1·Region2)을 한 번에 지워 전역 기본으로 되돌린다(레거시 Clear All Formatting 전체판).
    /// PPT·미디어·공지는 항목별 서식 대상이 아니라 건너뛰고, 이미 서식이 없는 항목도 건너뛴다(불필요한 교체 방지 — "복사한 서식 전 항목 적용"과 같은 구조).
    /// 개별 서식 사용(UseIndividualFormatting) 플래그는 그대로 둔다 — FormatData 가 비면 어차피 전역으로 송출되므로 무해하고, 단일 항목 지우기와 동작이 일관된다.
    /// 라이브 항목이 영향을 받으면 세션 실제 절로 다시 송출해 즉시 전역 모양으로 바꾼다.
    /// </summary>
    public void ClearAllItemsFormatting()
    {
        if (RefuseListEdit()) return;
        if (!CanClearAllItemsFormatting)
        {
            return;
        }

        // 선택 항목은 인스턴스가 교체되므로 위치를 잡아 두었다가 같은 자리의 새 인스턴스로 다시 선택한다(선택 유지).
        var selectedIndex = SelectedItem is { } sel ? IndexOfReference(sel) : -1;

        var cleared = 0;
        for (var i = 0; i < Queue.Count; i++)
        {
            var item = Queue[i];
            // 곡·성경(본문 있음)이면서 실제로 지울 서식이 있는 항목만 — 나머지는 그대로 둔다.
            if (!IsPerItemFormattable(item) || string.IsNullOrEmpty(item.FormatData))
            {
                continue;
            }

            Queue[i] = item with { FormatData = null }; // 서식 제거 → 전역 기본으로 송출. 개별 서식 플래그는 보존.
            cleared++;
        }

        if (cleared == 0)
        {
            return; // CanClearAllItemsFormatting 가 true 였으면 여기 안 옴 — 방어적.
        }

        if (selectedIndex >= 0 && selectedIndex < Queue.Count)
        {
            SelectedItem = Queue[selectedIndex];
        }

        SaveItemFormatting();
        RepublishLiveSongForBodyChange();
        NotifyCommandStates();
        StatusText = UiText.Format("MainViewModel", "FormatClearedOnItems", cleared);
    }

    /// <summary>현재 선택한 항목에 적용된 글자색(이 항목만, "#AARRGGBB"). 없으면 빈 문자열(전역 기본색 추종).</summary>
    public string SelectedItemTextColorHex
        => SongFormatData.ArgbToHex(SongFormatData.Parse(PreviewItem?.FormatData)?.TextColorArgb1) ?? string.Empty;

    /// <summary>
    /// 선택한 항목(<b>곡·성경</b>, 증분128)의 항목별 서식(FormatData) 중 한 가지만 바꾸는 공통 경로 — 항목별 색·정렬·크기·글꼴·배경·강조가 공유한다(이름은 호환을 위해 Song 유지).
    /// <paramref name="mutate"/> 가 현재 <see cref="SongFormatData"/> 를 받아 한 필드 바꾼 값을 돌려주면, 나머지 서식은
    /// 그대로 보존한 채(Parse→with→Encode 왕복) 큐의 그 인스턴스를 교체(참조 일치)·재선택하고 라이브면 즉시 재송출한다.
    /// <paramref name="wantsIndividual"/> 가 true 면(=서식을 켜는 변경) 그 서식이 보이도록 개별 서식 사용을 켠다(끄면 FormatData 무시됨).
    /// 바뀐 게 없거나(레코드 동등) 편집 대상이 아니면 false 를 돌려준다(상태 메시지는 호출 측이 정한다).
    /// </summary>
    private bool ApplySelectedSongFormatChange(
        Func<SongFormatData, SongFormatData> mutate,
        bool wantsIndividual,
        out bool turnedOnIndividual,
        bool clearAll = false)
    {
        turnedOnIndividual = false;
        if (!CanEditSelectedItemColor || PreviewItem is not { } item)
        {
            return false; // 곡·성경이 아니거나 선택 없음 — 항목별 서식 편집 대상이 아님.
        }

        var current = SongFormatData.Parse(item.FormatData) ?? new SongFormatData();
        var next = mutate(current);
        if (next == current && (!wantsIndividual || item.UseIndividualFormatting) && (!clearAll || string.IsNullOrWhiteSpace(item.FormatData)))
        {
            return false; // 레코드 동등 — 바뀐 게 없으면 무시(불필요한 교체·재송출 방지).
        }

        // 결과가 비면 FormatData 는 null(서식 없음). 서식을 켜는 변경이면 개별 서식도 켜서 송출에 보이게 한다.
        var encoded = clearAll ? "" : ItemFormatFields.MergeEdits(item.FormatData, current, next);
        turnedOnIndividual = wantsIndividual && !item.UseIndividualFormatting; // 일부러 꺼둔 걸 자동으로 켰는지(상태줄 고지용).
        var updated = item with
        {
            FormatData = string.IsNullOrEmpty(encoded) ? null : encoded,
            UseIndividualFormatting = wantsIndividual ? true : item.UseIndividualFormatting,
        };
        if (!ReplacePreviewFormatting(item, updated)) return false;
        return true;
    }

    /// <summary>
    /// 선택한 곡 항목의 글자색(이 항목만)을 바꾼다(레거시 항목별 색, FormatData 코드 29). hex 가 비거나 형식 오류면 색을 해제해 전역 기본색을 따른다.
    /// 색을 주면 그 곡 동안 보이도록 개별 서식도 켜고(꺼져 있었으면 상태줄에 고지), 나머지 곡별 서식은 보존한다.
    /// </summary>
    public void SetSelectedItemTextColor(string? hex)
    {
        var argb = SongFormatData.HexToArgb(hex); // 비거나 형식 오류면 null = 색 해제(전역 기본색).
        if (ApplySelectedSongFormatChange(format => format with { TextColorArgb1 = argb }, wantsIndividual: argb is not null, out var turnedOn))
        {
            StatusText = argb is null
                ? UiText.Get("MainViewModel", "ItemTextColorDefault")
                : UiText.Format("MainViewModel", "ItemTextColor", SongFormatData.ArgbToHex(argb), (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    /// <summary>현재 선택한 항목의 가로 정렬(이 항목만) — 레거시 1=왼쪽/2=가운데/3=오른쪽, 없으면 0(전역 정렬 추종).</summary>
    public int SelectedItemAlignment
        => SongFormatData.Parse(PreviewItem?.FormatData)?.Alignment1 ?? 0;

    /// <summary>
    /// 선택한 곡 항목의 가로 정렬(이 항목만)을 바꾼다(레거시 항목별 정렬, FormatData 코드 31). 파라미터 "1"/"2"/"3"=왼쪽/가운데/오른쪽,
    /// 그 밖(빈·0·오류)이면 정렬을 해제해 전역 정렬을 따른다. 정렬을 주면 개별 서식을 켜고, 나머지 곡별 서식(색·폰트 등)은 보존한다.
    /// </summary>
    public void SetSelectedItemAlignment(string? alignmentParam)
    {
        // "1"/"2"/"3" 만 유효(왼쪽/가운데/오른쪽), 그 밖은 null = 정렬 해제.
        int? align = int.TryParse(alignmentParam, out var n) && n is >= 1 and <= 3 ? n : null;
        if (ApplySelectedSongFormatChange(format => format with { Alignment1 = align }, wantsIndividual: align is not null, out var turnedOn))
        {
            var label = align switch { 1 => UiText.Get("MainViewModel", "AlignLeft"), 2 => UiText.Get("MainViewModel", "AlignCenter"), 3 => UiText.Get("MainViewModel", "AlignRight"), _ => UiText.Get("MainViewModel", "GlobalDefault") };
            StatusText = UiText.Format("MainViewModel", "ItemAlignment", label, (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    internal Data.SongPageLayout? PreviewFormatLayout => PreviewItem is not { } item ? null :
        IsExternalTextFileItem(item) ? ResolveTextFileLayout(item) : RestoreBibleLayout(item).SongLayout;

    public int PrimaryFontPoints
    {
        get => SelectedItemFontSize > 0 ? SelectedItemFontSize : PreviewFormatLayout?.FontPoints
            ?? (int)Math.Round(_settings.Current.LiveOutput.LyricsMonitorFontSize * .75);
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 6);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100);
            SetSelectedItemFontSize(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public int SecondaryFontPoints
    {
        get => SelectedItemFontSize2 > 0 ? SelectedItemFontSize2 : PreviewFormatLayout?.Integer("Size1")
            ?? (_settings.Current.LiveOutput.LyricsMonitorFontSize2 > 0 ? (int)Math.Round(_settings.Current.LiveOutput.LyricsMonitorFontSize2 * .75) : PrimaryFontPoints);
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 6);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100);
            SetSelectedItemFontSize2(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public int PrimaryTopPercent
    {
        get => ItemDisplayFormat.Read(SelectedItemFormatData)?.Top1 ?? PreviewFormatLayout?.TopPercent ?? 0;
        set => SetRegionTop(45, value);
    }

    public int SecondaryTopPercent
    {
        get => ItemDisplayFormat.Read(SelectedItemFormatData)?.Top2 ?? PreviewFormatLayout?.Integer("Vpos1") ?? 50;
        set => SetRegionTop(46, value);
    }

    private void SetRegionTop(int field, int value)
    {
        var fields = ItemFormatFields.Parse(SelectedItemFormatData);
        var bottom = SongFormatData.Parse(SelectedItemFormatData)?.BodyBottomMargin ?? PreviewFormatLayout?.BottomPercent ?? 0;
        int limit = 100 - Math.Clamp(bottom, 0, 100);
        int top = Math.Clamp(value, field == 46 ? Math.Min(PrimaryTopPercent, limit) : 0, limit);
        fields[field] = top.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (field == 45 && SecondaryTopPercent < top) fields[46] = fields[45];
        ApplySelectedItemFormatDataTemplate(ItemFormatFields.Encode(fields));
        OnPropertyChanged(nameof(PrimaryTopPercent));
        OnPropertyChanged(nameof(SecondaryTopPercent));
    }

    public int SelectedItemFontSize
        => SongFormatData.Parse(PreviewItem?.FormatData)?.FontSize1 ?? 0;

    /// <summary>
    /// 선택한 곡 항목의 글자 크기(이 항목만)를 바꾼다(레거시 항목별 크기, FormatData 코드 47, pt 단위 6~100).
    /// 파라미터가 6~100 범위 숫자면 그 크기, 그 밖(빈·0·범위 밖·오류)이면 크기를 해제해 전역 크기를 따른다.
    /// 크기를 주면 개별 서식을 켜고, 나머지 곡별 서식(색·정렬·폰트 등)은 보존한다. 송출 시 pt→px 로 변환돼 적용된다.
    /// </summary>
    public void SetSelectedItemFontSize(string? sizeParam)
    {
        // 레거시 유효 범위 6~100pt 만 허용, 그 밖은 null = 크기 해제.
        int? size = int.TryParse(sizeParam, out var n) && n is >= 6 and <= 100 ? n : null;
        if (ApplySelectedSongFormatChange(format => format with { FontSize1 = size }, wantsIndividual: size is not null, out var turnedOn))
        {
            StatusText = size is null
                ? UiText.Get("MainViewModel", "ItemFontSizeDefault")
                : UiText.Format("MainViewModel", "ItemFontSize", size, (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    /// <summary>현재 선택한 항목의 글꼴명(이 항목만). 없으면 빈 문자열(전역 글꼴 추종).</summary>
    public string SelectedItemFontName
        => SongFormatData.Parse(PreviewItem?.FormatData)?.FontName1 ?? string.Empty;

    /// <summary>
    /// 선택한 곡 항목의 글꼴명(이 항목만)을 바꾼다(레거시 항목별 글꼴, FormatData 코드 43). 이름이 비거나 공백뿐이면 글꼴을 해제해 전역 글꼴을 따른다.
    /// 글꼴을 주면 개별 서식을 켜고, 나머지 곡별 서식(색·정렬·크기 등)은 보존한다. 송출 시 그 곡 동안 이 글꼴로 표시된다.
    /// </summary>
    public void SetSelectedItemFontName(string? name)
    {
        // 빈/공백 이름 = 글꼴 해제(전역 글꼴 추종). 앞뒤 공백·구분자('>'·'=') 제거는 공통 규약(SanitizeFontName).
        var fontName = SongFormatData.SanitizeFontName(name);
        if (ApplySelectedSongFormatChange(format => format with { FontName1 = fontName }, wantsIndividual: fontName.Length > 0, out var turnedOn))
        {
            StatusText = fontName.Length == 0
                ? UiText.Get("MainViewModel", "ItemFontDefault")
                : UiText.Format("MainViewModel", "ItemFont", fontName, (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    /// <summary>현재 선택한 항목에 적용된 배경색(이 항목만, "#AARRGGBB"). 없으면 빈 문자열(전역 배경 추종).</summary>
    public string SelectedItemBackgroundColorHex
        => SongFormatData.ArgbToHex(SongFormatData.Parse(PreviewItem?.FormatData)?.BackgroundColorArgb1) ?? string.Empty;

    /// <summary>
    /// 선택한 곡 항목의 배경색(이 항목만)을 바꾼다(레거시 항목별 배경, FormatData 코드 26). hex 가 비거나 형식 오류면 해제해 전역 배경을 따른다.
    /// 배경을 주면 개별 서식을 켜고, 나머지 곡별 서식(글자색·정렬·크기·글꼴 등)은 보존한다. 송출 시 그 곡 동안 이 배경색으로 표시된다.
    /// <para>주의: 배경 <b>이미지</b>(전역 또는 곡별 FormatData 61)가 설정돼 있으면 그 이미지가 배경색 위를 덮어 색이 안 보일 수 있다(이미지가 우선).</para>
    /// </summary>
    public void SetSelectedItemBackgroundColor(string? hex)
    {
        var argb = SongFormatData.HexToArgb(hex); // 비거나 형식 오류면 null = 배경 해제(전역 배경).
        if (ItemDisplayFormat.Read(SelectedItemFormatData)?.BackgroundPattern != null)
        {
            SetItemBackgroundPattern(argb, argb, argb.HasValue ? 11 : null);
            return;
        }
        if (ApplySelectedSongFormatChange(format => format with { BackgroundColorArgb1 = argb }, wantsIndividual: argb is not null, out var turnedOn))
        {
            StatusText = argb is null
                ? UiText.Get("MainViewModel", "ItemBackColorDefault")
                : UiText.Format("MainViewModel", "ItemBackColor", SongFormatData.ArgbToHex(argb), (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    internal void SetItemBackgroundPattern(int? first, int? second, int? pattern)
    {
        var fields = ItemFormatFields.Parse(SelectedItemFormatData);
        foreach (var (key, value) in new[] { (26, first), (27, second), (28, pattern) })
        {
            if (value.HasValue) fields[key] = value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            else fields.Remove(key);
        }
        ApplySelectedItemFormatDataTemplate(ItemFormatFields.Encode(fields));
    }

    /// <summary>현재 선택한 항목의 배경 이미지 경로(이 항목만). 없으면 빈 문자열(전역 배경 추종).</summary>
    public string SelectedItemBackgroundImagePath
        => SongFormatData.Parse(PreviewItem?.FormatData)?.BackgroundImagePath ?? string.Empty;
    public bool CanClearSelectedItemBackgroundImage
        => CanEditSelectedItemColor && !string.IsNullOrWhiteSpace(SelectedItemBackgroundImagePath);
    public string SelectedItemBackgroundNoImageToolTip => CanClearSelectedItemBackgroundImage
        ? UiText.Format("MainViewModel", "RemoveItemBackground", SelectedItemBackgroundImagePath)
        : UiText.Get("MainViewModel", "NoItemBackground");

    public string SelectedItemMediaPath
        => SongFormatData.Parse(PreviewItem?.FormatData)?.MediaPath ?? string.Empty;

    public bool CanClearSelectedItemMedia
        => CanEditSelectedItemColor && !string.IsNullOrWhiteSpace(SelectedItemMediaPath);

    public string SelectedItemMediaToolTip => CanClearSelectedItemMedia
        ? UiText.Format("MainViewModel", "RemoveItemMedia", SelectedItemMediaPath)
        : UiText.Get("MainViewModel", "NoItemMedia");

    public LyricsBackgroundMode SelectedItemBackgroundImageMode
        => SongFormatData.Parse(PreviewItem?.FormatData)?.BackgroundImageMode ?? LyricsBackgroundMode.Fill;

    public bool SelectedItemBackgroundModeIsFit => SelectedItemBackgroundImageMode == LyricsBackgroundMode.Fill;
    public bool SelectedItemBackgroundModeIsCenter => SelectedItemBackgroundImageMode == LyricsBackgroundMode.Fit;
    public bool SelectedItemBackgroundModeIsTile => SelectedItemBackgroundImageMode == LyricsBackgroundMode.Tile;

    public LyricsVerticalAlignment SelectedItemVerticalAlignment
        => SongFormatData.Parse(PreviewItem?.FormatData)?.VerticalAlignment ?? ActiveLyricsVerticalAlignment;

    public bool SelectedItemVerticalAlignmentIsTop => SelectedItemVerticalAlignment == LyricsVerticalAlignment.Top;
    public bool SelectedItemVerticalAlignmentIsCenter => SelectedItemVerticalAlignment == LyricsVerticalAlignment.Center;
    public bool SelectedItemVerticalAlignmentIsBottom => SelectedItemVerticalAlignment == LyricsVerticalAlignment.Bottom;

    public int SelectedItemLeftMarginInput
    {
        get => SongFormatData.Parse(PreviewItem?.FormatData)?.BodyLeftMargin ?? PreviewFormatLayout?.LeftPercent ?? 0;
        set => SetSelectedItemLeftMargin(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public int SelectedItemRightMarginInput
    {
        get => SongFormatData.Parse(PreviewItem?.FormatData)?.BodyRightMargin ?? PreviewFormatLayout?.RightPercent ?? 0;
        set => SetSelectedItemRightMargin(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public int SelectedItemBottomMarginInput
    {
        get => SongFormatData.Parse(PreviewItem?.FormatData)?.BodyBottomMargin ?? PreviewFormatLayout?.BottomPercent ?? 0;
        set => SetSelectedItemBottomMargin(value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public void SetSelectedItemVerticalAlignment(LyricsVerticalAlignment alignment)
    {
        if (ApplySelectedSongFormatChange(format => format with { VerticalAlignment = alignment }, wantsIndividual: true, out var turnedOn))
        {
            OnPropertyChanged(nameof(SelectedItemVerticalAlignment));
            OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsTop));
            OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsCenter));
            OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsBottom));
            StatusText = UiText.Format("MainViewModel", "ItemVerticalAlignment", alignment switch { LyricsVerticalAlignment.Top => UiText.Get("MainViewModel", "AlignTop"), LyricsVerticalAlignment.Bottom => UiText.Get("MainViewModel", "AlignBottom"), _ => UiText.Get("MainViewModel", "AlignCenter") },(turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    public void SetSelectedItemLeftMargin(string? marginParam)
        => SetSelectedItemMargin(
            marginParam,
            max: 40,
            (format, margin) => format with { BodyLeftMargin = margin },
            UiText.Get("MainViewModel", "MarginLeft"),
            nameof(SelectedItemLeftMarginInput));

    public void SetSelectedItemRightMargin(string? marginParam)
        => SetSelectedItemMargin(
            marginParam,
            max: 40,
            (format, margin) => format with { BodyRightMargin = margin },
            UiText.Get("MainViewModel", "MarginRight"),
            nameof(SelectedItemRightMarginInput));

    public void SetSelectedItemBottomMargin(string? marginParam)
    {
        if (ParseSelectedItemMargin(marginParam, 100) is int requested)
        {
            int bottom = Math.Min(requested, 100 - Math.Clamp(PrimaryTopPercent, 0, 100));
            var fields = ItemFormatFields.Parse(SelectedItemFormatData);
            fields[66] = bottom.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (SecondaryTopPercent > 100 - bottom)
                fields[46] = (100 - bottom).ToString(System.Globalization.CultureInfo.InvariantCulture);
            ApplySelectedItemFormatDataTemplate(ItemFormatFields.Encode(fields));
            return;
        }
        SetSelectedItemMargin(marginParam, 100, (format, margin) => format with { BodyBottomMargin = margin },
            UiText.Get("MainViewModel", "MarginBottom"), nameof(SelectedItemBottomMarginInput));
    }

    private void SetSelectedItemMargin(
        string? marginParam,
        int max,
        Func<SongFormatData, int?, SongFormatData> mutate,
        string label,
        string inputPropertyName)
    {
        var margin = ParseSelectedItemMargin(marginParam, max);
        if (ApplySelectedSongFormatChange(format => mutate(format, margin), wantsIndividual: margin is not null, out var turnedOn))
        {
            OnPropertyChanged(inputPropertyName);
            StatusText = margin is null
                ? UiText.Format("MainViewModel", "ItemMarginDefault", label)
                : UiText.Format("MainViewModel", "ItemMargin", label, margin, (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    private static int? ParseSelectedItemMargin(string? marginParam, int max)
        => int.TryParse(marginParam, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n)
            && n >= 0
            && n <= max
                ? n
                : null;

    /// <summary>
    /// 선택한 곡 항목의 배경 이미지(이 항목만)를 바꾼다(레거시 항목별 배경 이미지, FormatData 코드 61). 경로가 비거나 공백뿐이면 해제해 전역 배경을 따른다.
    /// 이미지를 주면 개별 서식을 켜고, 나머지 곡별 서식(색·정렬·크기·글꼴 등)은 보존한다. 송출 시 그 곡 동안 이 이미지가 <b>배경색 위에</b> 표시된다
    /// (배경색이 설정돼 있어도 이미지가 우선 — <see cref="SetSelectedItemBackgroundColor"/> 와 짝).
    /// (이미지 파일을 실제로 읽어 그리는 일은 출력 창 VM 이 맡는다 — 여기선 경로만 기록한다.)
    /// </summary>
    internal async Task<bool> ApplyPreviewBackgroundAsync(string path, IReadOnlyList<LiveQueueItem> selectedRows)
    {
        if (PreviewItem is not { } preview || string.IsNullOrWhiteSpace(path)) return false;
        LiveQueueItem Apply(LiveQueueItem item) => item with
        {
            FormatData = SongFormatData.WithBackgroundPath(item.FormatData, path), UseIndividualFormatting = true,
        };

        bool editingSourcePreview = _sourcePreviewItem != null;
        if (editingSourcePreview)
        {
            if (TryGetSongDatabaseId(preview, out int songId) && !await Library.SaveSongBackgroundAsync(songId, path)) return false;
            var edited = Apply(preview);
            RefreshGalleryOutput(preview, edited);
            if (_sourcePreviewItem?.Id == preview.Id)
            {
                _sourcePreviewItem = edited;
                NotifyPreviewItemProperties();
            }
            return true;
        }

        if (RefuseListEdit()) return false;
        var page = LyricsPageIndex;
        LiveQueueItem? current = null;
        bool changed = false;
        foreach (var item in selectedRows.Count == 0 ? new[] { preview } : selectedRows)
        {
            int index = IndexOfReference(item);
            if (index < 0 || IsPowerPointItem(item)) continue;
            var updated = Apply(item);
            Queue[index] = updated;
            changed = true;
            if (ReferenceEquals(preview, item)) current = updated;
            RefreshGalleryOutput(item, updated);
        }
        if (current != null) { SelectedItem = current; GoToPreviewLyricsPage(page); }
        if (changed) SaveItemFormatting();
        return true;

        void RefreshGalleryOutput(LiveQueueItem original, LiveQueueItem edited)
        {
            if (OutputItem is not { } output || output.Id != original.Id) return;
            bool sameSource = editingSourcePreview && _outputFromSourcePreview;
            if (!sameSource && !ReferenceEquals(original, _outputFormatSource) && !ReferenceEquals(original, output)) return;
            _outputFormatSource = edited;
            var updated = Apply(output);
            OutputItem = updated;
            if (_liveItemId == output.Id) RefreshPreparedTextOutput(updated);
        }
    }

    public void SetSelectedItemBackgroundImage(string? path)
    {
        // 빈/공백 경로 = 배경 이미지 해제(전역 배경 추종). 앞뒤 공백은 다듬는다.
        // '>'는 FormatData 항목 구분자라 윈도우 경로엔 못 쓰지만, 혹시 섞이면 포맷이 깨지므로 방어적으로 제거('='는 경로에 쓰일 수 있어 보존).
        var imagePath = string.IsNullOrWhiteSpace(path) ? string.Empty : path.Trim().Replace(">", string.Empty);
        if (ApplySelectedSongFormatChange(format => format with { BackgroundImagePath = imagePath }, wantsIndividual: imagePath.Length > 0, out var turnedOn))
        {
            OnPropertyChanged(nameof(CanClearSelectedItemBackgroundImage));
            OnPropertyChanged(nameof(SelectedItemBackgroundNoImageToolTip));
            StatusText = imagePath.Length == 0
                ? UiText.Get("MainViewModel", "ItemBackImageDefault")
                : UiText.Format("MainViewModel", "ItemBackImage", System.IO.Path.GetFileName(imagePath), (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    public void SetSelectedItemMedia(string? path)
    {
        var mediaPath = string.IsNullOrWhiteSpace(path) ? string.Empty : path.Trim().Replace(">", string.Empty);
        if (ApplySelectedSongFormatChange(format => format with { MediaPath = mediaPath }, wantsIndividual: mediaPath.Length > 0, out var turnedOn))
        {
            OnPropertyChanged(nameof(SelectedItemMediaPath));
            OnPropertyChanged(nameof(CanClearSelectedItemMedia));
            OnPropertyChanged(nameof(SelectedItemMediaToolTip));
            StatusText = mediaPath.Length == 0
                ? UiText.Get("MainViewModel", "ItemMediaNone")
                : UiText.Format("MainViewModel", "ItemMedia", System.IO.Path.GetFileName(mediaPath), (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    /// <summary>현재 선택한 항목의 배경 이미지 표시 모드(FormatData 62)를 바꾼다.</summary>
    public void SetSelectedItemBackgroundImageMode(LyricsBackgroundMode mode)
    {
        if (mode is not (LyricsBackgroundMode.Fill or LyricsBackgroundMode.Fit or LyricsBackgroundMode.Center or LyricsBackgroundMode.Tile))
        {
            return;
        }

        if (ApplySelectedSongFormatChange(format => format with { BackgroundImageMode = mode }, wantsIndividual: true, out var turnedOn))
        {
            OnPropertyChanged(nameof(SelectedItemBackgroundImageMode));
            OnPropertyChanged(nameof(SelectedItemBackgroundModeIsFit));
            OnPropertyChanged(nameof(SelectedItemBackgroundModeIsCenter));
            OnPropertyChanged(nameof(SelectedItemBackgroundModeIsTile));
            var label = mode switch
            {
                LyricsBackgroundMode.Tile => UiText.Get("MainViewModel", "ItemBackTile"),
                LyricsBackgroundMode.Fit or LyricsBackgroundMode.Center => UiText.Get("MainViewModel", "ItemBackCentre"),
                _ => UiText.Get("MainViewModel", "ItemBackBestFit"),
            };
            StatusText = UiText.Format("MainViewModel", "ItemBackImageFormat", label, (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    private int ItemRegionStyle(bool secondary)
    {
        var data = SongFormatData.Parse(SelectedItemFormatData);
        if (data?.RegionStyle(secondary) is int style) return style;
        if (PreviewFormatLayout is { } layout &&
            (secondary ? layout.Integer("BIU1") : layout.FontStyleBits) is int folderStyle)
            return folderStyle;
        var output = _settings.Current.LiveOutput;
        int primary = (output.LyricsMonitorBold ? 1 : 0) | (output.LyricsMonitorItalic ? 2 : 0)
            | (output.LyricsMonitorUnderline ? 4 : 0);
        if (!secondary) return primary;
        bool Enabled(LyricsRegion2Emphasis option, int mask) => option == LyricsRegion2Emphasis.On ||
            (option == LyricsRegion2Emphasis.FollowRegion1 && (primary & mask) != 0);
        return (Enabled(output.LyricsMonitorRegion2Bold, 1) ? 1 : 0) |
            (Enabled(output.LyricsMonitorRegion2Italic, 2) ? 2 : 0) |
            (Enabled(output.LyricsMonitorRegion2Underline, 4) ? 4 : 0);
    }

    private void ToggleSelectedItemEmphasis(bool secondary, int mask)
    {
        if (!CanEditSelectedItemColor) return;
        var fields = ItemFormatFields.Parse(SelectedItemFormatData);
        int style = ItemRegionStyle(secondary);
        // Disambiguate a sparse legacy WPF header before editing either region.
        if (!fields.ContainsKey(42) && int.TryParse(fields.GetValueOrDefault(41), out int packed) && (packed & 56) != 0)
        {
            fields[41] = (packed & 7).ToString(System.Globalization.CultureInfo.InvariantCulture);
            fields[42] = ((packed >> 3) & 7).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        if (!secondary && (style & 56) != 0 && !fields.ContainsKey(42))
            fields[42] = ItemRegionStyle(true).ToString(System.Globalization.CultureInfo.InvariantCulture);
        fields[secondary ? 42 : 41] = (style ^ mask).ToString(System.Globalization.CultureInfo.InvariantCulture);
        ApplySelectedItemFormatDataTemplate(ItemFormatFields.Encode(fields));
    }

    public bool SelectedItemBold => (ItemRegionStyle(false) & 1) != 0;
    public bool SelectedItemItalic => (ItemRegionStyle(false) & 2) != 0;
    public bool SelectedItemUnderline => (ItemRegionStyle(false) & 4) != 0;
    public void ToggleSelectedItemBold() => ToggleSelectedItemEmphasis(false, 1);
    public void ToggleSelectedItemItalic() => ToggleSelectedItemEmphasis(false, 2);
    public void ToggleSelectedItemUnderline() => ToggleSelectedItemEmphasis(false, 4);

    /// <summary>현재 선택한 항목의 보조 영역(Region2) 글자색(이 항목만, "#AARRGGBB"). 없으면 빈 문자열(본문 색 추종).</summary>
    public string SelectedItemTextColor2Hex
        => SongFormatData.ArgbToHex(SongFormatData.Parse(PreviewItem?.FormatData)?.TextColorArgb2) ?? string.Empty;

    /// <summary>
    /// 선택한 곡 항목의 보조 영역(이중 언어 Region2) 글자색(이 항목만)을 바꾼다(레거시 항목별 Region2 색, FormatData 코드 30).
    /// hex 가 비거나 형식 오류면 해제해 본문(Region1) 색을 따른다. 이중 언어 곡([region 2] 마커가 있는 곡)에서만 화면에 보인다 — 단일 언어 곡엔 영향 없음.
    /// 나머지 곡별 서식(본문 색·정렬·크기·글꼴 등)은 보존한다.
    /// </summary>
    public void SetSelectedItemTextColor2(string? hex)
    {
        var argb = SongFormatData.HexToArgb(hex); // 비거나 형식 오류면 null = 해제(본문 색 추종).
        if (ApplySelectedSongFormatChange(format => format with { TextColorArgb2 = argb }, wantsIndividual: argb is not null, out var turnedOn))
        {
            StatusText = argb is null
                ? UiText.Get("MainViewModel", "Region2TextColorSame")
                : UiText.Format("MainViewModel", "Region2TextColor", SongFormatData.ArgbToHex(argb), (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    /// <summary>현재 선택한 항목의 보조 영역(Region2) 가로 정렬(이 항목만) — 레거시 1=왼쪽/2=가운데/3=오른쪽, 없으면 0(본문 정렬 추종).</summary>
    public int SelectedItemAlignment2
        => SongFormatData.Parse(PreviewItem?.FormatData)?.Alignment2 ?? 0;

    /// <summary>
    /// 선택한 곡 항목의 보조 영역(이중 언어 Region2) 가로 정렬(이 항목만)을 바꾼다(레거시 항목별 Region2 정렬, FormatData 코드 32).
    /// 파라미터 "1"/"2"/"3"=왼쪽/가운데/오른쪽, 그 밖(빈·0·오류)이면 해제해 본문(Region1) 정렬을 따른다. 이중 언어 곡에서만 화면에 보인다.
    /// </summary>
    public void SetSelectedItemAlignment2(string? alignmentParam)
    {
        // "1"/"2"/"3" 만 유효(왼쪽/가운데/오른쪽), 그 밖은 null = 정렬 해제(본문 정렬 추종).
        int? align = int.TryParse(alignmentParam, out var n) && n is >= 1 and <= 3 ? n : null;
        if (ApplySelectedSongFormatChange(format => format with { Alignment2 = align }, wantsIndividual: align is not null, out var turnedOn))
        {
            var label = align switch { 1 => UiText.Get("MainViewModel", "AlignLeft"), 2 => UiText.Get("MainViewModel", "AlignCenter"), 3 => UiText.Get("MainViewModel", "AlignRight"), _ => UiText.Get("MainViewModel", "SameAsMain") };
            StatusText = UiText.Format("MainViewModel", "Region2Alignment", label, (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    /// <summary>현재 선택한 항목의 보조 영역(Region2) 글자 크기(이 항목만, 레거시 pt). 없으면 0(본문 크기 추종).</summary>
    public int SelectedItemFontSize2
        => SongFormatData.Parse(PreviewItem?.FormatData)?.FontSize2 ?? 0;

    /// <summary>
    /// 선택한 곡 항목의 보조 영역(이중 언어 Region2) 글자 크기(이 항목만)를 바꾼다(레거시 항목별 Region2 크기, FormatData 코드 48, pt 6~100).
    /// 6~100 범위 숫자면 그 크기, 그 밖(빈·0·범위 밖·오류)이면 해제해 본문(Region1) 크기를 따른다. 이중 언어 곡에서만 화면에 보인다.
    /// </summary>
    public void SetSelectedItemFontSize2(string? sizeParam)
    {
        int? size = int.TryParse(sizeParam, out var n) && n is >= 6 and <= 100 ? n : null;
        if (ApplySelectedSongFormatChange(format => format with { FontSize2 = size }, wantsIndividual: size is not null, out var turnedOn))
        {
            StatusText = size is null
                ? UiText.Get("MainViewModel", "Region2FontSizeSame")
                : UiText.Format("MainViewModel", "Region2FontSize", size, (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    /// <summary>현재 선택한 항목의 보조 영역(Region2) 글꼴명(이 항목만). 없으면 빈 문자열(본문 글꼴 추종).</summary>
    public string SelectedItemFontName2
        => SongFormatData.Parse(PreviewItem?.FormatData)?.FontName2 ?? string.Empty;

    /// <summary>
    /// 선택한 곡 항목의 보조 영역(이중 언어 Region2) 글꼴명(이 항목만)을 바꾼다(레거시 항목별 Region2 글꼴, FormatData 코드 44).
    /// 이름이 비거나 공백뿐이면 해제해 본문(Region1) 글꼴을 따른다. 이중 언어 곡에서만 화면에 보인다. '>'·'='는 포맷 구분자라 방어적으로 제거.
    /// </summary>
    public void SetSelectedItemFontName2(string? name)
    {
        var fontName = string.IsNullOrWhiteSpace(name)
            ? string.Empty
            : name.Trim().Replace(">", string.Empty).Replace("=", string.Empty);
        if (ApplySelectedSongFormatChange(format => format with { FontName2 = fontName }, wantsIndividual: fontName.Length > 0, out var turnedOn))
        {
            StatusText = fontName.Length == 0
                ? UiText.Get("MainViewModel", "Region2FontSame")
                : UiText.Format("MainViewModel", "Region2Font", fontName, (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    public bool SelectedItemBold2 => (ItemRegionStyle(true) & 1) != 0;
    public bool SelectedItemItalic2 => (ItemRegionStyle(true) & 2) != 0;
    public bool SelectedItemUnderline2 => (ItemRegionStyle(true) & 4) != 0;
    public void ToggleSelectedItemBold2() => ToggleSelectedItemEmphasis(true, 1);
    public void ToggleSelectedItemItalic2() => ToggleSelectedItemEmphasis(true, 2);
    public void ToggleSelectedItemUnderline2() => ToggleSelectedItemEmphasis(true, 4);

    private async Task ApplyGlobalFormatToAllAsync()
    {
        if (RefuseListEdit()) return;
        if (Queue.Count == 0)
        {
            StatusText = UiText.Get("MainViewModel", "ListEmpty");
            return;
        }

        var selected = SelectedItem;
        var sourcePreview = _sourcePreviewItem;
        var outputSource = _outputFromSourcePreview ? null : _outputFormatSource;
        var changed = 0;
        for (var i = 0; i < Queue.Count; i++)
        {
            var item = Queue[i];
            if (LiveItemKindMatcher.IsInfoScreenItem(item) ||
                (!item.UseIndividualFormatting && string.IsNullOrEmpty(item.FormatData))) continue;

            var updated = item with { UseIndividualFormatting = false, FormatData = null };
            _preserveSourcePreviewSelection = sourcePreview is not null;
            try
            {
                Queue[i] = updated;
                if (ReferenceEquals(item, selected)) SelectedItem = updated;
            }
            finally { _preserveSourcePreviewSelection = false; }
            changed++;
            if (ReferenceEquals(item, outputSource) && OutputItem is { } output)
            {
                _outputFormatSource = updated;
                OutputItem = output with { UseIndividualFormatting = false, FormatData = null, LyricsPageIndex = 0 };
                if (!IsPowerPointItem(output) && !IsMediaItem(output))
                    RefreshPreparedTextOutput(OutputItem, pageIndex: 0);
            }
        }
        NotifyCommandStates();
        if (changed > 0 && !string.IsNullOrWhiteSpace(CurrentWorshipListName))
        {
            await QuickSaveWorshipListAsync();
            if (WorshipListHasUnsavedChanges) return;
        }
        StatusText = changed == 0 ? UiText.Get("MainViewModel", "AllUseGlobalFormat") : UiText.Format("MainViewModel", "GlobalFormatAppliedOnItems", changed);
    }

    internal LiveQueueItem ProjectLyricsPage(LiveQueueItem item, int pageIndex)
    {
        item = RestoreBibleLayout(item);
        if (IsPagedText(item))
        {
            var pages = GetTextFilePages(item);
            int index = Math.Clamp(pageIndex, 0, Math.Max(0, pages.Count - 1));
            return item with
            {
                SongLayout = IsExternalTextFileItem(item) ? ResolveTextFileLayout(item) : item.SongLayout,
                LyricsPageIndex = index, ProjectedTextPage = PageAt(pages, index) ?? item.TitleAsWords,
            };
        }
        if (GetSongPages(item) is { Bodies.Count: > 0 } songPages)
        {
            int index = Math.Clamp(pageIndex, 0, songPages.Bodies.Count - 1);
            return item with
            {
                LyricsPageIndex = index, ProjectedTextPage = songPages.Bodies[index], ProjectedSectionLabel = songPages.Labels[index],
                ProjectedFontScale = songPages.FontScales[index],
                IsMeasuredPage = true,
                // A song row without a layout was paged by the fallback layout (SongLayoutOf), so the page is drawn by it.
                SongLayout = item.SongLayout ?? SongLayoutOf(item),
            };
        }
        return item with { LyricsPageIndex = pageIndex };
    }

    // The page the preview pane draws. The preview has its own chord switch (FrmMain "Show Notations in Preview")
    // and shows the chords as the page cards do: with the live transpose and the capo of the item.
    internal LiveQueueItem ProjectPreviewLyricsPage(LiveQueueItem item, int pageIndex)
        => ProjectLyricsPage(item, pageIndex) with
        {
            ShowNotations = PreviewAreaShowNotations,
            TransposeSemitones = ResolveChordTranspose(item, item.UseIndividualFormatting ? ItemDisplayFormat.Read(item.FormatData) : null),
        };

    private LiveQueueItem ResolveLiveProjection(
        LiveQueueItem item,
        Rendering.PowerPointPreviewViewModel? powerPoint = null,
        bool fileWasRead = false)
    {
        item = ApplyOutputScript(PrepareLiveItemForOutput(item, fileWasRead));
        item = ProjectLyricsPage(item, item.LyricsPageIndex);
        var ppt = powerPoint ?? PowerPoint;
        var positionLabel = ComputePositionLabel(item, ppt);
        var nextTitle = ComputeNextTitle(item);
        // "코드 표시"(Show Notations) 설정을 투영에 얹는다 — 라이브 본문 계산(ComputeBodyText)이 이 값으로
        // 가사 위 코드 줄을 끼울지 판단한다. 모든 곡 송출 경로가 ResolveLiveProjection 을 거치므로 한 곳에서 일관 적용.
        var itemDisplay = item.UseIndividualFormatting ? ItemDisplayFormat.Read(item.FormatData) : null;
        var showNotations = itemDisplay?.Flag(4) ?? _settings.Get(AxicultusSettingKeys.LyricsMonitorShowNotations);
        // 항목별 "개별 서식 사용"이 꺼져 있으면 곡별 FormatData(색·정렬·폰트·배경)를 비워 전역 기본 설정으로 송출한다.
        // 기본(true)이면 곡별 서식 그대로(무회귀). 레거시 FrmMain Ind_checkBox "Use Individual Settings" 대응.
        var formatData = item.UseIndividualFormatting ? item.FormatData : null;

        if (IsPowerPointItem(item)
            && ppt.State == Rendering.PowerPointPreviewState.Ready
            && ppt.PreviewImage is not null
            && !string.IsNullOrEmpty(item.ContentPath)
            && string.Equals(ppt.LoadedContentPath, item.ContentPath, StringComparison.OrdinalIgnoreCase))
        {
            return item with
            {
                PreviewSource = ppt.PreviewImage,
                PreviewFillMode = Rendering.ImageFillMode.Fit,
                SlideNumber = ppt.SlideNumber,
                PositionLabel = positionLabel,
                NextTitle = nextTitle,
                ShowNotations = showNotations,
                TransposeSemitones = ResolveChordTranspose(item, itemDisplay),
                FormatData = formatData,
            };
        }

        return item with
        {
            PositionLabel = positionLabel,
            NextTitle = nextTitle,
            ShowNotations = showNotations,
            TransposeSemitones = ResolveChordTranspose(item, itemDisplay),
            FormatData = formatData,
        };
    }

    private Data.SongPageLayout? CurrentSongLayout(LiveQueueItem item) =>
        item.SourceFolderNo is int folder ? Library.Folders.FirstOrDefault(f => f.FolderNo == folder)?.SlideLayout ?? item.SongLayout : item.SongLayout;

    // A song row always has a layout to flow by, as every FrmMain song has a folder: a row without one (a list saved
    // before rows kept their layout) takes the first song folder's, else the output's own font.
    private Data.SongPageLayout? SongLayoutOf(LiveQueueItem item) => CurrentSongLayout(item)
        ?? (LiveItemKindMatcher.IsSong(item.Kind) ? Library.Folders.FirstOrDefault(f => f.FolderNo == 1)?.SlideLayout ?? DefaultBibleLayout() : null);

    internal void RefreshLibraryFormatting()
    {
        if (PreviewItem is { } preview) RefreshLyricsPages(preview);
        if (OutputItem is { } live && (IsExternalTextFileItem(live) || LiveItemKindMatcher.IsSong(live.Kind) || LiveItemKindMatcher.IsBible(live.Kind)))
            RefreshPreparedTextOutput(live);
    }

    private void OnBibleVersionsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (PreviewItem is { } preview && LiveItemKindMatcher.IsBible(preview.Kind)
            || OutputItem is { } live && LiveItemKindMatcher.IsBible(live.Kind)) RefreshLibraryFormatting();
    }

    private int _previewTextFolderNo = 1;

    internal Data.SongPageLayout? ResolveTextFileLayout(LiveQueueItem item) =>
        Library.Folders.FirstOrDefault(folder => folder.FolderNo == Math.Max(1, item.SourceFolderNo ?? _previewTextFolderNo))?.SlideLayout
        ?? item.SongLayout
        ?? Library.Folders.FirstOrDefault(folder => folder.FolderNo == 0)?.SlideLayout;

    private LiveQueueItem PrepareOutputFromSource(LiveQueueItem item, bool fileWasRead = false)
    {
        if (!ReferenceEquals(item, OutputItem) || _outputFormatSource is null)
        {
            _outputFormatSource = item;
            _outputFromSourcePreview = ReferenceEquals(item, _sourcePreviewItem);
        }
        return PrepareLiveItemForOutput(item, fileWasRead);
    }

    // fileWasRead: the item has its text file's text already.
    private LiveQueueItem PrepareLiveItemForOutput(LiveQueueItem item, bool fileWasRead = false)
    {
        if (item.SourceFolderNo.HasValue) item = item with { SongLayout = CurrentSongLayout(item) };
        var kind = InferLegacyKind(item);
        var prepared = string.Equals(kind, item.Kind, StringComparison.Ordinal)
            ? item
            : item with { Kind = kind };

        if (IsExternalTextFileItem(prepared))
        {
            prepared = prepared with { SongLayout = ResolveTextFileLayout(prepared), SourceFolderNo = prepared.SourceFolderNo ?? _previewTextFolderNo };
            var contentPath = ResolveExternalTextContentPath(prepared);
            var fileText = fileWasRead ? prepared.Lyrics : TryReadTextFile(contentPath ?? string.Empty);
            if (fileText is not null)
            {
                return prepared with
                {
                    Kind = LiveItemKinds.Notice,
                    ContentPath = contentPath ?? prepared.ContentPath,
                    Lyrics = fileText,
                };
            }

            if (!string.Equals(prepared.Kind, LiveItemKinds.Notice, StringComparison.Ordinal))
            {
                return prepared with { Kind = LiveItemKinds.Notice };
            }
        }

        if (LiveItemKindMatcher.IsBible(prepared.Kind))
        {
            var bibleId = ResolveBibleSelectionId(prepared);
            if (!string.IsNullOrWhiteSpace(prepared.Lyrics)) return prepared;
            var body = string.IsNullOrWhiteSpace(bibleId) ? "" : Bible.ExpandSelectionBody(bibleId);
            if (!string.IsNullOrWhiteSpace(body))
            {
                return prepared with { Kind = LiveItemKinds.Bible, Lyrics = body };
            }
        }

        // The output keeps the text that was sent; the row can take its file's new text meanwhile.
        return IsTextFileRow(prepared) ? prepared with { } : prepared;
    }

    private static string ResolveBibleSelectionId(LiveQueueItem item)
    {
        if (item.Id.StartsWith("bible:", StringComparison.OrdinalIgnoreCase))
        {
            return item.Id.Substring("bible:".Length);
        }

        if (item.Id.StartsWith("B", StringComparison.OrdinalIgnoreCase))
        {
            return item.Id.Substring(1);
        }

        return item.Id;
    }

    // 다음 예배순서 항목 제목(출력 "다음 항목 표시" Display Panel PrevNext).
    // 큐에서 현재 항목(Id 기준)의 바로 다음 항목 제목을 찾는다. 마지막이거나 없으면 빈 문자열 → 출력 미표시.
    // (item 은 with 복사본이라 참조가 다를 수 있어 Id 로 매칭한다. 같은 Id 가 큐에 중복되면 첫 일치의
    //  다음 항목을 쓴다 — ComputePositionLabel 등 기존 큐 탐색과 동일 가정.)
    private string ComputeNextTitle(LiveQueueItem item)
    {
        var index = IndexOfOutputRow(item);
        return index >= 0 && index < Queue.Count - 1 ? Queue[index + 1].Title : string.Empty;
    }

    // 위치 라벨 계산(절/슬라이드 "N/M") — 곡=현재 절/총 절, PPT=현재 슬라이드/총 슬라이드.
    // 단일(총 1)이면 빈 문자열(표시 의미 없음). 출력은 설정 on 일 때만 노출.
    private string ComputePositionLabel(
        LiveQueueItem item,
        Rendering.PowerPointPreviewViewModel? powerPoint = null)
    {
        if (IsPowerPointItem(item))
        {
            var ppt = powerPoint ?? PowerPoint;
            var count = ppt.SlideCount;
            var current = ppt.SlideBeingDrawn(item.ContentPath) ?? ppt.SlideNumber; // (n/m follows the pick at once: a079)
            return count > 1 && current >= 1 ? $"{current}/{count}" : string.Empty;
        }

        if (IsLyricsPaginated(item))
        {
            // 이중 언어(성경/곡)는 영역-인식 페이지 수를 써 RefreshLyricsPages 의 LyricsPageCount 와 어긋나지 않게 한다.
            // 성경 본문은 동일하게 인용부호를 보호한 뒤 센다(LyricsPageCount 와 같은 입력 → 위치 라벨 N/M 일치).
            var count = BuildLyricsPageModel(item).Count;
            if (count < 2) return string.Empty;
            // 라이브 절 이동 후 절 순서를 편집해 페이지 수가 줄면 LyricsPageIndex 가 범위를 넘을 수 있어 클램프(예: "4/3" 방지).
            // 본문은 GetVersePage 가 이미 클램프하므로, 위치 라벨도 같은 마지막 절로 맞춰 일관되게 보여 준다.
            var position = System.Math.Clamp(item.LyricsPageIndex, 0, count - 1) + 1;
            return count > 1 ? $"{position}/{count}" : string.Empty;
        }

        return string.Empty;
    }

    private void AdvanceSelectionAfterPublish(LiveQueueItem publishedItem)
    {
        if (!_settings.Get(AxicultusSettingKeys.AdvanceNextItem))
        {
            return;
        }

        AdvanceSelectionToNext(publishedItem);
    }

    // 선택을 다음 항목으로 옮긴다(설정 무관). 자동 advance(설정 on)와 명시 "전송 후 다음" 모두 이 한 곳을 쓴다.
    // PPT 덱은 제자리 유지 — 다중 슬라이드 덱은 다음 항목으로 넘어가지 말고 그 자리에서 슬라이드를 이동해야 하고,
    // live Output PPT 는 Output 전용 슬라이드 버튼으로 따로 넘긴다.
    // 인덱스는 참조 일치(IndexOfReference)로 찾는다 — 같은 값 항목이 큐에 여러 번 있어도(입례/봉헌 반복) 정확히 그 인스턴스.
    private void AdvanceSelectionToNext(LiveQueueItem publishedItem)
    {
        if (IsPowerPointItem(publishedItem))
        {
            return;
        }

        var index = IndexOfReference(publishedItem);
        if (index >= 0 && index < Queue.Count - 1)
        {
            SelectedItem = Queue[index + 1];
            LiveBar.CurrentItemTitle = _session.Current.CurrentItemTitle;
        }
    }

    /// <summary>
    /// 모든 설정을 기본값으로 초기화한다(레거시 Tools "Clear Axicultus Registry Settings and Exit" 대응).
    /// 설정이 꼬여 앱이 이상하게 동작할 때 쓰는 복구 탈출구 — 설정 창을 거치지 않고 한 번에 기본값으로 되돌린다.
    /// 설정 파일을 기본값으로 덮어써 디스크에 즉시 저장한다(SettingsService.RestoreDefaults). 곡·성경 데이터는 건드리지 않는다.
    /// 성공 여부를 돌려주며, 성공하면 호출부(View)가 확인 후 앱을 다시 시작한다(레거시는 종료).
    /// </summary>
    public bool ResetAllSettingsToDefaults() => _settings.RestoreDefaults().Succeeded;

    internal bool AlternateKeyboard => _settings.Current.Operator.AlternateKeyboard;
    public int EditHistoryLimit => _settings.Current.Operator.EditHistoryLimit;
    public double PreviewFontDip => _settings.Current.Operator.PreviewFontPoints * 96.0 / 72.0;
    // At the standard 8 pt preview font the WinForms Korean RichTextBox advances about 18 DIP per line.
    public double PreviewListLineHeight => PreviewFontDip * 1.7;
    public System.Windows.Thickness PreviewDividerThickness => new(0, 0, 0, _settings.Current.Operator.PreviewDivider ? 1 : 0);
    public bool PreviewFocusColorEnabled => _settings.Current.Operator.PreviewFocusColorEnabled;
    public System.Windows.Media.Brush PreviewFocusBrush => OperatorBrush.FromArgb(_settings.Current.Operator.PreviewFocusArgb);
    public System.Windows.Media.Brush PreviewSelectionForeground => OperatorBrush.FromArgb(_settings.Current.Operator.PreviewSelectionTextArgb);
    public System.Windows.Media.Brush PreviewSelectionBackground => OperatorBrush.FromArgb(_settings.Current.Operator.PreviewSelectionBackgroundArgb);

    // a066: with the default slide colours a picked preview slide is light (SelectionTint under black text): the filled
    // colour is the live line's only. The operator's own colours, and high contrast, keep the slide colours.
    internal static readonly System.Windows.Media.Brush SelectionTint = Frozen(System.Windows.Media.Color.FromRgb(0xCC, 0xE4, 0xF7));
    internal Func<bool> IsHighContrast { get; set; } = () => System.Windows.SystemParameters.HighContrast;
    private bool UsesSelectionTint => !IsHighContrast() && _settings.Current.Operator is { PreviewSelectionTextArgb: -65536, PreviewSelectionBackgroundArgb: -256 };
    public System.Windows.Media.Brush PreviewPickedForeground => UsesSelectionTint ? System.Windows.Media.Brushes.Black : PreviewSelectionForeground;
    public System.Windows.Media.Brush PreviewPickedBackground => UsesSelectionTint ? SelectionTint : PreviewSelectionBackground;

    /// <summary>The picked slide's colours again (high contrast turned on or off).</summary>
    internal void RefreshPickedColours()
    {
        OnPropertyChanged(nameof(PreviewPickedForeground));
        OnPropertyChanged(nameof(PreviewPickedBackground));
    }

    private static System.Windows.Media.Brush Frozen(System.Windows.Media.Color colour)
    {
        var brush = new System.Windows.Media.SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }

    private void OnSettingNotSaved(string reason) => TellAfterTheCommand(UiText.Format("MainViewModel", "SettingNotSaved", reason));

    // (the message box of the start has two paragraphs, the status line one)
    private void OnSettingsFileBroken(string problem) => TellAfterTheCommand(string.Join(' ', problem.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));

    // Told again when the command that made the change is done: many write their own words ("... on") after it.
    private void TellAfterTheCommand(string text)
    {
        void Tell() => StatusText = text;
        Tell();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(Tell);
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs args)
    {
        // The operator's own change of a default during the show: the end of the show leaves it as it is.
        if (args.Source is not (SettingsChangeSource.User or SettingsChangeSource.App)) _showKeySavedSettings = null;
        else if (!_showKeyPressed && _showKeySavedSettings is { } saved)
            foreach (string key in args.ChangedKeys) saved.Remove(key);
        LeaveListOfFormerFolder(args);
        SaveListWithChangedFormat(args.Source == SettingsChangeSource.User);
        if (_shortcutRegistry != null && args.ChangedKeys.Any(key => key == "shortcuts" || key.StartsWith("operator.Global", StringComparison.Ordinal)))
            RefreshShortcutBindings(_shortcutRegistry);
        if (args.ChangedKeys.Any(key => key.StartsWith("operator.Preview", StringComparison.Ordinal)))
        {
            OnPropertyChanged(nameof(PreviewFontDip));
            OnPropertyChanged(nameof(PreviewListLineHeight));
            OnPropertyChanged(nameof(PreviewDividerThickness));
            OnPropertyChanged(nameof(PreviewFocusColorEnabled));
            OnPropertyChanged(nameof(PreviewFocusBrush));
            OnPropertyChanged(nameof(PreviewSelectionForeground));
            OnPropertyChanged(nameof(PreviewSelectionBackground));
            RefreshPickedColours();
        }
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.LiveCameraPath.Id)) OnPropertyChanged(nameof(LiveCameraName));
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.PanelFontFamily.Id)) RefreshPanelFontSelection();
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.MainItemSettingsPanelWidth.Id)) // a118: a reset of the settings
            ItemSettingsPanelWidth = _settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth);
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.PanelHeightPercent.Id))
        {
            OnPropertyChanged(nameof(PanelHeightPercent));
            OnPropertyChanged(nameof(DefaultPanelHeight));
        }

        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.JumpToA.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.JumpToB.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.JumpToC.Id))
            Library.RefreshJumpFolders();
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.IsMonitorWide.Id))
            OnPropertyChanged(nameof(SampleScreenHeight));
        // What the screens of a song or a passage are cut by (GetSongPages): the page count follows at once.
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.AutoTextOverflow.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.IsMonitorWide.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.PanelHeightPercent.Id))
            RefreshLibraryFormatting();
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.PreviewAreaShowNotations.Id))
        {
            OnPropertyChanged(nameof(PreviewAreaShowNotations));
            RebuildPreviewLyricsPages();
        }
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.FitTextFileParagraphs.Id))
        {
            if (PreviewItem is { } preview && IsExternalTextFileItem(preview)) RefreshLyricsPages(preview);
            if (OutputItem is { } output && IsExternalTextFileItem(output)) RefreshPreparedTextOutput(output);
        }
        bool newAudiencePreference = ContainsKey(args.ChangedKeys, AxicultusSettingKeys.DefaultOutputMonitorId.Id);
        if (newAudiencePreference)
            _sessionOutputMonitorId = null;
        bool outputBoundsChanged = ContainsKey(args.ChangedKeys, AxicultusSettingKeys.OutputPlacementMode.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.IsMonitorWide.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.DisplayAlwaysUseSecondaryMonitor.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.DisplayCustomTop.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.DisplayCustomLeft.Id)
            || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.DisplayCustomWidth.Id);
        if (outputBoundsChanged && Media.IsOutputPlayerVisible) Media.Unload();
        if (outputBoundsChanged || newAudiencePreference || ContainsKey(args.ChangedKeys, AxicultusSettingKeys.PreviewMonitorId.Id)
            || args.ChangedKeys.Any(key => key.StartsWith("operator.Stage", StringComparison.Ordinal) || key == "operator.OutputAsSingle"))
            RefreshDisplays();

        if (ContainsOperationalSetting(args.ChangedKeys))
        {
            ApplyOperationalSettings(updateStatus: true);
        }

        // "코드 표시"가 바뀌면 본문 자체(코드 줄 포함 여부)가 달라지므로, 색·정렬처럼 렌더 계층에서
        // 즉시 반영되지 않는다. 현재 라이브 곡을 같은 절로 다시 송출해 본문을 재계산한다(라이브 즉시 반영).
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.LyricsMonitorCapoZero.Id))
        {
            DefaultCapoZero = _settings.Get(AxicultusSettingKeys.LyricsMonitorCapoZero);
            RebuildPreviewLyricsPages();
            RepublishLiveSongForBodyChange();
        }
        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.LyricsMonitorShowNotations.Id))
        {
            // Shown chords take room on every line: the pages are cut again (GetSongPages), and the preview and
            // the output keep the line they showed first.
            bool chordsShownBefore = !_settings.Get(AxicultusSettingKeys.LyricsMonitorShowNotations);
            if (PreviewItem is { } preview)
            {
                int page = LyricsPageIndex;
                RefreshLyricsPages(preview);
                LyricsPageIndex = Math.Clamp(PageAtSameLine(preview, page, chordsShownBefore), 0, Math.Max(0, LyricsPageCount - 1));
            }
            RepublishLiveSongForBodyChange(chordsShownBefore);
            RebuildOutputLyricsPages();
        }

        if (ContainsKey(args.ChangedKeys, AxicultusSettingKeys.ShowLyricsMonitorAlertBox.Id))
        {
            OnPropertyChanged(nameof(IsOutputLiveMessagePanelVisible));
        }

        // 출력 모양(색/그라데이션)은 운영 설정이 아니므로 별도로 활성 프리셋 강조를 갱신
        // (Settings 창 등 다른 경로에서 바뀌어도 인스펙터가 따라가도록).
        RefreshActiveAppearance();
    }

    // 본문 재계산이 필요한 설정/편집이 바뀌었을 때, 현재 라이브 큐 항목을 현재 절 그대로 다시 송출한다.
    // 라이브가 아니거나, 라이브 항목이 큐에 없으면(공지 센티넬·고아) 아무것도 하지 않는다(안전).
    private void RepublishLiveSongForBodyChange(bool? chordsShownBefore = null)
    {
        if (_session.Current.State is not (LiveState.Active or LiveState.Hidden))
        {
            return;
        }

        var live = GetLiveQueueItem();
        if (live is null)
        {
            return; // 공지(센티넬)·고아 Id → 본문 재계산 대상 아님.
        }

        // No text to draw again: the list row does not know the slide on air, and a deck sent from it starts again.
        if (LiveItemKindMatcher.IsPowerPoint(InferLegacyKind(live)) || IsMediaItem(live)) return;

        var monitorName = _output.Current.Display?.Name ?? OutputDisplay.PrimaryFallback.Name;
        // 라이브 절 인덱스는 "선택 항목"을 따라가는 VM 의 LyricsPageIndex 가 아니라, 세션 스냅샷의
        // 실제 라이브 절(CurrentLyricsPageIndex)을 쓴다 — 송출 후 선택이 다음 항목으로 자동 이동(AdvanceSelectionAfterPublish)
        // 했을 수 있어, VM 값을 쓰면 엉뚱한 절(보통 0절)로 튀어 라이브 화면이 어긋난다.
        var livePageIndex = _session.Current.CurrentLyricsPageIndex;
        if (chordsShownBefore is { } before) livePageIndex = PageAtSameLine(live, livePageIndex, before);
        var projection = ResolveLiveProjection(live with { LyricsPageIndex = livePageIndex });
        // Under Black or Clear the new text waits as well: the old one would come back with the picture.
        if (_session.Current.State == LiveState.Hidden) _session.UpdateHiddenContent(projection, monitorName);
        else _session.GoLive(projection, monitorName);
    }

    // The page of the pages cut now that starts at or holds the first line of a page cut with the chords shown or
    // hidden as before. Pages hold whole lines of the same text in the same order, so lines are counted.
    private int PageAtSameLine(LiveQueueItem item, int page, bool chordsShownBefore)
    {
        if (GetSongPages(item, chordsShownBefore) is not { } before || GetSongPages(item) is not { Bodies.Count: > 0 } after
            || page <= 0 || page >= before.Bodies.Count) return page;
        static int Lines(string body) => Data.SongPageLayout.SplitRegions(body).Region1.Split('\n').Length;
        int line = before.Bodies.Take(page).Sum(Lines);
        for (int index = 0, start = 0; index < after.Bodies.Count; start += Lines(after.Bodies[index++]))
            if (start + Lines(after.Bodies[index]) > line) return index;
        return after.Bodies.Count - 1;
    }

    // ChangedKeys 에 특정 키 Id 가 들어 있는지(대소문자 무시). ContainsOperationalSetting 과 동일 규칙.
    private static bool ContainsKey(IReadOnlyList<string> changedKeys, string keyId)
    {
        for (var i = 0; i < changedKeys.Count; i++)
        {
            if (string.Equals(changedKeys[i], keyId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // 인라인 라이브러리에서 선택한 곡을 예배 순서(큐)에 추가(별도 LibraryWindow 없이). AddSong 재사용.
    private void AddSelectedLibrarySong() => AddSong(Library.SelectedSong);

    public void PreviewLibrarySong(Data.SongSummary song)
    {
        SetSourcePreview(CreateSongQueueItem(song));
    }

    internal void PreviewInfoScreenSource(InfoScreenSelection notice)
    {
        SetSourcePreview(new LiveQueueItem($"infoscreen:{notice.Name}", Path.GetFileName(notice.Name), LiveItemKinds.Notice)
        {
            Lyrics = notice.Text,
            FormatData = BuildNoticeFormatData(notice.Options),
        });
    }

    internal void PreviewMediaSource(string filePath)
    {
        var item = CreateExternalFileItem(filePath, LiveItemKinds.Media);
        SetSourcePreview(item);
        // (while only the order may be sent, the player holds no other clip: it would play in the audience window)
        if (!OnlyOrderAllowed) LoadSelectedMedia(GetItemMediaRequest(item, filePath));
    }

    private void SetSourcePreview(LiveQueueItem item)
    {
        _sourcePreviewItem = item;
        RefreshLyricsPages(_sourcePreviewItem);
        UpdateContentTabForItem(_sourcePreviewItem);
        NotifyPreviewItemProperties();
        NotifyCommandStates();
    }

    /// <summary>
    /// Drops a source preview (library, search, praise book, file) so that the preview shows the selected
    /// worship-list row again. FrmMain WorshipList_MouseUp reloads the preview on every click, also on the
    /// row that is already selected; SelectedItem does not change in that case, so the view calls this.
    /// </summary>
    internal void ShowWorshipSelectionPreview() => _ = ShowWorshipSelectionPreviewAsync();

    // (the selected row's content, loaded; done at once when no source preview is shown)
    private Task ShowWorshipSelectionPreviewAsync()
    {
        if (SelectedItem is { } row) RereadTextRow(row);
        if (_sourcePreviewItem is null) return Task.CompletedTask;
        _sourcePreviewItem = null;
        RefreshLyricsPages(SelectedItem);
        UpdateContentTabForItem(SelectedItem);
        var applying = ApplySelectedItemContentAsync(SelectedItem);
        NotifyPreviewItemProperties();
        NotifyCommandStates();
        return applying;
    }

    private void OnLibraryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Library.SelectedSong))
        {
            AddSelectedLibrarySongCommand.NotifyCanExecuteChanged();
        }
    }

    // 재검색을 하면 결과 목록이 통째로 바뀐다(이전 결과를 지우고 새 결과로 채움).
    // 이때 사라진 옛 결과를 계속 "선택됨"으로 들고 있으면 엉뚱한 곡이 추가될 수 있으니,
    // 더는 목록에 없는 선택은 여기서 직접 비운다. (화면 바인딩에 기대지 않고 VM 이 스스로 정리 → 테스트도 쉬움.)
    // 선택을 null 로 바꾸면 [NotifyCanExecuteChangedFor] 가 "예배 순서에 추가" 버튼도 자동으로 끈다.
    private void OnSearchResultsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (SelectedSearchResult is not null && !Search.SearchResults.Contains(SelectedSearchResult))
        {
            SelectedSearchResult = null;
        }
    }

    // 제목 후보 목록이 교체되면(재조회) 사라진 선택을 비운다 — OnSearchResultsChanged 와 동일 규칙.
    private void OnLookupCandidatesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (SelectedTitleCandidate is not null && !Search.LookupCandidates.Contains(SelectedTitleCandidate))
        {
            SelectedTitleCandidate = null;
        }
    }

    // 출력 모양 프리셋 적용 — 글자색·배경색·그라데이션 설정을 한 번에 쓴다.
    // 설정이 바뀌면 출력 VM(OutputWindowViewModel)이 SettingsChanged 로 라이브 출력을 즉시 갱신한다.
    private void ApplyOutputAppearance(OutputAppearancePreset? preset)
    {
        if (preset is null)
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, preset.TextArgb);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, preset.Background1Argb);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColor2Argb, preset.Background2Argb);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundPattern, -1);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, preset.IsGradient);
        RefreshActiveAppearance();
        StatusText = UiText.Format("MainViewModel", "OutputAppearance", preset.Name);
    }

    // 인-셸 가사 가로 정렬 적용 — 설정을 쓰면 출력 VM 이 SettingsChanged 로 라이브 출력을 즉시 갱신한다(§7.3-A).
    private void ApplyLyricsAlignment(LyricsTextAlignment alignment)
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTextAlignment, alignment);
        ActiveLyricsAlignment = alignment;
        StatusText = UiText.Format("MainViewModel", "LyricsAlignment", alignment switch { LyricsTextAlignment.Left => UiText.Get("MainViewModel", "AlignLeft"), LyricsTextAlignment.Right => UiText.Get("MainViewModel", "AlignRight"), _ => UiText.Get("MainViewModel", "AlignCenter") });
    }

    // 배경 이미지 표시 모드 적용 — 설정을 쓰면 출력 VM 이 SettingsChanged 로 배경 브러시를 다시 만들어 즉시 반영(레거시 Def_ImageMode).
    private void ApplyBackgroundMode(LyricsBackgroundMode mode)
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundMode, mode);
        ActiveBackgroundMode = mode;
        StatusText = UiText.Format("MainViewModel", "BackgroundMode", mode switch
        {
            LyricsBackgroundMode.Fit => UiText.Get("MainViewModel", "BackgroundFit"),
            LyricsBackgroundMode.Center => UiText.Get("MainViewModel", "BackgroundCenter"),
            LyricsBackgroundMode.Tile => UiText.Get("MainViewModel", "BackgroundTile"),
            _ => UiText.Get("MainViewModel", "BackgroundFill"),
        });
    }

    // 배경 그라데이션 방향 적용 — 설정→출력 VM 이 SettingsChanged 로 LinearGradientBrush 를 다시 만들어 즉시 반영(FrmMain Def_BackColour 패턴).
    private void ApplyGradientDirection(LyricsGradientDirection direction)
    {
        _settings.SetValues(new Dictionary<string, object>
        {
            [AxicultusSettingKeys.LyricsMonitorBackgroundPattern.Id] = -1,
            [AxicultusSettingKeys.LyricsMonitorBackgroundGradientDirection.Id] = direction
        });
        ActiveGradientDirection = direction;
        StatusText = UiText.Format("MainViewModel", "GradientDirection", direction switch
        {
            LyricsGradientDirection.Horizontal => UiText.Get("MainViewModel", "GradientHorizontal"),
            LyricsGradientDirection.DiagonalDown => UiText.Get("MainViewModel", "GradientDiagonalDown"),
            LyricsGradientDirection.DiagonalUp => UiText.Get("MainViewModel", "GradientDiagonalUp"),
            _ => UiText.Get("MainViewModel", "GradientVertical"),
        });
    }

    // 이중 언어 영역 표시 모드 적용 — 설정→출력 VM 라이브 반영(레거시 Def_ShowRegion1/2/Both).
    private void ApplyRegionDisplay(LyricsRegionDisplay mode)
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorRegionDisplay, mode);
        ActiveRegionDisplay = mode;
        StatusText = UiText.Format("MainViewModel", "RegionDisplay", mode switch
        {
            LyricsRegionDisplay.Region1Only => UiText.Get("MainViewModel", "RegionMainOnly"),
            LyricsRegionDisplay.Region2Only => UiText.Get("MainViewModel", "RegionSecondaryOnly"),
            _ => UiText.Get("MainViewModel", "RegionBoth"),
        });
    }

    // 인-셸 제목 헤딩 가로 정렬 적용 — 가사 정렬과 동일 경로(설정→출력 VM 라이브 반영, §7.3-A Heading Align).
    private void ApplyTitleHeadingAlignment(LyricsTextAlignment alignment)
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTitleHeadingAlignment, alignment);
        ActiveTitleHeadingAlignment = alignment;
        StatusText = UiText.Format("MainViewModel", "TitleAlignment", alignment switch { LyricsTextAlignment.Left => UiText.Get("MainViewModel", "AlignLeft"), LyricsTextAlignment.Right => UiText.Get("MainViewModel", "AlignRight"), _ => UiText.Get("MainViewModel", "AlignCenter") });
    }

    // FrmMain Def_HeadAlign 드롭다운은 AsR1/AsR2/Left/Centre/Right 중 하나만 선택한다.
    // WPF 설정은 follow bool 2개 + 직접 정렬 enum으로 나뉘므로 여기서 배타 상태로 맞춘다.
    private void ApplyTitleHeadingLegacyMode(string? mode)
    {
        var normalized = (mode ?? string.Empty).Trim();
        var followBody = false;
        var followRegion2 = false;
        var alignment = LyricsTextAlignment.Center;
        string label;

        if (string.Equals(normalized, "AsR1", StringComparison.OrdinalIgnoreCase))
        {
            followBody = true;
            label = UiText.Get("MainViewModel", "FollowMainAlignment");
        }
        else if (string.Equals(normalized, "AsR2", StringComparison.OrdinalIgnoreCase))
        {
            followRegion2 = true;
            label = UiText.Get("MainViewModel", "FollowRegion2Alignment");
        }
        else if (string.Equals(normalized, "Left", StringComparison.OrdinalIgnoreCase))
        {
            alignment = LyricsTextAlignment.Left;
            label = UiText.Get("MainViewModel", "AlignLeft");
        }
        else if (string.Equals(normalized, "Centre", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(normalized, "Center", StringComparison.OrdinalIgnoreCase))
        {
            label = UiText.Get("MainViewModel", "AlignCenter");
        }
        else if (string.Equals(normalized, "Right", StringComparison.OrdinalIgnoreCase))
        {
            alignment = LyricsTextAlignment.Right;
            label = UiText.Get("MainViewModel", "AlignRight");
        }
        else
        {
            StatusText = UiText.Get("MainViewModel", "TitleAlignmentUnknown");
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowBody, followBody);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowRegion2, followRegion2);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTitleHeadingAlignment, alignment);
        ActiveTitleHeadingFollowBody = followBody;
        ActiveTitleHeadingFollowRegion2 = followRegion2;
        ActiveTitleHeadingAlignment = alignment;
        StatusText = UiText.Format("MainViewModel", "TitleAlignment", label);
    }

    // FrmLaunchShow R and V keys step through the three region views / vertical alignments.
    [RelayCommand]
    private void CycleRegionDisplay() => ApplyRegionDisplay((LyricsRegionDisplay)(((int)ActiveRegionDisplay + 1) % 3));

    [RelayCommand]
    private void CycleLyricsVerticalAlignment()
        => ApplyLyricsVerticalAlignment((LyricsVerticalAlignment)(((int)ActiveLyricsVerticalAlignment + 1) % 3));

    /// <summary>
    /// The command of a FrmLaunchShow.ItemKeyPressed toggle key (A J Z D H R S O I V N); null for any other key.
    /// The item keys, slide keys and verse jumps are the shell's output-area keys (MainWindow).
    /// </summary>
    internal System.Windows.Input.ICommand? OutputShowKeyCommand(System.Windows.Input.Key key) => key switch
    {
        System.Windows.Input.Key.A => ToggleAutoRotateCommand,
        System.Windows.Input.Key.J => JumpToNextNonRotateOutputItemCommand,
        System.Windows.Input.Key.Z => ToggleOutputReferenceAlertCommand,
        System.Windows.Input.Key.D => ShowKey(ToggleLyricsDisplayPanelCommand, AxicultusSettingKeys.LyricsMonitorShowDisplayPanel),
        System.Windows.Input.Key.H => ShowKey(ToggleLyricsTitleHeadingCommand, AxicultusSettingKeys.LyricsMonitorShowTitleHeading),
        System.Windows.Input.Key.R => ShowKey(CycleRegionDisplayCommand, AxicultusSettingKeys.LyricsMonitorRegionDisplay),
        System.Windows.Input.Key.S => ShowKey(ToggleLyricsShadowCommand, AxicultusSettingKeys.LyricsMonitorShadow),
        System.Windows.Input.Key.O => ShowKey(ToggleLyricsOutlineCommand, AxicultusSettingKeys.LyricsMonitorOutline),
        System.Windows.Input.Key.I => ShowKey(ToggleInterlaceCommand, AxicultusSettingKeys.LyricsMonitorInterlace),
        System.Windows.Input.Key.V => ShowKey(CycleLyricsVerticalAlignmentCommand, AxicultusSettingKeys.LyricsMonitorVerticalAlignment),
        System.Windows.Input.Key.N => ShowKey(ToggleLyricsNotationsCommand, AxicultusSettingKeys.LyricsMonitorShowNotations),
        _ => null,
    };

    // FrmLaunchShow D H R S O I V N change the running show only (Gf.ShowRunning_*, reset for the next show).
    // The output reads these values from the settings, so the key keeps the saved value here and the end of the
    // show puts it back; without a show there is no show window and the key does nothing.
    private Dictionary<string, object>? _showKeySavedSettings;

    private RelayCommand ShowKey<T>(System.Windows.Input.ICommand toggle, SettingKey<T> key) where T : notnull => new(() =>
    {
        if (!IsShowRunning) return;
        (_showKeySavedSettings ??= new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)).TryAdd(key.Id, _settings.Get(key));
        ShowKeyPressed = true;
        try { if (toggle.CanExecute(null)) toggle.Execute(null); }
        finally { ShowKeyPressed = false; }
    });

    private bool _showKeyPressed;
    private bool ShowKeyPressed { set { _showKeyPressed = value; if (_settings is SettingsService own) own.ForTheShowOnly = value; } }

    /// <summary>The settings with the operator's own values where a key changed one for the running show: what a list, a
    /// template or an item's defaults may take.</summary>
    internal ISettingsService SettingsWithoutShowKeys()
    {
        if (_showKeySavedSettings is not { Count: > 0 } saved || _settings is not SettingsService own) return _settings;
        var draft = own.BeginEdit(); // (never committed)
        draft.SetValues(saved);
        return draft;
    }

    /// <summary>What an item without a look of its own starts from in the display dialog.</summary>
    internal (Rendering.LiveOutputRenderSettings Look, bool Notations) ItemLookDefaults()
    {
        var settings = SettingsWithoutShowKeys();
        return (Rendering.LiveOutputRenderSettings.From(settings), settings.Get(AxicultusSettingKeys.LyricsMonitorShowNotations));
    }

    private void RestoreShowKeySettings()
    {
        if (_showKeySavedSettings is not { } saved) return;
        _showKeySavedSettings = null;
        _settings.SetValues(saved, SettingsChangeSource.App); // (what was before the key, chosen or not)
    }

    // 인-셸 가사 세로 정렬 적용 — 가로 정렬과 동일 경로(설정→출력 VM 라이브 반영).
    private void ApplyLyricsVerticalAlignment(LyricsVerticalAlignment alignment)
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorVerticalAlignment, alignment);
        ActiveLyricsVerticalAlignment = alignment;
        StatusText = UiText.Format("MainViewModel", "LyricsVerticalAlignment", alignment switch { LyricsVerticalAlignment.Top => UiText.Get("MainViewModel", "AlignTop"), LyricsVerticalAlignment.Bottom => UiText.Get("MainViewModel", "AlignBottom"), _ => UiText.Get("MainViewModel", "AlignCenter") });
    }

    // ─── 출력 모양 설정 템플릿(저장/불러오기) §7.3-A ──────────────────────────

    // SelectedAppearanceTemplate 변경 시 적용/삭제 커맨드 활성 상태를 맞춘다([ObservableProperty] 부분 훅).
    partial void OnActiveLyricsVerticalAlignmentChanged(LyricsVerticalAlignment value)
    {
        OnPropertyChanged(nameof(SelectedItemVerticalAlignment));
        OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsTop));
        OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsCenter));
        OnPropertyChanged(nameof(SelectedItemVerticalAlignmentIsBottom));
    }

    partial void OnSelectedAppearanceTemplateChanged(string? value)
    {
        ApplyAppearanceTemplateCommand.NotifyCanExecuteChanged();
        DeleteAppearanceTemplateCommand.NotifyCanExecuteChanged();
    }

    // 현재 출력 모양 전체를 이름으로 저장. 이름이 비면 무시. 저장 후 목록 갱신·선택.
    private async Task SaveAppearanceTemplateAsync()
    {
        var name = NewAppearanceTemplateName?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            StatusText = UiText.Get("MainViewModel", "EnterTemplateName");
            return;
        }

        // 같은 이름이면 덮어쓰기(File.Move overwrite) — 사용자가 실수로 프리셋을 잃지 않도록 상태바에 명시.
        var overwrote = AppearanceTemplateNames.Contains(name);
        try
        {
            await _appearanceTemplates.SaveAsync(name, LyricsAppearanceTemplate.Capture(SettingsWithoutShowKeys())).ConfigureAwait(true);
            RefreshAppearanceTemplateNames();
            SelectedAppearanceTemplate = name;
            NewAppearanceTemplateName = "";
            StatusText = overwrote ? UiText.Format("MainViewModel", "AppearanceTemplateOverwritten", name) : UiText.Format("MainViewModel", "AppearanceTemplateSaved", name);
        }
        catch (ArgumentException)
        {
            StatusText = UiText.Get("MainViewModel", "TemplateNameInvalid");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = UiText.Format("MainViewModel", "TemplateSaveFailed", ex.Message);
        }
    }

    // 선택된 템플릿을 불러와 출력 모양 설정에 되적용(설정→출력 VM 라이브 반영). 인스펙터 활성 상태도 동기화.
    private async Task ApplyAppearanceTemplateAsync()
    {
        var name = SelectedAppearanceTemplate?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        try
        {
            var template = await _appearanceTemplates.LoadAsync(name).ConfigureAwait(true);
            if (template is null)
            {
                StatusText = UiText.Format("MainViewModel", "TemplateNotFound", name);
                RefreshAppearanceTemplateNames();
                return;
            }

            RestoreShowKeySettings(); // (as in ResetOutputAppearance)
            var draft = (_settings as SettingsService)?.BeginEdit();
            template.ApplyTo(draft ?? _settings);
            draft?.CommitEdit();
            RefreshActiveAppearance(); // 인스펙터 표시(색·정렬·크기·효과 등) 동기화
            StatusText = UiText.Format("MainViewModel", "AppearanceTemplateApplied", name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = UiText.Format("MainViewModel", "TemplateApplyFailed", ex.Message);
        }
    }

    // 출력 모양을 모두 기본값으로 되돌린다(레거시 FrmMain Default Layout). 버튼이 "전체"를 약속하므로 진짜 전체를 리셋한다.
    // ① 모양 템플릿이 다루는 30개 키(색·정렬·폰트·효과·여백·패널 색/크기/제목·그라데이션·헤딩·영역 간격)는 Defaults 템플릿으로,
    // ② 템플릿에 없는 나머지 출력 모양 키(전환·배경 모드/이미지·영역 표시·강조 후렴만·인터레이스·패널 투명·Display Panel 토글)는
    //    여기서 각 SettingKey.DefaultValue 로 직접 리셋한다. 출력 VM 이 SettingsChanged 로 라이브 즉시 반영.
    private void ResetOutputAppearance()
    {
        RestoreShowKeySettings(); // (a key's value for the running show ends here: no later end of the show undoes the reset)
        var draft = (_settings as SettingsService)?.BeginEdit(); // one change of all keys: the file and the output follow once
        ISettingsService target = draft ?? _settings;
        // ① 템플릿 커버 키.
        LyricsAppearanceTemplate.Defaults.ApplyTo(target);

        // ② 템플릿 밖 출력 모양 키 — "기본값으로 복원"이 전체를 뜻하도록 함께 리셋(인스펙터 같은 패널의 전환·배경·영역표시 등).
        // The names before the kinds: a stored name wins over a stored kind (a124).
        target.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, AxicultusSettingKeys.LyricsMonitorItemTransitionName.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorTransitionKind, AxicultusSettingKeys.LyricsMonitorTransitionKind.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, AxicultusSettingKeys.LyricsMonitorSlideTransitionName.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionKind, AxicultusSettingKeys.LyricsMonitorSlideTransitionKind.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, AxicultusSettingKeys.LyricsMonitorTransitionDurationMs.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorBackgroundMode, AxicultusSettingKeys.LyricsMonitorBackgroundMode.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, AxicultusSettingKeys.LyricsMonitorBackgroundImagePath.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorRegionDisplay, AxicultusSettingKeys.LyricsMonitorRegionDisplay.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorEmphasisChorusOnly, AxicultusSettingKeys.LyricsMonitorEmphasisChorusOnly.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorCapoZero, false);
        target.Set(AxicultusSettingKeys.LyricsMonitorInterlace, AxicultusSettingKeys.LyricsMonitorInterlace.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, AxicultusSettingKeys.LyricsMonitorShowDisplayPanel.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorPanelTransparent, AxicultusSettingKeys.LyricsMonitorPanelTransparent.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorPanelTextColorFollowRegion1, AxicultusSettingKeys.LyricsMonitorPanelTextColorFollowRegion1.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorPanelTextColorArgb, AxicultusSettingKeys.LyricsMonitorPanelTextColorArgb.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorPanelBold, AxicultusSettingKeys.LyricsMonitorPanelBold.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorPanelItalic, AxicultusSettingKeys.LyricsMonitorPanelItalic.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorPanelUnderline, AxicultusSettingKeys.LyricsMonitorPanelUnderline.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorPanelShadow, AxicultusSettingKeys.LyricsMonitorPanelShadow.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorPanelOutline, AxicultusSettingKeys.LyricsMonitorPanelOutline.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorShowItemNumber, AxicultusSettingKeys.LyricsMonitorShowItemNumber.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorShowCopyright, AxicultusSettingKeys.LyricsMonitorShowCopyright.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorShowNextItem, AxicultusSettingKeys.LyricsMonitorShowNextItem.DefaultValue);
        // 전역 출력 글꼴명도 함께 기본(테마 상속)으로 — "전체" 복원이 글꼴까지 포함하도록.
        target.Set(AxicultusSettingKeys.LyricsMonitorFontFamily, AxicultusSettingKeys.LyricsMonitorFontFamily.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorFontFamily2, AxicultusSettingKeys.LyricsMonitorFontFamily2.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorTextColor2Argb, AxicultusSettingKeys.LyricsMonitorTextColor2Argb.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorRegion2Alignment, AxicultusSettingKeys.LyricsMonitorRegion2Alignment.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorRegion2Bold, AxicultusSettingKeys.LyricsMonitorRegion2Bold.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorRegion2Italic, AxicultusSettingKeys.LyricsMonitorRegion2Italic.DefaultValue);
        target.Set(AxicultusSettingKeys.LyricsMonitorRegion2Underline, AxicultusSettingKeys.LyricsMonitorRegion2Underline.DefaultValue);
        draft?.CommitEdit();

        RefreshActiveAppearance(); // 인스펙터 표시(색·정렬·크기·효과·전환·배경·영역표시·글꼴 등) 동기화
        StatusText = UiText.Get("MainViewModel", "AppearanceDefaultsRestored");
    }

    private void DeleteAppearanceTemplate()
    {
        var name = SelectedAppearanceTemplate?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        try
        {
            _appearanceTemplates.Delete(name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = ex.Message;
            return;
        }

        RefreshAppearanceTemplateNames();
        SelectedAppearanceTemplate = null;
        StatusText = UiText.Format("MainViewModel", "AppearanceTemplateDeleted", name);
    }

    private void RefreshAppearanceTemplateNames()
    {
        var selected = SelectedAppearanceTemplate;
        AppearanceTemplateNames.Clear();
        foreach (var n in _appearanceTemplates.ListNames())
        {
            AppearanceTemplateNames.Add(n);
        }

        // 선택이 여전히 유효하면 유지(목록 새로고침으로 선택이 풀리지 않도록).
        if (selected is not null && AppearanceTemplateNames.Contains(selected))
        {
            SelectedAppearanceTemplate = selected;
        }
    }

    // 인-셸 세분 색 직접 지정(hex) — 프리셋 너머 임의 색을 글자색/배경색에 적용(§7.3-A).
    // 배경은 솔리드로 적용(끝색=시작색, 그라데이션 해제). 잘못된 hex 는 무시하고 상태바로 안내.
    private void ApplyColorHex(string? hex, bool isBackground)
    {
        if (!TryParseHexColor(hex, out var argb))
        {
            StatusText = UiText.Format("MainViewModel", "ColorFormatInvalid", "#1A2B3C");
            return;
        }

        if (isBackground)
        {
            _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, argb);
            _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColor2Argb, argb);
            _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
            StatusText = UiText.Format("MainViewModel", "BackColor", FormatColorHex(argb));
        }
        else
        {
            _settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, argb);
            StatusText = UiText.Format("MainViewModel", "TextColor", FormatColorHex(argb));
        }

        RefreshActiveAppearance();
    }

    // "#RRGGBB"/"RRGGBB" → 불투명(알파 FF) ARGB 정수. 실패 시 false.
    // 인스펙터 표시는 RGB(6자리) 기준이고 모든 색을 불투명으로 다루므로, 표시·입력 대칭을 위해
    // 8자리(알파 포함)는 일부러 받지 않는다(반투명이 저장되는데 표시는 6자리로 잘리는 비대칭 방지).
    // Display Panel 밴드 색 적용(FrmMain Def_PanelColour) — 사용자는 RGB(색조)만 고르고,
    // 밴드 뒤 가사가 비치도록 반투명 알파(0x66)는 항상 유지한다. 설정→출력 VM 라이브 반영.
    private void ApplyPanelColorHex(string? hex)
    {
        if (!TryParseHexColor(hex, out var rgbArgb))
        {
            StatusText = UiText.Format("MainViewModel", "ColorFormatInvalid", "#1A2B3C");
            return;
        }

        // TryParseHexColor 는 불투명(0xFF) 알파를 주므로, RGB 만 떼어 반투명(0x66) 알파와 다시 합친다.
        var panelArgb = unchecked((int)(0x66000000u | ((uint)rgbArgb & 0x00FFFFFFu)));
        _settings.Set(AxicultusSettingKeys.LyricsMonitorPanelColorArgb, panelArgb);
        StatusText = UiText.Format("MainViewModel", "PanelColor", FormatColorHex(rgbArgb));
        RefreshActiveAppearance();
    }

    private void ApplyPanelTextColorHex(string? hex)
    {
        if (!TryParseHexColor(hex, out var argb))
        {
            StatusText = UiText.Format("MainViewModel", "ColorFormatInvalid", "#1A2B3C");
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorPanelTextColorArgb, argb);
        StatusText = UiText.Format("MainViewModel", "PanelTextColor", FormatColorHex(argb));
        RefreshActiveAppearance();
    }

    private static bool TryParseHexColor(string? hex, out int argb)
    {
        argb = 0;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        var s = hex.Trim().TrimStart('#');
        if (s.Length != 6)
        {
            return false;
        }

        if (!uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var rgb))
        {
            return false;
        }

        // 항상 불투명(알파 FF) — 설정 기본값(-16777216=0xFF000000 등)과 동일한 표현.
        argb = unchecked((int)(0xFF000000u | rgb));
        return true;
    }

    // ARGB 정수 → "#RRGGBB"(알파 생략 — 인스펙터 표시는 RGB 만).
    private static string FormatColorHex(int argb)
    {
        var v = unchecked((uint)argb);
        return $"#{(v >> 16) & 0xFF:X2}{(v >> 8) & 0xFF:X2}{v & 0xFF:X2}";
    }

    // 인-셸 가사 폰트 효과 토글(굵게/기울임/그림자) — 현재 값을 반전해 저장(출력 VM 라이브 반영).
    // Active* 동기화는 RefreshActiveAppearance(SettingsChanged 경유)가 담당하므로 여기선 설정만 뒤집는다.
    private void ToggleLyricsEffect(SettingKey<bool> key, bool current)
    {
        var next = !current;
        _settings.Set(key, next);
        // 효과별 한글 라벨 — 새 효과를 이 헬퍼로 추가하면 여기에 명시 분기를 더한다(암묵적 fallback 방지).
        var label = key.Id == AxicultusSettingKeys.LyricsMonitorBold.Id ? UiText.Get("MainViewModel", "EffectBold")
            : key.Id == AxicultusSettingKeys.LyricsMonitorItalic.Id ? UiText.Get("MainViewModel", "EffectItalic")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShadow.Id ? UiText.Get("MainViewModel", "EffectShadow")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowNotations.Id ? UiText.Get("MainViewModel", "EffectShowChords")
            : key.Id == AxicultusSettingKeys.LyricsMonitorUnderline.Id ? UiText.Get("MainViewModel", "EffectUnderline")
            : key.Id == AxicultusSettingKeys.LyricsMonitorEmphasisChorusOnly.Id ? UiText.Get("MainViewModel", "EffectEmphasisChorusOnly")
            : key.Id == AxicultusSettingKeys.LyricsMonitorInterlace.Id ? UiText.Get("MainViewModel", "EffectInterlace")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowDisplayPanel.Id ? UiText.Get("MainViewModel", "EffectShowPanel")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowPositionIndicator.Id ? UiText.Get("MainViewModel", "EffectShowPosition")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowVerseHeading.Id ? UiText.Get("MainViewModel", "EffectVerseHeading")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowTitleHeading.Id ? UiText.Get("MainViewModel", "EffectShowTitle")
            : key.Id == AxicultusSettingKeys.LyricsMonitorOutline.Id ? UiText.Get("MainViewModel", "EffectOutline")
            : key.Id == AxicultusSettingKeys.LyricsMonitorTitleHeadingFirstScreenOnly.Id ? UiText.Get("MainViewModel", "EffectTitleFirstScreenOnly")
            : key.Id == AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowBody.Id ? UiText.Get("MainViewModel", "EffectTitleFollowMain")
            : key.Id == AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowRegion2.Id ? UiText.Get("MainViewModel", "EffectTitleFollowRegion2")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowItemNumber.Id ? UiText.Get("MainViewModel", "EffectSongNumber")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel.Id ? UiText.Get("MainViewModel", "EffectPanelTitle")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowCopyright.Id ? UiText.Get("MainViewModel", "EffectCopyright")
            : key.Id == AxicultusSettingKeys.LyricsMonitorShowNextItem.Id ? UiText.Get("MainViewModel", "EffectNextItem")
            : key.Id == AxicultusSettingKeys.LyricsMonitorPanelTransparent.Id ? UiText.Get("MainViewModel", "EffectPanelTransparent")
            : key.Id == AxicultusSettingKeys.LyricsMonitorPanelTextColorFollowRegion1.Id ? UiText.Get("MainViewModel", "EffectPanelTextFollowMain")
            : key.Id == AxicultusSettingKeys.LyricsMonitorPanelBold.Id ? UiText.Get("MainViewModel", "EffectPanelBold")
            : key.Id == AxicultusSettingKeys.LyricsMonitorPanelItalic.Id ? UiText.Get("MainViewModel", "EffectPanelItalic")
            : key.Id == AxicultusSettingKeys.LyricsMonitorPanelUnderline.Id ? UiText.Get("MainViewModel", "EffectPanelUnderline")
            : key.Id == AxicultusSettingKeys.LyricsMonitorUseFadeTransition.Id ? UiText.Get("MainViewModel", "EffectFadeTransition")
            : key.Id;
        StatusText = UiText.Format("MainViewModel", "LyricsEffectToggled", label, (next ? UiText.Get("MainViewModel", "On") : UiText.Get("MainViewModel", "Off")));
    }

    // 출력 전환(페이드) 길이 프리셋 적용(빠르게 150 / 보통 250 / 느리게 500 ms). 범위(0~2000) 클램프 후 저장.
    private void ApplyTransitionDuration(int durationMs)
    {
        var next = Math.Clamp(durationMs, 0, 2000);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, next);
        ActiveTransitionDurationMs = next;
        StatusText = UiText.Format("MainViewModel", "TransitionDuration", next);
    }

    // 출력 전환 모션 종류 적용(Fade/Slide 4방향). 저장 후 Active 동기화는 RefreshActiveAppearance 가 담당.
    private void ApplyTransitionKind(LyricsTransitionKind kind)
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, LegacyTransitionDisplayName(MapLyricsTransitionToEffect(kind)));
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionKind, kind);
        ActiveTransitionKind = kind;
        OnPropertyChanged(nameof(DefaultItemTransitionKind));
        OnPropertyChanged(nameof(DefaultItemTransitionKindInput));
        StatusText = UiText.Format("MainViewModel", "ItemTransition", TransitionKindLabel(kind));
    }

    // 전환 효과 종류 → 한글 라벨(항목 전환 메뉴·슬라이드 전환 콤보 공용).
    private static string TransitionKindLabel(LyricsTransitionKind kind) => kind switch
    {
        LyricsTransitionKind.None => LegacyTransitionLabel(TransitionEffectKind.None),
        LyricsTransitionKind.Fade => UiText.Get("MainViewModel", "TransitionFade"),
        LyricsTransitionKind.SlideFromLeft => UiText.Get("MainViewModel", "TransitionSlideFromLeft"),
        LyricsTransitionKind.SlideFromRight => UiText.Get("MainViewModel", "TransitionSlideFromRight"),
        LyricsTransitionKind.SlideFromTop => UiText.Get("MainViewModel", "TransitionSlideFromTop"),
        LyricsTransitionKind.SlideFromBottom => UiText.Get("MainViewModel", "TransitionSlideFromBottom"),
        LyricsTransitionKind.ZoomIn => UiText.Get("MainViewModel", "TransitionZoomIn"),
        LyricsTransitionKind.ZoomOut => UiText.Get("MainViewModel", "TransitionZoomOut"),
        LyricsTransitionKind.Spin => UiText.Get("MainViewModel", "TransitionSpin"),
        LyricsTransitionKind.FlipHorizontal => UiText.Get("MainViewModel", "TransitionFlipHorizontal"),
        LyricsTransitionKind.FlipVertical => UiText.Get("MainViewModel", "TransitionFlipVertical"),
        LyricsTransitionKind.RevealCircle => UiText.Get("MainViewModel", "TransitionRevealCircle"),
        LyricsTransitionKind.RevealRectangle => UiText.Get("MainViewModel", "TransitionRevealRectangle"),
        LyricsTransitionKind.WipeRight => UiText.Get("MainViewModel", "TransitionWipeRight"),
        LyricsTransitionKind.WipeLeft => UiText.Get("MainViewModel", "TransitionWipeLeft"),
        LyricsTransitionKind.WipeDown => UiText.Get("MainViewModel", "TransitionWipeDown"),
        LyricsTransitionKind.WipeUp => UiText.Get("MainViewModel", "TransitionWipeUp"),
        LyricsTransitionKind.BlindsHorizontal => UiText.Get("MainViewModel", "TransitionBlindsHorizontal"),
        LyricsTransitionKind.BlindsVertical => UiText.Get("MainViewModel", "TransitionBlindsVertical"),
        LyricsTransitionKind.Checkerboard => UiText.Get("MainViewModel", "TransitionCheckerboard"),
        LyricsTransitionKind.Diamond => UiText.Get("MainViewModel", "TransitionDiamond"),
        LyricsTransitionKind.DoorsOpen => UiText.Get("MainViewModel", "TransitionDoorsOpen"),
        LyricsTransitionKind.DoorsClose => UiText.Get("MainViewModel", "TransitionDoorsClose"),
        LyricsTransitionKind.Star => UiText.Get("MainViewModel", "TransitionStar"),
        LyricsTransitionKind.Cross => UiText.Get("MainViewModel", "TransitionCross"),
        LyricsTransitionKind.BowTie => UiText.Get("MainViewModel", "TransitionBowTie"),
        LyricsTransitionKind.Heart => UiText.Get("MainViewModel", "TransitionHeart"),
        LyricsTransitionKind.Wedge => UiText.Get("MainViewModel", "TransitionWedge"),
        LyricsTransitionKind.Spiral => UiText.Get("MainViewModel", "TransitionSpiral"),
        LyricsTransitionKind.WindMill => UiText.Get("MainViewModel", "TransitionWindMill"),
        LyricsTransitionKind.FanUp => UiText.Get("MainViewModel", "TransitionFanUp"),
        _ => kind.ToString(),
    };

    /// <summary>슬라이드/절 전환 콤보의 (라벨 → 종류) 목록(모든 전환 종류). 항목 전환 메뉴와 동일 라벨을 공유한다.</summary>
    public IReadOnlyList<KeyValuePair<string, LyricsTransitionKind>> TransitionKindOptions { get; } =
        System.Enum.GetValues<LyricsTransitionKind>()
            .OrderBy(k => k != LyricsTransitionKind.None) // first, as in the main window's lists
            .Select(k => new KeyValuePair<string, LyricsTransitionKind>(TransitionKindLabel(k), k))
            .ToArray();

    public IReadOnlyList<TransitionEffectDescriptor> LegacyTransitionOptions { get; } = LegacyTransitionDescriptors;

    public TransitionEffectKind DefaultItemTransitionKind
        => ResolveLegacyTransitionName(
            _settings.Get(AxicultusSettingKeys.LyricsMonitorItemTransitionName),
            MapLyricsTransitionToEffect(_settings.Get(AxicultusSettingKeys.LyricsMonitorTransitionKind)));

    public TransitionEffectKind DefaultSlideTransitionKind
        => ResolveLegacyTransitionName(
            _settings.Get(AxicultusSettingKeys.LyricsMonitorSlideTransitionName),
            MapLyricsTransitionToEffect(_settings.Get(AxicultusSettingKeys.LyricsMonitorSlideTransitionKind)));

    public TransitionEffectKind DefaultItemTransitionKindInput
    {
        get => DefaultItemTransitionKind;
        set => SetDefaultItemTransition(value);
    }

    public TransitionEffectKind DefaultSlideTransitionKindInput
    {
        get => DefaultSlideTransitionKind;
        set => SetDefaultSlideTransition(value);
    }

    public TransitionEffectKind SelectedItemTransitionKind
        => ResolveLegacyTransitionName(
            SongFormatData.Parse(PreviewItem?.FormatData)?.ItemTransitionName,
            DefaultItemTransitionKind);

    public TransitionEffectKind SelectedSlideTransitionKind
        => ResolveLegacyTransitionName(
            SongFormatData.Parse(PreviewItem?.FormatData)?.SlideTransitionName,
            DefaultSlideTransitionKind);

    public TransitionEffectKind SelectedItemTransitionKindInput
    {
        get => SelectedItemTransitionKind;
        set => SetSelectedItemTransition(value);
    }

    public TransitionEffectKind SelectedSlideTransitionKindInput
    {
        get => SelectedSlideTransitionKind;
        set => SetSelectedSlideTransition(value);
    }

    public void SetDefaultItemTransition(TransitionEffectKind kind)
    {
        kind = NormalizeLegacyTransitionKind(kind);
        var displayName = LegacyTransitionDisplayName(kind);
        var motionKind = MapTransitionEffectToLyricsKind(kind);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, displayName);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionKind, motionKind);
        ActiveTransitionKind = motionKind;
        OnPropertyChanged(nameof(DefaultItemTransitionKind));
        OnPropertyChanged(nameof(DefaultItemTransitionKindInput));
        StatusText = UiText.Format("MainViewModel", "ItemTransition", LegacyTransitionLabel(kind));
    }

    public void SetDefaultSlideTransition(TransitionEffectKind kind)
    {
        kind = NormalizeLegacyTransitionKind(kind);
        var displayName = LegacyTransitionDisplayName(kind);
        var motionKind = MapTransitionEffectToLyricsKind(kind);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, displayName);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionKind, motionKind);
        ActiveSlideTransitionKind = motionKind;
        OnPropertyChanged(nameof(DefaultSlideTransitionKind));
        OnPropertyChanged(nameof(DefaultSlideTransitionKindInput));
        OnPropertyChanged(nameof(SlideTransitionKindInput));
        StatusText = UiText.Format("MainViewModel", "SlideTransition", LegacyTransitionLabel(kind));
    }

    public void SetSelectedItemTransition(TransitionEffectKind kind)
    {
        kind = NormalizeLegacyTransitionKind(kind);
        var displayName = LegacyTransitionDisplayName(kind);
        if (ApplySelectedSongFormatChange(format => format with { ItemTransitionName = displayName }, wantsIndividual: true, out var turnedOn))
        {
            OnPropertyChanged(nameof(SelectedItemTransitionKind));
            OnPropertyChanged(nameof(SelectedItemTransitionKindInput));
            StatusText = UiText.Format("MainViewModel", "ItemTransitionIndividual", LegacyTransitionLabel(kind), (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    public void SetSelectedSlideTransition(TransitionEffectKind kind)
    {
        kind = NormalizeLegacyTransitionKind(kind);
        var displayName = LegacyTransitionDisplayName(kind);
        if (ApplySelectedSongFormatChange(format => format with { SlideTransitionName = displayName }, wantsIndividual: true, out var turnedOn))
        {
            OnPropertyChanged(nameof(SelectedSlideTransitionKind));
            OnPropertyChanged(nameof(SelectedSlideTransitionKindInput));
            StatusText = UiText.Format("MainViewModel", "SlideTransitionIndividual", LegacyTransitionLabel(kind), (turnedOn ? UiText.Get("MainViewModel", "IndividualFormatOnSuffix") : ""));
        }
    }

    private static TransitionEffectKind NormalizeLegacyTransitionKind(TransitionEffectKind kind)
        => LegacyTransitionDescriptors.Any(effect => effect.Kind == kind) ? kind : TransitionEffectKind.None;

    private static string LegacyTransitionDisplayName(TransitionEffectKind kind)
        => LegacyTransitionEffectService.GetDisplayName(NormalizeLegacyTransitionKind(kind));

    private static string LegacyTransitionLabel(TransitionEffectKind kind)
        => LegacyTransitionDescriptors.First(effect => effect.Kind == NormalizeLegacyTransitionKind(kind)).Label;

    private static TransitionEffectKind ResolveLegacyTransitionName(string? displayName, TransitionEffectKind fallback)
    {
        var normalized = displayName?.Trim();
        if (!string.IsNullOrEmpty(normalized))
        {
            var match = LegacyTransitionDescriptors.FirstOrDefault(effect =>
                string.Equals(effect.DisplayName, normalized, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match.Kind;
            }
        }

        return NormalizeLegacyTransitionKind(fallback);
    }

    internal static string TemplateTransitionName(string name, LyricsTransitionKind motion)
        => string.IsNullOrWhiteSpace(name) ? LegacyTransitionDisplayName(MapLyricsTransitionToEffect(motion)) : name;

    internal static LyricsTransitionKind TemplateTransitionMotion(string displayName)
        => MapTransitionEffectToLyricsKind(ResolveLegacyTransitionName(displayName, TransitionEffectKind.None));

    /// <summary>The motion a stored transition plays: its name decides, the stored kind only when there is no (known) name (a124).</summary>
    internal static LyricsTransitionKind StoredTransitionMotion(string? name, LyricsTransitionKind kind)
        => MapTransitionEffectToLyricsKind(ResolveLegacyTransitionName(name, MapLyricsTransitionToEffect(kind)));

    private static LyricsTransitionKind MapTransitionEffectToLyricsKind(TransitionEffectKind kind)
        => NormalizeLegacyTransitionKind(kind) switch
        {
            TransitionEffectKind.None => LyricsTransitionKind.None,
            TransitionEffectKind.BlindsHorizontal => LyricsTransitionKind.BlindsHorizontal,
            TransitionEffectKind.BlindsVertical => LyricsTransitionKind.BlindsVertical,
            TransitionEffectKind.BowTie => LyricsTransitionKind.BowTie,
            TransitionEffectKind.Checkerboard or TransitionEffectKind.Dissolve or TransitionEffectKind.Mesh or TransitionEffectKind.Mosaic
                => LyricsTransitionKind.Checkerboard,
            TransitionEffectKind.Circle or TransitionEffectKind.Oval => LyricsTransitionKind.RevealCircle,
            TransitionEffectKind.CircularWipe or TransitionEffectKind.Wedge => LyricsTransitionKind.Wedge,
            TransitionEffectKind.Cross => LyricsTransitionKind.Cross,
            TransitionEffectKind.Diamond => LyricsTransitionKind.Diamond,
            TransitionEffectKind.DoorsOpen => LyricsTransitionKind.DoorsOpen,
            TransitionEffectKind.DoorsClose => LyricsTransitionKind.DoorsClose,
            TransitionEffectKind.FanUp => LyricsTransitionKind.FanUp,
            TransitionEffectKind.FlipHorizontal => LyricsTransitionKind.FlipHorizontal,
            TransitionEffectKind.FlipVertical => LyricsTransitionKind.FlipVertical,
            TransitionEffectKind.Heart => LyricsTransitionKind.Heart,
            TransitionEffectKind.InTop or TransitionEffectKind.InTopLeft or TransitionEffectKind.InTopRight or TransitionEffectKind.OutTop or TransitionEffectKind.OutTopLeft or TransitionEffectKind.OutTopRight
                => LyricsTransitionKind.SlideFromTop,
            TransitionEffectKind.InLeft or TransitionEffectKind.OutLeft => LyricsTransitionKind.SlideFromLeft,
            TransitionEffectKind.InRight or TransitionEffectKind.OutRight => LyricsTransitionKind.SlideFromRight,
            TransitionEffectKind.InBottom or TransitionEffectKind.InBottomLeft or TransitionEffectKind.InBottomRight or TransitionEffectKind.OutBottom or TransitionEffectKind.OutBottomLeft or TransitionEffectKind.OutBottomRight
                => LyricsTransitionKind.SlideFromBottom,
            TransitionEffectKind.RandomBars => LyricsTransitionKind.BlindsHorizontal,
            TransitionEffectKind.Rectangle or TransitionEffectKind.RectangleIn => LyricsTransitionKind.RevealRectangle,
            TransitionEffectKind.RevealTopDown or TransitionEffectKind.Descend or TransitionEffectKind.StretchVertical => LyricsTransitionKind.WipeDown,
            TransitionEffectKind.RevealLeftRight or TransitionEffectKind.StretchHorizontal => LyricsTransitionKind.WipeRight,
            TransitionEffectKind.RevealRightLeft => LyricsTransitionKind.WipeLeft,
            TransitionEffectKind.RevealDownUp or TransitionEffectKind.Ascend or TransitionEffectKind.Scroll => LyricsTransitionKind.WipeUp,
            TransitionEffectKind.Spin => LyricsTransitionKind.Spin,
            TransitionEffectKind.Spiral => LyricsTransitionKind.Spiral,
            TransitionEffectKind.Star => LyricsTransitionKind.Star,
            TransitionEffectKind.WindMill => LyricsTransitionKind.WindMill,
            TransitionEffectKind.ZoomAway or TransitionEffectKind.ZoomOut or TransitionEffectKind.Away => LyricsTransitionKind.ZoomOut,
            TransitionEffectKind.ZoomIn or TransitionEffectKind.GentleZoom => LyricsTransitionKind.ZoomIn,
            _ => LyricsTransitionKind.Fade,
        };

    private static TransitionEffectKind MapLyricsTransitionToEffect(LyricsTransitionKind kind)
        => kind switch
        {
            LyricsTransitionKind.None => TransitionEffectKind.None,
            LyricsTransitionKind.SlideFromLeft => TransitionEffectKind.InLeft,
            LyricsTransitionKind.SlideFromRight => TransitionEffectKind.InRight,
            LyricsTransitionKind.SlideFromTop => TransitionEffectKind.InTop,
            LyricsTransitionKind.SlideFromBottom => TransitionEffectKind.InBottom,
            LyricsTransitionKind.ZoomIn => TransitionEffectKind.ZoomIn,
            LyricsTransitionKind.ZoomOut => TransitionEffectKind.ZoomOut,
            LyricsTransitionKind.Spin => TransitionEffectKind.Spin,
            LyricsTransitionKind.FlipHorizontal => TransitionEffectKind.FlipHorizontal,
            LyricsTransitionKind.FlipVertical => TransitionEffectKind.FlipVertical,
            LyricsTransitionKind.RevealCircle => TransitionEffectKind.Circle,
            LyricsTransitionKind.RevealRectangle => TransitionEffectKind.Rectangle,
            LyricsTransitionKind.WipeRight => TransitionEffectKind.RevealLeftRight,
            LyricsTransitionKind.WipeLeft => TransitionEffectKind.RevealRightLeft,
            LyricsTransitionKind.WipeDown => TransitionEffectKind.RevealTopDown,
            LyricsTransitionKind.WipeUp => TransitionEffectKind.RevealDownUp,
            LyricsTransitionKind.BlindsHorizontal => TransitionEffectKind.BlindsHorizontal,
            LyricsTransitionKind.BlindsVertical => TransitionEffectKind.BlindsVertical,
            LyricsTransitionKind.Checkerboard => TransitionEffectKind.Checkerboard,
            LyricsTransitionKind.Diamond => TransitionEffectKind.Diamond,
            LyricsTransitionKind.DoorsOpen => TransitionEffectKind.DoorsOpen,
            LyricsTransitionKind.DoorsClose => TransitionEffectKind.DoorsClose,
            LyricsTransitionKind.Star => TransitionEffectKind.Star,
            LyricsTransitionKind.Cross => TransitionEffectKind.Cross,
            LyricsTransitionKind.BowTie => TransitionEffectKind.BowTie,
            LyricsTransitionKind.Heart => TransitionEffectKind.Heart,
            LyricsTransitionKind.Wedge => TransitionEffectKind.Wedge,
            LyricsTransitionKind.Spiral => TransitionEffectKind.Spiral,
            LyricsTransitionKind.WindMill => TransitionEffectKind.WindMill,
            LyricsTransitionKind.FanUp => TransitionEffectKind.FanUp,
            _ => TransitionEffectKind.Fade,
        };

    /// <summary>슬라이드/절 전환 종류 선택(콤보 양방향 바인딩). 같은 항목 안 절·슬라이드 이동 때 쓰는 전환. 바뀌면 설정 저장.</summary>
    public LyricsTransitionKind SlideTransitionKindInput
    {
        get => ActiveSlideTransitionKind;
        set
        {
            if (value == ActiveSlideTransitionKind)
            {
                return;
            }

            _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, LegacyTransitionDisplayName(MapLyricsTransitionToEffect(value)));
            _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionKind, value);
            ActiveSlideTransitionKind = value;
            OnPropertyChanged(nameof(DefaultSlideTransitionKind));
            OnPropertyChanged(nameof(DefaultSlideTransitionKindInput));
            StatusText = UiText.Format("MainViewModel", "SlideTransition", TransitionKindLabel(value));
        }
    }

    // 슬라이드 전환 종류가 다른 경로로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveTransitionKindChanged(LyricsTransitionKind value)
    {
        OnPropertyChanged(nameof(DefaultItemTransitionKind));
        OnPropertyChanged(nameof(DefaultItemTransitionKindInput));
    }

    partial void OnActiveSlideTransitionKindChanged(LyricsTransitionKind value)
    {
        OnPropertyChanged(nameof(SlideTransitionKindInput));
        OnPropertyChanged(nameof(DefaultSlideTransitionKind));
        OnPropertyChanged(nameof(DefaultSlideTransitionKindInput));
    }

    // 공지 화면 송출(FrmInfoScreen — 자유 텍스트 안내). InfoScreen 창에서 입력한 텍스트를
    // 즉시 회중 출력에 본문으로 송출한다. 출력 창이 열려 있을 때만 동작(닫혀 있으면 false 반환).
    // 공지는 큐 항목이 아니라 일시 라이브 항목이다. _liveItemId 를 센티넬(NoticeLiveId)로 둬
    // 슬라이드/절 이동 가드(== 선택 항목 ID)가 자연히 false 가 되도록 한다 — null 로 두면 슬라이드 이동
    // 가드의 "라이브 미시작" 와일드카드(_liveItemId is null)에 걸려 의미 없는 이동 버튼이 켜진다.
    // 공지 FormatData 조립(순수 함수) — 글자 크기(47=pt)·가로 정렬(31=1왼/2가운데/3오른쪽)·글자색(29=ARGB int)을
    // 레거시 FormatData 로 싣는다. 모두 미지정이면 null(출력 기본 사용). 곡별 FormatData 오버라이드 파이프라인을 그대로
    // 재사용하므로 공지에도 같은 크기·정렬·색 렌더가 적용된다.
    internal static string? BuildNoticeFormatData(NoticeOptions options)
    {
        var sb = new System.Text.StringBuilder();
        // Keep second-language settings, transitions and future format keys when editing an existing .esi.
        int otherEffectBits = 0;
        bool changedMedia = !string.Equals(SongFormatData.Parse(options.LegacyFormatData)?.MediaPath ?? "",
            options.MediaPath ?? "", StringComparison.Ordinal);
        foreach (var field in (options.LegacyFormatData ?? "").Split('>', StringSplitOptions.RemoveEmptyEntries))
        {
            int assignment = field.IndexOf('=');
            if (assignment > 0 && int.TryParse(field.AsSpan(0, assignment), out int key))
            {
                if (key == 41 && int.TryParse(field.AsSpan(assignment + 1), out int bits)) otherEffectBits = bits & ~7;
                if (key is 26 or 29 or 31 or 41 or 43 or 47 || (changedMedia && key is (50 or 51))) continue;
            }
            sb.Append(field).Append('>');
        }
        if (options.FontSizePt > 0)
        {
            sb.Append($"47={options.FontSizePt}>");
        }

        if (options.Alignment is 1 or 2 or 3)
        {
            sb.Append($"31={options.Alignment}>");
        }

        if (options.ColorArgb != 0)
        {
            sb.Append($"29={options.ColorArgb}>");
        }

        if (options.BackgroundColorArgb != 0)
        {
            // 코드 26 = 영역1 배경색(곡 배경과 동일 파이프라인) → 출력이 라이브에서 OverrideBackgroundColorArgb 로 적용.
            sb.Append($"26={options.BackgroundColorArgb}>");
        }

        // 코드 41 = 강조 비트밭(곡 강조와 동일 파이프라인) — 비트0=굵게, 비트1=기울임, 비트2=밑줄.
        // 출력이 라이브에서 OverrideBold1/Italic1/Underline1 로 적용한다(영역1=공지 본문).
        // 주의: 출력의 "강조 후렴만" 설정이 켜져 있으면 공지(=후렴 아님)에서는 강조가 억제된다(기본은 꺼짐이라 그대로 보인다).
        var effectBits = otherEffectBits | (options.Bold ? 1 : 0) | (options.Italic ? 2 : 0) | (options.Underline ? 4 : 0);
        if (effectBits != 0)
        {
            sb.Append($"41={effectBits}>");
        }

        // 코드 43 = 영역1 글꼴명(곡 글꼴과 동일 파이프라인) → 출력이 라이브에서 OverrideFontName 으로 적용(영역1=공지 본문).
        // 구분자 제거·다듬기는 곡 글꼴과 같은 공통 규약(SanitizeFontName). 비면 생략(전역 글꼴 추종).
        var fontName = SongFormatData.SanitizeFontName(options.FontName);
        if (fontName.Length > 0)
        {
            sb.Append($"43={fontName}>");
        }

        if (changedMedia && !string.IsNullOrWhiteSpace(options.MediaPath))
            sb.Append("50=2>51=").Append(options.MediaPath).Append('>');

        return sb.Length == 0 ? null : sb.ToString();
    }

    private bool CanSendLiveMessage()
        => _output.Current.IsOpen
            && _session.Current.State != LiveState.Off
            && !string.IsNullOrWhiteSpace(OutputLiveMessage);

    private bool CanClearLiveMessage() => _output.Current.IsOpen || !string.IsNullOrWhiteSpace(OutputLiveMessage);

    private void SendLiveMessage()
    {
        if (RefuseOutsideSend()) return;
        var message = OutputLiveMessage.Trim();
        _session.SetLyricsAlertMessage(message);
        OutputLiveMessage = message;
        StatusText = UiText.Get("MainViewModel", "LiveMessageShown");
        NotifyCommandStates();
    }

    private void ClearLiveMessage()
    {
        if (_output.Current.IsOpen)
        {
            _session.SetLyricsAlertMessage(string.Empty);
        }

        OutputLiveMessage = string.Empty;
        NotifyCommandStates();
    }

    private bool CanToggleOutputReferenceAlert()
        => _output.Current.IsOpen && _session.Current.State == LiveState.Active;

    private void ToggleOutputReferenceAlert()
    {
        var show = !_session.Current.IsReferenceAlertVisible;
        var alertText = show ? ResolveReferenceAlertText(_session.Current) : string.Empty;
        if (show && string.IsNullOrWhiteSpace(alertText))
        {
            CancelReferenceAlertAutoHide();
            _session.SetReferenceAlert(visible: false, string.Empty);
            StatusText = UiText.Get("MainViewModel", "NoVerseAlert");
            NotifyCommandStates();
            return;
        }

        _session.SetReferenceAlert(show, alertText);
        if (show)
        {
            ScheduleReferenceAlertAutoHide();
        }
        else
        {
            CancelReferenceAlertAutoHide();
        }

        StatusText = show ? UiText.Get("MainViewModel", "VerseAlertShown") : UiText.Get("MainViewModel", "VerseAlertHidden");
        NotifyCommandStates();
    }

    private void ScheduleReferenceAlertAutoHide()
    {
        CancelReferenceAlertAutoHide();

        var generation = ++_referenceAlertHideGeneration;
        var seconds = NormalizeReferenceAlertDurationSeconds(
            _settings.Get(AxicultusSettingKeys.ReferenceAlertDurationSeconds));
        _referenceAlertHideDelay = _referenceAlertDelayScheduler(
            TimeSpan.FromSeconds(seconds),
            () => HideReferenceAlertIfCurrent(generation));
    }

    private void HideReferenceAlertIfCurrent(int generation)
    {
        if (generation != _referenceAlertHideGeneration)
        {
            return;
        }

        CancelReferenceAlertAutoHide();
        if (_session.Current is not { State: LiveState.Active, IsReferenceAlertVisible: true })
        {
            return;
        }

        _session.SetReferenceAlert(visible: false, string.Empty);
        StatusText = UiText.Get("MainViewModel", "VerseAlertHidden");
        NotifyCommandStates();
    }

    private void CancelReferenceAlertAutoHide()
    {
        _referenceAlertHideGeneration++;
        _referenceAlertHideDelay?.Dispose();
        _referenceAlertHideDelay = null;
    }

    private static DispatcherTimerHandle ScheduleReferenceAlertHideWithDispatcher(TimeSpan delay, Action callback)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            callback();
        };
        timer.Start();
        return new DispatcherTimerHandle(timer);
    }

    private sealed class DispatcherTimerHandle(DispatcherTimer timer) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            timer.Stop();
        }
    }

    private string ResolveReferenceAlertText(LiveSessionSnapshot snapshot)
    {
        var referenceText = NormalizeReferenceAlertSource(_settings.Get(AxicultusSettingKeys.ReferenceAlertSource)) switch
        {
            0 => string.Empty,
            2 when snapshot.CurrentItemNumber > 0 => snapshot.CurrentItemNumber.ToString(CultureInfo.InvariantCulture),
            3 => snapshot.CurrentItemBookReference,
            4 => snapshot.CurrentItemUserReference,
            _ => ResolveReferenceAlertFallbackText(snapshot),
        };

        return ApplyReferenceAlertPickFilter(referenceText);
    }

    private static int NormalizeReferenceAlertSource(int value)
        => value is >= 0 and <= 4 ? value : AxicultusSettingKeys.ReferenceAlertSource.DefaultValue;

    private static int NormalizeReferenceAlertDurationSeconds(int value)
        => value is >= 1 and <= 999 ? value : AxicultusSettingKeys.ReferenceAlertDurationSeconds.DefaultValue;

    private static string ResolveReferenceAlertFallbackText(LiveSessionSnapshot snapshot)
    {
        if (!string.IsNullOrWhiteSpace(snapshot.CurrentItemTitle))
        {
            return snapshot.CurrentItemTitle;
        }

        if (!string.IsNullOrWhiteSpace(snapshot.CurrentSectionLabel))
        {
            return snapshot.CurrentSectionLabel;
        }

        return snapshot.CurrentItemPositionLabel;
    }

    private string ApplyReferenceAlertPickFilter(string text)
    {
        if (!_settings.Get(AxicultusSettingKeys.ReferenceAlertUsePick)
            || string.IsNullOrEmpty(text))
        {
            return text;
        }

        var pickName = _settings.Get(AxicultusSettingKeys.ReferenceAlertPickName);
        if (string.IsNullOrEmpty(pickName))
        {
            return text;
        }

        var pickStart = text.IndexOf(pickName, StringComparison.CurrentCulture);
        if (pickStart < 0)
        {
            return _settings.Get(AxicultusSettingKeys.ReferenceAlertBlankIfPickNotFound)
                ? string.Empty
                : text;
        }

        var valueStart = pickStart + pickName.Length;
        var substitute = _settings.Get(AxicultusSettingKeys.ReferenceAlertPickSubstitute);
        if (valueStart >= text.Length)
        {
            return substitute;
        }

        var prefix = string.IsNullOrEmpty(substitute) ? pickName : substitute;
        var separator = _settings.Get(AxicultusSettingKeys.ReferenceAlertPickSeparator);
        if (string.IsNullOrEmpty(separator))
        {
            return prefix + text[valueStart..];
        }

        var valueEnd = text.IndexOfAny(separator.ToCharArray(), valueStart);
        if (valueEnd < 0)
        {
            valueEnd = text.Length;
        }

        return prefix + text[valueStart..valueEnd];
    }

    public bool PublishNotice(string text, NoticeOptions? options = null)
    {
        options ??= new NoticeOptions();
        if (string.IsNullOrWhiteSpace(text) || RefuseDisabledOutput() || RefuseOutsideSend())
        {
            return false;
        }

        EndVideoForTheShow();
        if (!IsShowRunning && Media.IsOutputPlayerVisible) Media.Unload(); // (in a show it plays on over a notice)
        var display = EnsureLiveOutputDisplay();
        var monitorName = display.Name;
        // 글자 크기·정렬·색을 레거시 FormatData(47=pt·31=정렬·29=색)로 실어 기존 곡별 오버라이드 파이프라인을 그대로 재사용.
        // 모두 0(미지정)이면 FormatData 없음 → 출력 기본 사용. 디코더가 6~100pt·정렬 1~3·ARGB 로 검증한다.
        var formatData = BuildNoticeFormatData(options);
        var notice = new LiveQueueItem(LiveItemKinds.NoticeLiveId, UiText.Get("MainViewModel", "NoticeTitle"), LiveItemKinds.Notice)
        {
            Lyrics = text,
            FormatData = formatData,
        };
        SetLiveItemId(LiveItemKinds.NoticeLiveId);
        _outputFromOrder = false;
        OutputItem = notice;
        OutputPowerPoint.Clear();
        // 공지는 가사가 없어 조옮김과 무관하다. 라이브 조옮김 초기화는 곡 송출 진입점인 PublishSelectedItem 한 곳이
        // 책임진다(여기서 건드리지 않음) — 공지 중 조옮김을 눌러도 RepublishLiveSongForBodyChange 가 센티넬을
        // 큐에서 못 찾아 무시하므로 안전하다.
        _session.GoLive(notice, monitorName);
        StatusText = UiText.Get("MainViewModel", "NoticeShown");
        NotifyCommandStates();
        return true;
    }

    // 공지 화면 지우기 — 출력을 검은 화면(숨김)으로 돌려 공지를 내린다(InfoScreen 창의 "지우기").
    // 출력이 열려 있지 않으면 아무것도 안 한다.
    public void ClearNotice()
    {
        if (!_output.Current.IsOpen)
        {
            return;
        }

        _session.HideOutput(blackout: true);
        SetLiveItemId(null);
        StatusText = UiText.Get("MainViewModel", "NoticeHidden");
        NotifyCommandStates();
    }

    // 전역 출력 배경 이미지 설정(FrmMain Images 탭 — 배경으로 적용). 코드-비하인드의 파일 선택 결과를 받아 저장.
    // 라이브 출력 VM 이 설정 변경을 즉시 반영해 색 배경 위에 이미지를 깐다(곡별 배경 61 이 있으면 그 곡은 우선).
    internal void ApplyDefaultGalleryImage(string path)
    {
        var mode = SongFormatData.GalleryImageMode(path);
        if (mode.HasValue) ApplyBackgroundMode(mode.Value);
        SetOutputBackgroundImage(path);
    }

    public void SetOutputBackgroundImage(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, imagePath);
        ActiveOutputBackgroundImagePath = imagePath;
        StatusText = UiText.Format("MainViewModel", "OutputBackImage", System.IO.Path.GetFileName(imagePath));
    }

    public void ApplyImageBackgroundItemFirst(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return;
        }

        if (SetSelectedItemBackgroundImageCommand.CanExecute(imagePath))
        {
            SetSelectedItemBackgroundImage(imagePath);
            return;
        }

        SetOutputBackgroundImage(imagePath);
    }

    // 전역 출력 배경 이미지 해제 → 색 배경으로 복귀.
    private void ClearOutputBackgroundImage()
    {
        if (!CanClearOutputBackgroundImage)
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, string.Empty);
        ActiveOutputBackgroundImagePath = string.Empty;
        StatusText = UiText.Get("MainViewModel", "OutputBackImageCleared");
    }

    // 인-셸 가사 폰트 크기 조절(+/- 단계) — 절대값 커밋 함수에 위임(직접 수치 입력과 동일 경로).
    public void SetDefaultMedia(string? mediaPath, ItemMediaOptions? options = null)
    {
        var normalized = (mediaPath ?? string.Empty).Trim().Replace(">", string.Empty);
        var result = _settings.SetValues(new Dictionary<string, object>
        {
            [AxicultusSettingKeys.DefaultMediaPath.Id] = normalized,
            [AxicultusSettingKeys.DefaultMediaFormat.Id] = options?.ApplyTo("") ?? ""
        });
        if (result.Succeeded || result.HoldsForThisRun) // (a value the settings file did not take holds for this run, and the list takes it)
        {
            _listCarriesMedia = true;
            SaveListWithChangedFormat(byOperator: true); // (a list that carried no media default has one now)
        }
        if (!result.Succeeded) { StatusText = UiText.Get("MainViewModel", "DefaultMediaSaveFailed"); return; }
        StatusText = options is { Mode: 1 or 3 } ? UiText.Get("MainViewModel", "DefaultMediaSaved") : string.IsNullOrWhiteSpace(normalized)
            ? UiText.Get("MainViewModel", "DefaultMediaCleared")
            : UiText.Format("MainViewModel", "DefaultMedia", Path.GetFileName(normalized));
    }

    private void ClearDefaultMedia()
    {
        if (!CanClearDefaultMedia)
        {
            return;
        }

        SetDefaultMedia(string.Empty);
    }

    private void StepLyricsFontSize(int delta) => CommitLyricsFontSize(ActiveLyricsFontSize + delta);

    // 인-셸 가사 폰트 크기 절대값 커밋 — 범위로 클램프 후 설정 저장(출력 VM 라이브 반영).
    // −/+ 버튼과 직접 수치 입력(TextBox)이 모두 이 한 경로로 모인다(FrmMain NumericUpDown 직접 입력 대응).
    private void CommitLyricsFontSize(int value)
    {
        var next = Math.Clamp(value, LyricsFontSizeMin, LyricsFontSizeMax);
        if (next == ActiveLyricsFontSize)
        {
            // 범위 밖 값이 입력돼 클램프 후 같아졌으면(예: 999→120, 현재 120) 입력 박스를 클램프값으로 되돌려 표시.
            OnPropertyChanged(nameof(LyricsFontSizeInput));
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorFontSize, next);
        ActiveLyricsFontSize = next;
        StatusText = UiText.Format("MainViewModel", "LyricsSize", next);
    }

    /// <summary>가사 폰트 크기 직접 수치 입력(TextBox 양방향 바인딩). 범위 밖 값은 클램프되고 입력 박스가 자동 보정된다.</summary>
    public int LyricsFontSizeInput
    {
        get => ActiveLyricsFontSize;
        set => CommitLyricsFontSize(value);
    }

    // 폰트 크기가 다른 경로(−/+ 버튼·설정 창·프리셋)로 바뀌어도 입력 박스가 따라가도록 통지.
    partial void OnActiveLyricsFontSizeChanged(int value) => OnPropertyChanged(nameof(LyricsFontSizeInput));

    // 출력 글꼴 콤보의 추천 글꼴(자주 쓰는 한/영). 시스템 글꼴 병합 전 기본값이자, 병합 시 맨 앞 순서.
    // 추천 글꼴 목록 — 가사·공지 글꼴 콤보가 공유한다(SystemFontCatalog.DefaultFavorites 한 곳에서 정의, 중복 방지).
    private static readonly IReadOnlyList<string> CuratedFontFavorites = SystemFontCatalog.DefaultFavorites;

    /// <summary>
    /// 출력 글꼴 콤보 목록. 처음엔 추천 글꼴만 담고, 시작 시 View 가 <see cref="MergeInstalledFonts"/> 로
    /// 설치된 시스템 글꼴 전체를 합친다(추천 앞·설치 정렬 뒤). 편집 가능 콤보라 목록 밖 글꼴명도 직접 입력할 수 있다.
    /// </summary>
    public ObservableCollection<string> LyricsFontFamilyOptions { get; } = [with(CuratedFontFavorites)];

    private IReadOnlyList<string> _installedPanelFonts = ["Microsoft Sans Serif"];
    public IReadOnlyList<string> PanelFontOptions { get; private set; } = ["Microsoft Sans Serif"];

    private void RefreshPanelFontSelection()
    {
        // A template can use a localized name or a font installed on another computer.
        var current = PanelFontFamily;
        PanelFontOptions = _installedPanelFonts.Contains(current, StringComparer.Ordinal)
            ? _installedPanelFonts : [.. _installedPanelFonts, current];
        OnPropertyChanged(nameof(PanelFontOptions));
        OnPropertyChanged(nameof(PanelFontFamily));
    }

    /// <summary>
    /// 설치된 시스템 글꼴을 콤보 목록에 합친다(추천 앞·설치 글꼴 가나다/ABC 순 뒤, 대소문자 무시 중복 제거).
    /// 시작 시 1회 View 가 <c>Fonts.SystemFontFamilies</c> 이름으로 호출한다. 순수 계산은 <see cref="SystemFontCatalog"/> 가
    /// 맡고, 여기선 결과로 컬렉션 내용을 교체한다(ObservableCollection 변경을 콤보가 받아 즉시 갱신). null/빈 목록이면 추천만 유지.
    /// </summary>
    public void MergeInstalledFonts(IEnumerable<string>? installedFamilies)
    {
        _installedPanelFonts = SystemFontCatalog.BuildFontFamilyList(installedFamilies, []);
        RefreshPanelFontSelection();
        var merged = SystemFontCatalog.BuildFontFamilyList(_installedPanelFonts, CuratedFontFavorites);
        LyricsFontFamilyOptions.Clear();
        foreach (var name in merged)
        {
            LyricsFontFamilyOptions.Add(name);
        }
    }

    /// <summary>
    /// 출력 가사 전역 글꼴명 선택(콤보 양방향 바인딩). 빈 문자열/공백이면 "테마 기본 글꼴 상속"으로 저장(무회귀).
    /// 곡별 글꼴(FormatData 43)이 있으면 그 곡 동안은 곡별 글꼴이 우선한다.
    /// </summary>
    public string LyricsFontFamilyInput
    {
        get => ActiveLyricsFontFamily;
        set => CommitLyricsFontFamily(value);
    }

    // 출력 가사 전역 글꼴명 커밋 — 같은 값이면 무시, 다르면 설정 저장(출력 VM 라이브 반영). 앞뒤 공백은 다듬는다.
    private void CommitLyricsFontFamily(string? value)
    {
        var next = (value ?? string.Empty).Trim();
        if (string.Equals(next, ActiveLyricsFontFamily, StringComparison.Ordinal))
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorFontFamily, next);
        ActiveLyricsFontFamily = next;
        StatusText = next.Length == 0 ? UiText.Get("MainViewModel", "OutputFontDefault") : UiText.Format("MainViewModel", "OutputFont", next);
    }

    // 글꼴명이 다른 경로(설정 창·기본값 복원 등)로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveLyricsFontFamilyChanged(string value) => OnPropertyChanged(nameof(LyricsFontFamilyInput));

    /// <summary>
    /// 보조 영역(Region2) 전역 글꼴명 선택(콤보 양방향 바인딩). 빈 문자열/공백이면 "본문(Region1) 글꼴 추종"으로 저장(무회귀).
    /// 곡별 글꼴(FormatData 44)이 있으면 그 곡 동안은 곡별 글꼴이 우선한다.
    /// </summary>
    public string LyricsFontFamily2Input
    {
        get => ActiveLyricsFontFamily2;
        set => CommitLyricsFontFamily2(value);
    }

    // 보조 영역(Region2) 전역 글꼴명 커밋 — 같은 값이면 무시, 다르면 설정 저장(출력 VM 라이브 반영). 앞뒤 공백은 다듬는다.
    private void CommitLyricsFontFamily2(string? value)
    {
        var next = (value ?? string.Empty).Trim();
        if (string.Equals(next, ActiveLyricsFontFamily2, StringComparison.Ordinal))
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorFontFamily2, next);
        ActiveLyricsFontFamily2 = next;
        StatusText = next.Length == 0 ? UiText.Get("MainViewModel", "Region2FontSameShort") : UiText.Format("MainViewModel", "Region2FontShort", next);
    }

    // 보조영역 글꼴명이 다른 경로로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveLyricsFontFamily2Changed(string value) => OnPropertyChanged(nameof(LyricsFontFamily2Input));

    /// <summary>보조 영역(Region2) 글자색 콤보의 (라벨 → ARGB) 프리셋. 0=본문 색 추종, 그 외는 불투명(0xFF..) 색.</summary>
    public IReadOnlyList<KeyValuePair<string, int>> LyricsTextColor2Presets { get; } =
    [
        new(UiText.Get("MainViewModel", "SameAsMain"), 0),
        new(UiText.Get("MainViewModel", "ColorWhite"), unchecked((int)0xFFFFFFFF)),
        new(UiText.Get("MainViewModel", "ColorYellow"), unchecked((int)0xFFFFE066)),
        new(UiText.Get("MainViewModel", "ColorSkyBlue"), unchecked((int)0xFF66CCFF)),
        new(UiText.Get("MainViewModel", "ColorLightGreen"), unchecked((int)0xFF99E066)),
        new(UiText.Get("MainViewModel", "ColorLightGray"), unchecked((int)0xFFCCCCCC)),
    ];

    /// <summary>보조 영역(Region2) 전역 글자색 선택(콤보 양방향 바인딩). 0=본문(Region1) 색 추종. 바뀌면 설정 저장(라이브 반영).</summary>
    public int LyricsTextColor2Input
    {
        get => ActiveLyricsTextColor2Argb;
        set
        {
            if (value == ActiveLyricsTextColor2Argb)
            {
                return;
            }

            _settings.Set(AxicultusSettingKeys.LyricsMonitorTextColor2Argb, value);
            ActiveLyricsTextColor2Argb = value;
            StatusText = value == 0 ? UiText.Get("MainViewModel", "Region2TextColorSameShort") : UiText.Format("MainViewModel", "Region2TextColorShort", FormatColorHex(value));
        }
    }

    // 보조영역 글자색이 다른 경로로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveLyricsTextColor2ArgbChanged(int value) => OnPropertyChanged(nameof(LyricsTextColor2Input));

    /// <summary>보조 영역(Region2) 가로 정렬 콤보의 (라벨 → 모드) 프리셋. FollowRegion1=본문 정렬 추종.</summary>
    public IReadOnlyList<KeyValuePair<string, LyricsRegion2Alignment>> LyricsRegion2AlignmentPresets { get; } =
    [
        new(UiText.Get("MainViewModel", "SameAsMain"), LyricsRegion2Alignment.FollowRegion1),
        new(UiText.Get("MainViewModel", "AlignLeft"), LyricsRegion2Alignment.Left),
        new(UiText.Get("MainViewModel", "AlignCenter"), LyricsRegion2Alignment.Center),
        new(UiText.Get("MainViewModel", "AlignRight"), LyricsRegion2Alignment.Right),
    ];

    /// <summary>보조 영역(Region2) 전역 가로 정렬 선택(콤보 양방향 바인딩). FollowRegion1=본문 정렬 추종. 바뀌면 설정 저장(라이브 반영).</summary>
    public LyricsRegion2Alignment LyricsRegion2AlignmentInput
    {
        get => ActiveLyricsRegion2Alignment;
        set
        {
            if (value == ActiveLyricsRegion2Alignment)
            {
                return;
            }

            _settings.Set(AxicultusSettingKeys.LyricsMonitorRegion2Alignment, value);
            ActiveLyricsRegion2Alignment = value;
            StatusText = value == LyricsRegion2Alignment.FollowRegion1
                ? UiText.Get("MainViewModel", "Region2AlignmentSameShort")
                : UiText.Format("MainViewModel", "Region2AlignmentShort", value);
        }
    }

    // 보조영역 정렬이 다른 경로로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveLyricsRegion2AlignmentChanged(LyricsRegion2Alignment value) => OnPropertyChanged(nameof(LyricsRegion2AlignmentInput));

    /// <summary>보조 영역(Region2) 굵게 콤보의 (라벨 → 3-상태) 프리셋. FollowRegion1=본문 굵게 추종.</summary>
    public IReadOnlyList<KeyValuePair<string, LyricsRegion2Emphasis>> LyricsRegion2BoldPresets { get; } =
    [
        new(UiText.Get("MainViewModel", "SameAsMain"), LyricsRegion2Emphasis.FollowRegion1),
        new(UiText.Get("MainViewModel", "EmphasisBold"), LyricsRegion2Emphasis.On),
        new(UiText.Get("MainViewModel", "EmphasisRegular"), LyricsRegion2Emphasis.Off),
    ];

    /// <summary>보조 영역(Region2) 전역 굵게 선택(콤보 양방향 바인딩). FollowRegion1=본문 굵게 추종. 바뀌면 설정 저장(라이브 반영).</summary>
    public LyricsRegion2Emphasis LyricsRegion2BoldInput
    {
        get => ActiveLyricsRegion2Bold;
        set
        {
            if (value == ActiveLyricsRegion2Bold)
            {
                return;
            }

            _settings.Set(AxicultusSettingKeys.LyricsMonitorRegion2Bold, value);
            ActiveLyricsRegion2Bold = value;
            StatusText = value switch
            {
                LyricsRegion2Emphasis.On => UiText.Get("MainViewModel", "Region2BoldOn"),
                LyricsRegion2Emphasis.Off => UiText.Get("MainViewModel", "Region2BoldOff"),
                _ => UiText.Get("MainViewModel", "Region2BoldSame"),
            };
        }
    }

    // 보조영역 굵게가 다른 경로로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveLyricsRegion2BoldChanged(LyricsRegion2Emphasis value) => OnPropertyChanged(nameof(LyricsRegion2BoldInput));

    /// <summary>보조 영역(Region2) 기울임 콤보의 (라벨 → 3-상태) 프리셋. FollowRegion1=본문 기울임 추종.</summary>
    public IReadOnlyList<KeyValuePair<string, LyricsRegion2Emphasis>> LyricsRegion2ItalicPresets { get; } =
    [
        new(UiText.Get("MainViewModel", "SameAsMain"), LyricsRegion2Emphasis.FollowRegion1),
        new(UiText.Get("MainViewModel", "EmphasisItalic"), LyricsRegion2Emphasis.On),
        new(UiText.Get("MainViewModel", "EmphasisUpright"), LyricsRegion2Emphasis.Off),
    ];

    /// <summary>보조 영역(Region2) 전역 기울임 선택(콤보 양방향 바인딩). FollowRegion1=본문 기울임 추종. 바뀌면 설정 저장(라이브 반영).</summary>
    public LyricsRegion2Emphasis LyricsRegion2ItalicInput
    {
        get => ActiveLyricsRegion2Italic;
        set
        {
            if (value == ActiveLyricsRegion2Italic)
            {
                return;
            }

            _settings.Set(AxicultusSettingKeys.LyricsMonitorRegion2Italic, value);
            ActiveLyricsRegion2Italic = value;
            StatusText = value switch
            {
                LyricsRegion2Emphasis.On => UiText.Get("MainViewModel", "Region2ItalicOn"),
                LyricsRegion2Emphasis.Off => UiText.Get("MainViewModel", "Region2ItalicOff"),
                _ => UiText.Get("MainViewModel", "Region2ItalicSame"),
            };
        }
    }

    // 보조영역 기울임이 다른 경로로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveLyricsRegion2ItalicChanged(LyricsRegion2Emphasis value) => OnPropertyChanged(nameof(LyricsRegion2ItalicInput));

    /// <summary>보조 영역(Region2) 밑줄 콤보의 (라벨 → 3-상태) 프리셋. FollowRegion1=본문 밑줄 추종.</summary>
    public IReadOnlyList<KeyValuePair<string, LyricsRegion2Emphasis>> LyricsRegion2UnderlinePresets { get; } =
    [
        new(UiText.Get("MainViewModel", "SameAsMain"), LyricsRegion2Emphasis.FollowRegion1),
        new(UiText.Get("MainViewModel", "EmphasisUnderline"), LyricsRegion2Emphasis.On),
        new(UiText.Get("MainViewModel", "EmphasisNone"), LyricsRegion2Emphasis.Off),
    ];

    /// <summary>보조 영역(Region2) 전역 밑줄 선택(콤보 양방향 바인딩). FollowRegion1=본문 밑줄 추종. 바뀌면 설정 저장(라이브 반영).</summary>
    public LyricsRegion2Emphasis LyricsRegion2UnderlineInput
    {
        get => ActiveLyricsRegion2Underline;
        set
        {
            if (value == ActiveLyricsRegion2Underline)
            {
                return;
            }

            _settings.Set(AxicultusSettingKeys.LyricsMonitorRegion2Underline, value);
            ActiveLyricsRegion2Underline = value;
            StatusText = value switch
            {
                LyricsRegion2Emphasis.On => UiText.Get("MainViewModel", "Region2UnderlineOn"),
                LyricsRegion2Emphasis.Off => UiText.Get("MainViewModel", "Region2UnderlineOff"),
                _ => UiText.Get("MainViewModel", "Region2UnderlineSame"),
            };
        }
    }

    // 보조영역 밑줄이 다른 경로로 바뀌어도 콤보가 따라가도록 통지.
    partial void OnActiveLyricsRegion2UnderlineChanged(LyricsRegion2Emphasis value) => OnPropertyChanged(nameof(LyricsRegion2UnderlineInput));

    // Display Panel 글자 크기 비율 조절(+/- 단계, %) — 줄 간격 증감과 동일 구조. 범위 클램프 후 설정 저장(FrmMain Def_PanelFont 크기).
    private void StepPanelFontScale(int delta)
    {
        var next = Math.Clamp(ActivePanelFontScale + delta, LyricsPanelFontScaleMin, LyricsPanelFontScaleMax);
        if (next == ActivePanelFontScale)
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorPanelFontScalePercent, next);
        ActivePanelFontScale = next;
        StatusText = UiText.Format("MainViewModel", "PanelFontSize", next);
    }

    // 보조 영역(Region2) 전역 폰트 크기 절대값 커밋 — 0(자동=본문 동일)은 허용, 그 외엔 24~120 으로 클램프(FrmMain Ind_Reg2SizeUpDown).
    private void CommitLyricsFontSize2(int value)
    {
        var next = value <= 0 ? 0 : Math.Clamp(value, LyricsFontSizeMin, LyricsFontSizeMax);
        if (next == ActiveLyricsFontSize2)
        {
            OnPropertyChanged(nameof(LyricsFontSize2Input));
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorFontSize2, next);
        ActiveLyricsFontSize2 = next;
        StatusText = next == 0 ? UiText.Get("MainViewModel", "Region2SizeSame") : UiText.Format("MainViewModel", "Region2Size", next);
    }

    /// <summary>보조 영역(Region2) 폰트 크기 직접 수치 입력. 0=본문과 동일(자동), 그 외 24~120 클램프.</summary>
    public int LyricsFontSize2Input
    {
        get => ActiveLyricsFontSize2;
        set => CommitLyricsFontSize2(value);
    }

    partial void OnActiveLyricsFontSize2Changed(int value) => OnPropertyChanged(nameof(LyricsFontSize2Input));

    // 인-셸 가사 줄 간격 조절(+/- 단계, %) — 절대값 커밋 함수에 위임(직접 수치 입력과 동일 경로).
    private void StepLyricsLineSpacing(int delta) => CommitLyricsLineSpacing(ActiveLyricsLineSpacing + delta);

    // 인-셸 가사 줄 간격 절대값 커밋(%) — 폰트 크기 커밋과 동일 구조. 범위 클램프 후 설정 저장.
    private void CommitLyricsLineSpacing(int value)
    {
        var next = Math.Clamp(value, LyricsLineSpacingMin, LyricsLineSpacingMax);
        if (next == ActiveLyricsLineSpacing)
        {
            OnPropertyChanged(nameof(LyricsLineSpacingInput));
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorLineSpacingPercent, next);
        ActiveLyricsLineSpacing = next;
        StatusText = UiText.Format("MainViewModel", "LineSpacing", next);
    }

    /// <summary>가사 줄 간격(%) 직접 수치 입력(TextBox 양방향 바인딩). 범위 밖 값은 클램프되고 입력 박스가 자동 보정된다.</summary>
    public int LyricsLineSpacingInput
    {
        get => ActiveLyricsLineSpacing;
        set => CommitLyricsLineSpacing(value);
    }

    // 줄 간격이 다른 경로로 바뀌어도 입력 박스가 따라가도록 통지.
    partial void OnActiveLyricsLineSpacingChanged(int value) => OnPropertyChanged(nameof(LyricsLineSpacingInput));

    // 본문 왼쪽 여백 조절(+/- 단계) — 절대값 커밋에 위임(직접 수치 입력과 동일 경로, FrmMain ShowLeftMargin).
    private void StepLyricsLeftMargin(int delta) => CommitLyricsLeftMargin(ActiveLyricsLeftMargin + delta);

    // 본문 왼쪽 여백 절대값 커밋(px) — 범위 클램프 후 설정 저장. −/+ 버튼과 직접 입력이 한 경로로 모인다.
    private void CommitLyricsLeftMargin(int value)
    {
        var next = Math.Clamp(value, LyricsBodyMarginMin, LyricsBodyMarginMax);
        if (next == ActiveLyricsLeftMargin)
        {
            OnPropertyChanged(nameof(LyricsLeftMarginInput));
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorBodyLeftMargin, next);
        ActiveLyricsLeftMargin = next;
        StatusText = UiText.Format("MainViewModel", "MainLeftMargin", next);
    }

    /// <summary>본문 왼쪽 여백 직접 수치 입력(TextBox 양방향). 범위 밖 값은 클램프되고 입력 박스가 자동 보정.</summary>
    public int LyricsLeftMarginInput
    {
        get => ActiveLyricsLeftMargin;
        set => CommitLyricsLeftMargin(value);
    }

    partial void OnActiveLyricsLeftMarginChanged(int value) => OnPropertyChanged(nameof(LyricsLeftMarginInput));

    // 본문 오른쪽 여백 조절(+/- 단계) — 절대값 커밋에 위임(FrmMain ShowRightMargin).
    private void StepLyricsRightMargin(int delta) => CommitLyricsRightMargin(ActiveLyricsRightMargin + delta);

    private void CommitLyricsRightMargin(int value)
    {
        var next = Math.Clamp(value, LyricsBodyMarginMin, LyricsBodyMarginMax);
        if (next == ActiveLyricsRightMargin)
        {
            OnPropertyChanged(nameof(LyricsRightMarginInput));
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorBodyRightMargin, next);
        ActiveLyricsRightMargin = next;
        StatusText = UiText.Format("MainViewModel", "MainRightMargin", next);
    }

    /// <summary>본문 오른쪽 여백 직접 수치 입력(TextBox 양방향).</summary>
    public int LyricsRightMarginInput
    {
        get => ActiveLyricsRightMargin;
        set => CommitLyricsRightMargin(value);
    }

    partial void OnActiveLyricsRightMarginChanged(int value) => OnPropertyChanged(nameof(LyricsRightMarginInput));

    // 이중 언어 영역 간 세로 간격 조절(+/- 단계, px) — 줄 간격 증감과 동일 구조. 범위 클램프 후 설정 저장(FrmMain Ind_Reg2TopUpDown).
    private void StepRegionGap(int delta)
    {
        var next = Math.Clamp(ActiveRegionGap + delta, LyricsRegionGapMin, LyricsRegionGapMax);
        if (next == ActiveRegionGap)
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorRegionGapPx, next);
        ActiveRegionGap = next;
        StatusText = UiText.Format("MainViewModel", "RegionGap", next);
    }

    // 본문 세로 위치 오프셋 조절(+/- 단계, px) — 영역 간격 증감과 동일 구조. 범위 클램프 후 설정 저장(FrmMain Ind_Reg1TopUpDown).
    private void StepBodyVerticalOffset(int delta)
    {
        var next = Math.Clamp(ActiveBodyVerticalOffset + delta, LyricsBodyVOffsetMin, LyricsBodyVOffsetMax);
        if (next == ActiveBodyVerticalOffset)
        {
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorBodyVerticalOffset, next);
        ActiveBodyVerticalOffset = next;
        StatusText = next == 0 ? UiText.Get("MainViewModel", "MainVerticalOffsetDefault") : UiText.Format("MainViewModel", "MainVerticalOffset", (next > 0 ? "+" : ""), next);
    }

    // 본문 아래 여백 조절(+/- 단계) — 절대값 커밋에 위임(FrmMain ShowBottomMargin).
    private void StepLyricsBottomMargin(int delta) => CommitLyricsBottomMargin(ActiveLyricsBottomMargin + delta);

    private void CommitLyricsBottomMargin(int value)
    {
        var next = Math.Clamp(value, LyricsBodyMarginMin, LyricsBodyMarginMax);
        if (next == ActiveLyricsBottomMargin)
        {
            OnPropertyChanged(nameof(LyricsBottomMarginInput));
            return;
        }

        _settings.Set(AxicultusSettingKeys.LyricsMonitorBodyBottomMargin, next);
        ActiveLyricsBottomMargin = next;
        StatusText = UiText.Format("MainViewModel", "MainBottomMargin", next);
    }

    /// <summary>본문 아래 여백 직접 수치 입력(TextBox 양방향).</summary>
    public int LyricsBottomMarginInput
    {
        get => ActiveLyricsBottomMargin;
        set => CommitLyricsBottomMargin(value);
    }

    partial void OnActiveLyricsBottomMarginChanged(int value) => OnPropertyChanged(nameof(LyricsBottomMarginInput));

    // 현재 설정과 일치하는 프리셋을 찾아 활성 이름을 갱신(없으면 "사용자 지정").
    private void RefreshActiveAppearance()
    {
        var textColorArgb = _settings.Get(AxicultusSettingKeys.LyricsMonitorTextColorArgb);
        var bg1 = _settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb);
        var bg2 = _settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundColor2Argb);
        var gradient = _settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient);
        var panel = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelColorArgb);
        var panelText = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelTextColorArgb);

        var match = OutputAppearancePresets.FirstOrDefault(p =>
            p.TextArgb == textColorArgb && p.Background1Argb == bg1 && p.Background2Argb == bg2 && p.IsGradient == gradient);
        ActiveAppearanceName = match?.Name ?? UiText.Get("MainViewModel", "CustomAppearance");

        // 가사 정렬(가로/세로)·폰트 크기 활성 상태도 함께 동기화(Settings 창 등 다른 경로 변경도 인스펙터가 따라가도록).
        ActiveLyricsAlignment = _settings.Get(AxicultusSettingKeys.LyricsMonitorTextAlignment);
        ActiveLyricsVerticalAlignment = _settings.Get(AxicultusSettingKeys.LyricsMonitorVerticalAlignment);
        ActiveBackgroundMode = _settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundMode);
        ActiveOutputBackgroundImagePath = _settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath);
        ActiveGradientDirection = _settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundGradientDirection);
        ActiveRegionDisplay = _settings.Get(AxicultusSettingKeys.LyricsMonitorRegionDisplay);
        ActiveLyricsFontSize = _settings.Get(AxicultusSettingKeys.LyricsMonitorFontSize);
        ActiveLyricsFontSize2 = _settings.Get(AxicultusSettingKeys.LyricsMonitorFontSize2);
        ActiveLyricsFontFamily = _settings.Get(AxicultusSettingKeys.LyricsMonitorFontFamily);
        ActiveLyricsFontFamily2 = _settings.Get(AxicultusSettingKeys.LyricsMonitorFontFamily2);
        ActiveLyricsTextColor2Argb = _settings.Get(AxicultusSettingKeys.LyricsMonitorTextColor2Argb);
        ActiveLyricsRegion2Alignment = _settings.Get(AxicultusSettingKeys.LyricsMonitorRegion2Alignment);
        ActiveLyricsRegion2Bold = _settings.Get(AxicultusSettingKeys.LyricsMonitorRegion2Bold);
        ActiveLyricsRegion2Italic = _settings.Get(AxicultusSettingKeys.LyricsMonitorRegion2Italic);
        ActiveLyricsRegion2Underline = _settings.Get(AxicultusSettingKeys.LyricsMonitorRegion2Underline);
        ActivePanelFontScale = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelFontScalePercent);
        ActiveLyricsLineSpacing = _settings.Get(AxicultusSettingKeys.LyricsMonitorLineSpacingPercent);
        ActiveLyricsLeftMargin = _settings.Get(AxicultusSettingKeys.LyricsMonitorBodyLeftMargin);
        ActiveLyricsRightMargin = _settings.Get(AxicultusSettingKeys.LyricsMonitorBodyRightMargin);
        ActiveLyricsBottomMargin = _settings.Get(AxicultusSettingKeys.LyricsMonitorBodyBottomMargin);
        ActiveRegionGap = _settings.Get(AxicultusSettingKeys.LyricsMonitorRegionGapPx);
        ActiveBodyVerticalOffset = _settings.Get(AxicultusSettingKeys.LyricsMonitorBodyVerticalOffset);
        ActiveLyricsBold = _settings.Get(AxicultusSettingKeys.LyricsMonitorBold);
        ActiveLyricsItalic = _settings.Get(AxicultusSettingKeys.LyricsMonitorItalic);
        ActiveLyricsShadow = _settings.Get(AxicultusSettingKeys.LyricsMonitorShadow);
        ActiveLyricsNotations = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowNotations);
        ActiveLyricsUnderline = _settings.Get(AxicultusSettingKeys.LyricsMonitorUnderline);
        ActiveLyricsEmphasisChorusOnly = _settings.Get(AxicultusSettingKeys.LyricsMonitorEmphasisChorusOnly);
        DefaultCapoZero = _settings.Get(AxicultusSettingKeys.LyricsMonitorCapoZero);
        ActiveLyricsInterlace = _settings.Get(AxicultusSettingKeys.LyricsMonitorInterlace);
        ActiveLyricsDisplayPanel = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel);
        ActiveLyricsPanelTransparent = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelTransparent);
        ActivePanelTextColorAsRegion1 = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelTextColorFollowRegion1);
        ActivePanelFontBold = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelBold);
        ActivePanelFontItalic = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelItalic);
        ActivePanelFontUnderline = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelUnderline);
        ActivePanelFontShadow = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelShadow);
        ActivePanelFontOutline = _settings.Get(AxicultusSettingKeys.LyricsMonitorPanelOutline);
        ActiveLyricsPositionIndicator = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowPositionIndicator);
        ActiveLyricsVerseHeading = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowVerseHeading);
        ActiveLyricsItemNumber = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowItemNumber);
        ActiveLyricsTitleOnPanel = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel);
        ActiveLyricsCopyright = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowCopyright);
        ActiveLyricsNextItem = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowNextItem);
        ActiveFadeTransition = _settings.Get(AxicultusSettingKeys.LyricsMonitorUseFadeTransition);
        ActiveTransitionDurationMs = _settings.Get(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs);
        ActiveTransitionKind = StoredTransitionMotion(_settings.Get(AxicultusSettingKeys.LyricsMonitorItemTransitionName),
            _settings.Get(AxicultusSettingKeys.LyricsMonitorTransitionKind));
        ActiveSlideTransitionKind = StoredTransitionMotion(_settings.Get(AxicultusSettingKeys.LyricsMonitorSlideTransitionName),
            _settings.Get(AxicultusSettingKeys.LyricsMonitorSlideTransitionKind));
        OnPropertyChanged(nameof(DefaultItemTransitionKind));
        OnPropertyChanged(nameof(DefaultItemTransitionKindInput));
        OnPropertyChanged(nameof(DefaultSlideTransitionKind));
        OnPropertyChanged(nameof(DefaultSlideTransitionKindInput));
        // 대기 화면(Gap) 모드·페이드·로고 — 설정 창 등 다른 경로로 바뀌어도 출력 메뉴 표시가 따라가게 동기화.
        ActiveGapItemOption = _settings.Get(AxicultusSettingKeys.GapItemOption);
        ActiveGapItemUseFade = _settings.Get(AxicultusSettingKeys.GapItemUseFade);
        ActiveGapItemLogoFile = _settings.Get(AxicultusSettingKeys.GapItemLogoFile);
        ActiveLyricsTitleHeading = _settings.Get(AxicultusSettingKeys.LyricsMonitorShowTitleHeading);
        ActiveLyricsOutline = _settings.Get(AxicultusSettingKeys.LyricsMonitorOutline);
        ActiveTitleHeadingAlignment = _settings.Get(AxicultusSettingKeys.LyricsMonitorTitleHeadingAlignment);
        ActiveTitleHeadingFirstScreenOnly = _settings.Get(AxicultusSettingKeys.LyricsMonitorTitleHeadingFirstScreenOnly);
        ActiveTitleHeadingFollowBody = _settings.Get(AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowBody);
        ActiveTitleHeadingFollowRegion2 = _settings.Get(AxicultusSettingKeys.LyricsMonitorTitleHeadingFollowRegion2);
        ActiveTextColorHex = FormatColorHex(textColorArgb);
        ActiveBackgroundColorHex = FormatColorHex(bg1);
        ActivePanelColorHex = FormatColorHex(panel);
        ActivePanelTextColorHex = FormatColorHex(panelText);
    }

    private void ApplyOperationalSettings(bool updateStatus)
    {
        // 인스펙터 접힘/펼침 상태 복원(레거시 패널 상태 저장). 저장값이 기본과 같으면 OnChanged 가 안 울려 무회귀.
        // try/finally 로 플래그를 반드시 풀어 준다 — 복원 도중 예외가 나도 플래그가 true 로 갇혀
        // 이후 모든 토글이 조용히 저장을 멈추는 일이 없게 한다(리뷰어 지적: 가드 플래그 예외 안전).
        _isApplyingOperationalSettings = true;
        try
        {
            IsInspectorExpanded = _settings.Get(AxicultusSettingKeys.MainInspectorExpanded);
            ApplyLiveViewSettings();
        }
        finally
        {
            _isApplyingOperationalSettings = false;
        }
        IsPowerPointTabVisible = _settings.Get(AxicultusSettingKeys.UsePowerPointTab);
        IsPowerPointPanelOverlayEnabled = !_settings.Get(AxicultusSettingKeys.NoPowerPointPanelOverlay);
        PowerPointMaxFiles = _settings.Get(AxicultusSettingKeys.PowerPointMaxFiles);
        IsMediaTabVisible = _settings.Get(AxicultusSettingKeys.UseMediaTab);
        IsMediaPanelOverlayEnabled = !_settings.Get(AxicultusSettingKeys.NoMediaPanelOverlay);
        MediaDirectory = _settings.Get(AxicultusSettingKeys.MediaDirectory);
        LiveCameraNumber = _settings.Get(AxicultusSettingKeys.LiveCameraNumber);
        LiveCameraSource = MediaPlaybackService.CreateLiveCameraSource(LiveCameraNumber);
        AutoRotateIntervalSeconds = _settings.Get(AxicultusSettingKeys.AutoRotateIntervalSeconds);
        ActiveAutoRotateMode = _settings.Get(AxicultusSettingKeys.AutoRotateMode);
        RefreshActiveAppearance();
        NotifyDefaultMediaProperties();
        RefreshPowerPointLimitState(updateStatus);
        // 탭 가시성이 바뀌면 현재 선택 항목 기준으로 중앙 탭을 재평가 — 방금 숨겨진 탭이 선택된 채 남아
        // 빈 패널이 보이는 것을 막는다(WPF 는 가시성 Collapsed 시 선택을 자동으로 풀지 않음, code-review MINOR).
        UpdateContentTabForItem(SelectedItem);
        NotifyCommandStates();
    }

    private void RefreshPowerPointLimitState(bool updateStatus)
    {
        var wasViolation = HasPowerPointLimitViolation;
        PowerPointFileCount = Queue.Count(IsPowerPointItem);
        HasPowerPointLimitViolation = PowerPointFileCount > PowerPointMaxFiles;
        if (updateStatus && HasPowerPointLimitViolation)
        {
            StatusText = UiText.Format("MainViewModel", "PowerPointLimitExceeded", PowerPointFileCount, PowerPointMaxFiles);
        }
        else if (updateStatus && wasViolation)
        {
            StatusText = Queue.Count == 0 ? UiText.Get("MainViewModel", "NothingToShow") : UiText.Format("MainViewModel", "ItemsLoaded", Queue.Count);
        }
    }

    private static bool ContainsOperationalSetting(IReadOnlyList<string> changedKeys)
    {
        for (var i = 0; i < changedKeys.Count; i++)
        {
            var key = changedKeys[i];
            if (string.Equals(key, AxicultusSettingKeys.UsePowerPointTab.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, AxicultusSettingKeys.NoPowerPointPanelOverlay.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, AxicultusSettingKeys.PowerPointMaxFiles.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, AxicultusSettingKeys.UseMediaTab.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, AxicultusSettingKeys.NoMediaPanelOverlay.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, AxicultusSettingKeys.MediaDirectory.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, AxicultusSettingKeys.DefaultMediaPath.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, AxicultusSettingKeys.LiveCameraNumber.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, AxicultusSettingKeys.AutoRotateIntervalSeconds.Id, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // 종류 판별은 공용 매처(LiveItemKindMatcher)에 위임 — 별칭 목록을 한 곳에서 관리(예배 순서 검증과 동일 어휘).
    private static bool IsPowerPointItem(LiveQueueItem item)
        => LiveItemKindMatcher.IsPowerPoint(item.Kind);

    private static bool IsMediaItem(LiveQueueItem item)
        => LiveItemKindMatcher.IsMedia(item.Kind);

    private bool _nativeBlackout;
    // The deck and slide the native show was on when it was blacked, and the deck of the last snapshot.
    private (string? Path, int Slide) _blackedDeck;
    private string? _snapshotDeckPath;

    private async Task SetPowerPointBlackoutAsync(bool black)
    {
        try { await _powerPointSlideShow.SetBlackoutAsync(black).ConfigureAwait(true); }
        catch (Exception ex) { StatusText = UiText.Format("MainViewModel", "PowerPointBlackoutFailed", ex.Message); }
    }

    // The native slide show is a window of its own over the audience window. While it is blacked, and when the
    // output item changes under Clear, only the session follows the operator. This brings the show in line with
    // the output item: a deck is started, or moved to its slide; for anything else the show is closed.
    private async Task AlignNativeShowAsync(LiveSessionSnapshot session, bool unblack)
    {
        try
        {
            if (session.State == LiveState.Off) return;
            if (session.PptPath is not { Length: > 0 } path)
            {
                if ((_powerPointSlideShow.HasOutputShow || _nativeShowMayExist)
                    && await StopPowerPointSlideShowForLiveAsync().ConfigureAwait(true) is { } stopError)
                    StatusText = UiText.Format("MainViewModel", "SlideShowStopFailed", stopError);
                return;
            }

            // Still blacked: the deck comes up when the operator restores the output.
            if (!ShowsNativeDeck(session)) return;
            var deck = new LiveQueueItem(session.CurrentItemId ?? string.Empty, session.CurrentItemTitle, LiveItemKinds.PowerPoint)
            {
                ContentPath = path,
                SlideNumber = session.PptSlideNumber,
            };
            var display = _output.Current.Display ?? OutputDisplay.PrimaryFallback;
            if (await StartPowerPointSlideShowForLiveAsync(deck, GetPowerPointOutputMonitorName(display)).ConfigureAwait(true)
                && unblack && !_nativeBlackout)
                await SetPowerPointBlackoutAsync(false).ConfigureAwait(true);
        }
        catch (Exception ex) { StatusText = UiText.Format("MainViewModel", "SlideShowFitFailed", ex.Message); }
    }

    private void ApplyLiveSnapshot(LiveSessionSnapshot snapshot)
    {
        if ((snapshot.State != LiveState.Off) != _showRunningSeen) { _showRunningSeen = !_showRunningSeen; _showGeneration++; } // a show started or stopped
        // The native slide show is its own window over the audience window, so Black and Hide must black it too.
        // Clear leaves it showing, as FrmLaunchShow does for a PowerPoint item (Remote_LiveBlackClearChanged:
        // only Black paints the transparent overlay; Clear just drops the panel text).
        bool black = snapshot.State == LiveState.Hidden && (snapshot.IsBlackout || !snapshot.IsCleared);
        bool deckChanged = !string.Equals(_snapshotDeckPath, snapshot.PptPath, StringComparison.OrdinalIgnoreCase);
        _snapshotDeckPath = snapshot.PptPath;
        if (_nativeBlackout != black)
        {
            _nativeBlackout = black;
            if (black) _blackedDeck = (snapshot.PptPath, snapshot.PptSlideNumber);
            // Restored after the item or the slide changed under Black: un-blacking the old show would reveal
            // the wrong deck or slide, or leave it over an item that is no deck.
            if (!black && snapshot.State != LiveState.Off && _blackedDeck != (snapshot.PptPath, snapshot.PptSlideNumber))
                _ = AlignNativeShowAsync(snapshot, unblack: true);
            else if (_powerPointSlideShow.HasOutputShow && snapshot.PptPath != null)
                _ = SetPowerPointBlackoutAsync(_nativeBlackout);
        }
        else if (!black && snapshot.State == LiveState.Hidden && deckChanged)
        {
            // The item changed under Clear, which leaves a deck's show on the audience screen.
            _ = AlignNativeShowAsync(snapshot, unblack: false);
        }
        if (snapshot.State != LiveState.Active || !snapshot.IsReferenceAlertVisible)
        {
            CancelReferenceAlertAutoHide();
        }

        LiveBar.State = snapshot.State;
        LiveBar.CurrentItemTitle = snapshot.CurrentItemTitle;
        // 라이브 위치(곡 절 "3/12"·PPT 슬라이드 "5/20") — 절/슬라이드 이동마다 세션이 다시 알려 LiveBar 가 갱신된다(없으면 빈 문자열→숨김).
        LiveBar.PositionLabel = snapshot.CurrentItemPositionLabel;
        OnPropertyChanged(nameof(OutputNavigationPositionLabel));
        OnPropertyChanged(nameof(IsOutputPowerPointContext));
        OnPropertyChanged(nameof(IsOutputHeaderTextVisible));
        NotifyOutputPanelDisplayProperties();
        NotifyOutputMediaProperties();
        OnPropertyChanged(nameof(OutputVisualSource));
        OnPropertyChanged(nameof(OutputVisualFillMode));
        OnPropertyChanged(nameof(OutputVisualSlideNumber));
        OnPropertyChanged(nameof(OutputVisualTitle));
        OnPropertyChanged(nameof(OutputVisualKind));
        OnPropertyChanged(nameof(HasOutputVisualSource));
        OnPropertyChanged(nameof(IsOutputVisualContext));
        // 다음 송출 예정 항목 — 운영자가 미리 준비하도록 LiveBar 에 "다음 ▸ X"로 보여 준다(마지막 항목이면 빈 문자열→숨김).
        LiveBar.NextItemTitle = snapshot.CurrentItemNextTitle;
        LiveBar.OutputMonitorName = snapshot.OutputMonitorName;
        RefreshOutputSurfaceText();
        RebuildOutputLyricsPages();
        // 자동 회전은 라이브 완전 종료(Stop=Off)에서만 해제한다 — 숨김/검정/비우기(Hidden)는 임시 상태라
        // 유지하고 복귀(Restore→Active) 시 그대로 이어간다. 숨김 중에는 AdvanceAutoRotation 이 State!=Active 로
        // no-op 이라 출력을 깨우지 않으므로 회전 상태를 유지해도 안전하다(View 타이머가 IsAutoRotating 을 보고 멈춤).
        if (snapshot.State == LiveState.Off && IsAutoRotating)
        {
            IsAutoRotating = false;
        }
        NotifyOutputLiveSafetyProperties();
        NotifyCommandStates();
    }

    private void NotifyOutputLiveSafetyProperties()
    {
        OnPropertyChanged(nameof(IsOutputBlackActive));
        OnPropertyChanged(nameof(IsOutputClearActive));
        OnPropertyChanged(nameof(IsOutputLiveActive));
        OnPropertyChanged(nameof(IsShowRunning));
        OnPropertyChanged(nameof(IsGapItemOnDisplay));
        OnPropertyChanged(nameof(OutputScreenStatus));
        OnPropertyChanged(nameof(IsOutputReferenceAlertActive));
        NotifyOutputPanelDisplayProperties();
    }

    private void NotifyCommandStates()
    {
        ToggleUseIndividualFormattingCommand.NotifyCanExecuteChanged();
        CopyPreviewToOutputCommand.NotifyCanExecuteChanged();
        CopyPreviewToOutputAndNextCommand.NotifyCanExecuteChanged();
        CopyPreviewToOutputShortcutCommand.NotifyCanExecuteChanged();
        CopyPreviewToOutputAndClearBlackCommand.NotifyCanExecuteChanged();
        WorshipListDoubleClickCommand.NotifyCanExecuteChanged();
        SendWorshipSelectionToOutputCommand.NotifyCanExecuteChanged();
        PreviewToLiveCommand.NotifyCanExecuteChanged();
        PlaySelectedWorshipMediaCommand.NotifyCanExecuteChanged();
        PlaySelectedWorshipMediaOnOutputCommand.NotifyCanExecuteChanged();
        PlayOutputMediaCommand.NotifyCanExecuteChanged();
        RefreshOutputVisualCommand.NotifyCanExecuteChanged();
        GoLiveCommand.NotifyCanExecuteChanged();
        SendToOutputAndNextCommand.NotifyCanExecuteChanged();
        CloseOutputCommand.NotifyCanExecuteChanged();
        StopLiveCommand.NotifyCanExecuteChanged();
        NextItemCommand.NotifyCanExecuteChanged();
        PreviousItemCommand.NotifyCanExecuteChanged();
        NextPreviewItemCommand.NotifyCanExecuteChanged();
        PreviousPreviewItemCommand.NotifyCanExecuteChanged();
        FirstPreviewItemCommand.NotifyCanExecuteChanged();
        LastPreviewItemCommand.NotifyCanExecuteChanged();
        JumpToNextNonRotatePreviewItemCommand.NotifyCanExecuteChanged();
        NextOutputItemCommand.NotifyCanExecuteChanged();
        PreviousOutputItemCommand.NotifyCanExecuteChanged();
        FirstOutputItemCommand.NotifyCanExecuteChanged();
        LastOutputItemCommand.NotifyCanExecuteChanged();
        JumpToNextNonRotateOutputItemCommand.NotifyCanExecuteChanged();
        FirstItemCommand.NotifyCanExecuteChanged();
        LastItemCommand.NotifyCanExecuteChanged();
        HideOutputCommand.NotifyCanExecuteChanged();
        BlackScreenCommand.NotifyCanExecuteChanged();
        ClearOutputCommand.NotifyCanExecuteChanged();
        ToggleOutputBlackCommand.NotifyCanExecuteChanged();
        ToggleOutputClearCommand.NotifyCanExecuteChanged();
        ToggleOutputLiveCommand.NotifyCanExecuteChanged();
        SendLiveMessageCommand.NotifyCanExecuteChanged();
        ClearLiveMessageCommand.NotifyCanExecuteChanged();
        ToggleOutputReferenceAlertCommand.NotifyCanExecuteChanged();
        RestoreOutputCommand.NotifyCanExecuteChanged();
        RestartCurrentItemCommand.NotifyCanExecuteChanged();
        RefreshOutputCommand.NotifyCanExecuteChanged();
        NextSlideCommand.NotifyCanExecuteChanged();
        PreviousSlideCommand.NotifyCanExecuteChanged();
        GoToSlideCommand.NotifyCanExecuteChanged();
        ReplayPreviewPowerPointSlideCommand.NotifyCanExecuteChanged();
        NextOutputSlideCommand.NotifyCanExecuteChanged();
        PreviousOutputSlideCommand.NotifyCanExecuteChanged();
        GoToOutputSlideCommand.NotifyCanExecuteChanged();
        ReplayOutputPowerPointSlideCommand.NotifyCanExecuteChanged();
        GoToPreviewLyricsPageCommand.NotifyCanExecuteChanged();
        GoToOutputLyricsPageCommand.NotifyCanExecuteChanged();
        GoToLastPreviewLyricsPageCommand.NotifyCanExecuteChanged();
        GoToLastOutputLyricsPageCommand.NotifyCanExecuteChanged();
        JumpToOutputLyricsSectionCommand.NotifyCanExecuteChanged();
        AddSelectedLibrarySongCommand.NotifyCanExecuteChanged();
        MoveSelectedItemUpCommand.NotifyCanExecuteChanged();
        MoveSelectedItemDownCommand.NotifyCanExecuteChanged();
        MoveSelectedItemToTopCommand.NotifyCanExecuteChanged();
        MoveSelectedItemToBottomCommand.NotifyCanExecuteChanged();
        RemoveSelectedItemCommand.NotifyCanExecuteChanged();
        DuplicateSelectedItemCommand.NotifyCanExecuteChanged();
        SetSelectedItemTextColorCommand.NotifyCanExecuteChanged();
        SetSelectedItemAlignmentCommand.NotifyCanExecuteChanged();
        SetSelectedItemFontSizeCommand.NotifyCanExecuteChanged();
        SetSelectedItemFontNameCommand.NotifyCanExecuteChanged();
        SetSelectedItemBackgroundColorCommand.NotifyCanExecuteChanged();
        SetSelectedItemBackgroundImageCommand.NotifyCanExecuteChanged();
        SetSelectedItemBackgroundImageModeCommand.NotifyCanExecuteChanged();
        SetSelectedItemMediaCommand.NotifyCanExecuteChanged();
        SetSelectedItemVerticalAlignmentCommand.NotifyCanExecuteChanged();
        SetSelectedItemLeftMarginCommand.NotifyCanExecuteChanged();
        SetSelectedItemRightMarginCommand.NotifyCanExecuteChanged();
        SetSelectedItemBottomMarginCommand.NotifyCanExecuteChanged();
        SetSelectedItemTransitionCommand.NotifyCanExecuteChanged();
        SetSelectedSlideTransitionCommand.NotifyCanExecuteChanged();
        ToggleSelectedItemBoldCommand.NotifyCanExecuteChanged();
        ToggleSelectedItemItalicCommand.NotifyCanExecuteChanged();
        ToggleSelectedItemUnderlineCommand.NotifyCanExecuteChanged();
        SetSelectedItemTextColor2Command.NotifyCanExecuteChanged();
        SetSelectedItemAlignment2Command.NotifyCanExecuteChanged();
        SetSelectedItemFontSize2Command.NotifyCanExecuteChanged();
        SetSelectedItemFontName2Command.NotifyCanExecuteChanged();
        ToggleSelectedItemBold2Command.NotifyCanExecuteChanged();
        ToggleSelectedItemItalic2Command.NotifyCanExecuteChanged();
        ToggleSelectedItemUnderline2Command.NotifyCanExecuteChanged();
        ClearOutputBackgroundImageCommand.NotifyCanExecuteChanged();
        ClearDefaultMediaCommand.NotifyCanExecuteChanged();
        ClearSelectedItemFormattingCommand.NotifyCanExecuteChanged();
        CopySelectedItemFormattingCommand.NotifyCanExecuteChanged();
        PasteSelectedItemFormattingCommand.NotifyCanExecuteChanged();
        ApplyCopiedFormatToAllCommand.NotifyCanExecuteChanged();
        ClearAllItemsFormattingCommand.NotifyCanExecuteChanged();
        ClearWorshipListCommand.NotifyCanExecuteChanged();
        RestoreClearedWorshipListCommand.NotifyCanExecuteChanged();
        NextLyricsPageCommand.NotifyCanExecuteChanged();
        PreviousLyricsPageCommand.NotifyCanExecuteChanged();
        ToggleAutoRotateCommand.NotifyCanExecuteChanged();
    }

    private void RefreshShortcutBindings(ShortcutRegistry registry)
    {
        var options = _settings.Current.Operator;
        var overrides = _settings.Current.Shortcuts;
        var blackSlot = ShortcutSettings.GetSlotId(MainCommandIds.LiveBlack, true);
        // A legacy F9 override occupied the only global Black slot, hiding an independently enabled F10.
        if (options.GlobalF9 && overrides.TryGetValue(blackSlot, out var gesture) && gesture == "F9")
        {
            overrides = new Dictionary<string, string>(overrides, StringComparer.OrdinalIgnoreCase);
            overrides.Remove(blackSlot);
        }
        var configured = ShortcutSettings.ApplyOverrides(_commandCatalog.GetDefaultShortcuts(), overrides);
        var shortcuts = new List<Shortcut>();
        foreach (var shortcut in configured)
        {
            if (shortcut.Modifiers != System.Windows.Input.ModifierKeys.None || overrides.ContainsKey(ShortcutSettings.GetSlotId(shortcut)))
            {
                shortcuts.Add(shortcut);
                continue;
            }
            bool global = shortcut.Key switch
            {
                System.Windows.Input.Key.F7 => options.GlobalF7,
                System.Windows.Input.Key.F8 => options.GlobalF8,
                System.Windows.Input.Key.F9 => options.GlobalF9,
                System.Windows.Input.Key.F10 => options.GlobalF10,
                _ => shortcut.IsGlobal,
            };
            shortcuts.Add(shortcut with { IsGlobal = global });
        }
        foreach (var modifiers in new[] { System.Windows.Input.ModifierKeys.None, System.Windows.Input.ModifierKeys.Control })
        {
            if (!options.GlobalArrow && !(modifiers == System.Windows.Input.ModifierKeys.Control && options.GlobalCtrlArrow)) continue;
            foreach (var (key, command, label) in new[] {
                (System.Windows.Input.Key.Up, MainCommandIds.LivePrevious, UiText.Get("MainViewModel", "PreviousSlide")),
                (System.Windows.Input.Key.Down, MainCommandIds.LiveNext, UiText.Get("MainViewModel", "NextSlide")) })
            {
                if (!shortcuts.Any(s => s.Key == key && s.Modifiers == modifiers))
                    shortcuts.Add(new(key, modifiers, command, true, label));
            }
        }
        registry.ReplaceShortcuts(shortcuts);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _onAirMark?.Dispose(); // the app closes: the mark goes with it
        _licenceRefusalDelay?.Dispose();
        CancelReferenceAlertAutoHide();
        RestoreShowKeySettings(); // the app closes while a show runs
        _settings.SettingsChanged -= OnSettingsChanged;
        _settings.SaveFailed -= OnSettingNotSaved;
        _settings.LoadProblemFound -= OnSettingsFileBroken;
        _output.OutputChanged -= OnOutputChanged;
        _preview.PreviewChanged -= OnPreviewChanged;
        PowerPoint.PropertyChanged -= OnPowerPointPropertyChanged;
        OutputPowerPoint.PropertyChanged -= OnOutputPowerPointPropertyChanged;
        Media.PropertyChanged -= OnMediaPropertyChanged;
        Media.PlayRefused -= OnMediaPlayRefused;
        Library.PropertyChanged -= OnLibraryPropertyChanged;
        Bible.Versions.CollectionChanged -= OnBibleVersionsChanged;
        Search.SearchResults.CollectionChanged -= OnSearchResultsChanged;
        Search.LookupCandidates.CollectionChanged -= OnLookupCandidatesChanged;
        // Media VM 정리. DI 컨테이너도 transient IDisposable 을 추적·해제하므로 이중 호출될 수 있으나
        // MediaPlaybackViewModel.Dispose 가 멱등이라 안전(테스트는 new 생성이라 이 경로가 유일 해제).
        Media.Dispose();
        // PowerPoint VM 은 이벤트 구독/미관리 자원이 없어 IDisposable 이 아니다 — 의도적으로 해제하지 않음.
    }

}
