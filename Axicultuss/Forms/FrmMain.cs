using static Axicultus.Interop.DesktopWindows;
using Axicultus.Properties;
using OfficeLib;
using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using System.Linq;
using System.Data;
using System.Threading.Tasks;
using Axicultus.Util;
using Axicultus.Localization;
using System.Threading;
using Axicultus.SQLite;
using Axicultus.Module;
using MethodInvoker = System.Windows.Forms.MethodInvoker;
using Type = System.Type;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Resources;
using System.Collections;
using System.Collections.Generic;
using System.Drawing.Imaging;

using System.ComponentModel.Design;




#if SQLite
using DbConnection = System.Data.SQLite.SQLiteConnection;
using DbCommand = System.Data.SQLite.SQLiteCommand;
using DbDataReader = System.Data.SQLite.SQLiteDataReader;
#elif MariaDB
using DbConnection = MySql.Data.MySqlClient.MySqlConnection;
using DbDataAdapter = MySql.Data.MySqlClient.MySqlDataAdapter;
using DbCommandBuilder = MySql.Data.MySqlClient.MySqlCommandBuilder;
using DbCommand = MySql.Data.MySqlClient.MySqlCommand;
using DbDataReader = MySql.Data.MySqlClient.MySqlDataReader;
using DbTransaction = MySql.Data.MySqlClient.MySqlTransaction;
#endif

namespace Axicultus;

public partial class FrmMain : Form
{
    // Fields, Constants, and Enums moved to FrmMain.Fields.cs

    public FrmMain()
    {
        InitializeComponent();
        UiText.ApplyTo(this);
        ApplyMenuText();
        FormClosed += Form1_FormClosed;
        WatchFirstShown();
        WatchOnAir();

        _keyboardHandler = new KeyboardActionHandler(this);
        _globalShortcuts = new GlobalShortcutRouter(
            key => TryPostGlobalInput(() => _keyboardHandler.HandleGlobalFunctionKey(key)),
            (key, control) => TryPostGlobalInput(() => _keyboardHandler.HandleGlobalArrowKey(key, control)),
            action => TryPostGlobalInput(() => RunMediaKey(action)));
        WireMediaKeys();
        WatchOtherProgramsDrags(this, WorshipListItems, PraiseBookItems, PreviewScreen);
        worshipListDragTimer.Tick += (_, _) => Guard("show the place of the drag", ShowWorshipListDragPlace);
        Disposed += (_, _) => worshipListDragTimer.Dispose();

        Init();
        frmMain = this;
    }

    private void Init()
    {
        if (!Gf.InitAxicultusDir())
        {
            Gf.Startup.SplashCanClose = true;
            Close();
        }
        else if (!InitFormControls())
        {
            Gf.Startup.SplashCanClose = true;
            Close();
        }
    }

    private void Form1_Load(object sender, EventArgs e)
    {

        // Keyboard hooking
        RemoveHookBlackScreen();
        AddHookBlackScreen();
        UpdateBlackScreenShortcut();

        RemoveHookSlideUpDown();
        AddHookSlideUpDown();

        // The PowerPoint gate's state changes are logged and told (before any PowerPoint call of the main form).
        Gf.HookPowerPointGate();

        Gf.WMP_Present = DShowPlayerPresent();
        if (WorshipListItems.Items.Count > 0)
        {
            WorshipListIndexChanged(0, GetFirstItem: true);
        }
        LiveShow.OnMessage += LiveShow_OnMessage;

        MainPPT.Init();
        Gf.MainFormPPT = MainPPT;
        TimerToFront.Start();
        Gf.Startup.SplashCanClose = true;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnMonitorSettingsChanged;
        Disposed += (_, _) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnMonitorSettingsChanged;
        // Remote Desktop (FrmMain.Events.cs): told when the app starts inside such a session and when one connects.
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
        Disposed += (_, _) => Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
        Shown += (_, _) => { if (SystemInformation.TerminalServerSession) WarnRemoteDesktop(); };
        // First, before any WPF object (the ATEM row, the captions): an exception that reaches the WPF dispatcher would
        // otherwise leave Application.Run and end the app (a047 design 2g.1). Kept until the form is disposed (the caption
        // tab's last save and anything queued while it closes are still caught).
        var endCatching = CatchCaptionExceptions(System.Windows.Threading.Dispatcher.CurrentDispatcher,
            error => WriteDebugLogThrottled("WPF (camera captions, ATEM)", error));
        Disposed += (_, _) => endCatching();
        AddLiveCamera(); // the live camera's menu, button and status (FrmMain.LiveCamera.cs)
        StartAtemAfterFirstPaint(); // the ATEM camera buttons (FrmMain.Atem.cs), under the caption strip
        StartCaptions(); // the camera caption tab (FrmMain.Captions.cs)
        WatchLicence(); // the licence's banner and format panels (FrmMain.Licence.cs)

        // Test resource extraction (25.12.26)
        //string outputDir = @"E:\WorkSpace\wp - ms\dev\Axicultus_v2.5.9\frmMainResource";
        //string resxPath = @"E:\WorkSpace\wp-ms\dev\Axicultus_v2.5.9\Axicultus\Axicultus\FrmMain.resx";
        //Extract(resxPath, outputDir);

    }


