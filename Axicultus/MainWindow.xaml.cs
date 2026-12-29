using System;
using PowerPointSortOrder = Axicultus.Module.PowerPointSortOrder;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Support;
using Microsoft.Extensions.DependencyInjection;
using LiveState = Axicultus.Wpf.Controls.LiveState;
using DrawingColor = System.Drawing.Color;
using FormsColorDialog = System.Windows.Forms.ColorDialog;
using FormsDialogResult = System.Windows.Forms.DialogResult;

namespace Axicultus.Wpf;

// 레거시 대체: FrmMain(운영 셸). PPT 썸네일/미디어 탭 렌더는 미완(docs/wpf-migration/gap-analysis.md §4 G-α).
public partial class MainWindow : Window
{
    private readonly ShortcutRegistry _shortcuts;
    private readonly IServiceProvider _services;
    private readonly MainViewModel _viewModel;
    // 창 크기·위치 저장/복원용 설정 서비스(레거시 FrmMain 창 상태 저장 대응).
    private readonly ISettingsService? _settings;
    // 자동 회전 타이머(§7.3-B) — VM 은 로직만 갖고(테스트 용이), 실제 주기 구동은 View 가 맡는다.
    // IsAutoRotating 이 켜지면 시작, 꺼지면 정지. 매 tick 에 VM.AdvanceAutoRotation 을 호출.
    private readonly DispatcherTimer _autoRotateTimer;
    private readonly DispatcherTimer _powerPointPositionTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _libraryLoadedOnce;
    private bool _bibleLoadedOnce;
    private bool _searchLoadedOnce;
    private SearchUsageViewModel? _advancedSongSearch;
    private SearchUsageWindow? _findWindow;
    private int _quickFindRequest;
    private HashSet<int>? _filterSelection;
    private bool _infoScreenSourceLoadedOnce;
    private bool _powerPointSourceLoadedOnce;
    private bool _imageSourceLoadedOnce;
    private bool _mediaSourceLoadedOnce;
    private bool _praiseBookSourceLoadedOnce;
    private bool _initialWorshipListLoadedOnce;
    private bool _inlinePraiseBookSelectionRestored;
    private bool _suppressInlinePraiseBookSelectionChanged;
    private InfoScreenSourceViewModel? _inlineInfoScreens;
    private PowerPointLibraryViewModel? _inlinePowerPoint;
    private ImageLibraryViewModel? _inlineImages;
    private MediaLibraryViewModel? _inlineMedia;
    private PraiseBookIndexViewModel? _inlinePraiseBook;
    private bool _fontsMergedOnce;
    // "모든 설정 초기화"(복구)로 닫는 중인가 — true 면 OnClosing 에서 창 위치·패널 비율을 저장하지 않는다
    // (안 그러면 방금 되돌린 기본값을 닫으면서 다시 덮어쓴다. 레거시 SaveToRegistryOnClosing=false 와 같은 취지).
    private bool _suppressSettingsSaveOnClose;
    private bool _waitingForWorshipListSave;
    private bool _discardWorshipListChangesOnClose;

    private readonly IOutputRenderer _outputRenderer; // a066: the next slides draw with a sample of their own
    public OutputWindowViewModel PreviewSample { get; }
    public OutputWindowViewModel OutputSample { get; }

    public MainWindow(MainViewModel viewModel, ShortcutRegistry shortcuts, IServiceProvider services)
    {
        var renderer = services.GetRequiredService<IOutputRenderer>();
        _recentEdits = services.GetRequiredService<RecentItemEdits>();
        _settings = services.GetService<ISettingsService>();
        _outputRenderer = renderer;
        PreviewSample = new OutputWindowViewModel(renderer, _settings);
        OutputSample = new OutputWindowViewModel(renderer, _settings);
        InitializeComponent();

        _shortcuts = shortcuts;
        _services = services;
        _viewModel = viewModel;
        viewModel.IsSendRepeatGuarded = true; // a066: one send per press of F11, Shift+F11 and their buttons
        viewModel.Library.TitleFilterApplying += CaptureFilterSelection;
        viewModel.Library.TitleFilterApplied += RestoreFilterSelection;
        _wasShowRunning = viewModel.IsShowRunning;
        _liveMicrophones.Failed += message => viewModel.StatusText = message;
        if (services.GetService<Captions.CaptionRecoveryStore>() is { } recovery)
            _queueRecovery = new(viewModel, recovery);
        // 설정 서비스(창 배치 저장/복원). 해석 실패해도 창 동작에 지장 없도록 null 허용(복원/저장만 건너뜀).
        RefreshSample(true);
        RefreshSample(false);
        DataContext = viewModel;
        viewModel.BindShortcuts(_shortcuts);
        _shortcuts.OutputWindowKey = HandleOutputWindowKey;
        BindWindowLaunchers();

        _powerPointPositionTimer.Tick += async (_, _) => await _viewModel.SyncNativePowerPointPositionAsync();
        _autoRotateTimer = new DispatcherTimer();
        _autoRotateTimer.Tick += (_, _) => _viewModel.AdvanceAutoRotation();
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.Session.SessionChanged += OnSessionChangedForSample; // a075: the live picture follows the show
        WatchCameraStatus();
        // The worship list is saved after each edit (FrmMain saves after every change): once per UI action, after
        // its input and rendering, so a drag of many rows is one write.
        _viewModel.WorshipListSaveScheduler = save => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, save);

        // 명령 팔레트(§7.4)가 열리면 검색창에 포커스를 줘 바로 타이핑할 수 있게 한다.
        CommandPaletteOverlay.IsVisibleChanged += CommandPaletteOverlay_IsVisibleChanged;
        BiblePassageBox.AddHandler(
            UIElement.MouseLeftButtonUpEvent,
            new MouseButtonEventHandler(BiblePassageBox_MouseLeftButtonUpAfterTextBox),
            handledEventsToo: true);

