using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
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
            // (the text and HTML imports read their files here too)
            return TextFileText.Decode(File.ReadAllBytes(InFileName)).Replace("\r\n", "\n").Replace("\v", "\n");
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

    // The PowerPoint files of the running show that are still to be opened, in the order of the list (a135). UI thread only.
    private static readonly List<string> filesToOpen = [];
    // The files that took longer than IdleOpenLimitMs: each stands in the window's way once at most.
    private static readonly HashSet<string> slowFiles = new(StringComparer.OrdinalIgnoreCase);
    private static bool attachedForFiles;
    private static readonly List<string> failedFiles = []; // (still to be told)

    // The longest that a file which nobody waits for may keep the operator window (measured: 0.1 s as a rule, 0.5 s for
    // a deck of 600 MB). The file of a row that is sent keeps PowerPointGate's full time.
    private const int IdleOpenLimitMs = 3000;

    /// <summary>
    /// Notes the worship list's PowerPoint files for the show (show start, and mid-show when the list changes). Opens
    /// none: the main form's timer opens them one at a time (OpenNextPowerpointFile), and a row that is sent
    /// before its turn opens its own (OpenPowerpointFileNow). A file that is open already is looked at again and stays.
    /// </summary>
    public static void QueuePowerpointFiles()
    {
        filesToOpen.Clear();
        filesToOpen.AddRange(PowerpointFilesOf(Gf.WorshipSongs, Gf.TotalWorshipListItems));
        slowFiles.Clear();
        attachedForFiles = false;
        ReportFailedFiles();
        // It did not answer in the last show: asked again here, else the timer waits until a row asks. 300 ms when it does
        // not answer; when it does, copies left by openings given up are closed first (5 s without progress, 30 s in all).
        if (PowerPointGate.NotResponding && filesToOpen.Count > 0) PowerPointGate.Enter(PowerPointCallWeight.Light, "the show's files")?.Dispose();
    }

    // Row 0 is the item sent from outside the list. A deck that is listed twice is one file.
    internal static List<string> PowerpointFilesOf(WorshipItemList songs, int lastRow)
    {
        var files = new List<string>();
        for (int i = 0; i <= lastRow; i++)
        {
            if (songs[i].Type != "P") continue;
            string path = DataUtil.Mid(songs[i].IdString, 1);
            if (!files.Contains(path, StringComparer.OrdinalIgnoreCase)) files.Add(path);
        }
        return files;
    }

    /// <summary>The show starts or ends: nothing is left to open, and nothing left to tell.</summary>
    internal static void ForgetPowerpointFiles()
    {
        filesToOpen.Clear();
        slowFiles.Clear();
        failedFiles.Clear();
    }

    /// <summary>The file of an item that is about to run and is in no row of the open list (a137): OpenPowerpointFileNow then opens it.</summary>
    internal static void AddPowerpointFile(string path)
    {
        if (!filesToOpen.Contains(path, StringComparer.OrdinalIgnoreCase)) filesToOpen.Add(path);
    }

    internal static bool HasPowerpointFilesToOpen => NextFileToOpen() != null;

    private static string NextFileToOpen() => filesToOpen.Find(f => !slowFiles.Contains(f));

    /// <summary>
    /// One step of the opening while nothing else is to be done: PowerPoint attached, then a file a call. Not while a
    /// PowerPoint row is live, also under the black screen: a slow file would take the slide presses of the live deck.
    /// </summary>
    internal static void OpenNextPowerpointFile()
    {
        if (Gf.LiveItem.Type == "P") return;
        string path = NextFileToOpen();
        if (path == null) return;
        if (!attachedForFiles)
        {
            AttachForPowerpointFiles();
            return;
        }
        using PowerPointGate gate = PowerPointGate.Enter(PowerPointCallWeight.Heavy, "open " + Path.GetFileName(path) + " ahead", IdleOpenLimitMs);
        if (gate == null) return;
        OpenPowerpointFile(path);
        if (!PowerPointCallLimit.CurrentAbandoned || !filesToOpen.Contains(path)) return;
        LeaveForItsRow(path);
    }

    internal static void LeaveForItsRow(string path)
    {
        slowFiles.Add(path);
        ReportFailedFiles(); // (it may have been the last one)
    }

    /// <summary>
    /// The file of an item that is about to run: opened when its turn has not come yet, or when its copy is gone. PowerPoint
    /// can lose the copies (they have no window) when it stood still and a call was given up (seen in the harness).
    /// A file that did not open before is tried again: it may be repaired. True when PowerPoint could not open it: the
    /// report of the item's run then tells its name (ReportFailedFiles).
    /// </summary>
    internal static bool OpenPowerpointFileNow(string path)
    {
        string file = filesToOpen.Find(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase));
        for (int i = Gf.PowerpointList.Count; i > 0 && file == null; i--)
        {
            if (string.Equals(Gf.PowerpointList[i].SourcePath, path, StringComparison.OrdinalIgnoreCase)) file = path;
        }
        if (file == null && Gf.PreloadFailed(path)) file = path;
        if (file == null) return false;
        bool wasAttached = attachedForFiles;
        if (!wasAttached) AttachForPowerpointFiles();
        return OpenPowerpointFile(file, sent: true, attachOnce: wasAttached);
    }

    private static void AttachForPowerpointFiles()
    {
        attachedForFiles = true; // (whatever is thrown below, the timer does not attach for ever)
        Gf.LivePP.NewApp();
        // The main form's wrapper is made once at start-up; when PowerPoint was closed or restarted since, it must not
        // stay on the dead process while this one attached to the new one. One cross-process call when it is fine.
        PowerPoint mainPPT = Gf.MainFormPPT;
        if (mainPPT != null && !ReferenceEquals(mainPPT, Gf.LivePP))
        {
            if (mainPPT.EnsureAttached(out bool attachFailed))
            {
                FrmMain.WriteDebugLog("PowerPoint files of the show: the main form's PowerPoint reference no longer answered; attached it again");
            }
            else if (attachFailed)
            {
                FrmMain.WriteDebugLog("PowerPoint files of the show: the main form's PowerPoint reference no longer answered and could not be attached again");
                if (Gf.FirstAttachFailureReport())
                {
                    FrmMain.ReportErrorNotice(UiText.Get("gfFileHelpers", "PowerPointUnreachable"));
                }
            }
        }
        // Not asked, or given up: attached again before the next file.
        attachedForFiles = !PowerPointGate.NotResponding;
    }

    private static Func<string, string> openFile = path => Gf.LivePP.Open(path, Gf.PowerpointList); // (replaced by the tests)

    private static bool OpenPowerpointFile(string path, bool sent = false, bool attachOnce = false)
    {
        string result = openFile(path);
        if (attachOnce && result == PowerPoint.NotAvailableText)
        {
            // PowerPoint ended since it was attached: with one monitor the item runs only once at a sending.
            AttachForPowerpointFiles();
            result = openFile(path);
        }
        bool failed = !string.IsNullOrEmpty(result);
        if (result == PowerPoint.NotRespondingText || (sent && result == PowerPoint.NotAvailableText))
        {
            // Not a failure of this file: it stays to be opened after PowerPoint answers again. When PowerPoint is gone, the
            // next row that is sent attaches it again (the timer does not: it would try for ever).
            attachedForFiles = false;
            FrmMain.WriteDebugLog("PowerPoint files of the show: '" + path + "' not opened: " + result);
            return false;
        }
        else
        {
            filesToOpen.Remove(path);
            if (failed)
            {
                // Tried again when the list changes, or its row is sent. The list's notice tells each file once per show.
                FrmMain.WriteDebugLog("PowerPoint files of the show: '" + path + "' was not opened: " + result);
                if (Gf.FirstPreloadFailureReport(path)) failedFiles.Add(path);
            }
            if (!sent || !failed) ReportFailedFiles();
            return failed;
        }
    }

    // One notice for the whole list, when the last file was tried. The file of a row that is sent does not wait for that:
    // told by its name at every sending, and not by the list's notice later. The bar shows the newest notice only, so when it
    // was the last file, one notice tells it and the others. (tellSent false: its row was told as a missing file.)
    internal static void ReportFailedFiles(string sentFile = null, bool tellSent = false)
    {
        failedFiles.RemoveAll(f => string.Equals(f, sentFile, StringComparison.OrdinalIgnoreCase));
        if (tellSent) failedFiles.Insert(0, sentFile);
        int count = !HasPowerpointFilesToOpen ? failedFiles.Count : tellSent ? 1 : 0;
        if (count == 0) return;
        string name = Path.GetFileName(failedFiles[0]);
        FrmMain.ReportErrorNotice(count == 1
            ? UiText.Format("gfFileHelpers", "PowerPointFileNotOpened", name)
            : UiText.Format("gfFileHelpers", "PowerPointFilesNotOpened", count, name));
        failedFiles.RemoveRange(0, count);
    }
}