    private void tabControlLists_SelectedIndexChanged(object sender, EventArgs e)
    {
        switch (tabControlLists.SelectedIndex)
        {
            case 0:
                ApplyWorshipMode();
                break;
            case 1:
                ApplyPraisebookMode();
                break;
        }
    }

    private void tabControlSource_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (IsSelectedTab(tabControlSource, "tabImages"))
        {
            if (ImagesFolder.Items.Count > 0 && ImagesFolder.Text == "")
            {
                ImagesFolder.SelectedIndex = 0;
                TabSourceImagesChanged = false;
            }
            if (TabSourceImagesChanged)
            {
                FormatBackgroundThumbContainers();
                TabSourceImagesChanged = false;
            }
        }
        else if (IsSelectedTab(tabControlSource, "tabFiles"))
        {
            if (InfoScreenFolder.Items.Count > 0 && InfoScreenFolder.Text == "")
            {
                InfoScreenFolder.SelectedIndex = 0;
                TabSourceExternalFilesChanged = false;
            }
            if (!TabSourceExternalFilesChanged)
            {
            }
        }
        else if (IsSelectedTab(tabControlSource, "tabMedia"))
        {
            if (MediaFolder.Items.Count > 0 && MediaFolder.Text == "")
            {
                MediaFolder.SelectedIndex = 0;
                TabSourceMediaFolderFilesChanged = false;
            }
            if (!TabSourceMediaFolderFilesChanged)
            {
            }
        }
        else if (IsSelectedTab(tabControlSource, "tabPowerpoint"))
        {
            if (PowerpointFolder.Items.Count > 0 && PowerpointFolder.Text == "")
            {
                PowerpointFolder.SelectedIndex = 0;
                TabSourceExternalFilesChanged = false;
            }
            if (TabSourceExternalFilesChanged)
            {
                FormatExternalPowerpointThumbContainers();
                TabSourceExternalFilesChanged = false;
            }
        }
        ShowStatusBarSummary();
    }

    // Opened by Folders_WordCount; built once in InitFormControls (before ApplyModernUi, so the modern
    // look's renderer is given to it and taken back with the other context menus).
    private ContextMenuStrip folderSortMenu;

    // InMusicOnly of the last Find whose results are shown ("Search Results:"), to refill them in another order.
    private bool searchResultsMusicOnly;

    // The search statement (Gf.Search.SongQuery at that time) of the shown "Search Results:".
    private BoundQuery searchResultsSql;

    /// <summary>
    /// Asks for the last slide of an item whose slide count is not known before it is loaded, as
    /// FrmLaunchShow.MoveToSlideLiveItem does; the loaded item brings it into its own range (SlideToOpen).
    /// </summary>
    internal const int LastSlide = 30000;

    // The output item path whose slide show the main form's own run (or an adopted run) drives, or null.
    private string mainPptRunItemPath;

    // Counts the main form's loads of a PowerPoint output item; with Gf.PowerPointRuns.LiveLoadSerial and the show window's
    // run state it names the situation an adopt was last tried for (tried once per situation).
    private int outputPowerpointLoadSerial;
    private string adoptTriedFor;

    // Gf.PowerPointRuns.LiveLoadSerial when the main form last looked at the show window's run state.
    private int liveLoadSerialSeen;

    private void FormControl_Enter(object sender, EventArgs e)
    {
        Control inControl = (Control)sender;
        Gf.NormalTextRegionBackColour = SongFolder.BackColor;
        Gf.Control_Enter(inControl);
    }

    private void FormControl_Leave(object sender, EventArgs e)
    {
        Control inControl = (Control)sender;
        Gf.NormalTextRegionBackColour = SongFolder.BackColor;
        Gf.Control_Leave(inControl);
    }

    private void Menu_AxicultusFolder_Click(object sender, EventArgs e)
    {
        Gf.RunProcess(Gf.Paths.Root);
    }

    private void Menu_StatusBar_Click(object sender, EventArgs e)
    {
        Menu_StatusBar.Checked = !Menu_StatusBar.Checked;
        // The operator's choice replaces a bar the error notice had shown (HideStatusStripShownForNotice).
        statusStripShownForNotice = false;
        statusStripMain.Visible = Menu_StatusBar.Checked;
    }

    private void Menu_Refresh_Click(object sender, EventArgs e)
    {
        RefreshItems();
    }

    private void RefreshItems()
    {
        InitFormLoad = true;
        BuildFolderList();
        PopulateWorshipList();
        BuildPicturesFolderList();
        BuildInfoScreenFolderList();
        BuildMediaFolderList();
        BuildPowerpointFolderList();
        ShowPicturesFolderThumbs();
        PopulatePraiseBooksList();
        InitFormLoad = false;
        SongFolder_Change();
    }

    private void Menu_Import_Click(object sender, EventArgs e)
    {
        using FrmImport frmImport = new();
        frmImport.ShowDialog();
    }

    private void Menu_ImportFolder_Click(object sender, EventArgs e)
    {
        using FrmImportFolder frmImportFolder = new();
        frmImportFolder.ShowDialog();
    }

    private void Menu_Export_Click(object sender, EventArgs e)
    {
        using FrmExport frmExport = new();
        frmExport.ShowDialog();
    }

    private void Menu_Options_Click(object sender, EventArgs e)
    {
        ViewOptions();
    }

    private void Menu_AlertWindow_Click(object sender, EventArgs e)
    {
        ShowAlertForm();
    }

    private void Menu_StopAlert_Click(object sender, EventArgs e)
    {
        Gf.Alert.StopLive();
    }

    /// <summary>
    /// Whether the named tab page is selected. Safe to call from another thread (it invokes on the UI
    /// thread when needed, which fixed a cross-thread exception).
    /// </summary>
    /// <param name="InTab">The tab control.</param>
    /// <param name="InName">The tab page name (compared case-insensitively).</param>
    /// <returns>True when that tab page is selected.</returns>
    internal static bool IsSelectedTab(TabControl InTab, string InName)
    {
        if (InTab is null) return false;
        if (InTab.InvokeRequired)
            return InTab.Invoke(() => IsSelectedTab(InTab, InName));
        return InTab.SelectedTab is { } selected
            && string.Equals(selected.Name, InName, StringComparison.OrdinalIgnoreCase);
    }

    private static int GetTabIndex(TabControl InTab, string InName)
    {
        if (InTab != null && InTab.TabCount > 0)
        {
            for (int i = 0; i < InTab.TabCount; i++)
            {
                if (string.Equals(InTab.TabPages[i].Name, InName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
        }
        return 0;
    }

    private void ViewOptions()
    {
        var previousPptFolder = RegUtil.GetRegValue("options", "PowerPointSourceFolder", "");
        var previousMediaFolder = RegUtil.GetRegValue("options", "MediaSourceFolder", "");
        bool previousParagraphSetting = Gf.TextLayout.FitTextFileParagraphs;
        var previousCamera = (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamMute, Gf.MediaOutput.CamVolume, Gf.MediaOutput.CamBalance);
        // A modal form is not disposed when it closes: the using disposes it.
        using FrmOptions frmOptions = new(Gf.GetFolderNumber(SongFolder.Text));
        if (frmOptions.ShowDialog() != DialogResult.OK)
        {
            return;
        }
        if (previousPptFolder != RegUtil.GetRegValue("options", "PowerPointSourceFolder", "")) BuildPowerpointFolderList();
        if (!frmOptions.MediaDirChanged && previousMediaFolder != RegUtil.GetRegValue("options", "MediaSourceFolder", "")) BuildMediaFolderList();
        if (frmOptions.FolderListChanged || frmOptions.MediaDirChanged)
        {
            Refresh();
            BuildFolderList();
            if (frmOptions.MediaDirChanged)
            {
                BuildMediaFolderList();
            }
        }
        if (frmOptions.FolderFormatChanged && Gf.PreviewItem.Type == "D")
        {
            if (Gf.PreviewItem.Source == ItemSource.SongsList)
            {
                SongsListIndexChanged();
            }
            else if (Gf.PreviewItem.Source == ItemSource.WorshipList)
            {
                WorshipListIndexChanged();
            }
        }
        if (previousParagraphSetting != Gf.TextLayout.FitTextFileParagraphs)
        {
            RefreshTextFilePages(Gf.PreviewItem);
            RefreshTextFilePages(Gf.OutputItem);
            if (Gf.Show.Running)
                LiveShow?.RefreshTextFilePages();
        }
        if (frmOptions.BibleListChanged)
        {
            Refresh();
            Gf.LoadBibleVersions(TabBibleVersions);
            Gf.LoadBibleBooksList(TabBibleVersions, BookLookup, ShowSearchResultsLine: false, BibleText);
        }
        if (frmOptions.MaxHistoryListChanged)
        {
            Gf.MainHistory.Save();
            UpdateMenuEditHistory();
        }
        if (frmOptions.PreviewAreaChanged)
        {
            PreviewNotations(Gf.OperatorScreen.PreviewShowNotations);
        }
        if (frmOptions.DMChanged)
        {
            ResizePreviewBottomPanel();
            ResizeOutputBottomPanel();
            SetMainDefaultBackScreen();
            LoadItem(Gf.PreviewItem, Gf.PreviewItem.Type + Gf.PreviewItem.ItemID, Gf.PreviewItem.Format.FormatString, Gf.PreviewItem.CurSlide);
            LoadItem(Gf.OutputItem, Gf.OutputItem.Type + Gf.OutputItem.ItemID, Gf.OutputItem.Format.FormatString, Gf.OutputItem.CurSlide);
        }
        // A live camera on air plays the camera and settings chosen now (a069).
        if (previousCamera != (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamMute, Gf.MediaOutput.CamVolume, Gf.MediaOutput.CamBalance))
        {
            ReloadLiveCamera();
        }
        SetTabsVisibility();
        SetJumpToolTips();
        ShowStatusBarSummary();
    }

    private void ShowAlertForm()
    {
        if (Gf.FormInUse<FrmShowAlert>())
        {
            Gf.Alert.RestoreWindow = true;
            return;
        }
        Gf.Alert.MessageRequested = false;
        Gf.Alert.ParentalRequested = false;
        try
        {
            AlertWindow.Show();
        }
        catch
        {
            try
            {
                AlertWindow = new FrmShowAlert();
                AlertWindow.OnMessage += AlertWindow_OnMessage;
                AlertWindow.Show();
            }
            catch
            {
            }
        }
    }

    private void Main_Refresh_Click(object sender, EventArgs e)
    {
        RefreshItems();
    }

    private void Main_Options_Click(object sender, EventArgs e)
    {
        ViewOptions();
    }

    private void Main_Alerts_Click(object sender, EventArgs e)
    {
        ShowAlertForm();
    }

    private void Menu_Empty_Click(object sender, EventArgs e)
    {
        if (MessageBox.Show(UiText.Get(nameof(FrmMain), "EmptyDeletedConfirm"), UiText.Get(nameof(FrmMain), "EmptyDeletedTitle"), MessageBoxButtons.YesNo) == DialogResult.Yes)
        {
            Cursor = Cursors.WaitCursor;
            if (!Gf.EmptyDelFolder())
            {
                MessageBox.Show(UiText.Get(nameof(FrmMain), "NotAllSongsDeleted"));
            }
            Cursor = Cursors.Default;
        }
    }

    private void Menu_Compact_Click(object sender, EventArgs e)
    {
        //Gf.CompactAllDB();
    }

    private void Menu_ClearAllFormatting_Click(object sender, EventArgs e)
    {
        if (Gf.ClearAllFormatting() && Gf.PreviewItem.Source == ItemSource.SongsList && Gf.PreviewItem.Type == "D")
        {
            SongsListIndexChanged();
        }
    }

    private void Menu_ClearRegistrySettings_Click(object sender, EventArgs e)
    {
        if (Gf.ClearRegistrySettings())
        {
            SaveToRegistryOnClosing = false;
            Close();
        }
    }

    private void Menu_Exit_Click(object sender, EventArgs e)
    {
        Close();
    }

    private FrmLaunchMediaPlayer _mediaPlayerWindow = null;
    private bool _isMediaPlayerHookActive = false;
    private KeyboardActionHandler _keyboardHandler;
    private readonly GlobalShortcutRouter _globalShortcuts;

    /// <summary>
    /// Stops the media player.
    /// </summary>
    private void StopMediaPlayer() => CloseMediaPlayer();

    private void Menu_Contents_Click(object sender, EventArgs e)
    {
        if (!Gf.RunProcess(Gf.Paths.HelpFile))
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "HelpFileMissing"));
        }
    }

    private void Menu_HelpWeb_Click(object sender, EventArgs e)
    {
        if (!Gf.RunProcess("http://www.easislides.com/help"))
        {
            MessageBox.Show(UiText.Format(nameof(FrmMain), "HelpWebUnavailable", "www.EasiSlides.com"));
        }
    }

    private void Menu_Register_Click(object sender, EventArgs e)
    {
        using FrmRegister frmRegister = new();
        frmRegister.ShowDialog();
    }

    private void Menu_About_Click(object sender, EventArgs e)
    {
        using FrmAbout frmAbout = new();
        frmAbout.ShowDialog();
        Text = "Axicultuss" + ((Gf.Registration.User != "") ? (" - " + Gf.Registration.User) : "");
    }

}
