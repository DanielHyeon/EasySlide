using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using Axicultus.Global;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

static class gfFileHelpers
{
    // Retry configuration constants
    private const int DEFAULT_DELETE_RETRIES = 5;
    private const int DEFAULT_RETRY_DELAY_MS = 100;

    public static bool TryDeleteWithRetries(string filePath, int retries = DEFAULT_DELETE_RETRIES, int delayMs = DEFAULT_RETRY_DELAY_MS)
    {
        for (int i = 0; i < retries; i++)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
                return true;
            }
            catch (IOException)
            {
                Thread.Sleep(delayMs);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(delayMs);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"TryDeleteWithRetries unexpected: {ex.Message}");
                Thread.Sleep(delayMs);
            }
        }
        return false;
    }

    public static Image LoadImageNoLock(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var img = Image.FromStream(fs);
        // clone into a new Bitmap so the stream can be closed and the file unlocked
        return new Bitmap(img);
    }

    public static void DeleteFolderFilesSafe(string inFolder)
    {
        if (string.IsNullOrEmpty(inFolder) || !Directory.Exists(inFolder)) return;

        try
        {
            var files = Directory.GetFiles(inFolder);
            foreach (var path in files)
            {
                try
                {
                    if (!TryDeleteWithRetries(path))
                    {
                        Trace.WriteLine($"ERROR : Could not delete file after retries: {path}");
                    }
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"ERROR : {ex.Message}, {ex.StackTrace}");
                }
            }

            var directories = Directory.GetDirectories(inFolder);
            foreach (var dir in directories)
            {
                try
                {
                    DeleteFolderFilesSafe(dir);
                    Directory.Delete(dir);
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"ERROR : {ex.Message}, {ex.StackTrace}");
                }
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"ERROR : {ex.Message}, {ex.StackTrace}");
        }
    }

    public static bool LoadFileContents(string InFileName, ref string InString)
    {
        InString = LoadTextFile(InFileName, ShowErrorMsg: false);
        return !string.IsNullOrEmpty(InString);
    }

    public static string GetOpenFileDialogMediaString()
    {
        string openFileDialogMediaString = GetOpenFileDialogMediaString(MediaBackgroundStyle.None);
        string openFileDialogMediaString2 = GetOpenFileDialogMediaString(MediaBackgroundStyle.Audio);
        string openFileDialogMediaString3 = GetOpenFileDialogMediaString(MediaBackgroundStyle.Video);
        string str = UiText.Get("gfFileHelpers", "AllFiles") + " (*.*)|*.*";
        openFileDialogMediaString = ((openFileDialogMediaString != "") ? (openFileDialogMediaString + "|") : "");
        openFileDialogMediaString2 = ((openFileDialogMediaString2 != "") ? (openFileDialogMediaString2 + "|") : "");
        openFileDialogMediaString3 = ((openFileDialogMediaString3 != "") ? (openFileDialogMediaString3 + "|") : "");
        return openFileDialogMediaString + openFileDialogMediaString2 + openFileDialogMediaString3 + str;
    }

    public static string GetOpenFileDialogMediaString(MediaBackgroundStyle InMediaType)
    {
        if (Gf.MediaFileExtensions.Count == 0)
        {
            return "";
        }

        StringBuilder displayName = new();
        StringBuilder extensions = new();

        switch (InMediaType)
        {
            case MediaBackgroundStyle.Audio:
                displayName.Append(UiText.Get("gfFileHelpers", "AudioFiles") + " (");
                break;
            case MediaBackgroundStyle.Video:
                displayName.Append(UiText.Get("gfFileHelpers", "VideoFiles") + " (");
                break;
        }

        bool isFirst = true;
        for (int i = 0; i < Gf.MediaFileExtensions.Count; i++)
        {
            if (InMediaType == MediaBackgroundStyle.None || Gf.MediaFileExtensions[i].TypeName == InMediaType.ToString())
            {
                if (!isFirst)
                {
                    displayName.Append(',');
                    extensions.Append(';');
                }

                string ext = "*" + Gf.MediaFileExtensions[i].Extension;
                displayName.Append(ext);
                extensions.Append(ext);
                isFirst = false;
            }
        }

        if (isFirst)
        {
            return "";
        }

        if (InMediaType != MediaBackgroundStyle.None)
        {
            displayName.Append(')');
        }
        else
        {
            displayName.Append(UiText.Get("gfFileHelpers", "MediaFilesAllTypes"));
        }

        return $"{displayName}|{extensions}";
    }

    private const string ERROR_ITEM_NOT_FOUND = " <Error - Item Not Found>";

    private static void ExtractWorshipItemData(ListViewItem item, out string itemID, out string title, out string folder, out string formatData)
    {
        itemID = DataUtil.Trim(item.SubItems[1].Text);
        string itemType = DataUtil.Left(itemID, 1);

        switch (itemType)
        {
            case "D":
                title = WithoutNotFoundSuffix(Gf.RemoveMusicSym(DataUtil.Trim(item.Text)));
                folder = item.SubItems[7].Text;
                break;
            case "B":
                title = DataUtil.Trim(item.Text);
                itemID = "B" + DataUtil.Mid(itemID, 1);
                folder = "";
                break;
            default:
                title = DataUtil.Mid(itemID, 1);
                itemID = itemType + "1";
                folder = "";
                break;
        }
        formatData = DataUtil.Trim(item.SubItems[2].Text);
    }

    // The title as the list file had it: a song not found when the list was read shows a suffix that is not saved.
    // (the list shows it in the UI language; older lists saved the English one, and praise books saved it once per
    // save, so every one at the end goes)
    internal static string WithoutNotFoundSuffix(string title)
    {
        for (bool cut = true; cut;)
        {
            cut = false;
            foreach (string suffix in new[] { UiText.Get("FrmMain", "ItemNotFoundSuffix"), ERROR_ITEM_NOT_FOUND })
            {
                if (title.Length > suffix.Length && DataUtil.Right(title, suffix.Length) == suffix)
                {
                    title = DataUtil.Left(title, title.Length - suffix.Length);
                    cut = true;
                }
            }
        }
        return title;
    }

    private static void ExtractPraiseBookItemData(ListViewItem item, out string itemID, out string title, out string folder, out string formatData)
    {
        itemID = DataUtil.Trim(item.SubItems[3].Text);
        title = WithoutNotFoundSuffix(Gf.RemoveMusicSym(DataUtil.Trim(item.SubItems[2].Text)));
        folder = "";
        formatData = item.SubItems[5].Text;
    }

    /// <summary>The "text" of the list entry a worship list row was read from (typed in Axicultus, WPF); null when none.</summary>
    internal static string EntryText(ListViewItem row) => (row?.Tag as ServiceListEntry)?.Text?.Replace("\r\n", "\n");

    /// <summary>The typed text of a text or Word row of the worship list whose file does not exist; null otherwise.</summary>
    internal static string TypedText(SongSettings item, string fileName)
        => item.Source == ItemSource.WorshipList && item.ListEntryText != null && !File.Exists(fileName) ? item.ListEntryText : null;

    // A row read from a list keeps the fields this app does not use (Axicultus's, or a newer version's) while it is
    // the same row: same ItemID and, for a file row ("P1", "T1"...), the same path. A format set here replaces the
    // switched-off one Axicultus keeps.
    internal static ServiceListEntry KeepUnusedFields(ServiceListEntry read, ServiceListEntry written) =>
        read != null && read.ItemId == written.ItemId && (written.ItemId.StartsWith('D') || read.Title == written.Title)
            ? read with
            {
                // A praise book row has no folder of its own here: the name the file had stays.
                Title = written.Title, Folder = written.Folder is { Length: > 0 } ? written.Folder : read.Folder, FormatData = written.FormatData,
                DisabledFormatData = read.FormatData == written.FormatData ? read.DisabledFormatData : null,
            }
            : written;

    public static bool SaveIndexFile(string InFileName, ListView InList, UsageMode InMode, bool SaveAllItems, string InFormatString, string InNotes)
        => SaveIndexFile(InFileName, InList, InMode, SaveAllItems, InFormatString, InNotes, out _);

    /// <param name="stamp">The stamp of the list file written (ServiceListDocument.Stamp); null for an XML file.</param>
    public static bool SaveIndexFile(string InFileName, ListView InList, UsageMode InMode, bool SaveAllItems, string InFormatString, string InNotes, out string stamp)
    {
        stamp = null;
        XmlTextWriter xtw = null;
        try
        {
            if (ServiceListDocument.IsListPath(InFileName))
            {
                var entries = new System.Collections.Generic.List<ServiceListEntry>();
                if (SaveAllItems)
                {
                    foreach (ListViewItem item in InList.Items)
                    {
                        string id, title, folder, format;
                        if (InMode == UsageMode.Worship)
                            ExtractWorshipItemData(item, out id, out title, out folder, out format);
                        else
                            ExtractPraiseBookItemData(item, out id, out title, out folder, out format);
                        entries.Add(KeepUnusedFields(item.Tag as ServiceListEntry, new(id, title, folder, format)));
                    }
                }
                stamp = new ServiceListDocument(ServiceListDocument.CurrentVersion, Gf.Registration.SystemId, Gf.GetListFormat(InFormatString), InNotes, entries).Save(InFileName);
                return true;
            }
            xtw = new XmlTextWriter(InFileName, Encoding.UTF8);
            xtw.Formatting = Formatting.Indented;
            xtw.WriteStartDocument();
            xtw.WriteStartElement("Axicultus");
            xtw.WriteStartElement("ListItem");
            Gf.WriteXMLSessionHeader(ref xtw, InFormatString, InNotes);

            int itemCount = SaveAllItems ? InList.Items.Count : 0;

            for (int i = 1; i <= itemCount; i++)
            {
                var item = InList.Items[i - 1];
                string itemID, title, folder, formatData;

                switch (InMode)
                {
                    case UsageMode.Worship:
                        ExtractWorshipItemData(item, out itemID, out title, out folder, out formatData);
                        break;
                    case UsageMode.PraiseBook:
                        ExtractPraiseBookItemData(item, out itemID, out title, out folder, out formatData);
                        break;
                    default:
                        continue;
                }

                xtw.WriteStartElement("Item");
                xtw.WriteElementString("ItemID", itemID);
                xtw.WriteElementString("Title1", title);
                xtw.WriteElementString("Folder", folder);
                xtw.WriteElementString("FormatData", formatData);
                xtw.WriteEndElement();
            }
            xtw.WriteEndDocument();
            xtw.Flush();

            return true;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"SaveIndexFile failed: {ex.Message}");
            Trace.WriteLine(ex.StackTrace);
            try
            {
                string logFile = System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location),
                    "Axicultus_Debug.log");
                string logMessage = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] SaveIndexFile EXCEPTION: {ex.GetType().Name}: {ex.Message}\n    File: {InFileName}\n    StackTrace: {ex.StackTrace}{Environment.NewLine}";
                System.IO.File.AppendAllText(logFile, logMessage);
            }
            catch { }
            return false;
        }
        finally
        {
            xtw?.Dispose();
        }
    }

    public static string LoadTextFile(string InFileName)
    {
        return LoadTextFile(InFileName, ShowErrorMsg: false);
    }

    public static string LoadTextFile(string InFileName, bool ShowErrorMsg)
    {
        try
        {
            string fileContents = "";

            using StreamReader streamReader = new(InFileName, Encoding.Default, detectEncodingFromByteOrderMarks: true);
            fileContents = streamReader.ReadToEnd();
            // Not UTF-8: an old Korean file (code page 949), as Axicultus and Notepad read it. A byte order mark still wins.
            if (fileContents.Contains('\uFFFD')
                && File.ReadAllText(InFileName, CodePagesEncodingProvider.Instance.GetEncoding(949)) is var legacy && !legacy.Contains('\uFFFD'))
            {
                fileContents = legacy;
            }
            return fileContents.Replace("\r\n", "\n").Replace("\v", "\n");
        }
        catch (Exception e)
        {
            Trace.WriteLine($"LoadTextFile failed: {e.Message}");
            Trace.WriteLine(e.StackTrace);

            if (ShowErrorMsg)
            {
                MessageBox.Show(UiText.Get("gfFileHelpers", "TextFileUnreadable"));
            }
            return "";
        }
    }

    private static bool Load32InfoFile(string InFileName, SongSettings InItem)
    {
        try
        {
            string infoFileContents = "";
            using StreamReader streamReader = File.OpenText(InFileName);
            infoFileContents = streamReader.ReadToEnd();
            string InfoFolder = "";
            string InfoHeading = "";
            string InfoRotate = "";
            int headerStart = infoFileContents.IndexOf('[');
            int headerEnd = infoFileContents.IndexOf(']', headerStart + 1);
            if (headerStart == 0 && headerEnd > 1)
            {
                headerStart++;
                string InFormatString = DataUtil.Mid(infoFileContents, headerStart, headerEnd - headerStart);
                if (DataUtil.Convertv32FormatString(ref InFormatString, '*', ref InfoHeading, ref InfoFolder, ref InfoRotate) == 320)
                {
                    InItem.CompleteLyrics = DataUtil.Mid(infoFileContents, headerEnd + 1, infoFileContents.Length - headerEnd);
                    InItem.Title = InfoHeading;
                    InItem.FolderNo = DataUtil.StringToInt(InfoFolder);
                    if (InItem.FolderNo < 1)
                    {
                        InItem.FolderNo = 1;
                    }
                    InItem.RotateString = InfoRotate;
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"Load32InfoFile failed: {ex.Message}");
            Trace.WriteLine(ex.StackTrace);
        }
        return false;
    }

    public static bool LoadInfoFile(string InFileName, SongSettings InItem)
    {
        XmlTextReader reader = null;
        try
        {
            reader = new XmlTextReader(InFileName);
            if (Gf.ValidateAxicultusXML(ref reader))
            {
                string itemID = InItem.ItemID;
                bool loaded = Gf.ExtractAxicultusXMLItem(ref reader, InItem);
                InItem.ItemID = itemID;
                return loaded;
            }
            else
            {
                return Load32InfoFile(InFileName, InItem);
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"LoadInfoFile failed: {ex.Message}");
            Trace.WriteLine(ex.StackTrace);
            return false;
        }
        finally
        {
            reader?.Close();
        }
    }

    /// <summary>
    /// Opens the worship list's PowerPoint files for the show (show start, and mid-show when the list changes).
    /// One heavy group of PowerPoint calls (fix-ppt-show-call-timeout P1, P2, P5): PowerPoint is asked first and
    /// the calls are given up when none completes for PowerPointGate.HeavyStallMs (or StartStallMs when
    /// PowerPoint has to be started); the group may take as long as its files need. When PowerPoint does not
    /// answer, nothing is opened and the show goes on (Gf.PowerPointPreloadPending: the files are opened when a
    /// PowerPoint item is loaded after PowerPoint answers again).
    /// </summary>
    public static void PreLoadPowerpointFiles(PowerPoint InPP, WorshipItemList InSongsArray)
    {
        int files = 0;
        for (int i = 0; i <= Gf.TotalWorshipListItems; i++)
        {
            if (InSongsArray[i].Type == "P")
            {
                files++;
            }
        }
        if (files == 0)
        {
            Gf.PowerPointPreloadPending = false;
            return;
        }
        using PowerPointGate gate = PowerPointGate.Enter(PowerPointCallWeight.Heavy, "pre-load " + files + " PowerPoint file(s)",
            PowerPointGate.StartStallMs + files * PowerPointGate.HeavyStallMs);
        if (gate == null)
        {
            Gf.PowerPointPreloadPending = true;
            FrmMain.WriteDebugLog("PreLoadPowerpointFiles: skipped, PowerPoint is not responding; the files are opened when a PowerPoint item is loaded after it answers again");
            return;
        }
        PreLoadPowerpointFileCalls(InPP, InSongsArray);
        Gf.PowerPointPreloadPending = PowerPointCallLimit.CurrentAbandoned;
        if (Gf.PowerPointPreloadPending)
        {
            FrmMain.WriteDebugLog("PreLoadPowerpointFiles: given up, PowerPoint stopped answering; the files are opened when a PowerPoint item is loaded after it answers again");
        }
    }

    private static void PreLoadPowerpointFileCalls(PowerPoint InPP, WorshipItemList InSongsArray)
    {
        bool powerpointInitialized = false;
        int failedCount = 0;
        string firstFailed = null;
        for (int i = 0; i <= Gf.TotalWorshipListItems && !PowerPointCallLimit.CurrentAbandoned; i++)
        {
            try
            {
                if (InSongsArray[i].Type == "P")
                {
                    if (!powerpointInitialized)
                    {
                        InPP.NewApp();
                        // The main form's wrapper is made once at start-up; when PowerPoint was closed or
                        // restarted since, it must not stay on the dead process while this one attached to
                        // the new one. One cross-process call when it is fine.
                        PowerPoint mainPPT = Gf.MainFormPPT;
                        if (mainPPT != null && !ReferenceEquals(mainPPT, InPP))
                        {
                            if (mainPPT.EnsureAttached(out bool attachFailed))
                            {
                                FrmMain.WriteDebugLog("PreLoadPowerpointFiles: the main form's PowerPoint reference no longer answered; attached it again");
                            }
                            else if (attachFailed)
                            {
                                FrmMain.WriteDebugLog("PreLoadPowerpointFiles: the main form's PowerPoint reference no longer answered and could not be attached again");
                                if (Gf.FirstAttachFailureReport())
                                {
                                    FrmMain.ReportErrorNotice(UiText.Get("gfFileHelpers", "PowerPointUnreachable"));
                                }
                            }
                        }
                        powerpointInitialized = true;
                    }
                    string path = DataUtil.Right(InSongsArray[i].IdString, InSongsArray[i].IdString.Length - 1);
                    string result = InPP.Open(path, Gf.PowerpointList);
                    if (result == PowerPoint.NotRespondingText || PowerPointCallLimit.CurrentAbandoned)
                    {
                        // PowerPoint did not answer: not a failure of this file (no "could not be opened"
                        // notice; the pre-load is retried when a PowerPoint item is loaded).
                        FrmMain.WriteDebugLog("PreLoadPowerpointFiles: '" + path + "' not opened: PowerPoint is not responding");
                    }
                    else if (!string.IsNullOrEmpty(result))
                    {
                        // Not opened: the item cannot start its slide show during this show. Each file is
                        // reported once per show (a mid-show pre-load tries it again).
                        FrmMain.WriteDebugLog("PreLoadPowerpointFiles: '" + path + "' was not opened: " + result);
                        if (Gf.FirstPreloadFailureReport(path))
                        {
                            failedCount++;
                            firstFailed ??= path;
                        }
                    }
                    PowerPointCallLimit.Progress();
                    InPP.prePowerPointApp.Activate();
                    InPP.prePowerPointApp.WindowState = NetOffice.PowerPointApi.Enums.PpWindowState.ppWindowMinimized;
                    PowerPointCallLimit.Progress();
                }
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"PreLoadPowerpointFiles failed: {ex.Message}");
                Trace.WriteLine(ex.StackTrace);
            }
        }
        if (failedCount > 0)
        {
            // One notice per pre-load.
            string name = Path.GetFileName(firstFailed);
            FrmMain.ReportErrorNotice(failedCount == 1
                ? UiText.Format("gfFileHelpers", "PowerPointFileNotOpened", name)
                : UiText.Format("gfFileHelpers", "PowerPointFilesNotOpened", failedCount, name));
        }
    }
}