        // FrmMain식 멀티페인: 좌측 브라우저가 항상 보이므로 시작 시 곡 목록을 채운다(FrmMain 은 곡 목록을 즉시 표시).
        // 성경은 비용이 커 기존대로 "성경" 탭 첫 선택 시 지연 로드한다.
        Loaded += MainWindow_Loaded;
        Loaded += StartObsControl;
        Loaded += StartAtem; // the ATEM camera buttons (MainWindow.Atem.cs)
        Loaded += LiveView_Loaded; // the preview pane's saved collapsed state (MainWindow.LiveView.cs)
        Loaded += (_, _) => WatchSourceTabs();
        StartSlidesAhead(); // (MainWindow.PowerPointAhead.cs)
        ContentRendered += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { Task.Run(OfficePowerPointSlideShowControl.LoadLibraries); });
    }

    // 창 런처(§7.4) — 명령 팔레트(⌘K)가 분리 창을 열 수 있도록 레지스트리에 등록.
    // 창 열기는 IServiceProvider/Window 가 필요한 View 책임이라 VM 의 BindShortcuts 가 아닌 여기서 등록한다.
    // 각 핸들러는 sender/e 를 쓰지 않으므로 빈 RoutedEventArgs 로 호출한다(버튼 클릭과 동일 동작).
    private void BindWindowLaunchers()
    {
        void Bind(string id, RoutedEventHandler handler) => _shortcuts.Bind(id, () => handler(this, new RoutedEventArgs()));

        Bind(MainCommandIds.WindowLibrary, OpenLibrary_Click);
        Bind(MainCommandIds.WindowBible, OpenBible_Click);
        Bind(MainCommandIds.WindowManageBibleVersions, OpenBibleVersionManager_Click);
        Bind(MainCommandIds.WindowSearch, Main_Find_Click);
        Bind(MainCommandIds.WindowImportExport, OpenImportExport_Click);
        Bind(MainCommandIds.WindowExternalFiles, OpenExternalFiles_Click);
        Bind(MainCommandIds.WindowManageLists, OpenManageWorshipLists_Click);
        Bind(MainCommandIds.WindowSettings, OpenSettings_Click);
        Bind(MainCommandIds.WindowHelp, HelpContents_Click);
        Bind(MainCommandIds.WindowLicence, OpenLicence_Click);
        Bind(MainCommandIds.WindowRegistration, OpenRegistration_Click);
        Bind(MainCommandIds.WindowAbout, OpenAbout_Click);
        Bind(MainCommandIds.AddExternalFile, AddExternalFile_Click);
        Bind(MainCommandIds.ImportLegacyWorshipList, ImportLegacyWorshipList_Click);
        _shortcuts.Bind(MainCommandIds.CaptionToggle, () =>
        {
            // (the caption tab, where the caption's own refusal is read, may not be shown)
            if (_services.GetRequiredService<Captions.CaptionSession>().Visible || !_viewModel.RefuseOutsideSend()) _captionConsole?.ToggleOnAir();
        }, () => _captionConsole != null);
        _shortcuts.Bind(MainCommandIds.CaptionTab, () => ShowCaptionTab(_captionConsole?.Strip.CaptionTab.IsChecked != true));
        _shortcuts.Bind(MainCommandIds.LiveCamera, () => _viewModel.ToggleOutputCameraCommand.Execute(null));
    }

    private readonly DispatcherTimer _displayRefresh = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private void RefreshAfterDisplayChange(object? sender, EventArgs e)
    {
        _displayRefresh.Stop();
        try { if (IsLoaded) _viewModel.RefreshDisplays(); }
        finally { _keyScreen?.DisplaysRead(); } // (closed since the change: judged again with the displays read now)
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.HasShutdownStarted)
            Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded) { _displayRefresh.Stop(); _displayRefresh.Start(); } }));
    }

    // A Remote Desktop connection takes the real monitors out of this session (and, by its sound setting, the sound
    // devices): the output is not on the projector and OBS can lose the mixer. As FrmMain tells it (Axicultuss).
    private void OnSessionSwitch(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason == Microsoft.Win32.SessionSwitchReason.RemoteConnect && !Dispatcher.HasShutdownStarted)
            Dispatcher.BeginInvoke(new Action(WarnRemoteDesktop));
    }

    private int remoteDesktopWarningOpen;

    // On a thread of its own and above the other windows: the box never blocks the main window (a service may be
    // running). Not a pool thread: the box holds its thread for as long as nobody answers it.
    private void WarnRemoteDesktop()
    {
        if (System.Threading.Interlocked.Exchange(ref remoteDesktopWarningOpen, 1) == 1)
            return; // (still open from the last connection)
        const string listSessions = "query session"; // not UI text
        const string backToConsole = "tscon ID /dest:console"; // not UI text
        string text = UiText.Format("MainWindow", "RemoteDesktopWarning", listSessions, backToConsole);
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                // 0x1000 is MB_SYSTEMMODAL: topmost every time. MB_TOPMOST gave a topmost box only for the first box
                // of a process (measured). The WinForms box: the WPF one refuses an option it does not name.
                System.Windows.Forms.MessageBox.Show(text, "Axicultus", System.Windows.Forms.MessageBoxButtons.OK,
                    System.Windows.Forms.MessageBoxIcon.Warning, System.Windows.Forms.MessageBoxDefaultButton.Button1,
                    (System.Windows.Forms.MessageBoxOptions)0x1000);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[MainWindow] Remote Desktop warning failed: {ex.Message}");
            }
            finally
            {
                System.Threading.Volatile.Write(ref remoteDesktopWarningOpen, 0);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await EnsureLibraryLoadedOnceAsync().ConfigureAwait(true);
        await EnsureBibleLoadedOnceAsync().ConfigureAwait(true);
        EnsureInstalledFontsMergedOnce();
        await EnsureInitialWorshipListLoadedOnceAsync().ConfigureAwait(true);
    }

    // 시작 시 설치된 시스템 글꼴 전체를 출력 글꼴 콤보에 1회 합친다(추천 글꼴은 그대로 맨 앞).
    // 글꼴 열거는 View 책임(환경 의존), 병합·정렬·중복 제거 계산은 검증된 VM/SystemFontCatalog 가 맡는다.
    // 한계: family.Source 는 글꼴의 '불변(영문) 이름'이라 한글 글꼴이 "Malgun Gothic" 처럼 영문명으로 보인다
    // (한글 표시명 "맑은 고딕" 은 추천 목록에 따로 넣어 맨 앞에 있음). 한글 표시명 전체 노출(family.FamilyNames[ko-kr])은 후속.
    private void EnsureInstalledFontsMergedOnce()
    {
        if (_fontsMergedOnce)
        {
            return;
        }

        _fontsMergedOnce = true;
        var installed = System.Windows.Media.Fonts.SystemFontFamilies.Select(family => family.Source);
        _viewModel.MergeInstalledFonts(installed);
    }

    // 좌측 브라우저가 항상 보이므로 곡 목록을 1회 채운다. 시작 시(Loaded)와 "라이브러리" 탭 첫 선택 중
    // 먼저 오는 쪽이 로드하고 _libraryLoadedOnce 로 멱등 보장(WPF 는 Loaded 전에 기본 탭 SelectionChanged 를
    // 낼 수 있어 두 진입점이 같은 가드를 공유 — 이벤트 순서와 무관하게 정확히 1회).
    private async Task EnsureLibraryLoadedOnceAsync()
    {
        if (_libraryLoadedOnce || !_viewModel.Library.LoadCommand.CanExecute(null))
        {
            return;
        }

        _libraryLoadedOnce = true;
        await _viewModel.Library.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private async Task EnsureInitialWorshipListLoadedOnceAsync()
    {
        if (_initialWorshipListLoadedOnce)
        {
            return;
        }

        _initialWorshipListLoadedOnce = true;
        await _viewModel.LoadInitialSelectedWorshipListIfQueueEmptyAsync().ConfigureAwait(true);
    }

    private async Task EnsureBibleLoadedOnceAsync()
    {
        if (_bibleLoadedOnce)
        {
            return;
        }

        await _viewModel.Bible.LoadAsync().ConfigureAwait(true);
        _bibleLoadedOnce = _viewModel.Bible.Versions.Count > 0;
    }

    private async Task EnsureSearchLoadedOnceAsync(MainViewModel viewModel)
    {
        if (_searchLoadedOnce)
        {
            return;
        }

        _searchLoadedOnce = true;
        await viewModel.Search.LoadAsync().ConfigureAwait(true);
    }

    private void EnsureInlinePowerPointLoadedOnce(MainViewModel viewModel)
    {
        if (_powerPointSourceLoadedOnce)
        {
            return;
        }

        _powerPointSourceLoadedOnce = true;
        _inlinePowerPoint = new PowerPointLibraryViewModel(
            new PowerPointLibraryService(),
            path => viewModel.AddPowerPoint(path),
            ResolvePowerPointInitialFolder(),
            _services.GetService<IPowerPointRenderService>(),
            initialListingStyle: ResolveInitialPowerPointListingStyle(),
            listingStyleChanged: SavePowerPointSourceListingStyle,
            sourceFolder: _settings?.Get(AxicultusSettingKeys.PowerPointSourceFolder),
            initialSortOrder: PowerPointSourceSortOrder(), sortOrderChanged: SavePowerPointSortOrder);
        _inlinePowerPoint.RefuseAdd = viewModel.RefuseListEdit;
        PowerPointSourceTab.DataContext = _inlinePowerPoint;
        _inlinePowerPoint.LoadCommand.Execute(null);
    }

    private PowerPointListingStyle ResolveInitialPowerPointListingStyle() =>
        _settings?.Get(AxicultusSettingKeys.PowerPointSourceListingStyle) == (int)PowerPointListingStyle.Preview
            ? PowerPointListingStyle.Preview : PowerPointListingStyle.List;

    private void SavePowerPointSourceListingStyle(PowerPointListingStyle style)
    {
        _settings?.Set(AxicultusSettingKeys.PowerPointSourceListingStyle, (int)style);
    }

    private PowerPointSortOrder PowerPointSourceSortOrder() =>
        _settings?.Get(AxicultusSettingKeys.PowerPointSortByTitle) == true
            ? PowerPointSortOrder.Title : PowerPointSortOrder.HymnNumber;

    private void SavePowerPointSortOrder(PowerPointSortOrder order)
    {
        if (PowerPointSourceSortOrder() != order)
            _settings?.Set(AxicultusSettingKeys.PowerPointSortByTitle, order == PowerPointSortOrder.Title);
        if (_inlinePowerPoint is { } tab && tab.SortOrder != order)
            tab.SortOrder = order;
    }

    private void EnsureInlineInfoScreenLoadedOnce(MainViewModel viewModel)
    {
        if (_infoScreenSourceLoadedOnce)
        {
            return;
        }

        _infoScreenSourceLoadedOnce = true;
        _inlineInfoScreens = new InfoScreenSourceViewModel(
            _services.GetRequiredService<IInfoScreenStore>(),
            selection => viewModel.AddTextItem(selection.Text, selection.Options) is not null);
        InfoScreenSourceTab.DataContext = _inlineInfoScreens;
        _inlineInfoScreens.LoadCommand.Execute(null);
    }

    private void EnsureInlineMediaLoadedOnce(MainViewModel viewModel)
    {
        if (_mediaSourceLoadedOnce)
        {
            return;
        }

        _mediaSourceLoadedOnce = true;
        _inlineMedia = new MediaLibraryViewModel(
            new MediaLibraryService(_settings?.Current.General.WorkingFolder),
            path => viewModel.AddMedia(path),
            ResolveMediaInitialFolder(), sourceFolder: _settings?.Get(AxicultusSettingKeys.MediaSourceFolder));
        _inlineMedia.RefuseAdd = viewModel.RefuseListEdit;
        MediaSourceTab.DataContext = _inlineMedia;
        _inlineMedia.LoadCommand.Execute(null);
    }

    private void EnsureInlineImageLoadedOnce(MainViewModel viewModel)
    {
        if (_imageSourceLoadedOnce)
        {
            return;
        }

        _imageSourceLoadedOnce = true;
        _inlineImages = new ImageLibraryViewModel(
            new Axicultus.Wpf.Rendering.ImageLibraryService(),
            LoadThumbnail,
            viewModel.ApplyDefaultGalleryImage,
            () => viewModel.ClearOutputBackgroundImageCommand.Execute(null),
            ResolveImageInitialFolder(),
            canApplyItemBackground: () => viewModel.PreviewPanelItem != null,
            applyItemBackgroundAsync: path => viewModel.ApplyPreviewBackgroundAsync(path, WorshipListPanel.QueueList.SelectedItems.OfType<LiveQueueItem>().ToArray()));
        ImagesSourceTab.DataContext = _inlineImages;
        _inlineImages.LoadCommand.Execute(null);
    }

    private void EnsureInlinePraiseBookLoadedOnce(MainViewModel viewModel)
    {
        if (_praiseBookSourceLoadedOnce)
        {
            return;
        }

        _praiseBookSourceLoadedOnce = true;
        _inlinePraiseBook = CreatePraiseBookIndexViewModel(viewModel);
        PraiseBookTab.DataContext = _inlinePraiseBook;
    }

    private async Task EnsureInlinePraiseBookLoadedOnceAsync(MainViewModel viewModel)
    {
        EnsureInlinePraiseBookLoadedOnce(viewModel);
        await RestoreInlinePraiseBookSelection().ConfigureAwait(true);
    }

    private async Task RestoreInlinePraiseBookSelection()
    {
        if (_inlinePraiseBookSelectionRestored || _inlinePraiseBook is null)
        {
            return;
        }

        _inlinePraiseBookSelectionRestored = true;
        var savedName = ResolveInitialPraiseBookName();
        if (string.IsNullOrWhiteSpace(savedName) && _inlinePraiseBook.SavedBooks.Count > 0)
        {
            savedName = _inlinePraiseBook.SavedBooks[0];
        }

        if (string.IsNullOrWhiteSpace(savedName))
        {
            return;
        }

        var actualName = _inlinePraiseBook.SavedBooks.FirstOrDefault(name =>
            string.Equals(name, savedName, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(actualName))
        {
            return;
        }

        _suppressInlinePraiseBookSelectionChanged = true;
        try
        {
            InlinePraiseBookSavedBooksCombo.SelectedItem = actualName;
        }
        finally
        {
            _suppressInlinePraiseBookSelectionChanged = false;
        }

        await OpenInlinePraiseBookByNameAsync(actualName, persistSelection: false).ConfigureAwait(true);
    }

    private string ResolvePowerPointInitialFolder()
    {
        var workingFolder = _services.GetRequiredService<ISettingsService>().Current.General.WorkingFolder;
        var powerPointFolder = !string.IsNullOrWhiteSpace(workingFolder)
            ? Path.Combine(workingFolder, "Powerpoint")
            : string.Empty;

        return !string.IsNullOrWhiteSpace(powerPointFolder) && Directory.Exists(powerPointFolder) ? powerPointFolder
            : !string.IsNullOrWhiteSpace(workingFolder) && Directory.Exists(workingFolder) ? workingFolder
            : UserFolders.Get(Environment.SpecialFolder.MyDocuments);
    }

    private string ResolveMediaInitialFolder()
    {
        var settings = _services.GetRequiredService<ISettingsService>();
        var mediaDir = settings.Get(AxicultusSettingKeys.MediaDirectory);
        var workingFolder = settings.Current.General.WorkingFolder;
        var mediaFolder = !string.IsNullOrWhiteSpace(workingFolder)
            ? Path.Combine(workingFolder, "Media")
            : string.Empty;

        return !string.IsNullOrWhiteSpace(mediaDir) && Directory.Exists(mediaDir) ? mediaDir
            : !string.IsNullOrWhiteSpace(mediaFolder) && Directory.Exists(mediaFolder) ? mediaFolder
            : !string.IsNullOrWhiteSpace(workingFolder) && Directory.Exists(workingFolder) ? workingFolder
            : UserFolders.Get(Environment.SpecialFolder.MyDocuments);
    }

    private string ResolveImageInitialFolder()
    {
        var workingFolder = _services.GetRequiredService<ISettingsService>().Current.General.WorkingFolder;
        var imagesFolder = !string.IsNullOrWhiteSpace(workingFolder)
            ? Path.Combine(workingFolder, "Images")
            : string.Empty;

        return !string.IsNullOrWhiteSpace(imagesFolder) && Directory.Exists(imagesFolder) ? imagesFolder
            : !string.IsNullOrWhiteSpace(workingFolder) && Directory.Exists(workingFolder) ? workingFolder
            : UserFolders.Get(Environment.SpecialFolder.MyPictures);
    }

    private string ResolveSettingsTemplateInitialFolder()
    {
        var workingFolder = _services.GetRequiredService<ISettingsService>().Current.General.WorkingFolder;
        var templatesFolder = !string.IsNullOrWhiteSpace(workingFolder)
            ? Path.Combine(workingFolder, "Admin", "Templates", "SettingsTemplates")
            : string.Empty;

        return !string.IsNullOrWhiteSpace(templatesFolder) && Directory.Exists(templatesFolder) ? templatesFolder
            : !string.IsNullOrWhiteSpace(workingFolder) && Directory.Exists(workingFolder) ? workingFolder
            : UserFolders.Get(Environment.SpecialFolder.MyDocuments);
    }

    private PraiseBookIndexViewModel CreatePraiseBookIndexViewModel(MainViewModel viewModel)
    {
        var entries = viewModel.Library.Songs
            .Select(song => new PraiseBookIndexEntry(song.Title, song.SongNumber, song.SongId))
            .ToList();

        return new PraiseBookIndexViewModel(
            _services.GetRequiredService<IPraiseBookIndexService>(),
            _services.GetRequiredService<IPraiseBookStore>(),
            entries,
            initialWordCountSort: ResolveInitialPraiseBookWordCountSort(),
            wordCountSortChanged: SavePraiseBookCjkGroupStyle);
    }

    private bool ResolveInitialPraiseBookWordCountSort() =>
        _settings?.Get(AxicultusSettingKeys.PraiseBookCjkGroupStyle) == (int)PraiseBookSortMode.WordCount;

    private void SavePraiseBookCjkGroupStyle(bool isWordCountSortEnabled)
    {
        _settings?.Set(
            AxicultusSettingKeys.PraiseBookCjkGroupStyle,
            isWordCountSortEnabled ? (int)PraiseBookSortMode.WordCount : (int)PraiseBookSortMode.Alpha);
    }

    private string ResolveInitialPraiseBookName() =>
        _settings?.Get(AxicultusSettingKeys.CurrentPraiseBookName) ?? string.Empty;

    private void SaveCurrentInlinePraiseBookName(string name)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            _settings?.Set(AxicultusSettingKeys.CurrentPraiseBookName, name.Trim());
        }
    }

    private void CommandPaletteOverlay_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // 레이아웃·렌더 후 포커스를 줘야 확실히 잡힌다(Input 우선순위로 디스패치).
            Dispatcher.BeginInvoke(
                () =>
                {
                    CommandPaletteSearchBox.Focus();
                    CommandPaletteSearchBox.SelectAll();
                },
                DispatcherPriority.Input);
        }
    }

    // 바깥 반투명 영역을 직접 클릭하면 팔레트를 닫는다(안쪽 패널 클릭은 OriginalSource 가 자식이라 무시).
    private void CommandPaletteOverlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, CommandPaletteOverlay))
        {
            _viewModel.CommandPalette.Close();
        }
    }

    // 결과 항목 더블클릭 = 실행(키보드 Enter 와 동일 경로).
    private void CommandPaletteResults_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        => _viewModel.CommandPalette.ExecuteSelectedCommand();

    // 명령 팔레트 검색창 키 처리: ↓/↑ 선택 이동, Enter 실행, Esc 닫기(로직은 VM 에 위임).
    private void CommandPaletteSearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var palette = _viewModel.CommandPalette;
        switch (e.Key)
        {
            case Key.Down:
                palette.SelectNext();
                e.Handled = true;
                break;
            case Key.Up:
                palette.SelectPrevious();
                e.Handled = true;
                break;
            case Key.Enter:
                palette.ExecuteSelectedCommand();
                e.Handled = true;
                break;
            case Key.Escape:
                palette.Close();
                e.Handled = true;
                break;
        }
    }

    // VM 의 자동 회전 상태/간격 변화를 받아 타이머를 시작·정지·재설정한다.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsShowRunning))
        {
            if (_wasShowRunning && !_viewModel.IsShowRunning) StopLocalLiveDevices();
            _wasShowRunning = _viewModel.IsShowRunning;
            _powerPointPositionTimer.IsEnabled = _viewModel.Session.Current is { State: LiveState.Active, PptPath.Length: > 0 };
        }
        if (e.PropertyName == nameof(MainViewModel.CurrentWorshipListName) && _captionConsole == null)
            _services.GetService<Captions.CaptionSession>()?.BeginPlan(_viewModel.CurrentWorshipListName);
        if (e.PropertyName is nameof(MainViewModel.PreviewPanelItem) or nameof(MainViewModel.AudiencePlacement) or nameof(MainViewModel.SampleScreenHeight)) RefreshSample(true);
        if (e.PropertyName is nameof(MainViewModel.OutputPanelItem) or nameof(MainViewModel.OutputScreenStatus) or nameof(MainViewModel.AudiencePlacement) or nameof(MainViewModel.SampleScreenHeight)) RefreshSample(false);
        // a075: the pictures draw the sample's own text, so a new page is a new sample.
        if (e.PropertyName == nameof(MainViewModel.PreviewLyricsText)) RefreshSample(true);
        if (e.PropertyName == nameof(MainViewModel.OutputLyricsText)) RefreshSample(false);
        if (e.PropertyName == nameof(MainViewModel.IsItemSettingsPanelShown) && IsLoaded)
        {
            double picture = ClassicOutputHolder.ActualHeight; // (the size before the fold)
            bool open = _viewModel.IsItemSettingsPanelShown;
            if (!open) KeepRowsBeforeFold(); // a080
            PlaceNextStrip(); // a079: before the refit, the live column takes or gives the strip's height
            if (open && !RestoreRowsBeforeFold()) RefitOutputPictureSoon(); // a066
            else if (!open) KeepOutputPictureSoon(picture); // a080
        }
        if (e.PropertyName == nameof(MainViewModel.ItemSettingsPanelWidth) && IsLoaded) FitItemSettingsWidth(); // a118
        ApplyPeek(e.PropertyName);
        NextSlides_PropertyChanged(e.PropertyName); // a066
        if (e.PropertyName == nameof(MainViewModel.IsLivePictureShown)) ApplyLivePicture(); // a079
        if (e.PropertyName is nameof(MainViewModel.IsAutoRotating) or nameof(MainViewModel.AutoRotateIntervalSeconds))
        {
            SyncAutoRotateTimer();
        }
    }

    private void OnSessionChangedForSample(object? sender, LiveSessionChangedEventArgs e) => RefreshSample(false);

    private void RefreshSample(bool preview)
    {
        var sample = preview ? PreviewSample : OutputSample;
        var item = preview ? _viewModel.PreviewPanelItem : _viewModel.OutputItem;
        if (item != null && (preview || _viewModel.Session.Current.State == LiveState.Off))
            item = preview ? _viewModel.ProjectPreviewLyricsPage(item, _viewModel.LyricsPageIndex) : _viewModel.ProjectLyricsPage(item, item.LyricsPageIndex);
        var snapshot = !preview && _viewModel.Session.Current.State != LiveState.Off
            ? _viewModel.Session.Current
            : SampleSnapshot(item);
        // While live, a change raises several of the triggers for the same snapshot: the scene is rebuilt once.
        if (!preview && ReferenceEquals(snapshot, _outputSampleSnapshot) && sample.Output == _viewModel.AudienceState) return;
        FitSample(sample);
        sample.ApplySession(snapshot);
        if (!preview) _outputSampleSnapshot = snapshot;
    }

    private LiveSessionSnapshot? _outputSampleSnapshot;

    // A page drawn as the preview draws it (also the next slides', MainWindow.LiveView.NextSlides.cs).
    private static LiveSessionSnapshot SampleSnapshot(LiveQueueItem? item)
        => item is null ? LiveSessionSnapshot.Off with { State = LiveState.Active }
            : LiveSessionService.CreateSnapshot(LiveSessionSnapshot.Off,
                item.UseIndividualFormatting ? item : item with { FormatData = null }, string.Empty, LiveState.Active, false, false);

    // The sample screen is the output as it is or would open (a075): laid out at its size, drawn smaller.
    private void FitSample(OutputWindowViewModel sample)
    {
        var output = _viewModel.AudienceState;
        if (sample.Output != output) sample.ApplyOutput(output);
    }

    private void SyncAutoRotateTimer()
    {
        if (_viewModel.IsAutoRotating)
        {
            // 간격은 설정 범위(2~600초)에서 오므로 안전하지만 방어적으로 최소 1초 보장.
            _autoRotateTimer.Interval = TimeSpan.FromSeconds(Math.Max(1, _viewModel.AutoRotateIntervalSeconds));
            _autoRotateTimer.Start();
        }
        else
        {
            _autoRotateTimer.Stop();
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        // a118, a119: before every other use of Esc (the show, a video, the caption tab's line).
        if (CancelHandleDrag(e))
        {
            e.Handled = true;
            return;
        }

        // 명령 팔레트가 열려 검색 중이면 전역 단축키를 막는다 — 검색어에 단축키 조합(예: Ctrl+B)이
        // 섞여 백그라운드에서 위험 명령이 실행되는 사고 방지(code-review MINOR). 팔레트 키는 검색창이 처리.
        if (_viewModel.CommandPalette.IsOpen)
        {
            return;
        }

        // a066: a held F11 / Shift+F11 sends once (each press sends and moves on); Esc closes a peek before it stops the
        // media; Ctrl+[ and Ctrl+] collapse or pin the preview and the panel, also from a text box (MainWindow.LiveView.Peek.cs).
        if (e.IsRepeat && e.Key == Key.F11)
        {
            e.Handled = true;
            return;
        }
        // a116: a held Esc is one press (it closes a video, and does not end the show with its repeats); so is Ctrl+M.
        if (e.IsRepeat && _shortcuts.ActsOncePerPress(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }
        if (TryHandlePeekKey(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }

        if (CaptionTabKey(e))
        {
            return;
        }

        if (TryFocusUnifiedSearch(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }
        // The unified search box's own keys (MainWindow.LiveView.cs): its Esc closes the search, it does not end the show.
        if (Main_UnifiedSearch.IsKeyboardFocusWithin && e.Key is Key.Escape or Key.Enter or Key.Up or Key.Down)
        {
            return;
        }

        if (FolderTitleFilterBox?.IsKeyboardFocusWithin == true && Keyboard.Modifiers == ModifierKeys.None
            && HandleFolderFilterKey(e.Key))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None
            && !KeepsItsEscape(Keyboard.FocusedElement) && _shortcuts.TryInvoke(MainCommandIds.EndShow))
        {
            e.Handled = true;
            return;
        }
        // 미디어 키(Space/Enter/S/M): a116, only for a video on the audience screen, or a sound file with no show. Else they stay ordinary keys.
        if (TryHandleMediaPlayerKey(e))
        {
            e.Handled = true;
            return;
        }
        if (IsShowArrow(e.Key))
        {
            e.Handled = true;
            return;
        }

        // FrmMain 의 flowLayoutPreviewPowerPoint/flowLayoutOutputPowerPoint_KeyUp 대응:
        // PPT 썸네일 영역에 포커스가 있으면 방향키/Space/Home/End 는 전역 Space/F 단축키보다
        // 해당 Preview/Output 슬라이드 네비게이션으로 먼저 처리한다.
        if (_services.GetService<Captions.ObsOperator>()?.TrySceneShortcut(e) == true)
        {
            e.Handled = true;
            return;
        }
        if (TryHandlePreviewOutputPowerPointKey(e))
        {
            e.Handled = true;
            return;
        }

        // FrmMain 의 PreviewInfo_KeyUp/OutputInfo_KeyUp 대응:
        // 오른쪽 Preview/Output 가사·큰 화면 표면에 포커스가 있으면 절 키와 이전/다음 키를
        // 해당 표면의 대상(Preview=선택 항목, Output=라이브 항목)으로 먼저 라우팅한다.
        if (TryHandleFocusedPreviewOutputLyricsKey(e))
        {
            e.Handled = true;
            return;
        }

        // 절 점프 숫자/문자 키(레거시 PreviewBtnVerse 1~9·c·b 등) — 텍스트 입력 중이 아니고 수식 키가 없을 때만.
        // 검색창·공지문구·글꼴명 입력에 "1"·"c" 를 칠 때 절이 점프하는 사고를 막기 위해 포커스가 입력 컨트롤이면 건너뛴다.
        if (TryHandleVerseJumpKey(e))
        {
            e.Handled = true;
            return;
        }

        // FrmMain focus safety: while the operator is typing in QuickFind, Bible lookup,
        // live message, or editable setting fields, global live shortcuts must not fire.
        // The camera captions' keys (F6 and F2, unless the user gave them others) work while a caption is typed too, and
        // so do the sound file's (Ctrl+M, Ctrl+Shift+M).
        var pressed = e.Key == Key.System ? e.SystemKey : e.Key;
        if (IsTextInputFocused() && _shortcuts.IsCommandGesture(pressed, Keyboard.Modifiers, MainCommandIds.CaptionToggle, MainCommandIds.CaptionTab,
                MainCommandIds.SoundPlayPause, MainCommandIds.SoundStop)
            && _shortcuts.TryHandle(pressed, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }

        if (IsTextInputFocused() && !IsMenuShortcut(e.Key, Keyboard.Modifiers))
        {
            return;
        }

        if (e.Key == Key.Space && Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase)
            return;

        if (_shortcuts.TryHandle(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    private bool IsShowArrow(Key key) => key is Key.Up or Key.Down && !_viewModel.CommandPalette.IsOpen
        && !IsTextInputFocused() && _shortcuts.IsGlobalGesture(key, Keyboard.Modifiers);

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        if (!CaptionTabKey(e) && IsShowArrow(e.Key)) e.Handled = _shortcuts.TryHandle(e.Key, Keyboard.Modifiers);
    }

    // The WinForms menu strip handles these accelerators even when Quick Find owns focus.
    internal static bool IsMenuShortcut(Key key, ModifierKeys modifiers) => modifiers switch
    {
        ModifierKeys.None => key is Key.F1 or Key.F3 or Key.F5 or Key.F9 or Key.F11 or Key.F12,
        ModifierKeys.Control => key == Key.F,
        ModifierKeys.Shift => key == Key.F11, // send the previous item (a065)
        _ => false,
    };

    private bool TryHandlePreviewOutputPowerPointKey(KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if (!AllowsFrmMainVerseKeyModifiers(modifiers) || IsTextInputFocused())
        {
            return false;
        }

        if (ClassicPreviewPowerPointThumbnailGrid.IsKeyboardFocusWithin || ClassicPreviewPowerPointSurface.IsKeyboardFocusWithin)
        {
            return TryExecutePreviewPowerPointKey(RemapNavigationKey(e.Key, _viewModel.AlternateKeyboard), modifiers);
        }

        if (ClassicOutputThumbnailGrid.IsKeyboardFocusWithin || ClassicOutputPowerPointSurface.IsKeyboardFocusWithin)
        {
            return TryExecuteOutputPowerPointKey(RemapNavigationKey(e.Key, _viewModel.AlternateKeyboard), modifiers);
        }

        return false;
    }

    private bool TryHandleFocusedPreviewOutputLyricsKey(KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if (!AllowsFrmMainVerseKeyModifiers(modifiers) || IsTextInputFocused())
        {
            return false;
        }

        var key = RemapNavigationKey(e.Key, _viewModel.AlternateKeyboard);
        if (IsOutputLyricsKeyboardFocusWithin())
        {
            return TryExecuteOutputLyricsKey(key, modifiers);
        }

        if (IsPreviewLyricsKeyboardFocusWithin())
        {
            return TryExecutePreviewLyricsKey(key, modifiers);
        }

        return false;
    }

    internal static Key RemapNavigationKey(Key key, bool alternate) => alternate ? key switch
    {
        Key.Home => Key.Left, Key.PageUp => Key.Up, Key.PageDown => Key.Down, Key.End => Key.Right,
        Key.Left => Key.Home, Key.Up => Key.PageUp, Key.Down => Key.PageDown, Key.Right => Key.End,
        _ => key,
    } : key;

    private bool IsPreviewLyricsKeyboardFocusWithin()
        => ClassicPreviewInfo.IsKeyboardFocusWithin;

    private bool IsOutputLyricsKeyboardFocusWithin()
        => ClassicOutputInfo.IsKeyboardFocusWithin
            || flowLayoutOutputLyrics.IsKeyboardFocusWithin
            || ClassicOutputVisualSurface.IsKeyboardFocusWithin
            || ClassicOutputMediaSurface.IsKeyboardFocusWithin
            || ClassicOutputSlidePane.IsKeyboardFocusWithin
            || nextSlidesScroll.IsKeyboardFocusWithin // (in the pane until a076 moved it under the whole column)
            || ClassicOutputHolder.IsKeyboardFocusWithin
            || ClassicOutputBack.IsKeyboardFocusWithin
            || ClassicOutputLargeSlideImage.IsKeyboardFocusWithin;

    private bool TryExecutePreviewLyricsKey(Key key, ModifierKeys modifiers)
    {
        // a116: a media row has no pages to turn. The media page's buttons put the keyboard here: Space stays the show's.
        if (key == Key.Space && _viewModel.IsShowRunning && _viewModel.PreviewPanelItem?.Kind == LiveItemKinds.Media) return false;
        if (TryExecuteVerseJumpKey(key, modifiers, _viewModel.JumpToLyricsSectionCommand))
        {
            return true;
        }

        switch (key)
        {
            case Key.G:
                ExecuteCommand(_viewModel.ToggleGapItemOptionCommand);
                return true;

            case Key.J:
                ExecuteCommand(_viewModel.JumpToNextNonRotatePreviewItemCommand);
                return true;

            case Key.Left:
                _viewModel.GoToPreviewLyricsPageCommand.Execute(0);
                return true;
            case Key.Right:
                ExecuteCommand(_viewModel.GoToLastPreviewLyricsPageCommand);
                return true;
            case Key.PageUp:
                ExecuteCommand(_viewModel.PreviousPreviewItemCommand);
                return true;
            case Key.PageDown:
            case Key.Tab:
                ExecuteCommand(_viewModel.NextPreviewItemCommand);
                return true;
            case Key.Home:
                ExecuteCommand(_viewModel.FirstPreviewItemCommand);
                return true;

            case Key.End:
                ExecuteCommand(_viewModel.LastPreviewItemCommand);
                return true;
        }

        return TryExecuteLyricsPageKey(
            key,
            _viewModel.PreviousLyricsPageCommand,
            _viewModel.NextLyricsPageCommand);
    }

    private bool TryExecuteOutputLyricsKey(Key key, ModifierKeys modifiers)
    {
        if (TryExecuteVerseJumpKey(key, modifiers, _viewModel.JumpToOutputLyricsSectionCommand))
        {
            return true;
        }

        switch (key)
        {
            case Key.G:
                ExecuteCommand(_viewModel.ToggleGapItemOptionCommand);
                return true;

            case Key.Left:
                _viewModel.GoToOutputLyricsPageCommand.Execute(0);
                return true;
            case Key.Right:
                ExecuteCommand(_viewModel.GoToLastOutputLyricsPageCommand);
                return true;
            case Key.PageUp:
                ExecuteCommand(_viewModel.PreviousOutputItemCommand);
                return true;
            case Key.PageDown:
            case Key.Tab:
                ExecuteCommand(_viewModel.NextOutputItemCommand);
                return true;
            case Key.Home:
                ExecuteCommand(_viewModel.FirstOutputItemCommand);
                return true;

            case Key.End:
                ExecuteCommand(_viewModel.LastOutputItemCommand);
                return true;
        }

        return TryExecuteLyricsPageKey(
            key,
            _viewModel.PreviousOutputSlideCommand,
            _viewModel.NextOutputSlideCommand);
    }

    // FrmLaunchShow.ItemKeyPressed: when the audience window has the focus (single monitor) the show keys it does
    // not handle itself act on the live item, as they do with the focus in the output area of this window.
    private bool HandleOutputWindowKey(Key key, ModifierKeys modifiers)
    {
        if (TryHandleMediaPlayerKey(key)) return true;

        if (AllowsFrmMainVerseKeyModifiers(modifiers))
        {
            var mapped = RemapNavigationKey(key, _viewModel.AlternateKeyboard);
            if (_viewModel.Session.Current.PptPath is { Length: > 0 }
                ? TryExecuteOutputPowerPointKey(mapped, modifiers)
                : TryExecuteOutputLyricsKey(mapped, modifiers))
            {
                return true;
            }

            if (modifiers == ModifierKeys.None && _viewModel.OutputShowKeyCommand(key) is { } toggle)
            {
                if (toggle.CanExecute(null)) toggle.Execute(null);
                return true;
            }
        }

        // F1, F3, F5 and the other shell shortcuts.
        return _shortcuts.TryHandle(key, modifiers);
    }

    private static bool TryExecuteVerseJumpKey(
        Key key,
        ModifierKeys modifiers,
        CommunityToolkit.Mvvm.Input.IRelayCommand<string> command)
    {
        var label = VerseJumpKeyMap.MapKeyToLabel(key, modifiers);
        if (label is null)
        {
            return false;
        }

        if (command.CanExecute(label))
        {
            command.Execute(label);
        }

        // 포커스된 Output 영역에서 없는 절 키를 눌러도 전역 Preview 절 점프로 흘러가면 안 된다.
        return true;
    }

    private static bool AllowsFrmMainVerseKeyModifiers(ModifierKeys modifiers)
        => (modifiers & ~ModifierKeys.Shift) == ModifierKeys.None;

    private static bool TryExecuteLyricsPageKey(
        Key key,
        CommunityToolkit.Mvvm.Input.IRelayCommand previousCommand,
        CommunityToolkit.Mvvm.Input.IRelayCommand nextCommand)
    {
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase && key == Key.Space)
        {
            return false;
        }

        switch (key)
        {
            case Key.Up:
                if (previousCommand.CanExecute(null))
                {
                    previousCommand.Execute(null);
                }

                return true;

            case Key.Down:
            case Key.Space:
                if (nextCommand.CanExecute(null))
                {
                    nextCommand.Execute(null);
                }

                return true;

            default:
                return false;
        }
    }

    private bool TryExecutePreviewPowerPointKey(Key key, ModifierKeys modifiers)
    {
        switch (key)
        {
            case Key.Up:
                if (_viewModel.PreviousSlideCommand.CanExecute(null))
                {
                    _viewModel.PreviousSlideCommand.Execute(null);
                }

                return true;

            case Key.Down:
                if (_viewModel.NextSlideCommand.CanExecute(null))
                {
                    _viewModel.NextSlideCommand.Execute(null);
                }

                return true;

            case Key.Space:
                ExecutePreviewSlideReplay(_viewModel.PowerPoint.SlideNumber);
                return true;

            case Key.Left:
                ExecutePreviewSlideJump(1);
                return true;

            case Key.Right:
                ExecutePreviewSlideJump(_viewModel.PowerPoint.SlideCount);
                return true;

            case Key.PageUp:
                ExecuteCommand(_viewModel.PreviousPreviewItemCommand);
                return true;

            case Key.PageDown:
            case Key.Tab:
                ExecuteCommand(_viewModel.NextPreviewItemCommand);
                return true;

            case Key.Home:
                ExecuteCommand(_viewModel.FirstPreviewItemCommand);
                return true;

            case Key.End:
                ExecuteCommand(_viewModel.LastPreviewItemCommand);
                return true;

            case Key.A:
                ExecuteCommand(_viewModel.ToggleAutoRotateCommand);
                return true;

            case Key.G:
                ExecuteCommand(_viewModel.ToggleGapItemOptionCommand);
                return true;

            case Key.J:
                ExecuteCommand(_viewModel.JumpToNextNonRotatePreviewItemCommand);
                return true;

            default:
                return TryExecuteVerseJumpKey(key, modifiers, _viewModel.JumpToLyricsSectionCommand);
        }
    }

    private void ExecutePreviewSlideJump(int slideNumber)
    {
        if (_viewModel.GoToSlideCommand.CanExecute(slideNumber))
        {
            _viewModel.GoToSlideCommand.Execute(slideNumber);
        }
    }

    private void ExecutePreviewSlideReplay(int slideNumber)
    {
        if (_viewModel.ReplayPreviewPowerPointSlideCommand.CanExecute(slideNumber))
        {
            _viewModel.ReplayPreviewPowerPointSlideCommand.Execute(slideNumber);
        }
    }

    private bool TryExecuteOutputPowerPointKey(Key key, ModifierKeys modifiers)
    {
        switch (key)
        {
            case Key.Up:
                if (_viewModel.PreviousOutputSlideCommand.CanExecute(null))
                {
                    _viewModel.PreviousOutputSlideCommand.Execute(null);
                }

                return true;

            case Key.Down:
                if (_viewModel.NextOutputSlideCommand.CanExecute(null))
                {
                    _viewModel.NextOutputSlideCommand.Execute(null);
                }

                return true;

            case Key.Space:
                if (!_viewModel.IsShowRunning || !_shortcuts.TryInvoke(MainCommandIds.OutputSpace))
                    ExecuteOutputSlideReplay(_viewModel.OutputPowerPoint.SlideNumber);
                return true;

            case Key.Left:
                ExecuteOutputSlideJump(1);
                return true;

            case Key.Right:
                ExecuteOutputSlideJump(_viewModel.OutputPowerPoint.SlideCount);
                return true;

            case Key.PageUp:
                ExecuteCommand(_viewModel.PreviousOutputItemCommand);
                return true;

            case Key.PageDown:
            case Key.Tab:
                ExecuteCommand(_viewModel.NextOutputItemCommand);
                return true;

            case Key.Home:
                ExecuteCommand(_viewModel.FirstOutputItemCommand);
                return true;

            case Key.End:
                ExecuteCommand(_viewModel.LastOutputItemCommand);
                return true;

            case Key.Z:
                ExecuteCommand(_viewModel.ToggleOutputReferenceAlertCommand);
                return true;

            case Key.A:
                ExecuteCommand(_viewModel.ToggleAutoRotateCommand);
                return true;

            case Key.G:
                ExecuteCommand(_viewModel.ToggleGapItemOptionCommand);
                return true;

            case Key.J:
                ExecuteCommand(_viewModel.JumpToNextNonRotateOutputItemCommand);
                return true;

            case Key.M:
                ExecuteCommand(_viewModel.PlayOutputMediaCommand);
                return true;

            default:
                return TryExecuteVerseJumpKey(key, modifiers, _viewModel.JumpToOutputLyricsSectionCommand);
        }
    }

    private void ExecuteOutputSlideJump(int slideNumber)
    {
        if (_viewModel.GoToOutputSlideCommand.CanExecute(slideNumber))
        {
            _viewModel.GoToOutputSlideCommand.Execute(slideNumber);
        }
    }

    private void ExecuteOutputSlideReplay(int slideNumber)
    {
        if (_viewModel.ReplayOutputPowerPointSlideCommand.CanExecute(slideNumber))
        {
            _viewModel.ReplayOutputPowerPointSlideCommand.Execute(slideNumber);
        }
    }

    private static void ExecuteCommand(CommunityToolkit.Mvvm.Input.IRelayCommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private static void ExecuteCommand(CommunityToolkit.Mvvm.Input.IAsyncRelayCommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    // 미디어 키 처리: 판단은 MainViewModel.TryHandleMediaKey 가 하고, View 는 포커스 상황만 모아 넘긴다.
    private bool TryHandleMediaPlayerKey(KeyEventArgs e) => TryHandleMediaPlayerKey(e.Key);

    private bool TryHandleMediaPlayerKey(Key key) => _viewModel.TryHandleMediaKey(
        key,
        Keyboard.Modifiers != ModifierKeys.None,
        IsTextInputFocused() || KeepsItsEscape(Keyboard.FocusedElement),
        Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase);

    // 절 점프 키 처리: 수식 키 없음 + 텍스트 입력에 포커스 없음 + 매핑된 라벨이 현재 곡에 존재할 때만 점프.
    private bool TryHandleVerseJumpKey(KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if (!AllowsFrmMainVerseKeyModifiers(modifiers) || IsTextInputFocused())
        {
            return false;
        }

        var label = VerseJumpKeyMap.MapKeyToLabel(e.Key, modifiers);
        if (label is null || !_viewModel.JumpToLyricsSectionCommand.CanExecute(label))
        {
            return false;
        }

        _viewModel.JumpToLyricsSectionCommand.Execute(label);
        return true;
    }

    private void ClassicKeyboardSurface_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (sender is UIElement element && !element.IsKeyboardFocusWithin)
        {
            element.Focus();
        }
    }

    // a076: the next slides' row, under the whole output column since a076: a press on its empty space puts the keyboard
    // in the live pane as when the row was in it (not under the caption tab, which keeps the keyboard).
    private void NextSlidesScroll_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (OutputSplit.IsVisible) ClassicKeyboardSurface_MouseDown(ClassicOutputSlidePane, e);
    }

    private void FlowLayoutPreviewLyrics_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        FocusPreviewArea();
        ExecuteCommand(_viewModel.GoToLastPreviewLyricsPageCommand);
        e.Handled = true;
    }

    private void FlowLayoutOutputLyrics_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        FocusOutputArea();
        ExecuteCommand(_viewModel.GoToLastOutputLyricsPageCommand);
        e.Handled = true;
    }

    private void FocusPreviewArea_Click(object sender, RoutedEventArgs e)
        => FocusPreviewArea();

    private void MediaPosition_DragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e)
        => _viewModel.Media.BeginPageDrag();

    private void MediaPosition_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
        => _viewModel.Media.EndPageDrag(e.Canceled);

    private void FocusOutputArea_Click(object sender, RoutedEventArgs e)
        => FocusOutputArea();

    private void FocusPreviewArea()
    {
        if (!TryFocusClassicSurface(ClassicPreviewInfo) && !TryFocusClassicSurface(ClassicPreviewPowerPointSurface))
        {
            TryFocusClassicSurface(MediaPageSurface);
        }
    }

    private void FocusOutputArea()
    {
        if (!TryFocusClassicSurface(ClassicOutputInfo))
        {
            TryFocusClassicSurface(ClassicOutputSlidePane);
        }
    }

    private static bool TryFocusClassicSurface(UIElement element)
    {
        if (!element.Focusable || !element.IsVisible)
        {
            return false;
        }

        return element.Focus();
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is System.Windows.Controls.Primitives.ButtonBase)
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    // 텍스트 입력 컨트롤(텍스트박스·편집 가능 콤보)에 포커스가 있으면 true — 절 점프 키·미디어 키가 타이핑을 가로채지 않게 한다(공용).
    // (버튼 포커스 가드는 미디어 키 라우터가 따로 본다 — Space/Enter 가 포커스된 버튼을 눌러야 하므로.)
    // 주의: 메인 창엔 현재 PasswordBox·편집 가능 DataGrid 가 없다(검증됨). 나중에 추가하면
    // PasswordBox(TextBoxBase 비상속) 등을 여기 조건에 더해야 숫자/문자 입력이 절 점프에 가로채이지 않는다.
    private static bool IsTextInputFocused()
        => Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase
            or System.Windows.Controls.ComboBox { IsEditable: true };

    // a116: what is typed into, and an open menu or list, keep Esc and the media keys: Esc there must not end the show.
    // A read-only text (the Bible passage) is typed into by nobody.
    internal static bool KeepsItsEscape(IInputElement? focused)
        => focused is System.Windows.Controls.Primitives.TextBoxBase { IsReadOnly: false }
            or System.Windows.Controls.ComboBox { IsEditable: true }
            or System.Windows.Controls.ComboBoxItem
            or System.Windows.Controls.MenuItem
            or System.Windows.Controls.Primitives.MenuBase;

    // a086: the six source tabs share the strip's width, as FrmMain's (FitSourceTabs; operator 2026-12-13: too narrow to hit).
    // A strip too narrow for the longest name: each tab its name's width again, in rows (a044).
    private void WatchSourceTabs()
    {
        LeftBrowserTabs.SizeChanged += (_, _) => FitSourceTabs();
        foreach (var tab in LeftBrowserTabs.Items.OfType<TabItem>())
            if (tab.Header is FrameworkElement header) header.SizeChanged += (_, _) => FitSourceTabs(); // (another language)
        FitSourceTabs();
    }

    private void FitSourceTabs()
    {
        var tabs = LeftBrowserTabs.Items.OfType<TabItem>().Where(tab => tab.Visibility == Visibility.Visible).ToArray();
        if (tabs.Length == 0 || LeftBrowserTabs.ActualWidth <= 0) return;
        double share = Math.Floor((LeftBrowserTabs.ActualWidth - 6) / tabs.Length); // (the track's side borders and padding)
        double longest = tabs.Max(tab => (tab.Header as FrameworkElement)?.DesiredSize.Width ?? 0) + tabs[0].Padding.Left + tabs[0].Padding.Right + 2;
        foreach (var tab in tabs) tab.Width = share >= longest ? share : double.NaN;
    }

    // 라이브러리 탭을 처음 선택할 때 한 번 자동 로드(시작 비용 회피 — 시작 시점엔 DB 를 읽지 않음).
    private async void LeftBrowserTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // TabControl.SelectionChanged 는 내부 Selector(ListBox/ComboBox) 선택에서도 버블링되므로,
        // 탭 컨트롤 자신의 변경만 처리한다.
        if (!ReferenceEquals(e.OriginalSource, sender))
        {
            return;
        }

        if (sender is not TabControl { SelectedItem: TabItem tab }
            || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        // 헤더 문구·다국어 변경에 견고하도록 Tag 로 식별(Header 리터럴 의존 회피). 탭별 1회 자동 로드.
        _quickFindRequest++;
        if (!ReferenceEquals(tab, SearchSourceTab) && SearchSourceTab.Visibility == Visibility.Visible)
        {
            SearchSourceTab.Visibility = Visibility.Collapsed;
        }

        bool songsOrInfo = tab.Tag is "Folders" or "InfoScreenSource";
        Main_New.IsEnabled = songsOrInfo;
        Main_Edit.IsEnabled = Main_Copy.IsEnabled = Main_Move.IsEnabled = Main_Delete.IsEnabled = songsOrInfo || Equals(tab.Tag, "PowerPointSource");
        switch (tab.Tag)
        {
            case "Folders":
                await EnsureLibraryLoadedOnceAsync().ConfigureAwait(true); // 멱등 — 시작 로드(Loaded)와 동일 가드 공유
                break;
            case "Bibles":
                await EnsureBibleLoadedOnceAsync().ConfigureAwait(true); // 버전·책 로드(작업 폴더 기준). 예외는 VM 내부에서 흡수.
                break;
            case "InfoScreenSource":
                EnsureInlineInfoScreenLoadedOnce(viewModel);
                break;
            case "PowerPointSource":
                EnsureInlinePowerPointLoadedOnce(viewModel);
                break;
            case "ImagesSource":
                EnsureInlineImageLoadedOnce(viewModel);
                break;
            case "MediaSource":
                EnsureInlineMediaLoadedOnce(viewModel);
                break;
            case "Search":
                await EnsureSearchLoadedOnceAsync(viewModel).ConfigureAwait(true);
                break;
        }
    }

    private async void Main_SourceEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string action } || LeftBrowserTabs.SelectedItem is not TabItem { Tag: string source }) return;
        switch (source, action)
        {
            case ("Folders", "Main_New"): Main_New_Click(sender, e); break;
            case ("Folders", "Main_Edit"): await OpenSelectedLibrarySongEditorAsync(_viewModel); break;
            case ("Folders", "Main_Copy"): SongCopy_Click(sender, e); break;
            case ("Folders", "Main_Move"): SongMove_Click(sender, e); break;
            case ("Folders", "Main_Delete"): SongDelete_Click(sender, e); break;
            case ("InfoScreenSource", "Main_New"): OpenNoticeScreen(null); break;
            case ("InfoScreenSource", "Main_Edit"): CMenuInfoScreenFiles_Edit_Click(sender, e); break;
            case ("InfoScreenSource", "Main_Copy"): CMenuInfoScreenFiles_Copy_Click(sender, e); break;
            case ("InfoScreenSource", "Main_Delete"): DeleteInlineInfoScreenSelection(); break;
            case ("InfoScreenSource", "Main_Move"): await MoveInfoScreensAsync(); break;
            case ("PowerPointSource", "Main_Edit"): CMenuPowerPointFiles_Edit_Click(sender, e); break;
            case ("PowerPointSource", "Main_Copy"): CMenuPowerPointFiles_Copy_Click(sender, e); break;
            case ("PowerPointSource", "Main_Delete"): DeleteInlinePowerPointSelection(); break;
            case ("PowerPointSource", "Main_Move"):
                var files = GetInlinePowerPointSelection(GetActivePowerPointList());
                if (files.Count > 0) OpenExternalFileOperationWindow(ExternalFileItemKind.PowerPoint,
                    ExternalFileOperationKind.Move, files.Select(file => file.FilePath));
                break;
        }
    }

    private async Task MoveInfoScreensAsync()
    {
        var screens = GetInlineInfoScreenSelection();
        if (screens.Count == 0) return;
        var root = Path.Combine(_services.GetRequiredService<ISettingsService>().Current.General.WorkingFolder, "InfoScreens");
        var picker = new Microsoft.Win32.OpenFolderDialog
        {
            Title = UiText.Get("MainWindow", "MoveInfoScreensTitle"),
            RootDirectory = root,
            InitialDirectory = SelectedSourceFolder() ?? root
        };
        if (picker.ShowDialog(this) != true) return;
        var store = _services.GetRequiredService<IInfoScreenStore>();
        var moved = new List<string>();
        try
        {
            foreach (var screen in screens)
            {
                var sourceFolder = Path.Combine(root, Path.GetDirectoryName(screen.Name) ?? "");
                if (string.Equals(Path.TrimEndingDirectorySeparator(sourceFolder), Path.TrimEndingDirectorySeparator(picker.FolderName),
                    StringComparison.OrdinalIgnoreCase)) continue;
                string? file = await store.PrepareCopySourceFileAsync(screen.Name, Path.Combine(Path.GetTempPath(), "Axicultus", "InfoScreenCopy"));
                if (file is null) continue;
                string target = ExternalFileOperationService.GetAvailableDestinationPath(file, picker.FolderName);
                File.Copy(file, target, overwrite: false);
                moved.Add(target);
                if (!store.Delete(screen.Name)) { _viewModel.StatusText = UiText.Format("MainWindow", "MoveSourceNotRemoved", screen.Name); break; }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { _viewModel.StatusText = ex.Message; }
        finally { ShowTransferredFiles(ExternalFileItemKind.InfoScreen, moved); }
    }

    private async void Main_New_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        await EnsureLibraryLoadedOnceAsync().ConfigureAwait(true);

        var library = viewModel.Library;
        // Folder 0 holds deleted songs; the editor cannot save a song there (search results clear the folder selection).
        if (library.SelectedFolder is null && library.Folders.FirstOrDefault(folder => folder.FolderNo > 0 && folder.IsEnabled) is { } firstFolder)
        {
            library.SelectedFolder = firstFolder;
        }

        if (library.SelectedFolder is null)
        {
            library.StatusMessage = UiText.Get("MainWindow", "NewSongNeedsFolder");
            viewModel.StatusText = library.StatusMessage;
            return;
        }

        var editorWindow = _services.GetRequiredService<SongEditorWindow>();
        editorWindow.Owner = this;
        if (editorWindow.DataContext is not SongEditorViewModel editorViewModel)
        {
            library.StatusMessage = UiText.Get("MainWindow", "SongEditorInitFailed");
            viewModel.StatusText = library.StatusMessage;
            return;
        }

        await editorViewModel.LoadAsync(library.DatabasePath, library.SelectedFolder, song: null).ConfigureAwait(true);
        if (editorWindow.ShowDialog() != true)
        {
            return;
        }
        RecordSongEdit(editorViewModel);

        await library.LoadAsync().ConfigureAwait(true);
        if (library.SelectFolderByNo(editorViewModel.FolderNo))
        {
            await library.LoadSongsForSelectedFolderAsync().ConfigureAwait(true);
        }

        if (editorViewModel.SongId is int savedSongId)
        {
            library.SelectSongById(savedSongId);
        }
    }

    private async void Main_Edit_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        await EnsureLibraryLoadedOnceAsync().ConfigureAwait(true);
        if (viewModel.Library.SelectedSong is not null)
        {
            await OpenSelectedLibrarySongEditorAsync(viewModel).ConfigureAwait(true);
            return;
        }

        await OpenSelectedWorshipItemEditorAsync(viewModel).ConfigureAwait(true);
    }

    private async void Main_Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            await RefreshActiveSourceAsync(viewModel).ConfigureAwait(true);
        }
    }

    private async Task RefreshActiveSourceAsync(MainViewModel viewModel)
    {
        var tag = LeftBrowserTabs.SelectedItem is TabItem selectedTab ? selectedTab.Tag as string : null;
        switch (tag)
        {
            case "Folders":
                await viewModel.Library.LoadAsync().ConfigureAwait(true);
                break;
            case "Bibles":
                _bibleLoadedOnce = false;
                await EnsureBibleLoadedOnceAsync().ConfigureAwait(true);
                break;
            case "InfoScreenSource":
                EnsureInlineInfoScreenLoadedOnce(viewModel);
                if (_inlineInfoScreens?.LoadCommand.CanExecute(null) == true)
                {
                    _inlineInfoScreens.LoadCommand.Execute(null);
                }
                break;
            case "PowerPointSource":
                EnsureInlinePowerPointLoadedOnce(viewModel);
                if (_inlinePowerPoint?.LoadCommand.CanExecute(null) == true)
                {
                    _inlinePowerPoint.LoadCommand.Execute(null);
                }
                break;
            case "ImagesSource":
                EnsureInlineImageLoadedOnce(viewModel);
                if (_inlineImages?.LoadCommand.CanExecute(null) == true)
                {
                    _inlineImages.LoadCommand.Execute(null);
                }
                break;
            case "MediaSource":
                EnsureInlineMediaLoadedOnce(viewModel);
                if (_inlineMedia?.LoadCommand.CanExecute(null) == true)
                {
                    _inlineMedia.LoadCommand.Execute(null);
                }
                break;
            case "Search":
                _searchLoadedOnce = false;
                await EnsureSearchLoadedOnceAsync(viewModel).ConfigureAwait(true);
                if (!string.IsNullOrWhiteSpace(viewModel.Search.SearchText)
                    && viewModel.Search.SearchSongsCommand.CanExecute(null))
                {
                    await viewModel.Search.SearchSongsCommand.ExecuteAsync(null).ConfigureAwait(true);
                }
                break;
            default:
                if (viewModel.RefreshOutputCommand.CanExecute(null))
                {
                    viewModel.RefreshOutputCommand.Execute(null);
                }
                break;
        }
    }

    private void LibrarySongList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filterSelection is null && !_viewModel.Library.IsRefreshingSongs && sender is ListBox { SelectedItem: SongSummary song } list && list.IsLoaded
            && (list.IsKeyboardFocusWithin || list.IsMouseOver)) _viewModel.PreviewLibrarySong(song);
    }

    private async void Main_Media_Click(object sender, RoutedEventArgs e)
    {
        var source = (LeftBrowserTabs.SelectedItem as TabItem)?.Tag as string;
        var song = source == "Folders" && LibrarySongList.SelectedItems.Count == 1 ? _viewModel.Library.SelectedSong : null;
        var info = source == "InfoScreenSource" && GetInlineInfoScreenSelection() is [var first, ..] ? first : null;
        var store = _services.GetRequiredService<IInfoScreenStore>();
        try
        {
            var screen = info == null ? null : await store.LoadAsync(info.Name);
            if (info != null && screen == null) { _viewModel.StatusText = UiText.Get("MainWindow", "InfoScreenNotFound"); return; }
            string? format = song != null ? song.FormatData : screen != null ? screen.LegacyFormatData : _viewModel.DefaultMediaFormat;
            var options = Media.ItemMediaOptions.Read(format);
            string path = song != null ? options.FileName : screen != null ? screen.MediaPath ?? "" : _viewModel.DefaultMediaPath;
            if (options.Mode < 0 && path.Length > 0) options = options with { Mode = 2, FileName = path };
            var window = new Media.MediaAssignmentWindow(song?.Title ?? info?.Name ?? UiText.Get("MainWindow", "DefaultMediaSettings"),
                options, ResolveMediaInitialFolder(), _viewModel.OutputDisplays, _services.GetService<Media.CameraOwnership>())
                { Owner = this, WorkingFolder = _settings?.Current.General.WorkingFolder };
            if (window.ShowDialog() != true || options == window.Options) return;
            var savedOptions = window.Options;
            if (song != null)
            {
                if (await _viewModel.Library.SaveSongMediaAsync(song, savedOptions.FileName, savedOptions) && _viewModel.Library.SelectedSong is { } saved)
                    _viewModel.PreviewLibrarySong(saved);
                else _viewModel.StatusText = _viewModel.Library.StatusMessage;
            }
            else if (screen != null)
            {
                await store.SaveAsync(info!.Name, screen with
                { MediaPath = savedOptions.FileName, LegacyFormatData = savedOptions.ApplyTo(screen.LegacyFormatData) }, opened: screen);
                _viewModel.StatusText = UiText.Format("NoticeScreenWindow", "Saved", info.Name);
            }
            else _viewModel.SetDefaultMedia(savedOptions.FileName, savedOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Data.Common.DbException)
        { _viewModel.StatusText = ex.Message; }
    }

    private OutputAlertsWindow? _alertsWindow;

    private void Main_Alerts_Click(object sender, RoutedEventArgs e)
    {
        if (_alertsWindow is null)
        {
            _alertsWindow = new OutputAlertsWindow(_viewModel, _services.GetRequiredService<ISettingsService>()) { Owner = this };
            _alertsWindow.Closed += (_, _) => _alertsWindow = null;
            _alertsWindow.Show();
        }
        else
        {
            if (_alertsWindow.WindowState == WindowState.Minimized) _alertsWindow.WindowState = WindowState.Normal;
            _alertsWindow.Activate();
        }
    }

    private void CaptureFilterSelection()
        => _filterSelection = LibrarySongList.SelectedItems.OfType<SongSummary>().Select(song => song.SongId).ToHashSet();

    private void RestoreFilterSelection()
    {
        if (_filterSelection is { Count: > 0 } ids)
            foreach (var song in _viewModel.Library.Songs)
                if (ids.Contains(song.SongId) && !LibrarySongList.SelectedItems.Contains(song))
                    LibrarySongList.SelectedItems.Add(song);
        _filterSelection = null;
    }

    private void FolderSort_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        foreach (var item in menu.Items.OfType<MenuItem>())
            item.IsChecked = Equals(item.Tag, _viewModel.Library.SortMode.ToString());
        menu.IsOpen = true;
    }

    private async void FolderSortChoice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag } && Enum.TryParse<LibrarySortMode>(tag, out var mode))
            await _viewModel.Library.SetBrowserSortAsync(mode);
    }

    private void FlushFolderFilter() => FolderTitleFilterBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

    private void FolderTitleFilter_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => FlushFolderFilter();

    private void ClearFolderFilter_Click(object sender, RoutedEventArgs e)
    {
        FolderTitleFilterBox.Clear();
        FlushFolderFilter();
        FolderTitleFilterBox.Focus();
    }

    private bool HandleFolderFilterKey(Key key)
    {
        if (key == Key.Escape) FolderTitleFilterBox.Clear();
        else if (key != Key.Enter && (key != Key.Down || _shortcuts.IsGlobalGesture(Key.Down, ModifierKeys.None))) return false;
        FlushFolderFilter();
        if (key == Key.Down && LibrarySongList.Items.Count > 0)
        {
            if (LibrarySongList.SelectedIndex < 0) LibrarySongList.SelectedIndex = 0;
            LibrarySongList.ScrollIntoView(LibrarySongList.SelectedItem);
            if (LibrarySongList.ItemContainerGenerator.ContainerFromItem(LibrarySongList.SelectedItem) is ListViewItem item)
                item.Focus();
            else LibrarySongList.Focus();
            if (LibrarySongList.SelectedItem is SongSummary song) _viewModel.PreviewLibrarySong(song);
        }
        return true;
    }

    private void Main_Find_Click(object sender, RoutedEventArgs e) => OpenSearchUsage_Click(sender, e);

    private void FolderJump_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SongFolderSummary folder }) return;
        LeftBrowserTabs.SelectedItem = LeftBrowserTabs.Items.OfType<TabItem>().First(tab => Equals(tab.Tag, "Folders"));
        _viewModel.Library.SelectedFolder = folder;
        LibrarySongList.Focus();
    }

    private async void Main_QuickFind_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        await ExecuteMainQuickFindAsync().ConfigureAwait(true);
    }

    private void Main_QuickFind_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is TextBox editor) editor.SelectAll();
    }

    private async Task ExecuteMainQuickFindAsync()
    {
        if (DataContext is not MainViewModel viewModel || LeftBrowserTabs.SelectedItem is not TabItem tab) return;
        var phrase = Main_QuickFind.Text.Trim();
        Main_QuickFind.Text = phrase;
        if (phrase.Length == 0) return;
        int request = ++_quickFindRequest;
        if (Equals(tab.Tag, "Bibles"))
        {
            await EnsureBibleLoadedOnceAsync();
            if (request != _quickFindRequest || viewModel.Bible.SelectedVersion is null) return;
        }

        if (Main_QuickFind.Items.Count == 0 || !Equals(Main_QuickFind.Items[0], phrase))
        {
            Main_QuickFind.Items.Insert(0, phrase);
            if (Main_QuickFind.Items.Count > 20) Main_QuickFind.Items.RemoveAt(20);
        }
        Main_QuickFind.Text = phrase;
        Main_QuickFind.IsDropDownOpen = false;
        switch (tab.Tag)
        {
            case "Folders":
                await EnsureLibraryLoadedOnceAsync();
                if (!viewModel.Library.IsBrowsingConfiguredDatabase) await viewModel.Library.LoadAsync();
                if (request != _quickFindRequest || !viewModel.Library.IsBrowsingConfiguredDatabase) return;
                var revision = viewModel.Library.BrowserRevision;
                var page = await viewModel.Search.QuickFindAsync(phrase, viewModel.Library.DatabasePath);
                if (request != _quickFindRequest || revision != viewModel.Library.BrowserRevision) return;
                if (page is not null) viewModel.Library.ShowSearchResults(page);
                else viewModel.StatusText = viewModel.Search.StatusMessage;
                break;
            case "Bibles":
                await viewModel.Bible.QuickFindAsync(phrase);
                break;
        }
    }

    // 본문에서 드래그 선택한 구절 범위를 BibleSelection 으로 만들어 예배 순서에 추가(BibleWindow Select_Click 과 동일).
    private async void LeftListTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, sender))
        {
            return;
        }

        if (sender is not TabControl { SelectedItem: TabItem { Tag: "PraiseBook" } }
            || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        await EnsureLibraryLoadedOnceAsync().ConfigureAwait(true);
        await EnsureInlinePraiseBookLoadedOnceAsync(viewModel).ConfigureAwait(true);
    }

    private async void AddBibleVerse_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var selection = ResolveBibleSelectionForAdd(
            viewModel.Bible,
            BiblePassageBox.SelectionStart,
            BiblePassageBox.SelectionLength);
        if (PreviewAndAddBibleSelection(viewModel, selection) is { } added)
        {
            ShowWorshipListTab();
            viewModel.SelectedItem = added;
            if (viewModel.PreviewToLiveCommand.CanExecute(null))
                await viewModel.PreviewToLiveCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
    }

    private async void WorshipListPanel_AddSelectedSourceRequested(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        await AddSelectedSourceToWorshipListAsync(viewModel).ConfigureAwait(true);
    }

    private void WorshipListPanel_ManageWorshipListsRequested(object sender, RoutedEventArgs e)
        => OpenManageWorshipLists_Click(sender, e);

    private void WorshipListPanel_OpenSessionNotesRequested(object sender, RoutedEventArgs e)
        => OpenSessionNotes_Click(sender, e);

    private async void WorshipListPanel_EditSelectedItemRequested(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            await OpenSelectedWorshipItemEditorAsync(viewModel).ConfigureAwait(true);
        }

        e.Handled = true;
    }

    private async Task OpenSelectedWorshipItemEditorAsync(MainViewModel viewModel)
    {
        if (TryGetSelectedWorshipSongId(viewModel.SelectedItem, out _))
        {
            await OpenSelectedWorshipSongEditorAsync(viewModel).ConfigureAwait(true);
            return;
        }

        if (viewModel.SelectedItem is { Kind: LiveItemKinds.Bible } passage)
        {
            await OpenSelectedWorshipPassageEditorAsync(viewModel, passage).ConfigureAwait(true);
            return;
        }

        if (viewModel.SelectedItem is { } item && MainViewModel.HasOwnText(item))
        {
            OpenSelectedWorshipTextItemEditor(viewModel, item);
            return;
        }

        if (viewModel.CanEditSelectedExternalWorshipItem)
        {
            viewModel.EditSelectedExternalWorshipItem();
            return;
        }

        viewModel.StatusText = viewModel.SelectedItem is { } other ? UiText.Format("MainViewModel", "ItemHasNoEditor", other.Title)
            : UiText.Get("MainWindow", "SelectWorshipItemToEdit");
    }

    private async Task OpenSelectedWorshipSongEditorAsync(MainViewModel viewModel)
    {
        if (!TryGetSelectedWorshipSongId(viewModel.SelectedItem, out var songId))
        {
            viewModel.StatusText = UiText.Get("MainWindow", "SelectDbSongToEdit");
            return;
        }
        var row = viewModel.SelectedItem; // (automatic rotation or a phone can select another one while the editor is open)

        await EnsureLibraryLoadedOnceAsync().ConfigureAwait(true);

        var databasePath = ResolveSongEditorDatabasePath(viewModel);
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            viewModel.StatusText = UiText.Get("MainWindow", "AdminDbPathMissingForEdit");
            return;
        }

        var detailRepository = _services.GetRequiredService<IAdminSongDetailRepository>();
        SongDetail? detail;
        try
        {
            detail = await detailRepository.GetSongDetailAsync(databasePath, songId).ConfigureAwait(true);
        }
        catch (Exception ex) when (MainViewModel.IsSongDatabaseError(ex))
        {
            // Called from async void handlers: a database that cannot be read must not end the app.
            viewModel.StatusText = UiText.Format("MainWindow", "SongDatabaseReadFailed", ex.Message);
            return;
        }
        if (detail is null)
        {
            viewModel.StatusText = UiText.Format("MainWindow", "SongToEditNotFound", songId);
            return;
        }

        var folder = viewModel.Library.Folders.FirstOrDefault(f => f.FolderNo == detail.FolderNo)
            ?? new SongFolderSummary(detail.FolderNo, UiText.Format("MainWindow", "FolderFallbackName", detail.FolderNo), true, 0);
        var song = new SongSummary(
            detail.SongId,
            detail.Title,
            detail.AlternateTitle,
            detail.FolderNo,
            detail.SongNumber,
            detail.Category,
            detail.Key,
            detail.Lyrics,
            detail.Copyright);

        var editorWindow = _services.GetRequiredService<SongEditorWindow>();
        editorWindow.Owner = this;
        if (editorWindow.DataContext is not SongEditorViewModel editorViewModel)
        {
            viewModel.StatusText = UiText.Get("MainWindow", "SongEditorInitFailed");
            return;
        }

        await editorViewModel.LoadAsync(databasePath, folder, song).ConfigureAwait(true);
        if (editorWindow.ShowDialog() != true)
        {
            return;
        }
        RecordSongEdit(editorViewModel);

        var updatedSong = new SongSummary(
            editorViewModel.SongId ?? song.SongId,
            editorViewModel.Title,
            editorViewModel.AlternateTitle,
            editorViewModel.FolderNo,
            editorViewModel.SongNumber,
            editorViewModel.Category,
            editorViewModel.Key,
            editorViewModel.Lyrics,
            editorViewModel.Copyright,
            // UpdateSelectedSongQueueItem copies these onto the list item; defaults would wipe capo and licence text.
            BookReference: editorViewModel.BookReference,
            UserReference: editorViewModel.UserReference,
            LicenceAdmin1: editorViewModel.LicenceAdmin1,
            LicenceAdmin2: editorViewModel.LicenceAdmin2,
            Capo: editorViewModel.Capo,
            Notations: editorViewModel.Notations);
        viewModel.UpdateSelectedSongQueueItem(updatedSong, editorViewModel.Sequence, editorViewModel.FormatData, row);

        await viewModel.Library.LoadAsync().ConfigureAwait(true);
        if (viewModel.Library.SelectFolderByNo(editorViewModel.FolderNo))
        {
            await viewModel.Library.LoadSongsForSelectedFolderAsync().ConfigureAwait(true);
        }

        if (editorViewModel.SongId is int savedSongId)
        {
            viewModel.Library.SelectSongById(savedSongId);
        }
    }

    private async Task OpenSelectedWorshipPassageEditorAsync(MainViewModel viewModel, LiveQueueItem passage)
    {
        if (viewModel.RefuseListEdit()) return;
        await EnsureBibleLoadedOnceAsync().ConfigureAwait(true);
        var editor = PassageEditorOf(viewModel, passage);
        editor.Owner = this;
        editor.ShowDialog();
    }

    // The editors show and save the row they were opened for: the rotation or a phone can select another one meanwhile.
    internal static WorshipPassageEditorWindow PassageEditorOf(MainViewModel viewModel, LiveQueueItem passage)
    {
        var (region1, region2) = viewModel.SelectedBibleVersions(passage);
        return new(passage.Title, viewModel.Bible.Versions, region1, region2,
            save: (first, second) => viewModel.ChangeSelectedBibleVersions(first, second, passage) ? null : viewModel.StatusText);
    }

    internal static WorshipTextItemEditorWindow TextEditorOf(MainViewModel viewModel, LiveQueueItem item)
    {
        var openedText = viewModel.OpenEditText(item);
        return new(item.Title, openedText, titleIsFixed: MainViewModel.IsTextFileRow(item),
            save: (title, text) => viewModel.UpdateSelectedTextQueueItem(title, text, openedText, item) ? null : viewModel.StatusText);
    }

    /// <summary>An info screen whose library copy has a newer edit than its file opens only when the operator says so. ask: the
    /// question and its default answer.</summary>
    internal static bool MayEditText(IInfoScreenStore store, LiveQueueItem item, Func<string, MessageBoxResult, MessageBoxResult> ask)
        => !store.HasNewerEditThan(item.ContentPath)
            || ask(UiText.Format("MainWindow", "InfoScreenHasNewerEdit", item.Title), MessageBoxResult.Cancel) == MessageBoxResult.OK;

    private void OpenSelectedWorshipTextItemEditor(MainViewModel viewModel, LiveQueueItem item)
    {
        if (viewModel.RefuseListEdit()) return;
        if (!MayEditText(_services.GetRequiredService<IInfoScreenStore>(), item, (question, otherwise) => MessageBox.Show(this, question,
                UiText.Get("WorshipTextItemEditorWindow", "Title"), MessageBoxButton.OKCancel, MessageBoxImage.Warning, otherwise))) return;
        var editor = TextEditorOf(viewModel, item);
        editor.Owner = this;
        editor.ShowDialog();
    }

    private string ResolveSongEditorDatabasePath(MainViewModel viewModel)
    {
        if (!string.IsNullOrWhiteSpace(viewModel.Library.DatabasePath) && File.Exists(viewModel.Library.DatabasePath))
        {
            return viewModel.Library.DatabasePath;
        }

        if (!string.IsNullOrWhiteSpace(viewModel.Search.DatabasePath) && File.Exists(viewModel.Search.DatabasePath))
        {
            return viewModel.Search.DatabasePath;
        }

        var workingFolder = _settings?.Current.General.WorkingFolder;
        if (!string.IsNullOrWhiteSpace(workingFolder))
        {
            var databasePath = ProductStorage.SongDatabase(workingFolder);
            if (File.Exists(databasePath))
            {
                return databasePath;
            }
        }

        return string.Empty;
    }

    private static bool TryGetSelectedWorshipSongId(LiveQueueItem? item, out int songId)
    {
        songId = 0;
        const string prefix = "song:";
        return item is { Kind: LiveItemKinds.Song }
            && item.Id.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(item.Id.AsSpan(prefix.Length), out songId);
    }

    private async Task AddSelectedSourceToWorshipListAsync(MainViewModel viewModel)
    {
        if (LeftBrowserTabs.SelectedItem is not TabItem { Tag: string tag })
        {
            viewModel.StatusText = UiText.Get("MainWindow", "NoSourceTabSelected");
            return;
        }

        if (tag != "ImagesSource" && viewModel.RefuseListEdit()) return; // (a picture becomes the background)

        switch (tag)
        {
            case "Folders":
                await EnsureLibraryLoadedOnceAsync().ConfigureAwait(true);
                viewModel.AddSong(viewModel.Library.SelectedSong);
                break;

            case "Bibles":
                await EnsureBibleLoadedOnceAsync().ConfigureAwait(true);
                var selection = ResolveBibleSelectionForAdd(
                    viewModel.Bible,
                    BiblePassageBox.SelectionStart,
                    BiblePassageBox.SelectionLength);
                if (string.IsNullOrWhiteSpace(selection.IdString))
                {
                    viewModel.StatusText = UiText.Get("MainWindow", "NoBibleVerseSelected");
                    return;
                }

                if (PreviewAndAddBibleSelection(viewModel, selection) is not null)
                {
                    ShowWorshipListTab();
                }
                break;

            case "InfoScreenSource":
                EnsureInlineInfoScreenLoadedOnce(viewModel);
                if ((await AddInlineInfoScreenSelectionToWorshipListAsync().ConfigureAwait(true)).Count == 0)
                {
                    viewModel.StatusText = UiText.Get("MainWindow", "NoInfoScreenItemSelected");
                }

                break;

            case "PowerPointSource":
                EnsureInlinePowerPointLoadedOnce(viewModel);
                if (AddInlinePowerPointSelectionToWorshipList().Count == 0)
                {
                    viewModel.StatusText = UiText.Get("MainWindow", "NoPowerPointFileSelected");
                }

                break;

            case "MediaSource":
                EnsureInlineMediaLoadedOnce(viewModel);
                if (AddInlineMediaSelectionToWorshipList().Count == 0)
                {
                    viewModel.StatusText = UiText.Get("MainWindow", "NoMediaFileSelected");
                }

                break;

            case "ImagesSource":
                EnsureInlineImageLoadedOnce(viewModel);
                if (_inlineImages?.ApplySelectedImageCommand.CanExecute(null) == true)
                {
                    _inlineImages.ApplySelectedImageCommand.Execute(null);
                }
                else
                {
                    viewModel.StatusText = UiText.Get("MainWindow", "NoImageSelected");
                }

                break;

            case "Search":
                if (viewModel.AddSearchedSongCommand.CanExecute(null))
                {
                    await viewModel.AddSearchedSongCommand.ExecuteAsync(null).ConfigureAwait(true);
                }
                else if (viewModel.AddLookupTitleCommand.CanExecute(null))
                {
                    await viewModel.AddLookupTitleCommand.ExecuteAsync(null).ConfigureAwait(true);
                }
                else
                {
                    viewModel.StatusText = UiText.Get("MainWindow", "NoSearchResultSelected");
                }

                break;

            default:
                viewModel.StatusText = UiText.Get("MainWindow", "SourceTabNotAddable");
                break;
        }
    }

    private async void SourceListAddOnEnter_KeyDown(object sender, KeyEventArgs e)
    {
        if (!IsPlainEnterKey(e) || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        e.Handled = true;
        await AddSelectedSourceToWorshipListAsync(viewModel).ConfigureAwait(true);
    }

    private void InlineInfoScreenList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            DeleteInlineInfoScreenSelection();
            return;
        }

        SourceListAddOnEnter_KeyDown(sender, e);
    }

    private void LibrarySongList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            SongDelete_Click(sender, e);
            return;
        }

        SourceListAddOnEnter_KeyDown(sender, e);
    }

    private async void BiblePassageBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!IsPlainEnterKey(e) || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        e.Handled = true;
        await AddSelectedSourceToWorshipListAsync(viewModel).ConfigureAwait(true);
    }

    private static bool IsPlainEnterKey(KeyEventArgs e)
        => Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.Enter or Key.Return;

    // 성경 본문 드래그-드롭 시작점(왼쪽 버튼 누른 위치)과 무장 여부 — 이미 선택된 글자 위를 눌렀을 때만 드래그를 시작한다
    // (새 선택 제스처와 충돌하지 않도록). 레거시 인라인 성경의 본문 드래그→예배순서 드롭 대응.
    private Point _bibleDragStart;
    private bool _bibleDragArmed;
    private bool _bibleDragStarted;
    // 라이브러리 곡 목록 → 예배 순서 드래그(레거시 외부 소스 드래그). 항목 위에서 눌러 임계 거리 이상 움직이면 시작.
    private Point _librarySongDragStart;
    private bool _librarySongDragArmed;
    private Point _infoScreenDragStart;
    private bool _infoScreenDragArmed;
    private Point _powerPointDragStart;
    private bool _powerPointDragArmed;
    private Point _mediaDragStart;
    private bool _mediaDragArmed;
    private Point _imageDragStart;
    private ImageLibraryItem? _imageDragCandidate;
    private bool _applyImageOnRelease;
    private Point _praiseBookDragStart;
    private PraiseBookIndexEntry? _praiseBookDragCandidate;

    internal static BibleSelection ResolveBibleSelectionForAdd(
        BibleViewModel bible,
        int selectionStart,
        int selectionLength)
    {
        ArgumentNullException.ThrowIfNull(bible);

        if (selectionLength > 0)
        {
            return bible.BuildSelection(selectionStart, selectionLength);
        }

        var current = bible.SelectedSelection;
        return string.IsNullOrWhiteSpace(current.IdString)
            ? new BibleSelection("", "")
            : current;
    }

    internal static LiveQueueItem? PreviewAndAddBibleSelection(MainViewModel viewModel, BibleSelection selection)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        if (!string.IsNullOrWhiteSpace(selection.IdString))
        {
            viewModel.PreviewBibleSelection(selection);
        }

        return viewModel.AddBibleSelection(selection);
    }

    private void ShowWorshipListTab()
        => LeftListTabs.SelectedItem = WorshipListTab;

    // 왼쪽 버튼 누름: 누른 지점이 "현재 선택 범위 안"이면 드래그 후보로 무장(밖이면 새 선택 제스처이므로 무장 안 함).
    private void BiblePassageBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _bibleDragStarted = false;
        _bibleDragStart = e.GetPosition(null);
        // snapToText:false 면 글자 위가 아닌 빈 영역(본문 끝 너머 등)에선 -1 → 빈 공간 클릭에서 헛-무장하지 않는다.
        var index = BiblePassageBox.GetCharacterIndexFromPoint(e.GetPosition(BiblePassageBox), snapToText: false);
        var selectionStart = BiblePassageBox.SelectionStart;
        var selectionEnd = selectionStart + BiblePassageBox.SelectionLength;
        _bibleDragArmed = BiblePassageBox.SelectionLength > 0 && index >= selectionStart && index < selectionEnd;
        if (_bibleDragArmed)
        {
            e.Handled = true;
        }
    }

    // 왼쪽 버튼 해제: FrmMain BibleText_MouseUp처럼 클릭한 절을 선택 구절로 다시 만들고 Preview에 반영한다.
    private void BiblePassageBox_MouseLeftButtonUpAfterTextBox(object sender, MouseButtonEventArgs e)
    {
        if (_bibleDragStarted)
        {
            _bibleDragStarted = false;
            _bibleDragArmed = false;
            return;
        }

        if (DataContext is not MainViewModel viewModel)
        {
            _bibleDragArmed = false;
            return;
        }

        var index = GetBiblePassageCharacterIndex(e.GetPosition(BiblePassageBox));
        if (index < 0)
        {
            _bibleDragArmed = false;
            return;
        }

        var extendSelection = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        if (viewModel.Bible.TrySelectVerseAtOffset(index, extendSelection, out var selectionStart, out var selectionLength))
        {
            BiblePassageBox.Select(selectionStart, selectionLength);
            BiblePassageBox.Focus();
            viewModel.PreviewBibleSelection(viewModel.Bible.SelectedSelection);
            e.Handled = true;
        }

        _bibleDragArmed = false;
    }

    private int GetBiblePassageCharacterIndex(Point position)
    {
        var index = BiblePassageBox.GetCharacterIndexFromPoint(position, snapToText: false);
        return index >= 0
            ? index
            : BiblePassageBox.GetCharacterIndexFromPoint(position, snapToText: true);
    }

    // 임계 거리 이상 움직이면 선택 구절을 BibleSelection 으로 만들어 드래그를 시작한다 — 예배 순서 목록에 드롭하면 추가된다.
    private void BiblePassageBox_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_bibleDragArmed || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(null) - _bibleDragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var selection = viewModel.Bible.BuildSelection(
            BiblePassageBox.SelectionStart,
            BiblePassageBox.SelectionLength);
        if (string.IsNullOrWhiteSpace(selection.IdString))
        {
            return;
        }

        _bibleDragStarted = true;
        _bibleDragArmed = false; // 한 제스처에서 한 번만 시작.
        AppDragDrop.DoDragDrop(BiblePassageBox, new DataObject(typeof(BibleSelection), selection), DragDropEffects.Copy);
    }

    // 곡 목록에서 항목 위를 누르면 드래그 후보로 무장(빈 공간 클릭에선 이전 선택 곡이 끌려가지 않도록 항목 위인지 확인).
    private void LibrarySongList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _librarySongDragStart = e.GetPosition(null);
        // 클릭 지점이 실제 곡 항목(ListBoxItem) 위일 때만 무장 — 목록 빈 영역 클릭은 드래그 시작 안 함.
        _librarySongDragArmed = e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(LibrarySongList, source) is ListBoxItem;
    }

    private void LibrarySongList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(LibrarySongList, source) is ListBoxItem item)
        {
            item.IsSelected = true;
            item.Focus();
            if (item.DataContext is SongSummary song && DataContext is MainViewModel viewModel)
            {
                viewModel.Library.SelectedSong = song;
            }
        }

        LibrarySongList.Focus();
    }

    // 임계 거리 이상 움직이면 선택된 곡(SongSummary)으로 드래그를 시작한다 — 예배 순서 목록에 드롭하면 그 위치에 추가된다.
    private void LibrarySongList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_librarySongDragArmed || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(null) - _librarySongDragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if (DataContext is not MainViewModel viewModel || viewModel.Library.SelectedSong is not { } song)
        {
            return;
        }

        _librarySongDragArmed = false; // 한 제스처에서 한 번만 시작.
        AppDragDrop.DoDragDrop(LibrarySongList, new DataObject(typeof(Axicultus.Wpf.Data.SongSummary), song), DragDropEffects.Copy);
    }

    internal static string EditItemMenuHeader(string? title)
    {
        if (string.IsNullOrEmpty(title)) return UiText.Get("MainWindow", "EditItemHeader");
        string display = title.Length > 20 ? title[..20] + "..." : title;
        return UiText.Format("MainWindow", "EditNamedItemHeader", display.Replace("_", "__"));
    }

    private void CMenuSongs_Opened(object sender, RoutedEventArgs e)
    {
        CMenuSongs_Edit.IsEnabled = LibrarySongList.SelectedItem is SongSummary;
        CMenuSongs_Edit.Header = EditItemMenuHeader((LibrarySongList.SelectedItem as SongSummary)?.Title);
    }

    private void CMenuImages_Opened(object sender, RoutedEventArgs e)
        => _inlineImages?.RefreshItemBackgroundCommandState();

    private void CMenuSongs_SelectAll_Click(object sender, RoutedEventArgs e)
    {
        LibrarySongList.SelectAll();
        LibrarySongList.Focus();
    }

    private void CMenuSongs_UnselectAll_Click(object sender, RoutedEventArgs e)
    {
        LibrarySongList.UnselectAll();
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.Library.SelectedSong = null;
        }

        LibrarySongList.Focus();
    }

    private async void CMenuSongs_AddShow_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (viewModel.RefuseListEdit()) return;
        var added = AddSelectedLibrarySongsToWorshipList(viewModel);
        if (added.Count == 0)
        {
            viewModel.StatusText = UiText.Get("MainWindow", "SelectSongToAddAndShow");
            return;
        }

        viewModel.SelectedItem = added[0];
        if (viewModel.PreviewToLiveCommand.CanExecute(null))
        {
            await viewModel.PreviewToLiveCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
    }

    private async void CMenuSongs_Edit_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            await OpenSelectedLibrarySongEditorAsync(viewModel).ConfigureAwait(true);
        }
    }

    private async void CMenuSongs_Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            await viewModel.Library.LoadAsync().ConfigureAwait(true);
        }
    }

    private IReadOnlyList<LiveQueueItem> AddSelectedLibrarySongsToWorshipList(MainViewModel viewModel)
    {
        var songs = GetLibrarySongSelection(viewModel);
        if (songs.Count == 0)
        {
            return Array.Empty<LiveQueueItem>();
        }

        var added = new List<LiveQueueItem>(songs.Count);
        foreach (var song in songs)
        {
            if (viewModel.AddSong(song) is { } item)
            {
                added.Add(item);
            }
        }

        return added;
    }

    private List<SongSummary> GetLibrarySongSelection(MainViewModel viewModel)
    {
        var selected = LibrarySongList.SelectedItems
            .OfType<SongSummary>()
            .DistinctBy(song => song.SongId)
            .OrderBy(song =>
            {
                var index = viewModel.Library.Songs.IndexOf(song);
                return index < 0 ? int.MaxValue : index;
            })
            .ToList();

        if (selected.Count == 0 && viewModel.Library.SelectedSong is { } selectedSong)
        {
            selected.Add(selectedSong);
        }

        return selected;
    }

    private async Task OpenSelectedLibrarySongEditorAsync(MainViewModel viewModel)
    {
        var library = viewModel.Library;
        var folder = library.SelectedSongFolder;
        if (folder is null)
        {
            library.StatusMessage = UiText.Get("MainWindow", "SelectFolderToEdit");
            return;
        }

        if (library.SelectedSong is null)
        {
            library.StatusMessage = UiText.Get("MainWindow", "SelectSongToEdit");
            return;
        }

        var editorWindow = _services.GetRequiredService<SongEditorWindow>();
        editorWindow.Owner = this;
        if (editorWindow.DataContext is not SongEditorViewModel editorViewModel)
        {
            library.StatusMessage = UiText.Get("MainWindow", "SongEditorInitFailed");
            return;
        }

        await editorViewModel.LoadAsync(library.DatabasePath, folder, library.SelectedSong)
            .ConfigureAwait(true);
        if (editorWindow.ShowDialog() != true)
        {
            return;
        }
        RecordSongEdit(editorViewModel);

        var songId = editorViewModel.SongId;
        await library.LoadAsync().ConfigureAwait(true);
        if (library.SelectFolderByNo(editorViewModel.FolderNo))
        {
            await library.LoadSongsForSelectedFolderAsync().ConfigureAwait(true);
        }

        if (songId is not null)
        {
            library.SelectSongById(songId.Value);
        }
    }

    private async void InlineInfoScreenList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        => await AddInlineInfoScreenSelectionToWorshipListAsync().ConfigureAwait(true);

    private void InlineInfoScreenList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _infoScreenDragStart = e.GetPosition(null);
        _infoScreenDragArmed = e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(InlineInfoScreenList, source) is ListBoxItem;
    }

    private void InlineInfoScreenList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(InlineInfoScreenList, source) is ListBoxItem item)
        {
            item.IsSelected = true;
            item.Focus();
            if (item.DataContext is InfoScreenSourceItem screen && _inlineInfoScreens is not null)
            {
                _inlineInfoScreens.SelectedScreen = screen;
            }
        }

        InlineInfoScreenList.Focus();
    }

    private async void InlineInfoScreenList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_infoScreenDragArmed || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(null) - _infoScreenDragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if (_inlineInfoScreens is null)
        {
            return;
        }

        _infoScreenDragArmed = false;
        var selections = await LoadInlineInfoScreenSelectionsAsync().ConfigureAwait(true);
        if (selections.Count == 0)
        {
            return;
        }

        var data = selections.Count == 1
            ? new DataObject(typeof(InfoScreenSelection), selections[0])
            : new DataObject(typeof(InfoScreenSelection[]), selections.ToArray());
        AppDragDrop.DoDragDrop(
            InlineInfoScreenList,
            data,
            DragDropEffects.Copy);
    }

    private List<InfoScreenSourceItem> GetInlineInfoScreenSelection()
    {
        var selection = InlineInfoScreenList.SelectedItems.OfType<InfoScreenSourceItem>().ToList();
        if (selection.Count == 0 && _inlineInfoScreens?.SelectedScreen is { } selectedScreen)
        {
            selection.Add(selectedScreen);
        }

        return selection;
    }

    private async Task<IReadOnlyList<InfoScreenSelection>> LoadInlineInfoScreenSelectionsAsync()
    {
        if (_inlineInfoScreens is null)
        {
            return Array.Empty<InfoScreenSelection>();
        }

        var loaded = new List<InfoScreenSelection>();
        foreach (var screen in GetInlineInfoScreenSelection())
        {
            var selection = await _inlineInfoScreens.LoadSelectionAsync(screen).ConfigureAwait(true);
            if (selection is not null)
            {
                loaded.Add(selection);
            }
        }

        return loaded;
    }

    private async Task<IReadOnlyList<LiveQueueItem>> AddInlineInfoScreenSelectionToWorshipListAsync()
    {
        var selections = await LoadInlineInfoScreenSelectionsAsync().ConfigureAwait(true);
        if (selections.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoInfoScreenItemSelected");
            return Array.Empty<LiveQueueItem>();
        }

        var added = new List<LiveQueueItem>();
        foreach (var selection in selections)
        {
            if (_viewModel.AddTextItem(selection.Text, selection.Options) is { } item)
            {
                added.Add(item);
            }
        }

        if (added.Count == 0)
        {
            return added;
        }

        _viewModel.SelectedItem = added[0];
        _inlineInfoScreens?.StatusText = added.Count == 1
                ? UiText.Format("MainWindow", "AddedToWorshipListNamed", selections[0].Name)
                : UiText.Format("MainWindow", "AddedInfoScreensToWorshipList", added.Count);

        _viewModel.StatusText = added.Count == 1
            ? UiText.Format("MainWindow", "InfoScreenAdded", added[0].Title)
            : UiText.Format("MainWindow", "InfoScreensAdded", added.Count);
        return added;
    }

    private void CMenuInfoScreenFiles_SelectAll_Click(object sender, RoutedEventArgs e)
    {
        InlineInfoScreenList.SelectAll();
        InlineInfoScreenList.Focus();
    }

    private void CMenuInfoScreenFiles_UnselectAll_Click(object sender, RoutedEventArgs e)
    {
        InlineInfoScreenList.UnselectAll();
        _inlineInfoScreens?.SelectedScreen = null;

        InlineInfoScreenList.Focus();
    }

    private async void CMenuInfoScreenFiles_AddShow_Click(object sender, RoutedEventArgs e)
    {
        var added = await AddInlineInfoScreenSelectionToWorshipListAsync().ConfigureAwait(true);
        if (added.Count > 0 && _viewModel.PreviewToLiveCommand.CanExecute(null))
        {
            await _viewModel.PreviewToLiveCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
    }

    private async void CMenuInfoScreenFiles_Edit_Click(object sender, RoutedEventArgs e)
    {
        var selection = GetInlineInfoScreenSelection();
        if (selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoInfoScreenSelected");
            InlineInfoScreenList.Focus();
            return;
        }

        await OpenInfoScreenEditorAsync(selection[0].Name).ConfigureAwait(true);
        InlineInfoScreenList.Focus();
    }

    private async void CMenuInfoScreenFiles_Copy_Click(object sender, RoutedEventArgs e)
    {
        var selection = GetInlineInfoScreenSelection();
        if (selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoInfoScreenSelected");
            InlineInfoScreenList.Focus();
            return;
        }

        IReadOnlyList<string> sourceFiles;
        try
        {
            sourceFiles = await ResolveInlineInfoScreenSourceFilesAsync(selection).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            _viewModel.StatusText = UiText.Format("MainWindow", "InfoScreenCopySourceFailed", ex.Message);
            InlineInfoScreenList.Focus();
            return;
        }

        if (sourceFiles.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoCopyableInfoScreenSelected");
            InlineInfoScreenList.Focus();
            return;
        }

        OpenExternalFileOperationWindow(ExternalFileItemKind.InfoScreen, ExternalFileOperationKind.Copy, sourceFiles);
        InlineInfoScreenList.Focus();
    }

    private void DeleteInlineInfoScreenSelection()
    {
        var selection = GetInlineInfoScreenSelection();
        if (_inlineInfoScreens is null || selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoInfoScreenSelected");
            InlineInfoScreenList.Focus();
            return;
        }

        var message = selection.Count == 1
            ? UiText.Format("MainWindow", "DeleteInfoScreenConfirm", selection[0].Name)
            : UiText.Format("MainWindow", "DeleteInfoScreensConfirm", selection.Count);
        if (MessageBox.Show(
                message,
                UiText.Get("MainWindow", "DeleteInfoScreensTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            InlineInfoScreenList.Focus();
            return;
        }

        var deleted = _inlineInfoScreens.DeleteScreens(selection);
        _viewModel.StatusText = deleted switch
        {
            0 => UiText.Get("MainWindow", "NoInfoScreenDeleted"),
            1 => UiText.Get("MainWindow", "OneInfoScreenDeleted"),
            _ => UiText.Format("MainWindow", "InfoScreensDeleted", deleted),
        };
        InlineInfoScreenList.Focus();
    }

    private async Task<IReadOnlyList<string>> ResolveInlineInfoScreenSourceFilesAsync(IReadOnlyList<InfoScreenSourceItem> selection)
    {
        var store = _services.GetRequiredService<IInfoScreenStore>();
        var exportRoot = Path.Combine(Path.GetTempPath(), "Axicultus", "InfoScreenCopy");
        var sourceFiles = new List<string>();

        foreach (var screen in selection)
        {
            var sourceFile = await store.PrepareCopySourceFileAsync(screen.Name, exportRoot).ConfigureAwait(true);
            if (!string.IsNullOrWhiteSpace(sourceFile))
            {
                sourceFiles.Add(sourceFile);
            }
        }

        return sourceFiles
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private void CMenuInfoScreenFiles_Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineInfoScreens?.LoadCommand.CanExecute(null) == true)
        {
            _inlineInfoScreens.LoadCommand.Execute(null);
        }

        InlineInfoScreenList.Focus();
    }

    private void InlinePowerPointList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        => AddInlinePowerPointSelectionToWorshipList(sender as ListBox);

    private void InlinePowerPointList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            DeleteInlinePowerPointSelection(sender as ListBox);
            return;
        }

        SourceListAddOnEnter_KeyDown(sender, e);
    }

    private async void InlineInfoScreenList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListBox { SelectedItem: InfoScreenSourceItem screen } list
            || !InfoScreenSourceTab.IsSelected || _inlineInfoScreens is null) return;

        var previousPreview = _viewModel.PreviewPanelItem;
        try
        {
            var notice = await _inlineInfoScreens.LoadSelectionAsync(screen);
            if (InfoScreenSourceTab.IsSelected && ReferenceEquals(list.SelectedItem, screen)
                && ReferenceEquals(previousPreview, _viewModel.PreviewPanelItem))
            {
                if (notice is not null) _viewModel.PreviewInfoScreenSource(notice);
                else _viewModel.StatusText = _inlineInfoScreens.StatusText;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _viewModel.StatusText = ex.Message;
        }
    }

    private void InlineMediaList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MediaSourceTab.IsSelected && sender is ListBox { SelectedItem: MediaFileItem file })
        {
            _viewModel.PreviewMediaSource(file.FilePath);
        }
    }

    private async void InlinePowerPointList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_inlinePowerPoint?.SelectedFile is not { } file)
        {
            return;
        }

        await _viewModel.PreviewExternalPowerPointSourceAsync(file.FilePath).ConfigureAwait(true);
    }

    private void InlineMediaList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        AddInlineMediaSelectionToWorshipList();
    }

    private void InlineMediaList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            DeleteInlineMediaSelection();
            return;
        }

        SourceListAddOnEnter_KeyDown(sender, e);
    }

    private void InlinePowerPointList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _powerPointDragStart = e.GetPosition(null);
        _powerPointDragArmed = sender is ListBox powerPointList
            && e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(powerPointList, source) is ListBoxItem;
    }

    private void InlinePowerPointList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBox powerPointList)
        {
            return;
        }

        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(powerPointList, source) is ListBoxItem item)
        {
            item.IsSelected = true;
            item.Focus();
            if (item.DataContext is PowerPointFileItem file && _inlinePowerPoint is not null)
            {
                _inlinePowerPoint.SelectedFile = file;
            }
        }

        powerPointList.Focus();
    }

    private void InlinePowerPointList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not ListBox powerPointList)
        {
            return;
        }

        if (!_powerPointDragArmed || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(null) - _powerPointDragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var selection = GetInlinePowerPointSelection(powerPointList);
        if (selection.Count == 0)
        {
            _powerPointDragArmed = false;
            return;
        }

        _powerPointDragArmed = false;
        AppDragDrop.DoDragDrop(
            powerPointList,
            new DataObject(DataFormats.FileDrop, selection.Select(file => file.FilePath).ToArray()),
            DragDropEffects.Copy);
    }

    private ListBox GetActivePowerPointList()
        => _inlinePowerPoint?.IsPreviewStyle == true ? flowLayoutExternalPowerPoint : InlinePowerPointList;

    private List<PowerPointFileItem> GetInlinePowerPointSelection(ListBox? powerPointList = null)
    {
        var activeList = powerPointList ?? GetActivePowerPointList();
        var selection = activeList.SelectedItems.OfType<PowerPointFileItem>().ToList();
        if (selection.Count == 0 && _inlinePowerPoint?.SelectedFile is { } selectedFile)
        {
            selection.Add(selectedFile);
        }

        return selection;
    }

    private IReadOnlyList<LiveQueueItem> AddInlinePowerPointSelectionToWorshipList(ListBox? powerPointList = null)
    {
        var selection = GetInlinePowerPointSelection(powerPointList);
        if (selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoPowerPointFileSelected");
            return Array.Empty<LiveQueueItem>();
        }

        var added = new List<LiveQueueItem>();
        foreach (var file in selection)
        {
            if (_viewModel.AddPowerPoint(file.FilePath) is { } item)
            {
                added.Add(item);
            }
        }

        if (added.Count == 0)
        {
            return added;
        }

        _viewModel.SelectedItem = added[0];
        _inlinePowerPoint?.StatusText = added.Count == 1
                ? UiText.Format("MainWindow", "AddedToWorshipListNamed", selection[0].FileName)
                : UiText.Format("MainWindow", "AddedPowerPointsToWorshipList", added.Count);

        _viewModel.StatusText = added.Count == 1
            ? UiText.Format("MainWindow", "PowerPointFileAdded", added[0].Title)
            : UiText.Format("MainWindow", "PowerPointFilesAdded", added.Count);
        return added;
    }

    private void CMenuPowerPointFiles_SelectAll_Click(object sender, RoutedEventArgs e)
    {
        GetActivePowerPointList().SelectAll();
        GetActivePowerPointList().Focus();
    }

    private void CMenuPowerPointFiles_UnselectAll_Click(object sender, RoutedEventArgs e)
    {
        InlinePowerPointList.UnselectAll();
        flowLayoutExternalPowerPoint.UnselectAll();
        _inlinePowerPoint?.SelectedFile = null;

        GetActivePowerPointList().Focus();
    }

    private async void CMenuPowerPointFiles_AddShow_Click(object sender, RoutedEventArgs e)
    {
        var added = AddInlinePowerPointSelectionToWorshipList();
        if (added.Count > 0 && _viewModel.PreviewToLiveCommand.CanExecute(null))
        {
            await _viewModel.PreviewToLiveCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
    }

    private void CMenuPowerPointFiles_Edit_Click(object sender, RoutedEventArgs e)
    {
        var activeList = GetActivePowerPointList();
        var selection = GetInlinePowerPointSelection(activeList);
        if (selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoPowerPointFileSelected");
            activeList.Focus();
            return;
        }

        LaunchExternalFileForEdit(selection[0].FilePath, "PowerPoint");
        activeList.Focus();
    }

    // The callers name the source in English ("PowerPoint", "Media", "File"); the status line shows it in the UI language.
    private static string ExternalSourceName(string sourceName) => sourceName switch
    {
        "Media" => UiText.Get("MainWindow", "SourceMedia"),
        "File" => UiText.Get("MainWindow", "SourceFile"),
        _ => sourceName,
    };

    private bool LaunchExternalFileForEdit(string filePath, string sourceName)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            _viewModel.StatusText = UiText.Format("MainWindow", "ExternalFileNotFound", ExternalSourceName(sourceName), filePath);
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(filePath)
            {
                UseShellExecute = true
            });
            if (IsEditableExternalMedia(filePath))
                _recentEdits.Record(new(ResolveSongEditorDatabasePath(_viewModel), "file", filePath, Path.GetFileName(filePath)), _viewModel.EditHistoryLimit);
            _viewModel.StatusText = UiText.Format("MainWindow", "ExternalFileEditOpened", ExternalSourceName(sourceName), Path.GetFileName(filePath));
            return true;
        }
        catch (Exception ex)
        {
            _viewModel.StatusText = UiText.Format("MainWindow", "ExternalFileOpenFailed", ExternalSourceName(sourceName), ex.Message);
            Debug.WriteLine($"[MainWindow] {sourceName} edit launch failed: {ex.Message}");
            return false;
        }
    }

    private void CMenuPowerPointFiles_Copy_Click(object sender, RoutedEventArgs e)
    {
        var activeList = GetActivePowerPointList();
        var selection = GetInlinePowerPointSelection(activeList);
        if (selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoPowerPointFileSelected");
            activeList.Focus();
            return;
        }

        OpenExternalFileOperationWindow(ExternalFileItemKind.PowerPoint, ExternalFileOperationKind.Copy, selection.Select(file => file.FilePath));
        activeList.Focus();
    }

    private void DeleteInlinePowerPointSelection(ListBox? powerPointList = null)
    {
        var activeList = powerPointList ?? GetActivePowerPointList();
        var selection = GetInlinePowerPointSelection(activeList);
        if (_inlinePowerPoint is null || selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoPowerPointFileSelected");
            activeList.Focus();
            return;
        }

        var message = selection.Count == 1
            ? UiText.Format("MainWindow", "DeletePowerPointFileConfirm", selection[0].FileName)
            : UiText.Format("MainWindow", "DeletePowerPointFilesConfirm", selection.Count);
        if (MessageBox.Show(
                message,
                UiText.Get("MainWindow", "DeletePowerPointFilesTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            activeList.Focus();
            return;
        }

        var deleted = _inlinePowerPoint.DeleteFiles(selection);
        _viewModel.StatusText = deleted switch
        {
            0 => UiText.Get("MainWindow", "NoPowerPointFileDeleted"),
            1 => UiText.Get("MainWindow", "OnePowerPointFileDeleted"),
            _ => UiText.Format("MainWindow", "PowerPointFilesDeleted", deleted),
        };
        activeList.Focus();
    }

    private void OpenExternalFileOperationWindow(
        ExternalFileItemKind itemKind,
        ExternalFileOperationKind operationKind,
        IEnumerable<string> sourceFiles)
    {
        var externalFileWindow = _services.GetRequiredService<ExternalFileOperationWindow>();
        externalFileWindow.Owner = this;
        if (externalFileWindow.DataContext is ExternalFileOperationViewModel viewModel)
        {
            viewModel.ItemKind = itemKind;
            viewModel.OperationKind = operationKind;
            viewModel.DestinationKind = ExternalFileDestinationKind.ExternalFolder;
            viewModel.AddSourceFiles(sourceFiles);
            externalFileWindow.UseSelectedSourceItems(itemKind, operationKind);
        }

        if (externalFileWindow.ShowDialog() == true && externalFileWindow.DataContext is ExternalFileOperationViewModel result)
            ShowTransferredFiles(itemKind, result.CreatedFilePaths);
    }

    private void CMenuPowerPointFiles_Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_inlinePowerPoint?.LoadCommand.CanExecute(null) == true)
        {
            _inlinePowerPoint.LoadCommand.Execute(null);
        }

        GetActivePowerPointList().Focus();
    }

    private void InlineMediaList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _mediaDragStart = e.GetPosition(null);
        _mediaDragArmed = e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(InlineMediaList, source) is ListBoxItem;
    }

    private void InlineMediaList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(InlineMediaList, source) is ListBoxItem item)
        {
            item.IsSelected = true;
            item.Focus();
            if (item.DataContext is MediaFileItem file && _inlineMedia is not null)
            {
                _inlineMedia.SelectedFile = file;
            }
        }

        InlineMediaList.Focus();
    }

    private void InlineMediaList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_mediaDragArmed || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(null) - _mediaDragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var selection = GetInlineMediaSelection();
        if (selection.Count == 0)
        {
            return;
        }

        _mediaDragArmed = false;
        AppDragDrop.DoDragDrop(
            InlineMediaList,
            new DataObject(DataFormats.FileDrop, selection.Select(file => file.FilePath).ToArray()),
            DragDropEffects.Copy);
    }

    private List<MediaFileItem> GetInlineMediaSelection()
    {
        var selection = InlineMediaList.SelectedItems.OfType<MediaFileItem>().ToList();
        if (selection.Count == 0 && _inlineMedia?.SelectedFile is { } selectedFile)
        {
            selection.Add(selectedFile);
        }

        return selection;
    }

    private IReadOnlyList<LiveQueueItem> AddInlineMediaSelectionToWorshipList()
    {
        var selection = GetInlineMediaSelection();
        if (selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoMediaFileSelected");
            return Array.Empty<LiveQueueItem>();
        }

        var added = new List<LiveQueueItem>();
        foreach (var file in selection)
        {
            if (_viewModel.AddMedia(file.FilePath) is { } item)
            {
                added.Add(item);
            }
        }

        if (added.Count == 0)
        {
            return added;
        }

        _viewModel.SelectedItem = added[0];
        _inlineMedia?.StatusText = added.Count == 1
                ? UiText.Format("MainWindow", "AddedToWorshipListNamed", selection[0].FileName)
                : UiText.Format("MainWindow", "AddedMediaToWorshipList", added.Count);

        _viewModel.StatusText = added.Count == 1
            ? UiText.Format("MainWindow", "MediaFileAdded", added[0].Title)
            : UiText.Format("MainWindow", "MediaFilesAdded", added.Count);
        return added;
    }

    private void CMenuFiles_SelectAll_Click(object sender, RoutedEventArgs e)
    {
        InlineMediaList.SelectAll();
        InlineMediaList.Focus();
    }

    private void CMenuFiles_UnselectAll_Click(object sender, RoutedEventArgs e)
    {
        InlineMediaList.UnselectAll();
        _inlineMedia?.SelectedFile = null;

        InlineMediaList.Focus();
    }

    private async void CMenuFiles_AddShow_Click(object sender, RoutedEventArgs e)
    {
        var added = AddInlineMediaSelectionToWorshipList();
        if (added.Count == 0)
        {
            return;
        }

        if (_viewModel.PreviewToLiveCommand.CanExecute(null))
        {
            await _viewModel.PreviewToLiveCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
    }

    private void CMenuFiles_Edit_Click(object sender, RoutedEventArgs e)
    {
        var selection = GetInlineMediaSelection();
        if (selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoMediaFileSelected");
            InlineMediaList.Focus();
            return;
        }

        LaunchExternalFileForEdit(selection[0].FilePath, "Media");
        InlineMediaList.Focus();
    }

    private void CMenuFiles_Copy_Click(object sender, RoutedEventArgs e)
    {
        var selection = GetInlineMediaSelection();
        if (selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoMediaFileSelected");
            InlineMediaList.Focus();
            return;
        }

        OpenExternalFileOperationWindow(ExternalFileItemKind.Media, ExternalFileOperationKind.Copy, selection.Select(file => file.FilePath));
        InlineMediaList.Focus();
    }

    private void DeleteInlineMediaSelection()
    {
        var selection = GetInlineMediaSelection();
        if (_inlineMedia is null || selection.Count == 0)
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "NoMediaFileSelected");
            InlineMediaList.Focus();
            return;
        }

        var message = selection.Count == 1
            ? UiText.Format("MainWindow", "DeleteMediaFileConfirm", selection[0].FileName)
            : UiText.Format("MainWindow", "DeleteMediaFilesConfirm", selection.Count);
        if (MessageBox.Show(
                message,
                UiText.Get("MainWindow", "DeleteMediaFilesTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            InlineMediaList.Focus();
            return;
        }

        var deleted = _inlineMedia.DeleteFiles(selection);
        _viewModel.StatusText = deleted switch
        {
            0 => UiText.Get("MainWindow", "NoMediaFileDeleted"),
            1 => UiText.Get("MainWindow", "OneMediaFileDeleted"),
            _ => UiText.Format("MainWindow", "MediaFilesDeleted", deleted),
        };
        InlineMediaList.Focus();
    }

    private void CMenuFiles_Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineMedia?.LoadCommand.CanExecute(null) == true)
        {
            _inlineMedia.LoadCommand.Execute(null);
        }

        InlineMediaList.Focus();
    }

    private async void ImageImport_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        EnsureInlineImageLoadedOnce(viewModel);
        if (_inlineImages is null)
        {
            return;
        }

        var folderName = _inlineImages.SelectedFolder?.DisplayName ?? _inlineImages.FolderPath;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = UiText.Get("MainWindow", "FilterImages") + " (*.jpg,*.jpeg,*.bmp,*.gif,*.ico)|*.jpg;*.jpeg;*.bmp;*.gif;*.ico",
            Title = UiText.Format("MainWindow", "ImportImageTitle", folderName),
            Multiselect = true,
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            InlineImagesList.Focus();
            return;
        }

        var results = await _inlineImages.ImportImagesAsync(dialog.FileNames).ConfigureAwait(true);
        var importedCount = results.Count(result => result.Succeeded);
        _viewModel.StatusText = importedCount == 0
            ? UiText.Get("MainWindow", "ImageImportFailed")
            : importedCount == 1
                ? UiText.Get("MainWindow", "OneImageImported")
                : UiText.Format("MainWindow", "ImagesImported", importedCount);
        InlineImagesList.Focus();
    }

    private void InlineImagesList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _imageDragStart = e.GetPosition(null);
        _imageDragCandidate = e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(InlineImagesList, source) is ListBoxItem { DataContext: ImageLibraryItem image }
                ? image
                : null;
        _applyImageOnRelease = e.ClickCount == 2 && _imageDragCandidate != null && _inlineImages?.SelectedImage == _imageDragCandidate;
    }

    private void InlineImagesList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var pressed = _imageDragCandidate;
        bool apply = _applyImageOnRelease;
        _imageDragCandidate = null;
        _applyImageOnRelease = false;
        if (pressed is null || _inlineImages is null || e.OriginalSource is not DependencyObject source ||
            ItemsControl.ContainerFromElement(InlineImagesList, source) is not ListBoxItem { DataContext: ImageLibraryItem released } || pressed != released) return;
        _inlineImages.SelectedImage = released;
        if (apply && _inlineImages.ApplySelectedImageCommand.CanExecute(null)) _inlineImages.ApplySelectedImageCommand.Execute(null);
    }

    private void InlineImagesList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _imageDragCandidate = null;
        _applyImageOnRelease = false;
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(InlineImagesList, source) is ListBoxItem item)
            item.IsSelected = true;
    }

    private void InlineImagesList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_imageDragCandidate is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(null) - _imageDragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var image = _imageDragCandidate;
        _imageDragCandidate = null;
        AppDragDrop.DoDragDrop(
            InlineImagesList,
            new DataObject(DataFormats.FileDrop, new[] { image.FilePath }),
            DragDropEffects.Copy);
    }

    // Region 2 updates the selected passage. Add & Show is a separate action.
    private void AddBibleVerseWithRegion2_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if ((sender as MenuItem)?.DataContext is not BibleVersion region2)
        {
            return;
        }

        var selection = viewModel.Bible.BuildSelectionWithRegion2(
            BiblePassageBox.SelectionStart,
            BiblePassageBox.SelectionLength,
            region2);
        if (viewModel.PreviewBibleSelection(selection) is not null)
            BiblePassageBox.Focus();
    }

    // 입력창에서 Enter 를 누르면 "이동"과 동일하게 처리(타이핑→Enter 한 번에 추가).
    private async void BibleReferenceBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await JumpToTypedBibleReferenceAsync().ConfigureAwait(true);
        }
    }

    private async void JumpBibleReference_Click(object sender, RoutedEventArgs e)
        => await JumpToTypedBibleReferenceAsync().ConfigureAwait(true);

    // 타이핑한 구절(예: "창 1:1-2:3")로 점프해 본문에서 그 범위를 하이라이트하고 예배 순서에 추가한다.
    // 드래그 선택 흐름(BuildSelection→AddBibleSelection)과 동일 경로를 재사용한다.
    private async Task JumpToTypedBibleReferenceAsync()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var typedLookup = (viewModel.Bible.TypedReference ?? string.Empty).Trim();
        var selection = viewModel.Bible.JumpToReference();
        if (string.IsNullOrWhiteSpace(selection.IdString))
        {
            if (ShouldFallbackTypedBibleLookupToSearch(typedLookup)
                && viewModel.Bible.SearchCommand.CanExecute(null))
            {
                viewModel.Bible.SearchText = typedLookup;
                await viewModel.Bible.SearchCommand.ExecuteAsync(null).ConfigureAwait(true);
            }

            return; // 파싱·해석 실패 — VM 이 ValidationMessage 로 안내함.
        }

        // 찾은 본문 범위를 시각적으로 하이라이트(운영자 확인용).
        var start = viewModel.Bible.LastReferenceStart;
        var length = viewModel.Bible.LastReferenceLength;
        if (length > 0 && start >= 0 && start + length <= BiblePassageBox.Text.Length)
        {
            BiblePassageBox.Select(start, length);
        }

        viewModel.PreviewBibleSelection(selection);
    }

    internal static bool ShouldFallbackTypedBibleLookupToSearch(string? text)
    {
        var typedLookup = (text ?? string.Empty).Trim();
        if (typedLookup.Length == 0)
        {
            return false;
        }

        foreach (var c in typedLookup)
        {
            if (char.IsLetter(c))
            {
                return true;
            }
        }

        return false;
    }

    private int _lastOptionsTab;
    private SettingsWindow? _openOptions;

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_openOptions is { } existing)
        {
            existing.Activate();
            return;
        }
        var window = _services.GetRequiredService<SettingsWindow>();
        _openOptions = window;
        try
        {
            window.Owner = this;
            ((SettingsWindowViewModel)window.DataContext).SelectedTabIndex = _lastOptionsTab;
            var previousFolders = _settings?.Current;
            if (window.ShowDialog() == true && _settings is not null)
            {
                var current = _settings.Current;
                if (previousFolders?.PowerPoint.SourceFolder != current.PowerPoint.SourceFolder)
                    _inlinePowerPoint?.ChangeSourceFolder(current.PowerPoint.SourceFolder);
                if (previousFolders?.Media.SourceFolder != current.Media.SourceFolder)
                    _inlineMedia?.ChangeSourceFolder(current.Media.SourceFolder);
            }
            _lastOptionsTab = window.LastOperatorTab;
        }
        finally { _openOptions = null; }
    }

    private void OpenLibrary_Click(object sender, RoutedEventArgs e)
    {
        var libraryWindow = _services.GetRequiredService<LibraryWindow>();
        libraryWindow.Owner = this;
        // The window is there to keep the songs as well, so it opens; its "add" asks before the window closes.
        if (DataContext is MainViewModel shell) libraryWindow.RefuseAdd = () => shell.RefusalOf(() => shell.RefuseListEdit());
        if (libraryWindow.ShowDialog() == true && DataContext is MainViewModel viewModel)
        {
            // "라이브에 추가"로 닫혔으면 선택 곡을 예배 순서(큐)에 추가(BibleWindow 흐름과 동일).
            viewModel.AddSong(libraryWindow.SelectedSongForLive);
        }
    }

    private void OpenExternalFiles_Click(object sender, RoutedEventArgs e)
    {
        var externalFileWindow = _services.GetRequiredService<ExternalFileOperationWindow>();
        externalFileWindow.Owner = this;
        externalFileWindow.ShowDialog();
    }

    private void OpenImportExport_Click(object sender, RoutedEventArgs e)
    {
        var importExportWindow = _services.GetRequiredService<ImportExportWindow>();
        importExportWindow.Owner = this;
        importExportWindow.ShowDialog();
    }

    private async void OpenSearchUsage_Click(object sender, RoutedEventArgs e)
    {
        if (_findWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var search = _advancedSongSearch ??= _services.GetRequiredService<SearchUsageViewModel>();
        var window = _findWindow = new SearchUsageWindow(search) { Owner = this };
        await EnsureBibleLoadedOnceAsync();
        window.ConfigureBibleFind(_viewModel.Bible, Equals((LeftBrowserTabs.SelectedItem as TabItem)?.Tag, "Bibles"));
        search.SongsFound += SongsFound;
        window.BibleFindRequested += BibleFindRequested;
        window.Closed += (_, _) =>
        {
            search.CancelPendingFind();
            if (search.IsBusy) _advancedSongSearch = null;
            _findWindow = null;
            search.SongsFound -= SongsFound;
            window.BibleFindRequested -= BibleFindRequested;
        };
        window.Show();

        async void SongsFound(object? sender, EventArgs args)
        {
            if (search.LastSearch is not { } page) return;
            SelectSource("Folders");
            int request = ++_quickFindRequest;
            await EnsureLibraryLoadedOnceAsync();
            if (!_viewModel.Library.IsBrowsingConfiguredDatabase)
                await _viewModel.Library.LoadAsync();
            if (request == _quickFindRequest) _viewModel.Library.ShowSearchResults(page);
        }

        async void BibleFindRequested(object? sender, EventArgs args)
        {
            SelectSource("Bibles");
            ++_quickFindRequest;
            await _viewModel.Bible.SearchAsync();
        }

        void SelectSource(string source) => LeftBrowserTabs.SelectedItem =
            LeftBrowserTabs.Items.OfType<TabItem>().First(tab => Equals(tab.Tag, source));
    }

    private void AddExternalFile_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (viewModel.RefuseListEdit()) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiText.Get("MainWindow", "AddFileToWorshipListTitle"),
            Filter = SourceFileExtensions.DialogFilter("PowerPoint", SourceFileExtensions.PowerPoint)
                + "|" + UiText.Get("MainWindow", "FilterWordDocuments") + " (*.doc;*.docx)|*.doc;*.docx"
                + "|" + viewModel.MediaDialogFilter(UiText.Get("MainWindow", "FilterMedia"))
                + "|" + UiText.Get("MainWindow", "FilterAllFiles") + " (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) == true)
        {
            var ext = System.IO.Path.GetExtension(dialog.FileName).ToLowerInvariant();
            if (SourceFileExtensions.PowerPoint.Contains(ext))
            {
                viewModel.AddPowerPoint(dialog.FileName);
            }
            else if (ext is ".doc" or ".docx")
            {
                AddWordDocAsTextItem(viewModel, dialog.FileName);
            }
            else
            {
                viewModel.AddMedia(dialog.FileName);
            }
        }
    }

    // 레거시 .esw(Axicultus v3.2) 예배 순서 파일을 열어 현재 예배 순서로 가져온다(§3.4).
    // 세션 목록에서 열 때와 같은 파서로 헤더 메모와 곡 정보를 읽는다.
    private async void ImportLegacyWorshipList_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (viewModel.RefuseListEdit()) return;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiText.Get("MainWindow", "ImportLegacyWorshipListTitle"),
            Filter = UiText.Get("MainWindow", "FilterWorshipLists") + " (*.esw;*.json)|*.esw;*.json|" + UiText.Get("MainWindow", "FilterAllFiles") + " (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var xml = await System.IO.File.ReadAllTextAsync(dialog.FileName);
            await viewModel.OpenLegacySessionAsync(System.IO.Path.GetFileNameWithoutExtension(dialog.FileName), xml, importCopy: true);
        }
        catch (System.IO.IOException ex)
        {
            // 파일을 못 읽으면(잠김·권한 등) 조용히 실패하지 않고 운영자에게 알린다.
            viewModel.StatusText = UiText.Format("MainWindow", "WorshipListFileReadFailed", ex.Message);
            return;
        }
        catch (System.UnauthorizedAccessException ex)
        {
            viewModel.StatusText = UiText.Format("MainWindow", "WorshipListFileAccessDenied", ex.Message);
            return;
        }

    }

    // Word 문서를 텍스트 항목으로 예배 순서에 추가한다(레거시 Word 항목 — OfficeLib.WordDoc 이 본문 텍스트를 추출).
    // 본문 추출(인터롭)은 여기서, 추출 결과를 항목으로 만드는 판단(빈 문서 처리 포함)은 검증된 VM(AddWordTextItem)이 맡는다.
    private static async void AddWordDocAsTextItem(MainViewModel viewModel, string filePath)
    {
        viewModel.StatusText = UiText.Get("MainWindow", "ReadingWordDocument");
        // 상태 메시지가 화면에 먼저 그려질 틈을 준다 — 그러지 않으면 동기 COM 호출이 렌더 전에 UI 를 막아 "읽는 중"이 안 보인다.
        // (Word COM 은 STA 의존이라 Task.Run(MTA 스레드)으로 옮기지 않고, 렌더 양보 후 UI/STA 스레드에서 그대로 읽는다.)
        await Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Render);

        // OfficeLib.WordDoc.GetContents 는 try/finally 로 COM(Document·Application)을 반드시 해제한다(좀비 프로세스 방지).
        // Word 미설치·읽기 실패면 빈 문자열을 돌려주고, VM 이 그 경우를 안내 메시지로 처리한다.
        var documentText = new OfficeLib.WordDoc().GetContents(filePath);
        viewModel.AddWordTextItem(documentText);
    }

    private void SelectOutputBackgroundImage_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiText.Get("MainWindow", "SelectOutputBackgroundTitle"),
            Filter = UiText.Get("MainWindow", "FilterImages") + " (*.jpg;*.jpeg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif"
                + "|" + UiText.Get("MainWindow", "FilterAllFiles") + " (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) == true)
        {
            viewModel.SetOutputBackgroundImage(dialog.FileName);
        }
    }

    private void SelectPreviewItemBackgroundImage_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !viewModel.CanEditSelectedItemColor)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiText.Get("MainWindow", "SelectItemBackgroundTitle"),
            Filter = UiText.Get("MainWindow", "FilterImages") + " (*.jpg;*.jpeg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif"
                + "|" + UiText.Get("MainWindow", "FilterAllFiles") + " (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) == true)
        {
            viewModel.SetSelectedItemBackgroundImage(dialog.FileName);
        }
    }

    private void SelectPreviewItemMedia_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !viewModel.CanEditSelectedItemColor)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiText.Get("MainWindow", "SelectItemMediaTitle"),
            Filter = viewModel.MediaDialogFilter(UiText.Get("MainWindow", "FilterMedia")) + "|" + UiText.Get("MainWindow", "FilterAllFiles") + " (*.*)|*.*",
            CheckFileExists = true,
            InitialDirectory = ResolveMediaInitialFolder(),
        };

        if (dialog.ShowDialog(this) == true)
        {
            viewModel.SetSelectedItemMedia(dialog.FileName);
        }
    }

    private void SelectDefaultMedia_Click(object sender, RoutedEventArgs e)
    {
        var options = Media.ItemMediaOptions.Read(_viewModel.DefaultMediaFormat);
        if (options.Mode < 0 && !string.IsNullOrEmpty(_viewModel.DefaultMediaPath))
            options = options with { Mode = 2, FileName = _viewModel.DefaultMediaPath };
        var dialog = new Media.MediaAssignmentWindow(UiText.Get("MainWindow", "DefaultMedia"), options, ResolveMediaInitialFolder(),
            _viewModel.OutputDisplays, _services.GetService<Media.CameraOwnership>())
            { Owner = this, WorkingFolder = _settings?.Current.General.WorkingFolder };
        if (dialog.ShowDialog() == true && options != dialog.Options)
            _viewModel.SetDefaultMedia(dialog.Options.FileName, dialog.Options);
    }

    private void IncreaseDefaultPanelHeight_Click(object sender, RoutedEventArgs e) => _viewModel.DefaultPanelHeight++;
    private void DecreaseDefaultPanelHeight_Click(object sender, RoutedEventArgs e) => _viewModel.DefaultPanelHeight--;

    private void PickDefaultRegion2Color_Click(object sender, RoutedEventArgs e)
    {
        if (TryPickColor(_viewModel.DefaultRegion2ColorHex, out var hex))
            _viewModel.LyricsTextColor2Input = System.Drawing.ColorTranslator.FromHtml(hex).ToArgb();
    }

    private void PickDefaultTextColor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && TryPickColor(viewModel.ActiveTextColorHex, out var hex))
        {
            viewModel.ApplyTextColorHexCommand.Execute(hex);
        }
    }

    private void PickDefaultBackgroundColor_Click(object sender, RoutedEventArgs e)
    {
        if (_settings is null) return;
        var dialog = new DefaultBackgroundWindow(_settings.Current.LiveOutput) { Owner = this };
        if (dialog.ShowDialog() == true)
            _settings.SetValues(new Dictionary<string, object>
            {
                [AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb.Id] = dialog.FirstColour,
                [AxicultusSettingKeys.LyricsMonitorBackgroundColor2Argb.Id] = dialog.SecondColour,
                [AxicultusSettingKeys.LyricsMonitorBackgroundPattern.Id] = dialog.Pattern,
                [AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient.Id] = dialog.Pattern != 11,
                [AxicultusSettingKeys.LyricsMonitorBackgroundImagePath.Id] = string.Empty
            });
    }

    private void PickPanelBackColor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && TryPickColor(viewModel.ActivePanelColorHex, out var hex))
        {
            viewModel.ApplyPanelColorHexCommand.Execute(hex);
        }
    }

    private void PickPanelTextColor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && TryPickColor(viewModel.ActivePanelTextColorHex, out var hex))
        {
            viewModel.ApplyPanelTextColorHexCommand.Execute(hex);
        }
    }

    private void PickSelectedItemTextColor_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel
            && viewModel.CanEditSelectedItemColor
            && TryPickColor(viewModel.SelectedItemTextColorHex, out var hex))
        {
            viewModel.SetSelectedItemTextColorCommand.Execute(hex);
        }
    }

    private void PickSelectedItemBackgroundColor_Click(object sender, RoutedEventArgs e)
    {
        if (_settings is null || !_viewModel.CanEditSelectedItemColor) return;
        var defaults = _settings.Current.LiveOutput;
        var format = SongFormatData.Parse(_viewModel.SelectedItemFormatData);
        var display = ItemDisplayFormat.Read(_viewModel.SelectedItemFormatData);
        int pattern = display?.BackgroundPattern ?? (format?.BackgroundColorArgb1 != null ? 11 : DefaultBackgroundPattern.SelectedIndex(defaults));
        var dialog = new DefaultBackgroundWindow(defaults with
        {
            LyricsMonitorBackgroundColorArgb = format?.BackgroundColorArgb1 ?? defaults.LyricsMonitorBackgroundColorArgb,
            LyricsMonitorBackgroundColor2Argb = format?.BackgroundColorArgb2 ?? format?.BackgroundColorArgb1 ?? defaults.LyricsMonitorBackgroundColor2Argb,
            LyricsMonitorBackgroundPattern = pattern,
            LyricsMonitorBackgroundIsGradient = pattern != 11
        }) { Owner = this, Title = UiText.Get("MainWindow", "ItemBackgroundPatternTitle") };
        if (dialog.ShowDialog() == true)
            _viewModel.SetItemBackgroundPattern(dialog.FirstColour, dialog.SecondColour, dialog.Pattern);
    }

    private static bool TryPickColor(string? currentHex, out string hex)
    {
        using var dialog = new FormsColorDialog
        {
            AllowFullOpen = true,
            AnyColor = true,
            FullOpen = true,
        };

        if (TryParseDialogColor(currentHex, out var current))
        {
            dialog.Color = current;
        }

        if (dialog.ShowDialog() == FormsDialogResult.OK)
        {
            hex = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
            return true;
        }

        hex = string.Empty;
        return false;
    }

    private static bool TryParseDialogColor(string? hex, out DrawingColor color)
    {
        color = default;
        var value = (hex ?? string.Empty).Trim().TrimStart('#');
        if (value.Length == 8)
        {
            value = value[2..];
        }

        if (value.Length != 6
            || !int.TryParse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r)
            || !int.TryParse(value[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)
            || !int.TryParse(value[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            return false;
        }

        color = DrawingColor.FromArgb(r, g, b);
        return true;
    }

    private void LoadPreviewItemTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !viewModel.CanEditSelectedItemColor || viewModel.RefusePreviewEdit())
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiText.Get("MainWindow", "LoadIndividualTemplateTitle"),
            Filter = IndividualFormatTemplateFile.DialogFilter,
            InitialDirectory = ResolveSettingsTemplateInitialFolder(),
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var formatData = IndividualFormatTemplateFile.LoadFormatData(dialog.FileName);
            bool applied = false;
            if (viewModel.RefusalOf(() => applied = viewModel.ApplySelectedItemFormatDataTemplate(formatData)).Length > 0) return; // (the status line says why)
            viewModel.StatusText = applied
                ? UiText.Format("MainWindow", "IndividualTemplateLoaded", Path.GetFileName(dialog.FileName))
                : UiText.Get("MainWindow", "IndividualTemplateApplyFailed");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            viewModel.StatusText = UiText.Format("MainWindow", "IndividualTemplateReadFailed", ex.Message);
        }
    }

    private void SavePreviewItemTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || !viewModel.CanEditSelectedItemColor)
        {
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = UiText.Get("MainWindow", "SaveIndividualTemplateTitle"),
            Filter = IndividualFormatTemplateFile.DialogFilter,
            InitialDirectory = ResolveSettingsTemplateInitialFolder(),
            FileName = BuildPreviewItemTemplateFileName(viewModel.PreviewPanelItem?.Title, ".est"),
            OverwritePrompt = true,
            AddExtension = true,
            DefaultExt = ".est",
        };

        if (dialog.ShowDialog(this) != true || viewModel.RefuseTemplateFile(dialog.FileName))
        {
            return;
        }

        try
        {
            IndividualFormatTemplateFile.SaveFormatData(dialog.FileName, viewModel.SelectedItemFormatData);
            viewModel.StatusText = UiText.Format("MainWindow", "IndividualTemplateSaved", Path.GetFileName(dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            viewModel.StatusText = UiText.Format("MainWindow", "IndividualTemplateSaveFailed", ex.Message);
        }
    }

    private static string BuildPreviewItemTemplateFileName(string? title, string extension)
    {
        var baseName = string.IsNullOrWhiteSpace(title) ? "IndividualSettings" : title.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            baseName = baseName.Replace(invalid, '_');
        }

        return baseName + extension;
    }

    // 미리보기 영역으로 끌고 온 게 이미지 파일이면 "복사(배경 설정)" 커서로 알린다. 그 외(PPT/미디어 등)는 받지 않는다.
    private void PreviewArea_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasDroppedImageFile(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    // 이미지 파일을 미리보기 영역에 드롭하면 출력 배경 이미지로 설정한다(레거시 이미지→배경 드래그).
    // 드래그 제스처·파일 추출은 View, 경로 기록·렌더 반영은 검증된 VM(SetOutputBackgroundImage)이 맡는다.
    private void PreviewArea_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var imagePath = FirstDroppedImagePath(e);
        if (imagePath is not null)
        {
            viewModel.ApplyImageBackgroundItemFirst(imagePath);
        }
    }

    // 드롭 데이터에 이미지 파일이 하나라도 있는가(확장자 분류는 검증된 ExternalFileClassifier).
    private static bool HasDroppedImageFile(DragEventArgs e) => FirstDroppedImagePath(e) is not null;

    // 드롭한 파일들 중 첫 이미지 경로(없으면 null).
    private static string? FirstDroppedImagePath(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files)
        {
            return null;
        }

        foreach (var file in files)
        {
            if (Axicultus.Wpf.Shell.ExternalFileClassifier.Classify(file) == Axicultus.Wpf.Shell.ExternalFileKind.Image)
            {
                return file;
            }
        }

        return null;
    }

    // 대기 화면(Gap) "로고" 이미지 선택 — 파일 선택은 View, 경로 기록·모드 전환은 검증된 VM(SetGapItemLogoFile)이 맡는다.
    private void SelectGapLogo_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = UiText.Get("MainWindow", "SelectGapLogoTitle"),
            Filter = UiText.Get("MainWindow", "FilterImages") + " (*.jpg;*.jpeg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif"
                + "|" + UiText.Get("MainWindow", "FilterAllFiles") + " (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) == true)
        {
            viewModel.SetGapItemLogoFile(dialog.FileName);
        }
    }

    // 세션 메모 — 현재 예배 세션(예배 순서)의 운영자 메모를 편집·저장(FrmMain Session Notes 포팅).
    private void OpenSessionNotes_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        // 현재 예배 세션 이름이 없으면(아직 저장/불러오기 전) "일반" 키로 떨어진다(VM 이 처리).
        var notesViewModel = new Axicultus.Wpf.Shell.WorshipSessionNotesViewModel(
            viewModel.SessionNotesEditor,
            viewModel.CurrentWorshipListName) { NotesText = viewModel.CurrentSessionNotes, RefusalOf = viewModel.RefusalOf };

        var window = new Axicultus.Wpf.Shell.WorshipSessionNotesWindow(notesViewModel) { Owner = this };
        window.ShowDialog();
        viewModel.RefreshSessionNotes();
    }

    // PowerPoint 폴더 브라우저 — 폴더의 PPT 덱을 보고 예배 순서에 추가(FrmMain PowerP 탭 포팅).
    private void OpenPowerPointLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var pptViewModel = new Axicultus.Wpf.Library.PowerPointLibraryViewModel(
            new Axicultus.Wpf.Library.PowerPointLibraryService(),
            path => viewModel.AddPowerPoint(path), // AddPowerPoint 는 LiveQueueItem 을 반환하므로 람다로 감싼다
            ResolvePowerPointInitialFolder(),
            _services.GetService<IPowerPointRenderService>(),
            initialListingStyle: ResolveInitialPowerPointListingStyle(),
            listingStyleChanged: SavePowerPointSourceListingStyle,
            sourceFolder: _settings?.Get(AxicultusSettingKeys.PowerPointSourceFolder),
            initialSortOrder: PowerPointSourceSortOrder(), sortOrderChanged: SavePowerPointSortOrder);

        pptViewModel.RefuseAdd = viewModel.RefuseListEdit;
        var window = new Axicultus.Wpf.Library.PowerPointLibraryWindow(pptViewModel) { Owner = this };
        window.ShowDialog();
    }

    // 미디어 폴더 브라우저 — 폴더의 동영상·오디오를 보고 예배 순서에 추가(FrmMain Media 탭 포팅).
    private void OpenMediaLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var mediaViewModel = new Axicultus.Wpf.Library.MediaLibraryViewModel(
            new Axicultus.Wpf.Library.MediaLibraryService(_settings?.Current.General.WorkingFolder),
            path => viewModel.AddMedia(path), // AddMedia 는 LiveQueueItem 을 반환하므로 람다로 감싼다
            ResolveMediaInitialFolder(), sourceFolder: _settings?.Get(AxicultusSettingKeys.MediaSourceFolder));

        mediaViewModel.RefuseAdd = viewModel.RefuseListEdit;
        var window = new Axicultus.Wpf.Library.MediaLibraryWindow(mediaViewModel) { Owner = this };
        window.ShowDialog();
    }

    // 공지 화면(InfoScreen) — 자유 텍스트 안내를 입력해 회중 출력으로 송출(FrmInfoScreen 포팅).
    private Captions.CaptionConsole? _captionConsole;

    private async void StartObsControl(object sender, RoutedEventArgs e)
    {
        Loaded -= StartObsControl;
        if (_services.GetService<Captions.ObsOperator>() is not { } obs) return;
        await obs.StartAsync();
        // The tab strip is there from the start, the live tab shown (made once OBS's saved settings are read: the
        // caption tab shows them, and connecting from it writes them back).
        if (IsLoaded && _captionConsole == null) OpenCaptions(captionTab: false);
        if (obs.AutoConnect && IsLoaded)
        {
            try { await _services.GetRequiredService<Captions.CaptionBroadcastServer>().StartAsync(); }
            catch (Exception ex) { _viewModel.StatusText = UiText.Format("MainWindow", "CaptionServerStartFailed", ex.Message); }
        }
    }
    private readonly Captions.QueueRecoveryJournal? _queueRecovery;

    private void OpenCameraCaptions_Click(object sender, RoutedEventArgs e) => ShowCaptionTab(true);

    /// <summary>The caption tab while it is open (the harness drives it).</summary>
    internal Captions.CaptionConsole? CaptionTab => _captionConsole;

    // a045: the camera captions are a tab of the output (live) column: the caption follows the output screen, and the
    // preview column stays in view. The tab strip is over the column from the app's start (StartObsControl), the live
    // tab shown; the Output menu and F2 switch to the caption tab. The tabs only show and hide (the hidden caption keeps
    // following the screen).
    internal void ShowCaptionTab(bool captions)
    {
        var strip = (_captionConsole ?? OpenCaptions(captions)).Strip;
        (captions ? strip.CaptionTab : strip.LiveTab).IsChecked = true;
        ShowOutputColumnTab();
    }

    // The tab strip and the caption tab in the output column, the tab shown (no keyboard moved: see ShowCaptionTab).
    private Captions.CaptionConsole OpenCaptions(bool captionTab)
    {
        var host = new Captions.MainViewModelCaptionHost(_viewModel, _services.GetRequiredService<Media.CameraOwnership>(),
            _services.GetService<Rendering.IPowerPointRenderService>(), keyScreen: OpenKeyScreen(), atemPool: OpenAtemPool());
        host.Atem = Atem; // (or once StartAtem has made it)
        _captionHostApp = host;
        var console = new Captions.CaptionConsole(host, _services.GetRequiredService<Captions.CaptionSession>(),
            _services.GetRequiredService<Captions.CaptionBroadcastServer>(), _services.GetRequiredService<Captions.CaptionRecoveryStore>(),
            _services.GetRequiredService<Captions.ObsOperator>());
        console.Ended += CaptionsEnded;
        console.Strip.CaptionTab.IsChecked = captionTab;
        console.Strip.LiveTab.Checked += (_, _) => ShowOutputColumnTab();
        console.Strip.CaptionTab.Checked += (_, _) => ShowOutputColumnTab();
        // A click on the strip leaves the keyboard with the tab shown (a tab or the switch keeping it would take Space).
        // (not the ATEM row's: a click on a camera leaves the keyboard where it was)
        console.Strip.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
            new RoutedEventHandler((_, e) => { if (!console.Strip.InAtem(e.OriginalSource)) Dispatcher.InvokeAsync(FocusOutputColumn, DispatcherPriority.Input); }));
        CaptionStripHost.Content = console.Strip;
        CaptionHost.Content = console;
        CaptionStripHost.Visibility = Visibility.Visible;
        _captionConsole = console;
        PlaceAtemRow(); // a081: on the strip's line
        PlaceOutputButtons(); // a082: so are the live header's output buttons
        ShowOutputColumnTab(focus: false);
        return console;
    }

    private void ShowOutputColumnTab(bool focus = true)
    {
        bool captions = _captionConsole?.Strip.CaptionTab.IsChecked == true;
        if (Atem is { } atem) atem.Row.StatusDotShown = !captions; // (a077: the caption tab's ATEM chip says it there)
        CaptionHost.Visibility = captions ? Visibility.Visible : Visibility.Collapsed;
        OutputSplit.Visibility = captions ? Visibility.Collapsed : Visibility.Visible;
        if (!captions) RefitOutputPictureIfPending();
        if (focus) Dispatcher.InvokeAsync(FocusOutputColumn, DispatcherPriority.Input);
    }

    private void FocusOutputColumn()
    {
        if (_captionConsole is { IsVisible: true } captions) captions.ReleaseFocus();
        else FocusOutputArea();
    }

    // Another worship list: a new caption tab for it, on the tab shown; the main window closing: the strip goes.
    private void CaptionsEnded(bool planChanged)
    {
        bool captions = _captionConsole?.Strip.CaptionTab.IsChecked == true;
        bool keyboard = _captionConsole?.IsKeyboardFocusWithin == true; // (else Space would go to the main window's next)
        CaptionHost.Content = CaptionStripHost.Content = null;
        _captionConsole = null;
        PlaceAtemRow(); // a081: back in its own row (a new strip takes it again)
        PlaceOutputButtons(); // a082: back in the live header
        if (planChanged) Dispatcher.InvokeAsync(() =>
        {
            if (_captionConsole != null || !IsLoaded) return;
            OpenCaptions(captions);
            if (keyboard) Dispatcher.InvokeAsync(FocusOutputColumn, DispatcherPriority.Input);
        });
        else
        {
            CaptionStripHost.Visibility = CaptionHost.Visibility = Visibility.Collapsed;
            OutputSplit.Visibility = Visibility.Visible;
            RefitOutputPictureIfPending();
        }
    }

    // In the caption tab its own keys go to it (Space shows or hides the caption, Esc hides it without ending the show, the
    // arrows step, 1–4 pick the display); function keys and shortcuts with Ctrl or Alt still reach the main window.
    private bool CaptionTabKey(KeyEventArgs e) => _captionConsole?.IsKeyboardFocusWithin == true
        && IsCaptionTabKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);

    internal static bool IsCaptionTabKey(Key key, ModifierKeys modifiers) =>
        (modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 && key is not (>= Key.F1 and <= Key.F24);

    private OutputFormatWindow? _outputFormat;

    private void OpenOutputFormat_Click(object sender, RoutedEventArgs e)
    {
        if (_outputFormat == null)
        {
            _outputFormat = new OutputFormatWindow(OpenImageLibrary_Click, SelectOutputBackgroundImage_Click) { Owner = this, DataContext = DataContext };
            _outputFormat.Closed += (_, _) => _outputFormat = null;
        }
        _outputFormat.Show();
        _outputFormat.Activate();
    }

    private void OpenNoticeScreen_Click(object sender, RoutedEventArgs e) => OpenNoticeScreen(initialText: null);

    // 공지 화면 편집기를 연다(초기 텍스트가 있으면 미리 채워서). 성경 "공지 화면으로 복사"에서 재사용.
    private void OpenNoticeScreen(string? initialText)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var noticeViewModel = new Axicultus.Wpf.Shell.NoticeScreenViewModel(
            (text, options) => viewModel.PublishNotice(text, options),
            viewModel.ClearNotice,
            initialText,
            store: _services.GetRequiredService<IInfoScreenStore>(),
            // 예배 순서에 텍스트 항목으로 추가(레거시 InfoScreen 항목) — 서식(NoticeOptions)도 같이 실어 "송출"과 같은 모양으로 추가. 성공 시 true.
            addToWorshipQueue: (text, options) => viewModel.AddTextItem(text, options) is not null,
            // 글꼴 콤보 목록 — 가사 글꼴 콤보와 같은 목록(추천 앞·설치 글꼴 뒤)을 공유해 글꼴 선택을 일관되게.
            fontFamilies: viewModel.LyricsFontFamilyOptions) { RefusalOf = viewModel.RefusalOf };
        var window = new Axicultus.Wpf.Shell.NoticeScreenWindow(noticeViewModel) { Owner = this };
        window.ShowDialog();
        viewModel.RereadInfoScreenRows();
        if (_inlineInfoScreens is { } source && noticeViewModel.SelectedScreen is { Length: > 0 } screenName)
        {
            source.Load();
            source.SelectedScreen = source.Screens.FirstOrDefault(screen => screen.Name == screenName);
        }
    }

    private async Task OpenInfoScreenEditorAsync(string selectedScreenName)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var noticeViewModel = new NoticeScreenViewModel(
            (text, options) => viewModel.PublishNotice(text, options),
            viewModel.ClearNotice,
            initialText: null,
            store: _services.GetRequiredService<IInfoScreenStore>(),
            addToWorshipQueue: (text, options) => viewModel.AddTextItem(text, options) is not null,
            fontFamilies: viewModel.LyricsFontFamilyOptions) { RefusalOf = viewModel.RefusalOf };
        noticeViewModel.SelectedScreen = selectedScreenName;
        if (noticeViewModel.OpenCommand.CanExecute(null))
        {
            await noticeViewModel.OpenCommand.ExecuteAsync(null).ConfigureAwait(true);
        }

        var window = new NoticeScreenWindow(noticeViewModel) { Owner = this };
        window.ShowDialog();
        viewModel.RereadInfoScreenRows();
        if (noticeViewModel.SelectedScreen is { Length: > 0 } name)
            _recentEdits.Record(new(ResolveSongEditorDatabasePath(viewModel), "info", name, name), _viewModel.EditHistoryLimit);

        if (_inlineInfoScreens?.LoadCommand.CanExecute(null) == true)
        {
            _inlineInfoScreens.LoadCommand.Execute(null);
        }
    }

    private void BibleContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        var hasText = !string.IsNullOrEmpty(BiblePassageBox.Text);
        var hasSelection = !string.IsNullOrEmpty(BiblePassageBox.SelectedText);

        CMenuBible_SelectAll.IsEnabled = hasText;
        CMenuBible_UnselectAll.IsEnabled = hasText;
        CMenuBible_AddShow.IsEnabled = hasText;
        CMenuBible_AddRegion2.IsEnabled = hasSelection;
        CMenuBible_Copy.IsEnabled = hasSelection;
        CMenuBible_CopyInfoScreen.IsEnabled = hasText;
    }

    // 성경 본문 전체 선택(우클릭 메뉴).
    private void SelectAllBiblePassage_Click(object sender, RoutedEventArgs e)
    {
        BiblePassageBox.SelectAll();
        _viewModel.PreviewBibleSelection(_viewModel.Bible.BuildSelection(0, BiblePassageBox.SelectionLength));
    }

    private void UnselectAllBiblePassage_Click(object sender, RoutedEventArgs e)
    {
        BiblePassageBox.SelectionLength = 0;
        _viewModel.UnselectBiblePassage();
        BiblePassageBox.Focus();
    }

    // 성경 본문에서 선택한 구절을 클립보드로 복사(우클릭 메뉴). 선택이 없으면 아무것도 안 한다.
    private void CopyBiblePassage_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(BiblePassageBox.SelectedText))
        {
            BiblePassageBox.Copy();
        }
    }

    private void CopyBibleToInfoScreen_Click(object sender, RoutedEventArgs e)
    {
        var selection = ResolveBibleSelectionForAdd(_viewModel.Bible, BiblePassageBox.SelectionStart, BiblePassageBox.SelectionLength);
        var text = _viewModel.PreviewBibleSelection(selection)?.Lyrics?.Replace("\u0098", string.Empty);
        if (string.IsNullOrEmpty(text)) return;
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.ExternalException) { _viewModel.StatusText = UiText.Get("MainWindow", "ClipboardUnavailable"); }
        OpenNoticeScreen(text);
    }

    // 찬양집 색인 — 현재 곡 라이브러리를 머리글자(초성/영문/숫자)별로 묶어 보여 준다(FrmMain PraiseBook/Listing 포팅).
    private async void OpenPraiseBookIndex_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        // 라이브러리 곡 목록 → 색인 항목(제목·번호)으로 변환. 곡 폴더를 안 골랐으면 빈 목록(창이 안내 문구 표시).
        var entries = viewModel.Library.Songs
            .Select(song => new Axicultus.Wpf.Library.PraiseBookIndexEntry(song.Title, song.SongNumber, song.SongId))
            .ToList();

        var indexViewModel = new Axicultus.Wpf.Library.PraiseBookIndexViewModel(
            _services.GetRequiredService<IPraiseBookIndexService>(),
            _services.GetRequiredService<IPraiseBookStore>(),
            entries,
            initialWordCountSort: ResolveInitialPraiseBookWordCountSort(),
            wordCountSortChanged: SavePraiseBookCjkGroupStyle);

        var window = new Axicultus.Wpf.Library.PraiseBookIndexWindow(indexViewModel) { Owner = this };
        // 곡을 더블클릭해 닫혔으면(SelectedEntryForLive) 그 곡을 라이브러리에서 찾아 예배 순서에 추가(인터랙티브 목록).
        bool addEntry = window.ShowDialog() == true;
        // The praise book tab shows the books this window saved; it would write its older copy over them.
        if (_inlinePraiseBook is not null) await _inlinePraiseBook.ShowBooksSavedElsewhereAsync([.. indexViewModel.SavedBooks]);
        if (addEntry && window.SelectedEntryForLive is { } entry)
        {
            await AddPraiseBookEntriesToWorshipListAsync([entry]);
        }
    }

    private async void InlinePraiseBookSavedBooksCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressInlinePraiseBookSelectionChanged)
        {
            return;
        }

        await OpenSelectedInlinePraiseBookAsync().ConfigureAwait(true);
    }

    private async Task OpenSelectedInlinePraiseBookAsync()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        EnsureInlinePraiseBookLoadedOnce(viewModel);
        if (_inlinePraiseBook is null || InlinePraiseBookSavedBooksCombo.SelectedItem is not string name)
        {
            return;
        }

        await OpenInlinePraiseBookByNameAsync(name, persistSelection: true).ConfigureAwait(true);
    }

    private async Task OpenInlinePraiseBookByNameAsync(string name, bool persistSelection)
    {
        if (_inlinePraiseBook is null || string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        await _inlinePraiseBook.OpenBookCommand.ExecuteAsync(name).ConfigureAwait(true);
        if (persistSelection)
        {
            SaveCurrentInlinePraiseBookName(name);
        }
    }

    private async void InlinePraiseBookAddSelected_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        EnsureInlinePraiseBookLoadedOnce(viewModel);
        if (_inlinePraiseBook is null)
        {
            return;
        }

        if (viewModel.Library.SelectedSong is not { } song)
        {
            _inlinePraiseBook.StatusText = UiText.Get("MainWindow", "SelectSongInFoldersTab");
            return;
        }

        if (_inlinePraiseBook.AddEntry(new PraiseBookIndexEntry(song.Title, song.SongNumber, song.SongId)))
        {
            await SaveInlinePraiseBookIfNamedAsync();
        }
    }

    private void PB_WordCount_Click(object sender, RoutedEventArgs e)
    {
        if (_inlinePraiseBook is null)
        {
            return;
        }

        _inlinePraiseBook.ToggleWordCountSort();
        PraiseBookItems.Focus();
    }

    private async void InlinePraiseBookDeleteSelected_Click(object sender, RoutedEventArgs e)
        => await DeleteSelectedPraiseBookEntriesAsync().ConfigureAwait(true);

    private async Task DeleteSelectedPraiseBookEntriesAsync()
    {
        if (_inlinePraiseBook is null)
        {
            return;
        }

        var entries = PraiseBookItems.SelectedItems.Cast<PraiseBookIndexEntry>().ToList();
        if (_inlinePraiseBook.RemoveEntries(entries) > 0)
        {
            await SaveInlinePraiseBookIfNamedAsync().ConfigureAwait(true);
        }
    }

    private async void InlinePraiseBookItems_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source
            || ItemsControl.ContainerFromElement(PraiseBookItems, source) is not ListViewItem { DataContext: PraiseBookIndexEntry clicked }) return;
        e.Handled = true;
        await AddPraiseBookEntriesToWorshipListAsync(GetPraiseBookSelection(clicked)).ConfigureAwait(true);
    }

    private async void PraiseBookItems_KeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A)
        {
            e.Handled = true;
            PraiseBookItems.SelectAll();
            PraiseBookItems.Focus();
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Delete)
        {
            e.Handled = true;
            await DeleteSelectedPraiseBookEntriesAsync().ConfigureAwait(true);
            PraiseBookItems.Focus();
            return;
        }

        if (!IsPlainEnterKey(e))
        {
            return;
        }

        e.Handled = true;
        await AddPraiseBookEntriesToWorshipListAsync(GetPraiseBookSelection()).ConfigureAwait(true);
    }

    private async Task AddPraiseBookEntriesToWorshipListAsync(IReadOnlyList<PraiseBookIndexEntry> entries)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var added = new List<LiveQueueItem>();
        int missing = 0;
        var destination = viewModel.CurrentWorshipListName;
        foreach (var entry in entries)
        {
            if (await viewModel.AddPraiseBookSongAsync(entry).ConfigureAwait(true) is { } item)
            {
                added.Add(item);
            }
            else missing++;
            if (destination != viewModel.CurrentWorshipListName) return;
        }

        if (added.Count > 0)
        {
            ShowWorshipListTab();
            viewModel.SelectedItem = added[0];
            WorshipListPanel.QueueList.ScrollIntoView(added[0]);
            if (await viewModel.SavePendingWorshipListChangesAsync() && missing > 0)
                viewModel.StatusText = UiText.Format("MainWindow", "PraiseBookSongsAdded", added.Count, missing);
        }
    }

    private async void PraiseBookItems_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        if (PraiseBookItems.SelectedItem is PraiseBookIndexEntry entry)
        {
            await viewModel.PreviewPraiseBookSongAsync(entry).ConfigureAwait(true);
            return;
        }

        await viewModel.PreviewPraiseBookSongAsync(null).ConfigureAwait(true);
    }

    private void PraiseBookItems_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _praiseBookDragStart = e.GetPosition(null);
        _praiseBookDragCandidate = e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(PraiseBookItems, source) is ListViewItem { DataContext: PraiseBookIndexEntry entry }
                ? entry
                : null;
    }

    private void PraiseBookItems_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source
            && ItemsControl.ContainerFromElement(PraiseBookItems, source) is ListViewItem item)
        {
            item.IsSelected = true;
            item.Focus();
        }

        PraiseBookItems.Focus();
    }

    private void PraiseBookItems_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_praiseBookDragCandidate is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var moved = e.GetPosition(null) - _praiseBookDragStart;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var selection = GetPraiseBookSelection(_praiseBookDragCandidate);
        if (selection.Count == 0)
        {
            _praiseBookDragCandidate = null;
            return;
        }

        _praiseBookDragCandidate = null;
        var data = selection.Count == 1
            ? new DataObject(typeof(PraiseBookIndexEntry), selection[0])
            : new DataObject(typeof(PraiseBookIndexEntry[]), selection.ToArray());
        AppDragDrop.DoDragDrop(
            PraiseBookItems,
            data,
            DragDropEffects.Copy);
    }

    private IReadOnlyList<PraiseBookIndexEntry> GetPraiseBookSelection(PraiseBookIndexEntry? preferredEntry = null)
    {
        var selection = PraiseBookItems.SelectedItems
            .OfType<PraiseBookIndexEntry>()
            .ToList();

        if (preferredEntry is not null && !selection.Contains(preferredEntry))
        {
            selection.Clear();
            selection.Add(preferredEntry);
        }

        if (selection.Count == 0 && PraiseBookItems.SelectedItem is PraiseBookIndexEntry selected)
        {
            selection.Add(selected);
        }

        if (_inlinePraiseBook is null || selection.Count <= 1)
        {
            return selection;
        }

        return selection
            .OrderBy(entry =>
            {
                var index = _inlinePraiseBook.Entries.IndexOf(entry);
                return index < 0 ? int.MaxValue : index;
            })
            .ToArray();
    }

    private void CMenuPraiseB_Opened(object sender, RoutedEventArgs e)
    {
        var hasItems = _inlinePraiseBook?.Entries.Count > 0;
        var hasSelection = PraiseBookItems.SelectedItems.Count > 0;

        CMenuPraiseB_Edit.IsEnabled = hasSelection;
        CMenuPraiseB_Edit.Header = EditItemMenuHeader((PraiseBookItems.SelectedItem as PraiseBookIndexEntry)?.Title);
        PB_Delete.IsEnabled = hasSelection;
        PB_Word.IsEnabled = hasItems;
        PB_Html.IsEnabled = hasItems;
    }

    private void CMenuPraiseB_SelectAll_Click(object sender, RoutedEventArgs e)
    {
        PraiseBookItems.SelectAll();
        PraiseBookItems.Focus();
    }

    private void CMenuPraiseB_UnselectAll_Click(object sender, RoutedEventArgs e)
    {
        PraiseBookItems.SelectedItems.Clear();
        PraiseBookItems.Focus();
    }

    private async void CMenuPraiseB_Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_inlinePraiseBook?.ClearEntries() > 0)
        {
            await SaveInlinePraiseBookIfNamedAsync();
        }
    }

    private async void CMenuPraiseB_Edit_Click(object sender, RoutedEventArgs e)
    {
        if (PraiseBookItems.SelectedItem is not PraiseBookIndexEntry entry
            || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        await OpenPraiseBookSongEditorAsync(viewModel, entry).ConfigureAwait(true);
    }

    private async Task OpenPraiseBookSongEditorAsync(MainViewModel viewModel, PraiseBookIndexEntry entry)
    {
        await EnsureLibraryLoadedOnceAsync().ConfigureAwait(true);
        var songId = await ResolvePraiseBookSongIdAsync(viewModel, entry);
        if (songId <= 0)
        {
            viewModel.StatusText = UiText.Get("MainWindow", "SelectPraiseBookSongToEdit");
            return;
        }

        var databasePath = ResolveSongEditorDatabasePath(viewModel);
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            viewModel.StatusText = UiText.Get("MainWindow", "AdminDbPathMissingForPraiseBook");
            return;
        }

        var detailRepository = _services.GetRequiredService<IAdminSongDetailRepository>();
        SongDetail? detail;
        try
        {
            detail = await detailRepository.GetSongDetailAsync(databasePath, songId).ConfigureAwait(true);
        }
        catch (Exception ex) when (MainViewModel.IsSongDatabaseError(ex))
        {
            // Called from async void handlers: a database that cannot be read must not end the app.
            viewModel.StatusText = UiText.Format("MainWindow", "SongDatabaseReadFailed", ex.Message);
            return;
        }
        if (detail is null)
        {
            viewModel.StatusText = UiText.Format("MainWindow", "PraiseBookSongNotFound", songId);
            return;
        }

        var folder = viewModel.Library.Folders.FirstOrDefault(f => f.FolderNo == detail.FolderNo)
            ?? new SongFolderSummary(detail.FolderNo, UiText.Format("MainWindow", "FolderFallbackName", detail.FolderNo), true, 0);
        var song = new SongSummary(
            detail.SongId,
            detail.Title,
            detail.AlternateTitle,
            detail.FolderNo,
            detail.SongNumber,
            detail.Category,
            detail.Key,
            detail.Lyrics,
            detail.Copyright);

        var editorWindow = _services.GetRequiredService<SongEditorWindow>();
        editorWindow.Owner = this;
        if (editorWindow.DataContext is not SongEditorViewModel editorViewModel)
        {
            viewModel.StatusText = UiText.Get("MainWindow", "SongEditorInitFailed");
            return;
        }

        await editorViewModel.LoadAsync(databasePath, folder, song).ConfigureAwait(true);
        if (editorWindow.ShowDialog() != true)
        {
            return;
        }
        RecordSongEdit(editorViewModel);

        await viewModel.Library.LoadAsync().ConfigureAwait(true);
        if (viewModel.Library.SelectFolderByNo(editorViewModel.FolderNo))
        {
            await viewModel.Library.LoadSongsForSelectedFolderAsync().ConfigureAwait(true);
        }

        if (editorViewModel.SongId is int savedSongId)
        {
            viewModel.Library.SelectSongById(savedSongId);
        }
    }

    private static async Task<int> ResolvePraiseBookSongIdAsync(MainViewModel viewModel, PraiseBookIndexEntry entry)
    {
        if (entry.SongId > 0)
        {
            return entry.SongId;
        }

        var song = await viewModel.Library.FindLegacyPraiseBookSongAsync(entry);
        return song?.SongId ?? 0;
    }

    private async void InlinePraiseBookExportHtml_Click(object sender, RoutedEventArgs e) => await ExportPraiseBookDocumentAsync(html: true);

    private async void InlinePraiseBookExportRtf_Click(object sender, RoutedEventArgs e) => await ExportPraiseBookDocumentAsync(html: false);

    private async Task ExportPraiseBookDocumentAsync(bool html)
    {
        if (_inlinePraiseBook is not { Entries.Count: > 0 } book) return;
        var format = html ? "HTML" : "RTF";
        var extension = html ? ".html" : ".rtf";
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = UiText.Format("MainWindow", "SavePraiseBookTitle", format), DefaultExt = extension,
            Filter = $"{format} (*{extension})|*{extension}",
            FileName = BuildPraiseBookExportFileName(extension)
        };
        if (dialog.ShowDialog(this) != true) return;
        var title = string.IsNullOrWhiteSpace(book.CurrentBookName) ? "찬양집" : book.CurrentBookName; // not UI text
        var entries = book.Entries.ToArray();
        var database = ResolveSongEditorDatabasePath(_viewModel);
        var repository = _services.GetRequiredService<IAdminDatabaseRepository>();
        try
        {
            var document = await Task.Run(async () =>
                PraiseBookDocument.Build(title, entries, await repository.GetMatchingSongsAsync(database,
                    entries.Where(e => e.SongId != 0).Select(e => e.SongId).ToHashSet(),
                    entries.Where(e => e.SongId == 0).Select(e => e.Title).ToHashSet(StringComparer.OrdinalIgnoreCase)).ConfigureAwait(false), html));
            await File.WriteAllTextAsync(dialog.FileName, document, new System.Text.UTF8Encoding(false));
            book.StatusText = UiText.Format("MainWindow", "PraiseBookSaved", format, dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or System.Data.Common.DbException)
        {
            book.StatusText = ex.Message;
            MessageBox.Show(this, ex.Message, UiText.Get("MainWindow", "PraiseBookDocumentTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task SaveInlinePraiseBookIfNamedAsync()
    {
        if (_inlinePraiseBook is not null && !string.IsNullOrWhiteSpace(_inlinePraiseBook.CurrentBookName))
        {
            await _inlinePraiseBook.SaveAsCommand.ExecuteAsync(_inlinePraiseBook.CurrentBookName);
        }
    }

    private string BuildPraiseBookExportFileName(string extension)
    {
        var baseName = string.IsNullOrWhiteSpace(_inlinePraiseBook?.CurrentBookName)
            ? "PraiseBook"
            : _inlinePraiseBook.CurrentBookName.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            baseName = baseName.Replace(invalid, '_');
        }

        return baseName + extension;
    }

    private void OpenImageLibrary_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        // 시작 폴더: 작업 폴더(있으면), 없으면 사진 폴더. 운영자는 창에서 폴더를 바꿀 수 있다.
        var workingFolder = _services.GetRequiredService<ISettingsService>().Current.General.WorkingFolder;
        var initialFolder = !string.IsNullOrWhiteSpace(workingFolder) && Directory.Exists(workingFolder)
            ? workingFolder
            : UserFolders.Get(Environment.SpecialFolder.MyPictures);

        var libraryViewModel = new Axicultus.Wpf.Library.ImageLibraryViewModel(
            new Axicultus.Wpf.Rendering.ImageLibraryService(),
            LoadThumbnail,
            viewModel.SetOutputBackgroundImage,
            () => viewModel.ClearOutputBackgroundImageCommand.Execute(null),
            initialFolder,
            path => viewModel.SetSelectedItemBackgroundImageCommand.Execute(path),
            () => viewModel.SetSelectedItemBackgroundImageCommand.CanExecute(null));

        var window = new Axicultus.Wpf.Library.ImageLibraryWindow(libraryViewModel) { Owner = this };
        window.ShowDialog();
    }

    // 모든 설정 초기화(레거시 Tools "Clear Axicultus Registry Settings and Exit") — 설정이 꼬여 앱이 이상할 때
    // 쓰는 복구 탈출구. 파괴적(되돌릴 수 없음)이라 확인을 받은 뒤, 기본값으로 되돌리고 앱을 다시 시작한다.
    private async void ResetAllSettings_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        // What is reset and what is kept: SettingsService.KeptOnRestoreDefaults.
        string title = Localization.MenuTextExtension.Plain(nameof(Axicultus.Localization.MenuText.ResetSettings_Title));
        var confirm = MessageBox.Show(
            this,
            Localization.MenuTextExtension.Plain(nameof(Axicultus.Localization.MenuText.ResetSettings_Confirm)),
            title,
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel); // 기본 선택은 '취소' — 실수로 Enter 쳐도 초기화되지 않게.
        if (confirm != MessageBoxResult.OK)
        {
            return;
        }

        if (!await viewModel.SavePendingWorshipListChangesAsync())
        {
            MessageBox.Show(this, viewModel.StatusText, Localization.MenuTextExtension.Plain(nameof(Axicultus.Localization.MenuText.File_SaveWorshipList)),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!viewModel.ResetAllSettingsToDefaults())
        {
            // 설정 파일 쓰기 실패(권한·잠김 등) — 알리고 앱은 그대로 둔다(엉뚱하게 재시작하지 않게).
            MessageBox.Show(
                this,
                Localization.MenuTextExtension.Plain(nameof(Axicultus.Localization.MenuText.ResetSettings_Failed)),
                title,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        // 기본값이 디스크에 저장됐다 — 새 인스턴스를 띄우고 현재 인스턴스를 닫아 깨끗한 상태로 다시 시작한다.
        // 닫을 때 창 위치·패널 비율을 다시 저장하면 방금 되돌린 기본값이 덮이므로, OnClosing 저장을 끈다(레거시와 동일).
        _suppressSettingsSaveOnClose = true;

        // 새 인스턴스를 띄워 재시작한다. 실행 파일 경로를 못 찾거나 실행이 실패하면(파일 잠김·정책 차단 등) 자동 재시작은
        // 포기하되, 설정은 이미 기본값으로 저장됐으니 종료는 그대로 진행하고 수동 재실행을 안내한다(어정쩡한 상태 방지).
        var restarted = false;
        var exePath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exePath))
        {
            try
            {
                Process.Start(exePath);
                restarted = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ResetSettings] Restart launch failed: {ex.Message}");
            }
        }

        if (!restarted)
        {
            MessageBox.Show(
                this,
                Localization.MenuTextExtension.Plain(nameof(Axicultus.Localization.MenuText.ResetSettings_RestartManually)),
                title,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        Application.Current.Shutdown();
    }

    // 썸네일 로더 — 140px 폭으로 다운스케일 디코딩해 메모리를 아끼고 빠르게 그린다.
    // 디코딩 실패(잠김·손상·미지원)면 null → 갤러리는 파일명만 보여 준다(안전 강등).
    private static System.Windows.Media.Imaging.BitmapImage? LoadThumbnail(string path)
    {
        try
        {
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.CreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = 140;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private async void OpenManageWorshipLists_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            var window = new ManageWorshipListsWindow(viewModel, _services.GetRequiredService<IPraiseBookStore>()) { Owner = this };
            window.ShowDialog();
            if (_inlinePraiseBook is not null) await _inlinePraiseBook.ShowBooksSavedElsewhereAsync(window.SavedPraiseBooks);
        }
    }

    private void OpenBible_Click(object sender, RoutedEventArgs e)
    {
        if ((DataContext as MainViewModel)?.RefuseListEdit() == true) return; // (all the window gives is a row)
        var bibleWindow = _services.GetRequiredService<BibleWindow>();
        bibleWindow.Owner = this;
        if (bibleWindow.ShowDialog() == true && DataContext is MainViewModel viewModel)
        {
            viewModel.AddBibleSelection(bibleWindow.SelectedSelection);
        }
    }

    // 성경 버전 관리 창(이름 변경) — 셸의 Bible VM 을 공유하므로 변경이 좌측 성경 탭에도 반영된다.
    private void OpenBibleVersionManager_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            var window = new Axicultus.Wpf.Library.BibleVersionManagerWindow(viewModel.Bible) { Owner = this };
            window.ShowDialog();
        }
    }

    private void OpenHelp_Click(object sender, RoutedEventArgs e)
    {
        var helpWindow = _services.GetRequiredService<HelpWindow>();
        helpWindow.Owner = this;
        helpWindow.ShowDialog();
    }

    private LicenceWindow? _licenceWindow;

    // Not a dialog: the service goes on while a sign-in waits for the server.
    private void OpenLicence_Click(object sender, RoutedEventArgs e)
    {
        if (_licenceWindow is { } open) { open.Activate(); return; }
        _licenceWindow = _services.GetRequiredService<LicenceWindow>();
        _licenceWindow.Owner = this;
        _licenceWindow.Registered = _viewModel.ApplyLicence;
        _licenceWindow.Closed += (_, _) => _licenceWindow = null;
        _licenceWindow.Show();
    }

    private void OpenRegistration_Click(object sender, RoutedEventArgs e)
    {
        var registrationWindow = _services.GetRequiredService<RegistrationWindow>();
        registrationWindow.Owner = this;
        registrationWindow.ShowDialog();
    }

    private void OpenAbout_Click(object sender, RoutedEventArgs e)
    {
        var aboutWindow = _services.GetRequiredService<AboutWindow>();
        aboutWindow.Owner = this;
        aboutWindow.ShowDialog();
    }

    // ─── 메뉴바(편집) 곡/폴더 관리 창 런처 — 레거시 FrmCopy/Move/Delete/Recover/SmartMerge/RearrangeFolders 대응. ───
    // 이 창들은 빈 상태로 열면 안 되고 컨텍스트(선택 곡·폴더·DB 경로·폴더 목록)를 주입해야 동작한다.
    // 셸의 좌측 "라이브러리" 탭이 이미 그 컨텍스트(_viewModel.Library)를 갖고 있어 LibraryWindow 와 동일하게 주입한다.
    // 곡이 필요한 작업(복사/이동/삭제/폴더정리)은 선택이 없으면 안내만 하고 창을 열지 않는다(빈 창 방지).

    private void SongCopy_Click(object sender, RoutedEventArgs e)
        => LaunchSongContextWindow<SongCopyWindow, SongCopyViewModel>(
            UiText.Get("MainWindow", "SelectSongToCopy"),
            (vm, lib, songs) => vm.Load(lib.DatabasePath, songs, lib.Folders),
            vm => vm.StatusMessage);

    private void SongMove_Click(object sender, RoutedEventArgs e)
        => LaunchSongContextWindow<SongMoveWindow, SongMoveViewModel>(
            UiText.Get("MainWindow", "SelectSongToMove"),
            (vm, lib, songs) => vm.Load(lib.DatabasePath, songs, lib.Folders),
            vm => vm.StatusMessage);

    private void SongDelete_Click(object sender, RoutedEventArgs e)
        => LaunchSongContextWindow<SongDeleteWindow, SongDeleteViewModel>(
            UiText.Get("MainWindow", "SelectSongToDelete"),
            (vm, lib, songs) => vm.Load(lib.DatabasePath, songs, lib.Folders),
            vm => vm.StatusMessage);

    private async void FolderEditor_Click(object sender, RoutedEventArgs e)
    {
        await EnsureLibraryLoadedOnceAsync();
        var library = _viewModel.Library;
        var dialog = new FolderOrderWindow(library.Folders.Where(folder => folder.FolderNo > 0), library.SelectedFolder) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            await library.SaveFolderOrderAsync(dialog.OrderedFolders);
            _viewModel.StatusText = library.StatusMessage;
        }
    }

    // 복구·병합은 곡 선택이 필요 없고 DB 경로(+폴더 목록)만 있으면 된다 — 셸 라이브러리의 DB 경로를 쓴다.
    private void SongRecover_Click(object sender, RoutedEventArgs e)
        => LaunchDatabaseContextWindow<SongRecoveryWindow, SongRecoveryViewModel>(
            (vm, lib) => vm.Load(lib.DatabasePath));

    private void OpenScoreEditor_Click(object sender, RoutedEventArgs e) =>
        Axicultus.ScoreEditor.SongScoreEditor.Show(
            new System.Windows.Interop.WindowInteropHelper(this).Handle,
            (DataContext as MainViewModel)?.Library.SelectedSong?.Title ?? "");

    private void SongMerge_Click(object sender, RoutedEventArgs e)
        => LaunchDatabaseContextWindow<SongMergeWindow, SongMergeViewModel>(
            (vm, lib) => vm.Load(lib.DatabasePath, lib.Folders));

    // 곡 컨텍스트(선택 곡+폴더)가 필요한 창 — 선택이 없으면 안내만 하고 열지 않는다.
    // FrmMain copies, moves and deletes every selected song, not only the current row.
    private async void LaunchSongContextWindow<TWindow, TViewModel>(
        string noSelectionMessage,
        Action<TViewModel, LibraryViewModel, IReadOnlyList<SongSummary>> load,
        Func<TViewModel, string> resultMessage)
        where TWindow : Window
        where TViewModel : class
    {
        var lib = _viewModel.Library;
        var songs = GetLibrarySongSelection(_viewModel);
        if (songs.Count == 0)
        {
            lib.StatusMessage = noSelectionMessage;
            return;
        }

        TViewModel? dialog = null;
        if (!TryOpenContextWindow<TWindow, TViewModel>(lib, (vm, library) => { dialog = vm; load(vm, library, songs); }))
        {
            return;
        }

        try
        {
            await lib.LoadAsync(); // the work done shows: the shell's library list is read again
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Data.Common.DbException)
        {
            lib.StatusMessage = ex.Message; // async void: nothing may escape
            return;
        }

        if (dialog is not null)
        {
            lib.StatusMessage = resultMessage(dialog); // the dialog has closed: how many songs were handled, which were left out
        }
    }

    // DB 경로만 필요한 창(복구/병합).
    private async void LaunchDatabaseContextWindow<TWindow, TViewModel>(Action<TViewModel, LibraryViewModel> load)
        where TWindow : Window
        where TViewModel : class
    {
        var lib = _viewModel.Library;
        if (string.IsNullOrWhiteSpace(lib.DatabasePath))
        {
            lib.StatusMessage = UiText.Get("MainWindow", "SetAdminDbPathFirst");
            return;
        }

        if (!TryOpenContextWindow<TWindow, TViewModel>(lib, load))
        {
            return;
        }

        await lib.LoadAsync();
    }

    // 공통: DI 로 창을 만들고 VM 에 컨텍스트를 주입한 뒤 모달로 띄운다. 확정(true) 시 true 반환.
    private bool TryOpenContextWindow<TWindow, TViewModel>(LibraryViewModel lib, Action<TViewModel, LibraryViewModel> load)
        where TWindow : Window
        where TViewModel : class
    {
        var window = _services.GetRequiredService<TWindow>();
        window.Owner = this;
        if (window.DataContext is not TViewModel viewModel)
        {
            return false;
        }

        load(viewModel, lib);
        return window.ShowDialog() == true;
    }

    // 보기 메뉴 — 작업 폴더를 탐색기로 연다(레거시 Menu_AxicultusFolder 대응).
    private void OpenAxicultusFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = _services.GetRequiredService<ISettingsService>().Current.General.WorkingFolder;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            MessageBox.Show(this, UiText.Get("MainWindow", "WorkingFolderNotFound"),
                UiText.Get("MainWindow", "AxicultusFolderTitle"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // UseShellExecute=true 로 탐색기에서 폴더를 연다(경로에 공백이 있어 따옴표로 감싼다).
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    // 파일 메뉴 — 종료(레거시 Menu_Exit). 창을 닫으면 OnClosed 가 정리한다.
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    // 창 핸들이 만들어진 직후(표시 전) 저장된 크기·위치를 화면 안으로 보정해 복원한다(레거시 FrmMain 창 상태 복원).
    // 좌측 브라우저/예배순서 패널 높이 비율의 안전 범위(%, 한 패널이 사라지지 않도록 — 행 MinHeight 와 이중 안전).
    private const int BrowserSplitMinPercent = 15;
    private const int BrowserSplitMaxPercent = 85;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _displayRefresh.Tick += RefreshAfterDisplayChange;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        // Remote Desktop: told once the window is on screen when the app starts inside such a session, and when one connects.
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
        ContentRendered += (_, _) => { if (System.Windows.Forms.SystemInformation.TerminalServerSession) WarnRemoteDesktop(); };
        _viewModel.RefreshDisplays();
        RestoreWindowPlacement();
        RestoreBrowserSplit();
    }

    // 닫기 직전에 현재 창 크기·위치·최대화 상태와 좌측 패널 높이 비율을 설정에 저장한다(다음 실행 때 복원).
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (_waitingForWorshipListSave || (!_discardWorshipListChangesOnClose && _viewModel.HasPendingWorshipListSave))
        {
            e.Cancel = true;
            if (!_waitingForWorshipListSave)
            {
                _waitingForWorshipListSave = true;
                Dispatcher.InvokeAsync(SaveWorshipListAndCloseAsync);
            }
            return;
        }
        // FrmMain always has a named session, so its list is always on disk. Here a list can have no name (first
        // run, or its list was deleted): rows added to it would be dropped without a word.
        if (!_discardWorshipListChangesOnClose && _viewModel.HasUnnamedWorshipListChanges)
        {
            var answer = MessageBox.Show(this,
                UiText.Format("MainWindow", "UnnamedWorshipListUnsaved", _viewModel.Queue.Count),
                UiText.Get("MainWindow", "SaveWorshipListTitle"), MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Yes);
            if (answer != MessageBoxResult.No)
            {
                e.Cancel = true;
                if (answer == MessageBoxResult.Yes) Dispatcher.InvokeAsync(() => OpenManageWorshipLists_Click(this, new RoutedEventArgs()));
                return;
            }
        }
        // 모든 설정 초기화(복구)로 닫는 중이면 창 위치·패널 비율을 저장하지 않는다 — 방금 되돌린 기본값을 덮어쓰지 않게.
        if (!_suppressSettingsSaveOnClose)
        {
            SaveWindowPlace();
        }

        _captionConsole?.EndSession();
    }

    private async Task SaveWorshipListAndCloseAsync()
    {
        try
        {
            if (!await _viewModel.SavePendingWorshipListChangesAsync())
            {
                if (MessageBox.Show(this, _viewModel.StatusText + "\n\n" + UiText.Get("MainWindow", "ExitWithoutSavingConfirm"),
                    UiText.Get("MainWindow", "SaveWorshipListTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                    != MessageBoxResult.Yes) return;
                _discardWorshipListChangesOnClose = true;
            }
        }
        finally { _waitingForWorshipListSave = false; }

        try { Close(); }
        finally { _discardWorshipListChangesOnClose = false; }
    }

    private void RestoreBrowserSplit()
    {
        if (_settings is null)
        {
            return;
        }

        try
        {
            if (LiveListRows(_settings) is var (list, picture))
            {
                // The settings may have hidden the live picture already: the rows are then for when it shows again.
                if (_livePictureRows is not null) _livePictureRows = (list, picture);
                else (OutputTopControlRow.Height, OutputBottomScreenRow.Height) = (list, picture);
            }

            var percent = _settings.Get(AxicultusSettingKeys.MainBrowserSplitPercent);
            // 저장된 적 없음(0)이거나 안전 범위 밖이면 XAML 기본 비율을 그대로 둔다(무회귀).
            if (percent is < BrowserSplitMinPercent or > BrowserSplitMaxPercent)
            {
                return;
            }

            // 두 행을 별(star) 비율로 설정 — 측정 전이어도 동작하고, 창 크기가 바뀌어도 비율이 유지된다.
            BrowserRow.Height = new GridLength(percent, GridUnitType.Star);
            WorshipQueueRow.Height = new GridLength(100 - percent, GridUnitType.Star);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MainWindow] Panel ratio restore failed: {ex.Message}");
        }
    }

    private void SaveWindowPlace()
    {
        if (_settings is null)
        {
            return;
        }

        try
        {
            var place = PlaceOf(this, BrowserRow.ActualHeight, WorshipQueueRow.ActualHeight);
            SaveSplits(_settings, ClassicSourceColumn.ActualWidth, ClassicFrmMainConsole.ActualWidth - ConsoleSplitterWidth, ItemSettingsDefaultWidth,
                _livePictureRows ?? (OutputTopControlRow.Height, OutputBottomScreenRow.Height), place);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MainWindow] Window placement or panel ratio save failed: {ex.Message}"); // (the next start uses the last ones)
        }
    }

    private void RestoreWindowPlacement()
    {
        if (_settings is null)
        {
            return;
        }

        try
        {
            var placement = WindowPlacementCalculator.ComputeRestore(
                _settings.Get(AxicultusSettingKeys.MainWindowLeft),
                _settings.Get(AxicultusSettingKeys.MainWindowTop),
                _settings.Get(AxicultusSettingKeys.MainWindowWidth),
                _settings.Get(AxicultusSettingKeys.MainWindowHeight),
                _settings.Get(AxicultusSettingKeys.MainWindowMaximized),
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight,
                MinWidth,
                MinHeight);

            // 저장된 적 없으면(null) XAML 의 기본 크기·시작 위치를 그대로 둔다(무회귀).
            if (placement is not { } p)
            {
                return;
            }

            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = p.Left;
            Top = p.Top;
            Width = p.Width;
            Height = p.Height;
            if (p.Maximized)
            {
                WindowState = WindowState.Maximized;
            }
        }
        catch (Exception ex)
        {
            // 창 복원 실패가 시작 자체를 막으면 안 된다 — 기본 배치로 진행.
            Debug.WriteLine($"[MainWindow] Window placement restore failed: {ex.Message}");
        }
    }

    // The window's place and the browser's share of the left side, as the settings keep them.
    internal static Dictionary<string, object> PlaceOf(Window window, double browserHeight, double queueHeight)
    {
        var place = new Dictionary<string, object>();
        var percent = WindowPlacementCalculator.ComputeSplitPercent(browserHeight, queueHeight, BrowserSplitMinPercent, BrowserSplitMaxPercent);
        if (percent > 0) place[AxicultusSettingKeys.MainBrowserSplitPercent.Id] = percent; // (0: not laid out, not saved)

        // 일반 상태면 현재 좌표·실제 크기를, 최대화/최소화 상태면 RestoreBounds(원래 크기·위치)를 저장한다 —
        // 그래야 다음에 최대화를 풀었을 때 올바른 크기로 돌아간다.
        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
            : window.RestoreBounds;

        if (bounds.Width <= 0 || bounds.Height <= 0) return place; // (no size: not saved)
        place[AxicultusSettingKeys.MainWindowLeft.Id] = (int)Math.Round(bounds.Left);
        place[AxicultusSettingKeys.MainWindowTop.Id] = (int)Math.Round(bounds.Top);
        place[AxicultusSettingKeys.MainWindowWidth.Id] = (int)Math.Round(bounds.Width);
        place[AxicultusSettingKeys.MainWindowHeight.Id] = (int)Math.Round(bounds.Height);
        place[AxicultusSettingKeys.MainWindowMaximized.Id] = window.WindowState == WindowState.Maximized;
        return place;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Library.TitleFilterApplying -= CaptureFilterSelection;
        _viewModel.Library.TitleFilterApplied -= RestoreFilterSelection;
        _shortcuts.OutputWindowKey = null;
        CloseLiveDevices();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
        _displayRefresh.Stop();
        _displayRefresh.Tick -= RefreshAfterDisplayChange;
        _powerPointPositionTimer.Stop();
        SlidesAheadTimer.Stop();
        _autoRotateTimer.Stop();
        _queueRecovery?.Dispose();
        PreviewSample.Dispose();
        OutputSample.Dispose();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.Session.SessionChanged -= OnSessionChangedForSample;

        if (DataContext is IDisposable disposable)
        {
            disposable.Dispose();
        }

        base.OnClosed(e);
    }
}
